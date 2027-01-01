using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Smoke checks for 2.20.7's storage (run by cwp:selftest in a round): they sweep what is really loaded and aboard now
    /// (every item prefab of every mod, every cabinet, every item in them and on the floors of the sub and of our station
    /// while joined, every refill shelf) and check what must hold across modules, naming the item or device that breaks
    /// it: a home is real storage furniture with room; when some cabinet that the item's own labels accept has room, a home
    /// is found; putting away and gathering agree, and what was put away is not carried on (no back and forth); each kind
    /// with stock has one main cabinet that takes it; cabinets next to a fabricator are the workshop's; a refill shelf's
    /// wiring agrees with the oxygen the game lets flow into it; and a bot outside is never sent to a cabinet.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>Items looked at (cabinet contents and floors), at most.</summary>
        private const int SmokeItems = 900;

        private static void StorageSmoke()
        {
            if (Submarine.MainSub == null || !Config.IsAuthority || !Storage.Settings.Enabled)
            {
                Log("收納冒煙：沒有回合或分區收納關閉，略過", Color.Orange);
                return;
            }
            KindSweep();
            var cabinets = Storage.MapCabinets();
            Log($"收納冒煙：地圖上 {cabinets.Count} 個櫃子/貨箱（船{(HomeScope.Station != null && HomeScope.IsHome(HomeScope.Station) ? "＋接上的自家哨站" : "")}）");
            CabinetSmoke(cabinets);
            RefillerSmoke();
            var bots = Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsDead && !c.Removed && !c.IsIncapacitated).ToList();
            var bot = bots.Where(c => c.CurrentHull != null && HomeScope.IsHome(c.Submarine)).OrderBy(c => WorldState.IsCrewSub(c.Submarine) ? 0 : 1).FirstOrDefault();
            OutsideSmoke(bots, cabinets);
            if (bot == null)
            {
                Log("收納冒煙：沒有在家的 CWP bot → 略過要 bot 的檢查（上面的不受影響）", Color.Orange);
                return;
            }
            HomeSmoke(bot, cabinets);
            MainSmoke(bot, cabinets);
            Log(Storage.Command("home"));
        }

        /// <summary>Every item prefab (other mods too) gets a kind without an error; the kinds of a few vanilla items people check.</summary>
        private static void KindSweep()
        {
            var failures = new List<string>();
            var counts = new Dictionary<StoreKind, int>();
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                try
                {
                    var kind = Storage.KindOf(prefab);
                    counts[kind] = counts.TryGetValue(kind, out int n) ? n + 1 : 1;
                }
                catch (Exception e) { failures.Add($"{prefab.Name}[{prefab.Identifier}]（{prefab.ContentPackage?.Name}）：{e.GetType().Name} {e.Message}"); }
            }
            SmokeResult("收納種類：每個物品（含模組）都分得出種類", failures, ItemPrefab.Prefabs.Count());
            Log("收納種類：" + string.Join("、", counts.OrderBy(p => p.Key).Select(p => $"{Storage.KindName(p.Key)} {p.Value}")));
            var expected = new (string Id, StoreKind Kind)[]
            {
                ("antibleeding1", StoreKind.Medicine), ("oxygentank", StoreKind.Diving), ("divingmask", StoreKind.Diving), ("fuelrod", StoreKind.ReactorFuel),
                ("batterycell", StoreKind.Battery), ("smg", StoreKind.Weapon), ("smgmagazine", StoreKind.Ammo), ("uex", StoreKind.Explosive),
                ("fraggrenade", StoreKind.Explosive), ("wrench", StoreKind.Tool), ("weldingfueltank", StoreKind.WeldingFuel), ("steel", StoreKind.Material),
            };
            var wrong = new List<string>();
            foreach (var (id, kind) in expected)
            {
                if (!ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab prefab)) { continue; }
                var got = Storage.KindOf(prefab);
                if (got != kind) { wrong.Add($"{prefab.Name}[{id}] 是 {Storage.KindName(got)}，應該是 {Storage.KindName(kind)}"); }
            }
            SmokeResult("收納種類：原版的藥、氧氣瓶、燃料棒、電池、槍、彈匣、炸藥、工具、焊接燃料、原料", wrong, expected.Length);
        }

        /// <summary>
        /// Every cabinet of the map is real storage furniture (not worn, not carried, not a device, a crate flagged as one),
        /// and the cabinets right next to a fabricator or deconstructor are the workshop's (2.20.5: the workshop had none).
        /// </summary>
        private static void CabinetSmoke(List<Item> cabinets)
        {
            var failures = new List<string>();
            foreach (var c in cabinets)
            {
                Storage.CabinetInfo(c, out _, out _, out bool crate);
                if (c.GetComponent<Wearable>() != null) { failures.Add($"{At(c)} 是穿戴的東西"); }
                if (c.GetRootInventoryOwner() is Character holder) { failures.Add($"{At(c)} 在 {holder.Name} 身上"); }
                if (c.HasTag("mobilecontainer".ToIdentifier())) { failures.Add($"{At(c)} 是隨身的工具箱/醫療箱"); }
                if (c.GetComponent<Fabricator>() != null || c.GetComponent<Deconstructor>() != null || c.GetComponent<Reactor>() != null) { failures.Add($"{At(c)} 是機器"); }
                if (Storage.ShelfOf(c) != null && !crate) { failures.Add($"{At(c)} 是貨架上的貨箱，卻當成固定的櫃子"); }
            }
            SmokeResult("收納地圖：只有真的收納家具", failures, cabinets.Count);

            var benches = new List<string>();
            int looked = 0;
            float reach = Math.Min(Storage.Settings.Workshop, 400f);
            foreach (var device in Item.ItemList.Where(i => !i.Removed && i.ParentInventory == null && i.CurrentHull != null && HomeScope.IsHome(i.Submarine) &&
                (i.GetComponent<Deconstructor>() != null || (i.GetComponent<Fabricator>() != null && !i.HasTag("medicalfabricator".ToIdentifier()) &&
                !i.Prefab.Identifier.Value.Contains("medical", StringComparison.OrdinalIgnoreCase)))))
            {
                if (reach <= 0f) { break; }
                var near = cabinets.Where(c => c.CurrentHull == device.CurrentHull && Vector2.Distance(c.WorldPosition, device.WorldPosition) <= reach &&
                    Storage.CabinetInfo(c, out var z, out _, out bool crate) && !crate && z != Zone.Medical).ToList();
                if (near.Count == 0) { continue; }
                looked++;
                if (!near.Any(c => Storage.CabinetInfo(c, out var z, out _, out _) && z == Zone.Workshop))
                {
                    benches.Add($"{At(device)} 旁邊的 {string.Join("、", near.Take(3).Select(At))} 都不是工作檯區");
                }
            }
            SmokeResult("收納地圖：製造機/拆解機旁邊的櫃子屬於工作檯", benches, looked);
        }

        /// <summary>Local filling power and a generator's delivered oxygen are independent on a brownout.</summary>
        private static void RefillPowerChecks()
        {
            Check("充氣架：本地電壓必須高於 0.1，充電座仍用自己的門檻",
                !Storage.RefillPower(10f, 0.1f) && Storage.RefillPower(10f, 0.14f) && Storage.RefillPower(1000f, 0.14f) &&
                Storage.RefillPower(0f, 0f) && Storage.RefillPower(10f, 0.02f, battery: true));
            var slot = System.Xml.Linq.XElement.Parse("<Item><StatusEffect type='OnContaining' Condition='2.0'>" +
                "<Conditional Voltage='gt 0.1' targetcontainer='true' targetitemcomponent='OxygenGenerator'/>" +
                "<Conditional HasTag='refillableoxygensource'/></StatusEffect></Item>");
            bool local = Storage.LocalTankFilling(slot);
            slot.Element("StatusEffect").Element("Conditional").SetAttributeValue("Voltage", "gt 0.5");
            Check("充氣架：按瓶槽的實際補氣條件辨識低壓模式", local && !Storage.LocalTankFilling(slot));
            var residual = new Storage.RefillSupply(false, true, 15f, 15f, false);
            var drained = new Storage.RefillSupply(false, true, 0f, 0f, false);
            Check("充氣架：低壓斷供時殘流和耗盡都不派人補氣", residual.Agrees && residual.Residual && !residual.CanFill &&
                drained.Agrees && !drained.Residual && !drained.CanFill);
            var restored = new Storage.RefillSupply(true, false, 15f, 15f, false);
            var intake = new Storage.RefillSupply(true, true, 0f, 10f, false);
            Check("充氣架：恢復供氧或另有進氣口就能補氣", restored.Agrees && restored.CanFill &&
                intake.Agrees && intake.CanFill && !intake.Residual);
            var blocked = new Storage.RefillSupply(true, false, 15f, 0f, true);
            Check("充氣架：有供應卻沒流量、無來源冒流、低壓時出現其他不明流入仍要告警",
                !blocked.CanFill && !blocked.Agrees && !new Storage.RefillSupply(true, false, 0f, 0f, false).Agrees &&
                !new Storage.RefillSupply(false, false, 15f, 15f, false).Agrees &&
                !new Storage.RefillSupply(false, true, 15f, 25f, false).Agrees);
        }

        /// <summary>
        /// Each refill shelf at home: whether it really tops up, and, for a vent shelf on power, whether the wiring CWP reads
        /// (a running oxygen generator or an intake vent with air) agrees with the oxygen the game lets flow into it now.
        /// </summary>
        private static void RefillerSmoke()
        {
            RefillPowerChecks();
            var failures = new List<string>();
            int looked = 0;
            bool settled = (GameMain.GameSession?.RoundDuration ?? 0f) > 10f;
            foreach (var shelf in Item.ItemList.Where(i => !i.Removed && i.CurrentHull != null && HomeScope.IsHome(i.Submarine) &&
                (Storage.IsRefillerKind(i, false) || Storage.IsRefillerKind(i, true))))
            {
                looked++;
                bool works = Storage.RefillerWorks(shelf);
                var powered = shelf.GetComponent<Powered>();
                string power = powered == null ? "不用電" : $"電壓 {powered.Voltage:0.##}";
                if (shelf.GetComponent<OxygenGenerator>() is OxygenGenerator generator)
                {
                    power = $"電壓 {generator.Voltage:0.##}，供氧門檻 {generator.MinVoltage:0.##}，送氧量 {generator.CurrFlow:0.##}";
                }
                var links = shelf.linkedTo.OfType<Item>().Select(l => l.Name).Distinct().ToList();
                Log($"充氣架/充電座 {At(shelf)}：{(works ? "會充" : "不會充")}（{power}；連到 {(links.Count == 0 ? "沒有" : string.Join("、", links))}）");
                if (shelf.GetComponent<Vent>() is not Vent vent || powered == null ||
                    !Storage.RefillPower(powered.PowerConsumption, powered.Voltage) || !settled) { continue; }
                var supply = Storage.SupplyAt(shelf, vent);
                if (supply.Residual)
                {
                    Log($"充氣架 {At(shelf)}：製氧機低壓停供，殘流 {vent.OxygenFlow:0.##}，不派補氣");
                    if (works) { failures.Add($"{At(shelf)}：製氧機只剩殘流，卻還會派去充氣"); }
                }
                if (!supply.Agrees)
                {
                    failures.Add($"{At(shelf)}：照接線{(supply.Wired ? "有" : "沒有")}氧氣來源，遊戲裡{(supply.Flowing ? "有" : "沒有")}氧氣流進去" +
                        $"（製氧機流量 {vent.OxygenFlow:0.##}，總流量 {vent.TotalOxygenFlow:0.##}，連到 {string.Join("、", links)}）");
                }
            }
            SmokeResult("充氣架：接線判斷和遊戲裡的氧氣流一致", failures, looked);
            // A spent tank parked on a shelf that doesn't top up, while a working one has room: the move should take it.
            foreach (var shelf in Item.ItemList.Where(i => !i.Removed && i.CurrentHull != null && HomeScope.IsHome(i.Submarine) && Storage.IsRefillerKind(i, false) && !Storage.RefillerWorks(i)))
            {
                var spent = shelf.OwnInventory?.AllItems.Where(t => Storage.NeedsRefill(t, out bool b) && !b).ToList();
                if (spent?.Count > 0) { Log($"注意：{At(shelf)} 不會充，上面有 {spent.Count} 個沒滿的氧氣瓶（{string.Join("、", spent.Take(3).Select(t => $"{t.ConditionPercentage:0}%"))}），歸位會把它們拿去會充的架子", Color.Orange); }
            }
        }

        /// <summary>A crew bot outside is never sent to a cabinet (it has no home to walk to from out there).</summary>
        private static void OutsideSmoke(List<Character> bots, List<Item> cabinets)
        {
            var outside = bots.Where(c => c.CurrentHull == null).ToList();
            var sample = cabinets.SelectMany(c => c.OwnInventory?.AllItems ?? Enumerable.Empty<Item>()).Take(20).ToList();
            if (outside.Count == 0 || sample.Count == 0) { Log("收納冒煙：沒有在船外的 bot，略過「船外不派去櫃子」"); return; }
            var failures = new List<string>();
            foreach (var c in outside)
            {
                foreach (var item in sample)
                {
                    if (Storage.HomeFor(item, c) is ItemContainer home) { failures.Add($"{c.Name} 在船外，{At(item)} 卻被派去 {At(home.Item)}"); }
                }
            }
            SmokeResult("收納：船外的 bot 不會被派去櫃子", failures, outside.Count * sample.Count);
        }

        /// <summary>
        /// For every item in the cabinets and on the floors at home: its home (HomeFor) is a cabinet of the map (or a
        /// working refill shelf for a spent tank) with room for it, allowed by the ownership boundary, a crate on the floor only if
        /// it already holds the same; with no home, no cabinet that the item's own labels accept has room; gathering would take
        /// an item in a cabinet where putting it away would; and once put away, gathering leaves it there.
        /// </summary>
        private static void HomeSmoke(Character bot, List<Item> cabinets)
        {
            var cabinetSet = new HashSet<Item>(cabinets);
            var items = cabinets.SelectMany(c => c.OwnInventory?.AllItems ?? Enumerable.Empty<Item>())
                .Concat(Item.ItemList.Where(i => !i.Removed && i.ParentInventory == null && i.CurrentHull != null && HomeScope.IsHome(i.Submarine) &&
                    !i.NonInteractable && !i.HiddenInGame && !i.DontCleanUp && i.GetComponents<Pickable>().Any(p => p is not Door && p.CanBePicked) &&
                    i.GetComponent<Holdable>()?.Attached != true && !cabinetSet.Contains(i) && i.GetComponent<Wire>() == null))
                .Take(SmokeItems).ToList();
            var real = new List<string>();
            var found = new List<string>();
            var agree = new List<string>();
            var stays = new List<string>();
            int homed = 0, homeless = 0;
            foreach (var item in items)
            {
                try
                {
                    var home = Storage.HomeFor(item, bot)?.Item;
                    bool spent = Storage.NeedsRefill(item, out bool battery);
                    if (home == null)
                    {
                        homeless++;
                        var free = cabinets.FirstOrDefault(c => LabelsAccept(c, item, bot));
                        if (free != null) { found.Add($"{At(item)} 沒有家（{Storage.HomeReason(item)}），但 {At(free)} 有空位，而且它的標籤收得下"); }
                        continue;
                    }
                    homed++;
                    var box = home.GetComponent<ItemContainer>();
                    bool known = Storage.CabinetInfo(home, out _, out _, out bool crate);
                    if (!known && !(spent && Storage.IsRefiller(home, battery))) { real.Add($"{At(item)} 的家 {At(home)} 不是收納家具"); }
                    else if (home.GetComponent<Wearable>() != null || home.GetRootInventoryOwner() is Character) { real.Add($"{At(item)} 的家 {At(home)} 是身上的東西"); }
                    else if (item.Container != home && box?.Inventory.CanBePut(item) != true) { real.Add($"{At(item)} 的家 {At(home)} 沒有空位"); }
                    else if (crate && home.Container == null && !Storage.IsSled(home) && !home.OwnInventory.AllItems.Any(i => i.Prefab == item.Prefab)) { real.Add($"{At(item)} 的家是貨箱 {At(home)}，裡面卻沒有同樣的東西"); }
                    else if (!HomeScope.MayStore(item, home)) { real.Add($"{At(item)}（{HomeScope.PlaceName(HomeScope.Origin(item, quiet: true))}的）的家 {At(home)} 在另一處"); }
                    else if (spent && Storage.IsRefillerKind(home, battery) && !Storage.RefillerWorks(home)) { real.Add($"沒滿的 {At(item)} 的家是不會充的 {At(home)}"); }
                    if (spent) { continue; }
                    // Putting away and gathering agree: what gathering would move now goes where putting away would put it.
                    if (item.Container != null && cabinetSet.Contains(item.Container) && Storage.GatherTarget(item, bot) is Item gather && gather != home)
                    {
                        agree.Add($"{At(item)}：收納會放 {At(home)}，集中卻要搬到 {At(gather)}");
                    }
                    // Once where putting away puts it, gathering leaves it there (no back and forth).
                    if (home != item.Container && cabinetSet.Contains(home) && Storage.GatherTarget(item, bot, home) is Item next)
                    {
                        stays.Add($"{At(item)} 收進 {At(home)} 之後，集中又會搬到 {At(next)}");
                    }
                }
                catch (Exception e) { real.Add($"{At(item)}：{e.GetType().Name} {e.Message}"); }
            }
            Log($"收納冒煙：{items.Count} 件（櫃子裡和地上）用 {bot.Name} 找家：有家 {homed}、沒有家 {homeless}");
            SmokeResult("收納：家都是有空位、不跨處的收納家具", real, homed);
            SmokeResult("收納：有櫃子的標籤收得下、也有空位時就找得到家", found, homeless);
            SmokeResult("收納：收納和集中選的櫃子一樣", agree, homed);
            SmokeResult("收納：收好的東西集中不會再搬（不會搬來搬去）", stays, homed);
        }

        /// <summary>
        /// A cabinet that clearly could take the item now, by vanilla's own rules alone: fixed, the bot may open it, it has
        /// room, its rules allow the item and the item's labels don't exclude it, the ownership boundary allows it, no fire,
        /// no radiation, reachable from the bot's sub (and not a refill shelf for a spent tank).
        /// </summary>
        private static bool LabelsAccept(Item cabinet, Item item, Character bot)
        {
            if (!Storage.CabinetInfo(cabinet, out _, out _, out bool crate) || crate || cabinet.Removed || cabinet == item.Container) { return false; }
            var c = cabinet.GetComponent<ItemContainer>();
            if (c?.Inventory == null || !cabinet.HasAccess(bot) || !cabinet.IsInteractable(bot) || !c.Inventory.CanBePut(item) || !c.ShouldBeContained(item, out _)) { return false; }
            if (!item.IsContainerPreferred(c, out bool defined, out _) && defined) { return false; }
            if (Storage.NeedsRefill(item, out bool battery) && Storage.IsRefillerKind(cabinet, battery)) { return false; }
            if (!HomeScope.MayStore(item, cabinet) || cabinet.Condition <= 0f || cabinet.CurrentHull == null || cabinet.CurrentHull.FireSources.Count > 0 ||
                FireSafety.InDanger(cabinet.WorldPosition, FireSafety.Settings.Standoff, cabinet.CurrentHull) || Hazards.KeepsOut(bot, cabinet.WorldPosition, cabinet.CurrentHull) ||
                bot.IsItemTakenBySomeoneElse(cabinet))
            {
                return false;
            }
            var sub = bot.Submarine;
            return sub != null && (cabinet.Submarine == sub || sub.IsConnectedTo(cabinet.Submarine));
        }

        /// <summary>
        /// Each kind with stock in the cabinets of a place has a main cabinet (unless no fixed cabinet there takes it at all),
        /// one tag per kind and place, and the main cabinet takes that stock.
        /// </summary>
        private static void MainSmoke(Character bot, List<Item> cabinets)
        {
            var stock = new Dictionary<(HomePlace, StoreKind), List<Item>>();
            foreach (var c in cabinets)
            {
                if (!Storage.CabinetInfo(c, out _, out var place, out _)) { continue; }
                foreach (var item in c.OwnInventory?.AllItems ?? Enumerable.Empty<Item>())
                {
                    var key = (place, Storage.KindOf(item.Prefab));
                    if (!stock.TryGetValue(key, out var list)) { stock[key] = list = new List<Item>(); }
                    list.Add(item);
                }
            }
            var missing = new List<string>();
            var doubled = new List<string>();
            var refuses = new List<string>();
            foreach (var pair in stock)
            {
                var (place, kind) = pair.Key;
                string what = $"{HomeScope.PlaceName(place)}的{Storage.KindName(kind)}";
                var main = Storage.MainOf(place, kind, pair.Value[0]);
                int tags = Storage.MainTags(place, kind);
                if (tags > 1) { doubled.Add($"{what} 有 {tags} 個主櫃"); }
                if (main == null)
                {
                    var taker = cabinets.FirstOrDefault(c => Storage.CabinetInfo(c, out _, out var p, out bool crate) && p == place && !crate &&
                        pair.Value.Any(i => Storage.MainTakes(c, i)));
                    if (taker != null) { missing.Add($"{what} 有 {pair.Value.Count} 件（例：{At(pair.Value[0])}），卻沒有主櫃；{At(taker)} 就收得下"); }
                    continue;
                }
                if (!pair.Value.Any(i => Storage.MainTakes(main, i))) { refuses.Add($"{what} 的主櫃 {At(main)} 收不下任何一件（例：{At(pair.Value[0])}）"); }
            }
            SmokeResult("收納：每類有庫存的東西都有主櫃", missing, stock.Count);
            SmokeResult("收納：每類每處只有一個主櫃", doubled, stock.Count);
            SmokeResult("收納：主櫃收得下自己那類東西", refuses, stock.Count);
        }
    }
}
