// contract 2.22.3 C0 (SPEC-2.22.3 §4.6, §8.3); written by K3. Called by LiveCheck's group "撤離" (DevTest.LiveCheck.cs,
// integrator). Smoke and edge checks on this round's real state, read-only, only failures print: the evacuation episodes
// against their plans and the real path, the pressure door jobs against a recount from the character list, no held-open door
// with a close job, and the evacuating bots' Life lease or run. Nothing to check (no flood): the group counts as 沒對象.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "撤離" (2.22.3, K3).</summary>
    internal static partial class DevTest
    {
        /// <summary>An episode younger than this (s) may not have its lease or run yet (granted at the board's next tick).</summary>
        private const double EvacSettle = 3.0;
        /// <summary>Seconds by which vanilla's walk may exceed the destination's crew-known clock (the run's own walk and vanilla's differ a little).</summary>
        private const float EvacArriveSlack = 5f;

        /// <summary>The group "撤離": every EvacDue bot's plan and route, the pressure door jobs' recount, no held-open door with a close job, the Life lease (§8.3).</summary>
        private static void EvacSmoke()
        {
            double now = Timing.TotalTime;
            foreach (var e in SuitRun.Evacuations())
            {
                var bot = e.Bot;
                if (bot == null || bot.Removed || bot.IsDead) { continue; }
                // 1. A destination, or why there is none (a player's order or a risky way keep the old rules: nothing to plan).
                Check($"撤離：{bot.Name} 有去處或記下沒有去處的原因", e.Ordered || e.Risky || e.Dest != null || !string.IsNullOrEmpty(e.NoDest), Storage.HullName(e.Room));
                if (e.Dest == null || e.Ordered || e.Risky) { continue; }
                // 2. Reachable by the real path when vanilla's route is known. Review (pressure-9): the old lateness check read the
                // plan's own number (always true); now an independent read when a good destination was found: by vanilla's
                // route, the destination doesn't turn deadly before the bot gets there, and the route crosses no room that is
                // deadly now (the room it is in excepted: it has to leave that anyway).
                bool exact = true;
                float seconds = bot.CurrentHull == e.Dest ? 0f : HullChart.Seconds(bot, e.Dest, running: true, out exact);
                bool reachable = !float.IsInfinity(seconds) && !float.IsNaN(seconds);
                if (exact) { Check($"撤離：{bot.Name} 走得到 {Storage.HullName(e.Dest)}", reachable, $"{seconds:0.0} 秒"); }
                if (string.IsNullOrEmpty(e.NoDest) && exact && reachable)
                {
                    float deadly = SuitRun.Lethal(e.Dest);
                    Check($"撤離：{bot.Name} 到 {Storage.HullName(e.Dest)} 之前那裡不會先變成致命水壓", float.IsInfinity(deadly) || deadly + EvacArriveSlack >= seconds,
                        $"走 {seconds:0} 秒、那裡 {deadly:0} 秒後致命");
                }
                if (string.IsNullOrEmpty(e.NoDest) && bot.CurrentHull != e.Dest && PathCache.Find(bot, e.Dest.ID, running: true, out _, out _) is PathCache.Route route && !route.Unreachable)
                {
                    var crushing = route.Hulls.Select(Leases.HullOf).FirstOrDefault(h => h != null && h != bot.CurrentHull && SuitRun.Lethal(h) <= 0f);
                    Check($"撤離：{bot.Name} 去 {Storage.HullName(e.Dest)} 的路不經過已經致命的房間", crushing == null, crushing != null ? Storage.HullName(crushing) : "");
                }
                // 5. Sent (no order): its pinned suit trip carries a Life stake, or it is on its way with the run's objective.
                if (!e.Started || now - e.Since < EvacSettle || !SuitRun.Evacuating(bot)) { continue; }
                Check($"撤離：{bot.Name} 有人命層的潛水裝租約或正在走", LifeLease(bot) || RunObjective(bot), Storage.HullName(bot.CurrentHull));
            }
            foreach (var job in PressureDoors.JobDoors())
            {
                if (job.Door?.Item == null || job.Door.Item.Removed || !job.Door.IsOpen || job.Lease == null || !job.Lease.Live) { continue; }
                // 3. A recount from the character list: nobody unprotected in its compartment, no player near the door.
                var inside = Character.CharacterList.FirstOrDefault(c => c != null && !c.Removed && !c.IsDead && c.IsHuman && !c.IsProtectedFromPressure && !c.IsImmuneToPressure &&
                    c.CurrentHull != null && job.Rooms.Contains(c.CurrentHull) && (Sides.IsCrew(c) || Patients.FriendlyNpcHuman(c)));
                Check($"關門保乾：{Doorways.Label(job.Door)} 關的時候那一區沒有人", inside == null, inside?.Name ?? "");
                var player = Character.CharacterList.FirstOrDefault(c => c != null && !c.Removed && !c.IsDead && c.IsPlayer &&
                    Vector2.Distance(c.WorldPosition, job.Door.Item.WorldPosition) < PressureDoors.PlayerRadius);
                Check($"關門保乾：{Doorways.Label(job.Door)} 關的時候門邊沒有玩家", player == null, player?.Name ?? "");
            }
            // 4. A door held open (someone's way out, a player) has no close job, DoorControl's or the board's.
            foreach (var door in PressureDoors.HeldDoors(EvacSettle))
            {
                if (door?.Item == null || door.Item.Removed) { continue; }
                bool board = Leases.Holder(PressureDoors.JobKey(door)) is BoardLease lease && lease.Live;
                Check($"撤離：保持開著的 {Doorways.Label(door)} 沒有人去關", !DoorControl.Assigned(door) && !board, board ? "工作板的關門工作" : "DoorControl 的關門工作");
            }
            // 6. Recheck r3a-1/r4a-3: a door handed to the flood rule after its doorway wait is closed or has the flood rule's job.
            // Recheck r5a-3: only once the rule would have taken it (water high enough, a free bot) for EvacSettle s; "not yet" is
            // the module's own log line, not a failure.
            foreach (var door in PressureDoors.UnclosedReleased(EvacSettle))
            {
                Check($"撤離：{Doorways.Label(door)} 等門口超過 {PressureDoors.DoorwayWait:0} 秒後有人去關", false, "隔艙規則該關、也有空的 bot，卻沒派人");
            }
            // 7. Recheck r4a-2: no closer of a pressure close job stands at the button waiting for the doorway longer than DoorwayWait.
            foreach (var job in PressureDoors.JobDoors())
            {
                var closer = job.Lease?.Objective?.GetSubObjectivesRecursive(includingSelf: true).OfType<AIObjectiveCloseDoor>().FirstOrDefault();
                if (closer == null || double.IsNaN(closer.WaitingSince) || job.Door?.Item == null || !job.Door.IsOpen) { continue; }
                Check($"關門保乾：{Doorways.Label(job.Door)} 去關的人在開關旁等不超過 {PressureDoors.DoorwayWait:0} 秒",
                    now - closer.WaitingSince <= PressureDoors.DoorwayWait + EvacSettle, $"{job.Lease.Bot?.Name}：{closer.WaitingFor}");
            }
        }

        /// <summary>The bot holds its suit trip's lease and the feed's offer for it states a Life stake.</summary>
        private static bool LifeLease(Character bot)
        {
            if (!Leases.All(bot).Any(l => l.Kind == WorkKind.SuitUp)) { return false; }
            return WorkFeed.TryGet(new WorkKey(WorkKind.SuitUp, bot.ID), out var entry) && entry.Offer.Stake.Explicit && entry.Offer.Stake.Layer == Layer.Life;
        }

        /// <summary>The run's objective is in the bot's list and alive: a diving gear search or the wait in a room.</summary>
        private static bool RunObjective(Character bot) =>
            bot.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives
                .SelectMany(o => o.GetSubObjectivesRecursive(includingSelf: true))
                .Any(o => (o is AIObjectiveFindDivingGear || o is AIObjectiveAirPocket) && !o.IsCompleted && !o.Abandon);
    }
}
