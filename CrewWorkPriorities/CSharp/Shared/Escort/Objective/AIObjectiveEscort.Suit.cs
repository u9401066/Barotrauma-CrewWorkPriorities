using Barotrauma;
using Microsoft.Xna.Framework;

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

        /// <summary>Aboard our sub (or in our station joined to it), about to go out, with no suit on (pressure-proof bots and ones already suited don't).</summary>
        private bool NeedsSuit(double now)
        {
            if (character.CurrentHull == null || !HomeScope.IsHome(character.Submarine)) { return false; }
            if (DryStationWalk(Charge))
            {
                if (ClearSuitWait(now, noSuitUntil, missingGearUntil)) { noSuitUntil = suitRetry = missingGearUntil = 0.0; }
                return false;
            }
            if (character.IsImmuneToPressure || !character.NeedsAir) { return false; }
            // Wearing one: a tank it lacks is the kit's (or vanilla's) to fetch.
            if (HumanAIController.HasDivingSuit(character, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false)) { return false; }
            // Only for the water: not to follow the charge through a docking hatch into an outpost or another sub.
            var charge = Charge;
            if (charge == null || !(charge.CurrentHull == null || charge.AnimController.InWater ||
                HumanAIController.HasDivingSuit(charge, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false))) { return false; }
            if (job == Job.Suit && suitUp != null) { return true; }
            return now >= suitRetry && now >= noSuitUntil;
        }

        private static float SuitTank(Item suit) => SuitChoice.Air(suit);

        /// <summary>
        /// The suit to put on: the nearest one aboard nobody wears or has reserved, that this bot may open; one in a
        /// flooded room (the airlock the charge just left through), without air or not rated for this depth only if
        /// nothing better is left. At home the station's suits too, but only for a bot in the station
        /// (<see cref="HomeScope.MayWear(Item, Character)"/>), and the near side of the docking hatch first.
        /// </summary>
        private Item PickSuit()
        {
            Item best = null;
            float bestScore = float.MaxValue;
            var ai = HumanAIController;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Condition <= 0f || !item.HasTag(Tags.HeavyDivingGear) || badSuits.Contains(item)) { continue; }
                if (item.GetRootInventoryOwner() is Character owner)
                {
                    // One it carries already: just put it on.
                    if (owner == character) { return item; }
                    continue;
                }
                var root = item.RootContainer ?? item;
                if (HomeScope.NotOurs(item) || !HomeScope.IsHome(root.Submarine) || root.CurrentHull == null || !HomeScope.MayWear(item, character)) { continue; }
                if (Outfit.IsReserved(item, character) || Armory.IsLocked(item, character) || Precious.IsPrecious(item)) { continue; }
                if (ai != null && ai.UnreachableHulls.Contains(root.CurrentHull)) { continue; }
                float score = SuitChoice.Cost(character, item);
                if (!AIObjectiveFindDivingGear.IsSuitablePressureProtection(item, Tags.HeavyDivingGear, character)) { score += 5000f; }
                // Across the docking hatch counts 30 m farther: the one on this side first.
                if (root.Submarine != character.Submarine) { score += HomeScope.SamePlaceBonus; }
                if (score < bestScore)
                {
                    best = item;
                    bestScore = score;
                }
            }
            return best;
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

        private void ActSuit()
        {
            ClearJobs(Job.Suit);
            double now = GameClock.Now;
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
                suitTarget = PickSuit();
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
                    JobDone();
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
