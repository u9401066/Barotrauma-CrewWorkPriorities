using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The empties bin of each home place: where a spent thing waits for a working shelf, a recycle batch or the
    /// deconstructor instead of filling the cabinets of its kind. The player's choice (&lt;Empties bin&gt;: a tag, an
    /// identifier or part of a name) first; else the cabinet chosen before (it carries "cwpemptybin", saved with the sub
    /// like the storage plan's tags); else a general cabinet next to the fabricator or deconstructor (the workshop), not a
    /// kind's main cabinet when another will do, nearest the machine, then the one that takes the most kinds of empties.
    /// </summary>
    internal static partial class Empties
    {
        internal static readonly Identifier BinTag = "cwpemptybin".ToIdentifier();
        private const double BinCheck = 60.0;
        private static readonly Identifier[] Restricted = new[]
        {
            "medcontainer", "toxcontainer", "divingsuitcontainer", "oxygentankcontainer", "weaponholder", "securecontainer",
            "ammoboxcontainer", "railgunammocontainer", "oxygentankrefiller", "batterycellrecharger", "refuelableitem"
        }.Select(t => t.ToIdentifier()).ToArray();

        private static readonly Dictionary<HomePlace, Item> chosenBins = new Dictionary<HomePlace, Item>();
        private static readonly Dictionary<HomePlace, double> binCheckedAt = new Dictionary<HomePlace, double>();
        private static bool binSettingMissSaid;

        private static void ResetBins()
        {
            chosenBins.Clear();
            binCheckedAt.Clear();
            binSettingMissSaid = false;
            smallSaid.Clear();
            smallSample = null;
        }

        /// <summary>The empties bin of a home place (null: none there, or the place isn't home now).</summary>
        internal static Item BinOf(HomePlace place)
        {
            if (place == HomePlace.Away) { return null; }
            double now = Timing.TotalTime;
            if (chosenBins.TryGetValue(place, out var bin) && bin != null && !bin.Removed && binCheckedAt.TryGetValue(place, out double at) && now - at < BinCheck) { return bin; }
            binCheckedAt[place] = now;
            var cabinets = Storage.MapCabinets().Where(c => Storage.CabinetInfo(c, out _, out var p, out bool crate) && p == place && !crate).ToList();
            var chosen = ChooseBin(place, cabinets, out string why);
            if (chosen != bin)
            {
                foreach (var old in cabinets.Where(c => c != chosen && c.HasTag(BinTag))) { old.RemoveTag(BinTag); }
                if (chosen != null)
                {
                    if (!chosen.HasTag(BinTag)) { chosen.AddTag(BinTag); }
                    Log.Line($"[CWP 回收] 空罐箱（{HomeScope.PlaceName(place)}）：{chosen.Name}#{chosen.ID} @ {Storage.HullName(chosen.CurrentHull)}（{why}）", Color.LightBlue);
                }
            }
            chosenBins[place] = chosen;
            return chosen;
        }

        /// <summary>The bin's choice (see the class): the player's, the one chosen before, the workshop's general cabinet.</summary>
        private static Item ChooseBin(HomePlace place, List<Item> cabinets, out string why)
        {
            why = null;
            string wanted = Settings.Bin.Trim();
            if (wanted.Length > 0)
            {
                var id = wanted.ToIdentifier();
                var mine = cabinets.Where(c => c.HasTag(id) || c.Prefab.Identifier == id || c.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(c => c.ID).FirstOrDefault();
                if (mine != null)
                {
                    why = $"設定 bin=\"{wanted}\"";
                    return mine;
                }
                if (!binSettingMissSaid)
                {
                    binSettingMissSaid = true;
                    Log.Line($"[CWP 回收] {HomeScope.PlaceName(place)}找不到 bin=\"{wanted}\" 的櫃子（標籤、物品代號或名稱），改用自動選的空罐箱", Color.Orange);
                }
            }
            var tagged = cabinets.Where(c => c.HasTag(BinTag) && General(c)).OrderBy(c => c.ID).FirstOrDefault();
            if (tagged != null)
            {
                why = "記在櫃子上";
                return tagged;
            }
            // 2.22.7 (12-18, S7-2, <StockFixes emptybin>): a bin marked before that takes no empty oxygen tank (12-18: the crate
            // shelf #40 aboard, #4983 at the station) is unmarked by BinOf and chosen again; said once per cabinet.
            foreach (var old in cabinets.Where(c => Fixes.EmptyBinSmall.On && c.HasTag(BinTag) && !TakesSmall(c) && smallSaid.Add(c)))
            {
                Log.Key(LogArea.Logistics, $"[CWP 回收] 空罐箱 {old.Name}#{old.ID}（{HomeScope.PlaceName(place)}）放不進氧氣瓶這類小東西（只收貨箱），改選別的櫃子", Color.Orange);
            }
            var general = cabinets.Where(General).ToList();
            if (general.Count == 0) { return null; }
            var machines = Item.ItemList.Where(i => !i.Removed && i.CurrentHull != null && HomeScope.PlaceOf(i.Submarine) == place &&
                (i.GetComponent<Fabricator>() != null || i.GetComponent<Deconstructor>() != null) && i.GetComponent<ItemContainer>() != null).ToList();
            var mains = new HashSet<Item>(Enum.GetValues(typeof(StoreKind)).Cast<StoreKind>().Select(k => Storage.MainOf(place, k)).Where(m => m != null));
            float Near(Item c) => machines.Count == 0 ? float.MaxValue : machines.Min(m => Math.Abs(m.WorldPosition.X - c.WorldPosition.X) + 3f * Math.Abs(m.WorldPosition.Y - c.WorldPosition.Y));
            var best = general
                .OrderByDescending(c => Storage.CabinetInfo(c, out var zone, out _, out _) && zone == Zone.Workshop)
                .ThenBy(c => mains.Contains(c))
                .ThenBy(Near)
                .ThenByDescending(c => c.GetComponent<ItemContainer>()?.Capacity ?? 0)
                .ThenBy(c => c.ID)
                .First();
            bool workshop = Storage.CabinetInfo(best, out var z, out _, out _) && z == Zone.Workshop;
            float near = Near(best);
            why = (workshop ? "工作檯旁的一般櫃子" : machines.Count > 0 ? "離製造機/拆解機最近的一般櫃子" : "沒有製造機，最大的一般櫃子") +
                (near < float.MaxValue ? $"，離機器 {near / 100f:0.#} 公尺" : "") + (mains.Contains(best) ? "；也是某類東西的主櫃（沒有別的一般櫃子）" : "");
            return best;
        }

        /// <summary>
        /// A general cabinet: storage furniture of no special kind (not for medicine, suits, tanks, weapons, ammo; no shelf or
        /// machine slot). 2.22.7 (12-18, S7-2, &lt;StockFixes emptybin&gt;): and one that takes an empty oxygen tank (<see cref="TakesSmall"/>).
        /// </summary>
        private static bool General(Item cabinet)
        {
            // 2.25.0: nor one the players set for something.
            if (cabinet == null || cabinet.Removed || Restricted.Any(cabinet.HasTag) || Storage.IsAssigned(cabinet)) { return false; }
            var c = cabinet.GetComponent<ItemContainer>();
            return c?.Inventory != null && c.Capacity >= 4 && !c.HideItems && (!Fixes.EmptyBinSmall.On || TakesSmall(cabinet));
        }

        /// <summary>The bins chosen so far, by home place (the live check reads them; null values: none there).</summary>
        internal static IEnumerable<KeyValuePair<HomePlace, Item>> Bins => chosenBins;

        /// <summary>The cabinets already said to take no small item this round (one line each).</summary>
        private static readonly HashSet<Item> smallSaid = new HashSet<Item>();

        /// <summary>
        /// 2.22.7 (12-18, S7-2): the cabinet's slot rules take a portable oxygen tank (any loaded item with the oxygensource and
        /// smallitem tags; vanilla's ItemContainer.CanBeContained(ItemPrefab), its slot restrictions): a crate shelf
        /// (containable "crate") does not. True with no such item loaded (nothing to test against: as before).
        /// </summary>
        internal static bool TakesSmall(Item cabinet)
        {
            var c = cabinet?.GetComponent<ItemContainer>();
            if (c == null) { return false; }
            var sample = SmallSample();
            return sample == null || c.CanBeContained(sample);
        }

        /// <summary>The prefab <see cref="TakesSmall"/> tests with (found once per round).</summary>
        private static ItemPrefab smallSample;

        /// <summary>A portable oxygen tank's prefab (oxygensource and smallitem), the refillable kind first; null: none loaded.</summary>
        private static ItemPrefab SmallSample()
        {
            if (smallSample != null) { return smallSample; }
            var small = "smallitem".ToIdentifier();
            var refillable = "refillableoxygensource".ToIdentifier();
            smallSample = ItemPrefab.Prefabs.Where(p => p.Tags.Contains(Tags.OxygenSource) && p.Tags.Contains(small))
                .OrderByDescending(p => p.Tags.Contains(refillable)).ThenBy(p => p.Identifier.Value).FirstOrDefault();
            return smallSample;
        }

        /// <summary>
        /// The bin of the item's place takes it now: it is there, has room, its rules take it, the ownership boundary lets it
        /// in, the bot may open it and didn't fail to get to it lately. Null with the reason otherwise.
        /// </summary>
        private static ItemContainer BinTakes(Item item, Character bot, HomePlace place, out string why)
        {
            why = null;
            var bin = BinOf(place);
            if (bin == null) { why = $"{HomeScope.PlaceName(place)}沒有能當空罐箱的一般櫃子"; return null; }
            var c = bin.GetComponent<ItemContainer>();
            if (item.Container == bin) { why = "已經在空罐箱裡"; return null; }
            if (c?.Inventory == null || !c.Inventory.CanBePut(item) || !c.ShouldBeContained(item, out _)) { why = $"空罐箱 {bin.Name} 滿了或放不進"; return null; }
            if (!HomeScope.MayStore(item, bin)) { why = "空罐箱是另一處的"; return null; }
            if (!bin.HasAccess(bot) || !bin.IsInteractable(bot) || Armory.IsLocked(bin, bot)) { why = $"{bot.Name} 打不開空罐箱 {bin.Name}"; return null; }
            if (Storage.Unreachable(bot, bin)) { why = $"{bot.Name} 剛才走不到空罐箱 {bin.Name}"; return null; }
            return c;
        }

        /// <summary>The bin that would take this empty from <paramref name="bot"/> now (null: none; for the smoke check).</summary>
        internal static Item BinFor(Item item, Character bot) => item == null || bot == null ? null : BinTakes(item, bot, PlaceFor(item, bot), out _)?.Item;
    }
}
