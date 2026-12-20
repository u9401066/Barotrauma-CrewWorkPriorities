# NOTES-K3 (2.22.10, work package K3: damage control, logistics, work, ship stores, the departure machine B7)

Requests to the integrator for files K3 does not own, plus the settle text. Remove this file at settle.

## 1. App/Wiring.cs: `Recovery.Tick` (SPEC-2.22.10 §3.11, D-10.15, A-10.5)

K3 removed the call from `DoorControl.Update`. Until this line lands, recovery's own second does not run.
In `IncidentsAndShipMode()`, right after `RecoveryBook.Tick(now)`:

```csharp
            // 2.22.10 (K3, §3.11, A-10.5): recovery's own second (the blackout memory, the Reload waive's watch, the merged
            // done line, the survey asks), moved out of DoorControl.Update (phase 2) to here, after the checklists; authority only.
            if (Config.IsAuthority)
            {
                try { Recovery.Tick(now); }
                catch (System.Exception e) { ModLog.Error("收尾", e); }
            }
```

## 2. App/BoardKinds.Logistics.cs (K1 file; integrator applies): the recall's board jobs

- Append `Departure.Publish` to `logisticsSources`.
- Append `"出港工作"` to `logisticsNames`, at the same index.
- Without this the departure machine still runs and names who is missing, but nobody is sent back.

