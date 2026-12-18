# NOTES-K3 (2.22.6 work package K3: rescue kinds)

Branch `wf/K3`, based on C0 `6de6c2f`. These are requests to the integrator for files K3 does not own, plus facts the K1
merge needs. Everything below has been checked with `check-all` on this branch (CHECK OK).

## 1. Integrator-owned files edited here (unavoidable: compile)

Deleting `AIObjectiveStretcher` (P3) breaks three references outside K3's files. Each edit is the smallest one that compiles:

| File | Edit |
|---|---|
| `App/ObjectiveLabels.cs:56` | `AIObjectiveToBed or AIObjectiveStretcher => Carry` → `AIObjectiveToBed => Carry` (both modes still map to Carry) |
| `Dev/DevTest.SurgeryHooks.cs:44-45` | `new AIObjectiveStretcher(...)` → `new AIObjectiveToBed(medic, manager, patient, patient.CurrentHull, 0f)` (room mode); the check also asserts `Mode == Room` |
| `Medical/Surgery/Surgery.Guard.cs:48` | removed the `AIObjectiveStretcher s => s.Patient == patient` arm (the `AIObjectiveToBed tb` arm at :46 covers room mode) |
| `Medical/Surgery/Surgery.Guard.cs:86` | `o is AIObjectiveToBed tb` → `o is AIObjectiveToBed { Mode: AIObjectiveToBed.Modes.Bed } tb` (behaviour-equal: a stretcher was never excluded here) |

`Domain/Machines/RescueRunMachine.cs` (the body is K3's; MachineCatalog stays the integrator's): `.Ignore(Retry, Lost)` is now
`.On(Retry, Lost, GaveUp)`. A run lost during the retry's 20 s (suit, tank, air, grip, no safe room) gives up at once, with its
line. Otherwise it would wait for Going and could sit silent. MACHINES now reads `specs=13 states=86 edges=253 ignored=138
problems=0` (C0: 252/139).

## 2. Requests

### 2.1 `App/ShipSignalSource.cs` + `App/Wiring.cs`: the ward round's busy test (P7, lowers R29)

`Rounds.Unrest` is a `Func<string>` hook (null = calm). If it is left unset, `ShipMode.Calm` is used. Please add the following
(same pattern as `RecoveryQuiet`):

```csharp
/// <summary>
/// 2.22.6 (SPEC-2.22.6 P7, §3.5): the ship part of the ward round's busy test (null: calm). While the ship mode is live:
/// ShipMode.Calm. Otherwise the old flags in their 2.22.5 order. Rounds.Unrest (App/Wiring.cs); kept here because lint R29
/// allows the old flags only in this file.
/// </summary>
internal static string RoundsUnrest() => ShipMode.Live
    ? (ShipMode.Calm ? null : "船上不平靜")
    : WorldState.InCombat ? "戰鬥中" : WorldState.Boarded ? "有敵人登艦" : DamageControl.Active ? "損管中" : FireFighting.Active ? "船上失火" : null;
```

and in `Wiring.cs`, next to `RecoveryBook.Quiet = ...`: `Rounds.Unrest = ShipSignalSource.RoundsUnrest;`

With shipmode off, this gives the same answers and the same reasons as 2.22.5's `Busy(WorldState.InCombat, WorldState.Boarded,
DamageControl.Active, FireFighting.Active, ...)`. The four flags were removed from `Rounds.cs`.

### 2.2 `tools/ratchet.txt` (lower only)

| Ratchet | C0 | K3 branch | Why |
|---|---|---|---|
| R33 | 11 | **5** | K3's 6 sites tagged `// R23 legacy rescueboard` (BuddyAid.cs:232, BuddyAid.ToAir.cs:215, OutsideRescue.cs:188, Rounds.cs:195, Teamwork.cs:165, Teamwork.Stretcher.cs:176). The 5 left: Patients.Treat, Casualty.Board (K1); BloodTypes.Testing, BloodBank.Drawing, MedicalCrafting.Jobs (K4) |
| R29 | 177 | **173** | the ward round's four flags (P7) |
| R17 | 202 | **201** | `BuddyAid.SideHas`: one walk over `Item.ItemList` shared by the 2.22.5 pick and the board appraisal (was 3 `.Any` in each) |
| R20 | 127 | 127 | unchanged |
| R22 | 424 | 424 | new lines use `Log.Key/Problem/Detail` |
| R23 | 10 | 10 | unchanged (the tagged sites still count in R23 until they are deleted) |

### 2.3 `App/Outcomes/Outcomes.Care.cs`

`OutsideReport()`: empty while nothing ran (no run and no give-up). Otherwise:

