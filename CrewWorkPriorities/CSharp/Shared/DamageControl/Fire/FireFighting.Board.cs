// contract 2.22.8 C0 (SPEC-2.22.8 §3.1, §4.3); body K1. FireTeam on the work board: App/Wiring calls Publish once a second
// in the board phase (its own try and perf slot); App/BoardKinds defines BoardSpec after the 2.21.1 claim spec, so it is asked
// first and holds while BoardDecides does (<BoardFixes fireboard>, read at round start). With it on the board picks the hands:
// per burning known home hull with a live Fire run, k keys (FireTeam, hull, slot) of MaxHands 1 (D-8.2, the Seal pattern),
// each with the fire's stake × HandShare(slot); the grant runs AIObjectiveFireTeam through the actuator. Off (or the claims
// off, or the kind fallen back): the 2.20.7 team (RefreshTeam, SyncLeases and its ClaimBook) runs as in 2.22.7.
// BoardDecides never reads Executor.Spec(FireTeam) (it is the spec's own When).
// Ref R104: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb) Map/FireSource.cs :18, :26, :31, :230, :248, :305-317 (growth and
// the spread through open doorways, read by Read and FireStake) - derived.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K1): the fire team on the work board (one key per hand of a burning hull, HandShare's halving).</summary>
    internal static partial class FireFighting
    {
        /// <summary>The most keys one burning hull publishes (the HandShare table's length).</summary>
        private const int MaxKeys = 3;

        /// <summary>&lt;BoardFixes fireboard&gt; as read at round start (null: not read yet this round; D-8.22: a change applies next round).</summary>
        private static bool? fireLatch;
        /// <summary>The published keys and their hull (kept while a lease holds the key).</summary>
        private static readonly Dictionary<WorkKey, Hull> offered = new Dictionary<WorkKey, Hull>();
        /// <summary>The keys published this second.</summary>
        private static readonly HashSet<WorkKey> offeredNow = new HashSet<WorkKey>();
        /// <summary>Scratch: keys to withdraw.</summary>
        private static readonly List<WorkKey> offeredGone = new List<WorkKey>();
        /// <summary>The offer label per hull ("滅火隊@機艙"), built once.</summary>
        private static readonly Dictionary<Hull, string> offerLabels = new Dictionary<Hull, string>();
        /// <summary>Scratch: the rooms joined to a burning room by an open doorway.</summary>
        private static readonly List<Hull> neighbours = new List<Hull>();
        /// <summary>Each hull's reading at its last publish (the team's journal line).</summary>
        private static readonly Dictionary<Hull, FireReading> readings = new Dictionary<Hull, FireReading>();

        /// <summary>One burning hull's share of this second's publish (recheck 2, r2b-2: the extinguishers are shared by need).</summary>
        private struct FirePlan
        {
            public Hull Hull;
            public FireReading Reading;
            public float Clock, Lives;
            /// <summary>Hands wanted (0: no live run, only held keys kept), hands given within the extinguishers, held slots.</summary>
            public int Want, Keys, Held;
        }

        /// <summary>Scratch for <see cref="Publish"/> (grown, never shrunk; no list built per second).</summary>
        private static FirePlan[] plans = new FirePlan[8];

        /// <summary>&lt;BoardFixes fireboard&gt; for this round (latched at round start, as jobswave2; a legacy round turns it off at once).</summary>
        internal static bool FireBoardRound => (fireLatch ??= Fixes.FireBoard.On) && !Fixes.LegacyRound;

        /// <summary>
        /// The board grants the fire team: fireboard this round, the authority, the claims on the board for FireTeam
        /// (WorkBoard.IsOn) and the kind not fallen back to its old path this round (three failed Makes).
        /// </summary>
        internal static bool BoardDecides =>
            FireBoardRound && Config.IsAuthority && Config.Enabled && WorkBoard.IsOn(WorkKind.FireTeam) && !Actuator.FellBackFor(WorkKind.FireTeam);

        /// <summary>The board-solved FireTeam spec; in force while <see cref="BoardDecides"/>.</summary>
        internal static KindSpec BoardSpec() => new KindSpec(WorkKind.FireTeam)
        {
            Solver = KindSolver.Board,
            SharedObjective = true,
            ParkCap = false,
            When = () => BoardDecides,
            NeedOf = NeedOf,
            Cost = Cost,
            Appraise = Appraise,
            Act = Act,
            Band = Band,
            Present = PresentOnBoard,
        };

        /// <summary>
        /// The roster's part of the free test: aboard or docked to it, both hands, not escaping a fire, no more important lease
        /// (the 2.20.7 TeamNeed's flags). Not Unfit: the badly hurt are FireSafety's call (傷兵 while a healthy hand exists).
        /// </summary>
        private static FreeNeed NeedOf(WorkOffer offer) =>
            new FreeNeed(WorkKind.FireTeam, offer.Class, float.NaN, Leases.HullOf(offer.SiteHull), FreeFlags.MainSub | FreeFlags.Aboard | FreeFlags.BothHands,
                FreeClaims.Escape | FreeClaims.Leased);

        /// <summary>An actuated hand's objective ranks at the fire team's priority; one the actuator didn't start keeps the rules' value.</summary>
        private static float Band(BoardLease lease, AIObjective objective, float ruled) =>
            Actuator.Of(lease) == null || Casualty.Defers(lease.Bot, objective) ? ruled : Math.Max(ruled, Priority);

        /// <summary>
        /// Publishes this second's FireTeam offers: per burning known home hull with a live Fire run (not being contained), k
        /// keys (its team's hands, at most 3, within the working extinguishers), lives from FireStake × HandShare(slot); Life
        /// when someone who can't leave unaided is in it or next to it (D-8.26). A key a live lease holds is republished while
        /// the hull burns, and kept while its lease lives. No LINQ, no lambda, no list built (hot path).
        /// Recheck 2 (r2b-2): the extinguishers are shared by need, not by hull order: every live hull gets its first hand before
        /// any gets a second (Life, someone trapped, first; then by the stake's lives), then the second hands, then the third.
        /// </summary>
        internal static void Publish(double now)
        {
            offeredNow.Clear();
            bool decides = Config.IsAuthority && BoardDecides;
            if (decides && burning.Count > 0)
            {
                var w = Weights.Default;
                int aboard = HazardMap.Aboard();
                int homeRooms = HomeRooms();
                int extinguishers = WorkingExtinguishers();
                bool real = Fixes.RealClocks.On;
                if (plans.Length < burning.Count) { plans = new FirePlan[Math.Max(burning.Count, plans.Length * 2)]; }
                int n = 0;
                for (int i = 0; i < burning.Count; i++)
                {
                    var hull = burning[i];
                    bool live = !FireSafety.Containing(hull) && LiveRun(hull);
                    int held = HeldSlots(hull);
                    if (!live && held <= 0) { continue; }
                    float clock = ClockFor(hull);
                    var reading = Read(hull, w, aboard, homeRooms, clock);
                    readings[hull] = reading;
                    var plan = new FirePlan
                    {
                        Hull = hull, Reading = reading, Clock = clock, Lives = FireStake.Lives(reading, w, aboard),
                        Want = live ? Math.Min(Math.Max(1, TeamFor(hull)), MaxKeys) : 0, Held = held,
                    };
                    // Insertion in need order: trapped (Life) first, then the most lives (stable for equals: hull order).
                    int at = n++;
                    while (at > 0 && NeedsFirst(in plan, in plans[at - 1])) { plans[at] = plans[at - 1]; at--; }
                    plans[at] = plan;
                }
                for (int hand = 0; hand < MaxKeys && extinguishers > 0; hand++)
                {
                    for (int p = 0; p < n && extinguishers > 0; p++)
                    {
                        if (plans[p].Want > hand) { plans[p].Keys++; extinguishers--; }
                    }
                }
                for (int p = 0; p < n; p++)
                {
                    var hull = plans[p].Hull;
                    int k = Math.Max(plans[p].Keys, plans[p].Held);
                    if (k <= 0) { continue; }
                    var reading = plans[p].Reading;
                    float clock = plans[p].Clock;
                    float lives = plans[p].Lives;
                    var cls = reading.Trapped ? WorkClass.Life : WorkClass.Ship;
                    var layer = reading.Trapped ? Layer.Life : Layer.Ship;
                    for (int s = 0; s < k; s++)
                    {
                        var key = new WorkKey(WorkKind.FireTeam, hull.ID, s);
                        var stake = new Stake(layer, lives * w.HandShare(s), w.LifeQ, w.WorkFireTeam);
                        var offer = new WorkOffer(key, LabelOf(hull), "FireFighting", LeaseRules.ClassValue(cls), clock: clock, siteHull: hull.ID, cls: cls,
                            needs: WorkNeeds.BothHands, ttl: 3f, floor: real, stake: stake);
                        offered[key] = hull;
                        offeredNow.Add(key);
                        WorkFeed.Publish(offer);
                    }
                }
            }
            for (int p = 0; p < plans.Length && plans[p].Hull != null; p++) { plans[p] = default; }
            offeredGone.Clear();
            foreach (var key in offered.Keys)
            {
                if (!offeredNow.Contains(key)) { offeredGone.Add(key); }
            }
            for (int i = 0; i < offeredGone.Count; i++)
            {
                var key = offeredGone[i];
                var holder = Leases.Holder(key);
                if (holder != null && holder.Live && decides) { continue; }
                WorkFeed.Resolve(key, WorkOutcome.Gone, "火滅了，或不需要這麼多人");
                offered.Remove(key);
                if (holder != null && holder.Live && holder.Kind == WorkKind.FireTeam) { Leases.Release(holder, LeaseEnd.Released, "滅火隊改回 2.20.7 的挑選"); }
            }
        }

        /// <summary>Plan <paramref name="a"/> gets its hand before <paramref name="b"/>: someone trapped first, then the most lives.</summary>
        private static bool NeedsFirst(in FirePlan a, in FirePlan b) =>
            a.Reading.Trapped != b.Reading.Trapped ? a.Reading.Trapped : a.Lives > b.Lives;

        /// <summary>
        /// The hull has a live Fire run (Detected to Working) with &lt;IncidentFixes fire&gt; on (a fire the feed hasn't read yet
        /// waits a second); off: every known burning hull.
        /// </summary>
        private static bool LiveRun(Hull hull)
        {
            if (!Fixes.IncidentFire.On) { return true; }
            var state = IncidentBook.State(IncidentKind.Fire, hull.ID);
            return state is IncidentState.Detected or IncidentState.Unstaffed or IncidentState.Assigned or IncidentState.Working;
        }

        /// <summary>One more than the highest slot of the hull a live FireTeam lease holds (0: none).</summary>
        private static int HeldSlots(Hull hull)
        {
            int held = 0;
            for (int s = 0; s < MaxKeys; s++)
            {
                if (Leases.Holder(new WorkKey(WorkKind.FireTeam, hull.ID, s)) is BoardLease l && l.Live) { held = s + 1; }
            }
            return held;
        }

        /// <summary>The home rooms (the spread share's denominator), counted per call (a hull walk, no allocation).</summary>
        private static int HomeRooms()
        {
            int n = 0;
            foreach (var h in Hull.HullList)
            {
                if (!h.Removed && HomeScope.IsHome(h.Submarine)) { n++; }
            }
            return n;
        }

        /// <summary>"滅火隊@機艙" ("哨站" first for our station's room), built once per hull.</summary>
        private static string LabelOf(Hull hull)
        {
            if (offerLabels.TryGetValue(hull, out string label)) { return label; }
            label = "滅火隊@" + (HomeScope.PlaceOf(hull.Submarine) == HomePlace.Station ? "哨站" : "") + Awareness.RoomName(hull);
            offerLabels[hull] = label;
            return label;
        }

        /// <summary>
        /// The burning hull as the stake sees it (A-8.1): our people (crew, friendly NPCs; a player counts as a bot) in it and
        /// in the rooms an open doorway joins it to, not the team's hands on their feet nor anyone fighting it; whether one of
        /// them can't leave unaided (down, unconscious, cuffed) in the room, or next door when the fire reaches the doorway within
        /// its clock (D-8.26); p(harm) from the fight's seconds against the fire's clock; the
        /// devices and explosives in reach (the clock's scan) at DeviceLives × aboard each; the spread share.
        /// </summary>
        private static FireReading Read(Hull hull, Weights w, int aboard, int homeRooms, float clock)
        {
            float growth = FireSafety.Growth(hull.OxygenPercentage);
            neighbours.Clear();
            float doorway = float.PositiveInfinity;
            foreach (var gap in hull.ConnectedGaps)
            {
                if (gap == null || !gap.IsRoomToRoom || gap.Open <= 0f) { continue; }
                foreach (var linked in gap.linkedTo)
                {
                    if (linked is Hull other && other != hull && !neighbours.Contains(other)) { neighbours.Add(other); }
                }
                var r = gap.WorldRect;
                foreach (var fs in hull.FireSources)
                {
                    float apart = FireClock.Apart(fs.WorldPosition.X, fs.WorldPosition.X + fs.Size.X, r.X, r.Right);
                    doorway = Math.Min(doorway, FireStake.DoorwaySeconds(apart, w.FireGrowth, growth));
                }
            }
            float inHull = 0f, near = 0f;
            bool trapped = false;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || c.CurrentHull is not Hull at) { continue; }
                if (!Sides.IsCrew(c) && c.TeamID != CharacterTeamType.FriendlyNPC) { continue; }
                bool here = at == hull;
                if (!here && !neighbours.Contains(at)) { continue; }
                bool stuck = c.IsIncapacitated || c.IsUnconscious || c.LockHands;
                if (stuck) { trapped |= here || doorway <= clock; }
                else if (assigned.Contains(c) || Fighting(c, hull)) { continue; }
                if (here) { inHull++; }
                else { near++; }
            }
            float devices = 0f;
            if (hazards.TryGetValue(hull, out var items))
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (!items[i].Item.Removed && items[i].Item.CurrentHull == hull) { devices += w.DeviceLives * aboard; }
                }
            }
            float harm = FireStake.HarmChance(w.WorkFireTeam, clock);
            float spread = FireStake.SpreadShare(FireStake.SpreadChance(w.WorkFireTeam, doorway), neighbours.Count, homeRooms);
            return new FireReading(inHull, near, harm, devices, spread, trapped);
        }

        /// <summary>
        /// A FireTeam hand's way into its fire passes this door (DoorControl.Fire, K2, never shuts it on the team): a live
        /// FireTeam lease (the board's or the 2.20.7 team's) whose holder is outside its fire's room, and the door opens into
        /// that room or lies on the holder's cached route to it (PathCache: every room the door joins is on the route).
        /// </summary>
        internal static bool TeamPathThrough(Door door)
        {
            var gap = door?.LinkedGap;
            if (gap == null || gap.linkedTo.Count == 0) { return false; }
            var leases = Leases.Table;
            for (int i = 0; i < leases.Count; i++)
            {
                var l = leases[i];
                if (l.Kind != WorkKind.FireTeam || !l.Live || l.Bot?.CurrentHull is not Hull from || from.ID == l.Key.Target) { continue; }
                if (Links(gap, l.Key.Target)) { return true; }
                var route = PathCache.Find(l.Bot, l.Key.Target, true, out _, out _);
                if (route != null && !route.Unreachable && OnRoute(gap, route.Hulls, from.ID)) { return true; }
            }
            return false;
        }

        /// <summary>The door's gap opens into hull <paramref name="hullId"/>.</summary>
        private static bool Links(Gap gap, int hullId)
        {
            foreach (var e in gap.linkedTo)
            {
                if (e is Hull h && h.ID == hullId) { return true; }
            }
            return false;
        }

        /// <summary>Every room the door's gap joins is the start room or on the route (the way passes through it).</summary>
        private static bool OnRoute(Gap gap, int[] hulls, int from)
        {
            int found = 0, rooms = 0;
            foreach (var e in gap.linkedTo)
            {
                if (e is not Hull h) { continue; }
                rooms++;
                if (h.ID == from || Array.IndexOf(hulls, (int)h.ID) >= 0) { found++; }
            }
            return rooms > 1 && found == rooms;
        }

        /// <summary>The live board FireTeam lease on this hull (an unparked one first; null: none).</summary>
        private static BoardLease BoardLeaseOn(Hull hull)
        {
            BoardLease parked = null;
            var leases = Leases.Table;
            for (int i = 0; i < leases.Count; i++)
            {
                var l = leases[i];
                if (l.Kind != WorkKind.FireTeam || !l.Live || l.Key.Target != hull.ID || !offered.ContainsKey(l.Key)) { continue; }
                if (l.State != LeaseState.Parked) { return l; }
                parked ??= l;
            }
            return parked;
        }

        /// <summary>The board's offers, readings and latch forgotten (round start); the feed is reset with the round.</summary>
        private static void ResetBoard()
        {
            fireLatch = null;
            offered.Clear();
            offeredNow.Clear();
            offeredGone.Clear();
            offerLabels.Clear();
            readings.Clear();
            ResetAppraise();
            ResetBoardTeam();
        }
    }
}
