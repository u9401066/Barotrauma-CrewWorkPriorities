// 2.24.0 (L1): F3 and the log file in the language chosen on this machine. The code goes on writing Traditional Chinese; a line
// is put into that language here, once, on its way to the console and the file (Texts/Log/*.xml, keyed by the literal's own
// words). The [CWP tag] at its start and the numbers stay: they are what a log is searched for. No text: English, else as it is.
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The console's lines given as <c>$"…"</c> (their parts are kept, <see cref="LineText"/>), and their language.</summary>
    internal static partial class Log
    {
        /// <inheritdoc cref="Problem(LogArea, string)"/>
        public static void Problem(LogArea area, LineText text) => Problem(area, text.Noted());

        /// <inheritdoc cref="Problem(LogArea, string, Color)"/>
        public static void Problem(LogArea area, LineText text, Color color) => Problem(area, text.Noted(), color);

        /// <inheritdoc cref="Key(LogArea, string, Color?)"/>
        public static void Key(LogArea area, LineText text, Color? color = null) => Key(area, text.Noted(), color);

        /// <inheritdoc cref="Detail(LogArea, string, Color?)"/>
        public static void Detail(LogArea area, LineText text, Color? color = null) => Detail(area, text.Noted(), color);

        /// <inheritdoc cref="Line(string, Color?, bool)"/>
        public static void Line(LineText text, Color? color = null, bool debugOnly = false) => Line(text.Noted(), color, debugOnly);

        /// <inheritdoc cref="Report(string, Color?)"/>
        public static void Report(LineText text, Color? color = null) => Report(text.Noted(), color);

        /// <summary>
        /// The line in the console's language; as written when that is Traditional Chinese, unknown, or anything fails. By what it
        /// was built from (hundredths of a millisecond); a problem or key line that was put together otherwise also by its words
        /// (2.25.0: only then, it takes milliseconds), a detail line (thousands a round, no texts of their own yet) not. What a helper puts into
        /// its own line ("[CWP 搬運] name：text") is one of the console's texts too: looked up among the crew's words alone, it came out half
        /// Chinese, half English (2.26.1).
        /// </summary>
        private static string InConsoleLanguage(LogLevel level, string text)
        {
            if (!Languages.ConsoleTranslated) { return text; }
            try
            {
                bool shown = level is LogLevel.Problem or LogLevel.Key;
                string language = Languages.Console, said = PhraseBook.Find(text)?.Known(language, shown ? PhraseTexts.Set.Log : PhraseTexts.Set.Said);
                if (said == null && shown) { said = PhraseTexts.Value(text, language, set: PhraseTexts.Set.Log); }
                return string.IsNullOrEmpty(said) ? text : said;
            }
            catch (Exception) { return text; }
        }
    }
}
