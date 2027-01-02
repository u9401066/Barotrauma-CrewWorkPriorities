using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// In peace a bot swaps what it wears on the head / outer / inner slot and its bag for a clearly better item aboard
    /// (there is no weight limit, only some things slow you down). Score = protection (damage modifiers weighted by body
    /// coverage and common threats) + slots (every worn item's pockets, slot by slot: ordinary ones in full, medicine- or
    /// ammo-only ones in full for the medic or the guard and at a third for the others) + movement + skill bonuses (the
    /// job's main skill in full) + what it does while worn (attack speed, repairs, healing) + quality. 2.21.1: cursed things
    /// (a harmful affliction while worn, locked hands), armour too slow for the job and a big loss of the main skill are
    /// never put on; a swap moves what was in the old pockets over; a crewmate who gains clearly more gets the item (or the
    /// worn one is handed over); the profile's &lt;Wear upgrade="true"&gt; is a floor, not a pin; what a player just touched
    /// is left alone; a slot just changed waits before the next change. Slots the profile's &lt;Wear&gt; holds otherwise,
    /// diving gear, gadgets and weapons slung on the back are left alone; what a player gave comes off only for something clearly
    /// better, and the player is told (Outfit.Gifts.cs).
    /// </summary>
    internal static partial class Outfit
    {
        internal static Module Register() => new Module("自動換裝") { Reset = Reset, Sections = new[] { new SettingsSection("Outfit", Settings.Load) } };

        /// <summary>&lt;Outfit&gt;: in peace, bots swap a worn head/outer/inner item or bag for a clearly better one aboard.</summary>
        internal static class Settings
        {
            /// <summary>Swapping at all (false: nothing here, and the profile's &lt;Wear replace="false"&gt; keeps ordinary clothes on).</summary>
            public static bool Enabled = true;
            /// <summary>Priority of a swap trip.</summary>
            public static float Priority = 30f;
            /// <summary>Least gain worth a trip.</summary>
            public static float Margin = 3f;
            /// <summary>2.21.1: points per ordinary slot (bag or pocket).</summary>
            public static float SlotValue = 4f;
            /// <summary>2.21.1: a &lt;Wear upgrade="true"&gt; with protective items is a floor for better armour, not a pin.</summary>
            public static bool OverProfile = true;
            /// <summary>Ask before taking an otherwise eligible stocked bag from shared storage.</summary>
            public static bool AskBags = true;
            /// <summary>Keep even a first player gift in its worn slot during everyday upgrades.</summary>
            public static bool KeepGifts;
            /// <summary>2.21.1: a worn item that is worth clearly more to a crewmate is handed over.</summary>
            public static bool Yield = true;
            /// <summary>2.21.1: seconds a changed slot stays as it is.</summary>
            public static float Hold = 600f;
            /// <summary>2.21.1: seconds what a player took or put down is left alone.</summary>
            public static float PlayerWait = 300f;
            /// <summary>2.21.1: most indoor slowdown of clothing (the medic half of it, the guard one and a half times).</summary>
            public static float MaxSlow = 0.2f;

            /// <summary>Reads &lt;Outfit&gt;.</summary>
            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 30f);
                Margin = r.Float("margin", 3f, 0f, 100f);
                SlotValue = r.Float("slotvalue", 4f, 0f, 20f);
                OverProfile = r.Bool("overprofile", true);
                AskBags = r.Bool("askbags", true);
                KeepGifts = r.Bool("keepgifts", false);
                Yield = r.Bool("yield", true);
                Hold = r.Float("hold", 600f, 0f, 3600f);
                PlayerWait = r.Float("playerwait", 300f, 0f, 3600f);
                MaxSlow = r.Float("maxslow", 0.2f, 0f, 1f);
            }
        }

        private const double ScanInterval = 30.0;
        private const double IgnoreTime = 600.0;
        /// <summary>How long a handed-over item waits for the crewmate it was left for.</summary>
        private const double YieldReserve = 180.0;

        private static readonly InvSlotType[] Slots = { InvSlotType.Head, InvSlotType.OuterClothes, InvSlotType.InnerClothes, InvSlotType.Bag };
        /// <summary>A bag swap is worth the trip from two more slots on.</summary>
        private const float BagMargin = 6f;
        private static readonly Identifier DespawnContainer = "despawncontainer".ToIdentifier();

        /// <summary>What one prefab is worth when worn (measured once per round).</summary>
        private sealed class WearInfo
        {
            /// <summary>The slot it is swapped in (None: not Outfit's).</summary>
            public InvSlotType Slot = InvSlotType.None;
            /// <summary>Damage protection, 0-100 (coverage x threats).</summary>
            public float Protection;
            /// <summary>Slots in its pockets or bag: ordinary ones, medicine-only and ammo-only ones, and the rest (ore, tanks: worth nothing here).</summary>
            public float General, MedicalSlots, AmmoSlots, OtherSlots;
            /// <summary>Indoor speed change (walking, movement, an always-on speed multiplier), a fraction.</summary>
            public float Walk;
            /// <summary>Swimming and propulsion speed change, a fraction.</summary>
            public float Swim;
            /// <summary>Stat bonuses by use: firearms and turrets, melee, repairs, treatment.</summary>
            public float Ranged, Melee, Repair, Care;
            /// <summary>Points for the rest: flow resistance, health, healing while worn, a buff, a blocked view.</summary>
            public float Extra;
            /// <summary>Skill bonuses.</summary>
            public (Identifier skill, float value)[] Skills = Array.Empty<(Identifier, float)>();
            /// <summary>Why nobody wears it (a harmful affliction, locked hands), or null.</summary>
            public string Blocked;
        }

        /// <summary>One bot's swap: the trip under way, what it was for, and when each slot last changed.</summary>
        private sealed class State
        {
            public double NextScan;
            public AIObjectiveChangeClothes Objective;
            public float From;
            public float To;
            /// <summary>The difference in words, for the log line.</summary>
            public string Detail;
            /// <summary>The gift this bot changes for an upgrade of its own (no item: none).</summary>
            public (Item Item, Character From) Gift;
            /// <summary>The crewmate the worn item is handed over to (null: an ordinary change).</summary>
            public Character YieldTo;
            public readonly Dictionary<Item, double> Ignored = new Dictionary<Item, double>();
            public readonly Dictionary<InvSlotType, double> Changed = new Dictionary<InvSlotType, double>();
        }

        private static readonly Dictionary<Identifier, WearInfo> infos = new Dictionary<Identifier, WearInfo>();
        private static Dictionary<Character, State> states => Mine.states;
        private static ref (Identifier id, Identifier type, float weight)[] threats => ref Mine.threats;

        /// <summary>A round starts: what the garments' prefabs are is measured again, the same for every crew (the content may have changed: a mod update without a restart).</summary>
        private static void Reset()
        {
            infos.Clear();
            combatInfos.Clear();
            conditionDependent.Clear();
            prefabEffects.Clear();
            probes = null;
        }

        /// <summary>A worn item Outfit understands and may take off empty (lets a profile's &lt;Wear&gt; replace it; a bag in use moves its contents).</summary>
        internal static bool Swappable(Item worn, Character character) =>
            Settings.Enabled && worn != null && !DivingGear.IsDivingGear(worn) && !CombatGear.HoldsItem(character, worn) &&
            (worn.OwnInventory == null || worn.OwnInventory.IsEmpty() || Info(worn).Slot == InvSlotType.Bag) &&
            Info(worn).Slot != InvSlotType.None && !Tidy.IsGiven(worn, character) && !Pockets.ReservedForDuty(character, worn);

        /// <summary>2.21.1: Outfit's own swaps: a worn item whose pockets it can empty (ordinary pockets of any slot) may come off (2.26.2: a player's gift too, unless he insists).</summary>
        private static bool CanTakeOff(Item worn, Character character) =>
            Settings.Enabled && worn != null && !DivingGear.IsDivingGear(worn) && Info(worn).Slot != InvSlotType.None &&
            MayChange(Tidy.IsGiven(worn, character), Tidy.IsOrdered(worn, character), Settings.KeepGifts, Pockets.ReservedForDuty(character, worn)) &&
            !Precious.IsPrecious(worn) && !CombatGear.HoldsItem(character, worn) &&
            !worn.GetComponents<ItemContainer>().Any(c => c.Inventory != null && !c.Inventory.IsEmpty() && !Open(c));

        /// <summary>A container a player could open and fill by hand (not an injector or a hidden slot).</summary>
        private static bool Open(ItemContainer c) => c.Inventory != null && !c.AutoInject && c.DrawInventory && c.AllowAccess;

        private static readonly Identifier OreTag = "ore".ToIdentifier();

        /// <summary>This bot's swap state (made on first use).</summary>
        private static State Get(Character character)
        {
            if (!states.TryGetValue(character, out var state))
            {
                state = new State();
                states[character] = state;
            }
            return state;
        }

        /// <summary>Everyday changes pause during combat or damage control, including at the destination.</summary>
        private static bool EverydayAllowed => Settings.Enabled && WorldState.Holds(Cond.Peace) && !DamageControl.Active;

        /// <summary>Starts a trip to put on the best clearly better item, if any, or to hand a worn one over (peace only, one at a time).</summary>
        internal static bool TryStart(AIObjectiveManager manager, Character character, Profile profile, float above, double now)
        {
            if (Settings.Priority <= above || !EverydayAllowed) { return false; }
            if (character.LockHands || character.IsIncapacitated || character.Inventory is not CharacterInventory inv) { return false; }
            // 2.21.3: a combat swap's trip or change back is pending (one clothes trip per bot: vanilla replaces it silently).
            if (CombatGear.Busy(character)) { return false; }
            var state = Get(character);
            if (state.Objective != null || now < state.NextScan) { return false; }
            state.NextScan = now + ScanInterval;

            var open = new Dictionary<InvSlotType, float>();
            var floors = new Dictionary<InvSlotType, float>();
            foreach (var slot in Slots)
            {
                var worn = inv.GetItemInLimbSlot(slot);
                if (LeftAlone(character, profile, slot, worn, now, out float floor) || (worn != null && Holding(state, slot, now))) { continue; }
                open[slot] = worn == null ? 0f : Current(character, worn);
                floors[slot] = floor;
            }
            if (open.Count == 0) { return false; }

            var options = new List<(Item item, InvSlotType slot, float score, float gain)>();
            Item ask = null;
            float askScore = 0f;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed) { continue; }
                var info = Info(item);
                if (info.Slot == InvSlotType.None || !open.TryGetValue(info.Slot, out float current) || info.Protection < floors[info.Slot] - 0.01f) { continue; }
                if (!Candidate(character, item, state, now))
                {
                    if (info.Slot == InvSlotType.Bag && inv.GetItemInLimbSlot(InvSlotType.Bag) == null)
                    {
                        ConsiderBagOffer(character, item, null, ref ask, ref askScore);
                    }
                    continue;
                }
                // 2.21.3 C (firstpick): a fighter's top pick for a fight is left to that fighter.
                if (KeptForFighters(item, character)) { continue; }
                float score = Score(character, item, info);
                // For a player's gift twice as much (Outfit.Gifts.cs).
                var worn = inv.GetItemInLimbSlot(info.Slot);
                if (!WorthChanging(score - current, Threshold(info.Slot, current), Tidy.IsGiven(worn, character)) ||
                    ProfilesChoice(profile, info.Slot, worn, item)) { continue; }
                if (Unfit(character, info) is string why)
                {
                    NoteUnfit(character, item, why);
                    continue;
                }
                options.Add((item, info.Slot, score, score - current));
            }
            foreach (var option in options.OrderByDescending(o => o.slot == InvSlotType.Bag && ReservedBy(o.item) == character)
                .ThenByDescending(o => o.gain).ThenBy(o => Vector2.DistanceSquared(o.item.WorldPosition, character.WorldPosition)))
            {
                if (Claimed(option.item, character) || WantedByOther(option.item, character) ||
                    Pockets.ReservedForDuty(character, option.item, ownWear: true)) { continue; }
                if (BetterFor(option.item, character, option.gain, now) is Character other)
                {
                    NoteLeft(character, option.item, other, now);
                    continue;
                }
                Begin(manager, character, state, option.item, option.slot, open[option.slot], option.score, null);
                return true;
            }
            if (TryYield(manager, character, profile, inv, open, floors, state, now)) { return true; }
            if (ask != null) { BagConsent.Suggest(character, ask); }
            return false;
        }

        /// <summary>
        /// Starts the trip to put <paramref name="target"/> on (handing the worn one to <paramref name="yieldTo"/>, if given: by way of the
        /// cabinet, or <paramref name="swap"/>: to himself, for the target he wears).
        /// </summary>
        private static void Begin(AIObjectiveManager manager, Character character, State state, Item target, InvSlotType slot, float from, float to, Character yieldTo, bool swap = false)
        {
            var worn = character.Inventory?.GetItemInLimbSlot(slot);
            state.From = from;
            state.To = to;
            state.Detail = Describe(character, worn, target);
            state.YieldTo = yieldTo;
            state.Gift = GiftOf(worn, character);
            state.Objective = new AIObjectiveChangeClothes(character, manager, target, slot)
            {
                With = swap ? yieldTo : null,
                ConfirmChange = () => yieldTo == null ? StillBetter(character, slot, worn, target) : StillFair(character, yieldTo, slot, worn, target, swap)
            };
            // The other one doesn't set out for something else meanwhile.
            if (swap) { Get(yieldTo).NextScan = GameClock.Now + ScanInterval * 2.0; }
            Executor.Trips.Add(manager, state.Objective, new TripInfo(GearKind.Wear, $"換穿{target.Name}", Settings.Priority, Cond.Peace)
            {
                FromStation = !swap && HomeScope.LyingPlace(target) == HomePlace.Station
            });
        }

        /// <summary>The least gain worth a trip: the margin (a bag's a little more), and a tenth of what is worn now.</summary>
        private static float Threshold(InvSlotType slot, float current) =>
            Math.Max(slot == InvSlotType.Bag ? Math.Max(Settings.Margin, BagMargin) : Settings.Margin, 0.1f * current);

        /// <summary>The slot changed a moment ago (<see cref="Settings.Hold"/>): it stays as it is for now.</summary>
        private static bool Holding(State state, InvSlotType slot, double now) =>
            state.Changed.TryGetValue(slot, out double at) && now - at < Settings.Hold;

        /// <summary>What the worn item is worth to the bot; something it shouldn't wear (too slow for the job) counts as nothing.</summary>
        private static float Current(Character character, Item worn)
        {
            var info = Info(worn);
            float score = Score(character, worn, info);
            return Unfit(character, info) == null ? score : Math.Min(score, 0f);
        }

        /// <summary>
        /// An item the bot may go and put on: usable, not out of a machine or a locked cabinet, empty, not in someone else's
        /// hands, not precious, not failed lately, and (2.21.1) not something a player took or put down a moment ago.
        /// </summary>
        private static bool Candidate(Character character, Item item, State state, double now)
        {
            if (Info(item).Slot == InvSlotType.Bag)
            {
                // An approved pack emptied in the meantime must not silently become an ordinary spare.
                if (HasContents(item) || (Mine.Bags.Pending is { } q && q.Bag == item && now < q.Until))
                {
                    return Settings.AskBags && BagConsent.Allowed(character, item) && CanOfferBag(character, item);
                }
                return BagSource(character, item) && Reachable(character, item, state, now);
            }
            return !HasContents(item) && Reachable(character, item, state, now);
        }

        /// <summary>The common source and access checks for a clothes trip, including an agreed bag.</summary>
        private static bool Reachable(Character character, Item item, State state, double now)
        {
            if (item.Condition <= 0f || item.IgnoreByAI(character) || Item.DeconstructItems.Contains(item) || item.HasTag(DespawnContainer)) { return false; }
            if (state.Ignored.TryGetValue(item, out double until) && now < until) { return false; }
            if (character.HasEquippedItem(item) || Precious.IsPrecious(item) || !Loadout.MayFetch(item, character)) { return false; }
            if (Ownership.PlayerTouchedWithin(item, Settings.PlayerWait)) { return false; }
            // Not out of a fabricator/deconstructor or a cabinet the bot can't open.
            if (item.Container is Item box && (box.GetComponent<Fabricator>() != null || box.GetComponent<Deconstructor>() != null)) { return false; }
            if (item.ParentInventory is ItemInventory cabinet && !cabinet.Container.HasRequiredItems(character, addMessage: false)) { return false; }
            return true;
        }

        /// <summary>
        /// 2.21.3: the combat loadout takes the bot's one clothes trip (V17): Outfit's own trip, if any, is taken off first
        /// (recorded as pre-empted with <paramref name="why"/>, logged).
        /// </summary>
        internal static void CancelTrip(Character character, string why)
        {
            if (character == null || !states.TryGetValue(character, out var state) || state.Objective == null) { return; }
            var objective = state.Objective;
            state.Objective = null;
            state.YieldTo = null;
            if ((character.AIController as HumanAIController)?.ObjectiveManager is AIObjectiveManager manager && manager.Objectives.Contains(objective))
            {
                Executor.Trips.Drop(manager, objective, TripEnd.Preempted, why);
                Log.Line($"[CWP 換裝] {character.Name} 的換裝（{objective.Target?.Name}）先停下：{why}", Color.LightBlue);
            }
        }

        /// <summary>2.21.3: Outfit's own swap trip is under way for the bot.</summary>
        internal static bool HasTrip(Character character) =>
            character != null && states.TryGetValue(character, out var state) && state.Objective != null &&
            (character.AIController as HumanAIController)?.ObjectiveManager?.Objectives.Contains(state.Objective) == true;

        /// <summary>2.21.3: the slot changed now (a combat swap changed back): it holds like after Outfit's own swap.</summary>
        internal static void MarkChanged(Character character, InvSlotType slot, double now)
        {
            if (character != null) { Get(character).Changed[slot] = now; }
        }

        /// <summary>2.21.3: the slot is Outfit's to decide at its next scan (a combat swap handed over).</summary>
        internal static void ClearChanged(Character character, InvSlotType slot)
        {
            if (character != null && states.TryGetValue(character, out var state)) { state.Changed.Remove(slot); }
        }

        /// <summary>2.21.3 (scenario gaps, M-B8 "by whom"): the slot changed within the last <paramref name="seconds"/> (Outfit's own swap or a marked change).</summary>
        internal static bool ChangedWithin(Character character, InvSlotType slot, double now, double seconds) =>
            character != null && states.TryGetValue(character, out var state) && state.Changed.TryGetValue(slot, out double at) && now - at < seconds;

        /// <summary>
        /// 2.21.3: armour the bot may fetch for a fight (planner step 2): Outfit's own rules (usable, ours, in no one's hands,
        /// not player-touched lately, an openable cabinet, not out of a machine, empty pockets), not diving gear, none of
        /// feature C's refusals against the fight's <paramref name="mix"/> (single-slot head / outer / inner armour, not
        /// cursed, above brokenat, not worse than nothing against the main threat), not reserved or wanted by a trip of
        /// someone else, and fit for a fight (<see cref="CombatUnfit"/>). <paramref name="why"/>: why not (null: it may).
        /// </summary>
        internal static bool CombatCandidate(Character character, Item item, ThreatMix mix, double now, out string why)
        {
            why = null;
            if (item == null || item.Removed) { why = "不見了"; return false; }
            if (DivingGear.IsDivingGear(item)) { why = "潛水裝"; return false; }
            if (CombatRefusal(item, mix, Fixes.GearBrokenAt.Value) is string refused) { why = refused; return false; }
            if (item.GetRootInventoryOwner() is Character holder) { why = $"在 {holder.Name} 身上"; return false; }
            if (item.ParentInventory is ItemInventory cabinet && !cabinet.Container.HasRequiredItems(character, addMessage: false)) { why = "鎖住"; return false; }
            if (Ownership.PlayerTouchedWithin(item, Settings.PlayerWait)) { why = "玩家剛碰過"; return false; }
            if (!Candidate(character, item, Get(character), now)) { why = "拿不到（不是我們的、機器裡或剛失敗）"; return false; }
            if (Claimed(item, character)) { why = "別人要"; return false; }
            if (CombatUnfit(character, item) is string unfit) { why = unfit; return false; }
            return true;
        }

        /// <summary>The slot in words.</summary>
        private static string SlotName(InvSlotType slot) => slot switch
        {
            InvSlotType.Head => "頭部",
            InvSlotType.OuterClothes => "外衣",
            InvSlotType.InnerClothes => "內衣",
            InvSlotType.Bag => "包包",
            _ => slot.ToString()
        };
    }
}
