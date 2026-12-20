# NOTES-K1 (2.22.10, wf/K1): changes for the integrator and the other packages

K1 touched only its own files, plus one argument in `Dev/DevTest.MindsSmoke.cs` (see §1.6). Everything below is a change
in a file K1 does not own. Each item says which file and which edit. Removed at settle.

```mermaid
flowchart LR
  K1["K1 commit (wf/K1)"] --> I["integrator: Dev live check, Outcomes, Heartbeat, Wiring, ratchets, REFERENCES"]
  K1 --> K2["K2: WhyId on its publishers, Modules.Patched, HostFiles"]
  K1 --> K3["K3: HostFiles, ItemBackoff users"]
  I --> S["settle: CHANGELOG, memory bank"]
```

```mermaid
flowchart TD
  W["CWP123 finding"] --> P{"file in the Pending table?"}
  P -->|yes| L["printed with its owner, not counted"]
  P -->|no| F["INSPECT problem"]
  L --> C["owner converts the writer"] --> R["integrator removes the Pending row"]
```

## 1. Integrator

### 1.1 Dev live check (Dev/DevTest.LiveCheck.cs)
Register three new groups next to the existing ones. The check signature is unchanged: `Check(name, ok, detail)`.
```csharp
Group("不變式", () => WorkBoard.InvariantCheck(Check), none, failed); // 2.22.10 K1 §10.3: V1-V4 at run time
Group("計時器", () => Cadence.SelfCheck(Check), none, failed);        // 2.22.10 K1 §10.3: ≤ 12 due a frame; no stray DueNow
Group("文字", () => WorkBoard.TextCheck(Check), none, failed);        // 2.22.10 K1 §10.3: reason ids; line table complete
```
`WorkBoard.InvariantCheck` part (c) uses the same formula as `DevTest.EconomySmoke`'s risk-cap check (`Check("風險上限：…")`), so
that duplicate check can go.

### 1.2 RESULT fields and round lines (App/Outcomes)
- `timers_peak=` reads `Cadence.Peak`, the most Cadence timers due in one frame after the first 60 s.
- `why_none=` reads `WhyWords.NoneSpoken`, the reasons asked for a spoken line without an id; it must stay 0.
- `invariant_fail=` reads `WorkBoard.InvariantFailures`, the failed parts of the last 不變式 run.
- `dock_scoped=` (optional) reads `WorkBoard.DockScoped`, the bids left out by the docked roster scope.
- The 效能 round line appends `Cadence.Words()` ("計時器：錯開 N 個、同一幀最多 M 個").
- The 路徑快取 summary (`PathCache.Summary()`) now ends with "、核對 c 次、重找 d 條" once a comparison was made.

### 1.3 The trace incident log (App/Heartbeat.cs:59 → Outcomes light phase)
Move `Incidents.Update();` out of `Heartbeat.SortObjectivesPostfix` (the AI patch) into the Outcomes phase's light entry.
`Incidents.Update` no longer calls `WorldState.Refresh()` and has no LINQ. It now has its own clock
(`Cadence.Due(ref nextUpdate, …, UpdateInterval)`) and returns at once while `Config.Trace` is off, so it can be called
every frame from the light entry.

### 1.4 R39 at the K1 merge (after K2 and K3 have moved their callers to `ShipMode.Gate`)
- `Speech.Crisis()` (Crew/Speech/Speech.Events.cs) now only reads `Speech.Policy.InCrisis` (the `ShipCrisis` delegate; the
  WorldState fallback is gone). Its only caller is `Medical/Plan/CarePlan.Deferred.cs:125` (K2: `ShipMode.Gate(ShipGate.Calm)`).
  Once that call is gone, delete `Speech.Crisis()`: R39 drops by 1.
- `IncidentBook.Calm()` stays. It cannot be a ShipMode reader, because `App/ShipSignalSource.cs:67,69` feeds it into the
  ship mode's signals (it would read itself). Once K2 (`MedicalCrafting.cs:161`) and K3 (`AmmoStock.cs:166`) read
  `ShipMode.Gate`, move its two remaining terms inline into `ShipSignalSource` and `Wiring.cs:126`
  (`!IncidentBook.Open(IncidentKind.EnemyVessel) && !WorkBoard.DeadLetterOpen()`) and delete it: R39 drops by 1.

### 1.5 Ratchets (tools/ratchet.txt) as measured in wf/K1 (lint over Shared)
R20 121 (122), R29 167 (169), R38 30 (31). The others are unchanged: R14 99, R17 201, R18 1, R19 12, R22 384, R23 2, R37 25,
R39 13. Record them after the merge. The R18 site is `Medical/FirstAid/FirstAidRules.cs:97` (K2), not the incident log.

