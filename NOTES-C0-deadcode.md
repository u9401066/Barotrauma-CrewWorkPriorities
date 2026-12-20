# NOTES-C0-deadcode (2.22.10 C0, SPEC-2.22.10 §2.5, §4.4)

`inspect.ps1 deadcode` run once at C0 (both builds: DedicatedServer and the client). A report, not a verdict: each package
reads its rows (folder ownership as in the 2.22.10 file-ownership table: Board/, Crew/, Domain/, Foundation/ except
Configuration/, App/Incidents/, App/Domains/, Work/RosterSweep/ → K1; Medical/, Teamwork/, Combat/ except AmmoStock/,
Armory/, Husks/, Turrets/TurretAmmo*, Navigation/, Escort/, Duties/, Exploration/, Hauling/, Integrations/ → K2;
DamageControl/, Logistics/, Work/ except RosterSweep/, Combat/AmmoStock|Armory|Husks/, Turrets/TurretAmmo* → K3;
Foundation/Configuration/ and the rest of App/ → integrator) and deletes only what is really unused. Not dead, whatever
the list says: reflection targets, Harmony hosts the filter missed, XML-named members (settings readers, `fix=` names),
members a `#if` branch outside both builds uses, enum values cast from numbers or iterated, and **the C0 contracts of
2.22.10** (DepartureMachine/DepartureState/DepartureEvent, Departure.Machine/StepMachine/MachineState, WhyId, WhyWords,
DeadLetter.Why, ShipGate, ShipMode.Gate, ShipModeRules.Gate, ShipSignals' new bits, ItemBackoff, Cadence.DueNow,
HostFiles, ErrandSource.Recall, NeurotraumaAdapter.CoreCapabilities, Fixes.KeptReason): the packages fill them.
Removed at settle.

```mermaid
flowchart LR
  R["deadcode row"] --> Q{"read the member"}
  Q -->|"no caller, no reflection, no XML name"| D["delete (its package)"]
  Q -->|"a contract or a hidden caller"| K["keep; say why in the report"]
```

Candidates with no reference in the server or the client build: 225.

### App (8)

| file:line | kind | member |
|---|---|---|
| App/Incidents/EnemyVessel.cs:22 | field | `EnemyVessel.Tag` |
| App/Incidents/EnemyVessel.cs:58 | method | `EnemyVessel.Finish(int)` |
| App/Incidents/EnemyVessel.cs:61 | method | `EnemyVessel.Of(int)` |
| App/Incidents/EnemyVessel.cs:64 | method | `EnemyVessel.StateOf(Submarine)` |
| App/Incidents/EnemyVessel.cs:200 | method | `EnemyVessel.Words(IncidentState?)` |
| App/ObjectiveLabels.cs:33 | field | `ObjectiveLabels.Repair` |
| App/ObjectiveLabels.cs:35 | field | `ObjectiveLabels.Pump` |
| App/ShipSignalSource.cs:25 | field | `ShipSignalSource.EnemyFighting` |

### Board (37)

