using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 探索工作 (order "cwpsite") for a crewmate already in the same wreck, ruin or station as whoever gives the order:
    /// - search: the room the giver stands in (cabinets and the floor): what's worth most first, as much as it can carry,
    ///   nothing stolen;
    /// - restore: a beacon station: broken devices, holes in the walls, a fuel rod it carries into the reactor. Vanilla's
    ///   bots don't repair a station that isn't ours. Only what it has the tools and skills for and that isn't in a
    ///   hazard; nobody runs home for a tool. Wires, switching the reactor on and the sonar to active are the player's:
    ///   what is left is listed at the end.
    /// Done, it goes back to the order it had (an escort carries on escorting).
    /// </summary>
    internal static class SiteWork
    {
        internal static Module Register() => new Module("探索工作") { Sections = new[] { new SettingsSection("SiteWork", Settings.Load) } };

        /// <summary>&lt;SiteWork&gt;: searching rooms, restoring beacon stations.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Things worth at least this (and fuel rods, tanks, batteries, medicine in good condition) are taken.</summary>
            public static int MinValue = 50;
            /// <summary>Devices below this chance of a good repair are left (a bad one shocks or breaks it).</summary>
            public static float Skill = 0.4f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                MinValue = r.Int("minvalue", 50, 0, 100000);
                Skill = r.Float("skill", 0.4f, 0f, 1f);
            }
        }

        internal static readonly Identifier OrderId = "cwpsite".ToIdentifier();
        internal static readonly Identifier Restore = "restore".ToIdentifier();

        internal static AIObjective Create(Character bot, AIObjectiveManager manager, Order order, float priorityModifier)
        {
            var giver = order.OrderGiver;
            return new AIObjectiveSiteWork(bot, manager, giver, (giver ?? bot).CurrentHull, order.Option == Restore, priorityModifier);
        }

        internal static AIObjectiveSiteWork Of(Character bot) =>
            (bot?.AIController as HumanAIController)?.ObjectiveManager.CurrentOrders.Select(o => o?.Objective).OfType<AIObjectiveSiteWork>().FirstOrDefault();

        internal static void Log(Character bot, string text, Color? color = null) =>
            CrewWorkPriorities.Log.Line($"[CWP 探索] {bot.Name}：{text}", color ?? Color.LightGreen);

        // ---------------------------------------------------------------- what a beacon station still needs

        internal static List<Item> Broken(Submarine site) => Item.ItemList.Where(i => i.Submarine == site && !i.Removed && i.ParentInventory == null && !i.NonInteractable &&
            i.Repairables.Any(r => r.IsBelowRepairThreshold)).ToList();

        internal static List<Gap> Leaks(Submarine site) => Gap.GapList.Where(g => g.Submarine == site && !g.Removed && g.ConnectedWall != null && g.ConnectedDoor == null &&
            g.Open > 0f && g.ConnectedWall.MaxHealth > 0f && g.linkedTo.Any(l => l != null)).ToList();

        internal static int LooseWires(Submarine site) => Item.ItemList.Where(i => i.Submarine == site && !i.Removed)
            .Select(i => i.GetComponent<ConnectionPanel>()).Where(p => p != null).SelectMany(p => p.DisconnectedWires).Distinct().Count();

        internal static Item EmptyReactor(Submarine site) => Item.ItemList.FirstOrDefault(i => i.Submarine == site && !i.Removed && i.GetComponent<Reactor>() != null &&
            i.OwnInventory != null && !i.OwnInventory.AllItems.Any(f => f.HasTag(ReactorFuel.FuelTag) && f.Condition > 0f));

        /// <summary>What still keeps the station from working, for the report.</summary>
        internal static List<string> Missing(Submarine site)
        {
            var list = new List<string>();
            int broken = Broken(site).Count, leaks = Leaks(site).Count, wires = LooseWires(site);
            if (broken > 0) { list.Add($"{broken} 個設備還壞著"); }
            if (leaks > 0) { list.Add($"還有 {leaks} 個破洞"); }
            if (wires > 0) { list.Add($"{wires} 條電線沒接好"); }
            if (EmptyReactor(site) != null) { list.Add("反應爐沒有燃料棒"); }
            else if (Item.ItemList.Select(i => i.Submarine == site ? i.GetComponent<Reactor>() : null).FirstOrDefault(r => r != null) is Reactor reactor && !reactor.PowerOn) { list.Add("反應爐還沒啟動"); }
            var sonar = Item.ItemList.Where(i => i.Submarine == site && !i.Removed).Select(i => i.GetComponent<Sonar>()).FirstOrDefault(s => s != null);
            if (sonar != null)
            {
                if (!sonar.HasPower) { list.Add("聲納沒有電"); }
                else if (sonar.CurrentMode != Sonar.Mode.Active) { list.Add("聲納要切到主動模式"); }
            }
            return list;
        }

        /// <summary>
        /// What looks like one room: often several hulls of the same name with no door in between (vanilla links some of
        /// them). Standing in one of them the rest used to be left out, a full steel cabinet among it.
        /// </summary>
        internal static HashSet<Hull> RoomOf(Hull hull)
        {
            var rooms = new HashSet<Hull>();
            if (hull == null) { return rooms; }
            var queue = new Queue<Hull>();
            rooms.Add(hull);
            queue.Enqueue(hull);
            string name = Storage.HullName(hull);
            while (queue.Count > 0 && rooms.Count < 12)
            {
                var here = queue.Dequeue();
                foreach (var next in here.linkedTo.OfType<Hull>())
                {
                    if (rooms.Add(next)) { queue.Enqueue(next); }
                }
                foreach (var gap in here.ConnectedGaps)
                {
                    if (gap.ConnectedDoor != null || gap.Open < 0.5f) { continue; }
                    foreach (var next in gap.linkedTo.OfType<Hull>())
                    {
                        if (next.Submarine == hull.Submarine && Storage.HullName(next) == name && rooms.Add(next)) { queue.Enqueue(next); }
                    }
                }
            }
            return rooms;
        }

        // ---------------------------------------------------------------- what's worth taking

        internal static float Worth(Item item)
        {
            float price = item.Prefab.DefaultPrice?.Price ?? 0;
            return price * MathHelper.Clamp(item.ConditionPercentage / 100f, 0.1f, 1f);
        }

        internal static bool Wanted(Item item, Character bot)
        {
            if (item.Removed || item.Condition <= 0f || item.NonInteractable || item.HiddenInGame || item.Illegitimate || (item.SpawnedInCurrentOutpost && !item.AllowStealing)) { return false; }
            if (!item.GetComponents<Pickable>().Any(p => p.CanBePicked)) { return false; }
            if (Worth(item) >= Settings.MinValue) { return true; }
            return item.ConditionPercentage > 50f && (item.HasTag(ReactorFuel.FuelTag) || item.HasTag(Tags.OxygenSource) || item.HasTag(Tags.MobileBattery) || item.HasTag(Tags.MedicalItem));
        }

        internal static bool Openable(Item container, Character bot) =>
            container.OwnInventory != null && !container.Removed && !container.NonInteractable && container.ParentInventory == null &&
            container.IsInteractable(bot) && container.GetComponent<ItemContainer>() is ItemContainer c && c.HasAccess(bot) && !Armory.IsLocked(container, bot) &&
            c.HasRequiredItems(bot, addMessage: false);
    }
}
