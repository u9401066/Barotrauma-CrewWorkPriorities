using Barotrauma;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    internal static class Reports
    {
        public static string Status()
        {
            WorldState.Refresh(force: true);
            var sb = new StringBuilder();
            sb.AppendLine($"[CWP] enabled={Config.Enabled}, authority={Config.IsAuthority}, 追蹤={Config.Trace}｜戰鬥={WorldState.InCombat} 登艦={WorldState.Boarded} 停靠={WorldState.Docked} 前哨站={WorldState.AtOutpost}");
            sb.AppendLine(Modules.Summary());
            sb.AppendLine(Armory.Summary());
            sb.AppendLine(Gunnery.Summary());
            sb.AppendLine(ReactorFuel.Summary());
            sb.AppendLine(Doorways.Summary());
            sb.AppendLine(Perf.Summary());
            string stock = AmmoStock.Summary();
            if (stock.Length > 0) { sb.AppendLine(stock); }
            string level = DamageControl.Level switch { 2 => $"危急（{DamageControl.CrisisReason}）", 1 => "損管中", _ => "平時" };
            sb.AppendLine($"損管：{level}｜破洞 {DamageControl.Breaches}｜{Precious.Summary()}｜{FoamGrenades.Summary()}");
            sb.AppendLine(Awareness.Summary());
            sb.AppendLine(Speech.Summary());
            sb.AppendLine(Storage.Summary());
            sb.AppendLine($"{Pockets.Summary()}｜{Recharge.Summary()}");
            sb.AppendLine($"{FloorSweep.Summary()}｜{Trail.Summary()}");
            sb.AppendLine(Travel.Summary());
            sb.AppendLine(Triage.Summary());
            sb.AppendLine(Hazards.Summary());
            sb.AppendLine(Supplies.Summary());
            sb.AppendLine(Sidearm.Summary());
            sb.AppendLine(Teamwork.Summary());
            sb.AppendLine(Passengers.Summary());
            sb.AppendLine($"{HelmWatch.Summary()}｜{BattleDoors.Summary()}｜{Readiness.Summary()}");
            sb.AppendLine($"{Departure.Summary()}｜{Extinguishers.Summary()}");
            sb.AppendLine($"{Lending.Summary()}｜{Scooters.Summary()}｜{Kills.Summary()}");
            string acting = WorldState.ActingMedic != null ? $"（代理醫師：{WorldState.ActingMedic.Name}）" : "";
            sb.AppendLine($"可用醫師：{(WorldState.AvailableMedics.Any() ? string.Join(", ", WorldState.AvailableMedics.Select(c => c.Name)) : "無")}{acting}");
            var gaps = Config.Fallback.Where(f => WorldState.Holds(f.When) && !WorldState.IsCovered(f)).ToList();
            sb.AppendLine($"人手缺口（由補位清單接手）：{(gaps.Any() ? string.Join(", ", gaps) : "無")}");

            int count = 0;
            foreach (var character in Character.CharacterList)
            {
                if (!Config.IsManagedBot(character)) { continue; }
                count++;
                var manager = ((HumanAIController)character.AIController).ObjectiveManager;
                var profile = Config.GetProfile(character);
                string job = character.Info?.Job?.Prefab?.Identifier.Value ?? "?";
                if (profile == null)
                {
                    sb.AppendLine($"- {character.Name} [{job}] 原版行為（仍計入人手）");
                }
                else
                {
                    var listed = profile.Tasks.Select(t => t.ToString());
                    var fallback = profile.Effective.Where(t => t.IsFallback && TaskSpawner.IsActive(t)).Select(t => $"*{t}");
                    sb.AppendLine($"- {character.Name} [{job}] {profile.Id}：{string.Join(" > ", listed.Concat(fallback))}");
                    if (profile.Carry.Any())
                    {
                        sb.AppendLine($"    攜帶：{string.Join(", ", profile.Carry.Select(c => $"{c.Key} {TaskSpawner.CountCarried(character, c)}/{c.Count}"))}");
                    }
                    if (profile.Wear.Any())
                    {
                        sb.AppendLine($"    穿戴：{string.Join(", ", profile.Wear.Select(w => TaskSpawner.DescribeWear(character, w)))}");
                    }
                    if (profile.Arm != null && Armory.Settings.Enabled)
                    {
                        sb.AppendLine($"    {Armory.DescribeBot(character, profile.Arm)}");
                    }
                }
                sb.AppendLine($"    目前：{Describe(manager.CurrentObjective)}" +
                    (manager.CurrentOrders.Any() ? $"｜手動指令：{string.Join(", ", manager.CurrentOrders.Select(o => o.Identifier.Value))}" : ""));
                if (Escort.Of(manager) is AIObjectiveEscort escort) { sb.AppendLine($"    陪同出艙：{escort.Status}"); }
                var top = manager.Objectives.OrderByDescending(o => o.Priority).Take(8).Select(o => $"{Describe(o)}={o.Priority:0.#}");
                sb.AppendLine($"    排程：{string.Join(", ", top)}");
            }
            if (count == 0) { sb.AppendLine("（目前沒有己方 bot）"); }
            if (Config.Warnings.Any()) { sb.AppendLine($"設定警告 {Config.Warnings.Count} 個，詳見 cwp_catalog"); }
            string conflicts = ConflictSummary();
            if (!string.IsNullOrEmpty(conflicts)) { sb.AppendLine(conflicts); }
            return sb.ToString().TrimEnd();
        }

        internal static string Describe(AIObjective objective)
        {
            if (objective == null) { return "無"; }
            if (Managed.TryGet(objective, out var managed)) { return managed.Describe(); }
            return objective.Option.IsEmpty ? objective.Identifier.Value : $"{objective.Identifier}({objective.Option})";
        }

        private static readonly Dictionary<Character, string> lastTrace = new Dictionary<Character, string>();

        public static void ResetTrace() => lastTrace.Clear();

        public static string ToggleTrace()
        {
            Config.Trace = !Config.Trace;
            lastTrace.Clear();
            return Config.Trace
                ? "[CWP] 工作追蹤：開啟（bot 換工作、傷患、待修裝置、反應爐與船況變化都會記錄；結束遊戲後完整記錄會存到 ConsoleLogs 資料夾）"
                : "[CWP] 工作追蹤：關閉";
        }

        /// <summary>Logs a line whenever a managed bot switches to another objective or target.</summary>
        public static void Trace(AIObjectiveManager manager, Character character)
        {
            if (character == null || !Config.IsManagedBot(character)) { return; }
            var current = manager.CurrentObjective;
            var sub = current?.SubObjectives.FirstOrDefault();
            string target = sub switch
            {
                AIObjectiveRepairItem repair when repair.Item != null => $" → {repair.Item.Name}",
                AIObjectiveRescue rescue when rescue.Target != null => $" → {rescue.Target.Name}",
                _ => ""
            };
            string key = Describe(current) + target;
            if (lastTrace.TryGetValue(character, out var last) && last == key) { return; }
            lastTrace[character] = key;

            if (sub is AIObjectiveRepairItem repairing && repairing.Item != null)
            {
                var item = repairing.Item;
                string loss = DamageControl.IsCritical(item) ? $" 失能{DamageControl.Loss(item) * 100f:0}%{(DamageControl.OnSupplyPath(item) ? " 供電路徑" : "")}" : "";
                target += $"({item.ConditionPercentage:0}%{loss})";
            }
            string job = character.Info?.Job?.Prefab?.Identifier.Value ?? "?";
            var others = manager.Objectives
                .Where(o => o != current && o.Priority > 0)
                .OrderByDescending(o => o.Priority)
                .Take(3)
                .Select(o => $"{Describe(o)}={o.Priority:0.#}")
                .ToList();
            DebugConsole.NewMessage(
                $"[CWP 追蹤] {character.Name}[{job}]：{Describe(current)}{target} p={current?.Priority ?? 0:0.#}｜其次：{(others.Any() ? string.Join(", ", others) : "無")}",
                Microsoft.Xna.Framework.Color.LightGray);
        }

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
                var owners = info?.Owners.Where(o => o != CrewWorkPrioritiesPlugin.HarmonyId).ToList();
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
            sb.AppendLine($"<Armory> enabled={Armory.Settings.Enabled} mincombat={Armory.Settings.MinCombat:0} returnafter={Armory.Settings.ReturnAfter:0} returnpriority={Armory.Settings.ReturnPriority:0}｜自訂對應 {Armory.Settings.WeaponRules.Count} 條");
            sb.AppendLine($"有武器元件的物品 {all.Count} 個，會配發 {armed} 個。彈藥來源：需求=武器自己宣告的裝填需求、推測=從彈匣槽推測（已排除手電筒/瞄具）、設定=<Weapon ammo>");
            sb.AppendLine("辨識錯誤時在 priorities.xml 的 <Armory> 裡加 <Weapon items=\"id\" ammo=\"...\" score=\"...\" exclude=\"true\"/>");
            foreach (var group in all.GroupBy(w => w.Prefab.ContentPackage?.Name ?? "?").OrderBy(g => g.Key))
            {
                sb.AppendLine($"[{group.Key}]");
                foreach (var w in group.OrderByDescending(w => w.IsWeapon).ThenByDescending(w => w.Score).ThenBy(w => w.Prefab.Identifier.Value))
                {
                    string state = w.IsWeapon ? $"配發 分數={w.Score:0}" : $"排除({w.Excluded})";
                    string ammo = w.Ammo.Length == 0 ? "無" : $"{string.Join(",", w.Ammo)}({w.AmmoSource})";
                    sb.AppendLine($"    {w.Prefab.Identifier,-28} {state,-16} {(w.Ranged ? "遠程" : "近戰")} 戰鬥值={w.Combat:0} 彈藥={ammo} 名稱={w.Prefab.Name.Value}");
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

                string path = Path.Combine(Config.ModDir, "catalog.txt");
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
