# Active Context

> 中文摘要：目前的焦點：2.22.8 已做好、審查並整理好（版本、變更紀錄、文件；只做了離線檢查，從沒在遊戲裡跑過），下一步是發布檢查和作者的第一局；2.22.7 已發布。

## Current focus

- **2.22.8 settled** (2026-12-19) on `dev-2.22`: C0, the six packages K4, K1, K2, K3, K5, K6, the wiring commit and
  the review round (48 verified findings) are in; the settle commit `fix(2.22.8): review fixes, version and docs`
  holds the review fixes, version 2.22.8, the CHANGELOG pair and the docs, and removes the NOTES-K*.md files (their
  content now lives in ARCHITECTURE A-8.x, TESTING "Lines to look for in the first 2.22.8 rounds" and decisionLog
  D-8.31 to D-8.41).
  - The reactor owner zeroes other bots' un-ordered operate only while it claims the controls (D-8.31, supersedes the
    G18 choice); a room unsafe only for its fire no longer stops it (D-8.39).
  - Surgery anaesthesia is outside opiateguard's hypoxemia and arrest bars (D-8.38).
  - Moved to 2.22.9: the sortie ammo top-up timing, live checks for four K5 switches, seal and reactor speech keys
    (D-8.37), reason ids for free-text reasons, `ClaimBook` (D-8.17), the rod swap (D-8.32).

## Relevant files

- `CHANGELOG.md` / `CHANGELOG.zh-TW.md`: the 2.22.8 section (switches, F3 lines, known issues, approximations A-8.x,
  review fixes).
- `ROADMAP.md` / `ROADMAP.zh-TW.md`: 2.22.8 built and reviewed; "from 2.22.8" items under 2.22.9.
- `docs/ARCHITECTURE.md`: "One owner per device (2.22.8)", the delegate table (DoorSide, QuietPosts), A-8.1 to A-8.14.
- `docs/TESTING.md`: the 2.22.8 RESULT fields, round lines and check groups to look for.
- `docs/REFERENCES.md`: R100-R128 (2.22.8).
- `CrewWorkPriorities/CSharp/Shared/DamageControl/Fire`, `DamageControl/Doors`, `Navigation/Doorways`,
  `DamageControl/Reactor`, `DamageControl/Assessment/PowerFeed*`, `Medical/Efficacy/DoseLog*`, `Combat/Boarding`.

## Open questions

- [ ] Has a round of 2.22.2 or later been played with `damageboard` on? Its log decides whether P1/P2 go before 2.22.9.
- [ ] The first 2.22.8 rounds: `door_writers2` and `door_src_unknown` 0, no red `[CWP 給藥]` line, the 反應爐 line
  names one owner per incident, the 戰鬥協助 line's shortest second-gunner gap at least 10 s.
- [ ] The first 2.22.7 rounds: `exec_replaced` must be 0; the 物流, 執行器, 雜務 and 拾回 self-checks must stay silent.
- [ ] The Steam changenote must stay under the Workshop limit (the full `workshop/changenote.txt` is far over it);
  planned with the 2.22.10 docs refresh.

## Branches

- `dev-2.22`: the 2.22 line; 2.22.8 is built there.
- `main`: released versions only; tags `vX` from `v2.22.6` (latest `v2.22.7`).

## Next action

- 2.22.8 release gate: `sh .githooks/pre-commit --range v2.22.7..HEAD` on a clean tree (failed=0 and skipped=0), then
  push, tag `v2.22.8`, GitHub Release, install when the game is closed. The owner plays and reports the round lines.
- 2.22.9: remove the old paths and the restore switches (D1), plus the items moved from 2.22.8 (ROADMAP).

## Context

- Game 1.15.40.0, LuaCs 1.0.125. After any game or LuaCs update: `publicize.ps1`, then the manual full run
  `check-all.ps1`, because a LuaCs update can make the installed CWP fail to compile and the whole mod is then off.
- Every 2.22.x release so far had static checks only; the owner tests in play and reports back. Releases are
  pushed and installed only with the game closed.
- The owner asked to proceed through 2.22.10 with the recommended defaults for open decisions; 2.22.10 (consolidation)
  ends the 2.22 line.

## Updated

2026-12-19
