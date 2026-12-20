# NOTES-K2 (2.22.10 K2: medical, teamwork, combat stations, navigation, escort, integrations)

The integrator applies the changes below. They are in files K2 does not own (SPEC-2.22.10 §5/§6). The file is removed
at settle.

```mermaid
flowchart LR
  K2["wf/K2 commit"] --> N["NOTES-K2.md"]
  N --> T["Texts/** (3 new line ids)"]
  N --> P["priorities.xml note (neurotrauma)"]
  N --> R["App/Reports.cs (R37 2 → 0)"]
  N --> D["Dev/ live checks (4 rows)"]
  N --> C["CHANGELOG / REFERENCES / ROADMAP 2.23"]
```

## 1. Texts/Lines: 3 new ids (Care.*), all three languages

| Id | English | zh-TW | zh-CN | Used by |
|---|---|---|---|---|
| `care.bed.call` | [player], you [reason]. Lie down on the bed in [room], or stand within two metres of it; it's safer. | [player]，你[reason]，到[room]的病床旁邊躺上去或站在床邊兩公尺內，比較安全。 | [player]，你[reason]，到[room]的病床旁边躺上去或站在床边两米内，比较安全。 | Surgery.Walk (the player's bed call, non-surgical or players off). Before 2.22.10 this was a zh-TW literal. |
| `care.need.bed` | have [what] | [what] | 有[what] | Surgery.Promise.NeedWords: a medical.xml `<Bed>` row's reason outside zh-TW; [what] is the affliction's game-localized name. |
| `care.need.rest` | need bed rest | 需要躺床休息 | 需要卧床休息 | NeedWords: a `<Bed>` row with no known cause, outside zh-TW. |

The existing ids `water.why.*`, `care.need.surgery`, `care.bed.need`, `care.why.busy`, `care.station.other` and `why.*` (C0)
are used as they are.

## 2. priorities.xml (to change at K2's merge)

- `<Integrations neurotrauma>` note (spec §8.4), replacing the current note text:
  「關掉時只關 Neurotrauma 轉接的額外資料（病名別名、危險來源）；Neurotrauma 本身的手術、血型、器官、意識照常認得。」
- The label `integrations.neurotrauma` ("Neurotrauma support") can stay. Its `.desc` changes in three languages:
  - en "CWP's Neurotrauma adapter extras: affliction names. Its surgery, blood types, organs and consciousness are known whenever Neurotrauma is loaded."
  - zh-TW 「CWP 的 Neurotrauma 轉接額外資料：病名別名。Neurotrauma 載入時，手術、血型、器官、意識照常認得。」
  - zh-CN 「CWP 的 Neurotrauma 转接额外资料：病名别名。Neurotrauma 载入时，手术、血型、器官、意识照常认得。」
- `Foundation/Configuration/Fixes.Integrations.cs`: the summary of the neurotrauma switch should say "off = the
  adapter's extras only; the core capabilities (surgery, blood types, fractures, organs, consciousness) are declared
  whenever Neurotrauma's assembly is loaded".
- No new switch in K2.

## 3. App/Reports.cs: R37 2 → 0 (integrator file)

`App/Reports.cs:45-46` are the last two untagged `NtBridge.Present` in Shared. Proposed change:
- `if (NtBridge.Present) … BloodBank.Summary` becomes `if (MedicalKnowledge.HasBloodTypes) …`.
- `if (NtBridge.Present) … Surgery.Summary` becomes `if (Capabilities.Has(Capability.Surgery)) …`.

Both give the same answer as before in both switch positions, because the core capabilities are declared at every load.
After the change, ratchet.txt R37 = 0. The 4 `NtBridge.Present` sites in `Client/` are outside the lint (it reads Shared).
Nobody owns Client/; they are left as they are.

## 4. Modules.Patched (K1 dependency)

