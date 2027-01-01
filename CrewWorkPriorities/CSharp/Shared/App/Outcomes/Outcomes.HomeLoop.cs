// 2.22.1 P1 home loop: invariants I9 and I10 (SPEC §10), once a second and read-only (registered in Outcomes.Invariants.cs
// by the base). The runner prints each key once per round; the keys carry the stay, so each stay can report again.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The home loop's invariants: I9 (no idle bot while the home backlog has work) and I10 (a watch aboard while docked).</summary>
    internal static partial class Outcomes
    {
        /// <summary>I9 counts only consecutive samples with an actionable vacancy overlapping this idle period.</summary>
        internal static double AvailableSince(double idle, double now, bool consecutive, double previous) =>
            consecutive && idle <= previous ? previous : now;

        /// <summary>
        /// I9 在家不閒 (SPEC §10): docked and not resting, a managed bot free by the roster's test for more than 60 s while
        /// the home backlog has work it may do (not the watch, not tethered, the station gate allowing). One line per bot
        /// per stay. Its cases are the managed bots looked at while docked.
        /// </summary>
        private sealed class HomeIdleMonitor : InvariantMonitor
        {
            /// <summary>Seconds a bot may stand idle-like at home while a home job it could take waits.</summary>
            private const double IdleLimit = 60.0;
            // One monitor instance belongs to one crew for a round. A blocked or staffed sample breaks the overlap.
            private readonly Dictionary<ushort, (int Sample, double Since)> waiting = new Dictionary<ushort, (int, double)>();
            private int sample;

            /// <summary>"I9".</summary>
            public override string Id => "I9";

            /// <summary>"在家不閒".</summary>
            public override string Words => "在家不閒";

            /// <summary>Each managed bot idle-like for <see cref="IdleLimit"/> s while an open home job it may take waits (HomeJobs.OpenFor).</summary>
            public override int Check(double now, List<Violation> into)
            {
                sample++;
                if (HomeLoop.Mode != HomeMode.Docked || HomeLoop.Resting || HomeBacklog.Total() <= 0) { waiting.Clear(); return 0; }
                int looked = 0;
                foreach (var bot in Roster.Bots)
                {
                    looked++;
                    if (Leases.TetherOf(bot) != null || Leases.Of(bot) != null) { continue; }
                    double since = HomeLoop.IdleSince(bot);
                    if (double.IsNaN(since)) { continue; }
                    var job = HomeJobs.OpenFor(bot);
                    if (job == null) { continue; }
                    bool open = waiting.TryGetValue(bot.ID, out var previous) && previous.Sample == sample - 1;
                    since = AvailableSince(since, now, open, previous.Since);
                    waiting[bot.ID] = (sample, since);
                    if (now - since < IdleLimit) { continue; }
                    into.Add(new Violation(Id, $"I9:{bot.ID}:{HomeLoop.StayNumber}",
                        $"I9 {bot.Name} 在家閒了 {now - since:0} 秒，「{job.Offer.Label}」（{HomeTasks.Label(HomeTasks.Of(job.Offer.Key))}）還沒人做", job.Offer.Class,
                        HomeJobs.MechanismOf(job.Offer.Key)));
                }
                return looked;
            }
        }

        /// <summary>
        /// I10 留船值班 (SPEC §10): docked at home past settle with the ship's watch wanted, nobody aboard holds the Keep lease for more
        /// than 30 s. One line per stay. Its case is the stay while a watch is wanted.
        /// </summary>
        private sealed class SubWatchMonitor : InvariantMonitor
        {
            /// <summary>Seconds a wanted watch may be missing aboard (the walk from the station at round start included).</summary>
            private const double MissingLimit = 30.0;

            /// <summary>"I10".</summary>
            public override string Id => "I10";

            /// <summary>"留船值班".</summary>
            public override string Words => "留船值班";

            /// <summary>The wanted watch missing aboard for <see cref="MissingLimit"/> s (ShipWatch.MissingSince), with who holds it if anyone.</summary>
            public override int Check(double now, List<Violation> into)
            {
                if (!ShipWatch.Wanted || HomeLoop.Stay is not (HomeMode.Docked or HomeMode.Busy)) { return 0; }
                double since = ShipWatch.MissingSince;
                if (!double.IsNaN(since) && now - since >= MissingLimit)
                {
                    var holder = ShipWatch.Watcher;
                    string who = holder == null ? "沒有人拿值班" : $"{holder.Name} 拿了值班但不在船上";
                    into.Add(new Violation(Id, $"I10:{HomeLoop.StayNumber}",
                        $"I10 停靠 {now - since:0} 秒沒有人在船上值班（{who}；能做事的 bot {ShipWatch.Fit} 個）", WorkClass.Station, Audit.Mechanism.Clearing));
                }
                return 1;
            }
        }
    }
}
