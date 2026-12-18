// 2.22.2 (K4, ADDENDUM §23.2): the salvage board jobs. Kind Job, Sub = ErrandSource.WreckSalvage (30), Rest layer; one job is
// one item (APPROX: the spec's one-trip-takes-what-fits bundle is left for a later version, see NOTES-K4); at most
// <salvagehands> of them held at once, for at most <salvagetime> seconds from the vessel's first salvage offer. The route is
// the path cache's (K2; no finite route, no job) and the property risk cap applies (Risk.WithinCap, 0.01). The executor is
// CWP's StockMove: vanilla's GetItem for the item, then vanilla's ContainItem into where storage puts it on our subs (the
// container resolved at the grant; none: no trip); 2.22.2 deep review 3: as an away trip (StockMove.Away: allowed outside and
// on the enemy vessel, a GoTo there and back, an item on a dead enemy's body taken). Relapse (the vessel no
// longer Closed) withdraws every offer and stops the trips. 2.22.7 (K3): the trip is registered with Executor.Trips at
// TripPriority (unregistered, the actuated StockMove ranked 0); the wrecks and ruins are WreckSalvage.Sites.cs.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using static CrewWorkPriorities.Risk;

namespace CrewWorkPriorities
{
    /// <summary>The salvage board jobs (ADDENDUM §23.2): publish, appraise, act, end.</summary>
    internal static partial class WreckSalvage
    {
        private static readonly Identifier CleanupItemsId = "cleanupitems".ToIdentifier();
        /// <summary>Rest points per unit of vanilla price (a 200-mk find is worth 2 points over the class's own value).</summary>
        private const float PointsPerPrice = 0.01f;
        /// <summary>Weight of medicine and ammunition while the crew is short of them (MedBrief.MissingNow, AmmoStock's shortage).</summary>
        private const float ShortWeight = 2f;
        /// <summary>When each vessel's salvage began (its first offer).</summary>
        private static readonly Dictionary<int, double> started = new Dictionary<int, double>();
        /// <summary>Vessels whose salvage time ran out (said once).</summary>
        private static readonly HashSet<int> timedOut = new HashSet<int>();
        /// <summary>The item each live salvage lease went for.</summary>
        private static readonly Dictionary<BoardLease, Item> taking = new Dictionary<BoardLease, Item>();
        /// <summary>The vessel each live salvage lease is on (salvagehands counts per vessel).</summary>
        private static readonly Dictionary<BoardLease, int> vesselOf = new Dictionary<BoardLease, int>();
        /// <summary>Scratch: the live incidents.</summary>
        private static readonly List<(int Key, IncidentState State)> incidents = new List<(int, IncidentState)>();
        /// <summary>Scratch: a vessel's candidates.</summary>
        private static readonly List<Item> found = new List<Item>();
        /// <summary>2.22.2 deep review 3: <see cref="AnyoneCanTake"/>'s answer per item until a time (it asks storage per bot).</summary>
        private static readonly Dictionary<Item, (double Until, bool Can)> takeable = new Dictionary<Item, (double, bool)>();
        /// <summary>Seconds an <see cref="AnyoneCanTake"/> answer is kept.</summary>
        private const double TakeableFor = 5.0;

