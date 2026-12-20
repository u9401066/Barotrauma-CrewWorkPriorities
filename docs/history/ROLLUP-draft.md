# Draft: the top of `CHANGELOG.md` for the 2.22.10 settle

For the integrator (K4, SPEC-2.22.10 §3.13 and §15). At settle, move the two parts below into `CHANGELOG.md` between the
header (with its `docs/history/` pointer) and `## [2.22.9]`. Check every number against the merged code first: the
`[2.22.10]` part was written before K1-K3 merged and states what the spec gives them. Then delete this file and its
zh-TW twin. The "removed settings" table was generated from `docs/generated/SETTINGS.md` (the retire table) on C0; run
`tools\inspect.ps1 docs` first and copy the table again if `Fixes.Retired.cs` changed. [繁體中文](ROLLUP-draft.zh-TW.md)

---

## The 2.22 line in one page (2.21.3 → 2.22.10)

From 2.21.3 to 2.22.10 CWP moved from many separate helpers to **one work board** that every ship system publishes to.
The board gives each task to one bot as a watched lease, prices it in expected lives (every life weighs the same,
player = bot = passenger), never sends anyone to become a second casualty, and counts players as hands without ever
assigning them. Your orders always win. Since 2.22.9, **switching a feature off means vanilla**: the 2.20.7 paths and
`cwp_board legacy` are gone. 2.22.10 consolidates the line: no new crew behaviour except the departure recall.

### What changed, by ship system

| System | What the crew does now | Since |
| --- | --- | --- |
| Damage and pressure | Breach incidents with one owner per breach; damage duties given by the board and done by vanilla's objectives; ballast breaches sealed when the sub sinks too heavy; evacuation before a room turns deadly; flooding compartments' doors closed (never on a player); one owner per door; a recovery checklist after each incident | 2.22.0-2.22.8 |
| Fire | One fire team per room on the board, a hand that isn't shrinking the fire replaced after 20 s, extinguishers put back | 2.22.4, 2.22.8 |
| Power and the reactor | One reactor owner (cooling, start, rods, automatic); a cause for every important device without power; starved lines repaired; batteries charged when there is power to spare | 2.22.3, 2.22.8 |
| Medical | One care plan per casualty; treating and carrying chosen by the board; CPR and life-savers where the patient lies; surgeon and closer granted by the board; an auditable medication order; blood drawn, typed and matched; a deferred treatment done in the next calm | 2.22.6-2.22.9 |
| Combat | The enemy-vessel incident; battle stations and one gunnery plan; no fire with crew in the line; a boarding party covering a player on the enemy sub; armed backup for a player surrounded outside; the sortie ammo top-up | 2.22.2-2.22.8 |
| Outside | Escort orders, the way back, an outside rescue that tries another exit and says why it gives up; salvage of wrecks and ruins the crew entered (off by default) | 2.22.5-2.22.7 |
| Logistics and stock | One stock ledger for the whole voyage; shortages become move, refill, recycle, craft or salvage jobs, else one "buy this" advice; every logistics chore a board job | 2.22.7 |
| Home port and stations | The home watch, station restock and crafting, chat requests, the station cap, spares and fuel | 2.22.2-2.22.8 |
| Navigation and departure | The helm kept by one bot (no needless hand-overs); the autopilot takes a sinking sub up; **the departure recall at any outpost** with a named reason for everyone not back | 2.22.0-2.22.9, **2.22.10** |
| Crew and speech | Bots act on what the crew could know; personalities from vanilla traits; the radio free in calm and limited in a crisis (D7) | 2.22.3-2.22.6 |

### The switches that remain

The full list with defaults, ranges and notes is [docs/generated/SETTINGS.md](docs/generated/SETTINGS.md). At C0 of
2.22.10: 272 Feature switches (false = vanilla for that behaviour), 373 values, 16 operations settings and **48 kept
restore switches** on the tab 進階（暫留，2.23 決定）, whose false branch still runs the 2.22.8 behaviour. They are kept
because the owner has not played a round on 2.22.8 or 2.22.9 (D-10.1); 2.23 decides them. Five former restore switches
became Features in 2.22.10 (D-10.2): `<HomeFixes stationadvice endtags widthfold stationpatient>` and
`<CombatFixes armoryammo>`. New in 2.22.10: `<Departure recall="true" recallwait="90">`.

### The commands that matter

