// 2.21.3 review fix 1: armour the everyday swaps can't see (an Enhanced Armaments vest, also held in both hands) is never
// left on for good: no hand-over while it is on, and its change back carries over the round's end.
using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3 (review fix 1): what keeps combat-only armour from staying on a bot for good. Outfit measures such an item as
    /// no slot (it also fits both hands), so Outfit, Loadout and their swaps never take it off. While a record has it on, a
    /// hand-over (no cabinet, three failed steps) is put off instead and tried again (60 s, doubling to 10 min). The item is
    /// marked (tag cwpcombatgear) while a record has it; a new round has no records, but the garment keeps its mark, and the next
    /// round's first second makes a worn, marked item a change back again (no everyday garment known: the slot is left empty
    /// for Outfit). A mark on anything else (the everyday swaps would take it off, nobody wears it) is just taken off. Review
    /// fix 2: "can't see" is <see cref="Outfit.WouldReplace"/>: also with the everyday swaps off, or armour that can't come off empty.
    /// </summary>
    internal static partial class CombatGear
    {
        /// <summary>The mark on armour a combat record has (it holds across rounds: the campaign keeps the bot's inventory).</summary>
        internal static readonly Identifier CarryTag = "cwpcombatgear".ToIdentifier();
        /// <summary>The first wait after a put-off hand-over, and the longest (s).</summary>
        private const double FirstBackoff = 60.0, MaxBackoff = 600.0;

        /// <summary>Marks the armour a record put on.</summary>
        private static void Mark(Item armour)
        {
            if (armour != null && !armour.Removed && !armour.HasTag(CarryTag)) { armour.AddTag(CarryTag); }
        }

        /// <summary>Takes the mark off (the record ended).</summary>
        private static void Unmark(Item armour)
        {
            if (armour != null && !armour.Removed && armour.HasTag(CarryTag)) { armour.RemoveTag(CarryTag); }
        }

        /// <summary>
        /// The record's armour is on in its slot and the everyday swaps would never take it off (handing it over would leave
        /// it on): they can't see it, they are off, or it can't come off empty (review fix 2: <see cref="Outfit.WouldReplace"/>).
        /// </summary>
        private static bool Unseen(GearRecord r) =>
            r.Armour != null && !r.Armour.Removed && r.Bot?.Inventory?.GetItemInLimbSlot(r.Slot) == r.Armour && !Outfit.WouldReplace(r.Bot, r.Slot, r.Armour);

        /// <summary>A hand-over put off: the record waits (RESTORE_DUE) and tries again after the backoff, its fails forgotten; logged and counted.</summary>
        private static void Postpone(GearRecord r, string why, double now)
        {
            r.Fails = 0;
            r.Backoff = r.Backoff <= 0 ? FirstBackoff : Math.Min(MaxBackoff, r.Backoff * 2);
            r.RetryAt = now + r.Backoff;
            r.RetryWhy = $"{why.Split('（')[0]}，{r.Backoff:0} 秒後再試";
            if (r.State == GearState.Restoring) { Enter(r, GearState.RestoreDue, now); }
            Count("換回延後：平時換裝不管這件");
            Note(r, $"不交給平時換裝（{why}；平時換裝不管 {r.Armour?.Name}，交出去就會一直穿著）→ {r.Backoff:0} 秒後再換回", now);
        }

        /// <summary>
        /// Once a second: a worn, marked item with no record on a managed bot (the last round's) becomes a record due for its
        /// change back (WORN, origin and everyday garment unknown), when the everyday swaps wouldn't take it off; else the mark goes.
        /// </summary>
        private static void Adopt(double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || c.Inventory == null || !Config.IsManagedBot(c)) { continue; }
                foreach (var slot in GearSlots)
                {
                    var worn = c.Inventory.GetItemInLimbSlot(slot);
                    if (worn == null || !worn.HasTag(CarryTag) || RecordOf(c, slot) != null || HoldsItem(c, worn)) { continue; }
                    if (Outfit.WouldReplace(c, slot, worn))
                    {
                        Unmark(worn);
                        continue;
                    }
                    var r = new GearRecord { Bot = c, Slot = slot, Armour = worn, Fight = fightId, Purpose = "上回合留下", WornAt = now };
                    records[(c, slot)] = r;
                    Enter(r, GearState.Worn, now);
                    Count("上回合留下：接著換回");
                    Note(r, $"{worn.Name} 是上回合戰備穿上的、平時換裝不管：等安靜後換回", now);
                }
            }
        }

        /// <summary>Marked items worn by a managed bot with no record (the live check: none expected after the first second).</summary>
        internal static int Orphans() =>
            Character.CharacterList.Where(c => c != null && !c.Removed && !c.IsDead && c.Inventory != null && Config.IsManagedBot(c))
                .Sum(c => GearSlots.Count(s => c.Inventory.GetItemInLimbSlot(s) is Item w && w.HasTag(CarryTag) && RecordOf(c, s) == null));
    }
}
