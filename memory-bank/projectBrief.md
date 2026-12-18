# Project Brief

> 中文摘要：CWP 是什麼、範圍到哪裡、倉庫怎麼放、用什麼規則管理（憲法 > 子法 > 工具規則）。

## What

**Crew Work Priorities (CWP)** is a Barotrauma mod that turns the NPC bots into a coordinated crew: turret watch and
battle stations, damage control, first aid and surgery (with Neurotrauma), escorts outside, exploration, logistics and
home-port work. It started as a change to the order in which bots pick their jobs and grew, session by session, into a
rework of how NPC crewmates see, decide and act.

- C# compiled by LuaCs when the game starts (every `.cs` under `CrewWorkPriorities/CSharp/Shared`, client-only code
  under the client build), plus XML (`priorities.xml`, `medical.xml`, orders, texts) and a little Lua.
- Acts only where bots are simulated: the server, or single player. Everyone needs the mod (orders and texts).
- Changes behaviour through Harmony patches on vanilla methods and vanilla objectives (some subclassed); overrides no
  game content.
- Current release: **2.22.6** (2026-12-18), for game 1.15.40.0 and LuaCs 1.0.125.

## Scope

- In: bot behaviour on our crew's subs, the own Home & Harbor outpost while docked, sites the crew explores, and
  compatibility with other mods through one adapter each (`Integrations/`).
- Out: trading for the player (advice only), Home & Harbor's machinery (read only), sailing to a destination on its
  own, bots knowing more than the crew could know, balance changes to other mods.

## Repository

| Path | What |
| --- | --- |
| `CrewWorkPriorities/` | The mod as shipped |
| `docs/` | ARCHITECTURE, TESTING, COMPATIBILITY, VANILLA-NOTES, MOD-ITEMS, REFERENCES, design; MODULES.md is generated |
| `tools/` | Builds and checks (PowerShell, a .NET inspect tool, Python lint and digest), samples, replay runner |
| `workshop/` | Steam Workshop description, changenote, publishing steps |
| `memory-bank/` | This project memory (de-identified) |
| `.githooks/` | The pre-commit hook: selected checks for staged files; range mode as the release gate |

Documents come in pairs: `X.md` (English) and `X.zh-TW.md` (Traditional Chinese), updated together.

## Governance

`CONSTITUTION.md` (top) > `.github/bylaws/*.md` > tool rules (`tools/*`, the rules in `tools/lint_cwp.py`,
`tools/structure.txt`). A lower rule never overrides a higher one; a constitution change is logged in
[decisionLog](decisionLog.md) first.

## People and channels

- The owner decides scope and releases, tests in play, and uploads to the Steam Workshop from inside the game.
- Releases: a release branch, a push to `main`, an annotated tag and a GitHub Release per version (from 2.22.6).
- License: MIT, except the Hungarian method (CC BY-SA 4.0) and the save guard's prefab lookup (Barotrauma EULA); see
  LICENSE and `docs/REFERENCES.md`.
