# NOTES-K2 — 2.22.8 DoorJob (for the integrator)

K2 is on branch `wf/K2` on top of C0 (e27769c). This file lists what K2 needs from files it does not own, and what the
settle step takes over. Delete it at the settle commit.

```mermaid
flowchart LR
  P[Publishers: flood, fire, pressure, restore, patrol, rescue, battle] -->|DoorIntents.Want| A[DoorIntents: Pick per door]
  A -->|one DoorJob offer per door| B[Work board]
  B -->|grant| X[AIObjectiveDoor]
  X -->|DoorGate.Press Job| G[DoorGate]
  BD[BattleDoors] -->|DoorGate.Set Battle| G
  G --> D[Door]
  D -->|SetState postfix| T[DoorTouch: real source]
  T --> A
```

```mermaid
sequenceDiagram
  participant Pub as Publisher
  participant Arb as DoorIntents
  participant Board as Work board
  participant Bot as AIObjectiveDoor
  participant Gate as DoorGate
  Pub->>Arb: Want(door, intent, plan) every second
  Arb->>Board: offer (DoorJob, door) when the winner differs from the door
  Board->>Bot: grant (plan.Act)
  Bot->>Gate: Press as Job
  Gate-->>Bot: refused (player touch / not the winner) or pressed
  Arb->>Board: withdraw when the winner changes
```

## 1. Edits outside K2's files (renames only, unavoidable)

`AIObjectiveCloseDoor` became `AIObjectiveDoor` and `AIObjectiveOpenDoor` was merged into it and deleted (spec S9), so the
type name changed at these use sites. No behaviour changed in them.

| File (owner) | Change |
|---|---|
| `App/ObjectiveLabels.cs:57` (integrator) | `AIObjectiveCloseDoor or AIObjectiveOpenDoor => Door` → `AIObjectiveDoor => Door` |
| `DamageControl/Foam/FoamGrenades.cs:281` (K1) | `current is AIObjectiveCloseDoor` → `current is AIObjectiveDoor` |
| `Dev/DevTest.EvacSmoke.cs:81` (integrator) | `OfType<AIObjectiveCloseDoor>()` → `OfType<AIObjectiveDoor>()` |
| `Medical/BuddyAid/BuddyAid.cs:199` (K6) | `new AIObjectiveOpenDoor(...)` → `AIObjectiveDoor.ForStuck(...)` (same arguments) |
| `Medical/BuddyAid/BuddyAid.Doors.cs:36` (K6) | `as AIObjectiveOpenDoor` → `as AIObjectiveDoor` (same members: `PressFailed`, `Moot`, `Door`, `HelpPriority`, `Stuck`, `Side`) |
| `docs/MODULES.md`, `tools/patchlist.txt` | regenerated with `inspect.ps1 update` (patchlist: content unchanged) |

Merge hint: K1 and K6 must keep these two renames when they merge their own versions of the files.

## 2. Ratchets

- R35: K2 tagged its three claim sites `// R35 legacy doorboard`: `DoorControl.Leases.cs` (`new ClaimBook(`,
  `book.Hold(`) and `Doorways.Patrol.cs` (`RosterSweep.Claim(`, errand 23). The whole-source count falls by 3, so lower
  `R35` 12 → 9 at the K2 merge (or to what the merged tree shows).
- R22 and R29: no rise (the new code logs through `Log.Key/Detail` and reads `IncidentBook.Open(Fire|Breach)` instead of
  the old ship flags).
- hotpaths: `DoorIntents.Publish`, `DoorTouch.Saw`, `DoorGate.Press` are free of lambdas, LINQ and `new List<`. Please
  add `DoorTouch.Pressed` (called from the Item.TryInteract prefix on every real press) to `tools/hotpaths.txt`; it is
  clean already (R19 stays 12).

## 3. Dev/ self-check 門 (§10.3) — the accessors (print only on failure)

