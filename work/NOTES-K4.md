# NOTES-K4 — 2.22.2 work package K4 (actuator, migrations, after the battle)

Branch wf/K4, on C0 726b18e. check-all: CHECK OK (patches 123/123, patchlist 123=123, LINT 0, STRUCTURE 0, RULES 0).
Compare against the C0 build: `work/compare-K4.txt` (every CHANGED/GONE explained).

## Built

| Area | Files | What |
|---|---|---|
| Actuator (C7, M5, §4.7) | Board/Execution/Actuator.cs, Actuator.Watch.cs (new), Executor.cs | `Start` (grant → Act → Make → label → AddObjective → Bind → Rerank; 3 misses → `[CWP 執行器] X 退回舊路徑`, the kind falls back for the round), `Run` (un-leased runs: overhaul, skill take-over), `Watch` (done/abandon/unreachable/stall/abort/risk abort, `Revoked "太危險：…"` with the radio line), `Report`. Executor: several specs per kind (first whose When holds), Act specs wrap OnGrant/OnEnd, `CwpOwned`. |
| Failure memory (C7) | FailMemory.cs | per (bot, key; a DamageDuty slot normalised to its family) with cause and cool-down (`Cooldowns.Of`, risk abort `TooDangerous`); `Blocked` (wired as Leases.Blocked by C0) says "<cause>（N 秒後再試）". |
| Labels (M7) | Labels.cs, App/ObjectiveLabels.cs, WorkBoard.Apply.cs | `Labels.Stamp(manager)` at each Apply sets a CWP-owned objective's Identifier to an order identifier (the client's crew-list icon); the only `.Identifier =` (R21). Table in ObjectiveLabels (cwpcarry/cwpdoor/cwpstandby/cwpretreat hidden orders, fixleaks, repairsystems, pumpwater, loaditems, cleanupitems, refuelitems, getitem, deconstructitems, rescue, return…). |
| Rank precondition | Work/Priorities/PriorityRules.cs, PriorityRules.Patients.cs (new), Work/Scheduling/TaskSpawner*.cs | CWP-owned objectives skip the profile lookup (counter `LabelledSkips`), PurgeVanillaDelayed and FindExisting skip them; Rank's per-sort LINQ gone (R19 35 → 23). |
| Damage duties (M5 + §3.3) | DamageControl/Dispatch/Dispatch.Board.cs (new), Dispatch.Actuate.cs (new), Dispatch.cs, .Leases, .Rank, .Open; App/BoardKinds.cs | `ActuatedSpec` (M5: dispatch picks, actuator runs) and `BoardSpec` (Solver Board: `Publish` turns each threat job into `hands` keys with explicit stakes; `Appraise`/`Cost`/`NeedOf`/`PresentOnBoard`; the old Plan runs beside it → 派工比對). Seal → AIObjectiveFixLeak(isPriority), repair → AIObjectiveRepairItem(isPriority), pumps → AIObjectiveOperateItem("pumpout"), reactor controls → Act null (2.22.1 path). |
| Overhaul, take-over (M5) | Logistics/Upkeep/Upkeep.Overhaul.cs, Teamwork/Assistance/Teamwork.TakeOver.cs; deleted RepairRules.Overhaul.cs, AIObjectiveCrewRepair.cs | vanilla RepairItem through `Actuator.Run`; patch count −1. |
| Logistics executors (M6) | Combat/AmmoStock/AIObjectiveStockMove.cs, AIObjectiveMergeAmmo.cs | StockMove is an AIObjectiveMoveItem by type (own Act kept, see below); MergeAmmo's put-back tail is one StockMove. |
| ItemLedger (§11.3) | AmmoStock.Jobs.cs, AIObjectiveMergeAmmo.cs | `ItemLedger.Deconstruct`, `ItemLedger.Combine` (R25 6 → 4). |
| BoardJobs + ammo pilot (§3.4) | Board/Jobs/BoardJobs.cs, Combat/AmmoStock/AmmoStock.Board.cs (new) | one Job offer per loader with a spent/empty slot; each bot's nearest full spare as pickup; StockMove via the actuator; AmmoStock.Swap skipped while `BoardJobs.On`. **Recharge half cut** (allowed by the cut order): Recharge still picks its own bot. |
| Checklist (§23.1) | Logistics/Salvage/PostBattle.cs (new), CombatGear.Plan.cs, CombatGear.Log.cs, Patients.Publish.cs (K1, one line) | line on entering Closed; ammo jobs +50 Rest points after a battle; a Closed vessel no longer lingers/triggers for the battle armour (12-17: 8057/10529); `postbattlecare`: watched small wounds are Support while after the battle. |
| Salvage (§23.2, default off) | Logistics/Salvage/WreckSalvage.cs, WreckSalvage.Jobs.cs (new) | Job offers (Sub 30) for eligible items of a Closed enemy vessel, ≤ salvagehands at once, ≤ salvagetime from the first offer, route from the path cache (K2), property risk cap; StockMove to storage; relapse withdraws. |
| Reports and checks | App/Outcomes/Outcomes.Actuator.cs, Dev/DevTest.ActuatorSmoke.cs, DevTest.JobsSmoke.cs (new) | round line, flooding-miss monitor, live-check group 執行器與戰後. |
| Lines | CrewWorkPriorities/Texts/Lines/Actuator.{English,TraditionalChinese,SimplifiedChinese}.xml (new) | `cwpline.actuator.risk.retreat`. |

