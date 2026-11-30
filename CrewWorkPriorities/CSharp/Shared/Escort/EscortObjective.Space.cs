using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Room for what's gathered (a helper leaves behind what it doesn't need out there), staying out of the charge's line
    /// of fire, and saying why it isn't mining.
    /// </summary>
    internal sealed partial class AIObjectiveEscort
    {
        // ---------------------------------------------------------------- room

        private const double SpaceInterval = 10.0;
        private double nextSpaceCheck;
        /// <summary>What this bot put away to make room: not restocked until the order is over.</summary>
        private readonly HashSet<Item> leftBehind = new HashSet<Item>();

        /// <summary>The restock would bring back what it just put away to make room.</summary>
        internal bool LeftBehind(CarryEntry entry) => leftBehind.Any(entry.Matches);

        /// <summary>Backpack and bag slots still free.</summary>
        private int FreePlaces() => OutsideLoad.FreePlaces(character);

        /// <summary>
        /// The kit is complete: a helper who is to gather sets out with at least <see cref="Escort.Settings.FreeSlots"/>
        /// free places. What it doesn't need out there goes back to the cabinets first (the unload chore, one by one).
        /// </summary>
        private bool MakeSpace(double now)
        {
            if (Role != EscortRole.Assist || !Escort.Settings.Collect || Escort.Settings.FreeSlots <= 0 || now < nextSpaceCheck) { return false; }
            nextSpaceCheck = now + SpaceInterval;
            // The unload chore only runs in peace.
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active) { return false; }
            int free = FreePlaces();
            int missing = Escort.Settings.FreeSlots - free;
            if (missing <= 0) { return false; }
            var items = OutsideLoad.NotNeeded(character, i => IsKit(i) || haul.Contains(i), Charge).Take(missing).ToList();
            if (items.Count == 0)
            {
                if (Note("nospace", now, 300.0)) { Escort.Log(character, $"空位只有 {free} 格（想留 {Escort.Settings.FreeSlots} 格），身上沒有別的東西可以先收起來"); }
                return false;
            }
            foreach (var item in items)
            {
                haul.Add(item);
                leftBehind.Add(item);
            }
            Escort.Log(character, $"出艙前留空位（現在 {free} 格，要 {Escort.Settings.FreeSlots} 格）：先把 {string.Join("、", items.Select(i => i.Name).Distinct())} 收回櫃子，陪同結束後會補上");
            return true;
        }

        // ---------------------------------------------------------------- line of fire

        /// <summary>Half the width of the charge's line of fire that has to stay free, and how far it counts.</summary>
        private const float LaneHalf = 120f;
        private const float LaneLength = 900f;
        private const float ToolLane = 500f;
        /// <summary>Once moving aside: until this far off the line (no dithering at its edge).</summary>
        private const float LaneClear = 170f;
        private bool steppingAside;

        /// <summary>
        /// The charge is aiming or using a tool or weapon (a plasma cutter in hand counts as aimed): the line from them
        /// toward the cursor, and how far it's dangerous.
        /// </summary>
        internal static bool LineOfFire(Character charge, out Vector2 direction, out float length)
        {
            direction = Vector2.Zero;
            length = 0f;
            if (charge == null || charge.Removed || charge.IsDead || charge.IsIncapacitated) { return false; }
            bool cutter = false, weapon = false;
            foreach (var item in charge.HeldItems)
            {
                if (item == null) { continue; }
                if (item.HasTag(CuttingEquipment)) { cutter = true; }
                else if (Weapons.IsWeapon(item) || item.GetComponent<RepairTool>() != null) { weapon = true; }
            }
            if (!cutter && !(weapon && (charge.IsKeyDown(InputType.Aim) || charge.IsKeyDown(InputType.Shoot)))) { return false; }
            direction = charge.CursorWorldPosition - charge.WorldPosition;
            if (direction.LengthSquared() < 100f) { return false; }
            direction.Normalize();
            length = cutter && !weapon ? ToolLane : LaneLength;
            return true;
        }

        /// <summary>Between the charge and what it's cutting or shooting at: out of the way first, sideways and a little back.</summary>
        private bool StepAside(float deltaTime)
        {
            var charge = Charge;
            if (!Escort.Settings.KeepClear || job is Job.Treat or Job.Drag or Job.GiveAir or Job.Suit or Job.Kit or Job.Unload || character.IsClimbing ||
                !LineOfFire(charge, out Vector2 direction, out float length))
            {
                steppingAside = false;
                return false;
            }
            Vector2 offset = character.WorldPosition - charge.WorldPosition;
            float along = Vector2.Dot(offset, direction);
            Vector2 side = offset - direction * along;
            float off = side.Length();
            bool inLane = along > -40f && along < length && off < (steppingAside ? LaneClear : LaneHalf);
            if (!inLane)
            {
                steppingAside = false;
                return false;
            }
            // Right on the line: either side will do, the same one every time.
            Vector2 away = off > 5f ? side / off : new Vector2(-direction.Y, direction.X) * (character.ID % 2 == 0 ? 1f : -1f);
            bool water = character.AnimController.InWater;
            Vector2 steer = away - direction * 0.6f;
            if (!water)
            {
                // On foot there is only left and right: behind the charge.
                if (Math.Abs(direction.X) < 0.3f) { return false; }
                steer = new Vector2(-Math.Sign(direction.X), 0f);
            }
            if (!steppingAside && Note("aside", Timing.TotalTime, 60.0)) { Escort.Log(character, $"擋在 {charge.Name} 前面（{along / 100f:0.#} 公尺）→ 讓開"); }
            steppingAside = true;
            SteeringManager.Reset();
            SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(steer));
            if (water) { SteeringManager.SteeringAvoid(deltaTime, 2f, 0.5f); }
            return true;
        }

        /// <summary>A mineral in the charge's line of fire, or right next to what they are cutting: theirs.</summary>
        private bool ChargesMineral(Item item)
        {
            var charge = Charge;
            if (!LineOfFire(charge, out Vector2 direction, out float length)) { return false; }
            Vector2 offset = item.WorldPosition - charge.WorldPosition;
            float along = Vector2.Dot(offset, direction);
            return along > 0f && along < length && (offset - direction * along).LengthSquared() < LaneClear * LaneClear;
        }

        // ---------------------------------------------------------------- why not mining

        private const double NoMiningInterval = 5.0;
        private double nextNoMining;

        /// <summary>Nothing picked although the charge is at the site: says why (once in a while), it used to just do nothing.</summary>
        private void ExplainNoMining(double now)
        {
            if (!Escort.Settings.Mine || !Escort.Settings.Collect || now < nextNoMining) { return; }
            nextNoMining = now + NoMiningInterval;
            // What it's about, without the numbers: the same reason isn't said again because a count changed.
            string kind = "blocked", why, say = null;
            if (Cutter(ready: false) is not RepairTool tool) { kind = "cutter"; why = "身上沒有切割器（植物還是可以徒手採）"; say = "我沒有切割器，礦沒辦法幫忙採，植物我可以徒手採。"; }
            else if (Cutter(ready: true) == null) { kind = "fuel"; why = Cutters.NotReady(tool.Item); say = $"我的{tool.Item.Name}沒有{Cutters.FuelName(tool.Item)}了，沒辦法採礦。"; }
            else
            {
                var near = Escort.MineralsNear(Charge, Escort.Settings.CollectRange).ToList();
                if (near.Count == 0) { kind = "none"; why = $"{Escort.Settings.CollectRange / 100f:0} 公尺內沒有礦"; }
                else if (near.All(i => !Pockets.HasRoomFor(character, i)))
                {
                    kind = "full";
                    why = $"背包滿了（附近有 {near.Count} 個礦）";
                    say = $"背包滿了，旁邊的礦我裝不下了。要我搬回船上，請用「採礦」指令。";
                }
                else
                {
                    int cooling = near.Count(i => itemCooldown.TryGetValue(i, out double until) && now < until);
                    int claimed = near.Count(i => Escort.ClaimedByOther(i, character));
                    int theirs = near.Count(ChargesMineral);
                    int hidden = near.Count(i => !Visible(i));
                    why = $"附近 {near.Count} 個礦都不能採（被擋住看不到 {hidden}、在 {Charge.Name} 前面 {theirs}、別人在採 {claimed}、剛剛採不動 {cooling}）";
                }
            }
            if (!Note($"nomine{kind}", now, 120.0)) { return; }
            Escort.Log(character, $"現在不採礦：{why}");
            if (say != null) { Speech.Say(character, Talk.Report, Topic.Escort, $"{Charge.DisplayName}，{say}", $"cwpnomine{character.ID}", 90f); }
        }
    }

    /// <summary>What a bot carries that it has no use for out in the water.</summary>
    internal static class OutsideLoad
    {
        internal static int FreePlaces(Character character) =>
            character.Inventory is CharacterInventory inv ? Pockets.FreeAnySlots(inv) + Pockets.FreeBagSlots(character) : 0;

        /// <summary>
        /// In the order they go: a scooter that won't be used, stray things, spare tanks beyond the first, then its work
        /// tools and supplies. Kept: the kit (<paramref name="keep"/>), diving gear, the weapon with its ammo, the
        /// cutter, medicine, lights, what a player handed over and what's loaded in something else.
        /// </summary>
        internal static IEnumerable<Item> NotNeeded(Character character, Func<Item, bool> keep, Character charge)
        {
            if (character.Inventory is not CharacterInventory inv) { return Enumerable.Empty<Item>(); }
            var loose = new List<Item>();
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any) { loose.AddRange(inv.GetItemsAt(i)); }
            }
            foreach (var bag in Pockets.Bags(character, inv)) { loose.AddRange(bag.Inventory.AllItems); }
            var bags = Pockets.Bags(character, inv).Select(b => b.Item).ToHashSet();
            var kept = Tidy.KeptFor(character);
            var weapons = inv.FindAllItems(Weapons.IsWeapon, recursive: true).Select(i => Weapons.Get(i)).Where(w => w != null).ToList();
            var spare = inv.FindAllItems(i => i.HasTag(Tags.OxygenSource) && (i.Container == null || bags.Contains(i.Container)), recursive: true)
                .OrderByDescending(i => i.ConditionPercentage).FirstOrDefault();
            bool scooterUsed = UsesScooter(charge);

            int Rank(Item item)
            {
                if (item == null || item.Removed || bags.Contains(item) || Tidy.IsGiven(item, character) || Armory.IsIssued(item)) { return -1; }
                if (item.HasTag(Tags.Scooter)) { return scooterUsed && Scooters.Charged(item) ? -1 : 0; }
                if (item.HasTag(Tags.OxygenSource)) { return item == spare ? -1 : 2; }
                if (keep(item) || DivingGear.IsDivingGear(item) || Weapons.IsWeapon(item) || weapons.Any(w => Weapons.IsUsableAmmoFor(item, w))) { return -1; }
                if (ItemCatalog.Of(item)?.IsMedicine == true || item.GetComponent<LightComponent>() != null || item.HasTag("cuttingequipment".ToIdentifier())) { return -1; }
                if (item.GetComponent<IdCard>() != null || Escort.IsMineral(item)) { return -1; }
                return kept.Contains(item) ? 3 : 1;
            }
            return loose.Distinct().Select(i => (Item: i, Rank: Rank(i))).Where(x => x.Rank >= 0)
                .OrderBy(x => x.Rank).ThenBy(x => x.Item.AllowedSlots.Contains(InvSlotType.Any) ? 1 : 0).Select(x => x.Item).ToList();
        }

        /// <summary>Worth taking a scooter along: the one to keep up with has one that runs.</summary>
        internal static bool UsesScooter(Character charge) =>
            charge?.Inventory?.FindItem(i => i.HasTag(Tags.Scooter) && Scooters.Charged(i), recursive: true) != null;
    }

    /// <summary>
    /// Underwater scooters on CWP's own routes (after the charge behind rock, home along the way out): vanilla only uses
    /// one within its own go-to.
    /// </summary>
    internal static class Scooters
    {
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
            catch (Exception e) { Patches.Log("Scooters.GoTo", e); }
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
