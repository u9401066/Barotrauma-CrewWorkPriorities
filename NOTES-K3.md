# NOTES-K3 — 2.22.2 combat diet, friend or foe, the enemy vessel (ADDENDUM §15.4)

Work package K3 on `wf/K3`, cut from C0 (726b18e). This file is the hand-off to the integrator. Delete it at the settle step.

## Commits (all end CHECK OK)
| Commit | Step |
|---|---|
| 1278988 | M1 (2.21.3 melee coordination deleted) and M2 (far fire deleted); `<CombatFixes>` and `<FarFire>` retirements. Patches 124 → 120 |
| fc2d48b | M3: one weapon-choice postfix, one turret policy prefix, the gate cache, Sides, husk narrowing, InjuryLog early-out, Cadence. Patches 120 → 117 |
| af8d515 | M4: the same-method merges, `Character.Kill` → `OnDeath`, `TryPutItem` ×3 → `Inventory.PutItem` observer. Patches 117 → 99 |
| 52a7f98 | Hot-path allocations (R19 35 → 24) |
| 086dd8e | §19.2–§19.4, §20, §22: EnemyVessel, Boarding, Extract, TurretFirst, PlaceOf, the roster reading, the live checks |
| (this) | NOTES-K3.md, Ref comments, `<CombatFixes gatecache>` written in priorities.xml |

## Files

### Combat
- **Turrets:**
  - `TurretRounds.cs`: renamed from `TurretReach.Rules.cs`; the round-reach rules FiringLanes and TurretFirst read.
  - `TurretFirst.cs` (new): §20.4.
  - `Gunnery.Sweep.cs`: the postfix calls `TurretFirst.Aim` first.
  - `Gunnery.Posts.cs`: §22's `OnDamageLease`.
  - `Gunnery.Craft.cs`: `CraftGap`.
  - `Gunnery.cs`: Reset.
  - `FiringLanes.cs`: publishes `LanesChanged`.
- **Boarding:** `Boarding.cs` and `Boarding.Board.cs` (§20.1), `Extract.cs` and `Extract.Board.cs` (§20.2). All four are new.
- **CloseCombat:**
  - `Assist`, `Engage`, `Flank`, `Holds`, `Retarget` and `Tangle` are deleted (M1).
  - Shots: `CloseCombat.Shots.cs`.
  - The gate cache: `CloseCombat.GateCache.cs`.
  - One weapon-choice postfix: `CloseCombat.WeaponChoice.cs`.
  - `CloseCombat.Shapes.cs` is unchanged.
- **Other Combat files:**
  - `Husks.Combat.cs`: husk narrowing and the `HuskWeapon` body.
  - `Armory.Ammo.cs`: the `EmptyWeapon` body.
  - `Kills/*`: `OnDeath` subscriptions, which publish `CharacterDied`; the InjuryLog early-out and real-hit helpers.
  - `Roles/*`: friend or foe through Sides.

### Crew, App, Board, Navigation
- `Crew/Identity/Sides.cs`:
  - Friend or foe: `Friendly`, `SameSide`, `Hostile`, `HostileToCrew`.
  - Places: `PlaceOf(Character)` and `PlaceOf(Submarine)` (Water, EnemyVessel, OtherVessel, Outpost, Wreck, Ruin).
  - Enemy-vessel helpers: `IsEnemyVessel`, `HostileTeam`, `AbleHostile`, `VesselOf`, `HullDistance`, `Words`, `NearHull`.
- `App/Incidents/EnemyVessel.cs` fills the C0 stub; `Feed` keeps its signature. `EnemyVessel.Signals.cs` is new.
- `App/Incidents/Incidents.Crew.cs`: the `vessel` reason.
- `App/Outcomes/Outcomes.Vessel.cs` and `Outcomes.CloseCombat.cs`: the M1 monitors are deleted; `EnemyVessel.Reset` is called.
- `Board/Roster/PlayerWatch.cs`: `Words(Character)`.
- `Escort/Order/Escort.Reinforce.cs`:
  - `SendGuard`, `EndBoardSortie`, `BoardSortieOf` and `StartSortie`, which was factored out of the reinforcement's sending code.
  - The board sorties are left out of the reinforcement rule.
