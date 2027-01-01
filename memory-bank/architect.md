# Architecture (summary)

> 中文摘要：CWP 架構的摘要：六層（Domain < Foundation < Crew < Board < 功能 < App/Dev）、工作板、船的領域和狀態機、畫格驅動，以及資料存在哪裡。細節看 `docs/ARCHITECTURE.md`。

The full description is [docs/ARCHITECTURE.md](../docs/ARCHITECTURE.md); the layer rules are checked from
`tools/structure.txt`. Update this file and `systemPatterns.md` on every architecture change.

## 2.28 integration review

[Emergency handoffs](../docs/design/2.28-EMERGENCY.md) use the board's existing coverage query. The injury log owns combat evidence. The NT adapter owns the effect signature and the effective suture and drainage tables. The [offline tool](../tools/careplan/README.md) cannot assign a bot, register runtime code or deploy a plan.

| Area to review next | Keep the decision here | Share these facts | Regression before migration |
| --- | --- | --- | --- |
| Battle stations | `Combat/Turrets/Gunnery.Posts.cs` | Report the requested count independently from the whole boat and use active reserves for both lists and totals | Four guns, one requested, ammo in transit, a parked reserve |
| Escort supplies | `Escort/Objective/AIObjectiveEscort.KitNeeds.cs` | A read-only kit query for the team view, with compatible ammunition, scooter, cutter and fitted fuel | A timeout permits assembly while a missing item stays visible. Reading twice leaves equipment untouched. |
| Clinic | `Medical/Surgery/Surgery.Supply.cs` | Missing resources for each operation, including shared opening and closure | With two operations, the clinic must identify which one needs drainage. |
| Add-on diagnostics | `Foundation/Compatibility/Bindings.cs` | Group contract findings by owner | Reloading one adapter leaves a second adapter's warnings intact. |
| Crew goals | `Board/Feed` and incident history | Group by patient and role while retaining independent assignments | A pickup or a disappearing offer cannot certify recovery. |

## Layers

A folder uses its own layer and the ones below it, never above. The few calls upwards are delegates connected in
`App/Wiring.cs` (for the board: `App/BoardKinds.cs`, `App/RosterClaims.cs`). There are no exceptions in `structure.txt`.

| Layer | Folders | Holds |
| --- | --- | --- |
| 6 App / Dev | `App`, `Dev` | Plugin, `ModuleList` (order matters), wiring, reports; `cwp_board check` (the test harness is in `tools/devtest`) |
| 5 Features | `Work`, `Teamwork`, `Combat`, `Medical`, `DamageControl`, `Logistics`, `Escort`, `Hauling`, `Exploration`, `Navigation`, `Duties`, `Integrations` | What the bots do; publish work and ask for leases. `Integrations`: one adapter per other mod |
| 4 Board | `Board` | Feed, roster, leases, executor, hull chart, minds, journal, `cwp_board`; the ship's mode (`Board/Ship`) and tracked machines (`Board/Machines`) |
| 3 Crew | `Crew` | Situation (`WorldState`, `ShipFacts`), `Awareness`, `Speech`, `Lines`, the ship ledger (`Crew/Ledger`) |
| 2 Foundation | `Foundation` | Module engine, settings and profiles, item catalog, `Compat`, `OurTeam`, `Fixes`, `Audit`, `Perf` |
| 1 Domain | `Domain` | Pure rules on plain values: work keys, admission, `ClearingHouse` (Hungarian), sequencer, hull distances, minds, fuel clock, ship model, state machines |

**Which parts own what, and where does data cross from the game into CWP and back?**

