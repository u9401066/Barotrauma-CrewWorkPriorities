#if CLIENT
// 2.22.3 K1 (SPEC-2.22.3 §3.2 "Rows"): a tab's list and the search list. Rows are grouped by section under a header
// (cwp.section.<section>, the section's name when missing) and ordered by SettingInfo.Order; one row is the label
// (cwp.setting.<key> → the schema's words → the key), the editor by type, the applies note and the reset button, with the
// description as tooltip. The label is orange when the value in force differs from the shipped one, green while an edit of it
// waits for 套用. Read only: every editor is disabled. Whole file client only (lint R28).
// Ref R24: GUITickBox (Selected, OnSelected), GUINumberInput (Min/Max, ValueStep, DecimalsToDisplay, OnValueChanged: it also
// fires when the value is set by code, hence the suppress flag), GUIDropDown (AddItem, Select, OnSelected), GUITextBox
// (OnDeselected, OnEnterPressed), GUIListBox (Content; children that can't be focused are not selected; hidden ones are left
// out of the layout). Ref R29: TextManager.cs Get (through SettingsWindow.Text).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The settings window's rows (2.22.3 §3.2): a tab's list, the search results and one row per setting.</summary>
    internal static partial class SettingsWindow
    {
        /// <summary>At most this many rows are shown for one search (the rest are counted).</summary>
        private const int SearchCap = 80;

        /// <summary>The setting elements the window can't edit (lists of elements, not attributes; §1.2).</summary>
        private const string ElementsList = "Profile, Job, Character, Default, Fallback, ManualOnly, Weapon";

        /// <summary>2.23.0 K5: what the choices on the Choices tab cost, in plain words.</summary>
        private const string ChoicesNote = "這一頁的事要你決定，出廠值都和以前一樣。採購：花的是打 !買 的人自己的錢，不夠才用船隊帳戶，每次都會先問。" +
            "開刀：先問比較安心，但沒回答就不開，傷勢可能惡化。接線：省你的時間，但線是直直拉過去的，而且只接完全沒有線的裝置。";

        /// <summary>One built row: its setting, its label and its reset button (recoloured after an edit), the list it is in.</summary>
        private sealed class RowView
        {
            /// <summary>The setting.</summary>
            public SettingRow Row;
            /// <summary>The label.</summary>
            public GUITextBlock Label;
            /// <summary>The reset button.</summary>
            public GUIButton Reset;
            /// <summary>The list the row is in.</summary>
            public GUIListBox Owner;
            /// <summary>It has no effect now: greyed, nothing to change.</summary>
            public bool Lacks;
        }

        /// <summary>The height of one row (scaled with the UI).</summary>
        private static int RowHeight => GUI.IntScale(30);

        /// <summary>A new, empty list in the content frame (hidden rows are left out of its layout).</summary>
        private static GUIListBox NewList() =>
            new GUIListBox(new RectTransform(new Vector2(0.98f, 0.97f), content.RectTransform, Anchor.Center)) { UserData = generation };

        /// <summary>Builds a tab's list: its rows by section; the overview adds the presets, the board the note about elements.</summary>
        private static GUIListBox BuildList(SettingTab tab)
        {
            var list = NewList();
            if (snapshot == null)
            {
                AddNote(list, Notice().Item1);
                return list;
            }
            if (tab == SettingTab.Advanced) { AddNote(list, Text("cwpmenu.advanced.note", "這裡可調整主機維護選項。關閉個別還原開關，該項功能就會沿用舊版做法。")); }
            var rows = (snapshot.Rows ?? Array.Empty<SettingRow>()).Where(r => r.Tab == tab).ToList();
            rows = FilterTab(list, tab, rows);
            // 2.25.0: what the cabinet at hand is for (not while the server has it switched off).
            if (tab == SettingTab.Logistics && rows.Exists(r => r.Key == "stockfixes.assign" && Parse(r.Value) == 1f)) { AddCabinet(list); }
            if (tab == SettingTab.Mods) { AddMods(list, rows); }
            else { AddSections(list, rows); }
            if (tab == SettingTab.Choices) { AddNote(list, Text("cwpmenu.choices.note", ChoicesNote)); }
            if (tab == SettingTab.Overview) { BuildOverview(list); }
            else if (rows.Count == 0) { AddNote(list, Text("cwpmenu.empty", "這一頁沒有設定。")); }
            if (tab == SettingTab.Board) { AddNote(list, ElementsList + PhraseTexts.Tidy("：", Languages.Here) + " " + Text("cwpmenu.elements", "這一類要在 settings.xml 編輯")); }
            return list;
        }

        /// <summary>Builds the search results: the rows of every tab whose key, label or words (any language) contain the text.</summary>
        private static GUIListBox BuildSearch(string q)
        {
            var list = NewList();
            if (snapshot == null)
            {
                AddNote(list, Notice().Item1);
                return list;
            }
            var found = (snapshot.Rows ?? Array.Empty<SettingRow>()).Where(r => Matches(r, q)).ToList();
            AddSections(list, found.Take(SearchCap).ToList(), withTab: true);
            if (found.Count == 0) { AddNote(list, Text("cwpmenu.nomatch", "沒有符合的設定。")); }
            else if (found.Count > SearchCap) { AddNote(list, Text("cwpmenu.more", "還有 [n] 項，請把搜尋字縮短範圍。", ("n", (found.Count - SearchCap).ToString(CultureInfo.InvariantCulture)))); }
            return list;
        }

        /// <summary>The rows grouped by section (sections in the order of their first setting) under their headers.</summary>
        private static void AddSections(GUIListBox list, List<SettingRow> rows, bool withTab = false)
        {
            bool mayEdit = MayEdit;
            foreach (var group in rows.GroupBy(r => (r.Tab, Group: Category(r)))
                .OrderBy(g => withTab ? (int)g.Key.Tab : 0).ThenBy(g => g.Key.Group == CargoGroup ? 0 : 1).ThenBy(g => g.Min(r => r.Order)))
            {
                var first = group.First();
                string header = CategoryName(group.Key.Group);
                AddHeader(list, withTab ? TabName(first.Tab) + "　›　" + header : header);
                foreach (var row in group.OrderBy(r => r.Order))
                {
                    AddRow(list, row, mayEdit);
                    ExplainRequirements(list, row);
                    if (withTab || group.Key.Group == CargoGroup || explanations.Contains(row.Tab)) { AddNote(list, DescriptionOf(row)); }
                }
            }
        }

        /// <summary>A section's name: cwp.section.&lt;section&gt;, else the element's name; the root element's own name.</summary>
        private static string SectionName(string section) => string.IsNullOrEmpty(section)
            ? Text("cwpmenu.section.root", "基本設定")
            : Text("cwp.section." + section.ToLowerInvariant(), section);

        /// <summary>A section header (cannot be selected).</summary>
        private static void AddHeader(GUIListBox list, string text) =>
            new GUITextBlock(new RectTransform(new Vector2(1f, 0f), list.Content.RectTransform) { MinSize = new Point(0, (int)(RowHeight * 1.3f)) }, text,
                font: GUIStyle.SubHeadingFont, textAlignment: Alignment.BottomLeft) { CanBeFocused = false };

        /// <summary>A note line in a list (wrapped, cannot be selected).</summary>
        private static void AddNote(GUIListBox list, string text)
        {
            if (string.IsNullOrEmpty(text)) { return; }
            var block = new GUITextBlock(new RectTransform(new Vector2(1f, 0f), list.Content.RectTransform) { MinSize = new Point(0, RowHeight) }, text,
                textColor: GUIStyle.TextColorDim, font: GUIStyle.SmallFont, wrap: true) { CanBeFocused = false };
            block.CalculateHeightFromText(padding: GUI.IntScale(6));
        }

        /// <summary>One row: label, editor by type, applies note and reset button (§3.2 table); disabled when read only.</summary>
        private static void AddRow(GUIListBox list, SettingRow row, bool mayEdit)
        {
            var line = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0f), list.Content.RectTransform) { MinSize = new Point(0, RowHeight) },
                isHorizontal: true, childAnchor: Anchor.CenterLeft) { RelativeSpacing = 0.01f };
            var view = new RowView { Row = row, Owner = list };
            string lacks = Lacks(row);
            view.Lacks = lacks != null;
            view.Label = new GUITextBlock(new RectTransform(new Vector2(0.46f, 1f), line.RectTransform), LabelOf(row), font: GUIStyle.SmallFont)
            {
                ToolTip = TipOf(row),
                AutoScaleHorizontal = true,
            };
            suppress = true;
            try { AddEditor(line, view, mayEdit && !view.Lacks); }
            finally { suppress = false; }
            string applies = lacks ?? (row.Applies == SettingApplies.NextRound ? Text("cwpmenu.nextround", "下一回合生效")
                : row.Applies == SettingApplies.NextLaunch ? Text("cwpmenu.nextlaunch", "重開遊戲生效") : "");
            new GUITextBlock(new RectTransform(new Vector2(0.12f, 1f), line.RectTransform), applies, textColor: GUIStyle.TextColorDim, font: GUIStyle.SmallFont)
            {
                AutoScaleHorizontal = true,
                CanBeFocused = false,
            };
            view.Reset = new GUIButton(new RectTransform(new Vector2(0.05f, 0.9f), line.RectTransform, scaleBasis: ScaleBasis.BothHeight), style: "GUIButtonRefresh")
            {
                ToolTip = Text("cwpmenu.resetone", "改回出廠值（按「套用」後生效）"),
                OnClicked = (b, o) => Guard("單項重設", () => ResetOne(view)),
            };
            Recolor(view);
        }

        /// <summary>The editor of a row by its type (§3.2 table), filled with the pending value if any, else the value in force.</summary>
        private static void AddEditor(GUILayoutGroup line, RowView view, bool mayEdit)
        {
            var row = view.Row;
            string value = Current(row);
            var rect = new RectTransform(new Vector2(0.33f, 0.9f), line.RectTransform);
            switch (row.Type)
            {
                case SettingType.Bool:
                    var tick = new GUITickBox(rect, "") { Selected = Parse(value) == 1f, Enabled = mayEdit };
                    tick.OnSelected = t => Guard("修改設定", () => Stage(view, t.Selected ? "true" : "false"));
                    break;
                case SettingType.Float:
                case SettingType.Int:
                    AddNumber(rect, view, value, mayEdit);
                    break;
                case SettingType.Choice when row.Choices != null && row.Choices.Length > 0:
                    var drop = new GUIDropDown(rect, elementCount: Math.Min(row.Choices.Length, 8));
                    // A space in a choice value is "_" in its tag (an XML tag can't hold a space; K4's Labels files, settings_labels.py).
                    foreach (var c in row.Choices) { drop.AddItem(Text("cwp.choice." + c.Replace(' ', '_'), c), c); }
                    int at = Array.FindIndex(row.Choices, c => string.Equals(c, value, StringComparison.OrdinalIgnoreCase));
                    if (at >= 0) { drop.Select(at); }
                    else { drop.Text = value ?? ""; }
                    drop.Enabled = mayEdit;
                    drop.OnSelected = (c, o) => Guard("修改設定", () => Stage(view, o as string));
                    break;
                default:
                    string shown = row.Type == SettingType.Ids ? IdsShown(value) : value ?? "";
                    var box = new GUITextBox(rect, shown) { Enabled = mayEdit, OverflowClip = true, ToolTip = shown };
                    box.OnTextChanged += (b, t) => Guard("修改設定", () => Stage(view, t));
                    box.OnDeselected += (b, k) => Guard("修改設定", () => Stage(view, b.Text));
                    box.OnEnterPressed = (b, t) => Guard("修改設定", () => b.Deselect());
                    break;
            }
        }

        /// <summary>
        /// A number's editor: its bounds from the row (NaN: none), the step (max − min) / 100 rounded to 1-2-5 (1 when
        /// unbounded), as many decimals as the step or the value needs (at most 4).
        /// </summary>
        private static void AddNumber(RectTransform rect, RowView view, string value, bool mayEdit)
        {
            var row = view.Row;
            bool whole = row.Type == SettingType.Int;
            float step = Step(row.Min, row.Max);
            float v = Parse(value);
            if (float.IsNaN(v)) { v = Parse(row.Shipped); }
            if (float.IsNaN(v)) { v = float.IsNaN(row.Min) ? 0f : row.Min; }
            // 2.22.3 review (experience-7): a count or seconds stored as a float (Fixes numbers: whole bounds 3 or more apart and
            // a whole shipped value, as boardhands 1–4) steps by whole numbers; a typed fraction is still shown.
            bool counts = !whole && IsWhole(row.Min) && IsWhole(row.Max) && IsWhole(Parse(row.Shipped)) && row.Max - row.Min >= 3f;
            if (counts) { step = Math.Max(1f, step); }
            int decimals = whole ? 0 : Math.Max(DecimalsOf(step), DecimalsOf(v));
            var input = new GUINumberInput(rect, whole ? NumberType.Int : NumberType.Float) { ValueStep = whole ? Math.Max(1f, (float)Math.Round(step)) : step };
            if (whole)
            {
                input.IntValue = (int)Math.Round(v);
                if (!float.IsNaN(row.Min)) { input.MinValueInt = (int)Math.Ceiling(row.Min); }
                if (!float.IsNaN(row.Max)) { input.MaxValueInt = (int)Math.Floor(row.Max); }
            }
            else
            {
                input.DecimalsToDisplay = decimals;
                input.FloatValue = v;
                if (!float.IsNaN(row.Min)) { input.MinValueFloat = row.Min; }
                if (!float.IsNaN(row.Max)) { input.MaxValueFloat = row.Max; }
            }
            input.Enabled = mayEdit;
            input.OnValueChanged += n => Guard("修改設定", () => Stage(view, NumberOf(row, whole ? n.IntValue : n.FloatValue, decimals)));
        }

        /// <summary>The step of a number's editor: the range / 100 rounded to 1, 2 or 5 times a power of ten; 1 when unbounded.</summary>
        private static float Step(float min, float max)
        {
            if (float.IsNaN(min) || float.IsNaN(max) || max <= min) { return 1f; }
            double raw = (max - min) / 100.0;
            double power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double m = raw / power;
            return (float)((m < 1.5 ? 1 : m < 3.5 ? 2 : m < 7.5 ? 5 : 10) * power);
        }

        /// <summary>A bound or value that is a whole number (NaN: no).</summary>
        private static bool IsWhole(float f) => !float.IsNaN(f) && !float.IsInfinity(f) && Math.Abs(f - Math.Round(f)) < 0.0001;

        /// <summary>The decimals a number needs to be shown exactly (0 to 4).</summary>
        private static int DecimalsOf(float f)
        {
            for (int d = 0; d < 4; d++)
            {
                if (Math.Abs(f - Math.Round(f, d)) < 0.00005) { return d; }
            }
            return 4;
        }

        /// <summary>A number as written in the file: within the row's bounds, rounded to the shown decimals, invariant.</summary>
        private static string NumberOf(SettingRow row, float v, int decimals)
        {
            if (!float.IsNaN(row.Min)) { v = Math.Max(v, row.Min); }
            if (!float.IsNaN(row.Max)) { v = Math.Min(v, row.Max); }
            if (row.Type == SettingType.Int) { return ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture); }
            return ((float)Math.Round(v, decimals)).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// An edit of a row: kept as pending unless it equals the value in force (then the pending edit goes); the row is
        /// recoloured and the list counts as current.
        /// </summary>
        private static void Stage(RowView view, string value)
        {
            if (suppress || frame == null || value == null || !MayEdit) { return; }
            var row = view.Row;
            if (Same(row, value, row.Value)) { pending.Remove(row.Key); }
            else { pending[row.Key] = value; }
            generation++;
            view.Owner.UserData = generation;
            Recolor(view);
            RefreshChrome();
        }

        /// <summary>
        /// Ends typing in one of the window's text boxes (not the search box) before a button acts: its text becomes an edit
        /// (the box's OnDeselected), or with <paramref name="drop"/> is ignored. Vanilla's box ends itself on the next click
        /// elsewhere, in an order against the button's click that isn't fixed (Ref R24: GUITextBox.Deselect, Update).
        /// </summary>
        private static void EndTyping(bool drop)
        {
            if (frame == null || !(GUI.KeyboardDispatcher?.Subscriber is GUITextBox box) || box == search || !box.IsChildOf(frame)) { return; }
            bool was = suppress;
            suppress = drop || was;
            try { box.Deselect(); }
            finally { suppress = was; }
        }

        /// <summary>
        /// The row's reset button: an edit back to the shipped value is queued (or the pending edit dropped when the value in
        /// force is already the shipped one); the list is built again to show it.
        /// </summary>
        private static void ResetOne(RowView view)
        {
            if (frame == null || !MayEdit) { return; }
            var row = view.Row;
            if (!row.FromUser && Same(row, row.Value, row.Shipped)) { pending.Remove(row.Key); }
            else { pending[row.Key] = null; }
            generation++;
            Refill();
            RefreshChrome();
        }

        /// <summary>The label's colour (green: an edit waits; orange: the value in force differs from the shipped one) and the reset button's state.</summary>
        private static void Recolor(RowView view)
        {
            var row = view.Row;
            bool waiting = pending.ContainsKey(row.Key), overridden = !Same(row, row.Value, row.Shipped);
            view.Label.OverrideTextColor(waiting ? GUIStyle.Green : view.Lacks ? GUIStyle.TextColorDim : overridden ? GUIStyle.Orange : GUIStyle.TextColorNormal);
            view.Reset.Enabled = MayEdit && !view.Lacks && (waiting || overridden || row.FromUser);
        }

        /// <summary>The value an editor shows: the pending edit (null: the shipped value), else the value in force.</summary>
        private static string Current(SettingRow row) => pending.TryGetValue(row.Key, out string v) ? v ?? row.Shipped : row.Value;

        /// <summary>Two values of a row are the same setting: booleans and numbers by value, lists by their words, text trimmed.</summary>
        private static bool Same(SettingRow row, string a, string b)
        {
            a = (a ?? "").Trim();
            b = (b ?? "").Trim();
            switch (row.Type)
            {
                case SettingType.Bool:
                case SettingType.Float:
                case SettingType.Int:
                    float x = Parse(a), y = Parse(b);
                    return float.IsNaN(x) || float.IsNaN(y) ? string.Equals(a, b, StringComparison.OrdinalIgnoreCase) : Math.Abs(x - y) < 0.0001f;
                case SettingType.Ids:
                    return string.Equals(IdsShown(a), IdsShown(b), StringComparison.OrdinalIgnoreCase);
                case SettingType.Choice:
                    return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
                default:
                    return string.Equals(a, b, StringComparison.Ordinal);
            }
        }

        /// <summary>A value as a number: true 1, false 0, a number invariant; NaN when it is neither.</summary>
        private static float Parse(string s)
        {
            s = (s ?? "").Trim();
            if (bool.TryParse(s, out bool b)) { return b ? 1f : 0f; }
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : float.NaN;
        }

        /// <summary>A list of words as the window shows it: comma separated.</summary>
        private static string IdsShown(string s) =>
            string.Join(", ", (s ?? "").Split(new[] { ',', ' ', '，', '、', ';' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>A row's label tag: cwp.setting.&lt;key&gt;, cwp.setting.root.&lt;attr&gt; for a root attribute (SettingInfo.LabelKey's rule).</summary>
        private static string LabelKeyOf(SettingRow row) =>
            string.IsNullOrEmpty(row.Section) ? "cwp.setting.root." + (row.Attr ?? row.Key ?? "").ToLowerInvariant() : "cwp.setting." + row.Key;

        /// <summary>A row's label: its tag, else the schema's words, else the key (§5 K1 task 4).</summary>
        private static string LabelOf(SettingRow row) =>
            (row.Attr == "enabled" && !string.IsNullOrEmpty(row.Section) ? SectionName(row.Section) + " · " : "")
            + Text(LabelKeyOf(row), string.IsNullOrEmpty(row.Words) || !Languages.IsSource(Languages.Here) ? row.Key : row.Words);

        /// <summary>A row's tooltip: its description (tag ".desc", else the words), then the key, the range and the shipped value.</summary>
        private static string TipOf(SettingRow row)
        {
            // The schema's own words are Traditional Chinese: a reader of another language gets the key and the range alone.
            string desc = DescriptionOf(row);
            string range = float.IsNaN(row.Min) && float.IsNaN(row.Max) ? ""
                : "　" + Text("cwpmenu.tip.range", "範圍 [min]–[max]", ("min", Bound(row.Min)), ("max", Bound(row.Max)));
            string choices = row.Choices == null || row.Choices.Length == 0 ? "" : "\n" + string.Join(", ", row.Choices);
            string line = row.Key + range + "　" + Text("cwpmenu.tip.shipped", "出廠值 [v]", ("v", row.Shipped ?? ""));
            return string.IsNullOrEmpty(desc) ? line + choices : desc + "\n" + line + choices;
        }

        /// <summary>A bound as the tooltip shows it ("…" for none).</summary>
        private static string Bound(float f) => float.IsNaN(f) ? "…" : f.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Search the key, section, category, local description, schema words and labels in each language CWP
        /// ships contain the text (case ignored).
        /// </summary>
        private static bool Matches(SettingRow row, string q)
        {
            bool In(string s) => !string.IsNullOrEmpty(s) && s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
            if (In(row.Key) || In(row.Section) || In(row.Words) || In(LabelOf(row))
                || In(CategoryName(Category(row))) || In(DescriptionOf(row))) { return true; }
            string tag = LabelKeyOf(row);
            foreach (var language in Languages.Offered.Select(e => e.Name))
            {
                if (In(Lookup(tag, language))) { return true; }
            }
            return false;
        }
    }
}
#endif
