// 2.27.0 (package W): the ship's watch on plain values: what calls him off, who takes it, when it passes on. Pure: BCL only, no
// game type, the time is a parameter. Read by Duties/ShipWatch and, offline, by the proof of the package.
using System;

namespace CrewWorkPriorities
{
    /// <summary>Where the hand on watch is, as far as calling him off goes.</summary>
    internal enum WatchPlace : byte
    {
        /// <summary>At a dock, or at sea without a seat to hold (coming aboard, on his round, no usable turret): his seat is only where he waits.</summary>
        Free,
        /// <summary>At sea, nothing known out there: seated, or on the way to his seat.</summary>
        Calm,
        /// <summary>The same with a hostile known, or in a fight.</summary>
        Contact,
    }

    /// <summary>Whether he goes for a piece of work.</summary>
    internal enum WatchLeave : byte
    {
        /// <summary>He bids for it like everybody.</summary>
        Goes,
        /// <summary>Only while nobody else could do it.</summary>
        IfNobodyElse,
        /// <summary>He stays.</summary>
        Stays,
    }

    /// <summary>The watch's rules.</summary>
    internal static class WatchRules
    {
        /// <summary>He keeps it at least this long, and it passes on only after this much quiet (s): a creature that comes and goes starts no change.</summary>
        public const double Shortest = 60.0, Quiet = 60.0;
        /// <summary>What a second more on watch than the one who stood least costs (s), and the most that can come to.</summary>
        public const double TurnShare = 0.5, TurnMost = 300.0;
        /// <summary>The cost of the last resort: a caregiver, a profile without a share, whoever holds a station (the helm) or has work in hand in our station.</summary>
        public const float LastResort = 400f;
        /// <summary>The cost for a fighter while our station is under attack.</summary>
        public const float Fighter = 20f;
        /// <summary>
        /// The holder's own cost once his shift is up: more than the 30 % of its worth by which the board holds a lease (30 points, 300 s
        /// at a tenth of a point a second), so whoever stood less takes over, and he goes on when nobody can.
        /// </summary>
        public const float ShiftUp = 400f;

        /// <summary>
        /// Whether he goes for work of class <paramref name="cls"/>. A life always (off the boat the tether asks for nobody else
        /// first); the ship's own work too, with a hostile known only when nobody else could; a station (the helm, while a player is out in
        /// the water) only then, with a hostile known as well; the rest freely while he only waits, at sea when nobody else could, never
        /// with a hostile known.
        /// </summary>
        public static WatchLeave Leaves(WatchPlace place, WorkClass cls) => cls switch
        {
            WorkClass.Life => WatchLeave.Goes,
            WorkClass.Ship => place == WatchPlace.Contact ? WatchLeave.IfNobodyElse : WatchLeave.Goes,
            WorkClass.Station => WatchLeave.IfNobodyElse,
            _ => place switch { WatchPlace.Free => WatchLeave.Goes, WatchPlace.Calm => WatchLeave.IfNobodyElse, _ => WatchLeave.Stays },
        };

        /// <summary>The most a bid can cost: the last hand left still has it, whatever speaks against him (his bid stays above nothing).</summary>
        public const float Most = 900f;

        /// <summary>The shift is up: rotation on, the shift stood (never under <see cref="Shortest"/>) and quiet long enough.</summary>
        public static bool ShiftDue(double stood, double shift, double quietFor) =>
            shift > 0.0 && stood >= Math.Max(shift, Shortest) && quietFor >= Quiet;

        /// <summary>
        /// A bot's cost in seconds: the walk to the watch's room, half of what it stood longer than the one who stood least (times are
        /// weighted by the profile's share), and what makes it the wrong one now.
        /// </summary>
        public static float Cost(float walk, double stood, double least, bool lastResort, bool fighterWanted, bool shiftUp) =>
            Math.Min(Most, Math.Max(0f, walk) + (float)Math.Min(TurnMost, TurnShare * Math.Max(0.0, stood - least)) + (lastResort ? LastResort : 0f) +
                (fighterWanted ? Fighter : 0f) + (shiftUp ? ShiftUp : 0f));
    }
}
