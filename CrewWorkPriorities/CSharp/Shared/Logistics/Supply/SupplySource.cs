// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §1.1, §2 C0 and K1; the scope proposal's WP0 and WP-A): the one module that finds
// and judges supplies for medical work. Signatures frozen at C0; owner after C0: K1, which fills the bodies (SupplySource.*.cs
// parts) and moves RescueGate, Teamwork.Supplies/LifeSaver, BuddyAid.Gear and HealthScanner onto it. Until K1 merges, Has,
// Count and Pick(ids) answer as 2.22.10.1's surgery lookups do (RescueGate.Reachable/ReachableOrAcross/NearestTakeable/
// NearestAcross), so a package that calls them early changes nothing; Judge, Pick(match) and Explain answer "not judged".
// No new need enum in 2.22.10.2 (SPEC K1): DrawNeed plus a life flag (SupplyNeed is a 2.23 item).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One supply question (2.22.10.2 C0): who takes the item, who uses it, for whom, where, under which draw need, and whether a
    /// life is at stake. <see cref="Life"/> with &lt;CareFixes bringacross&gt; on lets both sides of the dock count (SPEC §1.2:
    /// in an emergency the sub's and our station's tables and equipment are shared); otherwise the ownership boundary of
    /// <see cref="Need"/> holds (HomeScope.MayDraw, Loadout.IsRestockSource).
    /// </summary>
    internal readonly struct SupplyAsk
    {
        /// <summary>Who walks to take it (null: any of ours, "can the crew get it").</summary>
        public readonly Character Taker;
        /// <summary>Who uses it (the medic or surgeon): its pocket counts as carried, its skill as the user's.</summary>
        public readonly Character User;
        /// <summary>For whom (the consumer, and the side of the dock where it is used); null: the user's side.</summary>
        public readonly Character Patient;
        /// <summary>Where it is used (an operating table or bed); null: by the patient.</summary>
        public readonly Item Site;
        /// <summary>The ownership boundary's need (HomeScope.MayDraw).</summary>
        public readonly DrawNeed Need;
        /// <summary>A life is at stake: both dock sides (with bringacross), the reserve ignored, harm a last resort.</summary>
        public readonly bool Life;
        /// <summary>What a source keeps for itself on an ordinary draw.</summary>
        public readonly int Reserve;

        /// <summary>Builds an ask.</summary>
        public SupplyAsk(Character taker, Character user, Character patient, Item site, DrawNeed need, bool life, int reserve = 0)
        {
            Taker = taker;
            User = user;
            Patient = patient;
            Site = site;
            Need = need;
            Life = life;
            Reserve = reserve;
        }

        /// <summary>A rescue or treatment: the user takes it for the patient (DrawNeed.Rescue).</summary>
        public static SupplyAsk Rescue(Character user, Character patient, bool life) => new SupplyAsk(user, user, patient, null, DrawNeed.Rescue, life);

        /// <summary>A surgery's tool or suture: the surgeon takes it, used at <paramref name="site"/> (DrawNeed.Rescue).</summary>
        public static SupplyAsk Surgery(Character surgeon, Character patient, Item site, bool life) => new SupplyAsk(surgeon, surgeon, patient, site, DrawNeed.Rescue, life);
    }

    /// <summary>
    /// 2.22.10.2 (SPEC §1.1, K1): the one supply source for medical work. The judged item is the fetched item: <see cref="Pick"/>
    /// names one item and <see cref="Fetch"/> fetches that very item (vanilla's search by identifier never crosses the dock and
    /// picks its own copy). The rule is <see cref="SupplyRules.Judge"/> on the item's facts. Hot path: K1 reuses
    /// RescueGate.Cache's timing; no global CheckItem postfix in 2.22.10.2 (a 2.23 item).
    /// </summary>
    internal static partial class SupplySource
    {
        /// <summary>Why this item may not be taken for the ask (None: it may). C0 stub: not judged until K1 fills it.</summary>
        internal static SupplyMiss Judge(Item item, in SupplyAsk ask) => item == null ? SupplyMiss.Broken : SupplyMiss.Unreachable;

        /// <summary>
        /// The item to take: of <paramref name="idsBestFirst"/> in that order (the best remedy first, not the nearest of any),
        /// the nearest copy that passes <see cref="Judge"/>; null with the reason of the copy nearest to usable. C0 interim:
        /// 2.22.10.1's surgery fetch (on the user's side, else the nearest one over the dock with bringacross).
        /// </summary>
        internal static Item Pick(IReadOnlyList<Identifier> idsBestFirst, in SupplyAsk ask, out SupplyMiss why)
        {
            why = SupplyMiss.Unreachable;
            var user = ask.User ?? ask.Taker;
            if (user == null || idsBestFirst == null || idsBestFirst.Count == 0) { return null; }
            var item = RescueGate.NearestTakeable(idsBestFirst, user, ask.Patient) ?? RescueGate.NearestAcross(idsBestFirst, user, ask.Patient);
            if (item != null) { why = SupplyMiss.None; }
            return item;
        }

        /// <summary>The nearest item matching <paramref name="match"/> that passes <see cref="Judge"/> (table slots). C0 stub: none.</summary>
        internal static Item Pick(Func<Item, bool> match, in SupplyAsk ask, out SupplyMiss why)
        {
            why = SupplyMiss.Unreachable;
            return null;
        }

        /// <summary>
        /// How many of <paramref name="id"/> the ask can have: those the user carries (<paramref name="carried"/>) plus those that
        /// pass <see cref="Judge"/>. C0 interim: 2.22.10.1's surgery count (RescueGate.ReachableOrAcrossCount).
        /// </summary>
        internal static int Count(Identifier id, in SupplyAsk ask, bool carried = true)
        {
            var user = ask.User ?? ask.Taker;
            return user == null ? 0 : RescueGate.ReachableOrAcrossCount(id, user);
        }

        /// <summary>
        /// One of <paramref name="id"/> is carried or passes <see cref="Judge"/>. C0 interim: 2.22.10.1's lookups (a patient's
        /// treatment: RescueGate.Reachable on the patient's side; a surgery or no patient: RescueGate.ReachableOrAcross).
        /// </summary>
        internal static bool Has(Identifier id, in SupplyAsk ask)
        {
            var user = ask.User ?? ask.Taker;
            if (user == null) { return false; }
            return ask.Site == null && ask.Patient != null ? RescueGate.Reachable(id, user, ask.Patient) : RescueGate.ReachableOrAcross(id, user);
        }

        /// <summary>
        /// Every copy of <paramref name="id"/> with the gate it stops at, into <paramref name="into"/> (cleared first, nearest
        /// first); the count. For RescueGate.Missing's reasons and cwp_med stock. C0 stub: none.
        /// </summary>
        internal static int Explain(Identifier id, in SupplyAsk ask, List<(Item Item, SupplyMiss Why)> into)
        {
            into?.Clear();
            return 0;
        }

        /// <summary>
        /// Fetches that very item (vanilla's one-item constructor, the item kept: MustBeSpecificItem), so a copy over the dock or
        /// the one judged is the one taken; null when it can't. Called where objectives may be added.
        /// </summary>
        internal static AIObjectiveGetItem Fetch(Character runner, Item item, AIObjectiveManager manager, bool equip = false)
        {
            if (runner == null || item == null || item.Removed || manager == null) { return null; }
            return new AIObjectiveGetItem(runner, item, manager, equip: equip) { MustBeSpecificItem = true, SpeakIfFails = false };
        }

        /// <summary>
        /// Claims the item for <paramref name="by"/> so two errands don't run for the same copy; false when another holds it.
        /// C0 stub: nothing is tracked (always true).
        /// </summary>
        internal static bool Claim(Item item, WorkKey by) => item != null;

        /// <summary>Another errand holds this item (<paramref name="by"/>: its key). C0 stub: never.</summary>
        internal static bool Claimed(Item item, out WorkKey by)
        {
            by = default;
            return false;
        }

        /// <summary>Lets go of a claim of <paramref name="by"/> (the errand ended). C0 stub: nothing to release.</summary>
        internal static void Unclaim(Item item, WorkKey by)
        {
        }
    }
}
