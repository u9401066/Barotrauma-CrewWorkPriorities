# NOTES-K3 (2.22.7, work package K3: salvage of wrecks and ruins, CombatGear on the board, medical carry-ins, outside-rescue settle)

Requests to the integrator. K3 edited only its own files: Logistics/Salvage/*, Hauling/Haul/*, Logistics/CombatGear/*,
Medical/**. Everything below lives in integrator-owned files.

## 1. Wiring that K3 needs (Dev/*, App/*)

1. **Self-check 拾回 (a)-(d).** `SalvageSites.SelfCheck(Action<string,bool,string> check)` is complete. It runs
   `WreckSalvage.CheckSiteRuns`, the per-site hostile streak, the live-WreckAI check and `WreckSalvage.CheckSitesVisited`.
   Please call `SalvageSites.SelfCheck(Check);` from `Dev/DevTest.JobsSmoke.cs`, after the existing enemy-vessel loop.
   The signature matches `DevTest.Check(string, bool, string)`. Site runs are kept out of `WreckSalvage.Taking`, so the
   existing enemy-vessel checks in JobsSmoke (lines 23-26) stay valid as they are.
2. **The round part 拾回.** It is already wired by C0 (`Outcomes.Safety.cs:27`, `SalvageSites.RoundLine`). It returns ""
   when nothing happened. Text: `拾回：地點 n（沉船 a、遺跡 b、敵船 c），帶回 k 件（…）；因敵人中止 h；預算用完 t`.
3. **Ticks and reset.** C0 wired `SalvageSites.Tick` and `SalvageSites.Reset` (BoardKinds.cs:126/138); nothing more is needed.
   `WreckSalvage.Publish` now publishes the site runs first (`PublishSites`) under its own `Perf.Own("拾回")` slot.
   `SalvageSites.Tick` has its own slot, `拾回地點`.

## 2. A finding outside K3's files (for K4 / the integrator)

**An actuated StockMove that is not registered with `Executor.Trips` never runs.**
- `AIObjectiveStockMove.GetPriority` returns its `Priority` field, which is 0 by default.
- `PriorityRules` skips CwpOwned objectives and ranks a trip only through `Executor.Trips.TryGet` → `TripInfo.Priority`.
- `Executor.Adjust` does nothing for ruled ≤ 0, and the Job kind has no Band.
- So the objective sits below Idle (1) and the lease ends Failed or stalled.

K3 fixed this in its own files: the 2.22.2 enemy-vessel salvage Act and the new site runs both call `Executor.Trips.Add(manager, obj, new TripInfo(GearKind.Stow, label, prio, Cond.None))`, check `manager.Objectives.Contains(obj)`, then set `Make = (l, m) => obj`.

The same pattern is needed in K4's `Combat/AmmoStock/AmmoStock.Board.cs` (the ActSwap path), unless K4 already registers it. Please check this at the K4 merge.

## 3. Ratchets

- **R34:** −3. The three CombatGear legacy claims (Trip, Restore, Return) are tagged `// R34 legacy jobswave2`.
- **R29:** unchanged. The new pending-trip test reads the existing `CombatGear.Fighting` helper (Restore.cs), which also replaced the two `Triggered || WorldState.Boarded` copies there.
- **All other ratchets:** +0.

## 4. docs/REFERENCES.md rows (settle)

| Row | Source (v1.15.40.0 = 0d8280eb13 unless said) | Use site | Kind |
|---|---|---|---|
| R-7.2 | HumanAIController.cs UnequipUnnecessaryItems heavy-suit abandon (ds_all 72264-72285) | WreckSalvage.Sites.cs header, AIObjectiveHaul.Salvage.cs SalvageContainer | idea-only |
| R-7.4 | AIObjectiveCleanupItem.cs (ds 78162) | AIObjectiveHaul.Salvage (stow at home) | idea-only |
| R-7.5 | Item.cs Illegitimate / SpawnedInNonPlayerOutpostOrSubmarine / IsSalvageMissionItem | WreckSalvage.Bundles.cs EligibleAt (through WreckSalvage.Eligible) | idea-only |
| R-7.6 | Submarine.cs:477 WreckAI; outpost item marking | SalvageSites.cs header | idea-only |
| R-7.7 / R-7.8 | EventManager.cs:605 dead-wreck test (`IsWreck && (WreckAI == null \|\| !WreckAI.IsAlive)`) | SalvageSites.Salvageable rule 4 | derived |
| R-7.9 | Inventory.cs HowManyCanBePut(ItemPrefab, int, float?) (ds 41287); ItemPrefab.GetMaxStackSize(Inventory) (ds 140190) | WreckSalvage.Bundles FitBundle / OwnStackRoom | idea-only |
| R-7.14 | Level.Ruins/Wrecks; SubmarineInfo IsWreck/IsRuin | SalvageSites.Kind | idea-only |
| R-7.15 | Tags.cs GuardianShelter; Content/Items/Alien/alienitems.xml:1569 `guardianpod`, :1633 `guardianpodtrap` (TriggerComponent radius 100, shelters `ruinguardian`); CharacterParams.cs:31 HasTag | SalvageSites.Salvageable rule 5 (guardians) | idea-only |
| new | AIObjectiveFindSafety.cs:51-68 (outside without a legitimate outside objective → Emergency−10) | Haul.Of now returns a salvage haul; AIObjectiveHaul.InField covers it, so Escort.KeepsOut lets the salvager stay out | idea-only |
| new | AIObjectiveGetItem / Character.CanInteractWith (ds 6514); AIObjectiveHaul TakeItem path (ds 65763) | AIObjectiveHaul.Salvage.cs header | idea-only |

## 5. Assumptions and approximations (label them in docs/ARCHITECTURE at settle)

- **Hostile scan.** This is the server's truth (`HomeScope.HostileHere`, able, within `Sides.NearHull` of the site), not crew knowledge. It is stricter than A29: an unseen monster also stops the site. A new site counts as unscanned (`HostileAt = now`), so it becomes clear only after `Hysteresis.SalvageClear` (30 s).
- **Ship moving.** `Salvageable` asks the main sub to have been still for `Hysteresis.SubStill` (30 s), or to be docked to the site. A run already granted is aborted by `SalvageSites.Halt` only after one second of movement, not after 30 s. The start rule is strict; the stop rule is quick.
- **Ruin guardians.** The rule is a live character with the `ruinguardian` species tag inside the site, or any live character within 150 px of a guardian pod (radius 100 plus a margin).
- **Bundles (A-7.8).** A bundle holds at most `TypicalPockets` = 5 items, from the same hull or a gap-linked hull, plus at most one hands-only item (a suit). It is fitted at the grant against the bot's real free Any slots and stack room. Two or more big items are never granted together.
- **Executor choice.**
  - Direct `StockMove` when there is exactly one item, it is not heavy, and the route is dry.
  - Otherwise `Haul.ForSalvage`: the haul executor with an explicit list, salvage priority `WreckSalvage.TripPriority` = 20, its stow at home, and no order or speech.
- **CombatGear trips on the board.**
  - Each trip is a pinned Rest-layer BoardJob (ErrandSource 29). Its points are the trip's own priority band: a labelled approximation of the spec's "Ship in Alert".
  - In legacy mode (`jobswave2` off) the RosterSweep claim runs as before, tagged R34.
  - A pending trip waits at most `PendingLimit` = 60 s for the board, and a pending fetch at most `GrantStall` = 120 s.
- **Ledger value.** A site's points are the item values plus `StockLedger.GapLives × 100` (`PointsPerLife`).

## 6. Medical carry-ins (ROADMAP "from 2.22.6")

- **Triage signs.** `Triage.Rows` = Signs plus one row per affliction that an adapter declared as "bleeding" or "organ" and that is not already a row.
  - Each alias row copies the thresholds of its concept's first literal (internalbleeding / pneumothorax), without HeldBy or Stops.
  - The rows are rebuilt when the round's concept sets change. The sampled ids and the history are reset then.
  - Under Neurotrauma the rows are exactly Signs, so the behaviour is unchanged.
  - Triage.Signs stays the contract list (SignIds).
- **Concept aliases elsewhere.** Surgery `Bleeds` and the BloodBank lapse ids now go through `MedicalKnowledge.ConceptSet`:
  - Surgery bleeding: rule `surgery.bleeds`.
  - BloodBank arrest: rule `bloodbank.lapse.arrest`. It excludes respiratoryarrest, so the set equals the literals under NT.
  - BloodBank bleeding: rule `bloodbank.lapse.bleeding`.
- **Capability guards.**
  - Surgery.Operate NoSurgeon, Surgery.Outsiders PatientGate and TablePrep.Update now use `NtBridge.Present || Capabilities.Has(Capability.Surgery)`.
  - Triage.VitalsActive uses `NtBridge.Present || Capabilities.Has(Organs) || Capabilities.Has(Consciousness)`.
  - NT declares every capability, so nothing changes under NT.
- **Fracture.** Nothing to alias in code. Fractures are medical.xml rows; Triage has no fracture sign.

## 7. Outside-rescue review round (Medical/OutsideRescue/*, against RESCUE-RUN-TABLE)

Every cell of the table was walked against the code at 0cee96b. **No important finding; no code change.** K3's opinion: the switch can default on. The integrator decides the `<CareFixes outsideretry>` flip.

Non-findings and nits that were checked:
- **The objective's `Covered` reads `CoverOut` only, not a cover-beaten spot.** This cannot be reached:
  - A cover-beaten spot is forgotten as soon as no hostile is within its band.
  - Waiting and Bringing hold at the band, so no Going grant exists while one is there.
- **A stray live lease in Waiting is revoked by the Abort ("等掩護").** Its LetGo can record the rescuer's place as a spot when a hostile is within 11 m of it. That is the same hostile, so the result is an extra but correct hold.
- **Bringing → Retry → Bringing restarts the Bringing stint clocks.** Bounded by `RescueRetries` (2).
- **A rescuer knocked down while its lease is parked for a player order records no spot.** This is by design (the table: an order is no hostile's doing). The sweep ends a downed bot's lease at once (`Leases.Sweep` IsAble), so `Pending` and `Settle` take it the next second.
- **K3 salvage interplay.** `Haul.Of` now returns salvage hauls. `Escort.Registry.LeftBehind` and `KeepsOut` read them, and so does `Stranded`. A salvage haul has an empty left-behind list, and KeepsOut only lets the salvager stay out suited. The outside rescue does not read `Haul`.

## 8. CHANGELOG text (settle)

English:
- Salvage of wrecks and ruins (`<IncidentFixes salvagewrecks>`, off by default; on in the autonomy preset). Bots take useful
  items only from a wreck or ruin that the crew has been inside, whose core is dead and whose guardians are gone, with no
  hostile seen within 30 s, and only while the sub is still or docked to it. Bots never take from outposts, friendly or
  neutral property, player or crew bodies, or a live character. A bundle fits the bot's free pockets (vanilla
  `HowManyCanBePut`). Heavy suits and wet routes go through the haul executor; single dry items are moved directly. A
  hostile sighting stops the site's runs and calls the salvagers back (`salvage.stop`). Each site has a hand and time
  budget. The round line is 拾回.
- The 2.22.2 enemy-vessel salvage trips now actually start (registered with the one executor; before, their priority stayed 0).
- CombatGear trips (armour fetch, change back, return) are pinned board jobs with `<BoardFixes jobswave2>`; the legacy
  claim stays behind the switch.
- Medical: triage signs, surgery bleeding and the blood-bank lapse read the adapters' affliction aliases; surgery,
  table prep and vitals accept a body mod that declares the capability, not only Neurotrauma (no change with Neurotrauma).
- Outside rescue: a review round against its decision table found no important issue.

Traditional Chinese:
- 沉船與遺跡拾回（`<IncidentFixes salvagewrecks>`，預設關；自主預設開）。只在「船員進去過、核心已死、遺跡守衛已不在、
  30 秒內沒看到敵人」且本船靜止或已對接時，才去拿有用的東西。從不拿哨站、友方或中立的財產，不碰玩家或船員的遺體，也不拿活人身上的東西。
  一趟的量依 bot 口袋空位（vanilla `HowManyCanBePut`）；重型潛水衣或濕路線用搬運執行器，單件乾路線直接搬。
  看到敵人就停止該地點並叫回（`salvage.stop`）。每個地點有人手與時間預算。回合摘要為「拾回」。
- 2.22.2 的敵船拾回現在真的會出發（已登記到唯一的執行器；之前優先度一直是 0）。
- 戰備護甲的取用、換回、歸還在 `<BoardFixes jobswave2>` 下成為工作板上的指定工作；舊的認領方式留在開關後面。
- 醫療：分診徵象、手術的出血判斷、血庫的失效條件都讀整合模組的病症別名；手術、手術台準備與生命徵象，
  在宣告了相應能力的身體模組下也會啟用，不再只限 Neurotrauma（有 Neurotrauma 時行為不變）。
- 出艙救援：依決策表再審一輪，沒有重要問題。
