# NOTES-K4: 2.22.3 work package K4 (power diagnosis, labels, label tools)

Base: C0 d7ba463 on dev-2.22. Branch wf/K4. SPEC-2.22.3 §3.10, §5 K4, §6–§8.

## What K4 delivers

| File | What |
|---|---|
| `DamageControl/Assessment/DamageControl.Starved.cs` | From the C0 stub: the tick, `IsStarved` (moved from Incidents), `IsImportantLoad`, the cause (`Classify`, `SupplyHasSource`), the `[CWP 電力]` change line, `CauseOf`, `StarvedNow`, the round line, and the live check's read-outs (`StarvedFresh`, `StarvedAtTick`, `StarvedEvidence`). |
| `DamageControl/Assessment/DamageControl.StarvedWalk.cs` | **New file outside the §5 list** (same `DamageControl` partial class; split off so Starved.cs stays under 400 lines): the physical walk (`WalkFrom`), the first blocker (`FirstBlocker`), `Broken`, `IsSource`. |
| `App/Incidents/Incidents.Rooms.cs` | `Starved(Powered)` now calls `DamageControl.IsStarved` (same expression). |
| `App/Domains/PowerDomain.cs` | Detect/Report notes with `<ShipFixes starvedwhy>`; Detect's count adds `DamageControl.StarvedNow`. Off: 2.22.2's cells exactly. |
| `Dev/DevTest.PowerSmoke.cs` | The live check group 電力 (§8.3). |
| `Texts/Settings/Labels.{English,TraditionalChinese,SimplifiedChinese}.xml` | 1209 tags each: 716 `cwp.setting.<key>`, 359 `.desc` (every Bool and root attribute), 93 `cwp.section.*`, 9 `cwp.tab.*`, 32 `cwp.choice.*`. |
| `tools/inspect/Settings.cs` | `inspect settings <source> <out.tsv>`: the static key list (§3.1 item 4). |
| `tools/settings_labels.py` | The label checker (§5 K4 item 4). |

`DamageControl.Power.cs` is **not changed** (see "Decisions" 2).

## Decisions and deviations (for review)

1. **New file `DamageControl.StarvedWalk.cs`.** Outside the §5 list but inside K4's scope (the same partial class as the stub).
   Unavoidable: Starved.cs with the walk would pass 400 lines.
2. **No reuse of `DamageControl.Power`'s `GridKey`/`Join`/`Root`.** Those join vanilla grid objects through a static
   `gridParent` map that `ScanSupplyPaths` clears and rebuilds on its own schedule; sharing it would change when that map is
   valid. The diagnosis also needs per-connection wires, not grids: vanilla leaves a dead or tripped item out of every grid
   (`Powered.ValidPowerConnection`, Powered.cs:703), so the first blocker on the shortest way to a source can only be found
   by walking `Connection.Recipients` (Connection.cs:77, :233). So Power.cs keeps its meaning and visibility untouched.
3. **Detect shows a count, not the cause counts.** CWP200 requires a stage note to be a string literal, so the per-cause
   counts are in the `[CWP 電力]` lines and the round line; the Detect cell's number is the ledger writes plus the important
   loads starved at the last tick (`StarvedNow`). The spec's "the round's `StarvedLoads`" names no existing field; nothing
   was added to Outcomes (integrator-owned). If wanted, `Outcomes` can read `DamageControl.StarvedNow`.
4. **New round without a reset hook.** `DamageControl.Reset` belongs to the integrator, so the tick starts over when
   `WorldState.RoundStart` changes. Optional at merge: call a reset from `DamageControl.Reset`; behaviour would not change.
5. **`brokenlink` is a condition percentage** (`ConditionPercentage <= brokenlink`, plus `Condition <= 0` always). Vanilla's
   junction boxes, relays and batteries have MaxCondition 100, so this equals the spec's `Condition <= brokenlink`; for a
   modded item with another MaxCondition the percentage keeps the setting's meaning. The label says "(%)".
6. **A reactor found broken on the way is SourceDown**, not BrokenLink (the source itself is down). A broken battery or
   junction box or relay is BrokenLink, as §3.10 says.
7. **"Live grid has a source"** means the load's grid, or a grid feeding it through a relay that conducts now (on, not
   tripped, not broken), holds a real source. Vanilla's relay output always flags itself as a source
   (RelayComponent.cs:184 `return -1`) and so is always in `PowerSourceGroups`; relays are therefore not counted as sources.
   `PowerSourceGroups` members that are not `PowerTransfer` count (V27). A battery output is a source only with charge
   (PowerContainer.cs:236), so an empty battery behind a closed relay is SourceDown through the grid's power, as intended.
8. **Walk cache.** Vanilla keeps no grid version number; a grid gets a new random id on every rebuild (Powered.cs:403), so
   the cache key is a signature of `Powered.Grids`' keys (count, xor, sum), and a walk is redone at most every 3 s per load.
   The starved set is not in the key: the walk is physical and does not depend on it. Bounds: 400 connections per walk,
   32 grids through relays (not vanilla numbers; past them the cause is 不明).
9. **When a line is said.** A cause is said once it has held 2 s (a starting pump dips the voltage) and never in the
   round's first 10 s (§3.10). A load not starved for 10 s is forgotten; starving again is a new episode with its own line.
