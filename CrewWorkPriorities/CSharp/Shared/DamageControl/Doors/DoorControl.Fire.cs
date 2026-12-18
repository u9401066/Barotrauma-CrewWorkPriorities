using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Shutting in a fire the crew can't win (<see cref="FireSafety.Containing"/>): once nobody awake is left in its burning
    /// rooms or the flames' reach (the managed bots are taken out: FireSafety.Evacuate), the nearest free bot outside shuts
    /// the compartment's open doors (the burning room and every room joined to it by an opening without a door, which
    /// can't be shut) from a button outside the flames' reach. Someone in a room of the compartment that doesn't burn keeps
    /// its doors open, except a burning room's own door while that one still has another way out. A shut door stops the
    /// fire spreading (vanilla only spreads it through open gaps) and its air from the next room; vents still bring oxygen,
    /// so the fire usually shrinks to something the fire team can win from the doorway. Live run 128: the door waited 15 s
    /// for the stood-down fire team, then its only button was in the flames and it was left open without a word, and only
    /// the nearest bot was ever asked. Live run 135: a closer's job ended within a second without a failure, yet the door
    /// stood open 6 s later with its button in the flames: shut and opened again as far as the log tells (nothing was
    /// logged; a reopened door was left alone 45 s as one "someone had a reason to open"). And the hatch in the burning room's floor was given twice to bots who could only get below it through
    /// that room (K-01: everything aft hangs on the oxygen room's hatch), "走不到" both times. Only someone who gets to
    /// the button's side without crossing the compartment is sent now (<see cref="FireSafety.WayAround"/>).
    /// </summary>
    internal static partial class DoorControl
    {
        private const double NoteEvery = 30.0;
        /// <summary>A player this near a door (px) is taken to have worked it when its last user says nothing (D3's radius, APPROX A17).</summary>
        private const float PlayerReach = 300f;
        /// <summary>A player this near one of the door's buttons (px) is taken to have pressed it.</summary>
        private const float ControlRange = 100f;
        /// <summary>Added to a button's own interact distance (px): the player's body reaches a little past its centre (recheck r2a-3).</summary>
        private const float ControlMargin = 30f;
        /// <summary>Path nodes ahead of the current one that count as "going through" a door (recheck r2a-3; r3a-2: one).</summary>
        private const int PathSlack = 1;
        /// <summary>Path nodes behind the current one that count (recheck r4a-4: two; the poll may come after the bot passed the door's node and the next).</summary>
        private const int PathBehind = 2;
        /// <summary>A bot's reopening of a door PressureDoors shut is a key line at most this often per door (s); otherwise a detail line.</summary>
        private const double ReopenSayEvery = 60.0;

        /// <summary>
        /// The last user each crew-shut door had when it was shut (2.22.3 review, pressure-6): vanilla sets Door.lastUser only
        /// on the "toggle" input, so a door worked through "set_state" (many subs' panels, motion sensors) leaves it unchanged.
        /// </summary>
        private static readonly Dictionary<Door, Character> shutBy = new Dictionary<Door, Character>();
        /// <summary>That last user's path when the door was found shut (recheck r3a-2: a stale path is not "passing through").</summary>
        private static readonly Dictionary<Door, SteeringPath> shutPath = new Dictionary<Door, SteeringPath>();
        /// <summary>The side of the door that last user was on when the door was found shut (recheck r4a-4: a pass is a change of side).</summary>
        private static readonly Dictionary<Door, int> shutSide = new Dictionary<Door, int>();
        /// <summary>The doors PressureDoors' board jobs shut (2.22.3 review, experience-5: only their bot reopenings are key lines).</summary>
        private static readonly HashSet<Door> pressureShut = new HashSet<Door>();
        /// <summary>When each pressure door's bot reopening was last a key line.</summary>
        private static readonly Dictionary<Door, double> reopenSaid = new Dictionary<Door, double>();

        private static readonly Dictionary<(object, string), double> fireNotes = new Dictionary<(object, string), double>();
        /// <summary>Open boundary doors of contained fires with every button in the flames' reach, and since when (worked out afresh every pass).</summary>
        private static readonly Dictionary<Door, double> doorsInFlames = new Dictionary<Door, double>();

        /// <summary>For the test harness: open boundary doors of contained fires that can't be shut now, every button in the flames' reach.</summary>
        internal static int FireDoorsInFlames => doorsInFlames.Count;

        /// <summary>For the test harness: this open boundary door can't be shut now, every button of it in the flames' reach.</summary>
        internal static bool InFlames(Door door) => door != null && doorsInFlames.ContainsKey(door);

        /// <summary>For the test harness: since when (Timing.TotalTime) every button of this door has been in the flames' reach (NaN: not now).</summary>
        internal static double InFlamesSince(Door door) => door != null && doorsInFlames.TryGetValue(door, out double at) ? at : double.NaN;

        /// <summary>Open boundary doors of contained fires that nobody free gets to without crossing the compartment, and since when.</summary>
        private static readonly Dictionary<Door, double> doorsCutOff = new Dictionary<Door, double>();

        /// <summary>For the test harness: since when nobody has been able to get to this door's button without crossing the fire's compartment (NaN: not now).</summary>
        internal static double CutOffSince(Door door) => door != null && doorsCutOff.TryGetValue(door, out double at) ? at : double.NaN;

        /// <summary>
        /// A door the crew shut on a fire still being contained is open again and no player opened it (a bot walking its
        /// path, a sensor): logged with who did, and shut again after the short wait instead of the 45 s that respect a
        /// player's reason (someone in the compartment or a player in the doorway still keeps it open: UpdateFireDoors).
        /// </summary>
        private static bool ReopenedFireDoor(Door door)
        {
            if (!FireSafety.On || door.LinkedGap?.linkedTo.OfType<Hull>().Any(FireSafety.ShutIn) != true) { return false; }
            var by = door.lastUser;
            if (by != null && !by.IsBot) { return false; }
            string who = by == null ? "不知道是誰" : $"{by.Name}（在做 {(by.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective?.Identifier.Value ?? "無"}）";
            Log.Line($"[CWP 火場] 關門隔火：{Doorways.Label(door)} 關上後又被打開（{who}）→ {DroppedCooldown:0} 秒後再關", Color.Orange);
            return true;
        }

        /// <summary>
        /// 2.22.3 (K3, SPEC §3.9 reopen rule): a door the crew shut (flood, fire or pressure) is open again. The fire rule first,
        /// as before (<see cref="ReopenedFireDoor"/>); otherwise, with &lt;ShipFixes pressuredoors&gt; on, a bot's reopening is
        /// undone after the short wait, a player's is respected the 45 s. Off: false, exactly 2.22.2 (45 s for all but the fire
        /// rule). Review (pressure-6): when the last user is the one it had when shut (or none), the door was worked through
        /// "set_state" or a wire: a player at the door or a button counts as the one who opened it, the same bot near the door
        /// and with its path through it (recheck r2a-3) as that bot, anyone else as unknown, respected the 45 s (a sensor-wired
        /// door doesn't flap, a player's remote panel is respected). Review (experience-5): a
        /// bot's reopening is a key line only for a door PressureDoors shut, once a minute per door; a flood-rule door's is a
        /// detail line under its own tag. <paramref name="byPlayer"/>: a player opened it.
        /// Ref R27: Door.cs lastUser :67, set by ToggleState :391 and ReceiveSignal :868 ("toggle" only) @ v1.15.40.0.
        /// </summary>
        private static bool ReopenedShutDoor(Door door, out bool byPlayer)
        {
            var by = door.lastUser;
            bool same = shutBy.TryGetValue(door, out var before) && before == by;
            shutBy.Remove(door);
            shutPath.TryGetValue(door, out var stale);
            shutPath.Remove(door);
            shutSide.TryGetValue(door, out int side);
            shutSide.Remove(door);
            bool pressure = pressureShut.Remove(door);
            byPlayer = by != null && !by.IsBot;
            if (ReopenedFireDoor(door)) { return true; }
            if (!Fixes.PressureDoors.On || !Config.Enabled) { return false; }
            string label = Doorways.Label(door);
            if (by == null || same)
            {
                var player = PlayerAtControls(door);
                byPlayer = player != null;
                // Recheck r2a-3: the bot that shut it is credited only while its path goes through the door (it opened it to
                // pass); near it alone, a player's remote panel ("set_state") would be undone after 5 s.
                bool botNear = player == null && by != null && by.IsBot && !by.Removed &&
                    Vector2.DistanceSquared(by.WorldPosition, door.Item.WorldPosition) < PlayerReach * PlayerReach && PassingThrough(by, door, stale, side);
                if (!botNear)
                {
                    string what = player != null ? $"玩家 {player.Name}（在門或開關旁）" : "不知道是誰（訊號線、感應器或遠處的面板）";
                    Log.Detail(LogArea.Damage, $"[CWP 撤離] {label} 關上後被打開：{what} → {ReopenCooldown:0} 秒內不再關", Color.LightBlue);
                    return false;
                }
            }
            else if (byPlayer)
            {
                Log.Detail(LogArea.Damage, $"[CWP 撤離] {label} 關上後被玩家 {by.Name} 打開 → {ReopenCooldown:0} 秒內不再關", Color.LightBlue);
                return false;
            }
            double now = Timing.TotalTime;
            if (!pressure)
            {
                Log.Detail(LogArea.Damage, $"[CWP] 關門隔艙：{label} 關上後又被打開（{by.Name}）→ {DroppedCooldown:0} 秒後再關", Color.LightBlue);
                return true;
            }
            string line = $"[CWP 撤離] {label} 關上後又被打開（{by.Name}）→ {DroppedCooldown:0} 秒後再關";
            if (reopenSaid.TryGetValue(door, out double said) && now - said < ReopenSayEvery) { Log.Detail(LogArea.Damage, line, Color.Orange); }
            else
            {
                reopenSaid[door] = now;
                Log.Key(LogArea.Damage, line, Color.Orange);
            }
            return true;
        }

        /// <summary>A door the crew shut: kept with its last user at that moment (<see cref="ReopenedShutDoor"/>).</summary>
        private static void Shut(Door door)
        {
            shut.Add(door);
            shutBy[door] = door.lastUser;
            if ((door.lastUser?.AIController as HumanAIController)?.PathSteering?.CurrentPath is SteeringPath path) { shutPath[door] = path; }
            else { shutPath.Remove(door); }
            shutSide[door] = door.lastUser is Character user && !user.Removed ? SideOf(door, user) : 0;
        }

        /// <summary>Which side of the door someone is on: 1 above or to the right, -1 below or to the left (as Doorways tells sides).</summary>
        private static int SideOf(Door door, Character c)
        {
            Vector2 d = c.WorldPosition - door.Item.WorldPosition;
            return System.Math.Sign(door.IsHorizontal ? d.Y : d.X);
        }

        /// <summary>
        /// A player at the door (within <see cref="PlayerReach"/>) or at one of its buttons (within <see cref="ControlRange"/>,
        /// or the button's own interact distance plus <see cref="ControlMargin"/> when that is more: recheck r2a-3, vanilla's
        /// default is 120 px), null: none. For a door whose last user says nothing (2.22.3 review, pressure-6).
        /// Ref R27: Item.InteractDistance (ItemPrefab's InteractDistance, default 120) @ v1.15.40.0.
        /// </summary>
        internal static Character PlayerAtControls(Door door)
        {
            if (door?.Item == null || door.Item.Removed) { return null; }
            List<Item> buttons = null;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsPlayer) { continue; }
                if (Vector2.DistanceSquared(c.WorldPosition, door.Item.WorldPosition) < PlayerReach * PlayerReach) { return c; }
                buttons ??= Buttons(door);
                foreach (var b in buttons)
                {
                    float reach = System.Math.Max(ControlRange, b.InteractDistance + ControlMargin);
                    if (Vector2.DistanceSquared(c.WorldPosition, b.WorldPosition) < reach * reach) { return c; }
                }
            }
            return null;
        }

        /// <summary>
        /// 2.22.3 recheck (r2a-3): the bot's path goes through this door now (a node within <see cref="PathSlack"/> of its current
        /// one is the door's): vanilla's path following opens a door in the way, so a reopening while this holds is the bot's.
        /// Recheck r3a-2: only a path it is following, not one it had when the door was shut (vanilla keeps a finished path as
        /// CurrentPath until the next one is found, so the closer idling by the door looked like passing through it): path
        /// steering active, the path not finished and not the one at the shut, and the door's node not the path's last (the
        /// door was where it went, not on its way); the window is one node behind to one ahead (vanilla opens the next node's door).
        /// Recheck r4a-4: the poll comes up to a second late, so the window is <see cref="PathBehind"/> nodes behind; a finished
        /// path, the door as the path's last node, or the path it had at the shut (the shut is seen up to a second late, so it
        /// may already be the next one) count only when the bot is now on the other side of the door from <paramref name="side"/>
        /// (it went through: the door was shut, so it opened it). Recheck r5a-4: so does a door node behind the current one (a
        /// new path starting at the door's waypoint and leading away from it is not a pass).
        /// Ref R1: SteeringPath.cs (Nodes, CurrentIndex, Finished), IndoorsSteeringManager.cs (CheckDoorsInPath: NextNode's door;
        /// currentPath replaced only when a new path is found; Reset doesn't clear it), WayPoint.ConnectedDoor @ v1.15.40.0.
        /// </summary>
        private static bool PassingThrough(Character bot, Door door, SteeringPath stale, int side)
        {
            if (bot.AIController is not HumanAIController ai || ai.PathSteering == null || ai.SteeringManager != ai.PathSteering) { return false; }
            var path = ai.PathSteering.CurrentPath;
            if (path?.Nodes == null || path.Unreachable || path.Nodes.Count == 0) { return false; }
            int last = path.Nodes.Count - 1, at = -1;
            int from = System.Math.Max(0, path.CurrentIndex - PathBehind), to = System.Math.Min(last, path.CurrentIndex + PathSlack);
            for (int i = from; i <= to && at < 0; i++)
            {
                if (path.Nodes[i]?.ConnectedDoor == door) { at = i; }
            }
            if (at < 0) { return false; }
            bool crossed = side != 0 && SideOf(door, bot) == -side;
            bool doubtful = path.Finished || at == last || at < path.CurrentIndex || ReferenceEquals(stale, path);
            return !doubtful || crossed;
        }

        private static void ResetFire()
        {
            shutBy.Clear();
            shutPath.Clear();
            shutSide.Clear();
            pressureShut.Clear();
            reopenSaid.Clear();
            fireNotes.Clear();
            doorsInFlames.Clear();
            doorsCutOff.Clear();
        }

        private static void UpdateFireDoors(double now)
        {
            if (!FireSafety.On || !FireSafety.Settings.Contain || FireSafety.ContainedRooms.Count == 0)
            {
                doorsInFlames.Clear();
                doorsCutOff.Clear();
                return;
            }
            float margin = FireSafety.Settings.Standoff / 2f;
            MarkDoorsInFlames(now, margin);
            MarkDoorsCutOff(now);
            foreach (var hull in FireSafety.ContainedRooms.ToList())
            {
                var compartment = FireSafety.Compartment(hull);
                var burning = compartment.Where(h => h.FireSources.Count > 0).ToList();
                var awake = Character.CharacterList.Where(c => !c.IsDead && !c.IsIncapacitated && c.CurrentHull != null && compartment.Contains(c.CurrentHull)).ToList();
                // In a burning room or the flames' reach (players and ordered bots too): out first; the downed are the fire team's.
                var inFire = awake.Where(c => burning.Contains(c.CurrentHull) || FireSafety.InDanger(c.WorldPosition, margin, c.CurrentHull)).ToList();
                if (inFire.Count > 0)
                {
                    Note(hull, "wait", now, $"[CWP 火場] 關門隔火：{Name(hull)} 等 {string.Join("、", inFire.Select(c => c.Name))} 離開");
                    continue;
                }
                var doors = FireSafety.Boundary(compartment).ToList();
                float width = burning.Sum(h => h.FireSources.Sum(f => f.Size.X));
                foreach (var door in doors)
                {
                    if (jobs.ContainsKey(door) || (cooldown.TryGetValue(door, out double until) && now < until)) { continue; }
                    if (!door.IsOpen || door.IsBroken || door.IsJammed || door.IsStuck || door.Impassable || door.LinkedGap == null || PlayerInDoorway(door)) { continue; }
                    // 2.22.3 (K3): someone's way out of a flooding compartment crosses it: left open.
                    if (PressureDoors.HoldsOpen(door)) { continue; }
                    // 2.22.3 recheck (r4b-4): a board close lease on it already (the pressure rule's closer is on the way): not a second closer.
                    if (PressureDoors.Closing(door)) { continue; }
                    var sides = door.LinkedGap.linkedTo.OfType<Hull>().ToList();
                    var inside = sides.FirstOrDefault(compartment.Contains);
                    var outside = sides.FirstOrDefault(h => !compartment.Contains(h));
                    // Someone in a room of the compartment without fire: only a burning room's own door, and only while each of
                    // them still gets out through another boundary door without crossing a burning room.
                    if (awake.Count > 0 && !(burning.Contains(inside) && awake.All(c => WayOut(c, door, compartment, doors, burning))))
                    {
                        Note(door, "wait", now, $"[CWP 火場] 關門隔火：{Name(hull)} 等 {string.Join("、", awake.Select(c => c.Name))} 離開（{Doorways.Label(door)}）");
                        continue;
                    }
                    var inFlames = Buttons(door).Where(b => FireSafety.InDanger(b.WorldPosition, margin, b.CurrentHull)).ToList();
                    if (InFlames(door))
                    {
                        Note(door, "flames", now, $"[CWP 火場] 關門隔火：{Name(hull)} 的 {Doorways.Label(door)} 開關在火焰範圍內（火 {width:0}px）→ 關不了");
                        continue;
                    }
                    // Every free bot outside, nearest first, until one has a button clear of the flames (no distance limit). The
                    // compartment's side is the one penalised (it was the room just outside, the best closers: 2.18.0 review).
                    Character bot = null;
                    Item button = null;
                    bool cutOff = false;
                    foreach (var c in Candidates(door, inside, float.MaxValue))
                    {
                        if (compartment.Contains(c.CurrentHull) || FireSafety.Exposed(c) || FireSafety.Escaping(c)) { continue; }
                        var pick = FindButton(door, c, outside, inFlames);
                        if (pick == null) { continue; }
                        // Not someone who could only get to it through the compartment (a door's own buttons: from its outer side).
                        if (!FireSafety.WayAround(c, pick == door.Item ? outside : pick.CurrentHull, compartment))
                        {
                            cutOff = true;
                            continue;
                        }
                        (bot, button) = (c, pick);
                        break;
                    }
                    if (bot == null && cutOff) { Note(door, "cutoff", now, $"[CWP 火場] 關門隔火：{Name(hull)} 的 {Doorways.Label(door)} 開關那一側要穿過火場才到得了，那邊沒有空的人 → 關不了"); }
                    if (bot?.AIController is not HumanAIController ai) { continue; }
                    var shutIn = hull;
                    var objective = new AIObjectiveCloseDoor(bot, door, outside, ai.ObjectiveManager,
                        stillNeeded: () => FireSafety.Containing(shutIn) && door.IsOpen, priority: () => Priority, button: button, fire: true);
                    ai.ObjectiveManager.AddObjective(objective);
                    jobs[door] = new Job { Bot = bot, Objective = objective, Room = hull, Fire = true };
                    Log.Line($"[CWP 火場] 關門隔火：{Name(hull)} 的火打不贏、火裡沒人 → {bot.Name} 去關 {Doorways.Label(door)}（按 {button.Name}）", Color.Orange);
                    Speech.Say(bot, Talk.Report, Topic.Damage, $"{Name(hull)}的火太大了，我去把門關上，讓它缺氧。", "cwpfiredoor", 30f, fresh: true);
                }
            }
        }

        /// <summary>
        /// Every open boundary door of the contained compartments whose buttons are all in the flames' reach, kept with the
        /// time it first was; a door that is shut, clear again or no longer on a boundary is dropped. It only ever grew
        /// before, so a later fire read an earlier one's doors (2.18.0 review). Worked out before anyone is waited for, so
        /// the time is when the door was lost, not when it was looked at.
        /// </summary>
        private static void MarkDoorsInFlames(double now, float margin)
        {
            var lost = new HashSet<Door>();
            foreach (var hull in FireSafety.ContainedRooms)
            {
                foreach (var door in FireSafety.Boundary(FireSafety.Compartment(hull)))
                {
                    if (!door.IsOpen || door.Impassable || door.IsBroken || door.IsJammed || door.IsStuck || door.LinkedGap == null) { continue; }
                    var buttons = Buttons(door);
                    if (buttons.Count > 0 && buttons.All(b => FireSafety.InDanger(b.WorldPosition, margin, b.CurrentHull))) { lost.Add(door); }
                }
            }
            foreach (var door in doorsInFlames.Keys.Where(d => !lost.Contains(d)).ToList()) { doorsInFlames.Remove(door); }
            foreach (var door in lost) { if (!doorsInFlames.ContainsKey(door)) { doorsInFlames[door] = now; } }
        }

        /// <summary>
        /// Every open boundary door of the contained compartments (not lost to the flames) whose buttons no managed bot
        /// outside gets to without crossing the compartment (<see cref="FireSafety.WayAround"/>; busy or not), kept with
        /// the time it first was, as <see cref="MarkDoorsInFlames"/> does: worked out before anyone is waited for.
        /// </summary>
        private static void MarkDoorsCutOff(double now)
        {
            var cut = new HashSet<Door>();
            foreach (var hull in FireSafety.ContainedRooms)
            {
                var compartment = FireSafety.Compartment(hull);
                var outsiders = Character.CharacterList.Where(c => c.IsBot && WorldState.IsAvailable(c) && Config.IsManagedBot(c) && c.CurrentHull != null && !compartment.Contains(c.CurrentHull)).ToList();
                foreach (var door in FireSafety.Boundary(compartment))
                {
                    if (!door.IsOpen || door.Impassable || door.IsBroken || door.IsJammed || door.IsStuck || door.LinkedGap == null || InFlames(door)) { continue; }
                    var outside = door.LinkedGap.linkedTo.OfType<Hull>().FirstOrDefault(h => !compartment.Contains(h));
                    var sides = Buttons(door).Select(b => b == door.Item ? outside : b.CurrentHull).Where(h => h != null).Distinct().ToList();
                    if (!outsiders.Any(c => sides.Any(side => FireSafety.WayAround(c, side, compartment)))) { cut.Add(door); }
                }
            }
            foreach (var door in doorsCutOff.Keys.Where(d => !cut.Contains(d)).ToList()) { doorsCutOff.Remove(door); }
            foreach (var door in cut) { if (!doorsCutOff.ContainsKey(door)) { doorsCutOff[door] = now; } }
        }

        /// <summary>
        /// This person (in a room of the compartment without fire) still gets out with <paramref name="skip"/> shut: through
        /// the openings without doors, not through a burning room, to another boundary door it gets through.
        /// </summary>
        private static bool WayOut(Character c, Door skip, HashSet<Hull> compartment, List<Door> doors, List<Hull> burning)
        {
            var links = new List<(Hull, Hull)>();
            foreach (var room in compartment)
            {
                foreach (var gap in room.ConnectedGaps)
                {
                    if (gap == null || !gap.IsRoomToRoom || gap.ConnectedDoor != null) { continue; }
                    foreach (var other in gap.linkedTo.OfType<Hull>()) { if (other != room && compartment.Contains(other)) { links.Add((room, other)); } }
                }
            }
            float minGap = FireSafety.MinGap(c);
            var exits = doors.Where(d => d.LinkedGap != null && FireSafety.Passes(d.LinkedGap, minGap))
                .SelectMany(d => d.LinkedGap.linkedTo.OfType<Hull>().Where(compartment.Contains).Select(h => (h, d)));
            return FireSafety.WayOutWithout(c.CurrentHull, skip, links, exits, burning);
        }

        /// <summary>A fire-door line at most every <see cref="NoteEvery"/> s per door or room and kind.</summary>
        private static void Note(object key, string kind, double now, string text)
        {
            if (fireNotes.TryGetValue((key, kind), out double last) && now - last < NoteEvery) { return; }
            if (fireNotes.Count > 256) { fireNotes.Clear(); }
            fireNotes[(key, kind)] = now;
            Log.Line(text, Color.LightBlue);
        }
    }
}