### 1.6 One edit outside K1's files
`Dev/DevTest.MindsSmoke.cs:156`: the last argument `, true` of `new MindContext(...)` is removed. `MindContext.StateScale`
is gone (dead since `statescale` retired in 2.22.9; the rules are always scaled). Without this edit the build fails.

### 1.7 HostFiles conversions (CWP123, V9): the Pending table in tools/inspect/Analyzers/CWP123.cs
Remove each row once its file is converted.
- `Foundation/Configuration/UserSettings.cs:41` (integrator): `Folder => HostFiles.Root;`
- `App/Reports/Reports.Catalog.cs:123` (integrator): `string path = HostFiles.Path("reports", "catalog.txt");` and
  `Directory.CreateDirectory(Path.GetDirectoryName(path));` before the write. The file moves out of the mod folder; say so
  in the console line and the docs.

### 1.8 Wiring
No new delegate. `Speech.ShipCrisis` (Wiring) is now the only crisis source the radio reads.

### 1.9 REFERENCES rows (docs/REFERENCES.md, numbered from R139)
| R139 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Items/Components/Machines/Steering.cs` (`AutoPilot`, `MaintainPos`, `PosToMaintain`, `LevelStartSelected`, `LevelEndSelected`, `TargetVelocity`, `SteeringInput`, `DockingModeEnabled`, `SetDestinationLevelStart/End/Tactical`, `SetMaintainPosition`) | `tools/inspect/Analyzers/CWP120.cs` (the helm's write points, V5) | idea only (member names) | Terms: R5 |
| R140 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Items/Components/Machines/Pump.cs` :47 `FlowPercentage`, :85 `IsOn` (= `IsActive`) | `tools/inspect/Analyzers/CWP120.cs` (the pumps' write points, V5) | idea only | Terms: R5 |

R1 gets one more use site: `Board/Chart/PathCache.Search.cs` `Verify` sets up the search as `Search` does.
The code already cites R139 and R140; if other packages take those numbers first, renumber the CWP120.cs comment.

### 1.10 Approximations (A-list, spec §16)
- A-10.9: in a dead letter, "too late" (來不及) and "no way" (到不了) both map to `WhyId.Unreachable`.
- A-10.10: the docked roster scope (below, §3).
- A-10.11: the path cache compares cached and fresh walks from the start room's anchor (the bot's straight leg to it is
  not compared); 3 misses in a row (over 25 % and 2 s) drop the pair's route. The audit compares one leased bot's route
  every 30 s.

## 2. K2
- `WorkFeed.Block(key, why, WhyId reason = WhyId.None)`: pass the id. Boarding.Firing passes `WhyId.Lane`, and the water
  publisher passes its `water.why.*` ids. A dead letter takes the feed's id first.
- `RescuePatches.OwnerOn` becomes `Modules.Patched(m.Name)`: true for a module without patches while not gated, and for a
  patched module that is installed (and kept when disabled while gated).
- `Patcher.Patch(..., bodies: new[] { "OldBody1", "OldBody2" })` records one binding per old body (`key|body`). RescuePatches and
  TreatPatches pass their bodies.
- CWP123 Pending (K2):
  - `Medical/Knowledge/BloodTypes.cs:46`: `Folder => HostFiles.Root`.
  - `Medical/Derivation/Derivation.Report.cs:58`: `HostFiles.Path("reports", "meditems.txt")`.
  - `Medical/Knowledge/MedicalKnowledge.Report.cs:28`: `HostFiles.Path("reports", "medical.txt")`, with the folder
    created before the write.
- Free tests the 2.22.10 review found outside `Roster.Free`:
  - `Medical/FirstAid/MedicDuty.cs:30` `FreeFor` (a caregiver test: available, orders, treating, occupied).
  - `Medical/Surgery/TablePrep.cs:231` `Idle`.

  Convert them to `Roster.Free(bot, need, site)` with a `FreeNeed`, or say why they stay.

## 3. K3
- CWP123 Pending (K3): `Logistics/Stock/ConsumptionFile.cs:91`:
  `return HostFiles.Path("campaigns", $"{name}_{Fnv(seed):x8}");`
- `ItemBackoff.Note(item, cause, now, purpose, seconds)` and `Blocked(item, now, purpose)` are live; nothing calls them
  yet. `purpose` is the feature's `ErrandSource` or `WorkKind` as an int.
