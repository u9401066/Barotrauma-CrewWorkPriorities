using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The extinguisher during a fire (2.21.1, D-03, &lt;StationFixes stowfire&gt;). The path found: vanilla moves an extinguisher
    /// from the hands into a backpack slot whenever the bot's current objective doesn't use it (FireFighting keeps it in the
    /// hands only while the bot itself knows of the fire), and tidying then took that backpack-slot extinguisher to a cabinet,
    /// because a fire alone doesn't start damage control and tidying only waits for combat and damage control. With the fix,
    /// one working extinguisher is kept on a bot of the fire team, one that knows of a fire or one standing in a burning room
    /// ("還在滅火"), and a tidying trip already carrying it is called off. An outcome monitor watches every fire-team member's
    /// extinguisher whatever the switch says: one that ends up in a container while the fire burns is an audit line naming
    /// the mechanism that moved it.
    /// </summary>
    internal static partial class Tidy
    {
        /// <summary>The keep reason (cwp_carry and the ledger's verdict).</summary>
        private const string FireWhy = "還在滅火";
        /// <summary>The mechanism the D-03 lines name.</summary>
        private const string TidyMechanism = "順手整理";
        /// <summary>Each fire-team member's working extinguisher at the last look (the monitor).</summary>
        private static readonly Dictionary<Character, Item> fireHeld = new Dictionary<Character, Item>();
        /// <summary>Extinguishers a tidying trip set off with this round (the monitor names tidying for them).</summary>
        private static readonly HashSet<Item> tidiedExtinguishers = new HashSet<Item>();
        /// <summary>Bots whose tidying trip was called off for the fire (said once per bot per round).</summary>
        private static readonly HashSet<Character> fireCallOffSaid = new HashSet<Character>();

        /// <summary>Round start: forgets the monitor and the lines.</summary>
        private static void ResetFire()
        {
            fireHeld.Clear();
            tidiedExtinguishers.Clear();
            fireCallOffSaid.Clear();
        }

        /// <summary>An extinguisher with something in it.</summary>
        private static bool WorkingExtinguisher(Item item) => item != null && !item.Removed && item.Condition > 0f && item.HasTag(Tags.FireExtinguisher);

        /// <summary>The bot still has a fire to fight: one burns at home and it is on a fire team, knows of one, or stands in a burning room.</summary>
        private static bool FightsFire(Character character) =>
            character != null && FireFighting.Burning &&
            (FireFighting.IsAssigned(character) || FireFighting.KnowsFire(character) || (character.CurrentHull?.FireSources.Count ?? 0) > 0);

        /// <summary>
        /// With the stowfire fix: one working extinguisher (the fullest) is kept on a bot that still fights a fire, unless one
        /// is kept already for another reason.
        /// </summary>
        private static void KeepForFire(Character character, List<Item> all, Dictionary<Item, string> kept)
        {
            if (!Fixes.StowFire.On || !FightsFire(character) || kept.Keys.Any(WorkingExtinguisher)) { return; }
            var best = all.Where(WorkingExtinguisher).OrderByDescending(i => i.Condition).FirstOrDefault();
            if (best != null) { kept[best] = FireWhy; }
        }

        /// <summary>
        /// Once per restock pass of the bot, before its trip is judged: calls off a tidying trip carrying a working
        /// extinguisher while the bot still fights a fire (fix on), and the monitor (always): a fire-team member's working
        /// extinguisher that went into a container while the fire burns is an audit line, at most once per extinguisher a round.
        /// </summary>
        private static void WatchFire(AIObjectiveManager manager, Character character, double now)
        {
            if (states.TryGetValue(character, out var state) && state.Objective != null && WorkingExtinguisher(state.Item) &&
                Fixes.StowFire.On && FightsFire(character) && manager.Objectives.Contains(state.Objective))
            {
                Managed.Drop(manager, state.Objective, ManagedEnd.Preempted, FireWhy);
                Audit.Count(TidyMechanism, "還在滅火：滅火器不收（次）");
                if (fireCallOffSaid.Add(character))
                {
                    DebugConsole.NewMessage($"[CWP 攜帶] {character.Name}：{FireWhy}，{state.Item.Name} 先不收（機制：{TidyMechanism} stowfire）", Color.LightBlue);
                }
            }
            if (!FireFighting.Burning)
            {
                fireHeld.Clear();
                return;
            }
            if (fireHeld.TryGetValue(character, out var had) && had != null && !had.Removed && had.Condition > 0f &&
                had.GetRootInventoryOwner() is not Character && had.ParentInventory?.Owner is Item box)
            {
                string mechanism = tidiedExtinguishers.Contains(had) ? TidyMechanism : Audit.Mechanism.Vanilla;
                Audit.Note(Audit.Category.Mismatch, mechanism, $"stowfire{had.ID}",
                    $"滅火中收起滅火器：{character.Name} 的 {had.Name}（{had.ConditionPercentage:0}%）進了 {box.Name} @ {Storage.HullName(box.CurrentHull)}，火還在燒");
            }
            if (!FireFighting.IsAssigned(character))
            {
                fireHeld.Remove(character);
                return;
            }
            Audit.Watched(TidyMechanism, "滅火隊的滅火器");
            fireHeld[character] = character.Inventory?.FindAllItems(WorkingExtinguisher, recursive: true).OrderByDescending(i => i.Condition).FirstOrDefault();
        }

        /// <summary>A tidying trip sets off with this item (the monitor names tidying for an extinguisher).</summary>
        private static void NoteTripItem(Item item)
        {
            if (item != null && item.HasTag(Tags.FireExtinguisher)) { tidiedExtinguishers.Add(item); }
        }
    }
}
