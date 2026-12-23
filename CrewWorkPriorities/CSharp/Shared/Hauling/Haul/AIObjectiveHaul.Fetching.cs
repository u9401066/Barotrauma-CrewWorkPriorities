using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Out to the next thing and taking it.</summary>
    internal sealed partial class AIObjectiveHaul
    {
        /// <summary>Out there and not getting anywhere for this long: first the other way of steering, then the next item.</summary>
        private const float StallTime = 12f;
        private const float StallRange = 400f;
        /// <summary>What can't be reached takes what lies around it along: it isn't reachable either.</summary>
        private const float SkipRange = 1000f;
        private Item stallItem;
        private Vector2 stallAnchor;
        private float stalledFor;
        private bool otherSteering;

        /// <summary>
        /// Only the time in the water counts, and bobbing in and out of a hatch doesn't start it over (the sub-objectives
        /// are replaced each time, so they can't keep count). True: gave up on it.
        /// </summary>
        private bool Stalled(Item item, float deltaTime)
        {
            if (stallItem != item)
            {
                stallItem = item;
                otherSteering = false;
                stallAnchor = character.WorldPosition;
                stalledFor = 0f;
            }
            if (Vector2.DistanceSquared(character.WorldPosition, stallAnchor) > StallRange * StallRange)
            {
                stallAnchor = character.WorldPosition;
                stalledFor = 0f;
            }
            if (character.CurrentHull == null) { stalledFor += deltaTime; }
            if (stalledFor < StallTime) { return false; }
            stalledFor = 0f;
            if (!otherSteering)
            {
                otherSteering = true;
                RemoveSubObjective(ref fetch);
                return false;
            }
            stallItem = null;
            ClearJobs(null);
            // From far off the first tries say nothing about the vein (12-24: four pieces given up 17 s after the hatch, got by the next bot).
            if (!IsSalvage && TryLater(item, SkipRange)) { return true; }
            double until = GameClock.Now + ItemCooldown;
            int near = 0;
            foreach (var i in queue)
            {
                if (Vector2.DistanceSquared(i.WorldPosition, item.WorldPosition) > SkipRange * SkipRange) { continue; }
                failed[i] = until;
                near++;
            }
            failed[item] = until;
            Haul.Log(character, $"游不到 {item.Name}（離 {Vector2.Distance(character.WorldPosition, item.WorldPosition) / 100f:0} 公尺，直線和照路點都試過）→ 跳過{(near > 1 ? $"它和旁邊的 {near - 1} 件" : "")}", Color.Orange);
            return true;
        }

        private void Fetch(Item item, float deltaTime)
        {
            if (ClearingOut()) { return; }
            if (character.CurrentHull == null || Escort.IsExit(character.CurrentHull))
            {
                if (Vector2.DistanceSquared(character.WorldPosition, item.WorldPosition) < CutRange * CutRange) { stalledFor = 0f; }
                else if (Stalled(item, deltaTime)) { return; }
            }
            // Out to it: a suit first if it lies in the water or in another sub, then through a way out.
            bool itemOut = IsSalvage || item.CurrentHull == null || !HomeScope.IsHome(item.Submarine);
            if (itemOut && SuitUp()) { return; }
            if (character.CurrentHull != null && item.Submarine != character.Submarine &&
                !(item.Submarine != null && character.Submarine != null && character.Submarine.IsConnectedTo(item.Submarine)) &&
                Vector2.DistanceSquared(character.WorldPosition, item.WorldPosition) > 450f * 450f)
            {
                ClearJobs(leave);
                var target = item;
                TryAddSubObjective(ref leave,
                    () => new AIObjectiveLeaveSub(character, objectiveManager, () => target.WorldPosition, null, $"去搬 {target.Name}（{Where(target)}）"),
                    onCompleted: () => RemoveSubObjective(ref leave),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref leave);
                        failed[target] = GameClock.Now + ItemCooldown;
                    });
                return;
            }
            if (Escort.IsAttachedMineral(item))
            {
                Cut(item, deltaTime);
                return;
            }
            ClearJobs(fetch);
            if (fetch != null && fetchTarget != item) { RemoveSubObjective(ref fetch); }
            fetchTarget = item;
            var it = item;
            // 2.22.7 (K3): a salvaged item in a cabinet or on a body is reached at its holder (its own position may be stale).
            ISpatialEntity at = IsSalvage && it.GetRootInventoryOwner() is ISpatialEntity holder ? holder : it;
            TryAddSubObjective(ref fetch,
                () => new AIObjectiveEscortReach(character, objectiveManager, at, () => character.CanInteractWith(it), () => Take(it), !IsSalvage && Vector2.DistanceSquared(character.WorldPosition, it.WorldPosition) < StallRange * StallRange ? NearTimeout : FetchTimeout) { PathOutside = otherSteering },
                onCompleted: () => RemoveSubObjective(ref fetch),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref fetch);
                    failed[it] = GameClock.Now + ItemCooldown;
                    Haul.Log(character, $"拿不到 {it.Name}（{Where(it)}，游不過去或被擋住）→ 先搬別的", Color.Orange);
                });
        }

        /// <summary>Just out of a hatch and not clear of it yet: that first (<see cref="AIObjectiveLeaveSub.Clearing"/>).</summary>
        private bool ClearingOut()
        {
            if (leave == null || !subObjectives.Contains(leave) || !leave.Clearing) { return false; }
            ClearJobs(leave);
            return true;
        }

        /// <summary>Aboard without a diving suit: gets one (true while it does).</summary>
        private bool SuitUp()
        {
            if (!Aboard || !character.NeedsAir) { return false; }
            // Immune to pressure still needs to breathe: a mask will do for them.
            bool immune = character.IsImmuneToPressure;
            if (immune ? HumanAIController.HasDivingGear(character)
                : HumanAIController.HasDivingSuit(character, 0f, requireOxygenTank: true, requireSuitablePressureProtection: false))
            {
                suitFailures = 0;
                return false;
            }
            ClearJobs(suitUp);
            // R20 instance: this haul's suit retry
            if (GameClock.Now < nextSuit) { return true; }
            TryAddSubObjective(ref suitUp, () => new AIObjectiveFindDivingGear(character, needsDivingSuit: !immune, objectiveManager),
                onCompleted: () => RemoveSubObjective(ref suitUp),
                onAbandon: () =>
                {
                    // Vanilla gives up at the first locker it can't reach or take from; the next try picks again.
                    string report = SuitReport();
                    RemoveSubObjective(ref suitUp);
                    nextSuit = GameClock.Now + SuitRetry;
                    suitFailures++;
                    Haul.Log(character, $"沒拿到潛水衣（第 {suitFailures} 次{(suitFailures < MaxSuitFailures ? $"，{SuitRetry:0} 秒後再試" : "")}）：{report}", Color.Orange);
                    if (suitFailures >= MaxSuitFailures) { Finish("拿不到能用的潛水衣"); }
                });
            return true;
        }

        private const double SuitRetry = 6.0;
        private const int MaxSuitFailures = 3;
        private double nextSuit;
        private int suitFailures;

        /// <summary>What it was after, and why each suit aboard can or can't be taken (for the log).</summary>
        private string SuitReport()
        {
            var target = suitUp?.getDivingGear?.TargetItem;
            string after = target == null ? "沒挑到目標" :
                $"要拿 {target.Container?.Name ?? target.Name}@{Storage.HullName(target.CurrentHull)}（離 {Vector2.Distance(target.WorldPosition, character.WorldPosition) / 100f:0.0} 公尺，{(character.CanInteractWith(target.Container ?? target, checkLinked: false) ? "碰得到" : "碰不到")}）";
            var why = new Dictionary<string, int>();
            foreach (var i in Item.ItemList)
            {
                if (i.Removed || !i.HasTag(Tags.HeavyDivingGear) || !WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine)) { continue; }
                string reason = i.GetRootInventoryOwner() is Character c ? $"{c.Name} 身上" :
                    character.IsItemTakenBySomeoneElse(i) ? "別人要拿" :
                    i.Illegitimate ? "贓物" :
                    !i.IsInteractable(character) || i.Container?.IsInteractable(character) == false ||
                        i.Container?.GetComponent<ItemContainer>()?.HasRequiredItems(character, addMessage: false) == false ? "櫃子打不開" :
                    !AIObjectiveFindDivingGear.IsSuitablePressureProtection(i, Tags.HeavyDivingGear, character) ? "深度不夠" :
                    $"可拿@{Storage.HullName(i.CurrentHull)}";
                why[reason] = why.TryGetValue(reason, out int n) ? n + 1 : 1;
            }
            return $"{after}；在 {Storage.HullName(character.CurrentHull)}；船上的潛水衣：{(why.Count == 0 ? "沒有" : string.Join("、", why.Select(p => $"{p.Key} {p.Value}")))}";
        }

        private bool Take(Item item)
        {
            if (character.AIController is not HumanAIController ai || character.Inventory is not CharacterInventory inv) { return false; }
            // 2.22.7 review (salvage-5): at the moment of taking too (the parent's Act waits while the fetch runs): a salvage
            // item a player had within 60 s, or someone else took, leaves the list.
            if (IsSalvage && SalvageGone(item))
            {
                queue.Remove(item);
                return true;
            }
            bool taken;
            if (Haul.HandsOnly(item))
            {
                // Tools out of the hands first (into a slot or a bag), never dropped out here.
                foreach (var held in character.HeldItems.ToList())
                {
                    if (held == null || held == item) { continue; }
                    if (!character.TryPutItemInAnySlot(held) && !Pockets.TryPack(character, held)) { return false; }
                }
                taken = ai.TakeItem(item, inv, equip: true, wear: false, dropOtherIfCannotMove: false, allowSwapping: false, storeUnequipped: true);
            }
            else
            {
                taken = ai.TakeItem(item, inv, equip: false, wear: false, dropOtherIfCannotMove: false, allowSwapping: false, storeUnequipped: true) || Pockets.TryPack(character, item);
            }
            if (!taken || item.GetRootInventoryOwner() != character) { return false; }
            queue.Remove(item);
            TakeUp(item);
            Haul.Log(character, $"拿起 {item.Name}{(Haul.HandsOnly(item) ? "（要用手拿，先送回船上）" : "")}｜{Status}");
            return true;
        }
    }
}
