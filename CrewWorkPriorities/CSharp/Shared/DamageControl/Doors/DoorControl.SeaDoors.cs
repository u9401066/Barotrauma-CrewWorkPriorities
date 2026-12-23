using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Doors and hatches to the sea: who can open them, and what one nobody can open costs on a path (2.26.1).</summary>
    internal static partial class DoorControl
    {
        /// <summary>
        /// The bot gets through this door: no door there, open or broken, or it has a button this bot may use. Never through a duct block, nor
        /// through one welded shut or jammed.
        /// </summary>
        internal static bool CanOpen(Door door, Character bot) =>
            door == null || (!door.Impassable && (door.IsOpen || door.IsBroken ||
                (!door.IsStuck && !door.IsJammed && HandWorked(door) && WayButton(door, bot, null) != null)));

        /// <summary>Wires seldom change: a door's buttons are counted again after this (s).</summary>
        private const double WiringAge = 60.0;

        /// <summary>
        /// Somebody can open it by hand, whoever: built-in buttons or one near it (or it opens for whoever comes near). The hatch of a docking
        /// port has none, only docking opens it: no way out, and no way in for a miner, who hung under it with the ore (the Typhon, 12-24).
        /// </summary>
        internal static bool HandWorked(Door door)
        {
            if (door.Impassable) { return false; }
            if (door.HasIntegratedButtons) { return true; }
            double now = GameClock.Now;
            if (handWorked.TryGetValue(door, out var known) && now - known.At < WiringAge) { return known.Works; }
            bool works = Controllers(door).Count > 0 || Fed(door).Count > 0 || door.Item.GetDirectlyConnectedComponent<MotionSensor>() != null;
            handWorked[door] = (works, now);
            return works;
        }

        /// <summary>
        /// What to press to get through a shut door: <see cref="FindButton"/>'s, else for a door to the sea one its signal comes from. Only for
        /// whoever wants through, never to shut it: that button opens the airlock's inner door, the sea in it runs into the boat, somebody shuts
        /// the inner door, the outer one opens again, and so on.
        /// </summary>
        internal static Item WayButton(Door door, Character bot, Hull from, ICollection<Item> skip = null) =>
            door.HasIntegratedButtons || Controllers(door).Count > 0 ? FindButton(door, bot, from, skip) : Pick(Fed(door), door, bot, from, skip);

        /// <summary>The buttons near a door to the sea that its signal comes from (<see cref="Feeding"/>).</summary>
        private static List<Controller> Fed(Door door) => Doorways.IsWayOut(door) ? Near(door, Feeding(door)) : new List<Controller>();

        /// <summary>
        /// The buttons a door's signal comes from: backwards from its own inputs through logic, relays and other doors. The game's search stops at
        /// another door and at a relay's switch, so it finds no button for an outer door that opens when the inner one shuts (the airlock of
        /// Royal Honk 2 and others). Not through a docking port: its button docks, nobody swims out by it.
        /// </summary>
        private static List<Controller> Feeding(Door door)
        {
            var found = new List<Controller>();
            var seen = new HashSet<Connection>();
            var open = new Stack<Connection>();
            foreach (var input in door.Item.Connections ?? new List<Connection>()) { if (input.Name is "toggle" or "set_state") { open.Push(input); } }
            while (open.Count > 0)
            {
                foreach (var from in open.Pop().Recipients)
                {
                    if (!from.IsOutput || from.Item == null || !seen.Add(from)) { continue; }
                    if (from.Item.GetComponent<Controller>() is Controller button && !found.Contains(button)) { found.Add(button); }
                    if (from.Item.GetComponent<DockingPort>() != null) { continue; }
                    foreach (var input in from.Item.Connections) { if (!input.IsOutput && !input.IsPower && seen.Add(input)) { open.Push(input); } }
                }
            }
            return found;
        }

        /// <summary>
        /// A way past a shut hatch that can be opened costs this much more: the path doesn't know of the hatch and nobody would press its button.
        /// Taken only where no other way leads in (a sensor opens some of them).
        /// </summary>
        private const float PastHatch = 200f;

        /// <summary>
        /// IndoorsSteeringManager.GetNodePenalty: a shut door to the sea nobody can open is no way. Vanilla (CanAccessDoor) takes a door
        /// without any button for one that may be passed, and on some boats the waypoint in the water is joined straight to the one in the
        /// room, the hatch between them on neither (the Typhon's lower docking port): every way home from below led there, and the bot hung
        /// under it. Home only: in a wreck or an enemy boat the path has to lead up to the door, that's how the bot finds the one to cut
        /// (<see cref="SelfRescue"/>). Called by SuitRun.PathCostPostfix, the one postfix on the path's cost.
        /// </summary>
        internal static void NodePenaltyPostfix(Character bot, PathNode node, PathNode nextNode, ref float? result)
        {
            if (!result.HasValue || node?.Waypoint is not WayPoint from || nextNode?.Waypoint is not WayPoint to) { return; }
            try
            {
                var door = to.ConnectedDoor;
                bool past = door == null;
                if (past)
                {
                    // Between the water and a room, past no door the path knows of.
                    if ((from.CurrentHull == null) == (to.CurrentHull == null) || from.ConnectedGap != null || to.ConnectedGap != null) { return; }
                    door = SeaDoorBetween(from.WorldPosition, to.WorldPosition, (from.CurrentHull ?? to.CurrentHull).Submarine);
                }
                if (door == null || door.CanBeTraversed || !Doorways.IsWayOut(door) || !Config.IsManagedBot(bot) || !HomeScope.IsHome(door.Item.Submarine)) { return; }
                if (!HandWorked(door)) { result = null; }
                else if (past) { result += PastHatch; }
            }
            catch (Exception e) { ModLog.Error("DoorControl.NodePenalty", e); }
        }

        /// <summary>The door or hatch to the sea that the straight line between two points goes through; null: none.</summary>
        private static Door SeaDoorBetween(Vector2 a, Vector2 b, Submarine sub)
        {
            foreach (var door in Door.DoorList)
            {
                if (door.Item.Submarine != sub || !Doorways.IsWayOut(door)) { continue; }
                Vector2 at = door.Item.WorldPosition;
                Rectangle rect = door.Item.WorldRect;
                if (door.LinkedGap.IsHorizontal)
                {
                    if ((a.X - at.X) * (b.X - at.X) >= 0f) { continue; }
                    float y = MathHelper.Lerp(a.Y, b.Y, (at.X - a.X) / (b.X - a.X));
                    if (y <= rect.Y && y >= rect.Y - rect.Height) { return door; }
                }
                else
                {
                    if ((a.Y - at.Y) * (b.Y - at.Y) >= 0f) { continue; }
                    float x = MathHelper.Lerp(a.X, b.X, (at.Y - a.Y) / (b.Y - a.Y));
                    if (x >= rect.X && x <= rect.X + rect.Width) { return door; }
                }
            }
            return null;
        }
    }
}
