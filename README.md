# Crew Work Priorities (CWP)

**A coordinated AI crew for Barotrauma.** Bots that split the work the way a real crew would: someone always on the
turret watch, everyone to battle stations when monsters close in, damage control from the most important rooms
outward, medics who reach the wounded behind the line, escorts who suit up and follow you out of the airlock, and a
crew that keeps the sub tidy and stocked between fights.

[繁體中文說明](README.zh-TW.md) · [Changelog](CHANGELOG.md) · [Compatibility](docs/COMPATIBILITY.md) ·
[Contributing](CONTRIBUTING.md)

![Preview](CrewWorkPriorities/PreviewImage.png)

**Contents:** [How it fits together](#how-it-fits-together) · [Features](#features) · [New orders](#new-orders) · [Requirements](#requirements) ·
[Installation](#installation) · [Settings](#settings) · [Console commands](#console-commands) ·
[Compatibility](#compatibility) · [Items from other mods](#items-from-other-mods) · [How it works](#how-it-works) ·
[What has been tested](#what-has-been-tested) · [Development](#development)

## How it started

It started small: we only wanted to change the **order in which the bots pick their jobs** (repairs before cleaning,
the reactor before the turrets...). Then every play session showed the next thing a bot got wrong: the medic who never
reached a wounded player, the crew that stood idle while one gunner fought alone, the bot that took its suit off in a
flooding room, the escort who never made it out of the airlock. Fix by fix, "work priorities" turned into a broad
rework of how NPC crewmates see, decide and act. The name stayed.

## How it fits together

CWP sits between the game's own bot AI and you. It runs only where the bots are simulated (the server, or your
computer if you host), reads the game through Harmony patches, and acts by giving bots vanilla's own objectives.

**Which parts are there, and what crosses between the game, CWP and you?**

```mermaid
flowchart LR
    subgraph P["You (the player)"]
        P1["Command wheel orders<br/>(with CWP's 4 new orders)"]
        P2["Chat: !bring steel 5 / !拿 鋼 5"]
        P3["F3 console: cwp_status,<br/>cwp_board why, cwp_config"]
        P4["CWP Settings window (ESC)"]
    end
    subgraph C["CWP (server or host only)"]
        C1["Awareness: what the crew<br/>saw, heard or was told"]
        C2["Ship mode + incidents:<br/>breach, fire, enemy sub, casualty"]
        C3["Features: damage control, medical,<br/>combat, outside, logistics, home port"]
        C4["Integrations: one adapter per mod"]
        C5["Work board: offers priced in<br/>expected lives, one lease per task"]
        C6["Settings: priorities.xml +<br/>ModConfigs settings.xml"]
    end
    subgraph G["Barotrauma (vanilla)"]
        G1["The sub: rooms, water,<br/>fire, items, characters"]
        G2["Orders (CurrentOrders)"]
        G3["Vanilla AI ranks each<br/>bot's objectives"]
        G4["Vanilla objectives: repair, extinguish,<br/>rescue, guard, go to"]
    end
    G1 -->|"read through Harmony patches"| C1
    C1 --> C2
    C1 --> C3
    C4 -->|"modded items, medicine"| C3
    C2 -->|"ship mode, open incidents"| C5
    C3 -->|"publish work"| C5
    C5 -->|"priority below 60, or<br/>vanilla's own objective"| G3
    G3 --> G4
    G4 -->|"what happened"| G1
    P1 --> G2
    G2 -->|"always wins (60 and up)"| G3
    P2 --> C3
    P3 <-->|"reports, set settings"| C5
    P4 --> C6
    C6 --> C3
    C6 --> C5
    C3 -->|"radio lines, red F3 lines"| P
```

**What happens when something goes wrong aboard, and where does it stop?**

```mermaid
flowchart TD
    A["Something happens: a breach, a fire,<br/>a wound, an enemy sub, a player surrounded outside"] --> B{"Did the crew see<br/>or hear it?"}
    B -->|"no, only a smell or a knock"| B1["A clue: the board sends a bot to look"] --> B
    B -->|"yes"| C["Incident opened (F3: Detected)"]
    C --> D["Work board offers the work:<br/>Life first, then the ship, then the rest"]
    S["Stops here: Board mode=off or shadow,<br/>a kind handed to vanilla (this round),<br/>a feature's switch false,<br/>root enabled=false (next round)"] -.->|"vanilla only"| D
    D --> E{"A bot free, able to reach it,<br/>risk under its cap?"}
    E -->|"no"| E1["Nobody: the reason in F3 (red if none),<br/>a bot says it on the radio"]
    E1 -->|"retried every second"| D
    E -->|"yes"| F["Bot leased (cwp_board who)"]
    F --> G["Vanilla objective runs"]
    O["Your order (command wheel)"] -.->|"pauses the lease; the bot<br/>asks you, never leaves your order"| G
    G --> H{"Watched every second"}
    H -->|"bot stopped, left or went down"| I["Handed over to another bot<br/>(logged, cwp_board why)"]
    I --> F
    H -->|"risk too high or no way through"| J["Gave up, says why"]
    J --> D
    H -->|"done"| K["Contained"]
    K --> L{"Breach, fire or<br/>enemy sub?"}
    L -->|"yes, once the ship is quiet"| M["Recovery checklist: doors, survey,<br/>suits, extinguishers, reload, armour"]
    L -->|"no"| N["Back to readiness"]
    M --> N
```

The [architecture notes](docs/ARCHITECTURE.md) have the detail behind each box.

## Features

| Area | What the crew does |
| --- | --- |
| **Work** | Each job (or a single character) has its own list of work in order of importance. When nobody is left for something, others step in, so the reactor, repairs and first aid are always covered. Bots keep themselves stocked and switch to better gear they find aboard. |
| **Work board** | Features publish their work on one board, and each task goes to one bot as a lease that is watched: a bot that stops doing it is replaced after a few seconds, and every hand-over is logged (`cwp_board`). Players count as hands but are never assigned: bots leave your seat alone, and damage control sends one less to the breach you weld. On a small crew, the nearest bot says on the radio what can't be covered. Since 2.22.2 the board is the one entry for crew work and prices it in lives: what going now saves over going a little later, minus the risk to whoever goes, the post left, stock and time; Life work first, then the ship, then the rest, each solved exactly, every life weighing the same (player = bot). A rescuer risks at most 20 % (property 1 %) and backs out when it gets worse; a timed task nobody can reach in time is named in red with its reason, and `cwp_board why` explains any choice (`<BoardFixes>`; the numbers are estimates). Since 2.22.4 the whole ship has one state (docked, cruising, alert, combat, flooding, abandon) that decides the radio's crisis mode, the after-battle restock and whether the station may borrow hands; each bot has a state too (free, working, on your order, reflex, off duty, at the outpost, outside, down), only ever stricter than before; a bot on your order asks you before it would go to the only job nobody else can take, and never leaves your order on its own (`<MachineFixes>`). CWP's per-second work is spread over the frames, at most 6 ms a frame (`<RuntimeFixes framecap>`). |
| **Personality** | Each bot's vanilla personality trait shapes who volunteers, who refuses, who asks for cover and how they answer your orders. A life, a player or a chore can never be refused, and your orders are always obeyed and answered. |
| **Awareness** | Bots only react to what the crew saw, heard, was told over the radio, learned from an alarm or noticed through skill. They no longer know everything. Since 2.22.5 a smoke smell or a knock is checked by a bot the work board sends, and kept 10 minutes instead of 2; a knock or blast next to an open breach comes first (always on since 2.22.9). |
| **Combat** | Someone keeps watch at a turret while under way. Before monsters are in range, the crew goes to battle stations and reports their direction. Against bosses, every turret is manned, and everyone puts on a suit before it hits. The watch moves to a turret that can aim at the threat, battle stations seat every gunner in one plan, and others bring ammo. Gunners never fire with crew in the line. Weapons are chosen by the ammo available, everyone keeps a sidearm, and weapons are handed out when the sub is boarded, even from locked cabinets. Bots handle husks carefully and avoid hitting crewmates at close range: when a crewmate wrestles a boarder, shooters hold fire and non-combat bots step out of the way (`<CombatFixes>`). They also cheer kills and say from how far away. |
| **Enemy submarines** | An enemy sub nearby is one tracked incident (2.22.2): detected, fighting, contained, cleared, each step in F3. Gunners take the turret that is firing first. When you are aboard it with enemies left, two armed bots board with you; someone of ours down over there is dragged home; when it is cleared, a post-battle checklist (breaches, pumps, treatment, ammo, armour back) and, if you turn it on, salvage of its weapons, ammo, medicine, suits and valuables (`<IncidentFixes>`, salvage off by default). Since 2.22.7 wrecks and ruins the crew has been inside can be salvaged too, never from outposts, friendly or neutral property or a player's body (`<IncidentFixes salvagewrecks>`, off by default). |
| **Damage control** | Leaks and repairs start with the most important rooms. Flooding rooms are closed off. Only as many bots fight a fire as needed, and they refill the brackets afterwards. One bot is in charge of the reactor and uses leftover fuel rods up before taking a new one; on a reactor that can only swap one for one, a warden stays near and swaps at about 1 s left, so every rod burns to 0. Foam grenades go to clusters of breaches. When water comes in, everyone puts on diving gear, and puts it away again afterwards. A sub already too heavy and sinking gets its ballast breaches sealed too, and a worn or broken oxygen generator during an air countdown starts damage control (`<ShipFixes>`, 2.22.0). Since 2.22.2 the work board chooses who seals, repairs and pumps, and the bot runs vanilla's own objective (always on since 2.22.9; off means vanilla through `<Board>`). Since 2.22.3 a bot without a suit leaves a room before it turns deadly (when the time left is under its walk out plus 15 s), the crew closes the doors of a flooding compartment once nobody unprotected is left in it, never on a player (`<ShipFixes pressuredoors>`), and an important device without power gets a cause in F3 (`<ShipFixes starvedwhy>`). Since 2.22.4 each breached room and each fire is a tracked incident (detected, nobody on it with the reason, assigned, working, contained, recovered); a red line names any one nobody was sent to without a reason, and when nobody at all can go a bot says so on the radio (always on since 2.22.9). 2.17.1's base-first order is gone (`<Dispatch enabled>` is retired). Since 2.22.5 every breach, fire and enemy-sub fight ends with a recovery checklist once the ship is quiet: the doors the crew shut are opened again (both sides dry, no fire, never one a player touched), the hit rooms are walked again, suits are stowed within 5 minutes, extinguishers go back, guns are reloaded; when all is done a bot says the incident is cleaned up and the crew is back to readiness (`<IncidentFixes recovery recoverydoors>`). The departure check also names engines, ballast pumps and sonar below the overhaul line (`<ShipFixes readydevices>`). Since 2.22.8 every device has one owner the work board grants: up to three hands per fire, priced by who is at risk, a hand that isn't shrinking it replaced after 20 s (`<BoardFixes fireboard>`); one decision per door from flood, fire, pressure, reopening, patrol, rescue and battle, one writer, a door a player moved left alone (`doorboard`); one reactor owner who cools, powers up, swaps rods, puts it back on automatic and minds the fuel, still at the controls when the room is unsafe only for its fire, never touching a switched-off spare or a circuit-driven reactor (`reactorowner`); a broken junction box on a starved line gets a repair job, an open relay is only asked about, batteries are charged when the reactor has power to spare (`<ShipFixes powerfeed>`, needs `starvedwhy`); each breach gets the fastest method per bot, inside weld, outside weld or foam (`weldboard`). |
| **First aid** | The crew works out how long each patient has left and treats the most urgent first. Medics reach patients behind the line. Badly wounded bots pull back to a medic instead of fighting on. Passengers, mission survivors and your station's people are patients like the crew. Someone in cardiac arrest gets CPR and life-savers where they lie, and a lone rescuer keeps up CPR while a crewmate brings the adrenaline. Bots help each other with masks, oxygen and jammed doors, rescue people who are down outside, and watch for painkiller overdoses. Since 2.22.2 the medic says why a remedy is missing, borrows a crewmate's dose for itself too, only picks remedies whose effects really lower the affliction, and restocks medicine once a fight is contained (`<CareFixes>`). Since 2.22.6 every casualty has one care plan (the next step, who goes, and when nobody comes one reason, also told to a player who waits); the work board picks who treats and who carries, every life weighing 1 and the carer's skill priced as retries; buddy aid, the ward round, blood draws and typing are board jobs; a treatment put off is done in the next calm; in a crisis the one missing life-saver is made; an evacuation keeps a casualty it can still drag out (`<CareFixes craftincrisis>`; the rest always on since 2.22.9). Since 2.22.8 medication follows a realistic order you can audit: every dose is one `[CWP 給藥]` line and a red line appears only when a rule is broken; with Neurotrauma no opiate in arrest, at hypoxemia 30+ or overdose 10+ (surgery anaesthesia keeps its overdose-25 limit), life-savers first in a crisis, chest needles renewed before they wear off, the better resuscitator sent to an arrest (`<CareFixes opiateguard lifefirst needlerenew deusizine castbandage bloodfit missingnow memokey arrestfirst>`). |
| **Outside** | Guards, medics and helpers can come with you. They suit up, follow, keep formation, fight, treat, mine, collect things and carry lights. Others haul things home or go mining by themselves. Everyone finds the way back, even out of caves. Since 2.22.5 a player outside (open water, a wreck, a ruin), or anyone down out there, who is surrounded gets armed backup through the work board under the boarding risk caps: hostiles are weighed by vanilla's combat strength, minus who can fight there; when nobody can go (too dangerous, an enemy sub firing, too few left aboard) a bot tells you why and to fall back (always on since 2.22.9). Since 2.22.6 an outside rescue that can't get through goes out by another exit, waits for that armed backup when a monster is near, and always says why it gives up (`<CareFixes outsideretry coverwait>`). Since 2.22.8 a guard swimming beside you comes in through a breach into your room, drops clutter to pick up ammo, and a cover or extraction holder is kept 30 s unless it is down, wounded or out of rounds (`<CombatFixes escortgap escortammo>`, `<IncidentFixes covertenure>`). |
| **Exploring** | Take several escorts into wrecks, ruins and beacon stations. They follow where vanilla has no path, avoid fire, gas, traps and deadly pressure, and watch everyone's air. They cut welded doors open if no drier room would flood, and treat or drag out anyone who goes down. |
| **Teamwork** | Skilled bots take over difficult jobs. Others bring supplies (welding fuel, oxygen, medicine for the medic, ammo for an empty gun), carry the wounded to the medic, clear the way for someone who's stuck, and lend tools or weapons that aren't in any cabinet. Away from the sub, you're told when something goes wrong aboard, including how long the air lasts and which room is about to reach lethal pressure (2.22.0). Since 2.22.8 taking over, handing things, clearing the way, bringing cells and armed backup are work board jobs (`<BoardFixes helpboard>`); the second gunner is not swapped on every recount, a settled enemy sub no longer keeps everyone inside, and a downed player hears that someone is coming (`<CombatFixes gunnergrace armedwindow stableline>`). |
| **Logistics** | Every kind of item has one home cabinet, chosen by zone (medical, workshop, engineering, airlock, armory, cargo), and scattered stock is gathered there. Bots clear the floor, give back what nobody needs, use their pockets and bags, choose better outfits and faster tools, put on armour rated against the threat when boarded and change back afterwards (`<GearFixes>`), recharge tanks and batteries, and recycle empties and spent rods (only what is really used up goes to the deconstructor). Docked, they look after home: worn devices, a maintenance round, the station's spares, and the station's tanks are brought back even after you left. Before departure, they report what's missing, and the helm gives you a safety check. |
| **Home port** | Docked at your own Home & Harbor outpost (2.22.1), the bots don't stand around while you craft: one stays aboard as the watch, the others restock the sub to targets (suits, oxygen, welding fuel, extinguishers, spare rods, cells), craft what's missing at our own fabricators without touching what you're using, keep the outpost's spares and storage, move surplus there, deconstruct what you put in a bin you choose, and rest once it's all done. Since 2.22.7 one stock ledger keeps the same targets at sea too: a shortage becomes a move, refill, recycle, craft or salvage job, and what nothing aboard can close is advised once at the next store with its price (CWP never buys); full lockers send sellable surplus to a sale pile you name with `cwp_storage sale` (`<StockFixes>`). Ask in chat and a free bot brings it: `!拿 鋼 5` / `!bring steel 5`, `!做 潛水衣` / `!craft divingsuit`, `!缺` / `!need` at a fabricator. They never take what you hold, have open, or just put down or made (`<HomeFixes>`). |
| **Navigation** | Smoother swimming. Stuck bots free themselves by taking another route, cutting through a door or asking for help. They press the right button, don't shut hatches on anyone, and close ways out that were left open. Someone takes the helm while you're away, and with nobody at the helm a sinking sub is taken up by the autopilot until you take the helm back (`<ShipFixes ascend>`, 2.22.0). |

You can turn off almost every feature in `priorities.xml` ([settings](#settings)).

## New orders

Your own orders always come before automatic work.

| Order | Where to find it | What it does |
| --- | --- | --- |
| **Escort me outside** | Command wheel → movement | The bot gets ready, then follows you outside and back. Choose *by job*, *guard*, *medic* or *helper*, and give the order to several bots for a team. |
| **Go mining** | Command wheel → movement | Mines by itself, *near me* or *around the sub*, in as many trips as it takes. It comes home if a hostile no turret covers gets close, and asks the gunners for cover. |
| **Exploration work** | Command wheel → movement | For bots already in a wreck, ruin or station: *search this room*, or *restore the beacon station*. You start the reactor, do the wiring and switch the sonar to active. |
| **Haul it aboard** | Command menu on an item you can pick up | Carries it home, along with others of the same kind lying nearby, in as many trips as it takes. |

### Asking in chat (2.22.1)

Start a chat line with `!` (or `！`). Item names can be in the server's language, in English, or the identifier; a count
may be `5`, `x5` or `×5`. Name a bot with `!Brady 拿 鋼 5`, `!bring steel 5 @Brady` or `Brady; 拿 鋼`.

| Command | English | What it does |
| --- | --- | --- |
| `!拿 鋼 5` | `!bring steel 5` (`get`, `fetch`, `give`) | A free bot brings it from the sub or the outpost: into your inventory, else your idle fabricator's input, else at your feet |
| `!做 潛水衣 2` | `!craft divingsuit 2` (`make`) | Crafted at our fabricator and brought to you |
| `!缺` / `!缺 潛水衣` | `!need` (`missing`) | Brings what the recipe at your fabricator lacks |
| `!取消`, `!狀態`, `!說明` | `!cancel`, `!status`, `!help` | Cancel your requests; the docked summary; the command list (private replies) |

## Requirements

- Barotrauma **1.15.x**
- [Lua For Barotrauma (LuaCs)](https://steamcommunity.com/sharedfiles/filedetails/?id=2559634234), enabled, **with C# allowed**.
  Accept when the game asks whether to run C# code, or set `CsRunPolicy` to `Enabled` in
  `Data/Mods/LuaCsForBarotrauma/SettingsData.xml`.
- **Multiplayer:** CWP runs on the server, or on your computer if you host from the game. Everyone needs the mod because it
  adds orders and texts. Players who join get it from the workshop.

## Installation

- **Steam Workshop:** subscribe, then enable CWP below LuaCs in the mod list.
- **Manually:** copy `CrewWorkPriorities` to `Barotrauma/LocalMods/` and enable it. If you're updating, **remove the old
  folder first** (keep a copy of `priorities.xml` if you've changed it). If old source files stay behind, the mod
  won't load.

**Did it work?** When the game starts, the console shows `[CWP] 已載入設定 … 84/85 段模組設定、0 個警告` (the one left out is the retired `<HomePort>`). Once the first round
starts, `[CWP 相容]` lists any other mods that change the same methods. If both lines are missing, LuaCs isn't enabled
or may not run C#. If it says `Compilation failed`, the game and LuaCs versions probably don't match.

## Settings

Everything is in `priorities.xml`: what each job does, carries, wears and fights with, the settings of every feature,
and full notes (in Traditional Chinese). Changes apply a few seconds after you save. The console reports typos, such as
unknown elements and attributes.

**Your own changes (2.22.2):** put them in `ModConfigs/CrewWorkPriorities/settings.xml` (same elements and attributes;
only what differs). It overrides the shipped `priorities.xml` and survives mod updates. `cwp_config set
<section>.<attribute> <value>` writes it for you, and `cwp_config import <your edited priorities.xml>` moves the
differences of an old edited copy over.

**The settings window (2.22.3):** press ESC; the pause menu has a **CWP Settings** (CWP 設定) button under vanilla's
Settings. Nine tabs and a search; labels in your game language (Traditional Chinese, Simplified Chinese, English).
Changes wait until Apply. Three presets: 原版 (vanilla: from the next round CWP's behaviour is off), 平衡 (balanced: the
shipped values), 全自動 (autonomy: balanced plus enemy-sub salvage, wreck and ruin salvage (2.22.7) and combat gear at the alarm); the previous file is kept
as `settings.prev.xml` (`cwp_config preset prev` or 上一份 swaps it back). In multiplayer only the host (the listen
server's owner) can change settings; everyone else sees them read-only, and a dedicated server's window is read-only (use
`cwp_config` on its console). The root `enabled` is the master switch, applied at the next round start.

**A quieter console (2.22.2):** only problems and key lines print; `cwp_log <area> detail` (or `<Logging
detail="board,damage">`) opens an area's detail lines. Every line is still written to `ModConfigs/CrewWorkPriorities/logs`.

**Turning a feature off** (most have `enabled`; for the rest, see the notes):

```xml
<Kills enabled="false" />
```

**Less talking** (`off`, `quiet`, `normal` or `chatty`). Change `level` in the existing `<Speech>` line.

**Off means vanilla** (since 2.22.9). There is no way back to 2.20.7 any more: `cwp_board legacy` only says it is
retired. If a part misbehaves, switch that part off with its own switch (its note in `priorities.xml`, or the settings
window), or hand a board kind to vanilla for this round with `cwp_board off <kind>`; a kind that keeps failing is handed
to vanilla by itself (one red line). The settings window's **Advanced** tab lists the restore switches kept until 2.22.10
decides them ("暫留，2.22.10 決定"); the fix switches retired in 2.22.9 are always on and ignored in old settings files
(one line per server start). For the whole work board:

```xml
<Board mode="off" />
```

**A job's work, most important first:**

```xml
<Profile id="mechanic" inherit="crew">
  <Task order="fixleaks" />
  <Task order="extinguishfires" />
  <Task order="repairmechanical" />
</Profile>
<Job identifier="mechanic" profile="mechanic" />
```

This is an excerpt. The existing profiles also list what each job carries, wears and fights with, so edit those instead
of replacing them. For a job from a mod, add a `<Job>` line. If CWP gets a modded weapon wrong, correct it with
`<Weapon>`.

## Console commands

| Command | What it shows |
| --- | --- |
| `cwp_status` | What each bot is doing and will do next, what it's carrying, jobs nobody covers, whether every feature is working, and the audit of this round (2.21.3) |
| `cwp_board` | The work board: open tasks, who holds what, what can't be covered. `who` (each member: trait, stress, now, next), `why <name>` (with why each lease ended), `log [n]`, `check` (the 2.21 checks in your round, read-only; also run once about 60 s into each round and again at its end), `on`/`off`/`shadow [kind]` and `legacy` (retired in 2.22.9: it only says so), `minds` (strength and what personality cost this round), `minds <0..1>`, `trait <name> <trait>`, `dump` |
| `cwp_compat` | Which other mods (C# and Lua) change the same game methods; since 2.22.2 also vanilla originals another mod skipped, and each installed mod adapter's fixes and open items |
| `cwp_board why <bot \| task>` | 2.22.2: why a bot does what it does, or why nobody does a task: the lives gained, what is subtracted, the runner-up (estimated terms say so); `cwp_board record on\|off` writes each solve for the replay tool |
| `cwp_log` | 2.22.2: which console areas print detail; `cwp_log <area\|all> key\|detail\|off` |
| `cwp_config` | 2.22.2: your `ModConfigs` settings file; `get`, `set`, `reset <section>.<attribute>`, `schema`, `import <file>`; 2.22.3: `preset vanilla\|balanced\|autonomy\|prev` (the same presets as the settings window) |
| `cwp_items` | 2.22.2: `removed [n]` what CWP deconstructed or merged; `unknown` items in the save from mods that aren't loaded |
| `cwp_med` | 2.22.2: each medicine aboard, where it is and why it can't be used (`cwp_med stock <affliction\|item>`) |
| `cwp_medical` | What CWP knows about every affliction (vanilla and mods): what treats it, where that knowledge comes from, and what it can't treat yet. The full list goes to `medical.txt`. Treatments that a mod keeps in its code (Neurotrauma's casts, surgery…) are added in `medical.xml`. |
| `cwp_medreport` | The crew's health right now: what each patient has, what the medic will use or what medicine is missing and how to get it (also said on the radio) |
| `cwp_matrix` | The ship's capability matrix (2.22.0): 14 domains × prepare, detect, respond, recover, report, each cell covered, partly, vanilla only, missing or off; `cwp_matrix <domain or number>` prints a row's reasons |
| `cwp_perf` | How much server time each feature takes |
| `cwp_ready` | What's missing before departure: fuel, ammo, diving gear, medicine, repairs |
| `cwp_storage` | Which zone each cabinet belongs to and why, and each kind's main cabinet; `cwp_storage home <kind> <id>` chooses another (`auto` to undo); `cwp_storage decon [<id> \| off <id>]` lists, sets or clears the deconstruct bin (2.22.1); `cwp_storage sale [<id> \| off <id>]` shows, sets or clears the sale pile, where sellable surplus goes when storage is full (2.22.7) |
| `cwp_home` | The home port (2.22.1): docked or not, who keeps watch, the backlog, the open home jobs and who holds them, the docked summary; `cwp_home bring <item> [n]` asks for something for the host's character |
| `cwp_carry` | What each bot carries and who wants it (owner, reason, how long); what nobody wants is given back. `cwp_carry <name>` for one bot |
| `cwp_catalog` | Writes `catalog.txt`: how every item was classified, modded ones included |
| `cwp_trace` | Turns job tracking on or off: the console log shows every change of job, and why nobody handles a problem |
| `cwp_reload` | Loads `priorities.xml` again |

## Compatibility

CWP doesn't change any game content. It recognises modded weapons, medicine and gear by what they do, and only changes
how bots behave. When the first round starts, it lists any other mod that changes the same methods. Tested mods,
submarines and known limits are in [COMPATIBILITY](docs/COMPATIBILITY.md).

The medical features are built against Neurotrauma CS 2.0.18 (see COMPATIBILITY for what was checked). Nothing has been
tested with other mods that rewrite bot AI.

## Items from other mods

CWP has no list of item names: it reads every item of every enabled mod and uses it by what it does. Medicine by its
treatment data (or, when its author declared none, by its own effects), weapons by their components and ammo, tools,
diving gear, tanks and cells by vanilla's tags, cabinets by their tags and the room they stand in, recipes from the
fabricators. Where that isn't enough, `medical.xml` and `priorities.xml` take corrections per mod (`<Pack mod>`,
`<Weapon>`, `<Carry>`, `<Job>`). [MOD-ITEMS](docs/MOD-ITEMS.md) explains each area, what is not automatic, a checklist
for mod authors, and how to find out why an item isn't used (`cwp_meditems`, `cwp_catalog`).

## How it works

CWP is a C# plugin that LuaCs compiles when the game starts. It patches 88 vanilla methods (90 patches since 2.22.6.1, 89 in 2.22.6; 98 in 2.22.2, 124 before; the game client also patches the pause menu, 91) with
[Harmony](https://harmony.pardeike.net/). Whenever vanilla ranks a bot's jobs again, each feature gets a turn:

```text
vanilla ranks a bot's jobs
 └─ each feature in turn: what's missing? who needs help? which post is free?
     └─ it publishes the work on the board; the board (or the feature) grants it to one bot as a lease
         └─ priorities come from the job's list, damage control and emergencies; the lease adjusts them, below 60
             └─ vanilla picks the job and does it, so player orders and emergencies always win
```

Since 2.21.0 the work board decides who does what: every second it looks at the roster (who is free, players seen at
work), the open tasks and the leases, and writes each decision in a journal (`cwp_board log`). Since 2.22.2 it prices
each (bot, task) in expected lives, solves the Life, ship and other layers in that order, re-solves when something
happens aboard, and hands damage-control duties and some jobs to vanilla's own objectives through its actuator.

Features are isolated, so an error in one doesn't stop the others. If a method is missing in your version of the game, only
the part that needs it is switched off, and `cwp_status` lists it. In tests with no players connected, CWP used about
7 ms of server time per second (idle crew of six).

Details: [ARCHITECTURE](docs/ARCHITECTURE.md).

## What has been tested

- **Offline:** before every release, CWP is built four ways, and every patched method is checked against the installed
  game ([how](docs/TESTING.md#offline-checks)).
- **On a dedicated server, with no players:** 45 scenarios, such as fires, injuries, mining, and fights in wrecks. Not all are
  run for every version. The [latest results](docs/TESTING.md#reference-values) include how often each was run.
- **In play:** mostly in a hosted campaign with about 70 mods. Player reports have led to many of the fixes.
- **In your own round (2.21.0):** `cwp_board check` runs the read-only checks of the work board, the personalities, the
  reactor warden and the rest on your crew, sub and mods, and prints only failures and one summary line. It
  also runs once by itself about 60 s into each round. Since 2.21.3 every round also ends with a short report
  (`[CWP 回合]` lines and one `[CWP RESULT]` line) and prints `[CWP 稽核]` lines when something goes wrong, each naming
  the mechanism that acted: paste those when you report a round ([how to read them](docs/TESTING.md#the-round-report-and-the-audit-2213)).
  2.22.0 adds the capability matrix and the invariant monitors (`[CWP 稽核]【不變式】`, `inv=` in `[CWP RESULT]`).
  2.22.1 adds the home port's monitors (I6, I9 to I12) and four check groups (母港, 玩家要求, 庫存目標, 哨站).
  2.22.2 adds four more (工作板經濟, 執行器與戰後, 敵我、補丁與敵船, 紀錄、設定與相容), the red dead letters and the
  `[CWP 稽核]` flooding-miss line.
  2.22.3 adds three (設定選單, 撤離, 電力).
  2.22.4 adds four (效能, 狀態機, 事故, 損管舊路徑), and check-all checks every state machine (`MACHINES`).
  2.22.5 adds three (開放水域, 收尾, 查看) and one line to 狀態機 (the escort and warden mirrors).
  2.22.6 adds 出艙救援 and extends 醫藥 ((a)-(j)) and 撤離.
  2.22.6.1 adds checks for player surgery, table prep, cold storage, outpost patients and carries, muzzle lanes,
  boarding cover, power and refillable tanks to existing groups.
  2.22.7 adds four (物流, 執行器, 雜務, 拾回).
  2.22.8 adds six (火場, 門, 反應爐, 焊補, 認領, 戰鬥協助), extends 電力 and 醫藥 ((k)-(l)), and the round lines 火場, 門, 反應爐,
  電力, 給藥, 哨站 and 戰鬥協助.
  2.22.9 adds 舊路徑, 手術, 留船, 潛水裝 and 設定, extends 派工 ((a): every board-solved lease came from the solve), and the
  round lines 手術, 留船, 潛水裝 and 駕駛; the 損管舊路徑 group and line are gone.
  2.21.3 ran once on a test server; 2.22.6 was played in three rounds (12-18); 2.21.0, 2.21.3, 2.22.0 to 2.22.5 and
  2.22.7 to 2.22.9 have **not** been run in a played round, only through the offline checks.
- **Not tested:** hostile outposts, Thalamus and automatic turrets, and exploring with real players. For anything else, see
  [COMPATIBILITY](docs/COMPATIBILITY.md#not-tested--limits).

Found a problem? Please [open an issue](https://github.com/u9401066/Barotrauma-CrewWorkPriorities/issues/new/choose) and
attach the console log. Most bugs are found that way.

## Language

Order names and menus are in English, 繁體中文 and 简体中文. Bot lines added since 2.21.0 (the work board, care,
stations, personalities, the reactor warden) are in all three and follow the game's language (`<Speech language>`);
the older bot lines, the console and the settings notes are in Traditional Chinese.

## Development

```text
CrewWorkPriorities/            the mod: this folder goes into LocalMods or the workshop
  priorities.xml               all settings, with notes
  Orders.xml, Texts/           the new orders, in three languages
  Lua/Autorun/                 console commands
  Texts/Lines/                 bot lines since 2.21.0, in three languages
  CSharp/Shared/               the source code, in six layers:
    App, Dev                   puts everything together, and the test harness
    Work … Duties              the features, in eleven areas
    Board                      the work board: tasks, roster, leases, minds, journal
    Crew                       shared: the situation, what the crew knows, how it talks
    Foundation                 module engine, settings, what items are good for
    Domain                     pure rules without the game (clearing, leases, minds, fuel clock)
docs/                          documentation for developers
tools/                         checks, and scripts for installing
workshop/                      Steam Workshop texts and how to publish
```

| Document | What it covers |
| --- | --- |
| [CONTRIBUTING](CONTRIBUTING.md) | Setting up, daily work, adding a feature (with a complete example), releasing |
| [ARCHITECTURE](docs/ARCHITECTURE.md) | What happens when, the layers, where to find things, and why it's built this way |
| [Module index](docs/MODULES.md) | Every submodule and class, what they register and who uses them (generated) |
| [TESTING](docs/TESTING.md) | Offline checks, checking a refactoring, tests on a server |
| [VANILLA-NOTES](docs/VANILLA-NOTES.md) | Surprising behaviour in Barotrauma and LuaCs |
| [tools/README](tools/README.md) | Every script |
| [AGENTS](AGENTS.md) | Rules for AI coding agents |

Quick start on Windows, with the game, LuaCs, a .NET SDK and Python 3:

```powershell
cd tools
.\publicize.ps1         # once, and after every game update
git config core.hooksPath .githooks   # once: each commit runs the checks its staged files need
# .\check-all.ps1 (the full run) only after a game or LuaCs update, or when the owner asks (CONSTITUTION Art. 20)
.\install-to-game.ps1   # replaces the copy in LocalMods (the old one is backed up)
```

Day to day, the pre-commit hook is the check: it runs only what the staged files need, never everything
([CONTRIBUTING](CONTRIBUTING.md#how-to-work)).

## License and thanks

[MIT](LICENSE), except two pieces named in LICENSE: the Hungarian method (CC BY-SA 4.0, adapted from cp-algorithms)
and the save guard's prefab lookup (derived from Barotrauma, under its EULA). The injury forecast was inspired by
[HealthTimer](https://steamcommunity.com/sharedfiles/filedetails/?id=3842136273), but doesn't use any of its code.
