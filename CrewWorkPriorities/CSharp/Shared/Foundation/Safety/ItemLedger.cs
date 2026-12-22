// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §11.3): the item-removal ledger. Frozen API: Deconstruct and Combine (K3 converts
// Empties.Safe/Trips and AIObjectiveSalvage, K4 AmmoStock.Jobs and AIObjectiveMergeAmmo). Lint R25: SetActive(true on a
// Deconstructor and .Combine( on items only here (a ratchet to 0). Switch <SafetyFixes removals> (recording only; the
// calls themselves are vanilla's either way).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The item-removal ledger (2.22.2 §11.3): every item CWP deconstructs or combines away goes through here and is recorded
    /// (prefab, condition, room, who, why) before it is gone; cwp_items removed lists the last 200, every entry also goes to
    /// the log file, and the round line counts them.
    /// </summary>
    internal static class ItemLedger
    {
        /// <summary>How many entries cwp_items removed keeps.</summary>
        private const int Keep = 200;

        /// <summary>The kept entries, oldest first.</summary>
        private static readonly Queue<string> entries = new Queue<string>();

        /// <summary>The round's counts: items fed to a deconstructor, items combined away (removed or emptied).</summary>
        private static int deconstructed, combined;

        /// <summary>Game seconds the round started (the entries' clock).</summary>
        private static double roundStart;

        /// <summary>Starts <paramref name="machine"/> for <paramref name="by"/> (vanilla's SetActive(true, by, network event)), recording its inputs first.</summary>
        public static void Deconstruct(Deconstructor machine, Character by, string why)
        {
            if (machine == null) { return; }
            if (Fixes.SafetyRemovals.On)
            {
                try
                {
                    foreach (var item in machine.InputContainer?.Inventory?.AllItems ?? Enumerable.Empty<Item>())
                    {
                        deconstructed++;
                        Record("拆解", item, item.Condition, by, why, machine.Item);
                    }
                }
                catch (Exception e) { ModLog.Error("ItemLedger.Deconstruct", e); }
            }
            machine.SetActive(true, by, createNetworkEvent: true);
        }

        /// <summary>2.23.0 (K4): <paramref name="item"/> joined a load <paramref name="machine"/> is already working off (started through <see cref="Deconstruct"/>): recorded.</summary>
        public static void Fed(Deconstructor machine, Item item, Character by, string why)
        {
            if (machine == null || item == null || !Fixes.SafetyRemovals.On) { return; }
            deconstructed++;
            Record("拆解", item, item.Condition, by, why, machine.Item);
        }

        /// <summary>
        /// Combines <paramref name="source"/> into <paramref name="target"/> (vanilla's Item.Combine), recording the source when
        /// it was removed or emptied (ItemComponent.Combine removes a combined-away item whose condition reaches 0; Ref R15:
        /// Barotrauma/BarotraumaShared/SharedSource/Items/Components/ItemComponent.cs:645 @ v1.15.40.0); vanilla's answer.
        /// </summary>
        public static bool Combine(Item target, Item source, Character by, string why)
        {
            if (target == null) { return false; }
            float before = source?.Condition ?? 0f;
            bool done = target.Combine(source, by);
            if (done && source != null && Fixes.SafetyRemovals.On && (source.Removed || source.Condition <= 0f))
            {
                combined++;
                try { Record("合併", source, before, by, why, target); }
                catch (Exception e) { ModLog.Error("ItemLedger.Combine", e); }
            }
            return done;
        }

        /// <summary>One entry: kept for cwp_items, written to the log file (a Logistics detail line).</summary>
        private static void Record(string what, Item item, float condition, Character by, string why, Item into)
        {
            double t = Math.Max(0.0, Timing.TotalTime - roundStart);
            string room = item?.CurrentHull?.DisplayName?.Value ?? into?.CurrentHull?.DisplayName?.Value ?? "船外";
            string line = string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00} {2} {3}（{4}，狀態 {5:0}%）← {6}｜{7}｜{8}",
                (int)(t / 60), (int)(t % 60), what, item?.Prefab?.Name?.Value ?? "?", item?.Prefab?.Identifier.Value ?? "?",
                item == null || item.MaxCondition <= 0f ? 0f : condition / item.MaxCondition * 100f, by?.Name ?? "?", room, why ?? "");
            entries.Enqueue(line);
            while (entries.Count > Keep) { entries.Dequeue(); }
            Log.Detail(LogArea.Logistics, $"[CWP 物品] 移除：{line}");
        }

        /// <summary>
        /// The round line "[CWP 回合] 物品移除：拆解 N 件、合併 M 件（cwp_items removed 看清單）"; null with the switch off.
        /// </summary>
        internal static string RoundLine() =>
            Fixes.SafetyRemovals.On ? $"[CWP 回合] 物品移除：拆解 {deconstructed} 件、合併 {combined} 件（cwp_items removed 看清單）" : null;

        /// <summary>The round's counts (the live check).</summary>
        internal static (int Deconstructed, int Combined, int Kept) Counts => (deconstructed, combined, entries.Count);

        /// <summary>Round start: the round's counts start over; the list keeps the last 200 across rounds.</summary>
        internal static void ResetRound()
        {
            deconstructed = combined = 0;
            roundStart = Timing.TotalTime;
        }

        /// <summary>
        /// The console's cwp_items: "removed [n]" lists the last n (default 30, at most 200) entries; "unknown" the save's items
        /// whose mod isn't loaded (<see cref="SaveGuard"/>).
        /// </summary>
        internal static string Command(string arg)
        {
            var words = (arg ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string verb = words.Length == 0 ? "removed" : words[0].ToLowerInvariant();
            if (verb == "unknown") { return SaveGuard.Command(); }
            if (verb != "removed") { return "[CWP 物品] 用法：cwp_items removed [數量]｜cwp_items unknown"; }
            int n = 30;
            if (words.Length > 1 && int.TryParse(words[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int asked)) { n = Math.Clamp(asked, 1, Keep); }
            if (!Fixes.SafetyRemovals.On) { return "[CWP 物品] 物品移除記帳關閉（<SafetyFixes removals=\"false\">）"; }
            if (entries.Count == 0) { return "[CWP 物品] CWP 還沒有拆掉或合併掉任何東西"; }
            var sb = new StringBuilder($"[CWP 物品] CWP 拆掉或合併掉的東西（最近 {Math.Min(n, entries.Count)} 件，共記 {entries.Count} 件；時間 物品（識別碼，狀態）← 誰｜房間｜原因）：");
            foreach (var line in entries.Skip(Math.Max(0, entries.Count - n))) { sb.Append("\n  ").Append(line); }
            return sb.ToString();
        }
    }
}
