// 2.21.0 (WP7: the language lookup); every package adds its own tags to its own Texts/Lines/<Package>.<Language>.xml files.
// The speech language is <Speech language="auto|English|Traditional Chinese|Simplified Chinese"> (auto = the game's).
// 2.23.1 (L1): the files are read by Foundation/Languages/PhraseTexts.cs, which also has the texts of the lines still written
// as Traditional Chinese literals at their call (Texts/Lines/Said.*.xml, keyed by their own words; tools/texts.py), so a line
// remembers what it is made of while the lines are said in another language.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The localized bot lines of 2.21 (English, Traditional Chinese, Simplified Chinese): a line is an id with its
    /// Traditional Chinese text written at the call site as the fallback; the text in the speech language comes from the
    /// mod's Texts files ("cwpline.&lt;id&gt;", the same mechanism as the escort order's texts), with [name]-style
    /// placeholders as vanilla's. The lines without an id are literals translated by their own words (<see cref="Phrase"/>).
    /// </summary>
    internal static class Lines
    {
        /// <summary>The three languages every line ships in.</summary>
        public static readonly string[] Shipped = { "English", "Traditional Chinese", "Simplified Chinese" };

        /// <summary>
        /// The line <paramref name="id"/> in the speech language; in a language CWP doesn't ship (German, Japanese…) the
        /// English line; else <paramref name="zhTw"/>. Each (key, value) replaces "[key]". Never null; an empty id gives the fallback.
        /// </summary>
        /// <remarks>2.22.10 K1: an id the speech language lacks (the zh-TW fallback is said) is counted (<see cref="Missing"/>).</remarks>
        public static string Get(string id, string zhTw, params (string Key, string Value)[] vars)
        {
            if (string.IsNullOrEmpty(id)) { return Phrase.Fill(zhTw, vars); }
            string text = Phrase.Fill(PhraseTexts.Line(id, Language) ?? Fallback(id, zhTw), vars);
            if (Languages.Wanted) { PhraseBook.Note(Phrase.Line(id, zhTw, vars, text)); }
            return text;
        }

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
        /// language reads it as it is; any other reads its own text of those words (2.23.1), or when CWP has none the localized
        /// generic line <paramref name="genericId"/> (the detail stays in the console line).
        /// </summary>
        public static string Free(string zhTw, string genericId, string genericZh)
        {
            if (!Languages.Wanted) { return zhTw ?? ""; }
            string general = Get(genericId, genericZh), language = Language;
            string text = Phrase.Reason(zhTw, Phrase.Raw(general), "").In(language);
            PhraseBook.Note(Phrase.Reason(zhTw, Phrase.Line(genericId, genericZh, null, general), text));
            return text;
        }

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
            Phrase.Fill(PhraseTexts.LineIn(id, language) ?? zhTw, vars);

        /// <summary>A CJK character (<see cref="Phrase.IsCjk"/>), for the features that put a name into a text themselves.</summary>
        internal static bool IsCjk(char c) => Phrase.IsCjk(c);

        /// <summary>The line exists in CWP's Texts of <paramref name="language"/> (smoke checks: every language shipped).</summary>
        public static bool HasIn(string id, string language) => PhraseTexts.LineIn(id, language) != null;

        /// <summary>The speech language in use ("Traditional Chinese", "English", "Simplified Chinese").</summary>
        public static string Language => Languages.Speech;

        /// <summary>Forgets the looked-up texts (settings reloaded, a new round).</summary>
        public static void Forget()
        {
            PhraseTexts.Forget();
            missing.Clear();
            MissingSaid = 0;
        }
    }
}
