// contract 2.22.4 C0 (SPEC-2.22.4 §3.4, §4.3). Owner after fan-out: K3 (per hull, the signals of §3.4 to
// IncidentBook.ObserveHazard). Wired in C0: IncidentBook.Sources += Fire.Feed (App/Wiring.cs).
// 2.22.4 K3: written. Ref R16 (Map/Hull.cs FireSources :466, OxygenPercentage :380) and R41 (Map/Hull.cs AddFireSource
// :736: a DummyFireSource goes to FakeFireSources, never FireSources, so FireSources holds only real fires).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The fire incident's source (2.22.4 §3.4): every hull with a known fire, once a second.</summary>
    internal static class Fire
    {
        /// <summary>Seconds without a flame before a burnt room can count as recovered (§3.4, APPROX A22).</summary>
        private const double NoFireFor = 30.0;
        /// <summary>Oxygen share (%) at which a burnt room's air counts as back (§3.4: hull oxygen ≥ 0.5, APPROX A22).</summary>
        private const float RecoveredOxygen = 50f;

        /// <summary>This second's hulls with a known fire at home (as FireFighting finds them).</summary>
        private static readonly HashSet<int> burning = new HashSet<int>();
        /// <summary>This second's hulls to observe: the known fires' and the live runs'.</summary>
        private static readonly List<int> keys = new List<int>();
        /// <summary>Scratch: the live fire runs.</summary>
        private static readonly List<(int Key, IncidentState State)> live = new List<(int, IncidentState)>();
        /// <summary>Game seconds each hull with a live run last had a flame.</summary>
        private static readonly Dictionary<int, double> lastFlame = new Dictionary<int, double>();
        /// <summary>Scratch: hulls whose flame memory is no longer needed.</summary>
        private static readonly List<int> forget = new List<int>();
        /// <summary>This second's hulls whose run had a lease at the read (the live check).</summary>
        private static readonly HashSet<int> handAtRead = new HashSet<int>();
        /// <summary>This second's hulls whose run retired at the read (a new run begins at the next read: the live check).</summary>
        private static readonly HashSet<int> retiredAtRead = new HashSet<int>();

        /// <summary>The hull being observed (set only around one ObserveHazard call), for the book's reason callbacks.</summary>
        private static Hull observing;
        /// <summary>The observed hull's lease (null: none).</summary>
        private static BoardLease observingLease;
        /// <summary>The observed hull's signals.</summary>
        private static HazardSignals observed;
        /// <summary>The book's begin reason (cached: no allocation per second).</summary>
        private static readonly Func<string> BeginsNow = () => observing?.FireSources != null ? $"火源 {observing.FireSources.Count} 個" : "";
        /// <summary>The book's change reason (cached: no allocation per second).</summary>
        private static readonly Func<IncidentState, string> WhyNow = Why;

        /// <summary>The hull had a known fire at the feed's last read (the live check compares with it, so a fire of this very second is not a failure).</summary>
        internal static bool BurningAtRead(int hullId) => burning.Contains(hullId);

        /// <summary>2.22.4 review (incidents-10): the hull's run had a lease at the feed's last read.</summary>
        internal static bool HandAtRead(int hullId) => handAtRead.Contains(hullId);

        /// <summary>2.22.4 review (incidents-10): the hull's run retired at the feed's last read (its next run begins at the next read).</summary>
        internal static bool RetiredAtRead(int hullId) => retiredAtRead.Contains(hullId);

        /// <summary>Round start: forgets the reads and the flame memory.</summary>
        internal static void Reset()
        {
            burning.Clear();
            keys.Clear();
            live.Clear();
            lastFlame.Clear();
            forget.Clear();
            handAtRead.Clear();
            retiredAtRead.Clear();
            observing = null;
            observingLease = null;
        }

        /// <summary>
        /// Once a second (IncidentBook.Tick, only while &lt;IncidentFixes fire&gt; is on): each burning hull's signals to the
        /// book (§3.4), then its "nobody can get to it" line when that holds (§9).
        /// </summary>
        public static void Feed(double now)
        {
            if (!Fixes.IncidentFire.On || !Config.IsAuthority || !Config.Enabled || Submarine.MainSub == null) { return; }
            HazardIncidents.Read(now);
            burning.Clear();
            keys.Clear();
            handAtRead.Clear();
            retiredAtRead.Clear();
            // FireFighting.RefreshTeam's rule (its burning rooms): a real fire, at home, known to the crew.
            foreach (var hull in Hull.HullList)
            {
                if (hull?.FireSources == null || hull.FireSources.Count == 0) { continue; }
                if (lastFlame.ContainsKey(hull.ID)) { lastFlame[hull.ID] = now; }
                if (!HomeScope.IsHome(hull.Submarine) || !Awareness.Known(Awareness.Kind.Fire, hull)) { continue; }
                burning.Add(hull.ID);
                keys.Add(hull.ID);
                lastFlame[hull.ID] = now;
            }
            live.Clear();
            IncidentBook.Of(IncidentKind.Fire, live);
            foreach (var run in live)
            {
                if (!burning.Contains(run.Key)) { keys.Add(run.Key); }
            }
            foreach (int key in keys)
            {
                var hull = Leases.HullOf(key);
                if (hull == null)
                {
                    // The room is gone (a docking hull removed): not present, so it retires from the open states.
                    IncidentBook.ObserveHazard(IncidentKind.Fire, key, "", new HazardSignals(false, false, false, false, true, null), now);
                    continue;
                }
                Observe(hull, now);
                if (burning.Contains(key)) { HazardIncidents.MaybeSay(IncidentKind.Fire, hull, hull, null); }
            }
            Forget();
        }

        /// <summary>One hull's signals to the book (§3.4).</summary>
        private static void Observe(Hull hull, double now)
        {
            bool present = burning.Contains(hull.ID);
            var lease = IncidentBook.LeaseOn(IncidentKind.Fire, hull);
            bool assigned = lease != null;
            if (assigned) { handAtRead.Add(hull.ID); }
            bool onSite = assigned && OnSite(lease, hull);
            bool contained = hull.FireSources == null || hull.FireSources.Count == 0;
            bool recovered = contained && lastFlame.TryGetValue(hull.ID, out double flame) && now - flame >= NoFireFor
                && Awareness.Seen(hull) && Awareness.Oxygen(hull) >= RecoveredOxygen;
            string deferred = assigned || !present ? null : HazardIncidents.FireDeferred(hull);
            observing = hull;
            observingLease = lease;
            observed = new HazardSignals(present, assigned, onSite, contained, recovered, deferred);
            IncidentBook.ObserveHazard(IncidentKind.Fire, hull.ID, Awareness.RoomName(hull), observed, now, WhyNow, BeginsNow);
            observing = null;
            if (IncidentBook.State(IncidentKind.Fire, hull.ID) == IncidentState.Retired) { retiredAtRead.Add(hull.ID); }
            observingLease = null;
        }

        /// <summary>
        /// 2.22.4 review (incidents-7): the leased member is fighting this fire: it sprays (an extinguisher in use) from the
        /// burning room, from a room next to it, or where the lease sweep found it at its site. Vanilla sprays from within
        /// the extinguisher's range when it can see the room (AIObjectiveExtinguishFire.Act, its GoTo stops at 0.8 of the
        /// range; Ref R3), often from the doorway, and CWP's own spray spot may be the next room (FireSafety.Stand).
        /// </summary>
        private static bool OnSite(BoardLease lease, Hull hull)
        {
            var bot = lease.Bot;
            if (bot == null || !OpenWork.Extinguishing(bot)) { return false; }
            if (bot.CurrentHull == hull || lease.State == LeaseState.Working) { return true; }
            if (bot.CurrentHull == null) { return false; }
            foreach (var gap in hull.ConnectedGaps)
            {
                if (gap != null && gap.linkedTo.Contains(bot.CurrentHull)) { return true; }
            }
            return false;
        }

        /// <summary>The flame memory of hulls with no live run any more is dropped.</summary>
        private static void Forget()
        {
            forget.Clear();
            foreach (var pair in lastFlame)
            {
                if (IncidentBook.State(IncidentKind.Fire, pair.Key) == null) { forget.Add(pair.Key); }
            }
            foreach (int key in forget) { lastFlame.Remove(key); }
        }

        /// <summary>Why the observed run changed into <paramref name="to"/> (the journal's reason; asked only on a change).</summary>
        private static string Why(IncidentState to)
        {
            switch (to)
            {
                case IncidentState.Assigned:
                    return observingLease?.Bot != null ? $"{observingLease.Kind} {observingLease.Bot.Name}" : "有租約";
                case IncidentState.Working:
                    return observingLease?.Bot != null ? $"{observingLease.Bot.Name} 拿著滅火器到場" : "到場";
                case IncidentState.Unstaffed:
                    return "滅火的租約沒了";
                case IncidentState.Contained:
                    return "火滅了";
                case IncidentState.Recovered:
                    return $"{NoFireFor:0} 秒沒再燒、空氣回來了";
                case IncidentState.Closed:
                    return $"恢復 {IncidentRules.RecoveredFor:0} 秒";
                case IncidentState.Detected:
                    return "又燒起來";
                case IncidentState.Retired:
                    return observed.Present ? "又燒起來，另開一件" : observed.Contained ? "火滅了（不是派去的人）" : "沒人知道還在燒了";
                default:
                    return "";
            }
        }
    }
}
