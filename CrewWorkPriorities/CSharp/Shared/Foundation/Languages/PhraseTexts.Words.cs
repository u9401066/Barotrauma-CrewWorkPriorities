using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A text looked up by its words (2.23.1): for what reaches a line as a finished string (a reason from another module, a
    /// ?: between two texts, a line put together with +). The text is cut into the source's own literals and the values
    /// between them, so that as few Chinese characters as possible stay untranslated; names stay as they are.
    /// </summary>
    internal static partial class PhraseTexts
    {
        /// <summary>Which literals a text is cut into: what the crew says, or that and the console's lines.</summary>
        internal enum Set { Said, Log }

        /// <summary>One literal of the source: its fixed parts in order, the values' names between them (none: a plain literal) and its text in the language.</summary>
        private sealed class Pattern
        {
            public string[] Fixed;
            public string[] Names;
            public string Form;
            /// <summary>Its own Chinese characters: with few of them it is only taken for a whole word.</summary>
            public int Words;
            /// <summary>Its place among the literals (a tie goes to the first).</summary>
            public int Place;
            /// <summary>Hardly any words of its own ("用[0]", "在[0][1]"): only taken for a whole text.</summary>
            public bool Weak;
        }

        /// <summary>What a text became, what that cost, and how many Chinese characters stayed outside every literal (a value of one is a name).</summary>
        private struct Looked
        {
            public string Said;
            public int Cost, Loose;
        }

        /// <summary>One step of a cut: what stands there in the language, where it ends, and the cost from there to the end.</summary>
        private struct Step
        {
            public string Said;
            public int End;
            public int Cost;
        }

        /// <summary>
        /// The literals a language has: the plain ones by their first character, and those with values, also by the Chinese character
        /// of theirs that the fewest others have: thousands of them, a handful of which can be in one text.
        /// </summary>
        private sealed class Patterns
        {
            public readonly Dictionary<char, List<Pattern>> Plain = new Dictionary<char, List<Pattern>>();
            public readonly List<Pattern> WithValues = new List<Pattern>();
            public readonly Dictionary<char, List<Pattern>> ByRarest = new Dictionary<char, List<Pattern>>();
            /// <summary>Those with a number of their own ("5 分鐘內"): a text with one of them is not looked up by its shape (PhraseTexts.Shape.cs).</summary>
            public readonly List<Pattern> Numbered = new List<Pattern>();
        }

        private static readonly Dictionary<(string, Set), Patterns> matchers = new Dictionary<(string, Set), Patterns>();
        /// <summary>Texts looked up before: what they became, and how much of them stayed.</summary>
        private static readonly Dictionary<(string, Set, string), Looked> looked = new Dictionary<(string, Set, string), Looked>();
        /// <summary>The longest text cut at once; a longer one is cut at its strongest marks first, part by part.</summary>
        private const int Longest = 200;
        private static readonly char[] strong = { '｜', '。', '；', '！', '：', '、' };
        /// <summary>
        /// How much one text may cost (characters times the patterns that could be in them, over all its values): past it the
        /// rest stays as it is. A line is said or logged in the middle of a frame.
        /// </summary>
        private const int MostWork = 250000;
        [ThreadStatic] private static int work;
        /// <summary>Values inside values: at most this deep.</summary>
        private const int Deepest = 5;
        /// <summary>What an untranslated Chinese character, a sentence inside a value, one more piece, a character outside every literal and a value with half a pair of brackets cost.</summary>
        private const int RawCost = 100, SentenceCost = 40, PieceCost = 10, LooseCost = 1, BracketCost = 80, Never = 1 << 28;

        /// <summary>A text of which more than this part would stay outside every literal is left whole.</summary>
        private const float MostLoose = 0.5f, MostLooseInLog = 0.2f;

        /// <summary>Where a value at the end of a literal may stop, and how many of those places are tried.</summary>
        private static readonly char[] ends = { '。', '！', '？', '；', '｜', '，', '、', '）' };
        private const int EndsTried = 4;

        /// <summary>A finished text in a language; itself when nothing of it is known. Never throws.</summary>
        /// <param name="remembered">False when the text is a remembered phrase's own (it would be asked about itself).</param>
        internal static string Value(string text, string language, bool remembered = true, Set set = Set.Said)
        {
            if (string.IsNullOrEmpty(text)) { return text ?? ""; }
            // A name of the game is known in every language it is written in ("Oxygen Tank" on an English server).
            if (!Phrase.HasIdeograph(text) || Languages.IsSource(language)) { return GameNames.In(text, language) ?? text; }
            try
            {
                // Mostly unknown: a word or two in another language wouldn't make it readable.
                work = 0;
                exact = false;
                (numbers ??= new List<string>()).Clear();
                string shape = remembered ? ShapeOf(text, language, set) : null;
                var found = Look(shape ?? text, language, set, 0, remembered);
                if (found.Loose > text.Count(Phrase.IsIdeograph) * (set == Set.Log ? MostLooseInLog : MostLoose)) { return text; }
                return shape == null ? found.Said : Unshaped(found.Said);
            }
            catch (Exception e)
            {
                ModLog.Error("PhraseTexts.Value", e);
                return text;
            }
        }

        /// <summary>The text in the language and what stayed of it (remembered).</summary>
        private static Looked Look(string text, string language, Set set, int depth, bool remembered = true)
        {
            if (!Phrase.HasIdeograph(text)) { return new Looked { Said = GameNames.In(text, language) ?? text }; }
            lock (gate)
            {
                if (looked.TryGetValue((language, set, text), out var known)) { return known; }
            }
            var found = Find(text, language, set, depth, remembered);
            // A text cut off by the depth or the work isn't remembered: from the top it can do better.
            if (depth < Deepest && work < MostWork && !exact)
            {
                lock (gate)
                {
                    if (looked.Count > 4096) { looked.Clear(); }
                    looked[(language, set, text)] = found;
                }
            }
            return found;
        }

        /// <summary>The lookup itself: the tag stays, a whole literal or a remembered phrase, each line by itself, else cut.</summary>
        private static Looked Find(string text, string language, Set set, int depth, bool remembered)
        {
            int tag = Phrase.TagLength(text);
            if (tag > 0)
            {
                var rest = Look(text.Substring(tag), language, set, depth);
                rest.Said = text.Substring(0, tag) + rest.Said;
                return rest;
            }
            int loose = text.Count(Phrase.IsIdeograph);
            var raw = new Looked { Said = text, Cost = loose * RawCost, Loose = loose };
            // A name first: it is never words of a sentence, and with no translation it stays as it is.
            if (GameNames.In(text, language) is string name) { return new Looked { Said = name }; }
            string whole = Template(Phrase.Key(text), language) ?? (remembered ? Remembered(text, language, set) : null);
            if (whole != null) { return whole == text ? raw : new Looked { Said = whole }; }
            if (depth >= Deepest || work >= MostWork) { return raw; }
            if (text.IndexOf('\n') >= 0) { return Apart(text, '\n', language, set, depth); }
            if (text.Length <= Longest) { return Cut(text, language, set, depth); }
            if (Whole(text, language, set, depth) is Looked line) { return line; }
            foreach (char mark in strong)
            {
                if (text.IndexOf(mark) >= 0) { return Apart(text, mark, language, set, depth); }
            }
            return raw;
        }

        /// <summary>A text cut at every one of a mark, part by part.</summary>
        private static Looked Apart(string text, char mark, string language, Set set, int depth)
        {
            var sb = new StringBuilder(text.Length * 2);
            var all = new Looked();
            int from = 0;
            while (from <= text.Length)
            {
                int at = text.IndexOf(mark, from);
                string part = text.Substring(from, (at < 0 ? text.Length : at) - from), core = part.Trim();
                var found = core.Length == 0 ? default : Look(core, language, set, depth);
                Append(sb, core.Length == 0 ? part : found.Said, true, language);
                all.Cost += found.Cost;
                all.Loose += found.Loose;
                if (at < 0) { break; }
                sb.Append(mark);
                from = at + 1;
            }
            all.Said = Tidy(sb.ToString(), language);
            return all;
        }

        /// <summary>The literals of a language, made from the source's own texts of the keys that language (or its fallback) has.</summary>
        private static Patterns Matcher(string language, Set set)
        {
            if (matchers.TryGetValue((language, set), out var all)) { return all; }
            all = new Patterns();
            foreach (var pair in Table(Languages.Source))
            {
                bool line = pair.Key.StartsWith(LinePrefix, StringComparison.OrdinalIgnoreCase);
                if (!line && !pair.Key.StartsWith(TextPrefix, StringComparison.OrdinalIgnoreCase) && (set == Set.Said || !pair.Key.StartsWith(LogPrefix, StringComparison.OrdinalIgnoreCase))) { continue; }
                string form = Chain(language, pair.Key);
                if (form == null) { continue; }
                var p = Read(pair.Value, form, line);
                if (p.Fixed.Any(HasDigit)) { all.Numbered.Add(p); }
                if (p.Names.Length > 0)
                {
                    p.Weak = p.Words == 1 && p.Fixed.Sum(f => f.Length) < 2;
                    p.Place = all.WithValues.Count;
                    if (p.Words > 0) { all.WithValues.Add(p); }
                    continue;
                }
                if (!all.Plain.TryGetValue(pair.Value[0], out var list)) { all.Plain[pair.Value[0]] = list = new List<Pattern>(); }
                list.Add(p);
            }
            var often = new Dictionary<char, int>();
            foreach (var p in all.WithValues) { foreach (char c in Own(p)) { often[c] = often.TryGetValue(c, out int n) ? n + 1 : 1; } }
            foreach (var p in all.WithValues)
            {
                char rarest = Own(p).OrderBy(c => often[c]).First();
                if (!all.ByRarest.TryGetValue(rarest, out var list)) { all.ByRarest[rarest] = list = new List<Pattern>(); }
                list.Add(p);
            }
            matchers[(language, set)] = all;
            return all;
        }

        /// <summary>The Chinese characters of a literal itself, each once.</summary>
        private static IEnumerable<char> Own(Pattern p) => p.Fixed.SelectMany(f => f).Where(Phrase.IsIdeograph).Distinct();

        /// <summary>The literals with values whose fixed parts are in the text in their order, the first of the source first.</summary>
        private static List<Pattern> Near(Patterns all, string text)
        {
            var near = new List<Pattern>();
            foreach (char c in new HashSet<char>(text))
            {
                if (!all.ByRarest.TryGetValue(c, out var list)) { continue; }
                foreach (var p in list) { if (InOrder(text, p)) { near.Add(p); } }
            }
            near.Sort((a, b) => a.Place.CompareTo(b.Place));
            return near;
        }

        /// <summary>A source text cut at its "[0]", "[1]"… (a line of Texts/Lines: at its "[name]"…).</summary>
        private static Pattern Read(string source, string form, bool line)
        {
            var parts = new List<string>();
            var names = new List<string>();
            int from = 0;
            for (int at = source.IndexOf('['); at >= 0; at = source.IndexOf('[', at + 1))
            {
                int close = source.IndexOf(']', at);
                if (close < 0) { break; }
                string name = source.Substring(at + 1, close - at - 1);
                if (name.Length == 0 || !name.All(n => char.IsDigit(n) || (line && n < 128 && char.IsLetter(n)))) { continue; }
                parts.Add(source.Substring(from, at - from));
                names.Add(name);
                from = close + 1;
                at = close;
            }
            parts.Add(source.Substring(from));
            // The space beside a value goes with a Chinese name (Phrase.Fill): asked for without it, both are found.
            if (line) { for (int i = 0; i < parts.Count; i++) { parts[i] = i == 0 ? parts[i].TrimEnd(' ') : i == parts.Count - 1 ? parts[i].TrimStart(' ') : parts[i].Trim(' '); } }
            return new Pattern
            {
                Fixed = parts.ToArray(), Names = names.ToArray(), Form = form, Words = parts.Sum(p => p.Count(Phrase.IsIdeograph)),
            };
        }
    }
}
