using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.2: the operating tables are made ready in peace. Neurotrauma's operating table has three slots of its own: a
    /// gas tank (an analgesic tank numbs whoever lies on it), a filter (a dialyzer or a tox filter runs dialysis) and an
    /// organ crate; CWP never filled them, and the surgical kit stayed in a cabinet across the sub, fetched only after
    /// the patient was down (12-10: "the tools are aboard but nobody gets the table ready"). Now a caregiver, or an
    /// assistant, puts a charged tank and a filter into each table at home that lacks one, and keeps one surgical kit
    /// in a cabinet of the table's room. One job at a time, at a chore's priority, only in peace; what can't be had is
    /// said once in ten minutes. &lt;Surgery prep="false"&gt;: as before.
    /// </summary>
    internal static class TablePrep
    {
        internal static Module Register() => new Module("手術台整備") { Tick = (m, c) => Update(), Reset = Reset };

        private const double Interval = 10.0;
        private const double JobLimit = 150.0;
        private const double ItemCooldown = 300.0;
        private const double SayEvery = 600.0;
        private const float Priority = 20f;
        private static readonly Identifier TableTag = "operatingtable".ToIdentifier();
        /// <summary>What each slot of the table takes (in order): the gas, the filter.</summary>
        private static readonly Identifier[][] SlotTags =
        {
            new[] { "analgesictank".ToIdentifier() },
            new[] { "dialyzer".ToIdentifier(), "toxfilter".ToIdentifier() },
        };

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveManager Manager;
            public AIObjective Objective;
            public Item Item;
            public string What;
            public double Since;
        }

        private static Job job;
        private static double next;
        private static readonly Dictionary<Item, double> cooldown = new Dictionary<Item, double>();
        private static readonly Dictionary<string, double> said = new Dictionary<string, double>();

        public static void Reset()
        {
            job = null;
            next = 0.0;
            cooldown.Clear();
            said.Clear();
        }

        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority || !Surgery.Settings.Enabled || !Surgery.Settings.Prep || !NtBridge.Present) { return; }
            double now = Timing.TotalTime;
            Settle(now);
            if (job != null || now < next) { return; }
            next = now + Interval;
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded) { return; }
            foreach (var table in Item.ItemList.Where(i => !i.Removed && i.HasTag(TableTag) && AtHome(i.Submarine)).ToList())
            {
                if (TryStart(table, now)) { return; }
            }
        }

        private static bool AtHome(Submarine sub) => sub != null && HomeScope.PlaceOf(sub) != HomePlace.Away;

        /// <summary>The first thing this table lacks that can be had, given to a free hand. True when a job started.</summary>
        private static bool TryStart(Item table, double now)
        {
            var box = table.GetComponent<ItemContainer>();
            if (box?.Inventory == null) { return false; }
            foreach (var tags in SlotTags)
            {
                if (box.Inventory.AllItems.Any(i => tags.Any(i.HasTag) && i.Condition > 0f)) { continue; }
                var item = Find(table, i => tags.Any(i.HasTag) && i.Condition > 0f && box.CanBeContained(i));
                if (item == null) { Say(table, $"{table.Name}（{Storage.HullName(table.CurrentHull)}）缺 {string.Join("／", tags.Select(t => t.Value))}，船上沒有可用的", now); continue; }
                if (Start(table, item, box, $"放 {item.Name} 上 {table.Name}", now)) { return true; }
            }
            return KitNearby(table, now);
        }

        /// <summary>The surgical kit (medical.xml &lt;SurgeryRules kit&gt;) kept in a cabinet of the table's room.</summary>
        private static bool KitNearby(Item table, double now)
        {
            var kitId = MedicalKnowledge.SurgeryRules?.Kit ?? Identifier.Empty;
            var hull = table.CurrentHull;
            if (kitId.IsEmpty || hull == null) { return false; }
            if (Item.ItemList.Any(i => !i.Removed && i.Prefab.Identifier == kitId && i.CurrentHull == hull && i.GetRootInventoryOwner() is not Character)) { return false; }
            var kit = Find(table, i => i.Prefab.Identifier == kitId && i.CurrentHull != hull);
            if (kit == null) { return false; }
            var shelf = Item.ItemList.Where(i => !i.Removed && i.CurrentHull == hull && Storage.IsStorageLike(i) && i.GetRootInventoryOwner() is not Character)
                .Select(i => i.GetComponent<ItemContainer>()).FirstOrDefault(c => c?.Inventory != null && c.Inventory.CanBePut(kit));
            if (shelf == null) { Say(table, $"{Storage.HullName(hull)} 沒有放得下 {kit.Name} 的櫃子", now); return false; }
            return Start(table, kit, shelf, $"把 {kit.Name} 放到 {Storage.HullName(hull)} 的 {shelf.Item.Name}", now);
        }

        /// <summary>The nearest such item at home, not carried, not in another table, not cooling down after a failed try.</summary>
        private static Item Find(Item table, Func<Item, bool> wanted)
        {
            double now = Timing.TotalTime;
            return Item.ItemList
                .Where(i => !i.Removed && wanted(i) && AtHome(i.Submarine) && i.GetRootInventoryOwner() is not Character && !i.HiddenInGame &&
                    !(i.Container?.HasTag(TableTag) ?? false) && !(cooldown.TryGetValue(i, out double until) && now < until) && !Hazards.Unsafe(i))
                .OrderBy(i => Vector2.DistanceSquared(i.WorldPosition, table.WorldPosition))
                .FirstOrDefault();
        }

        /// <summary>A caregiver or an assistant who is free for a chore, the nearest to the item.</summary>
        private static Character Hand(Item item)
        {
            return Character.CharacterList
                .Where(c => Config.IsManagedBot(c) && WorldState.IsAvailable(c) && !c.IsIncapacitated && HomeScope.IsAtHome(c) &&
                    (WorldState.IsCaregiver(c) || c.Info?.Job?.Prefab?.Identifier == "assistant") && Idle(c))
                .OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, item.WorldPosition))
                .FirstOrDefault();
        }

        private static bool Idle(Character c)
        {
            var current = (c.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
            return current == null || current is AIObjectiveIdle || current.Priority < Priority;
        }

        private static bool Start(Item table, Item item, ItemContainer to, string what, double now)
        {
            var bot = Hand(item);
            if (bot?.AIController is not HumanAIController ai) { return false; }
            var manager = ai.ObjectiveManager;
            var objective = new AIObjectiveStockMove(bot, manager, item, to);
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Stock, what.Length > 24 ? what.Substring(0, 24) : what, Priority, Cond.Peace));
            if (!manager.Objectives.Contains(objective)) { return false; }
            job = new Job { Bot = bot, Manager = manager, Objective = objective, Item = item, What = what, Since = now };
            DebugConsole.NewMessage($"[CWP 手術台] {bot.Name}：{what}（{item.Name} 從 {Where(item)}）", Color.LightBlue);
            return true;
        }

        private static string Where(Item item) => item.Container != null ? $"{item.Container.Name} @ {Storage.HullName(item.Container.CurrentHull)}" : $"地上 @ {Storage.HullName(item.CurrentHull)}";

        private static void Settle(double now)
        {
            if (job == null) { return; }
            var o = job.Objective;
            bool alive = !job.Bot.Removed && !job.Bot.IsDead;
            bool present = job.Manager.Objectives.Contains(o);
            if (alive && present && !o.IsCompleted && !o.Abandon && now - job.Since < JobLimit) { return; }
            if (present && !o.IsCompleted) { Managed.Drop(job.Manager, o, ManagedEnd.TimedOut, "手術台整備做太久"); }
            if (o.IsCompleted)
            {
                DebugConsole.NewMessage($"[CWP 手術台] {job.Bot.Name}：完成（{job.What}）", Color.LightGreen);
            }
            else
            {
                string why = (o as AIObjectiveStockMove)?.Failure ?? (!alive ? "人不在了" : !present ? "被更急的事打斷" : "太久沒完成");
                if ((o as AIObjectiveStockMove)?.FailedOn is Item failed) { cooldown[failed] = now + ItemCooldown; }
                else if ((o as AIObjectiveStockMove)?.Failure != null) { cooldown[job.Item] = now + ItemCooldown; }
                DebugConsole.NewMessage($"[CWP 手術台] {job.Bot.Name}：沒完成（{job.What}）：{why}", Color.Orange);
            }
            if (cooldown.Count > 64) { foreach (var k in cooldown.Where(p => p.Value < now).Select(p => p.Key).ToList()) { cooldown.Remove(k); } }
            job = null;
        }

        private static void Say(Item table, string text, double now)
        {
            string key = $"{table.ID}:{text}";
            if (said.TryGetValue(key, out double at) && now - at < SayEvery) { return; }
            if (said.Count > 64) { said.Clear(); }
            said[key] = now;
            DebugConsole.NewMessage($"[CWP 手術台] {text}", Color.Orange);
        }
    }
}
