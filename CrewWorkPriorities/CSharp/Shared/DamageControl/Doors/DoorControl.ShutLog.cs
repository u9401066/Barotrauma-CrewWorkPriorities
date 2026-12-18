// contract 2.22.5 C0 (SPEC-2.22.5 §3.3 R3, §4.3); K2 bodies. The log of the doors the crew shut (written when DoorControl
// finds a flood or fire job's door closed, and by MarkShut for PressureDoors' board closes; BattleDoors keeps its own 20 s
// reopen and does not log), cleared when the door is seen open or the round resets, and only kept while <IncidentFixes
// recovery> and <IncidentFixes recoverydoors> are both on. A new part so DoorControl.Fire.cs (392 lines) is not touched.
// Ref R53: Door.cs (lastUser :67 set by ToggleState :391 and the "toggle" input :868 only, never by "set_state"; IsJammed
// :30, IsStuck :46, IsBroken :79, IsOpen :175, IsClosed :200) @ v1.15.40.0. Ref R54: Hull.cs (WaterPercentage :378,
// FireSources :466) @ v1.15.40.0. Ref R59 (idea only): damage-control boundaries are removed only after the casualty is over.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The doors the crew shut, remembered for recovery (2.22.5 R3: only a door CWP shut is ever opened again).</summary>
    internal static partial class DoorControl
    {
        /// <summary>Why the crew shut a door.</summary>
        internal enum ShutReason : byte
        {
            /// <summary>The flood rule (DoorControl.Shut, water).</summary>
            Flood,
            /// <summary>The pressure doors (MarkShut, PressureDoors).</summary>
            Pressure,
            /// <summary>The fire rule (DoorControl.Shut, fire).</summary>
            Fire,
        }

        /// <summary>One logged shut: the door, when, why, and the dry side's hull id (0: unknown).</summary>
        internal readonly struct ShutEntry
        {
            /// <summary>The door.</summary>
            public readonly Door Door;
            /// <summary>Game seconds of the shut.</summary>
            public readonly double Time;
            /// <summary>Why it was shut.</summary>
            public readonly ShutReason Reason;
            /// <summary>The dry side's hull id (0: unknown).</summary>
            public readonly int DryHull;

            /// <summary>Builds an entry.</summary>
            public ShutEntry(Door door, double time, ShutReason reason, int dryHull)
            {
                Door = door;
                Time = time;
                Reason = reason;
                DryHull = dryHull;
            }
        }

        /// <summary>One door's shut as remembered: the entry's fields and what was seen of players since.</summary>
        private sealed class ShutRecord
        {
            /// <summary>Game seconds of the shut.</summary>
            public double Time;
            /// <summary>Why it was shut.</summary>
            public ShutReason Reason;
            /// <summary>The dry side's hull id (0: unknown).</summary>
            public int DryHull;
            /// <summary>The door's last user when it was shut (vanilla sets it on "toggle" only: R53).</summary>
            public Character LastAtShut;
            /// <summary>A player worked the door since the shut (its last user turned into a player, or a player closed it).</summary>
            public bool PlayerTouched;
            /// <summary>Game seconds a player was last seen at the door or its buttons (NaN: never since the shut).</summary>
            public double PlayerNearAt = double.NaN;
            /// <summary>Recovery let go of it (<see cref="Release"/>): no longer in DoorControl's shut sets.</summary>
            public bool Released;
        }

        /// <summary>A door with less water than this (%) on both sides may be opened again (§3.3 condition 2).</summary>
        private const float RestoreWater = 5f;
        /// <summary>A player seen at the door within this many seconds keeps it shut (§3.3 condition 6; PlayerTouch.Window).</summary>
        private const double PlayerNearWindow = PlayerTouch.Window;

        /// <summary>The crew's shuts by door.</summary>
        private static readonly Dictionary<Door, ShutRecord> shutLog = new Dictionary<Door, ShutRecord>();
        /// <summary>Scratch: the doors whose records end this pass.</summary>
        private static readonly List<Door> shutGone = new List<Door>();

        /// <summary>The log is kept: &lt;IncidentFixes recovery&gt; and &lt;IncidentFixes recoverydoors&gt; on.</summary>
        internal static bool LogOn => Fixes.IncidentRecovery.On && Fixes.IncidentRecoveryDoors.On;

        /// <summary>How many doors are in the log now (the live check).</summary>
        internal static int LoggedCount => shutLog.Count;

        /// <summary>Adds the logged shuts of doors on <paramref name="hullId"/> (either side) to <paramref name="into"/>.</summary>
        internal static void LoggedOn(int hullId, List<ShutEntry> into)
        {
            if (into == null) { return; }
            foreach (var pair in shutLog)
            {
                var gap = pair.Key.LinkedGap;
                if (gap == null) { continue; }
                foreach (var e in gap.linkedTo)
                {
                    if (e is Hull h && h.ID == hullId)
                    {
                        into.Add(Entry(pair.Key, pair.Value));
                        break;
                    }
                }
            }
        }

        /// <summary>Adds every logged shut to <paramref name="into"/> (recovery's door jobs, once a second).</summary>
        internal static void AllLogged(List<ShutEntry> into)
        {
            if (into == null) { return; }
            foreach (var pair in shutLog) { into.Add(Entry(pair.Key, pair.Value)); }
        }

        /// <summary>The logged shut of <paramref name="door"/> (false: not in the log).</summary>
        internal static bool TryLogged(Door door, out ShutEntry entry)
        {
            entry = default;
            if (door == null || !shutLog.TryGetValue(door, out var r)) { return false; }
            entry = Entry(door, r);
            return true;
        }

        /// <summary>One record as an entry.</summary>
        private static ShutEntry Entry(Door door, ShutRecord r) => new ShutEntry(door, r.Time, r.Reason, r.DryHull);

        /// <summary>
        /// Lets go of a door before recovery opens it (removes it from shut, shutBy, shutPath, shutSide and pressureShut, so
        /// ReopenedShutDoor does not shut it again) and marks its log entry released; the entry itself is dropped once the
        /// door is seen open (a press that fails leaves the door logged, so a later checklist still knows it).
        /// <paramref name="why"/> is the journal's reason.
        /// </summary>
        internal static void Release(Door door, string why)
        {
            if (door == null) { return; }
            shut.Remove(door);
            shutBy.Remove(door);
            shutPath.Remove(door);
            shutSide.Remove(door);
            pressureShut.Remove(door);
            reopenSaid.Remove(door);
            if (shutLog.TryGetValue(door, out var r) && !r.Released)
            {
                r.Released = true;
                Log.Detail(LogArea.Damage, $"[CWP 收尾] 放開 {Doorways.Label(door)}（{why}）：不再當作船員關的門");
            }
        }

        /// <summary>
        /// Why <paramref name="door"/>, shut at <paramref name="shutAt"/>, may not be opened again now (§3.3 conditions 1-6:
        /// broken or stuck, water or fire on a side, still wanted shut, a sea door or airlock, a player touched it since, a
        /// player at or near it); null: it may.
        /// </summary>
        internal static string RestoreBlock(Door door, double shutAt, double now) => RestoreBlock(door, shutAt, now, out _);

        /// <summary>
        /// <see cref="RestoreBlock(Door, double, double)"/> telling whether the reason lasts (<paramref name="final"/>: the
        /// door is gone, broken or stuck, leads outside, or a player worked it since the shut; recovery waives its item) or
        /// passes (water, fire, a rule that still wants it shut, a player near it now; the item waits).
        /// </summary>
        internal static string RestoreBlock(Door door, double shutAt, double now, out bool final)
        {
            final = true;
            if (door?.Item == null || door.Item.Removed) { return "門不見了"; }
            if (door.IsBroken || door.IsJammed || door.IsStuck) { return "門壞了/卡住"; }
            if (!TwoRooms(door, out var a, out var b) || !ShipFacts.HomeDoor(door) || a.IsWetRoom || b.IsWetRoom || Escort.IsExit(a) || Escort.IsExit(b)) { return "通往船外"; }
            if (PlayerWorked(door, shutAt, now)) { return "玩家動過"; }
            final = false;
            if (door.IsOpen) { return "已經開著"; }
            float water = System.Math.Max(a.WaterPercentage, b.WaterPercentage);
            if (water >= RestoreWater) { return $"還有水：{water:0}%"; }
            if (a.FireSources.Count > 0 || b.FireSources.Count > 0) { return "還有火"; }
            if (HoldsWater(door)) { return "開了會進水"; }
            if (FireSafety.ShutIn(a) || FireSafety.ShutIn(b)) { return "火場還封著"; }
            if (PressureDoors.Handles(door)) { return "撤離關門還在管"; }
            if (Assigned(door) || PressureDoors.Closing(door)) { return "有人正要關這扇門"; }
            if (PlayerAtControls(door) is Character player) { return $"玩家 {player.Name} 在門邊"; }
            if (shutLog.TryGetValue(door, out var r) && !double.IsNaN(r.PlayerNearAt) && now - r.PlayerNearAt < PlayerNearWindow) { return "玩家剛在門邊"; }
            return null;
        }

        /// <summary>The door's gap joins exactly two rooms (room to room); <paramref name="a"/> and <paramref name="b"/> are them.</summary>
        internal static bool TwoRooms(Door door, out Hull a, out Hull b)
        {
            a = b = null;
            var gap = door?.LinkedGap;
            if (gap == null || !gap.IsRoomToRoom) { return false; }
            foreach (var e in gap.linkedTo)
            {
                if (e is not Hull h) { continue; }
                if (a == null) { a = h; }
                else if (b == null && h != a) { b = h; }
            }
            return a != null && b != null;
        }

        /// <summary>
        /// §3.3 condition 5 (invariant I5): a player worked the door since the shut: seen by this log (its last user became a
        /// player, or it was a player when shut), or by PlayerTouch on the door or one of its buttons (a selected item).
        /// </summary>
        private static bool PlayerWorked(Door door, double shutAt, double now)
        {
            shutLog.TryGetValue(door, out var r);
            if (r != null && r.PlayerTouched) { return true; }
            var last = door.lastUser;
            if (last != null && last.IsPlayer && (r == null || last != r.LastAtShut)) { return true; }
            double since = now - shutAt;
            if (PlayerTouch.Since(door.Item, now) < since) { return true; }
            if (door.HasIntegratedButtons) { return false; }
            foreach (var button in Buttons(door))
            {
                if (PlayerTouch.Since(button, now) < since) { return true; }
            }
            return false;
        }

        /// <summary>
        /// A crew shut is logged (only while <see cref="LogOn"/>; a door already logged keeps its first shut). A door whose last
        /// user is a player when found shut counts as worked by that player (R53: "toggle" sets the last user; a stale player
        /// left on a "set_state" door keeps it shut too, on purpose: never second-guess a player).
        /// </summary>
        private static void LogShut(Door door, ShutReason reason, Hull dry, double now)
        {
            if (!LogOn || door?.Item == null || door.Item.Removed || shutLog.ContainsKey(door)) { return; }
            var last = door.lastUser;
            shutLog[door] = new ShutRecord
            {
                Time = now,
                Reason = reason,
                DryHull = dry?.ID ?? 0,
                LastAtShut = last,
                PlayerTouched = last != null && last.IsPlayer,
            };
        }

        /// <summary>The other room of a door from <paramref name="room"/> (null: not one of its two rooms).</summary>
        internal static Hull OtherSide(Door door, Hull room)
        {
            if (room == null || !TwoRooms(door, out var a, out var b)) { return null; }
            return a == room ? b : b == room ? a : null;
        }

        /// <summary>
        /// Once a pass (UpdateJobs): drops the records of doors that are gone or open (opened by anyone: the log is about shut
        /// doors), and notes a player who became the door's last user or stands at it now. The log is cleared with its switches off.
        /// </summary>
        private static void WatchLog(double now)
        {
            if (!LogOn)
            {
                shutLog.Clear();
                return;
            }
            shutGone.Clear();
            foreach (var pair in shutLog)
            {
                var door = pair.Key;
                var r = pair.Value;
                if (door.Item == null || door.Item.Removed || door.IsOpen)
                {
                    shutGone.Add(door);
                    continue;
                }
                var last = door.lastUser;
                if (last != null && last != r.LastAtShut && last.IsPlayer) { r.PlayerTouched = true; }
                if (PlayerAtControls(door) != null) { r.PlayerNearAt = now; }
            }
            foreach (var door in shutGone) { shutLog.Remove(door); }
        }

        /// <summary>Round start: the log is forgotten.</summary>
        private static void ResetShutLog()
        {
            shutLog.Clear();
            shutGone.Clear();
        }
    }
}
