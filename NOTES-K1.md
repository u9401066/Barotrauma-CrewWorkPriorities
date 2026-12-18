# NOTES-K1 (2.22.4, runtime and perf) — for the integrator

## 1. Edits outside K1's files (unavoidable)

| File | Change | Why |
|---|---|---|
| `Logistics/Empties/Empties.Routine.cs` | `Survey(now)` now runs `SurveySteps(now, list)` to the end; `StartPass` takes `TakeSurvey(now)` | the survey body moved into K1's `Empties.Plan.cs` as steps (spread job "空罐回收"); R17 −1 (its `Item.ItemList` became `ItemScan.World`) |
| `Logistics/Empties/Empties.cs` | `Update`: `if (!SurveyReady(now)) { return; }` before `StartPass`; `Reset`: `ResetSurvey()` | the pass waits for the sliced survey (only while `Spread.Active`) |

No other file outside K1's list was touched. Nothing in Wiring, ModuleList, the plugin or Heartbeat needs to change:
`FrameDriver.Reset` is chained from `Perf.Reset` (Perf's module reset), so no ModuleList entry is needed (C0 report §5.8).

## 2. priorities.xml `<RuntimeFixes>` note text (zh-TW, replaces the slicer/patchclock sentences at lines 3220-3223)

```
       slicer（2.22.4）：每秒的工作分成八段（物品快照、情勢、損管評估、火警與派工、全船領域、工作板名冊、工作板求解、結果監看），
         一格畫面最多跑一段，每段 phasebudget 毫秒的預算（第 0、5 段 0.75 倍、第 7 段一半）；連續 3 秒超過預算印一行 [CWP 效能]，
         只有「結果監看」會延到每 5 秒跑一次，攸關人命和船的段從不延後。大的掃描（物品快照、出港前整備、出航檢查、醫療回報、空罐回收）
         攤在每格畫面剩下的時間裡，每個每格 slicedms 毫秒，CWP 一格畫面用到 framecap 毫秒就停到下一格；計時器的第一次在同一秒裡錯開
         （固定的雜湊，不用亂數，頻率不變）。畫格驅動 2 秒沒跑就退回舊的每秒一次並記一次（回合結算「效能」的退回舊路）。
         false＝照 2.22.3 每秒一次跑完（退回舊路就是它跑的次數）。
       patchclock（2.22.4，預設 false，診斷用，回合開始時生效）：這回合每個 CWP 補丁都不抽樣、完整計時，畫格計時也算進畫格外的補丁
         （會多花一點時間；量完請關掉）。 -->
```

## 3. docs/REFERENCES.md rows (proposed R37–R40; renumber if K2–K4 took them, and fix the three code comments listed)

| # | Source | Version | What | Used at | Kind | Note |
|---|---|---|---|---|---|---|
| R37 | evilfactory/LuaCsForBarotrauma | 1.0.125 | `HarmonyEventPatchesService.CoroutineManager_Update_Post` (the postfix on `CoroutineManager.Update` that publishes `think` / `IEventUpdate`), `LuaScriptManagementService` `think` alias | `Foundation/Modules/FrameDriver.cs` header: the frame driver runs from the existing think hook, one call per engine tick | API use | cited as "Ref R37" |
| R38 | FakeFishGames/Barotrauma (decompiled DedicatedServer 1.15.40.0 for line numbers) | v1.15.40.0 | `GameMain.Run` loop (`Timing.TotalTime += 1/60`, `Screen.Selected.Update`, then `CoroutineManager.Update`); `GameServer.StartGame` coroutine (StartRound, then roundStart at its end); `GameSession.IsRunning`; `Level.Seed`; `Item.ItemList`, `Item.ContainerItems` | `FrameDriver.cs` (arming per round, `Driving()`), `Cadence.cs` (`NewRound(Level.Seed)`), `ItemScan.cs`/`Empties.Plan.cs` (copies of the lists before slicing) | API use | cited as "Ref R38"; Terms: R5 |
| R39 | R. Nystrom, *Game Programming Patterns* ("Game Loop", "Update Method") | web edition | fixed-step loop, amortised per-frame updates | `FrameDriver.cs`, `Spread.cs` | idea only | No code copied |
| R40 | Jenkins CI cron syntax `H` (hashed offsets) | docs | deterministic per-job offsets instead of random jitter | `Cadence.cs` | idea only | No code copied |

Comments to renumber if the numbers change: `Foundation/Modules/FrameDriver.cs` lines 2, 3, 6, 9; `Foundation/Modules/Spread.cs` line 4;
`Foundation/Modules/Cadence.cs` line 6.

## 4. docs/ARCHITECTURE.md

- A24 (already reserved): "sampled patches (1 in 16) left out of the frame mark (`Perf.FrameMark`); `patchclock` measures them
  for one round (latched at round start; timed patch calls outside the spans are then added to the frame)."
- New APPROX worth a line (or fold into A24): the sliced item snapshot is the last complete walk, about 1-2 s old, at most 10 s
  (`ItemScan.FrontCeiling`) before a read walks synchronously; every reader already checks `Removed`.
- D11 (Cadence): "first due time offset by hash(key or caller member+line) ^ hash(Level.Seed), mod step, in 1/8 s; no Random;
  steps ≤ 1 s and slicer off get no offset."

## 5. docs/TESTING(.zh-TW).md

- RESULT: the 2.22.2 logtiers field `phase_max` (slowest "每秒世界" slot) is renamed **`world_max`** (Perf.ResultFields); the new
  K1 field `phase_max` is the slowest phase run. New fields: `frame_max frame_slow phase_max lazy board_avg board_max depart_max`.
- `App/Outcomes/Outcomes.Round.cs:108` comment (integrator file) still says "phase_max (ms)" for the logtiers field: read "world_max".
- The board's Perf slot "工作板" now counts one call per tick but its MaxTicks is per half (roster or solve), so BoardSmoke's and
  cwp_perf's "最慢一拍" for 工作板 is the slowest half; `WorkBoard.LastTickMs` is still roster + solve.
- `lazy` counts every run of the old 1 Hz chain (slicer off: all of them, A17); with the slicer on a run in the first 2 s after
  the round reset, before the first driven frame, is not counted.

## 6. Not changed on purpose

- `Work/StockTargets/*`, `Logistics/Recharge/Recharge.cs`, `PlayerRequests.Ask.cs`: their ItemIndex reads do not filter to one
  prefab (or ask for every item), so a bucket read would not be identical (cut item 3: only identical moves). `Route.cs:96` and
  `FabHelp.cs:176` moved to `ItemScan.ByPrefab` (same items: the index's candidates were filtered to `i.Prefab == prefab`).
- `ItemIndex.Build` skips the copy when the snapshot's walk (`ItemScan.Version`) is unchanged; candidates are still rebuilt.
