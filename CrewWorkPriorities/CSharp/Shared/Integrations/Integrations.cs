// 2.22.2 (SPEC-2.22.2-ADDENDUM §24), 2.27.0 (M20): one module for the player's mods. The snapshot of the enabled packages and the
// table of the mods CWP knows are in Foundation (Mods.cs, IntegrationData.cs, Domain/Mods/ModTable.cs); here is what is done with a
// found one: its capabilities, its adapter's code, its switch, the lines about it. How the other mods are covered, and the page "Your
// mods" of the settings window: Integrations.Cover.cs.
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The player's mods at work: at every round start the mods are looked for, the facts of the enabled ones declared (each unless
    /// its switch says "off"), and one detail line each written ("[CWP 整合] …") when something changed. A mod that isn't there costs nothing
    /// and says nothing. The first round of a session also says what is known to go wrong with one that is.
    /// </summary>
    internal static partial class Integrations
    {
        /// <summary>The mods that need code of ours, by their row's key. The others are data only.</summary>
        private static readonly Dictionary<string, Func<ModRow, CodeAdapter>> Code = new Dictionary<string, Func<ModRow, CodeAdapter>>(StringComparer.Ordinal)
        {
            ["neurotrauma"] = r => new NeurotraumaAdapter(r),
            ["crewinitiative"] = r => new ExpeditionAdapter(r),
            ["enhancedarmaments"] = r => new EnhancedArmaments(r),
            ["haloweapons"] = r => new HaloWeapons(r),
            ["homeandharbor"] = r => new HomeAndHarbor(r),
        };

        /// <summary>The adapters of the mods found at the last load.</summary>
        private static readonly List<CodeAdapter> adapters = new List<CodeAdapter>();
        /// <summary>The lines printed last (printed again only when they change).</summary>
        private static string printed = "";
        /// <summary>&lt;Facts neighbours&gt;, and that the known problems were said this session.</summary>
        private static bool neighbours = true, problemsSaid;

        /// <summary>The module: the switches and the player's facts with the settings (before the weapon rules, which ask them), the mods at each round start.</summary>
        internal static Module Register()
        {
            CompatReport.Extra = CompatLines;
            SettingsService.ModsNow = Page;
            return new Module("整合")
            {
                Reset = Load,
                Sections = new[]
                {
                    new SettingsSection("Integrations", ReadSwitches) { BeforeCatalog = true, Tab = SettingTab.Mods },
                    new SettingsSection("Facts", ReadFacts) { BeforeCatalog = true, Tab = SettingTab.Mods },
                },
            };
        }

        /// <summary>One switch per mod CWP does something for: "auto" (its features are there while the mod is) or "off".</summary>
        private static void ReadSwitches(SectionReader r)
        {
            foreach (var row in Mods.Rows.Where(row => row.HasSwitch)) { row.Off = r.Choice(row.Key, "auto", "auto", "off") == "off"; }
            r.RetireQuiet(Fixes.RetiredIn("Integrations"));
        }

        private static void ReadFacts(SectionReader r)
        {
            neighbours = r.Bool("neighbours", true);
            PlayerFacts.Read(r.Bool("player", true), r.Warnings);
        }

        /// <summary>
        /// 2.22.2 review (consistency-4): the facts declared again mid-round, after a settings reload (the switches are read when the
        /// facts are declared, so a fact of a switched-off mod stayed until the next round).
        /// </summary>
        internal static void Redeclare()
        {
            try { Load(); }
            catch (Exception e) { ModLog.Error("整合", e); }
        }

        /// <summary>Looks for the mods, declares what the found ones bring, and prints their lines when they changed.</summary>
        private static void Load()
        {
            Mods.Take();
            Facts.ClearAll();
            // The bans of a pack that is read now, or no longer.
            ItemBans.Reset();
            adapters.Clear();
            var lines = new List<string>();
            foreach (var row in Mods.Rows)
            {
                int can = Capable(row);
                if (row.Found == null) { continue; }
                var code = Code.TryGetValue(row.Key, out var make) ? make(row) : null;
                if (code != null) { adapters.Add(code); }
                if (row.Neighbour) { continue; }
                lines.Add(LineOf(row, code, can));
            }
            PlayerFacts.DeclareRoles();
            if (PlayerFacts.Line() is string mine) { lines.Add(mine); }
            string text = string.Join("\n", lines);
            if (text == printed) { return; }
            printed = text;
            foreach (var line in lines) { Log.Detail(LogArea.Safety, line, Color.LightGreen); }
        }

        /// <summary>
        /// Declares the capabilities the row's mod brings, when all it needs is there, whatever its switch says (2.22.10, D-10.11: the
        /// medical code works by what the loaded program really does to people); how many.
        /// </summary>
        private static int Capable(ModRow row)
        {
            var can = row.Gives.Select(CapabilityOf).Where(c => c.HasValue).ToList();
            if (can.Count == 0 || !Mods.Works(row)) { return 0; }
            foreach (var c in can) { Capabilities.Declare(c.Value); }
            return can.Count;
        }

        private static Capability? CapabilityOf(string word) => Enum.TryParse(word, true, out Capability c) ? c : null;

        /// <summary>One found mod: its facts declared (always the core, the rest unless it is switched off), and its line.</summary>
        private static string LineOf(ModRow row, CodeAdapter code, int can)
        {
            var mod = row.Found;
            string id = mod.Id.Length > 0 ? mod.Id : mod.Dlc;
            string head = $"[CWP 整合] {mod.Name} {mod.Version}{(id.Length > 0 ? $"（{id}）" : "")}";
            if (!row.HasSwitch) { return head + "：只認出，不需要特別處理"; }
            var facts = new Facts();
            int fixes = 0, open = 0;
            try
            {
                code?.DeclareCore();
                if (row.On) { code?.Declare(facts); }
                foreach (var fix in code?.Fixes() ?? Enumerable.Empty<ContentFix>())
                {
                    if (fix.Apply == null) { open++; } else { fixes++; }
                }
            }
            catch (Exception e) { ModLog.Error($"整合 {row.Key}", e); }
            var parts = new List<string>();
            if (can > 0) { parts.Add($"能力 {can}"); }
            if (row.On && row.Does("sonarpings")) { parts.Add($"聲納脈衝效果 {row.PingEffects.Length}"); }
            if (row.Does("medicine")) { parts.Add(row.On || row.Keeps ? "醫療包" : "不能用在人身上的東西"); }
            parts.AddRange(FactWords(facts));
            if (fixes > 0) { parts.Add($"修正 {fixes}"); }
            if (open > 0) { parts.Add($"未修 {open}（見 cwp_compat）"); }
            return head + (row.On ? "：" : "：你關掉了（<Integrations>），照留：") + (parts.Count > 0 ? string.Join("、", parts) : "沒有");
        }

        /// <summary>The declared facts in words ("只對自己用 1、物品角色 23").</summary>
        private static IEnumerable<string> FactWords(Facts f)
        {
            if (f.Assignments) { yield return "外部派工讓權"; }
            if (f.Treatments > 0) { yield return $"用藥修正 {f.Treatments}"; }
            if (f.Roles > 0) { yield return $"物品角色 {f.Roles}"; }
            if (f.Emitters > 0) { yield return $"危險源 {f.Emitters}"; }
            if (f.Aliases > 0) { yield return $"傷勢別名 {f.Aliases}"; }
            if (f.Home > 0) { yield return $"母港事實 {f.Home}"; }
        }

        /// <summary>For cwp_compat: the enabled mods' adapter fixes and "未修" entries (§24.4), and the declared facts.</summary>
        internal static string CompatLines()
        {
            var lines = new List<string> { "[CWP 整合] 修正與未修：" };
            foreach (var code in adapters)
            {
                foreach (var fix in code.Fixes())
                {
                    string state = fix.Apply == null ? "未修" : Mods.Of(code.Key)?.On == true ? $"已修 {fix.Applied} 次" : "關閉";
                    lines.Add($"  {code.Key}｜{fix.Id}｜{state}｜{fix.Reason}（開關 <Integrations {code.Key}>）");
                }
            }
            if (Mods.Rows.Any(r => r.On && r.Does("reservations")))
            {
                lines.Add(Facts.HasAssignments ? "  外部派工讓權已連接" : "  未連接外部派工介面，仍可能重複派工");
            }
            if (lines.Count == 1) { lines.Add("  沒有"); }
            lines.Add($"  已宣告：用藥修正 {TreatmentFacts.Count}、物品角色 {ItemRoles.Count}、危險源 {HazardEmitters.Count}、傷勢別名 {AfflictionAliases.Count}、能力 {Capabilities.Count}");
            return string.Join("\n", lines);
        }

        /// <summary>The first round of a session: how the player's mods are covered, and what is known to go wrong with one of them.</summary>
        internal static void RoundStarted()
        {
            PlayerFacts.MakeFolder();
            if (problemsSaid || !Config.IsAuthority) { return; }
            problemsSaid = true;
            Log.Detail(LogArea.Safety, "[CWP 整合] " + Summary(), Color.LightBlue);
            if (!neighbours) { return; }
            foreach (var row in Mods.Rows)
            {
                foreach (var problem in ModTable.ProblemsOf(row))
                {
                    string text = Lines.Get(problem.Line, "", ("mod", row.Found.Name));
                    Log.Key(LogArea.Safety, "[CWP 相容] " + text, Color.Orange);
                    // Two programs that give the same bots their orders: the host should know before he wonders.
                    if (problem.Line == SameBots) { ModList.TellManagers("[CWP] " + text); }
                }
            }
        }

        /// <summary>The line about a mod that commands the same bots.</summary>
        private const string SameBots = "mods.crewai";
    }
}
