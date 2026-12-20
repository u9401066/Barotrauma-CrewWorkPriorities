using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Ways out left open are closed by somebody who is free.</summary>
    internal static partial class Doorways
    {
        /// <summary>A door or hatch between a room of ours and the sea.</summary>
        internal static bool IsWayOut(Door door) => door?.LinkedGap is Gap gap && !gap.IsRoomToRoom;

        /// <summary>Between a way out's room (an airlock, a docking hatch) and the rest of the sub.</summary>
        private static bool IsInnerDoor(Door door)
        {
            if (door?.LinkedGap is not Gap gap || !gap.IsRoomToRoom) { return false; }
            var hulls = gap.linkedTo.OfType<Hull>().ToList();
            return hulls.Count == 2 && Escort.IsExit(hulls[0]) != Escort.IsExit(hulls[1]);
        }

        /// <summary>A docking port in use: people walk through it, and the port works the door itself.</summary>
        private static bool IsDocked(Door door) => DockingPort.List.Any(p => p != null && p.Docked && (p.Door == door ||
            (p.Item.Submarine == door.Item.Submarine && Vector2.DistanceSquared(p.Item.WorldPosition, door.Item.WorldPosition) < 300f * 300f)));

        private static Hull Inside(Door door) => door.LinkedGap?.linkedTo.OfType<Hull>().OrderBy(h => Escort.IsExit(h) ? 1 : 0).FirstOrDefault();

        internal static string Label(Door door) => $"{Storage.HullName(Inside(door) ?? door.Item.CurrentHull)}的{door.Item.Name}#{door.Item.ID}";

        /// <summary>Doors to the sea standing open with nobody in them (the safety check lists them).</summary>
        internal static List<Door> OpenWaysOut() =>
            Door.DoorList.Where(d => d?.Item != null && !d.Item.Removed && WorldState.IsCrewSub(d.Item.Submarine) && IsWayOut(d) && !d.IsBroken && d.IsOpen && !IsDocked(d)).ToList();

        /// <summary>Broken ones can't be closed at all.</summary>
        internal static List<Door> BrokenWaysOut() =>
            Door.DoorList.Where(d => d?.Item != null && !d.Item.Removed && WorldState.IsCrewSub(d.Item.Submarine) && IsWayOut(d) && d.IsBroken && !IsDocked(d)).ToList();

        // ---------------------------------------------------------------- patrol

        private const double CloseNowTime = 60.0;
        private static double closeNowUntil;

        /// <summary>About to leave: open ways out are closed at once, at an outpost too (nobody walks in and out anymore).</summary>
        internal static void CloseNow(double now)
        {
            closeNowUntil = now + CloseNowTime;
            nextUpdate = 0;
        }

        public static void Update()
        {
            if (!Settings.Enabled || !Settings.Patrol || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return; }
            Follow(now);
            bool leaving = now < closeNowUntil;
            bool port = WorldState.Docked && (WorldState.AtOutpost || WorldState.AtHome) && !leaving;
            foreach (var door in Door.DoorList)
            {
                if (door?.Item == null || door.Item.Removed || jobs.ContainsKey(door)) { continue; }
                // 2.22.8 review (fire-doors-1): in board mode the door job's own closer is not "someone using the doorway", the
                // counterpart of jobs.ContainsKey above, so the intent stays stated and the delay does not start over.
                if (port || !ShouldClose(door, out bool urgent, DoorIntents.BoardDecides ? DoorIntents.HolderOf(door) : null))
                {
                    unusedSince.Remove(door);
                    continue;
                }
                if (!unusedSince.TryGetValue(door, out double since)) { unusedSince[door] = since = now; }
                if (now - since < (leaving ? 0f : urgent ? UrgentDelay : Settings.Delay) || (cooldown.TryGetValue(door, out double until) && now < until)) { continue; }
                // 2.22.8 (K2, §3.2): the board decides who goes; the patrol only states its want (Doorways.PatrolBoard.cs).
                if (DoorIntents.BoardDecides) { WantPatrolClose(door, urgent, now - since, now); }
                else { Send(door, urgent, now - since); }
            }
            if (DoorIntents.BoardDecides && !port) { WantCrewOpenedClosed(now); }
        }

        private static bool ShouldClose(Door door, out bool urgent) => WhyLeave(door, out urgent, null) == null;

        /// <summary>As <see cref="ShouldClose(Door, out bool)"/>, not counting <paramref name="closer"/> (the bot sent to close it).</summary>
        private static bool ShouldClose(Door door, out bool urgent, Character closer) => WhyLeave(door, out urgent, closer) == null;

        /// <summary>Why an open way out is left as it is (see the overload); null: it should be closed.</summary>
        internal static string WhyLeave(Door door, out bool urgent) => WhyLeave(door, out urgent, null);

        /// <summary>
        /// Why an open way out (or airlock door) is left as it is; null: it should be closed. Urgent: the sea runs into a
        /// room that isn't meant to be wet, or a hostile is out there. <paramref name="closer"/> (the bot holding the door job, or
        /// null) is not counted as someone in or coming through the doorway.
        /// </summary>
        internal static string WhyLeave(Door door, out bool urgent, Character closer)
        {
            urgent = false;
            if (!door.IsOpen) { return "關著"; }
            if (door.IsBroken || door.IsJammed || door.IsStuck) { return "壞了或卡死"; }
            if (!HomeScope.IsHome(door.Item.Submarine)) { return "不是我們的船"; }
            bool wayOut = IsWayOut(door);
            // Subs mark their docking hatches so that nobody shuts them on a docked sub; to the open sea that doesn't hold.
            if (door.BotsShouldKeepOpen && !wayOut) { return "設定成保持打開"; }
            if (!wayOut && !IsInnerDoor(door)) { return "一般的門"; }
            if (IsDocked(door)) { return "對接中"; }
            foreach (var c in Character.CharacterList)
            {
                if (!Counts(c) || c == closer) { continue; }
                if (InDoorway(door, c)) { return $"{c.Name} 在門口"; }
                if (!c.IsIncapacitated && Coming(door, c)) { return $"{c.Name} 正要通過"; }
            }
            if (!wayOut) { return null; }
            Vector2 at = door.Item.WorldPosition;
            float nearest = float.MaxValue;
            Character outside = null;
            foreach (var c in Character.CharacterList)
            {
                if (!Counts(c) || c.CurrentHull != null || c.Submarine != null) { continue; }
                float d = Vector2.Distance(c.WorldPosition, at);
                if (d >= nearest) { continue; }
                nearest = d;
                outside = c;
            }
            bool threat = Character.CharacterList.Any(c => HomeScope.HostileHere(c) && !c.IsIncapacitated && c.Enabled && c.CurrentHull == null &&
                Vector2.DistanceSquared(c.WorldPosition, at) < ThreatRange * ThreatRange);
            var room = Inside(door);
            urgent = threat || (room != null && !room.IsWetRoom && !Escort.IsExit(room));
            if (outside == null) { return null; }
            if (SealedFlooded(room)) { return $"過渡艙淹滿、內門關著，派人進去會讓水灌進來，等 {outside.Name} 回來再關"; }
            // They may be on their way back to this one; with a hostile about only whoever is right there counts.
            if (nearest < (threat ? RightThere : ReturnRange)) { return $"{outside.Name} 在外面 {nearest / 100f:0} 公尺，可能從這裡回來"; }
            return OpensFromOutside(door) ? null : $"{outside.Name} 在外面，這扇門從外面打不開";
        }

        /// <summary>A hatch or door worked by hand, or with a switch on the outside.</summary>
        private static bool OpensFromOutside(Door door)
        {
            if (door.HasIntegratedButtons) { return true; }
            var room = Inside(door);
            return door.Item.GetConnectedComponents<Controller>(recursive: true, connectionFilter: c => c.Name is "toggle" or "set_state")
                .Any(b => b?.Item != null && !b.Item.Removed && b.Item.CurrentHull == null && b.Item.ParentInventory == null && room != null);
        }

        private static void Send(Door door, bool urgent, double open)
        {
            float priority = urgent ? DoorControl.Priority : Settings.Priority;
            var bot = PickBot(door, priority);
            if (bot?.AIController is not HumanAIController ai) { return; }
            var job = new Job { Bot = bot, Urgent = urgent };
            var objective = new AIObjectiveDoor(bot, door, Inside(door), ai.ObjectiveManager,
                stillNeeded: () => Settings.Enabled && Settings.Patrol && door.IsOpen && (InUseBy(door, bot) || ShouldClose(door, out _)),
                priority: () => priority);
            ai.ObjectiveManager.AddObjective(objective);
            if (!ai.ObjectiveManager.Objectives.Contains(objective)) { return; }
            job.Objective = objective;
            jobs[door] = job;
            // R35 legacy doorboard // R36 kept doorboard 2.22.10 (2.22.8: with the board deciding doors, the patrol states an intent instead)
            RosterSweep.Claim(bot, ErrandSource.DoorPatrol, door.Item.ID, $"關門@{Label(door)}", "Doorways", WorkClass.Upkeep, Inside(door), objective,
                held: () => jobs.TryGetValue(door, out var j) && j == job, lapse: () => job.Lapsed = true);
            string why = urgent ? "（外面有敵人或海水會灌進來）" : "";
            Log.Line($"[CWP 艙門] {Label(door)} 開著 {open:0} 秒沒人用{why} → {bot.Name} 去關", urgent ? Color.Orange : Color.LightBlue);
            Speech.Say(bot, urgent ? Talk.Report : Talk.Chatter, Topic.Doors, $"{Storage.HullName(Inside(door))}的{door.Item.Name}沒關，我去關上。", $"cwphatch{door.Item.ID}", 60f);
        }

        /// <summary>The bot on its way to close it is the only one at the door.</summary>
        private static bool InUseBy(Door door, Character bot) =>
            !Character.CharacterList.Any(c => c != bot && Counts(c) && (InDoorway(door, c) || (!c.IsIncapacitated && Coming(door, c))));

        private static void Follow(double now)
        {
            foreach (var (door, job) in jobs.ToList())
            {
                if (door.Item.Removed || door.IsClosed)
                {
                    jobs.Remove(door);
                    unusedSince.Remove(door);
                    if (!door.Item.Removed)
                    {
                        closed++;
                        Log.Line($"[CWP 艙門] {job.Bot.Name} 關好了 {Label(door)}", Color.LightGreen);
                    }
                    continue;
                }
                bool alive = !job.Objective.Abandon && job.Bot.IsBot && WorldState.IsAvailable(job.Bot) &&
                    job.Bot.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Contains(job.Objective);
                if (alive && !job.Lapsed) { continue; }
                bool needed = ShouldClose(door, out _);
                job.Objective.Abandon = true;
                jobs.Remove(door);
                unusedSince.Remove(door);
                if (!needed) { continue; }
                failed++;
                cooldown[door] = now + FailCooldown;
                Log.Line($"[CWP 艙門] {job.Bot.Name} 沒關成 {Label(door)}（{job.Objective.Failure ?? (job.Lapsed ? "一直在做別的，租約逾時" : "被別的事打斷")}）→ {FailCooldown:0} 秒後再看", Color.Orange);
            }
        }

        /// <summary>The nearest managed bot doing nothing that ranks higher; climbing counts double.</summary>
        private static Character PickBot(Door door, float priority)
        {
            Character best = null;
            float bestScore = PatrolRange;
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, priority, Inside(door) ?? door.Item.CurrentHull, FreeFlags.MainSub,
                FreeClaims.FireTeam | FreeClaims.Post | FreeClaims.Rescuer | FreeClaims.Breach | FreeClaims.Refueling);
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                // 2.21: the common part through the roster, the door's room as the site.
                bool legacy = WorldState.IsAvailable(c) && !Escort.HasActiveOrders(ai.ObjectiveManager) && !FireFighting.IsAssigned(c) && !Gunnery.HoldsPost(c) &&
                    !OutsideRescue.IsRescuer(c) && !SelfRescue.IsBreaching(c) && !ReactorFuel.IsRefueling(c) && !(current != null && current.Priority >= priority);
                if (!RosterSweep.Free(c, need, "Doorways.PickBot", legacy)) { continue; }
                if (c.CurrentHull == null || !HomeScope.IsHome(c.Submarine) || c.LockHands || Casualty.IsWounded(c)) { continue; }
                if (jobs.Values.Any(j => j.Bot == c)) { continue; }
                Vector2 d = door.Item.WorldPosition - c.WorldPosition;
                float score = Math.Abs(d.X) + Math.Abs(d.Y) * 2f;
                if (score >= bestScore) { continue; }
                bestScore = score;
                best = c;
            }
            return best;
        }
    }
}
