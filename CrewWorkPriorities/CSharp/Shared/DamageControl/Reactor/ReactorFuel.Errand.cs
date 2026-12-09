using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.20.7's rod jobs on the work board (2.21.0): a swap or a rod put in beside is registered as an Errand lease (source
    /// 28) while the board keeps the 2.20 claims, so the board sees who is on it; its expiry ends the job as its own timeout
    /// does. The job and its picker stay 2.20.7's. Also D3: a fuel trip that can't wait isn't deferred by damage control.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>The Errand source id of reactor rod jobs (WorkKey.Sub; IMPL WP4's list).</summary>
        private const int ErrandSource = 28;

        /// <summary>Registers a rod job as an Errand lease (claims on): a Ship task with the rod's seconds as its clock, so no mind declines it.</summary>
        private static void RegisterErrand(Watch watch, Job job)
        {
            WorkBoard.Guard(WorkKind.Errand, () =>
            {
                var hull = watch.Item.CurrentHull;
                var objective = job.Objective;
                var bot = job.Bot;
                var manager = ManagerOf(bot);
                float clock = SafeNow(watch, out _);
                if (float.IsInfinity(clock)) { clock = Settings.Lead; }
                var offer = new WorkOffer(new WorkKey(WorkKind.Errand, watch.Item.ID, ErrandSource), $"{objective.What}{watch.Item.Name}", "燃料管理",
                    LeaseRules.ClassValue(WorkClass.Ship), clock, hull?.ID ?? 0, WorkClass.Ship, WorkNeeds.BothHands);
                var need = new FreeNeed(WorkKind.Errand, WorkClass.Ship, float.NaN, hull, FreeFlags.Aboard | FreeFlags.BothHands, FreeClaims.None);
                var verdict = Leases.Request(bot, offer, need, "2.20.7 的換燃料棒", objective, () => Executor.Alive(manager, objective), out var lease, out _,
                    ended: (l, end, why) =>
                    {
                        if (end == LeaseEnd.Expired && jobs.TryGetValue(watch.Item, out var running) && running == job) { running.LeaseWhy = why; }
                    });
                if (verdict != AdmitVerdict.Refuse) { job.Lease = lease; }
            }, null);
        }

        /// <summary>The rod job ended: its Errand lease goes.</summary>
        private static void EndErrand(Job job, string why)
        {
            var lease = job.Lease;
            job.Lease = null;
            if (lease == null) { return; }
            WorkBoard.Guard(WorkKind.Errand, () =>
            {
                if (Leases.Holder(lease.Key) == lease) { Leases.Release(lease, LeaseEnd.Released, why); }
            }, null);
        }

        /// <summary>
        /// D3 (with the fixes): damage control doesn't defer this bot's fuel trip: it is a warden, or the reactor of its rod
        /// job would run out (safe seconds) before its walk there plus the margin.
        /// </summary>
        internal static bool FuelUrgent(Character c)
        {
            if (c == null || !Fixes) { return false; }
            if (IsWarden(c)) { return true; }
            foreach (var pair in jobs)
            {
                if (pair.Value.Bot != c || !watches.TryGetValue(pair.Key, out var watch)) { continue; }
                var hull = watch.Item.CurrentHull;
                if (hull == null) { continue; }
                return SafeNow(watch, out _) < HullChart.Seconds(c, hull) + Settings.Margin;
            }
            return false;
        }

        /// <summary>The reactor's safe seconds now (the critical rod's), worked out on the spot; +infinity when nothing burns.</summary>
        private static float SafeNow(Watch watch, out float expected) =>
            CriticalNow(watch, null, out expected, out float safe) == null ? float.PositiveInfinity : safe;

        /// <summary>The reading of the reactor now and its critical rod (null: none), with its expected and safe seconds; <paramref name="rods"/> gets the rods in the reading's order.</summary>
        private static Item CriticalNow(Watch watch, List<Item> rods, out float expected, out float safe)
        {
            rods ??= new List<Item>();
            var reading = ReadingOf(watch, rods);
            int i = FuelClock.Critical(reading, Needed(watch), out expected, out safe);
            return i >= 0 ? rods[i] : null;
        }

        /// <summary>The reactor's reading now on plain values (FuelClock); <paramref name="rods"/> gets its rods in the same order.</summary>
        private static FuelReading ReadingOf(Watch watch, List<Item> rods)
        {
            var container = watch.Container;
            rods.Clear();
            rods.AddRange(Rods(container));
            var values = new FuelRod[rods.Count];
            for (int i = 0; i < values.Length; i++)
            {
                var r = rods[i];
                values[i] = new FuelRod(r.ID, Math.Max(0f, r.Condition), r.MaxCondition, Heat(container, r));
            }
            return new FuelReading(Consumption(watch.Reactor), watch.Reactor.FissionRate, PlannedLoad(watch), AutoOf(watch), Burning(watch), values);
        }
    }
}