| file:line | kind | member |
|---|---|---|
| Board/Chart/HullChart.cs:168 | method | `HullChart.SecondsAvoiding(Vector2, Vector2, Hull, bool)` |
| Board/Domains/RespondContext.cs:51 | property | `DetectContext.Before` |
| Board/Domains/RespondContext.cs:79 | property | `PrepareContext.Stocks` |
| Board/Domains/RespondContext.cs:82 | method | `PrepareContext.Need(in Need)` |
| Board/Domains/RespondContext.cs:101 | property | `RecoverContext.Known` |
| Board/Domains/RespondContext.cs:129 | property | `ReportContext.Needs` |
| Board/Domains/RespondContext.cs:132 | property | `ReportContext.Uncovered` |
| Board/Domains/ShipDomain.cs:13 | enum value | `ShipWrites.Helm` |
| Board/Domains/ShipDomain.cs:19 | enum value | `ShipWrites.Pumps` |
| Board/Domains/ShipDomain.cs:21 | enum value | `ShipWrites.Storage` |
| Board/Domains/ShipDomain.cs:39 | property | `ShipDomain.Writes` |
| Board/Execution/CwpGoHold.cs:36 | method | `CwpGoHold.Spot()` |
| Board/Execution/Executor.cs:194 | method | `Executor.Holds(AIObjective)` |
| Board/Execution/ItemBackoff.cs:32 | method | `ItemBackoff.Note(Item, EndCause, double, int, float)` |
| Board/Execution/ItemBackoff.cs:47 | method | `ItemBackoff.Blocked(Item, double, int)` |
| Board/Execution/ItemBackoff.cs:51 | property | `ItemBackoff.Count` |
| Board/Feed/WorkFeed.cs:49 | enum value | `WorkOutcome.Impossible` |
| Board/Feed/WorkFeed.cs:128 | method | `WorkFeed.Touch(WorkKey)` |
| Board/Feed/WorkFeed.cs:180 | method | `WorkFeed.Subscribe(Action<FeedEvent, FeedEntry>)` |
| Board/Incidents/RecoveryBook.cs:165 | property | `RecoveryBook.MachineProblem` |
| Board/Jobs/BoardJobs.SelfCheck.cs:31 | method | `BoardJobs.SelfCheck()` |
| Board/Journal/WhyWords.cs:118 | method | `WhyWords.Of(WhyId)` |
| Board/Journal/WhyWords.cs:121 | method | `WhyWords.Person(WhyId)` |
| Board/Leases/Leases.cs:85 | method | `Leases.Beat(BoardLease)` |
| Board/Machines/Mirrors.cs:56 | property | `Mirrors.EscortRuns` |
| Board/Machines/Mirrors.cs:59 | property | `Mirrors.WardenRuns` |
| Board/Machines/Mirrors.cs:86 | method | `Mirrors.EndEscort(int, double)` |
| Board/Machines/Mirrors.cs:107 | method | `Mirrors.EndWarden(int, double)` |
| Board/Machines/Tracked.cs:36 | property | `ITracked.Blocked` |
| Board/Machines/Tracked.cs:39 | property | `ITracked.Alarms` |
| Board/Minds/Minds.Orders.cs:19 | property | `Minds.Acks` |
| Board/Roster/PlayerWatch.cs:132 | method | `PlayerWatch.Holding(Character)` |
| Board/Runtime/WorkBoard.Cells.cs:63 | property | `WorkBoard.LastAboard` |
| Board/Runtime/WorkBoard.Compute.cs:69 | property | `WorkBoard.LastBids` |
| Board/Runtime/WorkBoard.Compute.cs:77 | method | `WorkBoard.Compute()` |
| Board/Runtime/WorkBoard.DeadLetters.cs:34 | field | `WorkBoard.DeadLetter.Why` |
| Board/Ship/ShipMode.cs:75 | method | `ShipMode.Gate(ShipGate)` |

### Combat (13)

| file:line | kind | member |
|---|---|---|
| Combat/Armory/Armory.Ammo.cs:126 | method | `Armory.AmmoValue(Item, Character, WeaponInfo)` |
| Combat/CloseCombat/CloseCombat.GateCache.cs:34 | property | `CloseCombat.GateMemos` |
| Combat/CloseCombat/CloseCombat.Shooters.cs:115 | method | `CloseCombat.ShooterSlotFree(Character, Character, double)` |
| Combat/CloseCombat/CloseCombat.StandAside.cs:116 | method | `CloseCombat.InSelfDefence(Character, Character)` |
| Combat/CloseCombat/CloseCombat.StandAside.cs:135 | method | `CloseCombat.StoodAside(Character, Character)` |
| Combat/Kills/InjuryLog.cs:275 | method | `InjuryLog.LastHitBy(Character, out Character, out double)` |
| Combat/Kills/InjuryLog.cs:313 | method | `InjuryLog.HitsOn(Character, Character, double, bool)` |
| Combat/Kills/Kills.Deaths.cs:21 | property | `Kills.Subscribed` |
| Combat/Turrets/FieldsOfFire.Kinds.cs:34 | property | `GunProfile.Against` |
| Combat/Turrets/Gunnery.Callouts.cs:22 | method | `Gunnery.Knows(Character)` |
| Combat/Turrets/Gunnery.Cover.cs:14 | method | `Gunnery.PlayerAtLegacy(Gunnery.Gun)` |
| Combat/Turrets/Gunnery.Plan.cs:37 | property | `Gunnery.LastPlanHolders` |
| Combat/Turrets/TurretFirst.cs:105 | property | `TurretFirst.Now` |

