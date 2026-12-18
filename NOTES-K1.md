# NOTES-K1 (2.22.7 work package K1: stock ledger, D8, purchase list, one source of targets)

Requests for the integrator: shared files that K1 does not own. The K1 code compiles without any of them; each item says
what is missing until it is applied.

## 1. Dev / live check: self-check group 物流 (SPEC §10.3)

Add to `Dev/DevTest.LiveCheck.cs`, after the 庫存目標 group:

    Group("物流", LogisticsSmoke, none, failed); // 2.22.7 K1: I6 rows, gaps to work or advice, one writer, one target source, home facts

and a new `Dev/DevTest.LogisticsSmoke.cs`:

- (a)-(d): `var problems = new List<string>(); StockLedger.SelfCheck(problems);` and one Fail line per entry (silent when
  empty; `StockLedger.SelfCheck` returns nothing with the ledger off or before its first count).
- (e) 母港事實: with the H&H integration active, `HomeFacts` has 2 machine types and 1 pest tag; without it, none (K4's
  adapter; the C0 `HomeFacts.KindOfChain` helper is there for it).

## 2. Outcomes: RESULT fields (SPEC §10.2)

In the RESULT line (App/Outcomes), from `StockLedger.Result()`:
`stock_gaps` = Gaps, `stock_jobs` = Jobs, `stock_advise` = Advise, `stock_none` = None, `stock_rows_known` = RowsKnown;
`persist_ok` = `ConsumptionFile.Ok ? 1 : 0`. The round line `庫存` is already wired by C0 (`StockLedger.RoundLine`).

## 3. Settings label and note: `<HomeFixes craft>` (D-7.4)

`<HomeFixes craft>` now governs the ledger's crafts at sea too (`StockLedger.PlansAtSea` = ledger on && HomeFixes craft &&
not docked at a joined station). Update its label and priorities.xml note:
- zh-TW: 自動製作（在家與海上） / note: 「在家停靠時補庫存目標、以及 2.22.7 起在海上（平靜時）補庫存帳的缺口：材料夠、不吃救命保留量才做。」
- zh-CN: 自动制作（在家与海上）
- English: Auto-craft (at home and at sea)

## 4. docs/REFERENCES.md rows (settle)

| Ref | Source | Use site | Kind |
|---|---|---|---|
| R-7.x | v1.15.40.0 `Content/Items/Containers/containers.xml` oxygentankshelf :169, divingsuitlocker :213 (tag oxygentankrefiller), oxygentankshelf2 :254 | `StockTargets.Sea` (RefillerFor, Spent), `StockLedger.Count` LeadHours (A-7.2) | idea-only |
| R-7.x | v1.15.40.0 `Content/Items/Electricity/poweritems.xml` battery :178 (tag batterycellrecharger) | `StockTargets.Sea.Spent` (cells in a recharger are not spent) | idea-only |
| R-7.x | v1.15.40.0 `Content/Items/Tools/tools.xml` weldingfueltank :306, its recycle recipe :332 | `StockTargets.Sea` (RecyclePossible), LeadHours | idea-only |
| R-7.x | `BarotraumaShared/SourceCode/Items/Components/Machines/Fabricator.cs` GetRequiredTime, `FabricationRecipe.RequiredTime` | `StockLedger.Crafts` (AppraiseCraft; the stake uses RequiredTime because GetRequiredTime(null) throws) | derived |
| R-7.x | `BarotraumaShared/SourceCode/GameSession/GameSession.cs` DataPath, `CampaignDataPath` (SavePath/LoadPath), `Map.Seed`, `SaveUtil.DefaultSaveFolder` | `ConsumptionFile.Folder` (D8 key) | derived |
| R-7.x | `BarotraumaShared/SourceCode/Map/Map/Map.cs` CurrentLocation / SelectedLocation; `Location.Stores` | `TripLedger.Close` (from/to), `PurchaseList.AtStore` | derived |
| R-7.11 | `CargoManager.cs` PurchaseItems | non-use note in PurchaseList | idea-only |

## 5. Hooks for other packages (they call K1's API)

- K2 Empties: when a refill or a recycle ends Done, call `StockLedger.Restored(RemedyKind.Refill, n)` /
  `StockLedger.Restored(RemedyKind.Recycle, n)` (the round line 補回 part and the D8 "used" sum). Empties reads its
  needs with `StockLedger.Needs(RemedyKind.Refill|Recycle, list)` (calm modes only; cleared first).
- K3 salvage: `StockLedger.GapLives(prefab)` prices a find; when a salvage carry lands, call `StockLedger.Salvaged(role, n)`.
- K4 AmmoStock: `StockLedger.Turret(turretItem, have, want)` per turret (kept 30 s after the last report).
- Self-check 物流 (b) counts an Empties job by `BoardJobs.CountOf((int)ErrandSource.EmptiesTrip)`; if K2 publishes the
  refill/recycle jobs under another source, tell K1 / change `StockLedger.GapUncovered` at merge.

## 6. tools

- hotpaths.txt already lists `StockLedger.Count` (C0). The per-second body has no lambda, LINQ or allocation; the 5 s
  Recount calls `StockTargets.CountRows` (the 2.22.6 count, which still uses LINQ once per 5 s; not in the per-second path).
- No ratchet changes from K1. K1 has no R34 site.

## 7. Deviations to record at settle

- D8 key: `CampaignDataPath.SavePath` first (LoadPath only when SavePath is empty): LoadPath can name a backup save
  being loaded, which would split one campaign's history over two folders.
- With `<StockFixes ledger>` on, the ledger writes the welding fuel level every second whatever `<IncidentFixes breach>`
  is (DamageControl writes it only when the ledger does not: one writer).
- `StockTargets.Usable/SpotOf/PrefabMay` stay in StockTargets (Dev and Harbor read them); the ledger calls them.
- Move jobs carry one unit each (the spec allows up to 2: `LedgerUnitsPerJob`).
- "Incidents by kind" in trips.jsonl are the ShipMode episodes (Alert, Combat, Flooding, Abandon) of the trip.
