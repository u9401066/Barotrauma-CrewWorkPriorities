# NOTES-K3 (2.22.3: pressure evacuation and keeping dry rooms dry)

K3 package notes for the integrator. Scope: SPEC-2.22.3 §3.8, §3.9, §5 (K3), §6–§8.

## Files changed (all owned by K3)

| File | What |
|---|---|
| `Logistics/DivingGear/SuitRun.Evac.cs` | C0 stub -> evacuation episodes: EvacDue (DueNow), player-order hold, Start (Life lease swap, `Preempted` reason 撤離), too-late detection, counters, `EvacRoundLine`, `Evacuations()` for the smoke check, `RouteCrosses` for the door module. |
| `Logistics/DivingGear/SuitRun.cs` | `Plan.Dest`, `Plan.Route` (gaps of the planned way), `Urgent` also while Evacuating, Reset/Tick clear episodes. |
| `Logistics/DivingGear/SuitRun.Plan.cs` | per bot: DueNow -> Episode -> Commit or `Shelter(..., evac)` -> Chart -> EvacTick; Shelter's `evac` flag (skip own room, prefer rooms reached before they turn deadly). |
| `Logistics/DivingGear/SuitRun.Rooms.cs` | `Leg.Via` (gap of each leg), `KnownLethal`, `CrewPressure` (crew-known views for the door module). |
| `Logistics/DivingGear/DivingGear.Board.cs` | an evacuee's suit trip: clock = room's lethal clock, explicit Life stake (1 life, walk-out seconds), never deferred while EvacDue. |
| `DamageControl/Pressure/PressureDoors.cs` | C0 stub -> module 撤離關門 (Reset), Update, Decide, HoldsOpen, HolderOf, Handles, HeldDoors, RoundLine. |
| `DamageControl/Pressure/PressureDoors.Compartments.cs` (new) | compartments (BFS over open room-to-room gaps from seeds), boundary doors, dry parts, Ship lives (A15), dry clock. |
| `DamageControl/Pressure/PressureDoors.Players.cs` (new) | player door touches, occupants, hold-open (way out), D3 (player -> no job, shout). |
| `DamageControl/Pressure/PressureDoors.Jobs.cs` (new) | the 關門保乾 board jobs: Offer, Appraise, Act, StillClose, Ended (MarkShut, line). |
| `DamageControl/Doors/DoorControl.cs` | allowance: held door -> Withdraw its job; flood rule skips `PressureDoors.Handles`; `Assigned`, `Cooling`, `MarkShut`. |
| `DamageControl/Doors/DoorControl.Fire.cs` | allowance: `ReopenedShutDoor` (another bot/sensor reopened -> close again after the short wait; a player -> the 45 s wait); fire loop skips held doors. |
| `Texts/Lines/Ship.{English,TraditionalChinese,SimplifiedChinese}.xml` | `cwpline.ship.evac.going`, `.evac.ordered`, `.evac.door.shout`, `.evac.door.closing`, `cwpline.ship.door.between`. |
| `Dev/DevTest.EvacSmoke.cs` | C0 stub -> the 撤離 self-check (5 checks, §8.3). |

`AIObjectiveAirPocket.cs` needed no change. `docs/MODULES.md` was regenerated locally by `inspect.ps1 update` (not part of the deliverable; regenerate at merge). `tools/patchlist.txt` is unchanged (K3 adds no patch).

## REFERENCES rows (continue after R32)

| Id | Repo | Tag/commit | File | Use site | Kind |
|---|---|---|---|---|---|
| K3-A | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `BarotraumaShared/SharedSource/Characters/AI/Objectives/AIObjectiveManager.cs` (`CurrentOrders` :79, `CurrentOrder` :83, `ForcedOrder` :95); `Characters/AI/Order.cs` (`IsDismissal` :522, `OrderGiver` :534); `Characters/Character.cs` (`IsPlayer` :175, `IsBot` :186, `SelectedBy` :1039, `IsIncapacitated` :1156, `IsUnconscious` :1178, `PressureTimer` :1290, pressure damage :3884–3918) | `SuitRun.Evac.cs` (PlayerOrder, too-late), `PressureDoors.Players.cs` (Counts, occupants) | API use (derived reading only) |

