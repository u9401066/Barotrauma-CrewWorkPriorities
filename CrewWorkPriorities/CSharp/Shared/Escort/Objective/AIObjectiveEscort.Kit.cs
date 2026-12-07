using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Aboard: the kit (air, weapon and ammo, cutter, bag, medicine) and the chores while waiting.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        private Job PickChore(double now, KitNeed missing)
        {
            haul.RemoveWhere(i => i.Removed || i.GetRootInventoryOwner() != character);
            if (haul.Count > 0 && WorldState.Holds(Cond.Peace) && !DamageControl.Active && character.Inventory != null)
            {
                if (stow != null && stowTarget != null && haul.Contains(stowTarget)) { return Job.Unload; }
                var item = haul.FirstOrDefault(i => !(itemCooldown.TryGetValue(i, out double until) && now < until));
                if (item != null)
                {
                    stowTarget = item;
                    return Job.Unload;
                }
            }
            if (missing != null)
            {
                kitNeed = missing;
                return Job.Kit;
            }
            if (MakeSpace(now))
            {
                stowTarget = haul.FirstOrDefault();
                return stowTarget != null ? Job.Unload : Job.None;
            }
            return Job.None;
        }

        /// <summary>What a reinforcement still fetches before going out. Checked by cwp:selftest.</summary>
        internal static bool RushKit(string key) => key == "suittank" || key == "gun" || key.StartsWith("weapon") || key.StartsWith("ammo");

        /// <summary>The first piece of kit the bot lacks that is aboard and not waiting out a failed trip.</summary>
        private KitNeed NextKit(double now)
        {
            if (job == Job.Kit && kitObjective != null && kitNeed != null) { return kitNeed; }
            if (now < kitCheckUntil) { return cachedNeed; }
            kitCheckUntil = now + KitCheckInterval;
            lastNeeds = BuildNeeds();
            cachedNeed = null;
            foreach (var need in lastNeeds)
            {
                if (need.Have() >= need.Count) { continue; }
                // Sent out as reinforcement: air, a gun and rounds; the rest of the kit would cost the minute that counts.
                if (Auto && !RushKit(need.Key)) { continue; }
                if (kitBackoff.TryGetValue(need.Key, out var backoff) && now < backoff.NextTry) { continue; }
                if (!Aboard(need, now))
                {
                    // Not to be had from a cabinet: whoever isn't using theirs brings it (nothing to do here meanwhile).
                    if (need.Borrow != null && character.CurrentHull != null && RoomFor(need)) { Lending.Request(character, need.Key, need.Label, need.Borrow, now); }
                    continue;
                }
                // No slot for it: vanilla would take it into the hands and drop what's there (the gun), then go back for that.
                if (!RoomFor(need) && !MakeRoom(need))
                {
                    kitBackoff[need.Key] = (now + NoRoomBackoff, backoff.Failures + 1);
                    if (Note($"noroom{need.Key}", now, 600.0))
                    {
                        Escort.Log(character, $"身上沒空位放 {need.Label}（口袋和背包都滿了，也找不到背包）→ 先不帶，有空位再拿", Color.Orange);
                    }
                    continue;
                }
                cachedNeed = need;
                break;
            }
            return cachedNeed;
        }

        /// <summary>Room for the next piece of kit in a backpack slot or a bag (a tank swap or a bag to wear needs none).</summary>
        private bool RoomFor(KitNeed need)
        {
            if (need.Fill != null || need.Wear != null) { return true; }
            var item = need.Specific ?? need.Sample;
            return item == null || Pockets.HasRoomFor(character, item);
        }

        /// <summary>
        /// The kit doesn't fit: first what it is meant to carry goes into its bags, then the stray things in its slots
        /// (not loadout, not kit, not a weapon or diving gear, nothing a player handed over) go back to the cabinets
        /// before it sets out. False if nothing can be freed.
        /// </summary>
        private bool MakeRoom(KitNeed need)
        {
            // Stray things already on their way back to the cabinets: the room comes once they're put away.
            if (haul.Any(i => !i.Removed && i.GetRootInventoryOwner() == character)) { return true; }
            if (Pockets.PackNow(character) > 0 && RoomFor(need)) { return true; }
            if (character.Inventory is not CharacterInventory inv) { return false; }
            var kept = Tidy.KeptFor(character);
            // One spare tank goes along (the fullest); more of them are just weight.
            var spare = inv.FindAllItems(IsSpareTank, recursive: true).OrderByDescending(i => i.ConditionPercentage).FirstOrDefault();
            var clutter = new List<Item>();
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any) { continue; }
                var item = inv.GetItemAt(i);
                if (item == null || haul.Contains(item) || Tidy.IsGiven(item, character)) { continue; }
                bool surplusTank = item.HasTag(Tags.OxygenSource) && item != spare;
                if (!surplusTank && (kept.Contains(item) || IsKit(item) || Weapons.IsWeapon(item) || DivingGear.IsDivingGear(item) || item.HasTag(Tags.OxygenSource)))
                {
                    continue;
                }
                clutter.Add(item);
            }
            if (clutter.Count == 0) { return false; }
            foreach (var item in clutter) { haul.Add(item); }
            Escort.Log(character, $"身上放不下 {need.Label}：先把 {string.Join("、", clutter.Select(i => i.Name).Distinct())} 收回櫃子");
            return true;
        }

        private bool Aboard(KitNeed need, double now)
        {
            if (need.Specific != null) { return Armory.IsLoose(need.Specific); }
            if (need.Wear != null) { return !need.Wear.Removed && need.Wear.GetRootInventoryOwner() is not Character; }
            if (aboard.TryGetValue(need.Key, out var cached) && now < cached.Until)
            {
                need.Sample = cached.Sample;
                return cached.Found;
            }
            bool found;
            Item sample = null;
            if (need.Fill != null)
            {
                found = Escort.SpareTank(character, need.FillCondition) != null ||
                    Item.ItemList.Any(i => !i.Removed && !i.Illegitimate && i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= need.FillCondition && ShelfTank(i));
            }
            else
            {
                sample = Item.ItemList.FirstOrDefault(i => !i.Removed && !i.Illegitimate && i.HasIdentifierOrTags(need.Ids) && i.GetRootInventoryOwner() is not Character && need.Source(i));
                found = sample != null;
            }
            need.Sample = sample;
            aboard[need.Key] = (found, now + AboardCacheTime, sample);
            return found;
        }

        private bool ShelfTank(Item i) =>
            Loadout.IsRestockSource(i, character) && i.GetRootInventoryOwner() is not Character &&
            (i.Container == null || i.Container.GetComponent<Pickable>() == null);

        /// <summary>A gun that isn't loaded is only worth switching to with this much ammo within reach (one full magazine).</summary>
        private const float MinAmmoToSwitch = 0.5f;

        /// <summary>Seconds of cutting a helper should have fuel for (a full bag of minerals).</summary>
        private const float EscortCutting = 60f;

        private AIObjective CreateKitObjective(KitNeed need)
        {
            if (need.Wear != null)
            {
                Outfit.Reserve(need.Wear, character, 90.0);
                return new AIObjectiveChangeClothes(character, objectiveManager, need.Wear, InvSlotType.Bag);
            }
            if (need.Specific != null)
            {
                return new AIObjectiveGetItem(character, need.Specific, objectiveManager, equip: false)
                {
                    MustBeSpecificItem = true,
                    AllowStealing = false,
                    SpeakIfFails = false
                };
            }
            if (need.Fill != null)
            {
                var swap = new AIObjectiveContainItem(character, Tags.OxygenSource, need.Fill, objectiveManager)
                {
                    ItemCount = 1,
                    ConditionLevel = need.FillCondition,
                    RemoveExistingWhenNecessary = true,
                    RemoveExistingPredicate = need.RemoveOld,
                    AllowToFindDivingGear = false,
                    AllowDangerousPressure = true
                };
                if (need.Fill.HasSubContainers) { swap.TargetSlot = need.Fill.FindSuitableSubContainerIndex(Tags.OxygenSource); }
                return swap;
            }
            return new AIObjectiveGetItem(character, need.Ids, objectiveManager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = false,
                TakeWholeStack = need.WholeStack,
                // Vanilla counts what it carries through the same filter: a source filter that excludes carried items
                // ("on a shelf") never counts the one it just took, and it picks up more until its pockets are full.
                ItemFilter = i => i.GetRootInventoryOwner() == character || need.Source(i),
                GetItemPriority = need.Score
            };
        }

        private void KitDone(KitNeed need, bool completed)
        {
            RemoveSubObjective(ref kitObjective);
            double now = Timing.TotalTime;
            float have = need.Have();
            kitCheckUntil = 0.0;
            JobDone();
            aboard.Remove(need.Key);
            if (have > kitStartMeasure)
            {
                kitBackoff.Remove(need.Key);
                if (!gotten.TryGetValue(need.Key, out var times)) { gotten[need.Key] = times = new List<double>(); }
                times.RemoveAll(t => now - t > RegetWindow);
                times.Add(now);
                if (times.Count > MaxRegets)
                {
                    // Got it again and again: something keeps taking it away (no room, tidying, a swap in the hands).
                    times.Clear();
                    kitBackoff[need.Key] = (now + RegetBackoff, 1);
                    Escort.Log(character, $"{need.Label} 一直拿到又不見（身上放不下或被收走）→ {RegetBackoff / 60:0} 分鐘內不再拿", Color.Orange);
                    return;
                }
                Escort.Log(character, $"拿到 {need.Label}（{have:0.#}/{need.Count:0.#}）");
                if (need.Specific != null) { RetireReplaced(need); }
                LoadGun();
                StashHands();
                return;
            }
            kitBackoff.TryGetValue(need.Key, out var backoff);
            int failures = backoff.Failures + 1;
            kitBackoff[need.Key] = (now + KitRetry * (1 << Math.Min(failures - 1, 3)), failures);
            Escort.Log(character, $"沒拿到 {need.Label}{(completed ? "" : "（路線不通或被拿走）")}，{KitRetry * (1 << Math.Min(failures - 1, 3)):0} 秒後再試", Color.Orange);
        }
    }
}
