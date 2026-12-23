# Changelog: 2.22.0 to 2.22.10.2

Moved verbatim from `CHANGELOG.md` (Constitution Art. 13: a published section is never rewritten, only moved verbatim to
docs/history/; the pre-commit hook's HISTORY check compares every section with its tag): 2.22.0 to 2.22.8 in 2.22.10, 2.22.9 to 2.22.10.2
and the 2.22 line in one page in 2.26.0. What changed later, and which of these behaviours a later version replaced, is in that one page
(as it stood at 2.25.2). [What is where](README.md). [繁體中文](CHANGELOG-2.22.zh-TW.md)
Links inside the moved text are relative to the repository root (they were written for `CHANGELOG.md`): from
this folder, read `docs/X.md` as `../X.md`.

## The 2.22 line in one page (2.21.3 → 2.22.10)

From 2.21.3 to 2.22.10 CWP moved from many separate helpers to **one work board** that every ship system publishes to.
The board gives each task to one bot as a watched lease, prices it in expected lives (every life weighs the same,
player = bot = passenger), never sends anyone to become a second casualty, and counts players as hands without ever
assigning them. Your orders always win. Since 2.22.9, **switching a feature off means vanilla**: the 2.20.7 paths and
`cwp_board legacy` are gone. 2.22.10 consolidates the line: two new crew behaviours, the departure recall and docked chores (`<BoardFixes dockscope>`).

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

The full list with defaults, ranges and notes is [docs/generated/SETTINGS.md](docs/generated/SETTINGS.md). At
2.25.2: 320 Feature switches (false = vanilla, or for a later refinement the version before it), 381 values, 17 operations settings
and **48 kept restore switches** on the tab 進階（暫留，2.23 決定）, whose false branch still runs the 2.22.8 behaviour. They were kept
because the owner had not played a round on 2.22.8 or 2.22.9 (D-10.1); 2.23.0 and 2.25.2 removed none, they are still undecided. Five former restore switches
became Features in 2.22.10 (D-10.2): `<HomeFixes stationadvice endtags widthfold stationpatient>` and
`<CombatFixes armoryammo>`. New in 2.22.10: `<Departure recall="true" recallwait="90">` and `<BoardFixes dockscope="true">`.
New in 2.22.10.1: four Features, `<CareFixes bringacross wearoff roundclock holdround>` (all true).
New in 2.22.10.2: ten Features, `<CareFixes urgentonly cutinarrest makeroom prepurgent propofol surgerycraft clinic>`,
`<StockFixes surgical homelist>` (true) and `<HomeStock append>` (false).
New in 2.23.0: twelve Features, `<HomeFixes household powersense stationdefence cleaning nests stationhands responseorder>`,
`<StockFixes bulkhaul>`, `<Purchase lifesaving fuel>` (true), `<HomeFixes wiring>` and `<Purchase materials>` (false).
New in 2.25.2: 21 Features, `<CombatFixes fightback laneplayers>`, `<Partners medic spotter sonar ammo asks split share>`,
`<Surgery carryplayers>`, `<Teamwork ashore>`, `<Speech perplayer>`, `<StockFixes assign armorykey>`, `<Sites mend offisland>`,
`<SelfRescue routes>`, `<Doorways idlespread>`, `<BoardFixes idlewalk>`, `<HomeFixes outposthands>` (true) and `<Sidearm guards>`
(false); the values `<Sidearm peace heavyfor>`, `<StockFixes seakeep>`, `<Partners gap>`; and `<RuntimeFixes modsettings>`.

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
| 2.21.2 a downed player is never moved | 2.25.2: carried to a bed when there is time and the way is safe (`<Surgery carryplayers>`) |
| 2.21.0 one language for every bot line (`<Speech language>`) | 2.25.2: each player's own language (`<Speech perplayer>`, `!lang`) |
| 2.9.0 everybody carries the best weapon in peace | 2.25.2: a pistol; heavy weapons wait in the armory (`<Sidearm peace>`) |
| Fixed shares of guns and repairs under fire (`<Gunnery repairshare crisisshare>`) | 2.25.2: a forecast splits the hands (`<CombatFixes fightback>`) |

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
| `<Speech>` | 2.25.2 | language (not read any more; each player chooses, `!lang`) |

Dropped from the retire table in 2.22.10 (D-10.23): the twelve `<CombatFixes>` keys retired with the 2.21.3 combat
patches in 2.22.2 (meleeassist, assistrange, meleestick, callback, callbackhurt, standoff, standoffrange, backoff, flank,
flanktime, retarget, holdsee) and `<Dispatch enabled>`. An old file that still names one gets the generic
unknown-attribute warning, one line per key per load.

## [2.22.10.2] - 2026-12-22

The life-critical medic. The 12-21 round showed a medic who knew what to do but could not get the tools: the needles
were on the docked sub, the kit was being moved by an assistant, and the operation waited for a non-urgent rib fix.
2.22.10.2 gives medical work **one supply rule** (what may be taken, from where, and why not, judged once and fetched
as that very item), reads Neurotrauma's own data instead of a second copy, lets assistants fetch and stage the table
while the medic operates, puts surgical consumables in the stock ledger, and has the medic advise the outpost clinic.
The owner named this version 2.22.10.2 and asked for new behaviour in it (a recorded Constitution Art. 11 deviation,
as for 2.22.10.1). Every new behaviour is a Feature switch, on by default; off is 2.22.10.1. **Players are counted
but never assigned. Your orders always win. Bots never spend your money.**

**Tested: static checks only, never run in game** (the pre-commit hook's selected checks per commit, both builds, and
the release range gate).

### What you notice
- **A dying patient gets only the life-saving operation** (`<CareFixes urgentonly>`). When the patient is down or on
  a death clock, the non-urgent operations (a bone fixation, the skull) are left for later, also on the same limb, and
  the sutures needed follow the limbs that are left.
- **The operation goes on in an arrest while someone does CPR** (`<CareFixes cutinarrest>`). In a cardiac or
  respiratory arrest, an urgent in-place operation whose plan drains the presumed cause (a tamponade or pneumothorax
  strong enough to count; an approximation) proceeds only while someone other than the surgeon (a bot or a player) does
  CPR, or an AutoPulse runs. A needle at hand is put in before the incision (Neurotrauma forbids it once the torso is
  open); a needle that can't be fetched within 20 seconds is skipped and the operation goes on. The surgeon says "keep
  up the CPR" (a breathing line in a respiratory arrest). Once the cut is made, only a cardiac arrest stops it: a
  respiratory arrest that begins mid-operation does not (as in 2.22.10.1; left for 2.23).
- **The surgeon makes room before taking a tool** (`<CareFixes makeroom>`): the kit first, then one unplanned item
  stowed, a drop only as the last resort (never weapons, diving gear or anyone else's item); a tool that pushed out
  another planned one switches strategy at once.
- **The surgeon fetches the item that was judged.** Everything missing is said once; the kit comes first when several
  of its tools are missing; the item picked is claimed for the operation, so no runner, resupply or table prep takes it
  meanwhile. When another errand holds the only copy, the surgeon waits for it (up to the fetch limit) instead of
  cancelling, also when it carries one already or a crewmate holds another; only for a copy it could take once the
  errand lets go (not one on the other side of the dock or the station's), else it stops at once with that reason. With only one copy aboard, an abandoned
  fetch tries that copy again (three times) instead of stopping the operation. Re-picks are counted per item, not over
  the whole operation. A closer who takes over an open incision fetches with its own access and the life rule (it can
  use the other side of the dock).
- **Assistants fetch, the medic operates.** A medic who is treating, operating or wanted by a patient is sent on an
  errand only when nobody else can go; an assistant's walk counts half on the board too. A hand-over to a recipient with
  full pockets goes into a cabinet in the recipient's room (any open storage there), else at their feet, set aside from
  the floor sweep. The floor sweep never collects a surgery tool in use.
- **A carried patient reaches the table.** A stretcher for a patient on a clock goes above vanilla's rescue and drags
  to a ventilated table in the room; a medic's arrival ends it only when the medic has something to treat with, or at
  once when the patient needs CPR (CPR needs no item, and vanilla's medic waits while someone else holds the patient).
  A carry that ends without moving the patient says "沒拖到", never "完成".
- **The operating table is staged** (`prep`, and `<CareFixes prepurgent>` while a life waits). The table's slots
  (analgesic tank, dialyzer or toxfilter) come from its own definition, the kit, sutures, drainage and needle are put in
  the table room's cabinet, and the item comes through the supply rule (the hand the job goes to is chosen first). Prep
  never moves the kit, needle or suture a surgeon is fetching. With `prepsafe` off, the 2.22.6 rule (any free item at
  home, nearest first) runs as before.
- **Neurotrauma's data is the source.** Kit tools come from Neurotrauma's button table, the surgery tools from its
  `surgerytool` tag, a treatment's skill from the item's own hint (gelipack now needs medical 40, as Neurotrauma says;
  CWP keeps only its stricter values). Mod surgical kits work the way Neurotrauma sees them. A declaration that matches no
  loaded affliction (Enhanced Armaments' kits) is read from the item's effects. Transplant and amputation are named as
  "bots don't do it".
- **Propofol when there is no opiate** (`<CareFixes propofol>`). It lowers breathing and blood pressure and can cause
  fibrillation; an opiate is still preferred.
- **Surgical consumables in the stock ledger** (`<StockFixes surgical>`): sutures (one fabricator batch, 16), one
  analgesic tank and one dialyzer or toxfilter per operating table, two of each urgent operation's consumable; implants
  are reported only. The ledger never moves a suture or drainage a running operation keeps in its room: a move already
  under way stops before the pickup, and a row whose only loose units are kept says so instead of advising a craft or a
  purchase.
  `<HomeStock append="true">` adds your own `<Target>` rows to the defaults instead of replacing them
  (default false: as before).
- **Crafting for an operation** (`<CareFixes surgerycraft>`): an item a life operation lacks (too few usable on both
  sides, e.g. one suture for two limbs) goes to crisis crafting. An item on the other side of the dock is brought over
  instead. A copy the surgeon may not open counts as missing, but not while another caregiver who can operate has it.
- **Home shopping list** (`<StockFixes homelist>`): docked at your station, once per docking, what home can't make up
  and you should buy at the next port (with prices when home has stores).
- **Outpost clinic advice** (`<CareFixes clinic>`): docked at an outpost with a clinic, the medic says once per patient
  per docking what the clinic can treat that can't be treated aboard, or would take a long operation, and about what it
  costs (the game's own price). Once you queue it at the clinic, the bots don't start that non-urgent operation.
- **Single, explicit reasons.** A supply refusal names one reason: 另一側, 上鎖, 站方, 危險源旁, 已有人去拿, and now
  船上沒有 when there is no copy at all (it said 走不到); 船上沒有別的 when the only one is in the surgeon's own pocket.
- **The station-care reminder** is said again only when the reason changes in kind, not when a number in it moves.

### Switches
New Features (all true; false = 2.22.10.1): `<CareFixes urgentonly cutinarrest makeroom prepurgent propofol
surgerycraft clinic>`, `<StockFixes surgical homelist>`; new value-like Feature `<HomeStock append>` (false). Feature
switches now 287 (+10), values 373, operations 16, kept restore switches 48. `<CareFixes pressure>` (lower high blood
pressure) was planned but is not built and has no switch: Neurotrauma's blood pressure is a buff no treatment row can
target. 2.23.

### What to watch in F3
- `[CWP 手術] X 拿掉不急的術式：…（…，只做救命的：…；<CareFixes urgentonly>）`
- `[CWP 手術] M 替 P 心跳停止中開刀（C 在做 CPR）：…；推定原因 …（近似）`, `… 開刀前先替 P 插 …`, `… 不先插針，直接替 P 開刀`
- `[CWP 手術] M 拿 X 時把要用的 Y 擠掉了 → 之後先騰位置…` (should stay at one per operation)
- `[CWP 手術] M 去拿 X #id（…）`, `要的 X 已有人去拿，先等（最多 n 秒，不取消手術）`, `拿不到 X（船上沒有）`
- `[CWP 手術台] B：…（item #id 從 …）`, `完成`; `第 n 格（…）是空的，船上沒有可用的（交給庫存帳的手術耗材列補）` every 10 min
  only when the item is really missing
- `[CWP 協作] 傷患後送：… 交給 M 就地做 CPR`; `[CWP 協作] 醫療補給：A → B（醫療用品 X #id）完成`
- `[CWP 醫藥] 手術缺 X（P；船上兩側能用的不夠），交給危機做藥`; `[CWP 醫藥] 診所：P：…；這裡的診所治得好，合計約 n 馬克`
- `[CWP 採購] 家裡補不到，下一個港口要買：…`; the 庫存 line's `手術耗材列：…`
- `cwp_board check`: new groups 物資 and NT 契約; 手術 adds the table prep check.

### Known issues and approximations
- A-10.12: the arrest's cause is presumed from a needle-held sign above its serious threshold; it is not a diagnosis.
- A-10.13, A-10.14: a busy medic's runner cost is a fixed wait (30 s caring, 60 s holding an operation), not the
  patient's own clock.
- A player's CPR counts as cover for an operation in an arrest; if the player stops, the operation stops after 1.5 s.
- Left for 2.23: the full MedFetch board job; placing patients on the table for dialysis, toxfilter or anaesthetic gas;
  the stasis bag; transplant and amputation by bots; loading antiseptic spray; the supply rule for non-medical callers,
  a SupplyNeed enum and a global CheckItem postfix; operation rows generated from Neurotrauma's tables and its ids in
  one adapter; Hardmode aortic rupture; auto-buy; the blood pressure rule; a propofol guard for low blood pressure or
  oxygen; `RescueGate.Reachable` and `BuddyAid.FetchFilter` onto the supply source; storage reshelving and tidy
  respecting kept surgery items; a hand-over walking to a cabinet out of reach; stopping a running operation on a
  respiratory arrest nobody covers (CWP sends CPR for one only when the oxygen is low).

### Docs and images

- Docs: twelve rendered diagrams of the code (the work board and a lease's life, the layers and the entry points,
  medical care and surgery, the ship's and the crew's state machines, combat, compatibility, home port, logistics) from
  `docs/diagrams/*.mmd`, with 1920x1080 Workshop gallery cards whose text is at least 12 px; shown in the README pair,
  the ARCHITECTURE pair and the Workshop description (each a link to its full-size PNG), with the upload order in
  `workshop/README.md`. The hook's `DIAGRAMS` check also catches a changed theme or diagram tool.

### For developers
- `Domain/Supply/SupplyRules` (pure gate order and words, `SupplyMiss.NoneAboard` appended) under
  `Logistics/Supply/SupplySource` (Judge, Pick, Count, Has, Explain, Fetch, Claim); lint ratchet R40 (supply decisions
  outside the supply rule; baseline 73). `SupplyAsk.Table` for table prep.
- Surgery: `op.Ask` carries `SurgeryJobs.OperateKey`; `FetchStart` claims, `ReleasePick` unclaims; `FetchWaits`,
  `NeedleFailed`, `CloseGranted` rebuilds the closer's ask. `Surgery.ClinicQueued` reads `OutpostClinic.Queued`.
- REFERENCES R153-R158, R160-R170. Review fixes: decisionLog G46.

## [2.22.10.1] - 2026-12-21

Hotfix from the 12-21 round (2.22.10, Neurotrauma, docked at your station): you sat in the station with a chest needle
holding a cardiac tamponade at 7. Nobody renewed it, because the five needles were on the docked sub and vanilla's item
search never crosses the dock; the surgery call only named your broken ribs; and once you collapsed, vanilla ended the
round 120 seconds later while CWP still said "about 3 minutes until death". Four new switches on `<CareFixes>`, all on
by default; off is 2.22.10 (or vanilla). **Players are counted but never assigned. Your orders always win.**

**Tested: static checks only** (both builds, lint, settings labels, texts, generated docs, the pre-commit hook in range
mode). Not run in a game.

### What you notice
- **Life-savers come over the dock** (`<CareFixes bringacross>`). When the patient's life is at stake (or the item saves
  it now) and the remedy lies only on the other side of the dock, the board sends a runner to fetch that very item and
  hand it to the medic, also during CPR. It is the best remedy (the needle, not a nearer painkiller), the very item the
  medic chose, asked for even while something minor such as a bandage is at hand, and only for a medic that may really go
  to you (not one kept back by the station's cap, the reactor leash or another bot's first-aid task). When the board finds
  no runner within 3 seconds, the medic fetches that item itself; while the errand is on, vanilla's medic giving up on
  the item it can't find on its side no longer benches it for a minute, and switching the Help job off lets a run already
  under way finish. When another bot takes over your first-aid task, the errand goes to that bot; switching bringacross
  off mid-round ends the errand the same way (a run under way finishes, nobody new is sent). During CPR, when nobody can
  run it or the call goes unanswered, the medic fetches that very item over the dock itself, as on its own side (it used
  to keep up CPR with nothing coming); if that fails it goes on with CPR and crafting counts the remedy as missing (the
  failure is now noted the moment it happens, so the medic no longer starts the same fetch again every frame). When
  the patient of an errand collapses into CPR, the medic no longer stops CPR at once to fetch a second copy while the
  runner still brings the first: the CPR wait starts when CPR does, and it now counts the runner's trip (it was 20
  seconds whatever the distance, so the medic still went for a second copy over the dock). An
  errand also ends when the station undocks or the CPR runner switch goes off. A surgeon fetches
  tools, sutures and a kit from the other side the same way. Life-saving crafting now counts a remedy as missing when
  every copy is locked, banned, or across the dock where no errand can bring it (also once the medic's own fetch failed),
  and for a wearing-off needle it counts from the renewal threshold, not only once the sign is critical (it now also
  reaches the crafting, so the needle is made before the old one runs out, not after the sign turned critical). A copy
  next to a known source of harm (a radiation emitter) is brought over for a life-critical patient as a last resort, as
  on the same side; for anyone else nobody takes it and crafting makes one (before, nobody fetched it and nothing was
  made). Nothing is brought over the dock for a patient lying in a connected sub that is neither ours nor our station. Ownership
  is unchanged: the sub's stock is the crew's anywhere; the station's only when the crew has nothing usable on either side.
  The side rule itself stays: vanilla's search by name really skips a docked outpost (VANILLA-NOTES, Ref R151).
- **A wearing-off needle is life work** (`<CareFixes wearoff>`). The needle's hold gets a clock (what is left of it at
  0.15 a second, then the sign's growth to critical at about 0.5 a second). Once the needle may be renewed (about 200
  seconds before it wears off) or after it wore off, renewing it is a Life task with that clock, and the station's cap,
  watch and departure recall and the reactor leash no longer keep the medic from it, as for a critical patient. The renewal rows (`needlerenew`) now put the needle in again about 200 seconds before it
  wears off, not 100. A sign the needle holds counts for surgery even below the scanner's threshold; the most urgent
  operation is named first (the tamponade's drain before the ribs). The call to you adds the deadline ("the needle wears
  off in about N seconds, then the tamponade gets worse fast") and comes more often as it nears: every 5 minutes, 2
  minutes, 45 seconds (as an alert), then every 30 seconds once it is gone. Once the needle may be renewed, when no
  operation can be offered (no bed, nobody can operate now, a fight, away from home), the nearest caregiver still tells
  you the deadline and to renew the needle (not while you are under fire); the deadline goes out once per interval,
  whichever line carries it. A deadline over 90 seconds is said in minutes. A held pneumothorax counts only from 15,
  where the needle may be given for it (from 5 you were told to renew a needle nobody could give). A more urgent bed
  need or operation is still named first, with the deadline said on its own. The renewal is now taken on while you
  still look fine: under the needle a tamponade sits at about 7 and a pneumothorax at 15-20, below what vanilla's first
  aid treats, so at full vitality no bot came (nor fetched a needle over the dock) until the needle was gone. A sign the
  needle holds right at its renewal strength (a tamponade at 5, a pneumothorax at 15) no longer switches the renewal on
  and off every second, so the call and the deadline stop alternating between two needs. Under the needle Neurotrauma
  swings the sign by 2 every few seconds (a tamponade 4.3/6.3); the renewal is now offered on the low step too (from 2
  below its row's start while the needle is in; a first needle still from 5 and 15), a medic who carries the needle no
  longer gives up or calls you healed on that step, and the operation still includes the tamponade's drain the call
  promised (it could start for the ribs alone and open the torso, which blocks the needle). Once the needle is gone the
  reminder is one sentence ("the needle has worn off and the tamponade is rising; it needs a new one now"). That lower
  start is for the needle only, with `needlerenew` and `wearoff` both on: saline and Ringer's at blood loss 28-29, or
  morphine and opium at traumatic shock 28-29, are no longer given (their rows start at 30, as before). The renewal
  now really happens while the old needle is in: Neurotrauma's needle scores itself -100 per point of the old needle
  (to keep bots from overusing it), about -3000 at the renewal point (needlec 30) and -2500 at 25, so no bot ever
  gave, fetched or carried a new one until the old one was out, the same moment as in 2.22.10. With `needlerenew` and
  `wearoff` on, a renewal that may be given now no longer counts that penalty (above the renewal point it still does).
- **The round clock** (`<CareFixes roundclock>`). When every player is down, vanilla ends the round after 120 seconds
  (out cold counts, not only dead). A downed player's first aid, fetch and carry tasks now use that clock as life work,
  and the triage line says "the round ends in about N (all players down)" (with CWP's own death forecast, not credited to
  Neurotrauma).
- **The round is held while you are being saved** (`<CareFixes holdround>`, needs roundclock and triage). While a bot
  of ours holds your first-aid or fetch task, does CPR on you or operates, and you are not forecast to die within 10
  seconds (a bot doing CPR on you counts as a rescue whatever the forecast says), the round clock stays at 45 seconds
  left, at most 300 seconds a round. The chat says when the hold starts (once each time you go down) and when it ends
  (you died, the time is used up, the switch is off; "nobody is treating you" and "you can't be saved" only once 30
  seconds passed without the hold starting again, with the time left then), not when you get up, leave or vanilla's
  clock stops; the round then ends about 45 seconds later.
  After an end the hold waits 30 seconds before it may start again. Ending the round yourself still works at once.
  With two players or more, no end line goes out while another player's hold runs, and a death's line also waits 30
  seconds while someone else is down; it says "at most about N seconds" (a respawn may stop the clock). Once an end
  was said, a new hold says its start again. Switching CWP off ends a hold too. If you die while an end line is held
  back, the chat now says the round ends (you died) instead of nothing; after vanilla's clock stopped or you left, a
  new hold says its start again; a hold no longer starts with less than a second of its budget left. An end line now
  re-arms every player's start, not only the one it named (with two players down, the other's hold could restart in
  silence after the chat said the round ends), and getting up counts only after 30 seconds up: a player whose
  vitality goes back and forth across 0 during treatment no longer gets the start line at every fall. The end side
  waits out the same bounce: getting up, or vanilla's clock stopping because you did, drops a waiting end line only
  after 30 seconds, and if you fall again and nobody holds the round for 30 seconds the chat says it ends (before, the
  chat could stop at "the round won't end yet" and the round ended 120 seconds later without a word). With two
  players or more, a held player who leaves the game while the others are down now gets an end line ("the patient left
  the game"; before, the round ended about 45 seconds later after "the round will not end yet"), and another player
  going back and forth across 0 no longer repeats the hold's start line every 30 seconds (it is said again at once only
  where vanilla repeats its own "the crew is dead" line, when nobody can respawn). A waiting end line whose player
  dies or leaves meanwhile keeps the time it already waited (it started its 30 seconds again and could come after the
  round had ended), and a player who comes back into the game while still down is told the real reason, not "the
  patient left the game".

### What to watch in F3
- `[CWP 急救] <medic>：<patient> 要的 <item> 只在碼頭另一側（…）→ 請人送過來`, then `[CWP 急救] <runner> 從碼頭另一側拿 …`.
  A refusal line now says `在碼頭另一側，正在送過來` for the item the runner is bringing, and the runner's line is
  `[CWP 協作] 醫療補給：<runner> 替 <patient> 從碼頭另一側拿 …`.
- `[CWP 病床] <player>：…的暫時處置約 N 秒後失效，已提醒要換（沒有一起說開刀）` when the deadline is said without the surgery call (only once
  the needle may be renewed).
- `[CWP 給藥] 提醒：… 胸針快沒了 …` adds `約 N 秒後<sign>危急`.
- `[CWP 急救] <medic>：沒人能從碼頭另一側送 <item>，自己去拿（…）` when no runner took the errand, and
  `… 自己去碼頭另一側拿 <item> 沒拿到 … → 工作板再找人` when that fetch failed. During CPR:
  `[CWP 急救] <medic>：<patient> CPR 中，<item> 只在碼頭另一側，沒人能送 → 自己去拿（…）`, and `… 沒拿到 … → 先 CPR`.
- `[CWP 病床] <player>：…的暫時處置已失效（N，約 N 秒後危急），已提醒要換（沒有一起說開刀）` once the needle is out.
- `[CWP 急救] 回合鐘：<player> 全員倒下，<bot> 正在救 → 回合先不結束` and `… 不再延長（<why>；共延長 N 秒；原版剩 N 秒）`;
  a held-back chat line is logged as `… 30 秒內沒再延長 → 聊天室說回合要結束`, or `… 過世了（原本等著說「…」）→ 聊天室說回合要結束`.

### For developers
- `HomeScope.RescueAcross` (pure, selftest); `RescueGate.NearestAcross`, `ReachableOrAcross(Count)`, `HardGatedOnly`;
  `Resuscitation.AskAcross` (a Help task without the CPR call); `AIObjectiveOperate` fetches one item across.
- `Triage.Lapse.cs` (`LapseOf`, `LapseSeconds` selftest, `Deadline`), `MedicalKnowledge.Known`, `OpOrder`;
  `Triage.Round.cs` (`RoundLeft`, `HoldRound`, server only). REFERENCES R151, R152; VANILLA-NOTES corrected (down counts;
  a client in free cam stops the clock).
- Review fixes: `FirstAidRules.MayGo` (the first-aid check's rules after the rescue gate, also asked by the errand);
  `RescueGate.NearestAcross` takes the ids in order; `Teamwork.RequestLifeSaver` takes the gate's chosen item first;
  `Triage.WearingOff` follows `Triage.RenewBelow` (the needlerenew threshold; `LapseLife` removed); `HoldRound` runs on its
  own cadence before the `<Triage>` switch, with the end reasons `up`, `gone`, `stopped`.
- Review round 2: the Help grant passes the chosen item and the runner rule sorts best first only with bringacross on
  (D1); `Resuscitation.Across.cs` (split from Runner.cs: `AskAcross`, `AcrossErrand`, `AcrossStuck`, the rescuer's own
  fetch `OwnFetch`/`SettleOwn`); `RescueGate.AbandonPostfix` skips the pause for an across errand; the crisis-craft
  `lifeCase` adds `Triage.WearingOff`; `Triage.Round.cs` holds back restartable end lines (`holdEndPending`).
- Review round 3: `FirstAidRules.LifeWork` (`LifeCritical` or `Triage.WearingOff`) for `MayGo`'s station gate and
  tether, the Treat bar's station gate and Neurotrauma's tether; `AskAcross` hands the record to the Treat lease holder
  or when the first rescuer may no longer go; `RunnerTick` and `OwnFetch` honour bringacross off; `Surgery.Renew` waits
  for `WearingOff` and shares `LapseKey` with the bed call; `Triage.OtherDown`, pending end lines dropped while any hold
  runs; `HoldRound` runs before CWP's master switch.
- Review round 4: `CprFetch.OwnAcross` and `Resuscitation.CprOwnFetch` (the rescue's own get-item of the item across
  the dock; `Fetch.Far`, `Fetch.OwnRescue`), `CprAcrossStuck` for `HardGatedOnly`; `RunnerTick` and `OwnFetch` end an
  across errand when the station undocks or the runner is off; `Triage.RenewFrom` (the needle's lowest Treat `from`);
  `Surgery.Players` keeps a more urgent `NeedOf` need (`OpOrder`) and joins the deadline without a CJK space; the
  operation-start line counts with `ReachableOrAcross`; `SayPendingEnds` turns a pending end into the death's;
  `Triage.HoldLeast`.
- Review round 5: `CprOwnFetch`'s get-item records `OwnFailed` on abandon and settles an ended run through
  `SettleOwn`; `RescueTargetRules` takes a `Triage.WearingOff` patient as a target after vanilla's own refusals
  (`RescueDonePrefix` keeps the rescue, `Patients.Bar` prices it Life); `Triage.LapseOf` latches each counted sign
  (`Triage.Counted`, 2 below `RenewFrom`, dropped on renewal or critical; selftest), `Lapse.From`, and
  `MedicalKnowledge.Operated`/`OpOrder` take an `atLeast` strength; medrules checks the renewal target. VANILLA-NOTES
  R152 lists vanilla's round-end branches in order (Permadeath, AutoRestart, no respawn, campaign).
- Review round 6: `DecideFetch` restarts an errand record's CPR clock (`Since`, `RunnerTrip`, `OwnFailed`, `Told`);
  `MedicalKnowledge.FromOn` lowers a renewal row's `from` by `RenewSwing` (2) while its marker is in (`Enough`,
  `Early`, `EarliestFrom`; `Triage.LapseHysteresis` is the same constant; medrules checks tamponade 4.3);
  `RescueDonePrefix` keeps a rescue that carries a saver for the wearing-off sign, `RescueGate.Retry` takes back a
  `WearingOff` patient; `Surgery.Findings` reports a latched sign at `Triage.HeldFrom`; `Triage.HoldRound` clears
  `holdAnnounced` on any said end line and debounces "up" (`holdUp`, 30 s).
- Review round 7: `MedicalKnowledge.Renews` counts only a hold marker (`Triage.IsHoldMarker`: needlec) and `FromOn`
  needs `needlerenew` and `wearoff` (medrules: blood loss 29 with blood pressure 100 gets no saline; the needle steps
  moved to `DevTest.MedRenew.cs`); `CarePlan.MissingNow` counts `Triage.RenewingSign` as a life affliction (the crisis
  craft's `LifeBlocks`); `holdEndPending` keeps a `Quiet` time, an "up" end after a said start is pending too, and a
  bounced entry's line says `Triage.Unheld`'s reason.
- Review round 8: `DecideFetch` prices the live LifeSaver run when an errand turns into a CPR record
  (`Teamwork.RunSeconds`, else `RunnerFor`); `RescueGate.NearestAcross` searches the safe copies, then (a last-resort
  patient) those next to a hazard, and `HardGatedOnly` classifies with `RescueGate.Stuck` (`Miss.Unsafe` counts;
  selftest rows in `DevTest.PeopleChecks`); `Where` gives the unmapped place for `HomeScope.RescueAcross` (an away
  treatment gets nothing across); `MedicalKnowledge.LiftRenewals` takes the hold marker's negative suitability off a
  renewal row that holds (VANILLA-NOTES: a negative suitability always counts; medrules `RenewOffered` runs before the
  gate); `Triage.HoldRound` says "gone" like "dead" (`care.roundhold.end.gone`) and debounces "stopped"
  (`clockStoppedSince`, `VanillaRepeats`); the end-line methods moved to `Triage.RoundEnds.cs`.
- Review round 9: `Triage.SayPendingEnds` keeps an entry's start time when it turns into "dead" or "gone", and a
  pending "gone" whose player is back in his character and down becomes an "up" (said with `Triage.Unheld`, or dropped
  after 30 seconds up); the doc comment no longer claims free cam is said as "gone" (any client in free cam stops
  vanilla's clock). The needle penalty above is -3000 at the renewal point, -2500 at 25 (it said -2500 at the point).
- New lines: `care.runner.across`, `care.bed.deadline`, `care.bed.deadline.min`, `care.bed.lapsed`, `care.bed.renew`,
  `care.bed.renew.lapsed`, `care.roundhold.start`, `care.roundhold.end.*` (round 8: `care.roundhold.end.gone`).

## [2.22.10] - 2026-12-21

Consolidation, the last 2.22 release. Two new behaviours: **the departure recall** works at any outpost and is board
work, and everyone not back aboard is named with a reason; and **docked chores** (`<BoardFixes dockscope>`) give the
sub's chores to the crew aboard while docked at your station. Everything else makes the 2.22 line one piece: every
cross-version rule has a check that can fail, the docs are rebuilt by ship system and partly generated from the code,
and the restore switches 2.22.9 kept are decided (kept to 2.23). **Players are counted but never assigned. Your orders
always win.**

**Tested: static checks only, never run in game.** A contract step (C0), four packages (K1-K4), an integration and a
review-fix step, each passing the pre-commit hook's selected checks; no full check-all run (the owner's rule), no test
server, no unit tests, no play. 2.22.8 and 2.22.9 have not been played either.

### Correction
- F-28 (the "D2 is still not met" sentences of 2.22.7 and 2.22.8) was already corrected in 2.22.9's "Correction"; those
  sections are now in `docs/history/CHANGELOG-2.22.md`, moved unchanged. Nothing else to correct.

### What you notice
- **Departure recall** (`<Departure recall="true" recallwait="90">`, new; it needs the board's job kind): after the
  round's first five minutes, once a player has held a crew sub's helm for `<Home recalldwell>` seconds counted from the
  docking, at any outpost or our station, every crew bot outside that can walk (wounded ones too) gets a pinned board
  job to come back aboard. A bot following a player's order, or on the crew's own sortie, is named but never moved; a
  downed one is named; a bot finishing a life-saving task gets its grace. After `recallwait` seconds the missing are
  named once with a reason (down, hurt, under orders, can't get there, too dangerous, saving someone, busy, still on the
  way). The recall keeps going while a player holds the helm, and ends when nobody has held it for
  15 s, everyone is aboard or the sub undocks. On undock, whoever was still outside is named once, also when no recall
  ran. At our station the bots first put the station's things away and pick up the sub's lent tanks (with
  `<Home enabled="false">` the recall runs there like at any outpost, without those). Off: no recall and no missing line,
  anywhere (vanilla). `<Departure enabled>` is only the safety check and its report.
- **Docked chores** (`<BoardFixes dockscope="true">`, new Feature): docked at your station and calm, the sub's upkeep
  and chores go to the crew aboard first; when nobody aboard can do one, the station bots bid again.
- **Reasons in your language.** Why nobody came (the board's refusals, the water party, surgery, the helm, the care plan)
  is said with line ids in English, 繁體中文 and 简体中文 instead of Traditional Chinese text; a reason the board cannot
  name falls back to the old generic line, never "unknown reason". The recall's "finishing first" line is translated too.
- **Batch B kept.** The owner has played no round on 2.22.8 or 2.22.9, so none of the 48 kept restore switches is
  retired; each has its reason in `Fixes.Retired.cs`, the tab is 進階（暫留，2.23 決定）, and ROADMAP 2.23 lists them.
  Five became Features, off = vanilla (`<HomeFixes stationadvice endtags widthfold stationpatient>`,
  `<CombatFixes armoryammo>`).
- **`cwp_config import`** no longer takes an old shipped default as your choice (matched by the file's `version`, or,
  since priorities.xml has none, by its content: a copy with a key 2.22.7 added counts as 2.22.7). So
  `<CareFixes outsideretry="false">` from a 2.22.6.x copy is not imported (2.22.7 changed the default), while the same
  value in a 2.22.7 or later copy is your choice and is imported.
- **`<Integrations neurotrauma>`** now turns off only the adapter's affliction name aliases. CWP's surgery, blood types,
  fractures, organs and consciousness under Neurotrauma follow Neurotrauma being loaded, in both positions; turn the
  care itself off with `<Medical enabled>`, `<Surgery enabled>` or `<BloodBank enabled>`.
- **Reports moved.** `catalog.txt`, `meditems.txt` and `medical.txt` are written to `ModConfigs/CrewWorkPriorities/reports/`
  on the host instead of the mod folder (a Workshop update no longer overwrites them).

### What to watch in F3
- `[CWP 出港]`: the recall (who is outside, who gets a grace, players only named), who did not come back and why, who
  was outside at undock; one orange line when the board's job kind is off and the departure is handed to vanilla; an
  orange line when a station item is stuck in a bot's hands and goes aboard with it.
- The round report gains 出港 (`召回 n 次、回船 a 人、沒回 m 人（…在路上 k、玩家 p…）、離港時在外面 l 人`), 效能 gains 計時器
  (staggered timers, the most due in one frame), 庫存 gains the recount time (the rows' count alone, then the whole
  ledger pass in brackets). RESULT gains `recalls recall_back
  recall_missing recall_left recall_unknown timers_peak why_none invariant_fail dock_scoped`.
- New self-check groups (print only on failure): 不變式 (every lease has a kind spec, no Rest lease past an unfilled Life
  offer, no grant over its risk cap, no lease on a player), 出港, 計時器 (timers with steps above 1 s only), 文字, and
  設定 (c): every `fix=` of the loaded medical XML names a live switch.

### For developers
- Docs: the README pair by ship system; `docs/generated/SETTINGS.md`, `MACHINES.md`, `F3-TAGS.md` written by
  `tools\inspect.ps1 docs` (never edited by hand); this CHANGELOG split into `docs/history/` (sections moved verbatim,
  Constitution v1.0.2 Art. 13); ARCHITECTURE with the full A-list, the layers, V1-V14, host files, single writers
  (helm and pumps added) and the departure machine.
- Four new pre-commit checks: DOCGEN (generated docs equal the code; settings named in hand docs exist and are not
  legacy keys; the A-list matches the code; integrations and references complete; selected by any mod file with a tag,
  a `Ref Rn` cite or a settings section), TEXTS, HISTORY (moved sections byte-identical to the tag; every version of the
  newest tag still somewhere; published sections in CHANGELOG unchanged), STEAM.
- Lint: R18, R20, R25, R26, R28, R30, R31, R33-R37 and R39 are hard rules now (no baseline); the departure step, the
  ship-mode gate, the reason lookup and the item back-off joined `hotpaths.txt` (R19 stays 12). SETTINGS also checks
  every medical `fix=`.
- `tools/digest.py` reads the 2.22.9 and 2.22.10 round lines and RESULT fields (`dock_scoped`, 在路上 included).
- D10 written down: Held states (player order, downed, docked, enemy vessel nearby) and one Ground state per machine are
  exempt from the state-timeout rule.
- The packages' notes (K1: invariants, inspect rules CWP121-123, reason ids, radio policy, perf; K2: Neurotrauma
  capabilities, typed reasons, 80 raw timers, four combat-assistance live checks, 18 dead members; K3: the departure
  machine, the allocation-free recount, recovery's tick in phase 4, 38 timers, `ShipMode.Gate` readers, 16 dead
  members; K4: docs, generated docs, doc checks, release texts) are summarised in the memory bank (decisionLog G25-G27).

### 2.22.10 review fixes (before release)
- The recall no longer ends 30 s after the missing line while a player still holds the helm (Missing is held by the
  player at the helm); it no longer restarts in a loop at our station (the station's work stays stopped for the whole
  departure); helm time from before docking no longer counts; an undock is read live, so crew left at the station is
  named; a station item stuck in a hand no longer recurses; a walking bot is "still on the way", not "unknown"; editing
  `recallwait` mid-departure no longer drops the run; the recall stops cleanly when the board's job kind is off.
- The timers self-check counts only staggered timers (it failed every round); the docked chores scope reruns the bid
  without the scope when nobody aboard can do it, and has its switch; the radio's crisis falls back to the 2.22.3 flags
  when the ship mode faults; the settings reference no longer gives a switch another section's note, and shows the
  shipped value of text keys.

### 2.22.10 recheck fixes (before release)
- When the ship mode faults, the ship-wide gates (chores, sidearm trips, medicine crafting, gun-watch rotation, the
  stock ledger, the care follow-ups) follow the old combat, boarding, damage and fire flags instead of freezing at their
  last answer.
- "Nobody went, it was not worth it" is said as "too dangerous" only when the bot's own risk was the main cost;
  otherwise as "everyone is busy".
- A bot whose first walk aboard stalled and who is walking again is named "still on the way", not "can't get there".
- At the undock second the station's work is no longer held shut for a second at sea.
- The station restock after an upkeep round starts at once again (it waited up to 10 s).
- The SETTINGS check reads `fix=` names case-sensitively, as the game does.

### 2.22.10 third recheck fixes (before release)
- "Nobody went, it was not worth it" names the cost that lost: "too dangerous" only when the bot's own risk tipped it
  (without it the job was worth doing); "can't get there" when the walk weighed most; "busy" when leaving a post did;
  the generic line when going now saves nothing over going later. No more "everyone is busy" while the crew stands idle.
- Docked chores: while the ship mode faults, "calm" follows the old flags, so a fire or boarding while docked lets the
  station bots bid again.
- The backlog line and a bot's "may I go?" question name the sub watch, home-port and player deliveries, jobs, the
  boarding party and dragging someone out in your language (the 文字 self-check no longer fails on them).
- The binding report names which feature lost what when a merged medical patch target is missing (one line per feature,
  not the same line three times), and the 相容 live check counts it once.

### 2.22.10 fourth recheck fixes (before release)
- "Nobody went, it was not worth it" no longer says "busy" or "nobody can go out" when the crew is free: it says "it isn't
  urgent yet" when going now saves nothing over going later, and "it would use up scarce supplies" when the stock weighed
  most; "too dangerous" also when the bot's own risk was the largest cost.
- The path cache's 30 s audit compares a route with the penalties it was searched with, so a route is no longer dropped
  and searched again all round because one bot's ID card opens fewer doors.
- The 相容 live check counts the two merged medical patches on one treatment method as two when the method is missing.
- Before the ship mode is live, a follow-up care job also waits for the damage and fire teams (stricter than 2.22.9;
  noted as an approximation).

### 2.22.10 fifth recheck fixes (before release)
- "Not worth it" no longer says "too dangerous" when the bot's risk is zero; a job that was worth doing but got no hand
  this time (a bot that just turned it down, is held on other work, or the hand-over limit) now says "busy", not a cost.
- The escort's ammo live check (escortammo) counts the rounds in the gun as well as spare ones and waits until the ammo
  fetch ends, so a drop whose stack went straight into the empty gun, or a long walk to the cabinet, is no longer
  reported as feeding nothing.

### 2.22.10 release audit fixes (before release)
- **Wounded bots come back aboard again.** The recall walks a wounded or off-duty bot aboard too (as 2.22.9 did); only
  a downed one, one under a player's order or one on the crew's own sortie stays.
- The recall works in an abandoned outpost (its walk aboard was given up at once there and the bot named "can't get there").
- A player, a bot under orders or a downed bot stepping out while the pilot waits at the helm no longer starts a new
  recall with a "we're casting off" call each time; once everyone was aboard, a new recall starts only for a bot it can
  send aboard.
- Undocking a second after the safety check found someone outside names them; a bot that died or was removed in the
  undock second is no longer named as left behind; no walk aboard is granted toward a sub that has left.
- The missing line's reasons: "too dangerous" when the walk was refused for risk (not "can't get there"); "busy" for a bot
  on ship work that outranks the walk, on station work (topping up, a station fire, leak or repair) or on the crew's own
  sortie (not "saving someone", "under orders" or "unknown"); a bot walking aboard is "still on the way" even when hurt;
  one called a few seconds ago and not dispatched yet is "still on the way", and is no 出港 (a) self-check failure.
  The 出港 round line counts players and the new reasons, so its numbers add up.
- The helm's "nobody can go" line no longer says "unknown reason" in English or Simplified Chinese when the reason text
  is known.
- The trace's incident log no longer counts in phase 7's budget and `phase_max`; the 庫存 line's 重算 times the rows'
  count alone (the no-allocation part; the sea plan's LINQ stays to 2.23); the docked chores' second bid asks only the
  station bots again.
- Texts: the dockscope note no longer calls the off state "vanilla bidding"; the settings reference shows the notes of
  keys whose note has a version prefix or a bracket (dockscope, armoryammo, stationpatient…) and toppriority's shipped
  value; TESTING describes the 2.22.10 recall; the sample player name and a user path are gone from comments and the
  2.22 design doc.

### 2.22.10 second release audit fixes (before release)
- **A wounded bot's walk aboard now really runs.** The first audit's fix did not take: the walk was ended a second after
  its grant as "hurt or unfit" and granted again, over and over. It now runs to the end; a downed bot is still only named.
- When only a downed bot, a bot under orders or a player is outside at the departure check, the recall starts again as in
  2.22.9: the "we're casting off" call, the recall line and, after `recallwait`, the missing line with each reason. Only
  after everyone was aboard does a new recall need a bot it can send.
- The helm's "nobody can go" line in English or Simplified Chinese says "unknown reason" again when the reason text is not
  recognised, instead of claiming everyone is busy.
- The settings reference no longer shows notes cut inside a bracket or taken from another setting's clause (Board
  backlog, ReactorFuel chain, Surgery stretcher and closeup, CloseCombat pierce and toolsdown, the Sites switches).

### Perf targets T1-T9 (§11)
No round on 2.22.9 or 2.22.10 exists, so the baseline is the 12-18 round on 2.22.6. 2.22.10 removed the measured worst
offenders (the trace log out of the AI patch, the chart debounce, the docked roster scope, the path cache anchor, the
allocation-free row count; the sea plan's LINQ stays to 2.23); none of that is measured yet.

| Target | Budget | 12-18 (2.22.6) | Verdict |
| --- | --- | --- | --- |
| T1 CWP average | < 1.5 % of server time | 3.75-4.44 % | not met (not promised in 2.22.10; → 2.23) |
| T2 single call | none > 16.7 ms | 79.9-97.9 ms (事件紀錄, trace on) | not met; the trace log left the patch, unmeasured |
| T3 phases | each within its budget | 情勢 slowest 16-32 ms | not met |
| T4 lazy world refreshes | 0 | no number | not measured (the patch refreshes are gone: R18 hard rule) |
| T5 MedBrief | ≤ 5 ms per call | no number | not measured |
| T6 console | ≤ 300 lines/min | no number | not measured |
| T7 board | average ≤ 1.0 ms, worst ≤ 8 ms | 1.0-2.0 ms average, 47.4 ms worst | not met |
| T8 settings menu | nothing while closed | no number | not measured |
| T9 evacuation + starved diagnosis | ≤ 0.5 ms/s | no number | not measured |

### Known issues and approximations (→ 2.23)
- The 48 kept restore switches and the code only they still run (ClaimBook, the 2.20.7 door jobs, `BoardJobs.Legacy`,
  `WeldWatch`, the reactor fuel errand) wait for an owner round.
- Acceptance S2 is not met: R38 = 9 untagged `AddObjective` sites (five kept-switch legacy paths; the husk cure dose and
  the CPR life-saver hand-over, which want Life board jobs; the gun-seat planner; the door patrol) and R23 = 2 (the
  gun seats and the errand sweep); ROADMAP 2.23 lists each with its reason.
- Cut to 2.23 with reasons in ROADMAP: Gun/Watch on the board (`gun.none`, A-9.1), item back-offs, the post-incident
  merge, the salvage single publisher, the Overhaul/Quartermaster trip-table fold, stock targets as one source, a reactor
  incident kind, board-2 and `evac.carry.suitlater`, deleting `Escort.ShadowHelp`, the private free tests of
  `MedicDuty.FreeFor` and `TablePrep.Idle`, the "why nobody does it" merge (`RescueGate.Missing`, the clock line).
- The departure safety check keeps its own trigger (it also runs at sea in the round's first 300 s).
- The priority registry, real vanilla orders for posts and the CombatGear wrap are 2.23 (not in 2.22).
- Screenshots and demo sections need the owner (the list is in `workshop/README.md`).
- A-10.1 to A-10.11 are the 2.22.10 approximations (ARCHITECTURE).

## [2.22.9] - 2026-12-21

Off means vanilla (decision D1). The 2.20.7 paths are gone: the damage dispatch's old picks P1/P2, `cwp_board legacy`,
the helm's own fallback pick and the surgeon's own pick. A board kind that is switched off, left in shadow or fails
three times in a round hands its work to vanilla, said in red once, instead of to old CWP code. The 97 fix switches
that the 12-18 rounds on 2.22.6 showed working (plus `<Board claims>`) are retired and always on; old settings files
still load. The surgeon and the closer are now granted by the work board, keepaboard is a budget on the board, and a
bot dragging a casualty out no longer turns away to change its tank while the carry is in time. **Players are counted
but never assigned. Your orders always win.**

**Tested: static checks only, never run in game.** A contract step (C0), four packages (K1-K4), an integration with
self-checks and round lines, and one review round on the whole, whose fixes are listed below. Every package, merge, the
integration and the review commit passed the pre-commit hook's selected checks (the review commit: XML, SCRIPTS, GREPS
A8/A4, LINT whole source, SETTINGS, BUILD DedicatedServer, INSPECT, BINDCHECK, CHECKPATCH). No full check-all run (the
owner's rule), no test server, no unit tests, no play. 2.22.9 adds no Harmony patch (90 on the server, 91 on the client).
The owner has not played a round on 2.22.8, so the spec's fallback applies: the 53 restore switches without round
evidence yet stay until 2.22.10 decides them.

### Correction
- The 2.22.7 and 2.22.8 entries say "D2 is still not met (no round of 2.22.2 or later has been played)". That was
  wrong: the 12-18 rounds were played on 2.22.6, and their round reports show damage old path P1 0 s, P2 0, executor
  fallbacks 0 and board grants 39/27/2. D2 was met before 2.22.7 was released (decisionLog G20).

### What you notice
- **Off means vanilla.** `<Board mode="off">`, `mode="shadow"`, a kind missing from `kinds`, or a kind that fails
  `strikes` times in a row this round: CWP sends nobody for that work and vanilla's own crew AI does it. The board says
  `[kind] kept failing and is handed to vanilla for this round: [why]` once (red). The kept restore switches below run
  their old pick only when their own switch is false; with the switch on and the board off, vanilla does the work.
- **`cwp_board legacy` is retired.** It answers one line ("switching a feature off now means vanilla") and changes
  nothing.
- **Retired settings.** 97 fix switches and `<Board claims>` are always on (the list with their words is
  `Fixes.Retired.cs`; by section: ActuatorFixes 1, BoardFixes 11, CareFixes 17, CombatFixes 9, DamageFixes 5, GearFixes
  4, HandoverFixes 8, HomeFixes 8, IncidentFixes 7, KnowingFixes 4, MachineFixes 4, MindFixes 4, RuntimeFixes 1,
  ShipFixes 6, StationFixes 8). A settings file that still sets them loads; once per server start one line lists them,
  the ones you had switched off first ("…and are now always on"; the 2.22.2 combat keys say "removed in 2.22.2"
  instead). At the next settings write they are dropped from `settings.xml`; the original is kept as
  `settings.retired-2.22.9.xml` and a console line says so. `cwp_config get/set` on a retired key says it is retired.
  `<Dispatch margin>` is retired too (it only fed the deleted P1/P2 pick).
- **Damage control** has no P1/P2 any more; the shared judgement (P3) and the A2 seal safety stay. With the board off,
  in shadow or the kind isolated, damage control is vanilla's.
- **Surgery on the board.** The board grants the surgeon (a life job when urgent or dying, else support) and the
  closer of an open incision. "[patient] needs surgery, I'll do it." / "…incision is still open, I'll close it." /
  "…needs surgery, but nobody can do it: [reason]." A reactor warden taken for an operation hands the reactor over in
  the same grant and says so. With the job kind off there is no CWP surgery (one F3 line says so); an incision a bot
  left open still gets a radio call for help once a minute.
- **Helm.** No 2.20.7 fallback: when the board offered the helm 15 s and seated nobody, the journal says why, and while
  a clock runs one bot says "Nobody can take the helm: [reason]. Order someone if you need it." Then vanilla acts.
- **Gun and Watch kinds off** (mode off or shadow, or isolated): the posts, the watch and the second gunner are let go
  with a reason and vanilla's gunners take over. Gun and Watch are still planned by the seat planner (see Known issues).
- **keepaboard is a budget.** When one solve would send several bots into the water (water rescues and the crew's
  reinforcement sorties), the spare hands go to the most urgent places. At least `<Escort keepaboard>` able crew stay
  aboard; players count but are never assigned.
- **The suit trip waits for a carry.** A bot dragging a casualty out does not go to change its suit or tank while the
  carry is in time on its own clock; it goes at once when the carry ends or runs late, or when its own tank would run
  out first.
- **CPR helper.** With the help kind off, or no grant within 3 s, the resuscitating bot calls its crewmates and keeps
  doing CPR; CWP no longer picks a runner on its own.
- **Investigation** (clues) is sent through the board only.

### Switches
- Added: none. Reclassified as Feature (kept, false runs no CWP code for that behaviour): actuatorfixes.labels,
  incidentfixes.checklist and enemyvessel, homefixes.requests, fabhelp, craft, deconbin, stock, summary and rest,
  shipfixes.ascend and airalert, gearfixes.approach.
- Kept until 2.22.10 (Advanced tab, "暫留，2.22.10 決定"; 53, `Fixes.KeptRestore`): jobswave2, fireboard, doorboard,
  reactorowner, weldboard, helpboard, dockhulls, outsideretry, the 2.22.6.1 and 2.22.7 switches and the rest of the 24
  of 2.22.8. With one of them on and its board kind not on, vanilla does the work (2.22.9 review).
- Retired: see "Retired settings" above.

### What to watch in F3
- `[CWP 工作板] … 本回合交給原版` (red, once per kind), `[CWP 設定] 已退役的設定 …` (once per start), `[CWP 手術]`,
  `[CWP 駕駛] … 15 秒沒派到人 … → 交給原版`, `[CWP 留船]`, `[CWP 潛水裝]`.
- Round lines: 工作板 `交給原版：<kind> n 次` (only when n > 0), 手術, 留船, 潛水裝, 駕駛, and the 損管 line's
  `共用規則 n 秒、A2 封洞安全 s 秒`. The 損管舊路徑 and 派工比對 lines are gone.
- RESULT: `oldpath` is gone; new `shared sealsafety board_vanilla surgery_leases surgery_none keepaboard_cut helm_none
  retired_keys suit_held`.
- `cwp_board check` (only failures print): 舊路徑 (a) isolations said and kept off, (b) no restore switch outside the kept
  list and every kept one declared; 派工 (a) every board-solved lease came from the solve; 手術 (a)-(f); 留船 (a) the
  water budget, (b) nobody more sent out while the ship is already short; 潛水裝 (a)-(b); 設定 (a) retired keys noted,
  (b) no live settings note promises a deleted fallback.

### Known issues and approximations (→ 2.22.10)
- Approximations (ARCHITECTURE): **A-9.2** surgery's expected lives = the rules row's risk × the patient's stake;
  **A-9.3** keepaboard trims greedily by value after the solve (replaces A39); **A-9.4** the suit hold's "in time" is
  SuitRun's deadline estimate; **A-9.5** switch evidence = "on in a round with no fallback or failure". A-9.1 (Gun/Watch
  costs) waits for the Gun/Watch move.
- Cut, recorded in ROADMAP 2.22.10 with reasons: Gun and Watch solved by the board (the planner is a joint plan; no round
  on 2.22.8; `gun.none` and the 砲位 round line wait with it); the Overhaul and Quartermaster trip tables; the rod-swap
  fold and the ClaimBook deletion (reactorowner, fireboard and doorboard are kept); the crew sortie's ammo top-up during
  the sortie; live checks for armedwindow, escortgap, escortammo and stableline; reason ids for medical.xml's bed
  reasons and other modules' free-text reasons; a reactor incident kind for the reactor lines (D-8.37 second half);
  `MindContext.StateScale` and `Pending.Neutral` cleanup.
- `<ReactorFuel warden="false">` or the fuel kind off still runs `<ReactorFuel>`'s own early swap (a feature of its own,
  not the board); 2.22.10 decides whether that becomes vanilla.
- The 53 kept restore switches are decided by an owner round on a version that contains them.
- Not seen in game yet: everything above.

### For developers
- Deleted: P1/P2 (`OldPathMeter`), `WorkBoard.Shadow`, `Roster.Verdicts`, `App/BoardKinds.Legacy.cs`,
  `Fixes.LegacyRound`/`KeepInLegacy`, the three-argument `WorkBoard.Guard`, `Actuator.FellBackFor`, `FreeNeed.Legacy`,
  the helm's `PickHelmsman`, `Surgery.PickSurgeon/PickCloser`, `Patients.TreatSpec/CarrySpec/SeekCareSpec/PassedOver`,
  the retired `Fixes` fields and `Fixes.Retire` (settle), the Gunnery C0 stubs.
- New: `WorkBoard.Isolation`, `WorkBoard.Budget` (`GrantBudget`, `KindSpec.Budget`, `BoardJobs.JobBudget`),
  `SurgeryJobs(.Checks)`, `DivingGear.CarryHold`, `HelmWatch.NoGrant`, `Dispatch.SharedRules`, `Fixes.Retired.cs`,
  `Leases.FaultingProbe` (the Dev strike injection), `DevTest.OffVanillaSmoke`.
- Lint: R33/R34/R35's legacy-tag exemptions removed (only `// R36 kept <key> 2.22.10` exempts); R36 562 → 0; R23 8 → 2
  (Gunnery's Ask, cut item 1; the jobswave2 errand registry, kept); R22 396 → 384; R20 126 → 125. New hot paths in
  `tools/hotpaths.txt` (budget pass, surgery appraisals, spare hands, suit hold); R19 unchanged. The SETTINGS check and
  self-check 設定 (b) fail on a live note that promises a deleted fallback.
- REFERENCES R129-R135. Constitution v1.0.1 (Article 14's transition done; G21).

### Review fixes
- Off really means vanilla: with jobswave2, helpboard, fireboard, doorboard or weldboard on but the board kind off,
  shadowed or isolated, the old picks no longer run (BoardJobs.OldPicks, Teamwork.HelpToVanilla, FireFighting's
  vanilla refresh, the flood, fire and patrol door picks, the outside weld and foam errands); the CPR runner's own pick
  is gone.
- Surgery: an incision left open when the board or the job kind goes off mid-operation gets the radio call and one F3
  line; the patient's gate is checked before a grant (no reactor tether dropped for a refused operation); no stale
  "reactor handed to X" line; the gates are cached per second (no LINQ per bot per solve); the "nobody can operate" news
  is said once, not twice for a passenger.
- The executor's misses write one isolation line, worded as misses, not errors.
- Self-checks: 舊路徑 (b) also fails when a kept switch is no longer declared; 潛水裝 (a) uses the hold's own condition
  (no red line for a correct tank swap); 留船 (b) fails only when someone more was sent out while the ship was already
  short; new 設定 (b); 派工 (b) (R26) stays a LINT rule, not a live line.
- Settings: the retired-key note names your switched-off keys first and all of them, in the host's language; the
  backup is per version and announced; `cwp_config get/set` answer "retired"; the settings labels of strikes,
  outsideretry, coverwait, craftincrisis and surgery operate say what really happens; `<Dispatch margin>` retired.
- Words: every live `priorities.xml` note, the console help and two console replies no longer promise `cwp_board legacy`
  or a 2.20.7 fallback; README, COMPATIBILITY, TESTING, ARCHITECTURE and the bug-report template follow "off means
  vanilla".
- The rosters of the helper pick, the lender and the health scanner are recorded again (RosterSweep).

### Recheck fixes
- Fire: with fireboard on and the fire team handed to vanilla, fires are no longer all judged "nobody can get there"
  and contained after 3 s (which kept every bot off every fire); the real number of bots who could go is used. New
  self-check line in 火場.
- Wave-2 chores (refuel, recharge, extinguishers, turret ammo, the ammo keeper, sidearms, the quartermaster, husk
  cures) and combat gear: with jobswave2 on and the board's jobs off, shadowed or isolated, they send nobody (vanilla);
  their old picks run only with jobswave2 itself off and are counted in 雜務 (a).
- Weld reach: with weldboard on and the board not deciding, no foam or outside plan is made that nobody would carry
  out, and a verdict no longer keeps vanilla welders off the breach.
- CPR helper: a grant whose runner cannot get the item keeps the job on the board for another runner (that bot is kept
  off it for a while); the rescuer calls once.
- Carry in shadow is published again (the shadow journal and the patient's plan show it); new self-check 醫藥 (k).
- 留船 (b) no longer reports a fault when a sortie or water rescuer steps back aboard while the ship is short.
- Settings: the retired-keys backup name is file-safe ("unknown" when the package version is not found); a failed
  backup is said once and the retired keys stay until it can be written, so the settings save is never lost.
- Surgery: a patient left with an open incision and nobody at work on it (the surgeon down or called away, no closer)
  gets first aid and the CPR call again; the treatment is only held back while someone is operating or closing. 手術 (b)
  reports an open incision whose treatment stays held back with nobody at work.
- Fire: in the vanilla hand-off (fireboard on, the fire team not deciding) the wounded leave fires to healthy crew again.
- Weld reach: with weldboard on and the board not deciding, no "out of reach, set aside" verdict or radio line is made
  any more (it held the breach for the whole crew while vanilla welders still went); each welder's own give-up applies.
- 留船 (b): a guard back aboard after its board sortie turned into a plain escort is no longer counted as a new departure.
- Surgery: a surgeon pulled away from an open incision (fleeing a fire or flood, a fight) no longer counts as still at
  work, so the patient gets first aid and the CPR call while the incision waits for a closer.
- Dose self-checks: only the operation's own surgeon or closer is exempt; another medic treating the same patient is
  checked as usual.
- Outside rescue: when the board's jobs go off or are isolated, the rescue runs end at once (no stale "waiting" or "on
  the way" in F3 or the late-work monitor while vanilla is in charge).
- Keep aboard: a water place or sortie handed from a bot already outside to a bot still aboard now counts as a new
  departure, so `<Escort keepaboard>` holds when several bots are sent in one go.
- Keep aboard: a water place or sortie handed to a bot that is already outside is no longer counted against
  `<Escort keepaboard>` (nobody leaves the ship), so it is not dropped and does not use up the last spare hand.
- Outside rescue: when vanilla takes over, the old "waiting: X still nearby" and "failed, retrying later" lines are
  cleared from F3 and the care plan too.
- Dose self-checks: a former surgeon who now treats the patient as a medic (the operation stopped, the incision still
  open) is checked like any other medic.

## [2.22.8] - 2026-12-19

One owner per device. The fire team, every door, the reactor, the starved power loads and every breach now have one
owner that the work board grants, and only one writer touches a door or the reactor's controls. The 12-18 games also
brought combat-assistance fixes (turrets, cover, escorts, kill lines) and a medication order you can audit in F3: every
dose a bot gives is one console line, and a red line appears only when a rule was broken. D2 is still not met (no round
of 2.22.2 or later has been played), so the old damage paths P1/P2 stay behind their switches. **Players are counted but
never assigned. Your orders always win.**

**Tested: static checks only, never run in game.** A contract step (C0), six packages (K1-K6), an integration with
self-checks and round lines, and one review round on the whole, whose fixes are listed below. Every package, merge and
the integration passed the pre-commit hook's selected checks (merges: K4 8/8, K1 9/9, K2 8/8, K3 9/9, K5 10/10, K6 9/9;
wiring 11/11; the review commit lists its own). The client build was run by hand. No full check-all run (the owner's
rule), no test server, no unit tests, no play. 2.22.8 adds no Harmony patch (90 on the server, 91 on the client).

### What you notice
- **Fire team from the board** (`<BoardFixes fireboard>`, next round). Each burning room gets up to three hands (the
  second and third count half and a quarter), priced by who is in or next to the room and what the fire can still
  reach; someone who cannot leave unaided makes it a life job. A hand that is not shrinking the fire for 20 s is
  replaced. "Nobody can get to the fire in X: <reason>" is said once per incident.
- **Doors from the board** (`<BoardFixes doorboard>`, next round). Flood, fire, pressure doors, reopening after an
  incident, the door patrol, rescue openings and battle doors state what they want; one decision per door (life over
  ship, then lives, a tie closes) and one bot goes. Only one writer touches a door. A door a player moved is left alone
  for 10 s (45 s unless a life is at stake). Doors whose buttons are only on one side are one-way for the route planner.
- **The reactor has one owner** (`<BoardFixes reactorowner>`). The same bot cools it, powers it up, swaps a spent rod,
  puts it back on automatic or minds the fuel, and gives it up for a more urgent breach or fire (saying so only when it
  actually ran the controls). Your settings are kept (`Override` off), a player's order wins, and a bot ordered onto the
  reactor makes the owner step back. A switched-off spare reactor and a reactor your circuit drives are never touched.
- **Starved power loads get a response** (`<ShipFixes powerfeed>`, needs `starvedwhy`). A broken junction box on the way
  gets a repair job, an open relay is only asked about, a stopped reactor goes to its owner and a stopped fuel generator to
  refuelling; batteries under the target are charged when the reactor has power to spare. The pumps' 0/s gets a reason.
- **Every breach on the board** (`<BoardFixes weldboard>`, next round). The board picks the fastest method for each bot:
  weld from inside, weld from outside in a suit, or a foam grenade; a dry welder or 15 s without progress hands over.
- **Help jobs on the board** (`<BoardFixes helpboard>`): take-over, hand-over, clear-path, battery asks and the armed
  reinforcement sortie. Stretchers and medical supply stay on the medical path.
- **Combat assistance** (12-18 games): a contained enemy sub with no manned or firing turret no longer keeps everyone
  inside (`armedwindow`); a cover or extraction holder keeps its job 30 s (40 s while preparing) unless it goes down,
  is wounded or has no rounds (`covertenure`); an escort in the water swims into the room you are in through its breach
  (`escortgap`); an escort out of rounds drops its cheapest clutter to take ammo (`escortammo`); the second gunner is not
  re-picked every update (`gunnergrace`); a downed player hears "stable, hold on, X is coming" instead of "stable"
  (`stableline`); the crew's own sortie gets an ammo top-up for the gun it holds (`armoryammo`). A kill shot is told as a
  kill, and a death long after the hit as a bleed-out. Human enemies are counted as "N enemies (nearest X)".
- **Medication order** (12-18 games): one `[CWP 給藥]` line per dose (who, whom, limb, item, for what, skill, arrest or
  critical, life %); eight checks print a red line only when broken. With Neurotrauma, no opiate in respiratory or
  cardiac arrest, hypoxemia 30 or more (20 for Deep Sea Warfare's enriched opiates) or overdose 10 or more
  (`opiateguard`; surgery anaesthesia keeps the overdose-25 limit); life first in a crisis (`lifefirst`); the chest needle
  renewed before it wears off (`needlerenew`); deusizine only from blood loss 40 (`deusizine`); a plain bandage before a
  cast (`castbandage`); only fitting blood named as missing (`bloodfit`); "missing" only when it really is (`missingnow`);
  a sharper medication memo (`memokey`); during an arrest the better resuscitator goes and no non-life crafting starts
  (`arrestfirst`).
- **Station and dock** (12-18 games): the keep-watch bot stays the keeper while aboard and within its leash and is not
  swapped in combat or flooding (`keepwatch`); a player hurt at the station gets a medic at a bed or a stated reason
  within 30 s (`stationpatient`); the surgeon itself says "lie down, I'll operate" (`surgerycall`); docking passages no
  longer merge rooms in the chart (`dockhulls`).

### Switches (defaults; false = 2.22.7)
- `<BoardFixes fireboard="true" doorboard="true" reactorowner="true" weldboard="true" helpboard="true" dockhulls="true">`
  (fireboard, doorboard, weldboard and helpboard apply next round).
- `<ShipFixes powerfeed="true">` (needs `starvedwhy`; with it off only the battery charging works and a self-check line
  says so).
- `<CombatFixes armedwindow escortgap escortammo gunnergrace stableline armoryammo>` and `<IncidentFixes covertenure>`, all
  true.
- `<CareFixes opiateguard lifefirst needlerenew deusizine castbandage bloodfit missingnow memokey arrestfirst>` and
  `<HomeFixes keepwatch stationpatient>`, all true.
- `cwp_board legacy` turns all 25 off (and, after the review, the latched door, weld and help switches too).

### What to watch in F3
- `[CWP 火場]`, `[CWP 門]`, `[CWP 反應爐]`, `[CWP 電力]`, `[CWP 焊補]`, `[CWP 給藥]`, `[CWP 擊殺]`, `[CWP 陪同]`.
- Round lines 火場, 門, 反應爐, 電力, 給藥 (only when a dose was logged), 哨站 and 戰鬥協助 (the second-gunner picks with
  the shortest gap, cover tenure holds, early hand-backs and third holders within a minute, escort gap entries, ammo drops,
  sortie top-ups, settled closes, stable lines held).
- RESULT adds `fire_leases fire_unstaffed door_jobs door_refused door_writers2 door_src_unknown reactor_owners
  reactor_nonowner power_feed power_fixed battery_jobs welders_zeroed dose_logged dose_wrong`.
- `cwp_board check`: 火場 (a)-(c), 門 (a)-(d), 反應爐, 電力 (a)-(c), 焊補 (a)-(c), 認領 (a)-(b), 醫藥 (k)-(l), 戰鬥協助
  (a)-(b). Only failures print.

### Known issues and approximations
- Approximations (APPROX in code, listed in ARCHITECTURE): **A-8.1** the fire stake; **A-8.2** a fire hand stalls after
  20 s; **A-8.3** hand shares 1, ½, ¼; **A-8.4** a door's source within 1 s upstream (6 hops, 32 items); **A-8.5** a door
  job stalls after 15 s on site; **A-8.6** a tie closes, an intent lives 2.5 s; **A-8.7** PowerFeed's stake; **A-8.8**
  reactor headroom for charging; **A-8.9** a button's side by one hop; **A-8.10** "welders zeroed"; **A-8.K6a-e** the CPR
  chance cap, the named surgeon, the memo skip, the temporary-measure limits, "cared for at the station"; review:
  **A-8.11** a cover holder who cannot cover (wounded, off duty, no loaded gun) without re-walking its way; **A-8.12**
  every armed craft in range must be quiet; **A-8.13** "in a room" by position; **A-8.14** the 2 s crisis-cut window.
- Cut and kept on purpose: `AIObjectiveSwapRod` stays the owner's swap executor (D-8.29 cut; D-8.32); `ClaimBook` stays
  for the legacy switches and P2 until D2 is met (D-8.17; its unused `Kind` was removed); foam is not a fire method
  (D-8.34: vanilla's foam grenade puts out no fire, so the 泡沫 count on the 火場 line stays 0).
- The starved-cause gate: PowerFeed acts on 2.22.3's diagnosis, so it does nothing but charge batteries with
  `starvedwhy` off (one self-check line per round says so).
- The seal and reactor radio lines keep their own speech keys; only fire and door lines are keyed by the incident
  (D-8.37).
- The crew's own sortie top-up queues below the escort, so it runs after the escort ends; it is counted only when rounds
  were picked up (2.22.9: run it during the sortie).
- armedwindow, escortgap, escortammo and stableline have round-line counts but no live check yet (2.22.9).
- A care-plan or surgery reason that is free text from another module is said in Chinese to Chinese hosts and as a
  generic word ("needs surgery", "more urgent work") to others (2.22.9: reason ids).
- Not seen in game yet: everything above.

### For developers
- New: `FireFighting.Board*`, `AIObjectiveFireTeam`, `FireStake`, `DoorIntents*`, `DoorGate`, `DoorTouch`,
  `Doorways.Sides`/`PatrolBoard`, `AIObjectiveDoor` (replaces `AIObjectiveCloseDoor` and `AIObjectiveOpenDoor`),
  `ReactorOwner`, `ReactorFuel.Owner*`, `ReactorRules`, `AIObjectiveReactorOwner`, `PowerFeed*`, `Dispatch.PowerFeed`,
  `Dispatch.Seal`, `WeldReach.Board`, `Teamwork.HelpJobs`, `Escort.Sortie`, `RosterSweep.Counts`, `DoseLog*`,
  `SubWatch.Keep`, `HullChart.Keys`, `Boarding.Tenure`, `InjuryLog.Kill`, `Outcomes.DamageWork`,
  `DevTest.DamageWorkSmoke`.
- New delegates (App/Wiring): `HullChart.DoorSide`, `WorkBoard.QuietPosts`; BoardJobs sources `Teamwork.HelpJobs`,
  `PowerFeed.Batteries`.
- Inspect rule CWP120 (single writer; the review added relays' `IsOn` with no writer). Lint R35 (claims outside a
  legacy tag) 12 → 0; R23 9 → 8; R22 397 → 396.
- REFERENCES R100-R128 (R53 extended; R116-R121 re-cited against the official source in the review).

### Review fixes (same switches; new line ids, no new switch)
- Doors: a patrol close is no longer withdrawn as its own closer walks up; doors the battle system or recovery reopened
  are not shut again after the incident; the fire close logs the burned side, so the reopen line names the right room;
  `cwp_board legacy` mid-round also turns off the one-way door chart (and the latched weld and help switches).
- Fire: a hand pulled off by an enemy or a removed target, or outside the hull, is not recorded as "no extinguisher".
- Reactor (critical): the owner may run a reactor whose room is unsafe only because of its fire, when FireSafety allows
  a hand there, so an overheating reactor is no longer left alone; a reactor with no fuel left asks for the swap before
  the power-up, and a bot that cannot refuel is not made the owner of an empty reactor; Auto only for a running, manual,
  not circuit-driven reactor; other bots are zeroed only while the owner claims the controls (the station reactor and
  idle stretches are vanilla's again, D-8.31); a bot ordered onto the reactor makes the owner withdraw; the yield line
  only for an owner that ran the controls, with a spoken reason in the host's language; an outside weld the board takes
  back is no failure; the PowerFeed log no longer claims a hand-off the owner will not make.
- Combat: the killing hit is recorded before the death fires (no false "bled out"); a cover holder that is wounded,
  off duty or out of rounds hands over; "in the room" is the charge's position, not its lagging hull, and the gap clock
  survives a flicker; every armed craft in range must be settled to close the stay-inside window; the 緩衝擋下 count is
  once per wait; a parked helper is not named in "X is coming"; the sortie top-up counts only rounds picked up;
  live check 戰鬥協助 (a) shortest gap 10 s, (b) no third cover holder in a minute; the K5 counters are on a round line.
- Medical: surgery anaesthesia is exempt from opiateguard's hypoxemia and arrest bars (only overdose 25), with the bar
  named in the refusal; dose check (2) flags only a dose given after the life-first cut actually happened; a
  ventilated respiratory arrest no longer stops medical crafting or flags check (8), and (8) skips an arrest already being
  treated or on another sub; the worn-needle warning only for a needle that was in; blood check (6) and the missing list
  follow `<Medical safeblood>`; the keep-watch line only when the previous keeper could still hold.
- Words: fire and station reasons and the surgeon's call are localized; the escort's enemy count stays one language;
  the dose line prints only when a dose was logged and the station counts have their own 哨站 line; the dock-ID clash is a
  Detail line when dockhulls handles it; the armoryammo and opiateguard settings say what they really do; powerfeed and
  starvedwhy name their dependency; the 電力 and 損管 domain cells describe 2.22.8.
- Housekeeping: dead foam code and the unused `fire.team.foam` line removed; the de-identified 12-18 name; Derived-from
  headers on the two files that transcribe vanilla; the tool docs (A4, A8, CWP120, R35) match the rules.
- Recheck: a water cover holder still fetching the gun aboard keeps its preparing tenure; a correct cover hand-over (the
  holder down, wounded, off duty, out of rounds or ordered away) and a grant that could not be sent are not counted as
  churn; the reactor owner enters a burning room only for a reactor in trouble (cool or power up), not for the Auto chore;
  a warden only watching the fuel no longer zeroes the others' operate; PowerFeed reports a broken or fuelless reactor
  instead of handing it to the owner; a door moved by an unknown source (a delayed circuit) gets the player-touch rule;
  the fire team shares the extinguishers by need (every burning room its first hand, a trapped person's room first)
  instead of by hull order; dose checks: no (5) for the suture of an aborted wash, no (1) when the surgical need went
  away, no (2) for a probe or a blood test, blood draw or husk dose, the worn-needle warning no longer lost to the held
  level's flicker, and (8) keeps one clock per patient in arrest.
- Recheck 3: a reactor owner offer nobody holds yet no longer stops every bot from running the reactor (only a held
  owner claims the controls), and a bot escaping a fire or a surgeon at work can still be the owner when nobody else
  can, as 2.22.7's spare hand; the 反應爐 line counts the seconds an offer stood with no owner (有工作沒主人). A grenade or
  explosive-round kill is a kill, not "wounded … died of wounds"; the escort's gap-entry count no longer counts a later
  entry through an airlock after the swim was given up; dose check (1) is not dropped when a shock row or an expired scan
  hides a surgical need that is still there.

## [2.22.7] - 2026-12-18

Logistics wave 2. One stock ledger keeps one target table for the whole voyage, at sea and in port: diving suits, oxygen
tanks, welding fuel, extinguishers, fuel rods, battery charge, turret rounds, medicine and storage room. A shortage
becomes board work (move, refill, recycle, craft, salvage) or, when nothing aboard can close it, one "buy this" advice at
the next store. The rates are learned per campaign in a host-side file. The remaining logistics chores (storage moves,
sweeping, tidying, empties, refuel, recharge, upkeep, carry-back, fabricator clearing, lending, turret ammo, sidearms,
quartermaster, combat gear, husk cure) are board jobs that one executor runs, and a CWP trip no longer silently replaces
another job's trip. Wrecks and ruins the crew has been inside can be salvaged (off by default), and never from outposts,
friendly or neutral property or a player's body. The Home & Harbor names left the home code (R26 = 0). D2 is still not
met (no round of 2.22.2 or later has been played), so the old damage paths P1/P2 stay behind their switches. **Players
are counted but never assigned. Your orders always win.**

**2.22.7 includes the 2.22.6.1 hotfix** (all its fixes and its 15 switches; see [2.22.6.1] below) and the fixes from
the 12-18 rounds (FIXPLAN-1218 section 2): storage, canisters and the outpost, full-width chat on the dedicated server,
origins kept across a docked round change and the executor's harbor and table-prep words, with 12 new switches (see the
three "From the 12-18 rounds" sections).

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (the line names the 2.22.7 switches too).

**Tested: static checks only, never run in game.** A contract step (C0), four packages built in parallel, an integration
and one review round on the whole (see "Review fixes"). Checks were the pre-commit hook's selected checks per commit
(XML, A4/A8 greps, lint with its ratchets, the settings keys and labels, the server build, the structure and binding
checks, the patch check, the machine checker where Domain changed) and a range run over the version; the client build
was run by hand. No full check-all run (the owner's rule: only after a game or LuaCs update), no build against the
installed game, no HarmonyX check, no play. 2.22.7 adds no patch; with the 2.22.6.1 hotfix merged in there are 90 on the server and 91 on the client.

### What you notice
- **One stock ledger, at sea and in port** (`<StockFixes ledger>`). Targets follow D5: diving suits = crew + 1, two oxygen
  tanks per suit, two full welding fuel tanks, the extinguisher and fuel-rod minimums; in port the target is topped up by
  the voyage ahead (this crew's rate × the usual trip length). A gap goes to the first remedy that is possible now: move a
  loose unit to its shelf, refill or recycle an empty, craft (`<HomeFixes craft>` now covers crafting at sea too, calm
  only, never eating a life-critical reserve, and only when the plan can actually be made), salvage, or advise buying. Battery charge and blood are reported only.
  Medicine is counted; the medic keeps crafting it, and only what nothing aboard can make is advised.
- **A purchase list** (`<StockFixes advisebuy>`). Docked at a location with a store (not our own station), once per stay,
  30 s after docking, a bot says what is still short and, when the store's price is readable, the total:
  "We're short of diving suit ×1, oxygen tank ×4. They sell them here (about 1200 mk), want to buy some?". CWP never buys
  or sells. Storage room, battery charge, blood and turret rounds are never on the list.
- **Consumption learned per campaign** (`<StockFixes persist>`). The host keeps `consumption.xml` and `trips.jsonl` in
  `ModConfigs/CrewWorkPriorities/campaigns/<save>_<seed hash>/` (never in the save, never on a client). Rounds shorter
  than 0.1 h at sea teach nothing. A file that cannot be read is never overwritten that round (the history is kept); the
  write goes through a temporary file. `triphours` (default 1 h) is the assumed trip before there is a record; `keeptrips`
  (200) caps the trip file.
- **Storage room** (`<StockFixes storage>`). Each zone's free slots are counted every 30 s. Under 10 % free the zone is full
  and stays full until 15 % is free again (no flapping line). At home, surplus moves to the outpost; items waiting for the
  deconstructor go there; sellable surplus goes to a cabinet you name with **`cwp_storage sale <id>`** (`cwp_storage sale
  off <id>` to undo). Only sellable items above the ledger's target (or loose salvage), not a player's, and never medicine,
  weapons, ammunition or explosives are moved. When nothing aboard can make room, a bot says once per zone per hour "The
  lockers in the cargo hold are full. Should we sell or scrap the extras?".
- **Wave-2 chores on the work board** (`<BoardFixes jobswave2>`, applies next round). Who does storage moves, sweeping,
  tidying, empties, refuel, recharge, upkeep (restock, round, overhaul), carry-back, fabricator clearing, lending, turret
  ammo, the ammo keeper, sidearms, the quartermaster, combat gear and husk cures is decided by the board (at most 8 live
  jobs per source). A failed chore backs off through the board's failure memory. Off: each feature picks its own bot as
  in 2.22.6, and the bot is registered as busy as before.
- **One executor.** A CWP trip that does not outrank a live CWP objective of the same type (vanilla keeps one objective per
  type) is refused instead of silently replacing it. When the board takes a job away, the bot is not blamed: no morale
  or confidence loss for an interruption.
- **Wreck and ruin salvage** (`<IncidentFixes salvagewrecks>`, **off by default**, on in the 全自主 preset). Only a wreck or
  ruin a crew member has stood in this round, whose core is dead and whose guardians are gone, with no hostile seen for
  30 s, and only while our sub is still or docked to it. Never outpost, friendly or neutral property, never a player's or
  crew body, never an item a player held in the last 60 s. A suited bot swims over, carries a heavy suit in both hands,
  brings a bundle that fits its pockets and stows it at home; it needs half a tank to set out and turns home below 30 %.
  A hostile stops the site at once (`salvage.stop`); a carrier stopped halfway still has what it carried put down aboard
  and counted. Items that close a ledger gap (oxygen tanks, welding fuel, extinguishers) are worth taking too.
- **The 2.22.2 enemy-vessel salvage now starts** (its trips were never registered and stayed below Idle).
- **Lending:** a loan no busy crewmate answers within 30 s falls back to asking the player who carries one, as in 2.22.6.
- **Outside rescue:** a rescue nobody could go out for gives up with "nobody can get out there", once while the same block
  lasts; a guard knocked down near the patient now holds that patient's run even with other cover out; a rescuer
  vanilla's combat reaction took off the job counts as stopped by the hostile. **`<CareFixes outsideretry>` is on by
  default from 2.22.7** (see Known issues).
- **Medical carry-ins:** triage signs, surgery's bleeding test and the blood bank read the adapters' affliction aliases;
  surgery, table prep and vitals run under any body mod that declares the capability (no change under Neurotrauma).

### Switches (defaults; false = 2.22.6)
- `<StockFixes ledger="true" persist="true" advisebuy="true" storage="true" triphours="1" keeptrips="200">`.
  `advisebuy` needs `ledger`; `persist` changes take effect next round.
- `<BoardFixes jobswave2="true">` (next round).
- `<IncidentFixes salvagewrecks="false">` (with `salvagehands`, `salvagetime`, `salvageminprice` of 2.22.2).
- `<HomeFixes craft>` keeps its default and now also governs the ledger's crafts at sea (D-7.4).
- `<CareFixes outsideretry="true">` (was false in 2.22.6; false = the 2.22.5 wait, give-up and retry).
- From the 12-18 rounds: `<StockFixes noplace="true" mainrepick="true" emptybin="true" shelfswap="true" cellsuse="true">`,
  `<HomeFixes cleanupcrates="true" stationcap="true" stationspares="true" stationfuel="true" stationadvice="true">`
  (false = 2.22.7 before these rounds).
- `<HomeFixes widthfold="true" endtags="true">` (from the 12-18 rounds; both apply at once).
- `cwp_board legacy` turns all of them off (and `persist` too: a legacy round never changes the rates).

### What to watch in F3
- `[CWP 庫存]` a gap and its remedy or why nothing is possible; `[CWP 採購]` the purchase list (once per stay);
  `[CWP 收納] <zone>（<place>）滿了（剩 n%）→ …` and `… 有空位了` on change only, plus a 10-minute digest;
  `[CWP 拾回]` site, bundle, stop and back lines; `[CWP 執行器]` a refused trip.
- Round lines: 庫存 (`缺口 N（工作 a、建議購買 b、沒辦法 c）｜本趟用掉…｜補回…`), 雜務 (`工作 N（…）｜結束…；被同類取代 0`),
  收納 (`…滿了的區 f、待售 p；[CWP 收納] 行數 L`), 拾回 (`地點 n…帶回 k 件…；因敵人中止 h；預算用完 t`); the cwp_board
  overview prints the executor's refusals, silent replacements and placing failures.
- RESULT adds `stock_gaps stock_jobs stock_advise stock_none stock_rows_known persist_ok stock_turret_rows chores_jobs
  chores_capped exec_refused exec_replaced exec_placefail storage_full storage_lines salvage_sites salvage_items
  salvage_aborts`.
- `cwp_board check`: 物流 (a)-(e), 執行器 (a)-(c), 雜務 (a)-(b), 拾回 (a)-(d); each prints only when something is wrong.
  `exec_replaced` and 執行器 (b) must be 0.

### Known issues and approximations
- Approximations (APPROX in code, listed in ARCHITECTURE): **A-7.1** used units per round and the α 0.3 smoothing;
  **A-7.2** reorder point and port top-up from the rate and the trip length; **A-7.3** our own stock is known; **A-7.4**
  default rates; **A-7.5** a converted chore's points are its old band; **A-7.6** a site is known once the crew stood in
  it; **A-7.7** a ruin is dead with no known guardian; **A-7.8** a bundle by `HowManyCanBePut`, weight ignored, a heavy suit
  in hands; **A-7.9** battery target 50 %; **A-7.10** a zone is full under 10 % free slots (15 % to be free again);
  **A-7.11** a player's body is one a client controlled this round; **A-7.12** the store offer is the cheapest store with
  stock; **A-7.13** reserve lives per missing unit; review: **A-7.14** a gap's lives are spent once per offer round
  (matching items share the row's missing units); **A-7.15** the sale pile takes one surplus, sellable item at a time,
  never medicine, weapons, ammunition or explosives; **A-7.16** "the medic can make it" is a known recipe
  with its materials aboard; **A-7.17** the salvage tank floor (50 % to leave, 30 % to turn home).
- **`<CareFixes outsideretry>` is on by default from 2.22.7 (decision G15, after G12).** The outside-rescue review found
  3 issues (one important: a guard knocked down beside the patient did not hold that patient's run; two minor), all fixed
  in the 2.22.7 settle, and recheck rounds 2-5 found none, so the run machine that shipped off in 2.22.6 is on by default.
  Set `outsideretry="false"` for the 2.22.5 wait, give-up and retry.
- Not done this version, recorded in the roadmap:
  - each wave-2 feature's private trip table stays beside the board lease (D-7.2 asked to delete them; about 1,200 lines,
    2.22.9);
  - most per-item back-offs (refuel's bad spares, turret ammo retries, sidearm marks, empties' scrap holds, upkeep skips)
    keep their own dictionaries instead of `FailMemory` causes (W5, 2.22.8);
  - the armory hand-out and the husk dose still use the legacy free test (W4, 2.22.8);
  - the I6 monitor in RESULT reads docked rows only; at sea the gaps are watched by 物流 (b) (2.22.8);
  - the ledger's 5 s recount still uses the 2.22.6 count with LINQ (not a per-second path; 2.22.10);
  - an Announce row prints an F3 line instead of posting a board dead letter (I1 lists it only on the console; 2.22.8);
  - a salvage carrier stopped by a hostile is not sent back to finish the stow; what it held is put down in a dry room of
    ours and counted (2.22.8: a return-only haul); a low tank is not swapped before leaving, the bot is just not sent.
- Not seen in game yet: the ledger's remedies at sea, the purchase list at a real store, the D8 files over a campaign,
  the sale pile, the wave-2 caps with 15 bots, wreck and ruin salvage with monsters about.
- Deviations from the spec, kept on purpose:
  - storage rows end with Announce, not Advise (room cannot be bought);
  - the D8 key uses the save path before the load path (the load path can name a backup save);
  - the ledger's moves carry one unit each (the spec allows 2);
  - the salvage hostile scan is the server's truth, stricter than A29 (an unseen monster also stops a site);
  - combat gear jobs sit in the Rest layer at their old priority band (the spec said Ship in Alert);
  - the Home & Harbor facts are declared even in a legacy round (2.22.6 recognised the same pens, machines and pests).

### For developers
- New: `Logistics/Stock` (`StockLedger` and its partials, `PurchaseList`, `ConsumptionFile`, `TripLedger`),
  `StockTargets.Sea`, `Storage.Room`/`Storage.Board` (rows, sale pile), `BoardJobs` wave 2 (`Legacy`, `Chores`, `SelfCheck`,
  `LegacyClaim`), `Executor.Trips` with `TripGuard` (Work/Scheduling/Managed moved into Board/Execution), `AIObjectiveSwap`
  (replaces `AIObjectiveSwapCharge`), `SalvageSites`, `WreckSalvage.Bundles/Sites/Aftercare`, `Haul.ForSalvage`,
  `HomeFacts` and the Home & Harbor adapter, `Compat.StoreOffer`, `Triage.Aliases`.
- Deleted: `Work/Loadout/ItemIndex.cs`, the `Managed*` types (renamed), `ItemScan.CopyInto`.
- New delegates (App/Wiring): `Executor.Trips.Forget`, `Executor.Trips.DamageActive`, `BoardJobs.LegacyClaim`.
- Ratchets (lowered only): R20 126, R22 397, R23 9, R26 0, R29 169, R34 0 (new: untagged logistics owner picks).
- `inspect.ps1 compare`, server build: C0 → K2 535, K2 → K1 353, K1 → K4 420, K4 → K3 233 differences.
- REFERENCES R80-R99 (R78 extended).
- Commit history notes (not rewritten): the four package commits and C0 have subjects over 72 characters, the package
  commits have no Checked/Not checked block, and C0 is typed `refactor` although it adds switches and labels.

### Review fixes (same switches; one new line id set, no new switch)
- Stock ledger: the sale-pile remedy names a surplus item (ledger-1, spec-2, experience-2); storage, battery, blood and
  turret rows never reach the purchase list and storage ends at Announce (ledger-2, experience-1); materials are counted
  by their own prefab only (ledger-3); a kept, player-placed or queued empty is not counted as spent (ledger-4); one read
  error never lets the save overwrite the history, writes are atomic (ledger-6); a gap's lives are spent once per offer
  round (ledger-7, A-7.14); welding fuel counts at 50 % and extinguishers above the recycle line (ledger-8); medicine the
  medic can make is not advised (ledger-9, experience-7); docked crafts need the plan to be possible (ledger-10); a craft
  started since the last count is subtracted (ledger-11); the station's share is measured against the ledger's top-up
  (ledger-13); material targets have Move, Craft and Advise (ledger-14).
- Jobs: every trip add checks the refusal and the actuator never re-adds a refused objective (jobs-1); an interruption
  by the board is not the bot giving up (jobs-2); the legacy path registers the busy bot again (jobs-3, experience-4); a
  ledger move skips an item a sweep is going for and the other way round (jobs-4); an admitted job no bot takes for 30 s rests
  60 s so later items get the slot, and `Capped` counts distinct keys (jobs-5); a swap never takes a unit a player just put down (jobs-6); the full
  tidy's want survives the light scan (jobs-7); combat gear jobs are built once per record (jobs-8); the legacy adapter
  has no back-off gate (jobs-12); the silent-replace count sees a dropped table trip (jobs-10); no per-appraisal closure
  in lending and no per-second box in the sale search (jobs-14).
- Salvage: a tank floor before leaving and a turn-home line (salvage-1, A-7.17); the swim is appraised suited
  (salvage-2); ledger-gap items are eligible (salvage-3); a heavy suit fits the hands (salvage-4); an item a player touched
  leaves the queue (salvage-5); the ownership self-check ignores items players picked up or lying in water (salvage-6); a
  stopped carrier's load is put down and counted (salvage-7); role words and site names are localised (salvage-8); no
  site scan with no free hands (salvage-9).
- Outside rescue: a guard downed near the patient holds the run (rescue-1); combat preemption records the spot (rescue-2);
  a stint with no grant gives up as "nobody" once (rescue-3).
- Lines and console: purchase list in the players' language (experience-3); `storage.full` and `stock.refill` are spoken
  (experience-8, spec-3); storage full/free hysteresis (experience-9); the lending fallback (experience-10); short hops do
  not shorten the trip length (experience-11); the placing-failure check scales to the round's length and prints "—"
  before a first round (experience-12); the 全自主 preset's text names wreck salvage (experience-6).

### Second recheck (same switches; one new line id, no new switch)
- **Feature time-outs count again.** A chore that the actuator stops because the feature's own time-out or abort ran out
  (for example an empty tank that stays out of reach), or because it stalled, is no longer recorded as "taken back by the
  board". The feature's back-off applies again, so the same unreachable item is not re-offered every minute. A combat
  gear change-back that keeps stalling reaches its three-strike hand-over again (r2a-1).
- **Sidearms:** when a fetch or hand-over is interrupted by more urgent work, a player's order or the board, the weapon is
  no longer marked "route blocked" and skipped for 5 minutes (r2b-1).
- **Life and ship chores are never capped.** A critical refuel, a husk cure, a fire-room extinguisher or a quartermaster
  hand-over always gets onto the board, even while 48 routine chores are live. A refill that closes a life-critical gap
  never rests behind routine empties (r2b-2, r2a-3).
- **Salvage:** a bot that put on a suit with a half-empty tank and stopped aboard no longer counts as a finished salvage
  run. It ends as taken back, and that bot is not sent again until its tank is refilled (r2a-2). Items without a role that
  close a ledger gap (oxygen tanks, welding fuel, extinguishers) are counted as "other items" in the site's tally and in
  the `salvage.back` line (new line id `salvage.role.other`, three languages) (r2a-7). The salvage jobs are built once per
  item and reused every second (r2b-3).
- **Welding fuel:** partly used tanks (above the recycle line and under half) count by the fuel they hold. Every 50 %
  together counts as one usable tank, so four tanks at 30 % no longer send the crew to craft or buy new ones (r2a-6,
  A-7.18).
- **jobswave2 off:** the upkeep round's lapse closes the round as in 2.22.6, and a legacy claim's lapse is recorded as the
  owner's time-out, not as a hand-over (r2a-5).
- **Self-check 執行器 (c):** the last round's length is taken when the round ends, so lobby and campaign-map time no longer
  inflate it (r2a-4).

### Third recheck (same switches; no new line, no new switch)
- **Called away is not a failure.** A chore stopped because peace ended, the ship is leaving, the site turned hostile or
  the bot was recalled is recorded as taken back again, with no mood or confidence penalty. Only a feature's own time
  limit, run out while the bot was working at it, counts as a failure (r3a-2). With `<HandoverFixes endcause="false">`,
  a chore the board took away for something more urgent is again an interruption and the item is not backed off (r3a-1).
- **Ledger gaps rotate.** Empties that close a ledger gap give their slot up after 30 s untaken when other empties of
  that gap wait, so pinned or unreachable ones no longer block the rest (r3a-3).
- **Salvage:** a bot that stopped aboard because its suit's tank was low is kept off that site for 2 minutes, instead
  of being sent again at once (r3a-4).
- **Husk cure:** the crafting job is offered only when there is something to do (a finished cure to collect, or fewer
  cures aboard than wanted), and not to a medic busy with more urgent work, so the medic is no longer pulled off and
  sent back every second (r3b-1).
- **Fabricator clearing:** a player's fresh output that bots may not take yet is not offered, so no bot is pulled off
  its work and released at once every second (r3b-2).

### Fourth recheck (same switches; no new line, no new switch)
- **Sale pile:** what lies in a sale pile no longer counts as stock, and sale moves under way come off the surplus, so the
  crew piles no more of a kind than the ledger has above its target (an O2 tank surplus of 1 sends 1 tank, not 3) (r4b-1).
  The station's own O2 tanks and reactor fuel are never piled from a station cabinet (r4b-2). A sale pile on the sub and
  one at the station each serve the full zones of their own place; `cwp_storage sale` lists both (r4b-3).
- **Salvage:** the 2-minute air rest now covers the whole site, not only the bundle whose run stopped, so the bot is not
  given the site's other bundle with the same half-empty tank (r4a-1).
- **Ledger gaps rotate (fixed):** a key that gave its slot up rests the full minute; it no longer comes back every other
  second when the cap happens to be free (r4a-2).
- **Time limits:** fabricator clearing (90 s) and the station restock carry (180 s) running out while the bot works at
  them count as timed out, as the other chores do, not as called away (r4a-3).

### Fifth recheck (same switches; no new line, no new switch)
- **Sale pile:** the station's spare reactor fuel rods are really kept now (the fourth recheck missed them) (r5a-1).
  The surplus counts every kind of a row together, so one extra suit no longer lets a diving suit, a combat suit and a
  modded suit all go (r5a-3). A station cabinet's items go only when the station has more than it keeps for the sub, and
  the sub is not short of them (r5a-2). A sale that just finished is no longer counted twice, so the sale pile is not
  dropped for one count (r5a-4).
- **`cwp_board legacy`:** the round no longer refuses a CWP trip because another one of its type runs; trips are added as
  in 2.22.6 (r5b-1).
- **Consumption history:** turning `<StockFixes persist>` on mid-round takes effect the next round, so the round end can no
  longer replace the campaign's history with that one round (r5b-2).

### From the 12-18 rounds (canisters and harbor)
New switches, all default true; false = 2.22.7 before these rounds; all off in `cwp_board legacy`.
- **Empties bin takes tanks** (`<StockFixes emptybin>`): the empties bin must be able to hold an empty oxygen tank. A
  crate shelf that only takes crates was chosen in the 12-18 rounds and every empty tank then had nowhere to go. F3:
  `[CWP 回收] 空罐箱 … 放不進氧氣瓶這類小東西（只收貨箱），改選別的櫃子`. Self-check `空罐箱：收得下 …`.
- **Swap on a full refill shelf** (`<StockFixes shelfswap>`): when every refill shelf is full of refilled units, a bot
  takes the empty to the nearest shelf, swaps it for a full one and puts the full one away in one trip. Each refiller kind
  keeps one slot free, and gathering never fills a shelf's last slot. F3: `… 換上 …，充好的 … 拿去 …（架子滿了，一趟換位）`.
- **Single-use cells used to the end** (`<StockFixes cellsuse>`): single-use oxygen sources (no `refillableoxygensource`
  tag) are not swapped for a top-up before leaving. A swapped-out partial is combined into a matching partial at the same
  place (vanilla combine, recorded in `cwp_items`). F3: `換下的 … 併進 … 裡的同一種（現在 …%）`.
- **Sale pile only takes what sells** (`<StockFixes storage>`, no new switch): only items the vanilla store buys
  (sellable, not marked unsellable, 90% or more unless sellable when broken), and never into a container tagged
  `dontsellitems`. Refillable oxygen tanks never go there. The docked "your call" summary gains a storage line: free
  slots on the sub and at the outpost, the most-held item, kinds with no home, and the full areas' remedy.
- **No carries into cleanup crates** (`<HomeFixes cleanupcrates>`): station carries and the last-resort crate tier skip
  crates that vanilla "clean up items" empties (`allowcleanup`). Vanilla cleanup no longer takes items whose home is such
  a crate. Self-check `哨站搬運：不搬進原版會清空的貨箱`.
- **Station surplus cap** (`<HomeFixes stationcap>`): sub surplus stops going to the outpost once the outpost holds the
  sub's keep plus its own target. F3: `[CWP 哨站] 多的 … 不再搬去哨站：哨站已經有 N 個（上限 M…）`.
- **Station partial tanks kept** (`<HomeFixes stationspares>`): at an outpost with no refill shelf, tanks swapped out at
  40% or more stay in an outpost cabinet (up to `<Home reserveoxygen>` of them) and are used first once a machine is
  15% below them, instead of being sent to recycling (the 12-18 rounds sent
  57%-94% tanks to recycling). The departure top-up only has to last until the first swap after arrival. F3:
  `換下的 …（…%）放進 …，留在這裡當備品（這裡沒有會充的架子）`.
- **Outpost fuel machines fed from the sub** (`<HomeFixes stationfuel>`): an outpost alcohol generator that is empty with
  no outpost spare gets fuel from what the sub holds above its keep, and that fuel then belongs to the outpost. F3:
  `（船上多的，轉給哨站）`.
- **Outpost canister advice** (`<HomeFixes stationadvice>`): the docked "your call" summary names outpost refill shelves to
  link to an oxygen generator or intake, empty outpost fuel and oxygenite tanks (they stay; move them aboard to recycle),
  used-up single-use cells (put them in the decon box) and refillable tanks far over the outpost target. Advice only:
  outpost items are not taken for recycling.
- Not changed: cross-shelf refills already wait for a really free slot; carrying a batch of empties is left for later
  (a trip carries one item, and the full shelves were the real cause).

### From the 12-18 rounds (storage)
Storage (FIXPLAN-1218 S7-1, S7-4, S7-5, S7-6, S7-12). Two new switches, `<StockFixes noplace mainrepick>` (on; false =
2.22.7 before these fixes; `cwp_board legacy` turns both off); the rest sits inside `<StockFixes storage>`. Offline checks
only (the pre-commit hook); not played.
- **One "nowhere to put it" for the whole crew (`noplace`):** when a kind of item has nowhere to go at the sub or the
  station for a reason that is the place's (all cabinets that take it are full, none takes it, no cabinet, fire or
  radiation), the crew remembers it once. Tidying, the floor sweep and vanilla's cleanup (no more walking to the same item
  again and again) skip it until something of that kind is put into a cabinet there, a cabinet that takes the kind has
  room for it again (counted every 30 s, so a take is seen; the cabinets there change in number), or the entry runs out
  (full 10 min, none takes it 20 min, fire 1 min). A locked cabinet or no way there stays the asking bot's own wait. In round 1 of 12-18 there were 374
  "沒有地方收" lines; vanilla's cleanup asked 277 of them.
- **The cause is named:** the reason says full, locked, none takes it, unreachable or fire, not all of them at once; the
  round's 收納 line counts them (`沒地方放 滿 N、標籤不收 N…`, and the memory's own counts).
- **Far is not lost (`noplace`):** a tidying, floor-sweep or reshelving trip that stopped far from its cabinet marks the
  cabinet unreachable for that bot only when the bot got no closer than when it set off.
- **Main cabinets move (`mainrepick`):** a main cabinet full for 5 minutes, or main for more kinds than its size allows
  (one kind per 4 slots), hands one kind to a cabinet of the same zone that takes it and has far more free slots (at least
  3, and twice the old one's plus 2); never a main cabinet you set with `cwp_storage home`. A new main cabinet is chosen
  by free slots, not size. At the 12-18 station a 6-slot supplies cabinet held 7 kinds with 0 free next to an empty
  medicine cabinet. A full main hands its kind only to a cabinet that holds all of the kind's stacks there with a slot
  to spare, never back to one it left this round, and once per 30 minutes per kind; a refill shelf or cold box main is
  never "full", and fire or radiation at the main pauses its clock.
- **Storage room counts what is usable (`storage`):** refill shelves and docks, cold boxes, NonInteractable, ID-locked,
  burning or irradiated cabinets are no room. The "full" line says how many slots to free (not a percentage), how much
  more fits on the stacks already there, and the biggest hoard. The sale pile takes the lowest tier first (loot and
  clothes, materials, work items, then a life-saving kind's surplus) and only items at 90 % condition or more. Parking at
  the station's free slots and a designated overflow cabinet wait for the owner's decision (D6).
- **Quieter (`storage`):** "沒有櫃子放得下這種東西" and the other "nowhere" lines of tidying and the floor sweep print
  once per kind and round (the Crate Transport Mule printed 24 times); turret ammo is labelled 砲彈, not 手持彈藥.
- **Self-checks:** 物流 has "收納：沒地方放的記憶和現在的搜尋一致" (the memory against a fresh search). 戰備換裝（歸處）
  counts only items that protect (a uniform or a bandit outfit is no armour) and lists full cabinets as a note, not a
  failure.
- F3: `[CWP 地板] 沒有地方收 X（船上能放它的櫃子都滿了）→ 大家先不收這種東西，直到有地方放` (once per kind),
  `[CWP 收納] 主櫃換了：…`, `[CWP 收納] 醫療區（船上）滿了（可用空格 1/40，還差 3 格；…）`, and in the journal
  `[CWP 收納] 記住：…` / `忘掉：…`.

### From the 12-18 rounds (chat, origins, executor words)
- **Full-width chat commands on the dedicated server (`<HomeFixes widthfold>`, new, default true):** the chat grammar
  turns full-width letters, digits and punctuation (U+FF01-U+FF5E) and the ideographic space into ASCII itself. The
  dedicated server runs with invariant globalization, where the NFKC normalisation it relied on changes nothing, so
  「！bring steel x3」, 「Brady；拿 鋼」 and 「５」 were not read (the self-check "P2 聊天指令文法" failed in every 12-18 round).
  The self-check now also tries 「！拿 鋼 ５」 and 「Brady；拿 鋼」 and names each failing case with what it read.
  false = 2.22.6 (NFKC only) (S7-13).
- **Origins kept across a docked round change (`<HomeFixes endtags>`, new, default true):** a round that ends while still
  docked at our station writes the saved origin tags (`cwporigin_*`, with `<Empties origintags>`) as the undock does;
  what a crew member carries counts as aboard. In 12-18 a station Gel Pack in a bot's pocket lost its record when the
  round changed in port and was then stowed in a sub cabinet. F3: `[CWP 回收] 回合結束時還停靠在 …`; live check
  "endtags 停靠中結束回合：放錯邊的東西都帶著原處記號". false = 2.22.6 (tags only at the undock) (analysis-b cold-3).
- **Executor words (with `<BoardFixes jobswave2>`):** harbor carries, the station restock and the stock targets' draw
  from the station show as `母港搬運(…)` and the operating table's prep as `手術台整備(…)` in F3, not `整理彈藥(…)`. They
  stay ammo-stock trips for damage control's deferral (S7-11).
- **Not done here:** the power-2 note (a stopped power source handed to refuelling or the reactor's keeper) stays in
  2.22.8; it is a new dispatch, not a small fix.

### Review of the 12-18 fold-in (same switches; no new line, no new switch)
- **"Nowhere" memory lasts (`noplace`):** a "full" entry is forgotten when a cabinet that takes the kind (or a crate
  already holding it, the last overflow) has room again or the place's cabinets change, not whenever anything is taken
  anywhere there (most entries ended at the next 30 s count). A mix of a cabinet in fire and one this bot can't use is no longer written for the whole crew as "fire". With
  `noplace` off, the round's 收納 line no longer shows the "沒地方放" counts and no cause is looked up.
- **Main cabinets settle (`mainrepick`):** see the storage section above; a kind larger than any cabinet (94 oxygen tanks
  in the airlock cabinets) no longer moves its main every few minutes with a gathering wave each time.
- **Outpost partial tanks (`stationspares`):** a kept partial tank no longer counts toward the outpost's oxygen reserve,
  the sub's keep or the arrival report, so full tanks are still carried over. A kept one is used once it is 15 % above
  what is in (a 45 % tank for a machine at 30 %; was 25 %), and the outpost keeps at most `<Home reserveoxygen>` of them:
  the rest go to recycling as before instead of piling up in the outpost cabinets.
- **Shelf swap (`shelfswap`):** an empty diving-suit locker slot no longer counts as a free tank shelf slot.
- **Single-use cells (`cellsuse`):** a used cell is never combined into one in a cleanup crate or across the
  sub/outpost ownership line.
- **Outpost fuel from the sub (`stationfuel`):** the sub keeps its stock-ledger top-up too, as the spares carry does.
- **Full-width names (`widthfold`):** item, alias and bot names are folded the same way as the chat line, so
  「！拿 手槍（消音）」 matches again on the dedicated server.
- **Outside rescue (`outsideretry`):** "nobody can go" is said again after the patient got up, after any other give-up
  and after the machine was off (rule R3).
- **Surgery (`surgerycall`):** the player surgery call and the arrival line check the surgery capability as 2.22.7 does
  elsewhere (no change with Neurotrauma).
- Words: the `cwp_board legacy` line uses each switch's own name; the Simplified Chinese guard line says 米.

## [2.22.6.1] - 2026-12-18

Hotfix from the three 12-18 games (an enemy sub, Dugong_NPC, then two stays at our Milda outpost). Player surgery never
ran: 15 「躺上去，我來開刀」 and not one operation. Table prep carried the ship's only surgery kit, which a player had
placed, to the outpost floor. The boarding cover never reached the player on the enemy sub. A welder under the player's
pulse laser held the gun as 「在砲口前 0 公尺」. Station carries failed at every hand-over. Every behaviour change has its own
switch (false = 2.22.6), all on by default, and **`cwp_board legacy` still puts the whole round back to 2.20.7** (the line
names the 15 new switches too). **Players are counted but never assigned. Your orders always win.**

**Tested: static checks only.** Nothing in 2.22.6.1 has run in the game or on a test server; it was reasoned from the
12-18 server and CWP logs, the four saves and the decompiled vanilla code. Three packages built in parallel and merged;
every commit passed the pre-commit hook (staged): XML, the A4 and A8 greps, lint on the changed files (ratchets not up),
the settings keys and labels (761 keys in three languages, no orphans), the machine checker, the server build against
game 1.15.40.0 and LuaCs 1.0.125, inspect, the binding check (276 types, 1474 members, none missing) and the patches (90
on the server, all found). The release gate (`--range v2.22.6..HEAD`) also built the game client (309 types, 1567
members, none missing; 91 patches found) and linted the whole source (no findings). `check-all.ps1` was not run.

### What you notice
- **Player surgery actually runs** (`<CareFixes playergates>`). Three older gates rejected every player before the 2.21.2
  player rule was reached. Now a player lying on a treatment bed or the operating table, or down at home, reaches the
  surgery step. A downed player is never moved: he is operated on where he lies once deep enough unconscious (0.5),
  no longer stuck at 「先送到病床旁」. Why a player is not operated on goes to the console at most once a minute:
  `[CWP 手術] <you> 不開刀：<why>` (for example 「在病床旁，但還沒有 safesurgery」 or 「醫療技能不夠」). A reason held back by
  the minute is written once the minute is up, and a reason that changed only in a number (the in-place 「昏迷夠深（0.3，
  要 0.5）」) is not written again.
- **「躺上去，我來開刀」 only when it can happen** (`<CareFixes surgerycall>`). Not in combat, not at 0 % life, not when
  no medic can operate on you now; the console says why instead.
- **Table prep keeps to its own place** (`<CareFixes prepsafe>`). It takes instruments only from its own place (the sub
  or the outpost), never what a player placed, holds or just touched, and only uses shelves a bot can open (not
  decorative, locked, without access or on fire). An item that would not fit and that shelf each wait 10 minutes; on a
  failure the bot keeps the item and storage puts it away, instead of dropping it on the floor.
- **Cold items go cold** (`<CareFixes coldstore>`). An item whose own XML spoils outside a `refrigerated` container
  (Neurotrauma's gel coolant packs, organs, severed limbs; blood packs are not) is stored only in a refrigerated
  container (Neurotrauma's portable organ box in a cabinet counts). With no cold space the bot keeps it (it does not
  spoil on a person or on the floor). A bot's misplaced one is gathered into cold storage; a player's is only reported.
- **A player hurt at our outpost is treated** (`<HomeFixes playercare>`). The station hands cap (`stationhands`) no
  longer keeps every medic away from a player patient at the outpost; the sub watch, the reactor tether, ship work of
  the same kind first and the departure recall still hold.
- **Station carries survive a hand-over** (`<HomeFixes handover>`). When a carry is handed to another bot, the old
  carrier only puts away its own pockets and no longer kills the new carrier's job; a hand-over is no failure and sets
  nothing aside for 5 minutes. What a player just put down or holds is not offered; the sub watch and the reactor
  keeper do not take station carries; a carry nobody was granted is let go.
- **Turret lanes start at the muzzle** (`<CombatFixes muzzlefrom>`). The lane starts where the round leaves (the barrel
  end, or the first wall the barrel passes through). Behind the muzzle only the round's blast counts (pulse laser
  1.5 m), nothing behind the pivot. The player guard, the bot's shot at launch and the bot gunner's decision use the
  same lane. Lines say 「砲口前／砲口後 x 公尺」. Shots held for a player are counted per trigger press, not per frame.
- **Crew behind a wall are not in the lane** (`<CombatFixes lanewall>`). Someone just outside a room (vanilla still
  counts 1.5 m of a gap as inside) with an intact wall or door between them and the lane is not counted.
- **Whoever blocks a gun is told to move** (`<CombatFixes laneshoo>`). One line, and for a player's gun the radio
  「[player]，我擋到你的砲口了，馬上讓開！」 (once per 30 s per bot); the bot re-plans and, outside without a reason, goes
  back in. A turret held a moment ago keeps its lane for 3 s. The move follows `<CombatFixes muzzlelanes>`: with
  muzzlelanes="false" no bot is told to move, re-planned or sent in (the 3 s lane stays).
- **An escort in a fight steps out of your line of fire** (`<CombatFixes combataside>`), then fires as vanilla does.
- **Boarding cover in the water** (`<IncidentFixes boardwater>`). A player in the water within 30 m of an enemy
  vessel's hull, or already covered, keeps the cover whatever is in his hands (on 12-18 a plasma cutter). Next to a
  vessel already contained (我方穩住 or later), the stay-inside
  window no longer blocks or recalls the outside cover (the same exception as boarding). The radio's reason now says
  「不出艙的時段（敵船砲塔在射程內）」 instead of 「砲火射界」 (wording only).
- **The board's own cover is not a player order** (`<IncidentFixes ownsortie>`). Boarding and extract leases park only
  on a real player order (the board's own escort is not one), so seven bots are no longer pulled in 3 s; a helmsman
  taken by a life job is a hand-over the ship needed, not 「一分鐘內沒理由換手」. The escort's line says
  「自行出艙陪同 X（船員自己派的，不是玩家命令）」 (log only). The holder of a live boarding or extract lease is not
  counted as under orders anywhere the board asks (its roster row, its bid on its own key, the bots' machine), so the next
  solve keeps the cover with it instead of handing it to the next bot as 「沒出價」; a bot sent out by anything else, or
  whose lease has ended, still counts as under orders.
- **Power diagnosis.** A load behind a relay that a switch, lever or button controls is 「開關關著（設計）」, not starved,
  and stays off the round's starved line and the recovery checklist (`<ShipFixes switchrelay>`). Bots no longer
  "charge" fuel generators such as the ethanol generator (`<ShipFixes fuelgens>`). A starved load behind an empty fuel
  generator says 「發電機沒燃料（酒精發電機，在 <room>）」, not 「電池沒電」 (wording, no switch). Nobody is sent to fix
  the power yet (2.22.8).
- **Single-use oxygen cells are scrap** (`<ShipFixes refilltag>`). Safe deconstruction counts an item as refillable only
  when the shelf's own condition takes it (`refillableoxygensource`), so an empty EK Oxygen Cell is recycled aboard like
  other empties (the outpost's are still left alone).

### Switches (defaults; false = 2.22.6)
- `<CareFixes playergates="true" surgerycall="true" prepsafe="true" coldstore="true">`
- `<HomeFixes playercare="true" handover="true">`
- `<CombatFixes muzzlefrom="true" lanewall="true" laneshoo="true" combataside="true">`
- `<IncidentFixes boardwater="true" ownsortie="true">`
- `<ShipFixes switchrelay="true" fuelgens="true" refilltag="true">`

### What to watch in F3
- Surgery: `[CWP 手術] <medic> 替 <you> 開刀：…`, or `[CWP 手術] <you> 不開刀：<why>`; with surgerycall
  `[CWP 病床] <you> 不送病床：先不叫玩家去開刀：<why>`.
- Table prep: the same item no longer `…放不進` again within 10 minutes; `[CWP 手術台] <room> 沒有 bot 能用的櫃子放 <item>`
  at most every 10 minutes.
- Cold: `[CWP 收納] 冷藏：<item> ×N 在 <cabinet> @ <room> 正在壞（…）`, once per stay per item.
- Outpost: no 「先不做哨站的照顧傷患：哨站已經有 N 人在做」 for a player; `[CWP 交班] …：A → B｜原因：…｜原本 A：<why>` then
  `[CWP 哨站] A：… 放進 n/m（Relieved：交給 B），B 接著搬`.
- Turrets: `[CWP 砲口] … 在砲口前/後 x 公尺 …（本回合擋下玩家 N 次扳機、bot M 次）`, `[CWP 砲口] <bot> 擋住 <gun>（… 在開砲）→
  叫他讓開、改走射線外的路`, `[CWP 友傷] <user> @ <turret>：<who> 在射線或落點上（砲口前 x 公尺）→ 不開砲`.
- Escort: `[CWP 陪同] X：交戰中讓開 Y 的射線（combataside）` (at most every 10 s), `[CWP 陪同] X：自行出艙陪同 Y（船員自己派的…）`;
  no 「登艦掩護：X 暫停｜玩家命令」 when nobody gave an order and no 「→ Y｜…｜原本 X：沒出價」 hand-over of a boarding or
  extract cover right after its sortie starts, no 不出艙 block at a contained vessel, fewer 「換手太快」.
- Power: `[CWP 電力] … 沒電：電源沒電：發電機沒燃料（…）`, `[CWP 電力] X（room）沒電：開關關著（設計）（…），不算缺電`.
- Round end: the round report and `[CWP RESULT]` are on the console again (they were cut by the 20 lines a second budget).
- `cwp_board check` (about 60 s in and at round end, only failures print) has new checks: 手術（玩家）, 手術台整備, 哨站
  (player patients), 冷藏 (two), 砲口射線, 登艦掩護, 工作板自己派的掩護不算玩家命令, 哨站搬運（換手）, 電力（燃料發電機）,
  安全拆解（只有標成可充的才算可充）.

### Self-checks and the round report (no switch)
- The round report and `[CWP RESULT]` skip the console's line budget (`Log.Report`).
- False failures fixed: the SetOrder patch is Escort's merged one; power's Produced is the ledger only; the bot-state
  dwell reads 「狀態機等候」; air clocks both far (over 600 s or none) agree; the outpost surplus check counts human
  holders only and names them; the outpost response cell is Partial by design (「哨站被攻擊時沒有專門的對策」); the
  same failure is reported once per run. Perf's trace and incident-log slots are diagnostic and left out of `perf_max`.

### Known issues and approximations
- The surgery kit that was carried to the Milda outpost floor stays there: CWP never moves what a player placed. Carry it
  back aboard by hand.
- An awake player gets Neurotrauma's safesurgery only by lying on the bed (selecting it); standing next to it is not
  enough. After this fix the next likely blocker is the surgeon's skill (rib implants need medical 45): look for
  「醫療技能不夠」.
- Table prep still counts what it has in the table's container only, not the whole room (minor, not changed).
- The escort's step-aside in a fight has no live self-check; it depends on a live fight's aim and positions.
- Why the crew's lane tick missed the welder on 12-18 was not found; laneshoo and the 3 s held lane cover that case.
- Power: diagnosis only. Nobody is sent to refuel a generator or close a relay (2.22.8).
- Cold storage adds no carry of its own; with no refrigerated space left the item stays with the bot.
- Ammo-only top-up for the armoury (no weapon fetch) is 2.22.8; only the armoury's text changed here.
- Patches: 89 → 90 on the server (90 → 91 on the game client), 87 → 88 vanilla methods (new:
  `AIObjectiveChargeBatteries.IsValidTarget`, for `fuelgens`).

## [2.22.6] - 2026-12-18

Medical care on the work board. Every casualty has one care plan: what comes next, who goes, and, when nobody comes,
one reason. Treating, carrying and seeking care are solved by the board like the damage work, every life counted as one
(player = bot = passenger) with the patient's clock from triage and the carer's skill priced as expected retries. Buddy
aid, the ward round, the medic's resupply, blood draws and typing, the outside rescue and a deferred definitive treatment
are board jobs. An outside rescue tries another exit, waits for the water party's cover and always says why it gives up;
in a crisis the one missing life-saver is made; an evacuation keeps the casualty it can still drag out. D2 is still not
met (no round of 2.22.2 or later has been played), so the old damage paths P1/P2 stay behind their switches. **Players
are counted but never assigned. Your orders always win.**

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (the line names the 2.22.6 switches too).

**Tested: static checks only, never run in game.** Four packages built in parallel, an integration, then one review round
on the whole (see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125 (server and client),
binding check (server: 274 types, 1471 members; client: 307 types, 1564 members; none missing), patches all found (89 on
the server, 90 on the client), structure of both builds, lint and its ratchets, CWP100-CWP103/CWP200, XML, the settings
key list and its labels (746 keys in three languages, no orphans), the digest self-test, the replay tool build, the
machine checker (`MACHINES specs=13 states=86 edges=253 problems=0`), the HarmonyX version, the A4, A8 and A10 greps.
`inspect.ps1 compare` was run on the server build at every merge and after the review (see "For developers").

### What you notice
- **One care plan per casualty** (`<CareFixes careplan>`). Each patient's next steps (to air, CPR, stop the bleeding,
  transfuse, carry to the medbay, surgery) and who goes are one line in F3, e.g. 「[CWP 急救] Lindy（生命 41%，90 秒內昏迷）→
  計畫：止血 → 輸血；Liza 去（0.42 條命）」. When nobody comes there is one reason with its source (缺藥, 工作板, 出艙, 手術…),
  no longer nine features each saying something different every second. A conscious player whose life is at stake and whom
  nobody has reached for 10 s is told why in short words, in your language, by a bot: 「Lindy，現在沒人能過去治你（船上沒有止血帶）。
  你身上有繃帶，先自己用。」. It is not said while someone (a player too) is treating you, nor when someone could go but is on
  more urgent work.
- **Deferred treatment is not forgotten.** A temporary remedy's definitive step (a cast after a bandage, the bone set after
  painkillers) stays in the plan. With no clock it is done in the next calm, by a bot that walks over and treats you: 「我來幫
  Brady 做之前延後的打石膏。」. It is offered only while vanilla's first aid can actually do something for you, and counted done only
  when the step is gone.
- **The board picks who treats and who carries** (`<CareFixes rescueboard>`). The walk, the risk on the way and the carer's
  medical skill (a low skill means more retries) decide, every life weighing 1. A player treating a patient who is not in
  danger is left to it. The 2.21.2 surgery rules are unchanged; who operates is not changed in this release.
- **Explicit stakes** (`<CareFixes explicitstakes>`): every life is S = 1 with q and the clock from triage, so an acute
  Neurotrauma sign with no forecast still gets a clock.
- **Buddy aid, the ward round, resupply, blood draws and typing are board jobs.** Air for someone whose air is running out
  is Life work, its clock taken from vanilla's oxygen rates. The ward round, the stock draws and typing run only in calm;
  a dying patient's emergency draw is never made in combat, flooding, abandon ship or with an enemy sub about (the donor
  would be a second casualty).
- **Outside rescue does not give up silently** (`<CareFixes outsideretry coverwait>`, **off by default in 2.22.6**: a trial, set `outsideretry="true"` to use it; it is turned on in 2.22.7 once settled). When the way fails the rescuer
  goes out by another exit, at most twice, never the one that failed. With an enemy near it waits for the 2.22.5 water
  party and goes out with it, up to `coverwait` (60 s). Giving up always says why: 「我沒辦法把 X 帶回來（等不到掩護（Crawler
  12 公尺）），需要別人幫忙！」, once per wait: while the same monster stays, the next try waits quietly.
- **The missing life-saver is made in a crisis** (`<CareFixes craftincrisis>`). Only when a patient's life step waits for
  an item nobody aboard has and one fabricator batch makes it: one free bot (not on a life or ship task, a post or damage
  control), at a fabricator no player touched in 10 s, makes that one item: 「船上沒有[item]，[patient]等著用，我去做！」. A
  carer takes it out of the fabricator. Blood is never made this way.
- **The evacuation keeps its casualty** (`<CareFixes evaccarry>`). A bot dragging someone times its way out at drag speed,
  so it leaves earlier; if it can still drag the patient out of the room before the pressure clock, it does:
  「機艙快撐不住了，我帶著 Lindy 一起撤！」. A bot that only holds a patient while treating in place is not carrying anyone and
  runs as before.
- **Inside work you don't see:** the medical patches went from 24 to 15 with the same behaviour (98 → 89 on the server),
  the medicine list is cached for a game second, the medical report is built one affliction per step (no more hitch on a
  heavy casualty), the stretcher is part of the bed drag, and the Neurotrauma adapter's aliases and capabilities are read
  (same results with Neurotrauma today).

### Switches (defaults; false = 2.22.5)
- `<CareFixes careplan="true" explicitstakes="true" rescueboard="true" outsideretry="false" coverwait="60" evaccarry="true"
  craftincrisis="true">`. All apply at once.
- `outsideretry` and `coverwait` work only with `rescueboard` on; `craftincrisis` needs `rescueboard` too, and
  `craftincrisis="false"` also puts calm crafting back on the old pick.
- In the settings window `craftincrisis` is a feature on the Medical tab; the others are on the Advanced tab.

### What to watch in F3
- `[CWP 急救] <patient> … → 計畫：<steps>；<bot> 去` and, for a life at stake, the orange `<patient> 沒人治：<reason>（來源：…）`
  (non-life plans write it as detail).
- `[CWP 急救] <patient> 的延後治療：<then> → <bot> 去` and `… 的延後治療做完了：<then>`.
- `[CWP 出艙救援] <rescuer> 放棄救 <patient>：<why>` (each wait once), `換路`, `水中小隊 <guard> 已出發，一起出去`.
- `[CWP 醫藥] …：<bot> 做 1 批 <item>（擋住 <patient> 的救命治療；…）`, `<bot> 去<fabricator>取出 <item>` and the red
  `危機做藥不合規則` (must never appear).
- `[CWP 撤離] <bot>：拖著 <patient> …` and the red `放下 … 原本來得及（自檢 撤離 (a)）` (must never appear).
- Round lines: 醫療 (`病人 N、計畫 M、死信 d（最常見原因：…）｜做藥（危機中）k｜延後治療 x（完成 y）｜選藥快取命中 h%`),
  出艙救援 (`N 次，帶回 a、換路 r、等掩護 w、放棄 g；沉默放棄 0`), and 撤離 adds `帶著傷患撤 c、放下傷患 dp（來得及卻放下 0）`.
- RESULT adds `care_patients care_plans care_dead care_craft_crisis care_deferred care_memo_hit out_retry out_giveup
  out_silent evac_kept evac_dropped_intime`.
- `cwp_board check`: 醫藥 (a)-(j), 出艙救援 (a)-(c), 撤離 (a); each group prints only when something is wrong.

### Known issues and approximations
- Approximations (marked APPROX in code, listed in ARCHITECTURE): **A41** a trend-only death forecast is q 0.7; **A42** an
  acute NT sign with no forecast gets 60 s at q 0.5; **A43** skill as expected retries, P floored at 0.25; **A44** the
  plan's skill requirement is the strongest affliction's best remedy; **A45** a deferred treatment with no clock is Rest
  30 points in calm; **A46** the casualty incident's times; **A47** making the missing remedy is half of saving the life;
  **A48** drag speed from vanilla's drag clamp; **A49** a medical brief over several frames may mix two moments;
  **A50** `coverwait` 60 s; **A51** the treatment memo is up to one game second old; **A52** the rescue-gate cache;
  **A53**-**A57** the outside rescue's two legs, exit ranking, buddy-air clock, gear seconds and the ward round's
  preference as seconds; review: **A58** a plan's Held block is a rule, Unaware comes from the appraisal, and a held
  (stasis) or unknown patient has no plan; **A59** the Treat back-off's life floor opens one solve late; **A60** a crisis
  batch's take-out is offered until the batch time × 1.5 + 120 s; **A61** a follow-up is offered only while vanilla's
  rescue would take the patient (asked every 10 s); **A62** an outside rescue's quiet give-up lasts while its wait does not
  clear.
- Closed: **A28** (the medical look is cut one affliction a step) and **A38** (the BattleDoors report reads BattleDoors'
  own set). The 2.22.3 item "the evacuation drops the casualty" is fixed (`evaccarry`).
- Left for later, recorded in the roadmap: surgery's own surgeon pick (2.22.9); husk cures (not in the 2.22.6 list); the
  R23 legacy tags stay until the old paths go (2.22.9); the fracture, bleeding and organ tests read the adapters' aliases
  and the surgery and triage guards ask `Capabilities` (2.22.7; only the arrest test and the blood guards do now);
  `Modules.Patched` for patch-less owners and one binding record per old body (2.22.10); the blood objectives' merge
  (AIObjectiveDrawBlood modes, AIObjectiveBloodTest, AIObjectiveDose) was cut (first in the cut order).
- A diving-suit trip DivingGear starts itself (priority 59.6) can still take over a kept carry, as in 2.22.5.
- If one merged medical patch fails to bind (a vanilla rename), every old body on that method is off together (before:
  only that module's). The binding report counts 8 records under 「醫療補丁」 instead of 17 under their old modules.
- Not seen in game yet: the plans and their one reason with real casualties, the board's Treat picks under fire, the
  outside retries and cover, a crisis craft, a kept carry.
- Deviations from the spec, kept on purpose:
  - D-6.12: stock draws and typing are calm only; a dying patient's emergency draw keeps 2.22.5's gate (not while boarded)
    and, with `rescueboard` on, is also blocked in combat, flooding, abandon and while an enemy sub is about, but not by a
    dead letter (that very patient's dead letter would block the draw that ends it);
  - only Teamwork's medic resupply moved onto the board; take-over, supply, ammo, clear-path and battery errands keep
    their 2.22.5 path;
  - the Carry offer is still published by Teamwork's stretcher scan (its destination is Teamwork's) and only granted by
    the board;
  - the Carry appraisal times the walk to the patient; the drag is the stake's WorkCarry for every bot (A48);
  - a crisis craft takes over an unfinished normal crafting job (「危機做藥優先」), not counted as a failure;
  - the care plan's Held reason is a station rule and Unaware is read from the appraisal (A58); a stasis-held or unknown
    patient has no Treat offer and so no plan;
  - the outside reason's words for a rescue that is not the board's run come from that path (`OutsideRescue.Status`).

### For developers
- New: `CarePlan` (Medical/Plan: steps, reason, follow-ups, words, checks), `CareStakes`, `CareStep`/`CareBlock`,
  `Patients.Appraise` (Treat/Carry/SeekCare cells), `Casualty.Feed` (IncidentKind.Casualty), `RescueRunMachine` and
  `OutsideRescue.Board/Grant/Ends`, `BuddyAid.Board`, `Rounds.Board`, `Teamwork.Board`, `MedicalCrafting.Crisis/CrisisJob`,
  `BloodBank.Board`, `BloodTypes.Board`, `SuitRun.EvacCarry`, `RescuePatches`/`TreatPatches` (module 「醫療補丁」),
  `MemoSuitable`, `RescueGate.AllowsCached`, `MedicalKnowledge.ConceptSet/HasBloodTypes`, `FailMemory.LongestLeft`,
  `ShipMode.EnemyOpen`, `Leases.AllInto`.
- The merge rule: one CWP patch per vanilla method; each old body runs in its old order and only while its old module is
  on (`RescuePatches.OwnerOn`: `!Modules.Gated` for an owner without patches, `Modules.Patched` otherwise). 醫藥 (c)
  flags a foreign patch inside a merged priority span.
- The medical back-offs live in `FailMemory` with `rescueboard` on, each on its own sub-key of the patient's Treat key
  (1 the rescue gate's pause, 2 the failed fetch, 3 the Treat back-off), so the lease core never holds them.
- Ratchets (lowered only): R17 201, R29 173, R33 0 (new: untagged medical owner picks); R19 stays 12 (the memo's five
  methods are on the hot-path list).
- `inspect.ps1 compare`, server build, per merge: C0 → K2 244, K2 → K4 148, K4 → K3 333, K3 → K1 239 differences (C0 →
  integrated 955: gone 41, new 770, changed 144; every difference sits behind a new switch); integrated → review 124
  (gone 6, new 58, changed 60).
- REFERENCES R64-R79.

### Review fixes (same switches)
- **Care plan:** a player treated by another player (or a bot at his side without a lease yet) counts as a hand, so the
  plan, F3 and the casualty incident agree and nobody radios "nobody can reach you"; care.nobody speaks short localised
  words (new lines `care.why.*`) instead of the internal reason, is not said for an unknown patient or queued work, is
  said by a bot (never a player medic) and uses its minute only when said; the orange 沒人治 line is for life plans only
  and the round's 最常見原因 counts each kind once per plan; a Life plan's missing remedies are only those for its life
  afflictions, so a crisis craft can't make a cast while the patient dies of a tamponade; the reasons are cached (no
  strings built every second); the outside reason is built in the plan from the run's state.
- **Follow-ups:** offered only while some bot's vanilla rescue would take the patient; a visit is done only when its step
  is gone, and a visit that changed nothing is not repeated until the patient's afflictions change.
- **Treat back-off:** noted on its own sub-key, so the life floor sets it aside again for a dying patient whose only carer
  was just backed off (2.21.1's guarantee); the lease core no longer refuses that carer.
- **Blood:** the blood-type checks ask `NtBridge.Present || Capabilities.Has(BloodTypes)`, so a `cwp_board legacy` round
  or `<Integrations neurotrauma="false">` no longer turns transfusions off; the emergency draw is also barred while an
  enemy sub is about.
- **Outside rescue:** one hostile gap for waiting and going (no flip every second), the wait counts across returns so
  `coverwait` runs out, the cover line once per guard, and a covered rescuer is not aborted at 8 m; a threat abort no
  longer keeps the only suited rescuer off for 60 s; a lost grip at the airlock no longer ends the rescue as done while
  the patient lies in an unsettled room; the give-up names the rescuer who went out; the cover self-check (b) tests the
  water party, not a reason string; the wait line is said by the run's rescuer; runs are cancelled when the board's jobs
  go off; a lane-only wait gives up at `coverwait` like a hostile one, said once (recheck 2 below).
- **Buddy aid:** a helper pulled to other work keeps the door request (no false failure, no 30 s pause); "no gear aboard"
  is said only when no bot can bring the gear at all.
- **Crisis craft:** the take-out is offered from the started batch until it is collected; only a carer takes it out
  (so it ends up with someone who can treat); "under way" means a fabricator making it, not the normal job's retry
  table; the lease rule and the self-check read the same leases.
- **Evacuation carry:** kept only for a downed patient on a path out of the room, weighed for climbing and swimming;
  a bot treating in place is no carry.
- **Docs and settings:** `coverwait` has a description; outsideretry, coverwait and craftincrisis say they need
  `rescueboard`; the Cooldowns and FailMemory summaries name the medical back-offs; the BattleDoors report reads
  BattleDoors' own set (A38 retired).
- Not fixed, with the reason: the carry's margin against the room's clock stays 0 as the spec says (the evacuation already
  starts `evacmargin` early, and a margin on top would drop every carry at once).

### Second recheck (same switches)
- **Treat back-off and the life floor:** the floor opens from the previous solve's count however far apart the solves are
  (with `events` on they can be `solvemax` seconds apart), so the only carer of a dying patient is let through one solve
  after being backed off; the carer who holds the patient's Treat task is never backed off it, so the task is not dropped
  on the way when the floor closes again.
- **Outside rescue near a monster:** a granted rescuer of a patient bleeding out aborts on the same gap the run waits on
  (5 m, not 8 m), and after a threat abort the run waits until the monster is past 8 m, so a rescuer is no longer sent
  out, called back and sent out again every couple of seconds.
- **Outside rescue in a turret lane:** a wait caused only by a turret's lane gives up at `coverwait` too, with
  「等不到開火停下」, once; while the lane holds, the next tries wait and give up quietly. No more false 「等掩護 已 N 秒」
  self-check line.
- **Round line:** a quiet outside rescue that goes out after all is counted as a run (「n 次」 no longer less than the
  runs that ended).
- **Carry:** a carry the board granted but could not start (someone else picked the patient up, nowhere better to go) is
  released at once, so the plan and the casualty incident no longer show a carrier for a few seconds.
- **Notes:** the care-plan example uses a crew name.

### Third recheck (same switches)
- **Outside rescue near a monster:** a granted rescuer again aborts when a hostile comes within 8 m of the rescuer or the
  patient, whatever `hostilegap` is or whether the patient is bleeding out (recheck 2 had cut this to 5 m, and to nothing
  with `hostilegap` 0); the wait after the abort still keeps the run from being sent straight out again.
- **Outside rescue lines:** after a quiet give-up, a wait with a different cause (a monster instead of a turret lane, or
  another monster) is announced again and its give-up speaks. The give-up's reason on the radio is now a short phrase in
  the speech language (English, zh-TW, zh-CN); the detailed reason stays in the log.
- **Follow-up treatment line:** in English and Simplified Chinese the bot says "the treatment we put off earlier" instead
  of the Traditional Chinese step name from medical.xml.
- **Care plan reason:** the plan's block reason and the missing-medicine list read the last solve's tally however far apart
  solves run, so the F3 line no longer flips between "nobody has taken it" and "no medicine" in calm.
- **Carry:** once the stretcher could not be made three times in a round, carries go back to the old pick for the rest of
  the round instead of being granted and released every second.

### Fourth recheck (same switches)
- **Outside rescue near the airlock:** a rescuer let go because a monster came near *them* (not the patient) is no longer
  sent straight back out: the run keeps waiting while a hostile stays within 8 m of the place the rescuer was let go, so
  the wait builds up to `coverwait` and gives up with a line instead of looping grant, abort, grant.
- **Outside rescue wait:** the wait never holds for less than the 8 m abort distance, also for a patient bleeding out
  (bleeding still shortens the wait from `hostilegap` down to 8 m); the log no longer says "no enemy nearby" and then
  waits for one.
- **Outside rescue lines:** a quiet follow-up wait stays quiet while the monster it waited for is still near, whichever
  monster is nearest; it is announced again only when that monster is gone and another one holds the wait (two of one
  species count as two).
- **Care plan reason:** the plan no longer reads a tally left from the previous round.
- **Turning `rescueboard` on mid-round:** a Treat or Carry task the old path had marked "nobody can take it" is
  unblocked, so the board grants care and carries for that patient; `cwp_board check` 醫藥 (j) says so if one stays
  blocked.

### Fifth recheck (same switches)
- **Outside rescue near the airlock:** a wait held only by a monster at the place the last rescuer was let go (none near
  the patient) no longer raises the 出艙救援 (b) self-check or says "the water party hasn't gone" (the water party covers the
  patient, not the exit). The log, the give-up reason and the care plan say the distance is from that place
  (「…，在上次放手的地方」), not from the patient.
- **Outside rescue after a monster left:** the place the rescuer was let go is forgotten once no hostile is there or the
  wait clears, and it moves with the sub; a later monster near the old spot no longer sends a run back to waiting and
  makes it give up within seconds.
- **Ward round on the board:** when vanilla resets the medic's own jobs (after a failed job, or the last order dismissed),
  the round no longer ends as "the medic was called away" with a back-off on the medic; it closes and the
  next round may start at once with whoever is still due.

### Sixth recheck (same switches)
- **Outside rescue near the airlock:** a monster must be 11 m (not 8 m) from the patient or from the place the last
  rescuer was let go before the run goes out again, so a monster circling at 8 m no longer sends the rescuer out and back
  over and over; a quiet follow-up keeps that place while the monster is still there, even when another one is nearer
  the patient.
- **Outside rescue self-check:** a wait on a monster the water party never answers (a Swarmfeeder or other weak one, a
  boarder aboard, the Boarding kind or reinforce off) no longer turns 出艙救援 (b) red or says "the water party hasn't gone".
- **Outside rescue after an order is dismissed:** a rescuer whose jobs vanilla reset is no longer kept off that patient for
  a minute as if it had failed.

### Seventh recheck (same switches)
- **Outside rescue on the way back:** when the rescuer carrying the patient is downed or lets go with a monster near, no
  one else is sent out until the monster is 11 m from the patient and from where the rescuer was let go; before, a new
  rescuer was sent and called back every second. A run that runs out of time this way names the monster.
- **Ward round:** a medic knocked down during a round closes it as "called away: down", with the usual wait before the
  next round.

### Eighth recheck (same switches)
- **Outside rescue, rescuer downed by a monster:** when a rescuer on the way out is knocked down with a monster within
  11 m, the run waits for cover again and holds on where the rescuer fell; before, the next crewmate was sent out the
  same way at once. While nobody is carrying the patient back because of a monster, the status and the plan name it.
- **Outside rescue gave up on the way back for want of cover:** the follow-up run stays quiet while the same monster is
  there and remembers where the rescuer was let go, as after a give-up while waiting (no second wait and give-up line).

### Consolidation (same switches)
- **Outside rescue, one rule for every step:** a rescuer called off near a monster (by vanilla, an order or the danger
  watch, not only one knocked down) also makes the run wait for cover where it was let go, and no one is sent out in the
  second a monster comes back; a quiet follow-up ends when the patient gets up, is brought in or dies, so a later fall is
  said again.

## [2.22.5] - 2026-12-18

Back to readiness. A player surrounded outside, or anyone down out there, gets armed backup through the work board under
the boarding risk caps. Every breach, fire and enemy-sub fight ends with a recovery checklist that reopens the doors the
crew shut, walks the hit rooms again, stows the suits and puts the extinguishers back, and the crew says when it is back
to readiness. Clues are surveyed through the board, suits have a stow deadline, and the departure check names worn
engines, pumps and sonar. The 2.22.4 deferrals are in: the escort and reactor-warden mirrors and the unmasked roster bits.
D2 is still not met (no round of 2.22.2 or later has been played), so the old damage paths P1/P2 stay behind their
switches. **Players are counted but never assigned. Your orders always win.**

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (the line names the 2.22.5 switches too).

**Tested: static checks only, never run in game.** Four packages built in parallel, an integration, then one review round
on the whole (see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125 (server and client),
binding check (server: 274 types, 1468 members; client: 307 types, 1561 members; none missing), patches all found (98 on
the server, 99 on the client), structure of both builds, lint and its ratchets, CWP100-CWP103/CWP200, XML, the settings
key list and its labels (739 keys in three languages, no orphans), the digest self-test, the replay tool build, the
machine checker (`MACHINES specs=11 states=72 edges=223 problems=0`), the HarmonyX version, the A4, A8 and A10 greps
(`wraps=7/7`). `inspect.ps1 compare` was run on the server build against 2.22.4 (see "For developers").

### What you notice
- **Open-water backup through the board** (`<IncidentFixes waterparty waterrange>`). A player outside (open water, a
  wreck, a ruin), or anyone down outside, with hostiles within 30 m gets a Boarding offer from the board: monsters are
  weighed by vanilla's combat strength (a Crawler about one armed man, a Hammerhead about three), minus the armed crew
  out there with them (you count if you hold a weapon). Anyone down always gets one. The rescuer's own risk is capped
  as for boarding, so nobody is sent into a Moloch. When nobody can go, a bot tells you why:
  「[player]，船上派不出人去支援你（why），先往船上撤！」. While an enemy sub is firing nobody goes out and the swimmers
  are called in, except a guard already dragging a downed crewmate home. `<Escort keepaboard>` hands still stay aboard.
  The old reinforcement rule only shadows (「舊規則/工作板不同」).
- **Recovery checklists** (`<IncidentFixes recovery recoverydeadline>`). When a breach, fire or enemy-sub fight is
  contained and the ship is quiet (cruising, alert or docked), one list runs:
  - breach: reopen the doors the crew shut, walk the hit rooms again, stow suits; reports for welding fuel, oxygen
    tanks, batteries;
  - fire: reopen the fire doors, extinguishers back in their brackets, walk the rooms, stow suits;
  - enemy sub: reload, armour back, walk the hit rooms, stow suits; reports for breaches, pumps, the wounded and
    salvage (it replaces the after-battle 「[CWP 戰後]」 line).

  A new incident holds the list at once. When all is done F3 prints 「[CWP 收尾] 破洞 機艙 → 門 3/3、巡查 2/2、潛水衣
  5/5 → 完成（用時 N 秒）」 and a bot says 「機艙破洞收尾完成，回到備戰。」 (calm only). After `recoverydeadline` (600 s)
  the list is overdue but still worked; 600 s later it is given up with a red line naming the item that kept it.
  Recovery creates no work of its own except the door restore: a pending item raises the existing jobs of its kind.
- **Doors reopened** (`<IncidentFixes recoverydoors>`). Only doors the crew shut (flood, fire, pressure-door board
  closes), when both sides are below 5 % water with no fire, no rule wants them shut, they are not sea doors, airlocks or
  wet rooms, and no player worked them since the shut or stands near. The bot says 「[room]那邊乾了，我去把[door]打開。」,
  or for a fire door 「[room]的火滅了，我去把[door]打開。」.
- **Clues surveyed through the board** (`<IncidentFixes survey cluehorizon>`). Smoke, knocks and blasts are kept 600 s
  (was 120 s) and are board jobs; Rest work, except a knock or blast next to an open breach (likely a second hole). After
  an incident the upkeep round walks the hit rooms first.
- **Suit stow deadline** (`<ShipFixes suitdeadline suitminutes>`). Suits worn for an incident are stowed within 5 minutes
  of the ship going quiet; past that the nearest cabinet with room is used. Your suit is never touched.
- **Departure devices** (`<ShipFixes readydevices>`). The departure check names engines, ballast pumps and sonar below
  the overhaul line (95 %), and a bot says it once per docking.
- **Mirrors** (`<MachineFixes mirrors>`): the escort objective's phases and the reactor warden's states are tracked as
  read-only machines; an illegal move is a problem line.

### Switches (defaults; false = 2.22.4)
- `<IncidentFixes waterparty="true" waterrange="30" recovery="true" recoverydeadline="600" recoverydoors="true"
  survey="true" cluehorizon="600">`; `recoverydeadline` and `cluehorizon` apply at the next round.
- `<ShipFixes suitdeadline="true" suitminutes="5" readydevices="true">`.
- `<MachineFixes mirrors="true">` now has an effect.
- The wraps have no switch (behaviour-equal by design).

### What to watch in F3
- `[CWP 登艦] <name> 在水中（敵人：…，q …）→ <bot> 跟出去（自身風險 …，上限 …）` and `… 派不出人：<why>`.
- `[CWP 收尾] <incident>：等事故穩定 → 收尾中（清單：…）`, `→ 完成（用時 N 秒）`, red `逾時放棄：<item>（why）`;
  detail `重開 <door>（<bot>）`.
- `[CWP 查看] 線索 <clue>@<room> → 派 <bot> 查看` / `… 過期（N 秒沒人去看：why）`.
- `[CWP 潛水衣] 平息 5 分鐘：還有 n 件沒收 → 改放最近的櫃子`.
- `[CWP 狀態] 鏡像不合法的轉移` (must never appear).
- Round lines: 開放水域 (calls, answered, dead letters and the commonest reason, disagreements with the old rule, own sends
  of the old rule: 0), 收尾 (incidents, done, given up, open, the item most often stuck, doors reopened, skipped as
  player-touched), 查看 (clues, looked at, expired, rooms walked first), and 狀態機 adds 「鏡像 不合法轉移 m、同時超過觀察時限最多 h」.
- RESULT adds `water_cover water_nobody water_diff recov_done recov_overdue recov_doors clue_expired mirror_illegal
  mirror_late`.
- `cwp_board check` has three new groups: 開放水域, 收尾, 查看; 狀態機 gains the mirrors line (specs 11/11).

### Known issues and approximations
- Approximations (marked APPROX in code, listed in ARCHITECTURE): **A29** a threat within `waterrange` counts as known;
  **A30** the swim out is a straight line; **A31** an armed human outside weighs 0.3, danger 0.05; **A32** the Ship-layer
  survey stake; **A33** batteries reported below 50 %; **A34** monsters by vanilla's CombatStrength; **A35** the
  stay-inside line counted once; **A36** only crew outside offsets a charge's threats; **A37** a breach or fire that
  vanishes straight from an open state also gets a list; **A38** the enemy-vessel door report counts shut doors that
  DoorControl's log lacks; **A39** (review) the spare hands `keepaboard` leaves are ranked before the solve; **A40**
  (review) a bracket whose extinguisher a player keeps counts as returned.
- Not done, recorded in the roadmap: the `BattleDoors.KeptShut` accessor (A38, 2.22.6); keepaboard as a budget inside the
  board (A39, 2.22.9); `water.why.*` line ids and moving `Recovery.Tick` into `App/Wiring.cs` (2.22.10). An IL compare
  cannot switch the new switches off, so A1's "all new switches off" proof is left to `cwp_board legacy` in play.
- Welding fuel, batteries and a reactor left on manual are reported only (nobody refills fuel until 2.22.7; the reactor's
  single owner comes in 2.22.8).
- Not seen in game yet: the water offers with real monsters and players, the checklists after a real breach and fire,
  the door restore with players around, the suit deadline on modded suits, the cost of the new phase-4 and phase-6 work.
- Deviations from the spec, kept on purpose:
  - a relapse reopens the Done gate items of a live list (Survey, Suits, Extinguishers) instead of keeping them sticky
    (review recovery-3), so a second fire is checked again;
  - survey: Ship layer only for a knock or blast by an open breach (the zh-TW summary's reading; §3.4 also allowed any
    knock) (review survey-3);
  - the clue runs live in `Investigation.Board`, not `Awareness.Clues` (Awareness is Crew and may not hold a Board
    tracker); a changed `cluehorizon` rebuilds the tracker and carries each run's state;
  - `StowDeadline` covers every suit a bot wears that recovery waits for, not only those donned since Detected; "re-offer
    the stow to another bot" is impossible for a worn suit;
  - the domains' Recover cells count open lists; self-check 查看 (a) accepts a Rest survey that is only on the board;
    the readiness device line is a checklist problem with the prefix 「整修：」 and is said once per docking;
  - `DoorControl.Release` keeps the shut record, marked Released, until the door is seen open (a failed press keeps the
    door known to the checklist);
  - `CwpRetreat`/`CwpGoHold` have no `Reset` override (a base reset would start the walk one frame sooner);
    `CwpRetreat.CloseEnough` defaults to vanilla's 0 (LeaveHazard keeps 40); EscortMirror starts in Prepare, the
    objective's first phase; WardenMirror's Near is its Ground state;
  - the old reinforcement loop is skipped only while `Boarding.Water.Live` holds (waterparty, boarding, the board on
    for Boarding, the server); with boarding off the old trigger still sends.

### For developers
- New: `Boarding.Water` (the second Boarding publisher, `Boarding.WaterWay`, `WaterLines`), `HazardMap.HostileOutside`;
  `RecoveryMachine`, `RecoveryBook` (lists, lines), `Recovery` (items, probes, doors, power, lines); `ClueMachine` and
  `Investigation.Board`; `DivingGear.StowDeadline/WornSince`; `Readiness.Devices`; `Mirrors`, `EscortMirror`,
  `WardenMirror`; `MemberBits` in `MemberRow`; `CwpRetreat`, `CwpGoHold`; `Upkeep.InsertFirst/Visited/Surveyable`.
- check-all enforces the wraps (`$WrapsEnforced`, A4 `wraps=7/7`). `tools/hotpaths.txt` adds the water tick, the
  recovery tick, the shadow, the old reinforcement loop, the survey publisher and the door-restore publisher; R19 stays 12.
- `inspect.ps1 compare`, server build, a815f0f (2.22.4) → this release: `differences=987 (gone 6, new 858, shape 14,
  changed 109)`. Gone: the old `AIObjectiveCloseDoor` ctor (an `open` parameter), `BotStates.Read(bot)` (now reads the
  row), `DivingGear.StowFailed`, `Escort.Parties()` (now the shadow's), `Extinguishers.PickBot`, the old `MemberRow`
  ctor (the bits). Shape: the seven wrapped objectives and the two bases, `AIObjectiveFuelWatch.State` (the mirror hook).
  Changed by package: open water (Boarding 11, Escort 4, HazardMap 2), recovery and doors (DoorControl 6,
  AIObjectiveCloseDoor 4, Extinguishers 4, DivingGear 2, Doorways 1), survey (Investigation 5, Awareness 4), wraps and
  mirrors (the seven objectives, AIObjectiveEscort, AIObjectiveFuelWatch, BotStates), wiring (BoardKinds, ModuleList,
  MachineCatalog, Fixes, LogAreas, the domains, DevTest). C0 → integrated and K3 → integrated compares are in the merge
  commit ead1777; none of their differences touch the wrapped classes.
- REFERENCES R48-R63 (vanilla's target filter and danger scale, recovery practice, `FindSuitableContainer`, the ballast
  pump test, `AIObjective`/`AIObjectiveGoTo`, wet rooms and the respawn shuttle).

### Review fixes (same switches)
- **Open water:**
  - a guard already outside dragging his downed charge home is no longer released when an enemy sub opens fire, and
    StayInside exempts that rescue (it was a 2.22.4 rescue); new sorties stay barred;
  - `keepaboard`'s spare hands go first to places some bot can take (then each charge's first hand, then the higher
    threat), so a charge in a blocked turret lane or next to a Moloch no longer takes the only hand from a reachable one;
  - the outside hostile term ignores hostiles inside enemy-vessel rooms (the room term already counts them), so the
    enemy-sub boarding risk is as in 2.22.4;
  - in the 10 s hold after the need lapsed, the unheld places are withdrawn (「不需要再派人」);
  - the gunner's lane is read (and asked) only while a new sortie is wanted;
  - the shadow compares with any board answer, the vessel publisher's too (`water_diff` no longer counts boarding fights);
  - players in the respawn shuttle are not water charges.
- **Recovery:**
  - a list arms only on a fresh containment, so a completed or given-up list no longer re-arms every few seconds while
    its incident stays Closed (an enemy sub drifting nearby gave about 60 completions in 10 minutes);
  - the survey keeps asking the upkeep round every 15 s while the item is pending (one accepted ask was dropped after
    60 s); a room the round can never walk (a wet room such as a ballast tank or airlock, or no waypoint) is waived
    「巡查到不了的房間」 instead of stalling the list;
  - time held by a fight is banked across holds, so the deadline is not reset, and Overdue counts once per list;
  - a relapse reopens the Done gates (see "Deviations");
  - the stow deadline is renewed on every probe, so suits donned for a second incident get one;
  - the extinguisher item counts a bracket whose extinguisher a player keeps as returned, and is waived when the
    extinguisher keeper is off;
  - a door counts as restored only when the bot's own press opened it (a door you opened is not counted, and the
    self-check no longer flags it), with the player's last touch measured at the press;
  - the door line names the right room: the burned room for a fire door (new line `recovery.door.fire`), the wetter side
    for a pressure door;
  - each door's restore job is built once and refreshed (no allocations every second), under the new perf slot 「收尾工作」
    with the clue surveys, and on the hot-path list.
  - recheck 2: a list resumed after a hold no longer shows a false red "I2 收尾" line (the banked time never puts a run
    past its own timeout); the survey re-asks only for rooms a free walker can enter now, so a still-flooded neighbour no
    longer starts one early upkeep round after another, and it asks again after a hold; a room surveyed twice in a round
    is named in the journal both times; an incident contained again while its last list was still showing 完成 gets a new
    list; the Reload gate is waived 「n 座沒有可換的滿箱」 when the loaders left have no full spare (no more give-up after a
    fight that used the spares); the Suits gate no longer waits for a suit the crew keeps on on purpose (a wounded,
    off-duty, unconscious or low-oxygen bot, or a station suit with no way back); the extinguisher refill during recovery
    ranks one priority step above its setting instead of adding board points (it no longer pulls bots off repairs).
  - recheck 3: the Reload gate is waived for a shortage only after 4 minutes with no loader servable and the ammo keeper
    idle (a box being made, a top-up or a merge under way keeps it open), so 「收尾完成，回到備戰」 no longer comes while the
    keeper is still refilling; that waive is checked again when the enemy comes back or the next fight's list starts; an
    early upkeep round for the asked rooms goes to a walker that can enter them (not one kept out by its own hazards).
  - recheck 4: only keeper work for a kind with a needy loader (making, topping up, merging or collecting its boxes) keeps
    the Reload gate waiting, so recycling another kind's spent boxes no longer sends the list overdue; the wait is at most
    half of recoverydeadline, and an unchanged shortage asked again after a hold is waived at once; the Reload, Armour
    and Suits gates are checked again after a hold and when another incident's list takes them, so 「回到備戰」 is not
    said with loaders emptied by a later fight. Open water: a player on an enemy vessel whose incident the vessel
    publisher does not cover yet (detected, unstaffed, assigned with silent turrets, or enemyvessel off) gets the 2.22.4
    reinforcements again (counted 「敵船空檔舊規則派」 on the open-water round line); a water holder in a wreck, ruin or
    outpost room is read with its own suit and tank for that room, so a lethal room there triggers the risk abort.
  - recheck 5: a player down on an enemy vessel whose extraction is offered (held back while the vessel fires) gets no
    extra old-rule guards sent past that hold; reinforcements sent in the enemy-vessel gap and the open-water hands no
    longer count each other's departing bots as still aboard, so keepaboard holds; a shortage waive of the Reload gate is
    forgotten once the loaders change (refilled in the calm), so a later fight's empty loaders get the full wait again;
    a clue survey nobody can take is said once and is no longer a crisis (radio chatter, enemy-vessel recovery unaffected).
- **Wraps and mirrors:** `CwpGoHold.GoToward` passes the completion handler as given: StandBy and EscortReach drop the
  go-to as before, TestGo keeps its repeating go-to (a repeating go-to does complete through `IsDoneFollowing`; R62 and
  VANILLA-NOTES corrected). The mirrors' illegal writes and the most runs past their horizon are on the 狀態機 round line
  and RESULT.
- **Settings text:** the recoverydeadline note and a new description say overdue at the deadline, given up 600 s later,
  applies at the next round; waterparty's description says it needs boarding and the board's Boarding kind.
- **Docs:** version 2.22.5; ARCHITECTURE (the open-water publisher in the broker section, a section on open water,
  recovery and the mirrors, eleven machine specs, A39-A40); the design doc's 善後 column, 2.22.5 row and D-5.6/D-5.7;
  TESTING's 2.22.5 lines; VANILLA-NOTES; REFERENCES R62 corrected and R63; the package notes (NOTES-K1..K4) folded into
  the docs and removed.

## [2.22.4] - 2026-12-18

The machines go live. The whole ship has one state (L0), every bot has a state (L3, only ever stricter than before),
every lease write is checked against its table (L2), and breaches and fires become tracked incidents like the enemy
sub. CWP's per-second work is spread over the server's frames by a frame driver with a 6 ms frame cap. 2.17.1's
base-first damage-control path (P0) is deleted; the two later old paths (P1, P2) stay behind their switches and are
counted, because D2 is not met yet (no round of 2.22.2 or later has been played). **Players are counted but never
assigned. Your orders always win**: a bot on your order only asks.

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (the line now names the 2.22.4 switches too).

**Tested: static checks only, never run in game.** Four packages built in parallel, an integration, then two review
rounds on the whole (see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125 (server and
client), binding check (server: 274 types, 1465 members; client: 307 types, 1558 members; none missing), patches all
found (98 on the server, 99 on the client), structure of both builds, lint and its ratchets, CWP100-CWP103/CWP200, XML,
the settings key list and its labels (729 keys in three languages, no orphans), the digest self-test, the replay tool
build, the machine checker (`MACHINES specs=7 states=50 edges=152 problems=0`), the HarmonyX version, the A8 and A10
greps. `inspect.ps1 compare` was run on the server build (see "For developers").

### What you notice
- **One state for the whole ship** (`<MachineFixes shipmode>`): docked, cruising, alert, combat, flooding, abandon.
  It answers three questions that used to read separate flags: is the radio in crisis mode (D7: small talk stops, caps
  apply), may the after-battle restock and medicine crafting start, and may the station borrow hands. A fire counts only
  on the sub, a breach only when nobody declared a reason to leave it (a ballast leak "只影響浮力", one left to vanilla,
  no welding fuel), so docking with a small ballast leak or a fire in a station room no longer stops station work. The
  mode steps down only after 5 s of quiet. The old flags are still computed and compared: 「與舊旗標不一致」 counts the
  real differences from 2.22.3.
- **A state for every bot** (`<MachineFixes botmachine leasemachine>`): free, working, on a player's order, reflex,
  off duty, at the outpost, outside, down. The board asks it before choosing someone, and it can only say "not now"
  where the old checks said "free" (a bot just back from your order, a reflex or getting up waits 2-10 s). A looser
  answer is a red line and must never appear.
- **The order ask** (`<MachineFixes orderask>`): when a Life or ship job is about to go unstaffed and the only bot who
  could take it is on your order, it asks you once: 「[player]，[room]的[what]需要人，只有我走得開，但我還在照你的命令做。要我去嗎？」.
  It never leaves the order on its own. It is counted only when it was really said.
- **Breach and fire incidents** (`<IncidentFixes breach fire>`): each breached room and each fire is one incident:
  detected, nobody on it (with the owner's reason), assigned, working, contained, recovered, closed. When nobody at all
  can go, the nearest bot that knows says so on the radio: 「[room]破了洞，現在沒人能去補（why）！」 / 「[room]著火了，現在沒人能去滅（why）！」;
  until that line is really said, the board's 「沒人走得開，誰能去？」 is said as before. One nobody was sent to and no
  reason given, while someone could really go, is a red 「沒人派也沒說原因（有空：…）」 line. The welding-fuel stock now
  drains per welder working (A25).
- **Gun and helm posts in combat** (`<BoardFixes poststakes>`): in Combat mode the posts carry a ship stake and a clock
  (the lead threat's arrival, else 60 s), so a free gunner is not taken for a chore.
- **The frame driver** (`<RuntimeFixes slicer framecap slicedms phasebudget>`): instead of one burst a second, the work
  runs as 8 phases, one per server tick (item snapshot, situation, damage assessment, fire and dispatch, the ship's
  domains and incidents, the board's roster, its solve, the monitors), each with a budget, and the big scans (items,
  empties, the departure check, the medical report) run a step at a time in what is left of each frame, never past 6 ms.
  A phase over budget three seconds running prints an orange 「[CWP 效能] 相位「…」連續 3 秒超過預算」. Off: the 2.22.3
  chain.
- **A leak given up twice** (`<DamageFixes leakmemory>`): the bot leaves it to others for 180 s, kept in the board's
  failure memory, so its seal jobs wait too. Off: 2.22.3's own table.
- **`<Dispatch enabled>` is retired** with P0: a file that still sets it prints once 「設定 Dispatch.enabled 已退休（2.17.1 據點路徑已刪除，可以從設定檔刪掉）」.

### Why P0 was deleted, and what is kept
- P0 was 2.17.1's base-first "據點" order, used only with `<Dispatch enabled="false">`. All three of your round logs
  (p1217, p1217b, p1217c) print 94 / 125 / 139 「[CWP 損管] 指派：」 lines, which only the enabled branch prints, and no
  settings file overrode it, so P0 never ran in a played round. Deleted (D1); its symbols are ratchet R31 = 0.
- P1 (`<ActuatorFixes damage="false">`: Dispatch.Rank's raises, A3's forced repair, the A5/A6 weights, the A2 dispatch
  half) and P2 (`<BoardFixes damageboard="false">`: Dispatch gives jobs itself) are kept. The round line
  「損管舊路徑：P1 Rank 抬升 a 秒、A3 強修 b 秒、A5/A6 權重 c 秒、A2 派工 d 秒（A2 封洞安全 e 秒，仍在用）、P2 Dispatch 自己派 f 次、執行器退回 g 次｜工作板授予 h 次、P3 共用 i 秒」
  and `oldpath=a/…/i` on RESULT count them. The same decision points also run on the default path; there they count as
  "P3 共用", not as P1. With the defaults, a-d and f should be 0. D2 (deleting P1/P2) is decided in 2.22.9 from these
  numbers.

### Switches (defaults; false = 2.22.3)
- `<MachineFixes shipmode="true" botmachine="true" leasemachine="true" orderask="true" mirrors="true">`; `mirrors` has
  no effect in 2.22.4 (the escort/warden mirrors were not built; labelled so in the window).
- `<IncidentFixes breach="true" fire="true">`.
- `<BoardFixes poststakes="true">`.
- `<RuntimeFixes slicer="true" framecap="6" slicedms="1" phasebudget="2" patchclock="false">`; `patchclock` (a
  diagnostic) takes effect at the next round, and the window says so.
- `<DamageFixes leakmemory="true">` (new in the review).
- Retired: `<Dispatch enabled>`.

### What to watch in F3
- `[CWP 船況] 船況：<from> → <to>（why）`; the detail line 「與舊旗標不一致」.
- `[CWP 事故] 破洞 <room>：開始 發現`, `→ 沒人管（why）`, `→ 控制住`: key lines, at most 3 per incident; the other
  changes are Board detail (`cwp_log board detail`). A red 「沒人派也沒說原因」 is a bug: send it.
- Orange `[CWP 效能] 相位「…」連續 3 秒超過預算` (I8); `[CWP 名冊] 狀態機比舊判斷鬆` (must never appear);
  `[CWP 狀態] 不變式：…` (a transition that broke its invariant).
- Round lines: 效能 (worst frame, frames over 8 ms, slowest phase, 退回舊路, 過期), 船況 (seconds per mode, changes,
  disagreements), 名冊 (dwell blocks, disagreements, 比舊的鬆 0, 照命令時問玩家 n), 狀態機 (specs 7/7, violations,
  illegal lease writes, unreported), 事故 (breaches, fires, unstaffed with no reason 0), 損管舊路徑.
- RESULT adds `frame_max frame_slow phase_max lazy board_avg board_max depart_max l3_looser mach_bad mach_inv lease_bad
  ship_diff inc_breach inc_fire inc_unexplained oldpath`; the 2.22.2 field `phase_max` is now `world_max`.
- `cwp_board check` has four new groups: 效能, 狀態機, 事故, 損管舊路徑.

### Known issues and approximations
- Approximations (marked APPROX in code, listed in ARCHITECTURE): **A20** the ship mode's 5 s settle and its ceilings;
  **A21** the bot machine's dwells; **A22** the incidents' horizons, recovery thresholds and the 300 px outside welder;
  **A23** the post stakes (0.15 / 0.2 of the people aboard, 60 s clock); **A24** sampled patches left out of the frame
  mark; **A25** 0.5 welding-fuel points a second per welder; **A26** the item snapshot about 1 s old plus its walk, at
  most 10 s; **A27** the four rotated monitors run every 4 s each under the frame driver; **A28** one spread-job step is not cut (one Neurotrauma
  patient of the medical look can take a few ms past the frame cap).
- Only five timers use `Cadence.Due` and its deterministic offset (Armory, Husks, the deaths watch, Gunnery,
  CombatGear); the 127 raw module timers still fire unstaggered. They move in 2.22.10.
- The bot machine reads its signals again instead of from the roster's rows: the rows merge down with unfit and an order
  with a reflex, which the machine needs apart. The cost is on the 效能 line (phase 工作板：名冊); storing the unmasked
  bits in the row is planned for 2.22.5.
- The escort and reactor-warden mirrors (cut item 1) were not built; planned for 2.22.5.
- Not seen in game yet: the phases' real cost with 15 bots and 78 mods, the ship mode on modded subs, the incident lines
  in a large breach, the order ask's wording, the post stakes in a pirate fight.
- Deviations from the spec, kept on purpose: the bot machine has five extra edges (Outside/AtOutpost to Reflex, Down,
  OffDuty) that rule 7 needs; the order-ask wording uses nouns ("[room]的[what]需要人"); the Combat self-check accepts an
  enemy vessel in Assigned/Working as engaged.

### For developers
- New: `Domain/Machines` state kinds (Timed, Watched, Held, Ground, Terminal) and `MachineCatalog` with the static
  checker (`MACHINES` in check-all, `inspect.ps1 machines`); `Tracked.Check` transition-time invariants; `ShipMode`,
  `ShipSignalSource`, `BotStates`, the lease mirror; `IncidentKind.Breach/Fire` with `Breach.Feed`, `Fire.Feed`,
  `HazardIncidents`; `FrameDriver`, `Phases`, `Spread`, `Cadence.Due`; `OldPathMeter`.
- check-all gained the machine checker and the A10 doc grep (ARCHITECTURE in both languages and the design doc must name
  ShipMode, BotStates, the breach and fire incidents, FrameDriver and the phases).
- Ratchets: R17 202 (from 204), R20 127, R22 424, R29 177 (recorded), R30 0, R31 0.
- `inspect.ps1 compare`, server build: 4ac993e (2.22.3) → the merge ebd465c: 175 changed, 17 gone, 888 new, 2 shape, all
  in the classes the four packages own (the new machines, incidents, frame driver and meter; Dispatch, DamageControl,
  ItemScan, Gunnery, Empties, Departure for the deletion and the slicing). ebd465c → this release: 65 changed, 11 gone,
  61 new, 2 shape, each one a review fix below.
- REFERENCES R36-R47 (LuaCs think, the server loop, Nystrom's game loop, Jenkins `H`, `Structure.SetDamage`, the welding
  fuel, `SubmarineInfo.IsOutpost`, Harel statecharts, hysteresis, fire-service incident phases, `SortTimer`).

### Review fixes (same switches)
- **Radio and shadow comparison:** `IncidentBook.Calm()` is back to 2.22.3's meaning (enemy vessel and dead letter), so
  shipmode=false gives the 2.22.3 radio and 「與舊旗標不一致」 compares against the real 2.22.3 flags.
- **Station hands and after-battle quiet:** only sub fires and breaches with no declared reason make the sub "need
  hands" or break the after-battle quiet; DamageControl.Breaches alone no longer does.
- **I1 and the free list:** a bot holding a Ship-class lease or higher is not "free" for another breach or fire, and the
  owners' own eligibility is used (`Dispatch.CanSealFor`: the profile's fixleaks, a welding tool, the urgent-care medic,
  failure memory, the seal offer's own block; `FireFighting.CanJoin`: held back, knows the fire, may fight, wounded,
  profile). A complete fire team busy in another room is a declared reason (「滅火隊滿了，先打別的房間」), and a parked
  seal or fire lease is one too (「… 的補洞工作暫停中」).
- **I2:** a breach or fire run with a declared reason is not raised past its horizon. The I2 check 「逾時未報」 allows
  for the monitor's own cadence.
- **The radio line:** the board's 「沒人走得開」 is muted only after the incident's own line was really said; a line the
  crisis caps dropped is tried again. The order ask is marked and counted only when it was said.
- **Breach states:** a welder moving from one gap to the next in the same room keeps the incident Working (2 s grace),
  no more Unstaffed blips. A fire-team member spraying from the next room counts as on site.
- **The live check** skips a hull whose run was just retired and judges a lease against the feed's last read.
- **Regression counter** 「破洞沒人管先修裝置」 counts only breaches with no declared reason.
- **Performance:** the item snapshot is swapped in as soon as its walk ends (at most about 1 s old again); the medic's
  device batch counts live, so a device just made is no longer judged cancelled and made twice. The shelf survey yields
  every 16 shelves. The weld-tool check reads the snapshot's tag list instead of every item. Under the frame driver the
  monitors run crew, clocks, losses and close combat every second and the other four in rotation, and a deferred phase 7
  still runs the every-second four. A spread pass left half done over 0.5 s (slicer or driver off) is dropped, never
  finished with old reads.
- **Logs:** breach and fire key lines only for begin, →Unstaffed and →Contained (at most 3 per run); the damage-control
  line no longer prints 據點/下一圈.
- **Settings:** `patchclock` applies from the next round (window and labels); `mirrors` labelled "not used in 2.22.4";
  the new `<DamageFixes leakmemory>` switch (the leak give-up hold in the failure memory, allocation free); the retired
  `<Dispatch enabled>` warning uses the spec's text; `cwp_board legacy` names the 2.22.4 switches.
- **Old-path meter:** P1 counts only while the actuator is not running; the shared use is "P3 共用"; the A2 dispatch half
  is labelled P1.
- **Docs:** version 2.22.4; ARCHITECTURE's "While playing" with the frame driver and a section on state machines,
  incidents, the frame driver and the old damage paths; D11 narrowed to the five `Cadence.Due` sites; the design doc's
  2.22.4 status, state kinds, D10/D11; TESTING's 2.22.4 lines; VANILLA-NOTES; REFERENCES R45-R47; the package notes
  (NOTES-K1..K4) folded into the docs and removed.

### Second recheck (same switches)
- **One radio line per breach or fire:** once the board's 「…沒人走得開，誰能去？」 is said for a breach or fire nobody is
  on, the incident's own 「…現在沒人能去補／滅」 is not said after it (and the other way round). F3: 「工作板那句已說」.
- **A room left with no fire-team member** while another room has more than its share is no longer excused as
  「滅火隊滿了，先打別的房間」: its line and the I2 check report it again.
- **The order ask:** a question your teammate's bot could not say (you were busy, or the crisis cap) moves on to the next
  ordered bot the next minute, instead of the same bot trying again.
- **slicer=false and `cwp_board legacy`** run every outcome monitor every second, exactly as 2.22.3. With the frame
  driver, close combat is looked at every second too (its checks need it); the other four rotate.
- **Enemy vessel incident:** Assigned, Contained and Recovered are Watched 600/900/900 s again, as the spec says (an
  enemy that lingers past that prints the I2 line); D10's held states stay a player's order, downed and docked.
- **Second gunner:** in combat only the manned gun carries the ship stake; the second gunner stays a standby hand.

### Third recheck (same switches)
- **Breach and fire radio line comes first:** 「…現在沒人能去補／滅（why）」 is said as soon as nobody is free, before the
  board's 「…沒人走得開，誰能去？」, so you hear the reason (a fire with people near keeps its life-stake priority). The
  board's line only stands in when the incident's line could not be said. Each spell with nobody on it gets one line: a
  fire-team member downed later is reported again instead of going silent.
- **Robustness:** one incident feed that fails no longer stops the others, the ship mode or (with the slicer off) the
  board's decisions that second; the failing feed is named in the `[CWP 例外]` line.
- **Performance:** the fire team's "why nobody" reads no longer allocate every second.

## [2.22.3] - 2026-12-18

An in-game settings window, pressure evacuation that starts before a room turns deadly, closing the doors of a
flooding compartment to keep the dry rooms dry, and a cause for every important device that runs out of power. The
window is CWP's first client-side code; it lives only in the game client's build, so a dedicated server and a client
without CWP never see it. Evacuation and the door closing are offers and leases on the work board (Life and Ship
layers, priced in lives, every life equal, never a second casualty). **Players are counted but never assigned, never
shut in and never pushed by a door. Your orders always win.** The power diagnosis only names the cause; it changes
nothing.

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (the settings window, mod safety and the `ModConfigs` settings stay on).

**Tested: static checks only, never run in game.** Four packages built in parallel, an integration, then one review
round on the whole (see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125 (server and
client), binding check (server: 273 types, 1462 members; client: 306 types, 1555 members; none missing), patches all found
(98 on the server, 99 on the client: the pause-menu button is client only), structure of both builds, lint,
CWP100/CWP102/CWP200, XML, the settings key list and its labels (716 keys in three languages, no orphans), the digest
self-test, the replay tool build, the HarmonyX version check.

### What you notice
- **A settings window** (`<RuntimeFixes settingsmenu>`): press ESC; the pause menu has a **CWP 設定** (CWP Settings) button right after
  vanilla's Settings. Nine tabs (Overview, Board, Damage, Medical, Combat, Logistics, Comms, Compatibility, Advanced) and
  a search over every tab; each row shows its label in your game language (Traditional Chinese, Simplified Chinese or
  English), its range and its shipped value in the tooltip, when a change takes effect (now, next round, next launch)
  and a reset button. Changes wait in a list (green: changed, orange: back to the shipped value) until **套用** (Apply);
  **放棄修改** (Discard changes) drops them, closing the window drops them too. **全部重設** puts every setting back to its shipped value (the
  current file is kept as `settings.prev.xml`, unless it is an unchanged preset: then the earlier backup stays). Lists such as Profile, Job and Character are still edited in
  `settings.xml`.
- **Three presets** on the Overview tab and with `cwp_config preset`:
  - **原版** (vanilla): from the next round CWP's behaviour patches are off and the bots are vanilla bots. What stays:
    the settings window (to turn CWP back on), CWP's repairs of other mods' item definitions (相容修正), and the adapters
    for other mods, which stay bound but idle until a restart.
  - **平衡** (balanced): CWP's shipped values.
  - **全自動** (autonomy): balanced plus salvage of the cleared enemy sub (`<IncidentFixes salvage>`) and changing into
    combat gear at the monster alarm (`<GearFixes alarm>`).
  - Applying a preset keeps your previous file as `settings.prev.xml` (**上一份** / `cwp_config preset prev` swaps it
    back). The backup is not overwritten when the file didn't change or was an untouched preset, so applying the same
    preset twice never loses your own settings. The window shows the preset in force, with （已修改） when you changed
    something since.
- **Who can change settings in multiplayer:** only the host (the owner of a listen server, or the single player). Every
  other client sees the same window read-only, with the server's values. A dedicated server has no owner: its window is
  read-only for everyone; change it with `cwp_config` on the server console or in its `settings.xml`. Clients without CWP
  are never sent anything. A write that crossed another one is refused ("Settings were just changed by someone else and
  reloaded; apply again"). Every write is one `[CWP 設定]` line naming who changed what.
- **The master switch** (root `enabled`, the Overview's first row): off takes every CWP behaviour patch off at the next
  round start and takes CWP's objectives off the bots; chat requests are ignored while it is off. Turning it back on
  also takes effect at the next round start.
- **Evacuation before the room turns deadly** (`<ShipFixes evacuate evacmargin>`): a bot without a diving suit leaves a
  room when the crew-known time until lethal pressure is less than its walk out plus `evacmargin` (15) seconds. It is
  Life work: other work is put down (「[room]大約 N 秒後水壓致命，我先撤到[dest]！」), it goes for a suit or to a room
  that holds. A bot on a player's order stays and asks once (「…我還在照你的命令做，要我撤嗎？」). An evacuation that has
  started is kept until the bot is out of the room or the danger has stayed clearly lower for a few seconds, so a bot
  doesn't turn back and forth at the door.
- **Doors closed to keep dry rooms dry** (`<ShipFixes pressuredoors doorhorizon>`): once nobody unprotected is left in a
  flooding compartment, a crewmate outside closes its doors to the dry rooms (「[room]已經沒人了，關上[door]保住[dry]！」).
  A door stays open while anyone is still inside, coming out or passing through. **D3:** a door is never closed while a
  player is in the compartment, within 300 px of it or used it in the last 10 s; a player inside is told to get out (at
  most every 30 s). Nobody is sent to close a door while someone stands in the doorway. A door you open after the crew
  shut it is left open 45 s; a bot that opens it has it shut again after 5 s.
- **Why a device has no power** (`<ShipFixes starvedwhy brokenlink>`): an important device that is on but starved gets one
  orange line with one cause: no source, source down, overload, broken link (a junction box, relay or battery at or
  below `brokenlink` % condition), relay open, or unknown. Diagnosis only: nobody is sent and nothing is switched.

### Switches (defaults; false = 2.22.2)
- `<RuntimeFixes settingsmenu="true">`: the pause-menu button; on a server also whether anyone may use the window.
  Read once when the game or server starts (turning it off in the window doesn't lock the host out). Kept in a legacy
  round.
- `<ShipFixes evacuate="true" evacmargin="15">` (5–60 s).
- `<ShipFixes pressuredoors="true" doorhorizon="120">` (30–600 s: a room that turns deadly within this many seconds
  counts as flooding).
- `<ShipFixes starvedwhy="true" brokenlink="0">` (0–50 %).
- Root `enabled="true"`: the master switch (applies at the next round start).

### New console commands
- `cwp_config preset vanilla|balanced|autonomy|prev`: apply a preset, or swap `settings.prev.xml` back.
- `cwp_config` (get, set, reset, schema, import) now writes through the same service as the window, with the same
  `[CWP 設定]` line and revision.

### What to watch in F3
- `[CWP 設定] 房主 <name> 改了 N 項：key old→new…（預設組合：…）` for each write; `[CWP 設定] 拒絕…` with the reason;
  `[CWP 設定選單] 按鈕已加入暫停選單` once per session on a client.
- `[CWP 撤離] <bot>：<room> 約 N 秒後致命（走出去 a 秒，餘裕 b < 15）→ 去 <room> 拿潛水衣（人命 1，取代 …）`; `… 照玩家
  <name> 的命令留在 <room> → 只提醒`; red `… 來不及` when the pressure caught a bot on its way.
- `[CWP 撤離] <wet>一帶 已淨空 → 關門保乾：<door> → <bot>`, `… 保持開著：<who> 要從這裡出來|經過`, `… 不關：玩家 <name>
  …`, `… 關上後又被打開（<bot>）→ 5 秒後再關`.
- `[CWP 電力] <device>（<room>）缺電 N 秒：原因 <cause>（<blocker>）`.
- `[CWP 設定] CWP 已停用：本回合不掛 CWP 的行為修補（保留設定選單和相容修正）` and `… 已啟用：修補已重新掛上（n 個）`;
  while off, `cwp_compat` and the binding counts say 「本回合停用：修補已拿掉」.
- Round report: `設定：改了 N 次（M 項）、預設組合 x 次、拒絕 r 次｜目前：…`, `撤離 N 人（及時 a、來不及 b、危險先解除 d）、
  照命令留下 c 人`, `關門保乾 d（只喊 e 次、保持開著 f 扇門）`, `缺電：N 台（沒電源 …、不明 …）`.
- Self-check (`cwp_board check`, and once per round automatically) gains the groups 設定選單, 撤離 and 電力; only failures
  print.

### Known issues and approximations
- Approximations (marked APPROX in code, listed in ARCHITECTURE): **A15** a close job's ship stake is .05 × the people in
  the dry part plus its devices; **A16** `evacmargin` 15 s, and the evacuation's hold band (10 s above the margin for
  3 s); **A17** D3's 300 px and 10 s; **A18** overload above 1.02 × the grid's power, a source under 1 kW counts as down;
  **A19** a door waits at most 12 s for someone to leave its doorway.
- Starting an evacuation releases every lease but the bot's own needs, as the spec says, including a Carry or Treat on a
  casualty in the same room; the patient is not weighed and the walk out is timed at running speed, not dragging speed.
  Planned for a later version.
- A door shut by the crew and opened again through a "set_state" input (many subs' panels, motion sensors), with no
  player near it, is left open 45 s instead of the 5 s the spec gives a bot's reopening: vanilla does not record who
  used that input.
- Not seen in game yet: the button's place next to Neurotrauma's, the window at other resolutions, the multiplayer sync
  on the user's LuaCs build (a bind failure is a red `[CWP 相容]` line and the window stays read-only), whether the
  server binds the sync at load or only at the first round start (a window opened in the lobby before then waits 5 s and
  says the server didn't answer; 重試 asks again), the power causes on modded grids (不明 is a valid answer).
- The design's "pumps at 0/s" reason line is not in 2.22.3; it comes later with the starved-load response.
- On the server's own console, `cwp_config preset` shows its line twice (once from the log, once as the answer).
- A setting that a module caches at the round start applies at the next round even where the window says "now".

### For developers
- Client code: whole files under `#if CLIENT` in `Shared` (lint R28 keeps GUI types out of shared code); the source is
  parsed twice (server and client), patch lines found on one side only carry `[client]`/`[server]` in
  `tools/patchlist.txt`; both builds' structure is checked; `docs/MODULES.md` lists the client-only classes.
- `SettingsService` is the only writer of `settings.xml` (console, window, server sync), with one revision counter; the
  wire is `cwp.cfg.get|state|set|result` through LuaCs networking (reflection), owner-only writes, subscribers get each
  new revision.
- check-all adds the settings key list with its labels (`inspect settings`, `settings_labels.py`) and greps that only the
  allowed files write settings or use the pressure-door job source.

### Review fixes (same switches)
- The window's result line is in your game language (codes on the wire, words from the Menu texts), and so are a refused
  key's reason and a failed sync bind; the server's Traditional Chinese line stays in the log.
- A second open within a second no longer times out: the server answers a get that came too soon once the second is up,
  and "the server didn't answer" is logged only when this server never answered.
- Applying a preset no longer overwrites `settings.prev.xml` when nothing changed or the file was an untouched preset;
  全部重設 keeps the old file as `settings.prev.xml` and drops the old preset name; a UTF-16 `settings.xml` survives
  上一份.
- Turning `settingsmenu` off in the window no longer locks the host out at once: the server reads it at launch, as the
  label says.
- Turning CWP back on mid-round no longer lets chat requests be booked that the unpatched round would never carry out.
- The content fixes (相容修正) stay through the master switch, as the vanilla preset says; while CWP is off the binding
  and patch reports say so.
- Door closing: not given out while someone stands in the doorway (it was given and dropped every second); every door of
  an occupied compartment stays open, not only the ones on someone's way; a player in another room near a door is no
  longer shouted at; a door worked through "set_state" counts the player at it; a bot reopening a flood-rule door is a
  detail line under its own tag, a pressure door's a key line at most once a minute.
- Evacuation: a started evacuation holds (no turning back and forth), "in time" is counted when the bot got out, and the
  round line counts people, not episodes.
- The 領域規則 group is back in the round's automatic self-check; the evacuation self-check reads the destination and the
  route independently instead of the plan's own number.
- Whole-number settings step by 1 in the window; the zh-TW search hint, the vanilla preset's text (adapters for other
  mods stay bound but idle) and the legacy line (2.22.3 items) were corrected.

### Recheck fixes, round 2 (same switches)
- A fire door is no longer given out and withdrawn every second: someone in a flooding compartment withdraws only the
  flood rule's door jobs; a fire door job is withdrawn only when someone's way out crosses that door.
- "Someone in the compartment" now means someone in one of its rooms; a bot outside whose route crosses one door holds
  only that door, and the flood rule closes the others as before. When the flood rule leaves a door open only because
  someone is inside, F3 shows a detail line 「先不關（隔艙規則）」.
- A door left open because someone stands in its doorway is no longer closed by the old flood rule instead.
- A crew-shut door reopened while its last user is still the bot that shut it counts as that bot's only while the bot's
  path goes through the door; a remote panel's reopening is treated as unknown and left open 45 s. A player within a
  button's own interact distance (not only 100 px) counts as the one who pressed it.
- Reset all says, in its confirm and its result, that `settings.prev.xml` is left as it was when the file was an
  unchanged preset; the "unknown" refusal no longer shows Traditional Chinese in the English and Simplified Chinese
  windows.

### Recheck fixes, round 3 (same switches)
- A door kept open for someone in its doorway no longer stays open forever: someone on the dry side of it (awake or
  downed) or a creature no longer counts, since the closing door pushes them to the dry side; for anyone else the door
  waits at most 12 s and the old flood rule may then close it. A key line says so (「等 … 離開門口超過 12 秒」), and the live
  check reports a door that waits longer.
- The bot that just closed a door and is still standing beside it is no longer taken for the one who opened it again
  (a remote panel or a sensor): its finished path no longer counts as "going through".
- 上一份 (Previous) writes the backup first and `settings.xml` last, so a failed write never loses your current settings;
  the result says what was left on disk.

### Recheck fixes, round 4 (same switches)
- A crewman without a suit who is in a doorway on the flooding side (awake or downed) keeps the door open for as long
  as he is there; the 12 s limit no longer hands the door to the old flood rule, which would have pushed him into the
  flooding room. Someone in a hatch's opening (either side) also stops the close job from being given out, so no bot
  waits at the button forever. The live check now reports a door handed to the flood rule that nobody closes, and a
  closer waiting at the button for more than 12 s.
- A bot that goes back through a door it shut is recognised more often (5 s before it is shut again, not 45 s).
- A bot due to evacuate whose way out was too dangerous checks the way again every 3 s, so it still leaves early once
  the fire is out or the creature is gone.
- The fire rule no longer sends a second bot to a door a pressure close job is already closing.
- `cwp_reload` now updates open settings windows like an edit of the file does.
- 上一份 (Previous): a `settings.prev.xml` that can't be read (locked, no access) is reported as a read failure, not as
  missing.

### Recheck fixes, round 5 (same switches)
- Turning CWP off mid-round (or the Vanilla preset) stops CWP's work at once again, as in 2.22.2; only the removal of
  its patches waits for the next round. The load line says 「CWP 的動作已經停下，修補下一回合拿掉」.
- A door or hatch is no longer held open by someone its closing can't hurt: a crewman in a diving suit (either side),
  or one lying downed on the dry side. The close job goes ahead and the closer presses (F3 「照關：…」).
- A bot walking away from a door it just shut is no longer taken for the one who reopened it (a remote panel's opening
  is respected 45 s again).
- Evacuation and the forecast for closing doors come from the suit run: with `<SuitRun enabled="false">` F3 now says so
  once at the first flood, and the settings texts mention it.
- The live check no longer reports a door the flood rule leaves open on purpose (water not high enough yet, no free bot).

## [2.22.2] - 2026-12-18

"The core and the board as broker" (核心與工作板仲裁). The work board (since 2.21.0) becomes the one entry for crew work:
damage-control duties (sealing breaches, repairs, pumps) are now given out by the board and carried out by vanilla's own
objectives; the ammo keeper's box swaps and the post-battle work go through the board too. The board now prices work in
**lives**: a task is worth "how many more lives are saved by going now instead of a little later", minus the risk to
whoever goes, the post they leave, the stock used and the time; Life work is solved first, then the ship, then the rest,
each layer exactly (Hungarian). **Every life weighs the same (player = bot)**, and a rescue never creates a second
casualty. Also new: the enemy-vessel incident (detected → fighting → contained → cleared), a boarding party that covers
a player on the enemy sub, dragging a downed crewmate back from it, gunners firing at the enemy turret that is firing,
a post-battle checklist, salvage of the cleared enemy sub (off by default); a quiet console; settings kept in
`ModConfigs`; save and mod-safety warnings; adapters for other mods (Integrations); several medical fixes. Patches go
from 124 to 98 (vanilla methods 94 → 87).

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (mod safety, which only protects the save, and the `ModConfigs` settings stay on).

**Tested: static checks only. 2.22.2 has never run in the game or on a test server.** Four packages built in parallel,
each through check-all, an integration, then one review round on the whole (14 findings, all fixed, see "Review
fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125, binding check (268 types, 1449 members, none
missing), 98 patches all found, structure, lint, CWP100/CWP102/CWP200, XML, the digest self-test, the replay tool build,
the HarmonyX version check.

### What you notice
- **The board decides who does damage control** (`damageboard`, `<ActuatorFixes damage>`): each breach, broken device
  and pump to start is a task with a clock; the board sends whoever saves the most lives, and that bot runs vanilla's own
  seal, repair or operate objective. A bot already on site is not replaced by one far away.
- **Prices in lives** (`lives`, `layers`): the board compares going now with going 20/30 s later; Life work always comes
  before ship work, and ship work before the rest. Of two equally urgent tasks the near bot takes the near one. **The
  numbers are estimates** (marked APPROX; see "Known issues and approximations").
- **The rescuer's own risk** (`risk`): the way there and the site (pressure, drowning, low air, fire, radiation, enemies,
  our own turret lanes) count. A rescue risks at most a 20 % chance of death and never more than half the lives it saves;
  property work and salvage at most 1 %; nothing at all for what is already lost. When the risk on the way rises above
  1.25 × the cap for 2 s the bot backs out, says 「<room>太危險了（<reason>），我先退出來！」 and is not sent to that task
  again for 30 s.
- **Real walking times** (`paths`): vanilla's own path finder (the same routes the bots walk, CWP's avoid rules
  included); Life and ship work are timed at running speed.
- **Re-solve on events** (`events`): doors, breaches, flooding, fire, docking and turret lanes trigger a new solve, and at
  least every `solvemax` (5) s.
- **Dead letters** (`deadletter`): a Life or ship task with a clock that nobody can reach in time is named in red with
  its reason, e.g. `[CWP 工作板] 剩 45 秒，沒人能去：破洞@壓載艙B：太危險（水壓），沒有潛水衣的人`.
- **No more helm churn** (`helmhold`): the helmsman stays unless down, unfit, ordered, or taken by the board for
  something more urgent; with the players on another vessel someone goes to hold the sub.
- **The enemy-vessel incident** (`<IncidentFixes enemyvessel>`): an enemy sub within `range` (200 m) is one incident, and
  F3 tracks its state: detected → assigned → fighting → contained → recovered → cleared. A turret silent for
  `silentafter` (45) s with nobody at it no longer counts as able to fire.
- **Boarding party** (`boarding`): when you are on the enemy sub and it still has able enemies, the board sends
  `boardhands` (2) armed bots with you (suiting up when it isn't docked), 「我跟你上敵船，掩護你！」. Not while its turrets
  still fire; bots already out come home.
- **Rescue from the enemy sub** (`extract`): a crewmate or player down on the enemy sub is dragged home by an armed bot;
  a medic goes only under cover and treats in place or drags.
- **Gunners take the firing turret first** (`turretfirst`).
- **Post-battle checklist** (`checklist`): when the enemy sub is cleared, `[CWP 戰後] 敵船 X 已肅清 → 清單：補洞 a、抽水 b、
  治療 c、裝填 d、歸還護甲 e、拾回 f`; empty turrets are reloaded first, and everyone's watched small wounds are treated once
  (`<CareFixes postbattlecare>`).
- **Salvage of the cleared enemy sub** (only with `<IncidentFixes salvage="true">`, **off by default**): `salvagehands` (2)
  bots, within `salvagetime` (600) s, bring home its weapons, ammunition, medicine, diving suits and valuables (vanilla
  price `salvageminprice` 200 or more) and stow them. Never from a player or a crew member, never in a room with a downed
  enemy, only over a known route with at most 1 % risk; if an enemy shows up they stop and come home.
- **Medicine**:
  - why a remedy is missing is said (`missingwhy`): none aboard, kept for someone critical, watched, in a crewmate's
    pocket, locked or banned, unsafe, disabled by verification, not lowering the affliction…
  - self-care borrows a dose from a crewmate who carries one (`selfloan`; not while fighting);
  - remedies are chosen only if their effects really lower the affliction (`effectcheck`): e.g. no High-Grade Medical
    Kit on a stitched wound;
  - restocking medicine may start once the fight is contained; the "come to the bed" call (and every other instruction
    to a player) is made only while the player is aboard our sub or station, with no able enemy in the room and not hit
    by an attacker in the last 15 s (`nobedcall`).
- **Settings kept in `ModConfigs`** (`usersettings`): `ModConfigs/CrewWorkPriorities/settings.xml` overrides the shipped
  `priorities.xml`, so a mod update no longer overwrites your settings; `cwp_config set <section>.<attr> <value>`, and
  `cwp_config import <your edited priorities.xml>` moves old edits over.
- **A quiet console** (`logtiers`, `logfile`): by default only problems (red, orange, yellow) and key lines print;
  `cwp_log <area> detail` opens an area's detail lines; every line of every level is still written to
  `ModConfigs/CrewWorkPriorities/logs` (the last 10 files kept).
- **Speech limits** (`speechcaps`): one event, one line, one speaker. In calm the crew talks freely; only in a crisis
  (combat, boarded, sinking, an enemy vessel incident, contained ones included, or a Life/Ship dead letter) small talk stops and there are at most `botlines` (4) lines per
  bot and `shiplines` (12) per ship per minute; life, sinking and replies to players are exempt.
- **Mod safety** (`<SafetyFixes>`, on even in `cwp_board legacy`): mods enabled last time but not now are named in red;
  items in the save from mods that aren't loaded are listed and the save is copied to
  `ModConfigs/CrewWorkPriorities/backups` first (CWP never restores or deletes); every item CWP deconstructs or merges is
  logged (`cwp_items removed`).
- **Adapters for other mods** (`<Integrations>`): Neurotrauma, Enhanced Armaments, HaloWeapons, Deep Sea Warfare,
  Home & Harbor, Enhanced Immersion and Global Darkness each have one; at round start one line per adapter,
  `[CWP 整合] <mod> <version>：啟用｜事實：…｜修正：n｜未修：m` (or 「沒有啟用」). Fixes are in memory only, only for a
  clear defect against the mod's own declared intent, never balance, each logged and switchable. UNSC Hemostatic Foam
  is not patched: bots use it only on themselves.
- **Removed**: 2.21.3's melee coordination (the shooter follow, callbacks, flanking…, now vanilla's) and the gunners'
  far fire (`<FarFire>`, now vanilla's AI range) (SPEC M1/M2, no restore switch).

### Switches (defaults; false = 2.22.1)
- `<BoardFixes lives layers risk paths events deadletter damageboard jobs shadowappraise helmhold>` all true, `record`
  false, `solvemax` 5, `pathsperframe` 2.
- `<ActuatorFixes damage labels>` true.
- `<IncidentFixes enemyvessel boarding extract turretfirst checklist>` true, **`salvage` false**, `range` 200,
  `silentafter` 45, `boardhands` 2, `salvagehands` 2, `salvagetime` 600, `salvageminprice` 200.
- `<RuntimeFixes logtiers logfile speechcaps usersettings snapshot>` true, `botlines` 4, `shiplines` 12, `eventhold` 30;
  `<Logging detail="">`.
- `<SafetyFixes modlist unknownitems backups removals skippedoriginal>` true.
- `<CareFixes selfloan effectcheck missingwhy nobedcall postbattlecare>` true.
- `<CombatFixes gatecache>` true.
- `<Integrations neurotrauma enhancedarmaments haloweapons deepseawarfare homeandharbor enhancedimmersion
  globaldarkness>` true.
- Retired (M1/M2): `<CombatFixes meleeassist assistrange meleestick callback callbackhurt standoff standoffrange backoff
  flank flanktime retarget holdsee>` and `<FarFire>`; left in a settings file they do no harm and do nothing.

### New console commands
- `cwp_board why <bot name | task>`: why this bot does this, or why nobody does that task (the lives gained, what is
  subtracted, the runner-up; estimated terms say 「估計」).
- `cwp_board record on|off`: one JSON line per solve in `ModConfigs/CrewWorkPriorities/board/`, for the replay tool.
- `cwp_log [<area|all> key|detail|off]`.
- `cwp_config [get|set|reset|schema|import]`.
- `cwp_items removed [n] | unknown`.
- `cwp_med [stock <affliction|item>]`.
- `cwp_compat` now also lists skipped vanilla originals and the adapters' fixes and open items (only for mods you have).

### What to watch in F3
- At load: `[CWP 相容] 綁定 N/N` (green), one `[CWP 整合] …` per adapter, `[CWP 設定] …`, and `[CWP 模組安全] …` if any.
- The board: grant reasons end in `｜人命層` / `｜船層` / `｜其他層`; red `[CWP 工作板] 剩 X 秒，沒人能去：<task>：<reason>`.
- The enemy sub: `[CWP 事故] 敵船 X：交戰中 → 壓制、未肅清（…）`, `[CWP 登艦] …`, `[CWP 救援] P 倒在敵船 …`,
  `[CWP 射界] 優先打敵船砲塔：…`, `[CWP 戰後] …`, `[CWP 拾回] …`.
- The actuator: red `[CWP 執行器] DamageDuty 退回舊路徑（…）` (that kind went back to the old way for the round).
- Audits: `[CWP 稽核] <room> 淹過一半：<bot> 有空、有損管任務能接卻沒派`, `[CWP 掌舵] 換手太快：…` (only when there really
  was no reason).
- The round report `[CWP 回合]`: the board (solves, dead letters, 派工比對, path cache, helm changes), the actuator (damage
  duties done, stalled, withdrawn, too dangerous, unreachable), the console (printed/skipped), speech
  (said/skipped/exempt), `事故：敵船 N（察覺→壓制 中位 X 秒、→肅清 Y 秒；登艦 a、拖出 b、救回 c）`, salvage, item removals,
  missing-medicine reasons, performance.
- `cwp_board check` (failures only) has four new groups: 工作板經濟, 執行器與戰後, 敵我、補丁與敵船, 紀錄、設定與相容.

### For developers
- New parts: `Board/Execution` (actuator, failure memory, labels), `Board/Chart/PathCache*`, `Board/Risk/HazardMap*`,
  `Board/Jobs/BoardJobs`, `Board/Incidents/IncidentBook`; pure `Domain/Scheduling` (`Value`, `Risk`, `Stake(s)`,
  `ClearingHouse.Layers`, `Weights`) and `Domain/Machines/Incident*`; `Foundation/Diagnostics/Log*`,
  `Foundation/Safety/*`, the config schema and `UserSettings`; `Integrations/<mod>/`.
- Patches 124 → 98: M1/M2 deleted, M3 one weapon-choice postfix and one turret-policy prefix, M4 same-method merges
  (`GetNodePenalty` 5 → 1 and others).
- New lint rules R14–R26 with ratchets (`tools/ratchet.txt`); `docs/REFERENCES.md` lists every source (R1–R21).
- The replay tool `tools/replay` reads `cwp_board record` files and recomputes with the mod's own Domain code.

### Review fixes (same switches)
- A bot already on site is no longer replaced by one far away: "later" is measured from the task's fastest bot (`lives`).
- Salvage no longer withdraws its job once the item is picked up, so items really get home; an ammo swap no longer
  withdraws itself because of the box it reserved (`jobs`).
- A boarding or extraction that ends for danger or because the enemy fires again brings the bot home instead of leaving
  it out as a reinforcement (`boarding`, `extract`).
- The multiplayer respawn shuttle is no longer taken for an enemy sub (`enemyvessel`).
- Enemies aboard the enemy sub count in the rescuer's risk (`risk`).
- With stay-inside on, the path cache no longer records the way to the enemy sub as unreachable (`paths`).
- Life and ship work is timed and exposed at running speed (`paths`, `risk`).
- Ship work with no life at stake gets the 1 % property cap, not 0; the "free but not sent" audit reads the board's own
  verdict (`risk`, `damageboard`).
- Routine bare "[CWP]" lines (awareness, sonar, tidying…) are detail, not key, and the awareness lines belong to the
  comms area (`logtiers`).
- A helmsman taken by the board for something more urgent, ordered or unfit no longer counts as churn (`helmhold`).
- `cwp_compat` lists fixes and open items only for mods you have (`<Integrations>`).
- An unfilled second boarding place is not a dead letter and no longer holds back "recovered" or post-battle medicine;
  one dead-letter line per boarding team; "人手都在更要緊的事" counts the bots already at work (`deadletter`).
- A detected enemy sub whose turrets can't fire for 20 s counts as contained, so a player who boards alone gets cover;
  an unstaffed enemy sub is not calm (`enemyvessel`).
- Deep review 1 (board and damage control):
  - A life or ship job nobody can reach before its clock stays urgent and becomes a "來不及" dead letter, instead of
    dropping to idle-time work until the clock ran out; the CPR runner's run no longer counts the delivery twice (`lives`).
  - A breach that sinks the sub counts everyone aboard even when its room is empty; idle pumps count the sub while it
    sinks; a reactor meltdown, power loss and a broken pump weigh more than an ordinary device; boarders no longer count
    as lives to save; crew in a docked shuttle count aboard (`damageboard`, `lives`).
  - A stunned or cuffed bot no longer makes the path cache mark every route of its class unreachable (`paths`).
  - The board re-solves on time for a draft and for a holder's lapsed grace, and when a waiting task's chance starts to
    fall; opening or closing an ordinary door no longer forces a re-solve (`events`).
  - A bot pulled out as too dangerous isn't given the same task again within its cool-down; the risk abort counts
    players aboard as the grant did (`risk`).
  - Damage control: a device a player is repairing is left to them (no fake "done" every second); a device the triage
    set aside isn't given back to the same bot; fetching the welder or a tool no longer ends a seal or repair as stalled;
    a duty vanilla holds at priority 0 is handed on after the dispatch's hold (`damageboard`, `damage`).
  - Salvage: at most `salvagehands` bots at once; the item is carried into a container on our sub chosen at the grant
    (none: no trip, never dropped on the wreck); a bot with full pockets isn't sent; heavy suits only over a dry route
    inside; the walk home counts as progress (`salvage`).
  - Ammo: the keeper's top-ups and merges leave a board swap's reserved box and loader alone; a swap that lost its box
    to another grant in the same solve is let go at once (`jobs`).
  - Battle armour: a cleared wreck no longer hides a second hostile sub behind it (`checklist`).
- Deep review 1 (combat and runtime):
  - Our turrets hold fire when one of ours is in the line aboard the enemy sub, not only out in the water (`turretlane`,
    `playerguard`, the turret margin).
  - The enemy sub goes to "交戰中" only with a turret able to fire: our own shots at an unmanned sub, the boarding party's
    own fight aboard and a bandit hiding in a cleared wreck no longer pull the boarders home; an assigned sub no longer
    drops back to "察覺" every minute (`enemyvessel`).
  - A patient already dragged out of the enemy sub is carried home when it fires again, not dropped in the water; an
    unarmed medic isn't sent to a patient in the water with armed enemies within 30 m (`extract`).
  - A boarding sortie held by stay-inside stays inside (the journal no longer calls it a player's order); turning
    `boarding` or `extract` off mid-round ends the sortie within seconds; a sortie kept out after its lease ended comes
    home when its enemy sub fires again (`stayinside`, `boarding`, `extract`).
  - Calm chatter no longer uses up the crisis caps, and the reactor meltdown, "the fire is too big" and room air or
    pressure warnings are never dropped by them (`speechcaps`).
  - The log file is written at round end and on reload or shutdown (`logfile`); a client that also has CWP no longer
    writes the mod snapshot or prints the server's missing mods, and a manager who reconnects is told again (`modlist`).
  - Less work per frame: departure fuel reads the item snapshot and the stock list is spread over frames (`snapshot`),
    unknown save items are looked up in one table, one path lookup per bidder.
- Deep review 1 (foundation, consistency, spec):
  - Room air and pressure, station flooding, an escort's "X is down / out of air / poisoned, back to the sub" and the
    reinforcement call are life lines the crisis caps never drop; a room's air or pressure warning that could not be said
    is tried again every 5 s. A repair's or pump's retreat line is capped unless the sub is sinking, and a contained enemy
    sub still counts as a crisis for speech (`speechcaps`).
  - An instruction to a player out of place is dropped for every such line, not only the bed call (`nobedcall`).
  - A failed reload of `priorities.xml` prints in orange once (and the success line in green); a red line is never cut by
    the console's per-second budget; a log file that stops working says so (`logtiers`, `logfile`).
  - Mod safety: the missing-mods message reaches a manager in the lobby too and once more at the first round start; a new loss
    of the same mods gets a new backup (the old backup is named otherwise); an unreadable character data file no longer
    stops the scan; the server messages to English managers no longer carry Chinese separators.
  - `cwp_config`: root attributes, `<Logging detail>` and `<Board kinds>` can be set; `RuntimeFixes.usersettings` is refused
    (only the shipped file holds it); `import` takes child lists (`<Escort><Carry>`), skips an older version's default
    `<Board kinds>` and removed keys, and names what it imported and what it left; a removed key is noted once, marked
    （使用者設定） when it is in your settings.xml.
  - `cwp_board legacy` and a mid-round `<Integrations>` change apply to the mod adapters' facts at once.
  - The risk lines name the hazard in the speech language (no Chinese words or cap numbers on an English server).
  - The board's own appraisals (damage duties, boarding, salvage, ammo swaps) now pay the sole-skill surcharge and the
    absence cost too, and the risk abort uses the same total; an ammo swap through a hazard is held to the 1 % property
    cap (`risk`). The keeper makes ammo again, and medicine is really made, once the enemy sub is contained
    (`checklist`, `postbattlecare`).
  - Round report: sampled timing of the hottest patches, item moves per minute, and the damage-control regressions
    (a welder switching breaches, a repair before waiting breaches, a second pump waiting) by name; the journal names a
    CWP objective by its own name, not its crew-list label. `tools/digest.py` reads the `cwp_*.log` files (`--latest`).
- Deep review 2 (recheck):
  - Salvage: diving suits, turret ammo boxes and two-handed items are taken when the bot's hands or suit slot are free
    (or what it holds fits a pocket); an item nobody could take now no longer holds a salvage hand (`salvage`).
  - Our turrets hold fire for crew aboard the enemy sub only; a diver inside a wreck, ruin, beacon or outpost behind the
    target no longer silences them (`turretlane`, `playerguard`).
  - Mod safety: one backup per save and set of missing items (no new copy after every save while an unused owned sub
    keeps them); the message says vanilla deletes them at the next save after loading them.
  - The departure check no longer misses an item removed while the stock list is read over several frames (`snapshot`).
  - A failed reload of `priorities.xml` is tried once more quietly before it is reported (a file still being saved), and
    is no longer reported again every 30 s when `settings.xml` had changed.
  - The ammo keeper's job started after a battle ends when the enemy fights again, boarders come aboard or damage control
    starts (`checklist`).
  - Round report: "repair before waiting breaches" counts breaches with no hand at all, not open hand slots.
  - A boarding or extraction escort kept out after its lease ended is called home when its enemy sub fires again even
    when it is far out in the water.
- Deep review 3:
  - A cleared enemy sub whose hostile sits at a turret without firing counts as contained again, as in every other state
    (it was treated as a fight with no end, so a downed crewmate aboard was not dragged out) (`enemyvessel`).
  - An extraction escort dragging a downed crewmate home in the water is no longer called back (and the patient dropped)
    when the enemy sub fires again.
  - The ammo keeper's and the medicine maker's after-battle jobs keep running once the enemy sub is cleared (`checklist`,
    `postbattlecare`).
  - Our turrets also hold fire for crew inside a wreck, ruin or outpost room that is open to the sea (a breach, a broken
    wall, an open hatch) (`turretlane`, `playerguard`).
  - Mod safety: when the same missing items are seen again, the message says the save still holds them and enabling the
    mods is enough; the earlier backup is only the fallback (copying it back loses the rounds since).
  - Salvage now actually works: the trip may leave our sub (the bot swims over, takes the item, also from a dead enemy's
    body, and swims back) and is not called home as stranded; an item every bot just failed on no longer holds a salvage
    hand; a bot with two things in its hands takes a two-handed item only with two free pockets; the "can anyone take it"
    check is cached (`salvage`).
- Deep review 4:
  - An escort whose charge died out of the enemy sub is called home when that sub fires again, as before (only a living
    downed crewmate being dragged home keeps his escort out).
  - Salvage: a bot reaching the item from the water at a breach goes on inside before taking it (it floated there until
    the trip stalled); it checks again just before the pickup that it can take the item without dropping anything (the
    diving gear it put on for the way can fill a pocket); a trip whose way home fails keeps the item and the bot comes
    home with it (it was dropped in the water or the wreck) (`salvage`).
  - A gunner aimed at an enemy sub's firing turret that terrain hides lets it go for 10 s after 2 s without a good shot
    and fires at what vanilla picks instead (it stayed aimed and silent) (`turretfirst`).

### Known issues and approximations (marked APPROX)
- Every number of the cost model is an estimate: the linear success ramp and margin, the default stakes, ship-loss
  shares and device lives, every risk term, the sole-skill surcharge, casualty rates, stock reserves, one representative
  bot per class for paths, running speed for Life and ship work, the layer-by-layer trade-off, a pickup chosen per bot,
  the room-graph estimate until a path is known.
- While stay-inside is open, the board treats every outside leg as barred (boarding and extraction have their own rule);
  conservative, and with `stayhold` 30 s against `silentafter` 45 s it should rarely matter.
- A salvage trip takes one item; ammo swaps are on the board, recharging still picks its own bot. Heavy diving suits
  are salvaged only over a dry route inside (vanilla drops a wet walk while carrying one); across water: 2.22.7.
- Door events: a door counts as "openable" by vanilla's access test without its button side, so a door with one button
  only is treated as openable from both sides (its routes refresh every 120 s); the side-aware test: 2.22.3.
- Neurotrauma capabilities are declared but nothing reads them yet; the same for the adapters' declared hazard sources
  (HazardMap's radiation and fire terms don't read them) and affliction aliases (the medical code doesn't): 2.22.3.
- The welding-fuel stock term (C) is computed but no module records a welding-fuel stock level yet, so it is 0: 2.22.4.
- Damage-control regression counters: "welders zeroed" (a seal lease ending with an empty welder) is not counted yet;
  the three others are approximate (a repair while 2+ breaches have no hand; a pump while another pump's offer has none):
  2.22.4.
- `cwp_config import` can't tell an older version's default from your own value except for `<Board kinds>`; review the
  imported list it prints.
- The dispatch's 派工比對 still has its own line, not folded into the board's.
- How the crew-list order icons (`labels`) look on a client is unverified.
- **Please watch in play**: the enemy-vessel timeline, boarding and extraction end to end, turret-first, risk aborts,
  welders flipping between rooms now that damage control is on the board, two bots at one device, pumps restarted again
  and again, and every `[CWP 稽核]` red line.

## [2.22.1] - 2026-12-17

Includes the 2.22.0.1 and 2.22.0.2 hotfixes (their sections follow). Pressure evacuation moves to 2.22.3, after the 2.22.2 core.

"Home port autonomy" (母港自主). While the sub is docked at your own Home & Harbor outpost no countdown is running,
so it is the cheapest time the crew will ever have. Instead of standing around while you craft and research, the bots
now spend it on what the next trip and your own work need: the sub's stock, the outpost's spares and storage, and
bringing you materials when you ask in chat. Work is ranked by value on the work board like all 2.21+ work; when
nothing is left they say so once and rest. **Players always win**: a bot never takes what you hold, what is in a
container or machine you have open, or what you (or a machine you ran) put down or made in the last two minutes. This
version comes before the pressure evacuation planned in the 2.22 design, which moves to 2.22.3.

Every behaviour has its own switch in `<HomeFixes>` (true = new, false = 2.22.0), all on by default, and
**`cwp_board legacy` still puts the whole round back to 2.20.7**.

**Tested: static checks only. 2.22.1 has never run in the game or on a test server.** Four packages built in parallel,
each through check-all, an integration, then one review round on the whole (17 findings, two of them duplicates: all
fixed, see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125, binding check (252 types,
1421 members, none missing), 119 patches all found, structure, lint, CWP100/CWP200 (14 domains, 100 stage notes), XML,
the digest self-test.

### What you notice at the home port
- **One bot stays aboard as the watch** (reactor, fire, leaks) when you have 2 or more fit bots; the reactor warden counts
  as the watch. It says once 「我留在船上值班，有事叫我。」. Everyone else may work in the outpost.
- **The sub is restocked to targets**: diving suits = crew + 1, oxygen tanks = 2 per suit (half full or better), welding
  fuel 2, extinguishers 2, spare fuel rods 2 per reactor, battery cells 1 per crew member (`<HomeStock>`). In order: loose
  items aboard are shelved, the outpost's spares above its own reserve are carried over, then the rest is crafted at our
  own fabricators (never a resident's workstation, never a fabricator you have open or used in the last 2 minutes), never
  using materials a life-critical target (suits, extinguishers) needs. Oxygen tanks are not crafted: vanilla's recipe
  makes an empty tank.
- **The outpost is looked after**: its oxygen and fuel machines are kept at 2 spares each + `<Home reserveoxygen
  reservefuel>` + 1.5 × what this stay used, a pocketful per trip; surplus from the sub (beyond the targets) is moved to
  the outpost's storage; loose things on the outpost floor go back to its cabinets; vanilla's "clean up" that picks up
  and drops the same item over and over no longer spins; what a resident is repairing is left to them.
- **A deconstruct bin**: `cwp_storage decon <cabinet id>` marks a cabinet; what you put in it is taken to the nearest
  idle deconstructor and the output is shelved. Nothing else is ever deconstructed, and bots never put anything into it.
- **When the work is done they rest**: 30 s after the backlog empties a bot says 「家裡的事都做完了，我們先休息，有事叫我。」
  once and the free bots rest in their idle room (or the largest dry room near the dock) until new work comes.
- **Docked summary** (console, `cwp_home`, `!狀態`, one radio sentence per stay): `[CWP 母港] 停靠 N 分｜值班 …｜做完 …｜
  還缺 …｜要你決定 …｜要求 …｜待辦 …`.
- **Departure**: on the recall the outpost's work stops, a bot carrying the outpost's things puts them back there first,
  and the readiness list adds 「家裡補不到：…」 and 「補給中：…」.

### Asking the crew for things in chat
Start the line with `!` or `！` (full-width works everywhere; Chinese verbs need no space; the count may be `5`, `x5`,
`×5` or full-width). Item names may be the server language's name, the English name or the identifier; `<HomeRequests>`
adds your own aliases. If it isn't clear which item you mean you get a private message listing the candidates.

| Command | English | What happens |
| --- | --- | --- |
| `!拿 鋼 5` (`!拿鋼5`, `!要 鋼 5`, `!送 鋼`) | `!bring steel 5`, `!get steel x5`, `!fetch`, `!give` | A free bot brings 5 steel from the sub or the outpost (nearest first): into your inventory, else into the idle fabricator you have open, else at your feet. At most `requestmax` (20) at a time. |
| `!做 潛水衣 2` | `!craft divingsuit 2`, `!make` | Crafted at our fabricator and brought to you when done. The reply says when it uses a life-critical material, that runs are capped at 5, or that every fabricator is busy. |
| `!缺` (at a fabricator), `!缺 潛水衣` | `!need`, `!missing` | Brings what the recipe lacks, into the fabricator's input while it is idle. |
| `!取消` | `!cancel` | Drops your open requests. |
| `!狀態` (`!家裡`) | `!status`, `!home` | The docked summary and your open requests, privately. |
| `!說明` (`!?`) | `!help` | The commands, privately. |

Naming a bot: `!Brady 拿 鋼 5`, `!拿 鋼 5 @Brady`, or `Brady; 拿 鋼` / `Brady；拿 鋼` (without `!` only when the name
before the semicolon is one of our bots, so ordinary chat like 「好；要先補氧氣」 is left alone). The host can also use
`cwp_home bring 鋼 5`. With CWP's client Lua running, leaving a recipe selected at a fabricator for 6 s (`fabdwell`)
brings its missing ingredients by itself; switching to another recipe or walking away withdraws it.

### Switches (false = 2.22.0)
`<HomeFixes loop watch rest requests fabhelp playerfirst fabseen stock craft deconbin surplus stationstock stationtidy
summary departure>`, with the numbers `settle` (20 s), `busyabove` (30), `jobpriority` (24), `restafter` (30 s),
`deliverpriority` (45), `playerhold` (120 s), `fabdwell` (6 s), `requestmax` (20), `surplusmargin` (1). New elements
`<HomeRequests>` (aliases) and `<HomeStock>` (targets, `stationkeep`, `maxjobs`). The board kinds `keep`, `deliver` and
`restock` are in `<Board kinds>`. All listed in the round-start line and turned off by `cwp_board legacy`.

### New console commands
- `cwp_home`: mode (不在家 / 剛靠港 / 停靠中 / 有狀況 / 準備出港), the watch, the backlog, the open home jobs and who holds
  them, rest, the docked summary; `cwp_home bring <item> [n]` asks for the host's character.
- `cwp_storage decon [<id> | off <id>]`: list, set or clear the deconstruct bin.

### What to watch in F3
- `[CWP 母港]` one line per mode change, the docked summary, the rest line; `[CWP 玩家要求] #N …` for every request and
  how it ended; `[CWP 庫存]` when a target is met, being filled or can't be filled; `[CWP 哨站]` for the outpost's
  carries; `[CWP 收納]` once per item per stay at home.
- New invariant monitors (red `[CWP 稽核]【不變式】`): I6 庫存有路 (a sub target short for 60 s with nobody on it), I9 在家不閒
  (a free bot idle while there is home work), I10 留船值班 (no watch aboard while docked), I11 有求必應 (a request not
  answered within 3 s), I12 不拿玩家的東西 (a home job picked up something the take gate refuses).
- `cwp_board check` has four new groups: 母港, 玩家要求, 庫存目標, 哨站. Only failures print.

### For developers
- New: `Logistics/HomeLoop` (`HomeLoop`, `HomeJobs`, `SubWatch`, `HomeBacklog`), `Logistics/Harbor` (station spares,
  surplus, tidy, departure put-down, summary), `Teamwork/Requests` (`PlayerRequests`, `AIObjectiveDeliver`),
  `Work/StockTargets` (`StockTargets`, `DeconBins`), `Crew/Ledger/TakeGate`, `Domain/Home` (chat grammar, item matching,
  stock targets, the player-first rule, home values; pure). Home work is published only through `HomeJobs.Publish` onto
  the board kinds Deliver and Restock. See [ARCHITECTURE](docs/ARCHITECTURE.md#home-port-autonomy-2221).
- Patches 116 → 119: `Inventory.PutItem` prefix (I12, read-only), `AIObjectiveCleanupItems.ObjectiveConstructor` and
  `AIObjective.OnAbandon` postfixes (the cleanup spin).

### Review fixes (same switches)
- Bots never choose the deconstruct bin as a place to store things (before, a tidied suit or tank could be deconstructed).
- A fabricator's or deconstructor's input, and a running machine's output, is neither stock nor something to shelve: the
  stock jobs no longer pull your ingredients or deconstruct queue out of a machine.
- A full-width `；` in ordinary chat is no longer read as a command; without `!` only "OurBot；…" counts.
- Your own request lifts the two-minute hold only on what *you* made or moved, never another player's fresh output.
- What a bot delivered into an input or at your feet counts as yours (held for `playerhold`), so it isn't tidied away.
- `!做` output is really brought to you; the planner's notes are said on success; with the board off the reply says it
  will wait at the machine.
- 2.22.0's one-at-a-time station restock stands down only while the board really takes Restock jobs (not under
  `cwp_board off|shadow` or after strikes).
- Oxygen tanks are no longer crafted toward the target (vanilla makes them empty, so the gap never closed and all the
  aluminium was used); any target whose make comes out unusable is skipped and says so.
- Automatic fabricator help is withdrawn when you change recipe or leave the fabricator.
- A player's delivery is not held back by the outpost's hands cap, and a bot on a home chore may take it (60 s behind a
  free bot), so 「大家都在忙更急的事」 is no longer said while the crew tidies.
- I12 judges only pick-ups made by a running home job; vanilla's own fetches (a suit's oxygen, refuelling) are not
  reported as player-first violations.
- The overhaul backlog counts only devices some bot could take, so a device nobody is skilled for no longer keeps the
  crew from resting.
- A delivery gives up after 5 minutes of actually working on it (not counting time parked); one failed walk no longer
  sends it back after a later walk succeeded; a load returned for any reason but you walking away says the real reason
  and is tried once more.
- The 母港 matrix row is Partial (with the switches that are off) instead of Ran when packages are off; 應對 is always
  Partial (no plan for an attack on the outpost; research and residents' workstations untouched).
- `cwp_home` 「做完」 counts finished outpost carries; I6 prints a target at most once per docking.

### Known issues
- Nothing here has run in the game. The thresholds (`settle` 20, `busyabove` 30, `jobpriority` 24, `deliverpriority` 45,
  `playerhold` 120, `fabdwell` 6, `restafter` 30, the 60 s chore penalty for deliveries) are reasoned, not measured.
- An attack on the outpost has no plan of its own; the outpost's research and the residents' workstations are not used.
- Things a bot left at your feet are held for `playerhold` (120 s) only; after that the floor sweep may shelve them.
- A `!做` order with several runs is brought as the outputs become free; outputs still in a running fabricator wait,
  and a delivery that never finds its output is dropped after 10 minutes with a line.
- Vanilla's own fetches (oxygen for a suit, the reactor's fuel, extinguishers) still don't ask the take gate, so they may
  take an oxygen tank you just put away; I12 doesn't report those.
- Pressure evacuation and loads starved of power for other reasons than the reactor move to 2.22.3.

## [2.22.0.2] - 2026-12-17

Hotfix from the second 12-17 game (K-01 Nautilus against an enemy sub): the captain fired our only pulse laser at the
enemy and hit a crewmate welding outside the hull; the bots sent to save her got stuck outside and then stood in front
of the muzzle again (the beam hit the downed welder and her rescuer 35 times in a minute). Every change has its own
switch (false = 2.22.0.1), all on by default, and `cwp_board legacy` still puts the whole round back to 2.20.7.

**Tested: static checks only.** Nothing in 2.22.0.2 has run in the game or on a test server; it was reasoned from the
12-17 server log, the K-01 sub file and the decompiled vanilla code. check-all: four builds against game 1.15.40.0 and
LuaCs 1.0.125, the binding check, 121 patches on 92 methods all found, structure, lint, XML, the digest self-test.

### Fixed
- **A player's turret no longer fires through our own crew.** When a player fires a turret of ours and a crewmate of
  ours (alive, downed too) is out in the water anywhere along the shot (the barrel's direction, the round's whole
  reach, its spread), that one shot is not launched: no ammo or power spent, the charge kept, and the next press fires
  as soon as the lane is clear. The player gets a server message saying who is in front of which turret (at most every
  4 s; the first one says how to turn it off). Vanilla launches every turret shot on the server in `Turret.TryLaunch`,
  so the hold needs no client and nothing goes out of sync. Switch: `<CombatFixes playerguard>` (set false to fire anyway).
- **Bot gunners check the real shot when they fire.** The gate before a bot gunner's shot looked only along the line
  from the turret to the target's centre and 2.5 m past it. On 12-17 the bot gunner on the same pulse laser hit the
  welder outside: the laser is a beam that flies on far past a miss, a bot fires once the barrel is within 10° of its
  aim, and a crewmate just out of a breach still counts as inside the sub in vanilla (within 1.5 m of a gap), so the
  gate skipped her. Now the shot is checked again at launch against the barrel's actual direction and the whole reach.
  Switch: `<CombatFixes turretlane>`.
- **Crew keep out of a manned turret's lane.** A turret of ours that is being fired, charging or (a bot) aiming has a
  lane: from the turret along the barrel, `lanerange` (100 m) long, `lanewidth` (1 m) wide plus the round's own body
  and its blast radius (the pulse laser: 1.5 m), wider with the spread. Crew are tested by every limb's collider, as the
  game tests hits; crew inside an intact room are behind a wall and don't count. A bot outside whose body is in a lane
  re-plans (outside waypoints in a lane cost as much as lethal pressure), tells the player at that turret
  「[player]，我在砲口前面，先別開砲！」 (once per 30 s), and unless it is rescuing, escorting or cutting its way in goes
  back inside (「我在砲口前面，先回船內！」). Switches: `<CombatFixes muzzlelanes lanerange lanewidth>`.
- **Rescues wait for an unguarded lane.** An outside rescue or CWP's reinforcement for a crewmate lying in the lane of a
  turret without the guard (a player who turned `playerguard` off) waits, and the nearest bot asks the gunner on the radio
  to hold fire; with the guard on the rescue goes, and the rescuer says 「[player]，我要出去救 X，先別開砲！」.
  Switch: `<CombatFixes lanerescue>`.
- **The stay-inside window also keeps welders in.** On 12-17 the welder went out while the window was open: vanilla's
  welder steers by hand in water (straight at the gap, then along it), with no waypoints, so 2.22.0.1's rule on outside
  path nodes never saw it, and the wall section had been shot through. Now, while the window is open, a bot welding an
  outer breach in water whose body leaves the room is steered back to the room's middle first. Switch:
  `<CombatFixes stayholes>`. The exemption that let rescuers out is now labelled for what it was: CWP's own
  reinforcement (「增援 X（船員自己派的…）」), not 「玩家的命令」.
- **A stuck outside stretch is avoided.** Two bots, one of them dragging the other, spent over three minutes at the same
  outside waypoints of K-01 (0.1–0.4 m under the sloped hull plating, right under the lower-left pulse laser) on their
  way to four different entrances. Now, when a bot outside gives up on a stretch after re-planning did not help, every
  outside route avoids that stretch for `edgememory` (300) seconds unless there is no other way, so the next entrance
  and a drag back aboard go round. Said once: [CWP 卡住] … and 「這邊過不去，我換條路回船！」. Switches:
  `<ShipFixes outsideedge edgememory>`.

## [2.22.0.1] - 2026-12-17

Hotfix from the 12-17 game (an enemy-submarine mission). Every change has its own switch (false = 2.22.0), all on by
default, and `cwp_board legacy` still puts the whole round back to 2.20.7.

**Tested: static checks only.** Nothing in 2.22.0.1 has run in the game or on a test server; it was reasoned from the
12-17 server log and the decompiled vanilla code. check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125, the
binding check, 117 patches on 90 methods all found, structure, lint, XML, the digest self-test.

### Fixed
- **The enemy submarine's crew counted as ours.** CWP treated "a second main sub" as PvP and then counted both teams as
  its crew. But an enemy-submarine mission also fills that slot (vanilla `SubmarineEncounterMission` sets
  `Submarine.AnotherMainSub`), so on 12-17 CWP handed the enemy crew sidearms, sorted their pockets, gated their turret
  fire, treated them as patients and never counted them or their sub as a threat (the round-start self check said so:
  「近身協同（Team2）…被當成船員」). Now both teams count as ours only in a real PvP round. Switch:
  `<CombatFixes encounterteam>`.
- **Nobody goes outside while an armed enemy sub is near.** Two welders were shot dead outside the hull by the enemy
  coilgun. Vanilla welds hull breaches from inside; they got out through vanilla's find safety, which lets a bot in a
  diving suit take a path through the outside. Now, while a hostile craft with a working turret is within `stayrange`
  (80 m), or our crew was shot from a hostile craft in the last `stayhold` (30) seconds, no bot path leaves the hull,
  bots already outside are called back in (「敵船在開火，我先回船內！」), and CWP's outside welding waits. Exempt: a
  player's escort order, an outside rescue of a downed crewmate, and a bot cutting its way back in. The console says when
  the window opens and closes ([CWP 不出艙]). Switches: `<CombatFixes stayinside stayrange stayhold>`.
- **Giving up good gear no longer leaves the giver much worse off.** On 12-17 a bot took off its Combat Engineer suit for
  a crewmate and ended up in a cook's outfit (rating 19.8 → 2.8). Now a bot yields an item only if what it changes into
  is about as good (it loses at most 25 % or two margins), or, when it isn't front line, if the other gains at least
  twice what it loses. It also doesn't yield an item that would then be kept for a front-line fighter (who on 12-17
  never took it), and others don't count an item kept for a fighter as theirs. The console says why
  (「X 不把 … 讓給 Y：…（fairyield）」). Switch: `<GearFixes fairyield>`.
- **A bot brings a diving suit to a player who has none.** On 12-17 the captain died of pressure without a suit; the
  buddy-aid errand only started once the room was already lethal and found no suit with a tank. Now, when a conscious
  player on our sub has no diving suit worn or carried and their room is lethal or will be within `playersuitahead`
  (120) seconds, the nearest free bot fetches a suit, puts an oxygen tank in it if it has none, and gives it to the
  player (into their inventory, else at their feet). One bot per player, through the usual buddy-aid errand; it never
  takes a suit from anyone. Radio: 「[player]，你沒有潛水衣，我去拿一件給你！」. Switches:
  `<ShipFixes playersuit playersuitahead>`.

### Not changed, noted
- An intact or damaged wall section stops projectiles until it is fully destroyed (see
  [VANILLA-NOTES](docs/VANILLA-NOTES.md)); the welders were hit while outside.

## [2.22.0] - 2026-12-17

The first step of the 2.22 whole-ship design ([design](docs/design/2.22-DESIGN.zh-TW.md), Traditional Chinese): "the
skeleton, plus sinking and air". The ship is described as 14 domains, each answering five stages (prepare, detect,
respond, recover, report), with one ledger of countdowns and stocks and three read-only invariant monitors. Behaviour
changes in four places only: ballast breaches are no longer deferred while the sub sinks too heavy, the autopilot takes a
sinking sub up when nobody is at the helm, air and lethal pressure are on the sub alert (plus an air need for the oxygen
generator), and the casualty retreat is a state machine with timeouts. Each has its own switch (true = new, false =
2.21.3), all on by default, and **`cwp_board legacy` still puts the whole round back to 2.20.7**. The 2.20.7 paths and
every earlier fix switch are kept (removing them is planned for 2.22.7).

**Tested: static checks only. 2.22.0 has never run in the game or on a test server.** Four packages built in parallel,
each through check-all, an integration, then one review round on the whole (16 findings, two of them duplicates:
all fixed, three of them only in part, see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125, binding check (247 types, 1400
members, none missing), 116 patches on 90 methods all found, structure, lint, the new semantic rules CWP100/CWP200, XML,
the digest self-test. The design's three-minute ascend scenario was dropped; whether the server's helm write really
drives the ballast pumps and reaches the clients was answered from the decompiled vanilla code instead (below).

### What you notice
- **A sinking sub with nobody at the helm goes up.** When no player is at the nav terminal, no bot is under a steer order,
  the sub is too heavy and sinking, and either the crush depth is less than `ascendat` (600) seconds away or more than
  `ascendflood` (half) of the dry rooms are under water, the autopilot keeps a position 20 m above the sub, which empties
  the ballast. On the radio, once per sinking: 「船在下沉，我把船往上開！」. Touch the helm and you have it back at once
  (「[you]，船交給你開了；剛才船在下沉，我在往上開。」); CWP keeps off it until you have been away 10 s. With no power or a
  broken terminal it says it can't. It ends when the sub has stopped sinking for 5 s (60 s while still too heavy) and
  goes back to holding position; within a minute of that only a short crush clock starts it again.
- **Ballast breaches are sealed while the sub sinks too heavy.** Before, a sub already too heavy read the crush clock
  against the 300-second buoyancy line and deferred its ballast breaches (12-10: 8 breaches into ballast tank B
  "先不派人補" at 1712 s to crush depth).
- **Air and pressure on the sub alert.** "X 一帶空氣 N 秒" and "Y 將有致命水壓（N 秒）" (within 5 minutes, rooms the crew
  knows; "空氣不夠了" / "已經是致命水壓" once it is happening). A room with people in it and under 2 minutes is said on
  the radio, once per room per episode (decision D7); everything else only on the alert and in F3.
- **A worn or broken oxygen generator during an air countdown starts damage control**, so the air duty repairs it; a
  generator without power while the reactor is out sends someone to the reactor.
- **The wounded don't flip back and forth.** Back to work only after vitality has stayed `casualtymargin` (10) points
  above the wounded line for `casualtysettle` (20) s; a bot whose way to the medic really is blocked asks for help once.

### Switches (false = 2.21.3)
- `<ShipFixes ballastsinking ascend ascendat ascendflood airalert airneed>`; `<CareFixes casualtymachine casualtysettle
  casualtymargin>`. `<Helm enabled="false">` also keeps the ascend off the helm. All are listed in the round-start line
  and turned off by `cwp_board legacy`.

### New, read-only
- **`cwp_matrix`**: the capability matrix, 14 domains × 5 stages, each cell ● (covered), ◐ (partly), ○ (vanilla only),
  ✕ (missing) or 關 (switched off); `cwp_matrix <domain or number>` prints a row's reasons, `cwp_matrix 全部` all of them.
  The table is made from what the code answers each second, not written by hand.
- **`[CWP 相容] 綁定 N/N`** at load: every vanilla method CWP needs was found; each one that wasn't is a red line naming
  what is switched off. If the C# part didn't load at all, the Lua part prints a red line at round start (and tells the
  host in multiplayer).
- **Invariant monitors** (`[CWP 稽核]【不變式】`, red; `inv=N` in `[CWP RESULT]`): I1 every air, lethal-pressure and
  crush-depth countdown within 10 minutes has someone on it or a said reason why nobody can; I2 no state machine run sits
  past its timeout; I5 CWP never changes a device a player is using, or used in the last 10 s, without saying so first.
- `cwp_board check` has four new groups: 全船矩陣, 帳本, 相容與不變式, 船況修正. Only failures print.

### What to watch in F3
- `[CWP 相容] 綁定 N/N` should be green at load.
- When the sub floods: `[CWP 損管] 船已過重下沉：壓載艙破洞照補…`, `[CWP 掌舵] 船在下沉，自動駕駛往上開…`, `停止上浮：…`,
  `玩家接手，交還…`; `[CWP 通報]` with air or pressure items.
- After a fight: `[CWP 狀態] 傷兵 X：退下 → 治療中 → 觀察中 → 在崗`, and no `【不變式】I2` line.
- At the round's end: the `inv=` count. Every `【不變式】` line should map to a known gap; please paste them.

### For developers
- New layers' content: `Domain/Ship` (countdowns, stocks, needs, violations; pure), `Domain/Machines` (the state machine
  spec and the casualty machine; pure), `Board/Domains` (`ShipDomain`, `Stage`, `DomainHost`, `cwp_matrix`),
  `Board/Machines` (`Tracked`, `MachineWatch`), `Crew/Ledger` (`ShipLedger`, `ItemScan`, `PlayerTouch`, `Actuate`),
  `Foundation/Compatibility/Bindings.cs`, `Foundation/Priorities/Bands.cs`, `App/Domains` (the 14 adapters),
  `App/Outcomes` (the monitors). See [ARCHITECTURE](docs/ARCHITECTURE.md#the-ship-domains-and-the-ledger-2220).
- `inspect` has two semantic rules: CWP100 (no 59.x priority literal outside `Bands.cs`) and CWP200 (a stage's note is a
  constant, every domain is created in `DomainList.Create`, no stage is only a `throw`), and a `bands` command.

### Review fixes (same switches)
- The casualty machine forgets the run of a bot that is out cold, paralysed or stunned (vanilla stops its AI then), so I2
  no longer reports it stuck and it no longer says "I can't get through" on waking; "stranded" is said only when the way
  to the caregiver really failed.
- The ascend no longer alternates with the hold while the sub is still too heavy (60 s settle while heavy, a minute of
  hysteresis after it ends); it keeps off the helm with `<Helm enabled="false">`; a calm second doesn't look the helm up;
  only our own crew's steer orders block it (pirates always have one).
- HelmWatch's 2.20 hold no longer shows up as an I5 violation (its own line comes first).
- I1 ignores countdowns beyond the dispatch horizon (600 s), and counts the power duty as holding the air in an outage.
- The air need only looks at countdowns within the horizon and names a worn generator as worn (with its output), not
  broken; a "nobody can" is declared for every room. Countdowns at 0 are said as happening now, not "in 0 seconds".
- The ballast line's episode needs a minute without sinking; the matrix cells say what still runs when a 2.22.0 switch
  is off; the perf self check gives the board and the domains each their own budget.
- Rejected in part: an oxygen generator below vanilla's repair line (80 %) still counts as one to fix (damage control's own
  device rule; changing it would make the need and the threat disagree); the frozen pressure forecast of a known breach in a room nobody looked at for minutes stays (it is
  the forecast from what the crew knows; the self check now counts a known breach as knowing the room); `保養 應對` stays
  ● with `<Upkeep enabled="false">` (repair ranking doesn't depend on that switch).

### Vanilla evidence for the ascend (decompiled, 1.15.40.0)
- `Steering.Update` returns before sending any signal without power. With the autopilot on and no `velocity_in` signal
  for a second it runs `UpdateAutoPilot`; with a position to keep, `TargetVelocity` moves toward
  `GetSteeringVelocity(pos, 10)` (full length for a target more than 500 units away). Every frame it sends
  `velocity_y_out = lerp((neutral ballast × 100 − 50) × 2, −100 × sign(y), |y| / 100)`; a pump's `set_targetlevel` makes
  that its target level `InverseLerp(−100, 100, v) × 100`, so a full "up" is 0 %: the ballast is pumped out.
- Manual steering moves `TargetVelocity` toward the player's input every frame, so the ascend writes `AutoPilot`,
  `MaintainPos` and `PosToMaintain` instead. In multiplayer `unsentChanges` makes the terminal send a server event (at
  most every 0.1 s) carrying the autopilot and the position; the pumps and the sub are simulated on the server. A
  client at the terminal overwrites the autopilot through `ServerEventRead`: that is the hand-back.
- The ascend needs the helm's `velocity_y_out` wired to the pumps; `cwp_board check` fails "A2 上浮：駕駛台的
  velocity_y_out 接到泵浦" on a sub where it isn't.

### Known issues
- Nothing here has run in the game. The thresholds (`ascendat` 600, `ascendflood` 0.5, the 60 s heavy settle, the 5 s
  helm-write hold in I1, `casualtysettle` 20, `casualtymargin` 10) are reasoned, not measured.
- The ascend only goes straight up: it doesn't avoid terrain, ice spires or a cave ceiling on the way, and doesn't
  continue a voyage afterwards (2.23). A sub whose helm isn't wired to the ballast pumps doesn't move.
- Nobody evacuates a room or shuts doors before lethal pressure (2.22.1); a load starved of power for a reason other
  than the reactor is only declared (2.22.1). A stranded casualty is only recorded as a carry need; nobody takes it
  before the care plan (2.22.4).
- The air need treats an oxygen generator below vanilla's repair line (80 %) as one to fix, as damage control already
  does; its output only falls with the condition squared, so the line says how much it still gives.
- The pressure forecast of a room uses the water the crew last saw (unseen = dry), so a known breach in a room nobody
  looks at keeps the same forecast until someone does.
