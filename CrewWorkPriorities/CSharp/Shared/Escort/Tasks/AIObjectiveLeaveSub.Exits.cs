using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Which way out: the openings to the sea, and the one to take.</summary>
    internal sealed partial class AIObjectiveLeaveSub
    {
        /// <summary>
        /// The sea door, hatch or opening of a way out (a broken door is an open one). Of several doors one that is open, then one that can be
        /// opened (by <paramref name="bot"/>; none given: by anybody): the Dugong's only airlock has a docking hatch nobody can open beside its
        /// door, and the first one found shut everybody in. Out of a wreck or a ruin a hole in the wall big enough to swim through counts too.
        /// </summary>
        internal static Gap SeaGap(Hull hull, bool holes = false, Character bot = null)
        {
            Gap best = null;
            int bestRank = int.MaxValue;
            foreach (var g in hull.ConnectedGaps)
            {
                if (g.IsRoomToRoom || g.ConnectedDoor is not Door door || door.Impassable) { continue; }
                int rank = SeaDoorRank(door, bot);
                if (rank >= bestRank) { continue; }
                best = g;
                bestRank = rank;
            }
            if (bestRank < Shut) { return best; }
            return hull.ConnectedGaps.FirstOrDefault(g => !g.IsRoomToRoom && g.ConnectedDoor == null && (holes || g.ConnectedWall == null) && g.Open > 0.5f && g.Size >= 50f && Passable(g)) ?? best;
        }

        /// <summary>The rank of a sea door that can't be opened (<see cref="SeaDoorRank"/>).</summary>
        private const int Shut = 2;

        /// <summary>How good a door to the sea is as a way: 0 open or broken, 1 it can be opened (by the bot; none given: by anybody), <see cref="Shut"/> not.</summary>
        internal static int SeaDoorRank(Door door, Character bot) =>
            door.CanBeTraversed ? 0 : (bot == null ? DoorControl.HandWorked(door) : DoorControl.CanOpen(door, bot)) ? 1 : Shut;

        /// <summary>
        /// A way out or in that this bot can take: an exit, and its sea door is open or the bot can open it. The one test for every way out of home
        /// and back. A room only named an airlock (the Dugong's "airlock access", a docked airlock) has no door to swim in by: it counts for a bot
        /// in a room, not for one in the water.
        /// </summary>
        internal static bool WayThrough(Hull hull, Character bot) =>
            Escort.IsExit(hull) && (SeaGap(hull, bot: bot) is Gap gap ? DoorControl.CanOpen(gap.ConnectedDoor, bot) : bot.CurrentHull != null);

        /// <summary>Nothing solid across the opening (a ruin's openings can have a wall right behind them).</summary>
        private static bool Passable(Gap gap)
        {
            if (gap.Submarine == null) { return true; }
            Vector2 across = gap.IsHorizontal ? new Vector2(120f, 0f) : new Vector2(0f, 120f);
            return Submarine.PickBody(ConvertUnits.ToSimUnits(gap.Position - across), ConvertUnits.ToSimUnits(gap.Position + across), collisionCategory: Physics.CollisionWall) == null;
        }

        internal static Vector2 Outward(Gap gap, Hull hull) =>
            gap.IsHorizontal ? new Vector2(Math.Sign(gap.WorldPosition.X - hull.WorldPosition.X), 0f) : new Vector2(0f, Math.Sign(gap.WorldPosition.Y - hull.WorldPosition.Y));

        /// <summary>The way out on the far side of the sub (or behind rock) is worth this much of a detour less.</summary>
        private const float BlockedExit = 4000f;

        /// <summary>From just outside the way out straight to the goal: neither the sub nor rock in between.</summary>
        private static bool ClearFrom(Gap gap, Hull hull, Vector2 goal)
        {
            Vector2 start = gap.WorldPosition + Outward(gap, hull) * 250f;
            return Submarine.CheckVisibility(ConvertUnits.ToSimUnits(start), ConvertUnits.ToSimUnits(goal), ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;
        }

        /// <summary>
        /// A room the bot may leave by (checked by cwp:selftest): from home (the sub, our own station) only a real way out of
        /// home (the sub and our station joined to it are one), never a hole in a wall; from a wreck or a ruin any room of it.
        /// </summary>
        internal static bool ExitAllowed(bool ours, bool isExit, bool hullAtHome, bool hullOnSub) => ours ? isExit && hullAtHome : hullOnSub;

        /// <summary>A hatch attempt is evidence against one control only if it was used and the hatch stayed shut.</summary>
        internal readonly struct ExitPress
        {
            private readonly int? accepted;
            private readonly double next;

            internal ExitPress(int id, double now, bool pressed)
            {
                accepted = pressed ? id : (int?)null;
                next = now + (pressed ? 1.5 : 0.5);
            }

            internal bool Waiting(double now) => now < next;
            internal bool Unanswered(int id, double now) => accepted == id && !Waiting(now);
            internal ExitPress WhileShut(bool shut) => shut ? this : default;
        }

        /// <summary>
        /// Interlocked hatches can see each other's levers through logic. Prefer this hatch's own control inside
        /// the exit room when reachable. DoorControl still checks access and proximity, including on the fallback.
        /// </summary>
        private Item ExitButton(Door door)
        {
            var first = DoorControl.WayButton(door, character, exitHull, wrongButtons);
            if (first == null || door.HasIntegratedButtons || character.CurrentHull != exitHull) { return first; }
            var direct = door.Item.GetConnectedComponents<Controller>(recursive: false, connectionFilter: c => c.Name is "toggle" or "set_state");
            if (direct.Count == 0 || direct.Any(c => c.Item == first && first.CurrentHull == exitHull)) { return first; }
            var skip = new HashSet<Item>(wrongButtons);
            foreach (var button in DoorControl.Buttons(door))
            {
                if (button.CurrentHull != exitHull || !direct.Any(c => c.Item == button)) { skip.Add(button); }
            }
            var own = DoorControl.WayButton(door, character, exitHull, skip);
            return own != null && character.CanInteractWith(own, checkLinked: false) ? own : first;
        }

        /// <summary>The preferred way out, else the one nearest to the goal (and not too far from the bot), with a clear way to it.</summary>
        private bool PickExit()
        {
            exitHull = null;
            exitGap = null;
            var sub = character.Submarine;
            if (sub == null) { return false; }
            var ai = HumanAIController;
            var prefer = preferred?.Invoke();
            Vector2 goal = toward();
            float bestScore = float.MaxValue;
            // Our sub (and our own station, 2.20.6): its real ways out. A wreck or a ruin: any way to the water, holes in the hull included.
            bool ours = WorldState.IsCrewSub(sub) || HomeScope.PlaceOf(sub) == HomePlace.Station;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || hull.Submarine == null || bad.Contains(hull)) { continue; }
                bool home = hull.Submarine == sub || (HomeScope.IsHome(hull.Submarine) && HomeScope.IsHome(sub));
                if (!ExitAllowed(ours, Escort.IsExit(hull), home, hull.Submarine == sub)) { continue; }
                if (ai != null && ai.UnreachableHulls.Contains(hull)) { continue; }
                var gap = SeaGap(hull, holes: !ours, bot: character);
                if (gap == null) { continue; }
                // Known from here: no need to walk there first and find it can't be opened.
                if (ours && !DoorControl.CanOpen(gap.ConnectedDoor, character)) { continue; }
                if (!ours && hull != prefer && !LocalPath.LeadsOut(gap, Outward(gap, hull))) { continue; }
                float score = hull == prefer ? 0f : Vector2.Distance(gap.WorldPosition, goal) + Vector2.Distance(gap.WorldPosition, character.WorldPosition) * 0.5f +
                    (ours && !ClearFrom(gap, hull, goal) ? BlockedExit : 0f);
                if (score >= bestScore) { continue; }
                bestScore = score;
                exitHull = hull;
                exitGap = gap;
            }
            return exitHull != null;
        }
    }
}
