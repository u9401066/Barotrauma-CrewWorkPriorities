# Architecture

How Crew Work Priorities (CWP) is put together, and why. What each class does, what it registers and which submodules
use it is in the generated [module index](MODULES.md); how to change things is in
[CONTRIBUTING](../CONTRIBUTING.md). [繁體中文](ARCHITECTURE.zh-TW.md)

## Equipment preview

GearCompare reads the local buy lists and fabricator recipes at the end of the GUI draw. The panel compares the controlled character’s hands or matching slot, rechecks on hover changes and polls for equipment changes four times per second. It reads prefab facts and the deterministic part of a quality prediction. It owns no game controls, claims or network messages.

## Continuity in 2.28.3

One crew feed, a single key for each task and a single lease holder. Emergency and personal reports project
existing jobs. Keep the actual assignment separate from a forecast, and confirmation of delivery separate
from the patient's recovery. Recheck the current caregiver, field equipment and post readiness after handoffs.
Re-evaluate follow-up work if conditions change. The owner of a step verifies its result from the world.
For manufacturing, different people on independent machines may request the same single piece of gear
only with disjoint supplies and attributable outputs. Keep bulk medication exclusive. Track started work
through short incapacity up to its deadline. Never transfer a private item by inference.

## Equipment choices in 2.28.2

Compare the permanent abilities of the tool separately from available compatible supplies. Low fuel, charge,
air or ammunition calls for replenishment. It is never evidence of tool wear. Compare what a crew member
can use now, and base production on a lasting improvement over their current kit. Keep player orders, item
reservations, active treatments and equipment in use safe. Both parties need a credible way to share a need
before volunteering gear. Recheck ownership, supplies and access before handing anything over.

## Bags and tasks in 2.28.1

Outfit compares needs between crew members who can communicate. A stocked pack request keeps the recipient, source
and contents on the server for a second check on arrival. Pockets and the ledger share field-kit recognition.
Packing admits one level of inserts. Ordinary capacity and actual fit are separate. The current holder owns a spare
dose until the handoff succeeds.

## Move Up in 2.28

**Production handoff**. One decision window per crew. Track work by requester and machine. Retire an interrupted objective before taking a new bid. Medical collection confirms the identities of the received items.

**Production**. CrewDecisions → crew-local approval → board job → fabrication event → equipment pickup or medical stock. Keep patient needs in the medical dispatcher. Check the same recipe and unreserved ingredients before assigning work.

**Cooperation**. App maps work keys to goal identities. The board admits independent tasks in the same solve, checks dependencies before bidding, and rechecks before granting. A task can wait for another to release a resource or for a partner to take the lead. The feature still owns safety checks and the final outcome. The console joins the live feed with actual leases and field orders on demand. Short outcome history is local to this crew and this round.

**Mission station**. The escort checks the leader's occupied room against the outpost chosen by the active mission. An ordered party can keep following and treating there while the station retains its normal ownership. Route fallback follows recorded steps without forcing doors. The follower checks conditions at both ends of a dry crossing and leaves intermediate gear checks to vanilla. The arrival call requires sight within 7.5 metres on the same station. Medical dispatch checks the rescue running inside the escort objective and actual patient contact. Medicine runs, other patients and uncovered arrests can still need a hand. When a dressing continues working after the rescue stops, the medic can monitor the conscious leader at close range for up to seven seconds. Losing sight, deterioration or a pause in improvement releases the case.

**Sortie briefing.** A security officer prepares the report aboard and the human leader decides whether to go. Only known enemy vessels and positively hostile stations qualify. Keep recommendations separate from actual escorts. Report accessible communal weapons, rounds and unknown capacities separately. Advice uses recent visible gear for the same officer and player. Revalidate changes in contact, command and danger. The board keeps control of combat, cover and withdrawal.

The board checks external reservations at grant and before execution. A failed query delays only that check for that character. A stale reply cannot halt rescue or ongoing work.

A route keeps its geometry and the doors along it. The dispatch estimate and its audit read the current door states. The fresh search still has to agree within 25% or two seconds. A refill shelf has a local voltage requirement, and its oxygen generator has a separate operating threshold. Residual flow after a power loss cannot establish continuous supply.

An escort offers a spare only after budgeting the return trip without that tank. The team checks who is in the field, can reach the recipient and still has enough air. A handoff in progress takes precedence over another volunteer. The carrier rechecks the recipient and its own reserve at arm’s length.

A witness can act on a firsthand observation even when unable to speak. A spoken report needs a listener in range or a working radio link. Moving intruders need fresh observations. A water alarm supplies water information only. The same separation applies to actions. A pending question can be interrupted before the player sees it. Each rescue role needs its own evidence of work. A recalled crew member must actually board a crew vessel before the departure report counts them back.

Battle readiness compares the intended watch with the usable stations. An escort can gather while missing supplies. Both views read the same obligations as the corresponding jobs without starting new work.

A resident stays within the station during a transfer. When docked at home, moving a portable kit protects its contents for the player's hold interval. Other loose items in the same fixed cabinet remain available. A local station alarm after separation does not suspend ordinary work aboard.

## The short version

- CWP is a C# plugin. LuaCs compiles every `.cs` under `CrewWorkPriorities/CSharp/Shared` when the game starts; there is
  no build step for players.
- It only acts where the bots are simulated: on the server, or in single player (`Config.IsAuthority`).
- Its clock is `GameClock.Now` (`Foundation/Modules`, 2.25.1), which stands still while a single-player game is paused; the
  frame hook does nothing then but write the log file. On a server nothing pauses.
