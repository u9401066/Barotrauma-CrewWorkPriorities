// 2.22.10.2 K4 (SPEC-2.22.10.2 §2 K4.1, §4 acceptance; the scope proposal's WP-C): cwp_medical's section on what is now read
// from Neurotrauma's and the items' own data: the kit and its tools (and a mod's kit seen answering the kit call), the
// "surgerytool" items and the lock, the anaesthetics, the items coded by tag, the old-vs-new skill thresholds, the
// declarations that match no loaded affliction and what was derived in their place, and the variants not used because their
// declaration is only inherited. Report-time only.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_medical's Neurotrauma-data section (2.22.10.2 K4).</summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>Writes the section; called by <see cref="Write"/> after the declarations not used.</summary>
        private static void WriteNtData(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("== Neurotrauma 與物品自己的資料（2.22.10.2：不再在 medical.xml 另抄一份）");
            var rules = surgeryRules;
            // R37 nt-presence: a mod's kit is only looked for where Neurotrauma's kit call exists
            if (NtBridge.Present) { NtBridge.SeekKitAnswers(Character.CharacterList); }
            string answers = NtBridge.KitAnswers.Count > 0 ? string.Join("、", NtBridge.KitAnswers.Select(ItemName)) : "還沒看到（模組的手術包要有人帶著才看得到）";
            sb.AppendLine($"手術包：{(rules == null || rules.Kit.IsEmpty ? "（沒有 <SurgeryRules>）" : ItemName(rules.Kit))}｜也算手術包（回答了 Neurotrauma 的手術包呼叫）：{answers}");
            sb.AppendLine($"手術包代替的工具（Neurotrauma 的按鈕表，bot 不用的除外）：{Names(rules?.KitTools)}");
            sb.AppendLine($"手術器械（surgerytool 標籤）：{Names(NtBridge.SurgeryTools)}");
            sb.AppendLine($"開刀中鎖住（標籤加上 lockalso）：{Names(rules?.Lock)}");
            sb.AppendLine($"麻醉藥（<CareFixes propofol>，沒有能給的鴉片或快中毒時用）：{(rules != null && rules.Anesthetics.Count > 0 ? Names(rules.Anesthetics) : "無（開關關著，或 Neurotrauma 沒有）")}");
            var tags = NtBridge.CodedTags();
            sb.AppendLine($"依標籤有 Neurotrauma 程式的標籤：{(tags.Count > 0 ? string.Join("、", tags) : "無（Neurotrauma 本身不登記標籤）")}");
            WriteSkillHints(sb);
            sb.AppendLine();
            sb.AppendLine("== 宣告對不上載入的病症（依物品自己的效果補上）");
            foreach (var (item, dead, filled) in deadDeclared.OrderBy(d => d.Item.Value)) { sb.AppendLine($"{ItemName(item)}：對不上「{dead}」→ 補 {filled}"); }
            sb.AppendLine();
            sb.AppendLine("== 繼承、沒有根據（variant 的父物品有 Neurotrauma 的程式，它自己沒有：不拿來治療）");
            foreach (var pair in inherited.OrderBy(p => p.Key.Value)) { sb.AppendLine($"{ItemName(pair.Key)}：{pair.Value}"); }
        }

        /// <summary>
        /// The old-vs-new skill table: per item and row skill, what medical.xml writes, the item's hint and what is used, a
        /// change marked. 2.22.10.2 deleted the 35 skill attributes equal to the hint (their value is unchanged).
        /// </summary>
        private static void WriteSkillHints(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("== 技能門檻（medical.xml 寫的｜物品的 SkillRequirementHint｜現在用的；2.22.10.2 刪掉了和提示相同的 35 個，值不變）");
            var seen = new HashSet<(Identifier, string, string, string)>();
            int changed = 0;
            foreach (var (item, affliction, row, hint, used) in skillHints.OrderBy(h => h.Item.Value))
            {
                if (!seen.Add((item, row, hint, used))) { continue; }
                bool change = row != used;
                if (change) { changed++; }
                var fors = skillHints.Where(h => h.Item == item && h.Row == row && h.Used == used).Select(h => h.For.Value).Distinct();
                sb.AppendLine($"{ItemName(item)}（{string.Join("、", fors)}）：{(row.Length > 0 ? row : "沒寫")}｜{(hint.Length > 0 ? hint : "沒有")}｜{(used.Length > 0 ? used : "不檢定")}{(change ? " ←變更" : "")}");
            }
            sb.AppendLine($"（{seen.Count} 列，{changed} 列跟 medical.xml 寫的不同）");
        }

        /// <summary>Item names for the section ("無" when there are none).</summary>
        private static string Names(IEnumerable<Identifier> items) =>
            items == null || !items.Any() ? "無" : string.Join("、", items.OrderBy(i => i.Value).Select(ItemName));
    }
}
