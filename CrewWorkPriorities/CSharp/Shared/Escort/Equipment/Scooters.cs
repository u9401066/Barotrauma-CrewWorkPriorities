using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Underwater scooters: one decision per bot (<see cref="Want"/>), whoever asks. Vanilla's go-to took one out over 5 m
    /// and put it away under it every half second, CWP's own routes (<see cref="Drive"/>) used 6 m and 3 m, the escort's
    /// follow put it away on arrival: at each hand-over between them the scooter flipped (13 times in one trip, 9 of them
    /// within a second), and every time the guard's gun went into its slot. Now all of them ask the same rule with
    /// hysteresis and a minimum hold, and vanilla's go-to never decides on its own for a managed bot.
    /// </summary>
    internal static partial class Scooters
    {
        internal static Module Register() => new Module("助推器")
        {
            Reset = Reset,
            // 2.22.2 M4: the scooter choice runs inside Travel.GoToActPrefix (the one AIObjectiveGoTo.Act prefix), after the site steering.
        };

        /// <summary>After a fight the next one often follows: the gun stays in hand this long.</summary>
        private const double AfterFight = 6.0;
        /// <summary>Around a hatch there is no room for one (it pushes the bot into the hull).</summary>
        private const float HatchRange = 500f;
        /// <summary>How often the rule is asked for one bot (vanilla looked twice a second too).</summary>
        private const double LookInterval = 0.5;
        private static readonly Dictionary<Character, double> lastFight = new Dictionary<Character, double>();
        private static int kept;
        /// <summary>Tests only: off, as vanilla.</summary>
        internal static bool Gate = true;

        /// <summary>Forgets the round's fights, hands and recorded changes.</summary>
        public static void Reset()
        {
            lastFight.Clear();
            hands.Clear();
            flips.Clear();
            kept = quick = 0;
        }

        /// <summary>For cwp_status.</summary>
        internal static string Summary() => $"助推器：該用槍或在艙口時沒拿出來 {kept} 次｜拿出又收起不到 2 秒 {quick} 次";

        /// <summary>
        /// The rule (pure): veto aside, a scooter that changed hands less than <paramref name="hold"/> seconds ago stays as
        /// it is; one in hand goes away only under <paramref name="off"/>; one in the slot comes out over
        /// <paramref name="on"/> (or, mimicking a charge who has one out, over <paramref name="off"/>), and not within
        /// <paramref name="hatch"/> seconds of coming out of a room.
        /// </summary>
        internal static bool Want(bool held, float distance, double sinceChange, double sinceInside, bool mimic, float on, float off, double hold, double hatch)
        {
            if (sinceChange < hold) { return held; }
            if (held) { return distance > off; }
            return (distance > on || (mimic && distance > off)) && sinceInside >= hatch;
        }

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
                return Fighting;
            }
            if (lastFight.TryGetValue(bot, out double at) && now - at < AfterFight) { return "剛打完"; }
            if (bot.CurrentHull != null) { return "在艙內"; }
            foreach (var door in Door.DoorList)
            {
                if (door?.Item != null && !door.Item.Removed && Doorways.IsWayOut(door) && HomeScope.IsHome(door.Item.Submarine) &&
                    Vector2.DistanceSquared(door.Item.WorldPosition, bot.WorldPosition) < HatchRange * HatchRange) { return "在艙口旁邊"; }
            }
            return null;
        }

        private const string Fighting = "戰鬥中";

        /// <summary>The bot's decision now: out or in, by <see cref="Want"/> with the settings; a veto (fight, hull, home hatch) always says in.</summary>
        private static bool Decide(Character bot, HumanAIController ai, Item held, float distance, bool mimic, out string veto)
        {
            var hand = Track(bot, held);
            veto = WhyNot(bot, ai);
            if (veto != null) { return false; }
            double now = Timing.TotalTime;
            return Want(held != null, distance, now - hand.Changed, now - hand.Inside, mimic,
                Escort.Settings.ScooterOn, Escort.Settings.ScooterOff, Escort.Settings.ScooterHold, Escort.Settings.ScooterHatch);
        }

        private static Item Held(Character bot) => bot.HeldItems.FirstOrDefault(i => i != null && i.HasTag(Tags.Scooter));

        /// <summary>
        /// AIObjectiveGoTo.Act prefix: the go-to of a managed bot in the water asks <see cref="Decide"/> instead of vanilla's
        /// own check (its timer is kept above zero so it never looks itself). Vanilla also took one out on the way to the
        /// enemy it was shooting at: combat put the gun back the next frame, the go-to took it away again.
        /// 2.22.2 M4: called by Travel.GoToActPrefix.
        /// </summary>
        internal static void GoToPrefix(AIObjectiveGoTo __instance, ref bool ___useScooter, ref float ___checkScooterTimer)
        {
            try
            {
                var bot = __instance.character;
                if (bot == null || !Config.Enabled || !Config.IsAuthority || !Config.IsManagedBot(bot) || bot.AIController is not HumanAIController ai) { return; }
                double now = Timing.TotalTime;
                if (bot.CurrentHull != null) { Hand(bot).Inside = now; }
                if (!bot.AnimController.InWater) { return; }
                var held = Held(bot);
                var hand = Track(bot, held);
                // Vanilla never looks by itself: between two looks of ours it keeps what was decided.
                ___checkScooterTimer = Math.Max(___checkScooterTimer, 0.1f);
                if (held == null) { ___useScooter = false; }
                // R20 instance: one bot's scooter hand
                if (now < hand.NextLook) { return; }
                hand.NextLook = now + LookInterval;
                var target = __instance.Target;
                if (target == null) { return; }
                float distance = Vector2.Distance(bot.WorldPosition, target.WorldPosition);
                bool mimic = __instance.Mimic && target is Character lead && lead.HeldItems.Any(i => i != null && i.HasTag(Tags.Scooter));
                if (!Decide(bot, ai, held, distance, mimic, out string veto))
                {
                    ___useScooter = false;
                    if (veto != null && held == null && distance > Escort.Settings.ScooterOn && bot.Inventory?.FindItem(i => i.HasTag(Tags.Scooter), recursive: true) != null) { kept++; }
                    // In a fight the gun takes its place anyway.
                    if (held != null && veto != Fighting) { Stow(bot, held, veto); }
                    return;
                }
                if (held == null && !bot.HeldItems.Any(i => i != null && Haul.HandsOnly(i))) { held = TakeOut(bot, ai); }
                if (held != null && !Charged(held))
                {
                    // Flat: no use holding it (vanilla swapped in a battery from the pockets; the tidy and recharge do that here).
                    Stow(bot, held, "沒電");
                    held = null;
                }
                ___useScooter = held != null;
            }
            catch (Exception e) { ModLog.Error("Scooters.GoTo", e); }
        }

        /// <summary>Caught up with the charge: back into its slot unless the rule keeps it out (the charge has one out, or it only just came out).</summary>
        internal static void PutAway(Character bot, Character charge)
        {
            var held = Held(bot);
            if (held == null || bot.AIController is not HumanAIController ai) { return; }
            bool mimic = charge.HeldItems.Any(i => i != null && i.HasTag(Tags.Scooter));
            if (Decide(bot, ai, held, Vector2.Distance(bot.WorldPosition, charge.WorldPosition), mimic, out string veto) || veto == Fighting) { return; }
            Stow(bot, held, veto);
        }

        /// <summary>A scooter that runs: not broken, with a battery that has charge.</summary>
        internal static bool Charged(Item scooter) =>
            scooter != null && !scooter.Removed && scooter.Condition > 0f && scooter.ContainedItems.Any(b => b.Condition > 1f);

        /// <summary>
        /// Drives towards <paramref name="goal"/> if the rule wants the scooter out (<paramref name="remaining"/>: how far the
        /// one followed still is) and the bot has a running one; otherwise it goes into its slot when the rule says so. The
        /// caller still steers (the scooter pushes where the bot aims).
        /// </summary>
        internal static void Drive(Character bot, Vector2 goal, float remaining)
        {
            if (bot?.Inventory == null || !bot.AnimController.InWater || bot.AIController is not HumanAIController ai) { return; }
            var held = Held(bot);
            if (!Decide(bot, ai, held, remaining, mimic: false, out string veto))
            {
                if (held != null && veto != Fighting) { Stow(bot, held, veto); }
                return;
            }
            if (held == null)
            {
                if (bot.HeldItems.Any(i => i != null && Haul.HandsOnly(i))) { return; }
                held = TakeOut(bot, ai);
                if (held == null) { return; }
            }
            if (!Charged(held))
            {
                Stow(bot, held, "沒電");
                return;
            }
            bot.CursorPosition = goal;
            if (bot.Submarine != null) { bot.CursorPosition -= bot.Submarine.Position; }
            bot.SetInput(InputType.Aim, hit: false, held: true);
            bot.SetInput(InputType.Shoot, hit: false, held: true);
        }

        /// <summary>A charged scooter from its pockets into its hands (vanilla's take, which puts what is held into a slot); null if none.</summary>
        private static Item TakeOut(Character bot, HumanAIController ai)
        {
            var scooter = bot.Inventory?.FindItem(i => i.HasTag(Tags.Scooter) && Charged(i), recursive: true) ?? Recharged(bot);
            if (scooter == null || !ai.TakeItem(scooter, bot.Inventory, equip: true, wear: false, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: true)) { return null; }
            var held = Held(bot);
            if (held != null) { Changed(bot, true, null); }
            return held;
        }

        /// <summary>
        /// A carried scooter with a flat battery and a charged one in the pockets: the spent one out, the charged one in (what
        /// vanilla's go-to did before taking it out). Null if there is no such pair.
        /// </summary>
        private static Item Recharged(Character bot)
        {
            var scooter = bot.Inventory?.FindItem(i => i.HasTag(Tags.Scooter) && i.Condition > 0f, recursive: true);
            if (scooter == null) { return null; }
            // Loose in its slots only, as vanilla: not the one in its torch or scanner.
            var battery = bot.Inventory.AllItems.Where(i => i.HasTag(Tags.MobileBattery) && i.Condition > 1f).OrderByDescending(i => i.Condition).FirstOrDefault();
            if (battery == null) { return null; }
            foreach (var spent in scooter.ContainedItems.ToList()) { bot.Inventory.TryPutItem(spent, bot, CharacterInventory.AnySlot); }
            return ItemLedger.Combine(scooter, battery, bot, "推進器換電池") && Charged(scooter) ? scooter : null;
        }

        /// <summary>Into a slot or a bag. <paramref name="veto"/>: the reason it had to go at once (a hull, a hatch, a fight), null if the rule said so.</summary>
        private static void Stow(Character bot, Item held, string veto)
        {
            if (!bot.TryPutItemInAnySlot(held)) { Pockets.TryPack(bot, held); }
            if (Held(bot) == null) { Changed(bot, false, veto); }
        }
    }
}
