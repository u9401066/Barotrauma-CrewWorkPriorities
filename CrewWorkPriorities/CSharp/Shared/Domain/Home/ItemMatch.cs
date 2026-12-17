// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills ItemMatch.Best to SPEC §5.2; the types are
// frozen). Pure: BCL only: the caller turns the game's prefabs into candidates (identifier, zh-TW name, English name, tags).
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>One item a chat request may name: its identifier and every name it answers to.</summary>
    internal readonly struct MatchCandidate
    {
        /// <summary>The prefab identifier ("oxygentank").</summary>
        public readonly string Id;
        /// <summary>The names it answers to: the server language's name, the English name, aliases from &lt;HomeFixes&gt;'s list.</summary>
        public readonly IReadOnlyList<string> Names;
        /// <summary>How many the crew can reach now (aboard and in the station as the ownership rules allow); breaks ties.</summary>
        public readonly int Reachable;

        /// <summary>Builds a candidate.</summary>
        public MatchCandidate(string id, IReadOnlyList<string> names, int reachable)
        {
            Id = id ?? "";
            Names = names ?? System.Array.Empty<string>();
            Reachable = reachable;
        }
    }

    /// <summary>How well a query matched (SPEC §5.2), best first.</summary>
    internal enum MatchKind
    {
        /// <summary>No match.</summary>
        None = 0,
        /// <summary>Some name contains the query (or the query its letters in order, for zh-TW).</summary>
        Partial,
        /// <summary>A name starts with the query.</summary>
        Prefix,
        /// <summary>A name or the identifier equals the query (case and width ignored).</summary>
        Exact,
    }

    /// <summary>The answer: the best candidate, how it matched, and the runners-up when it is ambiguous.</summary>
    internal readonly struct MatchResult
    {
        /// <summary>The best candidate's identifier ("" for none).</summary>
        public readonly string Id;
        /// <summary>How it matched.</summary>
        public readonly MatchKind Kind;
        /// <summary>Up to three other identifiers that matched as well (the reply lists them; the player says it again).</summary>
        public readonly IReadOnlyList<string> Others;

        /// <summary>Builds a result.</summary>
        public MatchResult(string id, MatchKind kind, IReadOnlyList<string> others)
        {
            Id = id ?? "";
            Kind = kind;
            Others = others ?? System.Array.Empty<string>();
        }

        /// <summary>One clear answer: matched, and no runner-up of the same kind.</summary>
        public bool Clear => Kind != MatchKind.None && Others.Count == 0;
    }

    /// <summary>
    /// Fuzzy item matching for chat requests (SPEC §5.2). Names are compared normalised (NFKC, lower case, without spaces and
    /// "·・-_"): Exact (a name or the identifier equals the query) beats Prefix beats Partial (a name contains it, or for a
    /// query of 2+ Chinese characters has them in order). Ties go to the larger Reachable, then the shorter name. The answer
    /// is clear when the best kind has one candidate, the identifier itself was typed, or only the top one can be reached;
    /// otherwise up to three others come back for the reply to list, and nothing is guessed.
    /// </summary>
    internal static class ItemMatch
    {
        /// <summary>The most runners-up an ambiguous answer lists.</summary>
        private const int MaxOthers = 3;

        /// <summary>One candidate's best match: its kind, whether the identifier itself matched exactly, and the matching name's length.</summary>
        private readonly struct Hit
        {
            /// <summary>The candidate's index in the list.</summary>
            public readonly int Index;
            /// <summary>How it matched.</summary>
            public readonly MatchKind Kind;
            /// <summary>The query is the identifier.</summary>
            public readonly bool ById;
            /// <summary>The shortest name that matched this well.</summary>
            public readonly int Length;

            /// <summary>Builds a hit.</summary>
            public Hit(int index, MatchKind kind, bool byId, int length)
            {
                Index = index;
                Kind = kind;
                ById = byId;
                Length = length;
            }
        }

        /// <summary>The best candidate for a query (SPEC §5.2); None when nothing matches or the query is empty.</summary>
        public static MatchResult Best(string query, IReadOnlyList<MatchCandidate> candidates)
        {
            string q = Normalize(query);
            if (q.Length == 0 || candidates == null || candidates.Count == 0) { return new MatchResult("", MatchKind.None, null); }
            bool inOrder = CjkCount(q) >= 2;
            var hits = new List<Hit>();
            var best = MatchKind.None;
            for (int i = 0; i < candidates.Count; i++)
            {
                var hit = Score(i, candidates[i], q, inOrder);
                if (hit.Kind == MatchKind.None) { continue; }
                if (hit.Kind > best) { best = hit.Kind; hits.Clear(); }
                if (hit.Kind == best) { hits.Add(hit); }
            }
            if (best == MatchKind.None) { return new MatchResult("", MatchKind.None, null); }
            hits.Sort((a, b) =>
            {
                if (a.ById != b.ById) { return a.ById ? -1 : 1; }
                int reach = candidates[b.Index].Reachable.CompareTo(candidates[a.Index].Reachable);
                if (reach != 0) { return reach; }
                int length = a.Length.CompareTo(b.Length);
                return length != 0 ? length : string.CompareOrdinal(candidates[a.Index].Id, candidates[b.Index].Id);
            });
            var top = candidates[hits[0].Index];
            bool clear = hits.Count == 1 || hits[0].ById || (top.Reachable > 0 && OnlyTopReachable(hits, candidates));
            var others = new List<string>();
            if (!clear)
            {
                for (int i = 1; i < hits.Count && others.Count < MaxOthers; i++) { others.Add(candidates[hits[i].Index].Id); }
            }
            return new MatchResult(top.Id, best, others);
        }

        /// <summary>The query's or a name's comparable form: NFKC, lower case, no spaces and no "·・-_" (null: "").</summary>
        public static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text)) { return ""; }
            if (IsPlain(text)) { return text; }
            string n = text.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
            var sb = new StringBuilder(n.Length);
            foreach (char c in n)
            {
                if (char.IsWhiteSpace(c) || c == '·' || c == '・' || c == '-' || c == '_') { continue; }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Already in comparable form (a name normalised once per round): nothing to change, no new string.</summary>
        private static bool IsPlain(string text)
        {
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c) || char.IsUpper(c) || c == '·' || c == '・' || c == '-' || c == '_' || c >= '\uff00') { return false; }
            }
            return text.IsNormalized(NormalizationForm.FormKC);
        }

        /// <summary>Every runner-up of the best kind has nothing the crew can reach.</summary>
        private static bool OnlyTopReachable(List<Hit> hits, IReadOnlyList<MatchCandidate> candidates)
        {
            for (int i = 1; i < hits.Count; i++)
            {
                if (candidates[hits[i].Index].Reachable > 0) { return false; }
            }
            return true;
        }

        /// <summary>One candidate's best match against the normalised query (its identifier and every name).</summary>
        private static Hit Score(int index, in MatchCandidate candidate, string q, bool inOrder)
        {
            var kind = MatchKind.None;
            int length = int.MaxValue;
            string id = Normalize(candidate.Id);
            bool byId = id.Length > 0 && id == q;
            Consider(id, q, inOrder, ref kind, ref length);
            foreach (var name in candidate.Names) { Consider(Normalize(name), q, inOrder, ref kind, ref length); }
            return new Hit(index, kind, byId, length);
        }

        /// <summary>Raises the kind (and keeps the shortest name of that kind) for one normalised name.</summary>
        private static void Consider(string name, string q, bool inOrder, ref MatchKind kind, ref int length)
        {
            if (name.Length == 0) { return; }
            var k = name == q ? MatchKind.Exact
                : name.StartsWith(q, StringComparison.Ordinal) ? MatchKind.Prefix
                : name.IndexOf(q, StringComparison.Ordinal) >= 0 || (inOrder && InOrder(q, name)) ? MatchKind.Partial
                : MatchKind.None;
            if (k == MatchKind.None) { return; }
            if (k > kind) { kind = k; length = name.Length; }
            else if (k == kind && name.Length < length) { length = name.Length; }
        }

        /// <summary>Every character of the query appears in the name, in order ("潛衣" in "潛水衣").</summary>
        private static bool InOrder(string q, string name)
        {
            int at = 0;
            foreach (char c in q)
            {
                at = name.IndexOf(c, at);
                if (at < 0) { return false; }
                at++;
            }
            return true;
        }

        /// <summary>How many Chinese (or kana) characters the text has.</summary>
        private static int CjkCount(string text)
        {
            int n = 0;
            foreach (char c in text)
            {
                if ((c >= '\u3040' && c <= '\u30ff') || (c >= '\u3400' && c <= '\u9fff') || (c >= '\uf900' && c <= '\ufaff')) { n++; }
            }
            return n;
        }
    }
}