## Switches (all registered by C0; nothing new needed in priorities.xml)

| Switch | Default | false |
|---|---|---|
| `<BoardFixes damageboard>` | on | SPEC M5 (dispatch picks, actuator runs) |
| `<ActuatorFixes damage>` | on | 2.22.1 Dispatch.Rank path (both K4 specs off; the claim spec; no runs → Rank/DutyObjective/RepairRules identical) |
| `<ActuatorFixes labels>` | on | no Identifier is changed |
| `<BoardFixes jobs>` | on | AmmoStock.Swap picks as before; no salvage |
| `<IncidentFixes checklist>` | on | no line, no post-battle points, CombatGear triggers as before, no postbattlecare |
| `<IncidentFixes salvage>` | **off** | nothing salvaged |
| `salvagehands` / `salvagetime` / `salvageminprice` | 2 / 600 / 200 | — |
| `<CareFixes postbattlecare>` | on | watched small wounds stay Upkeep |
No switch (by the spec): the overhaul and take-over through the actuator, M6.

## Integrator actions at merge

1. **filelist.xml**: add `<Text file="%ModDir%/Texts/Lines/Actuator.English.xml" />`, `.TraditionalChinese.xml`, `.SimplifiedChinese.xml` (the zh-TW fallback shows until then).
2. **REFERENCES.md** rows (proposed numbers, cited at the use sites):
   - R15 FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb), BarotraumaClient/ClientSource/GameSession/CrewManager.cs (CreateObjectiveIcon), Characters/CharacterNetworking.cs (objective state read), Characters/AI/Objectives/AIObjective.cs client part (GetSprite by order prefab) — Labels.cs, ObjectiveLabels.cs — idea/API only.
   - R16 same tag, AIObjectiveFixLeak.cs, AIObjectiveRepairItem.cs, AIObjectiveOperateItem.cs, Items/Components/Machines/Pump.cs (CrewAIOperate) — Dispatch.Actuate.cs, Dispatch.Board.cs — API use.
   - R17 same tag, AIObjectiveMoveItem.cs — AIObjectiveStockMove.cs — API use (subclass).
   - R18 same tag, Items/Item.cs (Illegitimate, NonInteractable, IsSalvageMissionItem, IgnoreByAI), Map/Submarine.cs (GetItems; outpost stealing marks) — WreckSalvage.cs — API use.
