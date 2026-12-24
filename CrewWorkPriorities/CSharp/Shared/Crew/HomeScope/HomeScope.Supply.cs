// 2.26.2 (<HomeFixes stationgear>). The owner, 2026-12-24: at our own station the crew simply changes into the better things lying
// there; it is the home they are supplied from. Until then a normal need never crossed the dock, so nobody wore or took any of it.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// When our own station supplies the crew's gear: joined and part of home, in calm, no alarm there, nobody needed aboard, no
    /// recall. What it gives (above its reserve, never a resident's or a player's) is Loadout.StationGives, for good
    /// (<see cref="DrawNeed.Restock"/>); nothing of the sub's goes to the station by this.
    /// </summary>
    internal static partial class HomeScope
    {
        /// <summary>The station supplies the crew now, as of the last refresh.</summary>
        internal static bool Supplying { get => Mine.Supplying; private set => Mine.Supplying = value; }
        /// <summary>The bots that may go and take their gear from it, as of the last refresh.</summary>
        private static HashSet<Barotrauma.Character> supplied => Mine.supplied;

        /// <summary>This bot may take its gear from the station now: it stands there, or the sub can spare it for the walk.</summary>
        internal static bool Supplies(Barotrauma.Character c) =>
            supplied.Contains(c) && (InStation(c) || aboardHands > SubWatchFor(WatchHeld(), Settings.SubWatch));

        /// <summary>A bot leaves the sub for its gear: the watch counts one less until the next refresh.</summary>
        internal static void LeavesForGear(Barotrauma.Character c)
        {
            if (!InStation(c)) { aboardHands--; }
        }

        /// <summary>Once a second, after the counts of the station gate.</summary>
        private static void RefreshSupply()
        {
            supplied.Clear();
            Supplying = Fixes.StationGear.On && IsHome(Station) && !Recall && !StationAlarm.On && WorldState.Holds(Cond.Peace | Cond.NotBoarded) && !SubNeedsHands();
            if (!Supplying) { return; }
            foreach (var c in Barotrauma.Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || c.Removed || !Config.IsManagedBot(c)) { continue; }
                if (InStation(c) || WhyNotAt(c, Station, HomeWork.Upkeep, false, quiet: true) == null) { supplied.Add(c); }
            }
        }

        /// <summary>
        /// The thing belongs where it lies from now on: the old garment in the station's cabinet its better one came from, or that
        /// one put back. Its record would have the carry-back bring it "home" again.
        /// </summary>
        internal static void StaysHere(Barotrauma.Item item)
        {
            if (Station != null) { Forget(item); }
        }
    }
}
