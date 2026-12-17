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
                // 2. Reachable by the real path when vanilla's route is known, and out of its own room before that turns deadly
                // (unless none was: then the reason is recorded and the best room taken).
                bool exact = true;
                float seconds = bot.CurrentHull == e.Dest ? 0f : HullChart.Seconds(bot, e.Dest, running: true, out exact);
                if (exact) { Check($"撤離：{bot.Name} 走得到 {Storage.HullName(e.Dest)}", !float.IsInfinity(seconds) && !float.IsNaN(seconds), $"{seconds:0.0} 秒"); }
                if (string.IsNullOrEmpty(e.NoDest)) { Check($"撤離：{bot.Name} 去 {Storage.HullName(e.Dest)} 的路上不會晚出 {Storage.HullName(e.Room)}", e.DestLate <= SuitRun.StartGrace, $"晚 {e.DestLate:0.0} 秒"); }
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