```mermaid
flowchart LR
  subgraph Game["Barotrauma + LuaCs"]
    V["vanilla objectives<br/>AIObjectiveManager"]
    T["think hook / roundStart"]
  end
  subgraph Files["Files on the host"]
    P["priorities.xml<br/>(defaults)"]
    S["ModConfigs/CrewWorkPriorities/settings.xml<br/>(overrides)"]
    M["medical.xml, Integrations/(mod)"]
  end
  subgraph CWP["CrewWorkPriorities/CSharp/Shared"]
    F["Foundation: Config, Compat, OurTeam"]
    C["Crew: WorldState, Awareness, ShipLedger"]
    B["Board: WorkFeed, Leases, ClearingHouse, Journal"]
    X["Features: Medical, DamageControl, Logistics, ..."]
    A["App: ModuleList, Wiring, FrameDriver"]
  end
  P --> F
  S --> F
  M --> X
  T --> A --> C
  X -->|"WorkFeed.Publish"| B
  B -->|"lease"| X
  B -->|"Executor / WorkBoard.Apply"| V
  B -->|"journal lines"| F3["F3 console: [CWP 工作板] ..."]
```

## Runtime

The board console reads progress through feature delegates registered in `BoardKinds`. An external provider declares its reservation and admission queries in `Facts`. The host consults them without handing over the board or adding a second scheduler.

- **Start-up:** `Wiring.Connect` makes the crew's state objects (`Crews`) and hands `ModuleList` to the engine; `Modules.PatchAll` installs patches (a missing vanilla
  method skips only its own patch); `Config.Load` reads the settings once all mods are loaded; then `WarmUp` compiles CWP's methods on two
  background threads (2.26.0, server or single player).
- **Each round:** `Modules.NewRound` (2.26.0): every module's `Release` and `Reset`, new `CrewState` objects, every `Begin`; the compatibility
  report. The self-check runs by itself at the round's end only (`<Board livecheck>`, G57).
- **Each second:** the frame driver (`FrameDriver`, 2.22.4) runs 8 phases, one per server tick, with a 6 ms frame cap:
  item snapshot, situation, damage control, domains and incidents, ship mode, board compute (roster, hull chart, feed,
  leases, minds, clearing, sequencer, invariants), outcomes. Decide, then apply: `WorkBoard.Compute` only queues;
  `WorkBoard.Apply` changes a bot's objectives at the start of its next sort.
- **Ship model (2.22.0+):** ledger of countdowns and stocks, filled and answered by the eleven calls of `ShipPicture` (2.27.0),
  invariant monitors I1-I8, `ShipMode` (L0), incidents (`IncidentBook`: enemy sub, breach,
  fire, casualty), recovery checklists.
- **Client:** the settings window (2.22.3) lives only in the client build; since 2.25.2 also as a page of the game's Settings > Mod
  Settings (`App/Settings/ModSettingsTab`). In the main menu CWP's code doesn't run: LuaCs shows what `ModConfig.xml` declares
  (`Config/MainMenu.xml`, at most 100 settings, generated), and `MainMenuStore` carries a change into `settings.xml`.
- **Which rounds (2.25.2):** `App/RoundGate` decides before the round is made whether CWP runs (off in PvP and the tutorials,
  `PlayMode.LeftAlone`); `App/RoundClose` runs the round's end once, however the round is left; `CampaignSave` writes the trip and the
  consumption with vanilla's save.
- **Languages (2.25.2):** the bots speak in the server's language; `SpokenLines` swaps the text where vanilla sends a chat message to
  one client. A line keeps its literal and values (`LineText`, `PhraseBook`), its translation is keyed by the literal's own words.
- **Players (2.25.2):** `Crew/Identity/Players` (present, able, helpless) and `Party` (who is out together) are asked by everything that
  guards, asks or tells a player; `Speech.Tell` is the one way to say a line to one player.
- **Under fire (2.25.2):** `Domain/Ship/FightRepair` forecasts every split of the hands between guns and leaks; `Gunnery.Balance` feeds it and
  tells the gunnery plan, the roster (`KeptAtPost`), the sealing order, ammunition and power.

**In what order does one second of CWP run, and where does it stop?**