`RescuePatches.OwnerOn` is now `m != null && Modules.Patched(m.Name)`; the C0 workaround is gone. With K1's
`Modules.Patched` (a module with `Patches == null` counts as installed while it is not gated), this answers what the
workaround answered.

Each merged body is passed to `Patcher.Patch(..., bodies:)`. There are 17 bodies:
- Act: FirstAid, Surgery, Buddy
- GetPriority: Rear, FirstAid, Surgery
- GiveTreatment: FirstAid, Surgery
- OnAbandon: FirstAid, Gate
- CheckObjectiveState: FirstAid, Knowledge
- ApplyTreatment: FirstAid
- Item.ApplyTreatment: Efficacy, NtCare, Bank
- Types: Types

K1 records one binding per body.

## 5. Dev/ live checks (4 rows; the integrator's DevTest, group 戰鬥協助)

Each check prints only when something is wrong. The counters are new in K2 and are reset at round start.

| Key | Counter | Check (fails when) | Line on failure |
|---|---|---|---|
| armedwindow | `StayInside.ReopenedSoon` | > 0: the window shut because a craft was settled, then opened again within stayhold (the craft fired, was manned or hit one of us) | 「戰鬥協助 (c)：判定敵船已壓制後 stayhold 內又開窗（armedwindow）」, detail `{n} 次` |
| escortgap | `AIObjectiveEscort.GapGaveUp` vs `GapEntries` | `GapGaveUp > 0 && GapEntries == 0`: every swim to a room's opening gave up | 「戰鬥協助 (d)：護衛游向破洞都沒進去（escortgap）」, detail `放棄 {GapGaveUp}、進去 0` |
| escortammo | `AIObjectiveEscort.AmmoDropsUnfed` | > 0: clutter dropped for rounds, and 30 s later the gun still had less than one stack | 「戰鬥協助 (e)：丟雜物換彈藥後仍沒有備彈（escortammo）」, detail `{n} 次` |
| stableline | `SubAlert.HoldingBroken` | > 0: "someone is on the way" was told to a downed player, and 60 s later he is still down with no live Treat/Carry/Extract/Boarding lease on him | 「戰鬥協助 (f)：說了有人過去，60 秒後沒有人的工作指向倒下的玩家（stableline）」, detail `{n} 次` |

Each counter also writes its own line in game when it counts (Journal / `[CWP 船況]（自檢）` / escort log `（自檢）`).
The 戰鬥協助 round line (App/Outcomes.DamageWork.cs) may add them; that is optional.

## 6. Decisions and cuts (ROADMAP 2.23 rows, both languages)

- **Gun/Watch onto the board: cut to 2.23** (with it `gun.none` and A-9.1).
  - Why: it rewrites the gun-seat planner into board offers (SPEC-2.22.9 §3.6). No owner round exists on 2.22.8/2.22.9
    (D-10.1), and the testing policy has no test server, so a combat-wide change cannot be checked before release.
  - What stays: `Gunnery.Leases` Ask, R23 = 2, `Gunnery.Assignment.cs:180` untagged.
  - zh-TW：砲位上工作板（含 `gun.none`、A-9.1）延到 2.23：要把砲位規劃改成工作板的報價，2.22.8/2.22.9 沒有屋主實玩回合，又不跑測試伺服器，整個戰鬥的改動無法在發布前確認。
- **Item back-offs: cut to 2.23** (cut item 2).
  - Why: `Rounds.retry` and `Stranded.retry` are keyed by a character, but `ItemBackoff` keys by item. `Gunnery.failed`
    moves with Gun/Watch.
  - zh-TW：物品退避延到 2.23：巡房與擱淺的重試是以人為鍵，ItemBackoff 以物品為鍵；砲位的失敗記錄跟砲位上工作板一起做。
