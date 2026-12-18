# Active Context

> 中文摘要：目前的焦點：2.22.8 的 C0 和六個工作包（K4、K1、K2、K3、K5、K6）已合併到 `dev-2.22` 並接好線（只做了離線檢查），下一步是整理（文件、變更紀錄、版本）和審查；2.22.7 已發布。

## Current focus

- **2.22.8 integration** (2026-12-19) on `dev-2.22`: C0 and the six packages K4, K1, K2, K3, K5, K6 merged and wired
  (see progress). Next: the settle step (docs, CHANGELOG, version, NOTES-K*.md removed) and a review round. The NOTES
  files stay in the tree until the settle commit: their CHANGELOG text, A-8.x notes and deviations feed it.
  Open: K3's `MayOperate` zeroes every un-ordered reactor operate while the owner is on, also before an owner is granted
  (NOTES-K3 said "no owner yet: allowed"; the code and self-check (a) agree on zero, kept: G18).

0. **Hotfix 2.22.6.1** released (tag `v2.22.6.1`, from `dfe0b71`; FIXPLAN-1218 section 1) and merged forward
   into `dev-2.22` (`merge(2.22.7): carry hotfix 2.22.6.1 forward`): its switches sit beside the 2.22.7 ones in the
   `cwp_board legacy` line, and table prep's `KeepOnFail` trip now goes through `Executor.Trips`.
1. **2.22.7 release** on `dev-2.22`: the stock ledger and D8 persistence, logistics jobs onto the board (wave 2) with
   one executor, salvage of wrecks and ruins, Home & Harbor names out of the home code. The packages K2, K1, K4, K3 are
   merged; the review round's findings are fixed or recorded in the settle commit `fix(2.22.7): review fixes, version
   and docs`, and the second recheck's ten findings in `fix(2.22.7): recheck 2: ...` (G14). Static checks only; never
   run in game.
2. **Outside rescue on by default** (G15, after G12): `<CareFixes outsideretry="true">` from 2.22.7; the review's 3
   issues were fixed in the settle and recheck rounds 2-5 found none.
3. **12-18 items folded into 2.22.7** (G16, FIXPLAN-1218 section 2): F2 canisters and harbor, F1 storage, F3 chat
   width, docked round-end origins and executor words, merged into `dev-2.22`; 12 new switches (default true, in the
   legacy line). power-2 waits for 2.22.8. The fold-in review's 20 findings are fixed in `fix(2.22.7): fold-in review:
   ...` (same switches, no new line): the "nowhere" memory asks the cabinets of its kind, main re-choice with hysteresis,
   kept partial tanks no longer counted as spares, typed shelf slots, width-folded names, the 'nobody' mute pruned,
   NoSurgeonFor's widened gate, version and docs (CITATION, changenote, TESTING, ROADMAP); merge subjects: G17.

## Relevant files

- `CHANGELOG.md` / `CHANGELOG.zh-TW.md`: the 2.22.7 section (switches, F3 lines, known issues, approximations A-7.x).
- `ROADMAP.md` / `ROADMAP.zh-TW.md`: what moved from 2.22.7 to 2.22.8, 2.22.9 and 2.22.10.
- `docs/design/2.22-DESIGN.zh-TW.md`: the 2.22.7 row and decisions D-7.1 to D-7.25, G12.
- `docs/ARCHITECTURE.md`: "Logistics wave 2 (2.22.7)", the delegate table, A-7.1 to A-7.17.
- `docs/TESTING.md`: the 2.22.7 RESULT fields and the lines to look for in the first 2.22.7 rounds.
- `docs/REFERENCES.md`: R80-R99 (2.22.7).
- `CrewWorkPriorities/CSharp/Shared/Logistics/Stock`, `Logistics/Salvage`, `Board/Execution`, `Board/Jobs`.

## Open questions

- [ ] Has a round of 2.22.2 or later been played with `damageboard` on? Its log decides whether P1/P2 go before 2.22.9.
- [x] Recheck rounds 2-5 found no outside-rescue issue after the 2.22.7 fixes: `outsideretry="true"` by default (G15).
- [ ] The first 2.22.7 rounds: `exec_replaced` must be 0; the 物流, 執行器, 雜務 and 拾回 self-checks must stay silent.
- [ ] The first 2.22.7 rounds after the 12-18 fixes: no repeated 「沒有地方收」 per kind, `[CWP 收納] 主櫃換了` only
  a few times, `母港搬運(…)` / `手術台整備(…)` instead of `整理彈藥(…)`, chat 「！拿 鋼 ５」 understood on the server.
- [ ] The Steam changenote must stay under the Workshop limit (the full `workshop/changenote.txt` is far over it);
  planned with the 2.22.10 docs refresh.

## Branches

- `dev-2.22`: the 2.22 line; 2.22.7 is built there and released from `release-2.22.7`.
- `main`: released versions only; tags `vX` from `v2.22.6`.

## Next action

- 2.22.7 release gate: `sh .githooks/pre-commit --range v2.22.6..HEAD` on a clean tree (failed=0 and skipped=0), then
  push, tag `v2.22.7`, GitHub Release, install when the game is closed. The owner plays and reports the round lines.
- 2.22.8: FireTeam, DoorJob, the reactor's single owner, and the items moved from 2.22.7 (ROADMAP).

## Context

- Game 1.15.40.0, LuaCs 1.0.125. After any game or LuaCs update: `publicize.ps1`, then the manual full run
  `check-all.ps1`, because a LuaCs update can make the installed CWP fail to compile and the whole mod is then off.
- Every 2.22.x release so far had static checks only; the owner tests in play and reports back. Releases are
  pushed and installed only with the game closed.
- The owner asked to proceed through 2.22.10 with the recommended defaults for open decisions; 2.22.10 (consolidation)
  ends the 2.22 line.

## Updated

2026-12-19