        /// <summary>Once a second (BoardJobs.Sources): each Closed enemy vessel's items as jobs, within the hands and the time.</summary>
        internal static void Publish(double now)
        {
            // 2.22.7 (K3): the wrecks and ruins first (<IncidentFixes salvagewrecks>, WreckSalvage.Sites.cs), then 2.22.2's vessels.
            PublishSites(now);
            if (!On) { return; }
            incidents.Clear();
            IncidentBook.Of(IncidentKind.EnemyVessel, incidents);
            foreach (var (key, state) in incidents)
            {
                if (state != IncidentState.Closed || Entity.FindEntityByID((ushort)key) is not Submarine sub || !Salvageable(sub)) { continue; }
                if (!started.TryGetValue(key, out double since)) { started[key] = since = now; }
                if (now - since > Fixes.SalvageTime.Value)
                {
                    if (timedOut.Add(key)) { Log.Key(LogArea.Logistics, $"[CWP 拾回] 敵船 {sub.Info?.Name} 拾回時間到（{Fixes.SalvageTime.Value:0} 秒）：不再派人"); }
                    continue;
                }
                Scan(sub, found);
                if (found.Count == 0) { continue; }
                if (since == now) { Log.Key(LogArea.Logistics, $"[CWP 拾回] 敵船 {sub.Info?.Name} 已肅清 → 拾回：{Tally(found)}（最多 {Fixes.SalvageHands.Value:0} 人）"); }
                found.Sort((a, b) => Points(b).CompareTo(Points(a)));
                // 2.22.2 review fix: at most salvagehands bots at a time (§23.2): the trips under way count (their items stay on
                // the board through BoardJobs' hold), only the hands left get new offers.
                int free = (int)Fixes.SalvageHands.Value - Trips(key);
                for (int i = 0; i < found.Count && free > 0; i++)
                {
                    if (taking.ContainsValue(found[i])) { continue; }
                    // 2.22.2 deep review 2: an item no bot of ours could take now (no home, no room on anyone, a heavy suit on
                    // a wet way) is not offered, so it does not hold a hand's slot and the next item gets it.
                    if (!AnyoneCanTake(found[i], now)) { continue; }
                    Offer(found[i], key);
                    free--;
                }
            }
        }

        /// <summary>
        /// Some managed bot on our subs passes the item tests of <see cref="Appraise"/> (not ignored, not kept off it by the
        /// failure memory, room, a dry way for a heavy suit, a home). 2.22.2 deep review 3: a bot the failure memory keeps off
        /// the item does not count (an item every bot just failed on no longer holds a hand's slot), the storage lookup comes
        /// last, and the answer is kept <see cref="TakeableFor"/> s (it ran for every scanned item and bot each second).
        /// </summary>
        private static bool AnyoneCanTake(Item item, double now)
        {
            if (takeable.TryGetValue(item, out var kept) && now < kept.Until) { return kept.Can; }
            if (takeable.Count > 1024) { takeable.Clear(); }
            // 2.22.7 (K3): a wreck's or ruin's heavy suit goes by the salvage haul (carried in hands across water, S2).
            bool can = CanAnyoneTake(item, now, Sides.PlaceOf(item.Submarine) is Place.Wreck or Place.Ruin);
            takeable[item] = (now + TakeableFor, can);
            return can;
        }

        /// <summary>Some bot of ours passes the item tests; <paramref name="hauled"/>: a heavy suit may cross water (the site haul).</summary>
        private static bool CanAnyoneTake(Item item, double now, bool hauled)
        {
            var hull = (item.GetRootInventoryOwner() as Character)?.CurrentHull ?? item.CurrentHull;
            if (hull == null) { return false; }
            bool heavy = item.HasTag(Tags.HeavyDivingGear);
            var key = new WorkKey(WorkKind.Job, item.ID, (int)ErrandSource.WreckSalvage);
            foreach (var bot in Roster.Bots)
            {
                if (bot == null || bot.Removed || !WorldState.IsAble(bot) || !WorldState.IsCrewSub(bot.Submarine) || item.IgnoreByAI(bot)) { continue; }
                if (FailMemory.Holds(bot, key, now) != null || !Fits(bot, item)) { continue; }
                if (heavy && !hauled && WetWay(bot, hull)) { continue; }
                if (HomeOf(item, bot) == null) { continue; }
                return true;
            }
            return false;
        }

        /// <summary>The live salvage trips on one vessel.</summary>
        private static int Trips(int vessel)
        {
            int n = 0;
            foreach (var pair in vesselOf)
            {
                if (pair.Value == vessel && pair.Key.Live) { n++; }
            }
            return n;
        }

        /// <summary>The item's Rest points over the class's value: price × weight (medicine and ammunition weigh more while short).</summary>
        private static float Points(Item item)
        {
            var role = RoleOf(item);
            bool short_ = (role == ItemRole.Medical && MedBrief.MissingNow.Count > 0) || (role == ItemRole.Ammunition && AmmoStock.ShortageText != null);
            return Math.Max(Price(item), 1) * PointsPerPrice * (short_ ? ShortWeight : 1f);
        }

