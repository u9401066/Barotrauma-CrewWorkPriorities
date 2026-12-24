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
        /// <summary>Weapons, rounds and turret ammunition.</summary>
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
    /// wants, and nothing goes to and fro. The wants come from what each side uses: its machines, its people, its guns, and
    /// where things are made.
    /// </summary>
    internal static class BalanceRules
    {
        /// <summary>World steps the station is taken to be alone when nobody knows (APPROX A-26.71).</summary>
        public const int UsualSteps = 3;
        /// <summary>... and the most that is provided for.</summary>
        public const int MostSteps = 15;
        /// <summary>The sub's cabinets are full above this share of their slots: what it has too much of goes over without being needed there.</summary>
        public const float Full = 0.85f;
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

        /// <summary>What a full sub sends over although the station isn't short: what it can give, until the station holds <paramref name="cap"/>.</summary>
        public static BalanceMove Spill(in BalanceSide boat, in BalanceSide station, int cap) =>
            new BalanceMove(HomeSide.Station, Math.Min(boat.Spare, Math.Max(0, cap - station.Have)));

        /// <summary>A load already offered is still right: the receiver, with the load, isn't over what it may hold, and the giver, without it, isn't short.</summary>
        public static bool StillRight(in BalanceSide from, in BalanceSide to, int most) => to.Have <= Math.Max(to.Want, most) && from.Have >= from.Want;

        /// <summary>The steps to provide for: the last absence, between the usual and the most.</summary>
        public static int Steps(int? last) => Math.Max(UsualSteps, Math.Min(MostSteps, last ?? UsualSteps));

        /// <summary>
        /// Fuel for the station's generators: spares for the stay (<paramref name="spares"/>) or one per machine and step while it is
        /// alone, whichever is more, and the reserve. No machine: none.
        /// </summary>
        public static int Fuel(int spares, int machines, int steps, int reserve) => machines <= 0 ? 0 : Math.Max(spares, machines * Math.Max(0, steps)) + Math.Max(0, reserve);

        /// <summary>Food for the station's people while it is alone.</summary>
        public static int Food(int residents, int steps) => (Math.Max(0, residents) * Math.Max(0, steps) + EatersPerUnit - 1) / EatersPerUnit;

        /// <summary>What is kept above a want of materials, so a few used ones don't start a trip.</summary>
        private static int Slack(int want) => Math.Max(1, want / 4);

        /// <summary>The shortage of materials, or of a machine's spares, worth a trip.</summary>
        public static int Batch(int want) => Math.Max(1, want / 4);

        /// <summary>
        /// A material: a stack where it is worked with, and nothing kept where it isn't. Both make things: the sub's stack first (it sails
        /// with it, and what is lent to the station can't be fetched at sea), the station up to a stack of what is left above the sub's
        /// keep. Nobody makes anything: it stays where it is.
        /// </summary>
        public static (BalanceSide Boat, BalanceSide Station) Material(int boatHave, int stationHave, int stack, bool boatMakes, bool stationMakes)
        {
            if (!boatMakes && !stationMakes) { return Stays(boatHave, stationHave); }
            var boat = Maker(boatHave, stack, boatMakes);
            int share = boatMakes ? Math.Max(0, Math.Min(stack, boatHave + stationHave - boat.Keep)) : stack;
            return (boat, Maker(stationHave, share, stationMakes));
        }

        /// <summary>An ore or another thing only taken apart: all of it where that is done, half each where both can.</summary>
        public static (BalanceSide Boat, BalanceSide Station) Raw(int boatHave, int stationHave, bool boatBreaks, bool stationBreaks)
        {
            if (!boatBreaks && !stationBreaks) { return Stays(boatHave, stationHave); }
            int all = boatHave + stationHave;
            if (boatBreaks && stationBreaks) { return (Maker(boatHave, all / 2, true), Maker(stationHave, all / 2, true)); }
            return boatBreaks ? (new BalanceSide(boatHave, all, BalanceSide.All), new BalanceSide(stationHave, 0, 0)) : (new BalanceSide(boatHave, 0, 0), new BalanceSide(stationHave, all, BalanceSide.All));
        }

        /// <summary>A module's crate: all of them into the station.</summary>
        public static (BalanceSide Boat, BalanceSide Station) Crate(int boatHave, int stationHave) =>
            (new BalanceSide(boatHave, 0, 0), new BalanceSide(stationHave, boatHave + stationHave, BalanceSide.All));

        /// <summary>Nothing of it moves.</summary>
        private static (BalanceSide, BalanceSide) Stays(int boatHave, int stationHave) => (new BalanceSide(boatHave, 0, BalanceSide.All), new BalanceSide(stationHave, 0, BalanceSide.All));

        /// <summary>A side that works with the material (it wants <paramref name="want"/>), or doesn't.</summary>
        private static BalanceSide Maker(int have, int want, bool makes) => makes ? new BalanceSide(have, want, want + Slack(want)) : new BalanceSide(have, 0, 0);
    }
}
