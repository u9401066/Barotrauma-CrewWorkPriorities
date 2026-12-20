# NOTES-K4 (2.22.9): requests to the integrator and other packages

K4 of 2.22.9 (SPEC-2.22.9 §3.5, §3.9, §3.11, §5 K4). The integrator reads this file when merging and deletes it at settle.

## 1. Edits outside K4's files (unavoidable, made in this commit)

OldPathMeter.cs and the P1/P2 symbols are deleted, so these readers had to change in the same commit to keep the build green:

| File (owner) | Change |
|---|---|
| `App/ModuleList.cs` (integrator) | `OldPathMeter.Register` removed. |
| `App/Outcomes/Outcomes.cs` (integrator) | the `損管舊路徑` round report removed. |
| `App/Outcomes/Outcomes.Round.cs` (integrator) | `OldPathMeter.ResultFields()` replaced by `Dispatch.SharedFields()` (` shared=n sealsafety=s`). |
| `App/Outcomes/Outcomes.Actuator.cs` (integrator) | the `派工比對` part removed (`Dispatch.Matches` is gone with P1). |
| `App/BoardKinds.cs` (K1) | the `Dispatch.ActuatedSpec` define removed (the spec is deleted; `BoardSpec` has no `When` now). |
| `Dev/DevTest.ActuatorSmoke.cs` (integrator) | the `Dispatch.DutyClaims` check removed (P2's claims are deleted). |
| `Dev/DevTest.RosterSmoke.cs` (integrator) | the DamageDuty ClaimSmoke replaced by a comment (no ClaimBook in Dispatch). |
| `Dev/DevTest.Meter.cs` (integrator) | the `Dispatch.HeldOver` branch removed. |

## 2. Wiring the integrator still has to add (App/Outcomes, Dev)

- **Round line 潛水裝 (§10.2):** `Audit.Report("潛水裝", DivingGear.CarryHoldLine);` in `Outcomes.cs`. It returns "" when nothing was held.
- **RESULT `suit_held=` (§10.4):** append `DivingGear.CarryHoldFields()` to the RESULT fields in `Outcomes.Round.cs`.
- **The 損管 line already has the shared-rule part.** `Dispatch.RegressionLine()` now ends with
  `；共用規則 n 秒、A2 封洞安全 s 秒`. The part is omitted when both are 0. Nothing to wire.
- **Self-check 潛水裝 (§10.3).** Add a LiveCheck that fails when `DivingGear.CarryHoldFaults > 0` and shows `DivingGear.CarryHoldFault`.
  - (a) No dive trip is added while the carry is in time.
  - (b) No trip is held while the carrier's own clock is shorter than the carry.
  - Each fault is also a `Log.Problem` line: `[CWP 潛水裝] …（自檢 潛水裝）`.
- **Digests and parsers:** tolerate the missing `oldpath=` and the new `shared=`, `sealsafety=` and `suit_held=`.
- **Dead Dev code:**
  - `DevTest.Meter`'s `HeldOverSec` is always 0 now and can go.
  - `Dispatch.Plan`, `Dispatch.Keeps` and `Dispatch.Stale` are used only by `DevTest.EmergencyChecks`/`SealChecks`. They stay as pure rules for cwp:selftest. Delete them with those checks if you prefer.
- **`ReactorFuel.Legacy`** stays, because K1's `App/BoardKinds.Legacy.cs` and Dev still write and read it. Delete it after K1 deletes the legacy round.

## 3. priorities.xml (integrator)

- **`<Dispatch>` header note, lines 378-379:** the "舊路徑計數（2.22.4）…oldpath=a/b/c/d/e/f/g/h…" text is obsolete. Suggested text:
  `共用規則（2.22.9）：P1/P2 已刪除（D2 已達成）；工作板關或本回合交給原版時，損管完全交給原版。回合結算的損管那行寫「共用規則 n 秒、A2 封洞安全 s 秒」，[CWP RESULT] 多 shared=n sealsafety=s。`
- **`<ActuatorFixes>` note, lines 3463-3464:** the "2.22.4：false 時走的舊路（P1…）…（D2，還沒達成）" text is obsolete. Suggested text:
  `2.22.9：P1/P2 已刪除（D2 已達成，12-18 三回合 P1 0 秒、P2 0、退回 0）。`
- **`<Dispatch margin>`:** no longer read by any code path. It was only used by the deleted 2.20.7 pick's hold rule, and `Dispatch.Keeps` is selftest only. Either retire the key in 2.22.10 or mark the note "（2.22.9 起沒有作用）". No behaviour depends on it now.
- **`<StockFixes>`, `<ShipFixes>`, `<HomeFixes>`:** K4 found nothing more to change. C0 already removed the retired attributes and the K4 reads are all deleted.

## 4. Texts (integrator)

No new line ids.
- **Deviation from §9:** `stations.suit.deferred` is **not** reused for the held suit trip.
  - Its text ("我先守著砲位，房間真的要進水再去穿潛水衣。" / "I'll stay on the gun…") is about the gun post and would be wrong for a bot dragging a casualty.
  - The carrier has already said `evac.carry` for the room.
  - If a line is wanted, a new id `evac.carry.suitlater` could be added (chatter, once per carry):
    - zh-TW: `我先把[patient]拖出去，再去穿潛水衣。`
    - English: `I'll get [patient] out first, then suit up.`
    - zh-CN: `我先把[patient]拖出去，再去穿潜水服。`
  - K4 does not speak it until the id exists.
- **Host Detail lines** (zh-TW journal, area Damage):
  - `[CWP 潛水裝] {bot} 抱著 {patient} 撤離中（還有 {s} 秒），{換氧氣瓶|穿潛水裝}延後`
  - `[CWP 潛水裝] {bot} → 撤離逾時，先{換氧氣瓶|換裝}`
- **When damage control goes to vanilla:** one Key line `[CWP 損管] 指派：交給原版（工作板關、影子模式，或損管本回合交給原版）`. The board is off, in shadow mode, or the kind is isolated.

## 5. docs/REFERENCES.md rows (integrator)

| Id | Repo | Tag | File | Use site | Kind |
|---|---|---|---|---|---|
| R-9.3 | FakeFishGames/Barotrauma | v1.15.40.0 | `Characters/AI/Objectives/AIObjectiveGetItem.cs` :309-312 (selecting a character target, then deselecting); decompiled DedicatedServer 1.15.40.0 `AIObjectiveRescue.OnDeselected` → `character.DeselectCharacter()` | `Logistics/DivingGear/DivingGear.CarryHold.cs`, `SuitRun.EvacCarry.cs` (why a suit trip drops a carried patient; the hold) | idea only |
| R-9.5 | FakeFishGames/Barotrauma | v1.15.40.0 | vanilla AIObjectiveFixLeaks / AIObjectiveRepairItems / AIObjectivePumpWater loops (run unchanged when `Dispatch.BoardDecides` is false) | `DamageControl/Dispatch/Dispatch.cs` `ToVanilla`, `Dispatch.Rank.cs` | idea only |

The vanilla facts used by `SuitRun.CarryInTime` (decompiled DedicatedServer 1.15.40.0):
- `Character.IsLowInOxygen => CharacterHealth.OxygenAmount < 100f`
- `Ragdoll.HeadInWater`
- `HumanAIController.HasDivingGear(Character, float = 0, bool requireOxygenTank = true)`

The code cites them at the use site.

## 6. Ratchets (measured with `python tools/lint_cwp.py CrewWorkPriorities/CSharp/Shared` in this worktree)

| Rule | Baseline | After | Delta |
|---|---|---|---|
| R36 | 562 | 373 | −189 |
| R22 | 396 | 395 | −1 |
| R23 | 8 | 8 | 0 (no K4 site was counted) |
| others | | | unchanged |

What remains of R36 in K4's folders:
- **R36 in K4 files: 0.** Every remaining Tier B site is tagged `// R36 kept <key> 2.22.10`:
  - jobswave2: about 20 claim and Legacy sites;
  - weldboard: `FoamGrenades.cs`, `WeldReach.Outside.cs`;
  - reactorowner: `ReactorFuel.Errand.cs`;
  - fireboard and doorboard: the ClaimBook lines in `FireFighting.Leases.cs` and `DoorControl.Leases.cs`.
- The other 8 untagged R36 hits outside Foundation/Configuration and Dev are in `Work/RosterSweep/` (K1's).

## 7. K1: callers of the four-argument `RosterSweep.Free(c, need, site, legacy)`

The callers are unchanged. All of them are jobswave2 legacy picks tagged R36. If K1 changes or deletes the overload, these are the sites:
- Extinguishers.Start:79, FoamGrenades:284, WeldReach.Outside:147
- Ownership.CarryBack:68, Recharge.Start:43, Refuel.Jobs:190
- FloorSweep:224, Storage.Reshelving:48, Tidy:196
- Upkeep.Overhaul:122, Upkeep.Restock:244, Upkeep.Round:222, Fabrication.Board:112
- AmmoStock.Running:113, Armory.Arming:25, Armory.Quartermaster:59
- Sidearm.Trip:28, :154; HuskMeds.Doses:88; Husks.Cures:52, :57; TurretAmmo.Runner:34

## 8. K3: DivingGear's use of Gunnery

`DivingGear.Board.cs` uses `Gunnery.Ask`, `Gunnery.Live` and `Gunnery.Publish` for the pinned SuitUp/StowSuit leases. If K3 deletes `Gunnery.Ask` (§5 K3), keep an equivalent that the SuitUp/StowSuit kinds can call, or tell the integrator so the two call sites can be moved at merge.

## 9. Deferred to 2.22.10 (ROADMAP, with reasons)

- **Trip-table fold for `Upkeep.Overhaul` `overhauls` and `Armory.Quartermaster` `handovers`** (SPEC cut item 5, the stated default).
  - The overhaul table is read by six files: the restock, the round and its jobs, the home backlog, and the pause that puts the jobs back.
  - The quartermaster table is read by the arming pick, `Armory.Promised` and the board.
  - Neither board path has been played on 2.22.8.
  - The deferral is noted at both declarations.
- **Rod swap fold (`AIObjectiveSwapRod` into `AIObjectiveSwap`, D-8.32).**
  - SPEC §3.12 folds it only with reactorowner's Tier B evidence. reactorowner is kept, and its legacy owner path still uses the rod executor.
  - Folding it without a round on 2.22.8 would change the reactor owner's executor unproven.
- **`ClaimBook.cs`** stays. It is used by fireboard and doorboard, both Tier B (C0's table). P2's use is deleted.
