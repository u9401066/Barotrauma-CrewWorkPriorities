using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
namespace CrewWorkPriorities
{
    /// <summary>Acting on the job picked: one sub-objective at a time.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        // ---------------------------------------------------------------- acting

        /// <summary>
        /// A sub-objective finished or gave up: decide again right away (Act re-evaluates on the same frame) instead of
        /// rebuilding the same errand from the stale job until the next priority sort.
        /// </summary>
        private void JobDone()
        {
            job = Job.None;
            nextEval = 0.0;
        }

        public override void Act(float deltaTime)
        {
            if (!Config.IsAuthority || !Config.Enabled || !Escort.Settings.Enabled) { return; }
            // Priorities are only sorted once a second; the errands change faster than that.
            Evaluate(Timing.TotalTime);
            if (Charge == null || Charge.Removed) { ClearJobs(); return; }
            if (job != Job.Follow) { ForceWalkTemporarily = false; }
            WatchStuck(Timing.TotalTime);
            // In the way of the charge's cutter or gun: nothing else until it's out of the line.
            if (StepAside(deltaTime) || KeepApart(deltaTime)) { return; }
            switch (job)
            {
                case Job.Suit: ActSuit(); break;
                case Job.Avoid: ActAvoid(); break;
                case Job.Follow: ActFollow(deltaTime); break;
                case Job.Kit: ActKit(); break;
                case Job.Treat: ActTreat(); break;
                case Job.Drag: ActDrag(); break;
                case Job.Hold:
                    ClearJobs();
                    SteeringManager.Reset();
                    break;
                case Job.Pickup: ActPickup(); break;
                case Job.Mine: ActMine(); break;
                case Job.GiveAir: ActGiveAir(); break;
                case Job.Unload: ActUnload(); break;
                case Job.Home: ActHome(); break;
                default: ClearJobs(); break;
            }
        }

        /// <summary>Drops every sub-objective except the one for the current job (one thing at a time).</summary>
        private void ClearJobs(Job keep = Job.None)
        {
            if (keep != Job.Follow)
            {
                RemoveSubObjective(ref follow);
                EndExit();
            }
            if (keep != Job.Kit) { RemoveSubObjective(ref kitObjective); }
            if (keep != Job.Treat && treat != null)
            {
                LetGo(treat.Target);
                RemoveSubObjective(ref treat);
            }
            if (keep != Job.Drag && drag != null)
            {
                LetGo(drag.Patient);
                RemoveSubObjective(ref drag);
            }
            if (keep != Job.Pickup && keep != Job.GiveAir) { RemoveSubObjective(ref reach); }
            if (keep != Job.Mine) { RemoveSubObjective(ref mine); }
            if (keep != Job.Unload) { RemoveSubObjective(ref stow); }
            if (keep != Job.Home) { RemoveSubObjective(ref home); }
            if (keep != Job.Suit) { RemoveSubObjective(ref suitUp); }
            if (keep != Job.Avoid) { RemoveSubObjective(ref avoid); }
            if (keep != Job.Pickup) { SetPick(null); }
            if (keep != Job.Mine) { SetMine(null); }
        }

        /// <summary>
        /// Removing a rescue or a drag from the list doesn't run its cleanup: let go of the patient (vanilla never does on
        /// its own, and keeps the CPR pose that locks movement).
        /// </summary>
        private void LetGo(Character patient)
        {
            if (patient != null && character.SelectedCharacter == patient) { character.DeselectCharacter(); }
        }

        private bool IsRearGuard
        {
            get
            {
                if (Role != EscortRole.Guard) { return false; }
                var guards = Escort.TeamOf(Charge).Where(e => e.Role == EscortRole.Guard).ToList();
                return guards.Count > 1 && guards.All(e => e.character.ID <= character.ID);
            }
        }

