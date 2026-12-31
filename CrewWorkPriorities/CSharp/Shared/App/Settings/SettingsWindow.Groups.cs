#if CLIENT
// 2.27: filter a tab without changing the wire schema, the search scope or pending edits.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Window-local filters. Only build editors for the chosen section on large tabs.</summary>
    internal static partial class SettingsWindow
    {
        /// <summary>A presentation group, not a new XML element.</summary>
        private const string CargoGroup = "$cargo";

        /// <summary>Per-tab choices are forgotten on close. Search always spans all tabs and types.</summary>
        private static readonly Dictionary<SettingTab, string> categories = new Dictionary<SettingTab, string>();

        /// <summary>Tabs showing just on/off settings.</summary>
        private static readonly HashSet<SettingTab> switchesOnly = new HashSet<SettingTab>();

        /// <summary>Tabs showing wrapped explanations under each control.</summary>
        private static readonly HashSet<SettingTab> explanations = new HashSet<SettingTab>();

        /// <summary>Keep unrelated storage settings in their original section.</summary>
        private static string Category(SettingRow row) =>
            row.Key == "storage.suitsoncargo" || row.Key == "storage.ammooncargo" || row.Key == "storage.cargoprompt"
                ? CargoGroup : row.Section ?? "";

        /// <summary>Use the same name on the filter, header and search results.</summary>
        private static string CategoryName(string name) =>
            name == CargoGroup ? Text("cwpmenu.group.cargo", "運貨與貨架") : SectionName(name);

        /// <summary>Settings to show in one tab. Null selects all sections, an empty name selects root settings.</summary>
        private static List<SettingRow> FilterTab(GUIListBox list, SettingTab tab, List<SettingRow> rows)
        {
            if (rows.Count == 0 || tab == SettingTab.Mods) { return rows; }
            var names = rows.OrderBy(r => Category(r) == CargoGroup ? 0 : 1).ThenBy(r => r.Order).Select(Category).Distinct().ToList();
            categories.TryGetValue(tab, out string name);
            if (!names.Contains(name)) { name = null; categories.Remove(tab); }
            var line = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0f), list.Content.RectTransform) { MinSize = new Point(0, RowHeight) },
                isHorizontal: true, childAnchor: Anchor.CenterLeft) { RelativeSpacing = 0.01f };
            var drop = new GUIDropDown(new RectTransform(new Vector2(0.44f, 0.95f), line.RectTransform), elementCount: Math.Min(names.Count + 1, 8));
            drop.AddItem(Text("cwpmenu.group.all", "全部分類"), -1);
            for (int i = 0; i < names.Count; i++) { drop.AddItem(CategoryName(names[i]), i); }
            drop.Select(names.IndexOf(name) + 1);
            drop.OnSelected = (c, o) => Guard("設定分類", () =>
            {
                if (!(o is int at)) { return; }
                if (at < 0) { categories.Remove(tab); }
                else { categories[tab] = names[at]; }
                RefreshFilter(list);
            });
            FilterButton(line, list, tab, switchesOnly, Text("cwpmenu.group.switches", "只看開關"));
            FilterButton(line, list, tab, explanations, Text("cwpmenu.group.details", "顯示說明"));
            bool only = switchesOnly.Contains(tab);
            return rows.Where(r => (name == null || Category(r) == name) && (!only || r.Type == SettingType.Bool)).ToList();
        }

        /// <summary>A view option, available even to players without permission to change settings.</summary>
        private static void FilterButton(GUILayoutGroup line, GUIListBox list, SettingTab tab, HashSet<SettingTab> selection, string label)
        {
            var button = new GUIButton(new RectTransform(new Vector2(0.265f, 0.95f), line.RectTransform), label, style: "GUIButtonSmall")
            {
                Selected = selection.Contains(tab),
                OnClicked = (b, o) => Guard("篩選設定", () =>
                {
                    if (!selection.Add(tab)) { selection.Remove(tab); }
                    RefreshFilter(list);
                }),
            };
            button.TextBlock.AutoScaleHorizontal = true;
        }

        /// <summary>Only the selected tab needs rebuilding. Do not carry an old scroll offset into the shorter list.</summary>
        private static void RefreshFilter(GUIListBox list)
        {
            list.BarScroll = 0f;
            list.UserData = null;
            Refill();
        }

        /// <summary>
        /// Explain the server's saved prerequisites next to the control. Players can stage both switches in any order.
        /// A missing row on an older server says nothing. This deliberately does not predict round-only or safety gates.
        /// </summary>
        private static void ExplainRequirements(GUIListBox list, SettingRow row)
        {
            bool cargo = row.Key == "storage.cargoprompt";
            if (!cargo && row.Key != "speech.approach") { return; }
            var missing = new List<string>();
            foreach (var parent in snapshot.Rows)
            {
                bool blocked;
                switch (parent.Key)
                {
                    case "enabled": blocked = Parse(parent.Value) == 0f; break;
                    case "board.mode": blocked = !string.Equals(parent.Value, "on", StringComparison.OrdinalIgnoreCase); break;
                    case "board.kinds":
                    case "board.shadow":
                        if (parent.Value == null) { continue; }
                        bool listed = parent.Value.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries)
                            .Contains(WorkKinds.Id(WorkKind.Job), StringComparer.OrdinalIgnoreCase);
                        blocked = parent.Key == "board.kinds" ? !listed : listed;
                        break;
                    case "speech.enabled": blocked = !cargo && Parse(parent.Value) == 0f; break;
                    case "storage.enabled":
                    case "storage.reshelve":
                    case "homefixes.requests":
                    case "boardfixes.jobswave2": blocked = cargo && Parse(parent.Value) == 0f; break;
                    default: continue;
                }
                if (blocked) { missing.Add(TabName(parent.Tab) + " › " + LabelOf(parent) + " (" + parent.Key + ")"); }
            }
            if (missing.Count == 0) { return; }
            AddNote(list, Text("cwpmenu.group.blocked", "目前設定會阻擋這項功能。請檢查 [items]。", ("items", string.Join(" / ", missing))));
        }

        /// <summary>The words in the active language, shared by the tooltip, search and wrapped description.</summary>
        private static string DescriptionOf(SettingRow row) =>
            Text(LabelKeyOf(row) + ".desc", Languages.IsSource(Languages.Here) ? row.Words ?? "" : "");
    }
}
#endif
