// contract 2.22.3 C0 (SPEC-2.22.3 §3.9); written by K3 (with PressureDoors.Compartments/Players/Jobs.cs). Keeping dry rooms
// dry: a flooding compartment empty of unprotected people has its boundary doors to dry rooms closed by board jobs (Ship
// layer, WorkKey(Job, door item, ErrandSource.PressureDoor)); anyone on the way out holds a door open; a player there, at the
// door or just through it: never closed, a bot only shouts (D3). <ShipFixes pressuredoors>, <ShipFixes doorhorizon>; off:
// no compartment logic, DoorControl exactly as in 2.22.2.
// Ref R27: Door.cs (IsOpen :175, IsClosed :200, lastUser :67, PushCharactersAway :725, called while closing :494/:563)
// @ v1.15.40.0: a closing door pushes whoever is in the doorway, so nobody may be there when it is shut.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 撤離關門 (2.22.3): the flooding compartments, their boundary doors to dry rooms, who holds a door open and the close jobs
    /// on the work board. Updated from DamageControl.Refresh; its jobs offered through BoardJobs' sources (App/BoardKinds.cs).
    /// </summary>
    internal static partial class PressureDoors
    {
        /// <summary>The module "撤離關門": its round state is forgotten at the round start.</summary>
        internal static Module Register() => new Module("撤離關門") { Reset = Reset };

        /// <summary>APPROX A17: a player this near a boundary door (px, either side) keeps it from being closed (D3).</summary>
        internal const float PlayerRadius = 300f;
        /// <summary>APPROX A17: a player's use of a door counts this many seconds (D3).</summary>
        private const double TouchSeconds = 10.0;
        /// <summary>Nobody (any team) this near the doorway (px) when it shuts: vanilla pushes whoever is in it (DoorControl's 150).</summary>
        private const float DoorwayRange = 150f;
        /// <summary>A held door's or a player's line is said again only after the state was gone this long (s).</summary>
        private const double NoteAgain = 10.0;

        /// <summary>The rules run: the switch, CWP on, the authority, damage control on.</summary>
        private static bool Active => Fixes.PressureDoors.On && Config.Enabled && Config.IsAuthority && DamageControl.Active;

        /// <summary>Doors someone's way out crosses this second, and who (the first found).</summary>
        private static readonly Dictionary<Door, Character> held = new Dictionary<Door, Character>();
        /// <summary>Boundary doors a player is at, in front of or just used this second (D3: never closed), and the player.</summary>
        private static readonly Dictionary<Door, Character> d3 = new Dictionary<Door, Character>();
        /// <summary>Since when each door has been held open without a break (game seconds).</summary>
        private static readonly Dictionary<Door, double> heldSince = new Dictionary<Door, double>();
        /// <summary>Open boundary doors of empty compartments nobody holds: the close jobs this second.</summary>
        private static readonly HashSet<Door> closeable = new HashSet<Door>();
        /// <summary>
        /// Every boundary door of a compartment someone is in this second (in one of its rooms; not a bot outside whose route
        /// only crosses one door: 2.22.3 recheck r2a-2), and one of them (2.22.3 review, pressure-7): not only the doors on
        /// their way out; DoorControl's flood rule leaves all of them open (an amendment to §3.9 rule 1).
        /// </summary>
        private static readonly Dictionary<Door, Character> occupied = new Dictionary<Door, Character>();
        /// <summary>Boundary doors left open this second only because someone stands in the doorway (2.22.3 recheck r2b-2).</summary>
        private static readonly HashSet<Door> deferred = new HashSet<Door>();
        /// <summary>The doors held open this round (counted once each for the round line; 2.22.3 review, experience-10).</summary>
        private static readonly HashSet<int> heldDoors = new HashSet<int>();
        /// <summary>Lines said once per state, with when each state was last seen.</summary>
        private static readonly Dictionary<(string, int, int), double> notes = new Dictionary<(string, int, int), double>();
        /// <summary>The round's counts: doors closed by the jobs, D3 shouts said (a player in the compartment).</summary>
        private static int closedCount, shoutCount;

        /// <summary>Round start: no compartments, no holds, no jobs, no counts.</summary>
        private static void Reset()
        {
            Clear();
            notes.Clear();
            seen.Clear();
            touched.Clear();
            leasedDoors.Clear();
            aborted.Clear();
            heldSince.Clear();
            heldDoors.Clear();
            closedCount = shoutCount = 0;
        }

        /// <summary>The rules stopped (the switch off, damage control over): this second's sets and the holds' times emptied.</summary>
        private static void Clear()
        {
            ClearSecond();
            heldSince.Clear();
        }

        /// <summary>This second's sets emptied before they are worked out again.</summary>
        private static void ClearSecond()
        {
            compartments.Clear();
            roomOf.Clear();
            boundaries.Clear();
            byPair.Clear();
            dryParts.Clear();
            held.Clear();
            d3.Clear();
            closeable.Clear();
            occupied.Clear();
            deferred.Clear();
        }

        /// <summary>
        /// Once a second from DamageControl.Refresh, before DoorControl.Update: the players' door uses, the compartments and
        /// their boundary doors, who is in or on the way out, the doors held open and those to close.
        /// </summary>
        public static void Update()
        {
            double now = Timing.TotalTime;
            if (Fixes.PressureDoors.On && Config.Enabled && Config.IsAuthority) { Touches(now); }
            if (!Active)
            {
                if (compartments.Count > 0 || held.Count > 0 || d3.Count > 0 || closeable.Count > 0) { Clear(); }
                return;
            }
            Build();
            Occupy(now);
            Decide(now);
        }

        /// <summary>
        /// The doors held open and those to close this second: every player in a compartment room is shouted at (once a 30 s)
        /// and noted; each boundary door held by someone's way out or a player (D3) is noted once; the rest of an empty
        /// compartment's doors are closeable unless DoorControl has them (a job out, a wait after a reopening or a failure) or
        /// someone other than its closer stands in the doorway (2.22.3 review, pressure-1: no job granted only to be stopped
        /// by <see cref="StillClose(Door, Character)"/> the next frame, every second).
        /// </summary>
        private static void Decide(double now)
        {
            closeable.Clear();
            deferred.Clear();
            foreach (var comp in compartments)
            {
                Character inRoom = null;
                foreach (var who in comp.Occupants)
                {
                    if (who.CurrentHull == null || !comp.Rooms.Contains(who.CurrentHull)) { continue; }
                    inRoom ??= who;
                    // 2.22.3 review (pressure-8): shouted at only when really in a room of the compartment.
                    if (who.IsPlayer) { WetPlayer(comp, who, now); }
                }
                foreach (var b in comp.Doors)
                {
                    if (inRoom != null && !occupied.ContainsKey(b.Door)) { occupied[b.Door] = inRoom; }
                    if (held.TryGetValue(b.Door, out var by))
                    {
                        string way = by.CurrentHull != null && b.Of.Rooms.Contains(by.CurrentHull) ? "出來" : "經過";
                        Note("held", b.Door.Item.ID, by.ID, now, $"[CWP 撤離] {Name(b)} 保持開著：{by.Name} 要從這裡{way}");
                        heldDoors.Add(b.Door.Item.ID);
                    }
                    if (d3.TryGetValue(b.Door, out var player) && !comp.Occupants.Contains(player))
                    {
                        Note("d3", b.Door.Item.ID, player.ID, now, $"[CWP 撤離] {Name(b)} 不關：玩家 {player.Name} 在那一區、門邊或剛動過這扇門");
                    }
                    if (comp.Occupants.Count > 0 || HoldsOpen(b.Door) || DoorControl.Assigned(b.Door) || DoorControl.Cooling(b.Door, now)) { continue; }
                    var closer = leasedDoors.TryGetValue(b.Door, out var lease) ? lease.Lease.Bot : null;
                    if (InDoorway(b.Door, closer) is Character standing)
                    {
                        // 2.22.3 recheck (r2b-2): still this module's door, so DoorControl's flood rule doesn't shut it on them.
                        deferred.Add(b.Door);
                        if (Note("doorway", b.Door.Item.ID, standing.ID, now, null))
                        {
                            Log.Detail(LogArea.Damage, $"[CWP 撤離] {Name(b)} 先不關：{standing.Name} 站在門口");
                        }
                        continue;
                    }
                    closeable.Add(b.Door);
                }
            }
            foreach (var door in new List<Door>(heldSince.Keys)) { if (!HoldsOpen(door)) { heldSince.Remove(door); } }
            foreach (var door in held.Keys) { if (!heldSince.ContainsKey(door)) { heldSince[door] = now; } }
            foreach (var door in d3.Keys) { if (!heldSince.ContainsKey(door)) { heldSince[door] = now; } }
        }

        /// <summary>A line once per state (kind, door or compartment, who): said when new or gone for <see cref="NoteAgain"/> s. True: said now.</summary>
        private static bool Note(string kind, int what, int who, double now, string text)
        {
            var key = (kind, what, who);
            bool fresh = !notes.TryGetValue(key, out double last) || now - last > NoteAgain;
            notes[key] = now;
            if (notes.Count > 512) { notes.Clear(); }
            if (fresh && text != null) { Log.Key(LogArea.Damage, text, Microsoft.Xna.Framework.Color.Orange); }
            return fresh;
        }

        /// <summary>Someone (any team, alive) other than <paramref name="closer"/> within <see cref="DoorwayRange"/> of the door; null: nobody.</summary>
        private static Character InDoorway(Door door, Character closer)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c == closer || c.Removed || c.IsDead || !c.Enabled) { continue; }
                if (Near(c, door, DoorwayRange)) { return c; }
            }
            return null;
        }

        /// <summary>Someone's way out crosses this door, or a player is at it (D3): DoorControl's flood and fire rules leave it open.</summary>
        public static bool HoldsOpen(Door door) => door != null && (held.ContainsKey(door) || d3.ContainsKey(door));

        /// <summary>
        /// A boundary door of a compartment someone is in, in one of its rooms (2.22.3 review, pressure-7; recheck r2a-2):
        /// DoorControl's flood rule neither closes it nor keeps a flood job on it, even when it isn't on their way out (their
        /// next plan may take it). The fire rule doesn't read it (§3.9: held doors only).
        /// </summary>
        public static bool Occupied(Door door) => door != null && occupied.ContainsKey(door);

        /// <summary>
        /// 2.22.3 recheck (r2a-2): DoorControl's flood rule would close this door and leaves it to this module; when that is
        /// only because someone is in its compartment (not on their way, no player at it), one detail line per door and person.
        /// </summary>
        internal static void NoteLeftOpen(Door door, double now)
        {
            if (door?.Item == null || HoldsOpen(door) || !occupied.TryGetValue(door, out var inside) || !boundaries.TryGetValue(door, out var b)) { return; }
            if (Note("occupied", door.Item.ID, inside.ID, now, null))
            {
                Log.Detail(LogArea.Damage, $"[CWP 撤離] {Name(b)} 先不關（隔艙規則）：{inside.Name} 還在淹水的那一區，不在這扇門的路上也等他出來");
            }
        }

        /// <summary>Who holds the door open (for DoorControl's withdrawal line; "有人" when nobody is known).</summary>
        internal static string HolderOf(Door door) =>
            door == null ? "有人" : held.TryGetValue(door, out var by) ? by.Name : d3.TryGetValue(door, out var player) ? $"玩家 {player.Name}"
            : occupied.TryGetValue(door, out var inside) ? inside.Name : "有人";

        /// <summary>
        /// The door is this module's now: held open, its compartment occupied, or (the board's jobs on) closeable, under a close
        /// lease or waiting for someone to leave its doorway (recheck r2b-2). DoorControl's flood rule leaves it alone (one
        /// broker: the board; with the jobs off DoorControl's own rule still closes it).
        /// </summary>
        internal static bool Handles(Door door) =>
            door != null && (HoldsOpen(door) || Occupied(door) || (BoardJobs.On && (closeable.Contains(door) || deferred.Contains(door) || leasedDoors.ContainsKey(door))));

        /// <summary>For the live check: the doors held open now (by someone's way out or by D3) for at least <paramref name="seconds"/> (a close under way stops within one).</summary>
        internal static List<Door> HeldDoors(double seconds)
        {
            var doors = new List<Door>();
            double now = Timing.TotalTime;
            foreach (var pair in heldSince) { if (HoldsOpen(pair.Key) && now - pair.Value >= seconds) { doors.Add(pair.Key); } }
            return doors;
        }

        /// <summary>The door in words for the log: "壓載艙↔走廊的門".</summary>
        private static string Name(Boundary b) => $"{Storage.HullName(b.Wet)}↔{Storage.HullName(b.Dry)}的門";

        /// <summary>The door in words for a spoken line (cwpline.ship.door.between).</summary>
        private static string Spoken(Boundary b) =>
            Lines.Get("ship.door.between", "[a]和[b]之間的門", ("a", Storage.HullName(b.Wet)), ("b", Storage.HullName(b.Dry)));

        /// <summary>The round's line ("關門保乾 d（只喊 e 次、保持開著 f 扇門）"); null when nothing happened.</summary>
        public static string RoundLine() =>
            closedCount + shoutCount + heldDoors.Count == 0 ? null : $"關門保乾 {closedCount}（只喊 {shoutCount} 次、保持開著 {heldDoors.Count} 扇門）";
    }
}
