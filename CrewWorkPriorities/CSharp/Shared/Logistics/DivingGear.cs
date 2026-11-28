using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Diving gear for managed bots on our own sub: suit up when water comes in, swap the tank before it runs dry,
    /// keep the gear on between wet rooms and put it away (never drop it) once it isn't needed any more.
    /// </summary>
    internal static class DivingGear
    {
        private const double DiveRetryInterval = 30.0;
        private const float TankSwapCondition = 25f;
        /// <summary>Tanks at or above this count as full enough to swap in or carry as a spare.</summary>
        private const float TankFullCondition = 50f;
        /// <summary>Swap once the worn tank would run dry within this many seconds at the current use rate.</summary>
        private const float TankSwapSeconds = 60f;
        private const double SpareRetryInterval = 60.0;
        /// <summary>Gear stays on this long after it was last needed, so it isn't taken off between two wet rooms.</summary>
        private const double KeepTime = 30.0;
        private static readonly Identifier MobileContainer = "mobilecontainer".ToIdentifier();
        private static readonly Identifier[] DivingTags = new[] { "diving", "deepdiving", "lightdiving" }.Select(s => s.ToIdentifier()).ToArray();

        private sealed class DiveState
        {
            public AIObjective Dive;
            public bool DiveSuit;
            /// <summary>No diving suit could be reached during this flood: settle for a mask.</summary>
            public bool SuitUnavailable;
            public double NextDive;
            public double NextTank;
            public double NextSpare;
            /// <summary>Last sampled worn tank level (-1: none) and its drain in % per second.</summary>
            public float TankLevel = -1f;
            public double TankTime;
            public float TankRate;
            /// <summary>Last time the worn gear was needed (water, bad air, a task that wants it on).</summary>
            public double LastNeeded = double.NegativeInfinity;
            /// <summary>Already said the gear waits for a quiet moment to be put away.</summary>
            public bool StowNoted;
            /// <summary>The trip putting an unneeded suit away, and when to look again after none could be found.</summary>
            public AIObjective Stow;
            public ItemContainer StowContainer;
            /// <summary>Why the suit is still on (for the dev harness).</summary>
            public string StowReason;
            public double NextStow;
            public int StowFailures;
        }

        /// <summary>
        /// Putting an unneeded suit away: above the turret watch (50), the helm (52) and ammo runs (53), which kept the
        /// watch gunner and the helmsman suited for the rest of the trip after a fight (the tank draining all the while),
        /// below fixing leaks and emergencies. Only in peace, so it is a short trip that rarely interrupts anything.
        /// </summary>
        private const float StowPriority = 54f;
        private const double StowRetryInterval = 30.0;

        /// <summary>
        /// Orders that want the gear on even between their steps: preparing for an expedition (vanilla keeps it on while
        /// the order stands), escorting the player out, following someone, waiting where told.
        /// </summary>
        internal static bool OrderKeepsGear(AIObjectiveManager manager) =>
            manager.CurrentOrders.Any(o => o.Objective is AIObjective objective &&
                (objective is AIObjectiveEscort || objective is AIObjectivePrepare || objective.KeepDivingGearOnAlsoWhenInactive || objective.KeepDivingGearOn ||
                 (objective is AIObjectiveGoTo goTo && (goTo.Mimic || goTo.IsFollowOrder || goTo.IsWaitOrder))));

        /// <summary>
        /// Takes the diving suit off once nothing needs it: an expedition order called off ("算了"), back aboard after a
        /// dive, the flood over. Vanilla only takes it off at a moment when no item is being moved, and tidying and
        /// reshelving keep one going most of the time, so a bot kept the suit on aboard and breathed its tanks dry
        /// ("this is my last oxygen tank") for minutes. Here a managed trip puts it into a suit locker (zoned storage picks
        /// the nearest one) as soon as nothing above <see cref="StowPriority"/> is due; the mask vanilla pockets itself.
        /// </summary>
        /// <summary>No locker with room, or the trip failed: 30 s, 1, 2, 4, then 8 minutes before trying again.</summary>
        private static void StowFailed(DiveState state, double now)
        {
            state.NextStow = now + StowRetryInterval * (1 << Math.Min(state.StowFailures, 4));
            state.StowFailures++;
        }

        /// <summary>Dev harness only: vanilla's own unequip is held back for this bot, as CWP's chores do in play.</summary>
        internal static Character TestBlockVanilla;

        internal static string StowReason(Character character) => states.TryGetValue(character, out var state) ? state.StowReason : null;

        internal static bool TryStowSuit(AIObjectiveManager manager, Character character, double now)
        {
            bool result = StowSuit(manager, character, now, out string reason);
            if (states.TryGetValue(character, out var s)) { s.StowReason = reason; }
            return result;
        }

        private static bool StowSuit(AIObjectiveManager manager, Character character, double now, out string reason)
        {
            reason = "沒穿";
            if (character.Inventory == null || character.CurrentHull == null || character.AIController is not HumanAIController ai) { reason = "不在船艙"; return false; }
            var state = Get(character);
            var suit = character.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
            if (state.Stow != null)
            {
                if (manager.Objectives.Contains(state.Stow))
                {
                    // Water coming in (or a dive) after all: keep it on. Not just for being in a wet room: the airlock
                    // is one, and that's where the suit lockers usually are.
                    bool cancel = suit != null && Endangered(ai, character);
                    // The locker filled up meanwhile: vanilla's move would leave the suit at its feet.
                    if (!cancel && suit != null && state.StowContainer?.Inventory != null && !state.StowContainer.Inventory.CanBePut(suit)) { cancel = true; }
                    if (cancel)
                    {
                        manager.Objectives.Remove(state.Stow);
                        state.Stow = null;
                        StowFailed(state, now);
                        reason = "取消（危險或櫃子滿了）";
                        return false;
                    }
                    reason = "收納中";
                    return true;
                }
                if (suit != null && character.HasEquippedItem(suit)) { StowFailed(state, now); }
                else
                {
                    state.StowFailures = 0;
                    DebugConsole.NewMessage($"[CWP] {character.Name}：潛水裝收好了", Color.LightGreen);
                }
                state.Stow = null;
            }
            if (suit == null) { reason = "沒穿"; return false; }
            if (suit.HasTag(Tags.DivingGearWearableIndoors) || !suit.IsInteractable(character)) { reason = "室內可穿"; return false; }
            if (now < state.NextStow) { reason = $"退避中（{state.NextStow - now:0} 秒）"; return false; }
            if (character.IsLowInOxygen || !TaskSpawner.OnOwnSub(character) || OutsideRescue.IsRescuer(character)) { reason = "缺氧/不在自己船/救援中"; return false; }
            if (NeedsGear(ai, character))
            {
                state.LastNeeded = now;
                reason = "需要潛水裝（進水/濕房間/缺氧/工作要穿）";
                return false;
            }
            if (now - state.LastNeeded < KeepTime) { reason = $"剛用過（{KeepTime - (now - state.LastNeeded):0} 秒後）"; return false; }
            // Mid-fight a breach can come any moment: off once it is over.
            if (WorldState.InCombat || WorldState.Boarded) { reason = "戰鬥中（隨時可能進水）先穿著"; return false; }
            if (OrderKeepsGear(manager)) { reason = "有出艙/陪同/跟隨/等待命令"; return false; }
            // Only what it is doing now: find safety and fix leaks sit in every bot's list all the time (priority 0) and
            // both say they keep diving gear on, so looking at the whole list kept every suit on for good (seen in a test).
            var doing = manager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).FirstOrDefault(o => o.KeepDivingGearOn || o is AIObjectiveFindDivingGear);
            if (doing != null || manager.Objectives.Any(o => o is AIObjectiveFindDivingGear && o.Priority > 0))
            {
                reason = $"工作要穿：{doing?.Identifier.Value ?? "find diving gear"}";
                return false;
            }
            Item locker = null;
            int index = 0;
            bool done = false;
            // Zoned storage answers at once; vanilla's own search (no zone map yet) goes 100 containers a call.
            for (int i = 0; i < 64 && !done; i++) { done = HumanAIController.FindSuitableContainer(character, suit, ai.IgnoredItems, ref index, out locker); }
            if (locker?.GetComponent<ItemContainer>() is not ItemContainer container)
            {
                if (state.StowFailures == 0) { DebugConsole.NewMessage($"[CWP] {character.Name}：用不到 {suit.Name} 了，但潛水衣櫃都滿了或打不開，先穿著（稍後再試）", Color.Orange); }
                StowFailed(state, now);
                reason = "沒有空的潛水衣櫃";
                return false;
            }
            var move = new AIObjectiveMoveItem(character, suit, manager, null, container)
            {
                // Can't put it in: keep wearing it rather than leave it on the floor.
                DropIfFails = false,
                Equip = false
            };
            // What came off for the suit (body armour in the same slot) goes back on, as vanilla does after its own stow.
            move.Completed += ai.ReequipUnequipped;
            move.Abandoned += ai.ReequipUnequipped;
            state.Stow = move;
            state.StowContainer = container;
            Managed.Add(manager, move, new ManagedInfo(GearKind.Stow, $"收{suit.Name}", StowPriority, Cond.None));
            DebugConsole.NewMessage($"[CWP] {character.Name}：已經用不到 {suit.Name}（沒有出艙命令、沒進水），收回 {locker.Name} @ {locker.CurrentHull?.DisplayName?.Value}", Color.LightBlue);
            Speech.Say(character, Talk.Chatter, Topic.Diving, $"用不到潛水衣了，我先收回{locker.Name}。", "cwpstowsuit", 120f);
            reason = "開始收納";
            return true;
        }

        private static readonly Dictionary<Character, DiveState> states = new Dictionary<Character, DiveState>();

        private const double RationInterval = 2.0;
        private const double RationNoteInterval = 60.0;
        private static readonly Identifier MechanicalSkill = "mechanical".ToIdentifier();
        /// <summary>Bots told to settle for a mask this flood: fewer free suits aboard than bots without one.</summary>
        private static readonly HashSet<Character> rationed = new HashSet<Character>();
        private static double nextRation;
        private static double lastRationNote = double.NegativeInfinity;
        private static string rationNote;

        public static void Reset()
        {
            states.Clear();
            rationed.Clear();
            nextRation = 0.0;
            lastRationNote = double.NegativeInfinity;
            rationNote = null;
        }

        private static DiveState Get(Character character)
        {
            if (!states.TryGetValue(character, out var state))
            {
                if (states.Count > 256) { states.Clear(); }
                state = new DiveState();
                states[character] = state;
            }
            return state;
        }

        public static bool IsDivingGear(Item item) => item != null && DivingTags.Any(item.HasTag);

        /// <summary>Between full scans: water coming in sends a bot without a suit for one right away.</summary>
        public static void FloodCheck(AIObjectiveManager manager, Character character, double now)
        {
            if (!DamageControl.SuitUp || !TaskSpawner.OnOwnSub(character) || HumanAIController.HasDivingSuit(character)) { return; }
            var state = Get(character);
            if (state.Dive == null) { Ensure(manager, character, state, now); }
        }

        /// <summary>
        /// Flooding: get into a diving suit before the water arrives, and swap the oxygen tank before it runs dry.
        /// Vanilla only looks for gear once the bot's own room is flooding or out of air, often too late (lockers under
        /// water, path cut off), strips it again in the next dry room, and takes the suit off once the tank is empty
        /// instead of fetching a full one. A suit, unlike a mask, also lets the bot keep working in flooded rooms
        /// instead of fleeing them. No reachable suit -> a mask. Returns true while this takes the bot's managed slot.
        /// The tank is swapped at 25%, or below 50% once it would run dry within a minute (slow suits like the slipsuit
        /// need the head start), and a suited bot with nothing else to fetch picks up a spare tank so the swap is instant.
        /// </summary>
        public static bool Ensure(AIObjectiveManager manager, Character character, double now) => Ensure(manager, character, Get(character), now);

        private static bool Ensure(AIObjectiveManager manager, Character character, DiveState state, double now)
        {
            Ration(now);
            bool yielded = rationed.Contains(character);
            if (state.Dive != null)
            {
                bool spare = state.Dive is AIObjectiveGetItem;
                // Someone who needs it more gets the suit: switch the trip to a mask right away.
                bool yieldSuit = yielded && state.DiveSuit;
                if (manager.Objectives.Contains(state.Dive))
                {
                    // The worn tank running out cuts a spare tank trip short: swapping comes first. A spare tank trip
                    // that never got its turn (busier work all along) stops blocking other restocking after a while.
                    bool dropSpare = spare && (TankRunningOut(character, state, now, out _, out _) ||
                        (now >= state.NextSpare && manager.CurrentObjective != state.Dive));
                    if (DamageControl.SuitUp && !dropSpare && !yieldSuit) { return true; }
                    manager.Objectives.Remove(state.Dive);
                }
                else if (state.DiveSuit && !HumanAIController.HasDivingSuit(character)) { state.SuitUnavailable = true; }
                if (spare) { state.NextSpare = Math.Max(state.NextSpare, now + SpareRetryInterval); }
                else
                {
                    if (!HumanAIController.HasDivingGear(character) && !yieldSuit) { state.NextDive = now + DiveRetryInterval; }
                    if (WornDivingGear(character, out float left) != null && left < TankFullCondition) { state.NextTank = now + DiveRetryInterval; }
                }
                state.Dive = null;
            }
            if (!DamageControl.SuitUp)
            {
                state.SuitUnavailable = false;
                state.TankLevel = -1f;
                return false;
            }
            if (!character.NeedsAir) { return false; }
            bool lowTank = TankRunningOut(character, state, now, out Item gear, out float level) && now >= state.NextTank;
            bool needsSuit = !state.SuitUnavailable && !yielded;
            if (!lowTank)
            {
                if (HumanAIController.HasDivingSuit(character)) { return FetchSpareTank(manager, character, state, now); }
                if ((!needsSuit && HumanAIController.HasDivingGear(character)) || now < state.NextDive) { return false; }
            }
            // Vanilla is already on it (the bot's own room is flooding). Its diving gear search only swaps an empty tank.
            if (!lowTank && (manager.Objectives.Any(o => o is AIObjectiveFindDivingGear) ||
                manager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Any(o => o is AIObjectiveFindDivingGear) == true))
            {
                return true;
            }
            // Survival first: whatever the bot was fetching can wait. Boarded, the gun comes first (a few seconds away,
            // and without it the intruders kill as surely as the water), unless the bot is already short of air.
            var current = Managed.Active(manager, out var currentInfo);
            if (current != null && currentInfo.Kind is GearKind.Arm or GearKind.Ammo && WorldState.Boarded && !character.IsLowInOxygen) { return true; }
            if (current != null)
            {
                manager.Objectives.Remove(current);
                TaskSpawner.Forget(character, current);
            }
            if (lowTank)
            {
                var container = gear.GetComponent<ItemContainer>();
                var swap = new AIObjectiveContainItem(character, Tags.OxygenSource, container, manager)
                {
                    ItemCount = 1,
                    ConditionLevel = TankFullCondition,
                    RemoveExistingWhenNecessary = true,
                    RemoveExistingPredicate = i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage < TankFullCondition,
                    AllowToFindDivingGear = false,
                    AllowDangerousPressure = true
                };
                if (container.HasSubContainers) { swap.TargetSlot = container.FindSuitableSubContainerIndex(Tags.OxygenSource); }
                state.Dive = swap;
                state.DiveSuit = false;
                Managed.Add(manager, swap, new ManagedInfo(GearKind.Dive, "換氧氣瓶", Managed.DivePriority, Cond.None));
                string eta = state.TankRate > 0f ? $"，約 {level / state.TankRate:0} 秒後用完" : "";
                string spare = HasSpareTank(character) ? "用身上的備用瓶" : "先去換氧氣瓶";
                DebugConsole.NewMessage($"[CWP] {character.Name}：{gear.Name} 氧氣剩 {level:0}%{eta}，{spare}（不脫裝）", Color.LightBlue);
                Speech.Say(character, Talk.Chatter, Topic.Diving, $"{gear.Name}的氧氣剩 {level:0}%，{spare}。", "cwptank", 60f);
                return true;
            }
            string label = needsSuit ? "潛水衣" : "潛水面罩";
            state.Dive = new AIObjectiveFindDivingGear(character, needsSuit, manager, priorityModifier: 1f);
            state.DiveSuit = needsSuit;
            Managed.Add(manager, state.Dive, new ManagedInfo(GearKind.Dive, label, Managed.DivePriority, Cond.None));
            string why = needsSuit ? "" : yielded ? "（潛水衣不夠，先讓給別人）" : "（拿不到潛水衣）";
            DebugConsole.NewMessage($"[CWP] {character.Name}：{DamageControl.SuitReason}，先去穿{label}{why}", Color.LightBlue);
            Speech.Say(character, Talk.Chatter, Topic.Diving, $"{DamageControl.SuitReason}，我先去穿{label}{why}。", "cwpsuit", 60f);
            return true;
        }

        /// <summary>
        /// Fewer free suits aboard than bots without one during a flood: instead of everyone racing for the lockers
        /// (and whoever is nearest, often the least useful in the water, winning), the suits go to the reactor hand,
        /// then the welders by mechanical skill, then the medics; a bot already on its way keeps its claim. The rest
        /// take a mask at once and so stay out of deep water. Re-evaluated every couple of seconds, so a masked bot
        /// upgrades as soon as a suit frees up.
        /// </summary>
        private static void Ration(double now)
        {
            if (now < nextRation) { return; }
            nextRation = now + RationInterval;
            rationed.Clear();
            if (!DamageControl.SuitUp)
            {
                rationNote = null;
                return;
            }
            var needy = Character.CharacterList.Where(c => c.IsBot && c.NeedsAir && !c.IsImmuneToPressure && Config.IsManagedBot(c) &&
                WorldState.IsAvailable(c) && TaskSpawner.OnOwnSub(c) && !SuitUnavailable(c) && !HumanAIController.HasDivingSuit(c)).ToList();
            if (needy.Count == 0) { return; }
            // A suit a needy bot already picked up (or wears without a tank) still counts as one of the free ones.
            var needySet = needy.ToHashSet();
            var suits = Item.ItemList.Where(i => !i.Removed && i.Condition > 0f && i.HasTag(Tags.HeavyDivingGear) &&
                WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine) &&
                (i.GetRootInventoryOwner() is not Character owner || needySet.Contains(owner))).ToList();
            if (needy.Count <= suits.Count)
            {
                rationNote = null;
                return;
            }
            var ranked = needy.OrderByDescending(c => SuitClaim(c, suits)).ToList();
            var masked = ranked.Skip(suits.Count).ToList();
            rationed.UnionWith(masked);
            string note = string.Join("、", masked.Select(c => c.Name).OrderBy(n => n));
            if (note == rationNote || now < lastRationNote + RationNoteInterval) { return; }
            rationNote = note;
            lastRationNote = now;
            string first = suits.Count == 0 ? "船上沒有空的潛水衣" : $"{string.Join("、", ranked.Take(suits.Count).Select(c => c.Name))} 先穿";
            DebugConsole.NewMessage($"[CWP] 潛水衣不夠（{suits.Count} 件給 {needy.Count} 人）：{first}；{note} 改戴面罩", Color.LightBlue);
            Speech.Say(Speech.Anyone(), Talk.Report, Topic.Diving, $"潛水衣不夠（{suits.Count} 件給 {needy.Count} 人）：{first}，{note} 改戴面罩。", "cwpsuitration", 300f, crew: true);
        }

        /// <summary>Who needs a suit most: reactor hand, welders (by mechanical skill), medics; nearer suit breaks ties.</summary>
        private static float SuitClaim(Character c, List<Item> suits)
        {
            float claim = 0f;
            if (DamageControl.IsReactorHand(c)) { claim += 300f; }
            if (c.AIController is HumanAIController ai && ai.ObjectiveManager.GetObjective<AIObjectiveFixLeaks>() != null)
            {
                claim += 100f + c.GetSkillLevel(MechanicalSkill);
            }
            if (WorldState.IsCaregiver(c)) { claim += 80f; }
            if (states.TryGetValue(c, out var state) && state.DiveSuit && state.Dive is AIObjectiveFindDivingGear) { claim += 50f; }
            if (suits.Count > 0)
            {
                float nearest = suits.Min(i => Vector2.DistanceSquared(i.WorldPosition, c.WorldPosition));
                claim -= Math.Min(MathF.Sqrt(nearest) / 100f, 20f);
            }
            return claim;
        }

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
            if (Managed.Active(manager, out _) != null) { return false; }
            state.NextSpare = now + SpareRetryInterval;
            var fetch = new AIObjectiveGetItem(character, Tags.OxygenSource, manager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = false,
                ItemFilter = i => i.ConditionPercentage >= TankFullCondition && TaskSpawner.IsRestockSource(i, character) &&
                    (i.Container == null || i.Container.GetComponent<Pickable>() == null)
            };
            state.Dive = fetch;
            state.DiveSuit = false;
            Managed.Add(manager, fetch, new ManagedInfo(GearKind.Dive, "備用氧氣瓶", Managed.MedicalUrgentPriority, Cond.None));
            DebugConsole.NewMessage($"[CWP] {character.Name}：{DamageControl.SuitReason}，帶一個備用氧氣瓶（換瓶不用再跑一趟）", Color.LightBlue);
            return true;
        }

        /// <summary>No diving suit could be reached during this flood: the bot settles for a mask.</summary>
        public static bool SuitUnavailable(Character character) => states.TryGetValue(character, out var state) && state.SuitUnavailable;

        /// <summary>The bot leaves the few suits aboard to crewmates who need them more and takes a mask.</summary>
        public static bool SuitYielded(Character character) => rationed.Contains(character);

        /// <summary>The bot is on its way to a diving suit (or mask) because water is coming in.</summary>
        public static bool FetchingDivingGear(AIObjectiveManager manager, Character character) =>
            states.TryGetValue(character, out var state) && state.Dive is AIObjectiveFindDivingGear dive &&
            !dive.IsCompleted && !dive.Abandon && manager.Objectives.Contains(dive);

        /// <summary>
        /// Water coming in: when vanilla sends a managed bot without any diving gear for some (room over 60% water, low
        /// oxygen), it fetches a suit rather than a mask. Vanilla only asks for a suit once the pressure is already lethal,
        /// too late to walk to the locker, and a mask doesn't survive the room filling up. With no suit within reach this
        /// flood (or vanilla failing to find one) the mask is still the fallback.
        /// </summary>
        public static void NeedsSuitPostfix(HumanAIController __instance, ref bool needsSuit, ref bool __result)
        {
            try
            {
                if (!__result || needsSuit || !DamageControl.SuitUp || !Config.Enabled || !Config.IsAuthority) { return; }
                var character = __instance.Character;
                if (character == null || character.IsImmuneToPressure || !Config.IsManagedBot(character)) { return; }
                if (SuitUnavailable(character) || SuitYielded(character) ||
                    HumanAIController.HasDivingGear(character, conditionPercentage: 0f, requireOxygenTank: false)) { return; }
                needsSuit = true;
            }
            catch (Exception e) { Patches.Log("NeedsDivingGear", e); }
        }

        /// <summary>
        /// Vanilla takes diving gear off as soon as the bot's room is dry, so a bot going between wet rooms keeps taking
        /// it off and fetching it again; and when busy (any task at run priority, i.e. nearly all work) it drops the suit
        /// on the floor instead of putting it away. Managed bots on our own sub keep it on while flooding and for
        /// <see cref="KeepTime"/> after it was last needed; after that it comes off at the next quiet moment, when vanilla
        /// puts it in a locker. Vanilla still runs when the bot is short of air (it drops an empty suit to breathe).
        /// </summary>
        public static bool UnequipPrefix(HumanAIController __instance)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority) { return true; }
                var character = __instance.Character;
                if (character != null && !character.IsLowInOxygen && OutsideRescue.IsRescuer(character)) { return false; }
                if (character != null && character == TestBlockVanilla) { return false; }
                if (character == null || character.IsLowInOxygen || !Config.IsManagedBot(character) || !TaskSpawner.OnOwnSub(character)) { return true; }
                if (!HumanAIController.HasDivingGear(character, conditionPercentage: 0f, requireOxygenTank: false)) { return true; }
                var state = Get(character);
                double now = Timing.TotalTime;
                if (NeedsGear(__instance, character))
                {
                    state.LastNeeded = now;
                    state.StowNoted = false;
                }
                if (now - state.LastNeeded < KeepTime) { return false; }
                if (__instance.ObjectiveManager.GetCurrentPriority() < AIObjectiveManager.RunPriority) { return true; }
                if (!state.StowNoted)
                {
                    state.StowNoted = true;
                    DebugConsole.NewMessage($"[CWP] {character.Name}：不再需要潛水裝，手上工作告一段落再收進櫃子（原版忙時會直接丟在地上）", Color.LightBlue);
                }
                return false;
            }
            catch (Exception e)
            {
                Patches.Log("UnequipUnnecessaryItems", e);
                return true;
            }
        }

        /// <summary>A reason to keep the suit on right now that a dry airlock isn't: flooding, water, pressure, bad air, a task that wants it.</summary>
        private static bool Endangered(HumanAIController ai, Character character)
        {
            if (DamageControl.SuitUp || character.AnimController.InWater || character.AnimController.HeadInWater) { return true; }
            var hull = character.CurrentHull;
            if (hull == null || hull.LethalPressure > 0f || hull.WaterPercentage > 60f || hull.OxygenPercentage < 40f) { return true; }
            var current = ai.ObjectiveManager.CurrentObjective;
            return current != null && current.GetSubObjectivesRecursive(includingSelf: true).Any(o => o.KeepDivingGearOn);
        }

        /// <summary>Water coming in, the bot in water, a wet/airless/deadly room, or a task that wants the gear on.</summary>
        private static bool NeedsGear(HumanAIController ai, Character character)
        {
            if (DamageControl.SuitUp || character.AnimController.InWater || character.AnimController.HeadInWater) { return true; }
            var hull = character.CurrentHull;
            // Vanilla keeps the gear on below 40% oxygen too.
            if (hull == null || hull.IsWetRoom || hull.LethalPressure > 0f || hull.WaterPercentage > 60f || hull.OxygenPercentage < 40f)
            {
                return true;
            }
            var current = ai.ObjectiveManager.CurrentObjective;
            return current != null && current.GetSubObjectivesRecursive(includingSelf: true).Any(o => o.KeepDivingGearOn);
        }
    }
}
