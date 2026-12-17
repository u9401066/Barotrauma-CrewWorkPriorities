// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills ItemMatch.Best to SPEC §5.2; the types are
// frozen). Pure: BCL only: the caller turns the game's prefabs into candidates (identifier, zh-TW name, English name, tags).
using System.Collections.Generic;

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

    /// <summary>Fuzzy item matching for chat requests (SPEC §5.2).</summary>
    internal static class ItemMatch
    {
        /// <summary>The best candidate for a query. Contract stub: no match until P2 fills it.</summary>
        public static MatchResult Best(string query, IReadOnlyList<MatchCandidate> candidates) =>
            new MatchResult("", MatchKind.None, null);
    }
}
