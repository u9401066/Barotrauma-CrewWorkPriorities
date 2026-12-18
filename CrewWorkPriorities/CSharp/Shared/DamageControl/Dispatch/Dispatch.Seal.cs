// 2.22.8 K4 (SPEC-2.22.8 §3.9 W1–W3, §10.1–§10.3, A-8.10; <BoardFixes weldboard>). The Seal grant runs the method the
// appraisal chose for its bot (WeldReach.BoardMethod; fixed per lease): vanilla's AIObjectiveFixLeak from inside, the outside
// trip (AIObjectiveOutsideWeld: no measure and no done on the gap's closure, it turns back by itself and is done once home; a
// done on closure would leave the welder out there) or a foam grenade (AIObjectiveFoamGrenade, done when armed). W2: the inside
// weld's stall rule is WeldWatch's (15 s, MinStep 0.5 %), its stall reason "焊不動" with the tool and fuel check
// (Actuator.Watch). W3: a Seal lease that ended with its holder's welding tool dry (A-8.10) and the breach still open counts as
// "焊料用完" and keeps the bot off it for EndCause.WeldDry (60 s: the refill first). The round line gains
// "焊料用完 n；船外焊 o、泡沫 p" (RegressionLine). Self-checks (ARCHITECTURE 2.22.8 seal): 焊補 (a) SealUnoffered, (c) SealStallMissed.
// CWP102: no number in this file but 0, 1 and 0.5.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K4): the Seal grant's method, its end and its counts (W1–W3).</summary>
    internal static partial class Dispatch
    {
        /// <summary>One Seal run: its breach, its method and its objective (while its lease lives).</summary>
        private sealed class SealRun
        {
            /// <summary>The breach.</summary>
            public Gap Gap;
            /// <summary>How it is sealed (Beam: from inside).</summary>
            public WeldReach.Method Method;
            /// <summary>The objective made for it (null: not made yet).</summary>
            public AIObjective Objective;
        }

        /// <summary>The Seal runs by lease (forgotten at the lease's end).</summary>
        private static readonly Dictionary<BoardLease, SealRun> sealRuns = new Dictionary<BoardLease, SealRun>();
        /// <summary>The breaches with a Seal offer this second (焊補 self-check a).</summary>
        private static readonly HashSet<Gap> sealOffered = new HashSet<Gap>();
        /// <summary>W3 this round: welders zeroed; Seal runs sent outside; Seal runs that threw foam.</summary>
        private static int weldersZeroed, sealOutside, sealFoam;
        /// <summary>焊補 self-checks this round: (a) breach-seconds with no Seal offer while weldboard decides; (c) stalls not ended Stalled.</summary>
        private static int sealUnoffered, sealStallMissed;
        /// <summary>The last breach (a) or lease (c) that failed its check, in words ("" none).</summary>
        private static string sealUnofferedLast = "", sealStallLast = "";

        /// <summary>W3 (RESULT welders_zeroed): Seal leases this round that ended with the holder's welding tool dry and the breach open.</summary>
        internal static int WeldersZeroed => weldersZeroed;
        /// <summary>Seal runs this round sent outside (the round line's 船外焊).</summary>
        internal static int SealOutsideRuns => sealOutside;
        /// <summary>Seal runs this round that threw a foam grenade (the round line's 泡沫).</summary>
        internal static int SealFoamRuns => sealFoam;
        /// <summary>焊補 (a): seconds a known breach of a staffed seal job had no Seal offer while weldboard decided (0: the check holds).</summary>
        internal static int SealUnoffered => sealUnoffered;
        /// <summary>焊補 (a): the last breach without a Seal offer, in words ("" none).</summary>
        internal static string SealUnofferedLast => sealUnofferedLast;
        /// <summary>焊補 (c): inside-weld Seal leases with no progress on site past their StallAfter that ended other than Stalled (0: the check holds).</summary>
        internal static int SealStallMissed => sealStallMissed;
        /// <summary>焊補 (c): the last such lease, in words ("" none).</summary>
        internal static string SealStallLast => sealStallLast;

        /// <summary>
        /// The Seal grant for <paramref name="gap"/>: with weldboard deciding, the method the appraisal chose for this bot (a
        /// breach with no verdict, or nothing that works any more: from inside, whose Abort then sees the verdict); else the
        /// 2.22.7 weld from inside.
        /// </summary>
        private static Actuation SealBy(BoardLease lease, Character bot, Gap gap)
        {
            if (!WeldReach.OnBoard) { return Seal(bot, gap); }
            var method = WeldReach.BoardMethod(bot, gap, out _, out _);
            return method switch
            {
                WeldReach.Method.Outside => SealOutside(bot, gap),
                WeldReach.Method.Foam => SealFoam(bot, gap),
                _ => Seal(bot, gap),
            };
        }

        /// <summary>Remembers the lease's run (its end reads it).</summary>
        private static void NoteSeal(BoardLease lease, Gap gap, WeldReach.Method method, AIObjective objective)
        {
            if (lease == null) { return; }
            sealRuns[lease] = new SealRun { Gap = gap, Method = method, Objective = objective };
        }

        /// <summary>
        /// The outside trip (WeldReach.MakeOutside: this class's one trip, its lines). No measure and no done on the gap's
        /// closure: the trip seals, turns back and is done once home (its own IsCompleted); a failure abandons it (Failed).
        /// </summary>
        private static Actuation SealOutside(Character bot, Gap gap)
        {
            sentTo[bot] = gap;
            return new Actuation
            {
                Label = FixLeaksId,
                Make = (l, m) =>
                {
                    var trip = WeldReach.MakeOutside(l.Bot, gap, m);
                    if (trip != null)
                    {
                        sealOutside++;
                        NoteSeal(l, gap, WeldReach.Method.Outside, trip);
                    }
                    return trip;
                },
                OnStop = (l, o) =>
                {
                    sentTo.Remove(l.Bot);
                    // Review reactor-power-8: a board end (OnStop runs before the actuator abandons it) is not a failed trip.
                    WeldReach.BoardTripReleased(l.Bot, o);
                },
            };
        }

        /// <summary>The foam grenade (WeldReach.MakeFoam): done when the breach is closed; the objective completes itself once armed.</summary>
        private static Actuation SealFoam(Character bot, Gap gap)
        {
            sentTo[bot] = gap;
            bool faster = WeldReach.Holds(gap);
            return new Actuation
            {
                Label = FixLeaksId,
                Make = (l, m) =>
                {
                    var grenade = WeldReach.MakeFoam(l.Bot, gap, m, faster);
                    if (grenade != null)
                    {
                        sealFoam++;
                        NoteSeal(l, gap, WeldReach.Method.Foam, grenade);
                    }
                    return grenade;
                },
                Done = l => gap.Removed || gap.Open <= 0f,
                OnStop = (l, o) =>
                {
                    sentTo.Remove(l.Bot);
                    WeldReach.FoamStopped(gap, o);
                },
            };
        }

        /// <summary>
        /// The duty's end (KindSpec.OnEnd of both DamageDuty specs; after the actuator's own end, so a note here overrides the
        /// lease cause's): a Seal run's W3 count and WeldDry note, its stall judged by WeldReach (a breach beyond the beam), and
        /// 焊補 self-check (c). Any other duty: nothing.
        /// </summary>
        private static void SealEnded(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease == null || !sealRuns.TryGetValue(lease, out var run)) { return; }
            sealRuns.Remove(lease);
            var bot = lease.Bot;
            var gap = run.Gap;
            if (bot == null || gap == null) { return; }
            double now = Timing.TotalTime;
            bool open = !gap.Removed && gap.Open > 0f;
            if (open && run.Method != WeldReach.Method.Foam && WeldReach.FuelOut(bot))
            {
                weldersZeroed++;
                if (WeldReach.OnBoard) { FailMemory.Note(bot, lease.Key, EndCause.WeldDry, now, "焊料用完"); }
                Log.Detail(LogArea.Damage, $"[CWP 焊補] {bot.Name}：焊槍燃料用完，破洞 G{gap.ID} 還開著 → 先補燃料（{Cooldowns.WeldDry:0} 秒內不再派這個洞）");
            }
            if (run.Method != WeldReach.Method.Beam || run.Objective is not AIObjectiveFixLeak fix) { return; }
            double still = Actuator.StillFor(lease, now, out var meant);
            var cause = lease.EndCause != EndCause.Unknown ? lease.EndCause : meant;
            if (cause == EndCause.Stalled && WeldReach.OnBoard) { WeldReach.LeasedStall(bot, fix); }
            // 焊補 (c): the stall rule ends a weld that makes no progress on site (one watch second of slack).
            if (WeldReach.OnBoard && open && cause != EndCause.Stalled && still > WeldWatch.Stall + 1.0)
            {
                sealStallMissed++;
                sealStallLast = $"{bot.Name} 焊 G{gap.ID} {still:0} 秒沒有進展，結束原因 {EndCauses.Words(cause)}";
            }
        }

        /// <summary>
        /// A seal job: its hands spread over its breaches in reach (an outside or foam verdict keeps the Errand), one key per gap
        /// and hand. 2.22.8 (K4, W1, &lt;BoardFixes weldboard&gt; deciding): every known breach, those judged out of reach from
        /// inside included (the appraisal chooses the method per bot), and at least one offer per breach.
        /// </summary>
        private static void PublishSeal(Job job, int aboard, Weights w)
        {
            bool every = WeldReach.OnBoard;
            var gaps = (job.Gaps ?? DamageControl.KnownBreaches).Where(g => !g.Removed && g.Open > 0f && (every || !WeldReach.Holds(g))).ToList();
            if (gaps.Count == 0) { return; }
            int hands = Math.Min(job.Hands, gaps.Count * WorkKey.FamilySlots);
            if (every) { hands = Math.Max(hands, gaps.Count); }
            for (int i = 0; i < hands; i++)
            {
                var gap = gaps[i % gaps.Count];
                int hand = i / gaps.Count;
                var site = gap.linkedTo.OfType<Hull>().FirstOrDefault();
                int onGap = (hands - (i % gaps.Count) + gaps.Count - 1) / gaps.Count;
                // §4.2 (APPROX): a sink or crush clock threatens everyone aboard, a room-only flood the people in its rooms; this gap's share of the inflow, split over its hands.
                // 2.22.2 review fix: a pool whose clock is the hull's (it sinks the sub before it fills) is a sink clock too.
                float lives = (job.Kind == DamageControl.ThreatKind.Pool && !HullBinds(job.Clock) ? DamageControl.PeopleInPool(site) : aboard * w.ShipLossShareSink) * DamageControl.GapShare(gap) / Math.Max(1, onGap);
                float d = gap.Open * WeldSeconds;
                var stake = new Stake(Layer.Ship, lives, w.LifeQ, d, uses: new StockUse(new StockId(StockKind.WeldFuel), d));
                Offer(SealKey(gap, hand), job, gap, site, $"損管：封破洞@{Awareness.RoomName(site)}", stake, true);
                sealOffered.Add(gap);
            }
        }

        /// <summary>
        /// 焊補 self-check (a), once a second after the publish (weldboard deciding): every open breach of a staffed seal job
        /// had a Seal offer. No allocation.
        /// </summary>
        private static void CheckSealOffers()
        {
            if (!WeldReach.OnBoard) { return; }
            foreach (var job in openJobs)
            {
                if (job.Duty != Duty.Seal || job.Hands <= 0) { continue; }
                foreach (var gap in job.Gaps ?? DamageControl.KnownBreaches)
                {
                    if (gap.Removed || gap.Open <= 0f || sealOffered.Contains(gap)) { continue; }
                    sealUnoffered++;
                    sealUnofferedLast = $"G{gap.ID}（{Awareness.RoomName(WeldReach.RoomOf(gap, null))}）";
                }
            }
        }

        /// <summary>The round line's seal part ("" when nothing happened): "焊料用完 n；船外焊 o、泡沫 p".</summary>
        private static string SealLine()
        {
            if (weldersZeroed == 0 && sealOutside == 0 && sealFoam == 0) { return ""; }
            return $"焊料用完 {weldersZeroed}；船外焊 {sealOutside}、泡沫 {sealFoam}";
        }

        /// <summary>Round start: the Seal runs and counts.</summary>
        private static void ResetSeal()
        {
            sealRuns.Clear();
            sealOffered.Clear();
            weldersZeroed = sealOutside = sealFoam = 0;
            sealUnoffered = sealStallMissed = 0;
            sealUnofferedLast = sealStallLast = "";
        }
    }
}
