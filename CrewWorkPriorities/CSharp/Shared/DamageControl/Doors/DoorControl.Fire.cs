using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Shutting in a fire the crew can't win (<see cref="FireSafety.Containing"/>): once nobody awake is left in its
    /// compartment (the burning room and every room joined to it by an opening without a door, which can't be shut),
    /// the nearest free bot outside shuts the compartment's open doors from a button outside the flames' reach. A
    /// shut door stops the fire spreading (vanilla only spreads it through open gaps) and its air from the next room;
    /// vents still bring oxygen, so the fire usually shrinks to something the fire team can win from the doorway.
    /// </summary>
    internal static partial class DoorControl
    {
        private static void UpdateFireDoors(double now)
        {
            if (!FireSafety.On || !FireSafety.Settings.Contain || FireSafety.ContainedRooms.Count == 0) { return; }
            foreach (var hull in FireSafety.ContainedRooms.ToList())
            {
                var compartment = Compartment(hull);
                // Anyone awake inside (players too) gets out first; the downed are the fire team's (see FireSafety).
                if (Character.CharacterList.Any(c => !c.IsDead && !c.IsIncapacitated && c.CurrentHull != null && compartment.Contains(c.CurrentHull))) { continue; }
                foreach (var door in Boundary(compartment))
                {
                    if (jobs.ContainsKey(door) || (cooldown.TryGetValue(door, out double until) && now < until)) { continue; }
                    if (!door.IsOpen || door.IsBroken || door.IsJammed || door.IsStuck || PlayerInDoorway(door)) { continue; }
                    var outside = door.LinkedGap.linkedTo.OfType<Hull>().FirstOrDefault(h => !compartment.Contains(h));
                    var bot = PickBot(door, hull);
                    if (bot?.AIController is not HumanAIController ai || FireSafety.Exposed(bot) || FireSafety.Escaping(bot)) { continue; }
                    // The button the bot would press has to be clear of the flames, or the door stays open.
                    var button = FindButton(door, bot, outside);
                    if (button == null || FireSafety.InDanger(button.WorldPosition, FireSafety.Settings.Standoff / 2f, button.CurrentHull)) { continue; }
                    var shut = hull;
                    var objective = new AIObjectiveCloseDoor(bot, door, outside, ai.ObjectiveManager,
                        stillNeeded: () => FireSafety.Containing(shut) && door.IsOpen, priority: () => Priority);
                    ai.ObjectiveManager.AddObjective(objective);
                    jobs[door] = new Job { Bot = bot, Objective = objective };
                    DebugConsole.NewMessage($"[CWP 火場] 關門隔火：{Name(hull)} 的火打不贏、裡面沒人 → {bot.Name} 去關 {Doorways.Label(door)}（按 {button.Name}）", Color.Orange);
                    Speech.Say(bot, Talk.Report, Topic.Damage, $"{Name(hull)}的火太大了，我去把門關上，讓它缺氧。", "cwpfiredoor", 30f, fresh: true);
                }
            }
        }

        /// <summary>The burning room and every room joined to it by an opening without a door (those can't be shut).</summary>
        private static HashSet<Hull> Compartment(Hull hull)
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

        /// <summary>The doors between the compartment and the rest of the sub.</summary>
        private static IEnumerable<Door> Boundary(HashSet<Hull> compartment) =>
            compartment.SelectMany(h => h.ConnectedGaps)
                .Where(g => g != null && g.IsRoomToRoom && g.ConnectedDoor != null && g.linkedTo.OfType<Hull>().Any(h => !compartment.Contains(h)))
                .Select(g => g.ConnectedDoor)
                .Where(d => d?.Item != null && !d.Item.Removed && WorldState.IsCrewSub(d.Item.Submarine))
                .Distinct();
    }
}