10. **Round line** counts each load once, under the latest cause said for it this round.
11. **Incidents** keeps its own trace-only line with the switch off and on (§6: "Incidents keeps its old trace-only line").
12. **Choice tags.** `cwp.choice.<value>` with a space in the value written as `_` (XML tags can't hold spaces):
    `traditional chinese` → `cwp.choice.traditional_chinese`. **K1 must look up `"cwp.choice." + value.Replace(' ', '_')`.**
    Section tags are written in lower case (`cwp.section.shipfixes`); Barotrauma's text identifiers are case-insensitive.
13. **Module `enabled` rows** are labelled "Enabled / 啟用 / 启用" (the section header names the module); their `.desc`
    names what the module does.

## Approximations

- **A18** (as in the spec): overload when `GridInfo.Load > GridInfo.Power × 1.02`; "source down" when the live supply's
  power is under 1 kW. Both are in `DamageControl.Starved.cs` (`StarvedOverload`, `SourceDownPower`) and the live check
  (`PowerSmokeDown`).
- Not approximations of the game, only bounds: `WalkLimit` 400, `MaxSupplyGrids` 32, `StarvedSettleCause` 2 s,
  `StarvedSettleRound` 10 s, `StarvedForget` 10 s, `WalkEvery` 3 s.

## REFERENCES rows (for docs/REFERENCES.md; R28 is already there)

- **R28, amend the use-site column:** `DamageControl/Assessment/DamageControl.Starved.cs`, `DamageControl.StarvedWalk.cs`,
  `Dev/DevTest.PowerSmoke.cs` (2.22.3, K4). Lines used at v1.15.40.0 (0d8280eb13): Powered.cs:68 `PoweredList`, :75 `Grids`,
  :125 `MinVoltage`, :160 `Voltage`, :403/:415 `PropagateGrid` (random id, follows `Recipients`), :434 and :703
  `ValidPowerConnection` (Condition > 0, `CanTransfer`, direction unless junction box/docking port), :496/:528/:568
  `PowerSourceGroups`/`AddSrc`, :768–773 `GridInfo.Load/Power`; PowerTransfer.cs:97 `CanTransfer`; RelayComponent.cs:74
  `IsOn`, :184 (relay output is always a source); PowerContainer.cs:236 (battery output a source only with charge);
  Connection.cs:77 `Recipients`, :233 `RefreshRecipients`.
- **R21, amend the use-site column:** add `Dev/DevTest.PowerSmoke.cs` (`Submarine.GetItems`, 2.22.3 K4).
- **R33 (new):** Barotrauma 1.15.40.0 (installed game) | `Content/Texts/SimplifiedChinese/SimplifiedChineseVanilla.xml`,
  `Content/Texts/TraditionalChinese/*Vanilla.xml` (entity names: 潜水服, 反应堆, 声呐, 接线盒, 等离子切割器, 解构仪,
  健康扫描仪, 氧气罐, 画皮) | `Texts/Settings/Labels.SimplifiedChinese.xml` (2.22.3, K4) | idea only (term lookup; no text
  copied) | Terms: R5.

## Settings: Applies evidence

No new switch; K4 reads C0's two. Both are Applies **Now** (C0's SchemaLayout already says so):
- `shipfixes.starvedwhy`: read on every tick (`DamageControl.StarvedTick`, Starved.cs:104) and on every Detect/Report
  (PowerDomain.cs); off clears the state at once.
- `shipfixes.brokenlink`: read on every classification (`DamageControl.Broken`, StarvedWalk.cs:133; `FirstBlocker` runs each
  tick, only the walked path is cached).

## For the integrator

1. **check-all:** after the build, run
   `powershell -File tools\inspect.ps1 settings ..\CrewWorkPriorities\CSharp\Shared work\settings.tsv` from `tools\`
   (writes `tools\work\settings.tsv`), then `python tools\settings_labels.py` (exit 1 on a gap). Last run:
   `SETTINGS keys=716 (fixes 169, root 7, declared 1, read 539) sections=93 tabs=9 dynamic=2` and
   `labels: 716/716/716, orphans 0`. The two DYNAMIC lines are `Fixes.Read` (Fixes.cs:153/155), whose keys are the
   declared Fixes entries, already listed.
2. **After K2/K3 merges:** regenerate the TSV and run the checker; a key added to a module section needs its three
   labels (and `.desc` for a Bool) added by hand to the three Labels files; the checker names each missing tag.
3. `docs/MODULES.md` was regenerated (`DamageControl` now 13 files); `tools/patchlist.txt` unchanged in content.
4. LiveCheck group 電力 already calls `PowerSmoke` (C0); no change needed.

## Unverified until it runs in game

- The causes on real grids: an open relay, a cut wire, a scrammed reactor, empty batteries, a tripped junction box, and a
  docked outpost's grid (docking ports' hidden wire). The live check 電力 compares each settled cause with a direct grid read.
- Modded power items (UNSC, Enhanced Armaments) may give 不明; that is a valid answer.
- That a 2 s settle is enough to hide pump start-up dips without hiding real causes.
- The labels in the K1 window (lengths, wrapping); the zh-CN terms were reviewed by hand but not seen on screen.

## inspect compare against C0

`tools/work/compare-K4.txt` (git-ignored; summary): 73 differences on both builds (64 new, 9 changed, 0 gone, 0 shape), all
listed and explained there.