### Crew (5)

| file:line | kind | member |
|---|---|---|
| Crew/Awareness/Awareness.Air.cs:89 | method | `Awareness.AirFailing(HomePlace, float)` |
| Crew/Events/Dirty.cs:9 | enum value | `DirtyArea.None` |
| Crew/Ledger/ItemScan.Prefabs.cs:57 | method | `ItemScan.Current(int)` |
| Crew/Ledger/ItemScan.cs:91 | property | `ItemScan.At` |
| Crew/Speech/Lines.cs:109 | method | `Lines.Has(string)` |

### DamageControl (18)

| file:line | kind | member |
|---|---|---|
| DamageControl/Assessment/DamageControl.cs:143 | property | `DamageControl.EmergencyItems` |
| DamageControl/Dispatch/Dispatch.Leases.cs:34 | method | `Dispatch.DutySince(Character)` |
| DamageControl/Dispatch/Dispatch.Plan.cs:18 | enum value | `Dispatch.Duty.PowerFeed` |
| DamageControl/Dispatch/Dispatch.Seal.cs:45 | property | `Dispatch.SealOutsideRuns` |
| DamageControl/Dispatch/Dispatch.Seal.cs:47 | property | `Dispatch.SealFoamRuns` |
| DamageControl/Dispatch/Dispatch.cs:38 | field | `Dispatch.Assignment.LiveAt` |
| DamageControl/Doors/AIObjectiveDoor.cs:72 | property | `AIObjectiveDoor.Side` |
| DamageControl/Doors/DoorControl.Fire.cs:59 | property | `DoorControl.FireDoorsInFlames` |
| DamageControl/Doors/DoorControl.ShutLog.cs:83 | property | `DoorControl.LoggedCount` |
| DamageControl/Doors/DoorControl.ShutLog.cs:233 | method | `DoorControl.OtherSide(Door, Hull)` |
| DamageControl/Fire/AIObjectiveLeaveFire.cs:85 | property | `AIObjectiveLeaveFire.ToRoom` |
| DamageControl/Fire/FireSafety.Contain.cs:37 | property | `FireSafety.Evacuated` |
| DamageControl/Pressure/PressureDoors.Jobs.cs:128 | method | `PressureDoors.StillClose(Door)` |
| DamageControl/Reactor/ReactorFuel.Burn.cs:104 | method | `ReactorFuel.Useful(float, float)` |
| DamageControl/Reactor/ReactorFuel.Pull.cs:103 | method | `ReactorFuel.PullLineOf(Item)` |
| DamageControl/Reactor/ReactorFuel.Warden.cs:76 | method | `ReactorFuel.WardenSpec()` |
| DamageControl/Reactor/ReactorOwner.cs:26 | method | `ReactorOwner.Mode(Item)` |
| DamageControl/Reactor/ReactorOwner.cs:39 | method | `ReactorOwner.Act(BoardLease)` |

### Domain (61)

