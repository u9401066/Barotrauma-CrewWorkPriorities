// 2.22.5 K1 (SPEC-2.22.5 §3.1 "Feasibility", W3): the water way. A cell (bot, water offer) is feasible when the ship has a
// spare hand over keepaboard, the bot is armed and suited or can be both aboard before the exit (vanilla gives up fetching
// an item outside: AIObjectiveGetItem.cs:221–224, :254–257 @ v1.15.40.0, Ref R50, idea only), StayInside does not hold
// (F9), the way to the nearest exit and the straight swim (APPROX A30) are known, and the rescuer's own risk on the way and
// at the target, with the outside hostile term, is within the Life cap (Risk.WithinCap). Ref R51 (AIObjectiveFindSafety.cs:
// 53–67: a bot stays out only with a legitimate outside objective; the escort's KeepsOut gives the board's escort one, idea
// only); Ref R52 (HumanAIController.HasDivingSuit :2026, API use). 2.22.9 K3 (SPEC-2.22.9 §3.10, D-9.11): keepaboard is the
// clearing house's WaterFromAboard budget (Water.Budget, cap = the spare hands), not a fixed order of the places; A39 and
// RankPlaces are gone. APPROX A-9.3: the budget is read per key (an unheld place's grant counts as one more bot from aboard,
// even one granted to a bot already near outside; a held place's transfer is not counted).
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
        /// <remarks>
        /// <paramref name="keep"/> false leaves feasibility 1 (KeepAboard) to the caller: the appraisal asks it after the risk,
        /// so a cell over the risk cap says so rather than the spare-hands floor.
        /// </remarks>
        private static string WaterWhyNot(Character bot, in WorkOffer offer, Cover cover, out float seconds, out int exitHull, bool keep = true)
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
            // 2. Armed: a gun with rounds on it, or (aboard) one to be had before the exit (Ref R50: not outside).
            if (!Armed(bot) && !(home && GunAboard(bot))) { return "沒有有子彈的槍"; }
            // 3. A suit with air worn, or (aboard) one to be had (OutsideRescue.SuitObtainable through the kit).
            bool suited = HumanAIController.HasDivingSuit(bot, OutsideRescue.MinTank, true, true);
            if (!suited && !(home && KitOf(bot).Suit)) { return "要出水但沒有能穿的潛水衣"; }
            // 4. StayInside's hard rule (F9): nobody leaves while the enemy craft fires (the offer is blocked too); 2.22.6.1 H6:
            // not for a charge at an enemy vessel already contained (Water.StayWaived, the boarding exception).
            if (home && StayInside.Holds != null && !Water.StayWaived(charge)) { return HazardMap.BarredOutside; }
            // 6. The way: aboard to the nearest exit (Plain), the suit, the straight swim (APPROX A30); outside, the swim alone.
            var target = charge.WorldPosition;
            seconds = home ? Water.ToExit(bot, target, out exitHull) : HullChart.Seconds(bot.WorldPosition, target, suited: true);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return "走不到"; }
            if (!suited) { seconds += SuitUpSeconds; }
            // 1. KeepAboard: no spare hand over keepaboard aboard (the per-cell floor; one solve's grants share the budget).
            return keep ? KeepAboard(bot, offer, home) : null;
        }

        /// <summary>
        /// Feasibility 1 for a bot aboard that does not hold the place already (null: it may leave): blocked while the ship has
        /// no spare hand over &lt;Escort keepaboard&gt;. Several grants of one solve are held to the spare hands by the budget.
        /// </summary>
        private static string KeepAboard(Character bot, in WorkOffer offer, bool home) =>
            home && Leases.Holder(offer.Key)?.Bot != bot ? Water.KeepAboard() : null;

        /// <summary>
        /// The water cell's appraisal (feasibility 7): the walk to the exit and the swim with the outside terms and the hostile
        /// term (HazardMap.AppraiseOutside), blocked by a hard rule or over the Life cap (Risk.WithinCap).
        /// </summary>
        private static Appraisal WaterAppraise(Character bot, in WorkOffer offer, Cover cover)
        {
            if (WaterWhyNot(bot, offer, cover, out float seconds, out int exit, keep: false) is string why) { return Appraisal.Blocked(why); }
            // 2.22.6.1 H6: the swim's stay-window block is waived as in WaterWhyNot.
            var parts = HazardMap.AppraiseOutside(bot, exit, cover.Player.WorldPosition, CoverSeconds, out string block, Water.StayWaived(cover.Player));
            if (block != null) { return Appraisal.Blocked(block); }
            float risk = Combined(parts);
            if (!Risk.WithinCap(WorkClass.Life, risk, offer.Stake.Lives * offer.Stake.Q, Weights.Default, out string over)) { return Appraisal.Blocked(over ?? "自身風險太高"); }
            if (KeepAboard(bot, offer, HomeScope.IsAtHome(bot)) is string keep) { return Appraisal.Blocked(keep); }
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

        /// <summary>The water publisher's reading of the ship each second: the exits; the spare hands (keepaboard's budget).</summary>
        internal static partial class Water
        {
            /// <summary>The ways out of the crew subs this second (Escort.IsExit: an airlock, a sea door or hatch, a sea opening).</summary>
            private static readonly List<Hull> exits = new List<Hull>();
            /// <summary>Able crew aboard (players count, as the old pick), less those already leaving, less keepaboard (<see cref="SpareHands"/>).</summary>
            private static int spare;
            /// <summary>Able crew aboard at the last count (the line's number).</summary>
            private static int aboard;
            /// <summary>Game seconds of the last count (NaN: none yet).</summary>
            private static double spareAt = double.NaN;
            /// <summary>The fewest leaving from aboard since the spare hands went below zero (-1: not short now).</summary>
            private static int leavingWhileShort = -1;
            /// <summary>2.22.9 review (experience-10): someone more was sent out while the ship was already short (null: never this round).</summary>
            private static string sentWhileShort;

            /// <summary>Once a second before the scan: the exits of the crew subs.</summary>
            private static void ReadShip(double now)
            {
                exits.Clear();
                foreach (var hull in Hull.HullList)
                {
                    if (hull != null && !hull.Removed && WorldState.IsCrewSub(hull.Submarine) && Escort.IsExit(hull)) { exits.Add(hull); }
                }
            }

            /// <summary>
            /// 2.22.9 K3 (§3.10): how many more may leave the ship now: the able crew at home (players counted, never
            /// assigned; Escort.PickReinforcement's count) less the water holders still aboard (<see cref="HoldersAboard"/>),
            /// less the reinforcement sorties still aboard on their way out (Escort.SortiesAboard, the board's sortie jobs'
            /// too), less &lt;Escort keepaboard&gt;. Counted once per game time (every Budget call of one solve shares it); no
            /// allocation. The cap of the WaterFromAboard budget and the per-cell floor of the water and sortie appraisals.
            /// </summary>
            internal static int SpareHands()
            {
                double now = Timing.TotalTime;
                if (now == spareAt) { return spare; }
                spareAt = now;
                aboard = 0;
                foreach (var c in Character.CharacterList)
                {
                    if (c.IsHuman && Sides.IsCrew(c) && WorldState.IsAvailable(c) && HomeScope.IsAtHome(c)) { aboard++; }
                }
                int leaving = HoldersAboard() + Escort.SortiesAboard();
                spare = aboard - leaving - Escort.Settings.KeepAboard;
                WatchShort(leaving);
                return spare;
            }

            /// <summary>
            /// 2.22.9 K3 (§3.10, KindSpec.Budget of the Boarding kind): an unheld water place's grant takes one more bot from
            /// aboard, so it counts against WaterFromAboard with the spare hands as the cap (the clearing house drops the lowest
            /// grants over it; their offers stay open). A held place (the holder's keep, or a transfer, net zero), and a vessel
            /// cover, have no budget. Read before the solve's grants are applied (the holder is the pre-solve one).
            /// </summary>
            internal static GrantBudget Budget(WorkKey key) =>
                IsWater(key) && Leases.Holder(key) == null ? new GrantBudget(BudgetGroup.WaterFromAboard, Math.Max(0, SpareHands())) : GrantBudget.NoBudget;

            /// <summary>The live water leases whose holder is still at home (on the way out; the old loop's gap sends subtract them too, r5a-3).</summary>
            internal static int HoldersAboard()
            {
                int leaving = 0;
                foreach (var lease in Leases.Table)
                {
                    if (lease != null && lease.Live && lease.Bot != null && lease.Kind == WorkKind.Boarding && CoverOf(lease.Key) is Cover { Vessel: 0 } &&
                        HomeScope.IsAtHome(lease.Bot)) { leaving++; }
                }
                return leaving;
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
            /// The self-check's (a) and the old rule's shadow (Escort.ShadowHelp): the charge has a live water offer or a dead
            /// letter (<see cref="Covers"/>), or the vessel publisher covered him this second (its offers, not ours).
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

            /// <summary>Some place of the charge's first <paramref name="hands"/> has no holder (a new sortie could be wanted).</summary>
            private static bool Unheld(Character charge, int hands)
            {
                for (int i = 1; i <= hands; i++)
                {
                    if (Leases.Holder(KeyOf(charge, i)) == null) { return true; }
                }
                return false;
            }

            /// <summary>
            /// 2.22.5 review (water-2): <paramref name="bot"/> is out with its charge, who is alive and down: it is dragging him
            /// home (the guard escort), so StayInside neither releases it nor calls it in, as 2.22.4 spared the crew's own
            /// reinforcement and the vessel path spares an extraction (Escort.UpdateReinforce, combat-7).
            /// </summary>
            internal static bool Dragging(Character bot, Character charge) =>
                bot != null && !bot.Removed && !bot.IsDead && charge != null && !charge.Removed && !charge.IsDead && charge.IsIncapacitated &&
                !HomeScope.IsAtHome(bot) && Sides.PlaceOf(charge) != Place.EnemyVessel;

            /// <summary>StayInside.Exempt's question: <paramref name="bot"/> holds a water place of <paramref name="charge"/> and is <see cref="Dragging"/> him home.</summary>
            internal static bool Rescuing(Character bot, Character charge)
            {
                if (!Dragging(bot, charge) || !covers.TryGetValue(charge.ID, out var cover) || cover.Vessel != 0) { return false; }
                for (int i = 1; i <= cover.Hands; i++)
                {
                    if (Leases.Holder(KeyOf(charge, i))?.Bot == bot) { return true; }
                }
                return false;
            }

            /// <summary>
            /// Feasibility 1's floor: one more bot may leave while the ship has a spare hand (<see cref="SpareHands"/>); null: it
            /// may. Which places get the spare hands when one solve grants several is the WaterFromAboard budget's choice (by
            /// value, the highest stake first), not a fixed order.
            /// </summary>
            internal static string KeepAboard() =>
                SpareHands() > 0 ? null : $"船上只剩 {aboard} 人能行動（至少留 {Escort.Settings.KeepAboard} 人）";

            /// <summary>
            /// 2.22.9 K3 (SPEC-2.22.9 §10.3 留船 (b), for the live check): null while fine; else the words. Broken when someone
            /// is leaving from aboard (a water holder or a sortie still at home) and fewer than &lt;Escort keepaboard&gt; able crew
            /// stay (players counted), and the 2.22.9 review (experience-10) adds: someone more was sent after the ship was short
            /// (<see cref="WatchShort"/>); latched for the round.
            /// </summary>
            internal static string KeepAboardBroken()
            {
                SpareHands();
                return sentWhileShort;
            }

            /// <summary>
            /// 2.22.9 review (experience-10): a shortfall alone is not CWP's doing (a player dives out, a bot goes down after a
            /// correct grant); 留船 (b) fails only when the number leaving from aboard rose while the ship was already short,
            /// that is, a grant or sortie was made after the drop. Counted from the fewest leaving since the shortfall began.
            /// </summary>
            private static void WatchShort(int leaving)
            {
                if (spare >= 0) { leavingWhileShort = -1; return; }
                if (leavingWhileShort < 0 || leaving < leavingWhileShort) { leavingWhileShort = leaving; return; }
                if (leaving > leavingWhileShort)
                {
                    sentWhileShort = $"船上能行動 {aboard} 人、已經留不到 {Escort.Settings.KeepAboard} 人時，出艙途中又從 {leavingWhileShort} 人增加到 {leaving} 人";
                    leavingWhileShort = leaving;
                }
            }

            /// <summary>Round start: forgets the shortfall watch (<see cref="Reset"/> calls it).</summary>
            private static void ResetShort()
            {
                leavingWhileShort = -1;
                sentWhileShort = null;
            }

            /// <summary>Keeps threat <paramref name="i"/> among the three nearest.</summary>
            private static void Nearest(int i, float d2)
            {
                for (int k = 0; k < 3; k++)
                {
                    if (nearest[k] >= 0 && nearestD[k] <= d2) { continue; }
                    for (int m = 2; m > k; m--)
                    {
                        nearest[m] = nearest[m - 1];
                        nearestD[m] = nearestD[m - 1];
                    }
                    nearest[k] = i;
                    nearestD[k] = d2;
                    return;
                }
            }

            /// <summary><paramref name="other"/> is <paramref name="hull"/> or a room one of its open gaps links to.</summary>
            private static bool LinkedOpen(Hull hull, Hull other)
            {
                if (other == null) { return false; }
                if (other == hull) { return true; }
                foreach (var gap in hull.ConnectedGaps)
                {
                    if (gap != null && gap.Open > 0f && gap.linkedTo.Contains(other)) { return true; }
                }
                return false;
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