```csharp
int n = OutsideRescue.RunCount;
if (n == 0 && OutsideRescue.GaveUp == 0) { return ""; }
string top = OutsideRescue.TopGiveUp;
return $"出艙救援：{n} 次，帶回 {OutsideRescue.Brought}、換路 {OutsideRescue.Retries}、等掩護 {OutsideRescue.Waited}、放棄 {OutsideRescue.GaveUp}" +
    (top.Length > 0 ? $"（最常見原因：{top}）" : "") + $"；沉默放棄 {OutsideRescue.Silent}";
```

`CareResultFields()`: `out_retry={OutsideRescue.Retries} out_giveup={OutsideRescue.GaveUp} out_silent={OutsideRescue.Silent}`
(use the field separator the other RESULT fields use).

All counters are per round and are cleared by `OutsideRescue.Reset` (round start). They count the board's machine runs only
(`rescueboard` and `outsideretry` on). With `outsideretry` off, a board run keeps 2.22.5's way: the objective prints its own
give-up line, then the 30 s pause, then the same way again. Those runs are not counted, so the line stays empty.

### 2.4 `Dev/DevTest.CareBoardSmoke.cs`: `OutsideRescueSmoke` (出艙救援)

- (a) C0: `OutsideRescue.Silent == 0`.
- (b) `var list = new List<string>(); OutsideRescue.Uncovered(Timing.TotalTime, 5.0, list);`. It fails when `list.Count > 0`.
  Failure text: `等掩護卻沒有水中小隊也沒有死信：{string.Join("、", list)}`. The method checks nothing while both the water
  party and careplan are off. A run counts as covered by `Boarding.Water.Covers(patient)` (water party on) or by a non-empty
  `CarePlan.Why(patient)` (careplan on: the dead letter "出艙：等掩護（…）").
- (c) `OutsideRescue.ExitReused == 0`. Failure text: `換路後又走了失敗過的出口 {ExitReused} 次`. Each reuse also prints one
  `[CWP 出艙救援]` Problem line at the moment it happens.
- "Nothing to check" when `!Fixes.CareRescueBoard.On || !Fixes.CareOutsideRetry.On`.

### 2.5 For the K1 merge (read-only facts; no edit asked)

- `Teamwork.CarryAct(BoardLease lease)` (contract unchanged). The target is `lease.Key.Target` (the patient). The destination
  comes from the 2.22.5 rule (`Teamwork.Destination`: bed transfer, busy medic, medbay, nearest safe room). The objective is
  `AIObjectiveToBed`: bed mode plus `Surgery.StartJob(..., How.Stretcher)`, or room mode. It is made by the actuator and
  registered as a Teamwork job without the Errand claim. It returns null when the patient is up, dead, held by someone else,
  has nowhere better to go, or another carry for that patient is running. `CarryEnded` is unchanged; use it as the board
  spec's `OnEnd`, as CarrySpec does.
- New helper for the plan's Carry step: `Teamwork.CarryDestination(Character patient, out string why)`. It returns null when
  the 2.22.5 rule keeps the patient where they are.
- With `rescueboard` on **and** `WorkBoard.IsOn(WorkKind.Carry)`, `ScanStretcher` neither publishes nor picks. Only the plan's
  Carry offer moves a downed patient then (§3.3 "published by the plan only"). With Carry off the board, the 2.22.5 scan runs
  as before.
- New: `OutsideRescue.PlanWhy(Character patient)` gives the plan's outside reason: `出艙：等掩護（<enemy> <m> 公尺）`,
  `出艙：沒有人能去（<block>）`, or `出艙：<give-up reason>` while the 30 s pause runs. It is null otherwise.
- The outside rescue's stake reads `CarePlan.LifeOf(patient)` and keeps its q only when the stake's layer is Life. Otherwise
  it is S=1 at `LifeQ`.

## 3. APPROX entries (please number them in the A41–A50 list or after it)

