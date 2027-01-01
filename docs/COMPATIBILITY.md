# Compatibility

**Mod update checks (2.28.5)** use the existing Mod list check switch (`SafetyFixes modlist`). On the first single-player or server launch, CWP saves a baseline for each mod in the background. On later restarts it uses versions and game-provided hashes to skip unchanged mods. A missing file hash triggers a fresh read. If a mod cannot be read, CWP keeps its previous baseline and continues with the others.

CWP checks only the item and affliction XML files the game activated (`ItemFile` and `AfflictionsFile`). Use `cwp_mods` to see which features might be affected by changes to items, recipes or medical effects. Verify any suspected conflict in play. The check neither runs nor predicts scripts and applies no patches.

Under `ModConfigs/CrewWorkPriorities/` on the server or single-player machine, `mods/impact/` holds the baselines and `reports/mod-impact.txt` shows the current results. Only a run with detected changes updates `reports/mod-impact-last.txt`.

**[Integration guide](../workshop/mod-support.png)** shows the rules applied when each mod is enabled. Some rules only exclude unsuitable treatments. Players can still use the EK 3.4 laser rifle and it remains available in combat. With Crew Initiative 3.2.1, CWP queries bot reservations and task availability only. Both mods can still assign medical care, tidy the same items or move personal gear.

**2.28.4 gear comparisons** require client-side LuaCs C#. The card reads loaded definitions and has no dependency on another preview mod. Incompatible regions or units have no delta. Scripts, talents and temporary effects can change actual results. If another tooltip overlaps, disable comparisons in the single-player Logistics settings.

[繁體中文](COMPATIBILITY.zh-TW.md)

## Bags in 2.28.1

Accessible field and surgery kits can sit in the main inventory or one level inside a bag. Hidden slots,
automatic injectors and weapon feeds stay out of pocket packing. Update both host and clients for request panels.

## Requirements

| | Version |
| --- | --- |
| Barotrauma | 1.15.x (developed and checked on 1.15.40.0; earlier 1.15.33.2, 1.15.34.1) |
| Lua For Barotrauma (LuaCs) | plugin version 1.0.12x (checked on 1.0.125), C# allowed (`CsRunPolicy` = `Enabled`) |

LuaCs compiles CWP when the game starts, against the game references LuaCs ships. After a game or LuaCs update, if
CWP stops loading the console shows `Package Error: Crew Work Priorities: Compilation failed`, or
`[CWP] 找不到 X.Y` for a single patch target that moved (that part of a feature switches itself off).

## How CWP stays compatible

**Where does CWP meet the game and other mods, and what reports each contact?**

```mermaid
flowchart LR
    subgraph V["Barotrauma (vanilla)"]
        VM["98 game methods"]
        VC["Items, afflictions,<br/>orders, submarines"]
    end
    subgraph C["CWP (server or single player)"]
        CP["101 server patches<br/>104 client patches<br/>(tools/patchlist.txt)"]
        CR["Reading by function:<br/>ItemCatalog, Weapons, medical.xml"]
        CI["The table of known mods:<br/>Integrations/(mod)/integration.xml,<br/>one switch each, auto or off"]
        CC["Compatibility report:<br/>[CWP 相容], cwp_compat"]
    end
    subgraph M["Other mods"]
        NT["Neurotrauma<br/>(code adapter, plugin read by reflection)"]
        EA["Enhanced Armaments"]
        HW["HaloWeapons<br/>(UNSC foam: self only)"]
        HH["Home & Harbor (DLC):<br/>Team2 attack subs"]
        OM["Other C# and Lua mods"]
    end
    CP --> VM
    CR --> VC
    CI --> NT
    CI --> EA
    CI --> HW
    CI --> HH
    OM -->|"patch the same methods"| VM
    OM -.->|"skipped the original: Compat.Skips policy"| CP
    OM -.->|"overlap, at the first round start"| CC
    NT -.->|"version line every round"| CC
    CI -.->|"[CWP 整合] one line each, fixes and 未修"| CC
```