| Check | Accessor | Fails when |
|---|---|---|
| (a) one writer per door | `DoorGate.TwoWriters`, `DoorGate.TwoWritersSample` | `> 0` (two deciding writers, writer or bot, on one door within 10 s; Traversal and Reflex are left out) |
| (b) no Job write inside a player's touch | `DoorTouch.TouchViolations` | `> 0` |
| (c) lease want = winner | `DoorIntents.Mismatched(now, out string sample)` | `> 0` (a live DoorJob lease whose want differed from the winner for more than 3 s) |
| (d) no write outside the gate | `DoorTouch.Unexplained`, `DoorTouch.UnexplainedDoor` (entity id) | `> 0` (a home door changed with no gate write, press, traced signal or last user; vanilla's status-effect `ShouldBeOpen` and other mods' direct writes also land here) |

Only with `DoorIntents.SwitchOn` (doorboard latched) for (a)–(c); (d) is meaningful either way. The 認領 group's (a)
can read `DoorControl.DoorClaims.Count` (0 expected with doorboard on: `SyncLeases` releases and holds nothing).

## 4. Round line and RESULT

- Round line 門: `DoorIntents.RoundLine()` (null when the board did not decide doors and nothing was seen), in the
  round-end block next to the other areas.
- RESULT: append `DoorIntents.ResultFields()` → ` door_jobs=n door_refused=r door_writers2=k door_src_unknown=u`.
- `Doorways.CrewOpenedClosed` (doors the crew opened during an incident and the patrol shut again) can join the 艙門
  summary or the 門 line if wanted.

## 5. docs/REFERENCES.md rows (number from R102 in merge order; then replace the provisional tags in the code)

| Provisional tag (in code) | Repo / tag | File and lines | Use site | Kind |
|---|---|---|---|---|
| `Ref R-K2.1` | FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb13) | `Items/Components/Signal/Connection.cs` `IsOutput` :54, `LastReceivedSignal` :67, `Recipients` :77, `SendSignalIntoConnection` :372–374 (sets it before the components' ReceiveSignal); `Items/Components/Signal/Signal.cs` `sender` :7, `source` :8, `CreationTime` :11 (Timing.TotalTimeUnpaused) | `Navigation/Doorways/DoorTouch.cs` (`FromSignal`, `Walk`) | API use |
| `Ref R-K2.2` | FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb13) | `Items/Item.cs` `TryInteract` (key hits checked per component), `Characters/Character.cs` Update's focused-item call; `Items/Components/Machines/Controller.cs` `Update` :343–353, `Use` :614–626, `Pick` :726–744 | `Navigation/Doorways/DoorTouch.cs`, `Doorways.Courtesy.cs` `InteractPrefix` | idea only |
| (extend R53) | same | `Items/Components/Door.cs` `Select` :398–404 (no buttons: usable directly), `ShouldBeOpen` :186–198 | `Navigation/Doorways/Doorways.Sides.cs`, `DoorTouch.cs` | idea only |

R53's use-site column also needs `DamageControl/Doors/AIObjectiveDoor.cs` instead of `AIObjectiveCloseDoor.cs`.

## 6. ARCHITECTURE A-list (settle step)

- A-8.4: as the spec (1 s = `Hysteresis.DoorTouchTrace`, depth 6, 32 items; the ring keeps 32 presses; the same user's
  repeated press of the same item only refreshes its time).
- A-8.5: the executor's `StallAfter` is 15 s, measured on site only (the actuator's rule: walking does not stall);
  the measure is "the door as wanted" (0/1) when the plan states none.
- A-8.6: as the spec.
- A-8.9: as the spec, plus: a door with buttons on neither side (a far panel) stays two-way, the safe side.
- New, K2: a door intent lives 2.5 s unless stated again (the patrol states its every 2 s).

## 7. Things K2 did not change on purpose

- BuddyAid's legacy door objective in `BuddyAid.cs:199` (rescueboard off) still runs with doorboard on: its presses are
  `Legacy` writes and always pass. With rescueboard on, the opening is a Life intent (the cut stays a BoardJob).
- The pressure doors and the restores state intents only from inside `BoardJobs.Sources` (as in 2.22.7 they publish
  only while the board's jobs run). With `<BoardFixes jobs="false">` and doorboard on they are silent, as before.
- `HullChart.DoorSide` was already wired to `Doorways.OpenableFrom` in C0; no wiring change was needed.