| file:line | kind | member |
|---|---|---|
| Domain/Fuel/FuelClock.cs:30 | property | `FuelRod.Percent` |
| Domain/Fuel/FuelClock.cs:214 | method | `FuelClock.Accepts(float, float, float, float, float, float, float)` |
| Domain/Gear/ContactClock.cs:43 | method | `ContactClock.TripSafe(float, float, float, float, bool)` |
| Domain/Gear/ThreatMix.cs:56 | method | `ThreatMix.WeightOf(string)` |
| Domain/Home/HomeTask.cs:37 | method | `HomeTasks.Id(HomeTask)` |
| Domain/Home/HomeTask.cs:63 | method | `HomeTasks.KindOf(HomeTask)` |
| Domain/Machines/EscortMirror.cs:21 | enum value | `EscortStep.Standby` |
| Domain/Machines/EscortMirror.cs:23 | enum value | `EscortStep.Gather` |
| Domain/Machines/EscortMirror.cs:25 | enum value | `EscortStep.Follow` |
| Domain/Machines/EscortMirror.cs:27 | enum value | `EscortStep.Return` |
| Domain/Machines/EscortMirror.cs:36 | enum value | `EscortStepEvent.ToIdle` |
| Domain/Machines/EscortMirror.cs:38 | enum value | `EscortStepEvent.ToPrepare` |
| Domain/Machines/EscortMirror.cs:40 | enum value | `EscortStepEvent.ToStandby` |
| Domain/Machines/EscortMirror.cs:42 | enum value | `EscortStepEvent.ToGather` |
| Domain/Machines/EscortMirror.cs:44 | enum value | `EscortStepEvent.ToFollow` |
| Domain/Machines/EscortMirror.cs:46 | enum value | `EscortStepEvent.ToReturn` |
| Domain/Machines/MachineSpec.cs:82 | property | `MachineSpec<S, E>.StateRow.Resting` |
| Domain/Machines/MachineSpec.cs:240 | method | `MachineSpec<S, E>.IsIgnored(S, E)` |
| Domain/Machines/MachineSpec.cs:252 | property | `MachineSpec<S, E>.Doubled` |
| Domain/Mind/MindRules.State.cs:68 | method | `MindRules.Decay(MindState, in TraitVector, float, bool, bool)` |
| Domain/Mind/MindState.cs:148 | method | `MindState.Clear()` |
| Domain/Scheduling/ClearingHouse.Layers.cs:143 | method | `ClearingHouse.BidOf(int, WorkKey, in CellTerms, bool, bool, string)` |
| Domain/Scheduling/ClearingHouse.Solve.cs:19 | method | `ClearingHouse.Solve(IReadOnlyList<WorkOffer>, IReadOnlyList<MemberRow>, IReadOnlyList<BidRow>, IReadOnlyList<LeaseRow>, double)` |
| Domain/Scheduling/ClearingMatrix.cs:97 | method | `ClearingMatrix.IdleColumn(int)` |
| Domain/Scheduling/LeaseRules.cs:245 | method | `LeaseRules.Admit(in WorkOffer, bool, in LeaseRow, double, float, bool, in LeaseRow, float, int)` |
| Domain/Scheduling/Stakes.cs:41 | method | `Stakes.Resolve(in WorkOffer, int, Weights)` |
| Domain/Scheduling/Value.cs:18 | method | `Value.Cell(in WorkOffer, in Stake, in Appraisal, Weights, float, float)` |
| Domain/Scheduling/Value.cs:127 | method | `Value.Gone(in WorkOffer, float, float)` |
| Domain/Scheduling/Weights.cs:224 | field | `Weights.LedgerUnitsPerJob` |
| Domain/Scheduling/Weights.cs:275 | method | `Weights.Override(string, float)` |
| Domain/Scheduling/WhyId.cs:15 | enum value | `WhyId.None` |
| Domain/Scheduling/WhyId.cs:17 | enum value | `WhyId.Busy` |
| Domain/Scheduling/WhyId.cs:19 | enum value | `WhyId.Nobody` |
| Domain/Scheduling/WhyId.cs:21 | enum value | `WhyId.Unreachable` |
| Domain/Scheduling/WhyId.cs:23 | enum value | `WhyId.NoSkill` |
| Domain/Scheduling/WhyId.cs:25 | enum value | `WhyId.NoTool` |
| Domain/Scheduling/WhyId.cs:27 | enum value | `WhyId.NoGear` |
| Domain/Scheduling/WhyId.cs:29 | enum value | `WhyId.NoAir` |
| Domain/Scheduling/WhyId.cs:31 | enum value | `WhyId.Danger` |
| Domain/Scheduling/WhyId.cs:33 | enum value | `WhyId.Lane` |
| Domain/Scheduling/WhyId.cs:35 | enum value | `WhyId.StayInside` |
| Domain/Scheduling/WhyId.cs:37 | enum value | `WhyId.Ordered` |
| Domain/Scheduling/WhyId.cs:39 | enum value | `WhyId.Downed` |
| Domain/Scheduling/WhyId.cs:41 | enum value | `WhyId.Rule` |
| Domain/Scheduling/WhyId.cs:43 | enum value | `WhyId.Cover` |
| Domain/Scheduling/WhyId.cs:45 | enum value | `WhyId.Saving` |
| Domain/Scheduling/WhyId.cs:47 | enum value | `WhyId.NoFuel` |
| Domain/Scheduling/WhyId.cs:49 | enum value | `WhyId.Given` |
| Domain/Scheduling/WhyId.cs:51 | enum value | `WhyId.Other` |
| Domain/Scheduling/WhyId.cs:53 | enum value | `WhyId.Hurt` |
| Domain/Scheduling/WorkOffer.cs:22 | enum value | `WorkNeeds.Suit` |
| Domain/Scheduling/WorkOffer.cs:37 | enum value | `Continuity.Committed` |
| Domain/Ship/Need.cs:14 | enum value | `RemedyKind.Seal` |
| Domain/Ship/Need.cs:16 | enum value | `RemedyKind.Pump` |
| Domain/Ship/Need.cs:22 | enum value | `RemedyKind.Evacuate` |
| Domain/Ship/Need.cs:24 | enum value | `RemedyKind.ShutDoor` |
| Domain/Ship/Need.cs:26 | enum value | `RemedyKind.Ascend` |
| Domain/Ship/Need.cs:34 | enum value | `RemedyKind.Treat` |
| Domain/Ship/Need.cs:38 | enum value | `RemedyKind.Wear` |
| Domain/Ship/StockId.cs:61 | enum value | `StockKind.Money` |
| Domain/Ship/StockLevel.cs:35 | property | `StockLevel.Clock` |

