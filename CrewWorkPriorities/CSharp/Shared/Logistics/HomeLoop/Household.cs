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
        /// <summary>2.26.2: the station's residents are on it.</summary>
        Residents,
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
        /// <summary>The words in the speech language, for the radio and "!status" (a source that has none: <see cref="Text"/>).</summary>
        public readonly string Said;

        /// <summary>2.26.2: how the station's manager puts it: what is the matter and who sees to it (null: only a player can), and what he asks a player for ("" or null: nothing).</summary>
        public readonly string Brief, Ask;

        /// <summary>A row; without words of its own for the manager it is said as it stands.</summary>
        public HouseRow(string text, HouseBy by, float weight, string said = null, string brief = null, string ask = null)
        {
            Said = said ?? text;
            Brief = brief ?? (by == HouseBy.Player ? null : Said);
            Ask = ask ?? (by == HouseBy.Player ? Said : null);
            Text = text;
            By = by;
            Weight = weight;
        }
    }

    /// <summary>
    /// The rows' weights, in the order of answers at home (SPEC-2.23.0 §2): a source adds or takes a few points for how bad it
    /// is, and never reaches the next one.
    /// </summary>
    internal static class HouseWeight
    {
        /// <summary>The station under attack.</summary>
        public const float Alarm = 100f;
        /// <summary>Water in the rooms.</summary>
        public const float Water = 80f;
        /// <summary>Air.</summary>
        public const float Oxygen = 75f;
        /// <summary>Power.</summary>
        public const float Power = 70f;
        /// <summary>Pest nests.</summary>
        public const float Nests = 60f;
        /// <summary>Broken devices.</summary>
        public const float Broken = 55f;
        /// <summary>A purchase waiting for a player's answer.</summary>
        public const float Buy = 52f;
        /// <summary>Stock and fuel.</summary>
        public const float Stock = 50f;
        /// <summary>A new device without a wire.</summary>
        public const float Wiring = 48f;
        /// <summary>Dirt.</summary>
        public const float Dirt = 45f;
        /// <summary>Empties and tidying.</summary>
        public const float Empties = 40f;
        /// <summary>2.26.2: what the residents are doing.</summary>
        public const float Hands = 35f;
    }

    /// <summary>
    /// The household list of the sub and our station while docked at home (2.23.0): each feature registers a source, asked
    /// only when the list is shown or said; a source answers null when it has nothing to report. The list's order: 5 alarm, 10 power,
    /// 20 oxygen, 30 fuel, 35 stock, 40 water, 50 dirt, 60 nests, 70 broken devices, 80 empties, 90 the residents, 510 purchase, 520 wiring. The rows of this package are in
    /// Household.Rows.cs, what is said and shown in Household.Say.cs.
    /// </summary>
    internal static partial class Household
    {
        /// <summary>The sources by their place in the list.</summary>
        private static readonly SortedDictionary<int, (string Name, Func<HouseRow?> Row)> sources = new SortedDictionary<int, (string, Func<HouseRow?>)>();

        /// <summary>Adds a source at <paramref name="order"/> (idempotent: the same order replaces).</summary>
        internal static void Register(string name, int order, Func<HouseRow?> row) => sources[order] = (name, row);

        /// <summary>The rows there are now, in the sources' order (a source that fails is logged and left out).</summary>
        internal static List<(string Name, HouseRow Row)> Rows()
        {
            var rows = new List<(string, HouseRow)>();
            foreach (var source in sources.Values)
            {
                try
                {
                    if (source.Row() is HouseRow row) { rows.Add((source.Name, row)); }
                }
                catch (Exception e) { ModLog.Error($"家務清單：{source.Name}", e); }
            }
            return rows;
        }
    }
}
