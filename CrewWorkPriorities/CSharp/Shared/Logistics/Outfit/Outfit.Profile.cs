using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Outfit and the profile's &lt;Wear&gt;. A slot the profile holds (its entry applies and something for it is aboard)
    /// is the profile's. 2.21.1 (overprofile): a &lt;Wear upgrade="true"&gt; listing protective things (the guard's body
    /// armour and helmets) is a floor instead: Outfit may put on anything at least as protective as the best listed item
    /// aboard that scores clearly better (DSW's heavy armour vest, EA's rigs), and the profile counts it as worn
    /// (<see cref="Covers"/>), so it doesn't put the listed one back on.
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>No listed item aboard: the floor is this much protection.</summary>
        private const float DefaultFloor = 10f;
        /// <summary>How long a floor is kept before it is looked up again.</summary>
        private const double FloorLife = 60.0;
        private static Dictionary<WearEntry, (float Floor, double Until)> floors => Mine.floors;

        /// <summary>
        /// Left to the profile (its &lt;Wear&gt; holds for the slot and has something aboard, or the worn item is one it
        /// lists) or not ours to take off. <paramref name="floor"/>: the least protection a replacement needs (0: none).
        /// </summary>
        private static bool LeftAlone(Character character, Profile profile, InvSlotType slot, Item worn, double now, out float floor)
        {
            floor = 0f;
            // 2.21.3: a slot with a combat record is the combat loadout's until it changes back or hands it over (IB10).
            if (CombatGear.Holds(character, slot)) { return true; }
            if (worn != null && (!CanTakeOff(worn, character) || Info(worn).Slot != slot)) { return true; }
            foreach (var entry in profile.Wear)
            {
                bool listed = worn != null && entry.Matches(worn);
                if (!listed && !(entry.Slot == slot && WorldState.Holds(entry.When))) { continue; }
                // A floor holds whether or not a listed one is aboard (the bot may wear the only one).
                if (Yields(entry))
                {
                    if (entry.Slot == slot) { floor = Math.Max(floor, Floor(entry)); }
                    continue;
                }
                if (listed || Loadout.Aboard(entry, false, now)) { return true; }
            }
            return false;
        }

        /// <summary>2.21.3: the everyday swaps leave the bot's slot alone now (the live check's "held" answer).</summary>
        internal static bool LeavesAlone(Character character, InvSlotType slot) =>
            character != null && Config.GetProfile(character) is Profile profile &&
            LeftAlone(character, profile, slot, character.Inventory?.GetItemInLimbSlot(slot), GameClock.Now, out _);

        /// <summary>The entry is a floor for Outfit rather than a pin (overprofile, upgrade="true", protective items listed).</summary>
        private static bool Yields(WearEntry entry) =>
            Settings.Enabled && Settings.OverProfile && entry.Upgrade && entry.Slot != InvSlotType.Bag && Array.IndexOf(Slots, entry.Slot) >= 0 && Floor(entry) > 0f;

        /// <summary>
        /// 2.26.1: both are listed by one upgrade entry that holds: which of them is better the profile's order says (Loadout.FindUpgrade), not
        /// the rating here. The two disagreed (Ballistic 20.2 over Riot 20.1, the list the other way), so a guard changed helmets and
        /// changed back half a minute later.
        /// </summary>
        private static bool ProfilesChoice(Profile profile, InvSlotType slot, Item worn, Item item)
        {
            if (worn == null || profile == null) { return false; }
            foreach (var entry in profile.Wear)
            {
                if (entry.Upgrade && entry.Slot == slot && WorldState.Holds(entry.When) && entry.Matches(item) && entry.Matches(worn)) { return true; }
            }
            return false;
        }

        /// <summary>The best protection among the entry's items anywhere (<see cref="DefaultFloor"/> if none is found; 0 if they don't protect).</summary>
        private static float Floor(WearEntry entry)
        {
            double now = GameClock.Now;
            if (floors.TryGetValue(entry, out var known) && now < known.Until) { return known.Floor; }
            float best = -1f;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !entry.Matches(item) || !entry.FitsSlot(item)) { continue; }
                var info = Info(item);
                if (info.Slot == entry.Slot) { best = Math.Max(best, info.Protection); }
            }
            float floor = best < 0f ? DefaultFloor : best;
            if (floors.Count > 128) { floors.Clear(); }
            floors[entry] = (floor, now + FloorLife);
            return floor;
        }

        /// <summary>
        /// 2.21.1: the worn item does for the entry what a listed one would (the entry is a floor, the item is in its slot,
        /// at least as protective and fit for the bot): the profile counts the slot as done.
        /// </summary>
        internal static bool Covers(WearEntry entry, Item worn, Character character)
        {
            if (worn == null || character == null) { return false; }
            // 2.21.3: the armour a combat record has on counts as done for the profile (it doesn't put its own item back, IB10).
            if (CombatGear.HeldItem(character, entry.Slot) == worn) { return true; }
            if (!Yields(entry)) { return false; }
            var info = Info(worn);
            return info.Slot == entry.Slot && info.Protection >= Floor(entry) - 0.01f && Unfit(character, info) == null;
        }

        /// <summary>A crewmate's loadout lists the item for a slot where they wear something that doesn't do.</summary>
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
                    if (worn == null || !(entry.Matches(worn) || Covers(entry, worn, other))) { return true; }
                }
            }
            return false;
        }

        /// <summary>Orders and temporary duties take precedence over everyday equipment preferences.</summary>
        internal static bool MayChange(bool gift, bool ordered, bool keepGifts, bool reserved) =>
            !ordered && !reserved && !(gift && keepGifts);

        /// <summary>Even a replaceable player gift deserves a bigger improvement.</summary>
        internal static bool WorthChanging(float gain, float threshold, bool gift) => gain > threshold * (gift ? 2f : 1f);

        /// <summary>Confirm the same slot, fit, availability and advantage at the cabinet. Do not search the ship again.</summary>
        private static bool StillBetter(Character bot, InvSlotType slot, Item original, Item candidate)
        {
            double now = GameClock.Now;
            if (!EverydayAllowed || CombatGear.Busy(bot) ||
                !Config.IsManagedBot(bot) || bot.LockHands || bot.IsIncapacitated || bot.Inventory is not CharacterInventory inv ||
                inv.GetItemInLimbSlot(slot) != original || Ownership.Dressed(bot) || Config.GetProfile(bot) is not Profile profile ||
                LeftAlone(bot, profile, slot, original, now, out float floor) || (original != null && Holding(Get(bot), slot, now)) ||
                !Candidate(bot, candidate, Get(bot), now) || Claimed(candidate, bot) || WantedByOther(candidate, bot) ||
                Pockets.ReservedForDuty(bot, candidate, ownWear: true) || ProfilesChoice(profile, slot, original, candidate)) { return false; }
            var info = Info(candidate);
            float current = original == null ? 0f : Current(bot, original);
            return info.Slot == slot && info.Protection >= floor - 0.01f && Unfit(bot, info) == null && !KeptForFighters(candidate, bot) &&
                WorthChanging(Score(bot, candidate, info) - current, Threshold(slot, current), Tidy.IsGiven(original, bot));
        }
    }
}
