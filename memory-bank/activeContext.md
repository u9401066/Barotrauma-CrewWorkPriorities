# Active Context

> 中文摘要：目前的焦點：2.26.0（船員一樣，裡面換成以後好幾組船員都能用的架構：狀態放進物件、每回合全新；伺服器要做的事變少；自檢改到回合結束；回合前先編譯）。程式在 dev-2.26 和 w2260-conv，文件在 w2260-docs，等合併、範圍檢查、發布和作者的第一局；之後是 2.27.0（改進優化版）。

## Current focus

- **2.26.0** (2026-12-23): the same crew on a new inside. Nothing of it has run in a game.
  - State (G56, G58): `Foundation/Crews` (`Crews.Now`, `Crews.NewRound`), `Class.CrewState.cs` with `CrewState` (`Mine`, a round) and
    `SessionState` (`Lasting`, load to unload); a round's start is `Release`, `Reset`, the exchange, `Begin` (`Modules.NewRound`).
  - Speed: `ItemScan.PrefabFilter`, `Storage.Look` (the gathering look, a spread job), `EntityPair`, the power scan and the spare parts.
  - Out of play (G57): the self-check at the round's end, `<Board livecheck>`; `WarmUp`, `<RuntimeFixes warmup>`, and the small methods another
    mod changed after it began, in `cwp_compat`.
  - The meter: `Perf.Cost`, `[CWP 量測]` in the log file every 10 minutes and at the round's end, new fields after the old ones in RESULT.
  - Tools: `inspect.ps1 crews` and `sim`, `tools/talk.py`, `evening.py`, `boats.py`.
- **After it: 2.27.0**, the improved edition the owner asked for on 2026-12-23 (G60), then **2.28.0**, enemy crews and PvP. The plan and the
  packages' specs of 2.27.0 are written, not yet in this repository.

## Relevant files

- `CHANGELOG.md` / `CHANGELOG.zh-TW.md` [2.26.0]: what a player notices, what to check first, what was not tested.
- `docs/design/2.26-CREWS.md`: why, the two kinds of state, how a round starts, adding a field, what a second crew needs.
- `docs/TESTING.md`, "What to look at in the first 2.26.0 round"; `tools/README.md`: the crews tool, the crew simulator, the talk meter.
- `tools/crews/crews.txt` (whose a field is) and `rounds.txt` (what outlives a round, and why).

## Open questions

- [ ] The first 2.26.0 evening: no red `Crews.…` line at the load; no freeze at second 60; `lc_fail=0` in RESULT; the second round as normal as
  the first; what `[CWP 量測]` says CWP costs per second (12-22: 25 to 35 ms; the goal is under 15); `start_max` with and without `warmup`.
- [ ] The first 2.25.2 session (began on 12-23): its log decides whether something of 2.25.2 has to be mended before 2.27.0.
- [ ] Three values kept over a round "for now" (`rounds.txt`: `smokeQuietUntil`, `gatherCursor`, `devicesSaid`).
- [ ] The 48 kept restore switches (D-10.1): still undecided.
- [ ] Never played: several players at once, single player, a dedicated server, a recall at an outpost, a clinic, an operation in an
  arrest, a station under attack.

## Branches

- `dev-2.26`: the tool, speed, the simulator, the meter and the warm-up are merged there (37521bc5).
- `w2260-conv` (from it): the conversion, the new round, ARCHITECTURE, CONTRIBUTING, TESTING, AGENTS, bylaw architecture Article 9. It has the
  `CREWS` files; `w2260-docs` (from the same commit): everything else that is text. Both change the verification bylaw (two languages), in
  different lines: its `tools/crews/` row is `w2260-conv`'s.
- `main` / `release-X`: released versions; tags `vX` from `v2.22.6`, the newest is `v2.25.2`.

## Next action

- Merge `w2260-conv` and `w2260-docs` into `dev-2.26`; read the numbers of `inspect.ps1 crews rounds` once more against the changelog (3,014
  values, 225 objects, 3,028 fields).
- The range gate from `v2.25.2`, push, tag `v2.26.0`, GitHub Release, install with the game closed. The owner uploads: the title typed in the
  game is exactly `Crew Work Priorities`; replace the gallery cards.
- Read the 2.25.2 session's log, then the owner's first 2.26.0 evening.

## Context

- Docs and `check-all.ps1` name game 1.15.40.0 and LuaCs 1.0.125; the game installed here is 1.15.41 since 2026-12-23 (Ref R260). After any
  game or LuaCs update: `publicize.ps1`, then the manual full run `check-all.ps1`, because an update can make the installed CWP fail
  to compile and the whole mod is then off.
- An offline run of CWP's code never writes into the owner's folder (systemPatterns): on 12-23 ten made-up log files pushed the log of 12-22
  out of `ModConfigs/CrewWorkPriorities/logs`; they are removed, and two logs of that evening came back from a copy.
- Releases are pushed and installed only with the game closed; the owner tests in play and reports back.

## Updated

2026-12-23
