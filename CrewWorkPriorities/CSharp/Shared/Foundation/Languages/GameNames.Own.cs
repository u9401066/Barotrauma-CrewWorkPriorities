using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The names of this round (people, submarines, stations, rooms named by their builder), and finding a name inside a text
    /// (2.24.0): what is a name there is not cut into words.
    /// </summary>
    internal static partial class GameNames
    {
        /// <summary>The names that no text file has, replaced as a whole by <see cref="Look"/>.</summary>
        private static HashSet<string> live = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>All names by their first character, the longest first.</summary>
        private static readonly Dictionary<char, List<string>> byStart = new Dictionary<char, List<string>>();
        private static double lookedAt = double.MinValue;
        private const double LookEvery = 5;

        /// <summary>Once in five seconds: who and what is here now (from the game's own thread only).</summary>
        internal static void Look()
        {
            if (!Languages.Wanted || Math.Abs(Timing.TotalTime - lookedAt) < LookEvery) { return; }
            lookedAt = Timing.TotalTime;
            var now = new HashSet<string>(StringComparer.Ordinal);
            void Take(string name) { if (name != null && name.Length > 1 && Phrase.HasIdeograph(name)) { now.Add(name); } }
            foreach (var c in Character.CharacterList) { Take(c.Name); Take(c.Info?.Name); Take(c.Info?.DisplayName); }
            foreach (var c in GameMain.NetworkMember?.ConnectedClients ?? (IReadOnlyList<Barotrauma.Networking.Client>)Array.Empty<Barotrauma.Networking.Client>()) { Take(c.Name); }
            foreach (var sub in Submarine.Loaded) { Take(sub.Info?.DisplayName?.Value); Take(sub.Info?.Name); }
            foreach (var hull in Hull.HullList) { Take(hull.DisplayName?.Value); }
            Take(GameMain.GameSession?.StartLocation?.DisplayName?.Value);
            Take(GameMain.GameSession?.EndLocation?.DisplayName?.Value);
            lock (gate)
            {
                if (live.SetEquals(now)) { return; }
                live = now;
                Sort();
            }
            PhraseTexts.NamesRead();
        }

        private static bool IsLive(string name) => live.Contains(name);

        /// <summary>One more name with its tag (null: it has none); the first tag of a name stays.</summary>
        private static void Add(string name, string tag)
        {
            if (!string.IsNullOrEmpty(name) && !tags.ContainsKey(name)) { tags[name] = tag; }
        }

        /// <summary>Puts the names that could be taken for Chinese words by their first character.</summary>
        private static void Sort()
        {
            byStart.Clear();
            foreach (var name in (tags?.Keys ?? Enumerable.Empty<string>()).Concat(live).Where(Phrase.HasIdeograph))
            {
                if (!byStart.TryGetValue(name[0], out var list)) { byStart[name[0]] = list = new List<string>(); }
                list.Add(name);
            }
            foreach (var list in byStart.Values) { list.Sort((a, b) => b.Length.CompareTo(a.Length)); }
        }

        /// <summary>The names that stand in a text at a place, the longest first.</summary>
        internal static IEnumerable<string> At(string text, int at)
        {
            List<string> list;
            lock (gate)
            {
                Tags();
                if (!byStart.TryGetValue(text[at], out list)) { yield break; }
            }
            foreach (var name in list)
            {
                if (string.CompareOrdinal(text, at, name, 0, name.Length) == 0) { yield return name; }
            }
        }
    }
}