| Tag in code | Where | Approximation |
|---|---|---|
| K3-1 | `AIObjectiveOutsideRescue.Run.cs` | The rescue after a retry has two legs: out by the chosen exit, then vanilla's go-to from outside. Coming in, it goes to the chosen exit room first. Vanilla's path finder picks its own door, so "which exit" is read back from the path's nodes. |
| K3-2 | `OutsideRescue.Board.cs` | Exits whose outside risks differ by less than 0.05 rank by time alone. Suiting up aboard counts 10 s (as Boarding.Water's SuitUpSeconds). |
| K3-3 | `BuddyAid.Board.cs` AirClock | The air clock comes from vanilla's oxygen rates (CharacterHealth.UpdateOxygen); lethal pressure is 10 s. The clock makes BuddyAid a Life job. |
| K3-4 | `BuddyAid.Board.cs` | Gear not carried adds a 15 s fetch; gear carried but none worn adds 5 s (2.22.5's −150 / −1000 preference as seconds). |
| K3-5 | `Rounds.Board.cs` | The round's 2.22.5 preference order as seconds: away from the sub +30, no working scanner +20, not a real medic +10. |

## 4. docs/REFERENCES.md (all vanilla 1.15.40.0, idea-only or API use; please add ids after R65)

| Source | Use site | Kind |
|---|---|---|
| Barotrauma v1.15.40.0 `CharacterHealth.cs:1046-1080` (UpdateOxygen), `:95-96` (InsufficientOxygenThreshold 30, LowOxygenThreshold 50), `:1044` (OxygenLowResistance); `Character.cs:1190` (Oxygen) | `BuddyAid.Board.cs` AirClock | derived (rates), APPROX K3-3 |
| `AIObjectiveGoTo.cs:109` AllowGoingOutside (`:400`, `:686-690`: refused outdoor paths without it) | `AIObjectiveOutsideRescue.Run.cs` EnterBy/LeaveBy | API use |
| `SteeringPath` Nodes/HasOutdoorsNodes/CurrentIndex/Unreachable (decompiled DedicatedServer 1.15.40.0), `WayPoint.CurrentHull` | `AIObjectiveOutsideRescue.Run.cs` TrackWay | API use |
| `AIObjectiveManager.cs:108-132` AddObjective (same-type objectives replaced unless AllowMultipleInstances, `AIObjective.cs:34` false) | `AIObjectiveToBed.Room.cs` (one drag objective per bot in either mode) | idea-only |

## 5. Behaviour notes for the settle step

- The P3 merge keeps every step of the old stretcher. Room mode: the same grip, the deep point, 4 lost grips, 3 failed walks
  1.5 s apart, 6 s at the spot, the same finish checks, and "cwp stretcher" as the Identifier. The type is now one, so vanilla's
  AddObjective keeps one top-level drag per bot. A helper only ever had one Teamwork job, so nothing changes in practice.
- §3.5 scope: only Teamwork's medic resupply moved onto the board (Support 40, Sub 19, Target = the caregiver). The
  take-over, supply, ammo, clear-path and battery errands, and the CPR runner (already the Help lease's grant), are not medical
  errands of §3.5. They keep their 2.22.5 path and Errand claim. That claim line is tagged and runs only for non-board starts.
- "rescueboard on" means `Fixes.CareRescueBoard.On && BoardJobs.On` for the BoardJob kinds (outside rescue, BuddyAid, round,
  resupply). With the board's Job kind off, the 2.22.5 own picks still run, so nothing goes unserved.

## 6. CHANGELOG text

English:
- Outside rescue on the work board: every rescue is a run that ends 帶回 (brought in) or 放棄 (gave up) with a spoken reason.
  When the way fails, the run picks another exit up to two times. It never reuses the exit that failed. While an enemy is
  close it waits for the water party and leaves with it, or gives up after `coverwait` seconds (default 60). An enemy that
  comes near before the grip sends it back to waiting instead of ending it (`<CareFixes outsideretry>`).
- BuddyAid (air and suits for the trapped, doors for the stuck), the ward round and the medic's resupply are work board jobs.
  Their old pick rules became the board's appraisal. Air for someone whose air is running out is Life work, with the clock
  taken from vanilla's oxygen rates (`<CareFixes rescueboard>`).
- The ward round only starts while the ship mode is calm (the old combat, boarders, damage-control and fire flags with
  shipmode off).
- The stretcher is part of the treatment-bed drag now (one objective, two modes). It also carries out the plan's Carry
  offer. Same steps, same "cwp stretcher" label.

繁體中文：
- 出艙救援交給工作板：每次救援都是一趟「救援行動」，結局只有「帶回」或「放棄」，放棄一定會說出原因。路走不通時最多換兩次出口，不會再走失敗過的那個出口。附近有敵人時，會先等水中小隊再一起出去，等超過 `coverwait` 秒（預設 60）就放棄；還沒抓住傷患前有敵人靠近，會回到等待，不會直接放棄（`<CareFixes outsideretry>`）。
- 互助（替受困的人送空氣和潛水衣、替卡住的人開門）、巡房、醫官補給都改成工作板的工作，舊的挑人規則變成工作板的評估；替快沒氣的人送空氣算救命工作，時限依原版的缺氧速度估算（`<CareFixes rescueboard>`）。
- 巡房只在船況平靜時開始；關掉 shipmode 時沿用舊的判斷（戰鬥、登艦、損管、失火）。
- 擔架併入送病床的拖運（一個目標、兩種模式），也負責執行計畫裡的「抬人」工作；步驟不變，標籤仍是「cwp stretcher」。
