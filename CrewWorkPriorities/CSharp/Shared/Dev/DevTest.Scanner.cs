using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// "scanner helmet|nohelmet|empty": the medic's health scanner (HealthScanner). The medic's own scanners are taken away,
    /// then: helmet: a helmet is needed (forced) and a charged scanner and a helmet lie next to it: it carries the scanner in
    /// a bag slot (not the hands) and wears the helmet (with a head-worn scanner: in the bag); nohelmet: no helmet needed: a
    /// head-worn scanner on the head, a handheld one carried; empty: it carries a battery-powered scanner with an empty cell
    /// slot and a charged cell lies further off: a crewmate brings it (or after the wait the medic fetches it) and it ends
    /// charged; what only a scanner shows counts only once it is. The last line is "情境 scanner … 結果：…｜通過 N、失敗 M".
    /// </summary>
    internal static partial class DevTest
    {
        private static void ScannerScenario(string[] parts)
        {
            string variant = new[] { "helmet", "nohelmet", "empty" }.FirstOrDefault(parts.Contains) ?? "nohelmet";
            string label = $"scanner {variant}";
            var medic = ManagedBots().FirstOrDefault(c => c.IsMedic && !c.IsDead);
            if (medic == null || medic.Inventory == null) { Log($"情境 {label} 結果：略過（要一個醫師）｜通過 0、失敗 0", Color.Orange); return; }
            var prefab = ItemPrefab.Prefabs.FirstOrDefault(p => HealthScanner.IsScanner(p) && (variant != "empty" || p.ConfigElement?.Element?.Elements().Any(e => e.Name.LocalName.Equals("ItemContainer", System.StringComparison.OrdinalIgnoreCase)) == true));
            var cell = ItemPrefab.Prefabs.FirstOrDefault(p => p.Tags.Contains("mobilebattery".ToIdentifier()) && p.Identifier == "batterycell") ?? ItemPrefab.Prefabs.FirstOrDefault(p => p.Tags.Contains("mobilebattery".ToIdentifier()));
            if (prefab == null) { Log($"情境 {label} 結果：略過（沒有{(variant == "empty" ? "要電池的" : "")}健康掃描器）｜通過 0、失敗 0", Color.Orange); return; }
            // Start without a scanner: the medic's own ones are removed.
            foreach (var own in medic.Inventory.FindAllItems(HealthScanner.IsScanner, recursive: true)) { Entity.Spawner.AddItemToRemoveQueue(own); }
            HealthScanner.ForceHelmet = variant == "helmet";
            Item scanner = null, helmet = null;
            var at = medic.WorldPosition + new Vector2(60f, 0f);
            if (variant == "empty")
            {
                Entity.Spawner.AddItemToSpawnQueue(prefab, medic.Inventory, onSpawned: s =>
                {
                    scanner = s;
                    foreach (var inside in s.OwnInventory?.AllItems.ToList() ?? new System.Collections.Generic.List<Item>()) { Entity.Spawner.AddItemToRemoveQueue(inside); }
                });
                if (cell != null) { Entity.Spawner.AddItemToSpawnQueue(cell, medic.WorldPosition + new Vector2(-400f, 0f)); }
            }
            else
            {
                Entity.Spawner.AddItemToSpawnQueue(prefab, at, onSpawned: s =>
                {
                    scanner = s;
                    if (HealthScanner.NeedsBattery(s) && HealthScanner.Battery(s) == null && cell != null) { Entity.Spawner.AddItemToSpawnQueue(cell, s.OwnInventory); }
                });
                if (variant == "helmet" && Prefab("ballistichelmet1", out var hp)) { Entity.Spawner.AddItemToSpawnQueue(hp, at + new Vector2(30f, 0f), onSpawned: h => helmet = h); }
            }
            int limit = variant == "empty" ? 150 : 90;
            Log($"情境 {label}：醫官 {medic.Name}，掃描器 {prefab.Name}（{(prefab.ConfigElement?.Element?.Elements().Any(e => e.Name.LocalName == "Wearable") == true ? "頭戴" : "手持")}），{limit} 秒內看結果");
            bool usableAtStart = true;
            double doneAt = -1;
            After(2, label, () => usableAtStart = HealthScanner.Usable(medic));
            for (int s = 5; s <= limit; s += 5)
            {
                int sec = s;
                After(s, label, () =>
                {
                    var carried = HealthScanner.Carried(medic);
                    var head = medic.Inventory.GetItemInLimbSlot(InvSlotType.Head);
                    bool ok = HealthScanner.Usable(medic) && (variant != "helmet" || (head != null && !HealthScanner.IsScanner(head)));
                    if (ok && doneAt < 0) { doneAt = sec; }
                    Log($"情境 {label} +{sec}s：{medic.Name} 掃描器 {carried?.Name ?? "沒有"}{(carried != null && HealthScanner.NeedsBattery(carried) ? $"（電池 {(HealthScanner.Battery(carried)?.ConditionPercentage ?? 0f):0}%）" : "")}" +
                        $"｜頭上 {head?.Name ?? "沒有"}｜手上 {string.Join("、", medic.HeldItems.Select(i => i.Name))}｜做 {Doing(medic)}｜{Teamwork.Summary()}");
                });
            }
            After(limit + 1, label, () =>
            {
                pass = fail = 0;
                var carried = HealthScanner.Carried(medic);
                var head = medic.Inventory.GetItemInLimbSlot(InvSlotType.Head);
                Check($"{label}：{limit} 秒內醫官身上有能用（有電）的掃描器", HealthScanner.Usable(medic), carried?.Name ?? "沒有");
                Check($"{label}：掃描器不佔手（驗血型、抽血要用手）", carried == null || !medic.HeldItems.Contains(carried));
                if (variant == "helmet")
                {
                    bool helmetOn = head != null && !HealthScanner.IsScanner(head) && Outfit.HeadProtection(head) > 0f;
                    Check($"{label}：要戴頭盔時戴上頭盔、掃描器收在背包", helmet == null ? !HealthScanner.HeadWorn(head) : helmetOn, $"頭上 {head?.Name ?? "沒有"}");
                }
                if (variant == "nohelmet" && carried != null && HealthScanner.HeadWorn(carried))
                {
                    Check($"{label}：不用頭盔時戴著頭戴式掃描器", head == carried);
                }
                if (variant == "empty")
                {
                    Check($"{label}：一開始電池是空的：不算有掃描器（看不到只有掃描器才看得到的傷）", !usableAtStart);
                }
                HealthScanner.ForceHelmet = null;
                Log($"情境 {label} 結果：{(doneAt < 0 ? "沒完成" : $"+{doneAt:0}s 完成")}｜{HealthScanner.Summary()}｜{Recharge.Summary()}｜{Teamwork.Summary()}｜通過 {pass}、失敗 {fail}",
                    fail == 0 ? Color.LightGreen : Color.Red);
            });
        }
    }
}