3. **Ratchets** (lower): R19 35 → 23, R25 6 → 4. R14 146, R17 220, R20 135, R22 549, R23 10 unchanged by K4 (the Dispatch claims go through ClaimBook in Board/, so no R23 site is outside Board/).
4. **Weights (K2)**: `DeviceLives` is 0 (Device/Power duty stakes are 0 lives until K2 sets it); add `PostBattlePoints` (= 50) — PostBattle.PostBattlePoints is the named stand-in; Seal's `StockUse` amount is in weld-seconds (Gap.Open × WeldSeconds), K2 converts to fuel units if needed.
5. **K2 shadow line**: Dispatch counts its own 派工比對 (`Dispatch.Matches`, Audit 損管派工 "派工比對：一致/不一致", Detail line); fold it into K2's round line `派工比對（舊路徑對工作板）` if wanted.
6. **K1 file touched (minimal)**: Medical/FirstAid/Patients.Publish.cs, one condition (`&& !PostBattle.RaisesCare(p)`), the only way to make `postbattlecare` (C0 table: K4) change the Treat class.
7. **Lint quirk**: R25's regex counts `ItemLedger.Combine(` call sites too (`.Combine(`); MergeAmmo calls it through `using static CrewWorkPriorities.ItemLedger`. Consider excluding `ItemLedger.` in the regex.

## Contract notes and deviations

- **No public "end with cause"**: Leases.End is private; the actuator calls `Leases.Release` and then sets `lease.EndCause` (when `<HandoverFixes endcause>` is on) before the failure memory reads it. Works because OnEnd is queued to the holder's Apply; a public `Leases.End(lease, end, cause, why)` would be cleaner.
- **Labels resend**: SPEC says "no extra message". Objectives added by a module after the last sort in the same frame are stamped while already current; vanilla sends the current objective only on change (ds 87397 → Character write 4509), so Labels sends one `ObjectiveManagerStateEventData(Objective)` for that bot only in that case (server only, no order current).
- **M6 is type-only**: vanilla's MoveItem.Act never sets RemoveEmpty / MustBeSpecificItem / AllowStealing=false and drops on a failed contain (ds 88087–88240), so reusing it is not behaviour-equal (SPEC M6 "switch: none"); StockMove keeps its own Act, overrides `RequireOneHandAvailable => false` (base: true, ds 76961/77092). Side effect: vanilla's `HasActiveObjective<AIObjectiveMoveItem>()` (ds 72272) is now true while a StockMove fetches, so a bot skips vanilla's "find better gear" step during the fetch, as it does for vanilla moves.
- **Salvage trip = one item** (APPROX): the spec's "one trip takes what fits (HowManyCanBePut, one carried container)" is not built; each job fetches one item. Points = price × 0.01 (× 2 for medicine/ammo while short).
- **Salvage route** uses `PathCache.Seconds` (K2 stub returns NaN in C0) → until K2 merges, every salvage offer is blocked "沒有確定的路線" (conservative; the switch is off by default anyway).
- **The F3 "稽核" line** is part of the executor's round line ("[CWP 回合] 執行器：…｜稽核：失手 N（有空的人卻沒派 a；淹水 m）"); a stand-alone `[CWP 回合] 稽核：…` line would need Outcomes.cs (K1).
- **PriorityRules.Patients.cs** is a new file (PriorityRules.cs would exceed 400 lines).
- **Dispatch publish keys**: Seal `DamageDuty(gap.ID, Seal*16 + hand)`, hands spread over the job's in-reach gaps (a gap with an outside/foam verdict publishes nothing: the Errand keeps it); pumps one key per idle pump within PumpHands; power `min(job.Hands, ReactorHands − occupied)` keys; device/air `job.Hands` keys.

## Preserved (2.22.1 / 2.22.0.1 / 2.22.0.2)

