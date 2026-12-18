# NOTES-K4 (2.22.5, work package K4: survey, suits, power hooks, departure, domains)

Requests for the integrator: changes K4 needs in files it does not own. Nothing below is required for the build or
check-all (K4 ends CHECK OK on its own); without items 1 and 2 the live check group 查看 prints one line ("查看台詞")
and an English or Simplified Chinese game says the Traditional Chinese clue word in `survey.go`.

## 1. Texts/Lines/Recovery.{TraditionalChinese,English,SimplifiedChinese}.xml: three new line ids

The `[clue]` word of `survey.go` (Awareness.ClueWord; zh-TW fallback in code = Awareness.ClueName).

| id | zh-TW | English | zh-CN |
|---|---|---|---|
| `survey.clue.smoke` | 煙味 | smoke | 烟味 |
| `survey.clue.blast` | 爆炸聲 | blast | 爆炸声 |
| `survey.clue.knock` | 撞擊聲 | knocking | 撞击声 |

```xml
<cwpline.survey.clue.smoke>煙味</cwpline.survey.clue.smoke>
<cwpline.survey.clue.blast>爆炸聲</cwpline.survey.clue.blast>
<cwpline.survey.clue.knock>撞擊聲</cwpline.survey.clue.knock>
```

The live check (DevTest.ClueSmoke "查看台詞") checks `survey.go`, `ready.devices` and these three in all three languages.

## 2. docs/REFERENCES.md: two new rows (numbers provisional; cited at the use sites as R60 and R61)

| # | Repo | Tag/commit | File and lines | Use site | Kind |
|---|---|---|---|---|---|
| R60 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Characters/AI/HumanAIController.cs` `FindSuitableContainer` :1044–1108 (access, `CanBePut`, no Fabricator/Deconstructor root, `ShouldBeContained` restrictions 10, preferred 5/2/1, `Tags.FallbackLocker` 0.5) | `Logistics/DivingGear/DivingGear.Stowing.cs` `NearestLocker`/`Takes` (suit past its stow deadline, 2.22.5 K4) | derived (the score rule; same as Storage.Label) |
| R61 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Map/Submarine.cs` :1514 (ballast pump = `Tags.Ballast` or a room named "ballast"), `Map/Hull.cs` :1406 (CreateRoomName), `Characters/AI/Objectives/AIObjectivePumpWater.cs` :60 (ballast pumps skipped) | `Logistics/Departure/Readiness.Devices.cs` `IsDevice` (2.22.5 K4) | derived (the test) |

R56 (Engine/Pump/Sonar) is used as C0 wrote it.

## 3. tools/hotpaths.txt (optional, R19 stays 12)

Add `Investigation.Publish` (§11: Recovery.PublishJobs + Investigation.Publish ≤ 0.2 ms per second). Its body has no
lambda, LINQ or `new List<` (the job and its callbacks are built once per clue in `NewSurveyJob`; each second only the
offer struct is refreshed), so R19 counts 0 for it.

## 4. For K2 (recovery probes): how K4's accessors behave

- **Survey item** (subject: hull id). Done when `Upkeep.Visited(hull, since) || Investigation.SeenIn(hull, since)`.
  Ask `Upkeep.InsertFirst(hulls, why)` while it is pending (it is fine to ask every second: a round under way takes the
  rooms at once; otherwise they wait up to 60 s after the last ask and the next round starts early when calm). False
  means: survey, upkeep or its round off, not calm (ShipMode Cruising/Docked; without the live ship mode upkeep's own
  quiet), or nobody free to walk now. Waive "沒人巡查" only when `!Upkeep.Settings.Enabled || !Upkeep.Settings.Round`
  (as §3.4 says). InsertFirst adds no objective (safe from the phase-4 chain). A room the round saw in the last 10 s is
  not put back on it.
- **Suits item** (subject 0). Call `DivingGear.StowDeadline(quietSince)` once when the run starts (Running), and
  `DivingGear.WornSince(incidentDetected)` each probe; Done at 0. WornSince counts managed bots wearing a heavy suit,
  first seen worn at or after `since`, at home, not kept on by an order (player orders win), not rescuing or welding
  outside. Players are never counted. A suit first seen by WornSince's own sweep counts as donned now (conservative).
- **Extinguishers item** (subject: the fire's hull id). `Extinguishers.Returns(fireHull, since)` → (Returned, Taken):
  brackets on the fire's sub emptied since `since` (sampled every 3 s while `recovery` is on) and how many hold one again.
  Done when Returned == Taken. Asking marks the fire room so its brackets come first (R8) while
  `RecoveryBook.Pending(Extinguishers, hull.ID)` is true.
- `RecoveryBook.Points(Survey)` is added to a clue's Rest points only when `RecoveryBook.Pending(Survey, clue.Hull.ID)`;
  `RecoveryBook.Points(Extinguishers)` raises the bracket job's priority (capped at Config.TopPriority).
- The App domain cells call `RecoveryBook.Of` and `RecoveryBook.ItemsOf` (open = Armed/Running/Overdue; pending item =
  Pending/Raised).

## 5. Deviations from the spec (for the settle notes)

1. The clue runs live in `Investigation.Board` (Duties), not in `Awareness.Clues`: Awareness is Crew and may not hold a
   Board `Tracked`. Awareness only gained the clue number, `Faded`, `Expired`, `Expire(clue, why)` and the skipped
   120 s drop (plus a backstop: a clue still listed at 2 × cluehorizon + 60 s is expired there, only if nothing steps the
   machine).
2. A changed `cluehorizon` rebuilds the tracker at once and carries each run's state over (its clock restarts). The old
   tracker stays registered with MachineWatch, emptied (MachineWatch has no unregister).
3. `StowDeadline(quietSince)` has no incident time, so the deadline goes on every suit a bot wears that recovery waits for,
   not only those donned since Detected (they are unneeded all the same).
4. "Re-offer the stow to another bot if the wearer is busy" (§3.5) is not possible for a worn suit (nobody can take a suit
   off someone else); past the deadline only the 30 s cap and the nearest container apply.
5. Domain Recover notes are literals (CWP200), so the cells count the open checklists (Damage: Breach+Fire, Combat:
   EnemyVessel), the pending Suits items plus stow leases (Life support) and the pending Power items (Power). Completed,
   overdue and the top stuck item are in the 收尾 round line (K2's RoundLine).
6. Self-check (a) of §10.3 as written would fail whenever every bot is busy: a Rest survey only has to be on the board;
   a Ship survey has to be granted (Offered or held) or a dead letter (dead letters on).
7. Readiness: the device line is a checklist problem (cwp_ready, the departure notice) with the prefix "整修："; the spoken
   checklist leaves it out and the `ready.devices` line says it once per docking instead.

## 6. Generated file

`docs/MODULES.md` was regenerated by `inspect.ps1 update` (new uses only; check-all needs it current). Regenerate at merge.
