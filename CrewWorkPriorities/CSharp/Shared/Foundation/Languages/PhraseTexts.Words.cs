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
        /// <summary>One literal of the source: its fixed parts in order, the values' names between them (none: a plain literal) and its text in the language.</summary>
        private sealed class Pattern
        {
            public string[] Fixed;
            public string[] Names;
            public string Form;
            /// <summary>Its own Chinese characters: with few of them it is only taken for a whole word.</summary>
            public int Words;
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

        /// <summary>The literals a language has: the plain ones by their first character, and those with values.</summary>
        private sealed class Patterns
        {
            public readonly Dictionary<char, List<Pattern>> Plain = new Dictionary<char, List<Pattern>>();
            public readonly List<Pattern> WithValues = new List<Pattern>();
        }

        private static readonly Dictionary<string, Patterns> matchers = new Dictionary<string, Patterns>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Texts looked up before: what they became, and how much of them stayed.</summary>
        private static readonly Dictionary<(string, string), Looked> looked = new Dictionary<(string, string), Looked>();
        /// <summary>The longest text cut at once (a longer one line by line, or not at all).</summary>
        private const int Longest = 600;
        /// <summary>Values inside values: at most this deep.</summary>
        private const int Deepest = 4;
        /// <summary>What an untranslated Chinese character, a sentence inside a value, one more piece and a character outside every literal cost.</summary>
        private const int RawCost = 100, SentenceCost = 40, PieceCost = 10, LooseCost = 1;

        /// <summary>A text of which more than this part would stay outside every literal is left whole.</summary>
        private const float MostLoose = 0.5f;

        /// <summary>Where a value at the end of a literal may stop, and how many of those places are tried.</summary>
        private static readonly char[] ends = { '。', '！', '？', '；', '｜', '，', '、', '）' };
        private const int EndsTried = 4;
        /// <summary>The full-width marks and what a language with spaces writes for them (<see cref="Tidy"/>).</summary>
        private const string Wide = "，、。：；！？（）「」｜【】　～";
        private static readonly string[] narrow = { ", ", ", ", ". ", ": ", "; ", "! ", "? ", " (", ")", " \"", "\"", " | ", " [", "] ", " ", "~" };

        /// <summary>A finished text in a language; itself when nothing of it is known. Never throws.</summary>
        /// <param name="remembered">False when the text is a remembered phrase's own (it would be asked about itself).</param>
        internal static string Value(string text, string language, bool remembered = true)
        {
            if (string.IsNullOrEmpty(text) || !Phrase.HasIdeograph(text) || Languages.IsSource(language)) { return text ?? ""; }
            try
            {
                // Mostly unknown: a word or two in another language wouldn't make it readable.
                var found = Look(text, language, 0, remembered);
                return found.Loose > text.Count(Phrase.IsIdeograph) * MostLoose ? text : found.Said;
            }
            catch (Exception e)
            {
                ModLog.Error("PhraseTexts.Value", e);
                return text;
            }
        }

        /// <summary>The text in the language and what stayed of it (remembered).</summary>
        private static Looked Look(string text, string language, int depth, bool remembered = true)
        {
            if (!Phrase.HasIdeograph(text)) { return new Looked { Said = text }; }
            lock (gate)
            {
                if (looked.TryGetValue((language, text), out var known)) { return known; }
            }
            var found = Find(text, language, depth, remembered);
            // A text cut off by the depth isn't remembered: from the top it can do better.
            if (depth < Deepest)
            {
                lock (gate)
                {
                    if (looked.Count > 4096) { looked.Clear(); }
                    looked[(language, text)] = found;
                }
            }
            return found;
        }

        /// <summary>The lookup itself: the tag stays, a whole literal or a remembered phrase, each line by itself, else cut.</summary>
        private static Looked Find(string text, string language, int depth, bool remembered)
        {
            int tag = Phrase.TagLength(text);
            if (tag > 0)
            {
                var rest = Look(text.Substring(tag), language, depth);
                rest.Said = text.Substring(0, tag) + rest.Said;
                return rest;
            }
            int loose = text.Count(Phrase.IsIdeograph);
            var raw = new Looked { Said = text, Cost = loose * RawCost, Loose = loose };
            string whole = Template(Phrase.Key(text), language) ?? (remembered ? PhraseBook.Find(text)?.In(language) : null);
            if (whole != null) { return whole == text ? raw : new Looked { Said = whole }; }
            if (depth >= Deepest) { return raw; }
            if (text.IndexOf('\n') >= 0)
            {
                var lines = text.Split('\n').Select(l => Look(l, language, depth)).ToList();
                return new Looked { Said = string.Join("\n", lines.Select(l => l.Said)), Cost = lines.Sum(l => l.Cost), Loose = lines.Sum(l => l.Loose) };
            }
            return text.Length > Longest ? raw : Cut(text, language, depth);
        }

        /// <summary>
        /// Cuts a text into literals, literals with values, and characters that stay, from the end to the start: at every place
        /// the cheapest way to the end is kept.
        /// </summary>
        private static Looked Cut(string text, string language, int depth)
        {
            Patterns all;
            lock (gate) { all = Matcher(language); }
            var near = all.WithValues.Where(p => InOrder(text, p)).ToList();
            var best = new Step[text.Length + 1];
            for (int i = text.Length - 1; i >= 0; i--)
            {
                var step = new Step { End = i + 1, Cost = best[i + 1].Cost + (Phrase.IsIdeograph(text[i]) ? RawCost : LooseCost) };
                if (all.Plain.TryGetValue(text[i], out var plain))
                {
                    foreach (var p in plain)
                    {
                        int end = i + p.Fixed[0].Length;
                        if (string.CompareOrdinal(text, i, p.Fixed[0], 0, p.Fixed[0].Length) != 0 || !Stands(text, i, end, p)) { continue; }
                        if (best[end].Cost + PieceCost < step.Cost) { step = new Step { Said = p.Form, End = end, Cost = best[end].Cost + PieceCost }; }
                    }
                }
                foreach (var p in near) { Try(text, i, p, language, depth, best, ref step); }
                best[i] = step;
            }
            int loose = 0;
            var sb = new StringBuilder(text.Length * 2);
            bool before = false;
            for (int i = 0; i < text.Length; i = best[i].End)
            {
                bool translated = best[i].Said != null;
                Append(sb, best[i].Said ?? text.Substring(i, 1), translated || before, language);
                before = translated;
                if (!translated && Phrase.IsIdeograph(text[i])) { loose++; }
            }
            // Nothing in it was known: its marks stay as they are too.
            return new Looked { Said = sb.Length == text.Length && sb.ToString() == text ? text : Tidy(sb.ToString(), language), Cost = best[0].Cost, Loose = loose };
        }

        /// <summary>Whether the pattern's fixed parts are in the text in their order (most are not: the cheap test first).</summary>
        private static bool InOrder(string text, Pattern p)
        {
            int at = 0;
            foreach (var part in p.Fixed)
            {
                if (part.Length == 0) { continue; }
                at = text.IndexOf(part, at, StringComparison.Ordinal);
                if (at < 0) { return false; }
                at += part.Length;
            }
            return true;
        }

        /// <summary>
        /// A literal is taken for one only where it stands by itself: between marks, spaces, digits or the text's edges. With four
        /// Chinese characters or more it may also stand inside a text, with two at its end ("製氧機空了").
        /// </summary>
        private static bool Stands(string text, int start, int end, Pattern p)
        {
            bool before = start == 0 || !Phrase.IsIdeograph(text[start - 1]) || !Phrase.IsIdeograph(text[start]);
            bool after = end >= text.Length || !Phrase.IsIdeograph(text[end]) || !Phrase.IsIdeograph(text[end - 1]);
            return (before && after) || p.Words >= 4 || (after && p.Words >= 2);
        }

        /// <summary>Tries a literal with values at a place: each value as short as it can be; the last one to the end or to the next mark.</summary>
        private static void Try(string text, int start, Pattern p, string language, int depth, Step[] best, ref Step step)
        {
            if (p.Fixed[0].Length > 0 ? string.CompareOrdinal(text, start, p.Fixed[0], 0, p.Fixed[0].Length) != 0 : start > 0 && Phrase.IsIdeograph(text[start - 1])) { return; }
            var spans = new (int From, int To)[p.Names.Length];
            int at = start + p.Fixed[0].Length;
            for (int i = 1; i < p.Fixed.Length - 1; i++)
            {
                // Values side by side: the first has it all.
                string part = p.Fixed[i], after = p.Fixed[i + 1];
                int next = part.Length == 0 ? -1 : text.IndexOf(part, at, StringComparison.Ordinal);
                if (part.Length > 0 && next < 0) { return; }
                // Only a space between two values ("Oxygen Tank 85 個"): the last one before what follows; a name has spaces too.
                if (next >= 0 && after.Length > 0 && part.Trim().Length == 0 && text.IndexOf(after, next + part.Length, StringComparison.Ordinal) is int limit && limit > 0)
                {
                    next = text.LastIndexOf(part, limit - 1, limit - next, StringComparison.Ordinal);
                }
                spans[i - 1] = (at, next < 0 ? -1 : next);
                if (next >= 0) { at = next + p.Fixed[i].Length; }
            }
            string last = p.Fixed[p.Fixed.Length - 1];
            if (last.Length > 0)
            {
                int next = text.IndexOf(last, at, StringComparison.Ordinal);
                if (next >= 0) { Close(text, start, next, next + last.Length, spans, p, language, depth, best, ref step); }
                return;
            }
            int mark = text.IndexOfAny(ends, at);
            for (int n = 0; n < EndsTried && mark >= 0; n++, mark = text.IndexOfAny(ends, mark + 1)) { Close(text, start, mark, mark, spans, p, language, depth, best, ref step); }
            Close(text, start, text.Length, text.Length, spans, p, language, depth, best, ref step);
        }

        /// <summary>The literal with its last value ending at <paramref name="lastTo"/>: taken when it is the cheapest way so far.</summary>
        private static void Close(string text, int start, int lastTo, int end, (int From, int To)[] spans, Pattern p, string language, int depth, Step[] best, ref Step step)
        {
            if (end <= start || !Stands(text, start, end, p) || (p.Weak && (start > 0 || end < text.Length))) { return; }
            int cost = best[end].Cost + PieceCost;
            if (cost >= step.Cost) { return; }
            var said = new (string, string)[p.Names.Length];
            int from = start + p.Fixed[0].Length, open = 0;
            for (int i = 0; i < said.Length; i++)
            {
                bool final = i == said.Length - 1;
                int to = final ? lastTo : spans[i].To;
                said[i] = (p.Names[i], "");
                // A run of values side by side: its first takes the text up to the next fixed part.
                if (to < 0) { continue; }
                string value = text.Substring(from, to - from), core = value.Trim();
                if (value == text) { return; }
                var there = Look(core, language, depth + 1);
                cost += there.Cost + value.Count(c => c == '。' || c == '！' || c == '？') * SentenceCost;
                // "3）" of "（船上 3）": a value doesn't close a bracket it didn't open.
                if (value.Count(c => c == '）') > value.Count(c => c == '（')) { cost += SentenceCost; }
                if (cost >= step.Cost) { return; }
                said[open] = (p.Names[open], core.Length == 0 ? value : value.Replace(core, there.Said));
                open = i + 1;
                if (!final) { from = to + p.Fixed[i + 1].Length; }
            }
            step = new Step { Said = Phrase.Fill(p.Form, said), End = end, Cost = cost };
        }

        /// <summary>Puts a piece after what is there; <paramref name="apart"/>: in a language with spaces it gets one, and a capital after a sentence.</summary>
        internal static void Append(StringBuilder sb, string piece, bool apart, string language)
        {
            if (piece.Length == 0) { return; }
            if (apart && sb.Length > 0 && !Languages.IsCjk(language) && char.IsLetterOrDigit(piece[0]))
            {
                char before = sb[sb.Length - 1];
                if (".!?".IndexOf(before) >= 0) { piece = Sentence(piece, language); }
                if (".!?,;:".IndexOf(before) >= 0 || char.IsLetterOrDigit(before)) { sb.Append(' '); }
            }
            sb.Append(piece);
        }

        /// <summary>The text with a capital, in a language that has them.</summary>
        internal static string Sentence(string text, string language) =>
            string.IsNullOrEmpty(text) || Languages.IsCjk(language) || !char.IsLower(text[0]) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);

        /// <summary>The literals of a language, made from the source's own texts of the keys that language (or its fallback) has.</summary>
        private static Patterns Matcher(string language)
        {
            if (matchers.TryGetValue(language, out var all)) { return all; }
            all = new Patterns();
            foreach (var pair in Table(Languages.Source))
            {
                if (!pair.Key.StartsWith(TextPrefix, StringComparison.OrdinalIgnoreCase)) { continue; }
                string form = Chain(language, pair.Key);
                if (form == null) { continue; }
                var p = Read(pair.Value, form);
                if (p.Names.Length > 0)
                {
                    p.Weak = p.Words == 1 && p.Fixed.Sum(f => f.Length) < 2;
                    if (p.Words > 0) { all.WithValues.Add(p); }
                    continue;
                }
                if (!all.Plain.TryGetValue(pair.Value[0], out var list)) { all.Plain[pair.Value[0]] = list = new List<Pattern>(); }
                list.Add(p);
            }
            matchers[language] = all;
            return all;
        }

        /// <summary>A source text cut at its "[0]", "[1]"….</summary>
        private static Pattern Read(string source, string form)
        {
            var parts = new List<string>();
            var names = new List<string>();
            int from = 0;
            for (int at = source.IndexOf('['); at >= 0; at = source.IndexOf('[', at + 1))
            {
                int close = source.IndexOf(']', at);
                if (close < 0) { break; }
                string name = source.Substring(at + 1, close - at - 1);
                if (name.Length == 0 || !name.All(char.IsDigit)) { continue; }
                parts.Add(source.Substring(from, at - from));
                names.Add(name);
                from = close + 1;
                at = close;
            }
            parts.Add(source.Substring(from));
            return new Pattern { Fixed = parts.ToArray(), Names = names.ToArray(), Form = form, Words = parts.Sum(p => p.Count(Phrase.IsIdeograph)) };
        }

        /// <summary>
        /// Marks and spaces as the language writes them: in a language with spaces ordinary commas, colons and brackets for the
        /// full-width ones, and one space where an empty value left two.
        /// </summary>
        internal static string Tidy(string text, string language)
        {
            if (string.IsNullOrEmpty(text) || Languages.IsCjk(language) || (text.IndexOfAny(wideMarks) < 0 && text.IndexOf("  ", StringComparison.Ordinal) < 0 && text.IndexOf(" .", StringComparison.Ordinal) < 0)) { return text ?? ""; }
            var sb = new StringBuilder(text.Length + 8);
            foreach (char c in text)
            {
                int at = Wide.IndexOf(c);
                bool space = sb.Length > 0 && sb[sb.Length - 1] == ' ';
                if (at < 0)
                {
                    // A mark that brought its space doesn't double one.
                    if (c == ' ' && (space || (sb.Length > 0 && sb[sb.Length - 1] == '('))) { continue; }
                    if ((c == ',' || c == '.' || c == '!' || c == ')') && space) { sb.Length--; }
                    sb.Append(c);
                    continue;
                }
                string mark = narrow[at];
                if (space && mark[0] == ' ') { mark = mark.Substring(1); }
                else if (space && ",.:;!?)".IndexOf(mark[0]) >= 0) { sb.Length--; }
                sb.Append(mark);
            }
            return sb.ToString().TrimEnd(' ');
        }

        private static readonly char[] wideMarks = Wide.ToCharArray();
    }
}
