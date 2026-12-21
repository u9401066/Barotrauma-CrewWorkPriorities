# Active Context

> 中文摘要：目前的焦點：2.22.10（整合版，2.22 系列最後一版）已做好、審查並整理好（版本、變更紀錄、文件、憲法 v1.0.2；只做了離線檢查，從沒在遊戲裡跑過），下一步是發布檢查和作者的第一局；2.22.9 已發布。

## Current focus

- **2.22.10 settled** (2026-12-21) on `dev-2.22`: C0, K3, K2, K1, K4 merged and wired (cf16299), constitution v1.0.2
  (G24), then the review round (53 verified findings) and the settle commit `fix(2.22.10): review fixes, version and
  docs` (G25-G27), and recheck 2 (G28: ship gates fall back to the old flags when the mode faults, import reads a
  version-less file by content, reason and departure fixes), and recheck 3 (G29: the not-worth reason names the
  cost that lost, dock scope falls back to the flags, every board kind has its line, merged-patch binding records),
  and recheck 4 (G30: NotNow and Costly reasons, risk in "largest", the path audit uses the representative's
  penalties, merged patches counted per call, the board.kind rule selected by WorkKey.cs and never silent), and
  recheck 5 (G31: no cost named when none lost, escortammo counts loaded rounds and waits for the fetch), and release
  audit 1 (G32: wounded bots recalled again, GoAboard in any sub, recall only for a sendable bot, the missing line's
  reasons and buckets, the trace after phase 7, the recount's own slot, the dock scope's station-only re-bid, texts), and release audit 2 (G33: the sweep finds the recall job by its
  lease, so wounded bots really walk aboard; the first check recalls for anyone outside; an unknown helm reason stays
  unknown; docgen's mention fallback only at a clause start).
  - The departure machine runs at any outpost: recall from the helm (dwell counted from docking, 5-minute round-start
    window), the missing line once with reasons (在路上, 在救人, 走不到, …), held while a player keeps the helm, the
    left-behind line on undock. It needs the board's Job kind; off or isolated hands departures to vanilla with one line.
  - New Feature `<BoardFixes dockscope>` (default true): in calm at our station, sub chores go to the sub's crew first,
    with a re-bid when nobody aboard can do it.
  - Batch B kept (48 switches, tab 進階（暫留，2.23 決定）); five reclassified Features; zero ratchets are hard lint rules;
    S2 not met (R38 9, R23 2) with each site's reason in ROADMAP 2.23.
  - The reports `catalog.txt`, `meditems.txt`, `medical.txt` moved to `ModConfigs/CrewWorkPriorities/reports/`.
  - CHANGELOG holds the 2.22 roll-up, [2.22.10] and [2.22.9]; older sections live verbatim in `docs/history/`.
- **2.22.9 released** (tag `v2.22.9` = 7186a72): off means vanilla.

## Relevant files

- `CHANGELOG.md` / `CHANGELOG.zh-TW.md`: the roll-up and [2.22.10] (review fixes, T1-T9 table, known issues).
- `ROADMAP.md` / `ROADMAP.zh-TW.md`: 2.22 line closed; 2.23 "Left for later by 2.22.10" and the R38/R23 site table.
- `docs/TESTING.md`: the 2.22.10 RESULT fields (`recalls`, `timers_peak`, `dock_scoped`, …) and check groups 不變式,
  計時器, 文字, 出港.
- `CrewWorkPriorities/CSharp/Shared/Logistics/Departure/Departure.*.cs`, `Domain/Machines/DepartureMachine.cs`,
  `Board/Runtime/WorkBoard.Clearing.cs` (DockScope), `Foundation/Modules/Cadence.cs`.

## Open questions

- [ ] The first 2.22.10 rounds: a recall at an outpost walks everyone back (`recall_back`), `recall_unknown` 0, no red
  出港, 計時器 or 不變式 line; `timers_peak` ≤ 12; `dock_scoped` when docked at home.
- [ ] Still unplayed: 2.22.8 and 2.22.9 (the evidence for the 48 kept switches in 2.23).

## Branches

- `dev-2.22`: the 2.22 line; 2.22.10 is built there.
- `main` / `release-2.22.9`: released versions; tags `vX` from `v2.22.6` (latest `v2.22.9`).

## Next action

- 2.22.10 release gate: `sh .githooks/pre-commit --range v2.22.9..HEAD` on a clean tree (failed=0 and skipped=0), then
  push, tag `v2.22.10`, GitHub Release, `gh repo edit` from `workshop/github-about.txt`, install when the game is closed.
  The owner plays and reports the round lines.
- 2.23: the kept switches decided by that round, then the ROADMAP 2.23 list.

## Context

- Game 1.15.40.0, LuaCs 1.0.125. After any game or LuaCs update: `publicize.ps1`, then the manual full run
  `check-all.ps1`, because a LuaCs update can make the installed CWP fail to compile and the whole mod is then off.
- Every 2.22.x release so far had static checks only; the owner tests in play and reports back. Releases are
  pushed and installed only with the game closed.
- 2.22.10 (consolidation) ends the 2.22 line.

## Updated

2026-12-21
