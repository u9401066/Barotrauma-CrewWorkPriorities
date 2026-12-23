// contract 2.22.5 C0 (SPEC-2.22.5 §3.1 W1/W3, §4.3); 2.22.5 K1: written. Frozen surface: Tick, Danger, Covered, DeadLetters,
// Diff, Covers, Reset and Boarding.Armed. Wiring: Tick in phase 4 after ShipMode.Tick (App/Wiring.cs IncidentsAndShipMode, both
// slicer modes), Danger as HazardMap.HostileOutside (App/RiskSources.cs). It does not depend on enemyvessel. 2.22.9 (D1):
// waterparty is retired, always on; with the Boarding kind or the board off the offers are swept and vanilla acts.
// Ref R48 (EventManager.cs:1081–1104 @ v1.15.40.0: a monster of CombatStrength < 20 is ignored; its outside danger is
// CombatStrength / 5000; an abyss monster counts only near where it is, and here every threat is counted by range anyway),
// R49 (EnemyAIController.CombatStrength :141 = AIParams.CombatStrength, CharacterParams.cs:714): derived, no code copied.
// The feasibility and the outside appraisal: Boarding.WaterWay.cs; the lines, the grant and the counts: Boarding.WaterLines.cs.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The Boarding kind's second publisher (2.22.5 W1): anyone in trouble outside the sub but not on an enemy vessel.</summary>
    internal static partial class Boarding
    {
        /// <summary>
        /// 開放水域 (2.22.5 §3.1): the per-second threat cache (humans, and monsters of CombatStrength ≥ 20 as vanilla's
        /// EventManager counts them, Ref R48) and the water charges' Boarding offers (a conscious player, or any crew member
        /// down, away from the sub and not on an enemy vessel), solved by the board like the enemy vessel's.
        /// </summary>
        internal static partial class Water
        {
            /// <summary>Vanilla's outside danger scale: CombatStrength / 5000 ("a Crawler 0.02, a Hammerhead 0.1"; EventManager.cs:1104, Ref R48).</summary>
            private const float OutsideDangerScale = 5000f;
            /// <summary>World pixels per metre (waterrange is in metres).</summary>
            private const float PixelsPerMetre = 100f;
            /// <summary>q's floor when the charge or a mate within range is down (HelpRule's "down" cases, §3.1).</summary>
            private const float DownedQ = 0.5f;
            /// <summary>A held cover stays published this long after its need lapsed (stability: no flap at the range's edge).</summary>
            private const double HoldNeed = 10.0;

            /// <summary>The cached threats this second.</summary>
            private static List<Character> threats => Mine.threats;
            /// <summary>Each threat's weight in armed humans × BoardThreat (§3.1 Stake).</summary>
            private static ref float[] weight => ref Mine.weight;
            /// <summary>Each threat's outside danger (§3.1 W3: CombatStrength / 5000, or WaterHumanDanger).</summary>
            private static ref float[] danger => ref Mine.danger;
            /// <summary>Each threat's world position at the cache's build.</summary>
            private static ref Vector2[] where => ref Mine.where;
            /// <summary>Each threat's room (null in the water).</summary>
            private static ref Hull[] hullOf => ref Mine.hullOf;
            /// <summary>The HazardMap query each threat was last counted in (each counts once per appraisal).</summary>
            private static ref int[] counted => ref Mine.counted;
            /// <summary>The three threats nearest the charge being read (indices into the cache; -1 none).</summary>
            private static int[] nearest => Mine.nearest;
            /// <summary>The distances² of <see cref="nearest"/>.</summary>
            private static float[] nearestD => Mine.nearestD;
            /// <summary>Scratch: the water covers the sweep drops this tick.</summary>
            private static readonly List<int> drop = new List<int>();
            /// <summary>The water publisher's tick counter.</summary>
            private static ref long waterTick => ref Mine.waterTick;
            /// <summary>The publisher was live at the last tick.</summary>
            private static ref bool wasLive => ref Mine.wasLive;
            /// <summary>The perf slot (§11: ≤ 0.3 ms a second with ≤ 15 crew and ≤ 80 characters).</summary>
            private static readonly Perf.Slot perf = Perf.Own("開放水域");

            /// <summary>Game seconds of the last tick while waterparty was on (the self-check asks that it runs).</summary>
            internal static double LastTick { get => Mine.LastTick; private set => Mine.LastTick = value; }
            /// <summary>Game seconds the publisher last went live this round (NaN: not yet; the self-check's old-rule sorties).</summary>
            internal static double LiveSince { get => Mine.LiveSince; private set => Mine.LiveSince = value; }
            /// <summary>Charges someone was granted to this round (the round line's 有人去).</summary>
            public static int Covered { get => Mine.Covered; private set => Mine.Covered = value; }
            /// <summary>Water offers that went dead-letter this round (死信), one per spell.</summary>
            public static int DeadLetters { get => Mine.DeadLetters; private set => Mine.DeadLetters = value; }
            /// <summary>Disagreements of the old HelpRule shadow with the board this round (舊規則不同; Escort.ShadowHelp adds them through <see cref="NoteDiff"/>).</summary>
            public static int Diff { get => Mine.Diff; private set => Mine.Diff = value; }
            /// <summary>Spells of a charge needing help this round (the round line's 求援 N).</summary>
            internal static int Requests { get => Mine.Requests; private set => Mine.Requests = value; }

            /// <summary>
            /// The water offers are published (W1): the board on for the Boarding kind, on the server. Escort.Reinforce skips
            /// its own send loop only while this holds.
            /// </summary>
            internal static bool Live => Config.IsAuthority && WorkBoard.IsOn(WorkKind.Boarding);

            /// <summary>Once a second (phase 4): build the threat cache, then publish the water offers, sweep, lines, and the abort.</summary>
            public static void Tick(double now)
            {
                if (!Config.IsAuthority) { return; }
                long started = Perf.Begin();
                try
                {
                    waterTick++;
                    LastTick = now;
                    bool live = Live;
                    if (live && !wasLive) { LiveSince = now; }
                    wasLive = live;
                    Build();
                    if (live)
                    {
                        ReadShip(now);
                        Scan(now);
                    }
                    Sweep(live);
                    if (live) { Speak(now); }
                    // The abort of the Boarding and Extract holders runs inside the vessel publisher; without it this second
                    // (enemyvessel off), here, so a water holder is still pulled back over the cap.
                    if (!(now - watchedAt < 0.5)) { Watch(now); }
                }
                finally { Perf.End(perf, started); }
            }

            /// <summary>
            /// The threat cache, one pass over the characters: enabled, able, hostile here (HomeScope.HostileHere), not aboard
            /// our subs (a room's own hostile term counts those), near enough to matter; a human, or a monster of
            /// CombatStrength ≥ 20 (Ref R48). Not cuffed, a pet or untargetable (vanilla's own filter, EventManager.cs:1081).
            /// </summary>
            private static void Build()
            {
                threats.Clear();
                var main = Submarine.MainSub;
                if (main == null) { return; }
                var w = Weights.Default;
                float range = Fixes.WaterRange.Value * PixelsPerMetre;
                float reach = Escort.Settings.ReinforceRange + Math.Max(range, w.HostileReach) + Math.Max(main.Borders.Width, main.Borders.Height);
                float reach2 = reach * reach;
                var centre = main.WorldPosition;
                foreach (var c in Character.CharacterList)
                {
                    if (c == null || c.Removed || !c.Enabled || c.IsDead || c.IsIncapacitated || c.IsHandcuffed || c.IsPet || c.ForceDisableTargetingTimer > 0f) { continue; }
                    if (Vector2.DistanceSquared(c.WorldPosition, centre) > reach2) { continue; }
                    // APPROX (A31, A34): an armed human as aboard a vessel, a monster by its combat strength (ThreatUnits, shared since 2.23.0).
                    float units = ThreatUnits(c);
                    if (units <= 0f) { continue; }
                    float wt = w.BoardThreat * units;
                    float dg = c.IsHuman ? w.WaterHumanDanger : ((EnemyAIController)c.AIController).CombatStrength / OutsideDangerScale;
                    var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
                    if (hull != null && (WorldState.IsCrewSub(hull.Submarine) || HomeScope.IsHome(hull.Submarine))) { continue; }
                    if (!HomeScope.HostileHere(c)) { continue; }
                    // 2.22.5 review (water-4): an enemy vessel's room has its own hostile term (HazardMap.Facts), so a threat
                    // in it adds no outside danger (no double count on a boarding route); it still weighs on a charge's q.
                    if (hull != null && Sides.IsEnemyVessel(hull.Submarine)) { dg = 0f; }
                    Add(c, wt, dg, hull);
                }
            }

            /// <summary>Adds a threat to the cache (the arrays grow by doubling; rare).</summary>
            private static void Add(Character c, float wt, float dg, Hull hull)
            {
                int i = threats.Count;
                if (i == weight.Length)
                {
                    int size = weight.Length * 2;
                    Array.Resize(ref weight, size);
                    Array.Resize(ref danger, size);
                    Array.Resize(ref where, size);
                    Array.Resize(ref hullOf, size);
                    Array.Resize(ref counted, size);
                }
                threats.Add(c);
                weight[i] = wt;
                danger[i] = dg;
                where[i] = c.WorldPosition;
                hullOf[i] = hull;
                counted[i] = 0;
            }

            /// <summary>
            /// W1's charges: a crew member of ours (human, alive) away from the sub (Escort.IsAway) in open water, a wreck, a
            /// ruin, another vessel or an outpost (not an enemy vessel: its publisher's; not our own craft), within
            /// reinforcerange of the crew subs, who is a conscious player or down (D-5.1: a conscious bot has its own abort).
            /// </summary>
            internal static bool IsCharge(Character c)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsHuman || !Sides.IsCrew(c)) { return false; }
                if (Players.Helpless(c) ? WorldState.Unplaced(c) : !Players.Is(c)) { return false; }
                // 2.25.2: down in a friendly outpost we are docked to: carried aboard over the dock, no swim (Teamwork.Ashore).
                if (!Escort.IsAway(c) || (Players.Helpless(c) && Teamwork.IsAshore(c))) { return false; }
                var place = Sides.PlaceOf(c);
                if (place is Place.Home or Place.Station or Place.EnemyVessel or Place.Away) { return false; }
                // 2.22.5 review (water-8): the respawn shuttle (Place.OtherVessel, TeamID None) is ours: nobody swims out to it.
                // Ref R63: Submarine.cs IsRespawnShuttle :383 @ v1.15.40.0.
                if ((c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine is Submarine { IsRespawnShuttle: true }) { return false; }
                return Escort.DistanceToCrewSub(c.WorldPosition) <= Escort.Settings.ReinforceRange;
            }

            /// <summary>
            /// The charge's threats (within waterrange, or in his wreck or ruin room or one an open gap links to), their summed
            /// weight, the three nearest; the fighters (armed able crew out there within range, him too when up and armed);
            /// whether a mate within range is down. Returns the number of threats.
            /// </summary>
            private static int Read(Character charge, float range, out float sum, out int fighters, out bool mateDown)
            {
                var at = charge.WorldPosition;
                float range2 = range * range;
                var hull = charge.CurrentHull ?? charge.AnimController?.CurrentHull;
                var place = Sides.PlaceOf(charge);
                bool rooms = hull != null && (place == Place.Wreck || place == Place.Ruin);
                sum = 0f;
                int n = 0;
                nearest[0] = nearest[1] = nearest[2] = -1;
                for (int i = 0; i < threats.Count; i++)
                {
                    // APPROX (A29): a threat within range counts as known to the crew (no line-of-sight test).
                    float d2 = Vector2.DistanceSquared(where[i], at);
                    if (d2 > range2 && !(rooms && LinkedOpen(hull, hullOf[i]))) { continue; }
                    sum += weight[i];
                    n++;
                    Nearest(i, d2);
                }
                fighters = 0;
                mateDown = false;
                foreach (var c in Character.CharacterList)
                {
                    if (c == null || c.Removed || c.IsDead || !c.IsHuman || !Sides.IsCrew(c)) { continue; }
                    // APPROX (A36): the fighters are crew away from the sub near the charge, not crew inside it.
                    if (c != charge && (Vector2.DistanceSquared(c.WorldPosition, at) > range2 || !Escort.IsAway(c))) { continue; }
                    if (Players.Helpless(c))
                    {
                        if (c != charge) { mateDown = true; }
                        continue;
                    }
                    if (Armed(c)) { fighters++; }
                }
                return n;
            }

            /// <summary>
            /// The charge's offers (§3.1 Stake): S = 1, q, d = CoverSeconds, the vessel publisher's clock; hands min(boardhands,
            /// reinforcements), keys (Boarding, charge, 1..n), Ttl 3. Blocked while StayInside holds (its holders are released
            /// too: StayInside calls everyone in) or, for new sorties, while the charge lies in an unguarded lane of ours.
            /// </summary>
            private static void Publish(Character c, Cover cover, float q, float qRaw, int n, bool need, int hands, bool fetch, string stay, double now)
            {
                if (cover == null)
                {
                    cover = new Cover { Player = c };
                    covers[c.ID] = cover;
                }
                var ep = cover.Episode;
                if (ep == null)
                {
                    cover.Episode = ep = new Episode { Since = now, LastNeed = now };
                    Requests++;
                }
                cover.Vessel = 0;
                cover.VesselName = "";
                cover.Aboard = 0;
                cover.Near = n;
                cover.Blocked = false;
                cover.WaterTick = waterTick;
                cover.Fetch = fetch;
                if (need) { ep.LastNeed = now; }
                ep.Q = q;
                ep.QRaw = qRaw;
                ep.Threats = n;
                ep.Place = Sides.PlaceOf(c);
                // 2.22.5 review (water-6): the turret lane is read (and its gunner asked) only while a new sortie is wanted (a
                // place unheld on a pass that needs help); a fully held charge or a hold-only pass asks nobody.
                if (stay == null && need && Unheld(c, hands))
                {
                    if (now - ep.LaneAt >= LaneEvery) { ep.LaneAt = now; ep.Lane = FiringLanes.RescueHold(c); }
                }
                else { ep.Lane = null; ep.LaneAt = double.NegativeInfinity; }
                cover.BlockWhy = stay != null ? HazardMap.BarredOutside : ep.Lane;
                var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
                var stake = new Stake(Layer.Life, 1f, q, CoverSeconds);
                var needs = WorkNeeds.Far | (fetch ? WorkNeeds.None : WorkNeeds.Armed) | (PlayerWatch.IsHuman(c) ? WorkNeeds.ForPlayer : WorkNeeds.None);
                float clock = Clock(c, now);
                string who = PartyOf(c) is List<Character> party ? string.Join("、", party.ConvertAll(m => m.Name)) : c.Name;
                string label = fetch ? $"接回倒下的 {who}（{PlaceWords(c)}）" : $"船外支援 {who}（{PlaceWords(c)}）";
                for (int i = 1; i <= hands; i++)
                {
                    var key = KeyOf(c, i);
                    try
                    {
                        var holder = Leases.Holder(key);
                        // 2.22.5 review (water-5): a hold-only pass (the need lapsed) keeps the held places only; an unheld one is
                        // withdrawn, so nobody new swims out to a fight that is over.
                        if (!need && holder == null) { WorkFeed.Resolve(key, WorkOutcome.Gone, "不需要再派人"); continue; }
                        WorkFeed.Publish(new WorkOffer(key, label, "船外", LifeValue, clock, hull?.ID ?? 0, WorkClass.Life, needs, Continuity.Discrete, ttl: Ttl, stake: stake));
                        // StayInside: a holder comes home (StayInside calls him in anyway; the release says why and Ends retreats).
                        // 2.22.5 review (water-2): not one out there dragging his downed charge home (StayInside.Exempt spares him too).
                        if (stay != null && holder != null && !Dragging(holder.Bot, c))
                        {
                            Leases.Release(holder, LeaseEnd.Released, HazardMap.BarredOutside);
                            holder = null;
                        }
                        // The lane hold stops new sorties only, as the old send loop's wait did; a holder already out carries on.
                        // 2.22.10 (NOTES-K1 §2): the reason id beside the words (stay inside, or a line of fire).
                        WorkFeed.Block(key, holder == null ? cover.BlockWhy : null,
                            cover.BlockWhy == HazardMap.BarredOutside ? WhyId.StayInside : WhyId.Lane);
                    }
                    catch (Exception e) { WorkBoard.Strike(WorkKind.Boarding, e); }
                }
                if (cover.Hands > hands) { Withdraw(cover, hands, "支援人數調低"); }
                cover.Hands = hands;
                var by = EscortOf(c) ?? (Players.Helpless(c) ? null : c);
                for (int k = 0; k < 3; k++)
                {
                    if (nearest[k] >= 0) { FieldsOfFire.RequestCover(threats[nearest[k]], by ?? c, "船外的人被圍"); }
                }
                if (!ep.Asked && !fetch)
                {
                    ep.Asked = true;
                    Ask(c, n, stake);
                }
            }

            /// <summary>
            /// 2.22.6.1 H6 (&lt;IncidentFixes boardwater&gt;): the boarding exception (C21, StayInside.BoardSortieMayGo) for a water
            /// charge: at an enemy vessel Contained or later, StayInside's window does not block his cover or call its holders in.
            /// </summary>
            internal static bool StayWaived(Character charge) => Fixes.BoardWater.On && StayInside.BoardSortieMayGo(charge);

            /// <summary>Round start: forgets the cache, the notes, the ship's reading and the counts (Boarding.Reset calls it, after its covers).</summary>
            public static void Reset()
            {
                threats.Clear();
                drop.Clear();
                notes.Clear();
                parties.Clear();
                awake.Clear();
                waterLeases.Clear();
                reasons.Clear();
                exits.Clear();
                spareAt = double.NaN;
                ResetShort();
                waterTick = 0;
                LastTick = LiveSince = double.NaN;
                wasLive = stayWas = false;
                stayOpenedAt = double.NegativeInfinity;
                Covered = 0;
                DeadLetters = 0;
                Diff = 0;
                Requests = 0;
                Nobody = 0;
                names.Clear();
            }
        }

        /// <summary>2.22.5 (C0): carries a ranged weapon with rounds (the kit reading, at most a second old; without the suit test).</summary>
        internal static bool Armed(Character c) => c != null && ArmedNow(c);
    }
}