- It changes bot behaviour through [Harmony](https://harmony.pardeike.net/) patches on vanilla methods (101 patches on 98
  methods on a server in 2.26.0, 102 on 99 in the game client (103 on 100 since 2.27.0: `QuietConsole`, the player's own F3); 99 on 97 in 2.25.2; 90 on 88 in 2.22.6.1; 89 on 87 in 2.22.6: the medical same-method merges; 98 in 2.22.2; 124 on 94 before) and by giving bots vanilla objectives, some of them its own subclasses. It doesn't override any
  game content.
- Everything is a **feature** that registers itself: its patches, its hook, what it does when a round starts and its
  settings. Features are isolated: one failing doesn't stop the others.
- Since 2.21.0, **who does what** is decided on the **work board**: features publish their work, and each task is
  granted to one bot as a watched lease (see [The work board](#the-work-board-2210)).
- The source has **six layers**. A folder uses its own layer and the ones below it, never the ones above.
  `tools/inspect.ps1 check` checks this against the layers in `tools/structure.txt`.

## Layers

**Which layer may use which, and where do the game, LuaCs and your settings come in?**

```mermaid
flowchart TB
    subgraph G["Barotrauma + LuaCs (server or single player)"]
        G1["Vanilla AI: SortObjectives,<br/>CalculatePriority, objectives"]
        G2["LuaCs think hook (each server tick),<br/>roundStart"]
    end
    subgraph C["CWP: CrewWorkPriorities/CSharp/Shared"]
        L6["6 App, Dev<br/>ModuleList, Wiring, Heartbeat,<br/>BoardKinds, RosterClaims, cwp_board check"]
        L5["5 Features<br/>Work, Combat (incl. briefings), Medical, DamageControl,<br/>Escort (including station missions), Logistics, … Integrations"]
        L4["4 Board<br/>WorkFeed, Roster, Leases, Executor,<br/>WorkBoard, ShipMode, Machines"]
        L3["3 Crew<br/>WorldState, ShipFacts, Awareness,<br/>Speech, Ledger"]
        L2["2 Foundation<br/>Modules, Config, ItemCatalog,<br/>Compatibility, FrameDriver, Phases"]
        L1["1 Domain<br/>pure rules: ClearingHouse, Machines,<br/>Ship model (no game type, no clock)"]
    end
    S["priorities.xml +<br/>ModConfigs settings.xml"]
    L6 -->|"may use"| L5
    L5 -->|"may use"| L4
    L4 -->|"may use"| L3
    L3 -->|"may use"| L2
    L2 -->|"may use"| L1
    L6 -.->|"Wiring.Connect fills the delegates<br/>a lower layer declares"| L3
    L5 -->|"Harmony patches on 98 methods<br/>(installed by Modules.PatchAll)"| G1
    G1 -->|"SortObjectives prefix"| L6
    G2 -->|"FrameDriver.Frame: one phase a tick"| L2
    L4 -->|"WorkBoard.Apply: create, bind,<br/>remove objectives"| G1
    S -->|"Config.Load, PollForChanges"| L2
    L5 -.-> TOOL["Compare tool output and check supplies separately"] --> ORQ["StockTargets and CrewDecisions"] --> ORB["Verify authority, supplies and handoffs"] --> L4
```

| Layer | Folders | What's in it |
| --- | --- | --- |
| 6. App | `App`, `Dev` | `App` puts everything together: the plugin, the list of features and their order, the calls from lower to upper layers (including the board's connections to the features: `BoardKinds`, `RosterClaims`), reports and the incident log. `Dev` is the self-check in play (`cwp_board check`); the test harness is in `tools/devtest`, not in the mod (2.27.0). |
| 5. Features | `Work`, `Teamwork`, `Combat`, `Medical`, `DamageControl`, `Logistics`, `Escort`, `Hauling`, `Exploration`, `Navigation`, `Duties`, `Integrations` | What the bots do. Features may use each other. They publish work on the board and ask it for leases. `Integrations` (2.22.2) holds one folder per other mod: its `integration.xml` (how it is detected), its medical pack, and its code adapter if any (Neurotrauma). |
| 4. Board (2.21.0) | `Board` | The work board: the feed of open tasks (`WorkFeed`), the roster (`Roster`, `PlayerWatch`: who is free, players seen at work), the leases (`Leases`), the executor that applies a lease to a priority (`Executor`), the hull chart (`HullChart`), the tick (`WorkBoard`), the minds (`Minds`, `TraitSource`), the journal and `cwp_board` (`Journal`, `BoardConsole`); the ship's mode (`Board/Ship`) and the tracked state machines (`Board/Machines`). It never names a feature. |
| 3. Crew | `Crew` | What the features share: the situation (`WorldState`, `ShipFacts`), who knows what (`Awareness`), and how the crew talks (`Speech`, and `Lines` for the localized 2.21 lines); since 2.22.0 the ship's ledger (`Crew/Ledger`: `ShipLedger`, `ItemScan`, `PlayerTouch`, `Actuate`). |
| 2. Foundation | `Foundation` | What everything stands on: the module engine, settings and profiles, what items are good for, compatibility, measuring. It knows no feature. |
| 1. Domain (2.21.0) | `Domain` | Pure rules on plain values, without the game: work keys and offers, admission of a lease, the clearing (`ClearingHouse`, Hungarian assignment), the small-crew sequencer, the board invariants, the hull graph's distances, the minds' rules and trait table, the reactor's fuel clock; since 2.22.0 the ship's model (`Domain/Ship`: countdowns, stocks, needs, violations) and the state machines (`Domain/Machines`). **Checked pure:** no game type, no clock or chance (the time is a parameter), no mutable static state (`inspect structure`, lint R13). |

Inside an area, each subfolder is one **submodule**, for example `Combat/Turrets` or `Medical/Triage`.

**Why not finer rules between the features?** They really do depend on each other: an escort needs weapons, air, first
aid and doors, and first aid needs to know whether someone is escorting. Forbidding those uses would only hide them
behind interfaces with a single implementation. Instead, the module index lists who uses whom. It's checked on every
run, so a new dependency shows up in the diff.

**Why one namespace?** Several classes have the same name as their folder (`Escort`, `Hazards`, `Supplies`…). In C#, a
namespace with that name would get in the way wherever the class is used. The boundaries are the folders plus the check.

**The same layers as rendered diagrams** (each also made into a Workshop gallery card in `docs/images/cards/`; sources
and cited files in [docs/diagrams/architecture.mmd](diagrams/architecture.mmd) and
[docs/diagrams/entry-points.mmd](diagrams/entry-points.mmd)): the six layers and what each may use, then the console
commands, LuaCs hooks, Harmony patches, the think hook and the settings files that call in.

[![How CWP is built: the six layers](images/architecture.png)](images/architecture.png)

[![How the game calls in: hooks, patches, settings](images/entry-points.png)](images/entry-points.png)

## What happens when

### At start-up

`CrewWorkPrioritiesPlugin.Initialize`:

1. `Wiring.Connect` hands the list of features (`ModuleList`) to the engine (`Modules`) and connects the calls from lower
   to upper layers. On the way the crew's state objects are made (`Crews`, [below](#where-state-lives-2260)).
2. `Modules.PatchAll` installs every feature's patches. If a vanilla method is missing in this version of the game, only
   that one patch is skipped, with a line in the console.
3. The console commands (`cwp_status`…) and the round-start hook are added, and the test harness starts if it was
   copied in (`-DevTest`) and its flag file exists.

Once all mods have loaded, `Config.Load` reads `priorities.xml` and builds the item catalog.

### At the start of each round

`Modules.NewRound` gives the crew a new object for everything it remembers for a round ([how](#where-state-lives-2260)).
After that, the compatibility report lists other mods that patch the same methods. It waits until then because Lua mods only
install their patches at that point.

### While playing

**In one second of play, what runs in which order, and what happens when a part fails or runs late?**

```mermaid
flowchart TD
    T["LuaCs think, once per server tick"] --> Q{"RuntimeFixes slicer on<br/>and the frame driver armed?"}
    Q -->|"no"| LZ["2.22.3 lazy chain: WorldState.Refresh on the<br/>first request, then Refreshed in the same order<br/>(lazy= on the RESULT line)"]
    Q -->|"yes"| P0["Phases 0-3: ItemScan.Swap, WorldState.Situation,<br/>DamageControl + SealGuard, FireFighting + Dispatch"]
    P0 --> P4["Phase 4 Ledger: ShipPicture.Tick,<br/>IncidentBook.Tick, ShipMode.Tick"]
    P4 --> P5["Phase 5 Roster: Roster.Refresh, HullChart,<br/>WorkFeed + Leases sweeps, Minds"]
    P5 --> P6["Phase 6 Board solve: clearing, sequencer,<br/>BoardInvariants.Check, Actuator.Watch"]
    P6 --> P7["Phase 7 Outcomes.Slice"]
    LZ --> DQ
    P6 --> DQ["Decisions queued: WorkBoard.Compute only decides"]
    DQ --> AP["That bot's next SortObjectives: Heartbeat →<br/>WorkBoard.Apply creates, binds, removes objectives"]
    AP --> MT["Modules.Tick in ModuleList order, then vanilla ranks:<br/>PriorityRules → Executor.Adjust (always below 60)"]
    P6 -.->|"any phase over budget 3 s running"| OB["「相位…超過預算」 (I8); only phase 7 is deferred<br/>to every 5th second, its core still runs"]
    P6 -.->|"an invariant broken"| IV["Problem line, once per text per round"]
    MT -.->|"a feature's hook throws"| EX["Caught per feature, the others go on;<br/>cwp_status counts it, the first 3 printed in full"]
    P7 -.->|"spread jobs between phases"| SJ["Item walk, empties, departure, medical look, gathering look:<br/>never past framecap; a pass half done for > 0.5 s<br/>is dropped as stale"]
    ORP{"Batch still needed and approved?"} -->|"yes"| DQ
    ORP -->|"declined or stale"| ORN["No production"]
```

```text
vanilla: AIObjectiveManager.SortObjectives   whenever vanilla re-ranks one bot's objectives (once a second)
 ├─ Heartbeat (prefix)
 │   ├─ Config.PollForChanges                priorities.xml was saved? Load it again
 │   ├─ WorkBoard.Apply                      the board's queued decisions for THIS bot: create, bind, remove objectives
 │   └─ Modules.Tick                         each feature's hook in ModuleList's order, errors caught one by one
 │        TaskSpawner → SelfAid → PriorityRules → Armory → Gunnery → Husks → Escort → …
 │        features PUBLISH work (WorkFeed.Publish) and owners REQUEST leases (Leases.Request, inside WorkBoard.Guard)
 └─ vanilla sorts by priority
      └─ PriorityRules (postfix on AIObjective.CalculatePriority): Rank (every rule) → Executor.Adjust (the lease)
         RepairRules, FirstAidRules, …

LuaCs think (once per server tick, 2.22.4) → FrameDriver.Frame: one phase per tick, then spread jobs up to the frame cap
 (<RuntimeFixes slicer>, framecap 6 ms); a cycle of 8 phases a second, each with its budget (phasebudget × weight):
 0 物品快照      ItemScan.Swap: starts the next sliced item walk (it becomes the front as soon as it ends)
 1 情勢          WorldState.Situation: the flags
 2 損管評估      DamageControl.Refresh, SealGuard.Refresh
 3 火警與派工    FireFighting.Refresh, Dispatch.Refresh
 4 全船領域      ShipPicture.Tick, IncidentBook.Tick (EnemyVessel, Breach, Fire), ShipMode.Tick (L0)
 5 工作板：名冊  WorkBoard.ComputeRoster (steps 1-5 below)
 6 工作板：求解  WorkBoard.ComputeSolve (steps 6-9), Actuator.Watch
 7 結果監看      Outcomes.Slice: crew, clocks, losses and close combat every second, one other monitor in rotation (deferrable)
 spread jobs     the item walk, the empties survey, the departure check, the medical look, the storage's gathering look (2.26.0), the
                 self-check with <Board livecheck="spread"> (2.26.0, a part a step): a step at a time, never past the frame cap
                 (the medical look one affliction a step since 2.22.6: A28 closed)
Slicer off (or the driver not running): the 2.22.3 lazy chain, WorldState.Refresh (once a second, on the first request)
 → Refreshed: DamageControl, SealGuard, FireFighting, Dispatch, ShipPicture.Tick, IncidentBook.Tick, ShipMode.Tick, then
 WorkBoard.Compute, then Outcomes.Tick. Inside WorkBoard.Compute either way:
 1 Roster.Refresh        rows: managed bots (fitness, place, skills, trait) and players (what PlayerWatch sees them do)
 2 HullChart.Refresh     the rooms and portals (rebuilt only when doors, fire, water or docking change)
 3 WorkFeed.Sweep        open tasks past their time to live
 4 Leases.Sweep          presence: beat, pause, expire; ordered / reflex → pause; unfit → release
 5 Minds.Tick            stress, fatigue, morale from what the bot knows
 6 clearing              board-solved kinds: bids (walk, value, clock, the mind's term) → ClearingHouse.Solve → grants
 7 sequencer             crews of ≤ 6 bots: each bot's next three tasks; late or unstaffed work → [CWP 人手], radio line
 8 invariants            BoardInvariants.Check, a problem line once per text per round
 9 live check            only with <Board livecheck="spread"> or "start" (2.26.0), about 60 s in: cwp_board check
```

- **The order matters.** What comes first gets the bot first, so `ModuleList.cs` is the only place that decides it.
  Two patches on the same method normally have an explicit `priority`. Where one feature's part has to follow another's, one
  patch calls both: on `AIObjectiveGoTo.Act`, `Travel.GoToActPrefix` steers first and then asks `Scooters`.
- **Hooks are called for every bot.** Most of them still do their work for the whole crew at once, every second or so
  (`Update()` with its own timer). Those that take the bot as a parameter work on that bot.
- **The situation** (`WorldState`) is refreshed once a second. With the slicer on (2.22.4, the default) the frame driver
  runs it as phase 1 and the rest of the old chain as phases 2-7, one per server tick, in the same order (decide, then
  apply, is unchanged); a phase over its budget three seconds running writes 「相位…超過預算」 (I8; a detail line since 2.26.0). With the slicer off it
  is the 2.22.3 chain: refreshed on the first request, then `Refreshed` runs damage control, the seal guard, the fire
  teams, the dispatch, the domains and incidents, and last the work board's tick.
- **Decide, then apply.** `WorldState.Refresh` is also reached from inside vanilla's loops (a target filter asks for the
  situation), so `WorkBoard.Compute` only decides and queues; the objectives are created, bound and removed in
  `WorkBoard.Apply`, at the start of that bot's next sort, where nothing iterates over them.

## Where state lives (2.26.0)

What a class remembers about the crew stands in an object, one per class and crew, not in static fields: a second crew (an
enemy's, the other PvP team's) then has its own, and no code has to be written twice. Where a field was declared stands a
property of the same name, so the code that uses it reads as before.

**Where does a value that changes live, how does the code reach it, and who forgets it?**

```mermaid
flowchart LR
    CODE["the code of a class,<br/>nextUpdate = now + 1"] -->|"the property nextUpdate<br/>leads to Mine.nextUpdate"| NOW["Crews.Now[Slot]<br/>the crew the mod acts for"]
    subgraph CREW["one of each per crew (Class.CrewState.cs)"]
        CS["CrewState, by Mine<br/>timers, plans, counts, lists"]
        SS["SessionState, by Lasting<br/>the last round's figures, state machines"]
    end
    NOW --> CS
    NOW --> SS
    CODE --> THING["one per thing:<br/>BoardLease, BoardJob, an objective"]
    CODE --> ONCE["static, once for everyone:<br/>settings, prefabs, ItemScan, PlayerTouch,<br/>RouteMend, the mod itself"]
    ROUND["every round's start:<br/>Crews.NewRound"] -.->|"a new one"| CS
    LOAD["load: Wiring.Connect"] -.->|"makes the first of both"| NOW
```

- **With one crew nothing changes.** `Crews.Now` is only set on the game's own thread, while the mod loads and at each round's
  start, always all of it at once. CWP's other threads (`WarmUp`, `GameNames`) ask for nothing of a crew's.
- **A new round makes a new `CrewState`** of every class; a `SessionState` stays. So no class sets its fields back, and none can
  forget to: a value that has to be something else at a round's start than at its first use says so in its first value
  (`next = GameClock.Now + 30.0`).
- **A state that can't be made** (a type of the game is gone after an update) is a red binding line, and only its class
  fails when it is used; two classes with one slot stop the load (`Crews`, `Foundation/Crews`).
- **What it costs**, measured on the real builds as LuaCs compiles and loads them (.NET 8, Ryzen 9 3900X): 0.6 to 2.9 ns
  more per call of a small method that uses state, 0.4 to 0.7 ns more per element in a loop that asks for it each time, 25 ms
  more at the load, 168 KB per crew; all the new objects of a round take 0.1 ms (the first time 0.7 to 0.9 ms). `var s = Mine;`
  once before a loop saves the loop's part. No loop of today is worth it: the hottest patch (the path cost, per edge) went from
  37 to 40 ns.

**What happens when a round starts, in which order, and which object does the code see?**

```mermaid
sequenceDiagram
    participant V as vanilla
    participant P as patches, reports
    participant M as Modules.NewRound
    participant O as old CrewState
    participant N as new CrewState
    V->>P: the last round's end, the save, the lobby, the map
    P->>O: read and write
    V->>P: makes the level, the subs, the crew and their things
    P->>O: write: gone in a moment, unless it stands in a SessionState
    V->>M: LuaCs roundStart
    M->>O: 1. every Release: unhook, end leases, keep a figure for the next round
    M->>M: 2. every Reset: what is there once, whatever crews there are
    M->>N: 3. Crews.NewRound: first values, SessionStates kept
    M->>N: 4. every Begin: what a first value can't do
    V->>P: the round is played
    P->>N: read and write
```

- **The moment** is LuaCs's `roundStart`, which comes after vanilla has made the round. Whatever runs earlier, between two
  rounds too, works on the old objects. What a patch notes while vanilla dresses the crew has to stand in a `SessionState`
  to survive (`CarryLedger.entries`).
- **No round has to end for one to start.** A crash back to the lobby, a save loaded in the middle of a round and a new
  campaign all come through the same start, which asks nothing of the old round.
- **The three steps of a module** are for the few things a new object can't do, and most modules have none of them (32 of 127 have
  one on a server). `Release` works on the old state: it takes back what that state put outside itself. `Reset` starts over what is
  there once for every crew. `Begin` works on the new state. When LuaCs unloads the mod, `Release` and `Reset` run once more.
- **An old object talks to nobody.** What outlives the round (a static field, a `SessionState`, an object that vanilla keeps)
  may not hold a list or table of a `CrewState`: it would go on writing where nobody reads. A delegate on one (`claims.Contains`)
  or a lambda that caught one in a local holds it just as well; a lambda that names the field asks each time.
- **A first value** may ask the clock, the settings and the world, because it is worked out at each round's start. It may not
  ask a crew's state, its own included: that is still the last round's then.

Which one a new field needs: [CONTRIBUTING](../CONTRIBUTING.md#where-do-i-put-a-new-field-2260). What the tool proves and
how it is run: [the crews tool](../tools/README.md#the-crews-tool-crews-2260). Why it was done this way, how it was checked and what a
second crew still needs: [2.26-CREWS](design/2.26-CREWS.md).

## Main ideas

**Priorities.** A profile in `priorities.xml` lists a bot's jobs. The higher one is on the list, the higher its
priority. Vanilla still decides who does what from those priorities, so player orders and emergencies always win:

| Priority | What |
| --- | --- |
| 90 and up | Vanilla emergencies: fleeing, own wounds, being attacked |
| 60–70 | Player orders, up to three |
| 1–59 | Automatic work |

**Awareness.** Bots only react to what the crew knows: what they saw, heard, were told over the radio, read from an alarm
or noticed through skill. Anything that looks for a target should ask `Awareness.Known` or `Awareness.Knows` first;
otherwise bots become all-knowing again. `ShipFacts` holds the plain facts, known or not. Use it to detect things, not to
decide what a bot does.

**What items are good for.** `ItemCatalog` and `Weapons` classify items, modded ones included, from their components and
data, never by name. `cwp_catalog` writes out the result. Where recognition gets something wrong, `<Weapon>` in
`priorities.xml` overrides it.

**One trip at a time.** Vanilla keeps only one fetch job (`GetItem`) and one put-away job (`ContainItem`) per bot, and a
new one replaces the old one. So every trip CWP creates goes through the one executor's trip table, `Executor.Trips`
(Board/Execution; called `Managed` in Work/Scheduling until 2.22.6): it knows what the trip is for and how important it
is, and drops it when the reason is gone. Since 2.22.7 (`<BoardFixes jobswave2>`) `Executor.Trips.Add` refuses a trip
that would drop a live CWP objective of another job that ranks at least as high, and returns false; every caller checks
it, and the actuator never re-adds a refused objective. How a trip ended (done, interrupted, replaced, pre-empted, timed
out) is `Executor.Trips.EndOf`; take one off a bot with `Executor.Trips.Drop`, never by removing it, so the ending isn't
guessed. An objective the actuator stopped (the board revoked or outranked it) ends Preempted, not as the bot giving up.

**Shared owners (2.20.7).** Things every feature touches have one owner each; ask it instead of deciding yourself.
What a bot carries: `CarryLedger` (`Claim` what you hand a bot, `Release` it after; tidying gives back what nobody
claims). Where an item belongs: `Storage.HomeFor`. Where an empty or spent item goes: `Empties.Stow`. Who sits at which
turret: the gunnery planner (`Gunnery.Move` is the only way to reassign). Who is a patient and who is urgent:
`Patients.KindOf`, `InCare`, `IsUrgent` (never `TeamID`; lint R12).

**Speech.** Every line goes through `Speech.Say`, with a kind (`Talk`) and a topic (`Topic`). It handles repeats, queues
and the user's speech level.

**Languages (2.24.0).** `Texts/Languages.xml` is the table of the languages CWP speaks; a language is one row there and its
text files, no code ([how to add one](../CONTRIBUTING.md#adding-a-language)). Each player chooses his own, or follows his
game's: `Languages.Choice` is kept on his machine (`ModConfigs/CrewWorkPriorities/language.txt`), chosen in the settings
window's first row or with `!lang`. The settings window, F3 and the log file of a machine use its `Languages.Here`. The
server learns each client's game language from vanilla and its choice from the message `cwp.lang` or the chat
(`PlayerLanguages`, kept per account).

- **The crew's lines, per player.** The bots speak in the server's game language (`Languages.Speech`; in single player the
  player's). `SpokenLines` hooks vanilla where a chat message goes to one client (`GameServer.SendDirectChatMessage`) and puts
  the text into his language there, so who hears it, radio range and garbling stay vanilla's. A failure sends the text as it was.
- **How a text can be said again.** Lines with an id come from `Lines.Get`; older call sites pass a Traditional Chinese literal,
  often `$"…"` with a reason or a name inside. They stay as they are: `$"…"` at the call binds to a `LineText` overload, which
  keeps the literal and its values apart (`Phrase`, remembered in `PhraseBook` by the finished text); a line put together
  before its call says `PhraseBook.Text($"…")`. The literal's own words are its key (`cwptext.<hash>` in
  `Texts/Lines/Said.*.xml`, `cwplog.<hash>` in `Texts/Log`), so a changed literal can't keep an old text.
- **A text that arrives finished** (a `?:`, a `+`) is cut into the literals it is made of (`PhraseTexts.Cut.cs`). Names come
  first (`GameNames`: items, afflictions, rooms, creatures, jobs, people, submarines, stations): a known name is never taken for
  words of a sentence, and one of the game's is given in the reader's language.
- **What has no text** is said in the language's fallback, then in English, then as it was built: a line is never lost. In an
  all Traditional Chinese game none of this runs (`Languages.Wanted`).
- **F3 and the log file.** Problem and key lines are looked up like the crew's; detail lines only where their literal has a
  text. The `[CWP …]` tag and the numbers never change ([tags in English](generated/F3-TAGS.md)).

`tools/inspect/Texts.cs` finds the literals by following every spoken or logged text back to its source,
[`tools/texts.py`](../tools/README.md#the-lines-written-as-literals-2231-2240) keeps the files, the hook's SAID says what is missing.
An installed mod has one text file per language (2.27.0, `texts.py pack` at the install): CWP's files are known by their package, never by
their path, and `PhraseTexts` keeps only the tags `cwpline.`, `cwptext.` and `cwplog.` of them.

**Settings.** Each feature's `Settings.Load(SectionReader)` reads its own element. Missing values use defaults, numbers
stay within their limits, and any attribute nobody reads is reported as a typo. Elements registered by no feature are
reported too. Saving the file reloads it within a few seconds, and `Config.Loaded` makes the bots' work start over.

**Errors.** There are three safeguards:

1. **Hooks:** the engine catches exceptions per feature. `cwp_status` shows how many there were, and the console prints the
   first three in full, then every hundredth.
2. **Patch methods:** 59 of the 70 catch their own exceptions (`ModLog.Error`) and let vanilla carry on, because an
   exception there would break vanilla code, not just CWP. The other 11 are mostly checks of a few lines. New ones
   should catch theirs.
3. **Missing vanilla methods** switch off only their own patch, and `cwp_status` reports it.

**Performance.** `Perf` times every hook and the busiest patches. `cwp_perf` shows the cost per second and the longest
single run. Since 2.26.0 every timed call also keeps what of it was compiling (a method's first run) and waiting for the
garbage collector, and what it allocated (`Perf.Cost`); the part named with a longest call is the innermost one that holds at
least half of it; and a slow frame says why: how many calls it had, the longest one, compiling, collecting. A clock that is no
call of a slot is `Perf.Now()`, never `Perf.Begin()`. The log file gets it all as a table, `[CWP 量測]`
([how to read it](TESTING.md#the-performance-table-2260)).

**Compiled before the round (2.26.0, `<RuntimeFixes warmup>`).** LuaCs loads mods collectible, and .NET compiles such code
fully the first time each method runs, on the game's thread, every time the mod is loaded: about 26,000 methods. `WarmUp`
(`Foundation/Modules`, an ordinary object the plugin holds) compiles them in the background instead: started in the first frame
after the load, on the server or for a single-player session (a multiplayer client decides nothing), two threads below
normal priority, the largest methods first, the self-check last. It runs none of them and no static constructor. It goes on
while the round loads and runs, since what it leaves over falls on the game's thread; `Dispose` stops it before anything else.
`Perf.Compiled` tells the table how far it is.

**Why not in `OnLoadCompleted`:** .NET puts small game methods (up to 128 bytes of code) into the CWP method that calls them,
about 1,000 different ones, and compiles a mod's method only once. Harmony marks a method it has patched, so that one stays a call;
a patch made after the compiling is never seen by CWP's code. LuaCs runs the Lua mods' scripts, which patch the game, after every
C# mod's `OnLoadCompleted`, in the same call; the first frame comes after both. A patch another mod makes later still (at
`roundStart`, in a timer) can be bypassed: without the compiling ahead it would only have to come before the CWP method's first
run. The compatibility report names such methods (`CompatReport.PatchedLate`: at the first round's start, and `cwp_compat`), and
`warmup="false"` is the way back. So nothing may start the compiling earlier.

## The work board (2.21.0)

Before 2.21.0 every feature chose its own bot with its own "is this bot free?" test (about 110 of them), so features
took the same bot, nothing recorded who was busy with what, and players were invisible to most of them. The board puts
one owner on that question.

- **Work is published, not assigned.** A feature that has work publishes an offer on the feed (`WorkFeed.Publish`: a
  `WorkKey` (kind, target, slot) that is idempotent, a class (Life, Ship, Station, Support, Upkeep, Chore), a value, a
  clock, a site, a time to live). It doesn't tell a bot to do it.
- **Who does it is a lease.** Board-solved kinds (Help, Helm, Standby, Fuel, Cover) are granted by the clearing
  (`ClearingHouse.Solve`: bids = value and delay against the clock, minus the walk from the hull chart, plus the mind's
  term; one Hungarian assignment; floors). Owner-solved kinds (Treat, Carry and SeekCare until 2.22.6's `rescueboard`; Gun, Watch, SuitUp, StowSuit and
  the 2.20 claims kept to 2.23 (D-10.1): fire team, door job, errands) keep their own solver, then call
  `Leases.Request(bot, offer, need, …)`; `LeaseRules.Admit` decides against the bot's current lease (grant, grant and
  pause the old one, refuse). A lease counts only while its holder is present; absent, it is paused, then expires and
  the work reopens. Orders and reflexes pause it; it resumes when they are over.
- **One free test.** `Roster.Free(bot, need, site)` / `Roster.WhyNot` answer "is this bot free for this?" for every
  converted site (the ~110 old tests, `Work/RosterSweep`, which also records asks and refusals for the sweep check).
  The old expressions and `Roster.Verdicts` (old against new) were deleted in 2.22.9 (D1, off means vanilla).
- **Players are observed, never assigned.** `PlayerWatch` sees a player at an item (helm, turret, reactor), treating, or
  welding; the roster counts them as hands, the dispatch sends one less, a seat a player sits at isn't given to a bot.
  No lease is ever on a player (a board invariant).
- **The executor keeps vanilla's rank.** `Executor.Adjust` runs after `PriorityRules.Rank`, starts from its value, never
  touches an order, an emergency (≥ 90) or anything ruled ≥ 60 or ≤ 0, clamps to 59.9, and parks a paused lease's
  objective at ≤ 20. A tethered bot's (the ship's watch's) unleased objective off the boat drops to ≤ 14.
- **Minds.** `Minds.Term` is a bounded personal term on a bid or cost (0 at strength 0, never on a running life or
  ship clock); `Minds.Consider` may refuse with a reason from a closed list. **Floors** are enforced where grants happen
  (Request, Draft, Solve), never inside the mind: a clock, a player as the one who gains, a chore, or nobody else able
  can't be refused, and a task every bot refused is drafted within 10 s.
- **Decisions take records.** Every grant, pause, resume, end, refusal, draft and backlog change goes through `Journal`
  (`[CWP 交班]`, `[CWP 心智]`, `[CWP 人手]`…), and `cwp_board why <name>` says why a bot holds what it holds.
- **An NPC is never made to do something silently.** A refusal, a draft, a volunteer, a watch passed on or a kind handed
  to vanilla is said (radio line through `Speech`/`Lines`, or at least the journal), and an order is always answered.
- **Off means vanilla (2.22.9, Article 14).** Every board path is behind `WorkBoard.IsOn(kind)` (or its own Feature
  switch); off, shadow or a kind missing from `kinds` means CWP picks nobody for that work and vanilla acts. Owners run
  their board code inside `WorkBoard.Guard(kind, board)`; `strikes` exceptions or executor misses in a row isolate that
  kind for the round (`WorkBoard.Isolation`: its leases end, one red line, vanilla acts). The restore switches kept until
  2.22.10 (`Fixes.KeptRestore`) run their old pick only when their own switch is false, never because the board is off.
  `cwp_board legacy` was retired in 2.22.9.
- **No `SortObjectives` call.** To re-rank a bot now, set `HumanAIController.SortTimer = 0`. Spec callbacks
  (`KindSpec.OnGrant/OnPark/OnResume/OnEnd`) are queued and run in `WorkBoard.Apply`.
- **Nothing is saved** except the station tanks' origin tags (`cwporigin_station` / `cwporigin_sub`). Minds, leases and
  the board start empty every round; `Info.PersonalityTrait` is read, never written.

**The board as rendered diagrams** (each also made into a Workshop gallery card in `docs/images/cards/`; sources and
cited files in [docs/diagrams/work-board.mmd](diagrams/work-board.mmd) and
[docs/diagrams/work-board-lease.mmd](diagrams/work-board-lease.mmd)): the publishers, the cell value, the layered
clearing and the owner-solved path, both through lease admission; then the lease's objective and its sweep, a player's
order and a kind that is off.

[![How one task reaches one bot](images/work-board.png)](images/work-board.png)

[![The life of a lease](images/work-board-lease.png)](images/work-board-lease.png)

## The audit and the 2.21.3 fixes

- **Every package reports, one place prints.** Packages call the read-only `Audit` API in `Foundation/Diagnostics`
  (`Note` for an anomaly line, `Count` / `Sample` / `Watched` per mechanism, `Lost` for a death with evidence, `Report`
  for a round-end line, registered once at install). `ModLog` counts errors per site. `App/Outcomes` runs the monitors
  once a second after the board's tick (the clock watch, losses, casualties, orders, duplicated work) and prints the
  round-start line and the `[CWP 回合]` / `[CWP RESULT]` report at the end. `Outcomes.Register` connects what the
  Foundation can't know: `Audit.Describe` (leases, order, objective of a crew member) and the report lines of the
  roster's verdicts and the minds' cost. Every line names the mechanism that acted (`Audit.Mechanism`); nothing in the
  audit changes behaviour.
- **One switch per fix.** `Foundation/Configuration/Fixes*.cs` hold the switches, one settings element per area; code
  asks `Fixes.X.On`. Since 2.22.9 a fix replaces the old code and has no switch; the retired keys are rows in
  `Fixes.Retired.cs` (noted once per start, dropped at the next settings write with a per-version backup). The
  round-start line lists every switch (`Fixes.Describe`), and the live check's "2.21.3 修正" group fails when one isn't
  written in the installed `priorities.xml`.
- **A lease ends with its cause.** `Leases.End` sets `BoardLease.EndCause` before the end callbacks are queued (a park's
  `Cause` is kept), so owners (fire team, dispatch, doors, Treat, errands) penalise only `EndCauses.Penalised` causes
  (no-show, stalled, failed). Presence is the owner's test plus vanilla's objective events (`ObjectiveWatch`, which only
  writes fields), the arrival watchdog and the absence budget; a holder handed over for being stuck isn't given the same
  work for 30 s while someone else can do it. The watchdog measures the walk to where the work leads now (2.26.0,
  `Leases.GoalOf`): with the thing in hand, to where a carry goes (vanilla's `AIObjectiveMoveItem`, or a feature's objective
  that says so through `ICarryRun`), not to where the thing lay.
- **Open offers are read-only.** `WorkOffer.Advisory` (key slot `WorkKey.OpenSlot`) puts damage-control threats and
  fires nobody was sent to on the feed for the backlog and the clock watch; the clearing skips them and `Leases.Ask` /
  `Award` refuse them ("只供檢視"). `WorkOffer.Floor` keeps a clockless repair or door job undeclinable.
- **Clocks are real or estimated, never invented.** With `realclocks` a repair or door job carries the owner's own clock
  (∞ when nothing runs out) plus `WorkOffer.Floor`, which keeps it undeclinable and lets it skip a holder's minimum
  tenure (`LeaseRules.SkipsTenure`) without making it Critical. A fire's clock is a proxy: `Domain/Fire/FireClock.cs`
  (pure: the distance ÷ vanilla's flame growth per side, clamped to 10 s … `fireclockmax`) fed by
  `FireFighting.Clock` with the nearest open gap, exploding item, burnable critical device or person not fighting the
  fire; `FireFighting.ClockFor(room)` is the one value the fire team, the fire doors and the open offer use.
- **Who carries a piece of work is one rule.** `Board/Feed/OpenWork.cs` says whether an offer is carried (a lease of the
  same work, a bot whose vanilla objective aims at it, a player seen on it). The backlog and the clock watch both ask it,
  so "人手不足" and 【時鐘沒人扛】 never disagree about the same offer.
- **Knowledge still travels only by telling.** An awareness event that really went over the radio is marked `Radioed`;
  `Awareness.CatchUp` gives it to a crewmate who comes to, puts the headset back on or comes back in range, through the
  same `Receives` test as the broadcast (headset worn, vanilla's `CanReceive`). The sub alert (`SubAlert.Tell`) is a
  broadcast too: its speaker and every receiver learn its facts. The alert only carries what a crewmate knows (breaches,
  fires, boarders) and the downed from the truth, so it never makes the crew omniscient.
- **Cover follows the work it protects.** A cover offer copies the protected work's class and clock (`coverclass`), so
  cover for a rescue is a life the minds can't refuse, while the clearing never takes a cover bot off a patient, ship
  work, a gun, the helm, standby or the reactor.
- **Fire coordination is one table and one writer.** `CloseCombat.Rules.cs` holds every coordination rule with its word,
  text and audit counter, and every `[CWP 協同]` line and count names it. A held shot is seen on both paths: CWP's own
  `UseWeapon` gate and vanilla's ray in `Attack` (a postfix, because vanilla returns before `UseWeapon`). Standing aside
  is a latch per (bot, enemy) in `CloseCombat.StandAside.cs`, applied again in the `Act` prefix, because vanilla's
  cool-down ends a Retreat set from outside after about 10 s and a second boarder replaces the objective; the latch and
  the casualty retreat are the only writers of `AIObjectiveCombat.Mode` (lint R15), and when the latch ends a fight
  loop's combat gets its first mode back. Self-defence (`.SelfDefence.cs`) decides when a stood-aside bot may fight
  again. A back-off or a flank replaces `Engage` in its prefix; a retarget halves one fight-loop combat's priority in a
  `GetPriority` postfix registered last, and never abandons it. Who is front line and who stays light is
  `Combat/Roles/CombatRoles*.cs`, shared with the combat loadout.
- **The combat loadout is a record per bot and slot.** `CombatGear` keeps a `GearRecord` (Claimed → Fetching → Worn →
  RestoreDue → Restoring → Returning, or Displaced, HandedOver, Dropped) for every armoured slot; while it lives, the
  everyday swaps (`Outfit`, `Loadout`'s `<Wear>` through `WearDone`) leave that slot alone (`CombatGear.Holds`). The trip
  is a CWP `AIObjectiveChangeClothes` at `priority` 59.5 (above the unordered fight loop, the guns and cover; below the
  recall, the life-saver, diving gear and orders) holding an errand lease; the swap itself is `Outfit.PutOn` /
  `TakeOffInto`, called only by that trip and the change back (lint R16). Whether there is time is
  `Domain/Gear/ContactClock.cs` (pure): the walk and the swap against the nearest known hostile's arrival, with the
  hostile craft's own velocity for an approach (`Gunnery.Craft.cs`). Armour still worn at the round's end carries the
  item tag `cwpcombatgear`, the only thing the feature writes into a save; the next round adopts it and changes back.
- **One protection table.** `Outfit.Rating.cs` reads a wearable's damage modifiers once per prefab (`ModifiersOf`); the
  everyday score (2.21.2's formula, checked equal on the live items) and the combat score per threat mix
  (`Domain/Gear/ThreatMix.cs`, from the fight's known hostiles) both use it. Condition only breaks ties for vanilla armour
  (vanilla ignores it) and scales a mod item whose effect depends on it (`Outfit.Durability.cs`).

## The ship picture and the ledger (2.22.0, 2.27.0)

2.22.0 described the ship as 14 domains that each answered five stages ([design](design/2.22-DESIGN.zh-TW.md), Traditional
Chinese). Of the 70 cells 61 only stated a sentence, so 2.27.0 keeps what ran: eleven calls in one list.

- **`ShipPicture` (`App/ShipPicture.cs`) runs them once a second** (`WorldState.Refreshed`, after the dispatch, before the
  board's tick), in this order: `PlayerTouch.Refresh`; what writes the ledger (`DamageControl.LedgerAir`,
  `SuitRun.LedgerPressure`, `DamageControl.LedgerFlood`, `LedgerHull`, `LedgerPower`, `StockLedger.Count`); the ledger sealed;
  what answers it (`Dispatch.AirRespond`, `HelmWatch.AscendStage`, `StockLedger.Respond`, `Casualty.RecoverStage`); the needs
  published; `SubAlert.AirReport`. The order matters: an answer reads this second's countdowns, and the air need starts damage
  control in the same second.
- **Each call runs in its own try.** Three errors in a row take that call out for the round, with one red line. The cost is the
  perf part "全船領域".
- **A call writes to `ShipLedger` directly** and names itself in the countdown's or need's `source` (維生, 損管, 電力, 航行,
  後勤, 醫療), which the I1 monitor's line names.
- **The ledger** (`Crew/Ledger/ShipLedger.cs`) is the one picture of the ship's stocks and countdowns for this second,
  each with its basis (`Known`: seen by the crew, `Estimated` from what it knows, `Truth`) and its class; `Known` is what the crew may act on. 2.22.0's
  writers copy the clocks damage control and the suit run already work out (`DamageControl.Ledger.cs`,
  `SuitRun.Ledger.cs`); nothing new is computed. Needs and "nobody can" declarations are recorded, but no feature
  takes a need as work yet (2.22.2 and later); 2.22.0's behaviour changes still act through the existing paths.
- **`ItemScan`** walks `Item.ItemList` at most once a second into buckets (pumps, oxygen generators, power containers,
  reactors, helms, junction boxes, doors), so a new per-second reader doesn't add a walk; the live check compares every
  bucket with a direct count. 2.26.0: what the walk works out about an item (its buckets, whether it has a tag of its own) is
  kept until the item's `TagsVersion` or its number of components changes, and a question about prefabs that is asked again and
  again (a stock target, a loadout entry, a tag) is an `ItemScan.PrefabFilter`: each prefab is asked once a round, and a scan
  reads only the prefabs that passed. Both are exact; only the ban list is asked at every scan.
- **Device writes go through `Actuate`.** `Actuate.May(item)` is false while a human player used the device within
  `PlayerTouch.Window` (10 s); every write CWP makes to a device (the ascend, HelmWatch's hold) is recorded with
  `Actuate.Wrote` (who, why, whether it was said first) for the I5 monitor.
- **State machines with timeouts.** `Domain/Machines` holds the pure spec (`MachineSpec`: states, events, a timeout and
  its way out for every timed state, validated) and `Board/Machines/Tracked` keeps one run per key and journals every
  transition (`[CWP 狀態]`). `MachineWatch` lists every tracked machine for the I2 monitor. The first user is the
  casualty retreat (`Medical/Casualty/Casualty.Machine.cs`); a run whose bot's AI is halted (out cold, stunned) is
  dropped, since nobody can step it.
- **Invariant monitors** (`App/Outcomes/Outcomes.Invariants.cs`, `InvariantMonitor`): once a second after the board,
  read-only, each in its own try; a violation is one red `[CWP 稽核]【不變式】` line per key per round and counts in
  `[CWP RESULT] inv=`. I1 (`Outcomes.ClockOwner.cs`): a known air, lethal-pressure or crush-depth countdown within the
  dispatch's horizon has a holder (a lease or aim at its room, a player there, a dispatch duty of its kind, the helm
  for the depth) or a "nobody can" whose reason is in the journal. I2 (`Outcomes.Progress.cs`): no run sits more than
  2 s past its state's timeout. I5 (`Outcomes.PlayerFirst.cs`): no write to a device a player is using, or used within
  10 s without a line first.
- **Bindings** (`Foundation/Compatibility/Bindings.cs`): every patch target, the `FindPath` reflection lookup and the
  Neurotrauma probe are recorded as bound or missing, with the module and what is switched off; one line
  at load (2.27.0: `[CWP] … 已載入：…｜綁定 N/M`) and one red line per failure. The Lua part asks the hook `cwp.alive` at round start and
  prints a red line when the C# part didn't load.
- **Bands** (`Foundation/Priorities/Bands.cs`): the executor's priorities between 59 and 60 are named in one table
  (taken from the IL, values unchanged); `inspect` rule CWP100 fails a 59.x literal anywhere else, and `inspect bands`
  prints the table from a build.

## Home port autonomy (2.22.1)

While the sub is docked at our own Home & Harbor station nothing is counting down, so idle bot time is spent on stock
for the next trip and on the players' work. Everything is switched in `<HomeFixes>` (false = 2.22.0).

- **`HomeLoop` is the 1 Hz heart** (`Logistics/HomeLoop`). Its mode is Away, Settling, Docked, Busy (a fire, a leak, a
  casualty, intruders: no new home work for 5 s after) or Leaving (the departure recall); each change is one
  `[CWP 母港]` line. `HomeBacklog` collects counts from each owner (家裡的工作, 玩家要求, 補庫存, 拆解箱, 哨站, 整修,
  離家補滿, 空罐, 收納); an empty backlog for `restafter` seconds is the rest (`HomeLoop.Rest.cs`: the idle room is
  pinned through `TaskSpawner.ApplyIdle`).
- **Home work is only published through `HomeJobs.Publish`**, onto two board kinds: `Deliver` (a player's request; runs
  away too) and `Restock` (everything else; docked only). `HomeJobs.Spec` is their `KindSpec`: the free test, the cost
  (+∞ for the ship's watch at a station job, the station gate for a chore, a 2.20.7 home errand for a chore; a delivery
  ignores the station's hands cap and only adds 60 s for a bot on an errand), the band (`jobpriority`,
  `deliverpriority`), grant, presence and end. Three failures withdraw a job.
- **The ship's watch** (2.27.0, `Duties/ShipWatch`) replaces the reactor warden, the dock watch and the gun watch's own roster:
  one hand who stays with the boat, docked, leaving and at sea, by one board-solved `Keep` lease. The lease is a tether that
  means "aboard" (`Leases.Beyond`). He is given no work: the rod (`Fuel`, exclusive now), leaks, fires, the round of the boat and
  the overhaul are offers he bids for like everybody. What calls him off is one table (`Domain/Watch/WatchRules.Leaves`, asked
  through `Roster.KeptAtPost`): in port everything aboard, at sea a life and the ship's own work, with a hostile known only what
  nobody else could do; the damage-control dispatch still counts him as a hand then, the last one (`Dispatch.IsHand`), because only
  it knows whether the others can weld. A single leak in calm is no offer but on each bot's own list: whoever the seal guard counts on for
  a room (`SealGuard.CountsOn`) leaves the turret for it, with a hostile known only when nobody else has the room. A bot in the station
  comes aboard for a leak when nobody aboard welds (`Dispatch.SealsLeaks`). Nobody takes the watch from him before `<Gunnery shift>` is up and it has been quiet for a
  minute; then whoever stood least and has no work in hand takes over; when he had to leave it, one at work in the station is asked last. With nothing to do he sits at a turret (`Combat/Turrets/Gunnery.Seat.cs`), which battle stations
  turn into a post in place. While he holds the watch `<Home subwatch>` is not used (`HomeScope.WatchHeld`).
- **The take gate** (`Crew/Ledger/TakeGate.cs`, pure rule `Domain/Home/PlayerFirstRule.cs`) is asked by every home taker
  (Storage, FloorSweep, Harbor, Fabrication, MedicalCrafting, StockTargets, the Deliver objective; what is to be offered to
  somebody to carry: `Storage.MayOffer`, 2.27.0): never what lies in a cabinet kept by the players (`!cabinet keep`), what a player
  holds or has open, a resident's, the decon bin's (except its own job), or what a player moved or made within
  `playerhold`. A player's own request lifts only the hold on what that same player moved or made
  (`Ownership.PlayerToucher`, `Fabrication.MadeFor`). I12 watches pick-ups by a running home job.
- **Player requests** (`Teamwork/Requests`): chat (LuaCs `chatMessage`) → `ChatGrammar` (pure) → `ItemMatch` (pure) →
  the request book → one Deliver job per load → `AIObjectiveDeliver` (inventory, else the idle fabricator input, else the
  feet; what it leaves outside the inventory counts as the player's move). A machine or a cabinet is reached where vanilla's
  own walk ends (`CanInteractWith`), a person within 130 px (2.26.0). A stack in a locked cabinet is a source only while
  somebody at home can open it, after the open ones, and its load goes to one who can (2.26.0). A `!做` order goes to
  `StockTargets.TryCraftFor`; `Fabrication.Made` opens its delivery when the output comes out. The optional client Lua
  sends `cwp.fabsel` (the selected recipe), re-checked on the server; an automatic help is withdrawn when the selection
  changes, and (`fabwhole`, 2.26.0) only begun for a recipe the crew can complete: otherwise it says what is missing. What
  lies in the fabricator, in the cabinets linked to it and on the player is there already, never something to fetch; what
  he has just made and left in its output isn't called missing. A `!need` typed for what the automatic help is bringing
  already is that same request: no second set, and it isn't withdrawn any more.
- **Stock targets** (`Work/StockTargets`): `<HomeStock>` over `StockRules.Defaults`, counted every 5 s by the stock ledger (2.22.7; `ItemScan`, `ItemIndex` was deleted);
  gaps close by shelving loose items, by what the station has to spare (the harbor's balance), then by crafting
  (`CraftPlanner`, the life-critical reserve; a make whose recipes come out unusable is not crafted). `DeconBins` runs
  the bin's Decon jobs; Storage never offers the bin as a home.
- **The station** (`Logistics/Harbor`): the stocks of both sides in balance (2.26.2, `<HomeFixes balance>`): one table with what each side has, wants
  and keeps, one pure rule (`Domain/Home/BalanceRules.cs`), one kind of carry both ways; to the station goes only what something there uses up
  (2.27.0), `HomeNeeds` says what the DLC adds; `DockGate` (`Crew/HomeScope`) is the one gate over the dock and `FloorOf` the one table of what a side keeps ([design](design/2.23-STATION.md#7-the-sub-and-the-station-in-balance-2262)); tidying, the cleanup-spin filter
  (`FloorSweep.Harbor.cs`), the departure put-down and the docked summary.
- **Monitors**: I6 庫存有路, I9 在家不閒, I10 留船值班, I11 有求必應, I12 不拿玩家的東西 (`App/Outcomes/Outcomes.HomeStock.cs`,
  `Outcomes.HomeLoop.cs`, `Outcomes.Requests.cs`).

## The broker and the cost model (2.22.2)

The board becomes the one entry for crew work and the only place that decides who does it. Every behaviour below has a
switch in `<BoardFixes>`, `<ActuatorFixes>`, `<IncidentFixes>`, `<RuntimeFixes>`, `<SafetyFixes>`, `<CareFixes>` or
`<Integrations>` (2.22.9 retired the evidenced ones: they are always on, and off means vanilla).

- **One broker.** Features publish offers (`WorkFeed`) and never pick a bot. `BoardJobs` is the generic adapter for
  feature jobs: they are republished each second; a key that is not heard again is withdrawn, except while a granted
  holder still wants it (salvage after the pick-up, the ammo swap after the box is reserved). The feature only hears
  `Granted` and `Ended`.
- **The cost model** (`Domain/Scheduling/Value.cs`, pure): a cell (bot, offer) is worth
  `Gain = S·q·(P(τ) − P(τ+H))` lives, minus the rescuer's risk `R`, the post left `O`, the stock used `C` and `κ·τ`.
  `P` is a linear success ramp against the offer's clock; "later" is measured from the fastest feasible bot of the
  offer, so a holder on site is never valued below a far bot. Every life weighs the same (player = bot). Every term is an
  estimate and marked APPROX in the code (`// APPROX:`); every one is a row of [the A-list](#the-approximations-a-list) below.
- **The risk cap** (`Risk.WithinCap`): Life and Ship work at most `min(20 %, ½ · savable lives)`, never under the 1 %
  property cap; property work and salvage 1 %; nothing for what is already lost. The actuator and `Boarding.Watch` abort
  when the risk on the way stays above 1.25 × the cap for 2 s; `FailMemory` then keeps the bot off the task for 30 s.
- **Layered exact solve** (`ClearingHouse.Layers`): Life, then Ship, then Rest, one Hungarian assignment per layer on
  what the layers above left; tenure and the churn cap keep stability except for emergencies, and tenure doesn't keep a bot
  at a board chore from a gun (2.26.0, `LeaseRules.TenureHolds`: `Admit` and the matrix ask the same rule).
- **Inputs.** `PathCache` runs vanilla's `PathFinder` with one representative bot per class, its node penalties
  included (CWP's avoid rules join through `GetNodePenalty`; the stay-inside barrier is skipped while querying);
  `HullChart.Seconds` turns a route into seconds at walking or running speed. `HazardMap` gives the per-hull risk terms
  (pressure, drowning, oxygen, fire, radiation, able enemies on our subs and on enemy vessels, our turret lanes).
  `WorkBoard.Events` re-solves on doors, breaches, flooding, fire, docking, lanes and deaths, and at least every
  `solvemax` seconds.
- **Dead letters** (`WorkBoard.DeadLetters`): a timed Life or Ship offer that no bot can take is one red line per
  (task, reason) a minute; boarding hands share one line, and an unfilled extra hand with a held sibling is not a dead
  letter.
- **The actuator** (`Board/Execution`): a granted damage duty (seal, repair, pump) becomes vanilla's own objective;
  the actuator watches progress, stalls and risk, and a kind that fails repeatedly goes back to the old path for the
  round (red `[CWP 執行器]` line).
- **The incident machine** (`Domain/Machines/IncidentMachine`, pure; `Board/Incidents/IncidentBook`): an enemy vessel
  within `range` is Detected → Assigned/Unstaffed → Working → Contained → Recovered → Closed (cleared, the post-battle phase) →
  Retired, one key line per change.
  Gun leases or boarding leases assign it; 20 s with no able turret contain it. Only a turret able to fire makes it
  Working: the boarding party's own fight aboard does not, and a cleared vessel with a hostile seen again is contained. `Boarding`, `Extract`, `TurretFirst`,
  `PostBattle`, `WreckSalvage` and post-battle medicine read its state. Boarding and Extract are board kinds defined
  once in `BoardKinds.Connect`; their sorties run on the escort, and a release for danger or renewed fire brings the bot
  home (`Escort.EndBoardSortie`). `Sides.PlaceOf` decides what is an enemy vessel (not the respawn shuttle).
- **Logging tiers** (`Foundation/Diagnostics/Log*`): Problem, Key, Detail per area; `cwp_log` and `<Logging detail>`
  open areas; every line goes to the log file in `ModConfigs`. The load and the first round print one key line each when all is
  well (`App/Reports/LoadLines.cs`, 2.27.0); `Log.News` is for what is the same every round: a key line once, then detail.
- **The player's F3** (`<RuntimeFixes quietf3>`, off; 2.27.0): `Domain/Console/ConsoleFold.cs` is the rule, on a line's colour and words, with no list of
  texts or mods; `App/Settings/QuietConsole.cs` (client) applies it to the game's console, keeps the one row that counts, and answers `cwp_log f3`;
  `Foundation/Diagnostics/ConsoleLog.cs` writes everything, on both sides, with the game's own hook (`DebugConsole.MessageHandler`). Nothing the prefix calls
  may write a console line. `RollingFile` is the one writer of the log folder.
- **Settings** (`Foundation/Configuration/Schema.cs`, `UserSettings.cs`): one schema for every section;
  `ModConfigs/CrewWorkPriorities/settings.xml` overrides the shipped `priorities.xml`; `cwp_config`.
- **Mod safety** (`Foundation/Safety`): the mod-list diff, unknown items and the save backup, the item ledger of
  removals and merges.
- **The player's mods** (`Integrations`; 2.27.0, M20: one module): one snapshot of the enabled packages (`Mods`, the only place that
  asks the game for them, lint R46) and one table, a row per mod CWP knows (`Integrations/<Mod>/integration.xml`, and
  `Integrations/neighbours.xml` for mods it only has a warning about). How a row finds its mod is `Domain/Mods/ModTable`: the Workshop
  id, else the DLC's app id, else a name, else the program it brings. The row says what the mod gives (`gives`: capabilities, a
  medicine pack, item roles), whether that has a switch, the version CWP's data was written for and known problems. Only four mods
  need code (`CodeAdapter`: Neurotrauma, Enhanced Armaments, HaloWeapons, Home & Harbor), made only while they are enabled. A fix is
  in memory only, for a clear defect against the mod's own declared intent, logged and switchable. A mod that isn't enabled costs
  nothing and gets no line. `Integrations.Cover` says how every other mod is covered (`cwp_mods`, the settings window's "Your mods");
  `PlayerFacts` reads the player's own corrections. What a setting needs from a mod is `SettingInfo.Needs` (`SchemaNeeds`).
- **Patches**: 124 → 98 on 94 → 87 vanilla methods (M1/M2 deleted, M3 policy hooks, M4 same-method merges). The replay
  tool `tools/replay` recomputes recorded solves with the same Domain code.
- **Open water, the second Boarding publisher (2.22.5, `<IncidentFixes waterparty>`).** `Boarding.Water` publishes
  Boarding offers with Vessel 0 for a player outside or anyone down outside (open water, a wreck, a ruin; never the
  respawn shuttle, never on an enemy vessel): the same kind, executor and risk caps as the enemy-vessel cover, so the
  solve weighs both together. See "Open water and recovery (2.22.5)". The outside hostile term
  (`HazardMap.HostileOutside` = `Boarding.Water.Danger`) adds the danger of threats in the water along a route's
  outside nodes; threats inside our rooms and in enemy-vessel rooms are left to the rooms' own hostile term.

## The approximations (A-list)

Every estimate in the cost model and the machines is marked `APPROX <id>` at its code site. This table is the one
list (2.22.10 consolidated the 2.22.2-2.22.9 prose lists and added A-10.n). The pre-commit hook's DOCGEN check
(V11) compares it with the code: every id the code names is a row, and every row has a code site or says
`doc-only` or `retired`. "Since" is the version that introduced it; later changes are in the row's text.

| Id | Since | Approximation | Code |
| --- | --- | --- | --- |
| A1 | 2.22.2 | the success ramp `P(τ)`: linear, with its margin | code |
| A2 | 2.22.2 | the default stakes of kinds whose publisher states none (`Stakes.Default`) | code |
| A3 | 2.22.2 | the ship-loss shares (sink, crush) and the device lives (`DeviceLives*` by threat) | doc-only |
| A4 | 2.22.2 | every risk term (pressure, drowning, low air, fire, radiation, hostiles, turret lanes) | code |
| A5 | 2.22.2 | the capability (sole-skill surcharge), casualty-rate and reserve values | code |
| A6 | 2.22.2 | one representative traveller per class in the path cache | code |
| A7 | 2.22.2 | walking speed for Rest work, running speed for Life and Ship work | code |
| A8 | 2.22.2 | the layer-by-layer commitment (Life, then Ship, then Rest) and its ties | code |
| A9 | 2.22.2 | a bundle's pickup chosen per bot, independently of the others | code |
| A10 | 2.22.2 | the hull-graph estimate while vanilla's path is not computed yet (`Appraisal.ExactPath` false) | code |
| A11 | 2.22.2 | "a turret able to fire" on the enemy vessel (power, an operator, or a launch in the last `silentafter` s) | code |
| A12 | 2.22.2 | the server's truth for able hostiles (an incapacitated one may wake up) | code |
| A13 | 2.22.2 | the boarding stake (the player's life in the Life layer, with its chance of loss) | code |
| A14 | 2.22.2 | aiming at the enemy turret's mount (a hit damages the turret and may reach the operator, not a sure kill) | code |
| A15 | 2.22.3 | a door close job's ship stake: `FloodSpreadShare` .05 × the people in the dry part plus its device lives | code |
| A16 | 2.22.3 | `evacmargin` 15 s added to the walk out, and the evacuation's hold band (10 s above the margin for 3 s); a risky way out is judged again every 3 s until the bot starts (recheck 4) | code |
| A17 | 2.22.3 | D3's radius 300 px around a boundary door and a player's door use counted for 10 s | code |
| A18 | 2.22.3 | overload above 1.02 × the grid's power; a supply under 1 kW counts as a source down | code |
| A19 | 2.22.3 recheck | a boundary door waits at most 12 s for someone to leave its doorway (recheck 4: not for an unprotected life the push would leave on the wet side, nor for one the courtesy rule waits for in a hatch). | code |
| A20 | 2.22.4, reserved by C0; SPEC-2.22.4's A19 | the ship mode's 5 s settle and its I2 ceilings (Alert 900 s, Combat and Flooding 1800 s, Abandon 300 s) (`Hysteresis`): `ShipModeRules` steps down only after 5 s of quiet, the ceilings are timeouts; "a monster in sonar range" is the gunnery's battle alarm (`Gunnery.AlarmOn`) | code |
| A21 | 2.22.4, 2.27.0 | from its beginning a player's order keeps a bot from other work for 2 s at least, an escape reflex 3 s, being unfit or getting up again 10 s (`Hysteresis`, `Roster.Held.cs`); each only for a need that asks for it | code |
| A22 | 2.22.4; spec A21 | the breach and fire incidents' horizons and hold times (`Hysteresis.Breach`, `.Fire`); a breach's room is recovered below 5 % known water, a fire's after 30 s with no flame and known oxygen of at least 50 %, and Recovered holds 10 s before Done (`IncidentRules.RecoveredFor`); a leased welder outside is on site within 300 px (about 3 m) of a known outer gap | code |
| A23 | 2.22.4; spec A22 | the post stakes in Combat mode: gun 0.15, helm 0.2 of the people aboard (`Weights.PostShare*`); clock: the lead threat's arrival, else 60 s (`Gunnery.PostClockSeconds`; the spec's enemy-vessel Unstaffed horizon has no accessor); helm: min(the player's air, 60 s) | code |
| A24 | 2.22.4; spec A23 | sampled patches (1 in 16) left out of the frame mark (`Perf.FrameMark`); `patchclock` measures them for one round (latched at round start; timed patch calls outside the spans are then added to the frame) | code |
| A25 | 2.22.4 | one welder burns 0.5 condition points a second (of 100 per tank; vanilla takes 1 a second from a 200-health tank): the welding-fuel stock drains by this for each breach incident in Working (`DamageControl.WeldBurnPerSecond`) | code |
| A26 | 2.22.4 | the sliced item snapshot is the last complete walk: it becomes the front as soon as it ends, so it is at most about 1 s old plus the walk itself, and at most 10 s (`ItemScan.FrontCeiling`) before a read walks synchronously; every reader already checks `Removed`; a before/after count (the medic's device batch) counts live | doc-only |
| A27 | 2.22.4 review | the outcome monitors under the frame driver: crew, clocks, losses and close combat (its windows assume a look every second) run every second, the other four (orders, duplicates, gear, invariants) one per second in rotation, so each every 4 s; a deferred phase 7 still runs the every-second four (`Outcomes.Core`); the lazy chain (slicer off) runs all of them every second, as 2.22.3 (`Outcomes.Tick`) | code |
| A28 | 2.22.4 review; closed in 2.22.6 | one spread-job step is not cut: the medical look now builds a crewmate's assessment one affliction per step (`MedicalKnowledge.BriefSteps`, 醫藥 (g) checks the longest step; A49); the shelf survey yields every 16 shelves. | code |
| A29 | 2.22.5 | a threat within `waterrange` (30 m) of a water charge counts as known to the crew: no line-of-sight test (`Boarding.Water.Read`); the charge sees it, the crew hears it over the radio as in vanilla, and the risk cap bounds it | code |
| A30 | 2.22.5 | the outside leg of a water sortie is a straight swim: HullChart's straight line at `HullGraph.DefaultSpeed` (the chart does not know the water; the suited speed class is not used); the lanes and the hostile term are read at points `HostileReach` apart, at most 10, the target last (`HazardMap.AppraiseOutside`) | code |
| A31 | 2.22.5 | an armed human outside weighs `BoardThreat` 0.3, as aboard a vessel; its outside danger is `WaterHumanDanger` 0.05, between a Crawler (0.02) and a Hammerhead (0.1) on vanilla's CombatStrength / 5000 scale | code |
| A32 | 2.22.5 | the Ship-layer survey stake (a knock or blast by an open breach; review survey-3): S = 0.02 × the people aboard, q 0.3, clock 120 s (`Weights.Survey*`); Rest surveys keep the old priority 50 smoke / 40 noise as their points | code |
| A33 | 2.22.5 | the recovery power report lists batteries below 50 % (`Recovery.Power`); report only, the 2.22.7 ledger replaces it | code |
| A34 | 2.22.5 | a monster near a water charge weighs `BoardThreat` × min(3, CombatStrength / 100) armed humans (a Crawler as one); its outside danger is vanilla's CombatStrength / 5000 (Ref R48) | code |
| A35 | 2.22.5 | `water.nobody`'s stay-inside reason: the enemy-vessel line that already said "stay inside" counts as said when the StayInside window opened (30 s), so the player is not told twice | code |
| A36 | 2.22.5 | the fighters that offset a water charge's threats are crew away from the sub near the charge, not crew inside it (`q_raw = Σ weights − 0.3 × armed fighters`) | code |
| A37 | 2.22.5 | a breach or fire that the incident book retires straight from an open state, in the same second its contained count rises (a hole a player welded, a fire someone else put out), also opens a checklist; two vanishing together may both get one; the probes and the restore conditions still guard every action (`RecoveryBook.Lists`) | code |
| A38 | 2.22.5; retired in 2.22.6 | the enemy-vessel checklist's BattleDoors report counted home room-to-room doors shut with water over 30 % or fire on a side that DoorControl's log did not have; it now reads BattleDoors' own set (`BattleDoors.KeptShut`, `Recovery.KeptShut`) | retired |
| A39 | 2.22.5 review; retired in 2.22.9, replaced by A-9.3 | the spare hands `<Escort keepaboard>` leaves go to water places in a fixed order instead of the board's stake: places some bot could take at the last solve, then each charge's first hand, then the higher q (`Boarding.Water.RankPlaces`; the fit marks are one solve old) | retired |
| A40 | 2.22.5 review | an extinguisher bracket counts as returned while the extinguisher last seen in it (sampled every 3 s) is in a living player's inventory: the crew can't take it back (`Extinguishers.PlayerKeeps`) | code |
| A41 | 2.22.6 | a death forecast from the vitality trend alone is less certain than one from the rules: q 0.7 (`Weights.CareTrendQ`, `CareStakes`) | code |
| A42 | 2.22.6 | an acute Neurotrauma sign with no forecast gets a 60 s clock at q 0.5 (`CareAcuteClock`, `CareAcuteQ`), so the life is priced in the Life layer, not in points; the Treat offer is the only place that uses it | code |
| A43 | 2.22.6 | skill as expected retries: τ += WorkTreat × (1/P − 1), P floored at 0.25 (`CareStakes.SkillChance`; vanilla's roll, Ref R64, or Neurotrauma's own rule, Ref R65) | code |
| A44 | 2.22.6 | the plan's skill requirement is the strongest affliction's best non-surgical remedy's `medical:L` (`CarePlan.Steps`); afflictions below strength 5 are ignored; later steps are appraised as the plan moves | code |
| A45 | 2.22.6 | a deferred definitive treatment with no clock is a Rest job of 30 points, offered only in calm; a grant walks to the patient and hands them to vanilla's rescue loop; the same patient is offered again after 300 s, and after a visit that changed nothing only once the afflictions change (`CarePlan.Deferred`) | code |
| A46 | 2.22.6 | the casualty incident's times 5 / 60 / 60 / 900 / 30 / 30 / 5 s (`Hysteresis.Casualty`) | code |
| A47 | 2.22.6 | making the missing remedy is half of saving the life (`Weights.CraftShare` 0.5, `CareStakes.Craft`); the blood bank's emergency draw or test for a patient uses the same stake when the patient's plan gives a clock, otherwise Rest points of a life (400) | code |
| A48 | 2.22.6 | drag speed = vanilla's walk speed × Clamp(bot mass / patient mass, 0.5, 1) (`SuitRun.DragSpeed`, Ref R67); the bot's own path out of the room is weighed like the evacuation's walk (climb ×2.5, swim ×1.5) and no path out is no carry (2.22.6 review: treating in place is not dragging); the Carry appraisal times only the walk to the patient, the drag being the stake's WorkCarry for every bot | code |
| A49 | 2.22.6 | a medical brief built over several frames (one affliction per step) may mix two moments of one patient, at most about 2 s (`MedicalKnowledge.BriefSteps`, `MedBrief.Slices`); a brief is kept only when complete and the afflictions did not change during it | code |
| A50 | 2.22.6 | the outside rescue's cover wait, `coverwait` 60 s: longer than a water party's sortie start, shorter than a downed diver's air in most suits (`OutsideRescue.Run`) | code |
| A51 | 2.22.6 | the suitable-treatments memo answers from up to one game second earlier for the same user, patient, limb, flags, afflictions, vitality, oxygen and vanilla answer; what else the rules read (stock, reserve, urgency, the user's pockets) may have changed inside that second; one call in 64 is compared and a difference turns the memo off for the round (`MemoSuitable`, 醫藥 (f)) | code |
| A52 | 2.22.6 | `RescueGate.AllowsCached` answers from up to one game second earlier (a failure-memory note or the pair's pause starting or ending clears it) | code |
| A53 | 2.22.6 | the rescue after a retry has two legs: out by the chosen exit, then vanilla's go-to from outside; coming in, the go-to reaches the chosen exit room first; which exit a vanilla path uses is read back from its nodes (`AIObjectiveOutsideRescue.Run`, Ref R77) | code |
| A54 | 2.22.6 | exits whose outside risks differ by less than 0.05 rank by time alone; suiting up aboard counts 10 s (`OutsideRescue.Board`) | code |
| A55 | 2.22.6 | the buddy-air clock comes from vanilla's oxygen rates (Ref R75); lethal pressure is 10 s; Neurotrauma's oxygen changes are not modelled (`BuddyAid.Board.AirClock`) | code |
| A56 | 2.22.6 | buddy aid's gear not carried adds a 15 s fetch, gear carried but none worn 5 s (2.22.5's −150 / −1000 preference as seconds, `BuddyAid.Board`) | code |
| A57 | 2.22.6 | the ward round's 2.22.5 preference order as seconds: away from the sub +30, no working scanner +20, not a real medic +10 (`Rounds.Board`) | code |
| A58 | 2.22.6 review | the care plan's Held block is a station rule and Unaware comes from the appraisal tally (the first bot's reason), both before Missing; a patient held in stasis or unknown to the crew has no Treat offer and so no plan; a rescue that is not the board's run keeps its own words (`OutsideRescue.Status`) (`CarePlan.Explain`) | doc-only |
| A59 | 2.22.6 review | the Treat back-off's life floor opens when the last solve found no other feasible bot for that Life patient: one solve later than 2.21.1's floor pass (`Patients.TreatBlock`) | code |
| A60 | 2.22.6 review | a crisis batch's take-out is offered from its record until the batch time × 1.5 + 120 s, while the patient's plan is Life (`MedicalCrafting.Crisis`) | code |
| A61 | 2.22.6 review | a follow-up is offered only while some managed bot's vanilla rescue would take the patient (`AIObjectiveRescueAll.IsValidTarget` with CWP's postfixes, Ref R79), asked every 10 s; a visit counts as done when its step is gone from the plan (`CarePlan.Deferred`) | code |
| A62 | 2.22.6 review | a give-up for want of cover (recheck 2: or for a turret lane alone, also at `coverwait`) is said once per wait: the patient's next run waits and gives up quietly until the wait clears (the hostile leaves, the lane frees or cover comes); recheck 3: or until the wait's cause changes (a monster instead of the lane; recheck 4: the monster it waited for gone while another holds the wait, by identity, not by name), which is said again (`OutsideRescue.Ends`). Recheck 5: a wait held only by a hostile at the place a Threat let the last rescuer go (none near the patient) is not one the water party can answer (it covers the patient's surroundings), so self-check 出艙救援 (b) leaves it out and its distance is named as from that place; the place is relative to the rescuer's sub, forgotten once no hostile is there or the wait clears, and a quiet follow-up keeps it while a hostile is still there. Recheck 6: Waiting holds at least 11 m of the patient and of that place (the 8 m abort gap and a 3 m band; Going goes back at 8 m), and self-check (b) counts only a wait the water party's rule answers (`Boarding.Water.Needs`). Consolidation (rechecks 2-8 in one decision table): one hold rule (`OutsideRescue.Held`) for every state and for the grant itself (no grant while held, Bringing with nobody holding included, at the same berth as Waiting), the place recorded for any rescuer stopped near a hostile while on the rescue (its own Threat, knocked down, or taken off by vanilla or the risk watch; not a hand-over, preemption or order), and one writer of the quiet registry (`QuietEpisode`): written only by a give-up for want of cover, forgotten by every other end and when the patient is no longer down outside; a quiet run that goes out is a run of its own whose next wait is said. Consolidation review: a knocked-down rescuer's end is taken by the run's next second (its frozen AI would delay it 2+ s while the board granted the next one into the hostile), a rescuer knocked down with the water party's cover out holds its spot even with the cover out (a parked guard is no cover), and the Bringing limit does not count the seconds held with nobody holding. Final review: Bringing's hold has its own limit on the held seconds and I2 excuses the state's seconds past its horizon by them; a clear by the cover keeps the spot; a hostile near the rescuer records its place whichever 8 m check tripped; a knocked-down rescuer holds the run at Waiting's berth (of it or of the patient), and a crewmate knocked down while out under the cover or as it holds its own run even under the cover; the rescuer holding the lease is not handed over for grant-time rules (tank, wounds; its risk read as the risk watch reads it); leaving the failed exit the rescuer stood in is no reuse for self-check (c). 2.22.7 review: a crewmate of the water party knocked down within a patient's berth of another patient holds that patient's run too, even with other cover out (`OutsideRescue.Hold` beaten-cover list), and a rescuer vanilla's combat reaction took off the job is stopped by the hostile (`OutsideRescue.FoughtOff`, Ref R99). | code |
| A-5.4 | 2.22.5 | The Ship-layer survey stake as the code numbers it: the same approximation as A32 (SPEC-2.22.5's number, kept in `Investigation.Board`) | code |
| A-7.1 | 2.22.7 | used units per round = start − end + crafted + refilled + salvaged + moved in, the rate smoothed per trip with α 0.3 (players' own crafting and buying are not seen; `StockLedger.Usage`, `ConsumptionFile`) | code |
| A-7.2 | 2.22.7 | reorder point = rate × lead + base, port want = max(base, rate × trip hours + extra), default trip 1 h (`StockLedger.Count`) | code |
| A-7.3 | 2.22.7 | our own stock is known without a sighting | doc-only |
| A-7.4 | 2.22.7 | default rates (O2 1/h, welding fuel 0.5/h, extinguishers 0.2/h, suits 0; `Weights`) until D8 history exists | code |
| A-7.5 | 2.22.7 | a converted chore's points are its old priority band (`Bands`) | code |
| A-7.6 | 2.22.7 | a salvage site is known once a crew character stood in one of its hulls this round (no exploring) | doc-only |
| A-7.7 | 2.22.7 | a ruin is dead when no known live guardian and no occupied guardian shelter (Ref R87) | doc-only |
| A-7.8 | 2.22.7 | a bundle is what `HowManyCanBePut` lets the carrier's free pockets take, weight ignored, at most one heavy suit, in hands (Ref R83) | doc-only |
| A-7.9 | 2.22.7 | the battery target is 50 % charge (was A33), report only until 2.22.8 | doc-only |
| A-7.10 | 2.22.7 | a zone is full below 10 % free slots (2.22.7 review: free again only past 15 %, `Storage.FreeAgainShare`; 2.26.0: of the slots for ordinary things) | code |
| A-7.11 | 2.22.7 | a player's body is a character a client controlled this round | doc-only |
| A-7.12 | 2.22.7 | the store offer is the current location's cheapest store with stock (Ref R84) | doc-only |
| A-7.13 | 2.22.7 | reserve lives per missing unit (suits 0.05, O2 0.02, welding fuel 0.02, others 0.005; `Weights`) | code |
| A-7.14 | 2.22.7 review | a gap's lives are spent once per offer round: matching items share the row's missing units, the rest are worth their item value only (`StockLedger.Spend`) | doc-only |
| A-7.15 | 2.22.7 review | the sale pile takes one surplus, sellable item of the full zone at a time (above the ledger's target with a margin, or loose salvage), never medicine, medical devices, weapons, ammunition or explosives (`Storage.SaleCandidate`, Ref R97) | doc-only |
| A-7.16 | 2.22.7 review | "the medic can make it" is a known recipe with its materials aboard (`MedicalCrafting.MakesAboard`) | doc-only |
| A-7.17 | 2.22.7 review | a salvager sets out with at least half a tank in its worn suit and turns home under 30 % (`Haul.SalvageAirLeave`/`SalvageAirTurn`, Ref R98) | code |
| A-7.18 | 2.22.7 | (recheck 2) partly used welding fuel tanks (above the recycle line, under half) count by their fuel, every 50 % together one usable tank (`StockTargets.PartlyFull`). | code |
| A-8.1 | 2.22.8 | fire stake = (people in the room + `FireNeighbourShare` × people in the rooms an open doorway joins) × p(harm before out) + device lives in reach + `FireSpreadLives` × spread share × aboard; p(harm) = fight / (fight + clock), spread share = P(spread before out) × reached rooms / home rooms with P = 1 − 0.85^((fight − doorway)/5) (Ref R104); the offer is Life when someone who cannot leave unaided is in the room, or next door when the fire reaches the doorway within its clock (D-8.26) | code |
| A-8.2 | 2.22.8 | a fire hand stalls after 20 s without the fire's total width shrinking by 1 | doc-only |
| A-8.3 | 2.22.8 | hand shares 1, ½, ¼ for the first to third hand, at most 3 hands per room (`Weights.HandShare`) | doc-only |
| A-8.4 | 2.22.8 | a door's source: a press within 1 s upstream (≤ 6 hops, ≤ 32 items; `Hysteresis.DoorTouchTrace`) is that user, a motion sensor or timer is automation, else unknown (the safe 45 s); the press ring keeps 32 presses, the same user's repeated press of the same item only refreshes its time | code |
| A-8.5 | 2.22.8 | a door job stalls after 15 s on site (walking never stalls); with no measure of its own the measure is "the door as wanted" (0/1) | doc-only |
| A-8.6 | 2.22.8 | a door intent tie closes; an intent lives 2.5 s unless stated again (the patrol states its every 2 s) | code |
| A-8.7 | 2.22.8 | PowerFeed's stake = the people on the starved oxygen generator's air clock, or the pool's flood share for pumps | code |
| A-8.8 | 2.22.8 | reactor headroom = max output − current load; a battery is charged only when the headroom covers its recharge draw | code |
| A-8.9 | 2.22.8 | a button is on a door's side when its hull is that side's hull or a neighbour on that side (one hop); a door with buttons on neither side stays two-way | code |
| A-8.10 | 2.22.8 | "welders zeroed" = a Seal lease ended with the holder's welding tool fuel at 0 and the gap still open | doc-only |
| A-8.11 | 2.22.8 review | a cover holder can no longer cover when wounded (`Casualty.IsWounded`), off duty, or without a loaded gun unless it is a caregiver extracting; its way is not walked again (`Boarding.CannotCover`) | code |
| A-8.12 | 2.22.8 review | the stay-inside window treats a hostile craft as quiet when it is unarmed or settled; the window closes only when every armed craft in range is quiet | code |
| A-8.13 | 2.22.8 review | a charge is "in a room" when its position is inside the hull's rect, not by `CurrentHull` (Ref R128) | code |
| A-8.14 | 2.22.8 review | a crisis cut (`Resuscitation.CutFor`) is remembered 2 s per patient and rescuer for dose check (2). | code |
| A-8.15 | 2.22.8 | A salvager's tank is fresh enough for the site and back with margin, above the leave mark so it is not swapped twice (`Haul.Salvage`; numbered A-8.15 in the code at the 2.22.10 merge) | code |
| A-8.K6a | 2.22.8 | the arrest Treat τ is capped by the bot's vanilla CPR revive chance normalised by `ReviveChanceMax`; the CPR damage below `DamageSkillThreshold` is not priced (Ref R122) | code |
| A-8.K6b | 2.22.8 | the surgeon named in the call is the nearest available caregiver who passes `SurgeonGate`; the roster's tether and free test are not asked | code |
| A-8.K6c | 2.22.8 | the medication memo is skipped for 20 s after a dose CWP logged and while a surgery is on; a player's doses are not logged, and items inside a container in the rescuer's pockets are not in the pocket stamp | code |
| A-8.K6d | 2.22.8 | a tourniquet 300 s and a chest needle 600 s without definitive care planned break check (7); a needle that was in is worn when needlec < 15 for 60 s with tamponade ≥ 5 or pneumothorax ≥ 15 (a warning) | doc-only |
| A-8.K6e | 2.22.8 | "cared for at the station" = operated, a walk or bed job, a Treat lease, or a caregiver in the same room by a bed; checked only while beds are in use | doc-only |
| A-9.1 | 2.22.9 | (deferred with Gun/Watch to 2.23) the gun and watch posts' costs on the board | doc-only |
| A-9.2 | 2.22.9 | surgery's expected lives = the rules row's risk × the patient's stake (`SurgeryJobs.AppraiseOperate`) | code |
| A-9.3 | 2.22.9 | keepaboard trims greedily by value after the solve, not inside the assignment (replaces A39) | code |
| A-9.4 | 2.22.9 | the suit hold's "in time" is SuitRun's own deadline estimate, and "outlasts" the tank's last reading | doc-only |
| A-9.5 | 2.22.9 | a switch's evidence is "on in an owner round with no fallback or failure line" (the 12-18 rounds on 2.22.6). | doc-only |
| A-10.1 | 2.22.10 | A converted module timer's first run waits a fixed offset no longer than its step at round start (Cadence's D11 rule); life-critical modules use `Cadence.DueNow` (no offset) (`Cadence.Due`) | code |
| A-10.2 | 2.22.10 | `ShipMode.Gate` is computed once a second in phase 4; a gate's answer can be up to 1 s old (`ShipMode.Gate`). While the mode is not live (round start, a tick fault) a gate answers from the old flags (`ShipSignalSource.FlagGate`); its Calm is 2.22.9's fallback plus no damage team or fire team at work, stricter than 2.22.9 (a follow-up care job waits for them; 2.22.10 recheck 4) | code |
| A-10.3 | 2.22.10 | The Steam description and change note are kept at most 7,800 UTF-8 bytes, under Steam's 8,000 read either as characters or bytes (`.githooks/doccheck.py` STEAM, Ref R141). doc-only: the site is a hook script | doc-only |
| A-10.4 | 2.22.10 | A crew member not back from the departure recall gets the first matching reason in a fixed order: downed, still on the way (its recall walk is live, or it was called under 5 s ago and not granted yet; 2.22.10 review and audit), hurt, ordered, unreachable or too dangerous (the walk's end, or the appraisal's block read by `WhyOfWords`), saving someone (a life lease, buddy aid, or a rescue or oxygen swap within the 60 s grace), busy (a Ship lease, other station work within the grace, the crew's own sortie), unknown (`Departure.Missing`; self-check 出港 (a) only when this recall's appraisal found the walk) | code |
| A-10.5 | 2.22.10 | Recovery's once-a-second tick runs in phase 4 instead of phase 2 (2/8 s later within the second) (`Recovery.Tick`, App/Wiring) | code |
| A-10.6 | 2.22.10 | The recall wait (`<Departure recallwait>`, 90 s) before naming who is missing (`Hysteresis`) | code |
| A-10.7 | 2.22.10 | The chart signature for the over-60 % water band and `Passable` changes is debounced 2 s; lethal changes rebuild at once (`HullChart`) | code |
| A-10.8 | 2.22.10 | "Outside the sub" for the recall: not in a hull of a crew sub or a sub docked to it; players and outpost dwellers get no recall job (`Departure.Recall`) | code |
| A-10.9 | 2.22.10 | A free-text reason (another module's zh-TW words, or a dead letter's) gets the `WhyId` of the first fragment it contains in a fixed table; "too late" and "no way" both read as Unreachable (2.22.10 review: also 走不到 → Unreachable, 走不開 → Busy, 自己受傷 → Hurt, no loaded gun → NoTool, no wearable suit → NoGear; a dead letter whose feasible cells got no grant, with no bot on life or ship work: Danger when some cell would have been worth doing without the bot's own risk, or when the bot's own risk is the largest (non-zero) cost of the closest cell; else by the closest cell: no gain now → NotNow ("not urgent yet"), worth doing (total ≥ 0) but held in the matrix (a declined bid not yet due, the churn pin, busy or tenure) → Busy, naming no cost, else the largest cost: the time term → Unreachable, the absence → Busy, the stock → Costly (2.22.10 rechecks 3-5); a line left with Other falls back to its old generic words, never "unknown reason"; but `FreeWhy.Words` given a dead letter typed Other whose text holds no known fragment says "unknown reason" rather than guess the caller's fallback, release audit 2). zh-TW keeps the sentence as written; other languages hear `WhyWords` (`FreeWhy`, `WorkBoard.DeadLetters`) | code |
| A-10.10 | 2.22.10 | Docked to our station and calm, station bots are left out of a crew sub's Upkeep and Chore offers only when a bot outside the station passed the free test too; Keep, Deliver, Restock and pinned offers are never scoped; when the scoped bid yields no row (nobody aboard passes appraisal), it reruns with the station bots (2.22.10 review); `<BoardFixes dockscope>` turns it off (`WorkBoard.DockScope`) | code |
| A-10.11 | 2.22.10 | The path cache compares the cached and the fresh walk from the start room's anchor (the bot's straight leg to it is not compared); three misses in a row (over 25 % and 2 s) drop the pair's route; the audit compares one leased bot's route every 30 s (`PathCache.Verify`), with the class representative's node penalties, the ones the cache searched with (2.22.10 recheck 4) | code |
| A-10.12 | 2.22.10.2 | cutinarrest's cause of an arrest is presumed: a sign a needle holds (tamponade, pneumothorax) at its serious strength (5) or more that an urgent row of the plan treats; Neurotrauma gives a tamponade no arrest threshold of its own, so a serious one beside blood loss is still named the cause (the cut still needs someone at CPR; the F3 line says 推定) (`Surgery.ArrestCause`) | code |
| A-10.13 | 2.22.10.2 | A caregiver sent on an errand costs a patient who needs a medic now a fixed 30 s (A2's WorkTreat), not that patient's own clock (`Teamwork.CareWait`; the real wait is a 2.23 item) | code |
| A-10.14 | 2.22.10.2 | The hands a patient's care is already in (a Treat, surgery or closing lease, the operation's hands, a surgeon a waiting operation may get) cost twice A-10.13 for an errand (`Teamwork.HoldWait`) | code |
| A-23.21 | 2.23.0 | The station's alert: 2.26.2: a creature in the water whose blow opened a wall in the last 30 s, or that is after us within 10 m of a room with an open breach; a hostile human who attacks, or of half an armed human or more, known to the crew, within 60 m and closer by 5 m than 5 s before; it steps down after 30 s without one and at most after 180 s, and its enemy is then set aside until a newer blow, until it comes inside or is more than 90 m away (`StationDefence.OutsideThreat`, `Hysteresis.StationAlertSettle`, `.StationAlertCeiling`) | code |
| A-23.22 | 2.23.0 | After an attack the station's chores wait at most 120 s for the crew's urgent wounded, fires and breaches (`Hysteresis.StationClearCeiling`) | code |
| A-23.23 | 2.23.0 | The station's fighters: an outmatched one waits once per alarm, at most 10 s; one still fetching a weapon counts for the first 45 s of a wave; a creature below vanilla's danger floor weighs a quarter of an armed human; the fight is lost after 5 s of "can't win" and on again after 10 s of "can" (`StationDefence.Force`, `.Withdraw`) | code |
| A-23.24 | 2.23.0 | A creature seen out of every room for 3 looks (1 s each, not in the round's first 15 s) came from the water, so inside our station it is an intruder unless penned or a pet (`HomeScope.TrackWild`) | code |
| A-23.25 | 2.23.0 | A guard room is at least 4 s of walking from the first intruder and costs it at most 1 s of detour on its way to what is guarded (`StationDefenceRules.OnTheWay`) | code |
| A-25.1 | 2.25.0 | With enemies inside, a bot that has a pistol goes for a heavy weapon only when the walk (at most 30 s) plus 4 s ends before the nearest intruder's, half of the fighters at most at a time; a sortie sent out at once makes the detour for one within 12 s (`Armory.Draw`). Spare rounds are fetched by the same rule; a gun with no round in it, in the pockets or aboard counts as no weapon | code |
| A-25.2 | 2.25.0 | A weapon's tier: a blast of 200 px or 100 damage to walls is special; under 10 damage a shot and 20 a second is no weapon to wound with; one-handed without a pistol tag, a combat value of 75 is a submachine gun's and 80 damage a shot a shotgun's; a pistol of 120 a shot isn't worn (`WeaponTierRules`; the table: `inspect.ps1 weapons`) | code |
| A-25.3 | 2.25.0 | At sea a stock craft leaves 6 of every material aboard (`<StockFixes seakeep>`), except for life-critical stock, welding fuel and fuel rods (`StockTargets.SeaKeep`) | code |
| A-25.4 | 2.25.0 | A drop after the leader is at most 2.8 m, platform by platform: vanilla hurts who lands faster than 7.5 m/s, a fall of 2.87 m without drag (`Travel.StepDrop`) | code |
| A-25.20 | 2.25.2 | The forecast between the guns and the leaks plays 240 s compartment by compartment, calls a fight over 480 s endless, counts 70 % of the way to "too heavy" as afloat (55 % to be called so again), lets a compartment of up to 5 % of the dry volume be full, and lets the gunners walk back 8 s. A gun more must be worth 5 % more ship per second of fight, stand 1.6 times the damage and be asked for 10 s; a gun fewer must be worth 50 % more or a better outcome, asked for a twelfth of the time the ship has (4 to 20 s); on a ship too heavy already guns count for what they have shown; below 0.41 of what is expected they do nothing (`FightRepair`, `FightSeats`; tried in the closed loop of `inspect.ps1 fight`) | code |
| A-25.21 | 2.25.2 | An enemy turret is worth 60 seconds of one gun, a monster 8 per 100 vitality (at most 240), corrected by what the guns really silenced against 90 s of expectation; 12 s of one hand per hole, holes under 5 % of their compartment's biggest not counted; rates are averages over 30 s, a hole counts as damage within 5 s of opening; water rising 1,000/s beyond the known holes is a hole nobody found; under fire until 20 s after the last round, bite or new hole, the attacker silent after 8 s of nothing; a sub too heavy sinks at 3 m/s until measured; a mount within 3 m of its hull's near side faces us (`Gunnery.Balance`, `DamageControl.Attack`, `TurretFirst`) | code |
| A-25.22 | 2.25.2 | Under fire: a vital room's clock counts half, a room hit within 5 s gets no more welders when it can wait, an empty gun's ammunition and what cuts a gun off its power are worth half of everyone aboard (`SealGuard.UnderFire`, `TurretAmmo.Board`, `PowerFeed.Guns`) | code |
| A-25.30 | 2.25.2 | Words to one player: 15 s apart in a fight and at a gun, 8 s in calm, a life at once; a target must be hit now and 3 s from now, the same kind within 40° is no news for 45 s; a sub is asked to move at most 60 m (`Speech.Private`, `Partners.Spotter`, `Gunnery.Spotting`) | code, the 12-18 and 12-22 logs |
| A-25.31 | 2.25.2 | A player's second looks after 3 s with hands on the patient; remedies from half the best score are as good; at most 5 trips per patient, 12 s apart; within 4 m he takes it himself (`Partners.Medic`) | code |
| A-25.40 | 2.25.2 | How long a patient can still be turned round: Neurotrauma's rates spread over seconds, nobody helping, 300 s ahead; the line is hypoxemia 70, brain damage 100 or a 30 % chance of an arrest (`Domain/Medical/LifeLine`, `Triage.Line`) | code |
| A-25.41 | 2.25.2 | Carrying a downed patient to a bed: 10 s for a carrier who isn't chosen yet, 10 s by the bed (2 s for what the bed itself cures), 65 s for an urgent operation, 20 s for a treatment; under 9 s of dragging left he is brought there whatever happens (`Surgery.TimeForBed`) | code |
| A-26.2 | 2.26.2 | The next trip for a gun's spare rounds starts 5 s after one that brought some or (an empty gun) was cut short, 30 s after one that brought none or whose rounds are gone again; no room in the pockets: none, except for the first load of an empty gun (`GunRules.MayGoForRounds`). A cabinet without a way is left out for 60 s (15 s for a bot with nothing while enemies are inside), for that bot only; with everyone armed and nobody inside the armory plans every 5 s (`Armory`) | code |
| A-26.71 | 2.26.2 | World steps our station is alone: the last absence (Home & Harbor's own count), at least 3, at most 15; 3 when unknown. Provided for: one bottle per generator and step, food for a third of the residents a step (`BalanceRules.UsualSteps`, `MostSteps`) | code |
| A-27.10 | 2.27.0 | What the station's machines burn is provided for 20 minutes of a stay at the measured rate, 2 units for a machine with none measured (`BalanceRules.StaySeconds`) | code |
| A-27.11 | 2.27.0 | The station's bandages and painkillers: for a third of its people, at least 2 (`Harbor.LeastCare`); how fast they are used was never measured | code |

## The settings window, evacuation and dry rooms (2.22.3)

Switches: `<RuntimeFixes settingsmenu modsettings>`, `<ShipFixes evacmargin pressuredoors doorhorizon starvedwhy brokenlink>` and the
root `enabled`. Retired (always on, an old file's key is ignored): `<ShipFixes evacuate>` and `suitdeadline` since 2.22.9.

- **Client code.** CWP's first code for the game client is the settings window (`App/Settings`: `SettingsMenu`,
  `SettingsWindow`, `SettingsClient`). Each file is wrapped whole in `#if CLIENT` inside `Shared`, so the dedicated
  server's build has none of it and a client without CWP is never touched; lint R28 keeps GUI types out of every other
  file. `tools/inspect` parses the source twice (SERVER and CLIENT): a patch found on one side only is listed with
  `[client]` or `[server]` in `tools/patchlist.txt` and checked against that side's game, both builds' structure is
  checked, and `docs/MODULES.md` lists the client-only classes. **Patches per side** (2.22.6.1): the dedicated server 90, the game
  client 91 (the pause-menu postfix on `GUI.TogglePauseMenu`, module 設定選單); 2.25.0: one more on the client (vanilla's
  `SettingsService.Save`, module 模組設定分頁).
- **The game's own Settings menu (2.25.0, `<RuntimeFixes modsettings>`).** The same window is also a page of vanilla's tab
  Mod Settings. `App/Settings/ModSettingsTab` adds one vanilla `SettingsService` for CWP's package whose `OverrideUI` opens
  the window in the page's frame (`SettingsWindow.Tab`: no border, two rows of tabs and of buttons); one content builder, two
  places. The page is built on its first update, that is when the player looks at it, and again whenever vanilla or LuaCs
  threw its frame away, with the edits kept. The menu's Apply is 套用, the tab's reset button 全部重設 (with its question),
  closing the menu drops the edits. The service exists from CWP's load to its `Dispose` (a lobby, a round, an editor);
  every entry from vanilla is caught, so a failure is an empty page and one F3 line.
- **The main menu (2.25.0).** CWP's code doesn't run there; LuaCs shows what a package declares. `ModConfig.xml` declares
  `Config/MainMenu.xml` (made from the schema by `tools/mainmenu.py`, `inspect.ps1 docs`: at most 100 settings, those
  players change most, named in that script; the first row says where the full window is) with `AllowChangesWhileExecuting="false"`, so those rows
  exist in the main menu only. **With a `ModConfig.xml` LuaCs runs only what it names:** it also declares the C# folder and
  the Lua folder, the same files in the same order as LuaCs's own discovery (R262), and DOCGEN fails when a folder with code
  is missing there. LuaCs keeps the values in `Data/Mods/<package>/SettingsData.xml`; `settings.xml` stays the one truth and
  that file its copy (`App/Settings/MainMenuStore`): when CWP starts as the authority, a value that differs from the mark CWP
  wrote beside it was changed in the main menu, wins for that key and goes into `settings.xml` through `SettingsService`;
  then, and after every later write, the copy is written from the settings in force. On someone else's server nothing is
  carried over (it waits for the player's own next game); with an unreadable `settings.xml` or `usersettings="false"`
  neither.
- **One writer.** `Foundation/Configuration/SettingsService` is the only writer of the host's `settings.xml` (console
  `cwp_config`, the server's sync, the single-player window) and keeps one revision counter. A write states the revision
  it was based on; a stale one is refused. A value equal to the shipped one removes the override; a write that changes
  nothing leaves the file alone; an unreadable file is never written. Presets (`Presets/*.xml`) strip every schema-listed
  attribute, overlay the preset and keep the previous file as `settings.prev.xml` (not when the file didn't change or was
  an untouched preset). `UserSettingsFile` does every file write (atomic, UTF-8). `Schema` and `SchemaLayout` describe
  every setting (type, range, words, tab, kind, when it applies); `SettingsService.State` reads them as the readers read
  them for the window.
- **The settings protocol** (`SettingsWire`, `Foundation/Compatibility/Compat.Settings` on the server,
  `App/Settings/SettingsClient` on the client), through LuaCs networking by reflection (R31): `cwp.cfg.get` (client →
  server: schema and mod version), `cwp.cfg.state` (server → client: pages of at most 12 000 bytes, the first with the mods the server found; full rows on first
  contact or another version, short rows after), `cwp.cfg.set` (client → server: base revision, op apply|reset|preset,
  argument, request id, the edits) and `cwp.cfg.result` (server → the sender: ok, revision, request id, a result code,
  count and argument, the zh-TW line, the refused keys with their reasons). Headers are `|`-separated, fields U+001F,
  rows U+001E. The server answers every get (one per client per second; a get that comes sooner is answered when the
  second is up), takes a set only from the owner of a listen server or (2.25.1) a player with every permission
  (`SettingsAccess`; a dedicated server has no owner), and sends every subscriber the new revision after a change. The window words every result in the
  player's language from its codes (`SettingsWindow.Verdict`); the zh-TW line is for the log. The server reads its own
  `settingsmenu` once at launch (`reason=disabled` when it was off).
- **The master gate** (`App/RoundGate`, a prefix of `GameSession.StartRound`, so before anything of the round is made; also
  when CWP is loaded into a running round, as LuaCs does for a tutorial): with `enabled="false"` (on the authority), or in
  a mode CWP leaves alone (2.25.1, `PlayMode.LeftAlone`: PvP and the tutorials; on every computer), every CWP patch is removed (`UnpatchSelf`), CWP's objectives come off the bots, and only modules marked
  `KeepWhenDisabled` are patched again: the gate, the settings menu (so CWP can be turned back on) and the content fixes
  (other mods' definitions; in a mode left alone they repair nothing). CWP's orders leave the command menu in a mode left
  alone. `Config.Enabled` stays false until the gate patches again at a later round start, so the Lua-hook
  entry points (chat requests) take no work the unpatched round would never run. Integrations bindings made at load stay
  bound but idle. While gated, `Bindings` and `cwp_compat` say the patches are off. A mid-round off sets `Config.Enabled`
  false at once (SPEC §2.6: the board releases every lease, every rule goes quiet); only the unpatching waits for the next
  round start (recheck 5 dropped recheck 4's hold until the round's end).
- **The round's end** (`App/RoundClose`, 2.25.1), once per round: LuaCs's `roundEnd` (before `EndRound` and before
  `LoadPreviousSave`), and where a round is left without either: single player's Save & Quit and Quit, closing the game,
  and `GameServer.Quit` in mid-round (what a hosting player's Quit does to his server; without the live check, since his
  game kills the process after two seconds). The routes are kept in every case. The trip's line and the use per hour wait
  for vanilla's save (`Logistics/Stock/CampaignSave`, postfix of `SaveUtil.SaveGame`): a round vanilla did not save is not
  recorded.
- **Evacuation** (`Logistics/DivingGear/SuitRun.Evac`): each second, after the suit run's plan, a bot without a suit is
  due when its room's crew-known time to lethal pressure is less than the walk out plus `evacmargin` (or the pressure
  already runs). A due bot's pinned SuitUp offer carries a Life stake (`DivingGear.Board`), every other lease but its own
  needs is released as Preempted 撤離, and the run goes at escape priority. A player's order holds the bot (asked once).
  An episode holds until the bot is out of its room, the room no longer turns deadly, or the slack has stayed above the
  margin plus 10 s for 3 s (A16). The round line counts people.
- **Dry rooms** (`DamageControl/Pressure/PressureDoors`): each second the flooding compartments (rooms that turn deadly
  within `doorhorizon`, joined by open gaps), their boundary doors to dry rooms, the occupants (unprotected and alive,
  awake or not), the doors on someone's way (the suit run's planned route, a lease's cached route) and the D3 doors (a
  player in the compartment, within 300 px, or who used the door in the last 10 s). An empty compartment's other doors
  become Ship-layer board jobs (`WorkKey(Job, door, ErrandSource.PressureDoor)`, stake A15) for a bot outside whose way
  to the button doesn't cross the compartment; not while someone the shutting door would push into the wet side stands in
  the doorway (a player, or a human not on its dry side: vanilla pushes a body to the side its centre is on), and for
  at most 12 s (A19), after which the flood rule may close it; an unprotected life on the wet side, or anyone in a hatch's
  opening (the closer's courtesy rule would wait at the button), is waited for as long as they are there (recheck 4);
  not someone the push can't harm: protected from the pressure, or down on the dry side (recheck 5; the closer presses
  for them too). The `doorhorizon` forecast is the suit run's: with `<SuitRun enabled="false">` only rooms known full and
  under pressure seed a compartment, and evacuation doesn't run (one F3 line at the first flood; recheck 5).
  `AIObjectiveCloseDoor` carries it
  out and stops in the frame anyone comes into the doorway or a player comes near. `DoorControl`'s flood rule leaves every
  held door, every door waiting for someone to leave its doorway (board jobs on) and every door of a compartment someone is
  in (in one of its rooms; a bot outside whose route crosses one door holds only that door) alone, and withdraws a flood job
  there (amendment to §3.9 rule 1, which named held doors only; F3 detail line 「先不關（隔艙規則）」). The fire rule skips and
  withdraws on held doors only, as §3.9 says, so the two rules never hand a door back and forth. A door the crew shut and
  somebody reopened is respected 45 s (a player at the door or a button, or an unknown "set_state" user such as a remote
  panel) or shut again after 5 s (a bot whose path goes through the door: a path it follows, the door's node from two behind
  to one ahead; a finished path, the door as its last node, a door node behind the current one (recheck 5) or the path it
  had at the shut count only once the bot is on the other side of the door). A fire-rule closer is not sent to a door under a pressure close lease (recheck 4).
- **Starved loads** (`DamageControl/Assessment/DamageControl.Starved*`): an important device that is on and below its
  minimum voltage gets one cause, from the grid it is in and a walk of its power wires to the first blocker: no source,
  source down, overload (A18), broken link, relay open, unknown. A cause is said once it has held 2 s, never in a round's
  first 10 s. Diagnosis only.

## State machines, incidents and the frame driver (2.22.4)

- **State kinds.** Every state of a machine spec (`Domain/Machines`, built with `MachineSpec.Builder`) is one of: Timed
  (it leaves by its own timeout), Watched (it may stay, but past its horizon the I2 monitor prints a red 「沒往下走也沒交出」
  line), Held (held by something outside CWP: a player's order, downed, docked, an enemy vessel nearby; D10, no
  timeout), Ground (one per machine: the resting state, no timeout) and Terminal. Every (state, event) pair is an edge or an
  explicit `Ignore` with its reason; preempting events (`Preempts`) bypass dwells. Machine numbers live only in
  `Hysteresis.cs` (CWP101).
- **The catalog and its checker.** `MachineCatalog` lists the specs (twelve; since 2.22.10 with the departure, since 2.23.0 with the station's defence, since 2.27.0 without the crew member and the escort and warden mirrors; diagrams
  generated into [docs/generated/MACHINES.md](generated/MACHINES.md)); the others: the casualty, the enemy vessel, the breach, the
  fire, the ship mode (L0), the lease mirror (L2), since 2.22.5 the recovery
  checklist and the clue, and since 2.22.6 the casualty incident (on the hazard table)
  and the outside rescue run. check-all's `MACHINES specs=12 …
  problems=0` line is the static checker (rules 1-8: reachability, a way out of every non-terminal state, timeouts or
  horizons, one Ground, every pair decided, preempts leave every dwelled state…); `inspect.ps1 machines` prints the
  tables. Transition-time invariants (`Tracked.Check`) are asked on every applied change and print 「[CWP 狀態] 不變式：…」.
- **ShipMode (L0, `<MachineFixes shipmode>`).** One answer for the whole ship: Docked, Cruising, Alert, Combat, Flooding,
  Abandon. `ShipSignalSource.Read` gathers the signals (sub fires only, breaches with no declared reason, the enemy
  vessel, the dead letter, flooding, the recall); `ShipModeRules` steps down only after 5 s of quiet (A20). It answers the
  radio crisis (D7), the after-battle quiet gates and the station's 「船上需要人手」. `IncidentBook.Calm()` keeps its 2.22.3 meaning (enemy vessel and dead letter).
  When its tick has stopped the readers fall back to the old flags.
- **What still holds a bot (2.27.0, `Board/Roster/Roster.Held.cs`).** `Roster.WhyNot` asks a player's order, being unfit and an
  escape reflex now; when one of them begins, the roster notes until when it holds (A21), so a signal that flickers doesn't
  take a bot off its work and give it back every second. Until 2.26.1 this was a state machine of eight states (`BotStates`,
  L3); over 5.8 million questions with signals as they come in play the three times give the same answer in 99.92 %.
- **The lease mirror (L2)** checks every lease state write against its table.
- **Breach and Fire incidents (`<IncidentFixes breach fire>`).** One run per crew-sub hull with a known outer gap, and per
  home hull on fire (`Breach.Feed`, `Fire.Feed`): Detected → Unstaffed or Assigned → Working → Contained → Recovered →
  Closed → Retired. A run nobody is sent to carries its owner's declared reason (`Dispatch.WhyUnstaffed`,
  `FireFighting.WhyUnstaffed`, `Deferred`); a run with no reason past 30 s (fire 15 s) is the red I1 line
  「沒人派也沒說原因」, and I2 leaves runs with a reason alone. The timeout into Unstaffed names the reason (2.26.0,
  `Tracked.TimeoutWhy`, a detail line), and the round's report counts such a run as 「先放著」, not 「沒人管」. The radio line 「[room]破了洞，現在沒人能去補」 speaks as soon
  as nobody is free (Detected too, before the board's solve) and, once really said, replaces the board's 「沒人走得開」;
  the board's line is the fallback where it could not speak. One line per spell with nobody on it. Key lines: begin, →Unstaffed, →Contained (at most 3 a run); the rest is
  Board detail.
- **The frame driver (`<RuntimeFixes framecap slicedms phasebudget patchclock>`; `slicer` retired in 2.22.9, always on).** See "While playing". A phase
  over budget three seconds running is deferred to every 5th second (only phase 7 may be; its every-second core still
  runs). Spread jobs: a pass left half done for more than 0.5 s (the slicer or the driver went off) is dropped and counted
  stale, never finished with old reads. A job only reads the game; its owner applies what it found. One exception (2.26.0):
  the storage's gathering look may choose a kind's main cabinet (`Storage.PlanFor` tags it, as at every put-away), which
  stays when the pass is dropped.
- **Old damage paths.** P0 (2.17.1's base-first order and its `Dispatch.enabled` switch, out of the retire table since 2.22.10, D-10.23) was deleted in 2.22.4 (D1): all three of
  the user's round logs (p1217, p1217b, p1217c) print 94 / 125 / 139 「[CWP 損管] 指派：」 lines, which only the
  `Dispatch.enabled=true` branch prints, and no settings override existed, so P0 never ran. P1 (`<ActuatorFixes damage>` off:
  Dispatch.Rank's raises, A3, A5/A6, the A2 dispatch half) and P2 (`<BoardFixes damageboard>` off: Dispatch gives jobs
  itself) were metered by `OldPathMeter` (「損管舊路徑」, `oldpath=`) until 2.22.8. D2 was met on 2.22.6 (P1 0 s, P2 0,
  executor fallbacks 0) and 2.22.9 deleted P1, P2 and the meter; the shared judgement (P3, `Dispatch.SharedRules`,
  `shared=`) and the A2 seal safety (`sealsafety=`) stay.

## Open water and recovery (2.22.5)

- **Open water (`Combat/Boarding/Boarding.Water*`, `<IncidentFixes waterparty waterrange>`).** Phase 4, after the ship
  mode, once a second: every charge (a player outside, or anyone down outside; `IsCharge`) gets q_raw = Σ threat weights
  within `waterrange` (humans 0.3, monsters 0.3 × min(3, CombatStrength / 100), A34) − 0.3 × armed crew near it (A36);
  q_raw > 0 or a downed charge publishes up to `boardhands` Boarding offers with Vessel 0 (Life layer). The appraisal
  (`WaterAppraise`) walks the way out (an exit, then a straight swim, A30) with the lane, StayInside and risk tests,
  then `<Escort keepaboard>`: since 2.22.9 a budget on the board's solve (A-9.3; A39 before). A grant runs the escort's guard objective
  (a board sortie); the lease ends when the need lapses, the risk passes 1.25 × the cap, or the StayInside window bars
  going out, except a holder already outside dragging his downed charge home (2.22.5 review water-2; StayInside
  exempts that rescue too). The old reinforcement loop answers only a charge neither
  publisher does (`Escort.VesselGap`). A charge nobody can reach is a dead letter with its reason, and `water.nobody` tells a
  player to fall back.
- **Recovery (`Board/Incidents/RecoveryBook*`, `DamageControl/Recovery/Recovery*`, `<IncidentFixes recovery
  recoverydeadline recoverydoors>`).** A Breach, Fire or EnemyVessel run that turns contained (an open state to a
  non-open one, or a relapse that contains again) arms one checklist, merged by key with a live one. Its machine
  (`RecoveryMachine`, Watched Armed): Armed → Running when the incident is settled and the ship quiet
  (`RecoveryQuiet`: Cruising, Alert, Docked) → Complete (5 s) → Retired, or Overdue at `recoverydeadline` → Retired
  600 s later. Time held by a fight is banked, not restarted, and Overdue counts once per list (review recovery-4).
  Items are **gates** (Doors, Survey, Suits, Extinguishers, Reload, Armour) or **reports** (welding fuel, oxygen,
  pumps, wounded, salvage, known breaches, batteries, a manual reactor). Recovery owns no work but the door restore:
  a pending item adds `RecoveryBook.Points` to the existing publishers of its kind (the ammo keeper, the extinguisher
  swap, the upkeep round asked first through `Upkeep.InsertFirst`, the clue surveys, the suit stow deadline). Probes
  are App-wired delegates (`RecoveryBook.Probe`); Done and Waived are sticky except Doors, and a new relapse reopens
  the Done gates (review recovery-3). A survey room the round can never walk (a wet room, no waypoint) is waived
  (`Upkeep.Surveyable`). The door restore is one cached board job per logged door (Rest, Upkeep risk cap) run by
  `AIObjectiveCloseDoor` in open mode; it counts only the bot's own press. The completion line and one merged radio
  line close the list.
- **Survey (`Duties/Investigation/Investigation.Board`, `<IncidentFixes survey cluehorizon>`).** Each clue runs the
  clue machine (Unseen → Offered → Seen, or Expired after `cluehorizon`) and is one board job carried out by
  `AIObjectiveInvestigate`; Rest by default, Ship for a knock or blast by an open breach (A32). The horizon counts from the
  first notice, and a hull without a waypoint is looked into from the nearest one joined to it (`Upkeep.Lookout`, 2.26.2).
- **The wraps (`Board/Execution/CwpRetreat`, `CwpGoHold`).** The four retreat objectives (LeaveFire, LeaveBlast,
  LeaveHazard, AirPocket) derive from `CwpRetreat` and the three go-and-hold ones (StandBy, EscortReach, TestGo) from
  `CwpGoHold`; behaviour-equal by design (no switch), checked with `inspect.ps1 compare` and the check-all grep A4
  (`wraps=7/7`). A go-to's completion handler is each objective's own: a repeating go-to does complete through
  `IsDoneFollowing` (Ref R62). ComeAboard/GoAboard (the life-saving way home) are not wrapped (D-5.11, confirmed in 2.22.10:
  vanilla's return already falls back to another friendly sub's airlock after three failed paths, Ref R139).

## Medical care on the work board (2.22.6)

**How does an emergency continue across tasks in 2.27.1?**

```mermaid
flowchart TD
    T[Main responder assigned] --> B{Needs a loaded bag?}
    B -->|Yes| H[Publish Help while the responder approaches]
    H --> V{Runner, item and recipient still match?}
    V -->|No| R[Reassess delivery]
    V -->|Yes| G[Confirm handover]
    B -->|No| A[Assess airway and other injuries]
    G --> A
    A --> M{Moving to ventilation?}
    M -->|Stalled| A
    M -->|Arrived| S[Check bedside care for this patient]
    M -->|No| S
    S -->|No responder and still urgent| T
```

A Help lease tracks the physical delivery. The NT adapter checks the gas and observes a charged defibrillator's battery before delaying another shock for the same patient. The incident feed, open work and deadline checks also consult active bedside work when a Treat lease ends.

In 2.28, `InjuryLog` asks the treatment adapter about a single effect only when there is no attack and damage is zero.
`Integrations/Neurotrauma` recognizes a strength-one stun on a bot whose open incision was made by the same actor.
If the adapter is absent or cannot confirm the source, the ordinary injury checks still run.

- **The care plan (`Medical/Plan/CarePlan*`, `<CareFixes careplan>`).** The medical read model: one plan per patient with
  a Treat offer, its steps (to air, CPR, stop the bleeding, treat, transfuse, carry, retrieve from outside, surgery), one
  clock and one block reason in a fixed order (Player, Held, Unaware, Missing, Outside, Board, Surgery) with its source
  word. The words are built only in `CarePlan.Explain` (the outside run gives a state and its parameters,
  `OutsideRescue.PlanState`) and only when a plan's inputs change. A plan whose Treat task is gone but has a deferred
  definitive step stays as a follow-up: a CareFollowUp BoardJob in calm, offered while some managed bot's vanilla rescue
  would take the patient (A61). The casualty incident (`Casualty.Feed`, IncidentKind.Casualty on the hazard table) reads
  the plan's reason as its `Deferred`, so I1/I2 and the plan say the same thing. care.nobody tells a waiting conscious
  player short localised words (`care.why.*`).
- **Board-solved care (`<CareFixes rescueboard explicitstakes>`).** Treat, Carry and SeekCare are board-solved: the
  appraisal is `Patients.Appraise` (the 2.22.5 owner rules as appraisal blocks, the rescue gate cached for a second, A52),
  the stake is `CareStakes` (S = 1 per life, q and the clock from triage, skill as expected retries, A41-A43). The Treat
  back-off sits on its own FailMemory sub-key and the life floor sets it aside when the last solve found no other bot
  (A59). Buddy aid, the ward round, Teamwork's medic resupply, the blood bank's draws, blood typing, the outside rescue
  run, the follow-up and the crisis craft are `BoardJobs`; their old picks were deleted in 2.22.9 with `rescueboard`;
  with the Job kind off they are vanilla's. 2.27.0, one verdict per bot and patient: `Patients.Verdict` is what the appraisal,
  the holder's second look and the log (`Incidents.Crew`) ask; `Patients.CanReach` holds vanilla's own test of the way, which the
  board didn't ask (a patient out in the water is an advisory task, `BeyondReach`: the outside rescue's); the floor
  for care that takes no vitality (`FirstAidRules.Goes`) is the lease holder's too; a holder who can do nothing there any more is
  released at once. `MedicDuty.HasFreeMedicFor` and "one helper per patient" stay: they are the brake for a patient nobody holds.
  The medical back-offs (the rescue gate's pause, the failed fetch,
  the Treat back-off) are `FailMemory` entries on sub-keys 1-3 of the patient's Treat key, so the lease core never holds
  them.
- **The rescue run (`Medical/OutsideRescue`, `RescueRunMachine`, `<CareFixes outsideretry coverwait>`; off by default in 2.22.6, a trial; on by default from 2.22.7).** Waiting (cover,
  Watched `coverwait`) → Going → Retry (another exit, at most two, never a failed one) → Bringing → Done, or GaveUp,
  which always speaks its reason. Waiting and Going share one hostile test (Waiting never under 11 m, the 8 m abort gap and a band, also for a patient bleeding out; Going at 8 m; and also the
  place where a Threat let the last rescuer go, while a hostile stays there; such a hold is not the water party's to cover,
  A62); the wait is counted across returns; a give-up
  for want of cover is said once per wait (A62). One hold rule decides every state and the grant (`OutsideRescue.Hold`). The water party's cover is passed to the objective, which then does not
  abort at 8 m.
- **D4: crafting in a crisis (`MedicalCrafting.Crisis*`, `<CareFixes craftincrisis>`).** Only the item that blocks a Life
  step (the plan's missing remedies, limited to its life afflictions), one batch, a free hand not on a Life/Ship lease,
  a post or damage control, never a player-touched fabricator; the started batch is remembered so its take-out (by a
  carer) is offered until collected (A60).
- **The evacuation keeps its casualty (`SuitRun.EvacCarry`, `<CareFixes evaccarry>`).** Drag speed from vanilla's drag
  clamp (A48); a carry is kept only for a downed patient on a path out of the room before the room's clock.
- **The patch diet and the merge rule (`Medical/Patches`, module 「醫療補丁」).** One CWP patch per vanilla method:
  `RescuePatches` holds AIObjectiveRescue's six, `TreatPatches` Item.ApplyTreatment's two. Each old body is called in
  its old order (HarmonyX runs every prefix and ANDs a bool prefix into runOriginal, Ref R71) and only while its old
  module is on: `RescuePatches.OwnerOn` asks `!Modules.Gated` for an owner that has no patches of its own (since the
  merge `Modules.Patched` answers false for those; the Foundation fix is left for 2.22.10) and `Modules.Patched`
  otherwise. 醫藥 (c) flags a foreign patch inside a merged priority span. One failing merged registration turns off
  every old body on that method together; the binding report counts 8 records under 「醫療補丁」. The
  GetSuitableTreatments memo (`MemoSuitable`, A51) remembers CWP's rules on a rescuer's list for a game second; vanilla's
  body always runs.
- **Readers.** `MedicalKnowledge.ConceptSet` adds the adapters' affliction aliases to a literal set (the cardiac-arrest
  test only, so far); declared hazard emitters are classified when the effect scan misses them; the blood-type guards
  ask `MedicalKnowledge.HasBloodTypes` (`NtBridge.Present || Capabilities.Has(BloodTypes)`).
- **Calls from lower to upper layers:** none new (the Board names no feature; the medical publishers are wired in
  `App/BoardKinds.MedicalJobs`).

## Logistics wave 2 (2.22.7)

- **The stock ledger (`Logistics/Stock`, `<StockFixes ledger>`).** One target table for the voyage, at sea and in port.
  `StockLedger.Count` (every 5 s, through `StockTargets.CountRows`, `ItemScan`) builds one row per stock (`StockId`:
  kind, scope, variant): have, want (D5 base; in port topped up by the rate × the trip, A-7.2), reorder point, missing,
  lives per unit (A-7.13). One writer per stock (`ShipLedger.Want/TryWant`; the welding fuel level is the ledger's while it
  is on). `Respond` decides each row's first possible remedy in the row's order (Move, Refill, Recycle, DeconBin, SalePile,
  Craft, Salvage, Advise, Announce; `StockRules.Remedies`) and builds one `Need` per gap that the remedy's owner reads
  (`StockLedger.Needs(remedy)`: Empties for Refill/Recycle, Storage for SalePile, salvage for its value through
  `StockLedger.SpendGapLives`). The ledger's own moves and crafts at sea are board jobs (calm only, Rest layer).
  Readers: Recovery, Readiness, Harbor and HazardMap's welding reserve read the ledger's want; the purchase list
  (`PurchaseList`) lists the Advise rows of buyable kinds once per stay at a store; `ConsumptionFile`/`TripLedger` keep the
  D8 history on the host (an unreadable file is never overwritten; writes go through a temporary file).
- **One executor (`Board/Execution/Executor.Trips`).** The trip table that was `Managed`; with `<BoardFixes jobswave2>`
  (read at round start) a trip that would drop a live CWP objective of another job that ranks at least as high is refused
  (`TripGuard`), every caller checks `Trips.Add`, `ChoreBoard.Bound` and `Actuator.Begin` never start a refused objective,
  and an actuator stop ends a trip Preempted (no TaskFailed). Counted per round: refusals, silent replacements (must be
  0), placing failures.
- **BoardJobs wave 2.** Storage moves (8), floor sweep (35), tidy (36, pinned), empties (27), upkeep round/overhaul
  (14/15; the restock's 13 is the harbor's Spares jobs since 2.27.0), carry-back (12), fabricator clearing (7), lending (37), refuel, recharge (pinned), extinguishers, turret
  ammo, the ammo keeper, sidearm (pinned), quartermaster, combat gear (29, pinned) and husk cure publish board jobs (at
  most `Weights.MaxLivePerSource` per source and `Wave2MaxLive` in all; a job no bot takes for 30 s rests 60 s). With `jobswave2` off the old picks run through
  `BoardJobs.Legacy` (an un-leased actuator run) and, for the jobs that held an errand claim in 2.22.6, the same claim
  again (`BoardJobs.LegacyClaim`, wired to `RosterSweep.Claim`).
- **Salvage sites (`Logistics/Salvage`, `<IncidentFixes salvagewrecks>`).** `SalvageSites` keeps the wrecks and ruins the
  crew has stood in and whether each may be salvaged now (dead core, no guardian, 30 s without a hostile, our sub still or
  docked; a predicate with hysteresis, not a machine, D-7.14). `WreckSalvage.Bundles/Sites` publish one bundle per job;
  the executor is a StockMove for a dry single item, else `Haul.ForSalvage` (suits up, carries a heavy suit in hands,
  stows at home, turns home on a low tank). `WreckSalvage.Aftercare` counts and puts down what a stopped carrier held.
- **Home facts.** `HomeFacts` holds the Home & Harbor machine types and pest tag that its adapter declares
  (`Integrations/HomeAndHarbor`; they stay when its switch is off, as the catalog and the station's needs do; only the nests and the dirt go); the home code asks it and names nothing of the mod (R26 = 0).

### Tidying after the round of 12-23 (2.26.0)

- **The game's own tidying keeps our rules** (`FloorSweep.Vanilla.cs`, `<FloorSweep vanillawaits>`). `AIObjectiveCleanupItems`, and what
  an idle bot picks up in its room, pause while `ShipGate.Chores` is shut (a fight, boarders, damage control) and leave alone what has
  lain there for less than `settle`, what a player had in hand since then, and what another bot or the sweep's run is putting away. Asked
  in vanilla's target filter, and every 2 s of the attempts under way, because the loop keeps a target it knows (R166). An order to
  clean up, and what a player marked for the deconstructor, go by none of it.
- **The mission's cargo is nobody's material** (`HomeScope.NotOurs`: vanilla's `Illegitimate`, or its tag, because an outpost of our own team
  makes the game call nothing illegitimate). Whoever takes or counts stock asks it, since 2.27.0 also for medicine, blood, cures, fuel rods, weapons, extinguishers,
  tanks and (`HomeScope.Foreign`, the cargo alone) the floor sweep. It says the same of what lies in a cabinet the players keep (`TakeGate.IsKept`): nobody
  takes it, so it is no stock either, and more is made or bought. What is put somewhere asks `HomeScope.MayStore`, which refuses such a cabinet.
- **A garment kept for a crewmate stays where it is** (`Outfit.Claimed`): gathering, the floor sweep and vanilla's tidying leave alone
  what somebody is about to put on, and a profile's `<Wear>` fetch leaves it too (2.26.2). A fighter hands nothing over that costs it more
  than twice the margin, nor what protects it better than what it gets (`Outfit.Yield.cs`).
- **What a player does with a bot's gear stands for a while** (2.26.2, `Armory.LeftBe`): while he holds it or has its things open, and for
  `<HomeFixes playerhold>` after he put a gun, rounds or something to wear on it or took it off, nobody fetches, swaps, hands over or puts back
  anything for it: the armory, the sidearm (also what a crewmate brings), the escort's kit but for its air, the change back after a fight, the swaps,
  tidying. A trip under way is called off, no failure. With enemies inside only the hold counts.
- **Two bots swap what they wear** (2.26.2, `Outfit.Exchange.cs`), bags with their contents. `Outfit.TryYield` picks the pair: a fighter
  the thing protects better first, then the crewmate who gains most; the giver may lose no more than `Unfair` allows. `PackPlan` (Domain)
  finds a place for every stack of both before anything comes off; then all of it changes places at once, or all of it goes back. What
  the crewmate wears doesn't do for the giver: the way by a cabinet stays, only from a cabinet that takes the old one.
- **A player's gift comes off when there is a need** (2.26.2, `Outfit.Gifts.cs`): the everyday swaps change it for something clearly better
  (twice the usual gain), or hand it to a crewmate, once `playerhold` has passed since the player last changed its gear, and the bot tells the giver why. The same kind given to the same bot again is
  an order (`Tidy.IsOrdered`, saved on the item): it stays on. Combat gear and the `<Wear>` list still leave every gift on.
- **Our own station is where the crew is supplied from** (2.26.2, `<HomeFixes stationgear>`). `HomeScope.Supply.cs` says when, once a
  second: joined, calm, no alarm there, nobody needed aboard, no recall; a bot aboard only while the sub can spare it.
  `Loadout.StationGives` says what: nothing a resident, a machine or a player has (cabinets a player set included), no diving gear, and
  only above what the station keeps (`StockTargets.StationSpares`); clothes, bags and better tools without a reserve, because the old one
  stays there instead. Restocking, upgrades and the everyday swaps ask it through `Loadout.IsRestockSource` and `MayFetch`; ingredients
  never do. A trip for it carries `TripInfo.FromStation`: what it takes is recorded as the sub's and what it leaves as the station's, so
  the carry-back undoes nothing. The trip ends when the station stops supplying (`Executor.Trips.Applies`). Nothing of the sub's goes to
  the station this way.
- **Room is a slot for ordinary things** (`Storage.Slots.cs`, `Storage.Capacity.cs`). What a slot takes says it: vanilla names the size
  tags (`smallitem`, `mediumitem`) or nothing; a slot for bags, a pallet, a rack for shells, weapons or suits names what it is for.
  The zones' room and the main cabinets' free slots count the ordinary ones only, a mission's cargo with its slot not at all, and a
  cabinet counts when any bot of ours opens it. "Sell or scrap?" is asked in port only.
- **A box of ammunition stays in the fabricator until it has a place** (`AmmoStock.CollectMade`); a loader that needs one takes it from
  there (`Fetchable`), and no more of its kind is made while it waits. When a job wants the machine meanwhile, the fabricators' own
  clearing takes it out. A `StockMove` without a target that finds no place has failed.
- **What finds no room in its own zone goes where its users can open it** (`Storage.MostOpen`, under `<StockFixes armorykey>`): between
  two such cabinets of the same rank, the one at least half of them can open. For medicine and medical devices that is who treats.
- **A small craft keeps its own set** (2.26.2, `Storage.Craft.cs`, `<StockFixes craftset>`): a sled (a movable container with a
  `Propulsion` part) that takes suits, or a crew sub docked to the main one. In the storage plan's order its places for suits come
  first once the boat has its own target without them, and last otherwise. Nothing but loot is gathered out of it, no main cabinet is
  chosen aboard, and a craft that hangs on the station alone is left out of the map.
- **A place somebody is bringing something to is spoken for** (`Storage.Arriving.cs`). What is on its way is read from the bots' live
  carries every 0.5 s, vanilla's tidying included (its attempt carries through a `MoveItem`), and again as soon as a trip was added
  (`Executor.Trips.Added`): after a boarding all bots choose a cabinet for their rifle at once. `HomeFor` leaves a cabinet out when its empty slots are no more than the arrivals that need one; with nothing but such
  cabinets the thing waits 15 s ("空位都有人要放了"), and the shared "nowhere" memory never keeps it. A cabinet chosen a while ago is asked
  again before the trip, and a carry whose place is gone stops with the thing in hand, before vanilla drops it (`LostPlace`). A suit that
  is put on keeps its locker for ten minutes (`KeepSlot`).
- **Suits that lie about are aboard** (`StockLedger.LooseOnes`). For a stock that lasts, loose units aren't missing: no move, no purchase
  advice, and the line says "10＋散落 6/12". `Have` stays what is stocked, for the surplus. More suits than places is written once a round
  (`Storage.PlacesFor`).
- **How a carry ended is said as it was.** Somebody else has the thing: `EndCause.Taken`, no failure of the holder's
  (`Actuator.Watch.cs`). It lies in a container: no placing failure (`Executor.Trips.InPlace`). Vanilla gave it up: at which step, how far
  from what. A cabinet is left out for that bot for ten minutes when there was no way to it or the bot really walked with the thing,
  else for 45 s (`Storage.LeaveOut`).

## One owner per device (2.22.8)

The fire team, the doors, the reactor, the starved loads and the breaches each got one owner granted by the work board;
the 2.22.7 paths stay behind their switches (`<BoardFixes fireboard doorboard reactorowner weldboard helpboard>`,
`<ShipFixes powerfeed>`; kept to 2.23 under D-10.1, see 2.22.9 and 2.22.10). The 12-18 items (combat assistance, medication order,
the station watch, dock hull keys) are switch-gated fixes in their own features.

Who decides what a door does, and who may write it?

```mermaid
flowchart LR
  P[Flood, fire, pressure, restore, patrol, rescue, battle] -->|DoorIntents.Want| A[DoorIntents: one winner per door]
  A -->|one DoorJob offer| B[Work board]
  B -->|grant| X[AIObjectiveDoor]
  X -->|DoorGate.Press Job| G[DoorGate: the only writer]
  BD[BattleDoors] -->|DoorGate.Set Battle| G
  G --> D[Door]
  D -->|SetState postfix| T[DoorTouch: the real source]
  T -->|player touch 10 s / 45 s| G
```

- **FireTeam (`DamageControl/Fire`, D-8.1–D-8.3, D-8.26).** `FireFighting.Publish` offers up to 3 keys per burning home
  room (capped by the working extinguishers), stake A-8.1 times the hand share A-8.3. `Appraise` asks FireSafety, the
  fetch seconds and the walk; `AIObjectiveFireTeam` is vanilla's extinguish objective without the far-fire abandon (V1),
  stalls by A-8.2, and marks an abandon for an enemy or a removed target so it is not recorded as "no extinguisher". Foam
  is not a fire method (D-8.34): vanilla's foam grenade puts out no fire.
- **DoorJob (`DamageControl/Doors`, `Navigation/Doorways`, D-8.4–D-8.7, D-8.28).** Every door rule states an intent;
  `DoorIntents` picks one winner per door (Life over Ship over Rest, then lives, a tie closes) and offers one DoorJob;
  `DoorGate` is the only door writer (CWP120) and refuses a Job press against the winner or a player's recent move;
  `DoorTouch` traces who really moved a door (A-8.4) and marks an incident opening only for a traversal, never for a battle
  or restore write. The patrol leaves its own closer out of "still wanted". `Doorways.OpenableFrom` (wired as
  `HullChart.DoorSide`) makes the chart one-way where a closed door's buttons are only on one side.
- **The reactor's single owner (`DamageControl/Reactor`, D-8.8–D-8.10, D-8.27, D-8.31, D-8.36, D-8.39).** One Fuel-kind
  key per watched reactor; `ReactorRules.Wanted` picks Cool, PowerUp, Swap (before PowerUp when the reactor has no fuel
  left), Auto (only for a running, manual, not circuit-driven reactor) or Ward, with a 10 s dwell. The owner runs
  `AIObjectiveReactorOwner` (`Override = false`); a room unsafe only for its fire does not zero it when FireSafety lets a
  hand run the controls. `ReactorOwner.MayOperate` zeroes another bot's autonomous operate only while the owner claims the
  controls; a bot ordered onto the reactor makes the owner withdraw. Swap keeps vanilla's rod job (D-8.32; the fold waits for 2.22.10).
- **PowerFeed (`DamageControl/Assessment/PowerFeed*`, `Dispatch.PowerFeed`, D-8.11–D-8.14, D-8.25, D-8.35).** Per starved
  load (2.22.3's diagnosis, so it needs `starvedwhy`): a broken link gets a repair BoardJob `(Job, blocker, 41)`, an open
  relay is only asked about, a stopped reactor goes to its owner and a stopped fuel generator to refuelling, an overload
  to the owner only for a manual reactor; batteries under the ledger's target are charged within the reactor headroom
  (A-8.8). The pumps' 0/s reason is reported (PumpWhy).
- **Seal per gap (`DamageControl/Dispatch/Dispatch.Seal`, `Repairs/WeldReach.Board`, D-8.15, D-8.16).** Every open breach
  is a Seal offer; the board picks the fastest method per bot (inside weld, outside weld, foam), a dry welder ends with
  WeldDry (A-8.10). A trip the board takes back is not an outside-weld failure.
  2.27.0, two holes in it closed. *Foam:* without a verdict `BoardMethod` compares a grenade (`FoamGrenades.Method`: a crisis,
  `minbreaches` within `radius`, one on its way at a time) with welding every breach in its range one by one; the errand that
  used to look at clusters is gone. *Outside in calm:* `Dispatch.SealsOnBoard` is `BoardDecides` without the alarm. A verdict
  keeps every welder away, so `PublishHeld` offers each such breach by itself, one hand, with the breach's clock, whatever
  hands `SealGuard` gave its room (it gives none), alarm or not. In calm one without a way now (it waits for its water, the ship
  is under way, a hostile is near) isn't offered until `Review` finds a way, and one nobody can take is a quiet dead letter
  (`Dispatch.QuietLetter`): neither is a crisis. A trip broken off for something that passes (`Interrupted`) doesn't mark the
  breach as tried (the third does), and a grenade a bot couldn't get at doesn't keep him off the weld. `Dispatch.Unfinished` offers a trip on until the welder is home: the breach is closed by then, and an
  offer nobody republishes ends its lease after 6 s. The arrival watchdog leaves a trip alone (`Actuation.GoesOut`).
- **Help jobs and claims (D-8.17, D-8.18).** Teamwork's take-over, hand-over, clear-path and battery asks and the escort
  reinforcement sorties are board jobs under `helpboard`. ClaimBook stays for the kept switches until 2.23 decides them (D-10.1; P2 is gone);
  the 認領 group counts a claim where a board path is on.
- **Single writer (CWP120, I7).** The rule's table (`tools/inspect/Analyzers/CWP120.cs`) names the files that may write doors,
  the reactor and the helm; it fails a write point outside the writer's files, and a relay's `IsOn` has no writer at all.
- **Stock ledger at sea.** I6 reads `StockLedger.UncoveredAtSea`; Announce rows become quiet board dead letters through
  `WorkBoard.QuietPosts` (keyed `restock:<stock>/-1`, area 庫存).
- **Dock hull keys (8S-3).** `HullChart.KeyOf`/`HullOfKey` give a docking passage's
  freed-ID hulls keys of their own (Ref R124).
- **Combat assistance and medication order (K5, K6).** Each item is a switch-gated change in its feature (see CHANGELOG
  2.22.8); the counts are on the 戰鬥協助, 給藥 and 哨站 round lines, the checks in `cwp_board check` (TESTING 2.22.8).

## Off means vanilla (2.22.9)

D1: the 2.20.7 paths are gone. P1/P2, `cwp_board legacy`, `Roster.Verdicts`, the helm's own pick and the surgeon's own
pick were deleted; the 97 evidenced fix switches (and `<Board claims>`) were retired to constant-on and then deleted at
settle (`Fixes.Retired.cs` keeps their rows for old settings files). 53 restore switches without round evidence were
kept; 2.22.10 made 5 of them Features (D-10.2) and keeps the other 48 to 2.23 (D-10.1: no owner round on 2.22.8/2.22.9;
`Fixes.KeptRestore`, the tab 進階（暫留，2.23 決定）).

- **Isolation (`Board/Runtime/WorkBoard.Isolation`).** `strikes` exceptions, or executor misses (`Actuator.Miss`), in a row end
  the kind's leases and keep it off for the round; one red `board.isolated` line; RESULT `board_vanilla`. Self-check 舊路徑.
- **The kept switches (removal-1, 2.22.9 review).** A kept switch true with its board kind not on publishes nothing and
  runs no CWP pick (`BoardJobs.OldPicks => !Wave2Switch`, `Teamwork.HelpToVanilla`, `FireFighting.RefreshToVanilla`,
  `DoorIntents.SwitchOn`, `WeldReach.BoardSwitch`); its old pick runs only when its own switch is false (R36 tag
  `// R36 kept <key> 2.22.10`).
- **Budget (`Board/Runtime/WorkBoard.Budget`).** After the solve a greedy trim keeps the grants of one budget group within its cap
  by value (`KindSpec.Budget`; Boarding's water places and the crew sorties through `BoardJobs.JobBudget`): keepaboard.
- **Surgery (`Medical/Surgery/SurgeryJobs`).** The surgeon and the closer are Job offers (ErrandSource 42/43); the
  operate grant may drop a reactor tether in the same grant (said). With the Job kind off, an incision a bot left open
  still gets the radio call once a minute and one F3 line (`SurgeryJobs.OffBoard`).
- **Suit hold (`Logistics/DivingGear/DivingGear.CarryHold`).** A bot dragging a casualty out keeps dragging while
  SuitRun says the carry is in time and its tank outlasts it; the trip is added the moment that stops.
- **Retired settings (`SectionReader.RetireQuiet`/`RetiredNote`, `UserSettingsFile.DropRetired`).** Noted once per start
  in the host's language, switched-off keys first; `cwp_config get/set` answer "retired"; the next write drops them after a
  per-version backup.

Approximations (each also in the CHANGELOG):
  - A-9.1 to A-9.5 are rows of [the A-list](#the-approximations-a-list).

## Consolidation (2.22.10)

The last 2.22 release adds one behaviour (the departure recall) and makes the rules the 2.22 line grew into checks that can
fail. What a package could not finish is in ROADMAP 2.23 with its reason. The owner played no round on 2.22.8 or 2.22.9,
so none of the 53 kept restore switches was retired (D-10.1): five became Features (stationadvice, endtags, widthfold,
stationpatient, armoryammo; D-10.2), and 48 stay to 2.23 with their reasons in `Fixes.KeptRows`, on the settings tab
進階（暫留，2.23 決定）. Their false branch still runs the 2.22.8 behaviour.

### The layers as built

| Layer | Folders | May reference | Checked by |
| --- | --- | --- | --- |
| 1 Domain | `Domain` | nothing of the game; no clock, chance or mutable static | `inspect structure`, lint R13 |
| 2 Foundation | `Foundation` | Domain | `inspect structure` |
| 3 Crew | `Crew` | Foundation, Domain | `inspect structure` |
| 4 Board | `Board` | Crew and below; never a feature type (`ShipGate` and `WhyId` are Domain enums, the recall is an `ErrandSource` value) | `inspect structure`, lint |
| 5 Ship systems | `DamageControl`, `Medical`, `Combat`, `Logistics`, `Navigation`, `Escort`, `Teamwork`, `Work`, `Hauling`, `Exploration`, `Duties`, `Integrations` | each other and below; another mod only through `Integrations/` | `inspect structure`, lint R26, R37 |
| 6 App, Dev | `App`, `Dev` | everything; `App/Wiring.cs` fills the delegates a lower layer declares | `inspect structure` |

### The invariants and their checks

Each invariant has a check that can fail (Constitution Art. 15). Static checks run in the pre-commit hook when the staged
files select them; the runtime self-checks print only on failure (`cwp_board check`, and by itself at the round's end).

| # | Invariant | Static check | Self-check |
| --- | --- | --- | --- |
| V1 | The board is the only broker | lint R23, R38 (`.AddObjective(` outside `Board/Execution/` only with `// V1 reflex:`, `order:` or `grant:`); INSPECT CWP121 (every work kind has a `KindSpec`) | 不變式 (a) |
| V1b | Every module timer of the form R20 matches (a bare `if (now < next) return;` or `if (now - last < gap) return;`) goes through `Cadence`; timers in a compound condition or a `now >= next` block are not covered yet (2.23) | lint R20 (`Cadence.Due`/`DueNow`, or `// R20 instance:`/`hold:`) | 計時器 (a), (b) |
| V2 | Every life weighs 1; Life > Ship > Rest | CWP102 | 不變式 (b) |
| V3 | Never a second casualty | INSPECT CWP122 (every `KindSpec` sets a risk or says why not) | 不變式 (c) |
| V4 | Players first: counted, never assigned; their orders win | the lease guard; CWP120 | 不變式 (d), 出港 (b) |
| V5 | One writer per device | INSPECT CWP120 (below) | 門, 反應爐, 電力 |
| V6 | Other mods only through adapters | lint R26, R37 (`NtBridge.Present` outside `Integrations/`); R46 (only `Mods` asks which are enabled); DOCGEN (a mod that gives something has a switch, every one a REFERENCES row) | — |
| V7 | One crisis source; one event, one speaker | lint R39 (no `Calm`/`Quiet`/`Crisis` member outside `Board/Ship/` and `Domain/Ship/`) | 台詞 |
| V8 | Every setting in the schema, labelled three times; retired keys only in the retire table | SETTINGS, DOCGEN (every `<Section attr>` a hand doc names exists or is retired), XML | 設定 |
| V9 | Nothing in the save; host files only under `ModConfigs/CrewWorkPriorities/` | INSPECT CWP123 (below) | — |
| V10 | No silent item removal | lint R25 | — |
| V11 | Every approximation marked and listed | DOCGEN (the [A-list](#the-approximations-a-list) against the `APPROX` ids) | — |
| V12 | Every timed state has an exit; dwell below timeout | MACHINES, CWP101 | 狀態機 |
| V13 | A faulted stage hands its work to vanilla | lint R31, R36 | 舊路徑 |
| V14 | Domain pure; Board names no feature | `inspect structure`, lint R13 | — |

The texts and the docs have checks of their own: TEXTS (the languages have the same keys, a translation's
placeholders are the default text's, every line id is used or listed in `tools/texts-families.txt`), HISTORY (moved
changelog sections are the tag's text), STEAM (the Workshop texts' lengths) and DOCGEN (the generated docs are what the
code makes). [tools/README](../tools/README.md) has the selection table.

### Host files (V9)

CWP writes nothing into the save. Every file it writes is under `ModConfigs/CrewWorkPriorities/` on the host, and every
path is built by `HostFiles.Path` (`Foundation/Safety/HostFiles.cs`). INSPECT CWP123 allows file-writing calls only in
these files (outside `Dev/`): `App/CrewWorkPrioritiesPlugin.cs`, `App/Reports/Reports.Catalog.cs`,
`Board/Journal/BoardConsole.Dump.cs`, `Board/Runtime/WorkBoard.Record.cs`, `Foundation/Configuration/ConfigConsole.cs`,
`SettingsService.cs`, `UserSettingsFile.cs`, `Foundation/Diagnostics/Log.cs`, `RollingFile.cs`, `Foundation/Safety/ModList.cs`,
`SaveGuard.cs`, `Logistics/Stock/ConsumptionFile.cs`, `TripLedger.cs`, `Medical/Derivation/Derivation.Report.cs`,
`Medical/Knowledge/BloodTypes.cs` and `MedicalKnowledge.Report.cs`. What they write: `settings.xml` and its per-version
backups, `logs/cwp_*.log` (a multiplayer client: `client_*.log`), `logs/console_*.log` and `console_seen.txt` (2.27.0, `quietf3`), `routes.xml`, `consumption.xml` and `trips.jsonl` (D8), the reports (`catalog.txt`, `medical.txt`,
`meditems.txt`, the board dump and records), the mod-list snapshot and the save guard's backup. `HostFiles.MayWrite`
(2.25.1): what CWP learns by itself is not written from an editor, its test or a tutorial.

### Single writers (V5)

One owner writes each device the crew operates; INSPECT CWP120 fails a write point outside the owner's files.

| Device | The one writer | Note |
| --- | --- | --- |
| Doors | `Navigation/Doorways/DoorGate` | every door rule states an intent; `DoorIntents` picks the winner; a door a player moved is left alone |
| Reactor | `DamageControl/Reactor/ReactorOwner` (and the swap job, the take-over clear) | non-owners are zeroed only while the owner holds the controls |
| Batteries | none in CWP | vanilla's operate objective sets the recharge speed; PowerFeed only offers the job |
| Relays | none | PowerFeed only asks about an open relay |
| Helm | `Navigation/Helm/` (`HelmWatch`, the autopilot hold) | 2.22.10: the autopilot, position-to-maintain and destination writes (`AutoPilot`, `MaintainPos`, `PosToMaintain`, `LevelStartSelected`/`LevelEndSelected`, `SetDestination…`, `SetMaintainPosition`, `DockingModeEnabled`, `TargetVelocity`, `SteeringInput`) are CWP120 write points (Ref R144); a player at the helm always wins |
| Pumps | none in CWP | vanilla's `AIObjectivePumpWater` sets `FlowPercentage` and `IsOn`; CWP only offers the job and reports the 0/s reason (PumpWhy); CWP120 fails any CWP write (Ref R145) |

### Deliberate differences

Where two parts look alike but answer different questions, they stay two, written here (SPEC-2.22.10 §3.6):

- **Executors.** `Executor` binds a lease and adjusts priorities, `Executor.Trips` runs trip jobs, `Actuator` starts and
  watches the actuated kinds' vanilla objectives. Merging them touches the priority registry, which is 2.23.
- **Settings descriptions.** The `priorities.xml` notes are the long in-game documentation (Traditional Chinese);
  `Texts/Settings/*` holds the short labels in three languages. `docs/generated/SETTINGS.md` is generated from both.
- **Path models.** `PathCache` (vanilla's path finder) is the primary answer, `HullChart` the cold fallback (A10),
  `HullGraph` the pure graph, and `SuitRun.Routes` answers a different question (a room's time to leave).
- **Post-incident work.** `PostBattle` raises publishers after an enemy-vessel fight; the recovery checklist tracks a list
  of items. They stay two unless a package merged them behaviour-equal (the CHANGELOG says which); 2.22.10 did not merge
  them (ROADMAP 2.23).
- **Stock targets (2.22.10 review spec-11).** `StockTargets` (the ledger), Readiness's minimums, recovery's "back to target"
  amounts and `Weights.ReserveThreshold` still hold their own numbers. One source changes what each restocks, a behaviour
  change with no round evidence yet, so it waits for 2.23 (ROADMAP 2.23, decisionLog G26).
- **Free tests (spec-9).** `MedicDuty.FreeFor` (the caregiver's "is there a free medic") and `TablePrep.Idle` (who preps
  the table) keep their own tests: both run outside a solve, on bots the board has not appraised, and the board's
  `Roster.Free` needs a `FreeNeed` and a site they do not have. Converting them is 2.23.
- **Why nobody does it (spec-10).** `RescueGate.Missing` (what a rescue lacks) feeds the round line's 缺藥原因 and the
  medical stock; the dead letter's detail comes from the feed's reason id. `[CWP 時鐘沒人扛]` still prints from the clock
  watch (`Outcomes.Clocks`), not from the dead letter. Merging them changes which line names a missing item; 2.23.

### The state machines

`Domain/Machines` holds twelve specs (`MachineCatalog.All`), the departure machine new in 2.22.10, the station's defence in 2.23.0. Their diagrams, with
every state's kind, timeout, dwell and holder and every edge, are generated from the code into
[docs/generated/MACHINES.md](generated/MACHINES.md); this page no longer draws them by hand. The departure machine: Idle
(Ground) → Checking (the safety check, 15 s) → Ready (Held while a player holds the helm) or Recalling (pinned board jobs,
`ErrandSource.Recall`, one per crew bot outside; horizon `<Departure recallwait>`) → Missing (says once who is not back and
why, A-10.4; Held by the player at the helm since the 2.22.10 review, so the recall jobs keep going) → Idle when nobody has
held the helm for 15 s or the sub undocks, Ready when everyone is aboard. The helm dwell counts from the docking; an
undock with crew outside names them once, also from Idle. A bot under a player's order is named, never recalled.
`<Departure recall="false">` is vanilla: no recall and no missing line; with the board's job kind off or isolated the
machine stays Idle and says so once (decisionLog G25).

## The medic and one supply rule (2.22.10.2)

A hotfix the owner asked to carry new behaviour (decisionLog G44, Constitution Art. 11 deviation), each behind its own
Feature switch (off = 2.22.10.1). Fixes of existing behaviour replaced the old code (Art. 14).

- **One supply rule.** `Domain/Supply/SupplyRules` is the pure rule (may this copy be taken for this ask, else the one
  reason: `SupplyMiss`, append only; 2.22.10.2 review added `NoneAboard`, "船上沒有"). `Logistics/Supply/SupplySource` is
  the only place that gathers an item's facts (lock, access, ban, hands, machine output, harm, claim, dock side, ownership,
  reserve) and answers `Judge`, `Pick`, `Count`, `Has`, `Explain`, `Fetch` and `Claim`. The judged item is the fetched item:
  `Pick` names one copy and `Fetch` fetches that very copy. Lint R40 (ratchet): outside `Logistics/Supply`, code that walks
  the item list and decides locks or ownership itself may only become rarer. In an emergency (an ask with `Life`) both sides
  of the dock count with `<CareFixes bringacross>`.
- **Asks.** Every ask names who takes the item (its access counts), who uses it, for whom and where. An ask with no taker is
  a delivery (judged by ownership only). Since the review an operating table's prep asks for its hand, chosen first
  (`SupplyAsk.Table`: the table's place in peace, a rescue draw while a life waits).
- **Claims.** An errand claims the copy it walks to (`SupplySource.Claim`, 90 s at most, gone once in someone's hands). Since
  the review the surgeon's fetch claims its pick under `SurgeryJobs.OperateKey`, so no CPR runner, resupply or table prep
  takes it; a fetch whose only refusal is another errand's claim waits for it (within the fetch's limit) instead of
  stopping the operation.
- **The medic operates, assistants fetch.** `Teamwork.MayRun`/`RunWait` charge a caregiver's errand to the patient waiting
  for it (A-10.13, A-10.14); hand-overs set an item down in a cabinet of the recipient's room or at their feet; the floor
  sweep and cleanup leave what a live operation keeps (`Surgery.Keeps`).
- **Neurotrauma's data is the source** (`Integrations/Neurotrauma/NtBridge`: kit tools, the surgerytool tag, skill hints).
- **Outpost clinic** (`Medical/Clinic/OutpostClinic`): reads vanilla's `MedicalClinic` (healable, price, the player's queue)
  and only advises; bots never spend money.

Approximations: A-10.12 to A-10.14 are rows of [the A-list](#the-approximations-a-list).

## The household list and the station's power (2.23.0)

Two Feature switches on `<HomeFixes>` (off = vanilla, nothing of it runs): `household` and `powersense`. Both only read and
say; nothing is bought, wired, switched or moved.

**Where do the household rows and the power verdict come from, and who reads them?**

```mermaid
flowchart LR
    G["Vanilla's grids<br/>Powered.Grids, each device's draw"] --> R["StationPower.Read<br/>systems, sources, loads, charging"]
    R --> V["StationPower.Links, Solve, PowerNet<br/>what relays and batteries bring where"]
    V --> B["Domain/Home/PowerBook<br/>Through, Judge, Cheapest (pure)"]
    C["DLC device catalog<br/>ItemCatalog, CatalogItem"] -->|"HomeAndHarbor.Catalog"| H["HomeCatalog<br/>price, materials, research"]
    H --> A["StationPower.Advice"]
    B --> A
    A --> L["Household.Register<br/>power, oxygen, fuel, stock, water,<br/>devices, empties, other features' rows"]
    A --> F["Dispatch.PowerFeed<br/>the starved loads' answer"]
    L --> S["!status, cwp_home,<br/>docked summary, one docking line"]
    L -->|"Bulletin"| M["The station's manager reports<br/>(HomeScope.Manager)"]
```

- **The list.** `Household` (`Logistics/HomeLoop`) holds one source per row (`Register(name, order, Func<HouseRow?>)`),
  asked only when the list is shown or said. A row says what is wrong, what to do and who: 船員在做 (someone is on it),
  排隊 (the crew will), 要你決定 (only a player). `HouseWeight` follows the order of answers at home; the heaviest row is the
  one sentence on docking (the 2.22.1 "還缺" sentence is not said while the list is on: it is a row).
- **The station's manager says it (2.26.2).** With a resident at the DLC's manager desk (`HomeScope.Manager`) the docking report is his:
  `Household.Bulletin` puts at most three rows into short sentences (`HouseRow.Brief`, `Ask`), `ManagerSays` picks radio, aloud or a crew
  member who passes it on, and `Speech.ForStation` makes him the speaker of the station's alarms. Without him all is said as before
  ([when and how](design/2.23-STATION.md#2262-the-manager-is-the-voice-of-the-station)).
- **The reading.** Every 5 s while docked at home `StationPower.Read` adds up, per grid of vanilla's, what the sources give and
  the devices draw; the batteries' charging is kept apart. Grids are joined by one-way links (`StationPower.Links`): a relay
  that is on gives only at its output, at most its MaxPower; a battery gives at its output, for good only what it is charged
  with (recharge rate × efficiency; what it holds carries the rest for a while, the minutes are said). A docked sub on the
  output side of the hatch's relay therefore draws from the station and never feeds it.
- **What gets where** (`StationPower.Solve`, `Domain/Home/PowerNet`). The net is solved for the most the devices can get, each
  grid's own sources first. The shortest grid of the station with all that feeds it is what the verdict is about. The same solve
  with other numbers answers the rest: with the dry sources running, with the batteries as wires (are they in the way?), and
  at each charging rate vanilla has (tenths), so a rate that is named exists and works.
- **Left alone or said carefully.** A grid without a source whose devices starve for a broken box, an open relay or a switch is
  left to those answers. While a box of the station is broken the advice is to see again once it is whole. Behind a power
  distributor the share that gets through isn't known: "look at the way", no figure of what is missing.
- **The verdict** (`PowerBook.Judge`, pure), the first that applies: not enough even with everything running
  (Undersized, with the kW missing), no fuel, broken or stopped, not wired; enough together but not in one part (Blocked);
  with enough everywhere: batteries charging on a grid that is enough for its devices alone (RechargeHeavy; a battery with both
  sides on one grid gives back what it draws but for the loss), then what is out of use anyway. Never "enough" while a device
  on it starves (Unclear, only where nothing else explains it). A change is said once it has held 10 s; a player who opens a generator, battery or junction box of the
  station hears it at most once a minute; never while the home is busy or the station alarm is on.
- **The steps** (`StationPower.Advice`) come in the order to do them: fuel (who is on it, or what is missing), a repair or a
  switch, an unplugged generator, past the battery (wire the generator to the junction box behind it, or a higher recharge
  rate when that is enough), and only then what is still missing with all of it running. A reactor in the station is the
  player's: the reactor owner looks after the crew's sub only.
- **Two languages at once.** Each phrase is a `Worded` (`Crew/Speech/Worded.cs`): Traditional Chinese for the console, the
  speech language for the radio and `!status` (`HouseRow.Said`).
- **What to buy** is read from the content (`HomeCatalog`, filled by the Home & Harbor adapter): `PowerBook.Cheapest` picks the
  cheapest set of sources that covers the shortage from those whose research is done, else names the research. Without a
  catalog only the shortage and what could be switched off are said.
- **A granted chore is not starved by tidying.** Vanilla's cleanup of a bot that holds a board chore (a `Job` lease) is
  capped one below that chore (`HomeLoop.CleanupCap`; until 2.22.10.2 only Deliver and Restock leases had it, at sea none before
  2.26.0). An empty
  generator that starves important loads is refuelled at priority 45 or more; the swap's 150 s count only the seconds
  worked at it, and a holder pulled away for 30 s (10 s for life support) hands it on.

Approximations: a short grid keeps its own power and what is behind it goes without, while in vanilla the voltage falls on both
  sides (the total missing is the same); materials count at their base
price whatever is in stock; a limit per module is read as room for one module's worth more.
## Cleaning and vent nests (2.23.0)

Home & Harbor lets a nest grow in a vent of our station when a round starts there after a visit at least one world step
ago and the vent's room is dirty; the nest then sends out pests. Two features in `Logistics/Cleaning` deal with cause and
effect: `Cleaning` (`<HomeFixes cleaning>`) and `Nests` (`<HomeFixes nests>`). They know the DLC only through `VentFacts`,
which its adapter fills (`HomeAndHarbor.Infestation.cs`, by reflection); without it both do nothing.

**What do cleaning and burning a nest read, what do they change, and through whom?**

```mermaid
flowchart LR
    HH["Home & Harbor<br/>InfestableVentComponent"] -->|reflection| AD["HomeAndHarbor.Infestation.cs"]
    AD --> VF["VentFacts<br/>rule 0.2 / 0.5 / 1/20, vent state"]
    HULL["Vanilla Hull<br/>dirtiness, stains"] --> CL["Cleaning<br/>rooms due, dirtiest first"]
    VF --> CL
    VF --> NE["Nests<br/>known nests"]
    ST["SupplySource, TakeGate,<br/>StockLedger, Harbor"] -->|"what may be taken,<br/>what stays"| CL
    ST --> NE
    CL -->|HomeTask.Clean| HJ["HomeJobs, kind Restock"]
    HJ -->|"a station room: asked first"| SH["StationHands<br/>a resident to spare"]
    NE -->|"NestBurn, NestGuard"| BJ["BoardJobs, kind Job"]
    HJ --> CR["AIObjectiveCleanRoom<br/>Hull.CleanSection"]
    SH --> CR
    BJ --> BN["AIObjectiveBurnNest and<br/>AIObjectiveGuardNest"]
    CL --> HO["Household rows"]
    NE --> HO
```

**In what order does the crew answer a nest, and when does it stop?**

```mermaid
flowchart TD
    S["A crew member has seen the room"] --> A{"Alarm, fire, flood or recall?"}
    A -->|"yes, and not a fight with pests alone"| W["Wait: 先不清"]
    A -->|no| T{"A flame tool, nothing explosive by the vent?"}
    T -->|no| P["Said on the radio and in the household list"]
    T -->|yes| B["One burns: fetch the tool, a welder first"]
    B --> G["An armed one covers with an extinguisher"]
    G --> C{"Covered within 20 s?"}
    C -->|"no: a tool that starts fires, or pests in the room"| F["Give up, try again in 1 minute, then later"]
    C -->|"yes, or a welder and no pests"| L{"Line clear of people and explosives?"}
    L -->|"no for 25 s"| F
    L -->|yes| H["Flame until the nest is gone"]
    H -->|"8 s without shrinking"| F
    H --> D["Tool back in its cabinet: 清掉了"]
    A -.->|"asked every second meanwhile"| H
```

- **When a room is due** (`Domain/Home/DirtRules.cs`): its dirt is the mean dirtiness plus stains / 20, held against the
  DLC's own threshold. From half of it (a quarter where dirt comes back: a pet, a flood this stay), and only for rooms of
  the station with a vent that can be infested; any other room at home from the whole threshold on. The DLC never dirties
  or infests the docked sub itself: vanilla's item search leaves out a connected sub of another type.
- **Nobody's stock is used up.** The liquid (vanilla: ethanol) is fuel and medicine too. Every bottle counts, opened ones
  like full ones (a generator's swap takes them, the emptiest first), and only those above the most any user keeps are used,
  the emptiest first (the sub's readiness list with the medic's share, the ledger's targets, the medical kit; the spares
  target for the station devices that burn it, also while `<Refuel station>` is off). Counted again for every bottle: none
  free in the middle of a room, the work stops there. A sprayer holding paint and painted walls are left alone.
- **What a bot can't clean is left.** With only stains on paint or out of reach left, the room is left alone until it gets
  dirtier than that; a visit that sprayed nothing doesn't count as a cleaned room.
- **No sprayer** becomes one more stock target (`StockTargets.Settings.House`), so the existing planner crafts it or the
  purchase list advises it.
- **Small steps.** The server's own sprayer code paints nothing, so CWP calls `Hull.CleanSection`: at most 32 sections
  (two network events) every 0.5 s, each losing its share of the sprayer's strength.
- **Nests are board jobs, not home jobs:** pests keep the home loop busy and come back until the nest is burned, so the
  jobs run through a fight that is the pests' alone (`Nests.Fight.cs`: nobody and nothing else known since it began, the 35 s
  the ship stays in combat after the last pest included). They rank (40) above refuelling and home jobs, under wounds and
  repairs. A pest is no deadly room for the board's risk (`HazardMap.Facts`). Once somebody burns, the job lasts until the
  tool is back in its cabinet.
- **The flame is vanilla's.** The bot holds aim and fire; the vent takes FireDamage x 0.01 per second and grows 1/60 back:
  a welder needs about 12 s for a full nest and starts no fires, a flamer about 4 s and does, so the welder goes first.
## What the player decides (2.23.0)

Three choices cost the players something, so they are theirs: as shipped nothing changes. They share the settings window's
tab "Your call" (`SettingTab.Choices`) and one pure rule, `Domain/Home/PlayerQuestion`: an answer counts only for exactly
what was asked and only for a while; silence is never a yes.

**A yes is only the bare word.** The answers have their own pure grammar, `Domain/Home/DecisionGrammar`; the item requests'
grammar, which takes a bot's name and arguments around its verb, never reads them. A yes is a chat line that is exactly
`!` and the word (width, case and outer spaces aside; the radio prefix `r;` is the channel). `!don't buy`, `!不要 買` are a
no; `!買 鋼 5`, `!Brady buy`, `Brady; buy` do nothing and are answered with how to say it. A yes also needs the player to
have been sent the question himself, at least 3 s before (a repeated or late message). A server's console takes no yes:
commands sent by any player with console rights run there as the host. The words exist only while their choice is on and
`<HomeFixes requests>` reads chat; otherwise the line is what it was in 2.22.10.2.

**When does the crew spend a player's money or cut him open, and what stops it?**

```mermaid
flowchart TD
    A["Something to decide:<br/>[CWP 採購] list or a surgery plan"] --> M{"Purchase mode=ask /<br/>Consent mode=ask, critical?"}
    M -->|"off / lie (shipped)"| O["As 2.22.10.2: advice only /<br/>being by the bed is consent"]
    M -->|yes| Q["Asked: a line, and privately<br/>the whole list / the injuries"]
    Q -->|"no answer: 5 min / 2 min"| X["Nothing done"]
    Q -->|"!skip, !refuse"| X
    Q -->|"exactly !buy, !operate"| C{"Right player, asked himself<br/>3 s ago or more, and list, prices<br/>or operations still the same?"}
    Q -->|"anything around the word"| H["Nothing done,<br/>told how to answer"]
    C -->|"no permission / not the patient"| X
    C -->|"changed, too old, not sent to him"| Q
    C -->|yes| D["PurchaseItems by that player /<br/>the job goes to the board"]
```

- **Buying** (`Logistics/Purchase`, `<Purchase>`, off). The question takes the purchase list's advice line, once per
  docking where a store sells something the ledger can't get at home. `Domain/Home/PurchaseRules` cuts the list to `cap`
  per docking and to what the richest spender may pay above `keep`: life-saving, fuel, materials. `Compat.Purchase` is the
  only caller of vanilla's `CargoManager.PurchaseItems`; it offers only what the store menu would (reputation, unlock, stock
  less what is on order, a living merchant). Who may answer is vanilla's own test, `CampaignMode.AllowedToManageWallets`.
  The payer is whoever types `!buy`: own wallet first, the crew bank for the rest. The goods are created at the next
  round's start. **There is no `auto`:** on a server `GetWallet(null)` throws and a client's own wallet is always charged
  first, so an unattended purchase would spend one player's money unasked. CWP never writes a balance.
- **Consent** (`Medical/Surgery/Surgery.Consent.cs`, `<Consent>`, `lie`). The gate stands after every Neurotrauma and safety
  gate, before the operation is wanted on the board, and again at the grant. The signature is each operation with its limb;
  a plan that shrank is covered, one that grew is asked again. Only the patient's own line counts; the unconscious
  (vitality 0, or Neurotrauma's unconsciousness from 0.1, its own gate's test) are saved as before, the paralysed but awake
  are asked. With chat requests off no answer can come, so nobody awake is operated on, and he is told. An operation begun
  is always closed.
- **Wiring help** (`Logistics/PowerWiring`, `<HomeFixes wiring>`, off). A device without any wire in our station becomes a home
  job (`HomeTask.Wire`): on `!wire`, or by itself 60 s after it was put up this round. `Domain/Home/WireRules` holds the
  refusals. One bot with both panels' skill brings a new wire and connects both ends in one step at the junction box, with
  the calls and events of vanilla's own rewiring, so a trip cut short changes nothing. The grid sum is
  `StationPower.Capacity`, the same count as the power advice (what the grid's own sources give against its load, charging
  included, nothing from behind a relay); a grid fed through a relay or a distributor, or by a battery alone, is refused as
  unknown. It stops while `StationAlarm.On`.
## Hauls by crate and the station's hands (2.23.0)

One trip per piece is what vanilla's deconstruct order, the empties routine and the decon bin do; a pile of forty empty
tanks took the better part of an hour. `<StockFixes bulkhaul bulkmin>` carries a pile with one exit in a crate.

**How does a pile get to its exit, and what happens when the bot is called away?**

```mermaid
stateDiagram-v2
    [*] --> Waiting: pile found, crate worth it, pieces and crate claimed
    [*] --> AtDock: a standing crate already full of them is the haul (2.26.2)
    Waiting --> Filling: a resident to spare takes it, or the board grants it
    Filling --> AtDock: a resident, and the exit is aboard: the crate set down at the dock
    AtDock --> Delivering: the board grants it to the crew
    Filling --> Delivering: crate full, or nothing left
    Delivering --> Filling: crate empty, pieces left
    Delivering --> AwaitsMachine: deconstructor full or busy for more than 20 s, crate put down beside it
    AwaitsMachine --> Waiting: it takes pieces again
    Filling --> Waiting: alarm, order, better work, crate put down in a dry room
    Delivering --> Waiting: alarm, order, better work, crate put down in a dry room
    Delivering --> CrateHome: all delivered
    CrateHome --> [*]: crate back in its cabinet or room
    CrateHome --> Waiting: called away on the way back, crate put down, the next one fetches it
    Waiting --> GivenUp: nobody for 10 minutes, 2 failed runs, or nowhere to put the rest
    GivenUp --> [*]: once, the load back into its container and the crate home, pieces go one by one again
    Waiting --> [*]: crate gone, or the departure recall
```

- **Only the carrying is new.** Where a piece goes is still `Empties.PlanFor` (refill and recycle first); `BulkHaul.FromSurvey`
  groups the routine's survey by exit. The players' decon bin and what they marked for deconstruction (`Item.DeconstructItems`)
  are piles too. A recycle kind goes to the bin beside the fabricator, and the batches are fetched from there: a fabricator's
  own input would block other recipes.
- **A full crate is a haul (2.26.2).** A station fills its crates with the very empties to be moved, and then no empty crate is left
  to move them with. `AdoptCrates`: at least `bulkmin` pieces with one way out in a standing crate, and the crate is carried off as
  it is; what else is in it comes back with it. Refills count every working shelf beside the first one, not three slots.
- **Worth it** is arithmetic in `Domain/Home/BulkRules.cs`: at least `bulkmin` pieces, a crate that takes them, fewer seconds
  than one by one. A second bot joins only when it brings the end 60 s closer; with a slow deconstructor it never does.
- **What fits is the content's.** A crate is a holdable, and an oxygen tank stacks to 1 in a holdable's inventory: a metal crate
  takes 20 tanks, not 160. A vanilla deconstructor's input takes 24 (3 slots of 8) and works them off without anyone there.
- **Safe scrap with a load (S7).** Everything in the input must be a piece this haul put there, each judged again right before
  it goes in (used up by its own function, not a player's, the machine makes something of it), nobody else at the machine, and
  it isn't running for someone else. A refused piece is laid beside the machine. The crate itself never goes in: vanilla would
  spill its contents into the output and destroy it.
- **Claims.** Pieces and crate are in `BulkHaul.Claims`, asked by `FloorSweep.Kept` (so vanilla's cleanup, which empties every
  standing crate tagged `allowcleanup`, and its deconstruct order leave them alone), `Fabrication.ClaimedItems` and
  `Usable`, `Storage.Movable`, the carry-back (`Ownership.Lying`, `Valid`), `CarryLedger.KeptBy` (the crate in its own bot's
  hands), the ammo keeper, the station's restock, the gear upgrades and, for every other home taker, the take gate
  (`TakeGate.Hauled`). Not refused: a player's request or order, and a need (air for someone or for a machine, medicine, a
  weapon in a fight); the haul then leaves that piece out. At the departure recall a haul that reaches into the station ends
  and nothing stays claimed. The ammo keeper keeps the last empty crate from the deconstructor.
- **The haul outlives its run.** It is a board job (`ErrandSource.BulkHaul`); the objective holds nothing but its walks, so the
  next bot goes on with the same crate. That holds for the way back too: a crate put down on the way is fetched and brought
  home (`BulkHaul.CrateBack`). A haul given up (`BulkHaul.Return.cs`) gets one more run for its load and its crate, then it
  ends however that went. An alarm doesn't count as nobody having time.
- **Access.** `CanInteractWith` doesn't ask for a cabinet's ID card, so `Item.HasAccess` is asked when the pieces are chosen
  (at least one bot may take all of them), when the board or a resident offers a pair of hands, and before each piece.
- **Station hands** (`Logistics/HomeLoop/StationHands.cs`, `<HomeFixes stationhands>`, 2.26.2): a station job is one offer with two
  pools of hands. Its `HandPart` says how a resident does it, with the crew's own objective; `BoardJobs.Publish` and `HomeJobs.Step`
  ask `StationHands.Takes` first, and while a resident has the job it is off the board (blocked on the feed for a home job). Who goes
  is decided by the job's own appraisal. `StationHands.Rank` (from `PriorityRules`' postfix) ranks the chore 2 above his
  workstation's order (without one 3.5, above idling and tidying), and 0 while anything of his own asks for him (`OwnWork`). The
  workstation's order is never taken from him: Home & Harbor counts it. `MayTouch` keeps them off the sub's and the players'
  things, medicine, weapons and ammunition. Which jobs, whom it asks and what stops them: [2.23-STATION](design/2.23-STATION.md).
## The station under attack (2.23.0)

`Combat/StationDefence` steps one machine a second (`StationDefenceMachine`: Quiet, Alert, Defend, Clear) and is the only
writer of `StationAlarm` (Crew), which every home chore asks in its own place: `HomeJobs`, `BoardJobs.Suspended`, the station
gate for upkeep and vanilla's cleanup. `Cond.Peace` doesn't: arming and medicine go on. It may hold a fighter's loop back a
moment, once (`PriorityRules`), gives the guard rooms as
idle rooms (`TaskSpawner.ApplyIdle`), and publishes the withdrawal's jobs. It has no solver of its own. `HomeResponse`
(Domain) is the documented order of answers; invariant I13 only checks it. The audit, the dwellers' own behaviour and the
limits are in the design doc: [2.23-STATION](design/2.23-STATION.md).

## Fighting back while repairing (2.25.2)

On 12-18 an enemy submarine fired 366 rounds at the K-01 in its first attack and the crew fired 70 back. The crew's fixed
shares (`<Gunnery repairshare crisisshare>`) emptied the gun that fired fastest, the board called gunners away to look at
the noise of the hits, the posts lost their weight when the ship's mode went from combat to flooding, and nobody carried
ammunition in a crisis. `<CombatFixes fightback>` replaces the shares while the ship is under fire; off, or 20 s after the
last round, bite or new hole, everything is as before. One hand welds one hole, so a gunner without a hole to go to is never
called off for the leaks.

**Who decides what while the ship is shot at?**

```mermaid
flowchart LR
    AT["DamageControl.Attack<br/>broken and mended per second, water stocks"] --> BA
    EV["EnemyVessel, monsters, TurretFirst<br/>who shoots, which guns reach"] --> BA
    BA["Gunnery.Balance<br/>facts, every 2 s"] --> FR["Domain/Ship/FightRepair<br/>every split played 240 s ahead"]
    FR --> BA
    BA -->|"how many guns, call-offs"| PL["Gunnery.Plan<br/>seats people"]
    BA -->|"kept at the gun"| RO["Roster.WhyNot<br/>(KeptAtPost)"]
    BA -->|"under fire"| SG["SealGuard.UnderFire<br/>which holes first"]
    BA --> AM["TurretAmmo, PowerFeed.Guns<br/>rounds and power"]
    BA -->|"the ship goes first"| WO["Gunnery.WayOut<br/>said to everyone; HelmWatch.OpenRange"]
```

**When does a hand leave a gun, and when not?**

```mermaid
flowchart TD
    A["Under fire: play every split forward"] --> B{"Does one with fewer guns<br/>end better for the ship?"}
    B -->|"yes, for 4 to 20 s"| C["Gunner called off: weld first"]
    B -->|no| D{"A hole that sinks the ship before<br/>the fight ends has nobody?"}
    D -->|"yes: no gun beyond the last"| E["The hole gets the hand"]
    D -->|no| F["The split with the most ship<br/>per second of fight"]
    F --> G{"3 hands or more and a gun<br/>that reaches the attacker?"}
    G -->|yes| H["At least one gun stays manned and fed"]
    G -->|no| I["The better split stands"]
```

- **A crew that shoots while the ship floods can't happen by the rule:** outcomes (afloat, too heavy for a while, lost) are
  compared before anything else, so a split that keeps more hands at the guns wins only when no split with fewer ends better
  for the ship. `inspect.ps1 fight` looks for a counterexample in 20,000 mixed situations, flooded and overweight ships among them. What the rule can't know is what
  it is told wrong: holes nobody has found yet, and the estimates of A-25.20 to A-25.22.
- **The ship is played compartment by compartment**, as damage control's clocks see it: a full one takes no more but keeps its
  holes, a pump empties only its own, the weight margin goes below zero once the ship is too heavy. None, unknown and full
  are different things in what the rule is told (`FightRepairFacts`): the first version read all three as 0 and called a
  flooded ship afloat.
- **The guns' effect is measured.** Guns that silence nothing count less and less; then the way out is said, not more guns.
  On a ship too heavy already only what they have shown counts. A gun without power or ammunition is no gun: it keeps nobody.
- **Something else may kill the ship first:** a reactor about to melt, power, pumps or air with less than a minute left take
  their hand before the split is made.
- **Few seat changes:** `FightSeats` holds a call-off and a new gun until the forecast has asked for it long enough. The closed
  loop of `inspect.ps1 fight` counts them under irregular salvos, with the ships lost against the old fixed shares.
- **The rule knows no side.** Hands, guns that reach, rates and stocks go in, the split comes out. A later optional setting
  can ask it for another ship's crew.
- **Players** count and are asked, never assigned: a player at a gun is a manned gun, a player welding a pair of hands; a
  player's course is never changed. Only the hold of a helm nobody steers moves away from the attacker.
- **Vanilla's commander** (`ShipCommandManager`, which runs enemy submarines) weighs weapons, leaks, reactor and repairs by an
  importance per kind, without the time a ship has left, and gives orders at the players' level; CWP uses only its rating of
  firing positions, as advice for the helm (`FiringSpot`, R270).

## Several players (2.25.1)

One place says who a player is and who belongs together; everything that asks, guards or informs players goes through it.
Alone, a party has one member and nobody else is asked, so most of this section does nothing.

**A player is down at home: who moves him, and when does he stay where he lies?**

```mermaid
flowchart TD
    D["A player is down at home"] --> A{"Arrest, no breath, heavy bleeding<br/>or a failing chest needle?"}
    A -->|yes| F["First aid where he lies"] --> A
    A -->|no| B{"A usable bed, a dry way without fire or enemies, and<br/>time for the way, the trip and the cut by his line,<br/>the forecast and the round clock?"}
    B -->|no| P["Treated and operated on where he lies"]
    B -->|yes| H{"A player holds or treats him?"}
    H -->|yes| W["Wait"] --> H
    H -->|no| C["One carrier: the medic, else a stretcher helper"]
    C -->|nobody for 10 s| Q["The nearest able player is asked by name"]
    C -->|nobody for 20 s| P
    C --> T["Treated and operated on by the bed"]
    C -->|he wakes up| L["Let go"]
    C -->|too late by his line| P
```

- **The owner's decision (2026-12-23): bots carry a downed player to a bed** (`<Surgery carryplayers>`, tab Your call, shipped
  on). It replaces the rule of 2.21.2 that a downed player is never moved. He goes the way a downed bot goes
  (`Surgery.Needs.Evaluate`); what is his alone is in `Surgery.CarryPlayers.cs`. Off: the old rule, and a player nearby is asked.
  Whoever carries him, or is on the way to bring him home from a town, a wreck or the water (2.25.2, `Triage.Worker`), counts as
  working on him, so `<CareFixes holdround>` keeps vanilla's 120 s round clock from ending the round on the way, and an arrival makes the operating pass look again at once.
- **Carrying must never cost a life that treating him on the spot would have saved** (2.25.2; one rule for a player, a bot, a
  passenger and a dweller: `Surgery.TimeForBed.cs`). Neurotrauma's fast killers cost no
  vitality, so the death forecast calls them stable. `Triage.Line` (`Domain/Medical/LifeLine`) runs Neurotrauma's own rates ahead
  instead (Ref R135), to the point where the crew no longer turns him round: hypoxemia 70, brain damage 100, or a 30 % chance that the
  heart or the breathing has stopped. The carrier's walk (10 s while nobody is chosen), the trip, 10 s by the bed and then 65 s for an
  operation that could begin here, or 20 s for a treatment, must fit in (`NoTimeForBed`); it is checked every second, also on
  the way (`Worsened`). What the bed cures by itself doesn't count: its ventilation, and the shock of someone sedated. An operation
  that can only be done by a bed (not deep enough out, `inplace="never"`) has no limit. What doesn't fit is treated or operated on where he lies, at once. The seconds are from a model with nobody helping, not measured (A-25.40, A-25.41):

  | What kills him | How fast (Neurotrauma) | Seconds left | Where |
  | --- | --- | --- | --- |
  | Aorta or carotid artery torn | blood loss 2 and internal bleeding 4 a second | 28 | operated on where he lies, always |
  | Limb artery, no tourniquet | blood loss 1.5 a second | 58; two: 32 | tourniquet or the knife where he lies; with the tourniquet on: carried |
  | Internal bleeding | blood loss 0.025 x strength a second | 12: over 300; 20: 173; 30: 114; 40: 86; 70: 51; 100: 37 | up to about 30 carried (trip up to 29 s); from 40 operated on where he lies |
  | Open bleeding | blood loss strength / 60 a second | 30: 224; 60: 90; 100: 54 | stopped first where he lies, then carried |
  | Tamponade | +0.5 a second; takes half its strength off the pressure | 30: 188; 50: 147; 80: 104 | carried with a trip up to 103, 62, 19 s; with a needle no hurry |
  | Tension pneumothorax | +0.5 a second; takes half its strength off the oxygen | alone none; 60 with blood loss 40: 112 | carried (a failing needle is renewed first); with blood loss a trip up to 27 s |
  | Respiratory arrest, opiates over 60 | oxygen -15 a second, then hypoxemia +6 | 16 | the bag first when someone has one (8 s), then to a ventilating bed at most 20 s of dragging away, which works at any hypoxemia; else the bag, CPR, naloxone where he lies |
  | Cardiac arrest | no oxygen, pressure 0 | under 5 | CPR where he lies, always |
  | Fibrillation | the chance of an arrest rises with the fourth power | 20: none; 30: 68; 40: 29; 60: 8 | up to 30 carried (trip up to 28 s); from 40 the defibrillator where he lies |
  | Stroke | brain damage 0.1 x strength a second, falls slowly | up to 10: none; 12: 130; 15: 85; 20: 57 | up to 12 carried; from 15 operated on where he lies |
  | Sepsis | brain damage 0.004 x strength a second | 50: none; 100: over 300 | carried; antibiotics, no operation |
  | Traumatic shock | from 30 on 20 % every 2 s to stop breathing, from 40 the heart 10 % | 25: none; 35: 4; 45: 3 | over 30 sedated where he lies; sedated: to a bed at most 20 s away, where the shock falls four times as fast |
  | Coma over 40 | 3 % every 2 s to stop breathing | 45: 24 | treated where he lies |
  | Blood loss (nothing bleeds any more) | the pressure and the oxygen carried fall with the blood | 30: none; 40: 162; 50: 100; 60: 58; 70: 14 | up to 50 carried; 60 with a trip up to 18 s; else blood where he lies |
  | Acidosis | speeds up the heart | 60: 254 | carried |

  A player's alone: the round clock, his consent, asking another player to carry, and that he is operated on in place after 20 s
  without a carrier. A bot or a passenger waits for one as long as there is time. In a fight nobody operates anywhere, so only the
  trip and the treatment must fit in; with no surgeon the same.
- **`Players` (`Crew/Identity`)**: `Is` (whose character), `Present` (his client is connected), `Able` (up, with a hand, some input in
  the last 60 s), `Helpless` (down, or his client left: vanilla keeps that body stunned). `WorldState.IsAble` is false for
  a body whose client left. A helpless body outside or in a deadly room is brought to safety like a downed crew member.
- **`Party` (`Crew/Identity`)**: people within 20 m (30 m once together) are one party. The water publisher makes one set of
  offers for it (`Boarding.WaterParty.cs`), the sub alert says its news once with the names (`SubAlert.Groups.cs`).
- **Down in a wreck or ruin with nobody hostile near**: until 2.25.1 nobody fetched him. Vanilla's first aid stays on its own and
  docked subs, `OutsideRescue` wants open water, and the water party wanted an enemy. Now it sends one bot, who needs no gun
  (`Boarding.Water.Fetch`). A friendly outpost's rooms are no place to swim to: since 2.25.2 he is carried from there (`Teamwork.Ashore.cs`, below).
- **A player at the patient.** `PlayerWatch.HandsOn` (held, dragged or the health window open) and `Treating` (an item in the last
  3 s, 15 s with the window open, or CPR). He has a patient who can wait while he treats; an urgent or downed one is treated
  alongside. His CPR counts for the cut in arrest, the watch and the medic's own trip to the cabinet (`Resuscitation.PlayerCpr.cs`).
- **An operation a player left open** (`Surgery.LeftOpen.cs`): after 60 s without his touch (30 s when he is more than
  10 s away, 15 s when nobody is there to go on) he is asked, 15 s later the closing is on the board as a close-only operation; his hands
  on the patient or an item of his before the first stitch take it back. His own wound counts the same: what he uses on himself is his work.
  2.26.0: a round that ends during an operation that could have waited closes the open limb before the save (`RoundClose.Run`,
  `Surgery.RoundEnding`); a bot found open in the first 10 s of a round is closed at once.
- **The pilot.** In port, a life of the crew in our station passes the recall while the sub is docked (`HomeScope.StationGate`), and
  the pilot hears who is down or still out (`Departure.Pilot.cs`). At sea he hears it when he sails off (`HelmWatch.PlayersOut.cs`).

## Bots as the players' teammates (2.25.2)

The owner's principle: everyone aboard is part of one team, the captain and the players included. The crew asks players, never
assigns them, never takes a patient, a post or a tool out of their hands, asks once and accepts silence. `Teamwork/Partners`
decides what is worth a word; the knowledge is the features' own.

**Which module knows what, and how does a word reach one player?**

```mermaid
flowchart LR
    G["Gunnery: contacts, track, lead<br/>FieldsOfFire: reach, arc, rock, ammunition"] --> P
    M["MedicalKnowledge, Resuscitation, Surgery.Next<br/>what the patient needs next"] --> P
    W["PlayerWatch: what each player does"] --> P
    B["WorkBoard.Voice: work nobody can take"] -->|"PlayerFor (App/Wiring)"| P
    P["Teamwork/Partners"] -->|"what he lacks: one help job"| H["Teamwork.Help on the board"]
    P --> T["Speech.Tell"]
    A["TurretAmmo, HelmWatch"] --> T
    T -->|"levels, mutes, his own gap"| C["Compat.Voice: his client alone,<br/>in his language, in the bot's name"]
```

**When does the spotter say something to a player at a gun, and when is he silent?**

```mermaid
flowchart TD
    S["Battle stations are up, a player has sat at a gun for 2 s"] --> B{"A target this gun hits now<br/>and 3 s from now, seen within 4.5 s?"}
    B -->|no| L{"The lead threat is where it can't turn to,<br/>and another gun hits it?"}
    L -->|yes| O["Which gun has it, or stands empty<br/>(once a minute)"]
    L -->|no| X["Silence"]
    B -->|yes| V{"The barrel points at it already,<br/>or the same kind on the same side within 45 s?"}
    V -->|yes| X
    V -->|no| N{"The first one, or the last one is dead<br/>or lost for 4 s, or this one arrives in 5 s?"}
    N -->|no| X
    N -->|yes| D{"15 s since his last line, a voice he hears?"}
    D -->|no| R["Asked again next second"] --> B
    D -->|yes| Y["Side and distance from his gun, its name"]
```

- **The voice is not a bot's job.** Nobody leaves his work to be a spotter: the crew's contacts are the crew's knowledge. The one who
  goes (what a player at a patient lacks, a box of ammunition) is granted by the board like every errand.
- **`Speech.Tell`** (`Speech.Private.cs`): a line for one player. `Word.Life` and `Word.Gun` pass in a fight, anything else only in calm; at
  most one line per `<Partners gap>` (15 s) in a fight or at a gun, 8 s in calm, and a life waits for no gap. Only he hears it, so the crisis caps and the radio's
  gaps don't count it (they are for the crew's own lines). Refused means asked again while it is still true. In single
  player it is simply said. The round line `搭檔：…` counts them.
- **Right before useful.** `FieldsOfFire.Hits` is the test of the cover (condition, ammunition, power, kind, reach, arc) with the rock test
  always on; `Gunnery.Aimable` asks it for now and for 3 s from now. "Your gun can't turn there" comes only from vanilla's own arc test.
- **The second at a patient** (`Partners.Medic.cs`): the look-up the medic uses, life-savers first; while a player operates, the next step of the
  same step machine (`Surgery.PlayerStep`). He has one of the best remedies: nothing. He lacks it: `Teamwork.BringToPlayer`, a help job,
  Life with the patient's stake when it saves the life, without a clock (no dead letter: the player is with him).
- **The pilot** (`Partners.AskPilot`): no gun has hit the lead threat for 4 s and it isn't at the hull. `FieldsOfFire.MoveToBear` is the shortest move that
  puts it 15° inside an arc and within reach (a sub doesn't turn); up to 60 m is asked for. Under fire with no way to hit back,
  `Gunnery.WayOut` speaks as before. `HelmWatch.PlayersOut` now says how far out each one is, and names bots in the water too.
- **A free player** (`PlayerWatch`: at nothing the crew needs him for) is asked for a gun no bot can take, and by the board's own "nobody can get
  away" line instead of everyone. `!busy` (`DecisionAbout.Help`): ten minutes of peace.
- **Escorts split** (`AIObjectiveEscort.Split.cs`): one of two or more goes with the player who walked off alone, and comes back. The order stays the first player's.
- **Down in a friendly outpost** (`Teamwork.Ashore.cs`, `<Teamwork ashore>`): a Carry job for whoever is ashore or aboard, to the medbay. Nothing of the outpost is
  touched; nobody goes with someone hostile within 15 m, or when the sub isn't docked there.
- **Off:** each switch alone gives 2.25.1's behaviour. The distances in the pilot's line have none.

## Calls from a lower to an upper layer

Sometimes a lower layer needs something from a feature. It then declares a delegate with a safe default, and
`App/Wiring.cs` connects it. The main ones (`Wiring.cs` has them all):

| Declared in | Connected to | Why |
| --- | --- | --- |
| `LogConsole.F3` (null: no F3 here) | `QuietConsole.Command` (client; `QuietConsole.Start`) | `cwp_log f3` is about the console window of this computer (2.27.0) |
| `Config.Loaded` | `TaskSpawner.PlanAgain` | New settings: plan the bots' work again |
| `WorldState.Refreshed` | `DamageControl.Refresh`, then `SealGuard.Refresh`, `FireFighting.Refresh`, `Dispatch.Refresh` | All are worked out from the new situation, in this order (the seal guard needs damage control's clocks, the dispatch gives its sealing job to the seal guard's welders, the fire teams read last second's damage-control jobs) |
| `WorldState.StaysHostile` | `Husks.StaysHostile` | An unconscious husk gets back up |
| `Awareness.CareThreshold` | `Patients.CareThreshold` | From which vitality on someone needs care |
| `Awareness.CaredPatient` | `Patients.KindOf`, `Passengers.Reported` | Which passengers and dwellers the crew knows of as patients (2.20.7) |
| `HomeScope.CwpStationJob` | `OnTrip`/`OnStationJob` of `Ownership`, `Refuel`, `Upkeep`, `Empties` | CWP's own trips into our station count against `stationhands` |
| `Speech.Replaced` | `Kills.Replaces` | Our kill line replaces vanilla's |
| `WorldState.Refreshed` (after the dispatch) | `ShipPicture.Tick` | The ship's ledger, from this second's clocks, before the board (2.22.0) |
| `WorldState.Refreshed` (last) | `WorkBoard.Compute` | The board's tick runs on the fresh situation, after the dispatch (2.21.0) |
| `Board`'s delegates (`KindSpec` per kind, `BoardConsole.Check`, `BoardConsole.CheckSteps` (2.26.0), `Minds.Boss`, `Journal.Describe`) | `App/BoardKinds.cs` | The board never names a feature: each kind's spec (need, cost, presence, grant/park/end), the live checks, the boss for the minds, the names of CWP trips in the journal (the legacy round was deleted in 2.22.9) |
| `BoardConsole.TeamReport`, `BoardConsole.BattleReport`, `BoardConsole.RetrievalSource` (2.28) | `App/BoardKinds.cs` | The team view groups actual escorts by their current leader. The gunnery view reads each station separately. Only an explicit `battle start` or `battle stop` changes the temporary order. The emergency view recognizes outside rescue jobs by their source. |
| `Facts.RegisterAssignments` (2.28) | Optional package adapter | A provider can reserve a bot or decline new work. A reservation excludes existing board work as well. Queries run on the host and are cleared when the package registry is rebuilt. |
| `Roster.KeptAtPost` (default: nobody is kept) | `ShipWatch.Stays`, then `Gunnery.KeptAtPost`, in `App/RosterClaims.cs` | What the ship's watch isn't called off for (2.27.0); a gunner whose gun reaches the attacker isn't called to other work of the ship under fire (2.25.2) |
| `Roster` claims (`RosterClaims.Connect`) | `App/RosterClaims.cs` | What the features claim (fire team, duties, escort, reflexes) for the roster's free test |
| `HomeScope.Tethered` | `Roster.TetherReason` | A tethered bot (the ship's watch) refuses ordinary station work |
| `HomeScope.WatchHeld`, `TakeGate.PlayerMovedWithin`/`MovedBy`/`InDeconBin`/`Hauled` (`PlayerMade`/`MadeFor` set by `Fabrication`) | `ShipWatch.Watcher`, `Ownership.PlayerTouchedWithin`/`PlayerToucher`, `DeconBins.Holds`, `BulkHaul.Claims` (2.23.0) | The station gate counts the ship's watch; the take gate's facts come from the features (2.22.1) |
| `DockGate.FloorOf`/`StaysPut`/`Crossed`, `TakeGate.StaySince` (2.27.0) | `Harbor.FloorOf`, `.StaysPut`, `.Crossed`, `.StaySince` | What crosses the dock between the sub and our station has one gate in `Crew`; how many a side keeps, what never crosses and what crossed this stay are the balance's facts |
| `Phases.Set` × 8 | the 1 Hz chain split into phases 0–7 (`ItemScan.Swap` … `Outcomes.Slice`) | The frame driver (think hook) runs one phase per frame while `<RuntimeFixes slicer>` is on; `WorldState.Refreshed` stays the lazy chain for slicer=false (2.22.4) |
| `ShipMode.Signals` | `ShipSignalSource.Read` | The ship mode (L0) reads incidents, combat, flooding and the recall without naming a feature (2.22.4) |
| `Speech.ShipCrisis`, `HomeScope.SubNeedsHands` | `ShipMode.Crisis`, `ShipMode.NeedsHands` while `ShipMode.Live` | The radio's crisis and the station's hands follow the ship mode; null/the old flags when `shipmode` is off (2.22.4) |
| `IncidentBook.Sources` | `EnemyVessel.Feed`, `Breach.Feed`, `Fire.Feed` | The incident book (L1) gets each kind's signals from App (2.22.2; breach and fire 2.22.4) |
| `HazardMap.HostileOutside` (`App/RiskSources.cs`) | `Boarding.Water.Danger` | The outside risk term counts the hostiles the open-water publisher cached this second, each once per appraisal (2.22.5) |
| `RecoveryBook.Builders`/`Probe`/`Quiet`/`SayDone` | `Recovery.Build` per incident kind, `Recovery.Probe`, `ShipSignalSource.RecoveryQuiet`, `Recovery.SayDone` | Recovery's checklists (Board) get their items, probes, quiet gate and merged done line without naming a feature (2.22.5) |
| `BoardJobs.Sources` (2.22.5 additions) | `Recovery.PublishJobs`, `Investigation.Publish` | The door-restore jobs and the clue surveys are board jobs (2.22.5) |
| `BoardJobs.Sources` (2.22.7 additions, `App/BoardKinds.Logistics.cs`) | the wave-2 publishers (Storage, FloorSweep, Tidy, Empties, Upkeep, Ownership, Fabrication, Lending, Refuel, Recharge, Extinguishers, TurretAmmo, AmmoStock, Sidearm, Armory, CombatGear, Husks), `StockLedger.Publish`, `WreckSalvage.Publish` | One try and one perf slot per source; the board never names a feature (2.22.7) |
| `Executor.Trips.Forget`, `Executor.Trips.DamageActive` | `TaskSpawner.Forget`, `() => DamageControl.Active` | The trip table moved into Board (2.22.7 C0) and still tells the spawner a trip is gone and asks whether damage control runs |
| `BoardJobs.LegacyClaim` | `RosterSweep.Claim` (held while the job's holder is the bot; the lapse cancels the run) | With `jobswave2` off, the legacy run of carry-back, upkeep, empties and fabricator clearing holds the 2.22.6 errand claim again (2.22.7 review) |
| `BoardJobs.JobBudget` (2.22.9) | `Escort.SortieBudget` | The crew sortie's hands count against the keepaboard budget of the board's solve (A-9.3) |
| `WorkBoard.PlayerFor` (2.25.2; default: nobody) | `Partners.AskedByBoard` | The board's "nobody can get away" asks a free player by name |
| `SectionReader.Say`, `SectionReader.Language` (2.22.9) | `Lines.Get`, `Lines.Language` | The retired-settings note in the host's language |
| `Languages.OtherReaders`, `Languages.OfClient`, `Compat.LanguageTold` (2.24.0) | `PlayerLanguages.Others`, `.Of`, `.FromClient` | Whether anyone reads another language, whose is which, and what a client says it chose |
| `HullChart.DoorSide` | `Doorways.OpenableFrom` | The chart is one-way where a closed door's buttons are only on one side (2.22.8, doorboard; D-8.41) |
| `WorkBoard.QuietPosts` | `BoardKinds.StockQuietPosts` (`StockLedger.AnnounceLetters`) | The ledger's Announce rows as quiet dead letters `cwp_board why` finds (2.22.8 review deferral; D-8.41) |
| `BoardJobs.Sources` (2.22.8 additions) | `Teamwork.HelpJobs` (with `Escort.PublishSorties`), `PowerFeed.Batteries` | The help jobs and battery charging are board jobs (2.22.8) |
| `BoardJobs.Suspended` (2.23.0) | `StationDefence.Suspends` | The board's chores stop while our station is under attack or being cleared; power, doors, ammunition and care go on |
| `BoardJobs.Sources` (2.23.0 addition) | `StationDefence.Publish` | The walks aboard and the carries out of a station the crew can't hold |

| `Perf.Compiled` (2.26.0; default: nothing compiles ahead) | `WarmUp.Progress`, by the plugin | The performance table and `warm=` say how much of CWP was compiled before the round |

Add one only if moving the shared part down doesn't make sense. A fact usually belongs in `Crew`, and a decision in the
feature that makes it. That's how `ShipFacts` was split off from `DamageControl`, and `MedicDuty` from `WorldState`.

## Files

- **Names:** `Type.cs` is a class's main file, and `Type.Part.cs` holds one part of it. All parts are in the same folder.
  In classes split over several files, settings are usually in `Type.Settings.cs`. Small related types can share a file
  named after one of them.
- **Length:** at most 400 lines. If a file grows beyond that, split it by what its parts do. For an exception, add
  the file and the reason to `tools/structure.txt`.
- **Summaries:** every class has a `/// <summary>` saying what it's for, and so does each part of a split class. The
  module index is built from them.
- **Static fields:** don't let a static initializer read another field in a different file. LuaCs doesn't guarantee the
  order of the files, so the other field might not be set yet.

## Where do I find…?

| To change | Look in |
| --- | --- |
| what a bot does next, and how important each job is | `Work/Scheduling`, `Work/Priorities` |
| what a bot carries and wears | `Work/Loadout`, `Logistics/Equipment`, `Logistics/Outfit` |
| which weapon a bot chooses | `Combat/Armory`; how many guns and rounds stay on it, and who may be given another: `Domain/Gear/GunRules.cs` with `Combat/Armory/Armory.Carried.cs`; recognising weapons and which rounds fit: `Foundation/Items/Weapons.cs`, `WeaponReader.FeedOf` |
| fire discipline when crewmates fight hand to hand (`<CombatFixes>`; the 2.21.3 follow, callbacks and flanking were removed in 2.22.2) | `Combat/CloseCombat/CloseCombat.StandAside.cs` (the latch, the only Mode writer besides Casualty: lint R15), `.Rules.cs` (the reason table), `.Gate.cs`, `.GateCache.cs`; roles: `Combat/Roles/CombatRoles*.cs` |
| the cost model, risk cap and layered solve (2.22.2) | `Domain/Scheduling/Value.cs`, `Risk.cs`, `Weights.cs`, `ClearingHouse.Layers.cs`; cells: `Board/Runtime/WorkBoard.Cells.cs`; why: `Board/Journal/BoardConsole.Why.cs` |
| paths, risk terms, dead letters (2.22.2) | `Board/Chart/PathCache*.cs`, `HullChart.cs`; `Board/Risk/HazardMap*.cs`; `Board/Runtime/WorkBoard.DeadLetters.cs` |
| the enemy-vessel incident, boarding, extraction, salvage (2.22.2) | `Domain/Machines/Incident*.cs`, `Board/Incidents/IncidentBook.cs`, `App/Incidents/EnemyVessel*.cs`; `Combat/Boarding`; `Combat/Turrets/TurretFirst.cs`; `Logistics/Salvage` |
| the player's mods (2.22.2; one module since 2.27.0) | `Integrations/` (`Integrations.cs`, `Integrations.Cover.cs`, a folder per mod with code); the snapshot and the table: `Foundation/Compatibility/Facts/Mods.cs`, `Domain/Mods/ModTable.cs`; `cwp_mods`, `cwp_compat` |
| the combat loadout and its change back (2.21.3, `<GearFixes>`) | `Logistics/CombatGear` (`.Plan.cs` triggers and planner, `.Trip.cs`, `.Restore.cs`; `.Ports.cs` what it asks of the rest); the contact clock: `Domain/Gear/ContactClock.cs`; the hostile craft: `Combat/Turrets/Gunnery.Craft.cs`; the swap itself: `Logistics/Outfit/Outfit.Swap.cs` (lint R16) |
| how armour rates for a fight (2.21.3, `<GearFixes rating firstpick>`) | `Logistics/Outfit/Outfit.Threats.cs`, `.Durability.cs`, `.Rating.cs` (one modifier table); the mixes: `Domain/Gear/ThreatMix.cs` |
| who goes to the turrets, battle stations, boss fights | `Combat/Turrets`; who sits where: `Gunnery.Planner.cs` (the seat assignment, pure), `Gunnery.Lead.cs` (the lead enemy, "can aim"), `Gunnery.Seat.cs` (the watch's seat), `Gunnery.Sector.cs` (its turret by the threat, the second gunner), `Gunnery.Plan.cs` (battle stations), `Gunnery.Fight.cs` (`Move`) |
| what the turrets cover outside (fields of fire, weapon kinds), before a hostile keeps someone aboard | `Combat/Turrets/FieldsOfFire*.cs` |
| who treats whom, and in which order | `Medical/FirstAid`, `Medical/Triage` |
| who is a patient, who is urgent (crew, players, passengers, dwellers, a mission's people) | `Medical/FirstAid/Patients.Kinds.cs`, `Patients.Urgency.cs`, `Patients.Mission.cs` |
| CPR, life-savers first, saying why nobody treats, the rescue-mission reminder, the medic kept from the guns | `Medical/FirstAid/Resuscitation*.cs`; an arrest in the forecast: `Medical/Triage/Triage.Arrest.cs`; surgery for passengers: `Medical/Surgery/Surgery.Outsiders.cs` |
| who is seriously ill whatever the vitality (Neurotrauma's vital signs), who is taken off duty | `Medical/Triage/Triage.Neurotrauma.cs` (the classifier), `Medical/Casualty` |
| the medic's health scanner and its battery | `Medical/Supplies/HealthScanner*.cs`, `Logistics/Recharge` |
| what the medic tells the crew (diagnosis, the crew report, missing medicine), standing by with nothing to give | `Medical/Briefing` (`MedBrief`, `AIObjectiveStandBy`); one patient's line: `Medical/Knowledge/MedicalKnowledge.Brief.cs` |
| radiation sources aboard our own sub (who keeps out, who may go in) | `Exploration/Hazards/Hazards.Aboard.cs`, `AIObjectiveLeaveHazard` |
| what CWP expects of Neurotrauma (checked every round) | `Integrations/Neurotrauma/NtContract.cs`, `NtBridge.Probe` (moved from `Medical/Neurotrauma` in 2.22.2) |
| who hurt whom (the injury log, friendly fire) | `Combat/Kills/InjuryLog.cs` |
| how many bots fire at one hostile inside the sub, the line of fire in a crowded room | `Combat/CloseCombat/CloseCombat.Shooters.cs` (with `Lanes`, `Risk`) |
| treatment beds, surgery (Neurotrauma) | `Medical/Surgery`; the data: `medical.xml` `<Station>`, `<Bed>`; who goes: `Surgery.Needs.cs` (`Decide`), `Surgery.InPlace.cs` (what is done first); the drag: `AIObjectiveToBed`, `Surgery.Grip.cs` (keeping hold by vanilla's drag rules, hatches, ladders); operating: `Surgery.Planner.cs` (what), `Surgery.Steps.cs` (the step machine), `Surgery.Operate.cs` (who, gates, close-up), `Surgery.Operating.cs` (using and loading the items), `AIObjectiveOperate`; the data: `<SurgeryRules>`, `<Open>`, `<Operation>` (`<Do loaded>`, `awake`, `elective`); what can wait until the boat is docked and calm (2.26.0): `Surgery.Elective.cs` (who is called, called off), `Surgery.ElectiveGates.cs` (when) |
| what is only held for now and named as such (2.26.0) | `Medical/Knowledge/MedicalKnowledge.OpenCase.cs`; what its operation lacks: `Surgery.Lacks` (`Surgery.Supply.cs`) |
| old bandages and casts (2.26.0) | the rule: `Domain/Medical/DressingRules.cs`; the data: `medical.xml` `<Dressing>`, `<Undress>` (`MedicalKnowledge.Dressings.cs`); done on the ward round: `Medical/Rounds/Rounds.Dressings.cs` |
| leaks, repairs, the reactor | `DamageControl` |
| which fuel rod goes in (leftovers first, beside the old one), burning leftovers up, putting pulled rods away | `DamageControl/Reactor`: `ReactorFuel.Pick.cs`, `ReactorFuel.Burn.cs` (`WantsToBurn`), `ReactorFuel.BurnUp.cs`, `ReactorFuel.Stow.cs` |
| who is sent to seal which breached room, and how many (hostiles in or at the room, welders per room, ballast that waits, and the one bot for it in the quiet part of a fight) | `DamageControl/SealGuard` (`SealGuard.Rules.cs`: the pure rules; `SealGuard.Lull.cs`: `calmballast`, 2.26.0; enforced in `TaskSpawner.FixLeaksValidPostfix` and `RepairRules`) |
| a breach the welders don't reach (the beam's real reach, water, foam, welding from outside, telling the crew) | `DamageControl/Repairs`: `WeldReach.Rules.cs` (the arithmetic and the choice), `WeldReach.cs` (the reach a bot is told), `WeldReach.Verdicts.cs` (what is decided and held), `AIObjectiveOutsideWeld`; a weld that makes no progress: `WeldWatch` |
| where things are stored | `Logistics/Storage`: `Storage.Plan.cs` (each kind's main cabinet), `Storage.Home.cs` (`HomeFor`, asked by every put-away path), `Storage.Arriving.cs` (places that are spoken for), `Storage.Slots.cs` (what is room), `Storage.Gather.cs` (gathering), `Storage.Refill.cs` (does a shelf really refill) |
| what a bot carries and who wants it, what tidying gives back | `Logistics/Equipment/CarryLedger*.cs` (entries, claims, orphans, freeing a slot); the fallback reasons: `Logistics/Storage/Tidy.Kept.cs` (`KeptWhy`); the locked sidearm: `Combat/Armory/Sidearm.Lock.cs` |
| where spent tanks, cells, rods and fuel tanks go (refill, recycle, the empties bin) | `Logistics/Empties`: `Empties.Plan.cs` (the one decision), `Empties.Routine.cs` (the daily pass), `Empties.Bin.cs`, `Empties.Recycle.cs` |
| large piles of them by crate; residents who lend a hand (2.23.0) | `Logistics/BulkHaul`, the arithmetic in `Domain/Home/BulkRules.cs`; `Logistics/HomeLoop/StationHands.cs` |
| home upkeep: the overhaul while docked, the upkeep round | `Logistics/Upkeep`; the station's restock (`<Upkeep restock>`, the machines' rows of the balance): `Logistics/Harbor` (`Harbor.Balance.cs`, `Harbor.Spares.cs`); machine swaps: `Logistics/Refuel`; the overhaul's repair hook: `DamageControl/Repairs/RepairRules.Overhaul.cs` |
| escorts: getting ready, following, fighting outside | `Escort/Objective` (the states), `Escort/Order` (the order itself) |
| wrecks, ruins, beacon stations | `Exploration` |
| doors, getting stuck, the way back to the sub | `Navigation`; coming aboard from a wreck or ruin: `Navigation/Return/Stranded.cs`; following into a site from the water: `Exploration/Travel/Travel.Outside.cs`; staying inside near an armed hostile: `Navigation/Return/StayInside*.cs`; an outside edge nobody gets past: `Navigation/Stuck/OutsideEdges.cs` |
| how a CWP trip ended | `Board/Execution/Executor.TripEndings.cs` (`Executor.Trips.EndOf`, `Drop`); the no-silent-replace rule in `Executor.TripGuard.cs` |
| the work board: modes, the tick, the clearing, the backlog line | `Board/Runtime` (`WorkBoard.Compute.cs`, `.Clearing.cs`, `.Backlog.cs`, `.Apply.cs`, `.Settings.cs`); the pure rules: `Domain/Scheduling` (`ClearingHouse*`, `ClearingMatrix*`, `LeaseRules`, `Sequencer*`, `BoardInvariants`) |
| leases (presence, pause, expiry, tether) and how a lease changes a priority | `Board/Leases`; `Board/Execution` (`Executor`, `Executor.Tether.cs`, `KindSpec`); each kind's spec: `App/BoardKinds.cs` |
| who is free (the one test), players seen at work, the 2.20 claims as leases | `Board/Roster` (`Roster.Free.cs`, `Roster.Verdicts.cs`, `PlayerWatch*.cs`, `ClaimBook.cs`); the converted sites: `Work/RosterSweep`; the claims: `DamageControl/*/*.Leases.cs` |
| walking times on the board | `Board/Chart/HullChart.cs`, `Domain/Chart/HullGraph*.cs` |
| the journal and `cwp_board` | `Board/Journal` (`Journal*.cs`, `BoardConsole*.cs`); `cwp_board check`: `Dev/DevTest.LiveCheck.cs` and the `DevTest.*Smoke.cs` it calls |
| personalities: traits, refusals, volunteers, cover, the order answer | `Board/Minds` (`Minds.Orders.cs` for `SetOrder`), `Domain/Mind` (`TraitTable`, `MindRules*`); the lines: `Texts/Lines/Minds.*.xml` |
| a new language (2.24.0) | `Texts/Languages.xml` and its files ([CONTRIBUTING](../CONTRIBUTING.md#adding-a-language)) |
| a new bot line in every language | `Crew/Speech/Lines.cs` (`Lines.Get`), `Texts/Lines/<Pkg>.<Language>.xml` (listed in `filelist.xml`) |
| the translation of a line written as a literal (2.23.1) | `Texts/Lines/Said.<Language>.xml` (F3's: `Texts/Log/`) through `tools/texts.py`; `Foundation/Languages` |
| treat, carry, seek care on the board; caregivers by skill | `Medical/FirstAid/Patients.Publish.cs`, `Patients.Appraise.cs` |
| the CPR runner | `Medical/FirstAid/Resuscitation.Fetch.cs` (the plan), `Teamwork/Assistance/Teamwork.LifeSaver.cs` (the run with the board off) |
| turret, helm, standby and suit leases | `Combat/Turrets/Gunnery.Board.cs`, `Gunnery.Leases.cs`; `Navigation/Helm/HelmWatch.Board.cs`; `Logistics/DivingGear/DivingGear.Board.cs` |
| the reactor's rods (2.27.0: exclusive work of the `Fuel` kind; the warden is gone) | `DamageControl/Reactor/ReactorFuel.Watching.cs` (when), `.Pick.cs` (which rod), `.Job.cs` and `AIObjectiveSwapRod.cs` (the trip, the wait at the reactor), `.Owner*.cs` (who); the arithmetic: `Domain/Fuel/FuelClock.cs` |
| turret firing lanes: crew out of a manned turret's lane, the shot held while crew is in it (2.22.0.2, `<CombatFixes muzzlelanes playerguard turretlane lanerescue>`; 2.22.6.1: from the muzzle, nothing behind the pivot, crew behind a wall not counted, a blocker told to move, `<CombatFixes muzzlefrom lanewall laneshoo>`) | `Combat/Turrets/FiringLanes.cs` (the lanes, the path penalty), `.Muzzle.cs` (2.22.6.1: where the round leaves, the wall test, the bot gunner's gate), `.Guard.cs` (the `TryLaunch` hold, per trigger press, the shoo), `.Crew.cs` (moving out, rescue waits); limb capsules and blast radius: `Combat/CloseCombat/CloseCombat.Shapes.cs` |
| safe scrap | `Logistics/Empties/Empties.Safe.cs` |
| station tanks going home | `Logistics/Empties/Empties.Back.cs` (back trips), `Logistics/Departure/Departure.Home.cs` (taking the sub's tanks along), `Crew/HomeScope/HomeScope.Origin.cs` (the saved tags) |
| what bots know | `Crew/Awareness` |
| what bots say | `Crew/Speech`, and the feature that says it |
| a setting | the feature's `Settings` class, and its notes in `priorities.xml` |
| which methods are patched | the feature's `Register()`; all of them: `tools/patchlist.txt` |
| a test scenario | `tools/devtest/DevTest.Scenarios.cs` (the list) and the file named there |
| what fills the ship's ledger each second, and in which order (2.27.0) | `App/ShipPicture.cs` |
| the ship's ledger, the item buckets, device writes (2.22.0) | `Crew/Ledger` (`ShipLedger`, `ItemScan`, `Actuate`, `PlayerTouch`); the writers: `DamageControl/Assessment/DamageControl.Ledger.cs`, `Logistics/DivingGear/SuitRun.Ledger.cs` |
| the invariant monitors I1, I2, I5 (2.22.0) | `App/Outcomes/Outcomes.Invariants.cs`, `Outcomes.ClockOwner.cs`, `Outcomes.Progress.cs`, `Outcomes.PlayerFirst.cs` |
| the ascend when the sub sinks (2.22.0, `<ShipFixes ascend>`) | `Navigation/Helm/HelmWatch.Ascend.cs`, `HelmWatch.AscendHelm.cs` |
| ballast while sinking, air and pressure on the alert, the air need (2.22.0) | `DamageControl/SealGuard/SealGuard.Sinking.cs`; `Teamwork/SubAlert/SubAlert.Air.cs`; `DamageControl/Dispatch/Dispatch.AirNeed.cs` |
| the home loop, home jobs, rest, `cwp_home` (2.22.1) | `Logistics/HomeLoop` |
| the ship's watch: who has it, what calls him off, his seat (2.27.0) | `Duties/ShipWatch` (`ShipWatch.cs` the role, `.Spec.cs` who takes it), `Domain/Watch/WatchRules.cs` (the numbers and the table), `Combat/Turrets/Gunnery.Seat.cs` (the seat) |
| player requests in chat, deliveries, fabricator help (2.22.1) | `Teamwork/Requests`; the grammar and matching: `Domain/Home/ChatRequest.cs`, `ItemMatch.cs` |
| the players' answers `!buy` `!operate` `!wire`, buying, consent, wiring help (2.23.0) | `Teamwork/Requests/PlayerRequests.Decisions.cs`; `Logistics/Purchase`, `Medical/Surgery/Surgery.Consent.cs`, `Logistics/PowerWiring`; the shared question: `Domain/Home/PlayerQuestion.cs` |
| the take gate, "never a player's things" (2.22.1) | `Crew/Ledger/TakeGate.cs`, `Domain/Home/PlayerFirstRule.cs` |
| stock targets, home crafting, the deconstruct bin (2.22.1) | `Work/StockTargets`, `Domain/Home/StockTarget.cs`; players' runs: `Work/Fabrication/Fabrication.Players.cs` |
| the balance of sub and station (2.26.2), the station's tidying, departure, docked summary (2.22.1) | `Logistics/Harbor`, the rule: `Domain/Home/BalanceRules.cs`; the cleanup spin: `Logistics/Storage/FloorSweep.Harbor.cs` |
| the household list, the station's power and what to buy for it (2.23.0) | `Logistics/HomeLoop` (`Household`, `StationPower`), the rules: `Domain/Home/PowerBook.cs`; the DLC's catalog: `Integrations/HomeAndHarbor/HomeAndHarbor.Catalog.cs` |
| cleaning dirty rooms, burning out vent nests (2.23.0, `<HomeFixes cleaning nests>`) | `Logistics/Cleaning`; the arithmetic: `Domain/Home/DirtRules.cs`; what the DLC says: `Integrations/HomeAndHarbor/HomeAndHarbor.Infestation.cs` through `Foundation/Compatibility/Facts/VentFacts.cs` |
| the casualty state machine (2.22.0, `<CareFixes casualtymachine>`) | `Domain/Machines/CasualtyMachine.cs` (the spec), `Medical/Casualty/Casualty.Machine.cs` |
| a vanilla binding that may drift, the load-time binding line | `Foundation/Compatibility/Compat.cs`, `Bindings.cs` |

## More decisions, and why

- **Objectives instead of direct control.** Bots get vanilla objectives (or subclasses of them) rather than being steered
  directly. Vanilla then still handles interruptions, player orders and emergencies.
- **Text patches have their limits.** Patches mostly find their target by name, so the compiler doesn't notice when it's
  missing or its signature has changed. That's why `check-all.ps1` compares every target, its argument types and the
  names of the injected parameters with the installed game.
- **Two sets of references.** LuaCs compiles mods against the game version it ships, which can be older than the
  installed one. Every check builds against both. Where a signature differs, the call goes through reflection in
  `Foundation/Compatibility/Compat.cs`.
- **Reading what the mod registers.** `patchlist.txt` used to be maintained by hand, and a patch could name the wrong
  class without anyone noticing. Now it's generated from the `Register()` methods, and the check also finds a patch
  whose class and method don't belong together. The compiler accepts that mistake, and the patch then fails to load.
- **Refactoring is checked in the compiled code.** `inspect.ps1 compare` checks whether two builds do the same thing,
  method by method (see [TESTING](TESTING.md#checking-a-refactoring)). The split into submodules in 2.15.0 was checked
  this way: 2361 of 2385 methods were identical, and each of the other 24 is a deliberate change.
- **Deterministic timer offsets, no jitter (D11, 2.22.4).** `Cadence.Due` offsets a timer's first
  due time within its period, in 1/8 s steps, so the timers that use it stop firing on the same frame. No `Random`: rates
  stay exact and a round replays the same. 2.23.1: the timers of one period are placed evenly (the golden ratio's sequence,
  in the order they first run, from a start given by the round's `Level.Seed`; before, a hash of the caller could give several
  the same 1/8 s), and a timer keeps its phase (the next due time is on its own grid, not `now + step`): module ticks come
  only about ten times a second, so timers that once met on one stayed together for the round (13 and 14 due at once on 12-22). Since 2.22.9 (the slicer retired) every `Due` with a step over 1 s gets the offset; steps of 1 s or less and
  `Cadence.DueNow` never do. Only five sites use `Cadence.Due` in 2.22.4 (Armory,
  Husks, the deaths watch, Gunnery, CombatGear); the 127 raw module timers (ratchet R20) got no offset. 2.22.10 moves the
  module timers onto `Cadence.Due`, or `Cadence.DueNow` (no first-run offset) for life-critical modules; a per-object
  back-off stays and is tagged `// R20 instance:` (A-10.1, lint R20, self-check 計時器).
- **Held and Ground states have no timeout (D10, 2.22.4; wording 2.22.10).** Held states (a player's order, downed, docked,
  an enemy vessel nearby) and one Ground state per machine are exempt from the state-timeout rule; every other state is
  Timed (it leaves by its timeout) or Watched (its horizon is an I2 alarm). A Held state names its holder in the spec
  (shown in [docs/generated/MACHINES.md](generated/MACHINES.md)). The enemy vessel's own incident states stay Watched
  (2.22.4 r2a-6): their horizon is an alarm, not a hold. The checker (`MACHINES`, selected by the pre-commit hook when
  `Domain/` changes) holds every spec in `MachineCatalog` to these rules; the departure machine has one Ground (Idle) and
  two Held (Ready and Missing, both held by a player at the helm). Missing being Held deviates from SPEC-2.22.10 §3.3
  (Timed 30 s → Idle), so self-check 出港 (d) covers Checking only (decisionLog G25).
