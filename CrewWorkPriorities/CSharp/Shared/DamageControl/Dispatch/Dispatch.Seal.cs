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
        private static Dictionary<BoardLease, SealRun> sealRuns => Mine.sealRuns;
        /// <summary>The breaches out of reach from inside that need somebody this second (reused).</summary>
        private static List<Gap> heldGaps => Mine.heldGaps;
        /// <summary>The breaches with a Seal offer this second (焊補 self-check a).</summary>
        private static HashSet<Gap> sealOffered => Mine.sealOffered;
        /// <summary>W3 this round: welders zeroed; Seal runs sent outside; Seal runs that threw foam.</summary>
        private static ref int weldersZeroed => ref Mine.weldersZeroed;
        private static ref int sealOutside => ref Mine.sealOutside;
        private static ref int sealFoam => ref Mine.sealFoam;
        /// <summary>焊補 self-checks this round: (a) breach-seconds with no Seal offer while weldboard decides; (c) stalls not ended Stalled.</summary>
        private static ref int sealUnoffered => ref Mine.sealUnoffered;
        private static ref int sealStallMissed => ref Mine.sealStallMissed;
        /// <summary>The last breach (a) or lease (c) that failed its check, in words ("" none).</summary>
        private static ref string sealUnofferedLast => ref Mine.sealUnofferedLast;
        private static ref string sealStallLast => ref Mine.sealStallLast;

        /// <summary>W3 (RESULT welders_zeroed): Seal leases this round that ended with the holder's welding tool dry and the breach open.</summary>
        internal static int WeldersZeroed => weldersZeroed;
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
                WeldReach.Method.Foam => SealFoam(gap),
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
            return new Actuation
            {
                Label = FixLeaksId,
                GoesOut = true,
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
                    // Review reactor-power-8: a board end (OnStop runs before the actuator abandons it) is not a failed trip.
                    WeldReach.BoardTripReleased(l.Bot, o);
                },
            };
        }

        /// <summary>
        /// The foam grenade (WeldReach.MakeFoam): done when its one breach is closed; one for a cluster goes on to the next breach
        /// there and is called off when welders sealed most of it. The objective completes itself once armed.
        /// </summary>
        private static Actuation SealFoam(Gap gap)
        {
            AIObjectiveFoamGrenade run = null;
            return new Actuation
            {
                Label = FixLeaksId,
                Make = (l, m) =>
                {
                    run = WeldReach.MakeFoam(l.Bot, gap, m);
                    if (run != null)
                    {
                        sealFoam++;
                        NoteSeal(l, gap, WeldReach.Method.Foam, run);
                    }
                    return run;
                },
                Done = l => run?.Single == true && (gap.Removed || gap.Open <= 0f),
                Abort = l => FoamGrenades.Thinned(run) ? "附近的破洞差不多補好了" : null,
                OnStop = (l, o) => WeldReach.FoamStopped(gap, o),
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
            double now = GameClock.Now;
            bool open = !gap.Removed && gap.Open > 0f;
            if (open && run.Method != WeldReach.Method.Foam && WeldReach.FuelOut(bot))
            {
                weldersZeroed++;
                if (WeldReach.OnBoard) { FailMemory.Note(bot, lease.Key, EndCause.WeldDry, now, "焊料用完"); }
                Log.Detail(LogArea.Damage, $"[CWP 焊補] {bot.Name}：焊槍燃料用完，破洞 G{gap.ID} 還開著 → 先補燃料（{Cooldowns.WeldDry:0} 秒內不再派這個洞）");
            }
            // A grenade he couldn't get at (locked cabinet, no path) says nothing about his weld: FoamGrenades.nextTry keeps
            // everybody off grenades for a while, and he may weld this breach at once.
            if (run.Method == WeldReach.Method.Foam && lease.EndCause is EndCause.Failed or EndCause.Unreachable) { FailMemory.Note(bot, lease.Key, EndCause.Handed, now); }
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
        /// A seal job: its hands spread over its breaches in reach from inside, one key per gap and hand. 2.22.8 (K4, W1,
        /// &lt;BoardFixes weldboard&gt; deciding): at least one offer per breach. Those out of reach: <see cref="PublishHeld"/>.
        /// </summary>
        private static void PublishSeal(Job job, int aboard, Weights w)
        {
            var gaps = (job.Gaps ?? DamageControl.KnownBreaches).Where(g => !g.Removed && g.Open > 0f && !WeldReach.Holds(g)).ToList();
            if (gaps.Count == 0) { return; }
            int hands = Math.Min(job.Hands, gaps.Count * WorkKey.FamilySlots);
            if (WeldReach.OnBoard) { hands = Math.Max(hands, gaps.Count); }
            for (int i = 0; i < hands; i++)
            {
                int onGap = (hands - (i % gaps.Count) + gaps.Count - 1) / gaps.Count;
                OfferSeal(gaps[i % gaps.Count], i / gaps.Count, onGap, job, aboard, w);
            }
        }

        /// <summary>
        /// The breaches out of reach from inside, one offer and one hand each, whatever hands the seal guard gave their rooms (it
        /// gives none for them) and with or without the alarm: a verdict keeps every welder away, so somebody has to be asked for
        /// the other way. In calm those with no way now (they wait for their water, the ship is under way) aren't offered (under the
        /// alarm: blocked, with the reason), and one nobody can take is no crisis (<see cref="QuietLetter"/>).
        /// </summary>
        private static void PublishHeld(Weights w)
        {
            WeldReach.HeldBreaches(heldGaps, alarm: On);
            if (heldGaps.Count == 0) { return; }
            int aboard = Aboard();
            foreach (var gap in heldGaps)
            {
                if (PlayersCount && PlayerAt(gap)) { sealOffered.Add(gap); }
                else { OfferHeld(gap, aboard, w); }
            }
        }

        /// <summary>Without the alarm a breach nobody can go out for is a quiet dead letter: named once, no crisis (null: a loud one).</summary>
        internal static string QuietLetter(WorkKey key) => !On && key.Kind == WorkKind.DamageDuty ? "損管" : null;

        /// <summary>A player is welding this breach: he is the one hand it needs.</summary>
        private static bool PlayerAt(Gap gap)
        {
            foreach (var c in Character.CharacterList)
            {
                if (PlayerWatch.IsHuman(c) && PlayerWatch.WeldingGap(c) == gap) { return true; }
            }
            return false;
        }

        /// <summary>One breach out of reach from inside, as a job of its own with the breach's own clock.</summary>
        private static void OfferHeld(Gap gap, int aboard, Weights w)
        {
            var site = gap.linkedTo.OfType<Hull>().FirstOrDefault();
            string room = Awareness.RoomName(site);
            var job = new Job
            {
                Kind = DamageControl.MeantDry(site) ? DamageControl.ThreatKind.Pool : DamageControl.ThreatKind.Buoyancy,
                Clock = DamageControl.BreachClock(gap), Hull = site, Gaps = new List<Gap> { gap }, Text = $"{room}的破洞（裡面焊不到）",
            };
            OfferSeal(gap, 0, 1, job, aboard, w);
        }

        /// <summary>
        /// One seal offer. §4.2 (APPROX): a sink or crush clock threatens everyone aboard, a room-only flood the people in its
        /// rooms; this gap's share of the inflow, split over its hands (<paramref name="onGap"/>). 2.22.2 review fix: a pool whose
        /// clock is the hull's (it sinks the sub before it fills) is a sink clock too.
        /// </summary>
        private static void OfferSeal(Gap gap, int hand, int onGap, Job job, int aboard, Weights w)
        {
            var site = gap.linkedTo.OfType<Hull>().FirstOrDefault();
            float lives = (job.Kind == DamageControl.ThreatKind.Pool && !HullBinds(job.Clock) ? DamageControl.PeopleInPool(site) : aboard * w.ShipLossShareSink) * DamageControl.GapShare(gap) / Math.Max(1, onGap);
            float d = gap.Open * WeldSeconds;
            var stake = new Stake(Layer.Ship, lives, w.LifeQ, d, uses: new StockUse(new StockId(StockKind.WeldFuel), d));
            Offer(SealKey(gap, hand), job, gap, site, $"損管：封破洞@{Awareness.RoomName(site)}", stake, true);
            sealOffered.Add(gap);
        }

        /// <summary>
        /// A leased sealing that is no longer published but isn't over: the trip outside until the welder is home (the breach is
        /// closed by then; an offer that lapsed would let go of him out there), a grenade on its way to the rest of a cluster, and
        /// what was begun under the alarm once it is off. It is offered on, so the lease lives.
        /// </summary>
        private static bool Unfinished(BoardDuty d)
        {
            if (d.Target is not Gap gap || d.Job.Duty != Duty.Seal) { return false; }
            if (!WeldReach.TripUnderWay(gap) && !WeldReach.BoardFoamBusy(gap) && (BoardDecides || gap.Removed || gap.Open <= 0f)) { return false; }
            WorkFeed.Publish(d.Offer);
            return true;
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
    }
}
