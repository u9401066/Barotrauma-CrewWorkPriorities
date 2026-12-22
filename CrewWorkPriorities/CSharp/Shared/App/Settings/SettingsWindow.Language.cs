#if CLIENT
// 2.24.0 (L1; the owner: one visible choice at the very top): the window's first row, on every tab: "Language / 語言" in both
// languages whatever is shown, so that someone who can't read the window finds it, and the languages by their own names. A
// choice counts at once, without 套用: the whole window is built again in that language with the edits, the tab and the last
// result it had. It is the player's own and needs no permission. The row is part of the window's content (Build calls it), so
// it is there wherever the content is shown. Whole file client only (lint R28). Ref R24 (GUIDropDown), Ref R29 (TextManager).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The settings window's language: its first row, the change of the whole window, and the texts it reads.</summary>
    internal static partial class SettingsWindow
    {
        /// <summary>The row's label: never translated.</summary>
        private const string LanguageLabel = "Language / 語言";

        /// <summary>The last write's line, worded when it is shown (null: no write yet), so it follows a change of language.</summary>
        private static Func<string> lastWords;

        /// <summary>The last write's line in the window's language.</summary>
        private static string lastLine
        {
            get => lastWords?.Invoke();
            set => lastWords = value == null ? null : (Func<string>)(() => value);
        }

        /// <summary>Builds the row at the top of the window's content.</summary>
        private static void BuildLanguage(GUILayoutGroup main)
        {
            var row = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0.05f), main.RectTransform), isHorizontal: true, childAnchor: Anchor.CenterLeft) { Stretch = true, RelativeSpacing = 0.01f };
            new GUITextBlock(new RectTransform(new Vector2(0.2f, 1f), row.RectTransform), LanguageLabel, font: GUIStyle.SubHeadingFont) { CanBeFocused = false, AutoScaleHorizontal = true };
            var words = Languages.Offered.Select(e => e.Name).Prepend(Languages.Auto).ToList();
            var drop = new GUIDropDown(new RectTransform(new Vector2(0.45f, 1f), row.RectTransform), elementCount: Math.Min(words.Count, 8));
            foreach (var word in words) { drop.AddItem(word == Languages.Auto ? AutoText() : Languages.NativeName(word), word); }
            drop.Select(Math.Max(0, words.IndexOf(Languages.Choice)));
            drop.OnSelected = (c, o) => Guard("選擇語言", () =>
            {
                if (o is string word && word != Languages.Choice) { LanguageClient.Choose(word); }
            });
            new GUITextBlock(new RectTransform(new Vector2(0.35f, 1f), row.RectTransform), Text("cwpmenu.language.note", "只影響你自己，馬上生效"),
                textColor: GUIStyle.TextColorDim, font: GUIStyle.SmallFont)
            {
                AutoScaleHorizontal = true,
                ToolTip = Text("cwpmenu.language.tip", "這個視窗、船員對你說的話、你電腦上的 F3 和紀錄檔都用這個語言。沒有 CWP 視窗的玩家可以在聊天打 !lang。"),
            };
        }

        /// <summary>The first entry, in the window's language and in English: "自動（遊戲語言：繁體中文） / Auto (game language: 繁體中文)".</summary>
        private static string AutoText()
        {
            string game = Languages.NativeName(Languages.Game) ?? Languages.Game;
            string english = (Lookup("cwpmenu.language.auto", Languages.English) ?? "Auto (game language: [name])").Replace("[name]", game);
            string here = Text("cwpmenu.language.auto", "自動（遊戲語言：[name]）", ("name", game));
            return here == english ? english : here + " / " + english;
        }

        /// <summary>The choice changed: the window is built again where it is, with its tab, its edits, the values and the last result.</summary>
        internal static void InNewLanguage()
        {
            SettingsMenu.Reword();
            if (frame == null || owner == null) { return; }
            CloseConfirm();
            // An answer of the crew was worded in the language before.
            cabinetAnswer = "";
            string sought = search?.Text;
            frame.RectTransform.Parent = null;
            tabButtons.Clear();
            lists.Clear();
            searchList = null;
            generation++;
            Build(owner);
            if (snapshot != null && tabButtons.TryGetValue(SettingTab.Advanced, out var advanced))
            {
                advanced.Visible = (snapshot.Rows ?? Array.Empty<SettingRow>()).Any(r => r.Tab == SettingTab.Advanced);
            }
            if (!string.IsNullOrEmpty(sought)) { search.Text = sought; }
            Refill();
            RefreshChrome();
        }

        /// <summary>
        /// A text of CWP's settings files (Texts/Settings: cwpmenu.*, cwp.setting.*, cwp.section.*, cwp.tab.*, cwp.choice.*) in
        /// the player's language (Languages.Here), else its fallback, else English, else <paramref name="fallback"/>. Each
        /// (key, value) replaces "[key]".
        /// </summary>
        internal static string Text(string tag, string fallback, params (string Key, string Value)[] vars)
        {
            string language = Languages.Here;
            string found = Lookup(tag, language);
            if (found == null && !Languages.IsSource(language)) { found = Lookup(tag, Languages.FallbackOf(language)) ?? Lookup(tag, Languages.English); }
            return Phrase.Fill(found ?? fallback, vars);
        }

        /// <summary>
        /// The text of a tag in a language from CWP's own settings files only, cached; null when they don't have it. In the
        /// game's language through TextManager (another mod may override it).
        /// </summary>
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
                if (text != null && string.Equals(language, Languages.Game, StringComparison.OrdinalIgnoreCase))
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
    }
}
#endif
