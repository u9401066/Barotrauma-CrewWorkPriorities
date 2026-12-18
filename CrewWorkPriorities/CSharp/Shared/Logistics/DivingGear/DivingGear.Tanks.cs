using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What is worn, how full its tank is, and the spare.</summary>
    internal static partial class DivingGear
    {
        /// <summary>Worn diving gear that holds a tank, and the fullest oxygen source in it (0 if none).</summary>
        internal static Item WornDivingGear(Character character, out float level)
        {
            var gear = character.GetEquippedItem(Tags.HeavyDivingGear, InvSlotType.OuterClothes | InvSlotType.InnerClothes)
                ?? character.GetEquippedItem(Tags.LightDivingGear, InvSlotType.Head);
            var inventory = gear?.GetComponent<ItemContainer>()?.Inventory;
            level = inventory?.AllItems.Where(i => i.HasTag(Tags.OxygenSource)).Select(i => i.ConditionPercentage).DefaultIfEmpty(0f).Max() ?? -1f;
            return inventory != null ? gear : null;
        }

        /// <summary>
        /// The worn tank is nearly empty, or below half and would run dry within <see cref="TankSwapSeconds"/> at the
        /// rate it has been draining (sampled every couple of seconds; a fresh tank restarts the measurement).
        /// </summary>
        private static bool TankRunningOut(Character character, DiveState state, double now, out Item gear, out float level)
        {
            gear = WornDivingGear(character, out level);
            if (gear == null)
            {
                state.TankLevel = -1f;
                return false;
            }
            if (state.TankLevel < 0f || level > state.TankLevel + 1f)
            {
                state.TankLevel = level;
                state.TankTime = now;
                state.TankRate = 0f;
            }
            else if (now - state.TankTime >= 2.0)
            {
                float rate = (state.TankLevel - level) / (float)(now - state.TankTime);
                state.TankRate = state.TankRate > 0f ? (state.TankRate + rate) / 2f : rate;
                state.TankLevel = level;
                state.TankTime = now;
            }
            return level <= TankSwapCondition ||
                (level < TankFullCondition && state.TankRate > 0f && level / state.TankRate < TankSwapSeconds);
        }

        /// <summary>
        /// Vanilla is getting diving gear or a tank for the bot right now: a find-diving-gear (find safety's tank swap, a
        /// go-to's gear check, a suit for the water) in any of its running objectives. Whoever else would fetch its air
        /// (the escort's kit) leaves it to that one: two owners fought over the same tank in 2.20.5.
        /// </summary>
        internal static bool GearTrip(Character character)
        {
            if (character?.AIController is not HumanAIController ai) { return false; }
            var manager = ai.ObjectiveManager;
            static bool Running(AIObjective o) => o != null && o.GetSubObjectivesRecursive(includingSelf: true).Any(s => s is AIObjectiveFindDivingGear && !s.IsCompleted && !s.Abandon);
            return manager.Objectives.Any(o => o.Priority > 0f && Running(o)) || manager.CurrentOrders.Any(o => Running(o?.Objective));
        }

        /// <summary>A tank good enough to swap in, carried in the bot's pockets or bag (not in its gear or tools).</summary>
        private static bool HasSpareTank(Character character) =>
            character.Inventory?.FindItem(i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= TankFullCondition &&
                (i.Container == null || i.Container.HasTag(MobileContainer)), recursive: true) != null;

        /// <summary>
        /// A suited bot during a flood takes a spare tank along when it has nothing else to fetch, so swapping later
        /// takes a second instead of a walk to the tank shelf. Only from shelves/cabinets or the floor.
        /// </summary>
        private static bool FetchSpareTank(AIObjectiveManager manager, Character character, DiveState state, double now)
        {
            if (now < state.NextSpare || character.Inventory == null || HasSpareTank(character)) { return false; }
            if (Executor.Trips.Active(manager, out _) != null) { return false; }
            state.NextSpare = now + SpareRetryInterval;
            var fetch = new AIObjectiveGetItem(character, Tags.OxygenSource, manager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = false,
                ItemFilter = i => i.ConditionPercentage >= TankFullCondition && Loadout.IsRestockSource(i, character) &&
                    (i.Container == null || i.Container.GetComponent<Pickable>() == null)
            };
            state.Dive = fetch;
            state.DiveSuit = false;
            Executor.Trips.Add(manager, fetch, new TripInfo(GearKind.Dive, "備用氧氣瓶", Executor.Trips.MedicalUrgentPriority, Cond.None));
            Log.Line($"[CWP] {character.Name}：{DamageControl.SuitReason}，帶一個備用氧氣瓶（換瓶不用再跑一趟）", Color.LightBlue);
            return true;
        }
    }
}
