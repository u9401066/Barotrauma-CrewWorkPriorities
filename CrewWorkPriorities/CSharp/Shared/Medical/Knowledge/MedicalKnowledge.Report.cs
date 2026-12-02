using Barotrauma;
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_medical: a summary in the console, every affliction with what treats it in medical.txt.</summary>
    internal static partial class MedicalKnowledge
    {
        public static string Command()
        {
            try
            {
                Build();
                var sb = new StringBuilder();
                string summary = Summary();
                sb.AppendLine(summary);
                Neurotrauma(sb);
                Write(sb);
                string path = Path.Combine(Config.ModDir ?? "", "medical.txt");
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
                return $"{summary}\n{(NtBridge.Present ? NeurotraumaLine() + "\n" : "")}全部病症與治療方法寫到 {path}";
            }
            catch (Exception e)
            {
                ModLog.Error("MedicalKnowledge.Command", e);
                return $"[CWP] cwp_medical 失敗：{e.Message}";
            }
        }

        public static string Summary()
        {
            Build();
            var all = conditions.Values.ToList();
            int treated = all.Count(c => c.Remedies.Any(r => r.Effect > 0f));
            var untreated = all.Where(c => !c.Remedies.Any(r => r.Effect > 0f) && c.Matters).ToList();
            bool effects = all.Any(c => c.Prefab.Effects.Any());
            var bySource = Enum.GetValues(typeof(Source)).Cast<Source>()
                .Select(s => (s, n: all.Sum(c => c.Remedies.Count(r => r.Source == s))))
                .Where(p => p.n > 0).Select(p => $"{SourceName(p.s)} {p.n}");
            var mods = all.GroupBy(c => c.Mod).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}");
            return $"醫療知識：病症 {all.Count} 種（{string.Join("、", mods.Take(5))}）｜知道怎麼治 {treated} 種｜不知道怎麼治 {untreated.Count} 種" +
                $"（{(effects ? $"其中會扣生命的 {untreated.Count(c => c.Danger > 0f)} 種" : "回合開始後才知道哪些會扣生命")}；不算症狀與看不到、不扣生命的模組內部狀態）" +
                $"｜治療方法：{string.Join("、", bySource)}" +
                $"{(tableWarnings.Count > 0 ? $"｜medical.xml 警告 {tableWarnings.Count} 個" : "")}";
        }

        private static string NeurotraumaLine()
        {
            string Setting(string key) => NtBridge.Setting(key)?.ToString() ?? "?";
            var addons = NtBridge.Addons();
            var coded = NtBridge.CodedItems();
            int fromAddons = coded.Count(id => NtBridge.ItemMod(id) is string mod && mod != "Neurotrauma C#");
            return $"Neurotrauma：關掉原版 bot 急救={Setting("NT_disableBotAlgorithms")}、器官刀={Setting("NT_DoOrganScalpels")}、" +
                $"心包填塞用引流={Setting("NT_OpenCloseTamponade")}、主動脈困難模式={Setting("NT_HardmodeAorticRupture")}｜" +
                $"add-on：{(addons.Count > 0 ? string.Join("、", addons) : "無")}｜有程式的物品 {coded.Count} 個（add-on 的 {fromAddons} 個）";
        }

        private static void Neurotrauma(StringBuilder sb)
        {
            if (!NtBridge.Present) { return; }
            sb.AppendLine(NeurotraumaLine());
            sb.AppendLine($"  血液分析儀看得到：{string.Join("、", NtBridge.AnalyzerShows())}");
            sb.AppendLine($"  縫合會清除：{string.Join("、", NtBridge.Clears(drainage: false).Select(p => p.Affliction))}");
            sb.AppendLine($"  引流會清除：{string.Join("、", NtBridge.Clears(drainage: true).Select(p => p.Case.Length > 0 ? $"{p.Affliction}（要有 {p.Case}）" : p.Affliction))}");
        }

        private static void Write(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("== 知道怎麼治的病症（危險的在前；*：只在某個部位；隱藏：看別人時看不到，［掃描器］：健康掃描器看得到）");
            foreach (var c in conditions.Values.Where(c => c.Remedies.Any(r => r.Effect > 0f)).OrderByDescending(c => c.Danger).ThenBy(c => c.Prefab.Identifier.Value))
            {
                sb.AppendLine($"{Describe(c)}：");
                foreach (var r in c.Remedies.Where(r => r.Effect > 0f).OrderByDescending(r => r.Effect)) { sb.AppendLine($"    {Describe(r)}"); }
                var harmful = c.Remedies.Where(r => r.Effect < 0f).ToList();
                if (harmful.Count > 0) { sb.AppendLine($"    會變嚴重：{string.Join("、", harmful.Select(r => $"{ItemName(r.Item)} {r.Effect:0}"))}"); }
            }
            sb.AppendLine();
            sb.AppendLine("== 不知道怎麼治的病症（會扣生命、看得到或掃描器、血液分析儀查得到的；危險的在前）");
            var unknown = conditions.Values.Where(c => !c.Remedies.Any(r => r.Effect > 0f)).ToList();
            foreach (var c in unknown.Where(c => c.Matters).OrderByDescending(c => c.Danger).ThenBy(c => c.Prefab.Identifier.Value))
            {
                sb.AppendLine(Describe(c));
            }
            var internals = unknown.Where(c => !c.Matters && !c.Symptom).ToList();
            sb.AppendLine($"（另外 {internals.Count} 種看不到也不扣生命，多半是模組內部狀態：{string.Join("、", internals.Take(40).Select(c => c.Prefab.Identifier.Value))}{(internals.Count > 40 ? "…" : "")}）");
            sb.AppendLine();
            sb.AppendLine($"== 症狀（Neurotrauma 標為症狀，跟著病因走）：{string.Join("、", conditions.Values.Where(c => c.Symptom).Select(c => c.Prefab.Identifier.Value))}");
            sb.AppendLine();
            sb.AppendLine("== 不能這樣用（medical.xml <Avoid>）");
            foreach (var (item, limb, why) in avoid) { sb.AppendLine($"{ItemName(item)}{(limb.Length > 0 ? $"（{limb}）" : "")}：{why}"); }
            sb.AppendLine();
            sb.AppendLine("== 多步驟處置（medical.xml <Procedure>）");
            foreach (var (id, steps, note) in procedures) { sb.AppendLine($"{id}：{steps}{(note.Length > 0 ? $"｜{note}" : "")}"); }
            if (tableWarnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("== medical.xml 警告");
                foreach (var w in tableWarnings) { sb.AppendLine(w); }
            }
        }

        private static string Describe(Condition c)
        {
            var p = c.Prefab;
            string flags = (p.LimbSpecific ? "*" : "") + (c.Hidden ? (c.ScannerShows ? "［隱藏，掃描器看得到］" : "［隱藏］") : "") + (c.Symptom ? "［症狀］" : "");
            return $"{p.Name.Value}（{p.Identifier}，{c.Mod}）{flags}{(c.Danger > 0f ? $" 最多扣生命 {c.Danger:0}" : "")}";
        }

        private static string Describe(Remedy r)
        {
            var parts = new[]
            {
                SourceName(r.Source),
                r.Limb.Length > 0 ? $"部位 {r.Limb}" : null,
                r.Requires.Length > 0 ? $"要先有 {r.Requires}" : null,
                r.Forbids.Length > 0 ? $"不能有 {r.Forbids}" : null,
                r.Skill.Length > 0 ? $"技能 {r.Skill}" : null,
                r.Temporary ? $"暫時處置{(r.Then.Length > 0 ? $"，之後 {r.Then}" : "")}" : (r.Then.Length > 0 ? $"之後 {r.Then}" : null),
            }.Where(s => s != null);
            return $"{ItemName(r.Item)} {r.Effect:0}（{string.Join("，", parts)}）{(r.Note.Length > 0 ? $" {r.Note}" : "")}";
        }

        private static string ItemName(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out var p) ? $"{p.Name.Value}[{id}]" : id.Value;
    }
}