- **Party sending: verified, nothing deleted.** With defaults every reinforcement send is a board grant:
  - With the Boarding kind on, the water offers (Boarding.Water) answer a charge.
  - Otherwise, and for an enemy-vessel charge neither publisher answers (`VesselGap`), the sortie is offered on the board
    (`Escort.CallSortie`, helpboard on).
  - The old `PickReinforcement` runs only with `<BoardFixes helpboard="false">`, a kept switch going to 2.23.
  - `Escort.ShadowHelp` sends nothing; it counts disagreements for `Outcomes.Water` and `DevTest.WaterSmoke`, which are
    integrator files. Deleting it belongs with those, in 2.23.
- **R38 (V1) untagged in K2 folders: 3**, each with a reason:
  - `Gunnery.Assignment.cs:180`: the seat planner; waits for Gun/Watch (2.23).
  - `Doorways.Patrol.cs:153`: the door patrol pick; runs only with doorboard=false (kept, 2.23).
  - `Lending.cs:111`: the CPR life-saver hand-over (Life work, direct). A pinned board job would add latency to CPR,
    which no one has measured (2.23).
  - The 11 tagged sites are 9 × `// V1 grant:` and 2 × `// V1 reflex:` (Surgery.Walk self-walk, Stranded.SendHome).

## 7. Approximations (docs/APPROXIMATIONS or the integrator's list)

- **A-10.9 FreeWhy** (`Medical/Plan/FreeWhy.cs`):
  - A free-text zh-TW reason from another module (CarePlan, surgery, helm) maps to a `WhyId` by fragment ("走不到" → Unreachable, "在忙" → Busy, …).
  - zh-TW keeps the full sentence as written; other languages get `WhyWords.Of(id)` (G5), with Busy/None as the fallback.
  - The exactness of a translated reason is approximate.
- **R20 reclassifications against C0's reading** (each line carries its reason):
  - hold: BattleDoors 98/124, Gunnery.Fight 101, Gunnery.Leases 312, Gunnery.Watch 110/193, FiringLanes 225 (cache
    age), Resuscitation.Mission 42, BloodBank.Drawing 176/184.
  - instance: MineWait 37.
  - Cadence.DueNow (no first-run offset; life-critical, as C0 listed): Passengers, Resuscitation, OutsideRescue, Rounds,
    MedicalCrafting, Surgery ×2, Triage, Watch, Doorways.Patrol, StayInside, Teamwork.
  - `BloodBank.DecideNow` sets its next run to now and its next start to 0, because a Cadence value of 0 means "wait the
    offset".

## 8. Ratchets after K2 (lint with the Shared path)

| Rule | C0 | Now | Note |
|---|---|---|---|
| R20 | 122 | 42 | K2 0 (K1 2, K3 38, integrator 2) |
| R37 | 25 | 2 | App/Reports.cs only (§3) |
| R38 | 31 | 20 | K2 3 (§6) |
| R39 | 13 | 9 | K2 0 |
| R29 | 169 | 165 | from the dead-code deletions |

## 9. Dead code deleted (NOTES-C0-deadcode rows in K2 folders)

18 members deleted. Each had one reference in the repo, its own definition, and no reflection or XML name:
- CloseCombat: `GateMemos`, `ShooterSlotFree`, `InSelfDefence`, `StoodAside`
- `InjuryLog.HitsOn`, `Kills.Subscribed`
- Gunnery: `PlayerAtLegacy`, `LastPlanHolders`, `Knows`
- `AIObjectiveEscort.NoPlaceFor`, `DoseLog.WrongOf`
- `Patients.PickCaregiver`, `Patients.LiveOrder`, `Resuscitation.FetchText`
- MedicalKnowledge: `IsDerived`, `UnbackedPairs`
- `HelmWatch.PlayerAtHelmLegacy`, `Teamwork.CarryDestination`

Kept, with the reason:
- The name is shared by other members, so a text search cannot prove it unused; left for K1's deadcode owner:
  - `InjuryLog.LastHitBy` overload, `GunProfile.Against` (set by the settings reader), `TurretFirst.Now`, `Lights.Find`
  - `LevelDangers.Summary`, `AIObjectiveSiteWork.Status`, `CarePlan.ResultFields`, `Surgery.Describe`, `Triage.Track.Next`
  - `DoorTouch.Holds`, `LocalPath.Cancel`
