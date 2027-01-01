using Barotrauma;
using System.Linq;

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
            c != null && c.CurrentHull == null && c.Submarine == null && GameClock.Now - RoundStart < PlacementGrace;

        private const double PlacementGrace = 20.0;

        /// <summary>
        /// Set dressing: a device sprite nobody can use (NonInteractable; hidden-in-game relays and batteries still work). Some subs stack decorative
        /// reactors, pumps or cabinets around the real one; they have no fuel, wiring or contents and never count.
        /// </summary>
        public static bool IsDecor(Item item) => item == null || item.NonInteractable;

        /// <summary>
        /// Our main sub, or one of our own subs docked to it (shuttles, drones). Never an outpost, also not one on our own
        /// team (2.20.3: docked at a station the crew owns, bots "tidied" the station's cabinets into the sub and the
        /// sub's oxygen tanks into the station's).
        /// </summary>
        public static bool IsCrewSub(Submarine sub)
        {
            var mainSub = Submarine.MainSub;
            if (sub == null || mainSub == null) { return false; }
            return sub == mainSub || OwnDocked(sub.TeamID == mainSub.TeamID, sub.Info?.IsOutpost == true, sub.IsConnectedTo(mainSub));
        }

        /// <summary>
        /// Joined to something that isn't our own craft (an outpost, our station, a beacon), also through a shuttle of ours. An own
        /// shuttle or drone, or the respawn shuttle, is no dock: with one on the sub nobody held the helm at sea, she never went up by
        /// herself, no gun watch stood and the doors stayed open in a fight (2.26.2).
        /// </summary>
        private static bool AtDock(Submarine mainSub) =>
            mainSub != null && mainSub.DockedTo.Any(s => Foreign(s) || (IsCrewSub(s) && s.DockedTo.Any(t => t != mainSub && Foreign(t))));

        /// <summary>Not one of ours, and not the respawn shuttle.</summary>
        private static bool Foreign(Submarine sub) => !sub.IsRespawnShuttle && !IsCrewSub(sub);

        /// <summary>A hull outside the crew's vessels with a walkable connection back to them.</summary>
        internal static bool ConnectedForRecall(Submarine sub)
        {
            var main = MainSub;
            return sub != null && main != null && !IsCrewSub(sub) && sub.IsConnectedTo(main);
        }

        /// <summary>A docked sub that counts as ours. Checked by cwp:selftest.</summary>
        internal static bool OwnDocked(bool sameTeam, bool outpost, bool connected) => sameTeam && !outpost && connected;

        /// <summary>An outpost where the crew is at home: the level's friendly one, or one on the crew's own team.</summary>
        internal static bool IsFriendlyOutpost(Submarine sub) =>
            sub?.Info?.IsOutpost == true && (Level.IsLoadedFriendlyOutpost || (Submarine.MainSub != null && sub.TeamID == Submarine.MainSub.TeamID));

        /// <summary>
        /// An outpost on the crew's own team: Home &amp; Harbor's player outpost (OutpostBuilder sets its TeamID to Team1, like
        /// the main sub's). Never an NPC outpost (FriendlyNPC) and never a crew sub, so <see cref="IsCrewSub"/> keeps leaving
        /// it out. 2.20.6: the home scope (<see cref="HomeScope"/>) asks this; the rest goes through HomeScope (a lint
        /// keeps it so, with dated exceptions for 2.20.5's callers).
        /// </summary>
        internal static bool IsOwnOutpost(Submarine sub)
        {
            var mainSub = Submarine.MainSub;
            return sub != null && mainSub != null && sub != mainSub && sub.Info?.IsOutpost == true && sub.TeamID == mainSub.TeamID;
        }

        /// <summary>A place to explore: not ours (or docked to ours) and not the friendly outpost: wrecks, ruins, beacon stations, other subs and outposts.</summary>
        internal static bool IsSite(Submarine sub) =>
            sub != null && !IsCrewSub(sub) && !IsFriendlyOutpost(sub);

        /// <summary>
        /// In a room of the main sub or of a crew sub docked to it: aboard the ship, never in our own station (2.20.6 renamed
        /// it from IsInside; "at home", the station included while it is joined, is <see cref="HomeScope.IsAtHome"/>).
        /// Character.CurrentHull is only refreshed while the character is enabled; the server disables AI characters far
        /// from every client, so it falls back to the ragdoll's hull.
        /// </summary>
        internal static bool IsAboard(Character c, Submarine mainSub) =>
            (c.CurrentHull ?? c.AnimController?.CurrentHull) != null && (c.Submarine == mainSub || IsCrewSub(c.Submarine));
    }
}