- **No content overrides.** CWP adds four orders (*Escort me outside*, *Haul it aboard*, *Go mining*, *Exploration work*) and their texts,
  and since 2.21.0 its own bot lines in `Texts/Lines/` (only `cwpline.*` tags). It never overrides items, afflictions,
  jobs or characters, so it cannot conflict with content mods at the XML level.
- **Modded content recognised by function, not by name.** Weapons by their components and ammo requirements (read the
  way vanilla reads them, `tags=` included), medicine by its treatment data, diving gear and tanks by tags, cabinets by
  what they hold and where they are, exits by doors and openings. `cwp_catalog` writes how every item was classified;
  `<Weapon>` in `priorities.xml` fixes a misrecognised weapon. Every area in detail, with what isn't automatic:
  [MOD-ITEMS](MOD-ITEMS.md).
- **Behaviour only, in isolated patches.** 101 server patches on 98 game methods and 104 client patches on 101 methods (2.27.0, `tools/patchlist.txt`), nearly all bot behaviour (objective priorities and
  validity, combat, rescue, steering, storage). A feature's error is caught and logged without stopping the others;
  a game method that no longer exists only disables that one patch.
- **Server-side.** All of it runs where the bots are simulated (the server, or single player). Client-only mods
  (rendering, HUD, performance plugins) don't touch it.
