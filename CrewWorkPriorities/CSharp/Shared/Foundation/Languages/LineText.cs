// 2.23.1 (L1): how an interpolated string keeps its parts. The overloads of Speech.Say, SayTo and Ack that take a LineText are chosen by the compiler for $"…" at the call (an interpolated string prefers a handler to string); a
// plain string, a variable, $"…" + "…" and a ?: go to the string overload as before. Checked with the compiler LuaCs uses in
// the game (Roslyn 4.14, C# 13) and with the tools' (C# 10).
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The interpolated string handler of CWP's lines: builds the same text as <c>$"…"</c>, and (only while the lines are said in another
    /// language) the template with "[0]", "[1]"… in the values' places. <see cref="Noted"/> gives the text and remembers both.
    /// </summary>
    [InterpolatedStringHandler]
    internal ref struct LineText
    {
        private DefaultInterpolatedStringHandler text;
        private readonly StringBuilder template;
        private readonly List<string> values;

        public LineText(int literalLength, int formattedCount)
        {
            text = new DefaultInterpolatedStringHandler(literalLength, formattedCount);
            bool keep = Languages.Wanted;
            template = keep ? new StringBuilder(literalLength + formattedCount * 3) : null;
            values = keep ? new List<string>(formattedCount) : null;
        }

        public void AppendLiteral(string value)
        {
            text.AppendLiteral(value);
            template?.Append(value);
        }

        public void AppendFormatted<T>(T value) => AppendFormatted(value, 0, null);

        public void AppendFormatted<T>(T value, string format) => AppendFormatted(value, 0, format);

        public void AppendFormatted<T>(T value, int alignment) => AppendFormatted(value, alignment, null);

        public void AppendFormatted<T>(T value, int alignment, string format)
        {
            if (template == null)
            {
                text.AppendFormatted(value, alignment, format);
                return;
            }
            string s = (value is IFormattable f ? f.ToString(format, null) : value?.ToString()) ?? "";
            text.AppendFormatted(s, alignment);
            template.Append('[').Append(values.Count).Append(']');
            values.Add(s);
        }

        /// <summary>The finished text; what it is made of is remembered when someone may need it in another language.</summary>
        public string Noted()
        {
            string done = text.ToStringAndClear();
            // A text that is one of its own values ($"{why}") says nothing new about itself.
            if (template != null && !values.Contains(done)) { PhraseBook.Note(Phrase.Literal(template.ToString(), values, done)); }
            return done;
        }
    }
}
