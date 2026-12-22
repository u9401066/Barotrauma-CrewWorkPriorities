# Active Context

> 中文摘要：目前的焦點：2.25.2（2.23.0 之後做的全部內容一次發布：邊打邊修、隊友、把倒下的人搬到病床、每個玩家自己的語言、平時帶手槍、路線、每種遊玩方式）在 dev-2.25 上，程式和三輪審查做完，等最後的戰鬥修正合併、範圍檢查、發布和作者的第一局；之後是 2.26.0（一個引擎、好幾組船員）。

## Current focus

- **2.25.2** (2026-12-23) on `dev-2.25`: one release with everything since 2.23.0 (G50). Built in packages, merged and reviewed three
  times; nothing of it has run in a game.
  - From the played 2.23.0 session of 12-22 (planned as 2.23.1): cut-off waypoints of wrecks and beacon stations joined for the round
    (`Exploration/Routes/RouteMend`), our own sub's bad stretches remembered (`Navigation/Routes/RouteBook`, `cwp_route`), idle crew
    spread out, miners deliver first, a job stays with its holder, the surgery swap loop, self-checks that were wrong.
  - Languages (planned as 2.24.0, G51): `Foundation/Languages`, `Crew/Speech/SpokenLines`, `PlayerLanguages`; Japanese and Russian.
  - Weapons, cabinets, idle hands, settings in the game's menu (planned as 2.25.0, G52): `Combat/Armory` tiers, `!cabinet`
    (`Logistics/Storage/Storage.Assign`), `OutpostHands`, `App/Settings/ModSettingsTab`, `MainMenuStore`, `ModConfig.xml`.
  - The two audits, game modes and several players (planned as 2.25.1, G53): `App/RoundGate`, `RoundClose`, `ChatLine`, `CampaignSave`;
    `Crew/Identity/Players`, `Party`; `Medical/Surgery/Surgery.CarryPlayers`, `TimeForBed`, `LeftOpen`; `Domain/Medical/LifeLine`.
  - Fighting back while repairing and the crew as teammates (G54): `Domain/Ship/FightRepair`, `Combat/Turrets/Gunnery.Balance`,
    `Teamwork/Partners`, `Speech.Tell`.
- **After it: 2.26.0**, one engine for several crews, steps 1 to 4 with unchanged behaviour, then **2.27.0**, the enemy crews' skill as
  the player's choice and PvP (G55, G56; [ROADMAP](../ROADMAP.md)). The design and the plan are written, not yet in this repository.

## Relevant files

- `CHANGELOG.md` / `CHANGELOG.zh-TW.md` [2.25.2]: what players notice, what to check first, what is known.
- `docs/ARCHITECTURE.md`: languages, fighting back while repairing, several players, bots as teammates, A-25.1 to A-25.41.
- `docs/TESTING.md`: what to look at in the first 2.25.0, 2.25.1 and 2.25.2 sessions.
- `CONTRIBUTING.md`, "Adding a language"; `tools/README.md`: SAID, `inspect.ps1 texts`, `weapons`, `fight`.

## Open questions

- [ ] The first 2.25.2 round: the mod loads with its new `ModConfig.xml`; `cwp_board check` without red lines; in a fight `[CWP 攻防]`
  and the round line's seconds with a gun manned; `[CWP 路網]` in a wreck or beacon station; `[CWP 手術]` without 擠掉了.
- [ ] Single player's pause: CWP's clock goes on while the game is paused. One clock for the mod is prepared, not merged; it must be the
  last code step of a version because it touches some 1,300 places.
- [ ] The 48 kept restore switches (D-10.1): still undecided; the played round of 12-22 (2.23.0) may hold evidence for some of them.
- [ ] Never played: several players at once, single player, a dedicated server, a recall at an outpost, a clinic, an operation in an
  arrest, a station under attack.

## Branches

- `dev-2.25`: 2.25.2 is integrated there; the packages are the `w2231-*`, `w2250-*`, `w2251-*` and `w2252-*` branches.
- `main` / `release-X`: released versions; tags `vX` from `v2.22.6`, the newest is `v2.23.0.1`.

## Next action

- Merge the last combat fixes of the release review, then the release commit and the range gate from `v2.23.0.1`, push, tag `v2.25.2`,
  GitHub Release, install with the game closed.
- The owner's upload: the title typed in the game is exactly `Crew Work Priorities` (`workshop/README.md`); replace the gallery cards.
- The owner's first round of 2.25.2; its log decides what 2.26.0 starts with (one round with `cwp_perf` typed is needed before step 2).

## Context

- Game 1.15.40.0, LuaCs 1.0.125. After any game or LuaCs update: `publicize.ps1`, then the manual full run
  `check-all.ps1`, because a LuaCs update can make the installed CWP fail to compile and the whole mod is then off.
- Every release since 2.22.0 had static checks only; the owner tests in play and reports back. Releases are pushed and installed only
  with the game closed.
- The 12-22 session (2.23.0, five rounds, hosted, one player with 8 to 10 bots): nobody died, no exceptions; CWP cost 25 to 35 ms per
  second.

## Updated

2026-12-23
