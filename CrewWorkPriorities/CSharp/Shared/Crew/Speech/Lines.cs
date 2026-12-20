// target: CrewWorkPriorities/CSharp/Shared/Crew/Speech/Lines.cs
// 2.21.0 (WP7: the language lookup); every package adds its own tags to its own Texts/Lines/<Package>.<Language>.xml files.
// The speech language is <Speech language="auto|English|Traditional Chinese|Simplified Chinese"> (auto = the game's). A line
// is looked up in CWP's own text packs of that language only (TextManager.TextPacks[lang] filtered to Texts/Lines/, each
// loaded with VerifyLoaded): iterating vanilla's packs would load every vanilla text file of that language and print a
// console line per file. In the game's current language a line CWP has goes through TextManager.Get("cwpline." + id), so a
// mod's override wins; a tag CWP lacks never reaches TextManager (vanilla would fall back to English and load its files).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The localized bot lines of 2.21 (English, Traditional Chinese, Simplified Chinese): a line is an id with its
    /// Traditional Chinese text written at the call site as the fallback; the text in the speech language comes from the
    /// mod's Texts files ("cwpline.&lt;id&gt;", the same mechanism as the escort order's texts), with [name]-style
    /// placeholders as vanilla's. The 2.20 lines stay Traditional Chinese literals (README "Language").
    /// </summary>
    internal static class Lines
    {
        /// <summary>The prefix of every line's tag in the Texts files.</summary>
        public const string Prefix = "cwpline.";

        /// <summary>The three languages every line ships in.</summary>
        public static readonly string[] Shipped = { "English", "Traditional Chinese", "Simplified Chinese" };

        /// <summary>&lt;Speech language&gt;: "auto" (the game's language) or one of <see cref="Shipped"/>.</summary>
        public static string Setting = "auto";

        /// <summary>Looked-up texts per (language, id); null: not in that language's Texts.</summary>
        private static readonly Dictionary<(string, string), string> cache = new Dictionary<(string, string), string>();

        /// <summary>
        /// The line <paramref name="id"/> in the speech language; in a language CWP doesn't ship (German, Japanese…) the
        /// English line; else <paramref name="zhTw"/>. Each (key, value) replaces "[key]". Never null; an empty id gives the fallback.
        /// </summary>
        /// <remarks>2.22.10 K1: an id the speech language lacks (the zh-TW fallback is said) is counted (<see cref="Missing"/>).</remarks>
        public static string Get(string id, string zhTw, params (string Key, string Value)[] vars) =>
            Fill(string.IsNullOrEmpty(id) ? zhTw ?? "" : Lookup(id, Language) ?? (LanguageShipped ? null : Lookup(id, Shipped[0])) ?? Fallback(id, zhTw), vars);

        /// <summary>Most missing ids kept for the self-check's list (the count goes on).</summary>
        private const int MissingKept = 16;
        /// <summary>2.22.10 K1 (§10.3 文字 (b)): ids said this round with the zh-TW fallback because the speech language lacks them.</summary>
        private static readonly HashSet<string> missing = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>2.22.10 K1: ids said with the zh-TW fallback since the last <see cref="Forget"/> (a round start or a settings reload).</summary>
        public static IReadOnlyCollection<string> Missing => missing;
        /// <summary>2.22.10 K1: how many fallback sayings that was (every call, not every id).</summary>
        public static int MissingSaid { get; private set; }

        /// <summary>The speech language has no <paramref name="id"/>: counted (the first ids kept), and the zh-TW text stands in.</summary>
        private static string Fallback(string id, string zhTw)
        {
            MissingSaid++;
            if (missing.Count < MissingKept) { missing.Add(id); }
            return zhTw ?? "";
        }

        /// <summary>
        /// 2.22.8 review (experience-2): a free-text reason (zh-TW, from another module) inside a localized line. A Chinese speech
        /// language reads it as it is; any other gets the localized generic line <paramref name="genericId"/> (the detail stays
        /// in the console line).
        /// </summary>
        public static string Free(string zhTw, string genericId, string genericZh) =>
            Language.IndexOf("Chinese", StringComparison.OrdinalIgnoreCase) >= 0 ? zhTw ?? "" : Get(genericId, genericZh);

        /// <summary>The speech language is one CWP ships its lines in (otherwise English stands in, and orders get vanilla's own answer).</summary>
        public static bool LanguageShipped
        {
            get
            {
                string language = Language;
                return Array.Exists(Shipped, l => l.Equals(language, StringComparison.OrdinalIgnoreCase));
            }
        }

        /// <summary>The line in a given language (one of <see cref="Shipped"/>; the smoke checks), else <paramref name="zhTw"/>.</summary>
        public static string GetIn(string language, string id, string zhTw, params (string Key, string Value)[] vars) =>
            Fill(string.IsNullOrEmpty(id) ? zhTw ?? "" : Lookup(id, language) ?? zhTw ?? "", vars);

        /// <summary>
        /// Replaces each "[key]" in <paramref name="text"/> with its value. 2.21.1 (2e; 2.22.9: always, cjkspace retired): the space
        /// the line has between a CJK character and the placeholder goes when the value starts (or ends) with a CJK character
        /// too ("交給 [who]。" with 阿蒂 → "交給阿蒂。"); a Latin name keeps it ("交給 Brady。").
        /// </summary>
        public static string Fill(string text, (string Key, string Value)[] vars)
        {
            if (string.IsNullOrEmpty(text) || vars == null || vars.Length == 0) { return text ?? ""; }
            var sb = new StringBuilder(text);
            foreach (var (key, value) in vars)
            {
                if (string.IsNullOrEmpty(key)) { continue; }
                FillTight(sb, "[" + key + "]", value ?? "");
            }
            return sb.ToString();
        }

        /// <summary>Puts <paramref name="value"/> for every <paramref name="token"/>, dropping a space between it and a CJK neighbour when its own edge is CJK.</summary>
        private static void FillTight(StringBuilder sb, string token, string value)
        {
            string s = sb.ToString();
            int at = s.IndexOf(token, StringComparison.Ordinal);
            if (at < 0) { return; }
            bool head = value.Length > 0 && IsCjk(value[0]), tail = value.Length > 0 && IsCjk(value[value.Length - 1]);
            var outText = new StringBuilder(s.Length + value.Length);
            int from = 0;
            while (at >= 0)
            {
                int cut = at;
                if (head && cut - 2 >= from && s[cut - 1] == ' ' && IsCjk(s[cut - 2])) { cut--; }
                outText.Append(s, from, cut - from).Append(value);
                from = at + token.Length;
                if (tail && from + 1 < s.Length && s[from] == ' ' && IsCjk(s[from + 1])) { from++; }
                at = s.IndexOf(token, from, StringComparison.Ordinal);
            }
            outText.Append(s, from, s.Length - from);
            sb.Clear().Append(outText);
        }

        /// <summary>A CJK character: ideographs, kana, CJK and fullwidth punctuation (what is written without spaces).</summary>
        internal static bool IsCjk(char c) =>
            (c >= '\u3000' && c <= '\u30FF') || (c >= '\u3400' && c <= '\u4DBF') || (c >= '\u4E00' && c <= '\u9FFF') ||
            (c >= '\uF900' && c <= '\uFAFF') || (c >= '\uFF00' && c <= '\uFFEF');

        /// <summary>The line exists in CWP's Texts of <paramref name="language"/> (smoke checks: every language shipped).</summary>
        public static bool HasIn(string id, string language) => !string.IsNullOrEmpty(id) && OwnText(id, language) != null;

        /// <summary>The speech language in use ("Traditional Chinese", "English", "Simplified Chinese").</summary>
        public static string Language
        {
            get
            {
                if (!string.IsNullOrEmpty(Setting) && !Setting.Equals("auto", StringComparison.OrdinalIgnoreCase)) { return Setting; }
                try { return GameLanguage; }
                catch (Exception) { return "Traditional Chinese"; }
            }
        }

        /// <summary>The game's current language (the process that says the lines: the server).</summary>
        private static string GameLanguage => GameSettings.CurrentConfig.Language.Value.Value;

        /// <summary>Forgets the looked-up texts (settings reloaded, a new round).</summary>
        public static void Forget()
        {
            cache.Clear();
            missing.Clear();
            MissingSaid = 0;
        }

        /// <summary>The text of a line in a language, cached; null when that language's Texts don't have it.</summary>
        private static string Lookup(string id, string language)
        {
            var key = (language ?? "", id);
            if (cache.TryGetValue(key, out string text)) { return text; }
            try
            {
                text = OwnText(id, language);
                if (text != null && string.Equals(language, GameLanguage, StringComparison.OrdinalIgnoreCase))
                {
                    // The game's language: through TextManager (another mod may override the tag). Only for a tag CWP's own
                    // pack has: a missing one would make vanilla fall back to English and load every English text file.
                    var found = TextManager.Get(Prefix + id);
                    if (found.Loaded && !found.UsingDefaultLanguageAsFallback) { text = found.Value; }
                }
            }
            catch (Exception e)
            {
                ModLog.Error("Lines.Get", e);
                text = null;
            }
            if (cache.Count > 2048) { cache.Clear(); }
            cache[key] = text;
            return text;
        }

        /// <summary>The line from CWP's own text packs of a language only (Texts/Lines/), each pack loaded once; null: none.</summary>
        private static string OwnText(string id, string language)
        {
            if (string.IsNullOrEmpty(language)) { return null; }
            var lang = new LanguageIdentifier(language.ToIdentifier());
            if (!TextManager.TextPacks.TryGetValue(lang, out var packs)) { return null; }
            var tag = (Prefix + id).ToIdentifier();
            foreach (var pack in packs)
            {
                if (!IsOwn(pack)) { continue; }
                // VerifyLoaded is a no-op once loaded, and reloads a pack the game unloaded (a language switch), so the Texts
                // getter never loads (or logs) anything itself.
                pack.VerifyLoaded();
                if (pack.Texts.TryGetValue(tag, out var texts) && texts.Length > 0) { return texts[0].String; }
            }
            return null;
        }

        /// <summary>One of CWP's line files (Texts/Lines/&lt;Package&gt;.&lt;Language&gt;.xml), by its path.</summary>
        private static bool IsOwn(TextPack pack)
        {
            string path = pack?.ContentFile?.Path?.Value;
            return path != null && path.Replace('\\', '/').IndexOf("/Texts/Lines/", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
