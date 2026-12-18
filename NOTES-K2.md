# NOTES-K2 (2.22.7, work package K2) — requests to the integrator

Delete this file at merge. Everything here is outside K2's files.

## 1. Self-check wiring (Dev/* or App/*)
- One accessor: `BoardJobs.SelfCheck()` returns null when every check holds, else one zh-TW line. It covers 執行器 (a)–(c) and 雜務 (a), (b). Print it with `Log.Problem(LogArea.Board, …)` from the periodic self-check, at most once a minute. It allocates only on failure.
- The parts, if you want them separately:
  - `Executor.Trips.OutsideTable(list)` (a)
  - `Executor.Trips.SilentReplaced == 0` (b)
  - `Executor.Trips.PlaceFailuresWithin()` (c)
  - `BoardJobs.Wave2 && BoardJobs.LegacyRuns > 0` (雜務 a)
  - `BoardJobs.PinBroken()` (雜務 b)
- F3 / `cwp_board`: please print `Executor.Trips.Refused`, `SilentReplaced`, `PlaceFailures` and `PlaceFailuresLast` (-1 means no previous round yet).

## 2. Round lines and RESULT fields (App/Outcomes*)
- `("收納", Storage.RoundLine)`: add it to the round lines; it returns "" when nothing happened. `("雜務", BoardJobs.ChoresRoundLine)` is already wired by C0.
- RESULT fields:
  - `chores_jobs` = `BoardJobs.ChoresGranted`
  - `chores_capped` = `BoardJobs.Capped`
  - `exec_refused` = `Executor.Trips.Refused`
  - `exec_replaced` = `Executor.Trips.SilentReplaced`
  - `exec_placefail` = `Executor.Trips.PlaceFailures`
  - `storage_full` = `Storage.FullZones`
  - `storage_lines` = `Storage.LinesPrinted`

## 3. Contracts for the other packages
- K4: the round line 雜務 counts the jobs by `BoardJob.Group`. The words, in this order: 收納, 掃地, 整理, 空罐, 換燃料, 充電, 保養, 物歸原主, 滅火器, 清製造機, 借出, 砲彈, 配槍, 軍需, 戰備, 解藥. Any other word goes under 其他.
  - Use `BoardJobs.ChoreOffer`, `ChoreAppraisal`, `Carry`, `Interrupted` and `JobCache<T>` (Board/Jobs/BoardJobs.Wave2.cs).
  - Set `Closed`, which makes the job a wave-2 job: it is capped and counted.
  - For the legacy pick, call `BoardJobs.Legacy(job, () => bot)`.
  - `ChoreOffer` takes optional `prevented` (lives, Rest layer) and `ship` (a Ship stake with those lives).
  - New `BoardJob.Priority`, of type `Func<float>`, gives an objective that is not a trip its own fixed priority. It works leased (through the Job kind's band) and legacy (through Actuator.Run). The overhaul uses it.
  - The ladder: in wave 2, Sidearm and Recharge must gate themselves, the way FloorSweep, Tidy, Reshelve and CarryBack now do.
- K1:
  - `StockLedger.Needs(RemedyKind.Refill/Recycle)`: Empties reads a remedy's `Target` as the entity id of the empty item. A need that names no item brings the empties routine's next round forward.
  - A `SalePile` remedy's `Target` is likewise the item's entity id (Storage.FindSales).
  - Empties offers carry `StockLedger.GapLives(prefab)` as Prevented. A need whose `Driver.Class == WorkClass.Life` makes the offer a Ship stake.
- Remaining `ItemIndex.` readers outside K2:
  - Recharge.cs:272 and PlayerRequests.{Ask,FabHelp,Route} (K4)
  - StockTargets.Count/Craft (K1)
  - Dev/DevTest.StationsSmoke.cs:60-91 (integrator)
  - K2's Loadout no longer reads ItemIndex.

## 4. Ratchets (tools/ratchet.txt, lower at merge)
- After K2:
  - R34 18 → 11
  - R23 10 → 9 (Empties' Leases.Request is gone)
  - R22 424 → 397
  - R20 127 → 126
  - The others are unchanged: R14 99, R17 201, R19 12, R29 173.
- The one remaining K2 R34 site is tagged `// R34 legacy jobswave2`: Storage.Reshelving.cs, the old claim, kept on the legacy path.

## 5. Notes for settle
- No edit outside K2's assigned files. Storage.Choosing.cs (K2's) now also excludes the player-designated sale pile from `Searchable`, as it already did for the decon bin. HomeFor, the zone map and Empties' safe scrap rules are unchanged.
- No new switch, no new line id, no new settings label.
- New source files (run inspect update):
  - Board/Execution/Executor.TripGuard.cs
  - Board/Jobs/BoardJobs.Wave2.cs
  - Board/Jobs/BoardJobs.SelfCheck.cs
  - Logistics/Upkeep/Upkeep.RoundJobs.cs
