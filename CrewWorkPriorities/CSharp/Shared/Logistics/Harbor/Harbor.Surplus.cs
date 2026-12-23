using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 多的搬去哨站 (surplus, SPEC §7.1, design D6). Docked at home, what the sub holds above a stock target by more than
    /// &lt;HomeFixes surplusmargin&gt; moves to the station's storage, where Home &amp; Harbor counts it as the station's
    /// resource (items lying in the outpost, HHServer ItemResource). Only from <see cref="StockTargets.Gaps"/>: no target
    /// known (an empty list) is no surplus. Each stack (same item, same cabinet) is one Surplus job, offered only while no
    /// Stock or Craft job for that target is open. Never moved: a player's thing (TakeGate) or a player's placing, a
    /// cabinet a player made a main cabinet (cwp_storage home), what the reactor, turrets, loaders, weapons or machines
    /// hold, weapons and explosives (the Armory's), medicine (the medic's kit), anything worn or carried. Also, with the
    /// sub's storage fuller than 85 %, handheld ammo and materials from cabinets other than their kind's main cabinet.
    /// A stay moves at most the surplus it first saw per target (the counts are P3's; this never runs away).
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>The sub's storage counts as full above this share of its slots.</summary>
        private const float StorageFull = 0.85f;

        /// <summary>The gaps of the sub's targets (filled each scan).</summary>
        private static readonly List<StockGap> subGaps = new List<StockGap>();
        /// <summary>Per target this stay: the most it may still move (the first surplus seen, less what moved).</summary>
        private static readonly Dictionary<string, int> surplusLeft = new Dictionary<string, int>();
        /// <summary>Surplus items not offered yet (the backlog's part).</summary>
        private static int pendingSurplus;

        /// <summary>Round start.</summary>
        private static void ResetSurplus()
        {
            subGaps.Clear();
            surplusLeft.Clear();
            cappedSaid.Clear();
            pendingSurplus = 0;
        }

        /// <summary>A target's key ("Suits:" or "Medicine:antibiotics").</summary>
        private static string TargetKey(StockTarget t) => $"{t.Kind}:{t.Variant}";

        /// <summary>Every few seconds while docked: the targets' surplus and the storage pressure as Surplus jobs.</summary>
        private static void StepSurplus(bool docked, double now)
        {
            pendingSurplus = 0;
            if (!docked) { return; }
            subGaps.Clear();
            StockTargets.Gaps(HomeSide.Sub, subGaps);
            if (subGaps.Count == 0) { return; }
            var cabinets = SubCabinets();
            int margin = (int)Math.Round(Fixes.SurplusMargin.Value);
            foreach (var gap in subGaps)
            {
                int surplus = gap.Have - KeepOf(gap) - margin;
                if (surplus <= 0 || gap.Target.Kind == StockKind.Medicine || StockOpen(gap.Target)) { continue; }
                // 2.22.7 (12-18, S7-8, <HomeFixes stationcap>): the station holds enough of it already.
                if (StationCapped(gap)) { continue; }
                string key = TargetKey(gap.Target);
                if (!surplusLeft.TryGetValue(key, out int left)) { surplusLeft[key] = left = surplus; }
                int n = Math.Min(surplus, left) - InFlightFor(key);
                if (n <= 0) { continue; }
                var items = cabinets.SelectMany(c => c.OwnInventory.AllItems).Where(i => SurplusMatch(gap.Target, i) && MayMove(i, now)).Take(n).ToList();
                OfferSurplus(items, key, gap.Target.Label);
            }
            if (Fullness(cabinets) > StorageFull) { OfferPressure(cabinets, now); }
        }

        /// <summary>The sub's storage cabinets surplus may come from: storage furniture of the sub, not a player's main cabinet, not a machine.</summary>
        private static List<Item> SubCabinets() =>
            ItemScan.Of(ScanBucket.FixedContainer).Where(c => !c.Removed && c.OwnInventory != null && HomeScope.PlaceOf(c.Submarine) == HomePlace.Sub &&
                Storage.IsHomeStorage(c) && Storage.HoldsSpares(c) && !Storage.PlayerHome(c)).ToList();

        /// <summary>
        /// An item surplus may take: the sub's (origin), not set aside or claimed, nobody's, not a player's placing or made, not in a player-designated home,
        /// not issued, not a source of harm, not in the empties' bin, usable (half full or more).
        /// </summary>
        private static bool MayMove(Item item, double now) =>
            !Claimed(item) && Takeable(item, null, now) && !Storage.PlayerPlaced(item) && !Storage.PlayerHome(item.Container) && HomeScope.Origin(item, quiet: true) == HomePlace.Sub &&
            !Armory.IsIssued(item) && !Armory.InsideWeapon(item) && !Hazards.CarriesSource(item) && !Empties.InBin(item) && item.ConditionPercentage >= 50f &&
            item.Container?.GetComponent<Turret>() == null && item.Container?.GetComponent<Reactor>() == null;

        /// <summary>The tags <see cref="SurplusMatch"/> asks each cabinet item for (made once, not for each item).</summary>
        private static readonly Identifier suitTag = "deepdiving".ToIdentifier(), weldTag = "weldingfuel".ToIdentifier(), foamTag = "fireextinguisher".ToIdentifier(),
            rodTag = "reactorfuel".ToIdentifier(), cellTag = "mobilebattery".ToIdentifier();

        /// <summary>
        /// The item counts for this target by what it is (vanilla's tags; any mod using them): suits "deepdiving" worn as a
        /// suit, tanks "oxygensource", welding fuel "weldingfuel", extinguishers "fireextinguisher", rods "reactorfuel",
        /// cells "mobilebattery", a variant by its identifier. Weapons, explosives and medicine never.
        /// </summary>
        internal static bool SurplusMatch(StockTarget target, Item item)
        {
            if (item?.Prefab == null) { return false; }
            var kind = Storage.KindOf(item.Prefab);
            if (kind is StoreKind.Weapon or StoreKind.Explosive or StoreKind.Medicine or StoreKind.MedicalDevice) { return false; }
            if (target.Variant.Length > 0) { return item.Prefab.Identifier == target.Variant; }
            return target.Kind switch
            {
                StockKind.Suits => item.HasTag(suitTag) && item.GetComponent<Wearable>() != null,
                StockKind.O2Tanks => item.HasTag(Tags.OxygenSource),
                StockKind.WeldFuel => item.HasTag(weldTag),
                StockKind.Extinguish => item.HasTag(foamTag),
                StockKind.FuelRods => item.HasTag(rodTag),
                StockKind.Cells => item.HasTag(cellTag),
                _ => false,
            };
        }

        /// <summary>A Stock or Craft job for this target is open (moving it out now would only fetch it back).</summary>
        private static bool StockOpen(StockTarget target) =>
            HomeJobs.All.Any(j => j.Offer.Key.Kind == WorkKind.Restock && HomeTasks.Of(j.Offer.Key) is HomeTask.Stock or HomeTask.Craft &&
                target.Label.Length > 0 && j.Offer.Label.Contains(target.Label));

        /// <summary>Items surplus carries of this target hold now.</summary>
        private static int InFlightFor(string key) => carries.Values.Where(c => c.Task == HomeTask.Surplus && c.Target == key).Sum(c => c.Items.Count);

        /// <summary>Offers the stacks of these items as Surplus jobs (value OfChore 1); the rest counts as the backlog's.</summary>
        private static void OfferSurplus(List<Item> items, string key, string label)
        {
            // 2.22.7 (12-18, S7-7, <HomeFixes cleanupcrates>): no station cabinet but a cleanup crate takes it: nothing offered
            // (each offer would be granted, find no destination and be set aside, again and again).
            if (items.Count > 0 && !StationRoomFor(items[0])) { return; }
            int offered = 0;
            foreach (var load in Loads(items))
            {
                var carry = new Carry
                {
                    Task = HomeTask.Surplus,
                    Key = new WorkKey(WorkKind.Restock, load[0].ID, (int)HomeTask.Surplus),
                    Items = load,
                    Destination = Upkeep.ProbeCabinet,
                    Reown = true,
                    Label = $"多的搬去哨站：{(label.Length > 0 ? label : load[0].Name)} ×{load.Count}",
                    Target = key,
                    Still = () => !surplusLeft.TryGetValue(key, out int left) || left > 0,
                };
                if (Offer(carry, HomeValue.OfChore(HomeTask.Surplus, 1f))) { offered += load.Count; }
            }
            pendingSurplus += items.Count - offered;
        }

        /// <summary>
        /// The sub's storage over 85 %: one stack at a time of handheld ammo or materials lying outside their kind's main
        /// cabinet (the overflow), to the station.
        /// </summary>
        private static void OfferPressure(List<Item> cabinets, double now)
        {
            const string key = "Storage:";
            if (InFlightFor(key) > 0) { return; }
            var stack = cabinets.Where(c => !Storage.IsMainFor(c, StoreKind.Ammo) && !Storage.IsMainFor(c, StoreKind.Material)).SelectMany(c => c.OwnInventory.AllItems)
                .Where(i => Storage.KindOf(i.Prefab) is StoreKind.Ammo or StoreKind.Material && ItemCatalog.Of(i)?.TurretAmmo != true && MayMove(i, now))
                .GroupBy(i => (i.Prefab, i.Container)).OrderByDescending(g => g.Count()).FirstOrDefault()?.Take(LoadMax).ToList();
            if (stack == null || stack.Count == 0) { return; }
            OfferSurplus(stack, key, "櫃子快滿了");
        }

        /// <summary>The share of the cabinets' slots in use (0 with no cabinets).</summary>
        private static float Fullness(List<Item> cabinets)
        {
            int slots = 0, used = 0;
            foreach (var c in cabinets)
            {
                var inv = c.OwnInventory;
                slots += inv.Capacity;
                for (int i = 0; i < inv.Capacity; i++) { if (!inv.IsSlotEmpty(i)) { used++; } }
            }
            return slots == 0 ? 0f : used / (float)slots;
        }

        /// <summary>
        /// 2.22.7 K1 (SPEC-2.22.7 §3.3, L3): how many of a sub target the sub keeps before anything is surplus: the stock ledger's
        /// top-up for it (welding fuel: points over the points of a tank, rounded up) when the ledger wrote one, else the target's
        /// own want (2.22.6); &lt;HomeFixes surplusmargin&gt; is added on top by the caller. The read is recorded for self-check 物流 (d).
        /// </summary>
        internal static int KeepOf(StockGap gap)
        {
            if (!StockLedger.On) { return gap.Want; }
            var id = StockLedger.IdOf(gap.Target);
            if (!ShipLedger.TryWant(id, out var want))
            {
                StockLedger.ReadMissed(LedgerReader, id);
                return gap.Want;
            }
            StockLedger.ReadBy(LedgerReader, true);
            float per = gap.Target.Kind == StockKind.WeldFuel ? Math.Max(1f, Weights.Default.WeldFuelPerTank) : 1f;
            return Math.Max(0, (int)Math.Ceiling(want.Want / per - 0.001f));
        }

        /// <summary>The harbor's name as a reader of targets (self-check 物流 (d)).</summary>
        private const string LedgerReader = "港口";

        /// <summary>The stay's targets already said to be capped at the station (one line each per stay).</summary>
        private static readonly HashSet<string> cappedSaid = new HashSet<string>();

        /// <summary>
        /// 2.22.7 (12-18, S7-8, canisters-6; &lt;HomeFixes stationcap&gt;): the station already holds, usable (half full or more)
        /// in its storage, the sub's own keep of this target plus the station's own target of the kind (its oxygen or fuel rows):
        /// more would only pile up (12-18: the station's Reinforced Oxygen Tanks grew to 94 while every stay sent more). Said
        /// once per target and stay. Off: never capped.
        /// </summary>
        private static bool StationCapped(StockGap gap)
        {
            if (!Fixes.StationCap.On || HomeScope.Station == null) { return false; }
            int cap = KeepOf(gap) + StationWant(gap.Target.Kind);
            int has = 0;
            foreach (var c in ItemScan.Of(ScanBucket.FixedContainer))
            {
                if (c.Removed || c.OwnInventory == null || c.Submarine != HomeScope.Station || !Storage.HoldsSpares(c) || c.HasTag("refuelableitem".ToIdentifier())) { continue; }
                foreach (var i in c.OwnInventory.AllItems)
                {
                    if (i.ConditionPercentage >= 50f && SurplusMatch(gap.Target, i)) { has++; }
                }
            }
            if (has < cap) { return false; }
            string key = TargetKey(gap.Target);
            if (cappedSaid.Add(key))
            {
                Log($"多的 {(gap.Target.Label.Length > 0 ? gap.Target.Label : gap.Target.Kind.ToString())} 不再搬去哨站：哨站已經有 {has} 個（上限 {cap}：船上留的 + 哨站自己的目標）", Microsoft.Xna.Framework.Color.LightGray);
            }
            return true;
        }

        /// <summary>The station's own target of the kind (oxygen tanks, or reactor fuel for rods); 0 for any other kind.</summary>
        private static int StationWant(StockKind kind)
        {
            var mapped = kind == StockKind.O2Tanks ? StockKind.O2Tanks : kind == StockKind.FuelRods ? StockKind.ReactorFuel : (StockKind?)null;
            if (mapped == null) { return 0; }
            var gaps = new List<StockGap>();
            StockTargets.Gaps(HomeSide.Station, gaps);
            return gaps.Where(g => g.Target.Kind == mapped && g.Target.Variant.Length == 0).Select(g => g.Want).DefaultIfEmpty(0).Max();
        }

        /// <summary>
        /// 2.22.7 (12-18, S7-7, &lt;HomeFixes cleanupcrates&gt;): some station cabinet that is not a cleanup crate would take
        /// <paramref name="sample"/> (asked as a managed bot at home would; no bot at home: assumed yes). Off: always yes.
        /// </summary>
        private static bool StationRoomFor(Item sample)
        {
            if (!Fixes.CleanupCrates.On || sample == null) { return true; }
            var bot = Character.CharacterList.FirstOrDefault(c => c.IsBot && !c.IsDead && !c.Removed && Config.IsManagedBot(c) && HomeScope.IsAtHome(c));
            return bot == null || Upkeep.ProbeCabinet(bot, sample) != null;
        }

        /// <summary>A surplus carry put items in: this stay's budget for its target goes down.</summary>
        private static void SurplusMoved(string key, int stored)
        {
            if (surplusLeft.TryGetValue(key, out int left)) { surplusLeft[key] = Math.Max(0, left - stored); }
        }
    }
}
