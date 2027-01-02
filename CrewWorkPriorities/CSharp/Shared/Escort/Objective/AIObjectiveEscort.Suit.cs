using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Getting a diving suit.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        // WatchStuck also uses noSuitUntil. A change of destination must not erase its path backoff.
        private double missingGearUntil;

        /// <summary>Only the two occupied rooms are read. Vanilla still checks the path between them for diving gear.</summary>
        internal static bool DryEscortFloor(bool wetRoom, bool immersed, float water, float oxygen, float pressure) =>
            !wetRoom && !immersed && water < 10f && oxygen >= 30f && pressure <= 0f;

        internal static bool WalkToStation(bool connected, bool fromDry, bool toDry) => connected && fromDry && toDry;

        private bool DryStationWalk(Character charge)
        {
            if (character.CurrentHull is not Hull from || charge?.CurrentHull is not Hull to ||
                from.Removed || to.Removed || from.Submarine is not { Removed: false } || to.Submarine is not { Removed: false } ||
                to.Submarine.Info?.Type is not (SubmarineType.Outpost or SubmarineType.OutpostModule)) { return false; }
            static bool Dry(Character c, Hull h) => DryEscortFloor(h.IsWetRoom,
                c.AnimController?.InWater != false || c.AnimController.HeadInWater, h.WaterPercentage, h.OxygenPercentage, h.LethalPressure);
            return WalkToStation(from.Submarine == to.Submarine || from.Submarine.IsConnectedTo(to.Submarine),
                Dry(character, from), Dry(charge, to));
        }

        /// <summary>A dry crossing can resume after a missing suit, even when the leader kept their suit on.</summary>
        internal static bool ClearSuitWait(double now, double hold, double missingGear) => hold > now && hold == missingGear;

        /// <summary>Use the diver's low-air warning as the minimum at the hatch, even after the kit window closes.</summary>
        internal static bool ExitGearReady(bool needsProtection, bool ratedSuitWorn, float connectedAir) =>
            !needsProtection || (ratedSuitWorn && connectedAir >= OwnTankLow);

        private bool Rated(Item suit) => suit != null && !suit.Removed && suit.Condition > 0f && suit.HasTag(Tags.HeavyDivingGear) &&
            AIObjectiveFindDivingGear.IsSuitablePressureProtection(suit, Tags.HeavyDivingGear, character);

        private bool ReadyForWater()
        {
            var worn = DivingGear.WornDivingGear(character, out float air);
            return ExitGearReady(character.NeedsAir && !character.IsImmuneToPressure, Rated(worn), air);
        }

        /// <summary>Gear changes belong aboard. A leader inside an undocked wreck can still require a swim.</summary>
        private bool NeedsSuit(double now)
        {
            if (character.CurrentHull == null || !HomeScope.IsHome(character.Submarine)) { return false; }
            if (DryStationWalk(Charge) || ReadyForWater())
            {
                if (ClearSuitWait(now, noSuitUntil, missingGearUntil)) { noSuitUntil = suitRetry = missingGearUntil = 0.0; }
                return false;
            }
            var charge = Charge;
            if (charge == null || TeamRecalled || Supplies.IsLeaving(character)) { return false; }
            if (!SeaRoute(charge) && !(charge.CurrentHull == null || charge.AnimController?.InWater == true ||
                HumanAIController.HasDivingSuit(charge, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false))) { return false; }
            if (job == Job.Suit && suitUp != null) { return true; }
            return now >= suitRetry && now >= noSuitUntil;
        }

        // An oxygen bottle in a general pocket of a multi-slot suit cannot feed the diver.
        private static float SuitTank(Item suit)
        {
            if (suit?.GetComponent<ItemContainer>() is not ItemContainer slot || slot.Inventory == null) { return 0f; }
            int? index = DivingGear.OxygenSlot(slot);
            return slot.Inventory.AllItems.Where(i => i.HasTag(Tags.OxygenSource) && (!index.HasValue || slot.Inventory.IsInSlot(i, index.Value)))
                .Select(i => i.ConditionPercentage).DefaultIfEmpty(0f).Max();
        }

        /// <summary>
        /// Prefer a rated suit with air. An empty one is worth fetching only to fit a tank, not to replace another
        /// empty rated suit. At home the station's suits count too, but only for a bot in the station
        /// (<see cref="HomeScope.MayWear(Item, Character)"/>), and the near side of the docking hatch first.
        /// </summary>
        private Item PickSuit(bool needAir)
        {
            Item best = null;
            float bestScore = float.MaxValue;
            var ai = HumanAIController;
            var worn = DivingGear.WornDivingGear(character, out _);
            Item empty = null;
            float emptyScore = float.MaxValue;
            foreach (var item in Item.ItemList)
            {
                if (!Rated(item) || badSuits.Contains(item) || item == worn) { continue; }
                if (item.GetRootInventoryOwner() is Character owner)
                {
                    if (owner == character)
                    {
                        if (SuitTank(item) >= OwnTankLow) { return item; }
                        empty = item;
                        emptyScore = float.NegativeInfinity;
                    }
                    continue;
                }
                var root = item.RootContainer ?? item;
                if (HomeScope.NotOurs(item) || !HomeScope.IsHome(root.Submarine) || root.CurrentHull == null || !HomeScope.MayWear(item, character)) { continue; }
                if (Outfit.IsReserved(item, character) || Armory.IsLocked(item, character) || Precious.IsPrecious(item)) { continue; }
                if (ai != null && ai.UnreachableHulls.Contains(root.CurrentHull)) { continue; }
                float score = SuitChoice.Cost(character, item);
                // Across the docking hatch counts 30 m farther: the one on this side first.
                if (root.Submarine != character.Submarine) { score += HomeScope.SamePlaceBonus; }
                if (SuitTank(item) < OwnTankLow)
                {
                    if (score < emptyScore) { empty = item; emptyScore = score; }
                }
                else if (score < bestScore)
                {
                    best = item;
                    bestScore = score;
                }
            }
            return best ?? (needAir ? null : empty);
        }

        private void NoSuit(double now, string why)
        {
            suitRetry = now + 30.0;
            missingGearUntil = noSuitUntil = now + 60.0;
            if (Note("nosuit", now))
            {
                Speech.Say(character, Talk.Help, Topic.Escort, $"{Charge?.DisplayName}，我找不到能用的潛水衣，沒辦法跟你出去！", $"cwpescortnosuit{character.ID}", 60f);
                Escort.Log(character, $"跟不上：{why} → 先回去工作，1 分鐘後再試", Color.Orange);
            }
        }

        /// <summary>Top-up time can expire while getting dressed. Finish a usable tank through the existing kit owner.</summary>
        private bool RefillBeforeExit(Item worn, double now)
        {
            var target = worn.GetComponent<ItemContainer>();
            if (target == null) { return false; }
            if (kitObjective == null || kitNeed?.Fill != target)
            {
                var fill = SuitFill(target, departing: true);
                if ((kitBackoff.TryGetValue(fill.Key, out var backoff) && now < backoff.NextTry) || AirTaken(now) || !Aboard(fill, now)) { return false; }
                ClearJobs();
                kitNeed = fill;
            }
            job = Job.Kit;
            ActKit();
            return true;
        }

        private void ActSuit()
        {
            double now = GameClock.Now;
            if (!NeedsSuit(now)) { ClearJobs(); JobDone(); return; }
            var worn = DivingGear.WornDivingGear(character, out _);
            bool needAir = Rated(worn);
            if (needAir && suitUp == null && RefillBeforeExit(worn, now)) { return; }
            ClearJobs(Job.Suit);
            if (suitUp != null && !subObjectives.Contains(suitUp)) { suitUp = null; }
            if (suitUp != null && now - suitStarted > SuitLimit)
            {
                Escort.Log(character, $"拿 {suitTarget?.Name} 超過 {SuitLimit:0} 秒還沒穿上（卡住？）→ 換一件", Color.Orange);
                if (suitTarget != null) { badSuits.Add(suitTarget); }
                RemoveSubObjective(ref suitUp);
                suitTarget = null;
                JobDone();
                return;
            }
            if (suitUp == null)
            {
                suitTarget = PickSuit(needAir);
                if (suitTarget == null)
                {
                    badSuits.Clear();
                    NoSuit(now, "船上找不到能用的潛水衣（都有人穿、上鎖或拿不到）");
                    JobDone();
                    return;
                }
                suitStarted = now;
                var root = suitTarget.RootContainer ?? suitTarget;
                Escort.Log(character, $"還沒穿潛水衣 → 去拿 {suitTarget.Name}（{(root != suitTarget ? root.Name + " @ " : "")}{Storage.HullName(root.CurrentHull)}，氧氣 {SuitTank(suitTarget):0}%）");
            }
            var suit = suitTarget;
            Outfit.Reserve(suit, character, 30.0);
            TryAddSubObjective(ref suitUp,
                () => new AIObjectiveGetItem(character, suit, objectiveManager, equip: true)
                {
                    MustBeSpecificItem = true,
                    AllowStealing = false,
                    SpeakIfFails = false,
                    AllowToFindDivingGear = false,
                    AllowDangerousPressure = true,
                    Wear = true,
                    EquipSlotType = InvSlotType.OuterClothes | InvSlotType.InnerClothes | InvSlotType.Head
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref suitUp);
                    kitCheckUntil = 0.0;
                    JobDone();
                    if (DivingGear.WornDivingGear(character, out _) != suit) { badSuits.Add(suit); return; }
                    Escort.Log(character, $"穿好 {suit.Name}（氧氣 {SuitTank(suit):0}%）");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref suitUp);
                    badSuits.Add(suit);
                    suitTarget = null;
                    JobDone();
                    Escort.Log(character, $"沒拿到 {suit.Name}（路線不通或被拿走）→ 換一件", Color.Orange);
                });
        }
    }
}