`cwp_board why <bot | task>` (why this bot, the lives gained, the runner-up), `cwp_board check` (the self-checks),
`cwp_config` (your settings file: `get`, `set`, `reset`, `import`, `preset`), the settings window (ESC → CWP Settings),
`cwp_items` (what CWP deconstructed or merged, unknown items), `cwp_compat` (other mods on the same methods, the adapters),
`cwp_log <area> key|detail|off` (how much each console area prints). The full table is in the README.

### Superseded by

| Earlier behaviour | Replaced by |
| --- | --- |
| 2.17.1 base-first damage-control path (P0) | 2.22.4: deleted; damage duties from the board |
| 2.20.7 damage picks P1/P2, `cwp_board legacy` | 2.22.9: deleted; off means vanilla |
| 2.21.0 far fire (`<FarFire>`, the turret range raise) | 2.22.2: removed; vanilla's 35 m AI range |
| 2.21.3 fire-coordination patches on `AIObjectiveCombat` | 2.22.2: removed; one weapon gate on `UseWeapon` remains |
| 2.22.2 always-on speech caps | 2.22.3: the crisis mode (D7: free chatter in calm, caps only in a crisis) |
| 2.22.2 post-battle work (PostBattle) | 2.22.5: the recovery checklist after every breach, fire and enemy-sub fight |
| 2.22.6 each logistics feature's own pick | 2.22.7: board jobs (restore switch `<BoardFixes jobswave2>`, kept to 2.23) |
| 2.22.6 the surgeon's own pick | 2.22.9: the surgeon and the closer granted by the board |
| 2.22.6 keepaboard as a fixed rule | 2.22.9: a grant budget on the board |
| 2.20.6 departure recall (our station only, a direct order to each bot) | 2.22.10: the departure machine, at any outpost, the recall as board jobs |
| 2.22.0-2.22.8 fix switches (97) and `<Board claims>` | 2.22.9: retired, always on |

### Removed settings

Retired keys are always on; an old settings file that names one is noted once per start and the value is ignored. Every
key with its own words is in [docs/generated/SETTINGS.md](docs/generated/SETTINGS.md#retired-keys--已退役的設定).

| Section | Retired in | Keys |
| --- | --- | --- |
| `<ActuatorFixes>` | 2.22.9 | damage |
| `<BoardFixes>` | 2.22.9 | lives, layers, risk, paths, events, deadletter, damageboard, jobs, shadowappraise, helmhold, poststakes |
| `<Board>` | 2.22.9 | claims |
| `<CareFixes>` | 2.22.9 | treatbackoff, errandlapse, surgeryroster, lendroster, huskroster, bedrange, dragpath, selfloan, effectcheck, missingwhy, nobedcall, postbattlecare, careplan, explicitstakes, rescueboard, evaccarry, casualtymachine |
| `<CombatFixes>` | 2.22.9 | standaside, gatecache, encounterteam, stayinside, stayholes, muzzlelanes, playerguard, turretlane, lanerescue |
| `<DamageFixes>` | 2.22.9 | realclocks, fireclock, teamleased, openoffers, leakmemory |
| `<GearFixes>` | 2.22.9 | combatgear, rating, firstpick, fairyield |
| `<HandoverFixes>` | 2.22.9 | endcause, budget, worthagain, watchdog, selected, backlogall, backlogspeaker, claimspecs |
| `<HomeFixes>` | 2.22.9 | surplus, stationstock, stationtidy, departure, loop, watch, playerfirst, fabseen |
| `<IncidentFixes>` | 2.22.9 | boarding, extract, turretfirst, breach, fire, waterparty, survey |
| `<KnowingFixes>` | 2.22.9 | catchup, alerttell, parasite, stale |
| `<MachineFixes>` | 2.22.9 | shipmode, botmachine, leasemachine, mirrors |
| `<MindFixes>` | 2.22.9 | statescale, coverclass, noguess, cjkspace |
| `<RuntimeFixes>` | 2.22.9 | slicer |
| `<ShipFixes>` | 2.22.9 | ballastsinking, airneed, playersuit, outsideedge, evacuate, suitdeadline |
| `<StationFixes>` | 2.22.9 | suitlead, gunpost, recall, contentcache, perf, track, sonarhide, stowfire |
| `<Dispatch>` | (own note) | margin |

Dropped from the retire table in 2.22.10 (D-10.23): the twelve `<CombatFixes>` keys retired with the 2.21.3 combat
patches in 2.22.2 (meleeassist, assistrange, meleestick, callback, callbackhurt, standoff, standoffrange, backoff, flank,
flanktime, retarget, holdsee) and `<Dispatch enabled>`. An old file that still names one gets the generic
unknown-attribute warning, one line per key per load.

---

## [2.22.10] - (release date)

Consolidation, the last 2.22 release. One new behaviour: **the departure recall** works at any outpost and is board
work, and everyone not back aboard is named with a reason. Everything else makes the 2.22 line one piece: every
cross-version rule has a check that can fail, the docs are rebuilt by ship system and partly generated from the code,
and the restore switches 2.22.9 kept are decided. **Players are counted but never assigned. Your orders always win.**

**Tested: static checks only, never run in game.** A contract step (C0), four packages (K1-K4) and an integration, each
passing the pre-commit hook's selected checks; no full check-all run (the owner's rule), no test server, no unit tests,
no play.