        /// <summary>One item's job.</summary>
        private static void Offer(Item item, int vessel)
        {
            var key = new WorkKey(WorkKind.Job, item.ID, (int)ErrandSource.WreckSalvage);
            float value = LeaseRules.ClassValue(WorkClass.Upkeep);
            var stake = new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, points: value + Points(item));
            var offer = new WorkOffer(key, $"拾回：{item.Name}", "WreckSalvage", value, siteHull: (item.GetRootInventoryOwner() as Character)?.CurrentHull?.ID ?? item.CurrentHull?.ID ?? 0,
                cls: WorkClass.Upkeep, ttl: 3f, stake: stake);
            BoardJobs.Publish(new BoardJob
            {
                Offer = offer,
                Appraise = (bot, o) => Appraise(bot, item),
                Act = lease => Act(lease, item, vessel),
                Wanted = () => On && IncidentBook.State(IncidentKind.EnemyVessel, vessel) == IncidentState.Closed && !item.Removed,
                Ended = (lease, end, why) => Ended(lease, item, vessel, end, why),
                Group = Group,
            });
        }

        /// <summary>
        /// One bot's cell: from our sub, a finite route there and back (the path cache, running: K2; NaN → blocked), the item not
        /// ignored by the bot, the route's risk within the property cap. 2.22.2 review fixes: a place for it on our subs
        /// (Storage.HomeFor; none: vanilla's cleanup would search the wreck and drop it there), room on the bot (§23.2 CanBePut,
        /// see <see cref="Fits"/>: vanilla's GetItem must not equip it over the bot's own tool or suit and drop that), and a heavy
        /// suit only over a dry route inside (vanilla abandons a walk that needs diving gear while carrying one).
        /// </summary>
        private static Appraisal Appraise(Character bot, Item item)
        {
            // 2.22.2 review fix: the bot already on this trip keeps its cell on the vessel and with the item in its hands
            // (only a new trip starts from our sub).
            bool mine = Carries(bot, item);
            if (!mine && !WorldState.IsCrewSub(bot.Submarine)) { return Appraisal.Blocked("不在我們船上"); }
            if (!mine && item.IgnoreByAI(bot)) { return Appraisal.Blocked("原版不讓拿"); }
            if (mine && item.IsOwnedBy(bot)) { return new Appraisal(0f, true, 0f, default, 0f, 0f, pickup: item.ID); }
            var hull = (item.GetRootInventoryOwner() as Character)?.CurrentHull ?? item.CurrentHull;
            if (hull == null) { return Appraisal.Blocked("不在船艙裡"); }
            if (!mine)
            {
                if (HomeOf(item, bot) == null) { return Appraisal.Blocked("船上沒地方放"); }
                if (!Fits(bot, item)) { return Appraisal.Blocked("身上放不下"); }
                if (item.HasTag(Tags.HeavyDivingGear) && WetWay(bot, hull)) { return Appraisal.Blocked("重潛水衣要走水路（原版會放棄）"); }
            }
            float there = PathCache.Seconds(bot, hull.ID, true);
            if (mine && float.IsNaN(there)) { there = 0f; }
            if (float.IsNaN(there) || float.IsInfinity(there)) { return Appraisal.Blocked("沒有確定的路線"); }
            var parts = HazardMap.Route(bot, hull.ID, Weights.Default.DefaultWork);
            float risk = Combine(parts);
            if (!Risk.WithinCap(WorkClass.Upkeep, risk, 0f, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(there * 2f, true, risk, parts, 0f, 0f, pickup: item.ID);
        }

        /// <summary>
        /// 2.22.2 deep review 2: the bot can take the item without dropping anything, as vanilla's GetItem (equip: false) does it:
        /// into a pocket, else equipped (worn when it is wearable, the cleanup/load exception does not apply to StockMove) into
        /// its non-pocket slots, where whatever is there moves to a pocket and anything that cannot is dropped
        /// (HumanAIController.TakeItem). So suits, turret ammo boxes and two-handed items fit when those slots are free or
        /// what the bot holds there can go to a pocket; a worn suit or a tool with no pocket room still blocks. 2.22.2 deep review
        /// 3: everything to be moved needs its own free pocket (a welder and a flashlight in the hands under a two-handed box
        /// need two; both tested against the same free pocket, vanilla dropped the second).
        /// </summary>
        private static bool Fits(Character bot, Item item)
        {
            var inv = bot.Inventory;
            if (inv == null) { return false; }
            if (inv.CanBePut(item, InvSlotType.Any)) { return true; }
            return FitsIn(inv, item, item.GetComponent<Wearable>() ?? item.GetComponent<Pickable>());
        }

        /// <summary>
        /// 2.22.7 review (salvage-4): a wreck's or ruin's item as the site run carries it: an item with no pocket slot (a heavy
        /// suit) in both hands (its Holdable's slots: the haul takes it with TakeItem(wear: false)), never its worn slots (the
        /// carrier's own suit sits there); anything else as <see cref="Fits"/>.
        /// </summary>
        private static bool SiteFits(Character bot, Item item)
        {
            var inv = bot.Inventory;
            if (inv == null) { return false; }
            if (!Haul.HandsOnly(item) || item.GetComponent<Holdable>() is not Holdable hands) { return Fits(bot, item); }
            return FitsIn(inv, item, hands);
        }

        /// <summary>The item goes into <paramref name="pickable"/>'s non-pocket slots, what is there moving to free pockets.</summary>
        private static bool FitsIn(CharacterInventory inv, Item item, Pickable pickable)
        {
            if (pickable == null) { return false; }
            bool any = false;
            var moving = new HashSet<Item>();
            foreach (InvSlotType allowed in pickable.AllowedSlots)
            {
                if (allowed.HasFlag(InvSlotType.Any)) { continue; }
                for (int i = 0; i < inv.Capacity; i++)
                {
                    if (!allowed.HasFlag(inv.SlotTypes[i])) { continue; }
                    any = true;
                    var held = inv.GetItemAt(i);
                    if (held == null || held == item) { continue; }
                    bool pocket = false;
                    foreach (var s in held.AllowedSlots) { if (s.HasFlag(InvSlotType.Any)) { pocket = true; break; } }
                    if (!pocket || !inv.CanBePut(held, InvSlotType.Any)) { return false; }
                    moving.Add(held);
                }
            }
            if (moving.Count > 1)
            {
                int free = 0;
                for (int i = 0; i < inv.Capacity; i++)
                {
                    if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { free++; }
                }
                if (free < moving.Count) { return false; }
            }
            return any;
        }

        /// <summary>A live salvage lease of <paramref name="bot"/> went for <paramref name="item"/>.</summary>
        private static bool Carries(Character bot, Item item)
        {
            foreach (var pair in taking)
            {
                if (pair.Key.Bot == bot && pair.Value == item) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Where the item goes on our subs (Storage.HomeFor; null: nowhere there now). The trip is given this container, so
        /// vanilla's cleanup never looks for one on the wreck.
        /// </summary>
        private static ItemContainer HomeOf(Item item, Character bot)
        {
            var home = Storage.HomeFor(item, bot);
            return home != null && !home.Item.Removed && WorldState.IsCrewSub(home.Item.Submarine) && home.Inventory.CanBePut(item) ? home : null;
        }

        /// <summary>
        /// The way to <paramref name="hull"/> needs diving gear by vanilla's NeedsDivingGearOnPath: an outside leg, or a room on
        /// it (the target's included) that needs gear. Unknown route: assumed wet.
        /// </summary>
        private static bool WetWay(Character bot, Hull hull)
        {
            if (bot.AIController is not HumanAIController ai || ai.NeedsDivingGear(hull, out _)) { return true; }
            var route = PathCache.Find(bot, hull.ID, true, out float leg, out _);
            if (route == null) { return float.IsNaN(leg); }
            if (route.Unreachable || route.Outside > 0f) { return true; }
            foreach (int id in route.Hulls)
            {
                if (Leases.HullOf(id) is Hull h && ai.NeedsDivingGear(h, out _)) { return true; }
            }
            return false;
        }

        /// <summary>The grant: StockMove fetches the item and carries it into its home on our subs (vanilla's GetItem and ContainItem).</summary>
        private static Actuation Act(BoardLease lease, Item item, int vessel)
        {
            if (lease.Bot == null || item.Removed) { return null; }
            var home = HomeOf(item, lease.Bot);
            if (home == null) { return null; }
            // 2.22.7 (K3): registered as a trip so it ranks (an actuated StockMove reports its own Priority field, 0: below Idle).
            if (lease.Bot.AIController is not HumanAIController ai) { return null; }
            var bot = lease.Bot;
            var objective = new AIObjectiveStockMove(bot, ai.ObjectiveManager, item, home) { Away = true, CanTake = it => Fits(bot, it) };
            Executor.Trips.Add(ai.ObjectiveManager, objective, new TripInfo(GearKind.Stow, $"拾回：{item.Name}", TripPriority, Cond.None));
            if (!ai.ObjectiveManager.Objectives.Contains(objective)) { return null; }
            lease.Pickup = item.ID;
            taking[lease] = item;
            vesselOf[lease] = vessel;
            return new Actuation
            {
                Label = CleanupItemsId,
                Make = (l, m) => objective,
                // 2.22.2 review fix: in hand, the progress is the way home (flat at "picked up", the return ended as stalled).
                Measure = l => item.IsOwnedBy(l.Bot) ? Carried - Vector2.Distance(l.Bot.WorldPosition, home.Item.WorldPosition) / Percent
                    : -Vector2.Distance(l.Bot.WorldPosition, item.WorldPosition) / Percent,
                Done = l => !item.IsOwnedBy(l.Bot) && WorldState.IsCrewSub(item.Submarine),
                Abort = l => IncidentBook.State(IncidentKind.EnemyVessel, vessel) != IncidentState.Closed ? "敵人又出現" : null,
                StallAfter = Weights.Default.DefaultWork * 6f,
            };
        }

        /// <summary>Measure scale (distance in hundreds of units).</summary>
        private const float Percent = 100f;
        /// <summary>Measure offset once the item is in hand (above any walk to it, so the pickup counts as progress).</summary>
        private const float Carried = 100000f;

        /// <summary>A salvage lease ended: brought home (counted, the line), or cut short by the enemy (interrupted).</summary>
        private static void Ended(BoardLease lease, Item item, int vessel, LeaseEnd end, string why)
        {
            taking.Remove(lease);
            vesselOf.Remove(lease);
            if (lease.Bot == null) { return; }
            if (!item.Removed && WorldState.IsCrewSub(item.Submarine) && !item.IsOwnedBy(lease.Bot))
            {
                int i = Array.IndexOf(Roles, RoleOf(item));
                if (i >= 0) { brought[i]++; }
                StockLedger.Salvaged(i >= 0 ? RoleWord(i) : "其他", 1); // 2.22.7 K3 merge (NOTES-K1 §5): the ledger's 補回 and D8's trip line
                var at = item.Container;
                Log.Key(LogArea.Logistics, $"[CWP 拾回] {lease.Bot.Name} 帶回 {item.Name} → {(at != null ? $"{at.Name} @{at.CurrentHull?.DisplayName?.Value ?? "?"}" : "船上")}");
                return;
            }
            if (IncidentBook.State(IncidentKind.EnemyVessel, vessel) != IncidentState.Closed)
            {
                interrupted++;
                Log.Key(LogArea.Logistics, $"[CWP 拾回] {lease.Bot.Name} 中斷：敵人又出現，回船");
            }
        }

        /// <summary>2.22.2 deep review 3: <paramref name="bot"/> is out on a live salvage trip (Stranded leaves it out there).</summary>
        internal static bool OnTrip(Character bot)
        {
            foreach (var pair in taking)
            {
                if (pair.Key.Bot == bot && pair.Key.Live) { return true; }
            }
            // 2.22.7 (K3): a wreck or ruin run too.
            foreach (var pair in siteRuns)
            {
                if (pair.Key.Bot == bot && pair.Key.Live) { return true; }
            }
            return false;
        }

        /// <summary>For the live check: every item a live salvage lease went for, with its vessel's state now.</summary>
        internal static IEnumerable<KeyValuePair<BoardLease, Item>> Taking => taking;

        /// <summary>Round start.</summary>
        private static void ResetJobs()
        {
            started.Clear();
            timedOut.Clear();
            taking.Clear();
            vesselOf.Clear();
            incidents.Clear();
            found.Clear();
            takeable.Clear();
            ResetSites();
        }
    }
}
