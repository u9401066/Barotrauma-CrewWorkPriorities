# NOTES-K1 — 2.22.8 FireTeam (for the integrator)

K1 adds no switch, no line id, no LogArea and no file outside its own folders. Everything below is a request for a file
the integrator owns.

```mermaid
flowchart LR
  P[FireFighting.Publish] -->|k offers per burning room| B[Work board]
  B -->|Appraise: FireSafety, fetch seconds, walk| B
  B -->|grant| A[FireFighting.Act → AIObjectiveFireTeam]
  A -->|Measure −width, stall 20 s, abort on escape| E[Actuator end]
  E -->|NoExtinguisher| F[FailMemory on NoGearKey]
```

```mermaid
flowchart TD
  R[Round start] --> L{fireboard latched on?}
  L -->|yes| BD[Board grants the fire team; ClaimBook released]
  L -->|no| OLD[2.20.7 team: RefreshTeam + ClaimBook, // R35 legacy fireboard]
  BD --> SC[火場 self-checks a–c]
  OLD --> RL[Round line notes fireboard off]
```

## 1. Dev live check (Dev/DevTest.LiveCheck.cs, RunGroups)

```csharp
Group("火場", () => FireFighting.SelfCheck(Check), none, failed); // 2.22.8 K1: (a) leases granted by the board, (b) unstaffed has a reason, (c) vanilla loop at 0
```

`FireFighting.SelfCheck(Action<string,bool,string>)` returns at once when the board does not grant the team this round.

## 2. Outcomes

- The round line is `FireFighting.RoundLine()`. It returns null when fireboard is off and nothing was counted. Text:
  `火場：火災 n，滅火隊租約 a（第 2 手 b、第 3 手 c、泡沫 0）；沒人能去 d（原因 k、…）；隊員離開火場 e；拿不到滅火器 g；不是工作板授予的租約 x`.
- The RESULT line gains `fire_leases=FireFighting.RoundLeases` and `fire_unstaffed=FireFighting.RoundUnstaffed`.

## 3. docs/REFERENCES.md rows (cited at the use sites)

| # | Repo | Tag | File / lines | Use site | Kind |
|---|---|---|---|---|---|
| R102 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Barotrauma/BarotraumaShared/SharedSource/Map/FireSource.cs`: GrowSpeed :18, spread interval 5 s :26, spread chance 0.15 :31, growModifier :230, width growth :248, TrySpreadToNearbyHulls :305-317 (spread only through open room-to-room gaps) | `Domain/Ship/FireStake.cs` (SpreadInterval, SpreadTry, DoorwaySeconds, SpreadChance), `DamageControl/Fire/FireFighting.Board.cs` (Read) | derived |
| R103 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `.../Characters/AI/Objectives/AIObjectiveExtinguishFire.cs` GetPriority :29-76 (IsAllowed → HandleDisallowed :31-35; the active-enemy abandon :36-43; the severe-far abandon :62-72, dropped by V1) | `DamageControl/Fire/AIObjectiveFireTeam.cs` GetPriority | derived |
| R104 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `.../Characters/AI/Objectives/AIObjectiveGetItem.cs` :482 (connected subs), :499 (stealing), :506 (DontTakeItems), :765 (CheckItem); `AIObjectiveExtinguishFire.cs` :92-96 (AllowStealing) | `DamageControl/Fire/Extinguishers.Fetch.cs`, `FireFighting.Appraise.cs` | idea only |
| R105 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Barotrauma/Content/Items/Jobgear/Mechanic/mechanic_talent_items.xml` :280-326 (fixfoamgrenade: Throwable, OnBroken Explosion structuredamage −200 + fixfoam particles; no fire effect); FireSource.Extinguish callers: RepairTool, Hull.Extinguish (no callers), HullWaterExtinguish | `DamageControl/Foam/FoamGrenades.Method.cs` (Method(bot, Hull) false) | API/content fact |

## 4. PriorityRules (Work/Priorities/PriorityRules.cs)

