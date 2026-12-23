// 2.22.2 K3 (SPEC-2.22.2-ADDENDUM §20.1): the boarding party's publisher. A conscious player of ours on an enemy vessel (or
// in the water at it with a weapon in hand) whose incident is Working, Contained or Recovered, with able hostiles aboard,
// gets <IncidentFixes boardhands> Boarding offers in the Life layer; the board's solve picks who follows (Boarding.Board.cs).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The boarding party (§20.1): offers to follow and cover a player of ours aboard an enemy vessel, published once a second
    /// from EnemyVessel.Feed (only while &lt;IncidentFixes enemyvessel&gt; is on), withdrawn when he is out of it, and blocked
    /// while the vessel's turrets still fire (§19.4). Its kind's callbacks are in Boarding.Board.cs.
    /// </summary>
    internal static partial class Boarding
    {
        /// <summary>The journal tag ("[CWP 登艦]").</summary>
        internal const string Tag = "登艦";
        /// <summary>Why a cell is infeasible and an offer blocked while the vessel's incident is Working (§19.4).</summary>
        internal const string Firing = "敵船砲塔還在開火";

        /// <summary>
        /// 2.22.2 review fix: a Boarding or Extract lease that ended for danger (the risk abort's "太危險：…") or because the
        /// vessel fires again (<see cref="Firing"/>) sends its holder home instead of leaving it out there as a reinforcement.
        /// </summary>
        internal static bool Retreats(string why) =>
            why != null && (why.StartsWith(Actuator.RiskWhy, System.StringComparison.Ordinal) || why == Firing);
        /// <summary>The Life offers' value (as every Life publisher: Casualty.Board, BuddyAid.ToAir).</summary>
        internal const float LifeValue = 400f;
        /// <summary>The offers' time to live (s): published again every second.</summary>
        private const float Ttl = 3f;
        /// <summary>APPROX (A13): q's floor (a player aboard a vessel with hostiles is never safe).</summary>
        private const float MinQ = 0.2f;
        /// <summary>APPROX (A13): q's ceiling (one hand more can't make the player certain to live).</summary>
        private const float MaxQ = 0.9f;
        /// <summary>APPROX (A13): d, the seconds of cover at the site (Weights.WorkBoarding through WorkOf).</summary>
        internal static float CoverSeconds => Weights.Default.WorkOf(WorkKind.Boarding);
        /// <summary>APPROX (A13): the clock (s) of a player taking no damage.</summary>
        private const float QuietClock = 60f;
        /// <summary>The window (s) of the player's damage rate.</summary>
        private const double RateWindow = 10.0;
        /// <summary>Vanilla's floor: a monster weaker than this is no threat (EventManager.cs:1085, Ref R48).</summary>
        private const float MinCombatStrength = 20f;
        /// <summary>A player in the water counts hostiles this close to him (px) as next to him.</summary>
        private const float NearReach = 800f;

        /// <summary>One covered player: his vessel and the keys published for him.</summary>
        internal sealed class Cover
        {
            /// <summary>The player.</summary>
            public Character Player;
            /// <summary>The enemy vessel (sub id) he is on or at.</summary>
            public int Vessel;
            /// <summary>The vessel's name.</summary>
            public string VesselName = "";
            /// <summary>Keys published (sub 1..Hands).</summary>
            public int Hands;
            /// <summary>Able hostiles aboard the vessel.</summary>
            public int Aboard;
            /// <summary>Able hostiles in his room and the next (or near him in the water).</summary>
            public int Near;
            /// <summary>The vessel's incident is Working (the offers are blocked).</summary>
            public bool Blocked;
            /// <summary>Last seen this tick.</summary>
            public long Tick;
            /// <summary>2.22.5 (W1): the water publisher's tick that last published it (a cover with <see cref="Vessel"/> 0).</summary>
            public long WaterTick;
            /// <summary>2.22.5 (W1): why a water cover's offers are blocked now (StayInside, a turret lane); null: they are not.</summary>
            public string BlockWhy;
            /// <summary>2.22.5 (W1): the water spell it belongs to (counts, lines); null for a cover the vessel publisher made.</summary>
            public Water.Episode Episode;
            /// <summary>2.25.1: a water cover only to bring him home (down, nobody hostile near): one bot, no gun asked for.</summary>
            public bool Fetch;
        }

        /// <summary>The covered players, by character id.</summary>
        private static Dictionary<int, Cover> covers => Mine.covers;
        /// <summary>Each covered player's vitality samples (game seconds, vitality), oldest first, at most <see cref="RateWindow"/> old.</summary>
        private static Dictionary<int, Queue<(double At, float Vitality)>> samples => Mine.samples;
        /// <summary>Scratch: the covers to drop this tick.</summary>
        private static readonly List<int> dropping = new List<int>();
        /// <summary>The publish counter.</summary>
        private static ref long tick => ref Mine.tick;
        /// <summary>2.22.5 (W1): game seconds of the vessel publisher's last run (its covers are fresh only that second).</summary>
        private static ref double vesselAt => ref Mine.vesselAt;
        /// <summary>2.22.5 (W1): game seconds of the abort's last run (the water tick runs it when the vessel publisher did not).</summary>
        private static ref double watchedAt => ref Mine.watchedAt;

        /// <summary>Boarding leases granted this round (the round line).</summary>
        internal static int Grants { get => Mine.Grants; private set => Mine.Grants = value; }

        /// <summary>Round start: forgets the covered players, the samples and the counts (Escort.Reset).</summary>
        internal static void Reset()
        {
            covers.Clear();
            samples.Clear();
            dropping.Clear();
            kits.Clear();
            overSince.Clear();
            said.Clear();
            tick = 0;
            Grants = 0;
            ResetTenure();
            vesselAt = watchedAt = double.NaN;
            armed.Clear();
            guns.Clear();
            // 2.22.5 (W1): the water publisher's cache, spells and counts.
            Water.Reset();
        }

        /// <summary>
        /// Once a second (EnemyVessel.Feed): every player of ours who wants cover gets his offers (blocked while the vessel's
        /// turrets fire); a player who no longer does has them resolved. Off (the Boarding kind or the board): nothing is
        /// published, and what was is resolved (vanilla acts).
        /// </summary>
        internal static void Publish(double now)
        {
            if (!Config.IsAuthority) { return; }
            tick++;
            vesselAt = now;
            bool on = WorkBoard.IsOn(WorkKind.Boarding);
            if (on)
            {
                foreach (var c in Character.CharacterList)
                {
                    if (!PlayerWatch.IsHuman(c) || !Sides.IsCrew(c)) { continue; }
                    var vessel = Wants(c, out var state);
                    if (vessel == null) { continue; }
                    PublishFor(c, vessel, state, now);
                }
            }
            dropping.Clear();
            foreach (var cover in covers.Values)
            {
                // 2.22.5 (W1): a water cover (Vessel 0) is the water publisher's; it sweeps its own (none exist with waterparty off).
                if (cover.Vessel != 0 && cover.Tick != tick) { dropping.Add(cover.Player.ID); }
            }
            foreach (int id in dropping)
            {
                // 2.22.5 (W1, §3.1 "Covers"): a player who swims from the vessel into the water keeps his keys: the water
                // publisher takes the cover over (same keys, so the lease carries on) when he is its charge now.
                if (on && Water.TakeOver(covers[id], now)) { continue; }
                Withdraw(covers[id], 0, on ? "玩家不需要掩護了" : "登艦支援關閉");
                covers.Remove(id);
                samples.Remove(id);
            }
            Watch(now);
        }

        /// <summary>
        /// The enemy vessel <paramref name="player"/> needs cover on (null: none): he is on it, or in the water at it with a
        /// weapon in hand; its incident is Working, Contained or Recovered; able hostiles are aboard; and he is conscious, or
        /// down while the party already holds his offers or an Extract lease holds him (the party never leaves him alone).
        /// 2.22.6.1 H6 (&lt;IncidentFixes boardwater&gt;): in the water at it whatever is in his hands, when his cover is held
        /// or he is within Sides.NearHull of it (on 12-18 a plasma cutter in hand made it a water cover, which the stay window
        /// blocked and recalled after the vessel was contained: 「禁止出艙：敵船開火中」, nobody reached him).
        /// </summary>
        private static Submarine Wants(Character player, out IncidentState state)
        {
            state = IncidentState.Closed;
            var vessel = Sides.VesselOf(player);
            if (vessel == null) { return null; }
            bool inWater = (player.CurrentHull ?? player.AnimController?.CurrentHull) == null;
            if (inWater && !HoldsWeapon(player) &&
                !(Fixes.BoardWater.On && (HeldFor(player) || Sides.HullDistance(vessel, player.WorldPosition) <= Sides.NearHull))) { return null; }
            if (IncidentBook.State(IncidentKind.EnemyVessel, vessel.ID) is not IncidentState s ||
                s is not (IncidentState.Working or IncidentState.Contained or IncidentState.Recovered)) { return null; }
            state = s;
            if (HostilesAboard(vessel) == 0) { return null; }
            if (player.IsIncapacitated && !HeldFor(player) && Leases.Holder(new WorkKey(WorkKind.Extract, player.ID)) == null) { return null; }
            return vessel;
        }

        /// <summary>A weapon in one of the player's hands (Weapons.IsWeapon).</summary>
        private static bool HoldsWeapon(Character c)
        {
            foreach (var item in c.HeldItems)
            {
                if (item != null && Weapons.IsWeapon(item)) { return true; }
            }
            return false;
        }

        /// <summary>One of the player's Boarding offers is held by a bot.</summary>
        private static bool HeldFor(Character player) => HolderFor(player) != null;

        /// <summary>The bot that holds the first of the player's Boarding offers that is held (null: none).</summary>
        internal static Character HolderFor(Character player)
        {
            if (player == null || !covers.TryGetValue(player.ID, out var cover)) { return null; }
            for (int i = 1; i <= cover.Hands; i++)
            {
                if (Leases.Holder(KeyOf(player, i))?.Bot is Character bot) { return bot; }
            }
            return null;
        }

        /// <summary>The Boarding key of the player's <paramref name="hand"/>-th place in the party (§20.1: sub = 1..boardhands).</summary>
        internal static WorkKey KeyOf(Character player, int hand) => new WorkKey(WorkKind.Boarding, player?.ID ?? 0, hand);

        /// <summary>
        /// The player's offers: S = 1, q from the hostiles next to him, the clock from his damage rate, d = 30 s (APPROX A13,
        /// SPEC-2.22.2-ADDENDUM §20.1); blocked while the vessel is Working.
        /// </summary>
        private static void PublishFor(Character player, Submarine vessel, IncidentState state, double now)
        {
            if (!covers.TryGetValue(player.ID, out var cover))
            {
                cover = new Cover { Player = player };
                covers[player.ID] = cover;
            }
            var hull = player.CurrentHull ?? player.AnimController?.CurrentHull;
            // 2.22.5 (W1): a water cover of his becomes the vessel's (same keys: a holder carries on).
            cover.Vessel = vessel.ID;
            cover.BlockWhy = null;
            cover.VesselName = vessel.Info?.Name ?? $"#{vessel.ID}";
            cover.Aboard = HostilesAboard(vessel);
            cover.Near = HostilesNear(vessel, hull, player.WorldPosition);
            cover.Blocked = state == IncidentState.Working;
            cover.Tick = tick;
            // APPROX (A13): each able hostile in the player's room or the next adds Weights.BoardThreat to q.
            float q = Math.Clamp(cover.Near * Weights.Default.BoardThreat, MinQ, MaxQ);
            float clock = Clock(player, now);
            var stake = new Stake(Layer.Life, 1f, q, CoverSeconds);
            var needs = WorkNeeds.Far | WorkNeeds.Armed | WorkNeeds.ForPlayer;
            string room = hull != null ? HullChart.RoomName(hull) : "船外";
            int hands = Math.Max(1, (int)Math.Round(Fixes.BoardHands.Value));
            for (int i = 1; i <= hands; i++)
            {
                var key = KeyOf(player, i);
                var offer = new WorkOffer(key, $"登艦掩護 {player.Name}（敵船 {cover.VesselName} {room}）", "敵船", LifeValue, clock, hull?.ID ?? 0,
                    WorkClass.Life, needs, Continuity.Discrete, ttl: Ttl, stake: stake);
                try
                {
                    WorkFeed.Publish(offer);
                    WorkFeed.Block(key, cover.Blocked ? Firing : null, WhyId.Lane); // 2.22.10 (NOTES-K1 §2): the reason id
                }
                catch (Exception e) { WorkBoard.Strike(WorkKind.Boarding, e); }
            }
            // A smaller <IncidentFixes boardhands> since the last tick: the places beyond it go.
            if (cover.Hands > hands) { Withdraw(cover, hands, "登艦人數調低"); }
            cover.Hands = hands;
        }

        /// <summary>Resolves the player's keys above <paramref name="keep"/> (Gone: no longer needed).</summary>
        private static void Withdraw(Cover cover, int keep, string why)
        {
            for (int i = keep + 1; i <= cover.Hands; i++)
            {
                try { WorkFeed.Resolve(KeyOf(cover.Player, i), WorkOutcome.Gone, why); }
                catch (Exception e) { WorkBoard.Strike(WorkKind.Boarding, e); }
            }
        }

        /// <summary>
        /// APPROX (A13): the player's clock, his vitality over his damage rate in the last 10 s (§20.1), or 60 s while he
        /// takes none. Vitality is vanilla's (Character.Vitality, ds_all.cs 3414 @ v1.15.40.0).
        /// </summary>
        private static float Clock(Character player, double now)
        {
            if (!samples.TryGetValue(player.ID, out var queue))
            {
                queue = new Queue<(double, float)>();
                samples[player.ID] = queue;
            }
            float vitality = player.Vitality;
            queue.Enqueue((now, vitality));
            while (queue.Count > 1 && now - queue.Peek().At > RateWindow) { queue.Dequeue(); }
            var first = queue.Peek();
            double span = now - first.At;
            if (span <= 0.0) { return QuietClock; }
            double rate = (first.Vitality - vitality) / span;
            if (rate <= 0.0) { return QuietClock; }
            return (float)Math.Max(1.0, Math.Max(0f, vitality) / rate);
        }

        /// <summary>Able hostiles (Sides.AbleHostile) in the vessel's rooms.</summary>
        internal static int HostilesAboard(Submarine vessel)
        {
            int n = 0;
            foreach (var c in Character.CharacterList)
            {
                if (Sides.AbleHostile(c) && (c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine == vessel) { n++; }
            }
            return n;
        }

        /// <summary>
        /// Able hostiles aboard the vessel in <paramref name="hull"/> or a room a gap of it links to (Hull.ConnectedGaps,
        /// ds_all.cs 53661; MapEntity.linkedTo 149932 @ v1.15.40.0); with no hull (in the water), those within
        /// <see cref="NearReach"/> of <paramref name="at"/>.
        /// </summary>
        internal static int HostilesNear(Submarine vessel, Hull hull, Microsoft.Xna.Framework.Vector2 at)
        {
            int n = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!Sides.AbleHostile(c)) { continue; }
                var where = c.CurrentHull ?? c.AnimController?.CurrentHull;
                if (hull != null ? Adjacent(hull, where) : where?.Submarine == vessel && Microsoft.Xna.Framework.Vector2.Distance(c.WorldPosition, at) <= NearReach) { n++; }
            }
            return n;
        }

        /// <summary><paramref name="other"/> is <paramref name="hull"/> or a room one of its gaps links to.</summary>
        internal static bool Adjacent(Hull hull, Hull other)
        {
            if (hull == null || other == null) { return false; }
            if (hull == other) { return true; }
            foreach (var gap in hull.ConnectedGaps)
            {
                if (gap != null && gap.linkedTo.Contains(other)) { return true; }
            }
            return false;
        }

        /// <summary>The covered player a Boarding key names (null: not covered now).</summary>
        private static Cover CoverOf(WorkKey key) => covers.TryGetValue(key.Target, out var cover) ? cover : null;
    }
}
