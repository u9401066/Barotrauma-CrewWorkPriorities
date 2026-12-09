using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A bot radioing that a door won't open: someone on the other side opens it, or cuts it open.</summary>
    internal static partial class BuddyAid
    {
        private const double RequestLife = 120.0;
        /// <summary>A stuck crewmate this far from the door has found another way.</summary>
        internal const float StuckRange = 600f;
        private static readonly Dictionary<Character, Job> doorJobs = new Dictionary<Character, Job>();
        private static readonly Dictionary<Character, (Door Door, double Time)> requests = new Dictionary<Character, (Door, double)>();
        private static readonly Dictionary<Character, double> doorCooldown = new Dictionary<Character, double>();

        /// <summary>Stuck outside the air runs out; stuck inside is an inconvenience.</summary>
        private static float DoorPriority(Character stuck) => stuck.CurrentHull == null ? Priority : Config.TopPriority - 0.5f;

        public static void RequestDoor(Character stuck, Door door)
        {
            if (!Settings.Enabled || !Settings.Doors || doorJobs.ContainsKey(stuck)) { return; }
            requests[stuck] = (door, Timing.TotalTime);
        }

        private static void PruneDoors(double now)
        {
            foreach (var pair in doorJobs.ToList())
            {
                var stuck = pair.Key;
                var job = pair.Value;
                if (Running(job, now)) { continue; }
                doorJobs.Remove(stuck);
                var open = job.Objective as AIObjectiveOpenDoor;
                var door = open?.Door ?? (job.Objective as AIObjectiveBreach)?.Door;
                bool ended = job.Objective.Abandon || job.Objective.IsCompleted;
                job.Objective.Abandon = true;
                if (door == null || stuck.Removed || stuck.IsDead) { continue; }
                if (door.CanBeTraversed)
                {
                    SelfRescue.Unblock(stuck);
                    if (open != null) { DebugConsole.NewMessage($"[CWP 互助] {job.Helper.Name} 幫 {stuck.Name} 打開了 {SelfRescue.Name(door)}", Color.LightGreen); }
                    continue;
                }
                if (!ended)
                {
                    // Pulled away (an order, something more urgent): another crewmate takes over.
                    requests[stuck] = (door, now);
                    doorCooldown[stuck] = now + ReassignDelay;
                    DebugConsole.NewMessage($"[CWP 互助] {job.Helper.Name} 被更急的事拉走或無法行動 → 換人幫 {stuck.Name} 開 {SelfRescue.Name(door)}", Color.LightBlue);
                    continue;
                }
                doorCooldown[stuck] = now + FailCooldown;
                if (open != null && open.Moot) { continue; }
                // The button did nothing (interlock, broken wiring): cut it open from this side.
                if (open != null && open.PressFailed && StartCut(job.Helper, stuck, door, open.HelpPriority)) { continue; }
                if (open != null) { DebugConsole.NewMessage($"[CWP 互助] {job.Helper.Name} 沒能幫 {stuck.Name} 打開 {SelfRescue.Name(door)}{(open.PressFailed ? "（按開關沒反應，也沒辦法切開）" : "")}", Color.Orange); }
            }
        }

        private static bool StartCut(Character helper, Character stuck, Door door, float priority)
        {
            if (!SelfRescue.Settings.CutDoors || !helper.IsBot || !WorldState.IsAvailable(helper) || helper.AIController is not HumanAIController ai) { return false; }
            // Same rule as cutting for oneself: no dry room flooded, unless the crewmate outside runs out of air.
            bool urgent = SelfRescue.OutOfAir(stuck);
            if (!SelfRescue.CanCut(door, helper, urgent)) { return false; }
            var cutter = SelfRescue.FindCutter(helper, fetch: true);
            if (cutter == null) { return false; }
            var breach = new AIObjectiveBreach(helper, ai.ObjectiveManager, cutter, door) { Helping = stuck, HelpPriority = priority, Urgent = urgent };
            ai.ObjectiveManager.AddObjective(breach);
            doorJobs[stuck] = new Job { Helper = helper, Objective = breach, LastCurrent = Timing.TotalTime };
            Claim(doorJobs, stuck, $"切門@{stuck.Name}");
            Speech.Say(helper, Talk.Report, Topic.Buddy, $"{door.Item.Name}按了沒反應，我用{cutter.Item.Name}切開它，之後要修！", "cwpbuddycut", 60f);
            DebugConsole.NewMessage($"[CWP 互助] {SelfRescue.Name(door)} 按開關沒反應 → {helper.Name} 用 {cutter.Item.Name} 幫 {stuck.Name} 切開", Color.LightBlue);
            return true;
        }

        internal static void BreachDone(Character helper, Character stuck, bool success, string text)
        {
            if (success) { SelfRescue.Unblock(stuck); }
            else { doorCooldown[stuck] = Timing.TotalTime + FailCooldown; }
            DebugConsole.NewMessage($"[CWP 互助] {helper.Name} 幫 {stuck.Name}：{text}", success ? Color.LightGreen : Color.Orange);
        }

        /// <summary>The room on the other side of the door from the stuck crewmate (outside: the room behind it).</summary>
        private static Hull FarSide(Door door, Character stuck)
        {
            var hulls = door.LinkedGap?.linkedTo.OfType<Hull>().ToList();
            if (hulls == null || hulls.Count == 0) { return null; }
            var side = hulls.Count == 1 ? hulls[0] : hulls
                .Where(h => h != stuck.CurrentHull)
                .OrderByDescending(h => Vector2.DistanceSquared(h.WorldPosition, stuck.WorldPosition))
                .FirstOrDefault();
            return side == stuck.CurrentHull ? null : side;
        }
    }
}
