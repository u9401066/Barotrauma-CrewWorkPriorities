// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.4), written by K2 (the terms from the game's hazards; App/RiskSources.cs
// connects the feature inputs). Frozen: RiskOf (K4's Actuator.Watch, the risk abort of §4.7) and Route. CWP102: no float
// literal here other than 0, 1, 0.5. The per-frame facts of rooms and bots: HazardMap.Facts.cs. 2.22.5 K1 (SPEC-2.22.5 §3.1
// W3): the outside hostile term (HostileOutside, only while <IncidentFixes waterparty> is on) and AppraiseOutside; Ref R48.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The hazards a rescuer meets (2.22.2 §4.4): per room on a route and at the site, the risk terms (pressure, drowning, low
    /// air, fire, radiation, hostiles, firing lanes), and the hard rules (no outside leg while the stay-inside window is open;
    /// no crushing room without protection). The game side of <see cref="Risk"/>; every term APPROX A4.
    /// </summary>
    internal static partial class HazardMap
    {
        /// <summary>The firing lane at a world point for this bot (App/RiskSources: FiringLanes): 0 none, 1 guarded, 2 unguarded.</summary>
        public static Func<Vector2, Character, int> LaneAt = (p, c) => 0;
        /// <summary>Why nobody may go outside now (App/RiskSources: StayInside's window, hotfix 2.22.0.1); null: they may.</summary>
        public static Func<string> OutsideBarred = () => null;
        /// <summary>A radiation hazard over the room for this bot (App/RiskSources: Hazards): 0 none, 1 harmful, 2 lethal.</summary>
        public static Func<Character, Hull, int> RadiationAt = (c, h) => 0;
        /// <summary>
        /// 2.22.5 (C0, SPEC-2.22.5 §3.1 W3; K1): the outside hostile danger at a world point from the per-second threat cache
        /// (App/RiskSources: Boarding.Water.Danger), 0..1; read only while &lt;IncidentFixes waterparty&gt; is on (K1), so with it
        /// off every risk number is 2.22.4's.
        /// </summary>
        public static Func<Vector2, float> HostileOutside = p => 0f;

        /// <summary>Hard-rule words: an outside leg while the enemy craft fires.</summary>
        public const string BarredOutside = "禁止出艙：敵船開火中";
        /// <summary>Hard-rule words: a crushing room or the open water without pressure protection.</summary>
        public const string Crushing = "水壓致死，沒有潛水衣";

        /// <summary>The risk terms for <paramref name="bot"/> walking to <paramref name="toHull"/> and working there <paramref name="workSeconds"/>.</summary>
        public static RiskParts Route(Character bot, int toHull, float workSeconds) => Appraise(bot, toHull, workSeconds, running: false, fireWork: false, out _);

        /// <summary>The risk now of the rest of a lease's route and its site (the abort of §4.7): the route from where the bot is, the whole work time.</summary>
        public static RiskParts RiskOf(Character bot, BoardLease lease)
        {
            if (bot == null || lease == null) { return default; }
            var offer = lease.Offer;
            var stake = Stakes.Resolve(offer, Aboard());
            return Appraise(bot, offer.SiteHull, stake.WorkSeconds, running: stake.Layer != Layer.Rest, fireWork: offer.Key.Kind == WorkKind.FireTeam, out _);
        }

        /// <summary>
        /// The terms of one route (§4.4): along vanilla's cached route each room's exposure is its share of the walk at the
        /// bot's speed, the site adds the work time, the room the bot starts in counts only as the site (APPROX A4: the risk
        /// the task adds); until the route is known, the start room gets half the chart's walk and
        /// the site the other half and the work (APPROX A10). <paramref name="fireWork"/>: the work is fighting the site's fire
        /// (its flames are the job, at extinguisher range, not a hazard of it). <paramref name="block"/>: a hard rule broken
        /// (<see cref="BarredOutside"/>, <see cref="Crushing"/>), else null. All zero with &lt;BoardFixes risk&gt; off.
        /// </summary>
        internal static RiskParts Appraise(Character bot, int toHull, float workSeconds, bool running, bool fireWork, out string block)
        {
            block = null;
            if (!Fixes.Risk.On || bot == null) { return default; }
            var route = PathCache.Find(bot, toHull, running, out _, out float speed);
            return Appraise(bot, toHull, workSeconds, fireWork, route, speed, out block);
        }

        /// <summary>
        /// As <see cref="Appraise(Character, int, float, bool, bool, out string)"/> on a route the caller already has from
        /// PathCache.Find (2.22.2 review: the board's appraisal asked the cache twice per bidder).
        /// </summary>
        internal static RiskParts Appraise(Character bot, int toHull, float workSeconds, bool fireWork, PathCache.Route route, float speed, out string block)
        {
            block = null;
            if (!Fixes.Risk.On || bot == null) { return default; }
            var w = Weights.Default;
            var me = Facts(bot);
            var site = Leases.HullOf(toHull);
            var sum = new Survival();
            float work = Math.Max(0f, float.IsNaN(workSeconds) ? 0f : workSeconds);
            if (route != null && !route.Unreachable)
            {
                bool siteSeen = false;
                int start = bot.CurrentHull?.ID ?? 0;
                for (int i = 0; i < route.Hulls.Length; i++)
                {
                    bool atSite = route.Hulls[i] == toHull;
                    siteSeen |= atSite;
                    // APPROX A4 (marginal risk): the walk out of the room the bot is already in isn't the task's risk.
                    if (!atSite && route.Hulls[i] == start) { continue; }
                    Room(ref sum, bot, me, Leases.HullOf(route.Hulls[i]), route.Lengths[i] / speed + (atSite ? work : 0f), fireWork && atSite, w, ref block);
                }
                if (!siteSeen) { Room(ref sum, bot, me, site, work, fireWork, w, ref block); }
                if (route.Outside > 0f) { Outside(ref sum, bot, me, route.Outside / speed, route.OutsideNodes, w, ref block); }
                return sum.Parts();
            }
            // APPROX A10: the model's walk, half in the start room, half at the site.
            var from = bot.CurrentHull;
            float walk = site == null || from == site ? 0f : HullChart.Seconds(bot, site);
            if (float.IsNaN(walk) || float.IsInfinity(walk)) { walk = 0f; }
            // The start room's half isn't counted (APPROX A4, marginal risk: the bot is there anyway); outside it is.
            if (from == null) { Outside(ref sum, bot, me, walk * 0.5f, null, w, ref block); }
            if (site != null) { Room(ref sum, bot, me, site, walk * 0.5f + work, fireWork, w, ref block); }
            return sum.Parts();
        }

        /// <summary>
        /// 2.22.5 (SPEC-2.22.5 §3.1 feasibility 7, W3): the terms of a water sortie: the walk aboard to <paramref name="exitHull"/>
        /// (0: none, the bot is outside already: the swim from where it is), then the straight swim to <paramref name="target"/>
        /// (APPROX A30) and <paramref name="workSeconds"/> there, with the outside terms and the hostile term (<see
        /// cref="HostileOutside"/>) over points along the line at Weights.HostileReach apart (at most <see cref="SwimPoints"/>,
        /// the target last). A bot aboard is read suited for the swim: the water way only lets it go with a suit worn or to be
        /// had before the exit. 2.22.5 recheck 4 (r4b-3): only aboard a home sub; a bot in a room elsewhere (a wreck, a ruin,
        /// an outpost) is read with its own facts for that room over <paramref name="workSeconds"/> (lethal pressure, water,
        /// fire: the abort reads them), the leg on to the target still as a suited swim (APPROX A30: its rooms are read
        /// as it reaches them). <paramref name="block"/>: a hard rule broken. All zero with &lt;BoardFixes risk&gt; off.
        /// </summary>
        /// <remarks>2.22.6.1 H6: <paramref name="stayWaived"/> (a water cover at an enemy vessel already contained): the swim is not barred by the stay window.</remarks>
        public static RiskParts AppraiseOutside(Character bot, int exitHull, Vector2 target, float workSeconds, out string block, bool stayWaived = false)
        {
            block = null;
            if (!Fixes.Risk.On || bot == null) { return default; }
            var w = Weights.Default;
            var me = Facts(bot);
            var from = bot.WorldPosition;
            var inside = default(RiskParts);
            var sum = new Survival();
            if (bot.CurrentHull is Hull room)
            {
                bool home = HomeScope.IsAtHome(bot);
                // r4b-3: not its hostiles: the hostile reading stays the swim's (HostileOutside on the line to the charge), as before.
                if (!home) { Room(ref sum, bot, me, room, Math.Max(0f, float.IsNaN(workSeconds) ? 0f : workSeconds), false, w, ref block, hostiles: false); }
                me = new BotFacts(true, true, me.Breath, me.BurnProtection, me.MaxVitality, me.Frailty, me.Armed, me.Armour);
                if (home && Leases.HullOf(exitHull) is Hull exit)
                {
                    inside = Appraise(bot, exitHull, 0f, running: true, fireWork: false, out block);
                    from = exit.WorldPosition;
                }
            }
            // APPROX (A30): the outside leg is a straight swim (the chart's straight line when it doesn't know the water).
            float swim = HullChart.Seconds(from, target, suited: me.Protected);
            if (float.IsNaN(swim) || float.IsInfinity(swim)) { swim = 0f; }
            Swim(ref sum, bot, me, swim + Math.Max(0f, float.IsNaN(workSeconds) ? 0f : workSeconds), from, target, w, ref block, stayWaived);
            return Risk.Join(inside, sum.Parts());
        }

        /// <summary>The most points the swim's lanes and hostile term are read at (§11: ≤ 10 per appraisal).</summary>
        private const int SwimPoints = 10;
        /// <summary>A route's outside nodes the hostile term reads: every this many, and the last (§3.1 W3).</summary>
        private const int NodeStride = 4;

        /// <summary>
        /// 2.22.5 (W3): the HazardMap query the hostile term is read in (bumped per appraisal's outside part), so a cached
        /// threat near several of its points counts once (Boarding.Water.Danger keys on it).
        /// </summary>
        internal static int HostileQuery { get; private set; }

        /// <summary>The straight swim's terms (APPROX A30): the outside hard rules, pressure, drowning, the lanes and the hostile term along it.</summary>
        private static void Swim(ref Survival sum, Character bot, in BotFacts me, float e, Vector2 from, Vector2 to, Weights w, ref string block, bool stayWaived = false)
        {
            if (!stayWaived && OutsideBarred() != null) { block ??= BarredOutside; }
            if (!me.Protected)
            {
                sum.Pressure(1f);
                block ??= Crushing;
            }
            if (!me.Gear) { sum.Drowning(Risk.Drowning(e, me.Breath)); }
            float reach = Math.Max(1f, w.HostileReach);
            int count = Math.Min(SwimPoints, Math.Max(1, (int)Math.Ceiling(Vector2.Distance(from, to) / reach)));
            bool hostile = Fixes.IncidentWaterParty.On;
            if (hostile) { HostileQuery++; }
            int worst = 0;
            float danger = 0f;
            for (int i = 1; i <= count; i++)
            {
                var p = Vector2.Lerp(from, to, (float)i / count);
                if (worst < 2) { worst = Math.Max(worst, LaneAt(p, bot)); }
                if (hostile) { danger += HostileOutside(p); }
            }
            Lanes(ref sum, worst, w);
            if (hostile) { sum.Hostile(Math.Min(1f, danger)); }
        }

        /// <summary>
        /// 2.22.5 (W3): the hostile term of a route's outside part, read only while &lt;IncidentFixes waterparty&gt; is on:
        /// the cached threats' danger at every <see cref="NodeStride"/>-th node and the last (or, with no nodes, at the bot
        /// when it is outside: APPROX A10's branch), each threat once (<see cref="HostileQuery"/>), at most 1.
        /// </summary>
        private static float HostileAlong(Character bot, Vector2[] nodes, Vector2 origin)
        {
            HostileQuery++;
            float danger = 0f;
            if (nodes == null || nodes.Length == 0)
            {
                return bot.CurrentHull == null ? Math.Min(1f, HostileOutside(bot.WorldPosition)) : 0f;
            }
            int last = nodes.Length - 1;
            for (int i = 0; i < nodes.Length; i += NodeStride) { danger += HostileOutside(nodes[i] + origin); }
            if (last % NodeStride != 0) { danger += HostileOutside(nodes[last] + origin); }
            return Math.Min(1f, danger);
        }

        /// <summary>One room's terms for <paramref name="e"/> seconds in it (<paramref name="hostiles"/> false: without its hostile term, r4b-3).</summary>
        private static void Room(ref Survival sum, Character bot, in BotFacts me, Hull hull, float e, bool fireWork, Weights w, ref string block, bool hostiles = true)
        {
            if (hull == null || e < 0f) { return; }
            var f = Facts(hull);
            if (f.Lethal && !me.Protected)
            {
                sum.Pressure(1f);
                block ??= Crushing;
            }
            if (!me.Gear && f.Water >= w.FullRoom) { sum.Drowning(Risk.Drowning(e, me.Breath)); }
            if (!me.Gear && f.Oxygen < w.LowOxygen) { sum.LowAir(Risk.LowAir(e, w)); }
            if (f.Fire > 0f && !fireWork)
            {
                // APPROX A4: vanilla's burn grows with the square root of the flames; linear here, scaled by protection and frailty.
                // Ref R16: Barotrauma/BarotraumaShared/SharedSource/Map/FireSource.cs:364-381 @ v1.15.40.0 (DamageCharacters).
                sum.Fire(Risk.Dose(f.Fire * w.BurnPerSize * e * (1f - me.BurnProtection) * me.Frailty, me.MaxVitality));
            }
            int rad = RadiationAt(bot, hull);
            if (rad >= 2) { sum.Radiation(1f); }
            else if (rad == 1) { sum.Radiation(Risk.Dose(w.RadiationRate * e * me.Frailty, me.MaxVitality)); }
            if (hostiles && f.Hostiles > 0) { sum.Hostile(Math.Min(1f, Risk.Hostile(e, me.Armed, me.Armour, w) * me.Frailty)); }
        }

        /// <summary>The outside part of a route: the hard rules, pressure, drowning, the firing lanes at its nodes; 2.22.5 (W3) the hostile term.</summary>
        private static void Outside(ref Survival sum, Character bot, in BotFacts me, float e, Vector2[] nodes, Weights w, ref string block)
        {
            if (e <= 0f && (nodes == null || nodes.Length == 0)) { return; }
            if (OutsideBarred() != null) { block ??= BarredOutside; }
            if (!me.Protected)
            {
                sum.Pressure(1f);
                block ??= Crushing;
            }
            if (!me.Gear) { sum.Drowning(Risk.Drowning(e, me.Breath)); }
            var origin = Submarine.MainSub?.WorldPosition ?? Vector2.Zero;
            // 2.22.5 (W3): off, no hostile term outside (2.22.4's numbers).
            if (Fixes.IncidentWaterParty.On) { sum.Hostile(HostileAlong(bot, nodes, origin)); }
            if (nodes == null || nodes.Length == 0) { return; }
            int worst = 0;
            foreach (var n in nodes)
            {
                worst = Math.Max(worst, LaneAt(n + origin, bot));
                if (worst >= 2) { break; }
            }
            Lanes(ref sum, worst, w);
        }

        /// <summary>§4.5: "infeasible while unguarded" comes from the cap (LaneUnguarded is far above every cap), "small risk while guarded".</summary>
        private static void Lanes(ref Survival sum, int worst, Weights w)
        {
            if (worst == 1) { sum.Lane(w.LaneGuarded); }
            else if (worst >= 2) { sum.Lane(w.LaneUnguarded); }
        }

        /// <summary>The survival products of each term along one route (p = 1 − Π(1 − p_h)).</summary>
        private struct Survival
        {
            /// <summary>Π(1 − p) of each term (default 0 means "not started": read as 1).</summary>
            private float pressure, drowning, lowAir, fire, radiation, hostile, lane;
            /// <summary>Some term was added.</summary>
            private bool any;

            /// <summary>Adds a pressure chance.</summary>
            public void Pressure(float p) => Add(ref pressure, p);
            /// <summary>Adds a drowning chance.</summary>
            public void Drowning(float p) => Add(ref drowning, p);
            /// <summary>Adds a low-air chance.</summary>
            public void LowAir(float p) => Add(ref lowAir, p);
            /// <summary>Adds a fire chance.</summary>
            public void Fire(float p) => Add(ref fire, p);
            /// <summary>Adds a radiation chance.</summary>
            public void Radiation(float p) => Add(ref radiation, p);
            /// <summary>Adds a hostile chance.</summary>
            public void Hostile(float p) => Add(ref hostile, p);
            /// <summary>Adds a lane chance.</summary>
            public void Lane(float p) => Add(ref lane, p);

            /// <summary>The terms (0 for every term never added).</summary>
            public RiskParts Parts() => !any ? default : new RiskParts(Of(pressure), Of(drowning), Of(lowAir), Of(fire), Of(radiation), Of(hostile), Of(lane));

            /// <summary>Multiplies the survival of a term by 1 − p (stored as 1 − survival, so default 0 is "none").</summary>
            private void Add(ref float term, float p)
            {
                if (float.IsNaN(p) || p <= 0f) { return; }
                any = true;
                term = 1f - (1f - term) * (1f - Math.Min(1f, p));
            }

            /// <summary>A term's chance.</summary>
            private static float Of(float term) => Math.Max(0f, Math.Min(1f, term));
        }
    }
}
