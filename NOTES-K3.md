# NOTES-K3 (2.22.4, work package K3: breach and fire incidents)

These are the changes for the integrator to make in files K3 does not own. K3 itself changed no shared signature and added
no setting key.

## 1. priorities.xml, `<IncidentFixes>`: the breach and fire sentences (zh-TW)

Put these in the existing note for `breach` / `fire`:

- `breach`（預設 true）：破洞成為「事故」：每個有已知外破口的艙一件，狀態 察覺 → 沒人管 → 已派 → 處理中 → 已控制 → 恢復 → 結案。
  - 每次轉換都有一行 `[CWP 事故]`（例如「破洞 機艙：察覺 → 已派（DamageDuty Liza）」）。
  - 沒人管、沒說原因、又有人有空時，印一行紅字「沒人派也沒說原因」。
  - 真的沒人能去時，最近知道的 bot 會在無線電喊一次「X 破了洞，現在沒人能去補（原因）」。
  - 損管帳本開始記焊槍燃料：燃料只剩不到兩罐時，補洞工作的成本會把它算進去。
  - 關掉：沒有破洞事故，也不記焊槍燃料（2.22.3 的行為）。
- `fire`（預設 true）：火災成為「事故」：每個已知著火的艙一件，狀態和破洞相同。
  - 有同樣的 `[CWP 事故]` 行、紅字和無線電喊話（「X 著火了，現在沒人能去滅（原因）」）。
  - 艙裡或隔壁有人時，這句算攸關性命，危機時的無線電上限也擋不住。
  - 關掉：沒有火災事故（2.22.3 的行為）。
- 共同說明：「平靜」（IncidentBook.Calm，危機無線電和戰後製作的門檻）從此也看破洞和火災事故。開著的破洞或火災（察覺到處理中）不算平靜。兩個開關都關時，和 2.22.3 相同。

## 2. Board/Runtime/WorkBoard.Voice.cs: one line per event (§9)

When the first critical offer is a seal duty or a fire team on a hull with an open breach or fire incident, the incident's
own line replaces `board.nobody`. Make this change in `SayTruly` (around line 53), before the speaker is chosen for
`board.nobody`:

```csharp
// 2.22.4 (§9): a breach's or fire's own line ("[room]破了洞，現在沒人能去補…") replaces this one: one line per event.
if (firstUnstaffed && IncidentBook.VoicesFor(first)) { return; }
```

(`IncidentBook.VoicesFor(in WorkOffer)` is in `Board/Incidents/IncidentBook.Hazard.cs`, Board layer, so there is no layering
issue.) A smaller alternative is to skip only the `board.nobody` branch, not `board.late`.

## 3. docs/REFERENCES.md: new rows

The numbers continue from R37. K1, K2 and K4 may also claim R37 or later; on a clash, renumber in merge order and fix the
comments that cite them (`Breach.Feed.cs`, `Fire.Feed.cs`, `DamageControl.Ledger.cs`, `Senses.cs` header).

