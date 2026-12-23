# Product Context

> 中文摘要：CWP 為誰而做、解決什麼問題、玩家看得到的原則（玩家命令優先、每條命一樣、bot 只知道船員知道的事、拒絕一定說出來）。

## Who it is for

- Players who host a Barotrauma campaign (single player or a local multiplayer server) with bot crewmates.
- **Primary case: a small crew**, about 3 bots and 1-2 players at the start of a campaign, every bot multi-role.
  9-16 bots is the secondary case.
- Heavily modded games are normal: Neurotrauma CS, Enhanced Armaments, Home & Harbor, Enhanced Immersion and dozens of
  other packages. Items are recognised by what they do, not by name, and other mods are reached through one adapter each.

## Game, LuaCs and other mods

- Barotrauma **1.15.x**, currently built and bound against 1.15.40.0; LuaCs (workshop plugin) 1.0.125 with C# allowed.
  LuaCs compiles the mod against its own copy of the game's assemblies, so a game or LuaCs update can stop CWP from
  compiling at all (2.21.2.1 was such a fix). After an update: `publicize.ps1`, then the manual `check-all.ps1`.
- Other mods are reached through `Integrations/` (one adapter each): Neurotrauma CS (bot medicine, surgery, blood types;
  CWP never changes NT's own settings), Enhanced Armaments, Home & Harbor, Enhanced Immersion and others listed in
  `docs/COMPATIBILITY.md` and `docs/MOD-ITEMS.md`.

## Testing policy

No logic-mirroring unit tests and no test-server suites by default (decision G6). Offline checks run through the
pre-commit hook, selected from the changed files; the in-game read-only self-check runs by itself at each
round's end and with `cwp_board check` at any time; the owner tests in play, and every release note says what was not tested.

## The problem

Vanilla bots each pick work on their own. Every play session showed the next failure: a medic who never reached a
wounded player, a crew idle while one gunner fought alone, a suit taken off in a flooding room, an escort that never
left the airlock, nobody refuelling the outpost generator, stock that only broadcast shortages. The 2.22 design names
the root cause: no shared shape, so every feature decided on its own "what is short", "who goes", "when to give up" and
"whether to say it".

## What the player sees

- **Your orders always win** (automatic work stays below 60) and are always answered.
- **Players are counted, never assigned.** Bots leave your seat alone and send one hand less to the breach you weld. Since 2.25.2 they
  help a player at work and may ask him for something, once; silence is fine.
- **Every life weighs the same** (player = bot = passenger). Never a second casualty.
- **Bots act on what the crew knows** (seen, heard, radio, alarms, skill), not on the game's truth.
- **Nothing silent:** a refusal, a hand-over, a give-up or "nobody can go" is said, with one reason.
- **Personality:** a bot's vanilla trait shapes who volunteers or refuses; a life, a player or a chore cannot be refused.
- **Switches:** almost every behaviour can be turned off in `priorities.xml`, in `ModConfigs/CrewWorkPriorities/settings.xml`
  (overrides that survive updates) or in the in-game settings window (the host and players with every permission). Off means vanilla (D1).
- **Your own language** (2.25.2): each player reads the crew, the window and F3 in the language of his choice.

## Where the player looks

- F3 console lines with an area tag: `[CWP 急救]`, `[CWP 工作板]`, `[CWP 事故]`, `[CWP 收尾]`, `[CWP 撤離]`, `[CWP 電力]`,
  `[CWP 回合]`, `[CWP RESULT]`, `[CWP 稽核]`, `[CWP 自檢]`.
- Console commands: `cwp_status`, `cwp_board` (`why`, `check`), `cwp_perf`, `cwp_compat`, `cwp_matrix`, `cwp_storage`,
  `cwp_medreport`, `cwp_catalog`.
- Chat requests at home: `!拿`/`!bring`, `!做`/`!craft`, `!缺`/`!need`, `!取消`, `!狀態`, `!說明`.
- New orders: *Escort me outside* (`cwpescort`), *Go mining* (`cwpmine`), *Exploration work* (`cwpsite`), *Haul it aboard*.

## Feedback loop

The owner plays, reads the round report and the `cwp_board check` line, and reports. Each report becomes a CHANGELOG
entry ("From the 12-17 game: ..."), a fix behind a switch, and, when reproducible, a sample, a replay fixture or a
self-check group.
