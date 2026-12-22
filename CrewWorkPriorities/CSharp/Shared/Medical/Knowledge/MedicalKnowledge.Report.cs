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
                // The blood bank (Neurotrauma): what it holds, for whom, and what it is doing.
                string bank = HasBloodTypes ? $"{BloodBank.Summary()}{(BloodBank.ChecklistLine(out _) is string line ? $"\n  {line}" : "")}\n" : "";
                sb.Append(bank);
                // Treatment beds (Neurotrauma): what is recognised as one, where they are, who goes there.
                string beds = Surgery.Report();
                sb.AppendLine(beds);
                Write(sb);
                // 2.22.10 (V9, CWP123): the host's reports folder, not the mod's.
                string path = HostFiles.Path("reports", "medical.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
                string contract = string.Join("\n", NtContract.Report(out _));
                return $"{summary}\n{(contract.Length > 0 ? contract + "\n" : "")}{(NtBridge.Present ? NeurotraumaLine() + "\n" : "")}{bank}{Surgery.Summary()}\n{MedBrief.Summary()}\n全部病症與治療方法寫到 {path}";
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
            // Not counted: what medical.xml says isn't a problem (<Ignore>) or only a hospital cures (<Chronic>).
            var untreated = all.Where(c => !c.Remedies.Any(r => r.Effect > 0f) && c.Matters &&
                !ignored.ContainsKey(c.Prefab.Identifier) && !ChronicCovers(c.Prefab)).ToList();
            bool effects = all.Any(c => c.Prefab.Effects.Any());
            var bySource = Enum.GetValues(typeof(Source)).Cast<Source>()
                .Select(s => (s, n: all.Sum(c => c.Remedies.Count(r => r.Source == s))))
                .Where(p => p.n > 0).Select(p => $"{SourceName(p.s)} {p.n}");
            var mods = all.GroupBy(c => c.Mod).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}");
            return $"醫療知識：病症 {all.Count} 種（{string.Join("、", mods.Take(5))}）｜知道怎麼治 {treated} 種｜不知道怎麼治 {untreated.Count} 種" +
                $"（{(effects ? $"其中會扣生命的 {untreated.Count(c => c.Danger > 0f)} 種" : "回合開始後才知道哪些會扣生命")}；不算症狀與看不到、不扣生命的模組內部狀態）" +
                $"｜治療方法：{string.Join("、", bySource)}" +
                $"{(ignored.Count + chronic.Count > 0 ? $"｜不用回報 {ignored.Count} 種、船上治不了 {chronic.Count} 種" : "")}" +
                $"{(tableWarnings.Count > 0 ? $"｜medical.xml 警告 {tableWarnings.Count} 個" : "")}";
        }

        private static string NeurotraumaLine()
        {
            string Setting(string key) => NtBridge.Setting(key)?.ToString() ?? "?";
            var addons = NtBridge.Addons();
            var coded = NtBridge.CodedItems();
            int fromAddons = coded.Count(id => NtBridge.ItemMod(id) is string mod && mod != "Neurotrauma C#");
            return $"Neurotrauma：關掉原版 bot 急救={Setting("NT_disableBotAlgorithms")}、器官刀={Setting("NT_DoOrganScalpels")}、" +
                $"心包填塞撐開縫合就好（關：要引流）={Setting("NT_OpenCloseTamponade")}、主動脈困難模式={Setting("NT_HardmodeAorticRupture")}｜" +
                $"add-on：{(addons.Count > 0 ? string.Join("、", addons) : "無")}｜有程式的物品 {coded.Count} 個（add-on 的 {fromAddons} 個）";
        }

        private static void Neurotrauma(StringBuilder sb)
        {
            foreach (var line in NtContract.Report(out _)) { sb.AppendLine(line); }
            // R37 nt-presence: the report reads Neurotrauma's own registries
            if (!NtBridge.Present) { return; }
            sb.AppendLine(NeurotraumaLine());
            sb.AppendLine($"  血液分析儀看得到：{string.Join("、", NtBridge.AnalyzerShows())}");
            sb.AppendLine($"  縫合會清除：{string.Join("、", NtBridge.Clears(drainage: false).Select(p => p.Affliction))}");
            sb.AppendLine($"  引流會清除：{string.Join("、", NtBridge.Clears(drainage: true).Select(p => p.Case.Length > 0 && p.Case != p.Affliction ? $"{p.Affliction}（要有 {p.Case}）" : p.Affliction))}（都要軀幹開刀撐開）");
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
            foreach (var c in unknown.Where(c => c.Matters && !ignored.ContainsKey(c.Prefab.Identifier) && !ChronicCovers(c.Prefab))
                .OrderByDescending(c => c.Danger).ThenBy(c => c.Prefab.Identifier.Value))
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
            Bans.Write(sb);
            sb.AppendLine();
            sb.AppendLine("== 有這個病症時沒人治療（medical.xml <Hold>）");
            foreach (var (id, why, _) in holds) { sb.AppendLine($"{Name(id)}（{id}）：{why}"); }
            sb.AppendLine();
            sb.AppendLine("== 不用回報（medical.xml <Ignore>）");
            foreach (var p in ignored.OrderBy(p => p.Key.Value)) { sb.AppendLine($"{Name(p.Key)}（{p.Key}）{(p.Value.Length > 0 ? $"：{p.Value}" : "")}"); }
            sb.AppendLine();
            sb.AppendLine("== 船上治不了（medical.xml <Chronic>）");
            foreach (var p in chronic.OrderBy(p => p.Key.Value)) { sb.AppendLine($"{Name(p.Key)}（{p.Key}）：{p.Value}"); }
            sb.AppendLine();
            sb.AppendLine("== 先觀察再治療（medical.xml <Watch>）");
            foreach (var r in watchRows.Values.OrderBy(r => r.Affliction.Value))
            {
                sb.AppendLine($"{Name(r.Affliction)}（{r.Affliction}）：{r.Below:0} 以下觀察、{r.Turns:0} 會惡化、{r.Within:0} 秒內會到就治療{(r.Unless.Length > 0 ? $"、{r.Unless} 時不觀察" : "")}{(r.Why.Length > 0 ? $"｜{r.Why}" : "")}");
            }
            sb.AppendLine();
            sb.AppendLine("== 多步驟處置（medical.xml <Procedure>）");
            foreach (var (id, steps, note) in procedures) { sb.AppendLine($"{id}：{steps}{(note.Length > 0 ? $"｜{note}" : "")}"); }
            WriteSteps(sb);
            WriteSalvage(sb);
            WriteVerify(sb);
            WriteNtData(sb);
            if (tableWarnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("== medical.xml 警告");
                foreach (var w in tableWarnings) { sb.AppendLine(w); }
            }
        }

        /// <summary>What makes each state a step needs, and each treatment that needs one first (the step engine's table).</summary>
        private static void WriteSteps(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine($"== 前置步驟（要先有的狀態由什麼產生：medical.xml <Produce> 與物品自己的效果）{(Settings.Steps ? "" : "：已關閉（<Medical steps=\"false\">）")}");
            foreach (var pair in producers.OrderBy(p => p.Key.Value))
            {
                // The maker's own skill (only who passes it for sure uses it as a step) and what it makes worse (the gentlest first).
                sb.AppendLine($"{Name(pair.Key)}（{pair.Key}）← {string.Join("、", pair.Value.Select(m => $"{ItemName(m.Item)}（{(m.Source == Source.Table ? "medical.xml" : "物品效果")}" +
                    $"{(m.Limb.Length > 0 ? $"，部位 {m.Limb}" : "")}{(m.Skill.Length > 0 ? $"，技能 {m.Skill}" : "")}{(Harm(m.Item) > 0f ? $"，副作用 {Harm(m.Item):0}" : "")}）"))}");
            }
            foreach (var c in conditions.Values.OrderBy(c => c.Prefab.Identifier.Value))
            {
                var needs = Prerequisites(c.Prefab.Identifier);
                if (needs.Count == 0) { continue; }
                var lines = needs.Select(n => $"{ItemName(n.Then.Item)}{(n.Eases ? $"（技能 {n.Then.Skill}，有 {Name(n.State)} 時 {n.Then.EasedSkill:0}）" : $" 要先有 {Name(n.State)}")}" +
                    $" ← {(n.Makers.Count > 0 ? string.Join("、", n.Makers.Select(m => ItemName(m.Item))) : "不知道什麼會產生")}");
                sb.AppendLine($"{c.Prefab.Name.Value}（{c.Prefab.Identifier}）：{string.Join("；", lines.Distinct())}");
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
                r.ByType.IsEmpty ? null : $"依類型 {r.ByType}",
                r.Limb.Length > 0 ? $"部位 {r.Limb}" : null,
                r.Requires.Length > 0 ? $"要先有 {r.Requires}" : null,
                r.Forbids.Length > 0 ? $"不能有 {r.Forbids}" : null,
                r.IfAny.Length > 0 ? $"只在有 {r.IfAny} 其中之一的部位用" : null,
                r.Given.Length > 0 ? $"有 {r.Given} 表示已用過、不再給{(r.GivenAnywhere ? "（身上任何部位有就算）" : "")}" : null,
                r.Skill.Length > 0 ? $"技能 {r.Skill}{(Easable(r) ? $"（有 {r.Eased} 時 {r.EasedSkill:0}）" : "")}{(r.Strict ? "（不到不用）" : "")}" : null,
                r.From > 0f ? $"{r.From:0} 以上才用{(r.OrWith.Length > 0 ? $"（有 {r.OrWith} 時不限）" : "")}" : null,
                !r.Kit ? "不列入整備清單" : null,
                r.Temporary ? $"暫時處置{(r.Then.Length > 0 ? $"，之後 {r.Then}" : "")}" : (r.Then.Length > 0 ? $"之後 {r.Then}" : null),
            }.Where(s => s != null);
            return $"{ItemName(r.Item)} {r.Effect:0}（{string.Join("，", parts)}）{(r.Note.Length > 0 ? $" {r.Note}" : "")}";
        }

        private static string ItemName(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out var p) ? $"{p.Name.Value}[{id}]" : id.Value;

        /// <summary>For cwp_status: what the medical knowledge did this round.</summary>
        public static string UseSummary() =>
            !Settings.Use ? "醫療知識：bot 只用物品自己宣告的治療" : $"醫療知識：bot 也用 medical.xml 與 Neurotrauma 的資料｜本回合補上 {added.Count} 次、擋掉 {dropped.Count} 次" +
            $"、排入前置步驟 {stepped.Count} 組（傷患×物品{(Settings.Steps ? "" : "；前置步驟關閉")}）｜{(Settings.SafeBlood ? "輸血照驗過的血型，沒驗過只用 O-" : "血袋不限血型")}" +
            $"｜自動判讀其他模組的醫療物品 {(Settings.Derive ? $"{derivedUsed.Count} 種" : "關閉")}" +
            (EffectScan.Summary() is { Length: > 0 } scan ? $"｜{scan}" : "");
    }
}
