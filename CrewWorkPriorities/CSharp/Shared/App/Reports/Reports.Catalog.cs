using Barotrauma;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_catalog: every order, job, profile, weapon and item as CWP sees it, and what other mods patch.</summary>
    internal static partial class Reports
    {
        /// <summary>Other mods' Harmony patches on bot AI code that could interfere with ours.</summary>
        public static string ConflictSummary()
        {
            var lines = new List<string>();
            foreach (var method in Harmony.GetAllPatchedMethods())
            {
                var type = method.DeclaringType;
                if (type == null || type.Namespace != "Barotrauma") { continue; }
                if (!type.Name.StartsWith("AIObjective") && type.Name != nameof(HumanAIController)) { continue; }
                var info = Harmony.GetPatchInfo(method);
                var owners = info?.Owners.Where(o => o != Patcher.HarmonyId).ToList();
                if (owners == null || owners.Count == 0) { continue; }
                lines.Add($"  {type.Name}.{method.Name} ← {string.Join(", ", owners)}");
            }
            return lines.Count == 0 ? "" : "[CWP] 偵測到其他模組也修改了 bot AI（可能互相影響）：\n" + string.Join("\n", lines);
        }

        private static string Classify(OrderPrefab prefab)
        {
            if (prefab.IsReport) { return "回報"; }
            if (Config.ManualOnly.Contains(prefab.Identifier)) { return "僅手動"; }
            if (prefab.MustSetTarget || prefab.TargetItems.Any()) { return "可自動(自動挑目標)"; }
            return "可自動";
        }

        /// <summary>Lists every weapon-like item from all enabled packages and how CWP classified it.</summary>
        private static void AppendWeapons(StringBuilder sb)
        {
            var all = Weapons.All().ToList();
            int armed = all.Count(w => w.IsWeapon);
            sb.AppendLine("== 武器辨識 (Armory) ==");
            sb.AppendLine($"<Armory> enabled={Armory.Settings.Enabled} mincombat={Weapons.MinCombat:0} returnafter={Armory.Settings.ReturnAfter:0} returnpriority={Armory.Settings.ReturnPriority:0}｜自訂對應 {Weapons.Rules.Count} 條");
            sb.AppendLine($"有武器元件的物品 {all.Count} 個，會配發 {armed} 個。彈藥來源：需求=武器自己宣告的裝填需求、推測=從彈匣槽推測（已排除手電筒/瞄具）、設定=<Weapon ammo>");
            sb.AppendLine("辨識錯誤時在 priorities.xml 的 <Armory> 裡加 <Weapon items=\"id\" ammo=\"...\" score=\"...\" exclude=\"true\"/>");
            foreach (var group in all.GroupBy(w => w.Prefab.ContentPackage?.Name ?? "?").OrderBy(g => g.Key))
            {
                sb.AppendLine($"[{group.Key}]");
                foreach (var w in group.OrderByDescending(w => w.IsWeapon).ThenByDescending(w => w.Score).ThenBy(w => w.Prefab.Identifier.Value))
                {
                    string state = w.IsWeapon ? $"配發 分數={w.Score:0}" : $"排除({w.Excluded})";
                    string ammo = w.Ammo.Length == 0 ? "無" : $"{string.Join(",", w.Ammo)}({w.AmmoSource})";
                    sb.AppendLine($"    {w.Prefab.Identifier,-28} {state,-16} {(w.Ranged ? "遠程" : "近戰")} 分級={Weapons.TierWord(w.Tier)}（{w.TierWhy}）戰鬥值={w.Combat:0} 彈藥={ammo} 名稱={w.Prefab.Name.Value}");
                }
            }
            sb.AppendLine();
        }

        public static string WriteCatalog()
        {
            try
            {
                WorldState.Refresh(force: true);
                var sb = new StringBuilder();
                sb.AppendLine($"Crew Work Priorities catalog - {DateTime.Now:yyyy-MM-dd HH:mm}");
                sb.AppendLine("可在 priorities.xml 的 <Task order=\"...\" option=\"...\"/> 使用「可自動」類的指令。");
                sb.AppendLine();

                sb.AppendLine("== 指令 (Orders) ==");
                foreach (var prefab in OrderPrefab.Prefabs.OrderBy(p => p.Identifier.Value))
                {
                    string options = prefab.Options.Any() ? string.Join("/", prefab.Options) : "-";
                    string targets = prefab.TargetItems.Any() ? string.Join("/", prefab.TargetItems) : "-";
                    sb.AppendLine($"{prefab.Identifier,-24} {Classify(prefab),-14} 選項={options}  目標={targets}  名稱={prefab.Name.Value}  來源={prefab.ContentPackage?.Name}");
                }
                sb.AppendLine();

                sb.AppendLine("== 職業 (Jobs) ==");
                foreach (var job in JobPrefab.Prefabs.OrderBy(p => p.Identifier.Value))
                {
                    Config.JobProfiles.TryGetValue(job.Identifier, out var profile);
                    if (profile == null && Config.DefaultProfile != null) { profile = Config.ProfileBySkill(job.PrimarySkill?.Identifier ?? Identifier.Empty) ?? Config.DefaultProfile; }
                    string auto = string.Join(", ", job.AutonomousObjectives.Select(a => a.Option.IsEmpty ? a.Identifier.Value : $"{a.Identifier}({a.Option})"));
                    sb.AppendLine($"{job.Identifier,-24} {(job.HiddenJob ? "隱藏" : "可雇用")}  CWP={profile?.Id ?? "原版"}  名稱={job.Name.Value}  來源={job.ContentPackage?.Name}");
                    sb.AppendLine($"    原版自主工作：{(auto.Length > 0 ? auto : "無")}");
                }
                sb.AppendLine();

                sb.AppendLine("== Profiles ==");
                foreach (var profile in Config.Profiles.Values.Concat(Config.JobProfiles.Values).Concat(Config.CharacterProfiles.Values).Distinct())
                {
                    sb.AppendLine($"[{profile.Id}] idle={profile.Idle?.ToString() ?? "原版"} idleroom={profile.IdleRoom ?? "-"} idlecleanup={profile.IdleCleanup?.ToString() ?? "原版"} selfcare={profile.SelfCare?.ToString() ?? "-"} firstaid={profile.FirstAid?.ToString() ?? "-"}");
                    foreach (var t in profile.Effective)
                    {
                        sb.AppendLine($"    {(t.IsFallback ? "補位" : "排程")} {t,-36} 優先度={Config.PriorityFor(profile, t):0.#}");
                    }
                    foreach (var c in profile.Carry) { sb.AppendLine($"    攜帶 {c}"); }
                    foreach (var w in profile.Wear) { sb.AppendLine($"    穿戴 {w}"); }
                    if (profile.Arm != null) { sb.AppendLine($"    防衛 {profile.Arm}"); }
                }
                sb.AppendLine();

                AppendWeapons(sb);
                ItemCatalog.Report(sb);

                sb.AppendLine("== 補位清單 (Fallback) ==");
                foreach (var f in Config.Fallback)
                {
                    sb.AppendLine($"    {f,-36} 優先度={f.Priority:0.#} 目前={(WorldState.IsCovered(f) ? "已有人負責" : "缺人")}");
                }
                sb.AppendLine();

                sb.AppendLine("== 模組衝突檢查 ==");
                string conflicts = ConflictSummary();
                sb.AppendLine(string.IsNullOrEmpty(conflicts) ? "未發現其他模組修改 bot AI" : conflicts);
                sb.AppendLine();

                sb.AppendLine("== 設定警告 ==");
                if (Config.Warnings.Count == 0) { sb.AppendLine("無"); }
                foreach (var w in Config.Warnings) { sb.AppendLine($"    {w}"); }

                // 2.22.10 (V9, CWP123): the host's reports folder, not the mod's (a workshop update would replace the mod folder).
                string path = HostFiles.Path("reports", "catalog.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
                return $"[CWP] 已輸出 {OrderPrefab.Prefabs.Count()} 個指令、{JobPrefab.Prefabs.Count()} 個職業、{ItemCatalog.Count} 個物品的分類到 {Path.GetFullPath(path)}";
            }
            catch (Exception e)
            {
                return $"[CWP] 輸出目錄失敗：{e.Message}";
            }
        }
    }
}
