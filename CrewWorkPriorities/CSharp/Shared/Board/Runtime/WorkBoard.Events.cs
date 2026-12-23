// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §7.2). The board's event side: the 1 Hz hull scan publishes the room thresholds
// (HullFlooded at 50 % / 95 % water, FireStarted / FireOut, GapChanged when a breach opens or crosses 0.9), the feed and the
// leases are compared with the last second (OfferChanged, LeaseEnded), the roster's fitness and availability mark the crew
// dirty; then the solve runs only when something it reads moved, the earliest knee came, or <BoardFixes solvemax> passed.
// 2.22.9 (D1): always (events and paths retired). FireStarted is published here (FireSafety's AddFireSource
// postfix is K3's file): it comes up to a second late.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The board's events and its solve gate (2.22.2 §7.2).</summary>
    internal static partial class WorkBoard
    {
        /// <summary>Water shares that publish HullFlooded when crossed (§6, §7.2).</summary>
        private const float HalfFull = 50f, FullWater = 95f;
        /// <summary>A gap's opening that publishes GapChanged when crossed.</summary>
        private const float GapWide = 0.9f;
        /// <summary>OfferChanged events published per second at most (one event names the rest).</summary>
        private const int OfferEventsPerTick = 32;

        /// <summary>Each charted room's water band (0, 1, 2) and fire at the last scan.</summary>
        private static Dictionary<int, (byte Band, bool Fire)> hullStates => Mine.hullStates;
        /// <summary>Each breach's state at the last scan: 1 open, 2 wide open (absent: closed or never seen).</summary>
        private static Dictionary<int, byte> gapStates => Mine.gapStates;
        /// <summary>Each live offer's feed version at the last tick.</summary>
        private static Dictionary<WorkKey, int> feedVersions => Mine.feedVersions;
        /// <summary>The live leases' ids at the last tick.</summary>
        private static HashSet<int> leaseIds => Mine.leaseIds;
        /// <summary>Reused sets of this tick.</summary>
        private static readonly HashSet<WorkKey> feedNow = new HashSet<WorkKey>();
        private static readonly HashSet<int> leasesNow = new HashSet<int>();
        private static readonly List<WorkKey> feedGone = new List<WorkKey>();
        private static readonly List<int> intsGone = new List<int>();
        /// <summary>The roster's fitness and availability at the last tick (a hash).</summary>
        private static ref int rosterHash => ref Mine.rosterHash;
        /// <summary>The dirty versions the last solve read.</summary>
        private static ref long solvedVersion => ref Mine.solvedVersion;
        /// <summary>The latest time the next solve runs (solvemax).</summary>
        private static ref double nextSolve => ref Mine.nextSolve;
        /// <summary>
        /// The earliest game time a floor draft or a holder's grace comes due (2.22.2 review fix: neither marks anything dirty,
        /// so a quiet second waited for solvemax to draft a declined life or to end a lapsed grace).
        /// </summary>
        private static ref double timerDue => ref Mine.timerDue;

        /// <summary>Solves this round, ticks without one, and why each solve ran.</summary>
        internal static int Solves { get => Mine.Solves; private set => Mine.Solves = value; }
        /// <summary>Ticks whose solve was skipped (nothing moved).</summary>
        internal static int SolvesSkipped { get => Mine.SolvesSkipped; private set => Mine.SolvesSkipped = value; }
        /// <summary>Solves run because something moved, because a knee came, because solvemax passed.</summary>
        internal static int SolvesByEvent { get => Mine.SolvesByEvent; private set => Mine.SolvesByEvent = value; }
        /// <summary>Solves run because a knee came.</summary>
        internal static int SolvesByKnee { get => Mine.SolvesByKnee; private set => Mine.SolvesByKnee = value; }
        /// <summary>Solves run because solvemax passed.</summary>
        internal static int SolvesByTime { get => Mine.SolvesByTime; private set => Mine.SolvesByTime = value; }

        /// <summary>The events of this second: the hull scan, the feed's and the leases' changes, the roster.</summary>
        private static void Watch(double now)
        {
            ScanHulls();
            FeedChanges();
            LeaseChanges();
            int hash = 17;
            unchecked
            {
                foreach (var m in Roster.Rows) { hash = hash * 31 + m.Id * 7 + (int)m.Fitness * 3 + (int)m.Avail; }
            }
            if (hash != rosterHash)
            {
                rosterHash = hash;
                Dirty.Mark(DirtyArea.Crew);
            }
        }

        /// <summary>
        /// §7.2 (a)-(d): a solve when the board, crew, orders, damage, fire or medical versions moved (a lease ended and an
        /// offer changed mark the board), the earliest knee, floor draft or grace end came, or solvemax seconds passed.
        /// </summary>
        private static bool SolveDue(double now)
        {
            long v = Dirty.Version(DirtyArea.Board) + Dirty.Version(DirtyArea.Crew) + Dirty.Version(DirtyArea.Orders)
                + Dirty.Version(DirtyArea.Damage) + Dirty.Version(DirtyArea.Fire) + Dirty.Version(DirtyArea.Medical);
            bool moved = v != solvedVersion, kneed = now >= knee || now >= timerDue, timed = now >= nextSolve;
            if (!moved && !kneed && !timed)
            {
                SolvesSkipped++;
                return false;
            }
            solvedVersion = v;
            nextSolve = now + Math.Max(1f, Fixes.SolveMax.Value);
            Solves++;
            if (moved) { SolvesByEvent++; }
            else if (kneed) { SolvesByKnee++; }
            else { SolvesByTime++; }
            return true;
        }

        /// <summary>
        /// After a solve: when the next floor draft (every feasible bidder declined for FloorCritical / FloorOther seconds) or
        /// grace end (a holder without an open cell for HolderGrace seconds) comes due; SolveDue treats it as a knee.
        /// </summary>
        private static void NoteTimers(double now)
        {
            timerDue = double.PositiveInfinity;
            foreach (var offer in boardOffers)
            {
                if (declinedSince.TryGetValue(offer.Key, out double since) && (offer.NoDecline || offer.Class != WorkClass.Chore))
                {
                    double due = since + (offer.NoDecline ? ClearingMatrix.FloorCritical : ClearingMatrix.FloorOther);
                    if (due > now) { timerDue = Math.Min(timerDue, due); }
                }
                if (graceKeys.Contains(offer.Key) && holderBlockedSince.TryGetValue(offer.Key, out var blocked))
                {
                    double end = blocked.Since + Weights.Default.HolderGrace;
                    if (end > now) { timerDue = Math.Min(timerDue, end); }
                }
            }
        }

        /// <summary>
        /// The charted rooms' water bands and fires, and the breaches; publishes the crossings (not on a room's first scan).
        /// Ref R16: Map/Hull.cs:378 WaterPercentage, :466 FireSources; Map/Gap.cs:15 GapList, :79 Open, :137 ConnectedDoor.
        /// </summary>
        private static void ScanHulls()
        {
            foreach (var h in Hull.HullList)
            {
                if (!HullChart.Charted(h)) { continue; }
                float water = h.WaterPercentage;
                byte band = water >= FullWater ? (byte)2 : water >= HalfFull ? (byte)1 : (byte)0;
                bool fire = h.FireSources != null && h.FireSources.Count > 0;
                if (hullStates.TryGetValue(h.ID, out var was))
                {
                    if (was.Band != band) { ShipEvents.Publish(ShipEventKind.HullFlooded, h.ID, h.ID, water / 100f); }
                    if (was.Fire != fire) { ShipEvents.Publish(fire ? ShipEventKind.FireStarted : ShipEventKind.FireOut, h.ID, h.ID); }
                }
                hullStates[h.ID] = (band, fire);
            }
            foreach (var g in Gap.GapList)
            {
                if (g == null || g.Removed || g.ConnectedDoor != null || g.linkedTo.Count == 0 || g.linkedTo[0] is not Hull hull || !HullChart.Charted(hull)) { continue; }
                byte state = g.Open >= GapWide ? (byte)2 : g.Open > 0f ? (byte)1 : (byte)0;
                byte was = gapStates.TryGetValue(g.ID, out byte s) ? s : (byte)0;
                if (state == was) { continue; }
                if (state == 0) { gapStates.Remove(g.ID); } else { gapStates[g.ID] = state; }
                // A new breach (closed to open) or a crossing of 0.9 either way.
                if (was == 0 || state == 2 || was == 2) { ShipEvents.Publish(ShipEventKind.GapChanged, g.ID, hull.ID, g.Open); }
            }
        }

        /// <summary>An offer that appeared, changed materially (its feed version) or went: OfferChanged.</summary>
        private static void FeedChanges()
        {
            feedNow.Clear();
            int published = 0;
            foreach (var entry in WorkFeed.Live())
            {
                var key = entry.Offer.Key;
                feedNow.Add(key);
                if (feedVersions.TryGetValue(key, out int v) && v == entry.Version) { continue; }
                feedVersions[key] = entry.Version;
                if (published++ < OfferEventsPerTick) { ShipEvents.Publish(ShipEventKind.OfferChanged, key.Target, entry.Offer.SiteHull); }
            }
            feedGone.Clear();
            foreach (var k in feedVersions.Keys) { if (!feedNow.Contains(k)) { feedGone.Add(k); } }
            foreach (var k in feedGone)
            {
                feedVersions.Remove(k);
                if (published++ < OfferEventsPerTick) { ShipEvents.Publish(ShipEventKind.OfferChanged, k.Target); }
            }
            if (published > OfferEventsPerTick) { ShipEvents.Publish(ShipEventKind.OfferChanged, 0, 0, published - OfferEventsPerTick); }
        }

        /// <summary>A lease that ended since the last tick: LeaseEnded (its id; a lease granted and ended inside one second isn't seen).</summary>
        private static void LeaseChanges()
        {
            leasesNow.Clear();
            foreach (var l in Leases.Table) { leasesNow.Add(l.Id); }
            intsGone.Clear();
            foreach (int id in leaseIds) { if (!leasesNow.Contains(id)) { intsGone.Add(id); } }
            foreach (int id in intsGone) { ShipEvents.Publish(ShipEventKind.LeaseEnded, id); }
            leaseIds.Clear();
            foreach (int id in leasesNow) { leaseIds.Add(id); }
        }

        /// <summary>Forgets the events' memory (round start).</summary>
        private static void ResetEvents()
        {
            hullStates.Clear();
            gapStates.Clear();
            feedVersions.Clear();
            leaseIds.Clear();
            feedNow.Clear();
            leasesNow.Clear();
            feedGone.Clear();
            intsGone.Clear();
            rosterHash = 0;
            solvedVersion = -1;
            nextSolve = 0;
            timerDue = double.PositiveInfinity;
            Solves = SolvesSkipped = SolvesByEvent = SolvesByKnee = SolvesByTime = 0;
        }
    }
}
