// 2.23.0 (AGENTS "Languages"): one phrase in both places it goes: the F3 console, always Traditional Chinese, and what is said
// or shown to a player, in the speech language (Lines). Phrases nest: a value may be a phrase itself.
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A phrase in the console's Traditional Chinese and in the speech language. A plain string (a name, a number) is the same in both.</summary>
    internal readonly struct Worded
    {
        /// <summary>For the console and the journal.</summary>
        public readonly string Zh;
        /// <summary>For the radio, the chat and the lists a player asks for.</summary>
        public readonly string Said;

        /// <summary>A phrase from its two texts.</summary>
        public Worded(string zh, string said)
        {
            Zh = zh ?? "";
            Said = said ?? "";
        }

        /// <summary>Nothing in it.</summary>
        public bool IsEmpty => string.IsNullOrEmpty(Zh);

        /// <summary>A text that is the same in every language.</summary>
        public static implicit operator Worded(string same) => new Worded(same, same);

        /// <summary>The line <paramref name="id"/> (Texts/Lines) with its Traditional Chinese text and its values.</summary>
        public static Worded Line(string id, string zhTw, params (string Key, Worded Value)[] vars) => new Worded(
            Phrase.Fill(zhTw, vars.Select(v => (v.Key, v.Value.Zh ?? "")).ToArray()),
            Lines.Get(id, zhTw, vars.Select(v => (v.Key, v.Value.Said ?? "")).ToArray()));

        /// <summary>The phrases that aren't empty, one after the other, with a Chinese mark between them or another language's.</summary>
        public static Worded Join(string zhMark, string otherMark, IEnumerable<Worded> parts)
        {
            var list = parts.Where(p => !p.IsEmpty).ToList();
            string said = string.Join(Languages.IsCjk(Lines.Language) ? zhMark : otherMark, list.Select(p => p.Said));
            if (Languages.Wanted) { PhraseBook.Note(Phrase.Row(list.Select(p => PhraseBook.Find(p.Said) ?? Phrase.Raw(p.Said)).ToList(), zhMark, otherMark, said)); }
            return new Worded(string.Join(zhMark, list.Select(p => p.Zh)), said);
        }

        /// <inheritdoc/>
        public override string ToString() => Zh ?? "";
    }
}
