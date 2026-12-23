using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.25.0: the same line with other numbers is looked up once. A lookup by words costs milliseconds and most lines of a log
    /// differ from an earlier one in their numbers only, so a text is looked up by its shape: every number in it stands as a digit of
    /// another script (so spaces and marks fall as beside a number), and the numbers are put back into what comes out.
    /// </summary>
    internal static partial class PhraseTexts
    {
        /// <summary>Where the digits of other scripts begin, ten each: one stands for one number of the text.</summary>
        private static readonly char[] scripts = { '\u0660', '\u06F0', '\u07C0', '\u0966', '\u09E6', '\u0A66', '\u0AE6', '\u0B66', '\u0BE6', '\u0C66', '\u0CE6', '\u0D66' };

        /// <summary>The numbers of the text being looked up now, in order.</summary>
        [ThreadStatic] private static List<string> numbers;
        /// <summary>Something with its own numbers went into the text being looked up: it holds for this text only.</summary>
        [ThreadStatic] private static bool exact;

        private static bool IsDigit(char c) => c >= '0' && c <= '9';
        private static bool HasDigit(string text)
        {
            foreach (char c in text) { if (IsDigit(c)) { return true; } }
            return false;
        }

        /// <summary>The text with a mark for every number; null: it has none, too many, or a literal or a name with a number of its own.</summary>
        private static string ShapeOf(string text, string language, Set set)
        {
            if (!HasDigit(text)) { return null; }
            Patterns all;
            lock (gate) { all = Matcher(language, set); }
            foreach (var p in all.Numbered) { if (InOrder(text, p)) { return null; } }
            for (int i = 0; i < text.Length; i++)
            {
                if (MarkOf(text[i]) >= 0) { return null; }
                foreach (string name in GameNames.At(text, i)) { if (HasDigit(name)) { return null; } }
            }
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length;)
            {
                int from = i;
                while (i < text.Length && IsDigit(text[i])) { i++; }
                if (i == from) { sb.Append(text[i++]); continue; }
                if (numbers.Count >= scripts.Length * 10) { numbers.Clear(); return null; }
                sb.Append((char)(scripts[numbers.Count / 10] + numbers.Count % 10));
                numbers.Add(text.Substring(from, i - from));
            }
            return sb.ToString();
        }

        /// <summary>The number a mark stands for; -1: no mark.</summary>
        private static int MarkOf(char c)
        {
            if (c < scripts[0] || c > scripts[scripts.Length - 1] + 9) { return -1; }
            for (int s = 0; s < scripts.Length; s++) { if (c >= scripts[s] && c < scripts[s] + 10) { return s * 10 + c - scripts[s]; } }
            return -1;
        }

        /// <summary>The numbers back in their places.</summary>
        private static string Unshaped(string text)
        {
            if (numbers == null || numbers.Count == 0) { return text; }
            var sb = new StringBuilder(text.Length + 16);
            foreach (char c in text)
            {
                int at = MarkOf(c);
                if (at >= 0 && at < numbers.Count) { sb.Append(numbers[at]); } else { sb.Append(c); }
            }
            return sb.ToString();
        }

        /// <summary>A remembered phrase of a text or of a part of it, in a language; null: none.</summary>
        private static string Remembered(string text, string language, Set set)
        {
            string real = Unshaped(text);
            var phrase = PhraseBook.Find(real);
            if (phrase == null) { return null; }
            if (real.Length != text.Length || real != text) { exact = true; }
            // Its own lookups are another text's: this one's numbers are needed again after it.
            var kept = numbers;
            bool was = exact;
            numbers = null;
            try { return phrase.In(language, set); }
            finally { (numbers, exact) = (kept, was); }
        }
    }
}