| # | Source | Version | What | Used in | Kind |
|---|---|---|---|---|---|
| R37 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `BarotraumaShared/SharedSource/Map/Structure.cs`: `AddDamage(Character, Vector2, Attack, Vector2, float, bool)` :1184 (runs `SetDamage` on every section it touches); `SetDamage` :1241 (below the leak threshold a section's gap is set to Open 0 and `Remove()`d, :1270-1286, so a welded breach leaves `Gap.GapList`); `WallSection.gap` :24; `SectionCount` :139; `GetSection` :965. `Map/Hull.cs`: `AddFireSource` :736 (a `DummyFireSource` goes to `FakeFireSources`, never `FireSources`); `ConnectedGaps` :181 | `Crew/Senses/Senses.cs` (the gap edges), `App/Incidents/Breach.Feed.cs`, `App/Incidents/Fire.Feed.cs` | derived |
| R38 | Barotrauma 1.15.40.0 (installed game) | 1.15.40.0 | `Content/Items/Tools/tools.xml`: `weldingfueltank` health 200, tag `weldingfuel` (:306); the welding tool's `OnUse` takes `Condition -1.0` per second from a contained `weldingfueltank` (:164) | `DamageControl/Assessment/DamageControl.Ledger.cs` (`WeldFuelLevel`, `WeldBurnPerSecond`) | derived |

R16 (Map/Gap.cs, Map/Hull.cs) is cited again in the feeds, with no new row.

## 4. docs/ARCHITECTURE.md: APPROX

- A22 (the breach and fire incidents' horizons and hold times): add the recovery thresholds.
  - A breach's room counts as recovered when its known water is below 5 %.
  - A fire's room counts as recovered after 30 s with no flame and known oxygen of at least 50 %.
  - Recovered must hold for 10 s before Done (`IncidentRules.RecoveredFor`).
  - A leased welder outside counts as on site within 300 px (about 3 m) of a known outer gap.
- **A25 (new):** one welder burns 0.5 condition points per second (of 100 per tank). Vanilla takes 1 condition per second
  from a tank with 200 health. The welding-fuel stock drains by this for each breach incident in Working
  (`DamageControl.WeldBurnPerSecond`).

## 5. For K2

- `IncidentBook.Open(IncidentKind)` is open Detected..Working with no allocation, for ShipSignalSource's ThreatSeen and
  FloodCrisis (§3.4 use 2).
- `IncidentBook.Calm()` now covers every kind (spec §5 K3 task 3). `ShipModeRules.Quiet` / `ShipMode.Quiet`, described as
  "Calm widened", can now read Calm directly.
- Rule 6: the enemy-vessel and hazard specs cover every pair with `Ignore(ev, why)`. Per the builder's documented meaning,
  that applies in every state where the event has no edge. The only pair ignore is `Ignore(Retired, Vanished, "已結束")`.
  A K2 rule that treats "an event with an edge in one state and a global Ignore" as a conflict would break this design.
  Don't add such a rule, or tell K3.
- No incident spec has a Ground state. EnemyVessel's Assigned/Working/Contained/Recovered are Watched 600/1800/900/900
  (`IncidentMachine.AssignedHorizon` …).
- The current checker gives `MACHINES specs=7 states=50 edges=147 ignored=45 problems=0`.

## 6. For K4

- `Dispatch.WhyUnstaffed(hullId)` and `FireFighting.WhyUnstaffed(hullId)` are read as **declared deferrals** (Deferred).
  They silence both the I1 line and the player line.
  - Return only deliberate reasons: "等抽水", "封住了", "留給玩家", "太危險：第二個傷患風險".
  - Never return a plain "沒人手": a hull with nobody free is exactly what I1 and the incident line report.
- When K4 returns null, K3 falls back to these reasons, in this order:
  - a breach: 玩家在補 → 有人在補（沒有租約） → 損管沒啟動，交給原版 → 損管任務沒走租約 → 壓載艙或氣閘，只影響浮力 → 還不急，交給原版 (the pool's clock is beyond `<Dispatch horizon>`);
  - a fire: 玩家在滅火 → 有人在滅火（沒有租約） → 關門悶熄 → 滅火隊沒走租約.
- `IncidentBook.LeaseOn(kind, hull)` recognises a seal lease as a DamageDuty lease whose offer `Needs` has
  `WorkNeeds.Welder`. It must be sited in the hull, keyed on it, or have an objective that aims at an outer gap of it.
  Keep `WorkNeeds.Welder` on seal offers (Dispatch.Board.cs:241, Dispatch.Leases.cs:157).
- The regression counters (`Dispatch.RegressionLine`, §3.4 use 3) can read the Breach states: `IncidentBook.State`,
  `Entered`, `CountIn(kind, state)`, `Counts(kind)`.

## 7. Files outside the C0 list

These are new files inside K3's own folders. No file of another package was edited.

- `CrewWorkPriorities/CSharp/Shared/Board/Incidents/IncidentBook.Hazard.cs` (Board/Incidents/* is K3's). It keeps
  IncidentBook.cs under 400 lines.
- `CrewWorkPriorities/CSharp/Shared/App/Incidents/HazardIncidents.cs`: what the two feeds share and the player line.
  - It is not named `Hazards`: `Exploration/Hazards/Hazards*.cs` already declares `Hazards`.
- `docs/MODULES.md` was regenerated by `inspect.ps1 update` (not edited by hand). Regenerate it at the merge.

## 8. Settings, labels, ModuleList

- No new setting key and no new label. The switches `IncidentFixes breach` and `fire` already exist from C0.
- No ModuleList change.
  - `Breach.Reset`, `Fire.Reset` and `HazardIncidents.Reset` run from `Outcomes.ResetClocks` (the Outcomes module's round reset).
  - `IncidentBook.Reset` also clears the hazard counts.
