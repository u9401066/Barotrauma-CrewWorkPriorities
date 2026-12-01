# Crew Work Priorities (CWP)

**A coordinated AI crew for Barotrauma.** Bots that split the work the way a real crew would: someone always on the
turret watch, everyone to battle stations when monsters close in, damage control from the most important rooms
outward, medics who reach the wounded behind the line, escorts who suit up and follow you out of the airlock, and a
crew that keeps the sub tidy and stocked between fights.

[繁體中文說明](README.zh-TW.md) · [Changelog](CHANGELOG.md) · [Compatibility](docs/COMPATIBILITY.md)

![Preview](CrewWorkPriorities/PreviewImage.png)

## How it started

It started small: we only wanted to change the **order in which the bots pick their jobs** (repairs before cleaning,
the reactor before the turrets...). Then every play session showed the next thing a bot got wrong: the medic who never
reached a wounded player, the crew that stood idle while one gunner fought alone, the bot that took its suit off in a
flooding room, the escort who never made it out of the airlock. Fix by fix, "work priorities" turned into a broad
rework of how NPC crewmates see, decide and act. The name stayed.

## What it does

| Area | Highlights |
| --- | --- |
| **Work priorities** | Per-job (or per-character) priority lists for automatic work, understaffing fallback (someone always covers the reactor, repairs, first aid), loadouts that bots restock themselves. |
| **Awareness** | Bots only react to what the crew saw, heard, was told over the radio or noticed through skill: no more omniscient crews. |
| **Combat** | Turret watch while under way, battle stations before the first shot with the hostiles' bearings on the radio, boss fights (every turret manned, suits on before it hits), gunners moved to the threatened side, ammo runners, smarter weapon choice by ammo supply, everyone keeps a sidearm, boarding response with locked-cabinet hand-overs, husk tactics, no friendly fire in close quarters. |
| **Damage control** | Leaks and repairs from the most important rooms outward, flooding doors shut, fire teams (and extinguishers kept in their brackets), reactor hand and refuelling before it runs dry, foam grenades for breach clusters, diving gear when water comes in (and off again afterwards). |
| **First aid** | Medics reach patients behind the line, badly hurt bots fall back to the medic instead of fighting on, buddy aid (masks, oxygen, opening doors), outside rescue, safe painkiller use. |
| **Escort & haul** (new orders) | *Escort me outside*: a guard, medic or helper suits up, follows you out, fights, treats, mines and hauls. *Haul it aboard*: on any item, a bot carries it (and the same kind lying nearby) home, as many trips as it takes. *Go mining*: near you or around the sub, on its own, back and forth until nothing is left. |
| **Exploring** | Take several escorts into wrecks, ruins and beacon stations: they follow where vanilla has no path, avoid fire, gas, traps and deadly pressure, watch everyone's air, cut welded doors open when no drier room would flood, and treat or drag out the downed. New order *Exploration work*: search a room or repair a beacon station (starting the reactor, wiring and switching the sonar to active stay with you). |
| **Teamwork** | Specialist takeover, supply runs (welding fuel, oxygen, medicine for the medic, ammo for an empty gun), stretcher to the medic, clearing the path for a stuck crewmate. |
| **Logistics** | Zoned storage (medical, workshop, engineering, airlock, armory, cargo; crates on shelves too), floor sweeping, pockets and bags actually used, outfit upgrades, recharging tanks and batteries, pre-departure readiness report and safety check at the helm. |
| **Navigation** | Smoother swimming, stuck detection and self-rescue (crew-wide stuck spots, cut through a jammed door, a push past physics snags), the right button for each door, hatches not shut on anyone and closed when left open, return routes out of caves, helm watch when you leave the controls. |

Everything is optional: each feature has its own section in `priorities.xml` with `enabled="false"`.

## Requirements

- Barotrauma **1.15.x**
- [Lua For Barotrauma (LuaCs)](https://steamcommunity.com/sharedfiles/filedetails/?id=2559634234), enabled, **with C# allowed**
  (accept the prompt to run C# code, or set `CsRunPolicy` to `Enabled` in `Data/Mods/LuaCsForBarotrauma/SettingsData.xml`).
- Multiplayer: the mod runs on the server (the host's game when you host from the client). Everyone needs the mod
  installed (the orders and their texts are content), the workshop downloads it for joining players.

## Installation

- **Steam Workshop**: subscribe, enable it in the mod list (below LuaCs), start a round. The console shows
  `[CWP] 已載入設定 … 44/44 段模組設定` when it loaded.
- **Manual**: copy the `CrewWorkPriorities` folder into `Barotrauma/LocalMods/` and enable it.

## Language

Order names and menus: English / 繁體中文 / 简体中文. Bot chat lines and console logs are currently in Traditional
Chinese; English bot lines are in progress.

## Console commands

| Command | What it shows |
| --- | --- |
| `cwp_status` | Every bot's schedule, carried items, staffing gaps, module states |
| `cwp_compat` | Which other mods (C# and Lua) change the same game methods as CWP |
| `cwp_ready` | Pre-departure checklist: fuel, ammo, diving gear, medicine, repairs |
| `cwp_storage` | Which zone every cabinet belongs to and why |
| `cwp_catalog` | Writes `catalog.txt`: how every item (modded ones included) was classified |
| `cwp_trace` | Toggles the per-bot job trace in the console log |
| `cwp_reload` | Reloads `priorities.xml` |

## Configuration

`priorities.xml` holds the profiles (one per job), every feature's settings and the full documentation (in Traditional
Chinese, as comments). Typos in element or attribute names are reported on load. Modded jobs can be mapped to a
profile with `<Job identifier="..." profile="..."/>`; misrecognised modded weapons with `<Weapon>`.

## Compatibility

CWP recognises modded content by what it does (weapon components and ammo requirements, treatment data, tags), never
overrides game content, and patches only bot behaviour through isolated Harmony patches. At the start of the first
round it lists every other mod that changes the same game methods. Details, tested mods and known limits:
[docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Development

The source is in `CrewWorkPriorities/CSharp/Shared` (feature folders, see its README). LuaCs compiles it when the game
starts, so there is no build step for players. `tools/` has the offline checks used before every release
(`check-all.ps1`: server and client builds against LuaCs's and the game's references, a run-time binding check, Harmony
target signatures, static rules, XML) and a dev harness for dedicated-server tests (`Dev/DevTest.cs`, inert unless a
`devtest.flag` file exists). See [tools/README.md](tools/README.md).

## License

[MIT](LICENSE)
