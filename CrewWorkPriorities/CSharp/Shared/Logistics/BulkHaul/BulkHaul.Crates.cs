// 2.23.0 K4 (SPEC-2.23.0 §4). What a crate really holds is the content's: a metal crate has 20 slots of up to 32, but an oxygen
// tank's maxstacksizeholdableorwearableinventory is 1 and a crate is a holdable, so 20 tanks fill it (Ref R241).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K4): which crate, how much it takes, and the last one that is kept.</summary>
    internal static partial class BulkHaul
    {
        /// <summary>Vanilla's tag of a supply crate.</summary>
        private static readonly Identifier CrateTag = "crate".ToIdentifier();
        /// <summary>Vanilla's tag of a toolbox and the like.</summary>
        private static readonly Identifier PortableTag = "mobilecontainer".ToIdentifier();
        /// <summary>A container the players put somewhere on purpose (the storage's own tag).</summary>
        private static readonly Identifier PlacedTag = "cwpplayerplaced".ToIdentifier();

        /// <summary>
        /// The empty crate that takes the most of these pieces, then the nearest (null: none takes enough): not secure, nobody's, open
        /// to <paramref name="who"/>, on a side the haul touches anyway; without one, any other empty portable container the content lets them into.
        /// </summary>
        private static Item PickCrate(List<Item> items, Item exit, Character who, out int capacity)
        {
            capacity = 0;
            Item best = null;
            HashSet<Item> taken = null;
            var sides = new HashSet<HomePlace> { HomeScope.PlaceOf(items[0].Submarine), HomeScope.PlaceOf(exit.Submarine) };
            float bestScore = float.NegativeInfinity;
            foreach (var item in ItemScan.World)
            {
                if (item.OwnInventory == null || !Usable(item) || !item.HasAccess(who) || !sides.Contains(HomeScope.PlaceOf(item.Submarine))) { continue; }
                // Somebody is on the way with it or for it already (a cleanup, the carry-back).
                if ((taken ??= Empties.TakenNow()).Contains(item)) { continue; }
                int takes = Capacity(item.GetComponent<ItemContainer>(), items);
                if (takes < Math.Min(items.Count, (int)Fixes.BulkMin.Value)) { continue; }
                float score = (item.HasTag(CrateTag) ? 1000f : 0f) + takes * 10f - Vector2.Distance(item.WorldPosition, items[0].WorldPosition) / 1000f;
                if (score <= bestScore) { continue; }
                bestScore = score;
                best = item;
                capacity = takes;
            }
            return best;
        }

        /// <summary>
        /// An empty crate or portable box nobody has a claim to: no access card asked, not worn, not a player's (held, open, put
        /// there, moved a moment ago), not one players use as a bin, not stolen goods, not in a machine or a pen. 2.26.2:
        /// <paramref name="full"/>: the same of one that already holds things (<see cref="AdoptCrates"/>).
        /// </summary>
        private static bool Usable(Item item, bool full = false)
        {
            if (item.Removed || !(item.HasTag(CrateTag) || (!full && item.HasTag(PortableTag))) || item.OwnInventory == null || item.OwnInventory.IsEmpty() == full || Claims(item)) { return false; }
            if (item.GetComponent<Holdable>() is not Holdable hold || hold.Attached || item.GetComponent<Wearable>() != null || item.GetComponent<ItemContainer>() is not ItemContainer box) { return false; }
            if (box.RequiredItems.Count > 0 || item.HasTag(Tags.DontTakeItems) || item.HasTag(PlacedTag) || item.HasTag(DeconBins.BinTag) || item.HasTag(Empties.BinTag)) { return false; }
            if (item.NonInteractable || item.HiddenInGame || item.Condition <= 0f || !HomeScope.IsHome(item.Submarine) || item.GetRootInventoryOwner() is Character) { return false; }
            if (Item.DeconstructItems.Contains(item) || HomeScope.IsPen(item.CurrentHull) || HomeScope.IsHarborMachine(item) || Storage.InSalePile(item) || Precious.HasHome(item)) { return false; }
            var holder = item.Container;
            // Leave a reserved rack's existing crates alone. A haul already under way may still return its own crate.
            if (Storage.CargoRack(holder) && holder.Submarine == Storage.MapVessel && CargoSpace.Reserved) { return false; }
            if (holder != null && (holder.HasTag(Tags.DontTakeItems) || holder.GetComponent<ItemContainer>()?.RequiredItems.Count > 0)) { return false; }
            var room = item.CurrentHull ?? holder?.CurrentHull;
            return room != null && room.FireSources.Count == 0 && room.WaterPercentage < 30f && TakeGate.Judge(item) == PlayerFirstVerdict.Free;
        }

        /// <summary>How many of the pieces go into the empty box together (its slots, its rules, what stacks in it).</summary>
        private static int Capacity(ItemContainer box, List<Item> items)
        {
            if (box?.Inventory == null) { return 0; }
            int slots = box.MainContainerCapacity, takes = 0;
            foreach (var kind in items.Where(i => box.CanBeContained(i)).GroupBy(i => (i.Prefab, i.Quality, Alone: i.Condition > 0f && !i.IsFullCondition, Full: i.IsFullCondition)))
            {
                int stack = kind.Key.Alone ? 1 : Math.Max(1, Math.Min(kind.Key.Prefab.GetMaxStackSize(box.Inventory), box.GetMaxStackSize(0)));
                int n = Math.Min(kind.Count(), slots * stack);
                takes += n;
                slots -= (n + stack - 1) / stack;
                if (slots <= 0) { break; }
            }
            return takes;
        }

        /// <summary>
        /// The ammo keeper must not feed this empty crate to the deconstructor (AmmoStock.ScrapCrate): a haul uses it, or it is the
        /// last one at home a haul could use.
        /// </summary>
        internal static bool KeepsCrate(Item crate)
        {
            if (!On) { return false; }
            if (Claims(crate)) { return true; }
            foreach (var item in ItemScan.Tagged(CrateTag))
            {
                if (item != crate && item.OwnInventory != null && Usable(item)) { return false; }
            }
            return Usable(crate);
        }
    }
}
