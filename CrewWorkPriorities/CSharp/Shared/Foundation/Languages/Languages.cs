// 2.23.1 (L1): the language the crew's lines are said in, below the speech (Foundation cannot see Crew/Speech/Lines.cs).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The language of the lines (2.23.1): &lt;Speech language&gt;, else the game's. The source is written in Traditional Chinese,
    /// so in that language nothing is looked up; every other one reads its texts, and English where it has none.
    /// </summary>
    internal static class Languages
    {
        /// <summary>The language the source is written in: every text exists in it.</summary>
        public const string Source = "Traditional Chinese";
        /// <summary>What a reader gets when his language has no text.</summary>
        public const string English = "English";

        /// <summary>&lt;Speech language&gt;: "auto" (the game's language) or a language's name.</summary>
        public static string SpeechSetting = "auto";

        /// <summary>The language lines are said in (it may be one CWP has no texts in: then English).</summary>
        internal static string Speech =>
            string.IsNullOrEmpty(SpeechSetting) || SpeechSetting.Equals("auto", StringComparison.OrdinalIgnoreCase) ? Game : SpeechSetting;

        /// <summary>The game's language in this process (the server's: it says the lines).</summary>
        internal static string Game
        {
            get
            {
                try { return GameSettings.CurrentConfig.Language.Value.Value; }
                catch (Exception) { return Source; }
            }
        }

        /// <summary>The lines are said in another language than the source: they then remember what they are made of.</summary>
        internal static bool Wanted => !IsSource(Speech);

        /// <summary>The language is the one the source is written in.</summary>
        internal static bool IsSource(string name) => Source.Equals(name, StringComparison.OrdinalIgnoreCase);

        /// <summary>Written without spaces and with full-width marks (Chinese, Japanese).</summary>
        internal static bool IsCjk(string name) =>
            name != null && (name.IndexOf("Chinese", StringComparison.OrdinalIgnoreCase) >= 0 || name.Equals("Japanese", StringComparison.OrdinalIgnoreCase));

        /// <summary>The language read before English when a text is missing: a Chinese reader gets the source's own.</summary>
        internal static string FallbackOf(string name) => IsCjk(name) && !name.Equals("Japanese", StringComparison.OrdinalIgnoreCase) ? Source : null;
    }
}