### Escort (2)

| file:line | kind | member |
|---|---|---|
| Escort/Equipment/Lights.cs:72 | method | `Lights.Find(Character)` |
| Escort/Objective/AIObjectiveEscort.Room.cs:229 | method | `AIObjectiveEscort.NoPlaceFor(Item)` |

### Exploration (2)

| file:line | kind | member |
|---|---|---|
| Exploration/Hazards/LevelDangers.cs:73 | method | `LevelDangers.Summary()` |
| Exploration/SiteWork/AIObjectiveSiteWork.cs:62 | property | `AIObjectiveSiteWork.Status` |

### Foundation (38)

| file:line | kind | member |
|---|---|---|
| Foundation/Compatibility/Compat.Skips.cs:108 | property | `Compat.SeenMethods` |
| Foundation/Compatibility/Facts/Facts.cs:29 | method | `Facts.NotFor(Identifier, Identifier)` |
| Foundation/Compatibility/Facts/Facts.cs:32 | method | `Facts.Avoid(Identifier)` |
| Foundation/Compatibility/Facts/Facts.cs:38 | method | `Facts.Emitter(Identifier, string)` |
| Foundation/Compatibility/Facts/ItemRoles.cs:28 | enum value | `ItemRole.Tool` |
| Foundation/Configuration/Fixes.Integrations.cs:13 | field | `Fixes.IntegrationNeurotrauma` |
| Foundation/Configuration/Fixes.Integrations.cs:15 | field | `Fixes.IntegrationEnhancedArmaments` |
| Foundation/Configuration/Fixes.Integrations.cs:17 | field | `Fixes.IntegrationHaloWeapons` |
| Foundation/Configuration/Fixes.Integrations.cs:19 | field | `Fixes.IntegrationDeepSeaWarfare` |
| Foundation/Configuration/Fixes.Integrations.cs:21 | field | `Fixes.IntegrationHomeAndHarbor` |
| Foundation/Configuration/Fixes.Integrations.cs:23 | field | `Fixes.IntegrationEnhancedImmersion` |
| Foundation/Configuration/Fixes.Integrations.cs:25 | field | `Fixes.IntegrationGlobalDarkness` |
| Foundation/Configuration/Fixes.Medication.cs:26 | field | `Fixes.CareNeedleRenew` |
| Foundation/Configuration/Fixes.Medication.cs:31 | field | `Fixes.CareDeusizine` |
| Foundation/Configuration/Fixes.Retired.cs:279 | method | `Fixes.KeptReason(string)` |
| Foundation/Configuration/Fixes.Runtime.cs:17 | field | `Fixes.UserSettingsFile` |
| Foundation/Diagnostics/Audit.Record.cs:110 | property | `Audit.Losses` |
| Foundation/Diagnostics/Audit.Record.cs:116 | method | `Audit.WasLost(Character)` |
| Foundation/Diagnostics/Audit.cs:78 | field | `Audit.Mechanism.Roster` |
| Foundation/Diagnostics/Log.cs:66 | method | `Log.Detail(LogArea, Func<string>, Color?)` |
| Foundation/Diagnostics/Log.cs:95 | method | `Log.Trace(string, Color?)` |
| Foundation/Items/ItemCatalog.cs:159 | method | `ItemCatalog.IsToolTag(Identifier)` |
| Foundation/Items/ItemCatalog.cs:359 | method | `ItemCatalog.Matches(ItemPrefab, Identifier[])` |
| Foundation/Modules/Cadence.cs:53 | method | `Cadence.DueNow(ref double, double, double)` |
| Foundation/Modules/Phases.cs:97 | method | `Phases.Deferrable(Phase)` |
| Foundation/Modules/Phases.cs:100 | method | `Phases.Max(Phase)` |
| Foundation/Modules/Phases.cs:124 | method | `Phases.Over(Phase)` |
| Foundation/Modules/Spread.cs:57 | method | `Spread.Add(string, Func<IEnumerator>, float)` |
| Foundation/Priorities/Bands.cs:25 | field | `Bands.Doors` |
| Foundation/Priorities/Bands.cs:29 | field | `Bands.Foam` |
| Foundation/Priorities/Bands.cs:31 | field | `Bands.SeriousCare` |
| Foundation/Priorities/Bands.cs:33 | field | `Bands.FireTeam` |
| Foundation/Priorities/Bands.cs:35 | field | `Bands.LeaveHazard` |
| Foundation/Priorities/Bands.cs:39 | field | `Bands.SuitTrip` |
| Foundation/Priorities/Bands.cs:45 | field | `Bands.BuddyAid` |
| Foundation/Priorities/Bands.cs:47 | field | `Bands.SurgeryPrep` |
| Foundation/Priorities/Bands.cs:51 | field | `Bands.OrderEdge` |
| Foundation/Safety/HostFiles.cs:22 | method | `HostFiles.Path(params string[])` |

