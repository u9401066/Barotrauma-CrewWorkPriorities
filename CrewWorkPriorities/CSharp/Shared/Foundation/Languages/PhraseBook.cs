using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the last texts were made of, by the text itself (2.23.1): written by Lines.Get, Worded.Join and LineText while
    /// the lines are said in another language, read when a text is said. Bounded: the oldest are forgotten, and a
    /// forgotten text is still looked up by its words.
    /// </summary>
    internal static class PhraseBook
    {
        /// <summary>How many texts are remembered.</summary>
        private const int Kept = 1024;
        /// <summary>How many of the latest are looked for inside a longer text.</summary>
        private const int Searched = 160;

        private static readonly Dictionary<string, Phrase> known = new Dictionary<string, Phrase>(StringComparer.Ordinal);
        private static readonly LinkedList<string> order = new LinkedList<string>();
        /// <summary>Lines are logged from more than one thread.</summary>
        private static readonly object gate = new object();

        /// <summary>Remembers a phrase by its text (the latest of the same text wins).</summary>
        internal static void Note(Phrase phrase)
        {
            if (phrase == null || phrase.Text.Length == 0) { return; }
            lock (gate)
            {
                if (!known.ContainsKey(phrase.Text)) { order.AddLast(phrase.Text); }
                known[phrase.Text] = phrase;
                while (order.Count > Kept)
                {
                    known.Remove(order.First.Value);
                    order.RemoveFirst();
                }
            }
        }

        /// <summary>
        /// For a line put together before its call (a variable, one of two texts): <c>PhraseBook.Text($"…")</c> is the text, and
        /// what it is made of is remembered, so that its values are never taken for its words.
        /// </summary>
        internal static string Text(LineText text) => text.Noted();

        /// <summary>The phrase of exactly this text; null: not remembered.</summary>
        internal static Phrase Find(string text)
        {
            if (string.IsNullOrEmpty(text)) { return null; }
            lock (gate) { return known.TryGetValue(text, out var phrase) ? phrase : null; }
        }

        /// <summary>
        /// The phrase of a text about to be said: the remembered one; else the remembered phrases found inside it (two lines put
        /// together with + or in a list) with the words between them; else the text by its words. Never null.
        /// </summary>
        internal static Phrase Of(string text) => Find(text) ?? Inside(text ?? "") ?? Phrase.Raw(text);

        /// <summary>
        /// A text about to be said, in a language (none given: the one the lines are made in): from its parts or its words. When
        /// everyone reads Traditional Chinese, and when anything fails, the text as it is: a line is never lost.
        /// </summary>
        internal static string Said(string text, string language = null)
        {
            if (string.IsNullOrEmpty(text) || !Languages.Wanted) { return text; }
            try
            {
                return As(Of(text), text, language ?? Languages.Speech);
            }
            catch (Exception e)
            {
                ModLog.Error("PhraseBook.Said", e);
                return text;
            }
        }

        /// <summary>A phrase as a line of its own in a language; <paramref name="text"/>, the text as built, when that gives nothing.</summary>
        internal static string As(Phrase phrase, string text, string language)
        {
            string said = phrase.In(language);
            if (string.IsNullOrWhiteSpace(said)) { return text; }
            // A line that starts with a name keeps the name as it is written.
            return said[0] == text[0] ? said : PhraseTexts.Sentence(said, language);
        }

        /// <summary>The text as a row of remembered phrases and the words between them; null when none is in it.</summary>
        private static Phrase Inside(string text)
        {
            var latest = new List<Phrase>(Searched);
            lock (gate)
            {
                for (var node = order.Last; node != null && latest.Count < Searched; node = node.Previous)
                {
                    if (node.Value.Length > 3 && node.Value.Length < text.Length) { latest.Add(known[node.Value]); }
                }
            }
            var found = new List<(int At, Phrase Phrase)>();
            foreach (var p in latest.OrderByDescending(p => p.Text.Length))
            {
                int at = text.IndexOf(p.Text, StringComparison.Ordinal);
                if (at >= 0 && !found.Any(f => at < f.At + f.Phrase.Text.Length && f.At < at + p.Text.Length)) { found.Add((at, p)); }
            }
            if (found.Count == 0) { return null; }
            var parts = new List<Phrase>();
            int from = 0;
            foreach (var (at, phrase) in found.OrderBy(f => f.At))
            {
                if (at > from) { parts.Add(Phrase.Raw(text.Substring(from, at - from))); }
                parts.Add(phrase);
                from = at + phrase.Text.Length;
            }
            if (from < text.Length) { parts.Add(Phrase.Raw(text.Substring(from))); }
            return Phrase.Row(parts, "", "", text);
        }

        /// <summary>Round start: nothing of the last round is asked for again.</summary>
        internal static void Forget()
        {
            lock (gate)
            {
                known.Clear();
                order.Clear();
            }
        }
    }
}