        private AIObjectiveGoTo EnsureFollow()
        {
            if (follow != null && !subObjectives.Contains(follow)) { follow = null; }
            if (follow != null || Timing.TotalTime < followRetry) { return follow; }
            int index = Math.Max(0, Escort.TeamOf(Charge).OrderBy(e => e.character.ID).ToList().FindIndex(e => e == this));
            TryAddSubObjective(ref follow,
                () => new AIObjectiveGoTo(Charge, character, objectiveManager, repeat: true, getDivingGearIfNeeded: true, priorityModifier: 1f)
                {
                    CloseEnough = Rand.Range(80f, 100f),
                    // The last of several guards stays farther back and covers the rear.
                    CloseEnoughMultiplier = Math.Min(1f + index * Rand.Range(0.8f, 1f), 4f) + (IsRearGuard ? 2f : 0f),
                    ExtraDistanceOutsideSub = 100f,
                    ExtraDistanceWhileSwimming = 100f,
                    AllowGoingOutside = true,
                    IgnoreIfTargetDead = true,
                    IsFollowOrder = true,
                    Mimic = true,
                    DialogueIdentifier = AIObjectiveGoTo.DialogCannotReachPlace
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref follow);
                    followRetry = Timing.TotalTime + 5.0;
                    double now = Timing.TotalTime;
                    if (!HumanAIController.HasDivingSuit(character) && character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine))
                    {
                        noSuitUntil = now + 60.0;
                        if (Note("nosuit", now))
                        {
                            Speech.Say(character, Talk.Help, Topic.Escort, $"{Charge?.DisplayName}，我找不到能用的潛水衣，沒辦法跟你出去！", $"cwpescortnosuit{character.ID}", 60f);
                            Escort.Log(character, "跟不上：找不到潛水衣（或氧氣瓶）→ 先回去工作，1 分鐘後再試", Color.Orange);
                        }
                    }
                });
            return follow;
        }

        private void ActFollow(float deltaTime)
        {
            ClearJobs(Job.Follow);
            var charge = Charge;
            // Vanilla only finds the way from a room to someone out in the water within 5 m of the hull (it swims to the
            // nearest gap); farther out it plans a path it never finds and stands there ("沒法到那兒！"). So first out
            // through a way out: the one the charge took, or the nearest to them.
            if (NeedsWayOut(charge))
            {
                RemoveSubObjective(ref follow);
                ActExit(deltaTime);
                return;
            }
            EndExit();
            bool outside = character.CurrentHull == null && charge.CurrentHull == null;
            // Out of sight: along the route they swam (Travel.FollowOutside).
            var goTo = EnsureFollow();
            // In open water a straight swim (the level's waypoints often don't reach where the charge is).
            if (goTo != null && character.CurrentHull == null) { goTo.UsePathingOutside = !(outside && (Trail.InSight(character, charge) || Detour(charge))); }
            ForceWalkTemporarily = goTo != null && !goTo.ShouldRun(true);
            if (goTo != null && goTo.IsCloseEnough) { Scooters.PutAway(character, charge); }
        }

        private const double DetourTime = 15.0;
        private double noDetourUntil;

        /// <summary>
        /// The waypoint path to a charge out of sight is far longer than the way to them (the points around them aren't
        /// connected to ours): it leads through half the level, and vanilla heads for whichever point it sees on it, 200 m
        /// off. Straight for them instead, around the rock as it comes.
        /// </summary>
        private bool Detour(Character charge)
        {
            double now = Timing.TotalTime;
            if (now < noDetourUntil) { return true; }
            if (!Travel.FarRound(character, charge.WorldPosition, out float limit)) { return false; }
            float straight = Vector2.Distance(character.WorldPosition, charge.WorldPosition);
            noDetourUntil = now + DetourTime;
            PathSteering.ResetPath();
            if (Note("detour", now, 60.0)) { Escort.Log(character, $"照路點去找 {charge.Name} 要繞超過 {limit / 100f:0} 公尺（直線 {straight / 100f:0} 公尺）→ 不繞，直接游過去"); }
            return true;
        }

        private AIObjectiveLeaveSub leave;
        private Hull lastChargeHull;
        private double leaveRetry;

        /// <summary>Aboard (suited, or not needing a suit) while the charge is away and too far for vanilla's gap seeking.</summary>
        private bool NeedsWayOut(Character charge)
        {
            if (charge == null || character.CurrentHull == null || !WorldState.IsCrewSub(character.Submarine) || !Escort.IsAway(charge)) { return false; }
            // Docked to where the charge is: the docking hatch joins the paths.
            if (charge.Submarine != null && character.Submarine.IsConnectedTo(charge.Submarine)) { return false; }
            return Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition) > 450f * 450f;
        }

        private void EndExit() => RemoveSubObjective(ref leave);

        /// <summary>Out through the exit the charge took (the last room of ours they were in), else the one nearest to them.</summary>
        private void ActExit(float deltaTime)
        {
            if (leave != null && !subObjectives.Contains(leave)) { leave = null; }
            if (leave == null && Timing.TotalTime < leaveRetry)
            {
                // No way out found a moment ago: let vanilla try meanwhile.
                var goTo = EnsureFollow();
                ForceWalkTemporarily = goTo != null && !goTo.ShouldRun(true);
                return;
            }
            ForceWalkTemporarily = false;
            var charge = Charge;
            TryAddSubObjective(ref leave,
                () => new AIObjectiveLeaveSub(character, objectiveManager, () => Charge?.WorldPosition ?? character.WorldPosition,
                    () => Escort.IsExit(lastChargeHull) ? lastChargeHull : null,
                    $"{charge.Name} 已經在外面（{Vector2.Distance(character.WorldPosition, charge.WorldPosition) / 100f:0} 公尺）"),
                onCompleted: () => RemoveSubObjective(ref leave),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref leave);
                    leaveRetry = Timing.TotalTime + 15.0;
                });
        }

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
            if (kitObjective == null && (need.Have() >= need.Count || (kitBackoff.TryGetValue(need.Key, out var backoff) && Timing.TotalTime < backoff.NextTry)))
            {
                ClearJobs();
                kitCheckUntil = 0.0;
                JobDone();
                return;
            }
            ClearJobs(Job.Kit);
            if (kitObjective != null && !subObjectives.Contains(kitObjective)) { kitObjective = null; }
            if (kitObjective != null && need.Fill == null && need.Wear == null && need.Have() >= need.Count)
            {
                // Got enough: stop before vanilla goes on picking up more of the same.
                KitDone(need, true);
                return;
            }
            if (kitObjective == null && !RoomFor(need))
            {
                // Still no slot (the stray things couldn't be put away yet): wait instead of juggling it through the hands.
                kitBackoff.TryGetValue(need.Key, out var wait);
                kitBackoff[need.Key] = (Timing.TotalTime + 15.0, wait.Failures);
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
            if (patient == null || patient.Removed || patient.IsDead ||
                (treat == null && treatCooldown.TryGetValue(patient, out double until) && Timing.TotalTime < until))
            {
                ClearJobs();
                JobDone();
                return;
            }
            ClearJobs(Job.Treat);
            Escort.NoteTreating(patient);
            if (treat == null) { Escort.Log(character, $"治療 {patient.Name}（生命 {AIObjectiveRescueAll.GetVitalityFactor(patient):0}%{(patient.IsIncapacitated ? "，倒地" : "")}{(Triage.Describe(patient) is string left ? $"，{left}" : "")}）"); }
            TryAddSubObjective(ref treat, () => new AIObjectiveRescue(character, patient, objectiveManager),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref treat);
                    // Done for now: don't start another round of the same check on the next frame.
                    treatCooldown[patient] = Timing.TotalTime + 5.0;
                    JobDone();
                    Escort.Log(character, $"{patient.Name} 處理好了（生命 {AIObjectiveRescueAll.GetVitalityFactor(patient):0}%）");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref treat);
                    LetGo(patient);
                    JobDone();
                    treatCooldown[patient] = Timing.TotalTime + TreatCooldown;
                    if (patient == Charge && patient.IsIncapacitated) { Escort.GaveUpTreating(patient); }
                    Escort.Log(character, $"沒辦法繼續治療 {patient.Name}（{TreatCooldown:0} 秒後再看）", Color.Orange);
                });
        }

        private void ActDrag()
        {
            if (drag != null && !subObjectives.Contains(drag)) { drag = null; }
            if (drag == null && Timing.TotalTime < dragRetry)
            {
                ClearJobs();
                JobDone();
                return;
            }
            ClearJobs(Job.Drag);
            var patient = drag?.Patient ?? dragTarget ?? Charge;
            if (drag == null)
            {
                Escort.Log(character, $"{patient.Name} 倒地沒人能就地救{(Triage.Describe(patient) is string left ? $"（{left}）" : "")} → 拖回船上");
                Speech.Say(character, Talk.Alert, Topic.Escort, patient == Charge ? $"{patient.DisplayName} 倒下了，我把他拖回船上！" : $"{Charge.DisplayName}，{patient.DisplayName} 倒下了，我先把他拖回船上！",
                    $"cwpescortdrag{character.ID}", 30f);
            }
            TryAddSubObjective(ref drag, () => new AIObjectiveOutsideRescue(character, objectiveManager, patient) { ByEscort = true },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref drag);
                    dragRetry = Timing.TotalTime + 5.0;
                    JobDone();
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref drag);
                    LetGo(patient);
                    dragRetry = Timing.TotalTime + 10.0;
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
                    itemCooldown[item] = Timing.TotalTime + ItemCooldown;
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
                    itemCooldown[item] = Timing.TotalTime + ItemCooldown;
                    SetMine(null);
                    JobDone();
                });
        }

        private void ActGiveAir()
        {
            var charge = airTarget ?? Charge;
            if (reach != null && (!subObjectives.Contains(reach) || reach.Target != charge)) { RemoveSubObjective(ref reach); }
            if (reach == null && Timing.TotalTime < giveAirUntil)
            {
                ClearJobs();
                JobDone();
                return;
            }
            ClearJobs(Job.GiveAir);
            TryAddSubObjective(ref reach,
                () => new AIObjectiveEscortReach(character, objectiveManager, charge,
                    () => Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition) < HandRange * HandRange && character.CanSeeTarget(charge),
                    GiveAir, 30f, HandRange * 0.6f),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref reach);
                    JobDone();
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref reach);
                    giveAirUntil = Math.Max(giveAirUntil, Timing.TotalTime + 15.0);
                    JobDone();
                });
        }

        private void ActUnload()
        {
            var item = stowTarget;
            if (stow != null && (!subObjectives.Contains(stow) || stow.item != item)) { RemoveSubObjective(ref stow); }
            if (item == null || item.Removed || item.GetRootInventoryOwner() != character || !haul.Contains(item) ||
                (stow == null && itemCooldown.TryGetValue(item, out double until) && Timing.TotalTime < until))
            {
                if (item != null && (item.Removed || item.GetRootInventoryOwner() != character)) { haul.Remove(item); }
                ClearJobs();
                JobDone();
                return;
            }
            ClearJobs(Job.Unload);
            TryAddSubObjective(ref stow, () => new AIObjectiveCleanupItem(item, character, objectiveManager),
                onCompleted: () => Stowed(item),
                onAbandon: () => Stowed(item));
        }

        private void Stowed(Item item)
        {
            RemoveSubObjective(ref stow);
            JobDone();
            if (item.Removed || item.GetRootInventoryOwner() != character)
            {
                haul.Remove(item);
                // Vanilla's move drops the item on the floor when no container takes it.
                string where = item.Container != null ? $"收進 {item.Container.Name}" : item.ParentInventory == null ? $"放在地上（{item.CurrentHull?.DisplayName.Value ?? "?"}，沒有櫃子收得下）" : "收好了";
                Escort.Log(character, $"{item.Name} {where}（還有 {haul.Count} 件）", item.Container != null ? Color.LightGreen : Color.Orange);
                return;
            }
            itemCooldown[item] = Timing.TotalTime + ItemCooldown * 5;
            haul.Remove(item);
            Escort.Log(character, $"找不到地方放 {item.Name}，先帶在身上", Color.Orange);
        }

        private void ActHome()
        {
            ClearJobs(Job.Home);
            if (home != null && !subObjectives.Contains(home)) { home = null; }
            if (home == null)
            {
                homeHull = Timing.TotalTime < homeRetry ? null : PickHome();
                if (homeHull == null)
                {
                    // Nowhere livable aboard right now (no air, flooded): find safety decides; look again in a while.
                    if (Timing.TotalTime >= homeRetry) { homeRetry = Timing.TotalTime + 10.0; }
                    noHome = true;
                    JobDone();
                    return;
                }
                noHome = false;
            }
            var hull = homeHull;
            TryAddSubObjective(ref home,
                () => new AIObjectiveGoTo(hull, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 250f)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    // From just outside a small hatch room it's close enough to the centre: that isn't in yet.
                    requiredCondition = () => character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine)
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref home);
                    JobDone();
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref home);
                    badHomes.Add(hull);
                    JobDone();
                });
        }

        /// <summary>The proper room (dry, no airlock) of our sub nearest to the bot; any livable room if there is none.</summary>
        private Hull PickHome()
        {
            Hull best = null;
            float bestScore = float.MaxValue;
            var ai = HumanAIController;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !WorldState.IsCrewSub(hull.Submarine) || badHomes.Contains(hull) || ai.UnreachableHulls.Contains(hull)) { continue; }
                if (!OutsideRescue.Livable(hull)) { continue; }
                float score = Vector2.Distance(hull.WorldPosition, character.WorldPosition);
                if (!OutsideRescue.Settled(hull) || Escort.IsExit(hull)) { score += 100000f; }
                if (score < bestScore)
                {
                    best = hull;
                    bestScore = score;
                }
            }
            if (best == null && badHomes.Count > 0) { badHomes.Clear(); }
            return best;
        }

        public override void Reset()
        {
            // Reselected after something else ran: the sub-objectives go, so let go of anyone held and free the claims.
            LetGo(treat?.Target);
            LetGo(drag?.Patient);
            SetPick(null);
            SetMine(null);
            base.Reset();
            follow = null;
            kitObjective = null;
            treat = null;
            drag = null;
            reach = null;
            mine = null;
            stow = null;
            home = null;
            suitUp = null;
            avoid = null;
            leave = null;
            nextEval = 0.0;
        }

        public override void OnDeselected()
        {
            base.OnDeselected();
            ForceWalkTemporarily = false;
        }
    }
}