### Integrations (1)

| file:line | kind | member |
|---|---|---|
| Integrations/Neurotrauma/NtBridge.cs:210 | method | `NtBridge.Version()` |

### Logistics (15)

| file:line | kind | member |
|---|---|---|
| Logistics/CombatGear/CombatGear.Plan.cs:65 | property | `CombatGear.FightId` |
| Logistics/CombatGear/CombatGear.cs:180 | method | `CombatGear.Summary()` |
| Logistics/Departure/Departure.Machine.cs:32 | property | `Departure.MachineState` |
| Logistics/Departure/Departure.Machine.cs:36 | method | `Departure.StepMachine(DepartureEvent?, double)` |
| Logistics/DivingGear/SuitRun.cs:314 | property | `SuitRun.Switches` |
| Logistics/Empties/Empties.Classify.cs:38 | method | `Empties.IsRecycleRecipe(FabricationRecipe)` |
| Logistics/Equipment/CarryLedger.Claims.cs:131 | method | `CarryLedger.LiveClaims(Character, double)` |
| Logistics/Equipment/CarryLedger.cs:205 | method | `CarryLedger.Claim(Character, Item, string, string, double)` |
| Logistics/Refuel/Refuel.Stock.cs:112 | method | `Refuel.FitsStation(Item)` |
| Logistics/Stock/StockLedger.Explain.cs:112 | method | `StockLedger.Explain(StockId)` |
| Logistics/Stock/StockLedger.cs:183 | method | `StockLedger.Rows(HomeSide, List<StockGap>)` |
| Logistics/Storage/FloorSweep.Harbor.cs:59 | property | `FloorSweep.SpunOut` |
| Logistics/Storage/Storage.Cold.cs:74 | property | `Storage.ColdBoxes` |
| Logistics/Storage/Storage.Kinds.cs:32 | method | `Storage.KindId(StoreKind)` |
| Logistics/Upkeep/Upkeep.Overhaul.cs:79 | method | `Upkeep.Overhauls(Character, Item)` |

