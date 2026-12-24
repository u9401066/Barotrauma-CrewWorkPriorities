// 2.26.2: the balance of stocks between the sub and our own station (docs/design/2.23-STATION.md §7). Pure: BCL only.
using System;

namespace CrewWorkPriorities
{
    /// <summary>What a row of the balance is for; a lower one goes first.</summary>
    internal enum BalanceTier
    {
        /// <summary>Air: oxygen sources.</summary>
        Air = 1,
        /// <summary>Energy: generator fuel, reactor rods, cells.</summary>
        Energy,
        /// <summary>Rounds and turret ammunition.</summary>
        Arms,
        /// <summary>Food and medicine.</summary>
        Food,
        /// <summary>Suits, welding fuel, extinguishers and the players' own targets.</summary>
        Gear,
        /// <summary>Ores, materials and parts: to where things are made.</summary>
        Making,
        /// <summary>Crates new station modules are built from: into the station.</summary>
        Crates,
    }

    /// <summary>2.27.0: what becomes of a row's shortage: every one has an answer.</summary>
    internal enum RowState
    {
        /// <summary>Nothing is missing (or less than a trip is worth).</summary>
        None,
        /// <summary>The other side gives it: offered, or on its way.</summary>
        Coming,
        /// <summary>The other side could give it, and something holds it back (no room, a player just put it there).</summary>
        Blocked,
        /// <summary>Neither side has it to spare; the crew can make it.</summary>
        Make,
        /// <summary>... and can't make it.</summary>
        Buy,
    }

    /// <summary>One side of a row: what it has (what is on its way there included), what it wants, and what it never gives away.</summary>
    internal readonly struct BalanceSide
    {
        /// <summary>For <see cref="Keep"/>: gives nothing.</summary>
        public const int All = int.MaxValue;
        /// <summary>Usable ones on this side.</summary>
        public readonly int Have;
        /// <summary>It is filled up to this.</summary>
        public readonly int Want;
        /// <summary>It gives only what it has above this: never less than <see cref="Want"/>, so what it gave is never fetched back.</summary>
        public readonly int Keep;

        /// <summary>A side.</summary>
        public BalanceSide(int have, int want, int keep)
        {
            Have = Math.Max(0, have);
            Want = Math.Max(0, want);
            Keep = Math.Max(Want, keep);
        }

        /// <summary>How many it is short of.</summary>
        public int Missing => Math.Max(0, Want - Have);
        /// <summary>How many it can give.</summary>
        public int Spare => Math.Max(0, Have - Keep);
    }

    /// <summary>One crossing of the dock: which way and how many (0: none).</summary>
    internal readonly struct BalanceMove
    {
        /// <summary>The side it goes to.</summary>
        public readonly HomeSide To;
        /// <summary>How many.</summary>
        public readonly int Count;

        /// <summary>A move.</summary>
        public BalanceMove(HomeSide to, int count)
        {
            To = to;
            Count = Math.Max(0, count);
        }
    }

    /// <summary>
    /// 兩邊平衡 (2.26.2): one rule for every stock at home. The side short of its want gets what the other holds above its keep.
    /// A side's keep is never below its want, so whoever gave is not short afterwards, whoever received has no more than it
    /// wants, and nothing goes to and fro. 2.27.0: the station wants only what something there uses up (<see cref="Uses"/>,
    /// <see cref="Food"/>); the sub its targets, and what is made or taken apart aboard.
    /// </summary>
    internal static class BalanceRules
    {
        /// <summary>World steps the station is taken to be alone when nobody knows (APPROX A-26.71).</summary>
        public const int UsualSteps = 3;
        /// <summary>... and the most that is provided for.</summary>
        public const int MostSteps = 15;
        /// <summary>What the station's machines burn is provided for this long a stay (game seconds; APPROX A-27.10).</summary>
        public const float StaySeconds = 1200f;
        /// <summary>... and units for a machine whose burn isn't measured yet.</summary>
        private const int Unmeasured = 2;
        /// <summary>People one unit of food lasts a world step (Home &amp; Harbor: a third of the population a step).</summary>
        private const int EatersPerUnit = 3;

        /// <summary>
        /// The next move of a row. <paramref name="batch"/>: a shortage smaller than this waits (a missing bar of iron is no trip);
        /// it is filled whole once somebody goes. <paramref name="over"/>: the same for the station alone, where that is more (one
        /// tank out of its spares after each swap is no trip either).
        /// </summary>
        public static BalanceMove Next(in BalanceSide boat, in BalanceSide station, int batch = 1, int over = 1)
        {
            int least = Math.Max(1, batch);
            if (station.Missing >= Math.Max(least, over) && boat.Spare > 0) { return new BalanceMove(HomeSide.Station, Math.Min(station.Missing, boat.Spare)); }
            if (boat.Missing >= least && station.Spare > 0) { return new BalanceMove(HomeSide.Sub, Math.Min(boat.Missing, station.Spare)); }
            return default;
        }

