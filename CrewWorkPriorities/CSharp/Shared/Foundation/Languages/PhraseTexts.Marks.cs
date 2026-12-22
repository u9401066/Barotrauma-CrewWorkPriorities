using System;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>Spaces, capitals and marks where pieces of a text meet, as the language writes them (2.23.1).</summary>
    internal static partial class PhraseTexts
    {
        /// <summary>The full-width marks and what a language with spaces writes for them (<see cref="Tidy"/>).</summary>
        private const string Wide = "，、。：；！？（）「」｜【】　～";
        private static readonly string[] narrow = { ", ", ", ", ". ", ": ", "; ", "! ", "? ", " (", ")", " \"", "\"", " | ", " [", "] ", " ", "~" };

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
