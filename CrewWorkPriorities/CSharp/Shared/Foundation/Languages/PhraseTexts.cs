// 2.23.1 (L1): the texts of CWP's own files by language. Only CWP's packs are read, whatever their paths are (2.27.0: the source
// has several files per language, an installed mod one, tools/texts.py pack), each loaded with VerifyLoaded: iterating vanilla's
// would load every vanilla text file of that language and print a console line per file. In the game's own language a line goes
// through TextManager.Get, so another mod's override wins; a tag CWP lacks never reaches TextManager (vanilla would fall back to
// English and load its files).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>CWP's texts by language (2.23.1): line ids, the source's literals by key, and texts looked up by their words.</summary>
    internal static partial class PhraseTexts
    {
        /// <summary>The prefix of a line id's tag (Texts/Lines).</summary>
        internal const string LinePrefix = "cwpline.";
        /// <summary>The prefix of a literal's tag (Texts/Lines/Said.*), followed by <see cref="Phrase.Key"/>.</summary>
        internal const string TextPrefix = "cwptext.";
        /// <summary>The prefix of a console line's literal (Texts/Log), followed by <see cref="Phrase.Key"/>.</summary>
        internal const string LogPrefix = "cwplog.";
        /// <summary>The tags read here; the rest (cwp.*, cwpmenu.*, the orders' names) is the settings window's and the game's.</summary>
        private static readonly string[] prefixes = { LinePrefix, TextPrefix, LogPrefix };

        /// <summary>Every text by language and tag.</summary>
        private static readonly Dictionary<string, Dictionary<string, string>> tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Lines and logging ask from more than one thread.</summary>
        private static readonly object gate = new object();

        /// <summary>The line <paramref name="id"/> in a language, else its fallback, else English; null: in none (the code's text stands in).</summary>
        internal static string Line(string id, string language) => Chain(language, LinePrefix + id);

        /// <summary>A literal's text by key in a language, else its fallback, else English; null: in none.</summary>
        internal static string Template(string key, string language) => Chain(language, TextPrefix + key) ?? Chain(language, LogPrefix + key);

        /// <summary>The line in exactly this language (null: its files don't have it).</summary>
        internal static string LineIn(string id, string language) => string.IsNullOrEmpty(id) ? null : Text(language, LinePrefix + id);

        /// <summary>CWP has text files in this language.</summary>
        internal static bool Has(string language) => Packs(language).Any();

        /// <summary>CWP's own text files in a language: those the game loaded from its package (also for the settings window).</summary>
        internal static IEnumerable<TextPack> Packs(string language)
        {
            var package = Config.Package;
            return package != null && TextManager.TextPacks.TryGetValue(new LanguageIdentifier(language.ToIdentifier()), out var packs)
                ? packs.Where(p => p?.ContentFile?.ContentPackage == package) : Enumerable.Empty<TextPack>();
        }

        /// <summary>A tag in the language, its fallback and English, the first that has it.</summary>
        private static string Chain(string language, string tag)
        {
            string text = Text(language, tag);
            if (text != null || Languages.IsSource(language)) { return text; }
            string other = Languages.FallbackOf(language);
            return (other == null ? null : Text(other, tag)) ?? Text(Languages.English, tag);
        }

        /// <summary>A tag's text in exactly this language; null: none.</summary>
        private static string Text(string language, string tag)
        {
            if (string.IsNullOrEmpty(language)) { return null; }
            lock (gate) { return Table(language).TryGetValue(tag, out string text) ? text : null; }
        }

        /// <summary>The language's texts, read on the first question (and by <see cref="Warm"/> when a player joins).</summary>
        private static Dictionary<string, string> Table(string language)
        {
            if (tables.TryGetValue(language, out var table)) { return table; }
            table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            tables[language] = table;
            try
            {
                bool game = string.Equals(language, Languages.Game, StringComparison.OrdinalIgnoreCase);
                foreach (var pack in Packs(language))
                {
                    // VerifyLoaded is a no-op once loaded, and reloads a pack the game unloaded (a language switch), so the Texts
                    // getter never loads (or logs) anything itself.
                    pack.VerifyLoaded();
                    foreach (var pair in pack.Texts)
                    {
                        string tag = pair.Key.Value;
                        if (pair.Value.Length == 0 || table.ContainsKey(tag) || !prefixes.Any(p => tag.StartsWith(p, StringComparison.OrdinalIgnoreCase))) { continue; }
                        table[tag] = (game ? Current(pair.Key) : null) ?? pair.Value[0].String;
                    }
                }
            }
            catch (Exception e) { ModLog.Error("PhraseTexts.Table", e); }
            return table;
        }

        /// <summary>A tag CWP has, through the game's own lookup (another mod may override it); null when that gives nothing.</summary>
        private static string Current(Identifier tag)
        {
            var found = TextManager.Get(tag);
            return found.Loaded && !found.UsingDefaultLanguageAsFallback ? found.Value : null;
        }

        /// <summary>Reads what a language needs now (a player who reads it joined), and starts reading the game's names in it.</summary>
        internal static void Warm(string language)
        {
            try
            {
                lock (gate) { Matcher(language, Set.Said); }
                GameNames.Prepare(language);
            }
            catch (Exception e) { ModLog.Error("PhraseTexts.Warm", e); }
        }

        /// <summary>The game's names in another language are here now: what was looked up without them is looked up again.</summary>
        internal static void NamesRead()
        {
            lock (gate) { looked.Clear(); }
        }

        /// <summary>Forgets every looked-up text (settings reloaded, a new round, another language).</summary>
        internal static void Forget()
        {
            lock (gate)
            {
                tables.Clear();
                matchers.Clear();
                looked.Clear();
            }
        }
    }
}