- `Escort/Order/Escort.cs`:
  - Reset defines the Boarding and Extract kind specs, then resets them.
  - `Register()` must stay `=> new Module(…)`, because `inspect update` parses it.
- `Navigation/Return/StayInside.cs`:
  - the C21 exemption (`BoardSortieMayGo`);
  - publishes `StayWindow`.
- `Navigation/Stuck/OutsideEdges.cs`: publishes `RouteAvoided`.

### Dev
- `DevTest.PatchSmoke.cs` fills the stub. `DevTest.EnemyVesselSmoke.cs` is new.
- `DevTest.Tangle*.cs` and `DevTest.ReachSmoke.cs` are deleted.
- `DevTest.CloseCombatSmoke.cs` is trimmed.

### Texts (new; please register in filelist.xml)
```xml
<Text file="%ModDir%/Texts/Lines/Vessel.English.xml" />
<Text file="%ModDir%/Texts/Lines/Vessel.TraditionalChinese.xml" />
<Text file="%ModDir%/Texts/Lines/Vessel.SimplifiedChinese.xml" />
```
Tags:
- `cwpline.vessel.board`: 「我跟你上敵船，掩護你！」
- `cwpline.vessel.extract`: 「我去把[name]從敵船拖回來！」
- `cwpline.vessel.abort`: 「[room]太危險了（[why]），我先退出來！」

Until they are registered, the zh-TW fallback at the call site is shown.

