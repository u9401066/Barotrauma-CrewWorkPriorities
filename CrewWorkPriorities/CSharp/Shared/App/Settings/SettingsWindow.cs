#if CLIENT
// 2.22.3 K1 (SPEC-2.22.3 §3.2, §5 K1 tasks 2-6): the settings window, a frame on the pause menu (it goes away with the menu
// on ESC, V5/V6: children of PauseMenu are drawn and updated with it). This part: the window's state, opening and closing,
// the header and the tab strip, a new snapshot and the texts. The rows are in SettingsWindow.Rows.cs, the footer, presets
// and writes in SettingsWindow.Footer.cs, the server's side of a multiplayer session in SettingsClient.cs. Whole file client
// only (lint R28). Nothing is built per frame: the window is built on open, a tab's list on its first showing (and again
// after the values changed), the search list when the search text changes; there is no Update override.
// Ref R22: GUI.cs PauseMenu, PauseMenuOpen, HandlePersistingElements. Ref R23: vanilla SettingsMenu.cs (a tab strip of
// buttons over one content frame whose pages are made visible one at a time; idea only). Ref R24: GUIFrame, GUILayoutGroup,
// GUIButton, GUITextBlock (AutoScaleAndNormalize), GUITextBox, GUIListBox, RectTransform. Ref R29: TextManager.cs Get;
// LocalizedString Loaded / UsingDefaultLanguageAsFallback (the same lookup as Crew/Speech/Lines.cs). Ref R33: GameSettings.cs
// CurrentConfig.Language (the game language of Language()).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The settings window (2.22.3 §3.2): header, tabs, rows by section and footer, over a snapshot of the settings; in
    /// single player straight from <see cref="SettingsService"/>, in multiplayer from the server through
    /// <see cref="SettingsClient"/>. Edits wait in a pending list until 套用; closing the window drops them.
    /// </summary>
    internal static partial class SettingsWindow
    {
        /// <summary>The name a single-player write gives the settings lines ("[CWP 設定] 設定視窗 改了 …").</summary>
        private const string Who = "設定視窗";

        /// <summary>The languages CWP ships its settings texts in (TextManager's language names).</summary>
        private static readonly string[] Shipped = { "English", "Traditional Chinese", "Simplified Chinese" };

        /// <summary>The window's frame (null: closed).</summary>
        private static GUIFrame frame;

        /// <summary>The pause menu the window was opened on (a new menu means the window is gone).</summary>
        private static GUIFrame owner;

        /// <summary>The header's lines: the title, the preset, the notice (read only, no answer…) and the last write's result.</summary>
        private static GUITextBlock title, presetLine, notice, result;

        /// <summary>The search box.</summary>
        private static GUITextBox search;

        /// <summary>The tab buttons.</summary>
        private static readonly Dictionary<SettingTab, GUIButton> tabButtons = new Dictionary<SettingTab, GUIButton>();

        /// <summary>The frame the tab lists and the search list are shown in.</summary>
        private static GUIFrame content;

        /// <summary>The built tab lists (each remembers in UserData the generation it shows).</summary>
        private static readonly Dictionary<SettingTab, GUIListBox> lists = new Dictionary<SettingTab, GUIListBox>();

        /// <summary>The search results (null: no search).</summary>
        private static GUIListBox searchList;

        /// <summary>The tab shown.</summary>
        private static SettingTab currentTab = SettingTab.Overview;

        /// <summary>The settings shown (null: none yet).</summary>
        private static SettingsSnapshot snapshot;

        /// <summary>Edits not yet applied, by key: the new value as written in the file, or null for "back to the shipped value".</summary>
        private static readonly Dictionary<string, string> pending = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Counts every change of the snapshot or of the pending edits: a list built for an older one is rebuilt when shown.</summary>
        private static int generation;

        /// <summary>The last write's line and whether it went through (null: no write yet).</summary>
        private static string lastLine;

        /// <summary>The last write went through.</summary>
        private static bool lastOk;

        /// <summary>Multiplayer: the server didn't answer within the wait (SettingsClient).</summary>
        private static bool timedOut;

        /// <summary>Set while widgets are filled in by code, so their change events don't count as edits.</summary>
        private static bool suppress;

        /// <summary>Looked-up texts per (language, tag); null: CWP's texts don't have it.</summary>
        private static readonly Dictionary<(string, string), string> texts = new Dictionary<(string, string), string>();

        /// <summary>The window is open.</summary>
        internal static bool IsOpen => frame != null;

        /// <summary>The window may write: a snapshot this reader may edit, the server's menu on and (multiplayer) the sync bound.</summary>
        private static bool MayEdit => snapshot != null && snapshot.MayEdit && snapshot.Reason != "disabled" &&
            (GameMain.NetworkMember == null || SettingsClient.BindError == null);

        /// <summary>
        /// Opens the window on the pause menu (the "CWP 設定" button). Single player reads the settings at once; multiplayer
        /// asks the server and shows the rows when its answer is complete.
        /// </summary>
        public static void Open()
        {
            var menu = GUI.PauseMenu;
            if (menu == null || !GUI.PauseMenuOpen) { return; }
            if (frame != null && owner == menu) { return; }
            Closed();
            owner = menu;
            Build(menu);
            if (GameMain.NetworkMember == null)
            {
                Show(SettingsService.State(mayEdit: true));
                return;
            }
            SettingsClient.RequestState();
            Refill();
            RefreshChrome();
        }

        /// <summary>The pause menu closed (or the 關閉 button): the window, its pending edits and any open question are dropped.</summary>
        internal static void Closed()
        {
            CloseConfirm();
            SettingsClient.Forget();
            if (frame != null) { frame.RectTransform.Parent = null; }
            frame = null;
            owner = null;
            content = null;
            search = null;
            searchList = null;
            title = presetLine = notice = result = null;
            tabButtons.Clear();
            lists.Clear();
            snapshot = null;
            pending.Clear();
            lastLine = null;
            timedOut = false;
            ForgetFooter();
        }

        /// <summary>The pause menu was built anew: a window still on an older menu is dropped.</summary>
        internal static void Forget(GUIFrame menu)
        {
            if (frame != null && owner != menu) { Closed(); }
        }

        /// <summary>Builds the frame: header, tab strip, content frame and footer (§3.2 layout, top to bottom).</summary>
        private static void Build(GUIFrame menu)
        {
            frame = new GUIFrame(new RectTransform(new Vector2(0.62f, 0.78f), menu.RectTransform, Anchor.Center));
            var main = new GUILayoutGroup(new RectTransform(new Vector2(0.95f, 0.95f), frame.RectTransform, Anchor.Center)) { Stretch = true, RelativeSpacing = 0.008f };
            var top = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0.06f), main.RectTransform), isHorizontal: true, childAnchor: Anchor.CenterLeft) { Stretch = true, RelativeSpacing = 0.01f };
            title = new GUITextBlock(new RectTransform(new Vector2(0.58f, 1f), top.RectTransform), "", font: GUIStyle.SubHeadingFont);
            new GUITextBlock(new RectTransform(new Vector2(0.08f, 1f), top.RectTransform), Text("cwpmenu.search", "搜尋"), textAlignment: Alignment.CenterRight);
            search = new GUITextBox(new RectTransform(new Vector2(0.34f, 1f), top.RectTransform), "");
            search.OnTextChanged += (box, text) => Guard("搜尋", () => Searched(text));
            presetLine = Line(main);
            notice = Line(main);
            result = Line(main);
            var strip = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0.05f), main.RectTransform), isHorizontal: true) { Stretch = true, RelativeSpacing = 0.004f };
            foreach (SettingTab tab in Enum.GetValues(typeof(SettingTab)))
            {
                var t = tab;
                tabButtons[tab] = new GUIButton(new RectTransform(new Vector2(1f, 1f), strip.RectTransform), TabName(tab), style: "GUITabButton")
                {
                    OnClicked = (b, o) => Guard("切換分頁", () => SelectTab(t)),
                };
            }
            GUITextBlock.AutoScaleAndNormalize(tabButtons.Values.Select(b => b.TextBlock));
            content = new GUIFrame(new RectTransform(new Vector2(1f, 0.62f), main.RectTransform), style: "InnerFrame");
            BuildFooter(main);
        }

        /// <summary>One header line (small font, its height fixed so the content keeps its share).</summary>
        private static GUITextBlock Line(GUILayoutGroup parent) =>
            new GUITextBlock(new RectTransform(new Vector2(1f, 0.032f), parent.RectTransform), "", font: GUIStyle.SmallFont) { CanBeFocused = false };

        /// <summary>
        /// A new snapshot (single player after every read or write; multiplayer once all of a revision's pages are in): pending
        /// edits of keys it doesn't have are dropped, the shown list is rebuilt with the new values.
        /// </summary>
        internal static void Show(SettingsSnapshot s)
        {
            if (frame == null || s == null) { return; }
            snapshot = s;
            timedOut = false;
            Settle(s);
            var keys = new HashSet<string>((s.Rows ?? Array.Empty<SettingRow>()).Select(r => r.Key), StringComparer.Ordinal);
            foreach (var key in pending.Keys.Where(k => !keys.Contains(k)).ToList()) { pending.Remove(key); }
            generation++;
            // 2.22.9 (C0, SPEC-2.22.9 §4.4): the Advanced tab (kept Restore switches, host upkeep) is hidden when nothing is on it.
            if (tabButtons.TryGetValue(SettingTab.Advanced, out var advanced)) { advanced.Visible = (s.Rows ?? Array.Empty<SettingRow>()).Any(r => r.Tab == SettingTab.Advanced); }
            if (currentTab == SettingTab.Advanced && advanced?.Visible == false) { currentTab = SettingTab.Overview; }
            Refill();
            RefreshChrome();
        }

        /// <summary>Multiplayer: no answer from the server within the wait (read only, 「伺服器沒有回應」 and 重試).</summary>
        internal static void NoAnswer()
        {
            if (frame == null || snapshot != null) { return; }
            timedOut = true;
            generation++;
            Refill();
            RefreshChrome();
        }

        /// <summary>Shows the current tab again, or the search results when there is a search (rebuilt when they are older than the values).</summary>
        private static void Refill()
        {
            if (frame == null) { return; }
            string q = search?.Text?.Trim() ?? "";
            if (q.Length > 0) { Searched(q); }
            else { SelectTab(currentTab); }
        }

        /// <summary>Shows a tab: the search is cleared and the tab's list built on its first showing (or again when older than the values).</summary>
        private static void SelectTab(SettingTab tab)
        {
            if (frame == null) { return; }
            currentTab = tab;
            if (!string.IsNullOrEmpty(search?.Text))
            {
                suppress = true;
                try { search.Text = ""; }
                finally { suppress = false; }
            }
            Drop(ref searchList);
            foreach (var l in lists.Values) { l.Visible = false; }
            if (!lists.TryGetValue(tab, out var list) || !Equals(list.UserData, generation))
            {
                float scroll = list?.BarScroll ?? 0f;
                if (list != null) { list.RectTransform.Parent = null; }
                list = BuildList(tab);
                lists[tab] = list;
                list.UpdateScrollBarSize();
                list.BarScroll = scroll;
            }
            list.Visible = true;
            RefreshChrome();
        }

        /// <summary>The search text changed: empty shows the tab again, else the matching rows of every tab.</summary>
        private static void Searched(string text)
        {
            if (suppress || frame == null) { return; }
            string q = text?.Trim() ?? "";
            Drop(ref searchList);
            if (q.Length == 0)
            {
                SelectTab(currentTab);
                return;
            }
            foreach (var l in lists.Values) { l.Visible = false; }
            searchList = BuildSearch(q);
        }

        /// <summary>Takes a list off the window.</summary>
        private static void Drop(ref GUIListBox list)
        {
            if (list != null) { list.RectTransform.Parent = null; }
            list = null;
        }

        /// <summary>Writes the header's lines and the tab and footer states (cheap; after every edit, answer or switch).</summary>
        private static void RefreshChrome()
        {
            if (frame == null) { return; }
            string version = snapshot?.ModVersion ?? Config.ModVersion;
            title.Text = Text("cwpmenu.title", "CWP [version] 設定", ("version", version));
            presetLine.Text = snapshot == null ? "" : Text("cwpmenu.preset", "預設組合：[name]", ("name", PresetName(snapshot.Preset)))
                + (snapshot.PresetModified ? Text("cwpmenu.modified", "（已修改）") : "")
                + (snapshot.ModVersion != null && snapshot.ModVersion != Config.ModVersion
                    ? "　" + Text("cwpmenu.versions", "伺服器的 CWP 是 [server]，你的是 [mine]", ("server", snapshot.ModVersion), ("mine", Config.ModVersion)) : "");
            var (text, color) = Notice();
            notice.Text = text;
            notice.OverrideTextColor(color);
            result.Text = lastLine ?? "";
            result.OverrideTextColor(lastOk ? GUIStyle.Green : GUIStyle.Orange);
            foreach (var pair in tabButtons) { pair.Value.Selected = searchList == null && pair.Key == currentTab; }
            RefreshFooter();
        }

        /// <summary>The header's notice: why the window is read only or waiting; empty when it may write.</summary>
        private static (string, Color) Notice()
        {
            if (GameMain.NetworkMember != null && SettingsClient.BindError != null)
            {
                return (Text("cwpmenu.bindfail", "設定同步無法綁定：[why]", ("why", BindText())), GUIStyle.Red);
            }
            if (snapshot == null)
            {
                if (timedOut) { return (Text("cwpmenu.noserver", "伺服器沒有回應（可能沒裝 CWP 2.22.3 以上）"), GUIStyle.Orange); }
                return (Text("cwpmenu.loading", "正在向伺服器讀取設定…") + (SettingsAccess.LocalMayEdit ? "" : "　" + Text("cwpmenu.readonly", "只有房主可以修改；你看到的是伺服器目前的設定")), GUIStyle.TextColorDim);
            }
            switch (snapshot.Reason)
            {
                case "disabled": return (Text("cwpmenu.disabled", "伺服器關閉了設定選單"), GUIStyle.Orange);
                case "noowner": return (Text("cwpmenu.noowner", "這台專用伺服器沒有房主，視窗只能看；請用伺服器主控台的 cwp_config 或直接改檔案"), GUIStyle.Orange);
            }
            if (!snapshot.MayEdit) { return (Text("cwpmenu.readonly", "只有房主可以修改；你看到的是伺服器目前的設定"), GUIStyle.Orange); }
            return ("", GUIStyle.TextColorNormal);
        }

        /// <summary>A tab's name (cwp.tab.&lt;tab&gt;; the Traditional Chinese name of §4.2 when CWP's texts don't have it).</summary>
        private static string TabName(SettingTab tab) => Text("cwp.tab." + tab.ToString().ToLowerInvariant(), tab switch
        {
            SettingTab.Overview => "總覽",
            SettingTab.Choices => "你決定",
            SettingTab.Board => "工作板",
            SettingTab.Damage => "損管與維生",
            SettingTab.Medical => "醫療",
            SettingTab.Combat => "戰鬥",
            SettingTab.Logistics => "物流與母港",
            SettingTab.Comms => "通訊與紀錄",
            SettingTab.Compat => "相容與安全",
            _ => "進階（暫留，2.23 決定）",
        });

        /// <summary>A preset's name in the player's language ("" or unknown: 「（沒有）」 / the file name).</summary>
        private static string PresetName(string name) => string.IsNullOrEmpty(name) ? Text("cwpmenu.preset.none", "（沒有）") : name switch
        {
            "vanilla" => Text("cwpmenu.preset.vanilla", "原版"),
            "balanced" => Text("cwpmenu.preset.balanced", "平衡"),
            "autonomy" => Text("cwpmenu.preset.autonomy", "全自動"),
            "prev" => Text("cwpmenu.preset.prev", "上一份"),
            _ => name,
        };

        /// <summary>Runs a handler of the window (a click, a change); a failure is one "[CWP 設定選單] 失敗" line, never vanilla's. True (a click is handled).</summary>
        internal static bool Guard(string what, Action action)
        {
            try { action?.Invoke(); }
            catch (Exception e) { SettingsMenu.Fail(what, e); }
            return true;
        }

        /// <summary>
        /// A text of CWP's settings files (Texts/Settings: cwpmenu.*, cwp.setting.*, cwp.section.*, cwp.tab.*, cwp.choice.*) in
        /// the game's language, through TextManager when CWP's own file has the tag (another mod may override it); in a language
        /// CWP doesn't ship, CWP's English; else <paramref name="fallback"/>. Each (key, value) replaces "[key]".
        /// </summary>
        internal static string Text(string tag, string fallback, params (string Key, string Value)[] vars)
        {
            string language = Language();
            string found = Lookup(tag, language);
            if (found == null && !Shipped.Contains(language, StringComparer.OrdinalIgnoreCase)) { found = Lookup(tag, Shipped[0]); }
            string text = found ?? fallback ?? "";
            foreach (var (key, value) in vars ?? Array.Empty<(string, string)>())
            {
                if (!string.IsNullOrEmpty(key)) { text = text.Replace("[" + key + "]", value ?? ""); }
            }
            return text;
        }

        /// <summary>The text of a tag in a language from CWP's own settings files only, cached; null when they don't have it.</summary>
        internal static string Lookup(string tag, string language)
        {
            if (string.IsNullOrEmpty(tag) || string.IsNullOrEmpty(language)) { return null; }
            var key = (language, tag);
            if (texts.TryGetValue(key, out string text)) { return text; }
            text = null;
            try
            {
                var lang = new LanguageIdentifier(language.ToIdentifier());
                var id = tag.ToIdentifier();
                if (TextManager.TextPacks.TryGetValue(lang, out var packs))
                {
                    foreach (var pack in packs)
                    {
                        string path = pack?.ContentFile?.Path?.Value;
                        if (path == null || path.Replace('\\', '/').IndexOf("/Texts/Settings/", StringComparison.OrdinalIgnoreCase) < 0) { continue; }
                        pack.VerifyLoaded();
                        if (pack.Texts.TryGetValue(id, out var found) && found.Length > 0) { text = found[0].String; break; }
                    }
                }
                if (text != null && string.Equals(language, Language(), StringComparison.OrdinalIgnoreCase))
                {
                    var current = TextManager.Get(id);
                    if (current.Loaded && !current.UsingDefaultLanguageAsFallback) { text = current.Value; }
                }
            }
            catch (Exception e)
            {
                SettingsMenu.Fail("讀取文字", e);
                text = null;
            }
            if (texts.Count > 8192) { texts.Clear(); }
            texts[key] = text;
            return text;
        }

        /// <summary>The game's language ("Traditional Chinese"…); English when it can't be read.</summary>
        private static string Language()
        {
            try { return GameSettings.CurrentConfig.Language.Value.Value; }
            catch (Exception) { return Shipped[0]; }
        }
    }
}
#endif
