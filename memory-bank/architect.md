# Architecture (summary)

> 中文摘要：CWP 架構的摘要：六層（Domain < Foundation < Crew < Board < 功能 < App/Dev）、工作板、船的領域和狀態機、畫格驅動，以及資料存在哪裡。細節看 `docs/ARCHITECTURE.md`。

The full description is [docs/ARCHITECTURE.md](../docs/ARCHITECTURE.md); the layer rules are checked from
`tools/structure.txt`. Update this file and `systemPatterns.md` on every architecture change.

## Layers

A folder uses its own layer and the ones below it, never above. The few calls upwards are delegates connected in
`App/Wiring.cs` (for the board: `App/BoardKinds.cs`, `App/RosterClaims.cs`). There are no exceptions in `structure.txt`.

| Layer | Folders | Holds |
| --- | --- | --- |
| 6 App / Dev | `App`, `Dev` | Plugin, `ModuleList` (order matters), wiring, reports; test harness and `cwp_board check` |
| 5 Features | `Work`, `Teamwork`, `Combat`, `Medical`, `DamageControl`, `Logistics`, `Escort`, `Hauling`, `Exploration`, `Navigation`, `Duties`, `Integrations` | What the bots do; publish work and ask for leases. `Integrations`: one adapter per other mod |
| 4 Board | `Board` | Feed, roster, leases, executor, hull chart, minds, journal, `cwp_board`; ship domains (`Board/Domains`) and tracked machines (`Board/Machines`) |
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

- **Start-up:** `Wiring.Connect` hands `ModuleList` to the engine; `Modules.PatchAll` installs patches (a missing vanilla
  method skips only its own patch); `Config.Load` reads the settings once all mods are loaded.
- **Each round:** `Modules.ResetAll`; the compatibility report; `cwp_board check` about 60 s in.
- **Each second:** the frame driver (`FrameDriver`, 2.22.4) runs 8 phases, one per server tick, with a 6 ms frame cap:
  item snapshot, situation, damage control, domains and incidents, ship mode, board compute (roster, hull chart, feed,
  leases, minds, clearing, sequencer, invariants), outcomes. Decide, then apply: `WorkBoard.Compute` only queues;
  `WorkBoard.Apply` changes a bot's objectives at the start of its next sort.
- **Ship model (2.22.0+):** 14 domains x 5 stages (prepare, detect, respond, recover, report), ledger of countdowns and
  stocks, invariant monitors I1-I8, `ShipMode` (L0), `BotStates` (L3), incidents (`IncidentBook`: enemy sub, breach,
  fire, casualty), recovery checklists.
- **Client:** the settings window (2.22.3) lives only in the client build; servers and clients without CWP never see it.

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
  G -->|yes| G1["caught per feature, counted in cwp_status;<br/>WorkBoard.Guard falls back (until 2.22.9)"]
  G -->|no| H["WorkBoard.Apply at the bot's next sort"]
  H --> I["vanilla runs the objective"]
```

## Where state lives

- In memory only, cleared each round (`Modules.ResetAll`), except: the combat-gear tag `cwpcombatgear` on worn armour,
  blood types per campaign (never written under the test flag), and from 2.22.7 the D8 consumption file on the host.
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

- 2.22.8 (built): W4/W5 leftovers and I6 at sea are done. `ClaimBook` is kept for the legacy switches and P2 (D-8.17;
  lint R35 is 0 outside the legacy tags).
- 2.22.9: `ClaimBook` goes with the legacy switches; the lease is then the only record of who does what. The owner's
  rod swap folds into `AIObjectiveSwap` (D-8.32).
- 2.22.9: the legacy fallbacks and restore switches go (D1); a guarded fault returns that work to vanilla. The wave-2
  features' private trip tables fold into the board job (D-7.2, from the 2.22.7 review).
