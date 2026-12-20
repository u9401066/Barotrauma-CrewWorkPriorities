# NOTES-C0-timers (2.22.10 C0, SPEC-2.22.10 §3.4, §4.4)

One row per R20 hit at C0 (lint R20 after the C0 exemptions: Cadence.cs/Perf.cs by file, "// R20 instance:" and
"// R20 hold:" tags). The class is C0's first reading (heuristic: the life-critical files listed in the spec, an
AIObjective* file or a per-entity field → instance, else module); the owning package reads each site and may
reclassify it (say so in its report). module → `Cadence.Due(ref next, now, step, hash)`; life-critical →
`Cadence.DueNow(ref next, now, step)` (no offset); instance / hold → the tag with its reason. Removed at settle.

Total: 122 (K1 2, K2 80, K3 38, integrator 2).

```mermaid
flowchart LR
  H["R20 hit"] --> Q{"what does it time?"}
  Q -->|"a module tick"| M["Cadence.Due (offset)"]
  Q -->|"life work"| L["Cadence.DueNow (no offset)"]
  Q -->|"one entity / objective"| I["// R20 instance: why"]
  Q -->|"dwell, hysteresis, cache age"| D["// R20 hold: why"]
```

| file:line | class | package | line |
|---|---|---|---|
| App/Outcomes/Outcomes.cs:115 | module → Cadence.Due | integrator | `if (now - lastTick < TickGap) { return; }` |
| Board/Runtime/WorkBoard.Compute.cs:102 | life-critical → Cadence.DueNow | K1 | `if (now - lastTick < TickGap) { return; }` |
| Combat/Armory/Sidearm.cs:192 | module → Cadence.Due | K3 | `if (now < nextReport) { return; }` |
| Combat/Boarding/BattleDoors.cs:83 | module → Cadence.Due | K2 | `if (now < nextUpdate) { return; }` |
| Combat/Boarding/BattleDoors.cs:98 | module → Cadence.Due | K2 | `if (now - fightSince < Settings.Delay) { return; }` |
| Combat/Boarding/BattleDoors.cs:124 | module → Cadence.Due | K2 | `if (now - quietSince < Settings.ReopenDelay) { return; }` |
| Combat/CloseCombat/CloseCombat.Discipline.cs:111 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < burst.PauseUntil) { return false; }` |
| Combat/CloseCombat/CloseCombat.StandAside.cs:97 | module → Cadence.Due | K2 | `if (now < nextAside) { return; }` |
| Combat/Husks/HuskMeds.cs:103 | life-critical → Cadence.DueNow | K3 | `if (now < nextUpdate) { return; }` |
| Combat/Kills/InjuryLog.cs:221 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - tally.LastLogged < Settings.Every) { return; }` |
| Combat/Roles/CombatRoles.cs:96 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - lowestRank.At < RoleCache) { return lowestRank.Rank; }` |
| Combat/Turrets/FieldsOfFire.cs:70 | module → Cadence.Due | K2 | `if (now < nextRefresh) { return; }` |
| Combat/Turrets/FiringLanes.cs:225 | module → Cadence.Due | K2 | `if (now - lanesAt < Refresh) { return lanes; }` |
| Combat/Turrets/Gunnery.Board.cs:139 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - last.At < ApproachWindow) { return last.Shrank; }` |
| Combat/Turrets/Gunnery.Fight.cs:101 | module → Cadence.Due | K2 | `if (now - fightCalm < CalmReset) { return; }` |
| Combat/Turrets/Gunnery.Leases.cs:312 | module → Cadence.Due | K2 | `if (now - lostAt < LostGrace) { return Seat_Fine; }` |
| Combat/Turrets/Gunnery.Watch.cs:110 | module → Cadence.Due | K2 | `if (now - awaySince < HandoverDelay) { return; }` |
| Combat/Turrets/Gunnery.Watch.cs:193 | module → Cadence.Due | K2 | `if (now - headingMoveAt < HeadingHold) { return null; }` |
| DamageControl/Dispatch/Dispatch.cs:189 | module → Cadence.Due | K3 | `if (now - urgentAt < 0.5) { return urgentNow; }` |
| DamageControl/Fire/AIObjectiveLeaveFire.cs:127 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K3 | `if (now < nextPlan) { return; }` |
| DamageControl/Fire/Extinguishers.cs:127 | module → Cadence.Due | K3 | `if (now < nextUpdate) { return; }` |
| DamageControl/Fire/FireSafety.Model.cs:193 | module → Cadence.Due | K3 | `if (now - sprayAt < 1.0) { return spray; }` |
| DamageControl/Fire/FireSafety.cs:116 | module → Cadence.Due | K3 | `if (now - firesAt < 0.2) { return fires; }` |
| DamageControl/Reactor/AIObjectiveLeaveBlast.cs:142 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K3 | `if (now < nextPlan) { return; }` |
| DamageControl/Reactor/Meltdown.cs:132 | life-critical → Cadence.DueNow | K3 | `if (now < nextUpdate) { return; }` |
| DamageControl/Reactor/ReactorFuel.Job.cs:182 | module → Cadence.Due | K3 | `if (Timing.TotalTime < balanceNote) { return; }` |
| DamageControl/Reactor/ReactorFuel.WardenShadow.cs:49 | module → Cadence.Due | K3 | `if (now - shadowSaidAt < ShadowLineGap) { return; }` |
| DamageControl/Reactor/ReactorFuel.WardenStuck.cs:94 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K3 | `if (now - w.NoRodSince < NoRodFor) { return false; }` |
| DamageControl/Reactor/ReactorFuel.cs:159 | module → Cadence.Due | K3 | `if (now < nextUpdate) { return; }` |
| DamageControl/Repairs/AIObjectiveOutsideWeld.cs:107 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K3 | `if (now < nextCheck) { return; }` |
| DamageControl/Repairs/WeldReach.Outside.cs:70 | module → Cadence.Due | K3 | `if (Timing.TotalTime < outsideNext) { return "剛試過，稍後再去"; }` |
| DamageControl/Repairs/WeldReach.cs:208 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K3 | `if (now - w.NearAt < Settle) { return; }` |
| Dev/DevTest.cs:99 | module → Cadence.Due | integrator | `if (now < next) { return; }` |
| Duties/Investigation/Investigation.cs:64 | module → Cadence.Due | K2 | `if (now < nextUpdate) { return; }` |
| Escort/Equipment/Scooters.Hands.cs:79 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - hand.Said < 60.0) { return; }` |
| Escort/Equipment/Scooters.cs:118 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < hand.NextLook) { return; }` |
| Escort/Objective/AIObjectiveEscort.Evaluate.cs:65 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextEval) { return; }` |
| Escort/Objective/AIObjectiveEscort.Field.cs:101 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < noAvoidUntil) { return false; }` |
| Escort/Objective/AIObjectiveEscort.Field.cs:162 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - stuckSince < StuckTime) { return; }` |
| Escort/Objective/AIObjectiveEscort.Follow.cs:107 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < noDetourUntil) { return true; }` |
| Escort/Objective/AIObjectiveEscort.Formation.cs:231 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - fight.Last < ClearAfter) { return; }` |
| Escort/Objective/AIObjectiveEscort.Kit.cs:49 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < kitCheckUntil) { return cachedNeed; }` |
| Escort/Order/Escort.cs:121 | module → Cadence.Due | K2 | `if (now < nextUpdate) { return; }` |
| Escort/Tasks/AIObjectiveEscortReach.cs:72 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (Timing.TotalTime < nextGoTo) { return; }` |
| Exploration/Hazards/Hazards.Avoidance.cs:113 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < wait.PassUntil) { return false; }` |
| Exploration/Hazards/Hazards.Detection.cs:90 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < list.Next) { return list; }` |
| Exploration/SiteWork/AIObjectiveSiteWork.cs:100 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextEval) { return; }` |
| Exploration/Travel/Travel.Following.cs:16 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < s.PauseUntil) { return false; }` |
| Exploration/Travel/Travel.Following.cs:55 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < s.Until) { return true; }` |
| Exploration/Travel/Travel.Following.cs:57 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < s.PauseUntil) { return false; }` |
| Exploration/Travel/Travel.Following.cs:64 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - s.NoWaySince < NoWayGrace) { return false; }` |
| Exploration/Travel/Travel.Outside.cs:42 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - s.SwitchSince < OwnerHold) { return s.Ours; }` |
| Exploration/Travel/Travel.Outside.cs:93 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < s.NextEntryPlan) { return false; }` |
| Hauling/Haul/AIObjectiveHaul.Fetching.cs:125 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (Timing.TotalTime < nextSuit) { return true; }` |
| Hauling/Haul/AIObjectiveHaul.Home.cs:80 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (Timing.TotalTime < nextStow) { return; }` |
| Hauling/Haul/AIObjectiveHaul.MiningPrepare.cs:30 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextReadyCheck) { return true; }` |
| Hauling/Haul/AIObjectiveHaul.MiningSafety.cs:51 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextLook) { return; }` |
| Hauling/Mining/MineWait.cs:37 | module → Cadence.Due | K2 | `if (now < Until) { return Step.Wait; }` |
| Logistics/Departure/Departure.cs:77 | module → Cadence.Due | K3 | `if (now < nextUpdate) { return; }` |
| Logistics/Departure/Readiness.cs:161 | module → Cadence.Due | K3 | `if (now < nextUpdate) { return; }` |
| Logistics/DivingGear/DivingGear.Suiting.cs:202 | module → Cadence.Due | K3 | `if (now < nextRation) { return; }` |
| Logistics/DivingGear/SuitRun.Plan.cs:48 | life-critical → Cadence.DueNow | K3 | `if (now < nextUpdate) { return; }` |
| Logistics/Empties/Empties.cs:173 | module → Cadence.Due | K3 | `if (now < nextUpdate) { return; }` |
| Logistics/Empties/Empties.cs:190 | module → Cadence.Due | K3 | `if (now < nextRun) { return; }` |
| Logistics/Equipment/CarryLedger.Decide.cs:189 | module → Cadence.Due | K3 | `if (now < due) { return; }` |
| Logistics/Harbor/Harbor.cs:56 | module → Cadence.Due | K3 | `if (now < nextStep) { return; }` |
| Logistics/Harbor/Harbor.cs:63 | module → Cadence.Due | K3 | `if (now < nextScan) { return; }` |
| Logistics/HomeLoop/HomeLoop.cs:68 | module → Cadence.Due | K3 | `if (now < nextStep) { return; }` |
| Logistics/Refuel/Refuel.AirWarn.cs:38 | life-critical → Cadence.DueNow | K3 | `if (now < nextAir) { return; }` |
| Logistics/Refuel/Refuel.Jobs.cs:102 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K3 | `if (now < machine.CooldownUntil) { return; }` |
| Logistics/Refuel/Refuel.cs:91 | module → Cadence.Due | K3 | `if (now < nextUpdate) { return; }` |
| Logistics/Storage/FloorSweep.cs:129 | module → Cadence.Due | K3 | `if (now < nextScan) { return; }` |
| Logistics/Storage/Tidy.cs:188 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K3 | `if (now < state.NextScan) { return false; }` |
| Logistics/Upkeep/Upkeep.Restock.cs:100 | module → Cadence.Due | K3 | `if (now < nextRestock) { return; }` |
| Logistics/Upkeep/Upkeep.cs:47 | module → Cadence.Due | K3 | `if (now < nextStep) { return; }` |
| Medical/Briefing/MedBrief.cs:272 | module → Cadence.Due | K2 | `if (now < nextUpdate) { return; }` |
| Medical/Efficacy/Efficacy.cs:242 | module → Cadence.Due | K2 | `if (now < nextUpdate) { return; }` |
| Medical/FirstAid/Passengers.cs:169 | life-critical → Cadence.DueNow | K2 | `if (now < nextCheck) { return; }` |
| Medical/FirstAid/Resuscitation.Mission.cs:42 | module → Cadence.Due | K2 | `if (now - roundStart < BriefAfter) { return; }` |
| Medical/FirstAid/Resuscitation.cs:94 | life-critical → Cadence.DueNow | K2 | `if (now < nextUpdate) { return; }` |
| Medical/Knowledge/BloodTypes.Testing.cs:42 | module → Cadence.Due | K2 | `if (now < nextTest) { return; }` |
| Medical/OutsideRescue/AIObjectiveOutsideRescue.cs:105 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextCheck) { return; }` |
| Medical/OutsideRescue/AIObjectiveOutsideRescue.cs:233 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextGoTo) { return; }` |
| Medical/OutsideRescue/AIObjectiveOutsideRescue.cs:289 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextGoTo) { return; }` |
| Medical/OutsideRescue/OutsideRescue.cs:122 | life-critical → Cadence.DueNow | K2 | `if (now < nextUpdate) { return; }` |
| Medical/Rounds/Rounds.cs:121 | life-critical → Cadence.DueNow | K2 | `if (now < nextStep) { return; }` |
| Medical/Supplies/BloodBank.Drawing.cs:151 | module → Cadence.Due | K2 | `if (now < nextUpdate) { return; }` |
| Medical/Supplies/BloodBank.Drawing.cs:176 | module → Cadence.Due | K2 | `if (now - WorldState.RoundStart < RoundDelay) { return; }` |
| Medical/Supplies/BloodBank.Drawing.cs:184 | module → Cadence.Due | K2 | `if (now < nextStart) { return; }` |
| Medical/Supplies/BloodBank.Follow.cs:33 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < j.NextCheck) { return; }` |
| Medical/Supplies/HealthScanner.Upkeep.cs:97 | module → Cadence.Due | K2 | `if (now < nextSpareList) { return; }` |
| Medical/Supplies/HealthScanner.Upkeep.cs:194 | module → Cadence.Due | K2 | `if (now < nextUpkeep) { return; }` |
| Medical/Supplies/MedicalCrafting.cs:169 | life-critical → Cadence.DueNow | K2 | `if (now < nextUpdate) { return; }` |
| Medical/Surgery/AIObjectiveOperate.cs:155 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextThink) { return; }` |
| Medical/Surgery/AIObjectiveToBed.Room.cs:116 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextGoTo) { return; }` |
| Medical/Surgery/AIObjectiveToBed.cs:122 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextGoTo) { return; }` |
| Medical/Surgery/AIObjectiveToBed.cs:176 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - hungSince < HangFor) { return false; }` |
| Medical/Surgery/AIObjectiveWalkToBed.cs:84 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < nextGoTo) { return; }` |
| Medical/Surgery/AIObjectiveWalkToBed.cs:148 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - phaseSince < ConfirmFor) { return; }` |
| Medical/Surgery/Surgery.Operating.cs:164 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - pending.Value.At < VerifyDelay) { return false; }` |
| Medical/Surgery/Surgery.Operating.cs:194 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < op.NextUse) { return false; }` |
| Medical/Surgery/Surgery.Operating.cs:271 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - op.NumbSeen < 2.0) { return false; }` |
| Medical/Surgery/Surgery.cs:190 | life-critical → Cadence.DueNow | K2 | `if (now < nextGuard) { return; }` |
| Medical/Surgery/Surgery.cs:204 | life-critical → Cadence.DueNow | K2 | `if (now < nextTick) { return; }` |
| Medical/Triage/Triage.cs:175 | life-critical → Cadence.DueNow | K2 | `if (now < nextUpdate) { return; }` |
| Medical/Watch/Watch.cs:124 | life-critical → Cadence.DueNow | K2 | `if (now < nextUpdate) { return; }` |
| Navigation/Doorways/Doorways.Closing.cs:110 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < state.Next) { return; }` |
| Navigation/Doorways/Doorways.Patrol.cs:56 | life-critical → Cadence.DueNow | K2 | `if (now < nextUpdate) { return; }` |
| Navigation/Helm/HelmWatch.Board.cs:217 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - approach.At < ApproachWindow) { return approach.Shrank; }` |
| Navigation/Helm/HelmWatch.cs:108 | module → Cadence.Due | K2 | `if (now < nextUpdate) { return; }` |
| Navigation/Return/StayInside.cs:125 | life-critical → Cadence.DueNow | K2 | `if (now < nextCheck) { return; }` |
| Navigation/Return/Trail.Following.cs:141 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now < state.PauseUntil) { return false; }` |
| Navigation/Return/Trail.Home.cs:279 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K2 | `if (now - s.LostSince < LostTime) { return false; }` |
| Navigation/Return/Trail.Recording.cs:16 | module → Cadence.Due | K2 | `if (now < nextRecord) { return; }` |
| Teamwork/Assistance/Teamwork.cs:112 | life-critical → Cadence.DueNow | K2 | `if (now < nextUpdate) { return; }` |
| Teamwork/SubAlert/SubAlert.cs:57 | module → Cadence.Due | K2 | `if (now < nextUpdate) { return; }` |
| Work/Fabrication/Fabrication.Players.cs:80 | module → Cadence.Due | K3 | `if (now < nextListen) { return; }` |
| Work/Fabrication/Fabrication.cs:325 | module → Cadence.Due | K3 | `if (now < nextUpdate) { return; }` |
| Work/RosterSweep/RosterSweep.Errands.cs:277 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K1 | `if (Timing.TotalTime - e.Since < 1.0) { return true; }` |
| Work/Scheduling/TaskSpawner.cs:107 | instance → tag "// R20 instance:" (or "// R20 hold:" for a dwell) | K3 | `if (now < state.NextFloodCheck) { return; }` |
| Work/StockTargets/StockTargets.cs:93 | module → Cadence.Due | K3 | `if (now < nextStep) { return; }` |
| Work/StockTargets/StockTargets.cs:101 | module → Cadence.Due | K3 | `if (now < nextPlan) { return; }` |