- With `damage=false`: Dispatch.Rank, DutyObjective, Release, SyncLeases/HoldDuties, PublishOpen, RepairRules ring weights — identical (all K4 branches test an actuated run or `BoardDecides`).
- With `damageboard=false`: the dispatch's plan, hold/margin, claim refusal (4b), the realclocks claim clock (5a), the players in damage control — unchanged; only the duty's objective is the actuated one.
- Hotfix rules are called, never copied: `TaskSpawner.LeakDenied` (HeldFor, fire, SealGuard, WeldReach, station, tether — same order as FixLeaksValidPostfix), `RepairRules.Denied` (pumps first, shut-in, station gate, tether), `StayInside.Holds` for outer gaps, WeldReach verdicts keep the Errands (OutsideWeld 17, Foam 11).
- 2.22.1 Keep/Deliver/Restock specs untouched; HomeLoop/Harbor/StockTargets/Requests/Domain/Home untouched.
- AmmoStock's own one-job-at-a-time loop, top-up, merge, make, shelve, scrap unchanged; StockMove's behaviour unchanged.

## The four M5 regressions to watch (in play)

1. **Leak duty**: vanilla FixLeak has no crew-count gate (ds 82800); SealGuard re-allots each second and the actuator aborts on `LeakDenied` → watch `執行器：損管 … 撤回` and welders flipping rooms.
2. **Repair duty**: isPriority RepairItem is 59 without `IsItemRepairedByAnother` (ds 89693–89740); two hands on one device are prevented only by the plan/keys and `Actuator.Repairing` (loop targets) → watch two bots at one device.
3. **Pump duty**: the OperateItem completes once the pump is on (ds 88677); anything that switches it off again republishes the job → watch repeated 抽水 runs per pump.
4. **Overhaul / take-over** (no switch): un-leased runs at fixed priority; a run left `Finishing` or a triage ending early → watch `整修` / `技能接手` counts in the executor line and "原版的維修結束了".

**Client check (user, once):** the crew list shows the order icons (fixleaks, repairsystems, pumpwater, loaditems…, the hidden cwp* orders show their own icons/texts) for bots on CWP work; audit risk R5 ("empty text still updates the list") is unverified.

## F3 / self-check lines

- `[CWP 執行器] DamageDuty 退回舊路徑（…）` (Problem, 3 misses).
- `[CWP 損管] 派工比對：舊派法 …；工作板 …` (Detail, on a difference).
- `[CWP 稽核] <room> 淹過一半（N%）：<bot> 有空、有損管任務能接卻沒派（工作板|調度）` (Problem).
- `[CWP 戰後] 敵船 X 已肅清 → 清單：補洞 a、抽水 b、治療 c、裝填 d、歸還護甲 e、拾回 f` (Key).
- `[CWP 拾回] 敵船 X 已肅清 → 拾回：武器 a、彈藥 b…（最多 n 人）`, `[CWP 拾回] Jina 帶回 X → 中型鋼櫃 @軍械庫`, `[CWP 拾回] … 中斷：敵人又出現，回船`, `… 拾回時間到`.
- `[CWP 彈藥庫存] <bot>：把 … 換成 …（工作板）` / `… 裝好了（工作板）`.
- Round: `執行器：損管 N（完成…、卡住…、撤回…（太危險 x）、到不了…、退回舊路徑…、其他…）｜…｜稽核：失手 N（有空的人卻沒派 a；淹水 m）｜失敗記憶：記下 …、擋下 …｜標籤：N（排序略過 M）｜派工比對（舊派法對工作板）：一致 …、不一致 …｜工作：上板 …、撤回 …｜戰後清單 …｜拾回 N 件（…）｜中斷 r 次（敵人再出現）`.
- Live check group 執行器與戰後: actuated lease's objective listed and labelled after 2 s; board-mode DamageDuty leases are board offers and the dispatch holds no claim; failure memory entries carry causes; stamped objectives are CWP-owned; salvage items only on a Closed enemy vessel, never on a player/crew; job leases have their job; the checklist line exists.
