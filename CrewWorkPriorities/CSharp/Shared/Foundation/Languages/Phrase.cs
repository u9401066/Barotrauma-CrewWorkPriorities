// 2.23.1 (L1): a text that still knows what it is made of, so it can be said again in another language. The code goes on
// passing plain strings (the call sites stay as they are); the parts travel beside them: Lines.Get and the LineText overloads
// of Speech.Say remember "this text = this template with these values" in PhraseBook, and whoever
// needs another language asks there. A text nobody remembered is looked up by its words (PhraseTexts.Value).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A text as it was built: a template (a line id of Texts/Lines with its Traditional Chinese text, or a literal of the
    /// source, whose key is made of its own words) and the values put into it, which may be phrases themselves; or several
    /// phrases in a row. <see cref="In"/> gives it in a language; whatever is missing falls back to the text as it was built.
    /// </summary>
    internal sealed class Phrase
    {
        /// <summary>The text as the code built it (never null).</summary>
        public readonly string Text;

        /// <summary>The line id (null: a literal of the source).</summary>
        private readonly string id;
        /// <summary>The Traditional Chinese template with "[name]" for each value (null: a text of unknown make, or a row of parts).</summary>
        private readonly string template;
        /// <summary>Each value's placeholder name, its text, and what it is made of when that is known.</summary>
        private readonly (string Key, string Value, Phrase Made)[] values;
        /// <summary>A row of phrases, and the marks between them (Chinese and Japanese; any other language).</summary>
        private readonly IReadOnlyList<Phrase> parts;
        private readonly string cjkMark, otherMark;
        /// <summary>The line said instead when the text can't be put into the reader's language (<see cref="Reason"/>).</summary>
        private readonly Phrase instead;

        private Phrase(string text, string id = null, string template = null, (string, string, Phrase)[] values = null,
            IReadOnlyList<Phrase> parts = null, string cjkMark = "", string otherMark = "", Phrase instead = null)
        {
            Text = text ?? "";
            this.id = id;
            this.template = template;
            this.values = values;
            this.parts = parts;
            this.cjkMark = cjkMark ?? "";
            this.otherMark = otherMark ?? "";
            this.instead = instead;
        }

        /// <summary>A line of Texts/Lines: its id, its Traditional Chinese text and its values, as it came out in the speech language.</summary>
        internal static Phrase Line(string id, string zhTw, IReadOnlyList<(string Key, string Value)> vars, string text) =>
            new Phrase(text, id, zhTw ?? "", Made(vars));

        /// <summary>A literal of the source: the template with "[0]", "[1]"… and the values in order.</summary>
        internal static Phrase Literal(string template, IReadOnlyList<string> values, string text) =>
            new Phrase(text, null, template, Made(values.Select((v, i) => (i.ToString(), v)).ToList()));

        /// <summary>Phrases in a row; an empty mark puts them side by side.</summary>
        internal static Phrase Row(IReadOnlyList<Phrase> parts, string cjkMark, string otherMark, string text) =>
            new Phrase(text, parts: parts, cjkMark: cjkMark, otherMark: otherMark);

        /// <summary>A text of unknown make: looked up by its words.</summary>
        internal static Phrase Raw(string text) => new Phrase(text);

        /// <summary>Another module's reason (Traditional Chinese) and the general line for a reader whose language it can't be put into.</summary>
        internal static Phrase Reason(string zhTw, Phrase instead, string text) => new Phrase(text, template: zhTw ?? "", instead: instead);

        /// <summary>The values with what each is made of (remembered now: a value is always built before the text it goes into).</summary>
        private static (string, string, Phrase)[] Made(IReadOnlyList<(string Key, string Value)> vars)
        {
            var known = new (string, string, Phrase)[vars?.Count ?? 0];
            for (int i = 0; i < known.Length; i++) { known[i] = (vars[i].Key ?? "", vars[i].Value ?? "", PhraseBook.Find(vars[i].Value)); }
            return known;
        }

        /// <summary>
        /// The text in a language: the template's text there (else in its fallback, else English, else as built), with every
        /// value in that language too when it is a phrase or a text CWP knows; else as it is.
        /// </summary>
        /// <param name="set">Which texts its values are looked up in: what the crew says, or that and the console's own (a line of F3).</param>
        public string In(string language, PhraseTexts.Set set = PhraseTexts.Set.Said)
        {
            if (nesting >= Deepest) { return Text; }
            nesting++;
            try { return Build(language, set); }
            finally { nesting--; }
        }

        /// <summary>The text in a language when its template has one there; null when only its words could tell.</summary>
        internal string Known(string language, PhraseTexts.Set set = PhraseTexts.Set.Said) => template != null && instead == null && Form(language) != null ? In(language, set) : null;

        /// <summary>How deep phrases are inside each other now, on this thread: past <see cref="Deepest"/> the text as built is taken.</summary>
        [ThreadStatic] private static int nesting;
        private const int Deepest = 12;

        /// <summary><see cref="In"/>'s work.</summary>
        private string Build(string language, PhraseTexts.Set set)
        {
            if (parts != null) { return Joined(language, set); }
            if (instead != null)
            {
                string reason = PhraseTexts.Value(template, language, set: set);
                return HasIdeograph(reason) && !Languages.IsCjk(language) ? instead.In(language, set) : reason;
            }
            if (template == null) { return PhraseTexts.Value(Text, language, set: set); }
            string form = Form(language);
            // The literal has no text of its own (a new one, or its values are texts of the code): by its words.
            if (form == null) { return PhraseTexts.Value(Text, language, remembered: false, set: set); }
            var said = new (string Key, string Value)[values.Length];
            // A value inside the tag ("[CWP [0]] [1]") is the tag's: never translated.
            string tagged = template.Substring(0, id == null ? TagLength(template) : 0);
            for (int i = 0; i < said.Length; i++)
            {
                bool inTag = tagged.Length > 0 && tagged.Contains($"[{values[i].Key}]", StringComparison.Ordinal);
                said[i] = (values[i].Key, inTag ? values[i].Value : values[i].Made?.In(language, set) ?? PhraseTexts.Value(values[i].Value, language, set: set));
            }
            if (!Languages.IsCjk(language)) { Part(form, said); }
            return PhraseTexts.Tidy(Fill(form, said), language);
        }

        /// <summary>
        /// Two values side by side, one of them Chinese as built ("[0][1]" with 指揮室 and 起火), need a space between them in a
        /// language that writes words apart.
        /// </summary>
        private void Part(string form, (string Key, string Value)[] said)
        {
            for (int i = 1; i < said.Length; i++)
            {
                string left = said[i - 1].Value, right = said[i].Value;
                if (left.Length == 0 || right.Length == 0 || !char.IsLetterOrDigit(left[left.Length - 1]) || !char.IsLetterOrDigit(right[0])) { continue; }
                if (!HasIdeograph(values[i - 1].Value) && !HasIdeograph(values[i].Value)) { continue; }
                if (form.Contains($"[{said[i - 1].Key}][{said[i].Key}]", StringComparison.Ordinal)) { said[i].Value = " " + right; }
            }
        }

        /// <summary>The parts of a row in a language, with its mark between them (none: a space after a sentence, where the language writes one).</summary>
        private string Joined(string language, PhraseTexts.Set set)
        {
            string mark = Languages.IsCjk(language) ? cjkMark : otherMark;
            var sb = new StringBuilder();
            foreach (var part in parts)
            {
                if (sb.Length > 0) { sb.Append(mark); }
                PhraseTexts.Append(sb, part.In(language, set), mark.Length == 0 && sb.Length > 0, language);
            }
            return PhraseTexts.Tidy(sb.ToString(), language);
        }

        /// <summary>The template in a language, its "[CWP tag] " kept; null: it has none.</summary>
        private string Form(string language)
        {
            if (id != null) { return PhraseTexts.Line(id, language) ?? template; }
            if (Languages.IsSource(language)) { return template; }
            int tag = TagLength(template);
            string words = tag > 0 ? template.Substring(tag) : template;
            // Nothing to translate in the template itself ("[0]：[1]"): the values are the text.
            if (!HasIdeograph(words)) { return template; }
            string there = PhraseTexts.Template(Key(words), language);
            return there == null ? null : template.Substring(0, tag) + there;
        }

        /// <summary>The length of a line's "[CWP tag] " (0: none). The tag is searched for in logs, so it is the same in every language.</summary>
        internal static int TagLength(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.StartsWith("[CWP", StringComparison.Ordinal)) { return 0; }
            int end = text.IndexOf("] ", StringComparison.Ordinal);
            return end > 0 && end <= 24 ? end + 2 : 0;
        }

        /// <summary>Where the "[CWP tag]" that begins here ends; 0: none does.</summary>
        internal static int TagEnd(string text, int start)
        {
            if (string.CompareOrdinal(text, start, "[CWP", 0, 4) != 0) { return 0; }
            int end = text.IndexOf(']', start);
            return end > 0 && end - start <= 24 ? end + 1 : 0;
        }

        /// <summary>The key of a literal: FNV-1a over its characters, eight hex digits (tools/inspect/Texts.cs makes the same).</summary>
        internal static string Key(string words)
        {
            uint h = 2166136261;
            foreach (char c in words)
            {
                h = (h ^ (byte)c) * 16777619;
                h = (h ^ (byte)(c >> 8)) * 16777619;
            }
            return h.ToString("x8");
        }

        /// <summary>
        /// Puts the values for their "[name]" in one pass. The space a line has between a CJK character and a placeholder goes
        /// when the value starts (or ends) with a CJK character too ("交給 [who]。" with 阿蒂 → "交給阿蒂。"); a Latin name keeps
        /// it ("交給 Brady。"). A bracket that is no value stays ("[數量]" in the help).
        /// </summary>
        internal static string Fill(string text, IReadOnlyList<(string Key, string Value)> vars)
        {
            if (string.IsNullOrEmpty(text) || vars == null || vars.Count == 0 || text.IndexOf('[') < 0) { return text ?? ""; }
            var sb = new StringBuilder(text.Length + 32);
            int at = 0;
            while (at < text.Length)
            {
                int open = text.IndexOf('[', at);
                int close = open < 0 ? -1 : text.IndexOf(']', open);
                if (close < 0) { break; }
                sb.Append(text, at, open - at);
                int which = Find(vars, text, open + 1, close - open - 1);
                if (which < 0)
                {
                    sb.Append('[');
                    at = open + 1;
                    continue;
                }
                string value = vars[which].Value ?? "";
                if (value.Length > 0 && IsCjk(value[0]) && sb.Length >= 2 && sb[sb.Length - 1] == ' ' && IsCjk(sb[sb.Length - 2])) { sb.Length--; }
                sb.Append(value);
                at = close + 1;
                if (value.Length > 0 && IsCjk(value[value.Length - 1]) && at + 1 < text.Length && text[at] == ' ' && IsCjk(text[at + 1])) { at++; }
            }
            return sb.Append(text, at, text.Length - at).ToString();
        }

        /// <summary>The value named by a stretch of the text; -1: none.</summary>
        private static int Find(IReadOnlyList<(string Key, string Value)> vars, string text, int start, int length)
        {
            for (int i = 0; i < vars.Count; i++)
            {
                string key = vars[i].Key;
                if (key != null && key.Length == length && length > 0 && string.CompareOrdinal(text, start, key, 0, length) == 0) { return i; }
            }
            return -1;
        }

        /// <summary>A CJK character: ideographs, kana, CJK and fullwidth punctuation (what is written without spaces).</summary>
        internal static bool IsCjk(char c) =>
            (c >= '　' && c <= 'ヿ') || (c >= '㐀' && c <= '䶿') || (c >= '一' && c <= '鿿') ||
            (c >= '豈' && c <= '﫿') || (c >= '＀' && c <= '￯');

        /// <summary>A Chinese character (kana and marks are not).</summary>
        internal static bool IsIdeograph(char c) => (c >= '㐀' && c <= '鿿') || (c >= '豈' && c <= '﫿');

        /// <summary>The text has a Chinese character (so it can need a translation).</summary>
        internal static bool HasIdeograph(string text)
        {
            foreach (char c in text ?? "")
            {
                if (IsIdeograph(c)) { return true; }
            }
            return false;
        }
    }
}
