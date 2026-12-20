# Active Context

> 中文摘要：目前的焦點：2.22.9（關掉就是原版）已做好、審查並整理好（版本、變更紀錄、文件；只做了離線檢查，從沒在遊戲裡跑過），下一步是發布檢查和作者的第一局；2.22.8 已發布。

## Current focus

- **2.22.10 merged, not settled** (2026-12-21) on `dev-2.22`: C0, then K3, K2, K1, K4 merged in that order, and the
  integration commit `chore(2.22.10): wire the four packages` applied NOTES-K1..K4: `Recovery.Tick` in Wiring, the
  recall's `Departure.Publish` among the logistics sources, the trace incident log out of the SortObjectives postfix,
  the live-check groups 不變式, 計時器, 文字, 出港 and the four 戰鬥協助 checks, the 出港 round line and the 2.22.10 RESULT
  fields, HostFiles for every writer (the three reports now under `ModConfigs/CrewWorkPriorities/reports/`), reason ids on
  the board's blocked offers, REFERENCES R144-R148. Ratchets R18, R20, R37, R39 at 0. Settle (CHANGELOG roll-up,
  ROADMAP 2.23, constitution v1.0.2, version 2.22.10, NOTES removal) is next.
- **2.22.9 settled** (2026-12-21) on `dev-2.22`: C0, the four packages K4, K2, K3, K1, the wiring commit, the
  constitution amendment v1.0.1 (G21) and the review round (67 verified findings) are in; the settle commit
  `fix(2.22.9): review fixes, version and docs` holds the review fixes, version 2.22.9, the CHANGELOG pair and the docs,
  and removes NOTES-K*.md (their content now lives in ROADMAP 2.22.10, ARCHITECTURE A-9.x, TESTING "Lines to look for
  in the first 2.22.9 rounds" and decisionLog G22).
  - Off means vanilla, also for the kept switches: true with the board kind off publishes nothing and picks nobody.
  - An incision left open with the Job kind off still gets the radio call (no silent second casualty).
  - The retired-settings note is in the host's language, names switched-off keys first; backup per version.
  - Moved to 2.22.10 with reasons: Gun/Watch on the board, Overhaul/Quartermaster trip tables, the rod swap and ClaimBook,
    the sortie ammo timing, four K5 live checks, reason ids, the reactor incident kind, the 53 kept switches, board-2.

## Relevant files

- `CHANGELOG.md` / `CHANGELOG.zh-TW.md`: the 2.22.9 section (correction, switches, F3 lines, known issues, review fixes).
- `ROADMAP.md` / `ROADMAP.zh-TW.md`: 2.22.9 built and reviewed; "Left for later (2.22.9)" under 2.22.10.
- `docs/ARCHITECTURE.md`: "Off means vanilla (2.22.9)", A-9.1 to A-9.5, the delegate table (JobBudget, SectionReader).
- `docs/TESTING.md`: the 2.22.9 RESULT fields, round lines and check groups to look for.
- `CrewWorkPriorities/CSharp/Shared/Foundation/Configuration/Fixes.Retired.cs` (retired rows, `KeptRestore`),
  `Board/Runtime/WorkBoard.Isolation.cs`, `WorkBoard.Budget.cs`, `Medical/Surgery/SurgeryJobs*.cs`,
  `Logistics/DivingGear/DivingGear.CarryHold.cs`, `Dev/DevTest.OffVanillaSmoke.cs`.

## Open questions

- [ ] The first 2.22.9 rounds: `board_vanilla` 0 in a normal round, no red line in 舊路徑, 手術, 留船, 潛水裝 or 設定;
  `surgery_leases` > 0 when someone needed surgery; the 53 kept switches on with no fallback line (evidence for 2.22.10).
- [ ] The first 2.22.8 rounds (still unplayed): `door_writers2` and `door_src_unknown` 0, no red `[CWP 給藥]` line.
- [ ] The Steam changenote must stay under the Workshop limit (the full `workshop/changenote.txt` is far over it);
  planned with the 2.22.10 docs refresh.

## Branches

- `dev-2.22`: the 2.22 line; 2.22.9 is built there.
- `main`: released versions only; tags `vX` from `v2.22.6` (latest `v2.22.8`).

## Next action

- 2.22.9 release gate: `sh .githooks/pre-commit --range v2.22.8..HEAD` on a clean tree (failed=0 and skipped=0), then
  push, tag `v2.22.9`, GitHub Release, install when the game is closed. The owner plays and reports the round lines.
- 2.22.10: consolidation plus the 2.22.9 deferrals (ROADMAP).

## Context

- Game 1.15.40.0, LuaCs 1.0.125. After any game or LuaCs update: `publicize.ps1`, then the manual full run
  `check-all.ps1`, because a LuaCs update can make the installed CWP fail to compile and the whole mod is then off.
- Every 2.22.x release so far had static checks only; the owner tests in play and reports back. Releases are
  pushed and installed only with the game closed.
- The owner asked to proceed through 2.22.10 with the recommended defaults for open decisions; 2.22.10 (consolidation)
  ends the 2.22 line.

## Updated

2026-12-21