### Medical (12)

| file:line | kind | member |
|---|---|---|
| Medical/Efficacy/DoseLog.Checks.cs:35 | method | `DoseLog.WrongOf(int)` |
| Medical/FirstAid/Patients.Caregivers.cs:191 | method | `Patients.PickCaregiver(in CarePatient, IReadOnlyList<CareMember>, bool)` |
| Medical/FirstAid/Patients.Treat.cs:174 | method | `Patients.LiveOrder(Character, Dictionary<int, Character>)` |
| Medical/FirstAid/Resuscitation.Fetch.cs:61 | method | `Resuscitation.FetchText(CprFetch)` |
| Medical/FirstAid/Resuscitation.LifeFirst.cs:155 | method | `Resuscitation.PausesSteps(Character, Identifier)` |
| Medical/Knowledge/MedicalKnowledge.Derived.cs:173 | method | `MedicalKnowledge.IsDerived(Identifier)` |
| Medical/Knowledge/MedicalKnowledge.Verify.cs:168 | method | `MedicalKnowledge.UnbackedPairs()` |
| Medical/Knowledge/MedicalKnowledge.cs:34 | enum value | `MedicalKnowledge.Source.Learned` |
| Medical/OutsideRescue/AIObjectiveOutsideRescue.Run.cs:24 | enum value | `AIObjectiveOutsideRescue.FailKind.None` |
| Medical/Plan/CarePlan.Checks.cs:88 | method | `CarePlan.ResultFields()` |
| Medical/Surgery/Surgery.cs:249 | method | `Surgery.Describe(Character)` |
| Medical/Triage/Triage.cs:58 | field | `Triage.Track.Next` |

### Navigation (3)

| file:line | kind | member |
|---|---|---|
| Navigation/Doorways/DoorTouch.cs:137 | method | `DoorTouch.Holds(Door, double)` |
| Navigation/Helm/HelmWatch.cs:91 | method | `HelmWatch.PlayerAtHelmLegacy()` |
| Navigation/Stuck/LocalPath.cs:86 | method | `LocalPath.Cancel(Character)` |

### Teamwork (1)

| file:line | kind | member |
|---|---|---|
| Teamwork/Assistance/Teamwork.Board.cs:241 | method | `Teamwork.CarryDestination(Character, out string)` |

### Work (9)

| file:line | kind | member |
|---|---|---|
| Work/Fabrication/Fabrication.cs:312 | method | `Fabrication.Making(Identifier)` |
| Work/RosterSweep/RosterSweep.Counts.cs:24 | method | `RosterSweep.ClaimsThisRound(ErrandSource)` |
| Work/RosterSweep/RosterSweep.Errands.cs:11 | enum value | `ErrandSource.None` |
| Work/RosterSweep/RosterSweep.Errands.cs:73 | enum value | `ErrandSource.PostBattle` |
| Work/RosterSweep/RosterSweep.Errands.cs:108 | enum value | `ErrandSource.Recall` |
| Work/Scheduling/TaskSpawner.Leaks.cs:138 | method | `TaskSpawner.LeakAllowed(Character, Gap)` |
| Work/StockTargets/StockTargets.Count.cs:72 | property | `StockTargets.SpentRods` |
| Work/StockTargets/StockTargets.Orders.cs:36 | property | `StockTargets.Orders` |
| Work/StockTargets/StockTargets.Sea.cs:172 | property | `StockTargets.SeaCrafters` |

