using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Escalation for a bot that keeps getting stuck at the same spot (called by <see cref="Unstuck"/>). Vanilla only
    /// presses a door button on the bot's own side and has no way past a door its circuit keeps shut, a hatch that
    /// needs a crowbar or a missing waypoint link. Inside the sub the stuck stretch of path is closed for this bot so
    /// the pathfinder takes another route; if it keeps happening at a closed door, the bot cuts the door open with a
    /// plasma cutter (its own or the nearest one aboard). Stuck outside, it cuts the door at once, or the hull into
    /// an airlock. A cut never floods a drier room, unless the bot outside is running out of air. Never at an outpost.
    /// Repairs and leak fixing restore the door/wall afterwards. No cutter: radio for help.
    /// </summary>
    internal static partial class SelfRescue
    {
        internal static Module Register() => new Module("卡住自救")
        {
            Sections = new[] { new SettingsSection("SelfRescue", Settings.Load) },
            // Path edges a stuck bot can't get through are closed for that bot for a while. 2.22.2 M4: inside SuitRun.PathCostPostfix (last).
        };

        public const float Priority = AIObjectiveManager.EmergencyObjectivePriority - 5f;
        private const float DoorRange = 300f;
        private const float WallRange = 400f;
        private const float FetchRange = 2500f;
        private const double FailCooldown = 60.0;
        /// <summary>Outside with less air than this (or none) the bot may flood a dry room to get in.</summary>
        private const float UrgentTank = 30f;
        /// <summary>Stuck this often at the same spot outside: just as urgent.</summary>
        private const int UrgentCount = 4;

        private sealed class Block
        {
            public WayPoint From, To;
            public double Until;
        }

        private static Dictionary<Character, List<Block>> blocks => Mine.blocks;
        private static Dictionary<Character, AIObjectiveBreach> breaches => Mine.breaches;
        private static Dictionary<Character, double> cooldowns => Mine.cooldowns;
        private static Dictionary<Hull, bool> walkable => Mine.walkable;

        public static bool IsBreaching(Character character) =>
            breaches.TryGetValue(character, out var breach) && !breach.IsCompleted && !breach.Abandon &&
            character.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Contains(breach);

        /// <summary>A crewmate opened the way: drop the bot's detours and let it re-plan.</summary>
        internal static void Unblock(Character character)
        {
            blocks.Remove(character);
            (character.AIController as HumanAIController)?.PathSteering?.ResetPath();
        }

        /// <param name="target">Where it's going: from the water only a bot on its way into a sub may cut its way in.</param>
        public static string OnStuck(Character character, HumanAIController ai, int count, int crewCount = 0, ISpatialEntity target = null)
        {
            if (!Config.Enabled || !Settings.Enabled || IsBreaching(character)) { return null; }
            bool outside = character.CurrentHull == null;
            // Out to something in the water (a mineral, an item, someone out there): a hole in our hull gets it nowhere.
            // A hauler stuck under the sub cut open the ballast tank from outside on its way to a mineral.
            if (outside && target != null && target.Submarine == null) { return null; }
            var path = ai.PathSteering?.CurrentPath;
            var door = BlockingDoor(character, path);
            // 2.26.1: a sea hatch no hand opens (a docking port's: only docking does). The bot cut for 45 s at the next door on its path, inside
            // the boat, and four crewmates left their posts to press that one's button: neither, another way in.
            if (door != null && door.LinkedGap?.IsRoomToRoom == false && !door.IsBroken && !DoorControl.HandWorked(door))
            {
                if (!OutOfAir(character) && BlockEdge(character, path, out string shut)) { return $"{Name(door)} 只有對接時才開，{shut} 對他封鎖 {Settings.BlockSeconds:0} 秒，改走別的入口"; }
                // Its air runs out, or there is no path to take another way on: as for any other way in that is shut, the hull or a call.
                door = null;
            }
            // Running out of air outside (or stuck there again and again): flooding a dry room is the lesser evil.
            bool urgent = outside && (count >= UrgentCount || OutOfAir(character));
            // Outside the air (or the pressure) runs out: a door it may cut right there is reason enough.
            int breachAfter = outside ? (door != null && Settings.CutDoors && CanCut(door, character, urgent) ? 1 : 2) : Settings.BreachAfter;
            bool cooling = cooldowns.TryGetValue(character, out double until) && GameClock.Now < until;
            if (!cooling && count >= breachAfter && TryBreach(character, ai.ObjectiveManager, door, path, outside, urgent) is string started) { return started; }
            var actions = new List<string>();
            if (!outside && (count >= 2 || crewCount >= 2) && BlockEdge(character, path, out string edge)) { actions.Add($"{edge} 對他封鎖 {Settings.BlockSeconds:0} 秒，改走別條路"); }
            if (count >= breachAfter) { actions.Add(CallForHelp(character, door)); }
            return actions.Count > 0 ? string.Join("；", actions) : null;
        }

        /// <summary>Held up there again: the stretch of path is closed for this bot for a while. Null: no path.</summary>
        internal static string Detour(Character character, HumanAIController ai) =>
            Config.Enabled && Settings.Enabled && BlockEdge(character, ai.PathSteering?.CurrentPath, out string edge) ? $"{edge} 對他封鎖 {Settings.BlockSeconds:0} 秒，改走別條路" : null;

        /// <summary>A path edge closed for this bot (or a site it keeps out of) is no way; hazards cost more (2.22.2 M4: called by SuitRun.PathCostPostfix, last).</summary>
        internal static void NodePenaltyPostfix(Character ___character, PathNode node, PathNode nextNode, ref float? __result)
        {
            if (!Config.Enabled || __result == null || ___character == null) { return; }
            var a = node?.Waypoint;
            var b = nextNode?.Waypoint;
            if (Travel.KeepsOutOf(___character, b))
            {
                __result = null;
                return;
            }
            if (blocks.Count > 0 && blocks.TryGetValue(___character, out var list))
            {
                foreach (var block in list)
                {
                    if ((block.From == a && block.To == b) || (block.From == b && block.To == a))
                    {
                        if (GameClock.Now >= block.Until) { break; }
                        __result = null;
                        return;
                    }
                }
            }
            if (Hazards.Any) { __result += Hazards.Cost(___character, a, b); }
            // 2.23.1: a stretch of our own sub that keeps catching bots, or that the player blocked.
            if (RouteBook.Any && Config.IsManagedBot(___character)) { __result += RouteBook.Cost(a, b); }
        }

        internal static void Finished(Character character, AIObjectiveBreach breach, bool success, string text)
        {
            if (success)
            {
                blocks.Remove(character);
                cooldowns.Remove(character);
            }
            else
            {
                cooldowns[character] = GameClock.Now + FailCooldown;
            }
            (character.AIController as HumanAIController)?.PathSteering?.ResetPath();
            Log.Line($"[CWP 自救] {character.Name}：{text}", success ? Color.LightGreen : Color.Orange);
            if (!success) { Log.Line($"[CWP 自救] {character.Name}：{CallForHelp(character, breach.Door)}", Color.Orange); }
        }
    }
}