- The docked roster scope: `WorkBoard.DockScope` leaves station bots out of a crew sub's Upkeep and Chore offers. This
  applies while docked to our station and while `ShipMode.Calm`, and only when a bot outside the station passed the free
  test too. Keep, Deliver and Restock are never scoped. A K3 offer that needs a station bot for sub work in calm should
  pin it (`PinnedTo`).

## 4. K4
- `inspect.ps1 docs` runs `replay machines --diagrams work\machines.json`. The JSON is an array of `MachineDoc`:
  - `Name`, `Start`, `Ignored`, `Problem`, `Mermaid` (the stateDiagram-v2 text, without a fence);
  - `States`: `Id`, `Zh`, `Kind`, `Seconds`, `OnTimeout`, `Dwell`, `Holder`;
  - `Edges`: `From`, `Event`, `To`, `Preempts`.

  docgen.py writes `docs/generated/MACHINES.md` from it, one diagram per spec. The last line printed is
  `MACHINES specs=14 … diagrams=14 -> <path>`.
- docs (ARCHITECTURE "deliberate differences", V5): pumps have no CWP writer; vanilla's `AIObjectivePumpWater` sets
  them, and CWP120 refuses any CWP write.
- TESTING: the new self-check groups 不變式, 計時器 and 文字 (§1.1).

## 5. CHANGELOG bullets (settle)
English:
- Board: four runtime invariants (every lease has a spec and every board objective a lease; no Rest work while a Life task
  a bot could take stands open; no grant above its risk cap; no lease on a player and no device write right after a
  player touched it), checked in the live check's new 不變式 group.
- Inspect: CWP121 (every work kind is registered), CWP122 (every owner-solved kind says why its risk is not capped),
  CWP123 (file writers only in the host-file list, paths through `HostFiles`), CWP120 now covers the helm and the pumps.
- Dead letters carry a reason id (`WhyId`); `cwp_board why` shows it; a reason spoken without an id is counted.
- Radio: one policy table (`Speech.Policy`); crisis comes only from the ship mode.
- Perf: the hull chart waits 2 s for water and door changes to settle (a lethal change still rebuilds at once); docked
  and calm, station bots do not bid on the sub's chores while a bot aboard can; the path cache compares like with like
  and drops a route that is off three times in a row; the trace incident log no longer refreshes the world or uses LINQ.
- Timers: the board's tick runs on `Cadence.DueNow`; the live check counts timers due in one frame (計時器).
- Patches record one binding per old body; `Modules.Patched` answers for modules without patches.
- Generated docs: `inspect.ps1 docs` writes the machine documents (Mermaid per spec) for MACHINES.md.
- Dead code removed in Board, Crew, Domain and Foundation (about 30 members), including `MindContext.StateScale` and the
  bidder cell's unused neutral bid.

繁體中文：
- 工作板：四條執行中的不變式：
  - 每個租約都有規格，工作板開的目標都綁著租約；
  - 有人命的工作還有人能做時，不會在做雜事；
  - 派出去的工作不超過風險上限；
  - 玩家不拿租約，玩家剛動過的裝置不改。

  由即時檢查新的「不變式」組檢查。
- 檢查工具：CWP121（每種工作都有登記）、CWP122（不是工作板解題的工作要寫明為什麼不設風險上限）、CWP123（寫檔只在主機檔案清單裡，路徑經 `HostFiles`）；CWP120 加上駕駛台和水泵。
- 死信帶原因 id（`WhyId`），`cwp_board why` 會顯示；沒有 id 的原因被說出口會計數。
- 無線電：一張發話規則表（`Speech.Policy`），危機只看船況。
- 效能：
  - 海圖等水量和門的變化穩定 2 秒才重建（致命變化仍立即重建）；
  - 停靠且平靜時，船上有人能做的話，站內的 bot 不競標船上的雜事；
  - 路徑快取用同一個起點比較，連續三次偏差就重找；
  - 追蹤用的事故紀錄不再刷新世界、不用 LINQ。
- 計時器：工作板的節拍改用 `Cadence.DueNow`；即時檢查會數同一幀到期的計時器（計時器組）。
- 補丁每個舊方法各記一筆綁定；`Modules.Patched` 也回答沒有補丁的模組。
- 產生文件：`inspect.ps1 docs` 輸出每台狀態機的文件（Mermaid），供 MACHINES.md 使用。
- 移除 Board、Crew、Domain、Foundation 約 30 個沒用到的成員，包括 `MindContext.StateScale` 和競標格子沒用到的基本出價。
