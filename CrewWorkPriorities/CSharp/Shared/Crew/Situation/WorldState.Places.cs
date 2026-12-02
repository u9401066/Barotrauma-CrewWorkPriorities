using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Where someone or something is: in our subs, at a site to explore, inside or out.</summary>
    internal static partial class WorldState
    {
        /// <summary>
        /// The first seconds of a round: a player whose client is still loading has no room yet ("outside"), and isn't
        /// really out in the water.
        /// </summary>
        public static bool Unplaced(Character c) =>
            c != null && c.CurrentHull == null && c.Submarine == null && Timing.TotalTime - RoundStart < PlacementGrace;

        private const double PlacementGrace = 20.0;

        /// <summary>
        /// Set dressing: a device sprite nobody can use (NonInteractable; hidden-in-game relays and batteries still work). Some subs stack decorative
        /// reactors, pumps or cabinets around the real one; they have no fuel, wiring or contents and never count.
        /// </summary>
        public static bool IsDecor(Item item) => item == null || item.NonInteractable;

        /// <summary>Our main sub, or one of our own subs docked to it (shuttles, drones).</summary>
        public static bool IsCrewSub(Submarine sub)
        {
            var mainSub = Submarine.MainSub;
            if (sub == null || mainSub == null) { return false; }
            return sub == mainSub || (sub.TeamID == mainSub.TeamID && sub.IsConnectedTo(mainSub));
        }

        /// <summary>A place to explore: not ours (or docked to ours) and not the friendly outpost: wrecks, ruins, beacon stations, other subs and outposts.</summary>
        internal static bool IsSite(Submarine sub) =>
            sub != null && !IsCrewSub(sub) && !(sub.Info?.IsOutpost == true && Level.IsLoadedFriendlyOutpost);

        // Character.CurrentHull is only refreshed while the character is enabled; the server disables
        // AI characters far from every client, so fall back to the ragdoll's hull.
        internal static bool IsInside(Character c, Submarine mainSub) =>
            (c.CurrentHull ?? c.AnimController?.CurrentHull) != null && (c.Submarine == mainSub || IsCrewSub(c.Submarine));
    }
}
