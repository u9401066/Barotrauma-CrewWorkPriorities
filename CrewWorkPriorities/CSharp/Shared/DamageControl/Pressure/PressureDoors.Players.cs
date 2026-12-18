// 2.22.3 K3 (SPEC-2.22.3 §3.9): who is in a flooding compartment or on the way out of it (an occupant holds its door open),
// and the players (D3: a player there, at a boundary door or just through it keeps it open; a bot only shouts). Players are
// counted, never assigned, never shut in and never pushed by a door. A player's use of a door is read from Door.lastUser,
// polled once a second (vanilla publishes no event; CWP's ShipEvents.DoorChanged covers only restricting doors). 2.22.8 (K2,
// §3.4): with the board deciding doors (doorboard), the touch is DoorTouch's traced source instead (no poll).
// Ref R27: Door.cs (lastUser :67, set by ToggleState :391 and ReceiveSignal :868) @ v1.15.40.0. Ref R26: Character.cs
// (IsProtectedFromPressure :6362) @ v1.15.40.0. Ref R34: Character.cs (IsPlayer :175, IsBot :186, SelectedBy :1039).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The occupants of the flooding compartments and the players at their doors (2.22.3 §3.9).</summary>
    internal static partial class PressureDoors
    {
        /// <summary>Every home door's state and last user at the last poll.</summary>
        private static readonly Dictionary<Door, (bool Open, Character Last)> seen = new Dictionary<Door, (bool, Character)>();
        /// <summary>The player who last opened or closed each door, and when.</summary>
        private static readonly Dictionary<Door, (Character Who, double At)> touched = new Dictionary<Door, (Character, double)>();

        /// <summary>
        /// A player opened or closed the door since the last poll: its last user changed to a player, or its state changed with
        /// a player at the door or a button (2.22.3 review, pressure-6: "set_state" leaves the last user as it was).
        /// </summary>
        private static void Touches(double now)
        {
            if (DoorIntents.BoardDecides)
            {
                seen.Clear();
                return;
            }
            if (seen.Count > 1024) { seen.Clear(); }
            foreach (var door in Door.DoorList)
            {
                if (door?.Item == null || door.Item.Removed || !ShipFacts.HomeDoor(door)) { continue; }
                var last = door.lastUser;
                bool open = door.IsOpen;
                if (seen.TryGetValue(door, out var was) && (was.Open != open || was.Last != last))
                {
                    var who = was.Last != last && last != null && last.IsPlayer ? last : was.Open != open ? DoorControl.PlayerAtControls(door) : null;
                    if (who != null) { touched[door] = (who, now); }
                }
                seen[door] = (open, last);
            }
        }

        /// <summary>This player used the door within <see cref="TouchSeconds"/> (2.22.8, the board deciding: DoorTouch's last change by this player).</summary>
        private static bool Touched(Door door, Character player, double now)
        {
            if (DoorIntents.BoardDecides) { return DoorTouch.Last(door, out var source, out double at) && source == DoorSource.Player && DoorTouch.LastUser(door) == player && now - at <= TouchSeconds; }
            return touched.TryGetValue(door, out var t) && t.Who == player && now - t.At <= TouchSeconds;
        }

        /// <summary>
        /// Someone whose life the water would take (§3.9): alive (awake or not: a body that can still be saved is never shut in),
        /// human, crew or a friendly NPC (never an enemy or a creature), and without protection from the pressure.
        /// </summary>
        private static bool Counts(Character c) =>
            c != null && !c.Removed && !c.IsDead && c.IsHuman && !c.IsProtectedFromPressure && !c.IsImmuneToPressure && (Sides.IsCrew(c) || Patients.FriendlyNpcHuman(c));

        /// <summary>
        /// Who is in each compartment or on the way out of it, the doors their ways out cross (held open), and the players at
        /// the doors (D3): (a) in a compartment room; (b) in no room (in the doorway's gap, outside) within
        /// <see cref="PlayerRadius"/> of a boundary door on its wet side (2.22.3 review, pressure-8: someone in another room is
        /// in that room, whatever side of the door's line it is on); (c) a bot whose suit-run plan or whose lease's cached
        /// route goes through the door.
        /// </summary>
        private static void Occupy(double now)
        {
            if (compartments.Count == 0) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (Counts(c))
                {
                    var hull = c.CurrentHull;
                    if (hull != null && roomOf.TryGetValue(hull, out var comp)) { Inside(c, comp); }
                    foreach (var b in boundaries.Values)
                    {
                        if (hull != null && b.Of.Rooms.Contains(hull)) { continue; }
                        bool wet = hull == null && Near(c, b.Door, PlayerRadius) && WetSide(c, b);
                        if (wet || (c.IsBot && SuitRun.RouteCrosses(c, b.Door.LinkedGap))) { Hold(b, c); }
                    }
                    if (c.IsBot) { LeaseRoutes(c); }
                }
                if (!c.IsPlayer || c.Removed || c.IsDead) { continue; }
                // D3: a player (suited or not) in a compartment, at a boundary door (either side) or who just used it: never shut in.
                Compartment inside = null;
                if (c.CurrentHull is Hull at) { roomOf.TryGetValue(at, out inside); }
                foreach (var b in boundaries.Values)
                {
                    if ((b.Of == inside || Near(c, b.Door, PlayerRadius) || Touched(b.Door, c, now)) && !d3.ContainsKey(b.Door)) { d3[b.Door] = c; }
                }
            }
        }

        /// <summary>
        /// Someone in a compartment room: an occupant, holding the boundary doors its planned way crosses (a bot of the suit
        /// run), or every boundary door when its way out isn't known (a player, a bot without a plan, someone down).
        /// </summary>
        private static void Inside(Character c, Compartment comp)
        {
            if (!comp.Occupants.Contains(c)) { comp.Occupants.Add(c); }
            bool any = false;
            foreach (var b in comp.Doors)
            {
                if (!c.IsBot || !SuitRun.RouteCrosses(c, b.Door.LinkedGap)) { continue; }
                Hold(b, c);
                any = true;
            }
            if (any) { return; }
            foreach (var b in comp.Doors) { Hold(b, c); }
        }

        /// <summary>The door is on this occupant's way out: held open, and the compartment occupied.</summary>
        private static void Hold(Boundary b, Character c)
        {
            if (!b.Of.Occupants.Contains(c)) { b.Of.Occupants.Add(c); }
            if (!held.ContainsKey(b.Door)) { held[b.Door] = c; }
        }

        /// <summary>A bot's leases whose cached route (vanilla's, PathCache) crosses a boundary door: it is on its way through there.</summary>
        private static void LeaseRoutes(Character bot)
        {
            foreach (var lease in Leases.All(bot))
            {
                int site = lease.Offer.SiteHull;
                if (site <= 0 || site == bot.CurrentHull?.ID) { continue; }
                var route = PathCache.Find(bot, site, running: lease.Class <= WorkClass.Ship, out _, out _);
                if (route == null || route.Unreachable) { continue; }
                for (int i = 0; i + 1 < route.Hulls.Length; i++)
                {
                    if (byPair.TryGetValue((route.Hulls[i], route.Hulls[i + 1]), out var b)) { Hold(b, bot); }
                }
            }
        }

        /// <summary>Within <paramref name="range"/> px of the door.</summary>
        private static bool Near(Character c, Door door, float range) => Vector2.DistanceSquared(c.WorldPosition, door.Item.WorldPosition) < range * range;

        /// <summary>
        /// 2.22.3 recheck (r5a-1): vanilla's push can't harm this one, so a pressure close doesn't wait for it in a hatch's
        /// opening: never a player (D3); someone protected from the pressure (either side), or someone down on the dry side
        /// (pushed to the side its centre is on: Ref R27, Door.PushCharactersAway :725 @ v1.15.40.0).
        /// </summary>
        private static bool PushHarmless(Character c, Boundary b) =>
            c != null && !c.IsPlayer && (c.IsProtectedFromPressure || c.IsImmuneToPressure || (c.IsIncapacitated && DrySide(c, b)));

        /// <summary>For the pressure close's objective (recheck r5a-1): <see cref="PushHarmless(Character, Boundary)"/> at this boundary door; false for any other door.</summary>
        internal static bool PushHarmless(Door door, Character c) => door != null && boundaries.TryGetValue(door, out var b) && PushHarmless(c, b);

        /// <summary>Recheck r5a-1: someone the closer's courtesy rule would wait for in the opening but the push can't harm: one detail line per door and person.</summary>
        private static void NoteHarmless(Boundary b, Character closer, double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c == closer || !Doorways.InTheWay(b.Door, c) || !PushHarmless(c, b)) { continue; }
                if (Note("pushok", b.Door.Item.ID, c.ID, now, null))
                {
                    Log.Detail(LogArea.Damage, $"[CWP 撤離] {Name(b)} 照關：{c.Name} 在門口，但門推開他也不會有事（有防護，或倒在乾的那一側）");
                }
                return;
            }
        }

        /// <summary>On the door's wet side: the same side of it as its compartment room (by x for a door, by y for a hatch).</summary>
        private static bool WetSide(Character c, Boundary b)
        {
            var at = b.Door.Item.WorldPosition;
            bool hatch = b.Door.IsHorizontal;
            float me = hatch ? c.WorldPosition.Y - at.Y : c.WorldPosition.X - at.X;
            float wet = hatch ? b.Wet.WorldPosition.Y - at.Y : b.Wet.WorldPosition.X - at.X;
            return me * wet > 0f;
        }

        /// <summary>
        /// D3: a player in a room of the compartment. Noted once ("不關：玩家 … 還在濕的那一邊 → 只喊") and told to get out by
        /// the nearest bot on the dry side of the door nearest to the player (else anyone, on the radio): one Life line, event
        /// key evac:&lt;compartment&gt;:&lt;player&gt;, 30 s; counted when the line was said (2.22.3 review, experience-10).
        /// </summary>
        private static void WetPlayer(Compartment comp, Character player, double now)
        {
            Boundary door = null;
            float best = float.PositiveInfinity;
            foreach (var b in comp.Doors)
            {
                float d = Vector2.DistanceSquared(player.WorldPosition, b.Door.Item.WorldPosition);
                if (d < best) { (door, best) = (b, d); }
            }
            if (door == null) { return; }
            Note("wet", comp.Id, player.ID, now, $"[CWP 撤離] {Name(door)} 不關：玩家 {player.Name} 還在濕的那一邊 → 只喊");
            var room = player.CurrentHull != null && comp.Rooms.Contains(player.CurrentHull) ? player.CurrentHull : door.Wet;
            string line = Lines.Get("ship.evac.door.shout", "[player]，快離開[room]！要關上[door]保住[dry]，你在那邊我不會關！",
                ("player", player.Name), ("room", Storage.HullName(room)), ("door", Spoken(door)), ("dry", Storage.HullName(door.Dry)));
            var speaker = Speaker(door) ?? Speech.Anyone();
            if (speaker == null) { return; }
            if (Speech.Say(speaker, Talk.Alert, Topic.Doors, line, $"cwpevacshout{player.ID}", $"evac:{comp.Id}:{player.ID}", Speech.LifeWarning, 30f, crew: true)) { shoutCount++; }
        }

        /// <summary>The nearest awake crew bot on the door's dry side (its dry part), null: none.</summary>
        private static Character Speaker(Boundary b)
        {
            var part = DryPart(b.Dry);
            Character best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || c.IsIncapacitated || !c.IsBot || !Sides.IsCrew(c) || c.CurrentHull == null || !part.Contains(c.CurrentHull)) { continue; }
                float d = Vector2.DistanceSquared(c.WorldPosition, b.Door.Item.WorldPosition);
                if (d < bestDistance) { (best, bestDistance) = (c, d); }
            }
            return best;
        }
    }
}
