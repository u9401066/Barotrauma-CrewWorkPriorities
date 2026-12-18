# NOTES-K6 — 2.22.8 medication order, surgery checks, station watch, dock hull keys (for the integrator)

K6 adds no switch, no LogArea and no file outside its own folders. It uses the C0 switches `<CareFixes opiateguard lifefirst
needlerenew deusizine castbandage bloodfit missingnow memokey arrestfirst>`, `<HomeFixes keepwatch stationpatient>`,
`<BoardFixes dockhulls>` and the existing `<CareFixes surgerycall>` (8M-10's speaker rule). 8M-1, 8M-2 and 8M-12 have no
switch: they only log and count. It appends two line ids to `Texts/Lines/Care.*.xml` in three languages:
`care.bed.surgeonwill` and `care.station.reason`. Everything below is a request for a file the integrator owns.

```mermaid
flowchart LR
  T[ApplyTreatment prefix] -->|DoseLog.Note| L["[CWP 給藥] line (8M-1)"]
  L --> C{CheckDose 2-6}
  W[DoseLog.Tick 5 s] --> C7[7 temporary too long / needle wearing off]
  W --> C8[8 arrest: top medic elsewhere]
  P[Surgery.WatchPromises] --> C1[1 promised, not operated]
  C --> V[Violation: red line + counters]
  C7 --> V
  C8 --> V
  C1 --> V
  V --> S[醫藥 self-check: DoseLog.Wrong / WrongText]
```

```mermaid
flowchart TD
  K[Keep lease] --> PR{KeepPresent: alive, or aboard within leash}
  PR -->|objective gone| RB[SubWatch.Rebind: KeepTick and PriorityRules postfix]
  K --> HB{ship in combat/flooding or < 60 s}
  HB -->|yes| NC[Cost +inf for others: no change of holder]
  K --> SP{hurt player at the station}
  SP -->|yes| Y[leash widened, HomeScope.KeepYielding]
  SP --> SC[Surgery.StationPatients: care or a stated reason in 30 s]
```

## 1. Work/Priorities/PriorityRules.cs (8S-1)

Re-bind the keep-watch objective in the same frame that vanilla's CreateAutonomousObjectives cleared it
(`Objectives.Clear()`, official AIObjectiveManager.cs:167 / ds 87294-87306). Add this after `TaskSpawner.EnsureTasks(...)`
in `CreateAutonomousObjectivesPostfix`:

```csharp
SubWatch.Rebind(__instance, ___character); // 2.22.8 K6 (8S-1, keepwatch): the keep-watch objective back on its lease
```

`Rebind` returns at once when keepwatch is off, the bot is not the Keep holder, or the objective is still alive. Without
this line, `SubWatch.KeepTick` re-binds within one second. That still meets the acceptance, but leaves a gap of up to 1 s.

## 2. Dev live check (Dev/DevTest.CareBoardSmoke.cs, group 醫藥)

```csharp
if (DoseLog.Logged > 0)
{
    Check("醫藥 (h)：給藥檢查沒有違規（8M-2）", DoseLog.Wrong == 0,
        DoseLog.Wrong == 0 ? $"記了 {DoseLog.Logged} 次給藥" : $"{DoseLog.WrongText()}；最後：{(DoseLog.LastWrong.Count > 0 ? DoseLog.LastWrong[DoseLog.LastWrong.Count - 1] : "")}");
    Check("醫藥 (i)：胸腔針沒有在病症還在時退掉（8M-5）", DoseLog.Warnings == 0, $"警告 {DoseLog.Warnings} 次");
}
```

Two smaller changes:

- **(g):** add `MedBrief.SlowestStep` and `MedBrief.StepsWithGc` to the message, e.g.
  `$"最長一步 {MedBrief.LongestStepMs:0.0} ms（{MedBrief.SlowestStep ?? "—"}；上限 {Fixes.FrameCap.Value:0} ms），超過 {MedBrief.StepsOverCap} 次，有回收的 {MedBrief.StepsWithGc} 步不算"`.
- **(f):** keep the check as it is. `MemoSuitable.Summary()` now shows 「略過 n」 when memokey skipped the memo. `FirstMismatch`
  starts with 「不同的是 id a→b…」 under memokey.

Group 母港 (HomePortSmoke), information only:

- `SubWatch.Rebinds` (re-binds this round);
- `Surgery.StationReasons` (8S-2 reasons given);
- `HullChart.FreedRooms` (freed-id rooms in the chart).

## 3. Dev/DevTest.DomainSmoke.cs (8S-3)

Change `DomainRoom(int id)` so that a synthetic key resolves:

```csharp
private static string DomainRoom(int id) => HullChart.HullOfKey(id) is Hull h ? $"{h.DisplayName?.Value ?? "?"}（{id}）" : $"#{id}";
```

`DomainLocalChart` builds from `h.ID` and is used only when the board has no chart. It may switch to
`HullChart.KeyOf(h)` (rooms and both portal ends) so that it and the live chart agree.

## 4. Logistics/CombatGear/CombatGear.Plan.cs:358 (not owned by any package)

```csharp
return HullChart.Graph.Seconds(HullChart.KeyOf(fromHull), from.X - o.X, from.Y - o.Y, HullChart.KeyOf(toHull), to.X - o.X, to.Y - o.Y, suited: true);
```

Without this change, a dock passage hull (freed id) falls back to the straight-line walk there. The behaviour is the same as
2.22.7, never worse.

## 5. CrewWorkPriorities/medical.xml (format doc at the top)

Document the new attribute next to the `<Treat>` attribute list:

> `fix="<attr>"`: the row is read only while that fix switch is on (a `<CareFixes>` attribute, or `Section.attr`);
> `fix="!<attr>"`: only while it is off. The table is rebuilt when such a switch changes, so it applies at once. An unknown
> name is reported by cwp_medical and the row is read.

Rows using it:

- Integrations/Neurotrauma/medical.xml: needle × pneumothorax / tamponade (`!needlerenew` old, `needlerenew` new) and deusizine × bloodloss (`deusizine`).
- Integrations/DeepSeaWarfare/medical.xml: enrichedfentanyl / enrichedmorphine (`opiateguard`).

## 6. docs/REFERENCES.md

K1 took R102–R105, so K6 cites **R120–R123** at its use sites. Renumber them at the merge if needed: the use-site comments
are in the files named.

| # | Repo | Tag | File / lines | Use site | Kind |
|---|---|---|---|---|---|
| R120 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Barotrauma/BarotraumaShared/SharedSource/Characters/Animation/HumanoidAnimController.cs` :1293-1351 (CPR: skill, cprBoost, revive chance = clamp(pow(skill·ReviveChancePerSkill, ReviveChanceExponent), min, max)·(1+cprBoost)); values from `Content/Afflictions.xml` CPRSettings :8-18 | `Medical/FirstAid/Resuscitation.ArrestFirst.cs` (CprChance), `Patients.Appraise.cs` (arrest τ) | derived |
| R121 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `.../Characters/AI/AIObjectiveManager.cs` :148-169 (CreateAutonomousObjectives, `Objectives.Clear()` :167) | `Logistics/HomeLoop/SubWatch.Keep.cs` (Rebind), PriorityRules postfix | idea only |
| R122 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `.../Items/Components/DockingPort.cs` :714, :848 (`hulls[i].FreeID()`); `.../Map/Entity.cs` :41 (IdFreed), :311-334 (FreeID) | `Board/Chart/HullChart.Keys.cs` (KeyOf), `PathCache.cs` (Find) | API fact |
| R123 | Neurotrauma (workshop 3744761298) and Deep sea Warfare (workshop 3147664299), mod content | installed 12-18 | NT `XML/Items/Override.xml` deusizine (bloodloss 30, medical 72; 20 s: bloodloss −2.5/s, bloodpressure +2/s); NT needlec −0.15/s, seal at ≥1, re-insert sets 100 (NT 2.1.1 assembly, read decompiled, not in the repo); DSW `Items/Medical/medicalitems.xml` :186-224, :253-291 | `Integrations/Neurotrauma/medical.xml` 8M-5/8M-6 rows, `Integrations/DeepSeaWarfare/medical.xml` 8M-3 rows | derived (content values) |

## 7. ARCHITECTURE A-list approximations (A-8.x)

- **A-8.K6a (CprChance):** the arrest Treat τ for a bot is capped by its vanilla revive chance, normalised by
  ReviveChanceMax. The CPR damage below DamageSkillThreshold (50) is not priced.
- **A-8.K6b (SurgeonFor):** the surgeon named in the call is the nearest available caregiver who passes SurgeonGate. The
  roster's tether and free test are not asked, so a tethered medic can still be named.
- **A-8.K6c (memokey skips):** the memo is skipped for 20 s after a dose CWP logged and while a surgery state is on. A
  player's doses are not logged, and items inside a container in the rescuer's pockets are not in the pocket stamp.
- **A-8.K6d (temporary-measure limits):** a tourniquet 300 s and a needle 600 s without definitive care planned → check (7).
  The needle is worn when needlec < 15 for 60 s with tamponade ≥ 5 / pneumothorax ≥ 15 → a warning.
- **A-8.K6e (station watch):** Surgery.StationPatients runs inside the bed pass, so only while beds are in use
  (`Surgery.Active`: Neurotrauma's station known). "Cared for" = operated, a walk or bed job, a treat lease, or a caregiver in
  the same room by a bed. The reason is CWP's own internal words (Traditional Chinese) inside the localized line.

## 8. Round line / RESULT (optional)

- **Round line:**
  `給藥：記了 {DoseLog.Logged} 次，違規 {DoseLog.Wrong}（{DoseLog.WrongText()}）；胸腔針警告 {DoseLog.Warnings}；哨站受傷說明 {Surgery.StationReasons}；留船值班接回 {SubWatch.Rebinds}`.
  Print it only when Logged > 0 or any count > 0.
- **RESULT:** `dose_logged=` `dose_wrong=`.

## 9. CHANGELOG (settle)

### English

- **Medication order (2.22.8, K6).**
  - Every dose a bot gives is logged as one `[CWP 給藥]` line: who, whom, limb, item, the affliction and its strength, the
    skill against the requirement, arrest or critical, and life %.
  - Eight live checks print a red line, with the dose quoted, only when a rule is broken:
    1. a surgery promised but not started;
    2. a non-life item given first in a crisis;
    3. an opiate given against its contraindications;
    4. a repeat dose;
    5. a prerequisite or step order broken;
    6. an unfit transfusion;
    7. a temporary measure left on too long;
    8. the top medic elsewhere during an arrest.
  - Opiates are kept from patients in respiratory or cardiac arrest, with hypoxemia ≥ 30 or with an opiate overdose ≥ 10
    (opiateguard). This includes Deep sea Warfare's enriched fentanyl and morphine.
  - Life-saving afflictions are sorted first, and casts and other steps wait while something acute can still be fixed
    (lifefirst).
  - The chest needle is renewed before it wears off (needlerenew). Deusizine is used for blood loss only from 40
    (deusizine). A cast is prepared with a plain bandage when bandages are aboard (castbandage).
  - Incompatible blood is no longer named as missing (bloodfit). An item already aboard and given is no longer called
    "missing" (missingnow). The medication memo names what changed and steps aside while a patient is opened up or just
    dosed (memokey).
  - During an arrest, a bot that resuscitates better is chosen, and no non-life crafting is started (arrestfirst).
- **Surgery call.** With surgerycall, the surgeon itself says "lie down, I'll operate", or the nearest caregiver says which
  surgeon will come.
- **Station.**
  - The keep-watch bot stays the keeper while it is aboard and within its leash. Vanilla's objective reset no longer drops
    it. No change of keeper while the ship is in combat or flooding (keepwatch).
  - A player hurt at the station gets a medic at a bed or a stated reason within 30 s. The keep-watch tether yields so that
    the keeper can help (stationpatient).
- **Dock passages.** The chart gives the docking passage's temporary hulls, whose ids vanilla frees, keys of their own, so
  they no longer merge with other rooms (dockhulls).

### 繁體中文

- **給藥順序（2.22.8，K6）。**
  - bot 每給一次藥就記一行 `[CWP 給藥]`：誰、給誰、哪個部位、什麼藥、為了哪個病症（強度多少）、技能對要求、是否心跳停止或危急、生命 %。
  - 八項即時檢查，只在違規時印紅字，並附上那次給藥：
    1. 說了開刀沒開；
    2. 危急時先給了非救命的；
    3. 鴉片類藥物禁忌；
    4. 重複給藥；
    5. 前置或順序；
    6. 輸血不合；
    7. 暫時處置太久；
    8. 心跳停止時首席醫官在做別的。
  - 呼吸停止、心跳停止、缺氧血症 30 以上或鴉片類藥物中毒 10 以上時不給鴉片類藥物（opiateguard），包括 Deep sea Warfare 的強效芬太尼和嗎啡。
  - 救命的病症排在前面，還有急症能處理時先不打石膏、不做其他步驟（lifefirst）。
  - 胸腔針快退掉前就再插（needlerenew）；神效劑治失血只在 40 以上（deusizine）；船上有繃帶時打石膏前先用普通繃帶（castbandage）。
  - 不再把血型不合的血袋說成缺的（bloodfit）；船上有、也已經給過的藥不再說「缺藥」（missingnow）；選藥快取會說出哪一項不同，病人開刀中或剛給過藥時不用快取（memokey）。
  - 心跳停止時挑 CPR 比較好的人，也不開始非救命的製造（arrestfirst）。
- **開刀通知。** surgerycall 開著時，由要開刀的醫官自己說「躺上去，我來開刀」，或由最近的醫護說哪位醫官會來開。
- **哨站。**
  - 留船值班的人只要還在船上、在繩長內就算在值班，原版重排目標不會再把它弄掉；戰鬥或進水時不換人（keepwatch）。
  - 玩家在哨站受傷，30 秒內會有醫護在病床旁，或說明原因；留船值班的繩子會放長，讓值班的人可以去救（stationpatient）。
- **港口通道。** 海圖給原版釋放了 ID 的港口通道暫時房間自己的編號，不再和別的房間混成同一間（dockhulls）。
