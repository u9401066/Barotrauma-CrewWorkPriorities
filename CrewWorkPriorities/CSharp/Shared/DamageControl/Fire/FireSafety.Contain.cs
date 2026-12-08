using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fire safety: the compartment of a fire being shut in (the burning room and every room joined to it by an opening
    /// without a door), its boundary doors, and getting everyone out of it. Live run 128: once the fire was given up the
    /// fire team was stood down and stayed in the engine room for 15 s (idle, stowing, vanilla's finding safety at 8),
    /// and the door waited for them until its button was in the flames. Now the managed bots inside leave as soon as it is
    /// contained (<see cref="Evacuate"/>), and escapes and spray spots stay out of contained compartments.
    /// </summary>
    internal static partial class FireSafety
    {
        /// <summary>Leaving a contained compartment: above routine work and damage-control duties (shutting doors is 59.25), below orders and rescue.</summary>
        internal static float EvacuatePriority => DoorControl.Priority + 0.1f;

        private static readonly HashSet<Hull> containedArea = new HashSet<Hull>();
        private static readonly Dictionary<Character, double> stayNotes = new Dictionary<Character, double>();
        private static int evacuated;

        private static void ResetContain()
        {
            containedArea.Clear();
            stayNotes.Clear();
            evacuated = 0;
        }

        /// <summary>Every room of every compartment being shut in right now (rebuilt once a second).</summary>
        internal static IReadOnlyCollection<Hull> ContainedArea => containedArea;

        /// <summary>For cwp_status and the test harness: bots taken out of contained compartments this round.</summary>
        internal static int Evacuated => evacuated;

        /// <summary>The burning room and every room joined to it by an opening without a door (those can't be shut).</summary>
        internal static HashSet<Hull> Compartment(Hull hull)
        {
            var rooms = new HashSet<Hull> { hull };
            var queue = new Queue<Hull>();
            queue.Enqueue(hull);
            while (queue.Count > 0)
            {
                var room = queue.Dequeue();
                foreach (var gap in room.ConnectedGaps)
                {
                    if (gap == null || !gap.IsRoomToRoom || gap.ConnectedDoor != null) { continue; }
                    foreach (var entity in gap.linkedTo)
                    {
                        if (entity is Hull other && rooms.Add(other)) { queue.Enqueue(other); }
                    }
                }
            }
            return rooms;
        }

        /// <summary>
        /// The doors between the compartment and the rest of home (duct blocks included): the sub's, and our station's while it
        /// is joined, never the docking hatch between them then (<see cref="ShipFacts.HomeDoor"/>: shut, it strands people).
        /// </summary>
        internal static IEnumerable<Door> Boundary(HashSet<Hull> compartment) =>
            compartment.SelectMany(h => h.ConnectedGaps)
                .Where(g => g != null && g.IsRoomToRoom && g.ConnectedDoor != null && g.linkedTo.OfType<Hull>().Any(h => !compartment.Contains(h)))
                .Select(g => g.ConnectedDoor)
                .Where(ShipFacts.HomeDoor)
                .Distinct();

        /// <summary>For the test harness: the doors that shut this room's compartment in (duct blocks left out).</summary>
        internal static List<Door> BoundaryOf(Hull room) => room == null ? new List<Door>() : Boundary(Compartment(room)).Where(d => !d.Impassable).ToList();

        /// <summary>What a room of a compartment being shut in is worth to a bot kept out of it (vanilla's unsafe line is 40).</summary>
        private const float ShutInSafety = 10f;

        private static void RebuildArea()
        {
            var before = new HashSet<Hull>(containedArea);
            containedArea.Clear();
            foreach (var hull in containing) { containedArea.UnionWith(Compartment(hull)); }
            before.SymmetricExceptWith(containedArea);
            if (before.Count == 0) { return; }
            // Vanilla refreshes a room's safety only when someone sees it: the rooms shut in (or let go) are worked out afresh.
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                foreach (var h in before) { ai.AskToRecalculateHullSafety(h); }
            }
        }

        /// <summary>
        /// A room of a compartment being shut in is unsafe for a managed bot (its own room aside, and not while fighting a
        /// fire: <see cref="HullSafetyPostfix"/>): vanilla's go-to then doesn't take routine work or a duty in there, and
        /// idling avoids it. Evacuated bots walked straight back in to their work, were taken out again a second later, and
        /// the boundary door waited for them (2.18.0 review). Orders (vanilla ignores unsafe rooms for them anyway) and the
        /// reactor's hand on its trip still go. Checked by cwp:selftest.
        /// </summary>
        internal static bool KeptOut(bool shutIn, bool hasOrders, bool reactorTrip) => shutIn && !hasOrders && !reactorTrip;

        /// <summary>The room is part of a compartment being shut in right now: no routine work for managed bots there.</summary>
        internal static bool ShutIn(Hull hull) => On && hull != null && containedArea.Contains(hull);

        /// <summary>
        /// A shut boundary door of a compartment being shut in isn't opened by a managed bot outside it that only walks its
        /// path there (Doorways): vanilla opens the doors on a path before its go-to finds the rooms behind them unsafe, and
        /// the door the crew had just shut on the fire stood open again (live run 135). Not one under orders, on the way
        /// out of the flames, a blast or rising water, in any emergency of vanilla's (finding safety: 90 and up), nor the
        /// reactor's hand on its trip. Checked by cwp:selftest.
        /// </summary>
        internal static bool KeptShut(bool boundary, bool inside, bool hasOrders, bool escapeOrTrip) => boundary && !inside && !hasOrders && !escapeOrTrip;

        /// <summary>
        /// The bot gets to this room without passing through the compartment, by the openings its body gets through (doors
        /// it can open count): who may be sent to a fire door's button. Live run 135: the hatch in a burning room's floor,
        /// given to bots who could only get below it through that room. The same search as Meltdown.Cut, which cwp:selftest
        /// checks on K-01's rooms.
        /// </summary>
        internal static bool WayAround(Character c, Hull to, HashSet<Hull> compartment)
        {
            var from = c?.CurrentHull;
            if (from == null || to == null || compartment.Contains(to)) { return false; }
            if (from == to) { return true; }
            float minGap = MinGap(c);
            var seen = new HashSet<Hull> { from };
            var queue = new Queue<Hull>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                foreach (var gap in queue.Dequeue().ConnectedGaps)
                {
                    if (!Passes(gap, minGap)) { continue; }
                    foreach (var entity in gap.linkedTo)
                    {
                        if (entity is not Hull other || compartment.Contains(other) || !seen.Add(other)) { continue; }
                        if (other == to) { return true; }
                        queue.Enqueue(other);
                    }
                }
            }
            return false;
        }

        /// <summary><see cref="KeptShut"/> for this door and bot.</summary>
        internal static bool KeepsShut(Door door, Character c)
        {
            if (!On || containedArea.Count == 0 || door?.LinkedGap == null || c?.CurrentHull == null || !Config.IsManagedBot(c)) { return false; }
            var manager = (c.AIController as HumanAIController)?.ObjectiveManager;
            bool emergency = manager?.CurrentObjective is AIObjective current && current.Priority >= AIObjectiveManager.EmergencyObjectivePriority;
            return KeptShut(door.LinkedGap.linkedTo.OfType<Hull>().Any(containedArea.Contains), containedArea.Contains(c.CurrentHull),
                manager != null && manager.HasOrders(), emergency || ReactorTrip(c) || Escaping(c) || Meltdown.Evacuating(c) || SuitRun.Owns(c));
        }

        /// <summary>
        /// Every managed bot awake in a contained compartment leaves it, from the verdict on (once a second): not one under
        /// an order, the reactor's hand on its allowed trip, one being taken out already, or one busy at or above
        /// <see cref="EvacuatePriority"/> (a rescue). One in a room without fire whose way out leads through the flames'
        /// reach stays (the doors wait for it, or close around it: <see cref="DoorControl"/>).
        /// </summary>
        private static void Evacuate(double now)
        {
            if (containing.Count == 0) { return; }
            foreach (var hull in containing.ToList())
            {
                var compartment = Compartment(hull);
                var names = new List<string>();
                string to = null;
                foreach (var c in Character.CharacterList)
                {
                    if (c.CurrentHull == null || !compartment.Contains(c.CurrentHull) || c.IsDead || c.IsIncapacitated || !c.IsBot || !Config.IsManagedBot(c)) { continue; }
                    if (c.AIController is not HumanAIController ai || leaving.Contains(c) || ReactorTrip(c) || ai.ObjectiveManager.HasOrders()) { continue; }
                    var manager = ai.ObjectiveManager;
                    if (manager.CurrentObjective != null && manager.CurrentObjective.Priority >= EvacuatePriority) { continue; }
                    bool found = EscapeSpot(c, out float x, out var room, floor: !c.IsClimbing, keepOut: compartment) || room != null;
                    if (!found || (c.CurrentHull.FireSources.Count == 0 && CrossesFire(c, x, room)))
                    {
                        if (!stayNotes.TryGetValue(c, out double last) || now - last >= 30.0)
                        {
                            stayNotes[c] = now;
                            DebugConsole.NewMessage($"[CWP 火場] {c.Name} 在 {Storage.HullName(hull)} 的隔間裡（{Storage.HullName(c.CurrentHull)}）、{(found ? "出去要穿過火" : "找不到隔間外的去處")} → 先留著", Color.LightBlue);
                        }
                        continue;
                    }
                    float tOut = SecondsOut(float.IsNaN(x) ? Vector2.Distance(c.WorldPosition, room.WorldPosition) : Math.Abs(x - c.WorldPosition.X), c.AnimController.GetCurrentSpeed(useMaxSpeed: true));
                    StartEscape(c, StateOf(c), manager, tOut, false, "圍堵撤出", null, compartment);
                    evacuated++;
                    names.Add(c.Name);
                    to ??= Storage.HullName(room ?? Hull.FindHull(new Vector2(x, c.WorldPosition.Y), c.CurrentHull));
                }
                if (names.Count > 0) { DebugConsole.NewMessage($"[CWP 火場] 圍堵 {Storage.HullName(hull)}：{string.Join("、", names)} 先離開隔間（去 {to}）", Color.Orange); }
            }
        }

        /// <summary>The way to the spot (or towards the room) along the bot's floor runs inside some flame's reach.</summary>
        private static bool CrossesFire(Character c, float x, Hull room)
        {
            var strip = new List<Hull>();
            var zones = new List<(float, float, float, float, FireSource)>();
            Strip(c.CurrentHull, strip, out float left, out float right);
            Zones(strip, 0f, zones);
            float to = !float.IsNaN(x) ? x : room == null ? c.WorldPosition.X : MathHelper.Clamp(room.WorldPosition.X, left, right);
            return InReach(c.WorldPosition.X, to, zones) > 0f;
        }

        /// <summary>Seconds for the awake people inside the compartment to get to its nearest open boundary door (the farthest of them).</summary>
        private static float Evacuation(HashSet<Hull> compartment)
        {
            var doors = Boundary(compartment).Where(d => !d.Impassable && d.IsOpen).Select(d => d.Item.WorldPosition.X).ToList();
            if (doors.Count == 0) { return 0f; }
            float worst = 0f;
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead || c.IsIncapacitated || c.CurrentHull == null || !compartment.Contains(c.CurrentHull)) { continue; }
                float px = doors.Min(d => Math.Abs(d - c.WorldPosition.X));
                worst = Math.Max(worst, SecondsOut(px, c.AnimController.GetCurrentSpeed(useMaxSpeed: true)));
            }
            return worst;
        }

        /// <summary>
        /// The floor spans (world X) of these rooms that lie in a compartment being shut in, other than <paramref name="hull"/>'s
        /// own (a bot ordered to fight a contained fire sprays from inside it): no spray spot there.
        /// </summary>
        private static List<(float Lo, float Hi)> ShutSpans(List<Hull> strip, Hull hull)
        {
            var spans = new List<(float Lo, float Hi)>();
            if (containedArea.Count == 0) { return spans; }
            var own = Containing(hull) ? Compartment(hull) : null;
            foreach (var h in strip)
            {
                if (containedArea.Contains(h) && (own == null || !own.Contains(h))) { spans.Add((h.WorldRect.X, h.WorldRect.Right)); }
            }
            return spans;
        }

        /// <summary>
        /// Someone in <paramref name="from"/> (not burning) still gets out of the compartment with <paramref name="skip"/>
        /// shut: through openings without doors (<paramref name="links"/>), not through a burning room, to another boundary
        /// door (<paramref name="exits"/>: room and door). Checked by cwp:selftest.
        /// </summary>
        internal static bool WayOutWithout<TRoom, TDoor>(TRoom from, TDoor skip, IEnumerable<(TRoom A, TRoom B)> links, IEnumerable<(TRoom Room, TDoor Door)> exits, ICollection<TRoom> burning)
        {
            var seen = new HashSet<TRoom> { from };
            var queue = new Queue<TRoom>();
            queue.Enqueue(from);
            var linkList = links.ToList();
            var exitList = exits.ToList();
            while (queue.Count > 0)
            {
                var room = queue.Dequeue();
                if (exitList.Any(e => Equals(e.Room, room) && !Equals(e.Door, skip))) { return true; }
                foreach (var (a, b) in linkList)
                {
                    TRoom other;
                    if (Equals(a, room)) { other = b; }
                    else if (Equals(b, room)) { other = a; }
                    else { continue; }
                    if (burning.Contains(other) || !seen.Add(other)) { continue; }
                    queue.Enqueue(other);
                }
            }
            return false;
        }
    }
}
