using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The smoke check for 2.20.7's empties, inside a round on what is really loaded and at home now: every item prefab of
    /// every mod gets a verdict without an exception, every "recycle" verdict has a real recipe a loaded fabricator makes,
    /// a full one is never an empty; every empty in pockets, on floors, in cabinets and on the other place's shelves has a
    /// way out or a stated reason, and the way out agrees with the other modules (a shelf that really refills, the bin of
    /// its place, a crossing only while its own place has no working shelf, a batch that contains it and leaves the sub's
    /// keep of every material); a rod the reactor still burns is never recycled and agrees with the reactor's spent line;
    /// "refilling" and "refilled away" never both; a suit in a locker that doesn't refill gets its spent tank swapped. Each
    /// failure names the item, the container or the bot.
    /// </summary>
    internal static partial class DevTest
    {
        private static void EmptiesSmoke()
        {
            if (Submarine.MainSub == null || !Config.IsAuthority || !Empties.Settings.Enabled)
            {
                Log("空罐冒煙：沒有回合或 <Empties> 關閉，略過", Color.Orange);
                return;
            }
            VerdictSweep();
            RodSmoke();
            BinSmoke();
            ShelfSmoke();
            SurveySmoke();
            LockerSmoke();
            EmptiesLiveSmoke();
            Log($"  {Empties.Summary()}");
        }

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

        /// <summary>Containers loaded this round (one of each kind) whose effects raise a contained item's condition, and which listed prefab they take.</summary>
        private static List<string> RefilledByLoaded(HashSet<ItemPrefab> list)
        {
            var found = new List<string>();
            if (list.Count == 0) { return found; }
            var seen = new HashSet<ItemPrefab>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !seen.Add(item.Prefab)) { continue; }
                foreach (var ic in item.GetComponents<ItemContainer>())
                {
                    var related = (ic.ContainableItems ?? new List<RelatedItem>()).Concat(ic.AllSubContainableItems ?? new List<RelatedItem>()).ToList();
                    bool Raises(StatusEffect e) => e.HasTargetType(StatusEffect.TargetType.Contained) && e.IncreasesItemCondition();
                    bool whole = ic.statusEffectLists?.Values.Any(l => l.Any(Raises)) == true;
                    foreach (var p in list)
                    {
                        if (related.Any(r => r.MatchesItem(p) && (whole || r.StatusEffects.Any(Raises)))) { found.Add($"{p.Name.Value} ← {item.Prefab.Name.Value}（{item.Prefab.Identifier}）"); }
                    }
                }
            }
            return found;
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
            var late = Empties.BackOverdue(Timing.TotalTime, 30.0);
            Check("哨站氧氣瓶：借放在另一處、已充滿超過 30 秒而有人有空的，都在帶回", late.Count == 0, Few(late));
        }

        private static string EmptyLabel(Item i) =>
            i == null ? "（無）" : $"{i.Name}#{i.ID} {i.ConditionPercentage:0}%（{HomeScope.PlaceName(HomeScope.PlaceOf(i.Submarine))}，{(i.GetRootInventoryOwner() is Character c ? $"{c.Name} 身上" : i.Container != null ? i.Container.Name : "地上")}）";

        /// <summary>Every loaded prefab at 0 % and full: a verdict without exception, every recycle verdict a recipe a loaded fabricator makes.</summary>
        private static void VerdictSweep()
        {
            var thrown = new List<string>();
            var noRecipe = new List<string>();
            var noMaker = new List<string>();
            var fullEmpty = new List<string>();
            var counts = new Dictionary<EmptyKind, int>();
            var recycled = new List<string>();
            // The fabricators loaded content has, by identifier and tag (a recipe names either).
            var makers = ItemPrefab.Prefabs.Where(p => p.ConfigElement?.GetChildElement("fabricator") != null).ToList();
            int looked = 0;
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                looked++;
                try
                {
                    var kind = Empties.Verdict(prefab, 0f, out _);
                    counts[kind] = counts.GetValueOrDefault(kind) + 1;
                    var full = Empties.Verdict(prefab, 100f, out string fullWhy);
                    if (full != EmptyKind.Keep) { fullEmpty.Add($"{prefab.Identifier} 100% 也算 {full}（{fullWhy}）"); }
                    if (kind != EmptyKind.Recycle) { continue; }
                    if (recycled.Count < 30) { recycled.Add(prefab.Name.Value); }
                    var found = Empties.RecycleOf(prefab);
                    if (found == null || !Empties.RecipeTakes(found.Value.Recipe, prefab, 0f)) { noRecipe.Add($"{prefab.Identifier}（{prefab.Name.Value}）"); continue; }
                    var recipe = found.Value.Recipe;
                    var ids = recipe.SuitableFabricatorIdentifiers;
                    if (!makers.Any(m => ids.Length == 0 || ids.Contains(m.Identifier) || ids.Any(t => m.Tags.Contains(t)))) { noMaker.Add($"{prefab.Identifier}（配方要 {string.Join("/", ids)}）"); }
                }
                catch (Exception e) { thrown.Add($"{prefab.Identifier}：{e.GetType().Name} {e.Message}"); }
            }
            Log($"空罐分類：{looked} 種物品｜{string.Join("、", counts.OrderBy(p => p.Key).Select(p => $"{p.Key} {p.Value}"))}（0% 時）｜回收的：{string.Join("、", recycled.Take(20))}{(recycled.Count > 20 ? "…" : "")}");
            Check($"空罐分類：每種物品都有結論、沒有例外（{looked} 種）", thrown.Count == 0, Few(thrown));
            Check("空罐分類：說「回收」的都有真的回收配方（收它自己、條件對）", noRecipe.Count == 0, Few(noRecipe));
            Check("空罐分類：說「回收」的配方，載入的內容裡有製造機做得了", noMaker.Count == 0, Few(noMaker));
            Check("空罐分類：滿的東西從來不算空罐", fullEmpty.Count == 0, Few(fullEmpty));
        }

        /// <summary>Every fuel rod at home: never both "recycle" and "the reactor still burns it"; recycle only at or below the reactor's own spent line.</summary>
        private static void RodSmoke()
        {
            var both = new List<string>();
            var line = new List<string>();
            int rods = 0;
            foreach (var rod in Item.ItemList.Where(i => !i.Removed && i.HasTag(ReactorFuel.FuelTag) && HomeScope.IsHome(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine)))
            {
                rods++;
                var kind = Empties.Classify(rod, out string why);
                if (kind == EmptyKind.Recycle && ReactorFuel.WantsToBurn(rod)) { both.Add(EmptyLabel(rod)); }
                if (kind == EmptyKind.Recycle && rod.ConditionPercentage > ReactorFuel.SpentAt(rod.Prefab) + 0.01f) { line.Add($"{EmptyLabel(rod)}：回收但反應爐的用完線是 {ReactorFuel.SpentAt(rod.Prefab):0}%"); }
            }
            Check($"燃料棒：「反應爐還要燒」和「拿去回收」不會同時成立（{rods} 根）", both.Count == 0, Few(both));
            Check("燃料棒：拿去回收的都在反應爐自己的用完線以下（配方和反應爐同一條線）", line.Count == 0, Few(line));
        }

        /// <summary>The bin of each home place: map furniture of that place, not a crate, and the only one with the tag there.</summary>
        private static void BinSmoke()
        {
            var cabinets = Storage.MapCabinets();
            var places = new List<HomePlace> { HomePlace.Sub };
            if (HomeScope.Station != null && HomeScope.IsHome(HomeScope.Station)) { places.Add(HomePlace.Station); }
            var bad = new List<string>();
            foreach (var place in places)
            {
                var bin = Empties.BinOf(place);
                Log($"  空罐箱（{HomeScope.PlaceName(place)}）：{(bin != null ? At(bin) : "沒有（沒有一般櫃子）")}");
                if (bin == null) { continue; }
                if (!Storage.CabinetInfo(bin, out _, out var p, out bool crate) || p != place || crate) { bad.Add($"{At(bin)} 不是{HomeScope.PlaceName(place)}地圖上的櫃子（或是貨箱）"); }
                var tagged = cabinets.Where(c => Storage.CabinetInfo(c, out _, out var cp, out _) && cp == place && c.HasTag(Empties.BinTag)).ToList();
                if (tagged.Count != 1 || tagged[0] != bin) { bad.Add($"{HomeScope.PlaceName(place)}有 {tagged.Count} 個櫃子帶著空罐箱的標籤：{string.Join("、", tagged.Select(At))}"); }
            }
            Check("空罐箱：每一處一個，是那一處地圖上的櫃子、不是貨箱", bad.Count == 0, Few(bad));
        }

        /// <summary>Every tank and cell at home: "refilling" and "refilled away" never both; one refilled away lies in the other place.</summary>
        private static void ShelfSmoke()
        {
            var bad = new List<string>();
            var dead = new List<string>();
            int looked = 0;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !Storage.IsRefillable(item, out bool battery) || !HomeScope.IsHome(item.Submarine)) { continue; }
                looked++;
                bool refilling = Empties.Refilling(item), away = Empties.RefilledAway(item);
                if (refilling && away) { bad.Add($"{EmptyLabel(item)} 同時「在充」和「充好了」"); }
                if (away && HomeScope.Origin(item, quiet: true) == HomeScope.PlaceOf(item.Submarine)) { bad.Add($"{EmptyLabel(item)} 說充好帶回，卻在自己那一處"); }
                if (refilling && !Storage.RefillerWorks(item.Container)) { bad.Add($"{EmptyLabel(item)} 說在充，架子卻不會充"); }
                var holder = item.Container;
                if (holder != null && Storage.IsRefillerKind(holder, battery) && !Storage.RefillerWorks(holder) && item.ConditionPercentage < Storage.RefillBelow) { dead.Add(EmptyLabel(item)); }
            }
            if (dead.Count > 0) { Log($"  放在不會充的架子上的：{Few(dead)}"); }
            // Each spent one on a dead shelf is on the routine's list (it is taken off or its reason said), unless it waits after a failed trip.
            var listed = new HashSet<Item>(Empties.Survey(Timing.TotalTime).Select(x => x.Item));
            var unseen = Item.ItemList.Where(i => !i.Removed && i.Container != null && HomeScope.IsHome(i.Submarine) && Storage.IsRefillable(i, out bool b) &&
                Storage.IsRefillerKind(i.Container, b) && !Storage.RefillerWorks(i.Container) && i.ConditionPercentage < Storage.RefillTripBelow && !listed.Contains(i) && !i.Illegitimate && !Empties.Waiting(i))
                .Select(EmptyLabel).ToList();
            Check("架子：不會充的架子上的空瓶都在日常回收的清單上（不會永遠放著）", unseen.Count == 0, Few(unseen));
            Check($"架子：「在充」和「充好帶回」互斥、說在充的架子真的會充（{looked} 個氧氣瓶/電池）", bad.Count == 0, Few(bad));
        }

        /// <summary>
        /// Every empty the routine would see now: a way out or a stated reason, and a way out that agrees with storage, the
        /// home scope and the fabricators.
        /// </summary>
        private static void SurveySmoke()
        {
            var list = Empties.Survey(Timing.TotalTime);
            var anyBot = Character.CharacterList.Where(c => c.IsBot && !c.IsDead && !c.Removed && Config.IsManagedBot(c) && c.CurrentHull != null && HomeScope.IsAtHome(c))
                .OrderBy(c => WorldState.IsCrewSub(c.Submarine) ? 0 : 1).FirstOrDefault();
            if (anyBot == null)
            {
                Log($"空罐冒煙：家裡沒有 CWP bot → 略過去處的檢查（有 {list.Count} 件空罐）", Color.Orange);
                return;
            }
            var silent = new List<string>();
            var wrong = new List<string>();
            var exits = new Dictionary<string, int>();
            foreach (var (item, from) in list)
            {
                var bot = from == Empties.Source.Pocket && item.GetRootInventoryOwner() is Character holder ? holder : anyBot;
                var kind = Empties.Classify(item, out string verdict);
                if (from == Empties.Source.Away)
                {
                    exits["另一處的架子上"] = exits.GetValueOrDefault("另一處的架子上") + 1;
                    if (!Empties.RefilledAway(item) && Storage.RefillerWorks(item.Container)) { wrong.Add($"{EmptyLabel(item)}：列為要帶回，卻還在會充的架子上充"); }
                    continue;
                }
                if (kind == EmptyKind.Keep) { wrong.Add($"{EmptyLabel(item)}：列在日常裡卻不是空罐（{verdict}）"); continue; }
                Empties.Plan plan;
                try { plan = Empties.PlanFor(item, bot, from, kind); }
                catch (Exception e) { wrong.Add($"{EmptyLabel(item)}：{e.GetType().Name} {e.Message}"); continue; }
                string key = $"{from}→{plan.Exit}";
                exits[key] = exits.GetValueOrDefault(key) + 1;
                if (plan.Exit == Empties.Exit.None && string.IsNullOrWhiteSpace(plan.Why)) { silent.Add(EmptyLabel(item)); }
                string problem = PlanProblem(item, kind, from, plan, bot);
                if (problem != null) { wrong.Add($"{EmptyLabel(item)} → {plan.Exit} {At(plan.To?.Item)}：{problem}"); }
            }
            Log($"空罐日常：現在 {list.Count} 件｜{string.Join("、", exits.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))}");
            Check($"空罐日常：每件空罐都有去處，或說得出為什麼留著（{list.Count} 件）", silent.Count == 0, Few(silent));
            Check("空罐日常：去處和收納、家園範圍、製造機的規則一致", wrong.Count == 0, Few(wrong));
        }

        /// <summary>
        /// What is wrong with a plan against the other modules (null: nothing). An empty sent to its kind's cabinet or kept
        /// where it is while its place's bin takes it is wrong (2.20.7: spent rods filled the main cabinet with the bin empty).
        /// </summary>
        private static string PlanProblem(Item item, EmptyKind kind, Empties.Source from, Empties.Plan plan, Character bot)
        {
            var to = plan.To?.Item;
            bool waitsOnShelf = from == Empties.Source.Cabinet && kind == EmptyKind.Refill;
            if ((plan.Exit == Empties.Exit.Home || plan.Exit == Empties.Exit.None) && !waitsOnShelf && Empties.BinFor(item, bot) is Item bin)
            {
                return $"空罐箱 {At(bin)} 放得下，卻{(plan.Exit == Empties.Exit.Home ? "收回櫃子" : "留在原地")}（{plan.Why}）";
            }
            switch (plan.Exit)
            {
                case Empties.Exit.Refill:
                case Empties.Exit.Cross:
                    if (kind != EmptyKind.Refill) { return "不是要充的東西卻送去架子"; }
                    if (!Storage.RefillerWorks(to)) { return "架子不會充"; }
                    if (plan.Exit == Empties.Exit.Cross)
                    {
                        Storage.IsRefillable(item, out bool battery);
                        var origin = HomeScope.Origin(item, quiet: true);
                        if (origin == HomeScope.PlaceOf(to.Submarine)) { return "說跨處，架子卻在自己那一處"; }
                        if (Storage.Refillers(battery).Any(r => HomeScope.PlaceOf(r.Submarine) == origin)) { return $"{HomeScope.PlaceName(origin)}自己就有會充的架子，不該跨處"; }
                        if (!HomeScope.MayRefillAt(item, to, false)) { return "家園範圍不准在那裡充"; }
                    }
                    else if (!HomeScope.MayStore(item, to)) { return "放到另一處的架子（不是跨處充氣）"; }
                    return null;
                case Empties.Exit.Bin:
                    if (to == null || !to.HasTag(Empties.BinTag)) { return "不是空罐箱"; }
                    if (Storage.CabinetInfo(to, out _, out var place, out _) && !HomeScope.MayStore(item, to)) { return $"空罐箱在{HomeScope.PlaceName(place)}，東西是另一處的"; }
                    if (Storage.GatherTarget(item, AnyBotFor(item), to) != null) { return "收納的集中會把它從空罐箱搬走（來回搬）"; }
                    return null;
                case Empties.Exit.Home:
                    if (from == Empties.Source.Cabinet) { return "櫃子裡的空罐不該再收回櫃子"; }
                    if (to == item.Container) { return "收回它現在就在的櫃子"; }
                    return HomeScope.MayStore(item, to) ? null : "收到另一處的櫃子";
                case Empties.Exit.Recycle:
                    var b = plan.Batch;
                    if (b == null || !b.Spent.Contains(item)) { return "回收批次裡沒有它"; }
                    if (!Empties.RecipeTakes(b.Recipe, item.Prefab, item.ConditionPercentage)) { return $"配方 {b.Recipe.TargetItem.Name.Value} 不收它"; }
                    if (b.Spent.Any(s => Empties.Classify(s) != EmptyKind.Recycle)) { return $"批次裡有不是空罐的：{string.Join("、", b.Spent.Where(s => Empties.Classify(s) != EmptyKind.Recycle).Select(EmptyLabel))}"; }
                    if (b.Items.Any(Fabrication.Claimed)) { return "用到別的工作預訂的材料"; }
                    foreach (var g in b.Items.Where(i => !b.Spent.Contains(i)).GroupBy(i => i.Prefab))
                    {
                        int ours = Item.ItemList.Count(i => i.Prefab == g.Key && !i.Removed && i.Condition > 0f && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine));
                        int keep = Readiness.SubKeeps(g.First());
                        if (ours - g.Count() < keep) { return $"用掉 {g.Count()} 個{g.Key.Name.Value}，船上只剩 {ours - g.Count()}（要留 {keep}）"; }
                    }
                    return null;
                case Empties.Exit.Scrap:
                    return kind != EmptyKind.Scrap ? "不是要拆的東西卻送去拆解機" : HomeScope.MaySalvage(HomeScope.SalvageOrigin(item)) ? null : "拆了哨站的東西";
                default:
                    return null;
            }
        }

        private static Character AnyBotFor(Item item) =>
            Character.CharacterList.FirstOrDefault(c => c.IsBot && !c.IsDead && Config.IsManagedBot(c) && c.CurrentHull != null && c.Submarine == item.Submarine) ??
            Character.CharacterList.FirstOrDefault(c => c.IsBot && !c.IsDead && Config.IsManagedBot(c));

        /// <summary>A suit or mask in a locker with a vent that doesn't refill: its spent tank is swapped (2.20.7; the locker used to count whatever it did).</summary>
        private static void LockerSmoke()
        {
            var missed = new List<string>();
            int lockers = 0;
            foreach (var gear in Item.ItemList)
            {
                var root = gear.RootContainer;
                if (gear.Removed || gear.Container == null || root == null || root.GetComponent<Vent>() == null || !WorldState.IsCrewSub(root.Submarine)) { continue; }
                if (gear.GetComponent<Pickable>() == null || gear.OwnInventory == null || gear.HasTag("mobilecontainer".ToIdentifier())) { continue; }
                var tank = gear.OwnInventory.AllItems.FirstOrDefault(i => Storage.IsRefillable(i, out bool battery) && !battery && i.ConditionPercentage < Recharge.Settings.Below);
                if (tank == null) { continue; }
                lockers++;
                bool works = Storage.IsRefiller(root, false) || Storage.RefillerWorks(root) || (!Storage.IsRefillerKind(root, false) && Storage.FlowSeenAt(root.GetComponent<Vent>()));
                var spent = Recharge.SpentIn(gear, out _);
                if (!works && spent == null && !Storage.IsStorage(gear)) { missed.Add($"{gear.Name}#{gear.ID} 在 {At(root)}（不會充），{tank.Name} {tank.ConditionPercentage:0}% 卻不換"); }
            }
            Check($"潛水衣櫃：不會充的櫃子裡，裝備的空氧氣瓶會被換掉（{lockers} 件有空瓶）", missed.Count == 0, Few(missed));
        }
    }
}
