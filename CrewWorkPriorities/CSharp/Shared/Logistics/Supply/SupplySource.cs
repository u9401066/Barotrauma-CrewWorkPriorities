// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §1.1, §2 C0 and K1; the scope proposal's WP0 and WP-A): the one module that finds
// and judges supplies for medical work. Signatures frozen at C0; filled by K1 (the SupplySource.*.cs parts), which moved
// RescueGate, Teamwork.Supplies/LifeSaver, BuddyAid.Gear and HealthScanner onto it and deleted their own lookups. No new need
// enum in 2.22.10.2 (SPEC K1): DrawNeed plus a life flag (SupplyNeed is a 2.23 item). K1 added fields and factories to
// SupplyAsk (ByName, FromTaker, For, Key; Runner, Delivery, Gear, Upkeep) without changing the C0 members.
// Vanilla (Ref R158): AIObjectiveGetItem's one-item constructor goes to that item and abandons rather than switch copies
// (official v1.15.40.0 AIObjectiveGetItem.cs :125-134, :283-298); its search by identifier looks only through
// Submarine.GetItems(alsoFromConnectedSubs) (:475-482), which leaves out a docked sub of another type (Submarine.cs :1627,
// :1668 IsEntityFoundOnThisSub): what lies over the dock is reached only by a fetch of that very item.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One supply question (2.22.10.2 C0): who takes the item, who uses it, for whom, where, under which draw need, and whether a
    /// life is at stake. <see cref="Life"/> with &lt;CareFixes bringacross&gt; on lets both sides of the dock count (SPEC §1.2:
    /// in an emergency the sub's and our station's tables and equipment are shared); otherwise the ownership boundary of
    /// <see cref="Need"/> holds (HomeScope.MayDraw, HomeScope.RescueSource). K1: an ask with a taker is judged on the side of
    /// the dock where the item is used (the site's, the patient's, else the user's); a delivery (no taker: whoever brings it
    /// walks over the dock for that very item) only by the ownership boundary, as Teamwork's spare search always was.
    /// </summary>
    internal readonly struct SupplyAsk
    {
        /// <summary>Who walks to take it (null: a delivery, whoever brings it; the user's access counts).</summary>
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
        /// <summary>
        /// K1: the item is fetched as that very item (an errand, a surgeon's fetch, a delivery), so with <see cref="Life"/> one over
        /// the dock counts in Has, Count and Explain; false: vanilla's search by identifier finds it (the rescue's GiveTreatment,
        /// buddy aid's gear search), which never crosses the dock (Ref R158). Pick always names an item, so it may cross either way.
        /// </summary>
        public readonly bool ByName;
        /// <summary>K1: vanilla's search runs where the taker stands (buddy aid fetches before it walks to the one in need); false: by the patient or site.</summary>
        public readonly bool FromTaker;
        /// <summary>K1: whose the item should be when no patient says it (buddy aid: the place the one in need is in); null: the station's for a dweller, else the crew's.</summary>
        public readonly HomePlace? For;
        /// <summary>K1: the errand that asks: its own claim is no other's (<see cref="SupplySource.Claim"/>).</summary>
        public readonly WorkKey Key;

        /// <summary>Builds an ask (C0). By name when it has a site or no patient (a treatment at the patient is vanilla's search).</summary>
        public SupplyAsk(Character taker, Character user, Character patient, Item site, DrawNeed need, bool life, int reserve = 0)
            : this(taker, user, patient, site, need, life, reserve, site != null || patient == null, false, null, default)
        {
        }

        /// <summary>K1: every field (the factories).</summary>
        private SupplyAsk(Character taker, Character user, Character patient, Item site, DrawNeed need, bool life, int reserve, bool byName, bool fromTaker,
            HomePlace? forPlace, WorkKey key)
        {
            Taker = taker;
            User = user;
            Patient = patient;
            Site = site;
            Need = need;
            Life = life;
            Reserve = reserve;
            ByName = byName;
            FromTaker = fromTaker;
            For = forPlace;
            Key = key;
        }

        /// <summary>K1: the same ask on behalf of errand <paramref name="key"/> (its own claims are no gate).</summary>
        public SupplyAsk WithKey(WorkKey key) => new SupplyAsk(Taker, User, Patient, Site, Need, Life, Reserve, ByName, FromTaker, For, key);

        /// <summary>A rescue or treatment: the user takes it for the patient (DrawNeed.Rescue; vanilla's search at the patient).</summary>
        public static SupplyAsk Rescue(Character user, Character patient, bool life) => new SupplyAsk(user, user, patient, null, DrawNeed.Rescue, life);

        /// <summary>A surgery's tool or suture: the surgeon takes it, used at <paramref name="site"/> (DrawNeed.Rescue; fetched by name).</summary>
        public static SupplyAsk Surgery(Character surgeon, Character patient, Item site, bool life) =>
            new SupplyAsk(surgeon, surgeon, patient, site, DrawNeed.Rescue, life, 0, true, false, null, default);

        /// <summary>K1: a runner brings a life-saver to <paramref name="rescuer"/> for <paramref name="patient"/> (by name, a life at stake).</summary>
        public static SupplyAsk Runner(Character runner, Character rescuer, Character patient, WorkKey key) =>
            new SupplyAsk(runner, rescuer, patient, null, DrawNeed.Rescue, true, 0, true, false, null, key);

        /// <summary>K1: something brought into <paramref name="user"/>'s hands by whoever goes (Teamwork's supplies, a scanner fetched by name).</summary>
        public static SupplyAsk Delivery(Character user, DrawNeed need, int reserve = 0, WorkKey key = default) =>
            new SupplyAsk(null, user, null, null, need, false, reserve, true, false, null, key);

        /// <summary>K1: buddy aid's gear search: vanilla's search from where <paramref name="helper"/> stands, for someone in <paramref name="consumer"/>.</summary>
        public static SupplyAsk Gear(Character helper, HomePlace consumer) =>
            new SupplyAsk(helper, helper, null, null, DrawNeed.Rescue, false, 0, false, true, consumer, default);

        /// <summary>
        /// 2.22.10.2 review (correctness-1): an operating table made ready by <paramref name="hand"/> (its access counts), for the
        /// table's own place on the table's side of the dock: in peace only that place's (DrawNeed.Normal, hotfix 2.22.6.1's rule);
        /// <paramref name="life"/> (prepurgent, a life waits): a rescue draw, over the dock with bringacross.
        /// </summary>
        public static SupplyAsk Table(Character hand, Item table, bool life)
        {
            var place = HomeScope.PlaceOf(table?.Submarine);
            return new SupplyAsk(hand, hand, null, table, life ? DrawNeed.Rescue : DrawNeed.Normal, life, 0, true, false,
                place != HomePlace.Away ? place : (HomePlace?)null, default);
        }

        /// <summary>K1: a spare looked after where it lies (a cell put into a scanner): nothing leaves, so either home place's counts.</summary>
        public static SupplyAsk Upkeep() => new SupplyAsk(null, null, null, null, DrawNeed.Restock, false, 0, true, false, null, default);
    }

    /// <summary>
    /// 2.22.10.2 (SPEC §1.1, K1): the one supply source for medical work. The judged item is the fetched item: <see cref="Pick"/>
    /// names one item and <see cref="Fetch"/> fetches that very item (vanilla's search by identifier never crosses the dock and
    /// picks its own copy). The rule is <see cref="SupplyRules.Judge"/> on the item's facts (SupplySource.Judge.cs). Hot path: the
    /// per-prefab index lives <see cref="IndexSeconds"/> (RescueGate's cache time); no global CheckItem postfix in 2.22.10.2 (a 2.23 item).
    /// </summary>
    internal static partial class SupplySource
    {
        /// <summary>
        /// Why this item may not be taken for the ask (None: it may). One copy alone: harm is allowed for a life-critical ask without
        /// asking for a safe copy elsewhere, and the consumer is taken to have none of its own (Pick and Count weigh the other copies).
        /// </summary>
        internal static SupplyMiss Judge(Item item, in SupplyAsk ask)
        {
            if (item == null) { return SupplyMiss.Broken; }
            var f = Resolve(ask);
            return SupplyRules.Judge(Facts(item, f, f.CountCross, false, false, f.LastResort, true, false, out _, out _));
        }

        /// <summary>
        /// The item to take: of <paramref name="idsBestFirst"/> in that order (the best remedy first, not the nearest of any), the
        /// nearest copy that passes <see cref="Judge"/> on the side of the dock where it is used, then (a life at stake, bringacross)
        /// over the dock; next to a source of harm only for a life-critical patient with no safe copy of any of them on that side.
        /// Null with the reason of the copy nearest to usable (SupplySource.Pick.cs).
        /// </summary>
        internal static Item Pick(IReadOnlyList<Identifier> idsBestFirst, in SupplyAsk ask, out SupplyMiss why) => PickIds(idsBestFirst, ask, Order.BestFirst, out why, out _);

        /// <summary>The nearest item matching <paramref name="match"/> that passes <see cref="Judge"/> (table slots, Teamwork's supplies).</summary>
        internal static Item Pick(Func<Item, bool> match, in SupplyAsk ask, out SupplyMiss why) => PickMatch(match, ask, out why);

        /// <summary>
        /// How many of <paramref name="id"/> the ask can have: those the user carries (<paramref name="carried"/>) plus those that
        /// pass <see cref="Judge"/> (the consumer's own only while it has one; SupplySource.Count.cs).
        /// </summary>
        internal static int Count(Identifier id, in SupplyAsk ask, bool carried = true) => CountOf(id, ask, carried);

        /// <summary>One of <paramref name="id"/> is carried by the user or passes <see cref="Judge"/> (SupplySource.Count.cs).</summary>
        internal static bool Has(Identifier id, in SupplyAsk ask) => HasOne(id, ask);

        /// <summary>
        /// Every copy of <paramref name="id"/> at home or on one of ours with the gate it stops at, into <paramref name="into"/>
        /// (cleared first, nearest first); the count. For RescueGate.Missing's reasons and cwp_med stock (SupplySource.Count.cs).
        /// </summary>
        internal static int Explain(Identifier id, in SupplyAsk ask, List<(Item Item, SupplyMiss Why)> into) => ExplainAll(id, ask, into);

        /// <summary>A usable copy of one of <paramref name="ids"/>, not banned (the life-saver match: a pocket's, a lender's, a pick's).</summary>
        internal static Func<Item, bool> AnyOf(IReadOnlyCollection<Identifier> ids) =>
            i => i != null && !i.Removed && i.Condition > 0f && Among(ids, i.Prefab.Identifier) && !ItemBans.Banned(i.Prefab);

        /// <summary><paramref name="id"/> is one of <paramref name="ids"/> (no LINQ: asked for every item a search looks at).</summary>
        private static bool Among(IReadOnlyCollection<Identifier> ids, Identifier id)
        {
            if (ids == null) { return false; }
            foreach (var x in ids) { if (x == id) { return true; } }
            return false;
        }

        /// <summary>
        /// Fetches that very item (vanilla's one-item constructor keeps it as its original target and abandons rather than take
        /// another copy, Ref R158; MustBeSpecificItem set as vanilla's own "getitem" order sets it, AIObjectiveManager.cs :631), so a copy over the dock or
        /// the one judged is the one taken; null when it can't, or when the item is locked, banned, stolen or gone (said once,
        /// "[CWP 自檢] 物資"). Called where objectives may be added. A fetch vanilla gives up on for a gate this rule missed is said
        /// too (<see cref="Watch"/>).
        /// </summary>
        internal static AIObjectiveGetItem Fetch(Character runner, Item item, AIObjectiveManager manager, bool equip = false)
        {
            if (runner == null || item == null || item.Removed || manager == null) { return null; }
            if (HardGate(item, runner) is SupplyMiss hard)
            {
                SelfCheck(item, $"{runner.Name} 要去拿 {Name(item)}，但它{SupplyRules.Words(hard)}：呼叫端沒先問物資規則");
                return null;
            }
            var get = new AIObjectiveGetItem(runner, item, manager, equip: equip) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false };
            Watch(get, runner, item);
            return get;
        }

        /// <summary>
        /// 2.22.10.2 review (spec-7): a cabinet in <paramref name="room"/> (not <paramref name="skip"/>) that <paramref name="runner"/>
        /// can reach and open from where it stands, not locked for it, of the place <paramref name="item"/> may be stored in, that
        /// takes the item: the nearest to <paramref name="near"/>; null: none. The lock and place test lives here, with the rest of
        /// the supply rule (R40). Not hot: a refused hand-over only (Ref R165).
        /// </summary>
        internal static Item ShelfIn(Hull room, Item item, Character runner, Item skip, Microsoft.Xna.Framework.Vector2 near)
        {
            if (room == null || item == null || runner == null) { return null; }
            Item best = null;
            float bestD = float.MaxValue;
            var world = ItemScan.World;
            for (int k = 0; k < world.Count; k++)
            {
                var i = world[k];
                if (i == skip || i == item || i.Removed || i.CurrentHull != room || i.NonInteractable || i.OwnInventory == null || !Storage.IsStorageLike(i) ||
                    i.GetRootInventoryOwner() is Character || !i.HasAccess(runner) || Armory.IsLocked(i, runner) || !runner.CanInteractWith(i) ||
                    !HomeScope.MayStore(item, i) || !i.OwnInventory.CanBePut(item))
                {
                    continue;
                }
                float d = Microsoft.Xna.Framework.Vector2.DistanceSquared(i.WorldPosition, near);
                if (d < bestD) { (best, bestD) = (i, d); }
            }
            return best;
        }
    }
}
