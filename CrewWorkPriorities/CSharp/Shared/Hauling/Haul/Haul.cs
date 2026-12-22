using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 搬回船上 (order "cwphaul", on an item: the command menu on any item you can pick up). Big things (ammo boxes, diving
    /// suits, crates) don't fit in a backpack, so a helper out there could take one in its hands and then nothing more
    /// until the trip ended. Ordered to haul an item, a bot fetches it, and with it every loose item of the same kind
    /// lying close by; small ones go into its pockets and bags and it keeps collecting, a big one in its hands means a
    /// trip home: it brings it aboard (out of a wreck through a way out, home along its route), puts each into the
    /// cabinet its zone has room in (or down in a dry room when none has), and goes back for the next, as many round
    /// trips as it takes. Ordering it again on another item adds that one (and its like) to the list. Done, it drops the
    /// order and carries on with the one it had before (an escort keeps escorting).
    /// </summary>
    internal static partial class Haul
    {
        internal static Module Register() => new Module("搬運") { Reset = Reset };

        internal static readonly Identifier OrderId = "cwphaul".ToIdentifier();
        /// <summary>Loose items of the same kind this close to the one ordered come along.</summary>
        internal const float SameKindRange = 600f;
        internal const int MaxQueue = 12;

        /// <summary>From <see cref="Escort.CreateObjectivePrefix"/>: a second order on another item joins the running haul.</summary>
        internal static AIObjective Create(Character bot, AIObjectiveManager manager, Order order, float priorityModifier)
        {
            var item = order.TargetEntity as Item;
            if (Running(hauls, bot) is AIObjectiveHaul running)
            {
                running.Add(item, order.OrderGiver);
                return running;
            }
            var haul = new AIObjectiveHaul(bot, manager, priorityModifier);
            haul.Add(item, order.OrderGiver);
            hauls[bot] = haul;
            return haul;
        }

        // Vanilla drops the order that a new one of the same kind replaces before it asks for the new one's objective, so
        // the running one can't be found among the orders anymore (a second order always started over, the first was lost).
        private static readonly Dictionary<Character, AIObjectiveHaul> hauls = new Dictionary<Character, AIObjectiveHaul>();
        internal static readonly Dictionary<Character, AIObjectiveHaul> Mines = new Dictionary<Character, AIObjectiveHaul>();
        /// <summary>
        /// The bot finished this order itself. Vanilla's DismissSelf only takes it off the objective manager (and off the
        /// clients' crew list); the server's CharacterInfo keeps it, saves it and gives it again at every round start (a mining
        /// order done two rounds ago came back and ended "採下 0 個" each time). Here it goes as when the player dismisses it.
        /// Ref: AIObjectiveManager.DismissSelf, Character.SetOrder, CharacterInfo.SaveOrderData/ApplyOrderData.
        /// </summary>
        internal static void OrderDone(Character bot, AIObjectiveManager manager, Order order)
        {
            manager.DismissSelf(order);
            if (order.IsDismissal || bot.CurrentOrders?.Any(o => o != null && o.MatchesOrder(order)) != true) { return; }
            bot.SetOrder(order.GetDismissal(), isNewOrder: false, speak: false, force: true);
        }

        /// <summary>One that was cancelled doesn't update anymore.</summary>
        private const double StillRunning = 3.0;

        /// <summary>The bot's haul (or mining) that is still going on, replaced just now.</summary>
        internal static AIObjectiveHaul Running(Dictionary<Character, AIObjectiveHaul> list, Character bot) =>
            list.TryGetValue(bot, out var haul) && !haul.IsCompleted && !haul.Abandon && Timing.TotalTime - haul.LastUpdate < StillRunning ? haul : null;

        public static void Reset()
        {
            hauls.Clear();
            Mines.Clear();
            salvaging.Clear();
        }

        /// <summary>Another hauler or miner is on its way to it right now.</summary>
        internal static bool TargetedByOther(Item item, Character bot) =>
            Character.CharacterList.Any(c => c != bot && !c.IsDead && c.IsBot && Of(c)?.Target == item);

        /// <summary>The bot's haul: its haul or mining order's, else (2.22.7) its salvage haul (Haul.Salvage.cs); null: none.</summary>
        internal static AIObjectiveHaul Of(Character bot) =>
            (bot?.AIController as HumanAIController)?.ObjectiveManager.CurrentOrders.Select(o => o?.Objective).OfType<AIObjectiveHaul>().FirstOrDefault() ?? SalvageOf(bot);

        /// <summary>Lying loose (not in an inventory, not attached or wired) and something a bot can carry off.</summary>
        internal static bool Loose(Item item) =>
            item != null && !item.Removed && item.ParentInventory == null && item.GetComponents<Pickable>().Any(p => p is not Door && p.CanBePicked) &&
            !(item.GetComponent<Holdable>() is Holdable h && h.Attached) && !item.NonInteractable;

        /// <summary>Needs the hands (no backpack slot takes it).</summary>
        internal static bool HandsOnly(Item item) => !item.AllowedSlots.Contains(InvSlotType.Any);

        /// <summary>
        /// The room of our sub nearest to <paramref name="from"/> to come in by: a way in (an airlock, a docking hatch) before
        /// any other room 40 m nearer, and only rooms that pass <paramref name="also"/> (the departure recall asks for dry
        /// ones). The hauler's way home, and the way aboard from our station.
        /// </summary>
        internal static Hull EntryHull(Vector2 from, Func<Hull, bool> also = null)
        {
            Hull best = null;
            float bestDistance = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !WorldState.IsCrewSub(hull.Submarine) || (also != null && !also(hull))) { continue; }
                float d = Vector2.DistanceSquared(hull.WorldPosition, from) + (Escort.IsExit(hull) ? 0f : 4000f * 4000f);
                if (d < bestDistance)
                {
                    best = hull;
                    bestDistance = d;
                }
            }
            return best;
        }

        internal static void Log(Character bot, string text, Color? color = null) =>
            CrewWorkPriorities.Log.Line($"[CWP 搬運] {bot.Name}：{text}", color ?? Color.LightGreen);
    }
}
