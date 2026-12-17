// contract 2.22.2 C0 (SPEC-2.22.2.md M3; ADDENDUM §19.2, C5, C24, C25). Owner after fan-out: K3 (refines PlaceOf's Away into
// Water / EnemyVessel / OtherVessel / Outpost / Wreck / Ruin and moves the friend-or-foe callers onto IsCrew). Frozen: the
// signatures and the Place values (append only). IsCrew delegates to OurTeam and never re-derives the PvP rule.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Where a character is, for the crew (ADDENDUM §19.2; refines HomeScope's Away).</summary>
    internal enum Place
    {
        /// <summary>On a home sub (HomeScope).</summary>
        Home = 0,
        /// <summary>In our station.</summary>
        Station,
        /// <summary>Elsewhere, not refined (the C0 base mapping; K3 refines it into the values below).</summary>
        Away,
        /// <summary>In no hull.</summary>
        Water,
        /// <summary>On a sub that is not an outpost and whose team is not ours (by IsCrew).</summary>
        EnemyVessel,
        /// <summary>On a sub that is neither ours nor hostile.</summary>
        OtherVessel,
        /// <summary>In an outpost.</summary>
        Outpost,
        /// <summary>In a wreck.</summary>
        Wreck,
        /// <summary>In a ruin.</summary>
        Ruin,
    }

    /// <summary>
    /// One owner of friend or foe and of where someone is (SPEC M3, ADDENDUM §19.2). C0: IsCrew is OurTeam's answer and
    /// PlaceOf the base mapping (Home, Station, Away), so nothing changes until K3 refines them.
    /// </summary>
    internal static class Sides
    {
        /// <summary>The character is crew (our team by OurTeam; in PvP both teams are, C24).</summary>
        public static bool IsCrew(Character c) => c != null && c.OnOurTeam();

        /// <summary>Where the character is: Home, Station or Away (C0 base mapping by HomeScope).</summary>
        public static Place PlaceOf(Character c)
        {
            var hull = c?.CurrentHull ?? c?.AnimController?.CurrentHull;
            if (hull == null) { return Place.Away; }
            return HomeScope.PlaceOf(hull.Submarine) switch
            {
                HomePlace.Sub => Place.Home,
                HomePlace.Station => Place.Station,
                _ => Place.Away,
            };
        }
    }
}
