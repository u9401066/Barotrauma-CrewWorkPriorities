// 2.22.1 P1 home loop: invariants I9 and I10 (SPEC §10), once a second and read-only (registered in Outcomes.Invariants.cs
// by the base). The runner prints each key once per round; the keys carry the stay, so each stay can report again.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The home loop's invariants: I9 (no idle bot while the home backlog has work) and I10 (a watch aboard while docked).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// I9 在家不閒 (SPEC §10): docked and not resting, a managed bot free by the roster's test for more than 60 s while
        /// the home backlog has work it may do (not the watch, not tethered, the station gate allowing). One line per bot
        /// per stay. Its cases are the managed bots looked at while docked.
        /// </summary>
        private sealed class HomeIdleMonitor : InvariantMonitor
        {
            /// <summary>Seconds a bot may stand idle-like at home while a home job it could take waits.</summary>
            private const double IdleLimit = 60.0;

            /// <summary>"I9".</summary>
            public override string Id => "I9";

            /// <summary>"在家不閒".</summary>
            public override string Words => "在家不閒";

            /// <summary>Each managed bot idle-like for <see cref="IdleLimit"/> s while an open home job it may take waits (HomeJobs.OpenFor).</summary>
            public override int Check(double now, List<Violation> into)
            {
                if (HomeLoop.Mode != HomeMode.Docked || HomeLoop.Resting || HomeBacklog.Total() <= 0) { return 0; }
                int looked = 0;
                foreach (var bot in Roster.Bots)
                {
                    looked++;
                    if (SubWatch.IsWatch(bot) || Leases.TetherOf(bot) != null || Leases.Of(bot) != null) { continue; }
                    double since = HomeLoop.IdleSince(bot);
                    if (double.IsNaN(since) || now - since < IdleLimit) { continue; }
                    var job = HomeJobs.OpenFor(bot);
                    if (job == null) { continue; }
                    into.Add(new Violation(Id, $"I9:{bot.ID}:{HomeLoop.StayNumber}",
                        $"I9 {bot.Name} 在家閒了 {now - since:0} 秒，「{job.Offer.Label}」（{HomeTasks.Label(HomeTasks.Of(job.Offer.Key))}）還沒人做", job.Offer.Class,
                        HomeJobs.MechanismOf(job.Offer.Key)));
                }
                return looked;
            }
        }

        /// <summary>
        /// I10 留船值班 (SPEC §10): docked past settle with the watch switch on and at least two managed bots, nobody aboard
        /// holds the Keep lease (or the warden's tether) for more than 30 s. One line per stay. Its case is the stay while a
        /// watch is wanted.
        /// </summary>
        private sealed class SubWatchMonitor : InvariantMonitor
        {
            /// <summary>Seconds a wanted watch may be missing aboard (the walk from the station at round start included).</summary>
            private const double MissingLimit = 30.0;

            /// <summary>"I10".</summary>
            public override string Id => "I10";

            /// <summary>"留船值班".</summary>
            public override string Words => "留船值班";

            /// <summary>The wanted watch missing aboard for <see cref="MissingLimit"/> s (SubWatch.MissingSince), with who holds it if anyone.</summary>
            public override int Check(double now, List<Violation> into)
            {
                if (!SubWatch.Wanted) { return 0; }
                double since = SubWatch.MissingSince;
                if (!double.IsNaN(since) && now - since >= MissingLimit)
                {
                    var holder = SubWatch.Watcher;
                    string who = holder == null ? "沒有人拿值班" : $"{holder.Name} 拿了值班但不在船上";
                    into.Add(new Violation(Id, $"I10:{HomeLoop.StayNumber}",
                        $"I10 停靠 {now - since:0} 秒沒有人在船上值班（{who}；能做事的 bot {SubWatch.Fit} 個）", WorkClass.Station, Audit.Mechanism.HomePort));
                }
                return 1;
            }
        }
    }
}
