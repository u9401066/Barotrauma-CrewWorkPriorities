# Active Context

> 中文摘要：目前的焦點：2.22.7 在 `dev-2.22` 上開發；同時在 `docs/governance` 分支採用專案憲法、Memory Bank、ROADMAP 和「pre-commit 選測、不跑 CI」的驗證規則。

## Current focus

0. **Hotfix 2.22.6.1** on `hotfix/2.22.6.1` (from `dfe0b71`): the 12-18 fixes (FIXPLAN-1218 section 1, H1-H9 and R1)
   merged from three packages, version and changelogs committed. Left: the release gate
   `sh .githooks/pre-commit --range v2.22.6..HEAD`, tag `v2.22.6.1`, merge forward into `dev-2.22` (H2 and H4 conflict
   with 2.22.7 W2's `Board/Execution` move and `Harbor.Carries`).
1. **2.22.7** on `dev-2.22`, from `v2.22.6`: the stock ledger and D8 persistence, logistics jobs onto the board (wave 2)
   with one executor, salvage of wrecks and ruins, Home & Harbor names out of the home code, and settling the
   outside-rescue run machine (`outsideretry`, off since 2.22.6). The default is switched on only after a review round
   with no important outside-rescue finding.
2. **Governance** on branch `docs/governance` (from `v2.22.6`): CONSTITUTION, `.github/bylaws/`, this Memory Bank,
   ROADMAP, two Mermaid diagrams per key doc, Conventional Commits, and the hook-first verification rule. It is merged
   into `dev-2.22` before the 2.22.7 release gate (G1), so `.githooks/`, `lint_cwp.py --files` and
   `inspect.ps1 -ServerOnly` exist there and 2.22.7 is the first release gated by the hook in range mode.

## Relevant files

- `CHANGELOG.md` / `CHANGELOG.zh-TW.md`: what each version did, its switches, what was not tested, known issues.
- `ROADMAP.md` / `ROADMAP.zh-TW.md`: 2.22.7 to 2.22.10 and 2.23.
- `docs/design/2.22-DESIGN.zh-TW.md`: the 2.22 design, gap list (A/B/C ids) and decisions D1-D10, D-5.x, D-6.x.
- `docs/ARCHITECTURE.md`: layers, the board, domains, machines, frame driver; one section per 2.22.x version.
- `docs/TESTING.md`: offline checks, `cwp_board check`, the round report, live tests (exception only).
- `tools/structure.txt`, `tools/lint_cwp.py`, `tools/ratchet.txt`: the tool-level rules.
- `.githooks/pre-commit`: the selected checks; `--range <tag>..HEAD` is the release gate.

## Open questions

- [ ] Has a round of 2.22.2 or later been played with `damageboard` on? Its log decides whether P1/P2 go before 2.22.9.
- [ ] Does the 2.22.7 outside-rescue review end with a round without an important finding? Only then `outsideretry="true"`.
- [ ] The Steam changenote must stay under the Workshop limit (the full `workshop/changenote.txt` is far over it);
  planned with the 2.22.10 docs refresh.

## Branches

- `dev-2.22`: the 2.22 line; 2.22.7 is built there and released from `release-2.22.7`.
- `docs/governance`: this adoption (from `v2.22.6`); merged into `dev-2.22` before the 2.22.7 release gate.
- `main`: released versions only; tags `vX` from `v2.22.6`.

## Next action

- Governance: commit the adoption on `docs/governance` (Conventional Commit, `docs(governance): ...`), with the hook's
  selected checks named in the report.
- Merge `docs/governance` into `dev-2.22` (after the governance commit, before the 2.22.7 release gate); the merge
  commit goes through the hook like any other.
- 2.22.7: finish the review rounds (outside rescue against its decision table), commit `chore(2.22.7): ...`, then the
  release gate `sh .githooks/pre-commit --range v2.22.6..HEAD` on a clean tree (failed=0 and skipped=0), tag `v2.22.7`,
  GitHub Release, install when the game is closed.

## Context

- Game 1.15.40.0, LuaCs 1.0.125. After any game or LuaCs update: `publicize.ps1`, then the manual full run
  `check-all.ps1`, because a LuaCs update can make the installed CWP fail to compile and the whole mod is then off.
- Every 2.22.x release so far had static checks only; the owner tests in play and reports back. Releases are
  pushed and installed only with the game closed.
- The owner asked to proceed through 2.22.10 with the recommended defaults for open decisions; 2.22.10 (consolidation)
  ends the 2.22 line.

## Updated

2026-12-18
