using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Hotfix 2.22.6.1 (H9, &lt;CareFixes coldstore&gt;): cold storage. Neurotrauma's gel coolant pack, its organs and limbs
    /// lose condition in any container not tagged "refrigerated" (their own StatusEffect's Conditional
    /// <c>hastag="neq refrigerated" targetcontainer="true"</c>; carried in a pocket or lying loose they keep, as vanilla's
    /// container conditional is false with no container). CWP put them into plain cabinets (12-18: a gel pack 53.8 % → 0 % in
    /// a steel cabinet while the refrigerated container in the medicine cabinet had room): every put-away path asks
    /// <see cref="HomeFor"/>, whose candidates were the cabinet map only, and the refrigerated container is a carried kit
    /// (mobilecontainer) inside a cabinet. Now what needs cold (<see cref="NeedsCold"/>, from the item's XML, any mod) goes
    /// only into a refrigerated container of its place (tier -1, as a refill shelf for a spent tank), the ownership rules
    /// and access as for any cabinet; with none that takes it the bot keeps it. Gathering then moves one a bot put in a
    /// plain cabinet (tier -1 beats any); one nobody may move (a player put it there, the station's, no cold space) is
    /// named once per stay by <see cref="ColdWatch"/>.
    /// </summary>
    internal static partial class Storage
    {
        private static readonly Identifier ColdTag = "refrigerated".ToIdentifier();
        /// <summary>Whether a prefab needs cold, read from its XML once.</summary>
        private static readonly Dictionary<ItemPrefab, bool> coldNeeds = new Dictionary<ItemPrefab, bool>();
        /// <summary>The refrigerated containers at home (rebuilt with the cabinet map).</summary>
        private static readonly List<Item> coldBoxes = new List<Item>();
        /// <summary>Items <see cref="ColdWatch"/> named this stay (once each).</summary>
        private static readonly HashSet<Item> coldSaid = new HashSet<Item>();
        private static bool coldJoined;

        /// <summary>
        /// The item decays outside a refrigerated container: its XML has a Conditional on the containing item
        /// (<c>targetcontainer="true"</c>) whose <c>hastag</c> is "neq refrigerated" (the decay's condition). Cached per prefab.
        /// Blood packs (no such effect) don't; any mod's item with the same rule does.
        /// </summary>
        internal static bool NeedsCold(ItemPrefab prefab)
        {
            if (prefab == null) { return false; }
            if (coldNeeds.TryGetValue(prefab, out bool known)) { return known; }
            bool needs = false;
            try { needs = prefab.ConfigElement?.Element?.Descendants().Any(ColdConditional) == true; }
            catch (Exception e) { ModLog.Error("Storage.NeedsCold", e); }
            if (coldNeeds.Count > 4096) { coldNeeds.Clear(); }
            return coldNeeds[prefab] = needs;
        }

        /// <summary>A &lt;Conditional hastag="neq refrigerated" targetcontainer="true"&gt; (names and values case-insensitive).</summary>
        private static bool ColdConditional(XElement e)
        {
            if (!e.Name.LocalName.Equals("Conditional", StringComparison.OrdinalIgnoreCase)) { return false; }
            string target = Attr(e, "targetcontainer"), tag = Attr(e, "hastag");
            if (tag == null || !string.Equals(target?.Trim(), "true", StringComparison.OrdinalIgnoreCase)) { return false; }
            var words = tag.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            return words.Length >= 2 && (words[0].Equals("neq", StringComparison.OrdinalIgnoreCase) || words[0] == "!=") &&
                words.Skip(1).Any(w => w.Equals(ColdTag.Value, StringComparison.OrdinalIgnoreCase));
        }

        private static string Attr(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        /// <summary>
        /// A refrigerated container: tagged "refrigerated", with an inventory, not tagged "don't take items" (a mission's
        /// cooler), not decoration. Neurotrauma's carried one (a mobilecontainer, usually in the medicine cabinet) counts.
        /// </summary>
        internal static bool IsColdBox(Item i) =>
            i != null && !i.Removed && !i.Illegitimate && !i.NonInteractable && !i.HiddenInGame && i.HasTag(ColdTag) &&
            !i.HasTag(Tags.DontTakeItems) && i.GetComponent<ItemContainer>()?.Inventory != null;

        /// <summary>The refrigerated containers at home now (for the live check).</summary>
        internal static IReadOnlyList<Item> ColdBoxes => coldBoxes;

        /// <summary>With the cabinet map: the refrigerated containers at home, not carried by anyone; a new stay names again.</summary>
        private static void BuildCold(bool joined)
        {
            coldBoxes.Clear();
            if (joined != coldJoined) { coldSaid.Clear(); }
            coldJoined = joined;
            if (!Fixes.ColdStore.On) { return; }
            foreach (var i in ItemScan.World)
            {
                if (!IsColdBox(i) || i.GetRootInventoryOwner() is Character) { continue; }
                var root = i.RootContainer ?? i;
                if (root.CurrentHull == null || !HomeScope.IsHome(root.Submarine)) { continue; }
                coldBoxes.Add(i);
            }
        }

        private static void ResetCold()
        {
            coldBoxes.Clear();
            coldSaid.Clear();
            coldJoined = false;
        }

        /// <summary>
        /// The candidates for something that needs cold: every refrigerated container of <paramref name="place"/> that takes it
        /// now, tier -1. Where it stands is asked of its outermost container (fire, radiation, the ownership boundary, access:
        /// <see cref="Searchable"/>), and the container itself must be open to the bot.
        /// </summary>
        private static void ColdCandidates(Item item, Character bot, HomePlace place, HomePlace origin, List<Item> ignored, List<Candidate> result, Func<Box, float> stretch)
        {
            foreach (var fridge in coldBoxes)
            {
                var root = fridge.RootContainer ?? fridge;
                if (fridge.Removed || fridge == item || fridge.RootContainer == item || (ignored != null && ignored.Contains(fridge))) { continue; }
                if (!HomeScope.MayStore(origin, fridge) || !Searchable(root, bot, item, ignored, origin, place) || Unreachable(bot, root) || Unreachable(bot, fridge)) { continue; }
                if (root != fridge && (!fridge.IsInteractable(bot) || !fridge.HasAccess(bot) || fridge.OwnInventory?.Locked == true)) { continue; }
                var c = fridge.GetComponent<ItemContainer>();
                bool inside = item.Container == fridge;
                if (c?.Inventory == null || !c.ShouldBeContained(item, out _) || (!inside && !c.Inventory.CanBePut(item))) { continue; }
                var box = boxes.TryGetValue(fridge, out var b) ? b : new Box { Item = fridge, Container = c, Zone = Zone.None, Place = place, Why = "冷藏" };
                int same = c.Inventory.AllItems.Count(i => i.Prefab == item.Prefab);
                result.Add(new Candidate { Box = box, Tier = -1, Label = 2, Same = same, Distance = stretch(box), Legacy = 80f * LegacyDistance(bot, root) });
            }
        }

        /// <summary>Why nothing of <paramref name="place"/> takes a thing that needs cold.</summary>
        private static string NoColdPlace(HomePlace place) =>
            $"{HomeScope.PlaceName(place)}沒有放得下的冷藏容器（要冷藏的東西不放一般櫃子，留在身上）";

        /// <summary>
        /// With the cabinet map (once a minute): things that need cold, stored in a plain container at home, which gathering
        /// won't move (a player put them there, no refrigerated container of that place has room, or gathering is off) are
        /// named once per stay, one line per container and kind: "[CWP 收納] 冷藏：Gel Coolant Pack ×2 在 大型鋼櫃 @ 醫療艙
        /// 正在壞（54%，玩家放的不動；冷藏容器 @ 醫療艙 還放得下）". The rules on moving them are not loosened.
        /// </summary>
        private static void ColdWatch()
        {
            if (!Fixes.ColdStore.On || !Config.IsAuthority) { return; }
            Dictionary<(Item, ItemPrefab), List<Item>> groups = null;
            foreach (var item in ItemScan.World)
            {
                if (item.Removed || item.Container == null || coldSaid.Contains(item) || !NeedsCold(item.Prefab)) { continue; }
                if (item.Container.HasTag(ColdTag) || item.GetRootInventoryOwner() is Character) { continue; }
                var root = item.RootContainer ?? item;
                if (root.CurrentHull == null || !HomeScope.IsHome(root.Submarine)) { continue; }
                groups ??= new Dictionary<(Item, ItemPrefab), List<Item>>();
                var key = (item.Container, item.Prefab);
                if (!groups.TryGetValue(key, out var list)) { groups[key] = list = new List<Item>(); }
                list.Add(item);
            }
            if (groups == null) { return; }
            bool gathers = Settings.Enabled && Settings.Reshelve && Settings.Homes && Settings.Gather;
            foreach (var group in groups)
            {
                var (container, prefab) = group.Key;
                var list = group.Value;
                var place = HomeScope.PlaceOf((container.RootContainer ?? container).Submarine);
                bool placed = list.Any(i => PlayerPlaced(i) || TakeGate.Judge(i) != PlayerFirstVerdict.Free);
                var room = coldBoxes.FirstOrDefault(f => !f.Removed && HomeScope.PlaceOf((f.RootContainer ?? f).Submarine) == place &&
                    (f.GetComponent<ItemContainer>()?.Inventory?.HowManyCanBePut(prefab) ?? 0) > 0);
                if (!placed && room != null && gathers) { continue; }
                string why = placed ? "玩家放的不動" : room == null ? "沒有冷藏空間" : "集中收納關閉";
                string where = room != null
                    ? $"冷藏容器 {room.Name} @ {HullName((room.RootContainer ?? room).CurrentHull)} 還放得下"
                    : $"{HomeScope.PlaceName(place)}沒有放得下的冷藏容器";
                float worst = list.Min(i => i.ConditionPercentage);
                Log.Problem(LogArea.Logistics, $"[CWP 收納] 冷藏：{prefab.Name} ×{list.Count} 在 {container.Name} @ {HullName((container.RootContainer ?? container).CurrentHull)} 正在壞" +
                    $"（{worst:0}%，{why}；{where}）", Color.Orange);
                foreach (var i in list) { coldSaid.Add(i); }
            }
            if (coldSaid.Count > 1024) { coldSaid.Clear(); }
        }
    }
}
