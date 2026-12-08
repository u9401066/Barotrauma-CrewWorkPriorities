using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Devices at home that break (our station's while it is home, tagged [站]) and who could repair them.</summary>
    internal static partial class Incidents
    {
        private static void UpdateDevices()
        {
            var worn = new List<string>();
            var broken = new List<string>();
            var repaired = new List<string>();
            foreach (var item in Item.RepairableItems)
            {
                if (item.Removed || !HomeScope.IsHome(item.Submarine)) { continue; }
                string state = item.Condition <= 0f ? "損毀" : item.Repairables.Any(r => r.IsBelowRepairThreshold) ? "待修" : null;
                deviceStates.TryGetValue(item.ID, out string old);
                if (state == old) { continue; }
                if (state == null)
                {
                    deviceStates.Remove(item.ID);
                    repaired.Add(Short(item));
                    continue;
                }
                deviceStates[item.ID] = state;
                // Partly repaired from 0%: still pending, nothing new to report.
                if (state == "待修" && old == "損毀") { continue; }
                (state == "損毀" ? broken : worn).Add($"{Label(item)} {item.ConditionPercentage:0}%");
            }
            if (worn.Count > 0) { Log($"新增待修 {worn.Count} 件：{List(worn)}"); }
            if (broken.Count > 0) { Log($"損毀 {broken.Count} 件：{List(broken)}"); }
            if (repaired.Count > 0) { Log($"已修好 {repaired.Count} 件：{List(repaired)}"); }
        }

        // ---------------------------------------------------------------- repairs

        private static readonly (string Code, string Label)[] RepairGroups =
        {
            ("queued", "排隊中（在忙更優先的事）"),
            ("skipped", "暫時略過（剛放棄或別人在修）"),
            ("unaware", "沒人知道"),
            ("weak", "技能不足、沒人能自動修"),
            ("nobody", "沒人負責這類維修"),
            ("fire", "房間著火"),
            ("flooded", "泡在水裡、等封洞抽水（現在修好也會再壞）"),
        };

        private static void UpdateRepairs(List<Character> bots)
        {
            var pending = Item.RepairableItems
                .Where(i => !i.Removed && HomeScope.IsHome(i.Submarine) && i.Repairables.Any(r => r.IsBelowRepairThreshold))
                .OrderBy(i => i.Condition)
                .ToList();
            if (pending.Count == 0)
            {
                if (repairKey != null && repairKey != AllFixed) { Log("維修概況：全部修好"); }
                repairKey = AllFixed;
                return;
            }

            var fixers = new List<(Character Bot, AIObjectiveManager Manager, AIObjectiveRepairItems Repair)>();
            foreach (var bot in bots)
            {
                var manager = Manager(bot);
                var repair = manager.CurrentOrder as AIObjectiveRepairItems ?? manager.GetObjective<AIObjectiveRepairItems>();
                if (repair != null) { fixers.Add((bot, manager, repair)); }
            }

            var working = new List<string>();
            var workingKeys = new List<string>();
            var groups = new Dictionary<string, List<Item>>();
            foreach (var item in pending)
            {
                var fixer = item.Repairables.Select(r => r.CurrentFixer).FirstOrDefault(c => c != null);
                if (fixer == null)
                {
                    fixer = fixers.FirstOrDefault(f => f.Manager.CurrentObjective == f.Repair &&
                        f.Repair.SubObjectives.FirstOrDefault() is AIObjectiveRepairItem current && current.Item == item).Bot;
                    if (fixer != null) { working.Add($"{fixer.Name}→{Short(item)}（前往）"); }
                }
                else { working.Add($"{fixer.Name}→{Short(item)}"); }
                if (fixer != null)
                {
                    workingKeys.Add($"{fixer.ID}>{item.ID}");
                    continue;
                }
                string code = Classify(item, fixers);
                if (!groups.TryGetValue(code, out var list)) { groups[code] = list = new List<Item>(); }
                list.Add(item);
            }

            int broken = pending.Count(i => i.Condition <= 0f);
            var parts = new List<string> { $"待修 {pending.Count}（損毀 {broken}）" };
            var keyParts = new List<string> { pending.Count.ToString(), broken.ToString(), string.Join(",", workingKeys) };
            if (working.Count > 0) { parts.Add($"修理中：{List(working)}"); }
            var emergency = pending.Where(DamageControl.IsEmergency).ToList();
            if (emergency.Count > 0)
            {
                parts.Add($"緊急搶修（沒人技能夠，誰都可以修）：{List(emergency.Select(Short).ToList())}");
                keyParts.Add("e" + string.Join(",", emergency.Select(i => i.ID)));
            }
            foreach (var (code, label) in RepairGroups)
            {
                if (!groups.TryGetValue(code, out var items)) { continue; }
                bool skills = code == "weak" || code == "nobody";
                parts.Add($"{label}：{List(items.Select(i => skills ? $"{Short(i)}({Skills(i)})" : Short(i)).ToList())}");
                keyParts.Add(code + string.Join(",", items.Select(i => i.ID)));
            }
            if (fixers.Count > 0) { parts.Add($"維修人員：{string.Join("；", fixers.Select(f => $"{f.Bot.Name} 在做 {Busy(f.Manager)}"))}"); }

            string key = string.Join("|", keyParts);
            double now = Timing.TotalTime;
            if (now - repairLoggedAt < (key == repairKey ? RepairRepeat : SummaryInterval)) { return; }
            Log($"維修概況：{string.Join("｜", parts)}");
            repairKey = key;
            repairLoggedAt = now;
        }

        private static string Skills(Item item) => string.Join("+", item.Repairables
            .SelectMany(r => r.RequiredSkills)
            .Select(s => $"{s.Identifier}{s.Level:0}")
            .Distinct());

        private static string Classify(Item item, List<(Character Bot, AIObjectiveManager Manager, AIObjectiveRepairItems Repair)> fixers)
        {
            if (item.CurrentHull?.FireSources.Count > 0) { return "fire"; }
            if (DamageControl.WaitsForPumps(item) && !fixers.Any(f => f.Manager.IsOrder(f.Repair))) { return "flooded"; }
            bool any = false, queued = false, skipped = false, unaware = false, weak = false;
            foreach (var f in fixers)
            {
                if (!DamageControl.Covers(f.Repair, item)) { continue; }
                any = true;
                if (!f.Manager.IsOrder(f.Repair) && !DamageControl.IsEmergency(item) &&
                    DamageControl.Success(f.Bot, item) < AIObjectiveRepairItems.RequiredSuccessFactor)
                {
                    weak = true;
                }
                else if (f.Repair.Targets.Contains(item)) { queued = true; }
                else if (!f.Repair.ReportedTargets.Contains(item)) { unaware = true; }
                else { skipped = true; }
            }
            if (!any) { return "nobody"; }
            return queued ? "queued" : skipped ? "skipped" : unaware ? "unaware" : weak ? "weak" : "nobody";
        }
    }
}
