using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What to pick up or mine, and what it brings home.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        private Item PickLoot(double now)
        {
            if (!Escort.Settings.Collect || character.Inventory == null) { return null; }
            Item best = null;
            float bestScore = float.MaxValue;
            bool full = false;
            foreach (var item in Escort.LootNear(Charge, Escort.Settings.CollectRange, now))
            {
                if (itemCooldown.TryGetValue(item, out double until) && now < until) { continue; }
                if (Escort.ClaimedByOther(item, character)) { continue; }
                if (!CanStore(item))
                {
                    full = true;
                    continue;
                }
                float score = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (score < bestScore)
                {
                    best = item;
                    bestScore = score;
                }
            }
            if (best == null && full && Note("full", now))
            {
                Speech.Say(character, Talk.Report, Topic.Escort, $"{Charge.DisplayName}，我的背包滿了，撿不下了。", $"cwpescortfull{character.ID}", 60f);
                Escort.Log(character, "背包滿了，旁邊的東西撿不下", Color.Orange);
            }
            return best;
        }

        private Item PickMineral(double now)
        {
            if (!Escort.Settings.Mine || !Escort.Settings.Collect) { return null; }
            // Plants need no tool; without one that cuts they're all it gathers.
            bool cutter = Cutter(ready: true) != null;
            Item best = null;
            float bestScore = float.MaxValue;
            float limit = MineReach * MineReach;
            var theirs = ChargeCutting();
            foreach (var item in Escort.MineralsNear(Charge, Escort.Settings.CollectRange))
            {
                if (!cutter && !Gathering.ByHand(item)) { continue; }
                if (itemCooldown.TryGetValue(item, out double until) && now < until) { continue; }
                if (Escort.ClaimedByOther(item, character)) { continue; }
                // The player commands; the assistant mines. Only the one the player is cutting right now is left to them.
                if (item == theirs || ChargesMineral(item)) { continue; }
                // What comes off has to go somewhere: a backpack slot or a bag.
                // A dedicated slot or partial stack for this ore says nothing about the next mineral.
                float score = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (score > limit || score >= bestScore || !Pockets.HasRoomFor(character, item) || !Visible(item)) { continue; }
                best = item;
                bestScore = score;
            }
            return best;
        }

        /// <summary>A clear line to the mineral (or to just in front of it: it sits against the rock).</summary>
        private bool Visible(Item item)
        {
            if (character.CanSeeTarget(item)) { return true; }
            Vector2 toBot = character.WorldPosition - item.WorldPosition;
            if (toBot.LengthSquared() < 1f) { return true; }
            Vector2 front = item.WorldPosition + Vector2.Normalize(toBot) * 60f;
            return Submarine.CheckVisibility(ConvertUnits.ToSimUnits(character.WorldPosition), ConvertUnits.ToSimUnits(front),
                ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;
        }

        /// <summary>
        /// The mineral the charge is cutting right now (a cutting tool in hand, aimed at it): the escort takes the others
        /// rather than both cutting the same one.
        /// </summary>
        private Item ChargeCutting()
        {
            var charge = Charge;
            if (charge == null || !charge.HeldItems.Any(i => i != null && i.HasTag(CuttingEquipment))) { return null; }
            Vector2 aim = charge.CursorWorldPosition;
            Item best = null;
            float bestDistance = ChargeMineral * ChargeMineral;
            foreach (var item in Escort.MineralsNear(charge, Escort.Settings.CollectRange))
            {
                float d = Vector2.DistanceSquared(item.WorldPosition, aim);
                if (d >= bestDistance) { continue; }
                best = item;
                bestDistance = d;
            }
            return best;
        }

        private void TrackCharge(double now)
        {
            chargeTrack.Enqueue((now, Charge.WorldPosition));
            while (chargeTrack.Count > 0 && now - chargeTrack.Peek().Time > SiteWindow + 1.0) { chargeTrack.Dequeue(); }
        }

        /// <summary>
        /// The charge has stopped somewhere (stayed within a few metres for a few seconds) or holds a cutting tool
        /// (mining themselves): the place to mine. On the way there the helper just keeps up.
        /// </summary>
        private bool ChargeOnSite(double now)
        {
            var charge = Charge;
            if (charge.HeldItems.Any(i => i != null && i.HasTag(CuttingEquipment))) { return true; }
            if (chargeTrack.Count == 0 || now - chargeTrack.Peek().Time < SiteWindow) { return false; }
            Vector2 here = charge.WorldPosition;
            return chargeTrack.All(p => Vector2.DistanceSquared(p.Pos, here) < SiteRadius * SiteRadius);
        }

        private bool CanStore(Item item)
        {
            var inv = character.Inventory;
            if (inv == null) { return false; }
            if (Pockets.HasRoomFor(character, item)) { return true; }
            if (item.AllowedSlots.Contains(InvSlotType.Any)) { return inv.CanBePut(item); }
            // Hands only (artifacts and the like): there must be a free pair of hands or room to put the tools away.
            return inv.CanBePut(item) || character.HeldItems.All(h => h.AllowedSlots.Contains(InvSlotType.Any) && inv.IsAnySlotAvailable(h));
        }

        /// <summary>The best one it carries; ready also when it has a spare to put in.</summary>
        private RepairTool Cutter(bool ready)
        {
            var item = (ready ? Cutters.Carried(character, ready: true) : null) ?? Cutters.Carried(character, ready: false);
            if (item == null) { return null; }
            if (ready && !Cutters.Ready(item))
            {
                if (Cutters.Reload(character, item) is not string done) { return null; }
                Escort.Log(character, done);
            }
            return item.GetComponent<RepairTool>();
        }

        private void SetPick(Item item)
        {
            if (pickTarget == item) { return; }
            Escort.Release(pickTarget, character);
            pickTarget = item;
            Escort.Claim(item, character);
        }

        private void SetMine(Item item)
        {
            if (mineTarget == item) { return; }
            Escort.Release(mineTarget, character);
            mineTarget = item;
            Escort.Claim(item, character);
        }

        private bool TakePick()
        {
            var item = pickTarget;
            if (item == null || !Escort.IsLoose(item) || character.AIController is not HumanAIController ai || character.Inventory == null) { return false; }
            bool taken = ai.TakeItem(item, character.Inventory, equip: false, wear: false, dropOtherIfCannotMove: false, allowSwapping: false, storeUnequipped: true);
            // Backpack slots full: straight into the bag it wears.
            if (!taken) { taken = Pockets.TryPack(character, item); }
            if (!taken && !item.AllowedSlots.Contains(InvSlotType.Any))
            {
                taken = ai.TakeItem(item, character.Inventory, equip: true, wear: false, dropOtherIfCannotMove: false, allowSwapping: false, storeUnequipped: true);
            }
            if (!taken) { return false; }
            haul.Add(item);
            Escort.Log(character, $"撿起 {item.Name}{(Escort.IsMineral(item) ? "（礦物）" : "")}（這趟共 {haul.Count} 件）");
            return true;
        }

        /// <summary>Whatever ended up in the inventory out there that wasn't there when it left counts as haul (picked up or handed over).</summary>
        private void TrackHaul()
        {
            if (character.Inventory == null) { return; }
            var items = character.Inventory.FindAllItems(recursive: true);
            if (!departureTaken)
            {
                departureTaken = true;
                departure.Clear();
                departure.UnionWith(items);
                return;
            }
            if (!Escort.IsAway(Charge)) { return; }
            foreach (var item in items)
            {
                // Tanks swapped in and out of the suit or handed over aren't loot.
                if (departure.Contains(item) || haul.Contains(item) || IsKit(item) || DivingGear.IsDivingGear(item) || item.HasTag(Tags.OxygenSource)) { continue; }
                if (!LootSlot(item)) { continue; }
                haul.Add(item);
            }
        }

        /// <summary>
        /// Where picked-up things end up: a slot of the bot's own, or a bag it left with. Not what appears inside a gun,
        /// a magazine or a tool (every shot spawns a new round in the magazine), nor the contents of something picked
        /// up (they go wherever it goes).
        /// </summary>
        private bool LootSlot(Item item)
        {
            if (item.ParentInventory == character.Inventory) { return true; }
            var parent = item.Container;
            return parent != null && parent.ParentInventory == character.Inventory && departure.Contains(parent) &&
                parent.AllowedSlots.Contains(InvSlotType.Bag) && !Weapons.IsWeapon(parent) && parent.GetComponent<RepairTool>() == null;
        }
    }
}