**Request to K1 (roster):** the docked-roster scope that K1 plans (skip bots in our station's hulls for sub kinds) must not
exclude the Job kind's `ErrandSource.Recall` offers. Those offers are pinned, `WorkNeeds.Far`, and their bots are outside
the sub by definition.

## 3. tools/hotpaths.txt (§3.5): add

```
StockTargets.CountRows
StockTargets.CountStation
StockTargets.CountSub
StockTargets.Given
StockLedger.Recount
```

Checked locally with these lines added: R19 stays 12/12 (no lambda, LINQ or `new List<` in the bodies). The file was
reverted, not committed.

## 4. Texts (Texts/Lines/Harbor.*.xml): one new id

| Id | zh-TW | English | zh-CN |
|---|---|---|---|
| `departure.more` | `[list]等 [n] 人` | `[list] and [more] more` | `[list]等 [n] 人` |

- Parameters: `[list]` is the first four `departure.who` items joined by `board.list`, `[n]` the total, `[more]` the rest.
- Until the id lands, `Lines.Get` falls back to the zh-TW text.
- The other departure ids C0 added are used as they are: `departure.recall`, `departure.missing`, `departure.left`,
  `departure.who`, `board.list`, and `why.*` through `WhyWords.Person`.

## 5. App/Outcomes and Dev (§10.2, §10.3): round line, RESULT, self-check

- **Round line:** `Departure.RoundLine()`, the 出港 area. Example: `出港：召回 n 次、回船 a 人、沒回 m 人（倒下 x、受傷 h、命令 y、走不到 z、在救人 s、不明 u）、離港時在外面 l 人`.
- **RESULT:**
  - `recalls` = `Departure.Recalls`
  - `recall_back` = `Departure.RecallBack`
  - `recall_missing` = `Departure.RecallMissing`
  - `recall_left` = `Departure.RecallLeft`
  - `recall_unknown` = `Departure.RecallUnknown`
- **Self-check group 出港:** `Departure.SelfCheckProblem()` returns null when the check holds, else one text covering:
  - (a) a reachable bot without an order named 不明;
  - (b) a recall grant to a player or to a bot under orders;
  - (c) Ready with nobody at the helm past the release.
- Check (d) is the machine's own Tracked timeout check (MachineWatch). Each failure also prints a `[CWP 自檢] 出港 (x)` problem
  line at the moment it happens.
- `App/Reports/Reports.cs:24` shows `Departure.RecallSummary()` only when there is a station. The recall now also runs at
  other outposts, so it may be shown always (optional).

## 6. Dev edit outside K3 (unavoidable; already made in this commit)

- `Dev/DevTest.HomeDamageChecks.cs` called `Departure.RecallState`/`RecallNext`, which the departure machine replaces (§3.3).
- Its five recall checks now call the pure `Departure.NextEvent(...)`, with the same cases plus the Checking outcome and the
  "helm taken again" rule.
- Without this edit the Dev build breaks. Please keep it at the merge.

## 7. priorities.xml notes (zh-TW)

- **`<ReactorFuel warden>`.** K3 decides: no code change. The early swap is `<ReactorFuel enabled>`'s own behaviour, so
  `warden="false"` keeps it; only `enabled="false"` is vanilla.
  - Replace 「暫留，2.22.10 決定是否改成原版」 with:
    「提早換是 <ReactorFuel enabled> 的功能，不屬於留守；要完全原版請設 enabled="false"（2.22.10 決定）」.
  - The settings line at :1924 「舊做法：warden="false"（或 cwp_board off fuel）：完全照 2.20.7。」 stays true.
- **`<Home recalldwell>`.** Add: 「2.22.10 起：出港召回在任何前哨站都會用這個時間（<Departure recall>）。」

## 8. docs/REFERENCES.md (K4), rows from R139

| # | Repo | Tag | File | Use site | Kind |
|---|---|---|---|---|---|
| R139 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Barotrauma/BarotraumaShared/SharedSource/Characters/AI/Objectives/AIObjectiveIdle.cs` :366-371, :477-490 (crew bots don't change between an outpost and the main sub on their own) | `Logistics/Departure/Departure.Machine.cs` header (why the recall covers any docked outpost) | idea only (spec R-10.1) |
| R140 | FakeFishGames/Barotrauma | v1.15.40.0 | `…/Characters/AI/Objectives/AIObjective.cs` :306-338 (`IsAllowed`: `AllowInFriendlySubs` in a FriendlyNPC outpost; same-team subs) | `Logistics/Departure/Departure.Recall.cs` header (GoAboard is allowed in an NPC outpost and our station) | derived |
| R141 | FakeFishGames/Barotrauma | v1.15.40.0 | `…/Map/Submarine.cs` :98 (`ConnectedDockingPorts`, a public dictionary), :99-108 (`DockedTo`, an iterator over its keys) | `Logistics/Departure/Departure.Machine.cs` `DockedPort` (the docked outpost without an allocation) | derived |

R138 (spec R-10.4, `AIObjectiveManager.cs` :108-131) is cited again in `Departure.Recall.cs`.

## 9. tools/ratchet.txt (measured on wf/K3)

| Ratchet | Before (C0) | After K3 |
|---|---|---|
| R20 | 122 | 84 (K3's 38 rows: 0 left in K3 folders) |
| R29 | 169 | 158 |
| R38 | 31 | 21 |
| R39 | 13 | 6 (no K3 site left) |

Unchanged: R19 12, R37 25.

## 10. ROADMAP 2.23 (left for later by K3, with reasons)

- **The Overhaul and Quartermaster trip-table fold (2.22.9 cut 5).** The jobswave2=false old picks (kept to 2.23) still
  write into the same tables (`Armory.handovers`/`pending`, `Upkeep.overhauls`). The fold is clean only once the legacy
  adapter goes with jobswave2, and there is no round on the folded tables.
- **Item back-offs onto `ItemBackoff` (cut 2).** Many features and no player gain. The API is live (K1); K3's dictionaries
  stay.
- **The post-incident merge, PostBattle into Recovery (cut 3).** Not behaviour-equal: PostBattle raises publishers, Recovery
  tracks the list. It stays a deliberate difference for ARCHITECTURE (K4) until a round compares them.
- **The salvage single publisher (cut 4)** and **pump writes under CWP120 (cut 5):** cut in order.
- **Stock targets as a single source (DUP row).** Readiness minimums, recovery's "back to target" amounts and
  `Weights.ReserveThreshold` change numbers, a behaviour change. Neither the ledger (2.22.7) nor these readers has had an
  owner round. `StockTargets.Settings.Targets` stays the one table.
- **A reactor incident kind (D-8.37).** The reactor has no incident machine (Meltdown and the warden are watches, not
  incidents), so there is nothing to key an `IncidentKind` value to. It needs a machine design first.
- **`evac.carry.suitlater` (optional line).** It is a new player line about the 2.22.9 carry hold, which has no played
  round yet. It goes with board-2.
- **board-2 (`DivingGear.CarryHold`).** It is unproven whether a dive trip added before the evacuation drops the patient:
  vanilla deselects only the top-level objective. That needs a round to observe, not a blind change.
- **R38's remaining K3 sites (6).**
  - Five are the kept-switch legacy paths, which go with their switches in 2.23:
    - `DoorControl.cs` :171 and `DoorControl.FireDoors.cs` :101 (doorboard=false);
    - `FoamGrenades.cs` :190 and `WeldReach.Outside.cs` :115 (weldboard=false / errand picks);
    - `Upkeep.Round.cs` :159 (jobswave2=false).
  - The sixth is `HuskMeds.Doses.cs` :65, an owner pick of a life-critical dose. It needs a Life board job. It is not a
    reflex, so it is not tagged as one.
- **`WhyId` for K3's dead letters.** `WorkFeed.Block` takes a string only. A `WhyId` overload is a K1 request; K3's Life
  and Ship publishers set it once it exists.
- **The safety check keeps its own trigger** (deviation from §3.3's "runs in Checking"). It also runs at sea in the round's
  first 300 s and stays under `<Departure enabled>`, where the departure machine never leaves Idle. Moving it into Checking
  would drop those cases. Its findings and its radio line are unchanged.

Decided, no change: **the sortie ammo top-up during the sortie.** `armoryammo` (now a Feature) tops up the held gun only
after the escort ends. A top-up during the sortie would be a second trip racing the escort's own kit run.

## 11. CHANGELOG (settle)

### English

- **Departure recall at any port (B7).**
  - A player holding the helm for `<Home recalldwell>` seconds while docked, at our station or at any outpost, starts the
    departure machine: 平時 → 出港檢查 → 待命出港 / 召回中 → 有人沒回.
  - Each crew bot outside the sub gets a board job pinned to it to walk back aboard. At our station it first puts the
    station's things away and picks up the sub's lent tanks.
  - Players are named, never recalled. A bot under a player's order is not recalled and is named "under orders".
  - After `<Departure recallwait>` (90 s), the radio names who is not back, with one reason each: down, hurt, under orders,
    can't get there, saving someone, or unknown. The sub leaving with crew outside is said once.
  - New switch `<Departure recall="true" recallwait="90">`; false is vanilla.
- The ledger's recount no longer uses LINQ and reuses its rows (no allocation after the first count at sea).
- Recovery's once-a-second work runs in phase 4, right after the recovery checklists (it was inside the door jobs' update).
- 38 module timers in damage control, logistics and work now run on `Cadence` (spread at round start; life-critical ones
  without the offset). Instance and hold timers are tagged.
- Chore and ledger gates read the ship's one gate cache (`ShipMode.Gate`) instead of private Quiet/Calm copies.
- 9 direct objective adds are classified as board grants, a self-safety reflex or the host's profile. 16 dead members are
  removed.

### 繁體中文

- **出港召回擴大到所有港口（B7）。**
  - 停靠在自家哨站或任何前哨站時，玩家在駕駛台待 `<Home recalldwell>` 秒，就會啟動出港狀態機：平時 → 出港檢查 →
    待命出港／召回中 → 有人沒回。
  - 在船外的每個 bot 會由工作板指派一件只給自己的「回船」工作。在自家哨站時，會先把哨站的東西放回去，順路帶回借出的瓶子。
  - 玩家只會被點名，從不被叫回。照玩家命令做事的 bot 不會被叫回，點名時說「被命令了」。
  - `<Departure recallwait>`（90 秒）後，無線電會點名還沒回船的人，並各附一個原因：倒下了、受傷、被命令了、走不到、在救人、
    原因不明。帶著船外的組員離港時，也會說一次。
  - 新開關 `<Departure recall="true" recallwait="90">`，false＝原版。
- 庫存帳重算不再用 LINQ，並重複使用列物件（在海上第一次計數後不再配置記憶體）。
- 收尾的每秒工作改在第 4 階段、收尾清單之後執行（原本放在關門工作的更新裡）。
- 損管、物資、工作的 38 個模組計時器改用 `Cadence`：回合開始時錯開，救命的不錯開。個體計時器和保持條件都已標記。
- 雜務和庫存帳的時機判斷改讀全船共用的 `ShipMode.Gate`，不再各自保留一份 Quiet／Calm。
- 9 個直接加入目標的位置已分類為工作板指派、自保反射或主持人的工作設定。刪掉 16 個沒人用的成員。
