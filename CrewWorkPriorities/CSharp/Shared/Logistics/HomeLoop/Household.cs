// contract 2.23.0 (C0). Owner after fan-out: K1 (the list, the docking line and the !狀態 part). The signatures are frozen:
// K2-K5 register their rows through Register.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Who a household item waits for.</summary>
    internal enum HouseBy
    {
        /// <summary>The crew is on it.</summary>
        Crew,
        /// <summary>Queued: the crew will do it.</summary>
        Queued,
        /// <summary>Only a player can do or decide it.</summary>
        Player,
    }

    /// <summary>One line of the household list: what is wrong or under way, who it waits for and how much it matters.</summary>
    internal readonly struct HouseRow
    {
        /// <summary>The words (Traditional Chinese), with the cause and what to do.</summary>
        public readonly string Text;
        /// <summary>Who it waits for.</summary>
        public readonly HouseBy By;
        /// <summary>How much it matters (the highest is said on docking).</summary>
        public readonly float Weight;

        /// <summary>A row.</summary>
        public HouseRow(string text, HouseBy by, float weight)
        {
            Text = text;
            By = by;
            Weight = weight;
        }
    }

    /// <summary>
    /// The household list of the sub and our station while docked at home (2.23.0): each feature registers a source, asked
    /// only when the list is shown or said; a source answers null when it has nothing to report.
    /// </summary>
    internal static class Household
    {
        private static readonly SortedDictionary<int, (string Name, Func<HouseRow?> Row)> sources = new SortedDictionary<int, (string, Func<HouseRow?>)>();

        /// <summary>Adds a source at <paramref name="order"/> (idempotent: the same order replaces).</summary>
        internal static void Register(string name, int order, Func<HouseRow?> row) => sources[order] = (name, row);

        /// <summary>The rows there are now, in the sources' order.</summary>
        internal static List<(string Name, HouseRow Row)> Rows()
        {
            var rows = new List<(string, HouseRow)>();
            foreach (var source in sources.Values)
            {
                if (source.Row() is HouseRow row) { rows.Add((source.Name, row)); }
            }
            return rows;
        }
    }
}
