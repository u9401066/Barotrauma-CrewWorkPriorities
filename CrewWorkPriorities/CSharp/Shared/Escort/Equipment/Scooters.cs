using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Underwater scooters on CWP's own routes (after the charge behind rock, home along the way out): vanilla only uses
    /// one within its own go-to.
    /// </summary>
    internal static class Scooters
    {
        internal static Module Register() => new Module("助推器")
        {
            Reset = Reset,
            Patches = p => p.Patch(typeof(AIObjectiveGoTo), nameof(AIObjectiveGoTo.Act), typeof(Scooters), prefix: nameof(GoToPrefix), args: new[] { typeof(float) })
        };

        /// <summary>Shorter legs aren't worth taking it out.</summary>
        private const float MinDistance = 600f;

        /// <summary>After a fight the next one often follows: the gun stays in hand this long.</summary>
        private const double AfterFight = 6.0;
        /// <summary>Around a hatch there is no room for one (it pushes the bot into the hull).</summary>
        private const float HatchRange = 500f;
        private static readonly Dictionary<Character, double> lastFight = new Dictionary<Character, double>();
        private static int kept;
        /// <summary>Tests only: off, as vanilla.</summary>
        internal static bool Gate = true;

        public static void Reset()
        {
            lastFight.Clear();
            kept = 0;
        }

        internal static string Summary() => $"助推器：該用槍或在艙口時沒拿出來 {kept} 次";

        /// <summary>Why the bot shouldn't have a scooter out now; null: fine.</summary>
        private static string WhyNot(Character bot, HumanAIController ai)
        {
            if (!Gate) { return null; }
            // Towing someone who is down: speed is what counts (2.20.4: one hand holds, the scooter pulls, as a player would).
            if (bot.SelectedCharacter is { IsIncapacitated: true }) { return null; }
            double now = Timing.TotalTime;
            if (ai.ObjectiveManager.Objectives.Any(o => o is AIObjectiveCombat { Abandon: false } combat && combat.Enemy != null && !combat.Enemy.IsDead))
            {
                lastFight[bot] = now;
                return "戰鬥中";
            }
            if (lastFight.TryGetValue(bot, out double at) && now - at < AfterFight) { return "剛打完"; }
            if (bot.CurrentHull != null) { return "在艙內"; }
            foreach (var door in Door.DoorList)
            {
                if (door?.Item != null && !door.Item.Removed && Doorways.IsWayOut(door) && WorldState.IsCrewSub(door.Item.Submarine) &&
                    Vector2.DistanceSquared(door.Item.WorldPosition, bot.WorldPosition) < HatchRange * HatchRange) { return "在艙口旁邊"; }
            }
            return null;
        }

        /// <summary>
        /// AIObjectiveGoTo.Act prefix. Vanilla takes a scooter out on the way to anything more than 5 m off, also to the
        /// enemy it's shooting at: combat put the gun back into its hands the next frame, the go-to took it away again,
        /// several times a second, and aiming started over each time.
        /// </summary>
        public static void GoToPrefix(AIObjectiveGoTo __instance, ref bool ___useScooter, ref float ___checkScooterTimer)
        {
            try
            {
                var bot = __instance.character;
                if (bot == null || !bot.AnimController.InWater || !Config.Enabled || !Config.IsAuthority || !Config.IsManagedBot(bot) ||
                    bot.AIController is not HumanAIController ai) { return; }
                var held = bot.HeldItems.FirstOrDefault(i => i != null && i.HasTag(Tags.Scooter));
                // Only when vanilla is about to look again (about twice a second), or it's out already.
                if (held == null && ___checkScooterTimer > 0f && !___useScooter) { return; }
                if (WhyNot(bot, ai) is not string why)  { return; }
                if (held == null && !___useScooter) { kept++; }
                ___useScooter = false;
                ___checkScooterTimer = 0.5f;
                // In a fight the gun takes its place anyway.
                if (held != null && why != "戰鬥中" && !bot.TryPutItemInAnySlot(held)) { Pockets.TryPack(bot, held); }
            }
            catch (Exception e) { ModLog.Error("Scooters.GoTo", e); }
        }

        /// <summary>Caught up with someone who has none in hand: back into its slot (vanilla keeps it out).</summary>
        internal static void PutAway(Character bot, Character charge)
        {
            var held = bot.HeldItems.FirstOrDefault(i => i != null && i.HasTag(Tags.Scooter));
            if (held == null || charge.HeldItems.Any(i => i != null && i.HasTag(Tags.Scooter))) { return; }
            if (!bot.TryPutItemInAnySlot(held)) { Pockets.TryPack(bot, held); }
        }

        internal static bool Charged(Item scooter) =>
            scooter != null && !scooter.Removed && scooter.Condition > 0f && scooter.ContainedItems.Any(b => b.Condition > 1f);

        /// <summary>
        /// Drives towards <paramref name="goal"/> if the bot has a running scooter and its hands free for it; it goes back
        /// into its slot close to the goal. The caller still steers (the scooter pushes where the bot aims).
        /// </summary>
        internal static void Drive(Character bot, Vector2 goal, float remaining)
        {
            if (bot?.Inventory == null || !bot.AnimController.InWater || bot.AIController is not HumanAIController ai) { return; }
            var held = bot.HeldItems.FirstOrDefault(i => i != null && i.HasTag(Tags.Scooter));
            if (remaining < MinDistance * 0.5f || WhyNot(bot, ai) != null)
            {
                if (held != null) { bot.TryPutItemInAnySlot(held); }
                return;
            }
            if (held == null)
            {
                if (remaining < MinDistance || bot.HeldItems.Any(i => i != null && Haul.HandsOnly(i))) { return; }
                var scooter = bot.Inventory.FindItem(i => i.HasTag(Tags.Scooter) && Charged(i), recursive: true);
                if (scooter == null || !ai.TakeItem(scooter, bot.Inventory, equip: true, wear: false, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: true)) { return; }
                held = bot.HeldItems.FirstOrDefault(i => i != null && i.HasTag(Tags.Scooter));
            }
            if (!Charged(held))
            {
                if (held != null) { bot.TryPutItemInAnySlot(held); }
                return;
            }
            bot.CursorPosition = goal;
            if (bot.Submarine != null) { bot.CursorPosition -= bot.Submarine.Position; }
            bot.SetInput(InputType.Aim, hit: false, held: true);
            bot.SetInput(InputType.Shoot, hit: false, held: true);
        }
    }
}