```mermaid
flowchart TD
  A["think hook"] --> B{"slicer on?<br/>RuntimeFixes slicer"}
  B -->|yes| C["FrameDriver: one phase per tick"]
  B -->|no| D["2.22.3 chain: WorldState.Refresh"]
  C --> E{"phase over budget<br/>3 s running?"}
  E -->|yes| E1["F3: [CWP 效能] 相位…超過預算 (I8)"]
  E -->|no| F["WorkBoard.Compute: roster → clearing → grants"]
  D --> F
  E1 --> F
  F --> G{"feature hook throws?"}
  G -->|yes| G1["caught per feature, counted in cwp_status;<br/>WorkBoard.Guard hands a failing kind to vanilla"]
  G -->|no| H["WorkBoard.Apply at the bot's next sort"]
  H --> I["vanilla runs the objective"]
```

## Where state lives

- In objects, one per class and crew (`Crews.Now`, 2.26.0): `CrewState` lives for a round, `SessionState` from load to unload; static fields hold
  only what is there once ([2.26-CREWS](../docs/design/2.26-CREWS.md)). Nothing of it is kept on disk, except: the combat-gear tag `cwpcombatgear` on worn armour,
  blood types per campaign (never written under the test flag), from 2.22.7 the D8 consumption file on the host, and from 2.25.2
  `routes.xml` (bad stretches of our own subs), `language.txt` and `player-languages.txt` in `ModConfigs/CrewWorkPriorities`, and the
  cabinet tags `cwphome:<kind>`, `cwphomeset`, `cwphomeonly` in the sub's save. The sub's waypoints are never saved changed.
- Settings: `priorities.xml` holds defaults; user overrides in `ModConfigs/CrewWorkPriorities/settings.xml`, so updates
  never overwrite user edits.
- Logs: the game's console logs; `tools/digest.py` summarises them.

## The executor (2.22.7)

- `Executor.Trips` (Board layer; the 2.22.6 `Managed` moved down from `Work/Scheduling`) is the one trip table. A trip that
  does not outrank the bot's current CWP trip is refused (`TripGuard`), never silently replaced; `Actuator.Begin` does not
  re-add a refused objective. An actuator interruption is recorded as Preempted, not as the bot giving up.
- Upward delegates wired in `App/Wiring.cs`: `Executor.Trips.Forget = TaskSpawner.Forget`,
  `Executor.Trips.DamageActive = () => DamageControl.Active`, `BoardJobs.LegacyClaim = RosterSweep.Claim` (the 2.22.6
  errand claim for a legacy run when `jobswave2` is off). `BoardJobs.Sources` gains the logistics kinds in
  `App/BoardKinds.Logistics.cs`; the Home & Harbor adapter declares `HomeFacts` from `Integrations/`.
- The stock ledger (`Logistics/Stock`) is the one source of stock targets at sea and in port; `ItemIndex` is gone
  (readers use `ItemScan`).
- 2.22.8: one owner per device. FireTeam, DoorJob, the reactor owner (`ReactorFuel.Owner*`, `WorkKind.Fuel`), one
  Seal key per breach and PowerFeed are board offers; `DoorGate` is the only door writer and the reactor controls have
  one writer (inspect rule CWP120, I7). New upward delegates wired in `App/Wiring.cs` (D-8.41):
  `HullChart.DoorSide = Doorways.OpenableFrom` (Board reads which side of a door can open it) and
  `WorkBoard.QuietPosts = BoardKinds.StockQuietPosts` (the ledger's Announce rows as quiet dead letters).
  `BoardJobs.Sources` gains `Teamwork.HelpJobs` and `PowerFeed.Batteries`.

## Planned changes

- 2.27.0 (G60): the improved edition. New shared parts: lines as families with several wordings and an owner by trade, the crew's book of facts
  (kept with the campaign), one table of job kinds, one budgeted sweep for the crew-wide timers.
- 2.28.0 (G55, G56): a second crew (an enemy crew, the other PvP team) on the same engine: a crew object that "ours" is asked of, every entry
  from the game says whose it is, what is there once runs once for the world, events tagged with whose they are and who knows of them.
- `ClaimBook` and the rod swap outside `AIObjectiveSwap` go with the kept restore switches (D-8.17, D-8.32), which are undecided.