## M4 merges (survivor, then the former bodies in the base's Harmony order)
| Vanilla method | Before → after | Survivor and call order |
|---|---|---|
| `HumanAIController.Update` | 3 → 1 | `FireSafety.BotUpdatePostfix`: `WatchBot` → `LevelDangers.SteerPostfix` → `Doorways.BotUpdatePostfix` |
| `AIObjective.get_IgnoreUnsafeHulls` | 3 → 1 | `FireSafety.ReactorIgnoreUnsafePostfix`: `ReactorIgnoreUnsafe` → `SuitRun.IgnoreUnsafePostfix` → `RearAid.IgnoreUnsafeHullsPostfix` (OR) |
| `IndoorsSteeringManager.GetNodePenalty` | 5 → 1 | `SuitRun.PathCostPostfix`: StayInside → FiringLanes → OutsideEdges → SuitRun → SelfRescue (C2 order). StayInside keeps no memory while `PathCache.Querying` |
| `AIObjectiveGoTo.Act` | 2 → 1 | `Travel.GoToActPrefix`: `SiteSteer` → `Scooters.GoToPrefix` |
| `Character.Speak` | 2 → 1 | `Speech.VanillaSpeakPrefix`: `Awareness.SpeakPrefix` → `VanillaLineHold` (the base's Harmony order; SPEC text names the other order, see deviations) |
| `AIObjectiveManager.SetOrder` | 2 → 1 | Escort's hook: `Minds.SetOrderPrefix` (speak=false first) → `EscortBefore`; postfix `EscortAfter` → `Minds.SetOrderPostfix`; publishes `OrderChanged` |
| `HumanAIController.UnequipUnnecessaryItems` | 2 → 1 | `DivingGear.UnequipPrefix`: `SuitKeep` → `FireFighting.KeepExtinguisherPrefix`; `UnequipPostfix` restores the flag always |
| `HumanAIController.FindSuitableContainer` | 2 → 1 | `Storage.FindContainerPrefix` (`Ownership.Refuses` first) |
| `ItemInventory/CharacterInventory.TryPutItem` ×3 | 3 → 0 | `Ownership.PutPostfix` on `Inventory.PutItem` (Storage, Tidy, `ItemPut`) |
| `AIObjectiveExtinguishFire.Act` | 2 → 1 | FireSafety's prefix and `FireSafety.ExtinguishActPostfix` → `FireFighting.ExtinguishActPostfix` |
| `Character.Kill` | 1 → 0 | `Kills` subscribes `Character.OnDeath` (scan once a second); publishes `CharacterDied` |
| M3: `AIObjectiveCombat.GetWeaponPriority` | 3 → 1 | `CloseCombat.WeaponChoicePostfix`: `Husks.HuskWeapon` → `CloseCombat.CrewWeapon` → `Armory.EmptyWeapon` |
| M3: `Turret.CrewAIOperate` prefixes | 2 → 1 | `Gunnery.TurretPolicyPrefix`: `TurretAmmo.CrewAIOperatePrefix` → `Gunnery.SweepPrefix` (HarmonyX runs every prefix and ANDs: Ref R6) |

The allow list for several CWP patches on one method, checked live in 敵我、補丁與敵船:
- `AIObjectiveRescue.*` and `AIObjectiveRescueAll.*` (the medical ones until 2.22.4);
- `Item.ApplyTreatment`;
- `Inventory.PutItem` (C9);
- `AIObjective.CalculatePriority`, until K4 deletes `OverhaulPriorityPostfix` (M5).

## Acceptance criteria (§15.4)
- **check-all ends CHECK OK.** Yes, on every commit; the tail is below.
- **patchlist 124 → 99.** `PATCHES ok=99`, `PATCHLIST registered=99 listed=99`.
- **No new Harmony patch for §19/§20.**
  - EnemyVessel reads `Turret.LastFiredTime`, which vanilla sets at the launch.
  - TurretFirst runs inside the existing `Gunnery.SweepPostfix` (`Turret.CrewAIOperate`).
  - Boarding and Extract are board kinds with the escort objective.
  - StayInside's exemption is in its existing `Exempt`.
- **`inspect compare` is run with a renames file.** `tools/work/compare-K3.txt` with `tools/work/renames-K3.txt`; there are no unused renames. The full member lists are in `tools/work/compare-K3-members.txt`, because the tool prints only 80 lines per kind.
- **The R14, R19 and R25 ratchets are lower:** R14 146 → 99, R19 35 → 24, R25 6 → 4.
- **The hotfix keys are not in the retire list.**
  - Retired: meleeassist, assistrange, meleestick, callback, callbackhurt, standoff, standoffrange, backoff, flank, flanktime, retarget, holdsee, and `<FarFire enabled arrival drag railgun>`.
  - Untouched: standaside, standasideall, encounterteam, stayinside, stayrange, stayhold, stayholes, muzzlelanes, lanerange, lanewidth, playerguard, turretlane, lanerescue.
- **With every `<IncidentFixes>` key false, the decision paths equal C0:**
  - `IncidentBook.Tick` (C0) returns before `EnemyVessel.Feed` when `enemyvessel` is off. Nothing is published, no TurretFirst target exists, and no run starts.
  - `TurretFirst.Aim` checks `turretfirst`. Boarding and Extract each check their own switch.
  - StayInside's board branch needs a board sortie, and only Boarding/Extract grants make those.
  - `Escort.Parties` drops only board sorties.
  - `PlayerWatch.Words` and the `Incidents.Crew` reason check `enemyvessel`/`extract`.
  - The §22 roster reading is under `<BoardFixes damageboard>`. It only changes the "old" verdict that is recorded. With the board inactive, no lease exists, so it is false.

## Switches (all registered in C0 except the M3 one)
| Key | Default | Notes |
|---|---|---|
| `<IncidentFixes enemyvessel>` | true | The incident and its sources |
| `<IncidentFixes boarding>` | true | The Boarding kind |
| `<IncidentFixes extract>` | true | The Extract kind and the `Incidents.Crew` reason |
| `<IncidentFixes turretfirst>` | true | TurretFirst |
| `<IncidentFixes range>` | 200 m | |
| `<IncidentFixes silentafter>` | 45 s | |
| `<IncidentFixes boardhands>` | 2 | |
| `<CombatFixes gatecache>` | true | M3; `Fixes.Combat.cs`. Its attribute and zh-TW note are now written on `<CombatFixes>` in priorities.xml. Without them, the 2.21.3 修正 live check ("每個開關和數字都寫在 priorities.xml") would fail. This is an edit to the element K3 may edit, but it adds a key: please confirm |
| `<BoardFixes damageboard>` (K4's) | | Also gates §22's roster reading |

## F3 and self-check lines
- `[CWP 事故] 敵船 Dugong_NPC：察覺（砲塔開火：電磁槍 3 秒前）` starts a run.
- `[CWP 事故] 敵船 X：交戰中 → 壓制、未肅清（砲塔 2 座都 45 秒沒開火、沒人操作（或沒電）；船上還有 3 名敵人：Zoey Mead 在 砲控室、…）` is printed on every change of state with its reason. The book's own Tracked line follows; see request 3.
- `[CWP 登艦] P 在敵船 V 指揮室（敵人 2：Tera Meza 步槍、Margeret Severance）→ Jina Mendez（重甲、衝鋒槍；自身風險 0.12）跟進` is printed once per grant. The radio line is said once per player and vessel.
- `[CWP 救援] P 倒在敵船 V 指揮室（敵人 2）→ Jina Mendez 拖出來（重甲；自身風險 0.12；離我們的船 40 秒）｜Lindy Hutchinson 等房間清空或有人掩護`. A caregiver's line says 「去救」.
- `[CWP 救援] P 從敵船 V 救回來了` is printed when he is home after a grant.
- `[CWP 射界] 優先打敵船砲塔：電磁槍（Zoey Mead 操作，10 秒前開火）→ 脈衝鐳射（下左） Jina Mendez` is printed once per pair.
- The round report: `敵船事故：敵船 N（察覺→壓制 中位 X 秒、→肅清 Y 秒；登艦 a、拖出 b、救回 c）`. It becomes `事故：敵船 N（…）` once the mechanism is renamed; see request 2.
- The radio abort line: 「[room]太危險了（[why]），我先退出來！」.
- Incident reasons: 「倒在敵船（拖出：X）」, 「倒在敵船（等掩護）」 or 「倒在敵船（沒人能去：原因）」.
- PlayerWatch says 「在敵船（Dugong_NPC 指揮室）」 instead of 「在船外」 in the board crew lines, the backlog line and the round report.
- **Live check group 敵我、補丁與敵船** (prints failures only):
  - 「補丁 N 個（原版方法 M 個），同一方法多個 CWP 補丁：只剩允許清單」;
  - 「敵我：Sides 和原版 IsFriendly 一致…」;
  - 「敵我：非 PvP 時 Team2 不算船員」;
  - 「地點：自己船上是 Home、船外是 Water；敵船不是我們的隊伍，PvP 沒有敵船」;
  - 「敵船：算成能開火的砲塔 N 座都有電、沒壞」: read again in the same frame against `Turret.HasPowerToShoot` and condition;
  - 「敵船：砲塔還在開火時沒有登艦／拖出的租約，工作也擋著」.

## Edits outside the files C0 assigned (minimal; please review)
- **Deletion allowance:** `App/ModuleList.cs`, `App/BoardKinds.Legacy.cs` (the far-fire save/restore), `Dev/DevTest.LiveCheck.cs` and `Dev/DevTest.Scenarios.cs` (the Tangle/Reach entries).
- `Dev/DevTest.Checks.cs`: one line (the `ReachSmoke(sub)` call; the smoke was deleted with M2).
- `Foundation/Configuration/Fixes.cs`: one line, `r.Retire(RetiredCombat)` in the CombatFixes section reader.
- `priorities.xml`: the `<CombatFixes>` notes (the retired keys, gatecache), the `gatecache` attribute, and the `<FarFire>` element removed (the note kept as history).
- **M4 registration lines** in files outside the M4 list:
  - `Combat/Armory/Armory.cs` and `Combat/Husks/Husks.cs`: the weapon-priority registration removed;
  - `Crew/Awareness/Awareness.cs`: the Speak registration;
  - `Board/Minds/Minds.cs`: the SetOrder registration;
  - `Navigation/Doorways/Doorways.cs`: the Update registration;
  - `Logistics/Storage/Storage.cs`: the TryPutItem/FindSuitableContainer registrations;
  - `DamageControl/Fire/FireSafety.cs`: registration of the merged postfixes.
- `Navigation/Doorways/Doorways.Courtesy.cs`: one `ShipEvents.Publish(DoorChanged)` line in `SetStatePostfix`, on the authority and for home doors only. SPEC asks for the publish, and this postfix is the one place a door's state change is seen.
- **`PlayerWatch.Words` call sites** (§19.2: "PlayerWatch says 在敵船"). Each is one token: `PlayerWords(PlayerWatch.Doing(x))` → `PlayerWatch.Words(x)`.
  - `Board/Journal/Journal.People.cs:34,76` (K1);
  - `Board/Runtime/WorkBoard.Backlog.cs:212` (K2);
  - `App/Outcomes/Outcomes.Crew.cs:139`.
- `docs/MODULES.md` and `tools/patchlist.txt`: regenerated by `inspect.ps1 update` (not hand-edited).

## Requests to the integrator
1. **Register** the three `Texts/Lines/Vessel.*.xml` files in filelist.xml.
2. **Rename the mechanism** `Audit.Report("敵船事故", VesselReport)` → `"事故"` in `Outcomes.cs`, so the line reads `事故：敵船 N（…）` as §15.4 says.
3. **IncidentBook.Observe has no `why`.** The book's Tracked line ends with "(EventName)", and EnemyVessel prints its own reason line beside it, so a change gets two lines. An optional `string why` on `Observe` passed to the Tracked line would let EnemyVessel drop its own.
4. **Move `Executor.Define(Boarding.Spec())` and `Executor.Define(Extract.Spec())` into `BoardKinds.Connect`.** Today they are in `Escort.Reset`, because `inspect update` requires `Register() => new Module(…)`. They are defined every round start before any solve, which is idempotent.
5. **K2's `Weights.BoardThreat` (0.3) and `WorkBoarding` (30).** Boarding uses local constants with the same values (`Boarding.BoardThreat`, `Boarding.CoverSeconds`), because C0's Weights has neither. After K2 merges, switch them to `Weights.Default.BoardThreat` / `WorkOf(kind)`.
6. **Lint R25 regex.** Add `(?<!Risk)` to `R25_REMOVE`: `Risk.Combine` is not an item Combine. Boarding.Board.cs funnels it into one line, so R25 is 4. With the exemption it is 3.
7. **Ratchets.** You may lower them to R14 99, R17 216, R19 24, R20 128, R22 543, R25 4 (3 with request 6). R18, R23 and R26 are unchanged.
8. **hotpaths.txt** was updated for the M4 renames (Travel.SiteSteer, FireSafety.WatchBot, DivingGear.SuitKeep, …). It still has 28 entries, all found.
9. **WorkKey comment.** C0's WorkKey comment says the Boarding target is the enemy sub. §20.1 keys it `(Boarding, player.ID, sub = 1..boardhands)`, and K3 follows §20.1. Please fix the comment.

## REFERENCES (proposals; the integrator renumbers)
- **R15 (new):**
  - Repo: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb13).
  - Files:
    - `Items/Components/Turret.cs`: `LastFiredTime` (:228, set at launch :949), `HasPowerToShoot` (:817), `User` (:68, set in `CrewAIOperate` :1421), `IsWithinAimingRadius`, `CheckLineOfSight` (:1390–1403), `IsPointingTowards` (:1973), `IsValidTarget` (:2015), `CanShoot` (:2087), `GetFiringPosition`;
    - `Controller.cs`.
  - Used in: `App/Incidents/EnemyVessel.Signals.cs`, `Combat/Turrets/TurretFirst.cs`, `Dev/DevTest.EnemyVesselSmoke.cs`.
  - Classification: API use. TurretFirst calls vanilla's own shot test; nothing is copied.
- **R16 (new):**
  - Repo: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb13).
  - Files: `Events/Missions/SubmarineEncounterMission.cs` (`Team` from XML :236, `MissionSub.TeamID = Team` :593); `Content/Missions.xml` (hostile encounters `team="Team2"`, friendly `team="FriendlyNPC"`); `SubmarineInfo.cs` (`Type`, `IsWreck/IsBeacon/IsRuin`); `Submarine.cs` (`IsConnectedTo` :1618, `GetItems`, `Borders`).
  - Used in: `Crew/Identity/Sides.cs` (PlaceOf, IsEnemyVessel), `App/Incidents/EnemyVessel*.cs`, `Combat/Boarding/Boarding.Board.cs` (`Way`).
  - Classification: API use.
