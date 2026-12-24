// 2.24.0 (L1): which languages CWP speaks, and which one is used where. A language is data: a row of Texts/Languages.xml, its
// text files and their lines in filelist.xml; nothing here names one but the source (Traditional Chinese, what the code is
// written in) and English (what everyone else gets when a text is missing). Every player has one choice, "Language" at the top
// of the settings window or !lang in the chat, and it rules everything he reads: the window, the crew's lines, and on his
// machine F3 and the log file. Nothing chosen: his game's language. The choice is the player's, not the host's and not a
// setting (a preset or a reset leaves it alone): ModConfigs/CrewWorkPriorities/language.txt on his machine, sent to the server
// when he joins (App/Settings/LanguageClient.cs, Crew/Speech/PlayerLanguages.cs).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The languages CWP ships (from Texts/Languages.xml), the choice made on this machine, and the language of each kind of text.</summary>
    internal static partial class Languages
    {
        /// <summary>The language the source is written in: every text exists in it.</summary>
        public const string Source = "Traditional Chinese";
        /// <summary>What a reader gets when his language has no text.</summary>
        public const string English = "English";
        /// <summary>The word for "follow my game's language".</summary>
        public const string Auto = "auto";

        /// <summary>One row of the table.</summary>
        internal sealed class Entry
        {
            /// <summary>The game's name of the language ("Traditional Chinese").</summary>
            public string Name;
            /// <summary>The part of the file names ("TraditionalChinese").</summary>
            public string File;
            /// <summary>The language's own name ("繁體中文").</summary>
            public string Native;
            /// <summary>Everything a player may type for it, lower case.</summary>
            public HashSet<string> Words;
            /// <summary>The chat command in this language ("語言"; "" for none).</summary>
            public string Command;
            /// <summary>The language read first when a text is missing (null: English).</summary>
            public string Fallback;
            /// <summary>Written without spaces and with full-width marks.</summary>
            public bool Cjk;
        }

        /// <summary>The table (null: not read yet).</summary>
        private static List<Entry> table;
        /// <summary>The choice made on this machine (null: follow the game's language), and whether the file was read.</summary>
        private static string choice;
        private static bool choiceRead;
        /// <summary>The offered languages, and whether anyone reads another language than the source (looked at again every second).</summary>
        private static List<Entry> offered;
        private static bool wanted, consoleTranslated;
        private static long lookedAt = long.MinValue;
        private static string console = Source;

        /// <summary>A connected player reads another language than <see cref="Speech"/> (App/Wiring.cs: PlayerLanguages; false: nobody to ask).</summary>
        internal static Func<bool> OtherReaders;

        /// <summary>The language a connected player reads (App/Wiring.cs: PlayerLanguages.Of; null: the one the lines are made in).</summary>
        internal static Func<Barotrauma.Networking.Client, string> OfClient;

        /// <summary>The rows of the table (English and the source alone when it can't be read).</summary>
        internal static IReadOnlyList<Entry> All => table ??= ReadTable();

        /// <summary>The languages whose text files are there, in the table's order.</summary>
        internal static IReadOnlyList<Entry> Offered
        {
            get
            {
                if (offered == null)
                {
                    var there = All.Where(e => PhraseTexts.Has(e.Name)).ToList();
                    if (there.Count == 0) { return All; }
                    offered = there;
                }
                return offered;
            }
        }

        /// <summary>The row of a language by its name (any case); null: not in the table.</summary>
        internal static Entry Of(string name) => All.FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        /// <summary>The language is one CWP has texts in.</summary>
        internal static bool IsOffered(string name) => Offered.Any(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        /// <summary>A language's own name ("日本語"); null when it is not in the table.</summary>
        internal static string NativeName(string name) => Of(name)?.Native;

        /// <summary>Written without spaces (Chinese, Japanese).</summary>
        internal static bool IsCjk(string name) => Of(name)?.Cjk == true;

        /// <summary>The mark between two parts in a language: the Chinese one (Japanese has 、 where Chinese has ，) or the other languages'.</summary>
        internal static string Mark(string name, string chinese, string other) =>
            !IsCjk(name) ? other : name.EndsWith("Chinese", StringComparison.OrdinalIgnoreCase) ? chinese : chinese.Replace('，', '、');

        /// <summary>The language of a word a player typed: "auto", an offered language's name, or null when no language is called that.</summary>
        internal static string Parse(string word)
        {
            string w = (word ?? "").Trim().ToLowerInvariant();
            if (w.Length == 0) { return null; }
            if (w == Auto || w == "自動" || w == "自动") { return Auto; }
            return Offered.FirstOrDefault(e => e.Words.Contains(w))?.Name;
        }

        /// <summary>The game's language on this machine.</summary>
        internal static string Game
        {
            get
            {
                try { return GameSettings.CurrentConfig.Language.Value.Value; }
                catch (Exception) { return Source; }
            }
        }

        /// <summary>The choice made on this machine: a language's name, or "auto".</summary>
        internal static string Choice
        {
            get
            {
                if (!choiceRead) { choiceRead = true; choice = Named(ReadChoice()); }
                return choice ?? Auto;
            }
        }

        /// <summary>The language of what this machine shows (the settings window, F3, the log file): the choice, else the game's.</summary>
        internal static string Here => Choice == Auto ? Game : Choice;

        /// <summary>
        /// The language the crew's lines are made in: single player, the player's; a server, its game's (each player is then sent
        /// his own, PlayerLanguages). It may be a language CWP has no texts in: then English.
        /// </summary>
        internal static string Speech => GameMain.NetworkMember == null ? Here : Game;

        /// <summary>The language of F3 and the log file on this machine.</summary>
        internal static string Console
        {
            get { Look(); return console; }
        }

        /// <summary>The console is in another language than the source, so its lines are looked up.</summary>
        internal static bool ConsoleTranslated
        {
            get { Look(); return consoleTranslated; }
        }

        /// <summary>
        /// Someone reads another language than the source: lines then remember what they are made of. False in an all Traditional
        /// Chinese game, where no line is looked up or changed at all. Looked at again once a second.
        /// </summary>
        internal static bool Wanted
        {
            get { Look(); return wanted; }
        }

        /// <summary>Looks at who reads what, at most once a second.</summary>
        private static void Look()
        {
            long now = Environment.TickCount64;
            if (lookedAt != long.MinValue && now - lookedAt < 1000) { return; }
            // First: what is asked below may log, and a line asks this again.
            lookedAt = now;
            try
            {
                console = Here;
                consoleTranslated = !IsSource(console);
                wanted = consoleTranslated || !IsSource(Speech) || (OtherReaders?.Invoke() ?? false);
            }
            catch (Exception e) { ModLog.Error("Languages.Look", e); }
        }

        /// <summary>The language is the one the source is written in.</summary>
        internal static bool IsSource(string name) => Source.Equals(name, StringComparison.OrdinalIgnoreCase);

        /// <summary>The language read before English when a text is missing (null: English at once).</summary>
        internal static string FallbackOf(string name) => Of(name)?.Fallback;

        /// <summary>A choice as a language's name; null for "auto", nothing, or a language that is not offered.</summary>
        internal static string Named(string word)
        {
            string name = Parse(word);
            return name == Auto ? null : name;
        }

        /// <summary>The player of this machine chose a language ("auto": his game's). Kept in his file; true when it changed.</summary>
        internal static bool Choose(string language)
        {
            string name = Named(language), before = Choice;
            choice = name;
            Changed();
            if ((name ?? Auto) == before) { return false; }
            WriteChoice(name ?? Auto);
            return true;
        }

        /// <summary>A choice or the settings changed: the next question looks again, and the looked-up texts are dropped.</summary>
        internal static void Changed()
        {
            lookedAt = long.MinValue;
            offered = null;
            PhraseTexts.Forget();
        }
    }
}
