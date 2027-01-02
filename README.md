# Crew Work Priorities (CWP)

**A coordinated AI crew for Barotrauma.** CWP is a LuaCs C# mod that runs the bot crew like a real crew. Damage control
starts from the rooms that matter most. Fires get as many hands as they need. One bot owns the reactor. Medics plan each
casualty's care and reach the wounded behind the line. Gunners take seats that can aim at the threat. Escorts suit up and
follow you out of the airlock. Between fights the sub is kept tidy and stocked, and when you take the helm to leave port
the crew is called back aboard. Each piece of work is decided on one board, priced in expected lives. Every life weighs
the same, player or bot. Players are counted but never assigned, and your orders always win. Turn a part off and that
part is vanilla again.

[繁體中文說明](README.zh-TW.md) · [Changelog](CHANGELOG.md) · [Compatibility](docs/COMPATIBILITY.md) ·
[Settings reference](docs/generated/SETTINGS.md) · [Contributing](CONTRIBUTING.md)

![A diagram of the mod at work, not gameplay: jobs go on one board and each gets one bot](workshop/preview.gif)

**Contents:** [What it looks like](#what-it-looks-like) · [What it is](#what-it-is) ·
[Requirements and installation](#requirements-and-installation) · [The crew by ship system](#the-crew-by-ship-system) ·
[The work board](#the-work-board) · [Diagrams](#diagrams) · [Settings](#settings) · [Console commands](#console-commands) ·
[Reading a round](#reading-a-round) · [What has been tested](#what-has-been-tested) · [Development](#development)

## What it looks like

Filmed in the game (2.26.1, a test server, the vanilla submarine Typhon). The places, the wounds and the orders were set up; what the crew does and says
is its own.

<!-- demo -->

![In the game: a player orders a guard with the command wheel, the bot says Aye, then guard, medic and helper leave the airlock together](docs/images/demos/escort.gif)

**Production status**. Check `cwp_board goals` for pending approvals, assigned makers, batch progress and actual pickup. An interrupted trip can be reassigned before fabrication starts.

**After a mod update (2.28.5)**. With Mod list check enabled, the first single-player or server launch saves a baseline. On later restarts, open F3 and enter `cwp_mods` to see which items, recipes or medical effects changed and which crew tasks to retest. See [Compatibility](docs/COMPATIBILITY.md).

**Coordination (2.28.4)**. A runner already fetching a turret box can finish for up to 15 seconds in safe conditions after a boss warning. Track urgent production and collection under the patient's care goal. Runners check station fuel again before pickup. Routine prompts follow a crew introduction. Gear comparisons leave room for your reply.

**Equipment comparison (2.28.4)**. With client-side C# enabled, hover a shop purchase or a fabrication recipe to see base attributes next to your equipped item. The difference is preview minus equipped, in percentage points for percentages. A dash means no reliable comparison. Change this local option in Logistics in single player before joining a server.

**Handoffs and decisions (2.28.3)**. Runners verify the recipient when care changes hands. Medical dismantling needs explicit consent. With emergency crafting enabled, a crew rescue can use ordinary shared materials for a timely batch. Making medicine for passengers requires approval. A timely crew rescue may use the last ordinary shared materials when nobody can answer and emergency crafting is enabled. In calm conditions a security officer can request ammunition and a long gun separately. A courier can deliver a single piece of equipment to a crew member on duty. Engineers wait for approval and for the player to let go before taking over a repair. Players hand over loaned welding tools in person and the borrower brings them back. A field leader can be asked about an early return. Reaching the oxygen safety limit still triggers withdrawal.

**Tools and supplies (2.28.2)**. Crew compare welders and cutters by the work they can do. Low fuel calls for a compatible refill. Upgrade and craft requests compare lasting benefits. Use `cwp_carry` and `cwp_board why` to investigate gear and errands.

**Bags and departure (2.28.1)**. Crew without a bag have first pick. When the only suitable shared pack contains supplies, a crew member short of space or preparing to leave asks permission. Turn these requests off under Logistics, Outfit. Pockets can fill compatible kits in the main inventory or inside a bag. Use `cwp_carry` to inspect ordinary space and what each bot keeps.

**Crew requests (2.28.1)**. A crew member can request a missing or preferred piece of equipment. At port a medic checks the kit before departure. Approve one batch, decline or defer in the decision window. A qualified crew member can take the job. Home settings control the two prompts separately.

**Cooperation (2.28.1)**. Run `cwp_board goals` to see the tasks serving each active goal. Use `cwp_board goals care` for patients or `cwp_board goals battle` for battle stations. The report distinguishes travelling, at work, waiting for a prerequisite, parked, and ended.

**Station missions (2.28.1)**. Order a party into a mission outpost even with *Into friendly outposts* off. Ordinary visits still use that setting. Run `cwp_board team` to see who is on the way, who has entered and who has reached you. Guards can depart with a loaded weapon. The medic keeps the assigned supplies.

**Take people along.** Command wheel → Movement → *Escort me outside* → Guard, Medic or Helper, for each of them. Watch them fetch suits, guns and
lamps by themselves and leave together. The water is lit brighter than in play.

<!-- demo -->

![In the game: a player orders a bot to go mining, it answers, leaves by the airlock and cuts ore out of the rock](docs/images/demos/mining.gif)

**Send somebody mining.** Command wheel → Movement → *Go mining* → *Around the sub*. The bot gets a cutter, goes out, cuts what is within 50 m and puts
it away aboard. The water is lit brighter than in play.

<!-- demo -->

![In the game: a crewmate's heart stops, the medic does CPR and calls for adrenaline, another crewmate runs to fetch it](docs/images/demos/first-aid.gif)

**Two at a patient.** No order needed: the medic stays at the CPR and asks for what is missing, somebody else brings it. Only with Neurotrauma; the
game itself has no cardiac arrest.

![Illustration, not gameplay: crawlers attack, a hole opens in the cargo hold, one bot welds it once nothing is near while the gun keeps firing](docs/images/scenes/breach.gif)

And drawn: a breach in a fight. More picture stories (illustrations, not gameplay):
[when you go down outside](docs/images/scenes/you-are-down.png) · [you at the gun](docs/images/scenes/you-at-the-gun.png) ·
[you at the fabricator](docs/images/scenes/you-at-the-fabricator.png) · [broken ribs](docs/images/scenes/broken-ribs.png) ·
[a real round, replayed](docs/images/scenes/replay.png).

## What it is

CWP sits between the game's own bot AI and you. It runs only where the bots are simulated: the dedicated server, or your
computer if you host. It reads the game through Harmony patches. It acts by giving bots vanilla's own objectives
(repair, extinguish, rescue, go to), always with a priority below your orders. It started as a change to the order in
which bots pick their jobs, and each play session added the next thing a bot got wrong. That covered the medic who never
reached a wounded player, the crew that stood idle while one gunner fought alone, and the bot that took its suit off in
a flooding room. The name stayed.

**Which parts are there, and what crosses between the game, CWP and you?**

```mermaid
flowchart LR
    subgraph P["You (the player)"]
        P1["Command wheel orders<br/>(with CWP's 4 new orders)"]
        P2["Chat: !bring steel 5 / !拿 鋼 5,<br/>!cabinet, !status, !busy, !lang"]
        P3["F3 console: cwp_status,<br/>cwp_board why, cwp_config,<br/>cwp_board emergency"]
        P4["CWP Settings window (ESC)"]
    end
    subgraph C["CWP (server or host only)"]
        C1["Awareness: what the crew<br/>saw, heard or was told"]
        C2["Ship mode + incidents:<br/>breach, fire, enemy sub, casualty, departure"]
        C3["Ship systems: damage, fire, power, medical,<br/>combat, sortie briefings, station escorts, stock, port, helm"]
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
    C3 -.-> TOOL["Compare tool output and check supplies separately"] --> ORQ["Crew requests one batch"] --> ORB["Check materials, assign and verify receipt"] --> C5
```

**What happens in a round when something goes wrong aboard, and where does it stop?**

```mermaid
flowchart TD
    A["Something happens: a breach, a fire, a wound,<br/>an enemy sub, a player surrounded outside, the helm taken to leave port"] --> B{"Did the crew see<br/>or hear it?"}
    B -->|"no, only a smell or a knock"| B1["A clue: the board sends a bot to look"] --> B
    B -->|"yes"| C["Incident opened (F3: Detected)"]
    C --> D["Work board offers the work:<br/>Life first, then the ship, then the rest"]
    S["Stops here: Board mode=off or shadow,<br/>a kind handed to vanilla (this round),<br/>the system's switch false,<br/>root enabled=false (next round)"] -.->|"vanilla only"| D
    D --> E{"A bot free, able to reach it,<br/>risk under its cap?"}
    E -->|"no"| E1["Nobody: the reason in F3 (red if none),<br/>a bot says it on the radio"]
    E1 -->|"retried every second"| D
    E -->|"yes"| F["Bot leased (cwp_board who)"]
    F --> G["Vanilla objective runs"]
    O["Your order (command wheel)"] -.->|"pauses the lease; the bot<br/>asks you, never leaves your order"| G
    G --> H{"Watched every second"}
    H -->|"transfer to a ventilator stalls"| VB["Treat in place and reassess"] --> D
    H -->|"bot stopped, left or went down"| I["Handed over to another bot<br/>(logged, cwp_board why)"]
    I --> F
    H -->|"risk too high or no way through"| J["Gave up, says why"]
    J --> D
    H -->|"done"| K["Contained"]
    K --> L{"Breach, fire or<br/>enemy sub?"}
    L -->|"yes, once the ship is quiet"| M["Recovery checklist: doors, survey,<br/>suits, extinguishers, reload, armour"]
    L -->|"no"| N["Back to readiness"]
    M --> N
    ORP{"Batch still needed and approved?"} -->|"yes"| D
    ORP -->|"declined or stale"| ORN["No production"]
```

The [architecture notes](docs/ARCHITECTURE.md) have the detail behind each box.

## Requirements and installation

- Barotrauma **1.15.x** (built against 1.15.40.0).
- [Lua For Barotrauma (LuaCs)](https://steamcommunity.com/sharedfiles/filedetails/?id=2559634234), enabled, **with C# allowed**.
  Accept when the game asks whether to run C# code, or set `CsRunPolicy` to `Enabled` in
  `Data/Mods/LuaCsForBarotrauma/SettingsData.xml`.
- **Multiplayer:** CWP runs on the server, or on your computer if you host from the game. Everyone needs the mod because it
  adds orders and texts. Players who join get it from the Workshop.
- **Steam Workshop:** subscribe, then enable CWP below LuaCs in the mod list.
- **Manually:** copy `CrewWorkPriorities` to `Barotrauma/LocalMods/` and enable it. If you are updating, **remove the old
  folder first**. Your own settings live in `ModConfigs/CrewWorkPriorities/settings.xml` and survive the update. If old
  source files stay behind, the mod won't load.

**Did it work?** When you enter a lobby or a game, the console shows one line, `[CWP] … loaded: …`, with the version, the settings
sections read, how many settings you changed and how many patches were bound. Once the first round starts, a `[CWP 相容]` line says
how many mods it adapts to and how many methods it shares with other mods (`cwp_compat` lists them); it's in F3 in single player,
for a host in the server's log file. If the first line is missing, LuaCs isn't enabled or may not run C#. If it says `Compilation
failed`, the game and LuaCs versions probably don't match. On a server or in single player CWP then gets itself ready in the
background, so that the first round doesn't have to (`<RuntimeFixes warmup>`; the log file says when it is done).

| Way to play | What CWP does there (2.26.0) |
| --- | --- |
| Single player: campaign, missions, sandbox | On; the chat commands are answered in the chat box |
| Hosted from the game, alone or with friends | On; the host and players with every permission change the settings |
| Dedicated server | On; players with every permission change the settings, in the window or with `cwp_config` |
| PvP, the tutorials | Off for that round, whatever the settings say: everything is the game's |
| The submarine editor's test | On, but nothing learned there is kept |

CWP changes no game content. It recognises modded weapons, medicine and gear by what they do. Tested mods, submarines and
known limits are in [COMPATIBILITY](docs/COMPATIBILITY.md). How CWP reads items from other mods, and how a mod author
corrects what it gets wrong, is in [MOD-ITEMS](docs/MOD-ITEMS.md).

## The crew by ship system

Each system below says what the bots do, what you see in F3, and the switch that turns it off. Off means vanilla. Every
switch, with its default and note, is in the [settings reference](docs/generated/SETTINGS.md).

### Damage and pressure

- **What the bots do:** leaks are sealed from the most important rooms outward, from inside where the welder reaches and else from
  outside. A sub that is too heavy and sinking gets its ballast breaches sealed too. In the quiet part of a fight one bot
  welds the hole in a ballast tank or airlock, when nothing is near it or on its way to the hull and there is a way back out (2.26.0).
  A bot without a suit leaves a room before it turns deadly. The doors of a flooding compartment close once nobody
  unprotected is left inside, and never on a player. One decision per door weighs flood, fire, pressure, reopening,
  patrol, rescue and battle, and a door a player moved is left alone. While an enemy shoots, vital rooms come first and welding
  from inside goes on (see [Combat](#combat)). Once the ship is quiet, a recovery checklist
  reopens the doors the crew shut, walks the hit rooms again and stows the suits.
- **In F3:** `[CWP 破洞]` per breach incident (detected, nobody on it with the reason, assigned, working, contained,
  recovered), `[CWP 門]`, `[CWP 收尾]`. A red line names any breach nobody was sent to without a reason.
- Crew can use foam on clustered breaches and weld from outside in calm conditions.

- **Off:** `<ShipFixes pressuredoors>`, `<IncidentFixes recovery>`, `<SealGuard enabled calmballast>`; the board's kinds through
  `<Board kinds>`. The board-run doors and seals (`<BoardFixes doorboard>`, `<BoardFixes weldboard>`) are kept restore
  switches (see [Settings](#settings)).

### Fire

- **What the bots do:** up to three hands per burning room, priced by who is at risk. A hand that isn't shrinking the
  fire is replaced after 20 s. Afterwards the extinguishers go back to their brackets.
- **In F3:** `[CWP 火場]`, `[CWP 滅火器]`, and the round line 火場.
- **Off:** `<FireSafety enabled>`, `<Extinguishers enabled>`; the board-run fire team is the kept switch
  `<BoardFixes fireboard>`.

### Power and the reactor

- **What the bots do:** one reactor owner cools it, powers it up, swaps rods, puts it back on automatic and minds the fuel.
  It never touches a switched-off spare or a circuit-driven reactor. On a reactor that can only swap one for one, it
  swaps at about 1 s left, so every rod burns to 0. An important device without power gets a cause in F3. A broken
  junction box on a starved line gets a repair job, an open relay is only asked about, and batteries are charged when
  the reactor has power to spare.
- **In F3:** `[CWP 反應爐]`, `[CWP 電力]`, and the round lines 反應爐 and 電力.
- **Off:** `<ReactorFuel enabled>`, `<ShipFixes starvedwhy>`, `<ShipFixes powerfeed>`; the single owner is the kept
  switch `<BoardFixes reactorowner>`.

### Medical

[![Illustration, not gameplay: two armed bots come out to you, bring you in when you go down, give first aid on the spot and take you to the bed once the way is safe](docs/images/scenes/you-are-down.png)](docs/images/scenes/you-are-down.png)

- **What the bots do:** each casualty has one care plan: the next step, who goes, and, when nobody comes, one reason,
  also told to a player who waits. The board picks who treats and who carries. Every life weighs 1, and the carer's
  skill is priced as retries. CPR and life-savers are given where the patient lies, and a lone rescuer keeps up CPR
  while a crewmate brings the adrenaline. Surgery's surgeon and closer are granted by the board. Medication follows an
  order you can audit, with one `[CWP 給藥]` line per dose and a red line only when a rule is broken. With Neurotrauma
  there is no opiate in arrest. A treatment put off is done in the next calm. In a crisis the one missing life-saver is
  made. Blood is drawn from fitting donors, typed and given.
- **Move Up (2.28.1)**. On the host or with full admin rights, use `cwp_board battle start` for a temporary watch. Use `cwp_board battle` to check the order and all guns, `cwp_board team` to see escort equipment and returns, and `cwp_board emergency` to check each rescue role.
- **Security briefing (2.28.1).** Run `cwp_board assault ship` for a vessel or `cwp_board assault station` for an outpost. Use `cwp_board assault prepare station` to follow a confirmed hostile station. The officer reports the watch, escorts, armory and gear. Choose the team with *Escort me outside*. [Usage and limits](docs/TESTING.md#security-briefing)
- **Boarding defense (2.28.6).** Gunners can leave an attacked periscope and call for cover. If a teammate blocks a shot, crew try to clear the line inside the room. Players keep control of their movement. The shooter holds fire until the line and blast area are clear.
- **Medical standby (2.28.6).** A qualified medic on standby can take a surgery job. On a detached station, a nearby escort with supplies can help a conscious teammate in critical condition.
- **Outside escorts (2.28.6).** Use *Escort me outside* to take a guard along on a quiet trip. Automatic reinforcements respond to danger and casualties. Nearby players share a reinforcement limit. A guard dismissed by a player stays off that player's trip unless called again or needed to rescue a casualty.
- **Sharing air.** An escort keeps enough oxygen for the return trip. If the recipient changes tanks or reaches breathable air, the escort cancels the handoff.

- **When breathing stops (2.27.1, with Neurotrauma):** a crewmate can fetch an Ambu Bag with a usable tank while the primary rescuer is on the way.
  If the transfer to a ventilator stalls for four seconds, the crew resumes care on the spot. Open F3 and type `cwp_board emergency` to see assignments and delays.
- **When you go down (2.25.2):** first aid where you lie, then bots carry you to a bed or operating table, if there is time for
  the trip and the operation and the way is safe; a torn aorta or carotid artery, a cardiac arrest or heavy internal bleeding is
  treated where you lie. Bots and passengers get the same rule. Someone down in a wreck, a ruin or a friendly outpost is fetched.
- **What can wait (2.26.0, with Neurotrauma):** broken ribs or a broken neck under a bandage are named by the ward round as held for
  now. In port, when it is calm and everything is aboard, the medic calls one bot at a time to the bed for broken ribs, neck or
  skull, never at sea; about your own you are only told. Old bandages and the casts of healed limbs come off on the ward round,
  because they slow their wearer for good. The round sees the hurt first and goes on when a threat is only in sight.
- **When you are the medic (2.25.2):** a bot brings what you lack and tells you what saves the life; your CPR counts, and an
  operation you walk away from is closed after asking you.
- **The surgeon:** on a dying patient only the life-saving operations; the operation goes on in an arrest
  while someone else does CPR; tools are fetched through one supply rule (locked, other side of the dock, by a hazard,
  in someone's hands), assistants stage the table while the surgeon operates, surgical consumables are rows in the stock
  ledger, and at an outpost with a clinic the medic says once what the clinic can treat and about what it costs.
- **In F3:** `[CWP 急救]`, `[CWP 醫療]`, `[CWP 給藥]`, `[CWP 手術]`, `[CWP 手術台]`; `cwp_medreport` for the crew
  right now.
- **Off:** `<Medical enabled>`, `<Surgery enabled>`, `<Resuscitation cpr>`, `<BloodBank enabled>`,
  `<CareFixes craftincrisis>`. These also turn the Neurotrauma-aware care off: `<Integrations neurotrauma>` turns off
  only the adapter's affliction name aliases (Neurotrauma's surgery, blood types, fractures, organs and consciousness are
  known whenever it is loaded). Being carried: `<Surgery carryplayers>`, `<Teamwork ashore>`; help for a player who treats:
  `<Partners medic>`. What can wait: `<Surgery elective>`, `<Medical dressings>`, `<Rounds alert>`. The surgeon's parts go off one by one: `<CareFixes urgentonly cutinarrest makeroom prepurgent propofol
  surgerycraft clinic>`, `<StockFixes surgical homelist>`.

### Combat

- **What the bots do:** someone keeps watch at a turret while under way. Before monsters are in range, the crew goes to
  battle stations, and one plan seats every gunner where the turret can aim at the threat. Gunners never fire with crew
  in the line.
- **Fighting back while repairing (2.25.2):** under fire the crew weighs how fast the ship is being broken against how fast it can
  mend it, and splits its hands between guns and leaks. The aim is that a gun that reaches the attacker stays manned and fed,
  unless leaving it is what saves the ship. If the ship would go first, you hear which way to pull away.
- **Good rounds are kept (2.26.0):** turret rounds made of alien material (physicorium and the like) or many times the price of a
  plain one wait for bosses and enemy vessels; small creatures get plain ones. With no plain round left on the shelves, a good one
  fills an empty slot in calm, and in a fight is brought once the gun is less than half full; a gun about to run dry takes the nearest.
  What you load stays in (rounds loaded before 2.26.0 come out once). Which ones count is read from recipe and price, mods' rounds included.
  The NPC security officer chooses which guns get priority for good rounds based on what each gun can engage. You can keep firing without answering a prompt. If the runner is out of earshot, a crewmate who heard the order can pass it on in person. The runner keeps moving and can change the choice only before pickup.
  A new caregiver can redirect a life-saving delivery during resuscitation. A welder can cancel an unneeded fuel run. Both messages can travel through one witness. A missed call leaves medical reassessment to the board and the fuel check to the next meeting.
- **You at a gun (2.25.2):** you hear what that gun can hit, where and how far, and when ammunition is coming.
- **Weapons by tier (2.25.2):** in peace the crew wears pistols; rifles, shotguns and submachine guns wait loaded in the armory and
  are fetched when enemies board, the station is attacked, someone goes outside with you, a hostile craft closes in or you order a
  fight. Launchers and flamers stay put unless you hand one over. The tier is read from each weapon's own definition, so weapon mods need no list.
- **Boarders and enemy subs:** a bot without a usable weapon is brought one, also from a locked cabinet. When a crewmate wrestles a boarder, shooters hold fire and non-combat bots step out of the way. An armed passenger holds his fire too while one of us is in the way
  (2.26.0). An enemy sub nearby is
  one tracked incident; when you board it, two armed bots come with you. A player outside who is surrounded gets armed
  backup under the boarding risk caps. The escort kit tops up the ammo for the sortie.
- **In F3:** `[CWP 攻防]`, `[CWP 射界]`, `[CWP 敵船]`, `[CWP 增援]`, `[CWP 協同]`, and the round line 戰鬥協助.
- **Off:** `<Gunnery watch>`, `<Gunnery plan>`, `<PreciousRounds enabled>`, `<CloseCombat enabled guests>`, `<Armory enabled>`, `<IncidentFixes enemyvessel>`,
  `<CombatFixes fightback armoryammo>`, `<Partners spotter ammo sonar>`; `<Sidearm peace="best">` carries the best weapon in peace.

### Outside

- **What the bots do:** guards, medics and helpers come with you (the *Escort me outside* order). They suit up, follow,
  keep formation, fight, treat, mine and carry lights. Everyone finds the way back, even out of caves. An outside rescue
  that can't get through tries another exit, waits for armed backup when a monster is near, and always says why it gives
  up. Wrecks and ruins the crew has been inside can be salvaged. Outposts, friendly or neutral property and a player's
  body are never salvaged.
- **In F3:** `[CWP 陪同]`, `[CWP 出艙救援]`, `[CWP 拾回]`.
- **Off:** `<Escort enabled>`, `<OutsideRescue enabled>`, `<Mining enabled>`, `<IncidentFixes salvagewrecks>` (off by
  default), `<IncidentFixes salvage>` (an enemy sub's salvage, off by default).

### Logistics and stock

- **What the bots do:** one stock ledger keeps targets for suits, oxygen, welding fuel, extinguishers, spare rods and cells.
  A shortage becomes a move, refill, recycle, craft or salvage job. What nothing aboard can close is advised once at the
  next store with its price; bots buy only if you turn on `<Purchase mode="ask">` and answer `!buy`. Every kind of item has one
  home cabinet chosen by zone, and scattered stock is gathered there; type `!cabinet weapons` (`!櫃子 武器`) at an open cabinet
  to say yourself what it is for, or `!cabinet keep` (`!櫃子 別動`) and nobody touches it. Bots clear the floor, recharge tanks and batteries, and recycle empties and spent rods; six or
  more empties with the same way out go in one crate. At sea 6 of every material are left for you and for repairs. In a fight
  nobody tidies up, and what you have just put down stays where it is for two minutes (2.27.0). When the lockers are full, sellable
  surplus goes to a sale pile you name with `cwp_storage sale`; you are asked in port. The mission's cargo is not sold, nor used as
  material (2.26.0).
- **In F3:** `[CWP 庫存]`, `[CWP 收納]`, `[CWP 回收]`, and the round line 庫存.
- **Off:** `<StockFixes ledger>`, `<Storage enabled>`, `<Refuel enabled>`, `<Recharge enabled>`, `<Empties enabled>`,
  `<StockFixes bulkhaul>` (the crates), `<StockFixes assign>` (your cabinets), `<FloorSweep vanillawaits>` (the game's own tidying).

### Home port and stations

- **What the bots do:** docked at your own Home & Harbor outpost, one bot stays aboard as the watch. The others restock
  the sub to targets and craft what's missing at our own fabricators, without touching what you're using. They keep the
  outpost's spares and storage, and rest once it's all done. Ask in chat and a free bot brings it: `!拿 鋼 5` /
  `!bring steel 5`, `!做 潛水衣` / `!craft divingsuit`, `!缺` / `!need` at a fabricator, `!取消`, `!狀態`, `!說明`
  (`!cancel`, `!status`, `!help`), in single player too. Name a bot with `!Brady 拿 鋼 5` or `!bring steel 5 @Brady`. Bots
  never take what you hold, have open, or just put down or made.
- **You at a fabricator:** pick a recipe, and a free bot brings the missing parts and puts them into the machine. When what is aboard can't
  complete it, nobody runs: you hear what is missing and whether the store here sells it (2.26.0; in 2.25.2 no delivery arrived).
  While you have the machine open, nobody makes anything else in it, unless a life hangs on it.
- **Boat and station as one home (2.26.2):** the side that is short is supplied from the other. The station gets only what it uses up: oxygen, fuel, food,
  bandages, ammunition; ores and materials come aboard, crates for new modules go in (2.27.0). The station's people work beside the crew, by the crate too, and used-up things are taken apart. Bots change into
  better gear lying there. The station's manager reports to you after docking. Not seen in a game yet.
- **The station as a home (2.23.0):** `!status` lists what the ship and the station need and who does it: the crew now,
  queued, or you. The crew says whether the station's power is enough and what to add, cleans rooms before pests nest in
  their vents, burns nests out, and idle residents help with hauling and cleaning. When something gets into the station, chores stop
  and everyone who can fight does (what only swims outside is left alone); the rest of the time they guard the people and the reactor. Only when the fight is
  really lost, and no player is awake in there, does everyone go back aboard with the downed.
- **Your call (settings tab, off as shipped):** buying the missing list (`!buy`), being asked before surgery while awake
  (`!operate`), and wiring a new device to the nearest junction box (`!wire`).
- **In F3:** `[CWP 母港]`, `[CWP 玩家要求]`, `[CWP 哨站]`, `[CWP 守站]`, `[CWP 清潔]`, `[CWP 蟲巢]`; `cwp_home` for the docked summary.
- **Off:** `<Home enabled>` (the home scope: the watch, restocking, the station's work and its departure rules),
  `<HomeFixes requests>`, `<HomeFixes fabhelp fabwhole>` (the fabricator), `<HomeFixes stock>`, `<BoardFixes dockscope>` (docked and calm, the sub's chores go to the crew
  aboard first), `<HomeFixes household powersense stationdefence cleaning nests stationhands balance stationgear stationscrap>` one by one.

### Navigation and departure

- **What the bots do:** someone takes the helm while you are away. With nobody at the helm, a sinking sub is taken up by
  the autopilot until you take the helm back. Stuck bots free themselves by taking another route, cutting through a door
  or asking for help. The pilot hears who is still outside. Before departure, the crew reports what's missing.
- **Routes (2.25.2):** in wrecks and beacon stations, waypoints that lead nowhere are joined for the round. Stretches of your own
  sub that keep catching bots are remembered (`cwp_route`); the sub's file is never changed. Idle crew spread over the rooms.
- **Departure recall:** once a player has held the helm for `<Home recalldwell>` seconds after docking, at any outpost and after
  the round's first five minutes, every crew bot that is outside and has no order of yours is sent back aboard. After
  `recallwait` seconds (90 by default) those still missing are named with a reason (down, under your order, can't get there…).
  It ends when nobody has held the helm for 15 seconds or the sub undocks. Whoever is still outside when you undock is named
  once. It needs `job` in `<Board kinds>`.
- **In F3:** `[CWP 出港]` (the recall, who did not come back and why, who was still outside when you undocked),
  `[CWP 掌舵]`, and the round line 出港.
- **Off:** `<Departure recall>` (the recall, the missing and the left-behind lines; it does not follow
  `<Departure enabled>`), `<Departure enabled>` (the departure safety check and its report only), `<Helm enabled>`,
  `<ShipFixes ascend>`, `<SelfRescue enabled routes>`, `<Sites mend offisland>`, `<Doorways idlespread>`.

### Cargo space and settings

In a round open **Logistics → Cargo and racks**. Diving suits and turret ammo boxes stay off cargo racks by default.
Allow either separately, or turn off the question at trading outposts. Zone storage and dedicated lockers still work.
Filter a tab by category, use **Switches only** or **Show descriptions**, or search across tabs by label, key or local explanation.

When gear occupies a rack, the crew asks a human captain, host, admin or another available player, in that order.
An idle crewmate who can reach you walks over and asks before the window opens. With speech muted, the window opens directly.
Selecting a cargo mission can prompt one reminder. Use `!cargo status`, `!cargo clear` or `!cargo skip`.
Free hands move eligible gear to suitable storage for up to five minutes. Success holds space until departure.
`!cargo skip` cancels the job and reminders for this stop. Mission crates and player belongings stay put.
Keep player requests, storage, reshelving and work-board chores enabled. Free slots do not guarantee mission capacity.

### Who did what in an emergency

With **Medical reports → Report care actions** enabled, the person who used a treatment, supplied oxygen,
started CPR, handed over medical supplies or carried someone to safety can call it out over the radio.
Repeated actions by the same person are grouped by cooldown. Changing helpers gives the new helper a voice.
The medical mute, radio limits and report level still apply. A dose can take time to work.

### When a crewmate needs your decision

With CWP on your client, a private panel shows who is asking and what it costs. Click **Yes**, **No** or **Skip**.
After 45 seconds it closes without permission. Settings stay in the menu. The server checks the player and the situation again.

- **Freight.** Yes lets the crew clear the racks for this stop. No ends reminders for the visit. Skip leaves things as they are. Selecting a delivery can still prompt one reminder.
- **A passenger needs the last dose.** In passenger report mode, the caregiver can ask at the bedside about one reserved treatment. Yes allows this caregiver up to 60 seconds to use it once on this patient. Safety checks still apply. No ends requests for this condition. Skip waits at least two minutes. Emergency care keeps its normal priority.
- **Ore brought aboard.** Once per round, the crew may offer to process 2–4 newly mined pieces of the same kind from one common locker. They must have seen the ore outside this round. This needs player requests, deconstruction bins, work-board chores, calm conditions and an idle powered deconstructor. Yes allows five minutes to start the work, one piece at a time. Mission ore and protected items stay put.

On a client without the panel, cargo commands remain available. A missing reply never spends a dose or authorizes processing.

### Crew and speech

- For routine reports an idle speaker on the same ship can walk over and face the player. A busy crew, danger
  or an unreachable player keeps the usual channel available. Warnings, calls for help and order replies go out immediately.

- **What the bots do:** bots only react to what the crew saw, heard, was told over the radio, learned from an alarm or
  noticed through skill. Each bot's vanilla personality trait shapes who volunteers, who refuses, who asks for cover and
  how they answer your orders. A life, a player or a chore can never be refused. Radio chatter is free while the ship is
  calm and limited only in a crisis, when the lines that matter for a life come first.
  With Real Sonar enabled, its adapter keeps pings from sending a crewmate to investigate an explosion.
  The crew still responds to injuries. Change this under **Your mods → Real Sonar**.
- **You are one of the team (2.25.2):** the crew asks players and never assigns them: the pilot for a better position, a free player
  for work nobody else can take. Ignore it, or type `!busy`. `!status` also lists who does what, you included.
- **Your own language (2.24.0, first released in 2.25.2):** the bots' lines, the settings window and F3 follow each player's own
  game language, or the choice in the window's first row or with `!lang`: English, 繁體中文, 简体中文, 日本語, Русский,
  Español (España, `!lang es`) or Español (Latinoamérica, `!lang latam`). Spanish still needs native review.
  F3 has English and Chinese only. Other languages use English for F3, and much
  of its detail is still Chinese.
- **In F3:** `[CWP 心智]`, `[CWP 船況]` (the ship's mode: docked, cruising, alert, combat, flooding, abandon).
- **Off:** `<Speech enabled>` or `<Speech level>` (`off`, `quiet`, `normal`, `chatty`), `<Minds refuse>`,
  `<Awareness enabled>`, `<Partners asks share split>`, `<Speech perplayer>`.

**New orders** (command wheel, in five languages): *Escort me outside* (guard, medic or helper; give it to several bots
for a team), *Go mining* (near me or around the sub), *Exploration work* (search this room, restore the beacon station),
and *Haul it aboard* (on an item you can pick up). Your own orders always come before automatic work.

## The work board

Every system above publishes its work on one board, and the board is the one broker. Each task goes to one bot as a
lease that is watched every second. A bot that stops doing it is replaced, and every hand-over is logged. Work is
priced in expected lives: what going now saves over going a little later, minus the risk to whoever goes, the post left
behind, stock and time. Life work comes first, then the ship, then the rest. Each layer is solved exactly, and every
life weighs the same (player = bot). The numbers are estimates, and every approximation is labelled. A rescuer risks at
most 20 % (property 1 %) and backs out when it gets worse. Nobody is sent where they would become a second casualty.
Players count as hands but are never assigned: bots leave your seat alone, and damage control sends one less to the
breach you weld. A bot on your order asks you before it would go to the only job nobody else can take, and never leaves
your order on its own. `cwp_board why <bot | task>` explains any choice: the lives gained, what was subtracted, and the
runner-up.

A board kind that keeps failing is handed to vanilla for the round by itself, with one red line; `cwp_board off <kind>`
does the same by hand.

## Diagrams

Drawings of the code at this version, not screenshots; each is also made into a 1920x1080 gallery card for the Workshop
page (`docs/images/cards/`). The Mermaid sources, with the files each was checked against, are in
[docs/diagrams](docs/diagrams/README.md).

| | |
| --- | --- |
| [![How one task reaches one bot](docs/images/work-board.png)](docs/images/work-board.png)<br/>**How one task reaches one bot:** publish, price in lives, solve per layer; every grant passes lease admission. | [![The life of a lease](docs/images/work-board-lease.png)](docs/images/work-board-lease.png)<br/>**The life of a lease:** a vanilla objective below order priority, the sweep, a player's order, a kind that is off. |
| [![How CWP is built](docs/images/architecture.png)](docs/images/architecture.png)<br/>**How CWP is built:** the six layers and what each may use. | [![How the game calls in](docs/images/entry-points.png)](docs/images/entry-points.png)<br/>**How the game calls in:** LuaCs hooks, Harmony patches, the think hook, your settings, the F3 lines. |
| [![Medical care with Neurotrauma](docs/images/medical-care.png)](docs/images/medical-care.png)<br/>**Medical care:** triage, the care plan, the one supply rule and the runners. | [![Carry, surgery and the round clock](docs/images/medical-surgery.png)](docs/images/medical-surgery.png)<br/>**Carry, surgery and the round clock:** bed or in place, always closed; a bot saving you holds the round. |
| [![The ship's state machines](docs/images/state-machines.png)](docs/images/state-machines.png)<br/>**The ship's state machines:** incidents set the ship mode, which gates recovery and chores. | [![The crew's state machines](docs/images/crew-machines.png)](docs/images/crew-machines.png)<br/>**The crew's state machines:** leases drive each bot; the recall goes back to the board. |
| [![Combat and damage control](docs/images/combat.png)](docs/images/combat.png)<br/>**Combat and damage control:** what the crew knows starts each response; recovery after containment. | [![Working with other mods](docs/images/compatibility.png)](docs/images/compatibility.png)<br/>**Working with other mods:** adapters declare facts; patches on the same method are reported. |
| [![Home port and outposts](docs/images/home-port.png)](docs/images/home-port.png)<br/>**Home port and outposts:** home jobs, the ship's watch, residents' things, the departure recall. | [![Supplies and equipment](docs/images/logistics.png)](docs/images/logistics.png)<br/>**Supplies and equipment:** one stock ledger, each gap's first possible remedy, storage and gear. |
| [![The station is home](docs/images/station-home.png)](docs/images/station-home.png)<br/>**The station is home:** the household list, who does what, an attack, and what is your call. | |

## Settings

**Personal gear and equipment requests (2.28.6)**

Open **ESC → CWP Settings → Logistics**, search for a setting and apply your changes. These rules cover crew bots managed by CWP on the player's team.

| Goal | Controls |
|---|---|
| Keep a tool between steps | Carry grace defaults to 60 seconds. Active or paused jobs and pending deliveries can keep the item longer. Inspect the reason with `cwp_carry`. |
| Pack and return items | Enable Pockets for accessible belts, backpacks and suitable pouches. Tidy handles surplus returns to cabinets during quiet periods. |
| Lend supplies | Crew ask reachable teammates for spares. If only a player has the item, Ask players gives them 45 seconds by default to hand it over. Handover waits for a suitable free slot. |
| Tune everyday upgrades | Least gain defaults to 3 points and the slot hold to 600 seconds. Raise the gain to skip marginal upgrades or the slot value to favour storage. Enable Keep worn gifts to retain clothing you gave a bot. |
| Share clothing and bags | Hand over to others allows an in-person exchange after learning of a need. Disable Ask to take stocked bags to limit automatic collection to empty bags. |
| Follow equipment requests | Enable Auto-craft and Crew equipment requests, and keep work board chores enabled under Advanced. Crew use their job profiles and feasible recipes. Check `cwp_board goals supply`. Only approved requests start gathering materials. Skipping or approving delays repeat requests by at least 180 seconds by default. Declining lasts until the next docking. |

For an individual assistant, put the [personal gear example](docs/gear-request.example.xml) inside the root of the host's `ModConfigs/CrewWorkPriorities/settings.xml`. Substitute their exact name and merge into an existing `Character` entry if present. This assistant prefers helmets in the listed order and seeks a cutter by performance in quiet periods. Crew check stock before proposing a missing item or an upgrade. Personal profiles take precedence over jobs. Medical supplies and ammunition have separate replenishment rules.


- **The window:** press ESC. The pause menu has a **CWP Settings** (CWP 設定) button under vanilla's Settings. It has tabs
  per system and a search; its first row is your own language. Changes wait until Apply. In a lobby or a round the same window is
  also the page of CWP in the game's Settings > Mod Settings (`<RuntimeFixes modsettings>`); in the main menu that page has the 100
  most used settings, for your next single-player or hosted game. In multiplayer only the
  host and players with every permission can change settings; on a dedicated server also `cwp_config` in its console.
- **Presets:** 原版 (vanilla: from the next round CWP's behaviour is off), 平衡 (balanced: the shipped values), 全自動
  (autonomy: balanced plus salvage and combat gear at the alarm). The previous file is kept as `settings.prev.xml`
  (`cwp_config preset prev`).
- **Your file:** `ModConfigs/CrewWorkPriorities/settings.xml` holds only what differs from the shipped `priorities.xml`
  and survives mod updates. `cwp_config set <section>.<attribute> <value>` writes it for you. `cwp_config import <old
  priorities.xml>` moves the differences of an old edited copy over; a value that was only an old shipped default is not
  taken as your choice.
- **Off means vanilla.** Every behaviour has its own switch, and its note in `priorities.xml` says what false does. The
  root `enabled` is the master switch, applied at the next round start. `<Board mode="off" />` hands the whole work board
  to vanilla.
- **Kept switches:** the tab **Advanced** lists the remaining restore switches. Their false
  branch runs the 2.22.8 behaviour. Switches retired in earlier versions are always on, and an old settings file that
  still sets one gets one note per server start.
- **A quieter console:** only problems and key lines print by default. `cwp_log <area> detail` opens an area's detail
  lines, and every line is still written to `ModConfigs/CrewWorkPriorities/logs`.
- **F3 without other mods' noise (off by default):** with **Fold noise in F3** (`<RuntimeFixes quietf3>`) your F3 shows each kind of line
  from the game and other mods once and counts the rest in one row. Errors and the answers to your commands always show. All of it is in a
  `console_` file in the same folder; look through such a file before you post it, the game writes your account's name into it.
  `cwp_log f3` shows every line again, `cwp_log f3 key` folds them, also without the setting.

At 2.26.0 there are 329 feature switches, 382 values, 18 for upkeep and the 48 kept ones. Every key, its kind, default, range, when it
applies and its labels: [docs/generated/SETTINGS.md](docs/generated/SETTINGS.md).

## Console commands

| Command | What it shows |
| --- | --- |
| `cwp_status` | What each bot is doing and will do next, what it carries, jobs nobody covers, whether every feature is working, and the audit of this round |
| `cwp_board` | The work board: open tasks, who holds what, what can't be covered. `who`, `why <bot \| task>` (the lives gained, what is subtracted, the runner-up), `log [n]`, `check` (the self-checks, read-only; also run at each round's end), `on`/`off`/`shadow [kind]`, `minds`, `trait <name> <trait>`, `record on\|off`, `dump` |
| `cwp_config` | Your `ModConfigs` settings file: `get`, `set`, `reset <section>.<attribute>`, `schema`, `import <file>`, `preset vanilla\|balanced\|autonomy\|prev` |
| `cwp_log` | Which console areas print detail; `cwp_log <area\|all> key\|detail\|off`; `cwp_log f3 [key]`: your own F3 |
| `cwp_compat` | Which other mods (C# and Lua) change the same game methods, vanilla originals another mod skipped, small methods changed so late that CWP may have missed it (2.26.0), and each mod adapter's fixes |
| `cwp_mods` | How CWP covers each of your mods: its own data, recognised by function, boats and places, nothing for the bots; what it recognised in it and what is known to go wrong (also written to `reports/mods.txt`) |
| `cwp_medical` | What CWP knows about every affliction (vanilla and mods), what treats it and where that knowledge comes from; the full list goes to `medical.txt` |
| `cwp_meditems` | Every medical item of every mod and what CWP makes of it (`medical.xml`, Neurotrauma, declared, derived, avoided, with the reason); `cwp_meditems <filter>` |
| `cwp_medreport` | The crew's health right now: what each patient has, what the medic will use or what is missing |
| `cwp_med` | Each medicine aboard, where it is and why it can't be used (`cwp_med stock <affliction\|item>`) |
| `cwp_items` | `removed [n]`: what CWP deconstructed or merged; `unknown`: items in the save from mods that aren't loaded |
| `cwp_route` | The stretches of your sub that keep catching bots; where you stand: `block`, `link`, `unblock [n]`; `clear` |
| `cwp_storage` | Each cabinet's zone and why, each kind's home cabinet; `home <kind> <id>`, `decon [<id> \| off <id>]`, `sale [<id> \| off <id>]` |
| `cwp_home` | The home port: docked or not, the watch, the backlog, the home jobs and who holds them; `cwp_home bring <item> [n]` |
| `cwp_weapons` | Every weapon with its tier (worn in peace, kept in the armory, never without being told, melee) and why; `cwp_weapons <words>` filters |
| `cwp_carry` | What each bot carries and who wants it; `cwp_carry <name>` for one bot |
| `cwp_ready` | What's missing before departure: fuel, ammo, diving gear, medicine, repairs |
| `cwp_perf` | How much server time each feature takes; the same table goes into the log file every 10 minutes and at the round's end (`[CWP 量測]`) |
| `cwp_catalog` | Writes `catalog.txt`: how every item was classified, modded ones included |
| `cwp_trace` | Job tracking on or off: every change of job, and why nobody handles a problem |
| `cwp_reload` | Loads the settings again |

## Reading a round

Every round ends with a short report: `[CWP 回合]` lines (one part per system, such as 出港, 手術, 庫存 and 效能) and one
`[CWP RESULT]` line. `[CWP 稽核]` lines appear only when something goes wrong, each naming the mechanism that acted. The
self-checks (`cwp_board check`, and by themselves at the round's end) print only failures and one summary line. Paste
those lines when you report a round. Which tag belongs to which `cwp_log` area is in
[docs/generated/F3-TAGS.md](docs/generated/F3-TAGS.md), and how to read the report is in
[TESTING](docs/TESTING.md#the-round-report-and-the-audit-2213). `python -I tools/digest.py <log>` turns a long log into one
summary per round.

What such a log holds, drawn: 160 seconds of a round played with 2.25.2, from `tools/scenes/replay.tsv`.

[![Drawn from the log of a real round, not a screenshot: the submarine's rooms, who did what where, and eight events on a timeline](docs/images/scenes/replay.png)](docs/images/scenes/replay.png)

## What has been tested

- **Static checks, every commit:** the pre-commit hook builds the server and client, checks every patched method against
  the game, lints the source, and checks the state machines, settings labels, texts and generated docs that the staged
  files touch ([how](docs/TESTING.md#offline-checks)). There is no CI.
- **The owner's rounds:** 2.22.6 was played in three rounds (12-18); those rounds drove 2.22.6.1 to 2.22.8. One round on
  2.22.10 (12-21) drove 2.22.10.1, 2.22.10.2 and the station parts of 2.23.0. 2.23.0 was played for one evening (12-22, five rounds,
  one player with 8 to 10 bots, hosted from the game); that drove 2.25.2. 2.25.2 was played in two rounds (12-23, 9 minutes at sea with
  fights and 23 docked, one player with ten bots): nobody died or went down, no exception, and many smaller faults: 53 are
  repaired in 2.26.0, the rest are planned for later.
  2.26.1 was played in three rounds (12-24, 55 minutes, one player with ten bots and about 77 mods): no exception; it drove 2.26.2.
  2.26.2 was started on a test server without a station.
- **2.27.1** rescue changes were tested with several simultaneous injuries on isolated Neurotrauma servers. The full mod set and live multiplayer still need play testing.
- **2.27.0** ran focused scenarios on isolated servers. A human client, multiplayer prompts and a full campaign visit to a station still need play testing.
- **Speed, measured with ten bots:** 2.25.2 took 3.6 % (at sea) and 3.8 % (docked) of the server's time, 2.26.1 2.7 % at sea and 3.8 % docked at a big
  station under a long alarm. Other programs were busy on the same PC in some of these rounds. The goal is under 1.5 %, and it is not reached yet.
- **Never confirmed in game:** what is new in 2.26.2; of 2.25.2 being carried to a bed, the help for a player at a gun or a patient, and guns against
  repairs under an enemy submarine's fire; the departure recall, operating in an arrest, a station under attack, hauls by crate,
  burning nests, buying and wiring; hostile outposts, Thalamus and automatic turrets. Every session so far had one player hosting a campaign: several players at once,
  single player and a dedicated server are checked in the code only. For anything else, see [COMPATIBILITY](docs/COMPATIBILITY.md#not-tested--limits).

Found a problem? Please [open an issue](https://github.com/u9401066/Barotrauma-CrewWorkPriorities/issues/new/choose) and
attach the console log, or the file from `ModConfigs/CrewWorkPriorities/logs`.

## Development

```text
CrewWorkPriorities/            the mod: this folder goes into LocalMods or the Workshop
  priorities.xml               all settings, with notes (Traditional Chinese)
  Orders.xml, Texts/           the new orders, settings labels and bot lines, in five languages
  Lua/Autorun/                 console commands
  CSharp/Shared/               the source code, in layers (lower ones never reference upper ones):
    App, Dev                   puts everything together (App/Wiring.cs), and the self-checks
    DamageControl … Work       the ship systems
    Board                      the work board: offers, roster, leases, minds, journal
    Crew                       shared: the situation, what the crew knows, how it talks
    Foundation                 module engine, settings, what items are good for
    Domain                     pure rules without the game (clearing, leases, minds, state machines)
docs/                          documentation; docs/generated/ is written by tools, docs/history/ holds the old changelog
tools/                         checks, generators and install scripts
workshop/                      Steam Workshop texts and how to publish
```

| Document | What it covers |
| --- | --- |
| [CONTRIBUTING](CONTRIBUTING.md) | Setting up, daily work, adding a feature, releasing |
| [ARCHITECTURE](docs/ARCHITECTURE.md) | The broker and its cost model, the layers, the invariants, the approximations (A-list) |
| [Module index](docs/MODULES.md) | Every submodule and class, what they register and who uses them (generated) |
| [Settings](docs/generated/SETTINGS.md), [machines](docs/generated/MACHINES.md), [F3 tags](docs/generated/F3-TAGS.md) | Generated from the code by `tools/inspect.ps1 docs` |
| [TESTING](docs/TESTING.md) | The static checks, the self-checks, reading a round |
| [VANILLA-NOTES](docs/VANILLA-NOTES.md) | Surprising behaviour in Barotrauma and LuaCs |
| [REFERENCES](docs/REFERENCES.md) | Every outside source CWP read or adapted |
| [tools/README](tools/README.md) | Every script and the pre-commit hook's selection table |
| [AGENTS](AGENTS.md), [CONSTITUTION](CONSTITUTION.md) | The project's rules |

Quick start on Windows, with the game, LuaCs, a .NET SDK and Python 3:

```powershell
cd tools
.\publicize.ps1         # once, and after every game update
git config core.hooksPath .githooks   # once: each commit runs the checks its staged files need
.\install-to-game.ps1   # replaces the copy in LocalMods (the old one is backed up)
```

Day to day, the pre-commit hook is the check: it runs only what the staged files need, never everything
([CONTRIBUTING](CONTRIBUTING.md#how-to-work)). The full run (`check-all.ps1`) is only for a game or LuaCs update, or when
the owner asks (CONSTITUTION Art. 20).

**Language:** orders, menus, settings labels and bot lines are in English, 繁體中文, 简体中文, 日本語, Русский and both Spanish locales, for each player in their
own language. The settings notes in `priorities.xml` are in Traditional Chinese. A new language is one row and its files, no code
([how](CONTRIBUTING.md#adding-a-language)); corrections of single lines are welcome.

## License and thanks

[MIT](LICENSE), except two pieces named in LICENSE: the Hungarian method (CC BY-SA 4.0, adapted from cp-algorithms)
and the save guard's prefab lookup (derived from Barotrauma, under its EULA). The injury forecast was inspired by
[HealthTimer](https://steamcommunity.com/sharedfiles/filedetails/?id=3842136273), but doesn't use any of its code.