- **R17 (new):**
  - Repo: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb13).
  - Files: `Characters/AI/HumanAIController.cs` (`IsFriendly` :2787, `HasDivingSuit` :2026); `Character.cs` (`IsFriendly`, `Vitality`, `HeldItems`, `LockHands`, `IsIncapacitated`, `IsPrisoner`, `IsHostileEscortee`, `ForceDisableTargetingTimer`); `CharacterHealth.cs` (`MinVitality`); `Map/Hull.cs` (`ConnectedGaps`); `MapEntity.linkedTo`; `AIObjectiveRescueAll.cs` (`IsValidTarget` :198, a patient on another team's sub is refused: C23).
  - Used in: `Crew/Identity/Sides.cs`, `Combat/Boarding/*`, `Dev/DevTest.PatchSmoke.cs`, `App/Incidents/Incidents.Crew.cs`.
  - Classification: API use.
- **Use-site citations added to existing rows:**
  - R6 (HarmonyX 2.16 runs every prefix and ANDs them; postfixes always run): the M3/M4 survivors (`Gunnery.TurretPolicyPrefix` and the merges).
  - R11 and R12: `Boarding.Board.cs` (Life cap, the abort) and `Extract.Board.cs` (caregiver only under cover).

## Preserved 2.22.1 / 2.22.0.1 / 2.22.0.2 behaviour (in K3's files)
- **2.22.0.1:**
  - `encounterteam` (OurTeam) is unchanged; Sides delegates to it, and `IsCrew` never re-derives PvP.
  - The `stayinside` window, `stayrange` and `stayhold` are unchanged, and so are its exemptions (reinforcement, orders, outside rescue, cutting in); only the board-sortie branch is added (C21).
  - `stayholes` (`WeldPostfix`) is unchanged.
- **2.22.0.2:**
  - `muzzlelanes`, `playerguard`, `turretlane` and `lanerescue` are unchanged. The `TryLaunch` guard still vets every shot, TurretFirst's included.
  - The lane geometry is unchanged (`CloseCombat.Shapes.cs` untouched).
  - The 「增援 X（船員自己派的…）」 exemption text is unchanged.
- **2.21.2/2.21.3 kept in CloseCombat:**
  - zero-tolerance hold, shooter cap, fire discipline;
  - `standaside` and `standasideall` (the latch keeps NO_MELEE and self-defence).
- **Escort:**
  - the reinforcement picks the same bot by the same rule and sends the same objective (`StartSortie` is a refactor);
  - an escort that a player orders is unchanged.
- **Gunnery:**
  - the planner, the lookout sweep and the dry-gunner wait keep their order (merged prefix);
  - §22 only changes the "old" verdict the roster compares while `damageboard` is on.
- **2.22.1:**
  - nothing in HomeLoop, Harbor, StockTargets, Requests or Domain/Home was touched;
  - the `AIObjectiveSalvage` and `Empties` lines only route through ItemLedger.
- **M4 merges keep the base's Harmony order** (HarmonyX runs every prefix; a merged prefix returns the AND). Each former body is a method in its own try, with its own ModLog site and its own switch.

## Deviations, not done, known gaps
- **Speak merge order.** The survivor keeps the base's Harmony order (Awareness, then Speech), not the order the SPEC table lists. The SPEC also says "the order ModuleList guarantees today", and the base order is what ran in 2.22.1.
- **Armory narrowing (SPEC M3: "Armory's part keeps only an empty gun outside with no pocket ammo = 0") was not done.** `EmptyWeapon` is the 2.22.1 body unchanged. Narrowing it is a behaviour change, and the M3 spec gives it no switch. Left for 2.22.3 behind a switch.
- **Husk narrowing (M3).** Only non-regenerating husks (`ConstantHealthRegeneration <= 0`) stay targets. Vanilla already keeps the regenerating ones (`AIObjectiveCombat.TargetEliminated`). One edge changes: a handcuffed regenerating husk.
- **Known gaps:**
  - `Inventory.PutItem` does not see `Item.Combine` into a stack already on a shelf (SPEC M4 keeps this gap on purpose).
  - `Character.OnDeath` subscriptions miss a character that spawns and dies within the same second.
  - The subscriptions depend on the Kills module ticking.
- **Boarding's armour** is named in the journal line (an "armor"-tagged item or `ItemRoles.Armour` worn). The armour factor in the risk term is K2's `HazardMap`.
- **§20.1 abort.**
  - Implemented in `Boarding.Watch` for the Boarding and Extract holders, because they are not actuated kinds. It uses `HazardMap.RiskOf`, `Risk.WithinCap(risk / 1.25)` and 2 s, and does Release, `FailMemory.Note(Revoked)` and one radio line.
  - With C0's stubs (risk 0, cap always true) it never fires. It becomes live with K2's HazardMap and K4's FailMemory.

## APPROX (labelled `// APPROX:` in code)
- **A11, the turret counted able:** condition > 0, power (`HasPowerToShoot`), and an able hostile at a linked controller or a launch within silentafter.
- **A12, able hostiles are the server's truth:** a downed hostile can wake up.
- **A13, the Boarding and Extract stakes:**
  - Boarding: q = clamp(hostiles near × 0.3, 0.2, 0.9); the clock = vitality ÷ damage rate over 10 s (else 60 s); d = 30 s.
  - Extract: the clock = the triage death clock (else 60 s); d = gap to our sub ÷ 1.5 m/s, at least 5 s.
- **A14, TurretFirst aims at the mount:** the operator sits inside the hull and cannot be aimed at.

## Unverified until it runs in game
- The incident timeline against a real encounter: Detected → Working → Contained → Recovered → Closed, the medians, and `silentafter` with AI gunners who stop and restart.
- **The boarding party end to end:**
  - the solve picks armed bots;
  - the escort objective follows the player onto the enemy vessel through a docking port or through the water;
  - suits are put on when the vessel isn't docked;
  - the party is released and kept as a plain escort when the vessel relapses to Working.
- **The extraction end to end:**
  - a guard drags a downed player from an enemy room to our airlock;
  - a medic waits for cover, then treats or drags;
  - `Rescued` counts.
- **TurretFirst:**
  - the cursor and shoot input on the bot gunner (`SetInput(Shoot, hit:true, held:true)`) inside vanilla's `CrewAIOperate` postfix frame;
  - that vanilla's own target choice does not override the cursor in the same frame;
  - the lane margin.
- PlayerWatch's 「在敵船」 words in the F3 lines; the live check group on a round with an enemy sub (and one without: 沒對象 for the vessel part).
- **M4 merges:**
  - the order effects in a real round (speech gaps, the order acknowledgement, the extinguisher hold);
  - the `Inventory.PutItem` observer with players dragging items;
  - the `OnDeath` publishes.
- §22: the 名冊 Gunnery.Plan disagreement count should fall to near 0 with `damageboard` on.

## inspect compare (against the 726b18e build)
- **Files:** `tools/work/compare-K3.txt` (renames applied: `tools/work/renames-K3.txt`) and `tools/work/compare-K3-members.txt` (the full lists).
- **Result:** `COMPARE methods=9467/9429 same=9136 members=20743/20599 differences=924 (gone 453, new 309, shape 31, changed 131)`. There are no unused renames.
- **GONE:**
  - M1/M2 deletions: CloseCombat Assist/Flank/Retarget/Engage/Holds/Tangle (≈180), TurretReach's patches and settings (≈90), the Tangle/Reach dev scenarios and smoke (≈140), the 12 retired `Fixes` switches, `BoardKinds/Saved::FarFire`, and the four M1 monitors in Outcomes;
  - M4: the deleted patch entry points (`Kills.KillPrefix/Postfix`, `Ownership.GuardPrefix`).
- **NEW:**
  - Boarding, Extract, EnemyVessel (+Signals), TurretFirst, the Sides members;
  - the M3/M4 survivors (`WeaponChoicePostfix`, `TurretPolicyPrefix`, `PathCostPostfix`, `VanillaSpeakPrefix` (new signature), `UnequipPrefix/Postfix`, `PutPostfix`, `SetOrderPrefix/Postfix` with `OrderState`, `ExtinguishActPostfix` in FireSafety, the `GoToActPrefix` survivor);
  - the gate cache (`LaneVerdict`, `GateMemo`, `StaleClear`);
  - the Kills subscriptions;
  - the InjuryLog helpers;
  - the live checks.
- **SHAPE:** patch bodies that are now plain methods called by a survivor (public → internal/private).
- **CHANGED:**
  - the survivors;
  - the merged callers;
  - the Sides call sites (R14);
  - Cadence lines;
  - the publishes (`OrderChanged`, `ItemPut`, `CharacterDied`, `RouteAvoided`, `StayWindow`, `LanesChanged`, `DoorChanged`);
  - Escort's sortie refactor;
  - `Gunnery.Posts.Common`;
  - `Incidents.Crew.CwpBlocker`;
  - the PlayerWatch call sites.
