// 2.22.5 K1 (SPEC-2.22.5 §3.1 "Feasibility", W3): the water way. A cell (bot, water offer) is feasible when the bot is not
// the last keepaboard hands aboard, is armed and suited or can be both aboard before the exit (vanilla gives up fetching
// an item outside: AIObjectiveGetItem.cs:221–224, :254–257 @ v1.15.40.0, Ref R50, idea only), StayInside does not hold
// (F9), the way to the nearest exit and the straight swim (APPROX A30) are known, and the rescuer's own risk on the way and
// at the target, with the outside hostile term, is within the Life cap (Risk.WithinCap). Ref R51 (AIObjectiveFindSafety.cs:
// 53–67: a bot stays out only with a legitimate outside objective; the escort's KeepsOut gives the board's escort one, idea
// only); Ref R52 (HumanAIController.HasDivingSuit :2026, API use).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The Boarding kind's water cells (2.22.5 W1): who may go out to a water charge, how long it takes, at what risk.</summary>
    internal static partial class Boarding
    {
        /// <summary>A gun with rounds to be had aboard, per bot (game seconds of the reading, the answer), once a second.</summary>
        private static readonly Dictionary<Character, (double At, bool Yes)> guns = new Dictionary<Character, (double, bool)>();

        /// <summary>
        /// §3.1 feasibility 1–7 for a water cover: null when the bot may go (<paramref name="seconds"/> its way, <paramref
        /// name="exitHull"/> the exit it leaves by, 0 when it starts outside), else why not.
        /// </summary>
        private static string WaterWhyNot(Character bot, in WorkOffer offer, Cover cover, out float seconds, out int exitHull)
        {
            seconds = float.PositiveInfinity;
            exitHull = 0;
            var charge = cover.Player;
            if (charge == null || charge.Removed || charge.IsDead) { return "不需要支援了"; }
            if (bot == null || bot == charge || !Config.IsManagedBot(bot) || bot.IsIncapacitated) { return "不能派"; }
            if (Casualty.IsWounded(bot) || Triage.OffDuty(bot)) { return "自己受傷"; }
            for (int i = 1; i <= cover.Hands; i++)
            {
                if (i != offer.Key.Sub && Leases.Holder(KeyOf(charge, i))?.Bot == bot) { return "已經在支援隊裡"; }
            }
            bool home = HomeScope.IsAtHome(bot);
            var botHull = bot.CurrentHull ?? bot.AnimController?.CurrentHull;
            var chargeHull = charge.CurrentHull ?? charge.AnimController?.CurrentHull;
            bool there = !home && botHull != null && chargeHull != null && botHull.Submarine == chargeHull.Submarine;
            if (!home && botHull != null && !there) { return "不在船上，也不在附近"; }
            // 1. KeepAboard (the old pick's rule, Escort.Reinforce): never the last keepaboard able hands aboard.
            if (home && Leases.Holder(offer.Key)?.Bot != bot && Water.KeepAboard(offer.Key) is string keep) { return keep; }
            // 2. Armed: a gun with rounds on it, or (aboard) one to be had before the exit (Ref R50: not outside).
            if (!Armed(bot) && !(home && GunAboard(bot))) { return "沒有有子彈的槍"; }
            // 3. A suit with air worn, or (aboard) one to be had (OutsideRescue.SuitObtainable through the kit).
            bool suited = HumanAIController.HasDivingSuit(bot, OutsideRescue.MinTank, true, true);
            if (!suited && !(home && KitOf(bot).Suit)) { return "要出水但沒有能穿的潛水衣"; }
            // 4. StayInside's hard rule (F9): nobody leaves while the enemy craft fires (the offer is blocked too).
            if (home && StayInside.Holds != null) { return HazardMap.BarredOutside; }
            // 6. The way: aboard to the nearest exit (Plain), the suit, the straight swim (APPROX A30); outside, the swim alone.
            var target = charge.WorldPosition;
            seconds = home ? Water.ToExit(bot, target, out exitHull) : HullChart.Seconds(bot.WorldPosition, target, suited: true);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return "走不到"; }
            if (!suited) { seconds += SuitUpSeconds; }
            return null;
        }

        /// <summary>
        /// The water cell's appraisal (feasibility 7): the walk to the exit and the swim with the outside terms and the hostile
        /// term (HazardMap.AppraiseOutside), blocked by a hard rule or over the Life cap (Risk.WithinCap).
        /// </summary>
        private static Appraisal WaterAppraise(Character bot, in WorkOffer offer, Cover cover)
        {
            if (WaterWhyNot(bot, offer, cover, out float seconds, out int exit) is string why) { return Appraisal.Blocked(why); }
            var parts = HazardMap.AppraiseOutside(bot, exit, cover.Player.WorldPosition, CoverSeconds, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            float risk = Combined(parts);
            if (!Risk.WithinCap(WorkClass.Life, risk, offer.Stake.Lives * offer.Stake.Q, Weights.Default, out string over)) { return Appraisal.Blocked(over ?? "自身風險太高"); }
            return new Appraisal(seconds, false, risk, parts, 0f, 0f);
        }

        /// <summary>A water holder's terms now: aboard, by the nearest exit; outside, the swim from where it is (the abort, the grant's line).</summary>
        private static RiskParts WaterParts(Character bot, Cover cover)
        {
            if (bot == null || cover?.Player == null) { return default; }
            var target = cover.Player.WorldPosition;
            int exit = 0;
            if (bot.CurrentHull != null && HomeScope.IsAtHome(bot)) { Water.ToExit(bot, target, out exit); }
            return HazardMap.AppraiseOutside(bot, exit, target, CoverSeconds, out _);
        }

        /// <summary>
        /// A ranged weapon to be had aboard before the exit: a loose one in our cabinets or on our floors (Armory.LooseWeapons),
        /// not issued to someone, not locked for the bot, with rounds it can fetch (Armory.Rounds, canFetch). Once a second per bot.
        /// </summary>
        private static bool GunAboard(Character bot)
        {
            double now = Timing.TotalTime;
            if (guns.TryGetValue(bot, out var g) && now - g.At < 1.0) { return g.Yes; }
            bool yes = false;
            if (Armory.CanFetch(bot))
            {
                foreach (var item in Armory.LooseWeapons(now))
                {
                    var info = Armory.IsLoose(item) ? Weapons.Get(item) : null;
                    if (info == null || !info.Ranged || Armory.IsIssued(item) || Armory.IsLocked(item, bot)) { continue; }
                    if (Armory.Rounds(item, bot, info, canFetch: true) > 0f) { yes = true; break; }
                }
            }
            if (guns.Count > 64) { guns.Clear(); }
            guns[bot] = (now, yes);
            return yes;
        }

        /// <summary>The water publisher's reading of the ship each second: the exits, the hands aboard and the places' order.</summary>
        internal static partial class Water
        {
            /// <summary>The ways out of the crew subs this second (Escort.IsExit: an airlock, a sea door or hatch, a sea opening).</summary>
            private static readonly List<Hull> exits = new List<Hull>();
            /// <summary>The unheld water places in publish order this second (1-based rank).</summary>
            private static readonly Dictionary<WorkKey, int> ranks = new Dictionary<WorkKey, int>();
            /// <summary>Able crew aboard (players count, as the old pick), less the water holders still aboard, less keepaboard.</summary>
            private static int spare;
            /// <summary>Able crew aboard this second (the line's number).</summary>
            private static int aboard;

            /// <summary>
            /// Once a second before the scan: the exits of the crew subs; the able crew at home (Escort.PickReinforcement's
            /// count) less the water holders still aboard and keepaboard: how many more may leave.
            /// </summary>
            private static void ReadShip(double now)
            {
                exits.Clear();
                ranks.Clear();
                foreach (var hull in Hull.HullList)
                {
                    if (hull != null && !hull.Removed && WorldState.IsCrewSub(hull.Submarine) && Escort.IsExit(hull)) { exits.Add(hull); }
                }
                aboard = 0;
                foreach (var c in Character.CharacterList)
                {
                    if (c.IsHuman && Sides.IsCrew(c) && WorldState.IsAvailable(c) && HomeScope.IsAtHome(c)) { aboard++; }
                }
                int leaving = 0;
                foreach (var lease in Leases.Table)
                {
                    if (lease != null && lease.Live && lease.Bot != null && lease.Kind == WorkKind.Boarding && CoverOf(lease.Key) is Cover { Vessel: 0 } &&
                        HomeScope.IsAtHome(lease.Bot)) { leaving++; }
                }
                spare = aboard - leaving - Escort.Settings.KeepAboard;
            }

            /// <summary>The water covers that exist now.</summary>
            private static int WaterCovers()
            {
                int n = 0;
                foreach (var cover in covers.Values) { if (cover.Vessel == 0) { n++; } }
                return n;
            }

            /// <summary>Drops the water covers not published this tick (all of them when not live): their keys are resolved.</summary>
            private static void Sweep(bool live)
            {
                drop.Clear();
                foreach (var cover in covers.Values)
                {
                    if (cover.Vessel == 0 && (!live || cover.WaterTick != waterTick)) { drop.Add(cover.Player.ID); }
                }
                foreach (int id in drop)
                {
                    Withdraw(covers[id], 0, live ? "不需要支援了" : "船外增援關閉");
                    covers.Remove(id);
                    samples.Remove(id);
                }
                drop.Clear();
            }

            /// <summary>
            /// The outside hostile danger at <paramref name="p"/> from the cached threats within Weights.HostileReach, 0..1
            /// (HazardMap.HostileOutside): a monster CombatStrength / 5000 (Ref R48), a human WaterHumanDanger (APPROX A31).
            /// A threat already counted in the current HazardMap query (HazardMap.HostileQuery) adds nothing, so one appraisal
            /// counts each threat once over all its points (§3.1 W3 "distinct cached threats").
            /// </summary>
            public static float Danger(Vector2 p)
            {
                if (threats.Count == 0) { return 0f; }
                int query = HazardMap.HostileQuery;
                float reach = Weights.Default.HostileReach;
                float reach2 = reach * reach;
                float sum = 0f;
                for (int i = 0; i < threats.Count; i++)
                {
                    if (counted[i] == query || Vector2.DistanceSquared(where[i], p) > reach2) { continue; }
                    counted[i] = query;
                    sum += danger[i];
                }
                return Math.Min(1f, sum);
            }

            /// <summary>A live water offer or a dead letter exists for <paramref name="charge"/> now (the shadow comparison and the self-check).</summary>
            public static bool Covers(Character charge)
            {
                if (charge == null || !covers.TryGetValue(charge.ID, out var cover) || cover.Vessel != 0) { return false; }
                for (int i = 1; i <= cover.Hands; i++)
                {
                    var key = KeyOf(charge, i);
                    if ((WorkFeed.TryGet(key, out var entry) && entry.IsLive) || WorkBoard.DeadLetters.ContainsKey(key)) { return true; }
                }
                return false;
            }

            /// <summary>
            /// The self-check's (a): the charge has a live water offer or a dead letter (<see cref="Covers"/>), or the vessel
            /// publisher covered him this second (its offers, not ours).
            /// </summary>
            internal static bool Answered(Character charge) =>
                Covers(charge) || (charge != null && covers.TryGetValue(charge.ID, out var cover) && cover.Vessel != 0 && Timing.TotalTime - vesselAt < 1.5);

            /// <summary>The key is a place of a water cover now (the self-check's (c)).</summary>
            internal static bool IsWater(WorkKey key) => key.Kind == WorkKind.Boarding && CoverOf(key) is Cover { Vessel: 0 };

            /// <summary>The self-check's (d): the water covers whose charge was on an enemy vessel when they were last published (names into <paramref name="into"/>).</summary>
            internal static void OnVessel(List<string> into)
            {
                foreach (var cover in covers.Values)
                {
                    if (cover.Vessel == 0 && cover.Episode != null && cover.Episode.Place == Place.EnemyVessel) { into.Add(cover.Player.Name); }
                }
            }

            /// <summary>Gives an unheld place its rank among this second's unheld water places.</summary>
            private static void Rank(WorkKey key)
            {
                if (!ranks.ContainsKey(key)) { ranks[key] = ranks.Count + 1; }
            }

            /// <summary>
            /// Feasibility 1: the unheld place <paramref name="key"/> may take one more bot from aboard only while its rank is
            /// within the spare hands (so one solve never takes the last keepaboard, whatever it grants together); null: it may.
            /// </summary>
            internal static string KeepAboard(WorkKey key)
            {
                int rank = ranks.TryGetValue(key, out int r) ? r : int.MaxValue;
                if (rank <= spare) { return null; }
                return $"船上只剩 {aboard} 人能行動（至少留 {Escort.Settings.KeepAboard} 人）";
            }

            /// <summary>
            /// Seconds from <paramref name="bot"/> aboard to <paramref name="target"/> by the best exit: the walk to it at the
            /// running speed (HullChart.Seconds, the path cache's Plain route), then the straight swim (APPROX A30); +infinity
            /// when no exit is reachable. <paramref name="exitHull"/>: that exit (0 none: the straight line from the bot).
            /// </summary>
            internal static float ToExit(Character bot, Vector2 target, out int exitHull)
            {
                exitHull = 0;
                float best = float.PositiveInfinity;
                foreach (var exit in exits)
                {
                    float walk = bot.CurrentHull == exit ? 0f : HullChart.Seconds(bot, exit, running: true, out _);
                    if (float.IsInfinity(walk) || float.IsNaN(walk) || walk >= best) { continue; }
                    float total = walk + HullChart.Seconds(exit.WorldPosition, target, suited: true);
                    if (total < best)
                    {
                        best = total;
                        exitHull = exit.ID;
                    }
                }
                // A sub with no exit the rule knows (a custom design): the straight line, as the vessel's Way answers outside.
                if (exits.Count == 0) { best = HullChart.Seconds(bot.WorldPosition, target, suited: true); }
                return best;
            }
        }
    }
}