### Correction
- F-28 (the "D2 is still not met" sentences of 2.22.7 and 2.22.8) was already corrected in 2.22.9's "Correction"; those
  sections are now in `docs/history/CHANGELOG-2.22.md`, moved unchanged. Nothing else to correct.

### What you notice
- **Departure recall** (`<Departure recall="true" recallwait="90">`, new): once a player has held a crew sub's helm for a
  while, docked at any outpost or our station, every crew bot outside gets a pinned board job to come back aboard. A bot
  following a player's order is named but never moved; a bot finishing a life-saving task gets its grace. After
  `recallwait` seconds the missing are named once with a reason (down, hurt, under orders, can't get there, saving
  someone), and on undock whoever was still outside is named. Off: no recall and no missing line, anywhere (vanilla).
- **Reasons in your language.** Why nobody came (the board's refusals, the water party, surgery, the helm) is said
  with line ids in English, 繁體中文 and 简体中文 instead of Traditional Chinese text.
- **Batch B kept.** The owner has played no round on 2.22.8 or 2.22.9, so none of the 48 kept restore switches is
  retired; each has its reason in `Fixes.Retired.cs`, the tab is 進階（暫留，2.23 決定）, and ROADMAP 2.23 lists them.
  Five became Features (`stationadvice`, `endtags`, `widthfold`, `stationpatient`, `armoryammo`).
- **`cwp_config import`** no longer takes an old shipped default as your choice (matched by the file's `version`).
- **`<Integrations neurotrauma>`** now turns off only the adapter's extras (affliction aliases, hazard sources). CWP's
  surgery, blood types, organs and consciousness under Neurotrauma follow Neurotrauma being loaded, as before, in both
  positions.

### What to watch in F3
- `[CWP 出港]`: the recall (who is outside, who gets a grace, players only named), who did not come back and why, who
  was outside at undock.
- The round report gains 出港 (`召回 n 次、回船 a 人、沒回 m 人（…）、離港時在外面 l 人`), 效能 gains 計時器 (staggered
  timers, the most due in one frame), 庫存 gains the recount time. RESULT gains `recalls recall_back recall_missing
  recall_left recall_unknown timers_peak why_none invariant_fail`.
- New self-check groups (print only on failure): 不變式 (every lease has a kind spec, no Rest lease past an unfilled Life
  offer, no grant over its risk cap, no lease on a player), 出港, 計時器, 文字.

### For developers
- Docs: the README pair by ship system; `docs/generated/SETTINGS.md`, `MACHINES.md`, `F3-TAGS.md` written by
  `tools\inspect.ps1 docs` (never edited by hand); this CHANGELOG split into `docs/history/` (sections moved verbatim);
  ARCHITECTURE with the full A-list, the layers, V1-V14, host files, single writers and the departure machine;
  `workshop/github-about.txt` for the repository description.
- Four new pre-commit checks: DOCGEN (generated docs equal the code; settings named in hand docs exist; the A-list
  matches the code; integrations and references complete), TEXTS (three languages, same ids, placeholders, families),
  HISTORY (moved sections byte-identical to the tag), STEAM (the Workshop texts at most 7,800 bytes, the preview at most
  1 MiB, the GitHub description at most 350 characters).
- `tools/digest.py` reads the 2.22.9 and 2.22.10 round lines and RESULT fields.
- D10 written down: Held states (player order, downed, docked, enemy vessel nearby) and one Ground state per machine are
  exempt from the state-timeout rule; the departure machine has one of each.

### Known issues and approximations (→ 2.23)
- The 48 kept restore switches and the code only they still run (ClaimBook, the 2.20.7 door jobs, `BoardJobs.Legacy`,
  `WeldWatch`, the reactor fuel errand) wait for an owner round.
- The priority registry, real vanilla orders for posts and the CombatGear wrap are 2.23 (not in 2.22).
- Screenshots and demo sections need the owner (the list is in `workshop/README.md`).
- A-10.1 to A-10.8 are the 2.22.10 approximations (ARCHITECTURE).
