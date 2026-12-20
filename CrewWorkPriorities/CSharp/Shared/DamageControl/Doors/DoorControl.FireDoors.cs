// 2.18.0-2.22.3 fire doors (moved out of DoorControl.Fire.cs in 2.22.8 K2 to keep the files under 400 lines; unchanged with
// <BoardFixes doorboard="false">). 2.22.8 K2 (SPEC-2.22.8 §3.2): with the board deciding, a door to shut is stated as an
// intent with its plan (DoorControl.Board.cs) instead of a closer picked here.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Shutting in a fire the crew can't win: the doors given out (see DoorControl.Fire.cs).</summary>
    internal static partial class DoorControl
    {
        /// <summary>
        /// Once a second from <see cref="UpdateJobs"/>: each contained fire's compartment, once nobody is left in its flames,
        /// gets its open boundary doors shut from outside (the rules in DoorControl.Fire.cs's class comment). 2.22.8 (K2, §3.2):
        /// with the board deciding, each door's close is a Ship intent with its plan (no closer picked here), and never one a
        /// FireTeam hand's way into its fire passes (FireFighting.TeamPathThrough).
        /// </summary>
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
                    if (DoorIntents.BoardDecides)
                    {
                        if (FireFighting.TeamPathThrough(door)) { continue; }
                        WantFireClose(door, hull, compartment, inside, outside, inFlames, now);
                        continue;
                    }
                    // 2.22.9 review (removal-1, D1): doorboard on but the DoorJob kind not on: vanilla; the old pick only with doorboard off.
                    if (DoorIntents.SwitchOn) { continue; }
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
                    var objective = new AIObjectiveDoor(bot, door, outside, ai.ObjectiveManager,
                        stillNeeded: () => FireSafety.Containing(shutIn) && door.IsOpen, priority: () => Priority, button: button, fire: true);
                    ai.ObjectiveManager.AddObjective(objective);
                    jobs[door] = new Job { Bot = bot, Objective = objective, Room = hull, Fire = true };
                    Log.Line($"[CWP 火場] 關門隔火：{Name(hull)} 的火打不贏、火裡沒人 → {bot.Name} 去關 {Doorways.Label(door)}（按 {button.Name}）", Color.Orange);
                    Speech.Say(bot, Talk.Report, Topic.Damage, $"{Name(hull)}的火太大了，我去把門關上，讓它缺氧。", "cwpfiredoor", 30f, fresh: true);
                }
            }
        }
    }
}