- `Resuscitation.PausesSteps` 2-arg: a doc cref names it.
- `NtBridge.Version`: the bridge's API.
- `MedicalKnowledge.Source.Learned`, `AIObjectiveOutsideRescue.FailKind.None`: enum values.

## 10. CHANGELOG bullets (2.22.10, K2)

English:
- Neurotrauma: its core capabilities (surgery, blood types, fractures, organs, consciousness) are declared whenever its
  code is loaded. `<Integrations neurotrauma>` now turns off only the adapter's extras (affliction aliases). The medical
  code asks the capability instead of "is Neurotrauma there". The load line says `核心能力 N（不受開關影響）`.
- Reasons are typed. The open-water lines (`water.why.lane/risk/busy/nobody`), "no surgeon", "no helmsman", the care
  plan's board reason and the bed call say the reason in the speech language. zh-TW keeps the original sentence.
- A non-surgical bed call ("lie down on the bed or stand within two metres") is now a line id in three languages.
- Ship-wide calm questions in medical crafting, the deferred care plan and gun rotation read `ShipMode.Gate`.
- 80 raw timers in medical, combat, escort, navigation, exploration, hauling, teamwork and duties: 26 moved to Cadence,
  54 tagged with their reason.
- The merged rescue/treatment patches record one binding per body (17); the rescue modules' "patched" test is
  `Modules.Patched`.
- Live checks with one line each, printed only when something is wrong: armedwindow (a settled craft re-engaged within
  stayhold), escortgap (swims that never got in), escortammo (clutter dropped and still no rounds), stableline
  ("someone is coming" with no one coming after 60 s).
- 18 unused members removed.
- Gun/Watch onto the board and the item back-offs are moved to 2.23.

繁體中文：
- Neurotrauma：只要它的程式有載入，就宣告核心能力（手術、血型、骨折、器官、意識）；`<Integrations neurotrauma>`
  現在只關轉接的額外資料（病名別名）。醫療程式改問能力，不再問「有沒有 Neurotrauma」。載入行會寫「核心能力 N（不受開關影響）」。
- 原因改用代號：開放水域（`water.why.*`）、沒有醫官開刀、沒有舵手、照護計畫的工作板原因、叫人上病床，都用說話語言講原因；
  繁中照原句。
- 非手術的病床呼叫（「躺上去或站在床邊兩公尺內」）改成三種語言的台詞。
- 醫療製作、延後的照護計畫、砲位輪替的「船上平靜嗎」改讀 `ShipMode.Gate`。
- 醫療、戰鬥、護衛、導航、探索、搬運、協作、職務的 80 個裸計時器：26 個改用 Cadence，54 個標註原因。
- 合併的救援／治療補丁每個本體各記一筆綁定（17 筆）；救援模組「有沒有掛上」改用 `Modules.Patched`。
- 即時檢查，各一行，只在出錯時印：armedwindow（判定壓制後 stayhold 內又交戰）、escortgap（游向破洞都沒進去）、
  escortammo（丟了雜物仍沒有備彈）、stableline（說有人過去，60 秒後沒有人過去）。
- 刪掉 18 個沒有使用的成員。
- 砲位上工作板與物品退避延到 2.23。

## 11. REFERENCES rows (numbered by the integrator from R139)

- Barotrauma v1.15.40.0 `AIObjectiveManager.cs` :108-131 (`AddObjective`: a second objective of the same type replaces
  the first unless AllowMultipleInstances). Use sites: the V1 tags in K2 folders. Idea only; the same file as R138, so
  no new row is needed if R138 covers it.
- No other new vanilla reference. The armedwindow check reuses R119 (Turret.LastFiredTime), and escortgap reuses
  R116/R117.
