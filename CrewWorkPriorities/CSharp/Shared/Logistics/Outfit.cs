using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// In peace a bot swaps what it wears on the head / outer / inner slot for a clearly better item aboard, and
    /// wears the roomiest bag it can find (backpack, toolbelt, modded bags: there is no weight limit, only some bags
    /// slow you down). Score = protection (damage modifiers weighted by body coverage and common threats) + movement
    /// stats + skill bonuses (the job's main skill in full, other skills at a quarter) + quality; bags also count
    /// their slots (general-purpose slots in full, ammo/medicine-only slots at a third).
    /// Slots the profile's &lt;Wear&gt; manages, diving gear, gadgets, weapons slung on the back and things a player
    /// handed over are left alone. A bag in use is swapped for a bigger one with its contents moved over.
    /// </summary>
    internal static class Outfit
    {
        /// <summary>&lt;Outfit&gt;: in peace, bots swap a worn head/outer/inner item for a clearly better one aboard.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Priority = 30f;
            public static float Margin = 3f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 30f);
                Margin = r.Float("margin", 3f, 0f, 100f);
            }
        }

        private const double ScanInterval = 30.0;
        private const double IgnoreTime = 600.0;

        private static readonly InvSlotType[] Slots = { InvSlotType.Head, InvSlotType.OuterClothes, InvSlotType.InnerClothes, InvSlotType.Bag };
        /// <summary>Points per general-purpose bag slot (a 12-slot backpack = 48; its -30 % speed costs 24).</summary>
        private const float BagSlotValue = 4f;
        /// <summary>A bag only for some things (ammo, medicine) counts this share of its slots.</summary>
        private const float SpecialSlotShare = 1f / 3f;
        /// <summary>A bag swap is worth the trip from two more slots on.</summary>
        private const float BagMargin = 6f;
        private static readonly Identifier DespawnContainer = "despawncontainer".ToIdentifier();

        // How much of the body each limb stands for (sums to 1).
        private static float LimbWeight(LimbType limb) => limb switch
        {
            LimbType.Head => 0.25f,
            LimbType.Torso => 0.37f,
            LimbType.Waist => 0.05f,
            LimbType.LeftHand or LimbType.RightHand => 0.02f,
            LimbType.LeftForearm or LimbType.RightForearm => 0.025f,
            LimbType.LeftArm or LimbType.RightArm => 0.03f,
            LimbType.LeftThigh or LimbType.RightThigh => 0.04f,
            LimbType.LeftLeg or LimbType.RightLeg => 0.03f,
            LimbType.LeftFoot or LimbType.RightFoot => 0.02f,
            _ => 0f
        };

        // Common threats aboard and how much each matters.
        private static readonly (string id, float weight)[] ThreatWeights =
        {
            ("gunshotwound", 1f), ("bitewounds", 1f), ("lacerations", 1f), ("blunttrauma", 0.8f), ("explosiondamage", 0.6f),
            ("burn", 0.5f), ("bleeding", 0.5f), ("concussion", 0.3f), ("stun", 0.3f), ("huskinfection", 0.3f),
            ("radiationsickness", 0.2f), ("acidburn", 0.2f)
        };
        private static readonly float ThreatTotal = ThreatWeights.Sum(t => t.weight);
        private static readonly HashSet<string> SpeedStats = new HashSet<string> { "WalkingSpeed", "RunningSpeed", "SwimmingSpeed", "MovementSpeed", "PropulsionSpeed" };

        private sealed class WearInfo
        {
            public InvSlotType Slot = InvSlotType.None;
            public float Protection;
            public float Stats;
            /// <summary>Bags: slots, general ones in full.</summary>
            public float Capacity;
            public (Identifier skill, float value)[] Skills = Array.Empty<(Identifier, float)>();
        }

        private sealed class State
        {
            public double NextScan;
            public AIObjectiveChangeClothes Objective;
            public float From;
            public float To;
            public readonly Dictionary<Item, double> Ignored = new Dictionary<Item, double>();
        }

        private static readonly Dictionary<Identifier, WearInfo> infos = new Dictionary<Identifier, WearInfo>();
        private static readonly Dictionary<Character, State> states = new Dictionary<Character, State>();
        private static (Identifier id, Identifier type, float weight)[] threats;

        public static void Reset()
        {
            infos.Clear();
            states.Clear();
            reserved.Clear();
            threats = null;
        }

        /// <summary>A worn item Outfit understands and may take off (also lets a profile's &lt;Wear&gt; replace it).</summary>
        internal static bool Swappable(Item worn, Character character) =>
            Settings.Enabled && worn != null && !DivingGear.IsDivingGear(worn) &&
            // A bag in use moves its contents to the new one; other things with something inside stay on.
            (worn.OwnInventory == null || worn.OwnInventory.IsEmpty() || Info(worn).Slot == InvSlotType.Bag) &&
            Info(worn).Slot != InvSlotType.None && !Tidy.IsGiven(worn, character);

        private static WearInfo Info(Item item)
        {
            if (!infos.TryGetValue(item.Prefab.Identifier, out var info))
            {
                info = Measure(item);
                infos[item.Prefab.Identifier] = info;
            }
            return info;
        }

        private static WearInfo Measure(Item item)
        {
            var info = new WearInfo();
            var wearable = item.GetComponent<Wearable>();
            if (wearable == null || DivingGear.IsDivingGear(item)) { return info; }
            // Lamps, HUDs and the like are worn for what they do, not for protection.
            if (item.Components.Any(c => c is Powered || c.GetType().Name == "StatusHUD")) { return info; }
            // A bag (worn on the bag slot, carried in both hands otherwise): scored by its slots. Not a gun slung on the back.
            if (wearable.AllowedSlots.Contains(InvSlotType.Bag))
            {
                if (Weapons.Get(item.Prefab)?.WeaponLike == true || item.HasTag(DespawnContainer)) { return info; }
                info.Capacity = BagCapacity(item);
                if (info.Capacity <= 0f) { return info; }
                info.Slot = InvSlotType.Bag;
                AddStats(info, wearable);
                return info;
            }
            // One plain slot only: suits covering several slots stay with whoever handles them.
            var slots = item.AllowedSlots.Where(s => s != InvSlotType.Any).Distinct().ToList();
            if (slots.Count != 1 || Array.IndexOf(Slots, slots[0]) < 0 || slots[0] == InvSlotType.Bag) { return info; }
            info.Slot = slots[0];

            threats ??= ThreatWeights.Select(t =>
            {
                var id = t.id.ToIdentifier();
                var type = AfflictionPrefab.Prefabs.ContainsKey(id) ? AfflictionPrefab.Prefabs[id].AfflictionType : id;
                return (id, type, t.weight);
            }).ToArray();
            float coverage = (wearable.limbType ?? Array.Empty<LimbType>()).Distinct().Sum(LimbWeight);
            var modifiers = wearable.DamageModifiers?.ToList() ?? new List<DamageModifier>();
            float shield = 0f;
            foreach (var (id, type, weight) in threats)
            {
                float multiplier = 1f;
                foreach (var modifier in modifiers)
                {
                    if (!modifier.MatchesAffliction(id, type)) { continue; }
                    float sector = MathHelper.Clamp((modifier.ArmorSector.Y - modifier.ArmorSector.X) / 360f, 0f, 1f);
                    float m = MathHelper.Clamp(modifier.DamageMultiplier * modifier.ProbabilityMultiplier, 0f, 3f);
                    multiplier *= 1f - (1f - m) * sector;
                }
                shield += weight * (1f - multiplier);
            }
            info.Protection = 100f * coverage * shield / ThreatTotal;
            AddStats(info, wearable);
            return info;
        }

        private static void AddStats(WearInfo info, Wearable wearable)
        {
            if (wearable.WearableStatValues != null)
            {
                foreach (var stat in wearable.WearableStatValues)
                {
                    string name = stat.Key.ToString();
                    if (SpeedStats.Contains(name)) { info.Stats += stat.Value * 40f; }
                    else if (name == "FlowResistance") { info.Stats += stat.Value * 5f; }
                }
            }
            if (wearable.SkillModifiers != null)
            {
                info.Skills = wearable.SkillModifiers.Select(p => (p.Key, p.Value)).ToArray();
            }
        }

        /// <summary>A bag's slots: the ones taking ordinary small/medium items in full, the rest (ammo, medicine only) at a third.</summary>
        private static float BagCapacity(Item item)
        {
            float slots = 0f;
            foreach (var container in item.GetComponents<ItemContainer>())
            {
                if (container.Capacity <= 0) { continue; }
                bool general = container.ContainableItemIdentifiers.Contains(SmallItem) || container.ContainableItemIdentifiers.Contains(MediumItem);
                slots += container.Capacity * (general ? 1f : SpecialSlotShare);
            }
            return slots;
        }

        private static readonly Identifier SmallItem = "smallitem".ToIdentifier();
        private static readonly Identifier MediumItem = "mediumitem".ToIdentifier();

        private static float Score(Character character, Item item, WearInfo info)
        {
            var primary = character.Info?.Job?.PrimarySkill?.Identifier ?? Identifier.Empty;
            float skills = info.Skills.Sum(s => s.value * (s.skill == primary ? 1f : 0.25f));
            // The medic's bag is for medicine: places that take only that count in full.
            float capacity = info.Slot == InvSlotType.Bag && primary == Medical && Medicine is ItemPrefab medicine ? Math.Max(info.Capacity, Room(item, medicine)) : info.Capacity;
            return info.Protection + info.Stats + skills + capacity * BagSlotValue + item.Quality * 0.5f;
        }

        private static readonly Identifier Medical = "medical".ToIdentifier();
        private static readonly Identifier OreTag = "ore".ToIdentifier();
        private static ItemPrefab Medicine => ItemPrefab.Prefabs.TryGet("antibleeding1".ToIdentifier(), out ItemPrefab p) ? p : null;

        /// <summary>Any ore, to see how much of it a bag takes.</summary>
        internal static ItemPrefab Ore => ItemPrefab.Prefabs.TryGet("titanite".ToIdentifier(), out ItemPrefab p) ? p : ItemPrefab.Prefabs.FirstOrDefault(o => o.Tags.Contains(OreTag));

        /// <summary>How many of a bag's places take this kind of item (a mining bag's take ore, a bandolier's don't).</summary>
        internal static int Room(Item bag, ItemPrefab load)
        {
            int room = 0;
            foreach (var container in bag.GetComponents<ItemContainer>())
            {
                for (int i = 0; i < container.Inventory.Capacity; i++)
                {
                    if (container.CanBeContained(load, i)) { room++; }
                }
            }
            return room;
        }

        private static State Get(Character character)
        {
            if (!states.TryGetValue(character, out var state))
            {
                state = new State();
                states[character] = state;
            }
            return state;
        }

        /// <summary>Logs the outcome of a finished swap; a failed item is skipped for a while.</summary>
        internal static void Settle(AIObjectiveManager manager, Character character, double now)
        {
            if (!states.TryGetValue(character, out var state) || state.Objective == null || manager.Objectives.Contains(state.Objective)) { return; }
            var objective = state.Objective;
            state.Objective = null;
            var target = objective.Target;
            if (character.Inventory?.GetItemInLimbSlot(objective.Slot) == target)
            {
                var old = objective.Old;
                string rest = old == null || old.Removed ? "" : old.GetRootInventoryOwner() == character ? $"，{old.Name} 先收進背包" : $"，{old.Name} 放回櫃子";
                DebugConsole.NewMessage($"[CWP] {character.Name} 換穿較好的 {target.Name}（{SlotName(objective.Slot)} 評分 {state.From:0.#}→{state.To:0.#}）{rest}", Color.LightGreen);
                Speech.Say(character, Talk.Chatter, Topic.Outfit, $"換上{target.Name}了，比原本的好用。", "cwpoutfit", 120f);
                return;
            }
            if (objective.Failure == null) { return; }
            state.Ignored[target] = now + IgnoreTime;
            DebugConsole.NewMessage($"[CWP] {character.Name} 沒換成 {target.Name}（{objective.Failure}）→ 10 分鐘內不再試這件", Color.Orange);
        }

        /// <summary>Starts a trip to put on the best clearly better item, if any (peace only, one at a time).</summary>
        internal static bool TryStart(AIObjectiveManager manager, Character character, Profile profile, float above, double now)
        {
            if (!Settings.Enabled || Settings.Priority <= above || !WorldState.Holds(Cond.Peace) || DamageControl.Active) { return false; }
            if (character.LockHands || character.IsIncapacitated || character.Inventory is not CharacterInventory inv) { return false; }
            var state = Get(character);
            if (state.Objective != null || now < state.NextScan) { return false; }
            state.NextScan = now + ScanInterval;

            var open = new Dictionary<InvSlotType, float>();
            foreach (var slot in Slots)
            {
                var worn = inv.GetItemInLimbSlot(slot);
                if (LeftAlone(character, profile, slot, worn, now)) { continue; }
                open[slot] = worn == null ? 0f : Score(character, worn, Info(worn));
            }
            if (open.Count == 0) { return false; }

            var options = new List<(Item item, InvSlotType slot, float score, float gain)>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed) { continue; }
                var info = Info(item);
                if (info.Slot == InvSlotType.None || !open.TryGetValue(info.Slot, out float current)) { continue; }
                if (!Candidate(character, item, state, now)) { continue; }
                float score = Score(character, item, info);
                float margin = info.Slot == InvSlotType.Bag ? Math.Max(Settings.Margin, BagMargin) : Settings.Margin;
                if (score - current > margin) { options.Add((item, info.Slot, score, score - current)); }
            }
            foreach (var option in options.OrderByDescending(o => o.gain).ThenBy(o => Vector2.DistanceSquared(o.item.WorldPosition, character.WorldPosition)))
            {
                if (Claimed(option.item, character) || WantedByOther(option.item, character)) { continue; }
                state.From = open[option.slot];
                state.To = option.score;
                state.Objective = new AIObjectiveChangeClothes(character, manager, option.item, option.slot);
                Managed.Add(manager, state.Objective, new ManagedInfo(GearKind.Wear, $"換穿{option.item.Name}", Settings.Priority, Cond.Peace));
                return true;
            }
            return false;
        }

        /// <summary>
        /// The bag this bot would pick for its empty bag slot (same scoring as a normal outfit swap: slots, minus any
        /// speed penalty), for an escort that is to carry its kit and the haul. Null with a bag on or none aboard.
        /// </summary>
        internal static Item FindBag(Character character, double now, ItemPrefab load = null)
        {
            if (!Settings.Enabled || character?.Inventory is not CharacterInventory inv) { return null; }
            // With something to carry: an empty bag it wears may make way for one that takes clearly more of it.
            var worn = inv.GetItemInLimbSlot(InvSlotType.Bag);
            if (worn != null && (load == null || worn.OwnInventory == null || !worn.OwnInventory.IsEmpty() || !Swappable(worn, character))) { return null; }
            var state = Get(character);
            Item best = null;
            float bestScore = BagMargin + (worn == null ? 0f : (Room(worn, load) + MoreRoom) * BagSlotValue);
            float bestDistance = float.MaxValue;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed) { continue; }
                var info = Info(item);
                if (info.Slot != InvSlotType.Bag || !Candidate(character, item, state, now) || Claimed(item, character) || WantedByOther(item, character)) { continue; }
                float score = load == null ? Score(character, item, info) : Room(item, load) * BagSlotValue + item.Quality * 0.5f;
                float distance = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (score < bestScore - 0.5f || (score <= bestScore + 0.5f && distance >= bestDistance)) { continue; }
                best = item;
                bestScore = Math.Max(score, bestScore);
                bestDistance = distance;
            }
            return best;
        }

        /// <summary>At least this many more places to swap an empty bag for another.</summary>
        private const int MoreRoom = 3;

        /// <summary>Left to the profile (its &lt;Wear&gt; holds for the slot and has something aboard) or not ours to take off.</summary>
        private static bool LeftAlone(Character character, Profile profile, InvSlotType slot, Item worn, double now)
        {
            if (worn != null)
            {
                if (!Swappable(worn, character) || Info(worn).Slot != slot) { return true; }
                if (profile.Wear.Any(e => e.Matches(worn))) { return true; }
            }
            return profile.Wear.Any(e => e.Slot == slot && WorldState.Holds(e.When) && TaskSpawner.Aboard(e, false, now));
        }

        private static bool Candidate(Character character, Item item, State state, double now)
        {
            if (item.Condition <= 0f || item.IgnoreByAI(character) || Item.DeconstructItems.Contains(item) || item.HasTag(DespawnContainer)) { return false; }
            if (state.Ignored.TryGetValue(item, out double until) && now < until) { return false; }
            if (item.OwnInventory != null && !item.OwnInventory.IsEmpty()) { return false; }
            if (character.HasEquippedItem(item) || Precious.IsPrecious(item) || !TaskSpawner.IsRestockSource(item, character)) { return false; }
            // Not out of a fabricator/deconstructor or a cabinet the bot can't open.
            if (item.Container is Item box && (box.GetComponent<Fabricator>() != null || box.GetComponent<Deconstructor>() != null)) { return false; }
            if (item.ParentInventory is ItemInventory cabinet && !cabinet.Container.HasRequiredItems(character, addMessage: false)) { return false; }
            return true;
        }

        private static bool Claimed(Item item, Character character) =>
            states.Any(p => p.Key != character && p.Value.Objective?.Target == item) ||
            (reserved.TryGetValue(item, out var r) && r.By != character && !r.By.Removed && !r.By.IsDead && Timing.TotalTime < r.Until);

        private static readonly Dictionary<Item, (Character By, double Until)> reserved = new Dictionary<Item, (Character, double)>();

        /// <summary>Someone other than <paramref name="character"/> is on the way to put it on (a bag, an escort's suit).</summary>
        internal static bool IsReserved(Item item, Character character) =>
            item != null && reserved.TryGetValue(item, out var r) && r.By != character && !r.By.Removed && !r.By.IsDead && Timing.TotalTime < r.Until;

        /// <summary>An escort is on its way to put this bag (or suit) on: no one else's outfit swap goes for it meanwhile.</summary>
        internal static void Reserve(Item item, Character by, double seconds)
        {
            if (item == null || by == null) { return; }
            if (reserved.Count > 64) { reserved.Clear(); }
            reserved[item] = (by, Timing.TotalTime + seconds);
        }

        /// <summary>A crewmate's loadout lists the item for a slot where they wear something else.</summary>
        private static bool WantedByOther(Item item, Character character)
        {
            foreach (var other in Character.CharacterList)
            {
                if (other == character || other.IsDead || other.TeamID != character.TeamID || !Config.IsManagedBot(other)) { continue; }
                if (Config.GetProfile(other) is not Profile profile) { continue; }
                foreach (var entry in profile.Wear)
                {
                    if (!entry.Matches(item) || !entry.FitsSlot(item)) { continue; }
                    var worn = other.Inventory?.GetItemInLimbSlot(entry.Slot);
                    if (worn == null || !entry.Matches(worn)) { return true; }
                }
            }
            return false;
        }

        /// <summary>Wears the target in the slot; the old item goes where the new one was (else the backpack). Null on success.</summary>
        internal static string PutOn(Character character, Item target, InvSlotType slot, out Item old)
        {
            var inv = character.Inventory;
            old = inv?.GetItemInLimbSlot(slot);
            if (inv == null || character.AIController is not HumanAIController ai) { return "無法操作"; }
            if (old == target) { return null; }
            var slots = new List<InvSlotType> { slot };
            if (target.GetRootInventoryOwner() == character)
            {
                // Already carried: swap places like a player dragging it onto the slot.
                return ai.TakeItem(target, inv, equip: true, wear: true, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: false) &&
                    inv.GetItemInLimbSlot(slot) == target ? null : "穿不上";
            }
            var box = target.ParentInventory as ItemInventory;
            // Swapping bags: what's in the old one goes into the new one (or the backpack slots) before it comes off;
            // if the swap then fails, it all goes back into the old bag.
            List<Item> moved = null;
            if (slot == InvSlotType.Bag && old?.OwnInventory != null && !old.OwnInventory.IsEmpty() && !MoveContents(character, old, target, out moved))
            {
                return "舊包包裡的東西放不下";
            }
            if (old != null && !(box != null && box.TryPutItem(old, character)) && !inv.TryPutItem(old, character, CharacterInventory.AnySlot))
            {
                Restore(character, old, moved);
                return "舊的沒地方放";
            }
            if (inv.TryPutItem(target, character, slots) && inv.GetItemInLimbSlot(slot) == target)
            {
                // Room freed where the new one was: the old one goes there instead of staying in the backpack.
                if (old != null && box != null && old.ParentInventory == inv) { box.TryPutItem(old, character); }
                return null;
            }
            if (old != null && !old.Removed) { inv.TryPutItem(old, character, slots); }
            Restore(character, old, moved);
            return "穿不上";
        }

        /// <summary>
        /// Moves everything from the old bag into the new one (what it takes), the rest into free backpack slots.
        /// If something doesn't fit, everything moved goes back and false is returned.
        /// </summary>
        private static bool MoveContents(Character character, Item from, Item to, out List<Item> moved)
        {
            var inv = character.Inventory;
            moved = new List<Item>();
            foreach (var item in from.OwnInventory.AllItemsMod.ToList())
            {
                if ((to.OwnInventory != null && to.OwnInventory.TryPutItem(item, character)) || inv.TryPutItem(item, character, CharacterInventory.AnySlot))
                {
                    moved.Add(item);
                }
            }
            if (from.OwnInventory.IsEmpty()) { return true; }
            Restore(character, from, moved);
            moved = null;
            return false;
        }

        /// <summary>Puts what was moved out of the old bag back into it.</summary>
        private static void Restore(Character character, Item old, List<Item> moved)
        {
            if (old?.OwnInventory == null || moved == null) { return; }
            foreach (var item in moved)
            {
                if (!item.Removed && item.ParentInventory != old.OwnInventory) { old.OwnInventory.TryPutItem(item, character); }
            }
        }

        private static string SlotName(InvSlotType slot) => slot switch
        {
            InvSlotType.Head => "頭部",
            InvSlotType.OuterClothes => "外衣",
            InvSlotType.InnerClothes => "內衣",
            InvSlotType.Bag => "包包",
            _ => slot.ToString()
        };
    }

    /// <summary>Walks to the item (or the cabinet holding it) and changes into it.</summary>
    internal sealed class AIObjectiveChangeClothes : AIObjective
    {
        private const int MaxApproaches = 3;

        public override Identifier Identifier { get; set; } = "cwp change clothes".ToIdentifier();
        // Act every frame while walking: change as soon as the cabinet is within reach.
        public override bool ConcurrentObjectives => true;

        public readonly Item Target;
        public readonly InvSlotType Slot;
        public Item Old;
        public string Failure;
        private AIObjectiveGoTo goTo;
        private int approaches;

        public AIObjectiveChangeClothes(Character character, AIObjectiveManager objectiveManager, Item target, InvSlotType slot)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Target = target;
            Slot = slot;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => character.Inventory?.GetItemInLimbSlot(Slot) == Target;

        public override void Act(float deltaTime)
        {
            if (Target.Removed || Target.Condition <= 0f || !TaskSpawner.IsRestockSource(Target, character))
            {
                Failure = "已經不在了";
                Abandon = true;
                return;
            }
            var reach = Target.GetRootInventoryOwner() as Item ?? Target;
            if (Target.GetRootInventoryOwner() == character || character.CanInteractWith(reach, checkLinked: false))
            {
                RemoveSubObjective(ref goTo);
                Failure = Outfit.PutOn(character, Target, Slot, out Old);
                if (Failure == null) { IsCompleted = true; }
                else { Abandon = true; }
                return;
            }
            TryAddSubObjective(ref goTo,
                () =>
                {
                    approaches++;
                    return new AIObjectiveGoTo(reach, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                    {
                        SpeakIfFails = false
                    };
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    Failure = "走不到";
                    Abandon = true;
                });
            if (approaches > MaxApproaches)
            {
                Failure = "搆不到";
                Abandon = true;
            }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
