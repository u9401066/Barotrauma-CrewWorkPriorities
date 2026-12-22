// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills ChatGrammar.TryParse to SPEC §5.1; the types
// are frozen, members appended). Pure: BCL only.
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What a player's chat command asks for (SPEC §5.1).</summary>
    internal enum RequestVerb
    {
        /// <summary>Not a command (ordinary chat: left alone).</summary>
        None = 0,
        /// <summary>"!拿 / !bring / !get / !fetch &lt;item&gt; [n]": bring that many of an item to the player.</summary>
        Bring,
        /// <summary>"!做 / !craft &lt;item&gt; [n]": craft it (P3's planner) and bring it.</summary>
        Craft,
        /// <summary>"!缺 / !need": bring what the recipe at the fabricator the player stands at lacks.</summary>
        Need,
        /// <summary>"!取消 / !cancel": drop the player's open requests.</summary>
        Cancel,
        /// <summary>"!狀態 / !status": what the crew is doing at home now (the docked summary, to that player).</summary>
        Status,
        /// <summary>"!說明 / !help": the commands, to that player.</summary>
        Help,
        /// <summary>2.23.0 K5: "!買 / !buy": buys the purchase list that was asked about.</summary>
        Buy,
        /// <summary>2.23.0 K5: "!不買 / !skip": no to the open question (the purchase list; "!skip" also an operation).</summary>
        Skip,
        /// <summary>2.23.0 K5: "!開刀 / !operate": the patient agrees to the operation he was asked about.</summary>
        Operate,
        /// <summary>2.23.0 K5: "!不開刀 / !refuse": the patient refuses it.</summary>
        Refuse,
        /// <summary>2.23.0 K5: "!接線 / !wire": wire the new device the player stands at.</summary>
        Wire,
    }

    /// <summary>One parsed chat command: the verb, the item words as typed, the count, and the bot it names (if any).</summary>
    internal readonly struct ChatRequest
    {
        /// <summary>The verb.</summary>
        public readonly RequestVerb Verb;
        /// <summary>The item words as typed, trimmed ("" for verbs without an item).</summary>
        public readonly string Item;
        /// <summary>How many (1 when not given; clamped by the caller to &lt;HomeFixes requestmax&gt;).</summary>
        public readonly int Count;
        /// <summary>The bot's name before "；" or ";" or after "@" ("" for whoever is best placed).</summary>
        public readonly string Addressee;

        /// <summary>
        /// The command began with "!" or "！". Without it only the "Name;" form reads as a command, and the caller must then
        /// find a managed bot of that name (otherwise it is ordinary chat with a semicolon).
        /// </summary>
        public readonly bool Bang;

        /// <summary>Builds a request.</summary>
        public ChatRequest(RequestVerb verb, string item, int count, string addressee, bool bang = true)
        {
            Verb = verb;
            Item = item ?? "";
            Count = count < 1 ? 1 : count;
            Addressee = addressee ?? "";
            Bang = bang;
        }

        /// <summary>Not a command.</summary>
        public bool IsNone => Verb == RequestVerb.None;
    }

    /// <summary>
    /// The chat grammar of SPEC §5.1: a line whose first character is "!" or "！" (or the "Name;" / "Name；" form, where the
    /// prefix is optional), a zh-TW or English verb (width and case ignored; Chinese verbs need no space after them), the item
    /// words, and an optional trailing count (ASCII or full-width digits, "x5", "×5"). The bot may be named first
    /// ("!Brady 拿 鋼"), after "@" ("!拿 鋼 @Brady") or before ";" ("Brady; 拿 鋼"); the caller checks the name.
    /// </summary>
    internal static class ChatGrammar
    {
        /// <summary>The longest bot name read before ";" (longer: ordinary chat with a semicolon).</summary>
        private const int MaxNameLength = 32;
        /// <summary>How many words a leading bot name may have ("!Mary Ann 拿 鋼").</summary>
        private const int MaxNameWords = 3;
        /// <summary>The largest count read (the caller clamps it to requestmax and says so).</summary>
        private const int MaxCount = 9999;

        /// <summary>The Chinese verbs, matched as a prefix, longest first (Traditional and Simplified).</summary>
        private static readonly IReadOnlyList<(string Word, RequestVerb Verb)> CjkVerbs = new[]
        {
            // 2.23.0 K5: the answers to the crew's questions ("不開刀" before "開刀" is only for the reader: they are prefixes).
            ("不開刀", RequestVerb.Refuse), ("不开刀", RequestVerb.Refuse), ("開刀", RequestVerb.Operate), ("开刀", RequestVerb.Operate),
            ("不買", RequestVerb.Skip), ("不买", RequestVerb.Skip), ("買", RequestVerb.Buy), ("买", RequestVerb.Buy),
            ("接線", RequestVerb.Wire), ("接线", RequestVerb.Wire),
            ("給我", RequestVerb.Bring), ("给我", RequestVerb.Bring), ("缺料", RequestVerb.Need), ("製作", RequestVerb.Craft),
            ("制作", RequestVerb.Craft), ("說明", RequestVerb.Help), ("说明", RequestVerb.Help), ("幫助", RequestVerb.Help),
            ("帮助", RequestVerb.Help), ("狀態", RequestVerb.Status), ("状态", RequestVerb.Status), ("家裡", RequestVerb.Status),
            ("家里", RequestVerb.Status), ("取消", RequestVerb.Cancel), ("拿", RequestVerb.Bring), ("送", RequestVerb.Bring),
            ("要", RequestVerb.Bring), ("做", RequestVerb.Craft), ("缺", RequestVerb.Need), ("?", RequestVerb.Help),
        };

        /// <summary>The English verbs, matched as a whole word, case ignored.</summary>
        private static readonly IReadOnlyList<(string Word, RequestVerb Verb)> EnglishVerbs = new[]
        {
            ("bring", RequestVerb.Bring), ("get", RequestVerb.Bring), ("fetch", RequestVerb.Bring), ("give", RequestVerb.Bring),
            ("craft", RequestVerb.Craft), ("make", RequestVerb.Craft), ("need", RequestVerb.Need), ("missing", RequestVerb.Need),
            ("cancel", RequestVerb.Cancel), ("status", RequestVerb.Status), ("home", RequestVerb.Status), ("help", RequestVerb.Help),
            ("buy", RequestVerb.Buy), ("skip", RequestVerb.Skip), ("operate", RequestVerb.Operate), ("refuse", RequestVerb.Refuse),
            ("wire", RequestVerb.Wire),
        };

        /// <summary>
        /// Parses one chat line. False (and <paramref name="request"/> None) for anything that is not a command, so ordinary
        /// chat is never touched. Full-width letters, digits and punctuation count as their ASCII forms (NFKC; with
        /// <paramref name="foldWidth"/>, &lt;HomeFixes widthfold&gt;, folded here first: <see cref="FoldWidth"/>).
        /// </summary>
        public static bool TryParse(string text, out ChatRequest request, bool foldWidth)
        {
            request = default;
            if (string.IsNullOrWhiteSpace(text)) { return false; }
            string line = (foldWidth ? FoldWidth(text) : text).Normalize(NormalizationForm.FormKC).Trim();
            // Vanilla's radio prefix ("r; …", "radio; …") is a channel, not a name.
            int semi = line.IndexOf(';');
            if (semi > 0 && IsRadioPrefix(line.Substring(0, semi).Trim())) { line = line.Substring(semi + 1).Trim(); semi = line.IndexOf(';'); }
            if (semi > 0)
            {
                string head = line.Substring(0, semi).Trim();
                if (head.Length > 0 && head.Length <= MaxNameLength && head.IndexOf('!') < 0)
                {
                    return Body(line.Substring(semi + 1), head, bangRequired: false, out request);
                }
            }
            return Body(line, "", bangRequired: true, out request);
        }

        /// <summary>
        /// 2.22.7 (FIXPLAN-1218 S7-13): the full-width ASCII forms U+FF01-U+FF5E become their ASCII characters (minus 0xFEE0)
        /// and the ideographic space U+3000 a space. Done by hand because the dedicated server runs with
        /// System.Globalization.Invariant=true (DedicatedServer.runtimeconfig.json), where string.Normalize(FormKC) leaves them
        /// as they are: 12-18, 「！bring steel x3」 was not read there. Anything else is unchanged; no new string when nothing folds.
        /// </summary>
        public static string FoldWidth(string text)
        {
            if (string.IsNullOrEmpty(text)) { return text ?? ""; }
            int first = -1;
            for (int i = 0; i < text.Length; i++)
            {
                if (IsWide(text[i])) { first = i; break; }
            }
            if (first < 0) { return text; }
            var sb = new StringBuilder(text.Length);
            sb.Append(text, 0, first);
            for (int i = first; i < text.Length; i++)
            {
                char c = text[i];
                sb.Append(c == '\u3000' ? ' ' : c >= '\uFF01' && c <= '\uFF5E' ? (char)(c - 0xFEE0) : c);
            }
            return sb.ToString();
        }

        /// <summary>A full-width ASCII form or the ideographic space (what <see cref="FoldWidth"/> changes).</summary>
        private static bool IsWide(char c) => c == '\u3000' || (c >= '\uFF01' && c <= '\uFF5E');

        /// <summary>"Name;" form: the vanilla radio channel words.</summary>
        private static bool IsRadioPrefix(string head) =>
            head.Equals("r", StringComparison.OrdinalIgnoreCase) || head.Equals("radio", StringComparison.OrdinalIgnoreCase);

        /// <summary>The command after the prefix or the "Name;": the "@Name" suffix, a leading name, the verb, the arguments.</summary>
        private static bool Body(string body, string addressee, bool bangRequired, out ChatRequest request)
        {
            request = default;
            string b = body.Trim();
            bool bang = b.Length > 0 && b[0] == '!';
            if (bangRequired && !bang) { return false; }
            if (bang) { b = b.Substring(1).Trim(); }
            int at = b.LastIndexOf('@');
            if (at >= 0)
            {
                string named = b.Substring(at + 1).Trim();
                if (named.Length > 0 && named.Length <= MaxNameLength)
                {
                    addressee = named;
                    b = b.Substring(0, at).Trim();
                }
            }
            if (!Verb(b, out var verb, out string rest))
            {
                if (!LeadingName(b, out string name, out verb, out rest)) { return false; }
                addressee = name;
            }
            string item = rest;
            int count = 1;
            if (verb is RequestVerb.Bring or RequestVerb.Craft) { item = SplitCount(rest, out count); }
            if (verb is RequestVerb.Cancel or RequestVerb.Status or RequestVerb.Help) { item = ""; }
            request = new ChatRequest(verb, item.Trim(), count, addressee, bang);
            return true;
        }

        /// <summary>A bot's name of 1 to 3 words before the verb ("!Mary Ann 拿 鋼"): the name, the verb and what follows it.</summary>
        private static bool LeadingName(string b, out string name, out RequestVerb verb, out string rest)
        {
            name = "";
            verb = RequestVerb.None;
            rest = "";
            int end = 0;
            for (int words = 1; words <= MaxNameWords; words++)
            {
                while (end < b.Length && char.IsWhiteSpace(b[end])) { end++; }
                while (end < b.Length && !char.IsWhiteSpace(b[end])) { end++; }
                if (end >= b.Length) { return false; }
                if (Verb(b.Substring(end).Trim(), out verb, out rest))
                {
                    name = b.Substring(0, end).Trim();
                    return name.Length > 0;
                }
            }
            return false;
        }

        /// <summary>The verb at the start of <paramref name="b"/> and the text after it.</summary>
        private static bool Verb(string b, out RequestVerb verb, out string rest)
        {
            verb = RequestVerb.None;
            rest = "";
            if (b.Length == 0) { return false; }
            foreach (var (word, v) in CjkVerbs)
            {
                if (!b.StartsWith(word, StringComparison.Ordinal)) { continue; }
                verb = v;
                rest = b.Substring(word.Length).Trim();
                return true;
            }
            int space = 0;
            while (space < b.Length && !char.IsWhiteSpace(b[space])) { space++; }
            string first = b.Substring(0, space);
            foreach (var (word, v) in EnglishVerbs)
            {
                if (!first.Equals(word, StringComparison.OrdinalIgnoreCase)) { continue; }
                verb = v;
                rest = b.Substring(space).Trim();
                return true;
            }
            return false;
        }

        /// <summary>
        /// The item words and the trailing count: "鋼 5", "鋼5", "steel x3", "鋼×3". Digits right after an ASCII letter are part of
        /// the name ("item2"), unless an "x" stands alone before them ("steel x3"). No count: 1.
        /// </summary>
        private static string SplitCount(string rest, out int count)
        {
            count = 1;
            string s = rest.Trim();
            int end = s.Length;
            int start = end;
            while (start > 0 && s[start - 1] >= '0' && s[start - 1] <= '9') { start--; }
            if (start == end) { return s; }
            int cut = start;
            if (cut > 0 && (s[cut - 1] == '×' || s[cut - 1] == '*')) { cut--; }
            else if (cut > 0 && (s[cut - 1] == 'x' || s[cut - 1] == 'X') && (cut == 1 || !IsAsciiLetter(s[cut - 2]))) { cut--; }
            else if (cut > 0 && IsAsciiLetter(s[cut - 1])) { return s; }
            string digits = s.Substring(start, end - start);
            count = digits.Length > 4 ? MaxCount : Math.Min(MaxCount, int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture));
            return s.Substring(0, cut).Trim();
        }

        /// <summary>An ASCII letter (a name's part, not a count's "x" separator).</summary>
        private static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
    }
}
