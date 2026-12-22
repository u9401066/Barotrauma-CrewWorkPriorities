// 2.23.0 K5 fix (review: "!don't buy" bought): the players' answers have a grammar of their own, apart from the item requests'
// (ChatGrammar), which takes a bot's name and arguments around its verb. Pure: BCL only.
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What a chat line answers (<see cref="DecisionGrammar.Read"/>).</summary>
    internal enum DecisionKind
    {
        /// <summary>No answer in it: any other command, or ordinary chat.</summary>
        None = 0,
        /// <summary>Yes: the whole line is the command word.</summary>
        Yes,
        /// <summary>No: the command word for it, or the yes word plainly negated.</summary>
        No,
        /// <summary>A command line with an answer's word in it that is neither: nothing is done, the player is told how to answer.</summary>
        Unclear,
    }

    /// <summary>What an answer is about.</summary>
    [Flags]
    internal enum DecisionAbout
    {
        /// <summary>Nothing.</summary>
        None = 0,
        /// <summary>The purchase list.</summary>
        Purchase = 1,
        /// <summary>The operation on the player himself.</summary>
        Surgery = 2,
        /// <summary>Wiring a new device.</summary>
        Wiring = 4,
        /// <summary>What the crew asks a player to do (2.25.2): only a no.</summary>
        Help = 8,
    }

    /// <summary>One line read as an answer.</summary>
    internal readonly struct DecisionLine
    {
        /// <summary>Yes, no, or unclear.</summary>
        public readonly DecisionKind Kind;
        /// <summary>What about ("!skip": a purchase or an operation).</summary>
        public readonly DecisionAbout About;
        /// <summary>The name before ";" ("" for none): the caller checks that it is one of our bots, else the line is ordinary chat.</summary>
        public readonly string Name;

        /// <summary>A reading.</summary>
        public DecisionLine(DecisionKind kind, DecisionAbout about, string name)
        {
            Kind = kind;
            About = about;
            Name = name ?? "";
        }
    }

    /// <summary>
    /// The answers' grammar (2.23.0): a yes is only ever a line that is exactly "!" and the command word (width, case and
    /// spaces at the ends aside; a radio prefix is the channel, not the line). Anything before or after the word, a bot's
    /// name included, makes it no yes. A no may be looser: a plain negation of the yes word counts. Whether the feature is
    /// on, and whether anything was asked, is the caller's.
    /// </summary>
    internal static class DecisionGrammar
    {
        /// <summary>The longest name read before ";" (as ChatGrammar).</summary>
        private const int MaxNameLength = 32;

        /// <summary>The yes words.</summary>
        private static readonly IReadOnlyList<(string Word, DecisionAbout About)> YesWords = new[]
        {
            ("買", DecisionAbout.Purchase), ("买", DecisionAbout.Purchase), ("buy", DecisionAbout.Purchase),
            ("開刀", DecisionAbout.Surgery), ("开刀", DecisionAbout.Surgery), ("operate", DecisionAbout.Surgery),
            ("接線", DecisionAbout.Wiring), ("接线", DecisionAbout.Wiring), ("wire", DecisionAbout.Wiring),
        };

        /// <summary>The no words of their own (most Chinese ones are negated yes words).</summary>
        private static readonly IReadOnlyList<(string Word, DecisionAbout About)> NoWords = new[]
        {
            ("skip", DecisionAbout.Purchase | DecisionAbout.Surgery), ("refuse", DecisionAbout.Surgery),
            ("busy", DecisionAbout.Help), ("沒空", DecisionAbout.Help), ("没空", DecisionAbout.Help),
        };

        /// <summary>What may stand before a Chinese negation, the negations (longest first), what may stand after it, and after the word.</summary>
        private static readonly IReadOnlyList<string> Before = new[] { "先", "請", "请", "我" },
            Negations = new[] { "不要", "不用", "不必", "不想", "不", "別", "别", "勿" },
            After = new[] { "再", "先", "幫我", "帮我", "替我", "給我", "给我" },
            Tails = new[] { "了", "啦", "吧", "喔", "哦" };

        /// <summary>The words a plain English refusal is made of, and those of them that negate.</summary>
        private static readonly IReadOnlyList<string> Refusals = new[] { "do", "please", "it", "now", "yet", "me", "on", "thanks" },
            Negators = new[] { "don't", "dont", "not", "no", "never" };

        /// <summary>Reads one line (chat, or the console's with its "!").</summary>
        public static DecisionLine Read(string text)
        {
            string line = ChatGrammar.FoldWidth(text).Trim();
            int semi = line.IndexOf(';');
            if (semi > 0 && Same(line.Substring(0, semi).Trim(), "r", "radio"))
            {
                line = line.Substring(semi + 1).Trim();
                semi = line.IndexOf(';');
            }
            string name = "";
            if (semi > 0 && semi <= MaxNameLength && line.IndexOf('!', 0, semi) < 0)
            {
                name = line.Substring(0, semi).Trim();
                line = line.Substring(semi + 1).Trim();
            }
            bool bang = line.Length > 0 && line[0] == '!';
            // Without "!" only a line to a bot by name is a command at all.
            if (!bang && name.Length == 0) { return default; }
            string body = bang ? line.Substring(1).Trim() : line;
            foreach (var (word, about) in YesWords)
            {
                // Said to a bot by name it isn't the bare word: told how to answer, never taken as a yes.
                if (Same(body, word)) { return new DecisionLine(name.Length == 0 ? DecisionKind.Yes : DecisionKind.Unclear, about, name); }
            }
            foreach (var (word, about) in NoWords) { if (Same(body, word)) { return new DecisionLine(DecisionKind.No, about, name); } }
            var mentioned = Mentioned(body);
            if (mentioned == DecisionAbout.None) { return default; }
            // Wiring is a request, not a question: there is nothing to say no to.
            bool no = mentioned != DecisionAbout.Wiring && (RefusedChinese(body, mentioned) || RefusedEnglish(body, mentioned));
            return new DecisionLine(no ? DecisionKind.No : DecisionKind.Unclear, mentioned, name);
        }

        /// <summary>The text is one of the words, case ignored.</summary>
        private static bool Same(string text, params string[] words)
        {
            foreach (var w in words) { if (text.Equals(w, StringComparison.OrdinalIgnoreCase)) { return true; } }
            return false;
        }

        /// <summary>Everything the line's answer words are about: English ones as whole words, Chinese ones anywhere.</summary>
        private static DecisionAbout Mentioned(string body)
        {
            var about = DecisionAbout.None;
            var words = Words(body);
            foreach (var list in new[] { YesWords, NoWords })
            {
                foreach (var (word, a) in list)
                {
                    if (word[0] < 128 ? words.Contains(word) : body.Contains(word, StringComparison.Ordinal)) { about |= a; }
                }
            }
            return about;
        }

        /// <summary>The runs of ASCII letters and apostrophes, in lower case.</summary>
        private static List<string> Words(string body)
        {
            var words = new List<string>();
            var sb = new StringBuilder();
            foreach (char raw in body + " ")
            {
                char c = raw == '’' ? '\'' : char.ToLowerInvariant(raw);
                if ((c >= 'a' && c <= 'z') || c == '\'') { sb.Append(c); }
                else if (sb.Length > 0)
                {
                    words.Add(sb.ToString());
                    sb.Clear();
                }
            }
            return words;
        }

        /// <summary>
        /// "不買", "不要 買", "先不要買", "別再買了": a negation, the yes word, and nothing else but what goes with them. A double
        /// negation ("不要不買"), a question or anything more is no plain refusal.
        /// </summary>
        private static bool RefusedChinese(string body, DecisionAbout about)
        {
            var sb = new StringBuilder();
            foreach (char c in body) { if (!char.IsWhiteSpace(c) && !char.IsPunctuation(c)) { sb.Append(c); } }
            string s = sb.ToString();
            while (Cut(ref s, Before)) { }
            if (!Cut(ref s, Negations)) { return false; }
            while (Cut(ref s, After)) { }
            bool found = false;
            foreach (var (word, a) in YesWords)
            {
                if (a != about || !s.StartsWith(word, StringComparison.OrdinalIgnoreCase)) { continue; }
                s = s.Substring(word.Length);
                found = true;
                break;
            }
            while (Cut(ref s, Tails)) { }
            return found && s.Length == 0;
        }

        /// <summary>Takes one of the words off the start.</summary>
        private static bool Cut(ref string s, IReadOnlyList<string> words)
        {
            foreach (var w in words)
            {
                if (!s.StartsWith(w, StringComparison.Ordinal)) { continue; }
                s = s.Substring(w.Length);
                return true;
            }
            return false;
        }

        /// <summary>"don't buy", "do not buy it", "no operate": a negator and the yes word, and only the small words that go with them.</summary>
        private static bool RefusedEnglish(string body, DecisionAbout about)
        {
            foreach (char c in body) { if (c >= 128 && c != '’') { return false; } }
            bool negated = false;
            foreach (var w in Words(body))
            {
                if (Has(Negators, w)) { negated = true; }
                else if (!Has(Refusals, w) && !IsYes(w, about)) { return false; }
            }
            return negated;
        }

        /// <summary>A yes word about <paramref name="about"/>.</summary>
        private static bool IsYes(string word, DecisionAbout about)
        {
            foreach (var (w, a) in YesWords) { if (a == about && w == word) { return true; } }
            return false;
        }

        /// <summary>The list has the word.</summary>
        private static bool Has(IReadOnlyList<string> list, string word)
        {
            foreach (var w in list) { if (w == word) { return true; } }
            return false;
        }
    }
}
