# NOTES-K4 (2.22.8, work package K4: claims, weld, Teamwork)

Requests for the integrator: these are shared files that K4 does not own. The integrator deletes this file at settle.

## 1. Edits made outside K4's list (please review at the merge)

- `Escort/Order/Escort.Sortie.cs` (new file, beside K4's `Escort.Reinforce.cs`). It holds the conditional sortie BoardJob: a reinforcement call is a board job under helpboard. It is split out so that Escort.Reinforce.cs stays at or under 400 lines.
- `Hauling/Haul/AIObjectiveHaul.cs`: one line in `Act`. `SalvageAirCheck();` became `if (SalvageAirCheck()) { return; }`, so the salvage haul waits while the low tank is swapped.
  - The haul's step functions (`Fetch`, `Deliver`) live outside the `*Salvage*` files, and this is the only place a sub-step can make the haul wait.
  - Both the swap and the line ride on salvagewrecks (default off).
- `DamageControl/Dispatch/Dispatch.Why.cs`: one call site now passes `out _`, because `Dispatch.Denied` gained the `out float seconds` argument for the method choice. The file is in K4's Dispatch folder; it is listed here because it is easy to miss.
- `Duties/Investigation/Investigation.Board.cs`: `OnBoard` is now internal instead of private, because RosterSweep.Counts reads it.
- `Logistics/Storage/FloorSweep.Trips.cs`: new `ClearObjective(item, bot)`, used by Teamwork's helpboard ClearPath job.

## 2. Self-check wiring (Dev/, integrator-owned). Print only when something is wrong.

| Check | Accessor | Fails when |
|---|---|---|
| 焊補 (a) | `Dispatch.SealUnoffered` (int, round), `Dispatch.SealUnofferedLast` ("G123（艙名）") | > 0. While weldboard decides, every open breach of a staffed Seal job gets a Seal offer every second. |
| 焊補 (b) | `RosterSweep.ClaimsOnBoard(ErrandSource.Foam)`, `RosterSweep.ClaimsOnBoard(ErrandSource.OutsideWeld)` | > 0. Errands 11/17 claimed while weldboard decides. |
| 焊補 (c) | `Dispatch.SealStallMissed` (int), `Dispatch.SealStallLast` (string) | > 0. A Seal lease with no weld progress for more than `WeldWatch.Stall + 1` s ended for some cause other than Stalled. |
| 認領 (a) | `ClaimBook.HoldsWhileSolved(WorkKind.FireTeam / WorkKind.DoorJob / WorkKind.DamageDuty)`; context: `ClaimBook.HoldsThisRound(kind)` | > 0. A ClaimBook hold of a kind whose spec in force is board-solved. |
| 認領 (b) | `RosterSweep.ClaimsOnBoardLine()` ("" = fine); per source `RosterSweep.ClaimsOnBoard(src)`, `RosterSweep.ClaimsThisRound(src)` | non-empty. A `RosterSweep.Claim` call from a source whose 2.22.8 board path was on. |

**Board path by source** (`RosterSweep.BoardPathOn`):

| Source | Path is on when |
|---|---|
| Foam (11), OutsideWeld (17) | `WeldReach.OnBoard` (weldboard latched && `Dispatch.BoardDecides`) |
| Teamwork (19) | `Teamwork.HelpClaimOnBoard` (helpboard latched && BoardJobs.On; Stretcher and MedicSupply are excluded because they stay on the medical path) |
| Sortie (18) | `Escort.SortieOnBoard` |
| Investigation (22) | `Investigation.OnBoard` |
| DoorPatrol (23) | `DoorIntents.BoardDecides` |
| ReactorRod (28) | declared by its owner: lint A8 keeps the name `ErrandSource.ReactorRod` in DamageControl/Reactor/, so K4 cannot name it. **K3:** please call `RosterSweep.BoardPath(ErrandSource.ReactorRod, () => <the owner decides>)` once, for example from ReactorOwner's static constructor or round reset. Until then, rod claims are counted in `ClaimsThisRound` but never as violations. |

**Round line and RESULT:**
- The `Dispatch.RegressionLine()` round line already appends `焊料用完 n；船外焊 o、泡沫 p` (`Dispatch.SealLine`), and only when one of them is non-zero.
- RESULT field `welders_zeroed=` = `Dispatch.WeldersZeroed`. Also available: `Dispatch.SealOutsideRuns`, `Dispatch.SealFoamRuns`.
- Optional, for the 拾回 part of the round line or cwp_board: `WreckSalvage.TurnedHome`, the site runs turned into their return leg this round.

## 3. Ratchets (tools/ratchet.txt, lower only)

- **R35: 12 → 7**, measured with `python tools/lint_cwp.py CrewWorkPriorities/CSharp/Shared` in this worktree. K4 tagged:
  - Dispatch.Leases.cs ×2 (`// R35 legacy damageboard`: the `book` field and `book.Hold`);
  - WeldReach.Outside.cs (`// R35 legacy weldboard`, errand 17);
  - Investigation.cs (`// R35 legacy survey`);
  - Escort.Reinforce.cs ClaimSortie (`// R35 legacy helpboard`);
  - Teamwork.cs:166, retagged `// R23 legacy rescueboard // R35 legacy helpboard`. It was already exempt, so the count does not change.
- No other ratchet moved by K4. Lint results: R17 201/201, R19 12/12, R20 126/126, R22 396/397, R23 9/9, R34 0/0.

## 4. REFERENCES (docs/REFERENCES.md, from R102)

| Ref | Repo | Tag | File / lines | Used in | Kind |
|---|---|---|---|---|---|
| R102 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `BarotraumaShared/SharedSource/Characters/AI/Objectives/AIObjectiveFixLeak.cs`. `Act` :97 (the welding tool `FindItemByTag("weldingequipment")`), :131-140 (no welding fuel with Condition > 0 → AIObjectiveContainItem refuel; its abandon abandons the fix) | `DamageControl/Repairs/WeldReach.Board.cs` (`FuelOut`), `Board/Execution/Actuator.Watch.cs` (`StallWords`: 焊不動（沒有焊槍／焊料用完）), `DamageControl/Dispatch/Dispatch.Seal.cs` (`SealEnded`: the zeroed welder, WeldDry) (2.22.8 K4) | idea only (the same tests, read from outside) | Terms: R5 |
| R103 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `BarotraumaShared/SharedSource/Characters/AI/Objectives/AIObjectiveContainItem.cs`: `CheckObjectiveState`/`CountItems` :94-131, `Act` :178-221 (RemoveExisting + predicate, ConditionLevel). `AIObjectiveFindDivingGear.cs` :137-163 (vanilla swaps a tank only under MinOxygen 10) | `Hauling/Haul/AIObjectiveHaul.Salvage.cs` (`SwapLowTank`) (2.22.8 K4) | API use | Terms: R5 |

## 5. priorities.xml wording (integrator)

- **helpboard note:** it now covers more than Teamwork. Suggested zh-TW:

  > 2.22.8：helpboard="true" 協作（接手、遞物、清路、送電池）和陪同增援出艙都改成工作板上的工作，由工作板挑人；false＝2.22.7 的直接指派（RosterSweep.Claim）。醫療的擔架和醫療補給不受影響。

- **weldboard note** (if the C0 text does not already say this):

  > 2.22.8：weldboard="true" 每個破洞都上工作板，由工作板依每個人的情況選方法（艙內焊、船外焊或泡沫，取最快的）；焊槍沒燃料或 15 秒沒進展就換人；false＝2.22.7 的船外焊／泡沫指派（errand 17、11）。

## 6. Notes for the other packages

- **K1 (FoamGrenades.Method)**
  - K4 calls `FoamGrenades.Method(bot, gap, out float seconds)` from `WeldReach.FoamFor`. It reads `seconds` as the total seconds until the gap is foamed: walk plus throw. It is compared with the inside weld (HullChart walk + `gap.Open * WeldSeconds`) and the outside weld (walk + `OutsideSetupSeconds` 45).
  - A null return or infinite seconds means "no foam for this bot".
  - The board's foam drop is created in `WeldReach.MakeFoam` as `AIObjectiveFoamGrenade { Single = true }`. If FoamGrenades keeps a recent-drop memory (FoamedNear), please record board drops there too, or tell K4 the accessor to call from `WeldReach.FoamStopped`.
- **K3:** see the ReactorRod row in §2 (`RosterSweep.BoardPath`).
- **Teamwork.HelpJobs:** now also calls `Escort.PublishSorties(now)` first, so the sortie jobs ride on the same source slot (協作與電池工作) and the same try.

## 7. W5 (ROADMAP "From 2.22.7 (review)"), under `<BoardFixes jobswave2>`, same seconds, no new switch

The item dictionaries stay as eligibility, unchanged. The bot's own failure memory is noted on the job's key with the same wait:

| Feature | Where | Cause | Wait |
|---|---|---|---|
| Empties | Failed | CraftRetry (scrap/recycle) or Failed | SkipTime 600 s |
| Empties | ScrapRefused | CraftRetry | SkipTime 600 s |
| Upkeep | overhaul end | the cause if it has a cool-down, else Failed | OverhaulSkip 300 s |
| Upkeep | restock end | Failed | RestockSkip 600 s |
| FloorSweep | Backoff | Failed | the growing wait (FloorSweep's PlaceFor was already noted, NoPlace) |
| Tidy | the bot's no-place and vanilla no-cabinet waits | NoPlace / Failed, on a per-item sub-key (`Tidy.ItemKey`) | FailCooldown 600 s |

The Tidy job is the bot's own, so the lease core never reads the per-item sub-key, like 2.22.6's medical sub-keys. It is there for cwp_board and the 失敗記憶 count.
