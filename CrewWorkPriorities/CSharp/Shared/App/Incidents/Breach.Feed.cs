// contract 2.22.4 C0 (SPEC-2.22.4 §3.4, §4.3). Owner after fan-out: K3 (per hull, the signals of §3.4 to
// IncidentBook.ObserveHazard). Wired in C0: IncidentBook.Sources += Breach.Feed (App/Wiring.cs).
// 2.22.4 K3: written. Ref R16 (Map/Gap.cs GapList :15, Open :79, IsRoomToRoom :162; Map/Hull.cs WaterPercentage :378) and
// R41 (Map/Structure.cs SetDamage :1241: a section under the leak threshold has its gap removed :1270-1286, so a welded
// breach leaves Gap.GapList).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The breach incident's source (2.22.4 §3.4): every hull with a known open outer gap, once a second.</summary>
    internal static class Breach
    {
        /// <summary>Water share (%) under which a breached room counts as recovered (§3.4, APPROX A22).</summary>
        private const float RecoveredWater = 5f;
        /// <summary>Pixels from a known outer gap within which a leased welder outside counts as on site (about 3 m).</summary>
        private const float OutsideReach = 300f;
        /// <summary>
        /// 2.22.4 review (incidents-5): seconds an assigned or working breach keeps its hand after its seal lease ended (a
        /// seal lease is one gap: the next gap's lease is granted by the board's solve, a phase after the book reads).
        /// </summary>
        private const double LeaseGrace = 2.0;

        /// <summary>This second's hulls with a known open outer gap: the first such gap, how many, the soonest pool clock.</summary>
        private static readonly Dictionary<int, (Gap First, int Count, float Soonest)> known = new Dictionary<int, (Gap, int, float)>();
        /// <summary>This second's hulls with any open outer gap (the truth: Contained reads it).</summary>
        private static readonly HashSet<int> open = new HashSet<int>();
        /// <summary>This second's hulls to observe: the known breaches' and the live runs'.</summary>
        private static readonly List<int> keys = new List<int>();
        /// <summary>Scratch: the live breach runs.</summary>
        private static readonly List<(int Key, IncidentState State)> live = new List<(int, IncidentState)>();
        /// <summary>Game seconds each hull last had a seal lease on it (the lease gap between two gaps of one hull).</summary>
        private static readonly Dictionary<int, double> leasedAt = new Dictionary<int, double>();
        /// <summary>This second's hulls whose run had a hand (a lease, or one within the grace) at the read (the live check).</summary>
        private static readonly HashSet<int> handAtRead = new HashSet<int>();
        /// <summary>This second's hulls whose run retired at the read (a new run begins at the next read: the live check).</summary>
        private static readonly HashSet<int> retiredAtRead = new HashSet<int>();

        /// <summary>The hull being observed (set only around one ObserveHazard call), for the book's reason callbacks.</summary>
        private static int observing;
        /// <summary>The observed hull's lease (null: none).</summary>
        private static BoardLease observingLease;
        /// <summary>The observed hull's signals.</summary>
        private static HazardSignals observed;
        /// <summary>The book's begin reason (cached: no allocation per second).</summary>
        private static readonly Func<string> BeginsNow = () => known.TryGetValue(observing, out var k) ? $"外破口 {k.Count} 處" : "";
        /// <summary>The book's change reason (cached: no allocation per second).</summary>
        private static readonly Func<IncidentState, string> WhyNow = Why;

        /// <summary>The hull had a known open outer gap at the feed's last read (the live check compares with it, so a gap of this very second is not a failure).</summary>
        internal static bool KnownAtRead(int hullId) => known.ContainsKey(hullId);

        /// <summary>2.22.4 review (incidents-10): the hull's run had a hand at the feed's last read (a lease then, or within the lease gap's grace).</summary>
        internal static bool HandAtRead(int hullId) => handAtRead.Contains(hullId);

        /// <summary>2.22.4 review (incidents-10): the hull's run retired at the feed's last read (its next run begins at the next read).</summary>
        internal static bool RetiredAtRead(int hullId) => retiredAtRead.Contains(hullId);

        /// <summary>Round start: forgets this second's reads.</summary>
        internal static void Reset()
        {
            known.Clear();
            open.Clear();
            keys.Clear();
            live.Clear();
            leasedAt.Clear();
            handAtRead.Clear();
            retiredAtRead.Clear();
            observingLease = null;
        }

        /// <summary>
        /// Once a second (IncidentBook.Tick, only while &lt;IncidentFixes breach&gt; is on): each hull's breach signals to the
        /// book (§3.4), then its "nobody can get to it" line when that holds (§9).
        /// </summary>
        public static void Feed(double now)
        {
            if (!Fixes.IncidentBreach.On || !Config.IsAuthority || !Config.Enabled || Submarine.MainSub == null) { return; }
            Senses.SweepGaps();
            HazardIncidents.Read(now);
            ReadGaps();
            live.Clear();
            IncidentBook.Of(IncidentKind.Breach, live);
            foreach (var run in live)
            {
                if (!known.ContainsKey(run.Key)) { keys.Add(run.Key); }
            }
            string blocker = NoFuel() ? HazardIncidents.NoFuelWords() : null;
            foreach (int key in keys)
            {
                var hull = Leases.HullOf(key);
                if (hull == null)
                {
                    // The room is gone (a docking hull removed): not present, so it retires from the open states, and the
                    // contained and recovered ones run out their times.
                    IncidentBook.ObserveHazard(IncidentKind.Breach, key, "", new HazardSignals(false, false, false, false, true, null), now);
                    continue;
                }
                Observe(hull, now);
                if (known.TryGetValue(key, out var k)) { HazardIncidents.MaybeSay(IncidentKind.Breach, hull, k.First, blocker); }
            }
        }

        /// <summary>One pass over the gaps: each hull's open outer gaps (truth), the known ones and their soonest pool clock.</summary>
        private static void ReadGaps()
        {
            known.Clear();
            open.Clear();
            keys.Clear();
            handAtRead.Clear();
            retiredAtRead.Clear();
            foreach (var g in Gap.GapList)
            {
                if (g == null || g.Removed || g.Open <= 0f || g.IsRoomToRoom || g.ConnectedDoor != null || g.ConnectedWall == null) { continue; }
                if (!ShipFacts.IsBreach(g) || HazardIncidents.HullOf(g) is not Hull hull) { continue; }
                open.Add(hull.ID);
                Senses.GapOpen(g);
                if (!Awareness.Known(Awareness.Kind.Breach, g)) { continue; }
                float clock = DamageControl.BreachClock(g);
                if (known.TryGetValue(hull.ID, out var k)) { known[hull.ID] = (k.First, k.Count + 1, Math.Min(k.Soonest, clock)); }
                else
                {
                    known[hull.ID] = (g, 1, clock);
                    keys.Add(hull.ID);
                }
            }
        }

        /// <summary>One hull's signals to the book (§3.4).</summary>
        private static void Observe(Hull hull, double now)
        {
            bool present = known.TryGetValue(hull.ID, out var k);
            var lease = IncidentBook.LeaseOn(IncidentKind.Breach, hull);
            if (lease != null) { leasedAt[hull.ID] = now; }
            // A hull with more gaps: the welder's lease on the gap just sealed ended before the board granted the next one.
            var state = IncidentBook.State(IncidentKind.Breach, hull.ID);
            bool between = lease == null && present && (state == IncidentState.Assigned || state == IncidentState.Working)
                && leasedAt.TryGetValue(hull.ID, out double last) && now - last <= LeaseGrace;
            bool assigned = lease != null || between;
            bool onSite = lease != null ? OnSite(lease, hull, present ? k.First : null) : between && state == IncidentState.Working;
            if (assigned) { handAtRead.Add(hull.ID); }
            bool contained = !open.Contains(hull.ID);
            bool recovered = Awareness.Seen(hull) && Awareness.Water(hull) < RecoveredWater;
            string deferred = assigned || !present ? null : HazardIncidents.BreachDeferred(hull, k.Soonest);
            observing = hull.ID;
            observingLease = lease;
            observed = new HazardSignals(present, assigned, onSite, contained, recovered, deferred);
            IncidentBook.ObserveHazard(IncidentKind.Breach, hull.ID, Awareness.RoomName(hull), observed, now, WhyNow, BeginsNow);
            observingLease = null;
            if (IncidentBook.State(IncidentKind.Breach, hull.ID) == IncidentState.Retired)
            {
                retiredAtRead.Add(hull.ID);
                leasedAt.Remove(hull.ID);
            }
        }

        /// <summary>
        /// The leased welder is at the breach: the lease sweep found it at its site, it is in the hull, or it is outside within
        /// <see cref="OutsideReach"/> of a known outer gap of it (outer welding).
        /// </summary>
        private static bool OnSite(BoardLease lease, Hull hull, Gap gap)
        {
            var bot = lease.Bot;
            if (lease.State == LeaseState.Working || bot.CurrentHull == hull) { return true; }
            return bot.CurrentHull == null && gap != null && Vector2.DistanceSquared(bot.WorldPosition, gap.WorldPosition) <= OutsideReach * OutsideReach;
        }

        /// <summary>The ship's ledger counts no welding fuel aboard (§9 [why] "沒有焊槍燃料"; nothing counted: false).</summary>
        internal static bool NoFuel() => ShipLedger.TryStock(new StockId(StockKind.WeldFuel), out var level) && level.Amount <= 0f;

        /// <summary>Why the observed run changed into <paramref name="to"/> (the journal's reason; asked only on a change).</summary>
        private static string Why(IncidentState to)
        {
            switch (to)
            {
                case IncidentState.Assigned:
                    return observingLease?.Bot != null ? $"{observingLease.Kind} {observingLease.Bot.Name}" : "有租約";
                case IncidentState.Working:
                    return observingLease?.Bot != null ? $"{observingLease.Bot.Name} 到場" : "到場";
                case IncidentState.Unstaffed:
                    return "補洞的租約沒了";
                case IncidentState.Contained:
                    return "外破口都補好了";
                case IncidentState.Recovered:
                    return $"水退了（低於 {RecoveredWater:0}%）";
                case IncidentState.Closed:
                    return $"水退了 {IncidentRules.RecoveredFor:0} 秒";
                case IncidentState.Detected:
                    return "又破了";
                case IncidentState.Retired:
                    return observed.Present ? "又破了，另開一件" : observed.Contained ? "外破口補好了" : "沒人知道還有破口了";
                default:
                    return "";
            }
        }
    }
}
