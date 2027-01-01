using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Mining, aboard: the cutter, its fuel, room in the bags, a tank.</summary>
    internal sealed partial class AIObjectiveHaul
    {
        /// <summary>
        /// One thing at a time: room (what it doesn't need out there goes to the cabinets), a bag, the cutter and its
        /// tank, a good tank in the suit it wears, a spare. Without a cutter there is no mining; the rest is optional.
        /// </summary>
        private bool Prepare(double now)
        {
            if (prepare != null && subObjectives.Contains(prepare))
            {
                ClearJobs(prepare);
                return true;
            }
            prepare = null;
            if (suitUp != null && subObjectives.Contains(suitUp))
            {
                ClearJobs(suitUp);
                return true;
            }
            // R20 instance: this haul's readiness check
            if (now < nextReadyCheck) { return true; }
            nextReadyCheck = now + ReadyInterval;
            ClearJobs(null);
            if (character.Inventory is not CharacterInventory inv) { return false; }

            if (ClearOut("space")) { return true; }
            if (!skipped.Contains("bag") && Outfit.FindBag(character, now, queue.FirstOrDefault(Escort.IsAttachedMineral)?.Prefab ?? Outfit.Ore) is Item bag)
            {
                skipped.Add("bag");
                Haul.Log(character, $"背上 {bag.Name}（能裝礦的格子 {Outfit.Room(bag, Outfit.Ore)} 格）");
                Outfit.Reserve(bag, character, 90.0);
                return Start("背包", new AIObjectiveChangeClothes(character, objectiveManager, bag, InvSlotType.Bag));
            }
            // Only minerals need a tool; plants are picked by hand.
            Item cutter = null;
            if (queue.Any(i => Escort.IsAttachedMineral(i) && !Gathering.ByHand(i)))
            {
                if (PrepareCutter(now, out cutter)) { return true; }
                if (cutter == null && !queue.Any(i => Fetchable(i))) { return true; }
            }
            // The suit before its tank: that's the one to check.
            if (SuitUp()) { return true; }
            if (!skipped.Contains("suittank") && DivingGear.WornDivingGear(character, out float level) is Item gear && level < SuitTankGood && gear.GetComponent<ItemContainer>() is ItemContainer suit)
            {
                skipped.Add("suittank");
                return Start("潛水裝的氧氣瓶", Tank(suit, 80f, i => i.HasTag(Tags.OxygenSource)));
            }
            if (!skipped.Contains("spare") && Escort.SpareTank(character, SpareGood) == null)
            {
                skipped.Add("spare");
                return Start("備用氧氣瓶", new AIObjectiveGetItem(character, Tags.OxygenSource, objectiveManager, equip: false)
                {
                    AllowStealing = false,
                    SpeakIfFails = false,
                    ItemFilter = i => i.ConditionPercentage >= 80f && Loadout.RefillSource(character, i)
                });
            }
            // The cutter, the tanks and the bag took some of the room again.
            if (ClearOut("space2")) { return true; }
            if (DivingGear.WornDivingGear(character, out float air) != null && air < TankLow + 10f && Escort.SpareTank(character, SpareGood) == null)
            {
                // Out there it would turn around at once, and again, and again.
                Finish($"氧氣只剩 {air:0}%，船上沒有滿的氧氣瓶");
                return true;
            }
            ready = true;
            // Checked again after the next trip.
            skipped.Clear();
            skipped.Add("space");
            skipped.Add("space2");
            skipped.Add("bag");
            trips++;
            Haul.Log(character, $"準備好了（空位 {OutsideLoad.FreePlaces(character)} 格，{(cutter == null ? "徒手" : cutter.Name)}）→ 出去採礦（第 {trips} 趟，還有 {queue.Count(Escort.IsAttachedMineral)} 個）");
            return false;
        }

        /// <summary>Cutters that couldn't be fuelled after all: on to the next one.</summary>
        private readonly HashSet<Item> badCutters = new HashSet<Item>();

        /// <summary>
        /// A cutter, what it runs on and some to spare. From a cabinet, else lent by a crewmate, else asked for from a
        /// player. True: still at it (or given up). Without any: just the plants.
        /// </summary>
        private bool PrepareCutter(double now, out Item cutter)
        {
            bool Usable(Item i) => !badCutters.Contains(i) && Cutters.Score(character, i) > 0f;
            cutter = character.Inventory.FindAllItems(Usable, recursive: true).OrderByDescending(i => Cutters.Score(character, i)).FirstOrDefault();
            if (cutter == null)
            {
                if (skipped.Add("cutter") && Item.ItemList.Any(i => Cutters.IsSource(character, i) && Usable(i)))
                {
                    return Start("切割器", new AIObjectiveGetItem(character, Cutters.Tag, objectiveManager, equip: false)
                    {
                        AllowStealing = false,
                        SpeakIfFails = false,
                        ItemFilter = i => Usable(i) && (i.GetRootInventoryOwner() == character || Cutters.IsSource(character, i)),
                        GetItemPriority = i => Cutters.Score(character, i)
                    });
                }
                if (Lending.Request(character, "cutter", "切割器", Usable, now) != Lending.Reply.None) { return true; }
                string who = Lending.Holders(character, Cutters.Is);
                NoCutter(who == null ? "船上沒有能用的切割器" : $"切割器在 {who} 身上，沒借到");
                return finished;
            }
            var tool = cutter;
            if (!Cutters.Ready(tool))
            {
                if (Cutters.Reload(character, tool, keepOne: false) is string done)
                {
                    Haul.Log(character, done);
                    return true;
                }
                if (skipped.Add($"fuel{tool.ID}"))
                {
                    return Start($"{tool.Name} 的{Cutters.FuelName(tool)}", Fuel(tool, 20f));
                }
                Haul.Log(character, $"{Cutters.NotReady(tool)} → 換別的切割器", Color.Orange);
                badCutters.Add(tool);
                skipped.Remove("cutter");
                nextReadyCheck = 0;
                return true;
            }
            float seconds = queue.Where(i => Escort.IsAttachedMineral(i) && !Gathering.ByHand(i)).Sum(i => i.GetComponent<LevelResource>().DeattachDuration);
            int spares = Cutters.Spares(tool, seconds);
            int have = Cutters.CarriedFuel(character, tool).Count();
            if (have < spares && skipped.Add($"spare{have}"))
            {
                return Start($"{tool.Name} 備用的{Cutters.FuelName(tool)}", Fuel(tool, 60f));
            }
            return false;
        }

        /// <summary>One more of what the cutter runs on (it's put in once it's here).</summary>
        private AIObjectiveGetItem Fuel(Item tool, float min) =>
            new AIObjectiveGetItem(character, Cutters.FuelIds(tool).ToArray(), objectiveManager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                AllowStealing = false,
                SpeakIfFails = false,
                // Carried ones count as fetched through the same filter: only those there were none of before.
                ItemFilter = i => i.GetRootInventoryOwner() == character ? Cutters.CarriedFuel(character, tool).Contains(i) : Cutters.IsFuelSource(character, tool, i, min)
            };

        private void NoCutter(string why)
        {
            if (!queue.Any(i => Gathering.ByHand(i) || Haul.Loose(i)))
            {
                Finish(why);
                return;
            }
            plantsOnly = true;
            queue.RemoveAll(i => Escort.IsAttachedMineral(i) && !Gathering.ByHand(i));
            Haul.Log(character, $"{why} → 只採植物", Color.Orange);
            Speech.Say(character, Talk.Report, Topic.Escort, $"{why}，我先採不用工具的植物。", $"cwpplants{character.ID}", 60f);
        }

        /// <summary>Puts what it doesn't need out there into the cabinets, one by one, until there's room (once per step).</summary>
        private bool ClearOut(string step)
        {
            clutter.RemoveAll(i => i.Removed || i.GetRootInventoryOwner() != character);
            int missing = Mining.Settings.FreeSlots - OutsideLoad.FreePlaces(character);
            if (clutter.Count == 0 && missing > 0 && skipped.Add(step))
            {
                clutter.AddRange(OutsideLoad.NotNeeded(character, carried.Contains, null).Take(missing));
                foreach (var item in clutter) { leftBehind.Add(item); }
                Loadout.NotePutAway(character, clutter);
                if (clutter.Count > 0) { Haul.Log(character, $"出去前留空位（現在 {OutsideLoad.FreePlaces(character)} 格，要 {Mining.Settings.FreeSlots} 格）：先把 {string.Join("、", clutter.Select(i => i.Name).Distinct())} 收回櫃子，採完再補上"); }
            }
            if (clutter.Count == 0) { return false; }
            var next = clutter[0];
            clutter.RemoveAt(0);
            return Start("收東西", new AIObjectiveCleanupItem(next, character, objectiveManager) { PreferredContainer = Storage.ContainerFor(character, next)?.GetComponent<ItemContainer>() });
        }

        /// <summary>For gear only (see <see cref="Fuel"/>).</summary>
        private AIObjectiveContainItem Tank(ItemContainer into, float condition, Func<Item, bool> removeOld)
        {
            var fill = new AIObjectiveContainItem(character, Tags.OxygenSource, into, objectiveManager)
            {
                ItemCount = 1,
                ConditionLevel = condition,
                checkInventory = false,
                GetItemFetchPriority = i => Loadout.CanFetchFill(character, i, into, null, condition) ? 1f : 0f,
                RemoveExistingWhenNecessary = true,
                RemoveExistingPredicate = removeOld,
                AllowToFindDivingGear = false
            };
            if (into.HasSubContainers) { fill.TargetSlot = into.FindSuitableSubContainerIndex(Tags.OxygenSource); }
            return fill;
        }

        private bool Start(string what, AIObjective objective)
        {
            preparing = what;
            prepare = objective;
            bool Done()
            {
                RemoveSubObjective(ref prepare);
                nextReadyCheck = 0;
                return true;
            }
            AIObjective none = null;
            if (!TryAddSubObjective(ref none, () => objective, onCompleted: () => Done(), onAbandon: () =>
                {
                    Haul.Log(character, $"沒弄到{preparing}", Color.Orange);
                    Done();
                }))
            {
                prepare = null;
            }
            return true;
        }
    }
}
