#if CLIENT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The page "Your mods" (2.27.0, M20): the mods CWP knows that are enabled where CWP decides, each with its version, what CWP does
    /// with it, its switch and what is known to go wrong; the others as counts. And the greyed settings: what a missing mod would bring.
    /// The machine that decides tells which mods it found; the words about them are this game's own, by the mod's key.
    /// </summary>
    internal static partial class SettingsWindow
    {
        /// <summary>The settings element of the mods' switches.</summary>
        private const string SwitchSection = "Integrations";

        /// <summary>The page: whose list it is, the found mods, the others, and the rest of the tab's settings.</summary>
        private static void AddMods(GUIListBox list, List<SettingRow> rows)
        {
            var page = snapshot.Mods;
            if (GameMain.NetworkMember != null)
            {
                AddNote(list, Text("cwpmenu.mods.server", "這是伺服器找到的模組：船員由伺服器指揮，只有那邊有的才算。下面的說明是你這邊的 CWP 寫的。"));
            }
            var others = rows.Where(r => r.Section != SwitchSection).ToList();
            if (page == null)
            {
                AddNote(list, Text("cwpmenu.mods.untold", "伺服器沒有說它有哪些模組。"));
                AddSections(list, rows);
                return;
            }
            if (page.Found.Count == 0) { AddNote(list, Text("cwpmenu.mods.none", "沒有啟用 CWP 特別認得的模組。")); }
            foreach (var mod in page.Found) { AddMod(list, mod, rows.FirstOrDefault(r => r.Section == SwitchSection && r.Attr == mod.Key)); }
            AddHeader(list, Text("cwpmenu.mods.others", "其他模組"));
            string N(int n) => n.ToString(CultureInfo.InvariantCulture);
            AddNote(list, Text("cwpmenu.mods.counts", "不用特別設定：[content] 個照物品、職業和生物的功能認，[places] 個是船和地點（每回合讀格局），[looks] 個只改畫面、聲音或介面；[programs] 個只有自己的程式，CWP 讀不到它做什麼。明細在主控台打 cwp_mods。",
                ("content", N(page.Content)), ("places", N(page.Places)), ("looks", N(page.Looks)), ("programs", N(page.Programs))));
            var absent = Mods.Rows.Where(r => r.HasSwitch && page.Found.All(m => m.Key != r.Key)).Select(r => r.Name).ToList();
            if (absent.Count > 0) { AddNote(list, Text("cwpmenu.mods.absent", "CWP 也認得，但沒有啟用：[mods]", ("mods", string.Join(", ", absent)))); }
            AddSections(list, others);
        }

        /// <summary>One mod: its name and version, what CWP does with it, its switch, and what to know about it.</summary>
        private static void AddMod(GUIListBox list, ModLine mod, SettingRow row)
        {
            AddHeader(list, mod.Name + "　" + mod.Version);
            if (row != null) { AddNote(list, Text(LabelKeyOf(row) + ".desc", "")); }
            else if (mod.Problems.Length == 0) { AddNote(list, Text("cwpmenu.mods.only", "CWP 認得它，不需要特別處理。")); }
            if (mod.Tested.Length > 0) { AddNote(list, Text("cwpmenu.mods.newer", "CWP 的資料是照 [version] 版寫的，你的比較新：有不對的地方請告訴我們。", ("version", mod.Tested))); }
            foreach (string problem in mod.Problems)
            {
                AddNote(list, Lines.GetIn(Languages.Here, problem, Lines.GetIn(Languages.English, problem, ""), ("mod", mod.Name)));
                if (list.Content.Children.LastOrDefault() is GUITextBlock said) { said.OverrideTextColor(GUIStyle.Orange); }
            }
            if (row != null) { AddRow(list, row, MayEdit); }
        }

        /// <summary>Why a setting has no effect now: the mod it needs isn't there ("needs Neurotrauma"); null when it has one.</summary>
        private static string Lacks(SettingRow row)
        {
            var page = snapshot?.Mods;
            if (page == null) { return null; }
            if (row.Section == SwitchSection) { return page.Found.Any(m => m.Key == row.Attr) ? null : Text("cwpmenu.mods.off", "這個模組沒有啟用"); }
            if (Schema.ByKey(row.Key)?.Needs is not Capability need || page.Can.Contains(need.ToString(), StringComparer.OrdinalIgnoreCase)) { return null; }
            string who = string.Join(" / ", Mods.Rows.Where(r => r.Does(need.ToString())).Select(r => r.Name));
            return Text("cwpmenu.needs", "需要 [mod]", ("mod", who));
        }
    }
}
#endif
