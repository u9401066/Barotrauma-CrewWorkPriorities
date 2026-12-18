// contract 2.22.5 C0 (SPEC-2.22.5 §3.1 W1/W3, §4.3); 2.22.5 K1: written. Frozen surface: Tick, Danger, Covered, DeadLetters,
// Diff, Covers, Reset and Boarding.Armed. Wiring: Tick in phase 4 after ShipMode.Tick (App/Wiring.cs IncidentsAndShipMode, both
// slicer modes), Danger as HazardMap.HostileOutside (App/RiskSources.cs). Only while <IncidentFixes waterparty> is on; it does
// not depend on enemyvessel. Off: nothing here runs (2.22.4), and a water cover left from before is withdrawn once.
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
            /// <summary>Vanilla's floor: a monster weaker than this is no threat (EventManager.cs:1085, Ref R48).</summary>
            private const float MinCombatStrength = 20f;
            /// <summary>Vanilla's outside danger scale: CombatStrength / 5000 ("a Crawler 0.02, a Hammerhead 0.1"; EventManager.cs:1104, Ref R48).</summary>
            private const float OutsideDangerScale = 5000f;
            /// <summary>World pixels per metre (waterrange is in metres).</summary>
            private const float PixelsPerMetre = 100f;
            /// <summary>q's floor when the charge or a mate within range is down (HelpRule's "down" cases, §3.1).</summary>
            private const float DownedQ = 0.5f;
            /// <summary>A held cover stays published this long after its need lapsed (stability: no flap at the range's edge).</summary>
            private const double HoldNeed = 10.0;

            /// <summary>The cached threats this second.</summary>
            private static readonly List<Character> threats = new List<Character>();
            /// <summary>Each threat's weight in armed humans × BoardThreat (§3.1 Stake).</summary>
            private static float[] weight = new float[16];
            /// <summary>Each threat's outside danger (§3.1 W3: CombatStrength / 5000, or WaterHumanDanger).</summary>
            private static float[] danger = new float[16];
            /// <summary>Each threat's world position at the cache's build.</summary>
            private static Vector2[] where = new Vector2[16];
            /// <summary>Each threat's room (null in the water).</summary>
            private static Hull[] hullOf = new Hull[16];
            /// <summary>The HazardMap query each threat was last counted in (each counts once per appraisal).</summary>
            private static int[] counted = new int[16];
            /// <summary>The three threats nearest the charge being read (indices into the cache; -1 none).</summary>
            private static readonly int[] nearest = new int[3];
            /// <summary>The distances² of <see cref="nearest"/>.</summary>
            private static readonly float[] nearestD = new float[3];
            /// <summary>Scratch: the water covers the sweep drops this tick.</summary>
            private static readonly List<int> drop = new List<int>();
            /// <summary>The water publisher's tick counter.</summary>
            private static long waterTick;
            /// <summary>The publisher was live at the last tick.</summary>
            private static bool wasLive;
            /// <summary>The perf slot (§11: ≤ 0.3 ms a second with ≤ 15 crew and ≤ 80 characters).</summary>
            private static readonly Perf.Slot perf = Perf.Own("開放水域");

            /// <summary>Game seconds of the last tick while waterparty was on (the self-check asks that it runs).</summary>
            internal static double LastTick { get; private set; } = double.NaN;
            /// <summary>Game seconds the publisher last went live this round (NaN: not yet; the self-check's old-rule sorties).</summary>
            internal static double LiveSince { get; private set; } = double.NaN;
            /// <summary>Charges someone was granted to this round (the round line's 有人去).</summary>
            public static int Covered { get; private set; }
            /// <summary>Water offers that went dead-letter this round (死信), one per spell.</summary>
            public static int DeadLetters { get; private set; }
            /// <summary>Disagreements of the old HelpRule shadow with the board this round (舊規則不同; Escort.ShadowHelp adds them through <see cref="NoteDiff"/>).</summary>
            public static int Diff { get; private set; }
            /// <summary>Spells of a charge needing help this round (the round line's 求援 N).</summary>
            internal static int Requests { get; private set; }

            /// <summary>
            /// The water offers are published (W1): waterparty, the Boarding kind (&lt;IncidentFixes boarding&gt;) and the board
            /// on for it, on the server. Escort.Reinforce skips its own send loop only while this holds.
            /// </summary>
            internal static bool Live => Config.IsAuthority && Fixes.IncidentWaterParty.On && Fixes.IncidentBoarding.On && WorkBoard.IsOn(WorkKind.Boarding);

            /// <summary>Once a second (phase 4): build the threat cache, then publish the water offers, sweep, lines, and the abort.</summary>
            public static void Tick(double now)
            {
                if (!Config.IsAuthority) { return; }
                if (!Fixes.IncidentWaterParty.On)
                {
                    // Off (2.22.4): nothing runs; a water cover left from before is withdrawn once.
                    threats.Clear();
                    wasLive = false;
                    if (WaterCovers() > 0) { Sweep(false); }
                    return;
                }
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
                    float wt, dg;
                    if (c.IsHuman)
                    {
                        // APPROX (A31): an armed human outside, BoardThreat as aboard a vessel, WaterHumanDanger outside.
                        wt = w.BoardThreat;
                        dg = w.WaterHumanDanger;
                    }
                    else if (c.AIController is EnemyAIController ai && ai.CombatStrength >= MinCombatStrength)
                    {
                        // APPROX (A34): a monster weighs as min(3, CombatStrength / 100) armed humans; its outside danger is vanilla's.
                        wt = w.BoardThreat * Math.Min(w.WaterMonsterCap, ai.CombatStrength / w.WaterMonsterScale);
                        dg = ai.CombatStrength / OutsideDangerScale;
                    }
                    else { continue; }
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
                if (c.IsIncapacitated ? WorldState.Unplaced(c) : !PlayerWatch.IsHuman(c)) { return false; }
                if (!Escort.IsAway(c)) { return false; }
                var place = Sides.PlaceOf(c);
                if (place is Place.Home or Place.Station or Place.EnemyVessel or Place.Away) { return false; }
                // 2.22.5 review (water-8): the respawn shuttle (Place.OtherVessel, TeamID None) is ours: nobody swims out to it.
                // Ref R63: Submarine.cs IsRespawnShuttle :383 @ v1.15.40.0.
                if ((c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine is Submarine { IsRespawnShuttle: true }) { return false; }
                return Escort.DistanceToCrewSub(c.WorldPosition) <= Escort.Settings.ReinforceRange;
            }

            /// <summary>Every charge: its threats and fighters read, the rule applied, its offers published (or held, or none).</summary>
            private static void Scan(double now)
            {
                var w = Weights.Default;
                float range = Fixes.WaterRange.Value * PixelsPerMetre;
                int hands = Math.Min(Math.Max(1, (int)Math.Round(Fixes.BoardHands.Value)), Escort.Settings.Reinforcements);
                bool reinforce = Escort.Settings.Reinforce && hands > 0;
                string stay = StayInside.Holds;
                NoteStay(stay, now);
                foreach (var c in Character.CharacterList)
                {
                    if (!IsCharge(c)) { continue; }
                    covers.TryGetValue(c.ID, out var cover);
                    // The vessel publisher covered him this second: its offers (a stale vessel cover, enemyvessel off, is ours).
                    if (cover != null && cover.Vessel != 0 && now - vesselAt < 0.5) { continue; }
                    int n = Read(c, range, out float sum, out int fighters, out bool mateDown);
                    float qRaw = sum - w.BoardThreat * fighters;
                    bool down = c.IsIncapacitated;
                    // §3.1: no threat near, or q_raw ≤ 0 with the charge up: he copes. Down with a threat near: always.
                    bool need = reinforce && n > 0 && (qRaw > 0f || down);
                    bool hold = cover?.Episode != null && HeldFor(c) && now - cover.Episode.LastNeed < HoldNeed;
                    Remember(c, qRaw, n, need, now);
                    if (!need && !hold) { continue; }
                    float q = need ? Math.Clamp(qRaw, MinQ, MaxQ) : cover.Episode.Q;
                    if (down || mateDown) { q = Math.Max(q, DownedQ); }
                    // 2.22.6.1 H6 (boardwater): at an enemy vessel already contained, the stay window neither blocks nor recalls.
                    Publish(c, cover, q, qRaw, n, need, Math.Max(1, hands), StayWaived(c) ? null : stay, now);
                }
                RankPlaces();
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
                    if (c.IsIncapacitated)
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
            private static void Publish(Character c, Cover cover, float q, float qRaw, int n, bool need, int hands, string stay, double now)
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
                var needs = WorkNeeds.Far | WorkNeeds.Armed | (PlayerWatch.IsHuman(c) ? WorkNeeds.ForPlayer : WorkNeeds.None);
                float clock = Clock(c, now);
                string label = $"船外支援 {c.Name}（{PlaceWords(c)}）";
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
                        WorkFeed.Block(key, holder == null ? cover.BlockWhy : null);
                        // 2.22.5 review (water-3): only an unheld place open on the feed competes for the spare hands.
                        if (holder == null && cover.BlockWhy == null) { Wanted(key, i, q); }
                    }
                    catch (Exception e) { WorkBoard.Strike(WorkKind.Boarding, e); }
                }
                if (cover.Hands > hands) { Withdraw(cover, hands, "支援人數調低"); }
                cover.Hands = hands;
                var by = EscortOf(c) ?? (c.IsIncapacitated ? null : c);
                for (int k = 0; k < 3; k++)
                {
                    if (nearest[k] >= 0) { FieldsOfFire.RequestCover(threats[nearest[k]], by ?? c, "船外的人被圍"); }
                }
                if (!ep.Asked)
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
                waterLeases.Clear();
                reasons.Clear();
                ranks.Clear();
                wants.Clear();
                fit.Clear();
                exits.Clear();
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
