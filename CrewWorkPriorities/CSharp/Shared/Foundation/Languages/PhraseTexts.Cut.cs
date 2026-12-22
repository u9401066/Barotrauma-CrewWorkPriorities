using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Cutting a finished text into the literals and names it is made of (2.23.1), the cheapest way to its end from every place.
    /// </summary>
    internal static partial class PhraseTexts
    {
        /// <summary>One text being cut: how, and the cheapest way found so far from each place to the end.</summary>
        private sealed class Cutting
        {
            public string Text, Language;
            public Set Set;
            public int Depth;
            public Step[] Best;
            /// <summary>Where a known name begins or ends: words stand by themselves beside it ("船上指揮室").</summary>
            public bool[] Edge;
        }

        /// <summary>
        /// Cuts a text into literals, literals with values, names, and characters that stay, from the end to the start: at every
        /// place the cheapest way to the end is kept.
        /// </summary>
        private static Looked Cut(string text, string language, Set set, int depth)
        {
            Patterns all;
            lock (gate) { all = Matcher(language, set); }
            var near = Near(all, text);
            work += text.Length * (near.Count + 1);
            var c = new Cutting { Text = text, Language = language, Set = set, Depth = depth, Best = new Step[text.Length + 1], Edge = Edges(text) };
            for (int i = text.Length - 1; i >= 0; i--)
            {
                var step = new Step { End = i + 1, Cost = c.Best[i + 1].Cost + (Phrase.IsIdeograph(text[i]) ? RawCost : LooseCost) };
                // "（見 [CWP 收納]）": a tag is what a log is searched for, the same in every language: it stays, or a literal has it.
                if (text[i] == '[' && Phrase.TagEnd(text, i) is int tag && tag > 0)
                {
                    step = new Step { Said = text.Substring(i, tag - i), End = tag, Cost = c.Best[tag].Cost + text.Skip(i).Take(tag - i).Sum(x => Phrase.IsIdeograph(x) ? RawCost : LooseCost) };
                }
                else if (InTag(text, i))
                {
                    c.Best[i] = new Step { End = i + 1, Cost = Never };
                    continue;
                }
                // The names before the words: at the same cost the name stays whole.
                foreach (string name in GameNames.At(text, i))
                {
                    int end = i + name.Length, cost = c.Best[end].Cost + PieceCost;
                    if (cost < step.Cost && StandsName(text, i, end)) { step = new Step { Said = GameNames.In(name, language) ?? name, End = end, Cost = cost }; }
                }
                if (all.Plain.TryGetValue(text[i], out var plain))
                {
                    foreach (var p in plain)
                    {
                        int end = i + p.Fixed[0].Length;
                        if (string.CompareOrdinal(text, i, p.Fixed[0], 0, p.Fixed[0].Length) != 0 || !Stands(c, i, end, p)) { continue; }
                        int cost = c.Best[end].Cost + PieceCost;
                        if (cost < step.Cost) { step = new Step { Said = p.Form, End = end, Cost = cost }; }
                    }
                }
                foreach (var p in near) { if (p.Fixed[0].Length == 0 || p.Fixed[0][0] == text[i]) { Try(c, i, p, ref step); } }
                c.Best[i] = step;
            }
            return Joined(c);
        }

        /// <summary>The place is inside a "[CWP tag]", after its first character.</summary>
        private static bool InTag(string text, int at)
        {
            int open = text.LastIndexOf("[CWP", at, StringComparison.Ordinal);
            return open >= 0 && open < at && at < Phrase.TagEnd(text, open);
        }

        /// <summary>The pieces of the cheapest way in a row.</summary>
        private static Looked Joined(Cutting c)
        {
            int loose = 0;
            var sb = new StringBuilder(c.Text.Length * 2);
            bool before = false;
            for (int i = 0; i < c.Text.Length; i = c.Best[i].End)
            {
                bool translated = c.Best[i].Said != null;
                Append(sb, c.Best[i].Said ?? c.Text.Substring(i, 1), translated || before, c.Language);
                before = translated;
                if (!translated && Phrase.IsIdeograph(c.Text[i])) { loose++; }
                // A tag stays by itself: it is none of the words that were found.
                else if (translated && c.Text[i] == '[' && Phrase.TagEnd(c.Text, i) == c.Best[i].End) { loose += c.Best[i].Said.Count(Phrase.IsIdeograph); }
            }
            // Nothing in it was known: its marks stay as they are too.
            string said = sb.ToString();
            return new Looked { Said = said == c.Text ? c.Text : Tidy(said, c.Language), Cost = c.Best[0].Cost, Loose = loose };
        }

        /// <summary>The places where a known name begins or ends (the longest from the left).</summary>
        private static bool[] Edges(string text)
        {
            var edge = new bool[text.Length + 1];
            for (int i = 0; i < text.Length;)
            {
                string name = GameNames.At(text, i).FirstOrDefault(n => StandsName(text, i, i + n.Length));
                if (name == null)
                {
                    i++;
                    continue;
                }
                edge[i] = edge[i + name.Length] = true;
                i += name.Length;
            }
            return edge;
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

        /// <summary>Words begin or end at a place: the text's edge, a mark, a space, a digit or a known name beside it.</summary>
        private static bool Alone(Cutting c, int at) =>
            at <= 0 || at >= c.Text.Length || c.Edge[at] || !Phrase.IsIdeograph(c.Text[at - 1]) || !Phrase.IsIdeograph(c.Text[at]);

        /// <summary>
        /// A literal is taken for one only where it stands by itself (<see cref="Alone"/>). With four Chinese
        /// characters or more it may also stand inside a text, with two at its end ("製氧機空了").
        /// </summary>
        private static bool Stands(Cutting c, int start, int end, Pattern p)
        {
            bool after = Alone(c, end);
            return (after && Alone(c, start)) || p.Words >= 4 || (after && p.Words >= 2);
        }

        /// <summary>A name of one or two characters is only one between marks, spaces, kana or edges; a longer one also inside a sentence.</summary>
        private static bool StandsName(string text, int start, int end) =>
            end - start > 2 || ((start == 0 || !Phrase.IsIdeograph(text[start - 1])) && (end >= text.Length || !Phrase.IsIdeograph(text[end])));

        /// <summary>Where a fixed part comes next; one that closes a bracket: past the brackets the value before it opened itself.</summary>
        private static int Next(string text, string part, int from)
        {
            int first = text.IndexOf(part, from, StringComparison.Ordinal);
            if (first < 0 || part[0] != '）') { return first; }
            int open = 0;
            for (int i = from; i < text.Length; i++)
            {
                if (text[i] == '（') { open++; }
                else if (text[i] == '）' && open-- == 0) { return string.CompareOrdinal(text, i, part, 0, part.Length) == 0 ? i : first; }
            }
            return first;
        }

        /// <summary>
        /// A long text as one literal with its values ("出港前整備：[0]。[1]。"), each value looked up by itself; null when it is
        /// none. Cheap: only literals that begin where the text begins and end where it ends.
        /// </summary>
        private static Looked? Whole(string text, string language, Set set, int depth)
        {
            Patterns all;
            lock (gate) { all = Matcher(language, set); }
            var c = new Cutting { Text = text, Language = language, Set = set, Depth = depth, Best = new Step[text.Length + 1], Edge = new bool[text.Length + 1] };
            for (int i = 0; i < text.Length; i++) { c.Best[i].Cost = Never; }
            var step = new Step { Cost = Never };
            foreach (var p in all.WithValues)
            {
                if (p.Fixed[0].Length > 1 && text.StartsWith(p.Fixed[0], StringComparison.Ordinal) && text.EndsWith(p.Fixed[p.Fixed.Length - 1], StringComparison.Ordinal) && InOrder(text, p)) { Try(c, 0, p, ref step); }
            }
            return step.Said == null ? (Looked?)null : new Looked { Said = Tidy(step.Said, language), Cost = step.Cost, Loose = step.Cost / RawCost };
        }

        /// <summary>Tries a literal with values at a place: each value as short as it can be; the last one to the end or to the next mark.</summary>
        private static void Try(Cutting c, int start, Pattern p, ref Step step)
        {
            string text = c.Text;
            if (p.Fixed[0].Length > 0 ? string.CompareOrdinal(text, start, p.Fixed[0], 0, p.Fixed[0].Length) != 0 : !Alone(c, start)) { return; }
            var spans = new (int From, int To)[p.Names.Length];
            int at = start + p.Fixed[0].Length;
            for (int i = 1; i < p.Fixed.Length - 1; i++)
            {
                // Values side by side: the first has it all.
                string part = p.Fixed[i], after = p.Fixed[i + 1];
                int next = part.Length == 0 ? -1 : Next(text, part, at);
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
                int next = Next(text, last, at);
                if (next >= 0) { Close(c, start, next, next + last.Length, spans, p, ref step); }
                return;
            }
            int mark = text.IndexOfAny(ends, at);
            for (int n = 0; n < EndsTried && mark >= 0; n++, mark = text.IndexOfAny(ends, mark + 1)) { Close(c, start, mark, mark, spans, p, ref step); }
            Close(c, start, text.Length, text.Length, spans, p, ref step);
        }

        /// <summary>A way that costs more than the one found, or as much without reaching further: the longest piece says the most.</summary>
        private static bool Dearer(int cost, int end, Step found) => cost > found.Cost || (cost == found.Cost && end <= found.End);

        /// <summary>The literal with its last value ending at <paramref name="lastTo"/>: taken when it is the cheapest way so far.</summary>
        private static void Close(Cutting c, int start, int lastTo, int end, (int From, int To)[] spans, Pattern p, ref Step step)
        {
            string text = c.Text;
            if (end <= start || !Stands(c, start, end, p) || (p.Weak && (start > 0 || end < text.Length))) { return; }
            int cost = c.Best[end].Cost + PieceCost;
            if (Dearer(cost, end, step)) { return; }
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
                // "[0] 秒" is a number of seconds, not a sentence before one.
                int marks = value.Count(m => m == '，' || m == '；' || m == '：' || m == '｜');
                if (marks > 0 && p.Words <= 2 && p.Fixed[0].Length == 0 && i == 0) { return; }
                cost += marks * PieceCost;
                var there = Look(core, c.Language, c.Set, c.Depth + 1);
                // A value mostly unknown stays whole: it is another text, not this line's words.
                int words = core.Count(Phrase.IsIdeograph);
                if (there.Loose > words * MostLoose) { there = new Looked { Said = core, Cost = words * RawCost }; }
                cost += there.Cost + value.Count(m => m == '。' || m == '！' || m == '？') * SentenceCost;
                // "3）" of "（船上 3）": a value doesn't close a bracket it didn't open.
                if (value.Count(m => m == '）') != value.Count(m => m == '（')) { cost += BracketCost; }
                if (Dearer(cost, end, step)) { return; }
                said[open] = (p.Names[open], core.Length == 0 ? value : value.Replace(core, there.Said));
                open = i + 1;
                if (!final) { from = to + p.Fixed[i + 1].Length; }
            }
            step = new Step { Said = Phrase.Fill(p.Form, said), End = end, Cost = cost };
        }
    }
}
