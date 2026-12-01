using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 沉船、遺跡裡的移動. The one prefix on vanilla's go-to (<see cref="AIObjectiveGoTo.Act"/>), in this order:
    /// 1. on its way around an edge it was held up at (<see cref="LocalPath"/>): that first;
    /// 2. in a site (a wreck, ruin, beacon station, hostile or abandoned outpost…) with the goal outside it: first out of
    ///    it (<see cref="AIObjectiveLeaveSub"/> as a step of the go-to). Vanilla has no path from inside one sub to
    ///    another: escorts left in a wreck when the player went home stood still until their air ran out;
    /// 3. following someone in a site with no path (a hole without waypoints) or held up: along the way they went;
    /// 4. out in the water: the way home (<see cref="Trail"/>).
    /// </summary>
    internal static class Travel
    {
        /// <summary>&lt;Sites&gt;: getting around in wrecks, ruins, beacon stations and hostile outposts.</summary>
        internal static class Settings
        {
            /// <summary>Out of a site before going anywhere outside it.</summary>
            public static bool Leave = true;
            /// <summary>In a site, along the way the one being followed went when vanilla has no path or is held up.</summary>
            public static bool FollowTrail = true;
            /// <summary>Around an edge a swimming bot is held up at.</summary>
            public static bool Unsnag = true;
            /// <summary>The stuck detection also watches bots following someone there.</summary>
            public static bool WatchFollow = true;

            public static void Load(SectionReader r)
            {
                WatchFollow = r.Bool("watch", true);
                Leave = r.Bool("leave", true);
                FollowTrail = r.Bool("trail", true);
                Unsnag = r.Bool("unsnag", true);
            }
        }

        /// <summary>Vanilla finds the way to something in the water by itself this close to it (and the hull).</summary>
        private const float GapSeek = 450f;
        private const double LeaveRetry = 10.0;
        private const double NoWayGrace = 2.0;
        private const double TrailSpell = 12.0;
        private const double TrailPause = 4.0;
        private const double ProgressTime = 3.0;
        private const float ProgressStep = 40f;
        private const float TrailRange = 1200f;
        private const float ArriveRange = 60f;
        private const float WalkRise = 80f;
        private const double PressInterval = 1.5;

        private sealed class Exit
        {
            public AIObjectiveLeaveSub Leave;
            public double Retry;
        }

        private sealed class Chase
        {
            public double NoWaySince = double.NaN;
            public double Until;
            public double PauseUntil;
            public double NextScan;
            public int Index = -1;
            public float Best = float.MaxValue;
            public double LastProgress;
            public double NextPress;
            public bool Around;
            public bool Logged;
        }

        private static ConditionalWeakTable<AIObjectiveGoTo, Exit> exits = new ConditionalWeakTable<AIObjectiveGoTo, Exit>();
        private static readonly Dictionary<Character, Chase> chases = new Dictionary<Character, Chase>();
        private static int leaves, trails, doorsOpened;
        /// <summary>Out in the water: the sub each bot's current goal is in (null: in the water) and when that was.</summary>
        private static readonly Dictionary<Character, (Submarine To, double At)> goals = new Dictionary<Character, (Submarine, double)>();

        /// <summary>From <see cref="SelfRescue.NodePenaltyPostfix"/>: a bot in the water with its goal elsewhere doesn't go in there.</summary>
        internal static bool KeepsOutOf(Character bot, WayPoint node)
        {
            if (goals.Count == 0 || !Settings.Leave || node?.CurrentHull == null || bot.CurrentHull != null || !goals.TryGetValue(bot, out var goal) || Timing.TotalTime - goal.At > 1.0) { return false; }
            return WorldState.IsSite(node.Submarine) && node.Submarine != goal.To && (goal.To == null || !goal.To.IsConnectedTo(node.Submarine));
        }

        public static void Reset()
        {
            exits = new ConditionalWeakTable<AIObjectiveGoTo, Exit>();
            chases.Clear();
            goals.Clear();
            chasing.Clear();
            locks.Clear();
            gathering.Clear();
            LocalPath.Reset();
            shutSaid.Clear();
            leaves = trails = doorsOpened = 0;
        }

        public static string Summary() => $"沉船、遺跡裡的移動：先離開再去 {leaves} 次｜沿走過的路跟上 {trails} 次（開門 {doorsOpened}）｜{LocalPath.Summary()}";

        public static bool GoToActPrefix(AIObjectiveGoTo __instance, float deltaTime)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority) { return true; }
                var bot = __instance.character;
                if (bot == null || !bot.IsBot || bot.IsIncapacitated || !Config.IsManagedBot(bot)) { return true; }
                if (LocalPath.Steer(bot, deltaTime)) { return false; }
                // Fire, gas, traps, turrets, pressure ahead: stops at the edge (not while getting out of one).
                if (__instance.SourceObjective is not AIObjectiveEscort { Avoiding: true } && Hazards.HoldsBack(__instance, bot)) { return false; }
                if (bot.CurrentHull != null && WorldState.IsSite(bot.Submarine))
                {
                    if (Settings.Leave && LeaveFirst(__instance, bot)) { return false; }
                    return !(Settings.FollowTrail && FollowInside(__instance, bot, deltaTime));
                }
                // Not through a wreck or ruin its goal isn't in (vanilla's way "home" led back in through the next hatch).
                if (bot.CurrentHull == null)
                {
                    goals[bot] = (__instance.Target?.Submarine, Timing.TotalTime);
                    if (Settings.FollowTrail && FollowOutside(__instance, bot, deltaTime)) { return false; }
                }
                return Trail.GoToAct(__instance, bot, deltaTime);
            }
            catch (Exception e)
            {
                Patches.Log("Travel.GoToAct", e);
                return true;
            }
        }

        // ---------------------------------------------------------------- out of a site

        /// <summary>The goal is outside the site the bot is in, too far for vanilla to find by itself.</summary>
        private static bool Outside(AIObjectiveGoTo goTo, Character bot)
        {
            var target = goTo.Target;
            if (goTo.Abandon || target == null || target is Gap || !WorldState.IsSite(bot.Submarine)) { return false; }
            var to = target is Character c ? (c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine : target.Submarine;
            if (to == bot.Submarine || (to != null && bot.Submarine.IsConnectedTo(to))) { return false; }
            if (to == null && Vector2.DistanceSquared(target.WorldPosition, bot.WorldPosition) < GapSeek * GapSeek) { return false; }
            // Not into the water without a suit: find safety and the gear come first.
            return bot.IsImmuneToPressure || HumanAIController.HasDivingSuit(bot, 0f, requireOxygenTank: false);
        }

        private static bool LeaveFirst(AIObjectiveGoTo goTo, Character bot)
        {
            if (!Outside(goTo, bot)) { return false; }
            var exit = exits.GetOrCreateValue(goTo);
            double now = Timing.TotalTime;
            if (exit.Leave != null && !goTo.SubObjectives.Contains(exit.Leave)) { exit.Leave = null; }
            if (exit.Leave != null || now < exit.Retry || goTo.SubObjectives.Any()) { return false; }
            var site = bot.Submarine;
            string where = goTo.Target is Character c ? c.Name : goTo.Target is Hull h ? Storage.HullName(h) : "目的地";
            goTo.TryAddSubObjective(ref exit.Leave,
                () => new AIObjectiveLeaveSub(bot, goTo.objectiveManager, () => goTo.Target?.WorldPosition ?? bot.WorldPosition,
                    () => Trail.EntryInto(bot, site), $"要去的{where}不在{site.Info?.Name ?? "這裡"}", () => Outside(goTo, bot)),
                onCompleted: () => goTo.RemoveSubObjective(ref exit.Leave),
                onAbandon: () =>
                {
                    goTo.RemoveSubObjective(ref exit.Leave);
                    exit.Retry = Timing.TotalTime + LeaveRetry;
                });
            leaves++;
            return exit.Leave != null;
        }

        /// <summary>
        /// Postfix of AIObjectiveGoTo.SeekGaps. A follow takes the nearest opening of any sub that lies towards the one it
        /// follows: out of a wreck with our sub beyond it, that is the opening it just came out of, back in and out again
        /// for minutes. From the water only openings of the sub the goal is in (or docked to it).
        /// </summary>
        public static void SeekGapsPostfix(AIObjectiveGoTo __instance)
        {
            try
            {
                var gap = __instance.TargetGap;
                var bot = __instance.character;
                if (gap?.Submarine == null || !Settings.Leave || !Config.Enabled || !Config.IsAuthority || bot == null || bot.CurrentHull != null || !Config.IsManagedBot(bot)) { return; }
                var to = __instance.Target?.Submarine;
                if (gap.Submarine != to && (to == null || !to.IsConnectedTo(gap.Submarine))) { __instance.TargetGap = null; }
            }
            catch (Exception e) { Patches.Log("Travel.SeekGaps", e); }
        }

        // ---------------------------------------------------------------- airlocks

        private const double AirlockWait = 25.0;
        private const float AirlockClear = 400f;

        private sealed class Lock
        {
            public double Since;
            public double NextPress;
            public double Retry;
            public bool Logged;
        }

        private static readonly Dictionary<Hull, Lock> locks = new Dictionary<Hull, Lock>();

        /// <summary>
        /// An airlock worked by its circuit: a room with a door to the sea that has a button and one inside that has none
        /// (it opens by itself once the outer one is shut, and shuts when that one opens).
        /// </summary>
        internal static bool Linked(Hull room, Character bot, out Door outer, out bool innerShut)
        {
            outer = null;
            innerShut = false;
            bool inner = false;
            foreach (var gap in room.ConnectedGaps)
            {
                var door = gap.ConnectedDoor;
                if (door == null || door.IsBroken) { continue; }
                if (!gap.IsRoomToRoom) { outer ??= door; }
                else if (!door.HasIntegratedButtons && DoorControl.FindButton(door, bot, room) == null)
                {
                    inner = true;
                    innerShut |= !door.IsOpen;
                }
            }
            return outer != null && inner;
        }

        /// <summary>The shut inner door of such an airlock (no button on either side).</summary>
        internal static Door InnerDoor(Hull room, Character bot) =>
            room.ConnectedGaps.Where(g => g.IsRoomToRoom).Select(g => g.ConnectedDoor)
                .FirstOrDefault(d => d != null && !d.IsBroken && !d.IsOpen && !d.HasIntegratedButtons && DoorControl.FindButton(d, bot, room) == null);

        private const double TogetherWait = 40.0;
        private static readonly Dictionary<Hull, double> gathering = new Dictionary<Hull, double>();

        /// <summary>
        /// On the way out through such an airlock: the outer door only once the others from in there are in it too (or
        /// after a while). Whoever opens it alone shuts the rest in.
        /// </summary>
        internal static bool WaitForOthers(Character bot, Hull room)
        {
            // Nobody waits for anybody with a body in tow: they may have seconds left.
            if (bot.SelectedCharacter?.IsIncapacitated == true) { return false; }
            if (!WorldState.IsSite(room.Submarine) || !Linked(room, bot, out var outer, out _) || outer.IsOpen) { return false; }
            double now = Timing.TotalTime;
            if (!Character.CharacterList.Any(c => c != bot && Config.IsManagedBot(c) && !c.IsDead && !c.IsIncapacitated && c.Submarine == room.Submarine && c.CurrentHull != null && c.CurrentHull != room &&
                AIObjectiveLeaveSub.IsHeadingOut(c)))
            {
                gathering.Remove(room);
                return false;
            }
            if (!gathering.TryGetValue(room, out double since) || now - since > TogetherWait * 2)
            {
                gathering[room] = now;
                Escort.Log(bot, $"{Storage.HullName(room)}是連動的氣閘（外面的門一開，裡面的就關）→ 等其他人到齊再開", Color.LightBlue);
                return true;
            }
            return now - since < TogetherWait;
        }

        /// <summary>
        /// Out through such an airlock with someone still inside: the outer door has to be shut again for them. What to
        /// press (from out here), or null.
        /// </summary>
        internal static Item ShutBehind(Character bot, Hull room, out Door outer)
        {
            outer = null;
            if (room == null || !WorldState.IsSite(room.Submarine) || !Linked(room, bot, out outer, out _) || !outer.IsOpen) { return null; }
            if (!Character.CharacterList.Any(c => c != bot && !c.IsDead && c.IsHuman && c.IsOnPlayerTeam && c.Submarine == room.Submarine && c.CurrentHull != null)) { return null; }
            var door = outer;
            return outer.Item.GetConnectedComponents<Controller>(recursive: true, connectionFilter: c => c.Name is "toggle" or "set_state")
                .Where(b => b.HasAccess(bot) && b.Item.IsInteractable(bot) && Hull.FindHull(b.Item.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.DistanceSquared(b.Item.WorldPosition, door.Item.WorldPosition) < 500f * 500f)
                .OrderBy(b => Vector2.DistanceSquared(b.Item.WorldPosition, bot.WorldPosition)).FirstOrDefault()?.Item;
        }

        /// <summary>
        /// Following someone through an airlock that works by its circuit: the inner door has no button and only opens
        /// once the outer one is shut. With no way on from here, such a door shut and the one to the sea open: presses the
        /// outer one shut (not on anyone still in it or on the way in), then waits for the inner one. False: not that.
        /// </summary>
        private static bool CycleAirlock(AIObjectiveGoTo goTo, Character bot, Character lead, float deltaTime)
        {
            var room = bot.CurrentHull;
            if (room == null || lead.CurrentHull == room) { return false; }
            double now = Timing.TotalTime;
            locks.TryGetValue(room, out var state);
            if (state != null && now < state.Retry) { return false; }
            if (!Linked(room, bot, out var outer, out bool innerShut)) { return false; }
            bool waiting = innerShut;
            if (!waiting)
            {
                locks.Remove(room);
                return false;
            }
            if (state == null)
            {
                if (locks.Count > 32) { locks.Clear(); }
                locks[room] = state = new Lock { Since = now };
            }
            if (!outer.IsOpen)
            {
                // Shut: the circuit does the rest (pumps it out first).
                if (now - state.Since > AirlockWait)
                {
                    state.Retry = now + AirlockWait;
                    state.Since = now + AirlockWait;
                    state.Logged = false;
                    return false;
                }
                bot.AIController.SteeringManager.Reset();
                return true;
            }
            state.Since = now;
            // The others first, and nobody in the doorway.
            if (Character.CharacterList.Any(c => c != bot && !c.Removed && !c.IsDead && c.IsOnPlayerTeam && c.CurrentHull != room && c.CurrentHull == null &&
                Vector2.DistanceSquared(c.WorldPosition, outer.Item.WorldPosition) < AirlockClear * AirlockClear)) { return false; }
            var button = DoorControl.FindButton(outer, bot, room);
            if (button == null) { return false; }
            if (!state.Logged)
            {
                state.Logged = true;
                Escort.Log(bot, $"{Storage.HullName(room)}是連動的氣閘（裡面的門沒有按鈕）→ 關上 {outer.Item.Name}，等裡面的門打開", Color.LightBlue);
            }
            if (bot.CanInteractWith(button, checkLinked: false))
            {
                bot.AIController.SteeringManager.Reset();
                if (now >= state.NextPress)
                {
                    state.NextPress = now + PressInterval;
                    if (Doorways.Press(button, bot)) { doorsOpened++; }
                }
                return true;
            }
            Vector2 to = button.WorldPosition - bot.WorldPosition;
            if (!bot.AnimController.InWater) { to.Y = 0f; }
            if (to.LengthSquared() < 1f) { return false; }
            bot.AIController.SteeringManager.Reset();
            bot.AIController.SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to));
            return true;
        }

        // ---------------------------------------------------------------- following in a site

        /// <summary>Held up following someone in a site: along the way they went for a while (from the stuck detection).</summary>
        internal static bool TakeTrail(Character bot, Character lead)
        {
            if (!Settings.FollowTrail || bot.CurrentHull == null || lead.Submarine != bot.Submarine || !WorldState.IsSite(bot.Submarine) || !Trail.HasRoute(lead)) { return false; }
            var s = Of(bot);
            double now = Timing.TotalTime;
            if (now < s.PauseUntil) { return false; }
            Begin(s, now);
            return true;
        }

        private static Chase Of(Character bot)
        {
            if (!chases.TryGetValue(bot, out var s))
            {
                if (chases.Count > 64) { chases.Clear(); }
                chases[bot] = s = new Chase();
            }
            return s;
        }

        private static void Begin(Chase s, double now)
        {
            s.Until = now + TrailSpell;
            s.LastProgress = now;
            s.Best = float.MaxValue;
            s.Index = -1;
            s.NextScan = 0.0;
            s.Around = false;
        }

        private static void Pause(Character bot, Chase s, double now, double seconds)
        {
            s.Until = 0.0;
            s.PauseUntil = now + seconds;
            s.NoWaySince = double.NaN;
            (bot.AIController as HumanAIController)?.PathSteering?.ResetPath();
        }

        /// <summary>
        /// Whether to steer instead of vanilla: once vanilla has had no way for a moment, for a spell at a time; in
        /// between it gets to look for one again.
        /// </summary>
        private static bool TakesOver(Character bot, Chase s, double now, bool noWay)
        {
            if (now < s.Until) { return true; }
            if (s.Until > 0.0) { Pause(bot, s, now, TrailPause); }
            if (now < s.PauseUntil) { return false; }
            if (!noWay)
            {
                s.NoWaySince = double.NaN;
                return false;
            }
            if (double.IsNaN(s.NoWaySince)) { s.NoWaySince = now; }
            if (now - s.NoWaySince < NoWayGrace) { return false; }
            Begin(s, now);
            s.Logged = false;
            return true;
        }

        private static bool LeavesSite(SteeringPath path, Character bot)
        {
            if (path == null || path.Finished || path.Unreachable) { return false; }
            bool ruin = bot.Submarine?.Info?.IsRuin == true;
            for (int i = Math.Max(path.CurrentIndex, 0); i < path.Nodes.Count; i++)
            {
                // Between a ruin's modules some are in no room.
                if (path.Nodes[i].Submarine != bot.Submarine || (!ruin && path.Nodes[i].CurrentHull == null)) { return true; }
            }
            return false;
        }

        /// <summary>Vanilla's way there is fine up to this many times the straight line, plus a bit.</summary>
        private const float DetourFactor = 3f;
        private const float DetourExtra = 1500f;

        private static bool NoGoodWay(Character bot, Character lead)
        {
            var path = (bot.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            if (path == null || path.Unreachable) { return true; }
            return path.CurrentIndex >= 0 && FarRound(bot, lead.WorldPosition, out _);
        }

        /// <summary>The way vanilla has from here is far longer than the straight line there. False as well when it has none.</summary>
        internal static bool FarRound(Character bot, Vector2 target, out float limit)
        {
            limit = Vector2.Distance(bot.WorldPosition, target) * DetourFactor + DetourExtra;
            var path = (bot.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            if (path == null || path.Finished || path.Unreachable) { return false; }
            Vector2 at = bot.WorldPosition;
            float length = 0f;
            for (int i = Math.Max(path.CurrentIndex, 0); i < path.Nodes.Count && length <= limit; i++)
            {
                length += Vector2.Distance(at, path.Nodes[i].WorldPosition);
                at = path.Nodes[i].WorldPosition;
            }
            return length > limit;
        }

        /// <summary>Steers along the route of the one being followed; false: vanilla's path (or nothing) will do.</summary>
        private static bool FollowInside(AIObjectiveGoTo goTo, Character bot, float deltaTime)
        {
            if (!goTo.IsFollowOrder || goTo.Target is not Character lead || lead == bot || bot.AIController is not HumanAIController ai) { return false; }
            double now = Timing.TotalTime;
            var s = Of(bot);
            if (goTo.IsCloseEnough || bot.SelectedCharacter != null || lead.Submarine != bot.Submarine)
            {
                s.NoWaySince = double.NaN;
                s.Until = 0.0;
                return false;
            }
            // Vanilla's way out of here and round to another way in counts as none: with a door welded shut between them
            // a whole team swam off like that and got stuck outside, with cutters on them.
            bool noWay = ai.PathSteering?.CurrentPath?.Unreachable == true || (LeavesSite(ai.PathSteering?.CurrentPath, bot) && FarRound(bot, lead.WorldPosition, out _));
            if ((noWay || now < s.Until) && CycleAirlock(goTo, bot, lead, deltaTime)) { return true; }
            if (!TakesOver(bot, s, now, noWay) || !Trail.HasRoute(lead)) { return false; }
            if (!Trail.Ahead(bot, lead, ref s.Index, ref s.NextScan, TrailRange, ArriveRange, out Vector2 goal, out Vector2 beyond))
            {
                // Nothing of it in sight: perhaps just around a corner.
                if (bot.AnimController.InWater && Trail.Nearest(bot, lead, 600f) is Vector2 near && LocalPath.Plan(bot, near) != null) { return true; }
                Pause(bot, s, now, TrailPause * 2);
                return false;
            }
            if (Hazards.HoldsBack(goTo, bot, goal))
            {
                s.LastProgress = now;
                return true;
            }
            Vector2 to = goal - bot.WorldPosition;
            bool swims = bot.AnimController.InWater;
            // On dry floors only along them: ladders and stairs are vanilla's.
            if (!swims && Math.Abs(to.Y) > WalkRise)
            {
                Pause(bot, s, now, TrailPause);
                return false;
            }
            if (to.Length() < ArriveRange && beyond != goal && OpenAhead(bot, s, beyond, deltaTime, now)) { return true; }
            float distance = to.Length();
            if (distance < s.Best - ProgressStep)
            {
                s.Best = distance;
                s.LastProgress = now;
            }
            else if (now - s.LastProgress > ProgressTime)
            {
                if (!s.Around && LocalPath.Plan(bot, distance < ArriveRange ? beyond : goal) != null)
                {
                    s.Around = true;
                    s.LastProgress = now;
                    s.Best = float.MaxValue;
                    return true;
                }
                Pause(bot, s, now, TrailPause * 2);
                return false;
            }
            if (!s.Logged)
            {
                s.Logged = true;
                trails++;
                Escort.Log(bot, $"在{Storage.HullName(bot.CurrentHull)}沒有路線到 {lead.Name} → 沿他走過的路跟上", Color.LightBlue);
            }
            bot.ReleaseSecondaryItem();
            if (!swims) { to = new Vector2(to.X, 0f); }
            ai.SteeringManager.Reset();
            if (to.LengthSquared() > 1f) { ai.SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to)); }
            return true;
        }

        /// <summary>
        /// Out in the water, following someone who is out of sight or has gone into a wreck or ruin: along the way they
        /// swam, in through the opening they took (vanilla's way round led to one with a wall across it).
        /// </summary>
        private static bool FollowOutside(AIObjectiveGoTo goTo, Character bot, float deltaTime)
        {
            if (!goTo.IsFollowOrder || goTo.Target is not Character lead || lead == bot || goTo.IsCloseEnough || bot.SelectedCharacter != null) { return false; }
            var hull = lead.CurrentHull ?? lead.AnimController?.CurrentHull;
            if (hull != null && !WorldState.IsSite(hull.Submarine)) { return false; }
            if (hull == null && (Vector2.DistanceSquared(bot.WorldPosition, lead.WorldPosition) < 300f * 300f || Trail.InSight(bot, lead))) { return false; }
            // Gone in somewhere: vanilla knows doors; only where it has no way, or one all the way round.
            if (hull != null && !TakesOver(bot, Of(bot), Timing.TotalTime, NoGoodWay(bot, lead))) { return false; }
            if (!Trail.SteerAfter(goTo, bot, lead, deltaTime, entering: hull != null)) { return false; }
            if (!chasing.TryGetValue(bot, out double said) || Timing.TotalTime - said > 60.0)
            {
                chasing[bot] = Timing.TotalTime;
                Escort.Log(bot, $"{(hull != null ? $"{lead.Name} 進了{hull.Submarine.Info?.Name}" : $"看不到 {lead.Name}（中間有岩壁或船殼）")} → 照他游過的路線跟過去", Color.LightBlue);
            }
            return true;
        }

        private static readonly Dictionary<Character, double> chasing = new Dictionary<Character, double>();

        private const float ShutRange = 300f;

        /// <summary>A welded or jammed door about on the line to that point (the line itself may hit the frame).</summary>
        private static Door ShutBetween(Character bot, Vector2 beyond)
        {
            Vector2 here = bot.WorldPosition;
            float direct = Vector2.Distance(here, beyond);
            return Door.DoorList.FirstOrDefault(d => d.Item.Submarine == bot.Submarine && !d.IsOpen && !d.IsBroken && (d.IsStuck || d.IsJammed) &&
                Vector2.DistanceSquared(d.Item.WorldPosition, here) < ShutRange * ShutRange &&
                Vector2.Distance(here, d.Item.WorldPosition) + Vector2.Distance(d.Item.WorldPosition, beyond) < direct * 1.1f + 60f);
        }

        /// <summary>
        /// Cut open by whoever has a cutter, unless a drier room would flood; the others wait. Nobody can: says why and
        /// waits there for the leader to open it or come back (vanilla's way out and round got the team stuck outside).
        /// </summary>
        private static bool CutAhead(Character bot, Chase s, Door door, double now)
        {
            if (bot.AIController is not HumanAIController ai) { return false; }
            bool cutting = SelfRescue.CutThrough(bot, ai, door, out string why);
            if (!cutting && !SelfRescue.OtherCutter(bot, door) && (!shutSaid.TryGetValue(door, out double said) || now - said > 60.0))
            {
                shutSaid[door] = now;
                Escort.Log(bot, $"{SelfRescue.Name(door)} 焊死或卡死了，{why} → 在門邊等 {Travel.LeaderName(bot)}", Color.Orange);
                Speech.Say(bot, Talk.Help, Topic.Escort, $"{door.Item.Name}打不開，{why}。能不能從你那邊打開，或回來帶路？", $"cwpdoorshut{door.Item.ID}", 60f);
            }
            s.LastProgress = now;
            s.Until = Math.Max(s.Until, now + TrailSpell);
            ai.SteeringManager.Reset();
            return true;
        }

        private static string LeaderName(Character bot) => Escort.Of(bot)?.Charge?.Name ?? "隊長";

        private static readonly Dictionary<Door, double> shutSaid = new Dictionary<Door, double>();

        /// <summary>
        /// A closed door between the bot and the point: goes to its button (or the door, if the buttons are on it) and
        /// opens it. False: no door there, or it can't be opened from here.
        /// </summary>
        private static bool OpenAhead(Character bot, Chase s, Vector2 beyond, float deltaTime, double now)
        {
            var body = Submarine.PickBody(bot.SimPosition, ConvertUnits.ToSimUnits(beyond - bot.Submarine.Position), collisionCategory: Physics.CollisionWall);
            var door = (body?.UserData as Item)?.GetComponent<Door>() ?? ShutBetween(bot, beyond);
            if (door == null || door.IsOpen || door.IsBroken) { return false; }
            if (door.IsStuck || door.IsJammed) { return CutAhead(bot, s, door, now); }
            var button = DoorControl.FindButton(door, bot, bot.CurrentHull);
            if (button == null) { return false; }
            if (bot.CanInteractWith(button, checkLinked: false))
            {
                bot.AIController.SteeringManager.Reset();
                if (now >= s.NextPress)
                {
                    s.NextPress = now + PressInterval;
                    s.LastProgress = now;
                    if (Doorways.Press(button, bot)) { doorsOpened++; }
                }
                return true;
            }
            Vector2 to = button.WorldPosition - bot.WorldPosition;
            if (!bot.AnimController.InWater)
            {
                if (Math.Abs(to.Y) > WalkRise * 2f) { return false; }
                to.Y = 0f;
            }
            if (to.LengthSquared() < 1f) { return false; }
            bot.AIController.SteeringManager.Reset();
            bot.AIController.SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to));
            return true;
        }
    }
}
