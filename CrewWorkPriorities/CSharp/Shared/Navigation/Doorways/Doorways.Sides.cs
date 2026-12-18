// 2.22.8 K2 (SPEC-2.22.8 §3.5, D5, APPROX A-8.9). A door's sides: App/Wiring sets HullChart.DoorSide to OpenableFrom, so the
// chart's portals become one-way where a closed door's buttons are only on one side; the DoorJob appraisal reads the same
// rule (ButtonOnlyAcross). A walker in a room can open a door when it is open (or broken), has built-in buttons or no
// buttons at all (vanilla's direct use, Door.Select), or one of its buttons is in that room or a neighbour on the same side
// (one hop through another gap, not across this door: A-8.9); a door with buttons on neither side (a far panel) stays
// two-way (the safe side: the 2.22.7 chart). With <BoardFixes doorboard="false"> every door is openable
// from both sides (the 2.22.7 chart). The button rooms are kept per door for the round (no allocation after the first look).
// Ref R53: Door.cs Select :398-404 (no buttons: usable directly; HasIntegratedButtons) @ v1.15.40.0 (idea only).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K2): from which side a door can be opened.</summary>
    internal static partial class Doorways
    {
        /// <summary>No button room known (a button outside or carried).</summary>
        private static readonly Hull[] NoHulls = new Hull[0];
        /// <summary>Each door's button rooms (empty: no buttons; null entry never stored).</summary>
        private static readonly Dictionary<Door, Hull[]> buttonHulls = new Dictionary<Door, Hull[]>();

        /// <summary>
        /// A walker in <paramref name="side"/> can open and pass <paramref name="door"/>: doorboard off, the door open or broken,
        /// built-in buttons or none, a button in that room or a neighbour on the same side, or (unknown geometry, the safe side)
        /// no button on either side. Cheap (the chart asks per portal): no allocation after the door's first look.
        /// </summary>
        internal static bool OpenableFrom(Door door, Hull side)
        {
            if (!DoorIntents.SwitchOn || door?.Item == null || side == null || door.IsOpen || door.IsBroken || door.HasIntegratedButtons) { return true; }
            var rooms = ButtonHulls(door);
            if (rooms.Length == 0 || ButtonOn(door, side, rooms)) { return true; }
            return !TwoSides(door, out var a, out var b) || !ButtonOn(door, side == a ? b : a, rooms);
        }

        /// <summary>A button of the door (in <paramref name="rooms"/>) is in <paramref name="side"/> or a neighbour of it not across the door.</summary>
        private static bool ButtonOn(Door door, Hull side, Hull[] rooms)
        {
            if (side == null) { return false; }
            var own = door.LinkedGap;
            for (int i = 0; i < rooms.Length; i++)
            {
                var room = rooms[i];
                if (room == side) { return true; }
                if (Across(door, side, room)) { continue; }
                var gaps = side.ConnectedGaps;
                for (int g = 0; g < gaps.Count; g++)
                {
                    var gap = gaps[g];
                    if (gap == null || gap == own || !gap.IsRoomToRoom) { continue; }
                    var linked = gap.linkedTo;
                    for (int k = 0; k < linked.Count; k++)
                    {
                        if (linked[k] == room) { return true; }
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// For the DoorJob appraisal (D5): <paramref name="door"/> is shut, its buttons only on the far side from
        /// <paramref name="bot"/>, and the chart knows no way round to that side for it.
        /// </summary>
        internal static bool ButtonOnlyAcross(Door door, Character bot)
        {
            if (door?.Item == null || bot == null || door.IsOpen || !TwoSides(door, out var a, out var b)) { return false; }
            var near = NearSide(door, bot, a, b);
            if (OpenableFrom(door, near)) { return false; }
            var far = near == a ? b : a;
            return float.IsInfinity(HullChart.Seconds(bot, far));
        }

        /// <summary>The door in words for a spoken line ("the door between [a] and [b]", else its name).</summary>
        internal static string Spoken(Door door)
        {
            if (door?.Item == null) { return ""; }
            if (!TwoSides(door, out var a, out var b)) { return door.Item.Name; }
            return Lines.Get("ship.door.between", "[a]和[b]之間的門", ("a", Storage.HullName(a)), ("b", Storage.HullName(b)));
        }

        /// <summary>The door's two rooms (false: not a room-to-room door).</summary>
        private static bool TwoSides(Door door, out Hull a, out Hull b)
        {
            a = b = null;
            var linked = door.LinkedGap?.linkedTo;
            if (linked == null) { return false; }
            for (int i = 0; i < linked.Count; i++)
            {
                if (linked[i] is not Hull h) { continue; }
                if (a == null) { a = h; }
                else if (b == null && h != a) { b = h; }
            }
            return a != null && b != null;
        }

        /// <summary>Which of the door's rooms <paramref name="c"/> is on (its own room if one of them, else by the side of the door it stands).</summary>
        private static Hull NearSide(Door door, Character c, Hull a, Hull b)
        {
            if (c.CurrentHull == a || c.CurrentHull == b) { return c.CurrentHull; }
            int side = Side(door, c);
            Vector2 d = a.WorldPosition - door.Item.WorldPosition;
            int aSide = System.Math.Sign(door.IsHorizontal ? d.Y : d.X);
            return side == aSide ? a : b;
        }

        /// <summary><paramref name="room"/> is the door's other room seen from <paramref name="side"/> (a button there is across the door).</summary>
        private static bool Across(Door door, Hull side, Hull room)
        {
            var linked = door.LinkedGap?.linkedTo;
            if (linked == null) { return false; }
            bool hasSide = false, hasRoom = false;
            for (int i = 0; i < linked.Count; i++)
            {
                if (linked[i] == side) { hasSide = true; }
                if (linked[i] == room) { hasRoom = true; }
            }
            return hasSide && hasRoom;
        }

        /// <summary>The rooms of the door's buttons, looked up once per round (DoorControl.Buttons: the wired or linked controllers near it).</summary>
        private static Hull[] ButtonHulls(Door door)
        {
            if (buttonHulls.TryGetValue(door, out var rooms)) { return rooms; }
            var buttons = DoorControl.Buttons(door);
            int n = 0;
            for (int i = 0; i < buttons.Count; i++)
            {
                if (buttons[i]?.CurrentHull != null) { n++; }
            }
            rooms = n == 0 ? NoHulls : new Hull[n];
            n = 0;
            for (int i = 0; i < buttons.Count; i++)
            {
                if (buttons[i]?.CurrentHull is Hull h) { rooms[n++] = h; }
            }
            buttonHulls[door] = rooms;
            return rooms;
        }

        /// <summary>The door <paramref name="item"/> is, or the one its button works (null: neither).</summary>
        internal static Door DoorFor(Item item) => item == null ? null : DoorOf(item);
    }
}
