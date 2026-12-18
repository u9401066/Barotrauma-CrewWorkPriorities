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
        /// <summary>
        /// APPROX A19: how long (s) a door waits for someone to leave its doorway; then it is no longer this module's and
        /// DoorControl's flood rule may shut it as in 2.22.2 (2.22.3 recheck r3a-1: a body by the door kept it open forever).
        /// </summary>
        internal const double DoorwayWait = 12.0;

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
        /// <summary>Boundary doors past <see cref="DoorwayWait"/> this second, handed to DoorControl's flood rule (recheck r4a-3: the live check).</summary>
        private static readonly HashSet<Door> released = new HashSet<Door>();
        /// <summary>Since when each door has waited for someone to leave its doorway without a break (recheck r3a-1: capped at <see cref="DoorwayWait"/>).</summary>
        private static readonly Dictionary<Door, double> doorwaySince = new Dictionary<Door, double>();
        /// <summary>Recheck r5a-3: since when each released door has been one the flood rule would take and hasn't (its own clock, not the doorway's).</summary>
        private static readonly Dictionary<Door, double> untakenSince = new Dictionary<Door, double>();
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
            noForecastSaid = false;
        }

        /// <summary>The rules stopped (the switch off, damage control over): this second's sets and the holds' times emptied.</summary>
        private static void Clear()
        {
            ClearSecond();
            heldSince.Clear();
            doorwaySince.Clear();
            untakenSince.Clear();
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
            released.Clear();
        }

        /// <summary>
        /// Once a second from DamageControl.Refresh, before DoorControl.Update: the players' door uses, the compartments and
        /// their boundary doors, who is in or on the way out, the doors held open and those to close.
        /// </summary>
        public static void Update()
        {
            double now = Timing.TotalTime;
            if (Fixes.PressureDoors.On && Config.Enabled && Config.IsAuthority) { Touches(now); }
            if (Config.Enabled && Config.IsAuthority && DamageControl.Flooding) { NoForecast(); }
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
        /// by <see cref="StillClose(Door, Character)"/> the next frame, every second). Recheck r3a-1: only someone the door
        /// would push into the wet side counts (<see cref="Blocks"/>), and for at most <see cref="DoorwayWait"/> s; then the
        /// door is neither deferred nor closeable, and DoorControl's flood rule may shut it as in 2.22.2. Recheck r4a-1/r4a-2:
        /// no limit while one of them is <see cref="Waits"/> (an unprotected life on the wet side, someone in a hatch's opening).
        /// </summary>
        private static void Decide(double now)
        {
            closeable.Clear();
            deferred.Clear();
            released.Clear();
            var waiting = new HashSet<Door>();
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
                    if (InDoorway(b, closer, out bool hold) is Character standing)
                    {
                        waiting.Add(b.Door);
                        if (!doorwaySince.TryGetValue(b.Door, out double since)) { doorwaySince[b.Door] = since = now; }
                        // 2.22.3 recheck (r3a-1): waited DoorwayWait already: neither deferred nor closeable, DoorControl's
                        // flood rule may shut it as in 2.22.2 (it pushes anyone but a player out of the doorway). Recheck
                        // r4a-1/r4a-2: not for someone the push would leave unprotected on the wet side, nor for one the
                        // closer's courtesy rule waits for in a hatch: those are waited for as long as they are there.
                        if (!hold && now - since >= DoorwayWait)
                        {
                            bool taken = DoorControl.NeedsClosing(b.Door, out _, out _);
                            Note("doorwaycap", b.Door.Item.ID, standing.ID, now, $"[CWP 撤離] {Name(b)} 等 {standing.Name} 離開門口超過 {DoorwayWait:0} 秒 → " +
                                (taken ? "交給隔艙規則" : "隔艙規則現在不關（水還不夠多），先開著"));
                            released.Add(b.Door);
                            Untaken(b.Door, now);
                            continue;
                        }
                        // 2.22.3 recheck (r2b-2): still this module's door, so DoorControl's flood rule doesn't shut it on them.
                        deferred.Add(b.Door);
                        if (Note("doorway", b.Door.Item.ID, standing.ID, now, null))
                        {
                            Log.Detail(LogArea.Damage, $"[CWP 撤離] {Name(b)} 先不關：{standing.Name} 站在門口");
                        }
                        continue;
                    }
                    NoteHarmless(b, closer, now);
                    closeable.Add(b.Door);
                }
            }
            foreach (var door in new List<Door>(doorwaySince.Keys)) { if (!waiting.Contains(door)) { doorwaySince.Remove(door); } }
            foreach (var door in new List<Door>(untakenSince.Keys)) { if (!released.Contains(door)) { untakenSince.Remove(door); } }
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

        /// <summary>
        /// Someone other than <paramref name="closer"/> the shutting door would push into the wet side or shut in
        /// (<see cref="Blocks"/>); null: nobody. <paramref name="hold"/>: one of them is waited for with no limit (<see cref="Waits"/>).
        /// </summary>
        private static Character InDoorway(Boundary b, Character closer, out bool hold)
        {
            Character first = null;
            hold = false;
            foreach (var c in Character.CharacterList)
            {
                if (c == closer || !Blocks(c, b)) { continue; }
                if (Waits(c, b))
                {
                    hold = true;
                    return c;
                }
                first ??= c;
            }
            return first;
        }

        /// <summary>
        /// 2.22.3 recheck (r3a-1): this one keeps the door from being shut now: alive, enabled, within <see cref="DoorwayRange"/>,
        /// and a player, or a human not on its dry side. Vanilla pushes a body out of a shutting doorway to the side its centre
        /// is on, so a human on the dry side (awake or not) ends up dry and a creature is no life to protect: neither holds
        /// the door (a free bot idling there, or a downed crewman, kept it open with no limit). Recheck r4a-2: also anyone the
        /// closer's courtesy rule waits for in a hatch's or other narrow door's opening, either side (Doorways.InTheWay: the
        /// closer would stand at the button and never press); recheck r5a-1: never one the push can't harm (<see cref="PushHarmless(Character, Boundary)"/>:
        /// protected, either side; down on the dry side), so a suited swimmer in the shaft doesn't hand the door to the flood rule.
        /// Ref R27: Door.cs PushCharactersAway :725 (dir from the character's position) @ v1.15.40.0.
        /// </summary>
        private static bool Blocks(Character c, Boundary b)
        {
            if (c == null || c.Removed || c.IsDead || !c.Enabled || PushHarmless(c, b)) { return false; }
            if (Doorways.InTheWay(b.Door, c)) { return true; }
            return Near(c, b.Door, DoorwayRange) && (c.IsPlayer || (c.IsHuman && !DrySide(c, b)));
        }

        /// <summary>
        /// 2.22.3 recheck (r4a-1/r4a-2): a blocker the door waits for as long as it is there, past <see cref="DoorwayWait"/>:
        /// an unprotected life (<see cref="Counts"/>) the push would leave on the wet side (its room may still say the dry one:
        /// vanilla keeps the last room in a doorway's gap), or one the closer's courtesy rule waits for (the flood rule's
        /// closer would wait at the button just the same), unless the push can't harm it (recheck r5a-1: a downed crewman by a
        /// floor hatch on the dry side, a suited swimmer in the shaft held the hatch open with no limit).
        /// Ref R27: Ragdoll.FindHull (keeps CurrentHull near a room-to-room gap), Door.PushCharactersAway @ v1.15.40.0.
        /// </summary>
        private static bool Waits(Character c, Boundary b) =>
            (Doorways.InTheWay(b.Door, c) && !PushHarmless(c, b)) || (Counts(c) && Near(c, b.Door, DoorwayRange) && !DrySide(c, b));

        /// <summary>Clearly on the door's dry side (the opposite side of it from its compartment room; by x for a door, by y for a hatch).</summary>
        private static bool DrySide(Character c, Boundary b)
        {
            var at = b.Door.Item.WorldPosition;
            bool hatch = b.Door.IsHorizontal;
            float me = hatch ? c.WorldPosition.Y - at.Y : c.WorldPosition.X - at.X;
            float wet = hatch ? b.Wet.WorldPosition.Y - at.Y : b.Wet.WorldPosition.X - at.X;
            return me * wet < 0f;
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

        /// <summary>
        /// For the live check (recheck r4a-3): the doors handed to DoorControl's flood rule that are still open with no close
        /// job although for over <paramref name="seconds"/> the rule would have taken them (recheck r5a-3: water high enough,
        /// no cooldown, a free bot; "not yet" is no failure, and the doorway's wait doesn't count).
        /// </summary>
        internal static List<Door> UnclosedReleased(double seconds)
        {
            var doors = new List<Door>();
            double now = Timing.TotalTime;
            foreach (var door in released)
            {
                if (door?.Item == null || door.Item.Removed || !door.IsOpen || DoorControl.Assigned(door) || leasedDoors.ContainsKey(door)) { continue; }
                if (untakenSince.TryGetValue(door, out double since) && now - since > seconds) { doors.Add(door); }
            }
            return doors;
        }

        /// <summary>Recheck r5a-3: a released door's clock while the flood rule would take it (<see cref="DoorControl.WouldTake"/>) and hasn't.</summary>
        private static void Untaken(Door door, double now)
        {
            if (!DoorControl.WouldTake(door, now)) { untakenSince.Remove(door); }
            else if (!untakenSince.ContainsKey(door)) { untakenSince[door] = now; }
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
