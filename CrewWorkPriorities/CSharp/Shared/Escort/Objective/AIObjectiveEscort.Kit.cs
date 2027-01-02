using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Aboard: the kit (air, weapon and ammo, cutter, bag, medicine) and the chores while waiting. 2.20.7: what it got for
    /// the kit is claimed on the carry ledger while this order lasts (tidying puts it back a minute after the order ends).
    /// </summary>
    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>The kit cached for this order was chosen for the dry walk into a mission station.</summary>
        private bool stationKit;

        /// <summary>Shelf work and voluntary restocking stop together for a fight or damage control.</summary>
        private static bool CanSortKit => WorldState.Holds(Cond.Peace) && !DamageControl.Active;

        private Job PickChore(double now, KitNeed missing)
        {
            haul.RemoveWhere(i => i.Removed || i.GetRootInventoryOwner() != character);
            // A pending unload only goes ahead of a station departure when it has to free a slot.
            bool unload = !stationKit || missing == null || !RoomFor(missing);
            if (unload && haul.Count > 0 && CanSortKit && character.Inventory != null)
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
            if (!LeftAsIs && MakeSpace(now))
            {
                stowTarget = haul.FirstOrDefault();
                return stowTarget != null ? Job.Unload : Job.None;
            }
            return Job.None;
        }

        /// <summary>What a reinforcement still fetches before going out. Checked by cwp:selftest.</summary>
        internal static bool RushKit(string key) => key == "suittank" || key == "gun" || key.StartsWith("weapon") || key.StartsWith("ammo");

        /// <summary>
        /// 2.26.2: a player is at its gear, or has changed it since he gave this order: what it lacks is as he wants it. What he handed it
        /// before the order is no such thing: the order itself asks for the rest of the kit.
        /// </summary>
        private bool LeftAsIs => Armory.LeftBe(character, Auto ? double.NegativeInfinity : created) != null;

        /// <summary>Do not delay a dry crossing for a spare or scooter. Keep worn air, weapons and the role's supplies.</summary>
        internal static bool ForStationWalk(string key) => key is not ("sparetank" or "scooter");

        /// <summary>The first piece of kit the bot lacks that is aboard and not waiting out a failed trip.</summary>
        private KitNeed NextKit(double now)
        {
            // Only the air it breathes goes on then. A fetch under way is dropped with its job, no failure.
            bool left = LeftAsIs;
            bool dry = missionStation != null && DryStationWalk(Charge);
            if (dry != stationKit)
            {
                stationKit = dry;
                kitCheckUntil = 0.0;
                // The active objective closes over the old need and its original quantity. Re-evaluate it before
                // assigning a different one, but never interrupt the oxygen swap on the suit being worn.
                if (kitObjective != null && kitNeed?.Fill == null) { RemoveSubObjective(ref kitObjective); }
            }
            if (reserveDose == null && reserveNeed != null && (!double.IsNaN(excursionStart) || !StillRequested()))
            {
                if (kitNeed == reserveNeed) { RemoveSubObjective(ref kitObjective); }
                kitCheckUntil = 0.0;
                ForgetReserve();
            }
            if (job == Job.Kit && kitObjective != null && kitNeed != null && (!left || kitNeed.Fill != null)) { return kitNeed; }
            // R20 instance: this escort objective's cached kit need
            if (now < kitCheckUntil) { return left && cachedNeed?.Fill == null ? null : cachedNeed; }
            kitCheckUntil = now + KitCheckInterval;
            lastNeeds = BuildNeeds(dry);
            cachedNeed = null;
            blockedDose = null;
            foreach (var need in lastNeeds)
            {
                if (need.Count <= 0f) { continue; }
                if (need.Have() >= need.Count || (left && need.Fill == null)) { continue; }
                // Sent out as reinforcement: air, a gun and rounds; the rest of the kit would cost the minute that counts.
                if (Auto && !RushKit(need.Key)) { continue; }
                if (kitBackoff.TryGetValue(need.Key, out var backoff) && now < backoff.NextTry) { continue; }
                // Vanilla is fetching diving gear or a tank for it right now (find safety, a go-to's gear check): its air has
                // one owner. Both at once, the escort's fetch was given up twice and backed off a minute (2.20.5, 22:03).
                if (need.Fill != null && AirTaken(now)) { continue; }
                if (!Aboard(need, now))
                {
                    // Not to be had from a cabinet: whoever isn't using theirs brings it (nothing to do here meanwhile).
                    if (need.Borrow != null && character.CurrentHull != null && RoomFor(need)) { Lending.Request(character, need.Key, need.Label, need.Borrow, now); }
                    continue;
                }
                // No slot for it: vanilla would take it into the hands and drop what's there (the gun), then go back for that.
                if (!RoomFor(need) && !Rearrange(need, now))
                {
                    if (Role == EscortRole.Medic && need.Supply != null && need.Sample != null &&
                        ItemCatalog.Of(need.Sample)?.IsMedicine == true) { blockedDose ??= need; }
                    if (Note($"noroom{need.Key}", now, 600.0))
                    {
                        Escort.Log(character, $"身上沒空位放 {need.Label}（口袋和背包都滿了，也找不到背包）→ 先不帶，有空位再拿", Color.Orange);
                    }
                    continue;
                }
                rearrangeAfter.Remove(need.Key);
                cachedNeed = need;
                break;
            }
            if (!left && cachedNeed == null) { cachedNeed = VolunteerDose(now); }
            return cachedNeed;
        }

        /// <summary>Room for the next piece of kit in a backpack slot or a bag (a tank swap or a bag to wear needs none).</summary>
        private bool RoomFor(KitNeed need)
        {
            if (need.Fill != null || need.Wear != null) { return true; }
            if (need.Specific != null) { return FitsMain(character, need.Specific); }
            return need.Sample == null || Pockets.HasRoomFor(character, need.Sample);
        }

        private bool Aboard(KitNeed need, double now)
        {
            if (need.Specific != null) { return Armory.IsLoose(need.Specific); }
            if (need.Wear != null) { return !need.Wear.Removed && need.Wear.GetRootInventoryOwner() is not Character; }
            if (aboard.TryGetValue(need.Key, out var cached) && now < cached.Until)
            {
                if (!cached.Found || need.Fill != null) { return cached.Found; }
                if (AvailableKit(need, cached.Sample))
                {
                    need.Sample = cached.Sample;
                    return true;
                }
            }
            bool found;
            Item sample = null;
            if (need.Fill != null)
            {
                found = Loadout.CarriedFill(character, need.Fill, null, need.FillCondition) != null ||
                    Item.ItemList.Any(i => !i.Removed && i.HasTag(Tags.OxygenSource) && ShelfTank(i) &&
                        Loadout.CanFetchFill(character, i, need.Fill, null, need.FillCondition));
            }
            else
            {
                // A filter may name several equivalent supplies. The first one in the world can be the wrong
                // size or have the wrong tags for a dedicated pocket. Keep it only if nothing fits.
                foreach (var item in Item.ItemList)
                {
                    if (!AvailableKit(need, item)) { continue; }
                    sample ??= item;
                    if (!Pockets.HasRoomFor(character, item)) { continue; }
                    sample = item;
                    break;
                }
                found = sample != null;
            }
            need.Sample = sample;
            aboard[need.Key] = (found, now + AboardCacheTime, sample);
            return found;
        }

        private bool ShelfTank(Item i) =>
            Loadout.IsRestockSource(i, character) && i.GetRootInventoryOwner() is not Character && Storage.MayTakeFrom(i.Container);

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
            var sample = need.Specific ?? need.Sample;
            if (sample != null && need.Specific == null && (need.ForMedic || !FitsMain(character, sample))) { return ReachKit(need, sample); }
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
                    checkInventory = false, // The parent already checked carried units with the filter below.
                    GetItemFetchPriority = i => Loadout.CanFetchFill(character, i, need.Fill, null, need.FillCondition) ? 1f : 0f,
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
                ItemFilter = i => i.GetRootInventoryOwner() == character || (FitsMain(character, i) && AvailableKit(need, i)),
                GetItemPriority = need.Score
            };
        }

        private void KitDone(KitNeed need, bool completed)
        {
            RemoveSubObjective(ref kitObjective);
            double now = GameClock.Now;
            float have = need.Have();
            CollectedReserve(need);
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
                ClaimKit(need);
                if (need.Specific != null) { RetireReplaced(need); }
                LoadGun();
                StashHands();
                AmmoFetchEnded(need);
                return;
            }
            AmmoFetchEnded(need);
            // Held or undressed by a player on the way: no failure either.
            if (LeftAsIs) { return; }
            kitBackoff.TryGetValue(need.Key, out var backoff);
            // The tank swap gave way to vanilla's own (find safety took over): not a failure, look again shortly.
            if (need.Fill != null && AirTaken(now))
            {
                kitBackoff[need.Key] = (now + 5.0, backoff.Failures);
                return;
            }
            int failures = backoff.Failures + 1;
            kitBackoff[need.Key] = (now + KitRetry * (1 << Math.Min(failures - 1, 3)), failures);
            Escort.Log(character, $"沒拿到 {need.Label}{(completed ? "" : "（路線不通或被拿走）")}，{KitRetry * (1 << Math.Min(failures - 1, 3)):0} 秒後再試", Color.Orange);
        }

        /// <summary>What it carries for this piece of kit is claimed on the carry ledger while this escort order lasts and it still is kit.</summary>
        private void ClaimKit(KitNeed need)
        {
            if (need.Has == null || character.Inventory == null) { return; }
            var self = this;
            var bot = character;
            foreach (var item in character.Inventory.FindAllItems(i => need.Has(i), recursive: true))
            {
                var it = item;
                CarryLedger.Claim(bot, it, "陪同", $"陪同裝備：{need.Label}", () => Escort.Of(bot) == self && self.IsKit(it), mayPack: true);
            }
        }
    }
}