        /// <summary>
        /// What becomes of the shortage: <paramref name="move"/> is what the rule would send, <paramref name="coming"/> how many of those are
        /// offered or carried; <paramref name="left"/>: how many are missing beyond that, of what is to be made or bought without those the other
        /// side has and something holds back. While nothing of them can come at all, that is the answer: bought ones would find
        /// no place in a full station either. A shortage under its batch is none.
        /// </summary>
        public static RowState State(in BalanceSide boat, in BalanceSide station, int batch, int over, in BalanceMove move, int coming, bool craftable, out int left)
        {
            int least = Math.Max(1, batch);
            int missing = (boat.Missing >= least ? boat.Missing : 0) + (station.Missing >= Math.Max(least, over) ? station.Missing : 0);
            left = Math.Max(0, missing - Math.Max(0, coming));
            if (missing == 0) { return RowState.None; }
            if (left == 0) { return RowState.Coming; }
            if (move.Count >= missing || (move.Count > 0 && coming <= 0)) { return RowState.Blocked; }
            left -= Math.Max(0, move.Count - Math.Max(0, coming));
            return craftable ? RowState.Make : RowState.Buy;
        }

        /// <summary>A load already offered is still right: the receiver, with the load, isn't over what it may hold, and the giver, without it, isn't short.</summary>
        public static bool StillRight(in BalanceSide from, in BalanceSide to, int most) => to.Have <= Math.Max(to.Want, most) && from.Have >= from.Want;

        /// <summary>The steps to provide for: the last absence, between the usual and the most.</summary>
        public static int Steps(int? last) => Math.Max(UsualSteps, Math.Min(MostSteps, last ?? UsualSteps));

        /// <summary>
        /// What the station's machines of one kind use up: their burn together (<paramref name="burn"/>, % of a unit a second) over a stay,
        /// two for each whose burn isn't known (<paramref name="unknown"/>), what they use while the station is alone (<paramref name="alone"/>
        /// units a world step) beyond the units in them (<paramref name="held"/>), and the reserve.
        /// </summary>
        public static int Uses(float burn, int unknown, float alone, int steps, float held, int reserve) =>
            Up(Math.Max(0f, burn) * StaySeconds / 100f) + Unmeasured * Math.Max(0, unknown) + Math.Max(0, Up(alone * Math.Max(0, steps) - held)) + Math.Max(0, reserve);

        /// <summary>Rounded up, a hair's rounding error aside.</summary>
        private static int Up(float units) => (int)Math.Ceiling(units - 0.001f);

        /// <summary>Food for the station's people while it is alone.</summary>
        public static int Food(int residents, int steps) => (Math.Max(0, residents) * Math.Max(0, steps) + EatersPerUnit - 1) / EatersPerUnit;

        /// <summary>What is kept above a want of materials, so a few used ones don't start a trip.</summary>
        private static int Slack(int want) => Math.Max(1, want / 4);

        /// <summary>The shortage of materials, or of a machine's spares, worth a trip.</summary>
        public static int Batch(int want) => Math.Max(1, want / 4);

        /// <summary>
        /// A material: up to a stack aboard where something is made of it (the crafts take from the sub alone, and at sea nothing can be
        /// fetched); nothing in the station uses its own. What neither side has is no shortage here. <paramref name="batch"/>: a quarter of a
        /// stack missing is worth a trip, whatever little the station has.
        /// </summary>
        public static (BalanceSide Boat, BalanceSide Station) Material(int boatHave, int stationHave, int stack, out int batch)
        {
            int want = Math.Min(stack, boatHave + stationHave);
            batch = stack - boatHave >= Batch(stack) ? 1 : Batch(stack);
            return (new BalanceSide(boatHave, want, want + Slack(stack)), new BalanceSide(stationHave, 0, 0));
        }

        /// <summary>An ore or another thing only taken apart: all of it where that is done; where both can, or neither, it stays.</summary>
        public static (BalanceSide Boat, BalanceSide Station) Raw(int boatHave, int stationHave, bool boatBreaks, bool stationBreaks)
        {
            if (boatBreaks == stationBreaks) { return (new BalanceSide(boatHave, 0, BalanceSide.All), new BalanceSide(stationHave, 0, BalanceSide.All)); }
            int all = boatHave + stationHave;
            return boatBreaks ? (new BalanceSide(boatHave, all, BalanceSide.All), new BalanceSide(stationHave, 0, 0)) : (new BalanceSide(boatHave, 0, 0), new BalanceSide(stationHave, all, BalanceSide.All));
        }

        /// <summary>A module's crate: all of them into the station.</summary>
        public static (BalanceSide Boat, BalanceSide Station) Crate(int boatHave, int stationHave) =>
            (new BalanceSide(boatHave, 0, 0), new BalanceSide(stationHave, boatHave + stationHave, BalanceSide.All));
    }
}