- **Every feature can be switched off** (`enabled="false"` in its section) if it clashes with another mod.
- **Compatibility report.** `cwp_compat` lists other mods (C# and Lua) that patch the same methods (`[CWP 相容] CWP 改了 N
  個原版方法；…`); the log file has it from the first round start on, F3 one line with their number. Since 2.26.0 it also names the small game methods
  another mod changed after CWP began to be compiled ahead (「CWP 開始預先編譯後才被改的小方法」): CWP may not see that change;
  `<RuntimeFixes warmup="false">` is the way back. A mod that patches while it loads is not affected.
- **What a save keeps.** Item tags only: `cwphome:` (a kind's main cabinet), `cwpemptybin`, `cwpplayerplaced` and, since
  2.21.0, `cwporigin_station` / `cwporigin_sub` (station tanks still on the wrong side at undocking; `<Empties
  origintags="false">` writes none). Vanilla ignores unknown tags. The personality trait is read, never written; minds,
  leases and the work board start empty every round.

### Ways to play (2.25.1)

| Way | CWP |
| --- | --- |
| Single-player campaign, multiplayer campaign, missions, sandbox | on; the chat commands (`!bring steel 5`, `!lang`, `Brady; bring steel`) work in single player too, answered in the chat box |
| PvP, the tutorials | off for the round, whatever the settings say: the bots, the items and the command menu are the game's. The console says it once; the next round of another kind has CWP again. |
| The submarine editor's test | on, so a sub can be tried with the crew; nothing learned there is written (routes, the mod list) |
| Dedicated server without an owner | on; a player with every permission changes the settings, in the window or with `cwp_config` |

### After a game, LuaCs or mod update

**After a game, LuaCs or mod update, what do I look at, in what order, and when do I stop?**

```mermaid
flowchart TD
    U["Game, LuaCs or a mod updated"] --> L{"CWP loads?"}
    L -->|"Package Error: Crew Work Priorities:<br/>Compilation failed"| X["Stop: no part of CWP runs.<br/>Players: report it, wait for a CWP update.<br/>Maintainer: publicize.ps1, check-all.ps1 by hand,<br/>fix the call (Compat)"]
    L -->|"yes"| B["At load, one line: [CWP] … 已載入：…｜綁定 N/N"]
    B -->|"green"| R
    B -->|"red: [CWP 相容] 紅：…（找不到）→ 停用：…<br/>or [CWP] 找不到 X.Y"| P["Only that part is off;<br/>note what the line names"]
    P --> R["First round start, one line: [CWP 相容] 你的模組 N 個…共用 N 個原版方法,<br/>and [CWP 相容] per known problem; the lists are in the log file"]
    R --> C["cwp_mods: how each mod is covered;<br/>cwp_compat: fixes and 未修, skipped methods"]
    C --> D{"Bots misbehave next to another mod?"}
    D -->|"no"| OK["Play"]
    D -->|"yes"| F["Switch off one side: the feature's enabled=false,<br/>or that mod's Integrations switch; report it with the log"]
```

### Patches added or changed in 2.21.0

The patch count is now 112 on the same 86 methods: both new patches go on methods CWP already patched.

| Method | CWP class | What it does | Next to |
| --- | --- | --- | --- |
| `AIObjectiveManager.SetOrder` prefix/postfix | `Minds` | The order answer in character: vanilla's line is suppressed only when the CWP line can be said now; the order and its objective are untouched, and exactly one answer is given | `Escort`'s prefix/postfix on the same method (dismissal) |
| `Turret.CrewAIOperate` prefix/postfix/finalizer, at `Last` (**removed in 2.22.2**, M2) | `TurretReach` | Far fire: for one call on a flagged turret, `AIRange` is raised to the round's reach and set back in the postfix and the finalizer (also when vanilla throws); the base value is captured before each raise, so another mod's change of `AIRange` isn't overwritten | `TurretAmmo`'s prefix (`First`) and `Gunnery`'s sweep (`Middle`) |
| `AIObjective.CalculatePriority` postfix (existing) | `PriorityRules` | Now ends with `Executor.Adjust`: the work board's lease adjusts the ruled value, never an order, never ≥ 60 | – |
| `IsValidTarget` postfixes of `AIObjectiveFixLeaks`, `AIObjectiveRepairItems`, `AIObjectiveExtinguishFires`, `AIObjectiveCleanupItems` (now also reads `character`), and both `AIObjectiveRescueAll` postfixes (existing) | `TaskSpawner`, `RepairRules`, `FireSafety`, `FloorSweep`, `FirstAidRules`, `NeurotraumaCare` | A reactor warden's vanilla loops never pick a target beyond its leash (a patient with a life clock excepted) | – |

A mod that also raises `AIRange` inside `CrewAIOperate`, or that answers orders itself, is the one to watch; the
compatibility report names it.

### 2.21.3: four new patches on AIObjectiveCombat (removed in 2.22.2)

2.22.2 deleted these four patches and `<CombatFixes>`' melee coordination (M1: vanilla handles it); the text below is
kept for older versions.

2.21.3 has 116 patches on 90 methods (`tools/patchlist.txt`; 2.21.2 had 112 on 86). The four new ones are the fire
coordination's (`<CombatFixes>`), all on `AIObjectiveCombat`: `Attack` (postfix: records a shot vanilla's own ray held),
`Act` (prefix: a stood-aside bot's combat on that enemy retreats; the only writer of `Mode` besides the casualty
retreat), `Engage` (prefix: a back-off or a flank's walk replaces it; postfix: the standoff keeps the follow's distance) and `GetPriority` (postfix, registered last
(`Patcher.Last`): a retargeted shooter's fight-loop combat gets half its priority). Another combat-AI mod that patches
`AIObjectiveCombat` (its mode, its weapon choice, its movement or its priority) can meet these: if fights go wrong with
such a mod, try the feature switch of that part (`<CombatFixes>` attributes that are not retired), or hand the kind to
vanilla with `cwp_board off <kind>` or `<Board mode="off">` (the retired 2.22.9 keys are always on and `cwp_board
legacy` is retired). Its other new contact
with vanilla isn't a patch: while a bot holds a lease, CWP listens to that objective's own `Selected`, `Deselected`,
`Completed` and `Abandoned` events (always on since 2.22.9, `<HandoverFixes selected>` is retired; vanilla drops a handler after raising it, so CWP arms
them again once a second, outside vanilla's loops). The handlers only write fields. A mod that raises or clears these
events on CWP's objectives would make a lease end early or late; `<Board mode="off">` stops the board's leases, and with them
the listening. The only new
thing written into a save is the item tag `cwpcombatgear` on combat armour a bot still wears at the round's end.

### 2.22.2: fewer patches, skipped originals, adapters, settings.xml

- **90 patches on 88 methods** (2.22.6.1 added `AIObjectiveChargeBatteries.IsValidTarget`, `<ShipFixes fuelgens>`;
  124 → 98 in the 2.22.2 work; 98 → 89 in 2.22.6: the 13 CWP patches on
  `AIObjectiveRescue` merged to one per method, the 4 on `Item.ApplyTreatment` to 2, module 醫療補丁): M1 deleted the 2.21.3 `AIObjectiveCombat` patches
  (`Attack`, `Act`, `Engage`, `GetPriority`), M2 the far fire (`<FarFire>`, the `Turret.CrewAIOperate` `AIRange` raise),
  M3 left one weapon-choice postfix and one turret-policy prefix (`Gunnery.TurretPolicyPrefix`), M4 merged same-method
  patches (`IndoorsSteeringManager.GetNodePenalty` 5 → 1, `HumanAIController.Update` 3 → 1, `Inventory.PutItem` one put
  observer). A combat-AI mod no longer meets CWP inside `AIObjectiveCombat` except the weapon gate (`UseWeapon` prefix).
- **Another mod skipping the original** (`<SafetyFixes skippedoriginal>`): CWP's postfixes on shared methods read
  HarmonyX's `__runOriginal`. When another mod's prefix skipped the game's method, CWP counts it per method and follows a
  policy table (`Foundation/Compatibility/Compat.Skips.cs`): most postfixes behave as before, a "guard" postfix only narrows
  and never records what didn't happen (a put that didn't put). The round report's `[CWP 相容]` line names the methods.
- **Other mods** (`<Integrations>`, one switch per mod): see "The mods CWP knows" below. `cwp_compat` lists each adapter's fixes and
  what is not fixed ("未修").
- **Your settings** live in `ModConfigs/CrewWorkPriorities/settings.xml` over the shipped `priorities.xml` (`cwp_config`);
  a mod update no longer overwrites them.
- **Mod safety** (`<SafetyFixes>`): CWP snapshots the enabled mods at start and names a mod missing since last time; items
  in the save whose mod isn't loaded are listed and the save is backed up to `ModConfigs/CrewWorkPriorities/backups` first.

### The mods CWP knows (2.27.0)

One table, a row per mod: `CrewWorkPriorities/Integrations/<Mod>/integration.xml`. A mod is found by its **Workshop id** first (a
renamed upload is still found), then by the DLC's app id, then by its name; Neurotrauma also by its program, so a local copy under
another name works. **Automatic by default:** while the mod is enabled its features are on, otherwise nothing happens, costs anything
or is said. `<Integrations>` has one word per mod, `auto` or `off`; the `true` and `false` of older settings files still count as
these. Enhanced Immersion and Global Darkness lost their switches in 2.27.0: they never did anything.

**You see it in the settings window, tab "Your mods":** which were found, their versions, what CWP does with each, its switch, and
what is known to go wrong. A setting that needs a mod you don't have is grey and says which ("needs Neurotrauma"). **Joined a
server?** The page shows the server's mods, because the server runs the crew; the descriptions are your own CWP's. All other mods are
counted there in one line, and `cwp_mods` lists every one with how it is covered (also written to `reports/mods.txt`).

"Written for" is the version the data was read from (Ref R8, R14, R88, R143, R280); the page says when yours is newer.

| Mod | Switch | Workshop / DLC id | Written for | What CWP gets from it or does for it |
| --- | --- | --- | --- | --- |
| Neurotrauma | `neurotrauma` | 3744761298 | 2.1.0 | its injuries, blood types, organs and surgery (from its own program), its medicine pack, affliction aliases |
| Enhanced Armaments | `enhancedarmaments` | 2764968387 | 1.46 | a medicine pack, the roles of its armour, weapons and ammunition, one weapon's tier |
| HaloWeapons | `haloweapons` | 2613399046 | 1.2 | item roles; `hemostaticfoam` on oneself only |
| Home & Harbor (DLC) | `homeandharbor` | 3714450 | – | the own station: the dwellers' machines and pests, the device catalog, what modules cost and the station needs (always), vent nests and the dirt they come from (with the switch; read by reflection, a changed member is one red line and that part stays off) |
| Deep Sea Warfare | `deepseawarfare` | 3147664299 | 1.1.41 | a medicine pack |
| Artifacts and Ruins Enhanced | `artifactsandruins` | 3218219821 | 1.0.20 | a medicine pack |
| EK Mods - Definitive Edition | `ekmods` | 3454053631 | 2.6.10 | a medicine pack |
| Improved Husks | `improvedhusks` | 2085783214 | 1.0.121 | a medicine pack |
| Barotraumatic | `barotraumatic` | 2518816103 | 1.0.283 | a medicine pack |
| NT Medical Records | `ntrecords` | 3843082391 | 1.4.1 | a medicine pack |
| NTCS Mission Expansion | `ntmissions` | 3835893756 | 0.3.0 | a medicine pack |
| NTCS Gene Adaptation | `ntgenes` | 3774500993 | 1.5.0 | a medicine pack |
| Real Sonar | `realsonar` | 2936760984 | 2.1.1 | Recognises both ping modes in the enabled package. `off` restores normal blast detection. The mod keeps control of sound, injuries and stun. |
| Enhanced Immersion | – | 2968896556 | 1.0.27 | recognised only |
| Complete Global Darkness | – | 2874526487 | 1.0.6 | recognised only |

**Off** means: its medicine pack isn't read, its items get no roles, no weapon tier. Only what must never be used on a person (the pack's
`<Avoid>` rows, such as a gunpowder that blows up in the patient's hands) is still left alone. For **Neurotrauma** only the affliction aliases
go: what its own program does to people stays known (surgery, blood types, fractures, organs, consciousness), and so does its
medicine. To stop CWP's medical work under Neurotrauma, use `<Medical enabled>`, `<Surgery enabled>`, `<BloodBank enabled>` and the
profiles' `firstaid`.

**Known problems** (rows of the same table; mods CWP does nothing for are in `Integrations/neighbours.xml`). Said once per session in
the first round's console, `<Facts neighbours="false">` keeps that quiet, and shown on the page. CWP never switches another mod off.

| Mod | Up to | What happens | Seen |
| --- | --- | --- | --- |
| More Informative Descriptions 3647060108 | 0.0.89 | prints a line every 2 seconds | a played client log |
| Complete Global Darkness 2874526487 | 1.0.6 | its program doesn't compile on this game version; rooms still go dark | every client log |
| NT Medical Records 3843082391 | 1.4.1 | campaign records may be missing after restart | check for a campaign JSON file in ModConfigs/MedicalRecords before restarting. Sandbox and mission mode keep no file |
| Quality Ammo Boxes LUA 2954460511 | 1.1.2 | a red line per ammunition box, which is made all the same | in play |
| Advanced AI 3822006749, Crew Initiative 3852883015, Crew Mining 3850406123, Improved Bots 3852045630, PathFinding Overhaul 3853853786, NTCS Bot AI Support 3853158818, Smarter Bot AI 3343911734 and forks, AI NPCs 3074046183, AICRew 3850056821 | – | they command the same bots; the host is also told by a server message | their Workshop pages |
| Enhanced Reactors: Reactor Management 3354732876, Hazardous Reactors 2547888957 | – | the author says bots can't run the reactor | their Workshop pages |

### 2.27.0: the player's own console

`<RuntimeFixes quietf3>` (published off) puts one prefix on the game client's private `DebugConsole.AddMessage` (`App/Settings/QuietConsole.cs`): a
line that repeats, or a package's plain notice, stays out of F3's list and is counted. It is held back there and nowhere else: the game's own
`ConsoleLogs`, its list of messages (crash report, `dumptofile`) and every `MessageHandler` listener have it, and CWP writes all of it to
`logs/console_cl_*.log` (a server: `console_sv_*.log`). Errors and orange lines show the first time and again after a minute with their count; a
warning until you have seen it once in an open F3 (`logs/console_seen.txt`; delete it to see all again); 30 seconds after a typed command, and as long as F3
stays open, everything shows. Mod authors looking for their own print: `cwp_log f3`. When
the file can't be written (a full disk), nothing is held back any more. With the setting off the prefix returns at its first test and no
file is written.

### 2.27.0: definitions repaired before the items are made

Before a round's items exist (`RoundGate.Check`, once per load), CWP repairs other mods' definitions in memory
(`Foundation/Compatibility/ContentFixes.Source.cs`), on the server and on every client that has CWP. Only attributes change, never an element or a
file, and they are put back when CWP is unloaded or leaves a mode alone.

| What | When | What the game does |
| --- | --- | --- |
| Armour that names an affliction where its type belongs, or the other way round | `<ContentFixes wearables>` (on), as before 2.27.0 on the finished item | The armour protects as its author wrote it, and the warning per item is gone |
| `tags` on an effect with a use target, written as `statuseffecttags` and `settags` | `<RuntimeFixes quietf3>` | The same: that is what the game makes of `tags` there |
| `type` on a sound inside an effect (client) | `<RuntimeFixes quietf3>` | The same: the game ignores it |

## Tested with

The 2.27.1 emergency scenario uses NT CS 2.1.2, LuaCs 1.0.125, EK Mods, Deep Sea Warfare, HaloWeapons, Enhanced Armaments and its NTCS patch. It follows a downed assistant through delivery, ventilation, treatment and transfer. A normal battery powers the test AutoPulse. Other equipment packs, player intervention and a full campaign can change the result.

- NT CS 2.1.2, `XML/Afflictions/Surgical.xml` lines 5–20. An open incision applies a recurring stun to a bot. CWP only excludes a single, passive, zero-damage stun of strength 1 attributed to the incision's source from friendly fire. A handoff can change the surgeon. Bleeding, shock, attacks and mixed hits stay visible.
- Enhanced Armaments NTCS Patch 2.1.1, `Medical/drugoverrides.xml` lines 203–249. The concentrated injector requires medical skill 75 and can cause burns even on success. CWP reserves its use for caregivers, rejects blood pressure above 110 and waits for 40 when treating blood loss or hypoxemia. Those thresholds are CWP policy. The EA integration and Deusizine safeguard must be on. An inactive patch or a different winning override leaves the item alone.
- Medkits Assorted 1.2.0 can display NT buttons on the client. The [NT multiplayer handler](https://github.com/LukakoE00/Neurotrauma-CS/blob/494a26c37927303d8e7223c1ca8709b1fc3fe942/ServerProject/ServerSource/InitializationServerside.cs#L54-L70) checks the required item. Provide the actual tools or the NT kit, plus sutures. The client menu alone grants no tools.

Developed and played with about 70 mods enabled, including: Enhanced Armaments, DynamicEuropa, More Content for
Europa, Barotraumatic, EK Mods - Definitive Edition, Improved Husks, Artifacts and Ruins Enhanced, Medkits Assorted,
Movable and Sellable Wrecks, Deep Sea Warfare, Better Exosuit, Soundproof Walls, Press-R-to-Reload, HealthTimer,
PerformanceEnhancement, and many submarine packs (K-01 Nautilus, K-02 Cataphract, Barreleye...). PerformanceEnhancement 0.89.7 shares two client hooks with CWP,
`Ragdoll.UpdateRagdoll` and `GUI.TogglePauseMenu`. The latter adds menu controls. Check these in single player.

| Mod | Result |
| --- | --- |
| Enhanced Armaments | Ammo written as `tags=` read correctly since 2.8.0; weapons chosen by ammo supply. Its vests and rigs (also holdable in both hands, outer slot only, no `Any` slot) are rated by their worn slot for the 2.21.3 combat loadout only; the everyday swaps still leave them alone, so a vest put on for a fight is changed back by the combat loadout, also in the next round (item tag `cwpcombatgear`). Its `cbrnsuit` protection needs a sealed mask with a hazmat uniform or a three-slot suit, so 2.21.3 doesn't swap protective wear for radiation or Ignis Latex. Checked from its XML (workshop 2764968387), not in play. |
| Home & Harbor (DLC) | The attack subs (the loan sharks of "deeply in debt", the coalition and separatist attacks) spawn their crew as Team2, which vanilla's `IsOnPlayerTeam` counts as a player team; since 2.21.2 CWP asks `OnOurTeam()` (the main sub's team), so they are enemies: armed hostiles for the fire coordination, threats for the watch and the turrets. The 2.21.3 combat loadout starts on such a craft's approach only once its crew is a tracked contact; a craft within 30 m with hostiles nobody tracks is reported (【戰備】 "敵船沒被追蹤到", monitor M-B10). Not yet seen in a round. |
| Improved Husks | Overrides `huskinfection`; CWP's husk logic works by identifier and resistance, unaffected. |
| Medkits Assorted | Its kits fit in pockets; CWP's pocket logic uses any container. |
| PerformanceEnhancement | Client only. When it warns that LuaCs also patches `MapEntity.UpdateAll`, set `clientMapEntityUpdateInterval` to 1. This can cost CPU. Keep off-screen character updates enabled in single player. |

## Submarines

CWP reads each submarine's layout at round start instead of relying on fixed names, so vanilla and workshop subs work
the same way:

- **Storage zones** come from room names, cabinet labels and the devices in each room (medical, engineering, command,
  ways out, armory, cargo). The console line `[CWP 收納] 分區：…` at round start shows how the sub was zoned;
  `cwp_storage` lists every cabinet. Each kind of stock gets one main cabinet per place (a `cwphome:` tag saved with the
  sub; a player's `!cabinet weapons` at the open cabinet or `cwp_storage home` changes it), and one plain cabinet by the workshop is the empties bin (`<Empties bin>`).
- **Turrets** are scanned with their periscopes or controllers, loaders and firing arcs (re-scanned every 10 s); the
  watch and battle stations use whatever the sub has.
- **Ways out**: doors and hatches to the sea that have a button (also one that works the airlock's other door), moonpools and open shafts. Not the hatch of a docking port: only docking opens it.
- Reactors, pumps, oxygen generators and suit lockers are found by their components, not by names.
- Submarines docked to yours on the same team (shuttles, drones) count as part of the crew's sub for storage and
  turrets. They keep their own set, and so does a cargo sled that takes diving suits (`<StockFixes craftset>`).

Tested on a dedicated server with 2.10.0: K-01 Nautilus (workshop), Humpback and Typhon. The self-test passed (35/35)
on each, and zoning and the turret watch worked.

What can differ from sub to sub:
- A sub with few suit lockers ends up with suits on the floor. The floor-sweep report lists items no cabinet has room
  for.
- A turret with no controller linked to it can't be manned by bots (the same as in vanilla).
- Battle stations start when a known hostile is inside a turret's range. On a small sub with short-range guns that
  happens later than on a big one, by design.

## Mods that cause trouble

- **More Informative Descriptions** (3647060108): unfinished; it waits forever for a config that never loads and
  prints "Конфиг еще не готов, ждем еще 2 секунды..." every 2 seconds (2,500 lines in one session). Its descriptions
  also need Neurotrauma. Not a CWP conflict, but it floods the console log CWP reports go to; disable it.

## Not tested / limits

- **Neurotrauma** and other medical overhauls: CWP's first aid follows the game's treatment data. With a different
  medical system bots may treat less well than that mod's own AI expects. If needed, switch off CWP's first aid for
  non-medics in the profiles (`firstaid="false"`). What CWP knows about a medical mod beyond its items' own data is in
  `medical.xml`, one pack per mod: Neurotrauma CS, and its add-ons NT Medical Records, NTCS Mission Expansion and NTCS
  Gene Adaptation (only read while the mod is enabled; `cwp_medical` lists what was read and any wrong id). With
  Neurotrauma, where no blood pack can be made aboard, the medic also keeps a blood bank at sea (`<BloodBank>`): it draws
  blood from healthy bots of the crew (never from a player; from an escort passenger only in an emergency), and a donor's
  drawn blood isn't given back. Without Neurotrauma it does nothing.
  Checked against **Neurotrauma CS 2.0.18** (2.20.1; before that 2.0.13 and 2.0.14h1). CWP reads Neurotrauma's plugin by
  reflection and names its afflictions and items by id, so at the start of every round it checks all of that and prints
  `[CWP 相容] Neurotrauma <version>：…`: one green line when everything is there, a red line per missing member or id
  with what it costs, and a note when the installed version is newer than the one checked. What 2.0.18 changed for CWP:
  the tamponade is cleared by drainage unless `NT_OpenCloseTamponade` is on, bleeding turns into blood loss at half the
  former rate (vanilla's own update is skipped), two new settings that are off by default. Radiation sickness, seizures
  and the health scanner are unchanged.
- **Items that irradiate from inside a container** (EK Mods' Incendium Fuel Rod: +2 a second within 1.25 m, always):
  with Neurotrauma that radiation never wears off by itself. CWP finds such an item aboard once someone is caught by
  it, says where it is and keeps the bots away (`<Hazards aboard>`), but only you can get rid of it: take it apart or
  throw it out.
- **Other bot AI mods** (that rewrite objective priorities, following or combat) may fight over the same decisions. The
  compatibility report names them; disable one side's overlapping feature.
- The bots' lines are in English, Traditional Chinese, Simplified Chinese, Japanese and Russian (2.24.0), each player in his own
  language; a game in any other language gets English. No native speaker has read the last three yet. F3's problem and key lines are
  in English and Chinese, most detail lines and the output of the `cwp_` commands in Traditional Chinese.
- The 2.21.0 work board, personalities, reactor warden, far fire and CPR runner, and the 2.21.3 fixes, have not been
  run in the game yet. If one clashes with another mod, switch that feature off (off means vanilla since 2.22.9), or
  hand the board kind to vanilla with `cwp_board off <kind>`; there is no way back to 2.20.7 any more.
- (2.21.3's fire coordination patches on `AIObjectiveCombat` are gone since 2.22.2; the weapon gate on `UseWeapon` stays.)
- The 2.21.3 combat loadout reads modded armour by its damage modifiers, speed and skill effects: a cursed item or one
  slower than `combatslow` over the whole body is never picked, several-slot suits are left alone, and an item whose
  effect depends on its condition is scaled by it. A locked armour cabinet is skipped. The `[CWP 裝備] 評分掃描` line of
  `cwp_board check` lists how every wearable of your mods was classified.
- The 2.21.3 fire clock recognises an item that explodes in a fire by its content (an `OnFire` status effect with an
  `Explosion`), so a modded explosive counts if it is built the vanilla way; `cwp_board check` lists welding fuel and the
  oxygen tank as a sanity check.
- Exploring (2.14.0) has been tested with one wreck, one beacon station and one ruin, on a server with no players connected.
  Hostile outposts, Thalamus, automatic turrets and real players haven't been tested. See the changelog for details.
- Turrets: CWP seats the watch and the gunners at a turret that can aim at the threat, but vanilla still picks the
  target, and fires within vanilla's AI range (35 m) only (2.21's far fire, `<FarFire>`, was removed in 2.22.2).
- Wrecks: only items lying loose can be ordered to be hauled (items in cabinets can't be clicked in the world).

## Reporting a problem

Please attach the console log (`Barotrauma/ConsoleLogs/DebugConsoleLog_*.txt` of the session; with your own server,
the `Server` one), the output of `cwp_compat`, and your mod list. Since 2.21.3 a round's `[CWP 回合]` lines
(one at the start, the report at the end), its `[CWP RESULT]` line and its `[CWP 稽核]` lines are usually enough to start with.
