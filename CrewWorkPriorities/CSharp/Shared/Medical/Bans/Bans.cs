using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 禁用清單 (2.20.5): what medical.xml's &lt;Ban&gt; rows (<see cref="ItemBans"/>) mean beyond the bots' own choices,
    /// which ask ItemBans where they count, fetch and treat. No new banned item appears: stores stop offering one (on the
    /// server ItemPrefab.CanBeBoughtFrom says no, the one test vanilla's
    /// new stock and its stock update per world step both use; a stock saved before the ban loses it at that update, with
    /// the daily specials, not at load, because clients load the same save without CWP's say), and the round start's
    /// placement in containers skips it (AutoItemPlacer.CreateItems, which only the server runs; clients get the spawned
    /// items from it). What exists stays, a player's property, a mission's item, a saved inventory: once a round the
    /// console lists the banned items aboard and where they are, and the medic may deconstruct one for an ingredient
    /// (MedicalCrafting, its other rules unchanged). Prefabs are never unregistered and recipes never hidden.
    /// </summary>
    internal static class Bans
    {
        internal static Module Register() => new Module("禁用清單")
        {
            Reset = Reset,
            Tick = (m, c) => Announce(),
            Sections = new[] { new SettingsSection("Bans", ItemBans.Settings.Load) },
            Patches = p =>
            {
                p.Patch(typeof(ItemPrefab), nameof(ItemPrefab.CanBeBoughtFrom), typeof(Bans), postfix: nameof(BoughtPostfix),
                    args: new[] { typeof(Location.StoreInfo), typeof(PriceInfo).MakeByRefType() });
                p.Patch(typeof(Location), nameof(Location.UpdateStores), typeof(Bans), prefix: nameof(UpdateStoresPrefix));
                p.Patch(typeof(AutoItemPlacer), nameof(AutoItemPlacer.CreateItems), typeof(Bans), prefix: nameof(CreateItemsPrefix));
            }
        };

        /// <summary>How many lines the round's console line names at most (kinds, and places per kind).</summary>
        private const int Shown = 6, Places = 3;

        /// <summary>The round's line was said (or there was nothing to say).</summary>
        private static bool announced;
        /// <summary>Placements in containers skipped since the last round line, per item (loot regenerated mid-round too).</summary>
        private static readonly Dictionary<Identifier, int> skipped = new Dictionary<Identifier, int>();

        /// <summary>Round start: the rows are read again, and the round's line is said once more.</summary>
        public static void Reset()
        {
            ItemBans.Reset();
            announced = false;
        }

        /// <summary>The stores' test of what they sell: not a banned item (the server's stock only; clients get it with the save).</summary>
        public static void BoughtPostfix(ItemPrefab __instance, ref bool __result)
        {
            try
            {
                if (__result && Config.IsAuthority && ItemBans.From(__instance, ItemBans.Caller.Store)) { __result = false; }
            }
            catch (Exception e) { ModLog.Error("Bans.Bought", e); }
        }

        /// <summary>
        /// Before the stock update of a world step: what a stock saved before the ban still holds, and the daily specials,
        /// come off the shelves (vanilla's update would take the stock off by the same test, but not the specials; one gone
        /// makes vanilla draw new specials in the same step, since their count no longer matches).
        /// </summary>
        public static void UpdateStoresPrefix(Location __instance)
        {
            try
            {
                if (!Config.IsAuthority || __instance?.Stores == null) { return; }
                var gone = new List<string>();
                foreach (var store in __instance.Stores.Values)
                {
                    foreach (var stock in store.Stock.Where(s => ItemBans.From(s.ItemPrefab, ItemBans.Caller.Store)).ToList())
                    {
                        store.Stock.Remove(stock);
                        gone.Add($"{stock.ItemPrefab.Name.Value}×{stock.Quantity}");
                    }
                    store.DailySpecials.RemoveAll(p => ItemBans.From(p, ItemBans.Caller.Store));
                }
                if (gone.Count == 0) { return; }
                DebugConsole.NewMessage($"[CWP 禁用] {__instance.DisplayName.Value} 的商店下架禁用物品：{string.Join("、", gone.Distinct().Take(Shown))}" +
                    $"{(gone.Count > Shown ? $" 等 {gone.Count} 項" : "")}", Color.LightBlue);
            }
            catch (Exception e) { ModLog.Error("Bans.UpdateStores", e); }
        }

        /// <summary>
        /// The round start's placement of one kind of item in one container: a banned kind is placed nowhere (an empty list,
        /// the original skipped; the counting around it only adds what comes back).
        /// </summary>
        public static bool CreateItemsPrefix(ItemPrefab itemPrefab, ref List<Item> __result)
        {
            try
            {
                if (!Config.IsAuthority || !ItemBans.From(itemPrefab, ItemBans.Caller.Loot)) { return true; }
                __result = new List<Item>();
                skipped[itemPrefab.Identifier] = skipped.GetValueOrDefault(itemPrefab.Identifier) + 1;
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("Bans.CreateItems", e);
                return true;
            }
        }

        /// <summary>
        /// Once a round, when the list has rows in force: the banned items aboard (our subs, our outpost, what the crew
        /// carries) with where they are, and what the round start left out of containers. Nothing is removed.
        /// </summary>
        private static void Announce()
        {
            if (announced || !Config.IsAuthority || !Config.Enabled || !ItemBans.Settings.Enabled) { return; }
            announced = true;
            if (ItemBans.Active.Count == 0) { return; }
            var aboard = Item.ItemList.Where(i => !i.Removed && ItemBans.Banned(i.Prefab) && (MedicalKnowledge.Ours(i) || HomeScope.PlaceOf(i.Submarine) == HomePlace.Station)).ToList();
            var kinds = aboard.GroupBy(i => i.Prefab).OrderByDescending(g => g.Count()).ToList();
            string where = kinds.Count == 0 ? "沒有"
                : string.Join("、", kinds.Take(Shown).Select(g => $"{g.Key.Name.Value}×{g.Count()}（{string.Join("、", g.Select(Where).Distinct().Take(Places))}）")) +
                  (kinds.Count > Shown ? $" 等 {kinds.Count} 種" : "");
            string left = skipped.Count == 0 ? "" : $"｜沒有放進櫃子：{string.Join("、", skipped.Take(Shown).Select(p => $"{Name(p.Key)}（{p.Value} 處）"))}";
            skipped.Clear();
            DebugConsole.NewMessage($"[CWP 禁用] 禁用 {ItemBans.Active.Count} 種物品｜船上有 {aboard.Count} 個：{where}{left}" +
                "｜已經有的不會刪除：bot 不用、不拿、不補、不做，醫官缺材料時可以拿去拆（cwp_medical 有清單）", Color.LightBlue);
        }

        /// <summary>Where an item is, in words: on someone, in a container (and its room), or loose in a room.</summary>
        private static string Where(Item i)
        {
            if (i.GetRootInventoryOwner() is Character c) { return $"{c.Name} 身上"; }
            string room = i.CurrentHull?.DisplayName?.Value ?? i.Submarine?.Info?.Name ?? "?";
            return i.Container != null ? $"{i.Container.Name}，{room}" : $"地上，{room}";
        }

        /// <summary>An item's name, or its id when this game has no such item.</summary>
        private static string Name(Identifier item) => ItemPrefab.Prefabs.TryGet(item, out var p) ? p.Name.Value : item.Value;

        /// <summary>For cwp_medical: the rows in force, and those whose item isn't in this game.</summary>
        internal static void Write(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine($"== 禁用清單（medical.xml <Ban>；<Bans>）{(ItemBans.Settings.Enabled ? "" : "：已關閉（<Bans enabled=\"false\">）")}");
            sb.AppendLine("（bot 不用、不拿、不補、不做、不算船上有；商店不賣、回合開始不放進櫃子；已經有的不刪除。物品本身還在遊戲裡，製造機配方照舊）");
            foreach (var row in ItemBans.Active.OrderBy(r => r.Item.Value))
            {
                string shelves = (row.Store ? "商店不賣" : "商店照賣") + "、" + (row.Loot ? "不放進櫃子" : "照放進櫃子");
                sb.AppendLine($"{Name(row.Item)}（{row.Item}）：{shelves}{(row.Why.Length > 0 ? $"｜{row.Why}" : "")}");
            }
            if (ItemBans.Absent.Count > 0)
            {
                sb.AppendLine($"（這個遊戲沒有、不套用：{string.Join("、", ItemBans.Absent.Select(r => r.Item.Value).Distinct())}）");
            }
        }
    }
}
