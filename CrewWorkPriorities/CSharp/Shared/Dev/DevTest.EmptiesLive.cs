using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "安全拆解" (2.21.0 g4/g5): what scrap="safe" would deconstruct, and the station's tanks.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// 2.21.0 g4/g5 on this round, read-only (also for cwp_board check, DevTest.LiveCheck): the full list of loaded prefabs
        /// scrap="safe" would deconstruct, each checked with vanilla's own readers against the loaded deconstructors, recipes
        /// and refilling containers; what would be scrapped at home now; the saved origin tags
        /// after the undock and after the station was found; nothing lent and full left waiting with a bot free for it.
        /// </summary>
        internal static void EmptiesLiveSmoke()
        {
            if (Submarine.MainSub == null || !Config.IsAuthority || !Empties.Settings.Enabled) { return; }
            var safe = SafeListSmoke();
            SafeAtHomeSmoke(safe);
            StationTanksSmoke();
            RefillTagSmoke();
        }

        /// <summary>The prefabs "safe" scraps at 0 %, listed in full, and what in the loaded content contradicts any of them.</summary>
        private static HashSet<ItemPrefab> SafeListSmoke()
        {
            var list = new HashSet<ItemPrefab>();
            var thrown = new List<string>();
            thrown.AddRange(Empties.FactErrors());
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                // The rules catch their own failures (the prefab is kept, with UnreadableWhy): those count as failures here.
                try
                {
                    var verdict = Empties.Verdict(prefab, 0f, out string why, "safe");
                    if (why == Empties.UnreadableWhy) { thrown.Add($"{prefab.Identifier}：{why}"); }
                    else if (verdict == EmptyKind.Scrap) { list.Add(prefab); }
                }
                catch (Exception e) { thrown.Add($"{prefab.Identifier}：{e.GetType().Name} {e.Message}"); }
            }
            if (Listing) { Log($"拆解名單（scrap=\"safe\"，現在 scrap=\"{Empties.Settings.Scrap}\"）：{(list.Count == 0 ? "沒有" : string.Join("、", list.Select(p => $"{p.Name.Value}（{p.Identifier}）")))}"); }
            Check("安全拆解：每種物品都有結論、沒有例外（內容讀不懂的也算）", thrown.Count == 0, Few(thrown));
            // The one vanilla case the rules are for: the empty extinguisher (used up by its own OnUse, aluminium back at 0 %),
            // unless the loaded content gives it another way out (a recipe or a refilling container) or a mod replaced it.
            if (ItemPrefab.Prefabs.TryGet("extinguisher".ToIdentifier(), out ItemPrefab extinguisher) && extinguisher.ContentPackage == ContentPackageManager.VanillaCorePackage)
            {
                var verdict = Empties.Verdict(extinguisher, 0f, out string why, "safe");
                bool otherWay = verdict is EmptyKind.Refill or EmptyKind.Recycle || why.Contains("配方") || why.Contains("充回來");
                Check("安全拆解：原版空滅火器在名單上（或內容另有出路）", verdict == EmptyKind.Scrap || otherWay, why);
            }
            // (a) an output at 0 % on a deconstructor the loaded content has (its own required machine, no other item needed).
            var machines = ItemPrefab.Prefabs.Where(p => p.ConfigElement?.GetChildElement("deconstructor") != null).ToList();
            var noOutput = list.Where(p => !machines.Any(m => p.DeconstructItems.Any(d => d.RequiredOtherItem.Length == 0 && d.MinCondition <= 0f && d.MaxCondition >= 0f &&
                (d.RequiredDeconstructor.Length == 0 || d.RequiredDeconstructor.Any(r => m.Identifier == r || m.Tags.Contains(r))))))
                .Select(p => $"{p.Name.Value}（{p.Identifier}）").ToList();
            Check($"安全拆解：名單上的每一種在載入的拆解機上 0% 也拆得出東西（{machines.Count} 種拆解機）", noOutput.Count == 0, Few(noOutput));
            // (b) no recipe takes it at 0 % (vanilla's own expansion of the requirement), no loaded container tops it up.
            var taken = new List<string>();
            if (list.Count > 0)
            {
                foreach (var owner in ItemPrefab.Prefabs)
                {
                    foreach (var recipe in owner.FabricationRecipes?.Values ?? Enumerable.Empty<FabricationRecipe>())
                    {
                        foreach (var req in recipe.RequiredItems.Where(r => r.IsConditionSuitable(0f)))
                        {
                            foreach (var p in req.ItemPrefabs.Where(list.Contains).Distinct()) { taken.Add($"{p.Name.Value} ← 配方 {owner.Name.Value}"); }
                        }
                    }
                }
            }
            Check("安全拆解：名單上沒有一種是配方會收 0% 的", taken.Count == 0, Few(taken));
            var refilled = RefilledByLoaded(list);
            Check("安全拆解：名單上沒有一種是這回合有容器會充回來的", refilled.Count == 0, Few(refilled));
            return list;
        }

        /// <summary>The things at home the routine would scrap now, in words (no check: which items pass is the code's own rule).</summary>
        private static void SafeAtHomeSmoke(HashSet<ItemPrefab> list)
        {
            if (Empties.Settings.Scrap != "safe") { return; }
            var now = Item.ItemList.Where(i => !i.Removed && HomeScope.IsHome(i.Submarine) && list.Contains(i.Prefab) && Empties.Classify(i) == EmptyKind.Scrap).Select(EmptyLabel).ToList();
            if (!liveRun) { Log($"  家裡現在會拆的：{(now.Count == 0 ? "沒有" : Few(now))}"); }
        }

        /// <summary>g5: the saved tags after the undock and after the station was found; nothing full left lent.</summary>
        private static void StationTanksSmoke()
        {
            if (HomeScope.Station == null) { if (!liveRun) { Log("  哨站氧氣瓶：這回合沒有自家哨站，略過原處記號的檢查"); } return; }
            var untagged = new List<string>();
            if (!HomeScope.Joined && HomeScope.UndockedThisRound && HomeScope.Settings.OriginTags)
            {
                foreach (var pair in HomeScope.RecordList())
                {
                    if (!pair.Key.Removed && HomeScope.Lent(pair.Value, HomeScope.LyingPlace(pair.Key)) && !pair.Key.HasTag(HomeScope.OriginTag(pair.Value))) { untagged.Add($"{EmptyLabel(pair.Key)}（{HomeScope.PlaceName(pair.Value)}的）"); }
                }
                Check("哨站氧氣瓶：離港後每件放錯邊的東西都帶著原處記號", untagged.Count == 0, Few(untagged));
            }
            // 2.22.7 cold-3 (<HomeFixes endtags>): the round ended docked (the end's live check runs after HomeScope.RoundEnding):
            // every recorded thing that will start the next round on the other side (carried: aboard) carries its tag.
            if (HomeScope.EndTagged && HomeScope.Settings.OriginTags)
            {
                var endUntagged = new List<string>();
                foreach (var pair in HomeScope.RecordList())
                {
                    if (!pair.Key.Removed && HomeScope.Lent(pair.Value, HomeScope.EndPlace(pair.Key)) && !pair.Key.HasTag(HomeScope.OriginTag(pair.Value))) { endUntagged.Add($"{EmptyLabel(pair.Key)}（{HomeScope.PlaceName(pair.Value)}的）"); }
                }
                Check("endtags 停靠中結束回合：放錯邊的東西都帶著原處記號（身上的算船上）", endUntagged.Count == 0, Few(endUntagged));
            }
            var unrecorded = new List<string>();
            int tagged = 0;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed) { continue; }
                var place = HomeScope.TaggedOrigin(item);
                if (place == HomePlace.Away) { continue; }
                tagged++;
                var lying = HomeScope.LyingPlace(item);
                if (HomeScope.Lent(place, lying) && !(HomeScope.Recorded(item, out var have) && have == place)) { unrecorded.Add($"{EmptyLabel(item)}（記號：{HomeScope.PlaceName(place)}）"); }
            }
            if (!liveRun) { Log($"  原處記號：{tagged} 件帶著記號"); }
            Check("哨站氧氣瓶：找到哨站後，帶記號而放錯邊的東西都記回原處", unrecorded.Count == 0, Few(unrecorded));
            var late = Empties.BackOverdue(GameClock.Now, 30.0);
            Check("哨站氧氣瓶：借放在另一處、已充滿超過 30 秒而有人有空的，都在帶回", late.Count == 0, Few(late));
        }

        /// <summary>An empty and where it is, for a failure.</summary>
        private static string EmptyLabel(Item i) =>
            i == null ? "（無）" : $"{i.Name}#{i.ID} {i.ConditionPercentage:0}%（{HomeScope.PlaceName(HomeScope.PlaceOf(i.Submarine))}，{(i.GetRootInventoryOwner() is Character c ? $"{c.Name} 身上" : i.Container != null ? i.Container.Name : "地上")}）";
    }
}