Already-registered rows cited at the use sites: **R26** (Hull `LethalPressure` :277, Gap room-to-room/`Open`/`ConnectedDoor`, Character pressure) and **R27** (Door.cs: `lastUser` :67/:391/:868, `IsOpen` :175, `IsClosed` :200, `PredictedState` :137, `BotsShouldKeepOpen` :248, toggle cooldown :370, `PushCharactersAway` :725 called at :494/:563).

## Approximations

- **A15** `Weights.FloodSpreadShare` .05 (C0): Ship stake of a close job = .05 × people in the dry part + DeviceLives of the dry part.
- **A16** `evacmargin` 15 s: evacuation starts when (crew-known seconds to lethal) − (walk-out) < margin.
- **A17** `PressureDoors.PlayerRadius` 300 px and `TouchSeconds` 10 s (D3).
- Also labelled in code (no new A number): `WetPercent` 70 (a room this full is "wet": joins a compartment, never a dry side); `DoorwayRange` 150 px (anyone this near the door aborts the close).

## Deviations from the spec text (each in the safer direction)

1. **Lease release on Start keeps Pinned leases** (the bot's own needs), not "every lease but SuitUp". A pinned need lease is the bot's own life/need; releasing it would not help the run and the run objective (EscapePriority 96) outranks it anyway.
2. **Occupants include unconscious but alive people** (spec: "conscious"). Someone who can still be carried out is never shut in.
3. **D3 shout only for an unprotected player inside the compartment** (the wet side). Any player (suited or not) in the compartment, within 300 px of a boundary door on either side, or who used the door in the last 10 s blocks that door's job (noted once in F3), but only the unprotected one inside is shouted at (`ship.evac.door.shout`, 30 s).
4. **Wet rooms (≥70 % water, e.g. flooded airlocks) are part of compartments, never dry sides.**
5. **Compartment seeds use crew-known pressure** (`SuitRun.KnownLethal` < doorhorizon or `CrewPressure` > 0), not raw `LethalPressure`: bots do not act on what the crew cannot know.
6. **EvacDue** needs a finite crew-known lethal clock for the bot's room, or a running `PressureTimer`, or `LethalPressure >= 80` (crushing now).
7. **A risky way out** (HazardMap block, or risk over the Life cap for 1 life) marks the episode Risky: the 2.22.2 rules apply for it and an F3 detail line says why.
8. **Only late rooms available:** the best one is still taken and the reason is recorded (`NoDest`), so the smoke check does not flag it.
9. **Transient close aborts** (someone in the doorway, a player near) end through `stillNeeded` -> Abandon; `Ended` then clears FailMemory (Revoked) so the door is offered again next second instead of a 60 s cooldown.
10. **Board jobs off:** closeable boundary doors go to DoorControl's own flood rule; held doors are always skipped either way.
11. **Player door touches** are polled once a second from `Door.lastUser` plus open-state changes (no new patch).
12. Round lines: C0 wired "撤離" and "關門保乾" as two OpsRoundLines entries; together they read as §8.2's one line.

## Open questions / unverified until it runs in game

- Whether `Door.lastUser` is set for every player use path in MP (it is set in `ToggleState` and in `ReceiveSignal` from a button; a player opening by hand goes through `ToggleState` server-side). A missed touch only costs the 300 px radius check.
- Timing of the evac line against `ship.pressure.room.now` (A12) depends on SubAlert's crew-known pressure view matching SuitRun's (same source: `roomStates`).
- Self-check 3 (nobody inside when a close job is active) can trip within the 1 s between a person walking back in and the next Decide; the 3 s settle covers check 4 only. If it shows up in play, it is a timing artefact, not a shut-in (StillClose aborts every frame).

## Settings

No new setting. Uses only the C0 switches: `<ShipFixes evacuate="true" evacmargin="15" pressuredoors="true" doorhorizon="120">`. All four Applies Now (read every second); no NextRound/NextLaunch setting in K3.

## Requested integrator edits

None required. Text for docs/CHANGELOG/REFERENCES is in the K3 hand-back report. The grep check A8 (`ErrandSource.PressureDoor` only in `DamageControl/Pressure`) should ignore comments: `App/BoardKinds.cs:41` mentions it in a C0 comment.

## Compare

`tools/work/compare-K3.txt` (git-ignored; copy in the scratchpad `v2223/k3/`): 153 differences against C0 (gone 1, new 134, changed 18), all explained.