No change is needed. Line 243 already zeroes `AIObjectiveExtinguishFires` for `FireFighting.HoldsBack(c)` unless it is an
order. In board mode `HoldsBack` is now true for every FireTeam lease holder (`assigned` = the live holders on published
keys). Line 249 (IsAssigned) keeps its meaning: an assigned hand's own loop is zeroed by HoldsBack, and AIObjectiveFireTeam
is CwpOwned. Self-check (c) proves it in play. `Bands.FireTeam` (59.4) is unchanged; the board's Band is
`max(ruled, FireFighting.Priority)` while the lease's objective runs.

## 5. App/Incidents/Fire.Feed.cs

No speech-key change is needed. The board speaks `fire.team.go` through `IncidentBook.SpeechKey(Fire, hull)` (one per
incident). It speaks `fire.team.more` on `SpeechKey + ":" + slot` and `fire.team.none` (dead letter) on SpeechKey. The
legacy team keeps its `cwpfireteam` line.

## 6. ARCHITECTURE A-list text

- **A-8.1** Fire stake = (people in the room + FireNeighbourShare × people in the rooms an open doorway joins) ×
  p(harm before out) + device lives in reach + FireSpreadLives × spread share × aboard. Here p(harm) =
  fight / (fight + clock), and spread share = P(spread before out) × reached rooms / home rooms, with
  P = 1 − 0.85^((fight − doorway)/5). The offer is Life when someone who cannot leave unaided (down, unconscious, cuffed)
  is in the room, or next door when the fire reaches the doorway within its clock. The second and third hands take
  HandShare (½, ¼).
- **A-8.2** A fire hand stalls after 20 s without the fire's total width shrinking by 1.

## 7. For K4 (seal)

- `FoamGrenades.Method(bot, gap, out seconds)` is the foam method's appraisal: walk (carried) or fetch (stored) + 3 s arm.
- `FoamGrenades.SealAct(gap)` is the actuation: a Single AIObjectiveFoamGrenade, Measure −Open, Done when shut, Abort when
  the leak falls below level 2; OnStop clears the run.
- Errand 11 stops picking only when `weldboard` is latched on and `Dispatch.BoardDecides` is true. Until K4 makes the seal
  board decide, the errand keeps foaming breaches, so nothing is lost between merges.
- `FoamGrenades.ErrandsWhileWeldBoard` counts errand-11 claims made while weldboard is on. The 焊補 self-check should
  expect 0 only while `Dispatch.BoardDecides`.

## 8. Spec deviations (decided in K1)

1. **Foam is not a FireTeam method.** Vanilla's foam grenade cannot put out fire. Its OnBroken effects are explosions
   with structure damage −200 (it repairs walls) and fixfoam particles. `FireSource.Extinguish` is reached only from
   RepairTool (an extinguisher or water spray) and from water in the hull. `FoamGrenades.Method(bot, Hull)` therefore
   always returns false and documents why. The line `fire.team.foam` and the 「改丟泡沫」 Detail line are unused. The
   round line shows 泡沫 0.
2. **`Compat.EnemyIn` does not exist.** AIObjectiveFireTeam inlines vanilla's own test (AIObjectiveExtinguishFire.cs
   :36-43): an active, unfriendly character in the target room abandons the job unless it is an order.
3. **Spec §5 "Extinguishers.cs read-only".** C0 gave K1 the W5 skip. Extinguishers.cs now notes a FailMemory end
   (Taken/Failed) on the job key while ChoreBoard is on. Otherwise it keeps the 2.22.7 `skip` dictionary.

## 9. Integrator chores

- `inspect.ps1 update` was run in the worktree. Re-run it after the merge.
- The I6 and I7 monitors are unaffected. K1 writes no door or reactor.
- R35 in the whole source is now 9 (K1 tagged `// R35 legacy fireboard` twice and `// R35 legacy weldboard` once). The
  ratchet may be lowered at the merge.
