// 2.25.1: players who are out together are one party: one set of guards, one line of news with the names in it. Before, each of
// them was his own emergency (two guards each) and his own listener (the same news once per player).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>People near each other as one party (2.25.1): who belongs together, and how their names are said.</summary>
    internal static partial class Party
    {
        /// <summary>This close (px, 20 m) two people belong together; anyone near one member is in the party.</summary>
        public const float Near = 2000f;
        /// <summary>Two who belonged together stay so up to this many times the distance, so a party doesn't split and join each second.</summary>
        private const float Apart = 1.5f;
        /// <summary>At most this many names in a line; the rest are counted.</summary>
        private const int NamesSaid = 3;

        /// <summary>The pairs linked when last looked at (the lower id first).</summary>
        private static HashSet<(Character, Character)> links => Mine.links;

        /// <summary>Two people belong together at this distance (pure): within the range, or within its wider edge when they did before.</summary>
        internal static bool Linked(float distance, bool before) => distance <= Near * (before ? Apart : 1f);

        /// <summary>
        /// The parties among <paramref name="people"/>, each in the list's order: whoever is linked to a member belongs to it.
        /// One person alone is a party of one.
        /// </summary>
        public static List<List<Character>> Of(IReadOnlyList<Character> people, Func<Character, Character, bool> canShare = null)
        {
            var parties = new List<List<Character>>();
            if (people.Count == 1) { parties.Add(new List<Character> { people[0] }); return parties; }
            var party = new int[people.Count];
            Array.Fill(party, -1);
            for (int i = 0; i < people.Count; i++)
            {
                if (party[i] >= 0) { continue; }
                int number = parties.Count;
                var members = new List<int> { i };
                party[i] = number;
                for (int k = 0; k < members.Count; k++)
                {
                    for (int j = 0; j < people.Count; j++)
                    {
                        if (party[j] >= 0 || !Together(people[members[k]], people[j]) ||
                            (canShare != null && !canShare(people[members[k]], people[j]))) { continue; }
                        party[j] = number;
                        members.Add(j);
                    }
                }
                members.Sort();
                parties.Add(members.ConvertAll(m => people[m]));
            }
            return parties;
        }

        /// <summary>The names for a line in the speech language: "A、B", from the fourth on "A、B、C等 5 人".</summary>
        /// <remarks>2.25.2: <paramref name="say"/>: how each is said (null: his name), e.g. with the distance.</remarks>
        public static string Names(IReadOnlyList<Character> people, Func<Character, string> say = null)
        {
            string list = "";
            for (int i = 0; i < people.Count && i < NamesSaid; i++)
            {
                string one = say?.Invoke(people[i]) ?? people[i].DisplayName;
                list = i == 0 ? one : Lines.Get("list.join", "[a]、[b]", ("a", list), ("b", one));
            }
            return people.Count <= NamesSaid ? list : Lines.Get("players.more", "[list]等 [n] 人", ("list", list), ("n", people.Count.ToString()));
        }

        /// <summary>The pair belongs together now (remembered for the wider edge).</summary>
        private static bool Together(Character a, Character b)
        {
            var pair = a.ID < b.ID ? (a, b) : (b, a);
            if (Linked(Vector2.Distance(a.WorldPosition, b.WorldPosition), links.Contains(pair))) { links.Add(pair); return true; }
            links.Remove(pair);
            return false;
        }
    }
}
