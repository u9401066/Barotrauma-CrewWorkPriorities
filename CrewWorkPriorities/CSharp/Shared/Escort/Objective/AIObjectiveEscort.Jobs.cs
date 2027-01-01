using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Doing the job picked: getting out of danger, kit, treating, dragging, loot, mining, air.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        private void ActAvoid()
        {
            ClearJobs(Job.Avoid);
            var to = avoidTo;
            if (avoid != null && (!subObjectives.Contains(avoid) || avoid.Target != to)) { RemoveSubObjective(ref avoid); }
            if (to == null)
            {
                JobDone();
                return;
            }
            TryAddSubObjective(ref avoid,
                () => new AIObjectiveGoTo(to, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 60f)
                {
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                    // Between a ruin's modules waypoints are in no room: "outside" to vanilla, which gave up at once.
                    AllowGoingOutside = character.Submarine?.Info?.IsRuin == true,
                    // Vanilla calls it there about a metre short: that can still be in it.
                    requiredCondition = () => Hazards.At(character) == null
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref avoid);
                    JobDone();
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref avoid);
                    avoidTo = null;
                    JobDone();
                });
        }

        private void ActKit()
        {
            var need = kitNeed;
            if (need == null) { ClearJobs(); return; }
            if (kitObjective != null && !subObjectives.Contains(kitObjective)) { kitObjective = null; }
            if (kitObjective == null && ((need.ForMedic && (need != reserveNeed || !double.IsNaN(excursionStart) || !StillRequested())) ||
                need.Have() >= need.Count || (kitBackoff.TryGetValue(need.Key, out var backoff) && GameClock.Now < backoff.NextTry)))
            {
                if (need == reserveNeed && reserveDose == null) { ForgetReserve(); }
                ClearJobs();
                kitCheckUntil = 0.0;
                JobDone();
                return;
            }
            ClearJobs(Job.Kit);
            if (kitObjective != null && need.Fill == null && need.Wear == null && need.Have() >= need.Count)
            {
                // Got enough: stop before vanilla goes on picking up more of the same.
                KitDone(need, true);
                return;
            }
            // The last main slot may have filled on the way. A fresh pass can approach the right pocket directly.
            if (kitObjective is AIObjectiveGetItem get && get.TargetItem is Item target && target.GetRootInventoryOwner() != character &&
                (!FitsMain(character, target) || (need.Specific == null && !AvailableKit(need, target))))
            {
                RemoveSubObjective(ref kitObjective);
                aboard.Remove(need.Key);
                kitCheckUntil = 0.0;
                JobDone();
                return;
            }
            if (kitObjective == null && !RoomFor(need))
            {
                if (need == reserveNeed) { ForgetReserve(); }
                // Still no slot (the stray things couldn't be put away yet): wait instead of juggling it through the hands.
                // Capacity can change on the very next pack, even while a previous trip would still be cooling.
                aboard.Remove(need.Key);
                kitCheckUntil = 0.0;
                JobDone();
                return;
            }
            if (kitObjective == null) { kitStartMeasure = need.Have(); }
            TryAddSubObjective(ref kitObjective, () => CreateKitObjective(need),
                onCompleted: () => KitDone(need, true),
                onAbandon: () => KitDone(need, false));
        }

        private void ActTreat()
        {
            var patient = treatTarget;
            if (treat != null && treat.Target != patient)
            {
                LetGo(treat.Target);
                RemoveSubObjective(ref treat);
            }
            if (treat != null && !subObjectives.Contains(treat)) { treat = null; }
            // A rescuer can arrive between the field decision and the first treatment tick.
            // A player carrying a downed charge still permits the original alongside rescue.
            if (patient == null || patient.Removed || patient.IsDead ||
                (treat == null && (CoolingDown(patient, GameClock.Now) ||
                    (Casualty.Bedside(patient) is Character hand && hand != character) ||
                    (!Players.Helpless(patient) && !CanAttend(patient, GameClock.Now)))))
            {
                ClearJobs();
                JobDone();
                return;
            }
            ClearJobs(Job.Treat);
            Escort.NoteTreating(patient, character);
            if (treat == null) { BeginCare(patient); }
            if (treat == null) { Escort.Log(character, $"治療 {patient.Name}（生命 {AIObjectiveRescueAll.GetVitalityFactor(patient):0}%{(patient.IsIncapacitated ? "，倒地" : "")}{(Triage.Describe(patient) is string left ? $"，{left}" : "")}）"); }
            TryAddSubObjective(ref treat, () => new AIObjectiveRescue(character, patient, objectiveManager),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref treat);
                    // Done for now: don't start another round of the same check on the next frame.
                    treatCooldown[patient] = GameClock.Now + 5.0;
                    JobDone();
                    Escort.Log(character, $"{patient.Name} 處理好了（生命 {AIObjectiveRescueAll.GetVitalityFactor(patient):0}%）");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref treat);
                    LetGo(patient);
                    JobDone();
                    if (WatchDressing(patient)) { return; }
                    treatCooldown[patient] = GameClock.Now + TreatCooldown;
                    if (patient == Charge && patient.IsIncapacitated) { Escort.GaveUpTreating(patient); }
                    Escort.Log(character, $"沒辦法繼續治療 {patient.Name}（{TreatCooldown:0} 秒後再看）", Color.Orange);
                });
        }

        private void ActDrag()
        {
            if (drag != null && !subObjectives.Contains(drag)) { drag = null; }
            if (drag == null && GameClock.Now < dragRetry)
            {
                ClearJobs();
                JobDone();
                return;
            }
            ClearJobs(Job.Drag);
            var patient = drag?.Patient ?? dragTarget ?? Charge;
            if (drag == null && !evacuate)
            {
                Escort.Log(character, $"{patient.Name} 倒地沒人能就地救{(Triage.Describe(patient) is string left ? $"（{left}）" : "")} → 拖回船上");
                Speech.Say(character, Talk.Alert, Topic.Escort, patient == Charge ? $"{patient.DisplayName} 倒下了，我把他拖回船上！" : $"{Charge.DisplayName}，{patient.DisplayName} 倒下了，我先把他拖回船上！",
                    $"cwpescortdrag{character.ID}", null, Speech.LifeWarning, 30f);
            }
            TryAddSubObjective(ref drag, () => new AIObjectiveOutsideRescue(character, objectiveManager, patient) { ByEscort = true, UnderFire = evacuate },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref drag);
                    dragRetry = GameClock.Now + 5.0;
                    JobDone();
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref drag);
                    LetGo(patient);
                    dragRetry = GameClock.Now + 10.0;
                    JobDone();
                });
            // Its checks (patient recovered, enemy close, timeout, air) run in GetPriority, which a sub-objective doesn't get.
            drag?.GetPriority();
        }

        private void ActPickup()
        {
            var item = pickTarget;
            if (item == null || !Escort.IsLoose(item)) { ClearJobs(); nextEval = 0.0; return; }
            ClearJobs(Job.Pickup);
            if (reach != null && (!subObjectives.Contains(reach) || reach.Target != item)) { RemoveSubObjective(ref reach); }
            TryAddSubObjective(ref reach,
                () => new AIObjectiveEscortReach(character, objectiveManager, item, () => character.CanInteractWith(item), TakePick, 30f),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref reach);
                    SetPick(null);
                    JobDone();
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref reach);
                    itemCooldown[item] = GameClock.Now + ItemCooldown;
                    SetPick(null);
                    JobDone();
                });
        }

        private void ActMine()
        {
            var item = mineTarget;
            bool byHand = Gathering.ByHand(item);
            var cutter = byHand ? null : Cutter(ready: true);
            // Picked by hand it's in the bot's inventory before this one reports back.
            if (item != null && item.GetRootInventoryOwner() == character && mine != null && subObjectives.Contains(mine)) { return; }
            if (item == null || !Escort.IsAttachedMineral(item) || (cutter == null && !byHand)) { ClearJobs(); nextEval = 0.0; return; }
            ClearJobs(Job.Mine);
            if (mine != null && (!subObjectives.Contains(mine) || mine.Mineral != item)) { RemoveSubObjective(ref mine); }
            if (mine == null) { Escort.Log(character, byHand ? $"徒手採 {item.Name}" : $"用 {cutter.Item.Name} 採 {item.Name}"); }
            TryAddSubObjective(ref mine,
                () => AIObjectiveGather.Create(character, objectiveManager, item, cutter),
                onCompleted: () =>
                {
                    bool ours = mine?.Ours ?? false;
                    RemoveSubObjective(ref mine);
                    SetMine(null);
                    JobDone();
                    if (item.GetRootInventoryOwner() == character)
                    {
                        haul.Add(item);
                        Escort.Log(character, $"徒手採到 {item.Name}（這趟共 {haul.Count} 件）");
                    }
                    else { Escort.Log(character, ours ? $"{item.Name} 採下來了" : $"{item.Name} 不在岩壁上了（別人採的）"); }
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref mine);
                    itemCooldown[item] = GameClock.Now + ItemCooldown;
                    SetMine(null);
                    JobDone();
                });
        }

        private void ActGiveAir()
        {
            var charge = airTarget ?? Charge;
            if (reach != null && (!subObjectives.Contains(reach) || reach.Target != charge)) { RemoveSubObjective(ref reach); }
            if (reach == null && GameClock.Now < giveAirUntil)
            {
                ClearJobs();
                JobDone();
                return;
            }
            ClearJobs(Job.GiveAir);
            TryAddSubObjective(ref reach,
                () => new AIObjectiveEscortReach(character, objectiveManager, charge,
                    () => Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition) < HandRange * HandRange && character.CanSeeTarget(charge),
                    () => GiveAir(charge), 30f, HandRange * 0.6f),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref reach);
                    JobDone();
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref reach);
                    giveAirUntil = Math.Max(giveAirUntil, GameClock.Now + 15.0);
                    JobDone();
                });
        }

        private void ActUnload()
        {
            var item = stowTarget;
            if (stow != null && (!subObjectives.Contains(stow) || stowing != item)) { RemoveSubObjective(ref stow); }
            if (item == null || item.Removed || item.GetRootInventoryOwner() != character || !haul.Contains(item) ||
                (stow == null && itemCooldown.TryGetValue(item, out double until) && GameClock.Now < until))
            {
                if (item != null && (item.Removed || item.GetRootInventoryOwner() != character)) { haul.Remove(item); }
                ClearJobs();
                JobDone();
                return;
            }
            ClearJobs(Job.Unload);
            stowing = item;
            TryAddSubObjective(ref stow, () => StowObjective(item),
                onCompleted: () => Stowed(item),
                onAbandon: () => Stowed(item));
        }

        private void Stowed(Item item)
        {
            RemoveSubObjective(ref stow);
            stowing = null;
            JobDone();
            bool stashed = stashIn.Remove(item);
            if (item.Removed || item.GetRootInventoryOwner() != character)
            {
                haul.Remove(item);
                strays.Remove(item);
                // Vanilla's move drops the item on the floor when no container takes it.
                string where = item.Container != null ? $"收進 {item.Container.Name}" : item.ParentInventory == null ? $"放在地上（{item.CurrentHull?.DisplayName.Value ?? "?"}，沒有櫃子收得下）" : "收好了";
                Escort.Log(character, $"{item.Name} {where}（還有 {haul.Count} 件）", item.Container != null ? Color.LightGreen : Color.Orange);
                return;
            }
            itemCooldown[item] = GameClock.Now + ItemCooldown * 5;
            haul.Remove(item);
            if (stashed) { stashFailed.Add(item); }
            Escort.Log(character, $"找不到地方放 {item.Name}，先帶在身上", Color.Orange);
        }
    }
}
