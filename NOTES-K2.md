# NOTES-K2 (2.22.6, work package K2): requests and facts for the integrator

Branch `wf/K2` on top of C0 (6de6c2f). Two commits: the code (with this file), and the regenerated
`docs/MODULES.md` + `tools/patchlist.txt` (output of `tools\inspect.ps1 update`; drop or regenerate at the merge).
check-all ended CHECK OK on the worktree (patchlist 90/90, DS ok=89, client ok=90, R19 12/12, R33 11/11).

## 1. Edits outside K2's files (unavoidable: the moved `Patches =` lines and the module position)

| File | Change |
|---|---|
| `App/ModuleList.cs` | `RescuePatches.Register(),` inserted just before `FirstAidRules.Register(),` (module 「醫療補丁」). |
| `Medical/Surgery/Surgery.cs` (nobody's) | its `Patches =` block (Act, GiveTreatment, GetPriority) removed; comment says where the bodies are called. |
| `Medical/BuddyAid/BuddyAid.cs` (K3) | its `Patches =` (Act ToAirPrefix) removed; comment. |
| `Medical/Knowledge/BloodTypes.cs` (K4) | its `Patches =` (Item.ApplyTreatment) removed; comment. |
| `Medical/Supplies/BloodBank.cs` (K4) | its `Patches =` (Item.ApplyTreatment) removed; comment. |

K3/K4: keep these four removals when you merge (the method bodies themselves are untouched and still `public static`;
their names and signatures must stay as they are, the merged patches call them: `Surgery.RescueActPrefix(AIObjectiveRescue,
float)` returns bool, `Surgery.GiveTreatmentPostfix(AIObjectiveRescue)`, `Surgery.RescuePriorityPostfix(AIObjectiveRescue,
ref float)`, `BuddyAid.ToAirPrefix(AIObjectiveRescue)`, `BloodTypes.TreatmentPrefix(Item, out float)`,
`BloodTypes.TreatmentPostfix(Item, Character, Character, float, bool)`, `BloodBank.DrawPrefix(Item, Character, out Vector4)`,
`BloodBank.DrawPostfix(Character, Character, Vector4, bool)`).

## 2. Contract issue: `Modules.Patched` (C0) and modules left without patches

`Modules.Patched(name)` requires `m.Patches != null`. Seven owners now have no patches of their own (急救不空轉, 血型, 血庫,
病床與手術, 後排救護, 同伴互助, 無效治療), so it would answer false for them forever and their bodies would never run.
Worked around inside K2 (no signature changed): `RescuePatches.OwnerOn` uses `!Modules.Gated` for an owner whose `Patches`
is null and `Modules.Patched` otherwise (the merged module itself is unpatched while gated, so both agree). Optional
Foundation fix at the merge: in `Patched`, treat `Patches == null` as "installed while not gated" (then OwnerOn could call
`Patched` alone). Not required.

## 3. Requests (integrator-owned files)

### 3.1 `Dev/DevTest.PatchSmoke.cs`: the allow list
`MultiPatchAllowed = { "AIObjectiveRescueAll.*", "Inventory.PutItem" }` (drop `"AIObjectiveRescue.*"` and
`"Item.ApplyTreatment"`: one CWP host per method now; both Item.ApplyTreatment registrations are TreatPatches').
`AIObjectiveRescueAll.IsValidTarget` keeps two hosts (FirstAidRules, NeurotraumaCare): stays allowed.

### 3.2 `tools/hotpaths.txt` (R19 stays 12, tried locally)
```
# 2.22.6 (K2): the suitable-treatments memo (every GetSuitableTreatments call on the authority).
MemoSuitable.Run
MemoSuitable.Replay
MemoSuitable.KeyOf
MemoSuitable.Fingerprint
MemoSuitable.Hash
```

### 3.3 `Board/Execution/FailMemory.cs`: one accessor for 醫藥 (h)
```csharp
/// <summary>2.22.6 (live check 醫藥 (h)): the most seconds left on any hold for this cause (0: none). Allocates nothing.</summary>
internal static double LongestLeft(EndCause cause, double now)
{
    double most = 0.0;
    foreach (var e in entries.Values)
    {
        if (e.Cause == cause && !e.Danger && e.Until - now > most) { most = e.Until - now; }
    }
    return most;
}
```

### 3.4 `Dev/DevTest.CareBoardSmoke.cs`: 醫藥 (c)(f)(g)(h)(i) (append to `CareBoardSmoke`)
```csharp
string spans = RescuePatches.SpanProblems();
Check("醫藥 (c)：補丁：醫療同一方法只剩允許清單，合併的優先範圍內沒有別人的補丁", spans == null, spans ?? "");
if (MemoSuitable.Lookups > 0)
{
    Check("醫藥 (f)：選藥快取：抽查一致，每次命中都照樣記下在問誰", MemoSuitable.Mismatches == 0 && MemoSuitable.AskedReplays == MemoSuitable.AskedHits,
        MemoSuitable.FirstMismatch ?? $"命中 {MemoSuitable.Hits}/{MemoSuitable.Lookups}、抽查 {MemoSuitable.Samples}、Asked {MemoSuitable.AskedReplays}/{MemoSuitable.AskedHits}");
}
if (Spread.Done("醫療回報") > 0)
{
    Check("醫藥 (g)：醫療回報每一步都在畫格上限內", MedBrief.StepsOverCap == 0,
        $"最長一步 {MedBrief.LongestStepMs:0.0} ms（上限 {Fixes.FrameCap.Value:0} ms），超過 {MedBrief.StepsOverCap} 次");
}
double now = Timing.TotalTime;
Check("醫藥 (h)：失敗記憶：醫療的暫停都不比原因的秒數長",
    FailMemory.LongestLeft(EndCause.RescuePause, now) <= RescueGate.PauseSeconds + 0.01 &&
    FailMemory.LongestLeft(EndCause.FetchFailed, now) <= Cooldowns.FetchFailed + 0.01 &&
    FailMemory.LongestLeft(EndCause.TreatBackOff, now) <= Cooldowns.TreatBackOff + 0.01,
    $"放棄後暫停 {FailMemory.LongestLeft(EndCause.RescuePause, now):0}/{RescueGate.PauseSeconds:0}、拿東西失敗 {FailMemory.LongestLeft(EndCause.FetchFailed, now):0}/{Cooldowns.FetchFailed:0}、救治退讓 {FailMemory.LongestLeft(EndCause.TreatBackOff, now):0}/{Cooldowns.TreatBackOff:0} 秒");
if (HazardEmitters.Count > 0)
{
    Check("醫藥 (i)：宣告的危險源都找得到", Hazards.DeclaredEmittersMissing() == 0, $"宣告 {HazardEmitters.Count} 個，找不到 {Hazards.DeclaredEmittersMissing()} 個（改名或移除了？）");
}
```
(c) also covers "Item.ApplyTreatment at most 2": the allow-list change in 3.1 plus the patchlist (2 TreatPatches lines).
`MissingOwners` (a renamed owner module) is part of `SpanProblems()` and is also said once in red at install.

### 3.5 `App/Outcomes/Outcomes.Care.cs`
- `CareResultFields()`: `care_memo_hit={MemoSuitable.HitPercent}` (-1 when nothing was asked this round).
- `CareReport()` (醫療 round line), K2's part: `選藥快取命中 {MemoSuitable.HitPercent}%（抽查 {Samples}、不符 {Mismatches}）`
  and, when `RescueGate.CacheAsks > 0`, `急救判定快取命中 {100*CacheHits/CacheAsks:0}%`. `RescueGate.Summary()` (cwp_status,
  owned by K2) already ends with both (`MemoSuitable.Summary()`).

### 3.6 `docs/REFERENCES.md` (spec R-6.n = R(63+n); K2's rows)
| Ref | Source | Version | What | Use site | Kind |
|---|---|---|---|---|---|
| R68 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Characters/AI/Objectives/AIObjectiveRescue.cs`: `OnAbandon` :50, `Act` :62, `GiveTreatment` :257 (asks `GetSuitableTreatments` per affliction :289, :337, then scores items for that affliction), `ApplyTreatment` :483, `CheckObjectiveState` :488, `GetPriority` :500 | `Medical/Patches/RescuePatches*.cs` (one merged patch per method), `Medical/Patches/MemoSuitable.cs` (the `Asked()` rule) | idea + constraint |
| R70 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Characters/Health/CharacterHealth.cs` `GetAllAfflictions()` :315 (the affliction dictionary's key collection), `GetSuitableTreatments` :1295 (clears, then fills from the afflictions' strengths and thresholds) | `Medical/Patches/MemoSuitable*.cs` (what the memo keys on; vanilla's body always runs) | derived (property read) |
| R71 | BepInEx/HarmonyX | 2.16.0 (the game's `0Harmony.dll`, 2.16.0+5939772c) | `HarmonyManipulator.WritePrefixes` (every prefix is called; a bool prefix ANDs into runOriginal), the `__state` locals keyed by the patch method's `DeclaringType.FullName`, the patch order (priority descending, then index) | `Medical/Patches/RescuePatches.cs` (merging keeps the order and the AND), `TreatPatches.cs` (one shared `TreatState`), `RescuePatches.Spans.cs`; extends R6 | derived (behaviour read from the shipped assembly) |
| R72 | evilfactory/LuaCsForBarotrauma | 1.0.125 (workshop 2559634234) | `Lua/DefaultHook.lua` :15–26 (`Hook.Patch("Barotrauma.Item", "ApplyTreatment", …, Before)` raising `item.applyTreatment`) | `Medical/Patches/TreatPatches.cs` (BloodTypes stays at Normal beside it) | idea only (where foreign patches sit) |

Neurotrauma 2.1.1's own `Item.ApplyTreatment` prefix (NeurotraumaCS `ApplyTreatment_Prefix`, void, default priority) is
a fact about the installed mod (as R65); add it to R65's row or as R73 if you prefer one row per fact.

### 3.7 APPROX ids (docs/ARCHITECTURE A41–A50 at the settle step)
- K2 cites **A49** (A-6.9, a brief made over several frames may mix two moments; MedicalKnowledge.BriefSteps.cs, MedBrief.Slices.cs).
- Two approximations K2 adds that the spec's A-list does not have; proposed **A51** and **A52**:
  - A51: the suitable-treatments memo answers from up to one game second earlier for the same user, patient, limb, flags,
    afflictions, vitality and oxygen and the same vanilla answer; what else the rules read (stock, reserve, urgency, the
    user's pockets) may have changed inside that second. One call in 64 is compared; a difference turns the memo off for
    the round (醫藥 (f)).
  - A52: `RescueGate.AllowsCached` answers from up to one game second earlier (any failure-memory note or the pair's
    pause starting or ending clears it).
- **A28 is closed** by K2 (MedBrief.Slices.cs comment removed; docs/ARCHITECTURE(.zh-TW).md lines 88/421 and 78/327 still
  describe it: settle step).

## 4. Facts for K1 (and the CarePlan/appraisal)

- **FailMemory keys.** RescueGate's pause and Resuscitation's failed fetch are FailMemory entries with `rescueboard` on, under
  their own sub-keys of the patient's Treat key: `RescueGate.PauseKey(p)` = `(Treat, p.ID, 1)` (EndCause.RescuePause,
  seconds = `<RescueGate wait>`), `Resuscitation.FetchKey(p)` = `(Treat, p.ID, 2)` (EndCause.FetchFailed, 60 s). They never
  hold the Treat lease (`Patients.TreatKey(p)` = sub 0, which K1's TreatBackOff uses): the pause only ever held the gate's
  verdict (CPR, air and a drag still went at once). K1's appraisal sees the pause through `RescueGate.AllowsCached`
  (false while it holds), so it must not read `FailMemory.Holds` on sub 1/2 itself. A `Leases` grant should keep calling
  `RescueGate.ClearWait(bot, patient)` (it now also ends the FailMemory pause).
- **Aliases.** `MedicalKnowledge.ConceptSet(rule, concept, literals, handledElsewhere)` returns the literal ids plus every
  loaded affliction an adapter declared for the concept (minus ids another CWP rule handles), built once per round
  (reset in `Resuscitation.Reset`), no allocation after. `MedicalKnowledge.StrongestOf(c, ids)`. Used by Resuscitation's
  cardiac-arrest test. Triage.Signs groups (K1) and `Surgery.Needs` fracture checks (unowned) can read it the same way
  ("fracture" ⇒ literal fracture ids; "bleeding"; "organ"): with Neurotrauma's declarations every set equals its literals.
- `MedicalKnowledge.LookingUp` (bool) is new (the memo keys on it).

## 5. Deviations to know

- **Binding report.** The Patcher records one binding per registration, so the 9 moved registrations are now 8 records
  under 「醫療補丁」 instead of 17 under their old modules ("綁定 N/M" drops by 9). The spec's "one record per old body under
  its module" would need a Foundation change (Patcher/Bindings); not done.
- **Drift.** If one merged registration fails to patch (a vanilla rename), every old body on that method is off together
  (before: only that module's patch). Said as before by the Patcher/Bindings line for 「醫療補丁」.
- **Switch flip mid-round.** A pause or failed fetch noted under one `rescueboard` setting is not seen by the other (lasts
  at most `<RescueGate wait>` / 60 s).
- **Memo key** is stricter than the spec's (vanilla's own answer exactly, vitality, oxygen, the managed/look-up flags): see A51.

## 6. CHANGELOG (settle step)

English:
- Medical patches merged (behaviour kept): the 13 CWP patches on AIObjectiveRescue are 6 (one per method), the 4 on
  Item.ApplyTreatment are 2; each old body runs in its old order, behind its old module (new module 「醫療補丁」). Total
  patches 99 → 90. The live check 醫藥 (c) says when another mod's patch sits inside a merged priority span.
- GetSuitableTreatments memo: CWP's rules on a rescuer's medicine list are remembered for the rest of the game second
  (vanilla's own list still computed every time; the "asked about" patient is recorded on a hit exactly as before). One
  call in 64 is recomputed and compared; a difference turns it off for the round (醫藥 (f)). cwp_status shows the hit share.
- The rescue gate's answer is cached per bot and patient for one second for the work board's appraisal.
- With `rescueboard` on, the pause after giving up (RescueGate, `<RescueGate wait>` seconds) and the failed fetch before
  CPR (60 s) live in the failure memory; the old tables are used only with it off.
- The medical report's spread look builds each crewmate's assessment one affliction per frame step (A28 closed); the
  longest step is checked against the frame cap (醫藥 (g)).
- Integration readers: the cardiac-arrest test reads the adapters' "arrest" aliases; declared hazard emitters are
  classified when the effect scan misses them (醫藥 (i)); blood-pack rules ask the BloodTypes capability instead of
  "Neurotrauma loaded". Same behaviour with Neurotrauma today.

繁體中文：
- 醫療補丁合併（行為不變）：AIObjectiveRescue 上 CWP 的 13 個補丁合成 6 個（每個方法一個），Item.ApplyTreatment 的 4 個合成
  2 個；每段舊程式照原本的順序執行，也照原本的模組開關（新模組「醫療補丁」）。補丁總數 99 → 90。即時自檢 醫藥 (c) 會在
  別的模組的補丁夾進合併後的優先範圍時說出來。
- 選藥快取：CWP 對救護者藥品清單的處理，在同一遊戲秒內記住重用（原版自己的清單每次照算；命中時一樣記下「正在問哪個病人」）。
  每 64 次抽一次重算比對，不一致就本回合停用（醫藥 (f)）。cwp_status 會顯示命中率。
- 急救不空轉的判定，給工作板評估時每個（船員、病人）快取一秒。
- `rescueboard` 開時，放棄後的暫停（`<RescueGate wait>` 秒）和拿東西失敗改做 CPR（60 秒）改記在失敗記憶；關掉時才用舊表。
- 醫療回報的分段檢查：每個船員的評估改成一個病症一步（A28 結案）；最長一步和畫格上限比對（醫藥 (g)）。
- 整合讀取：心跳停止的判斷讀轉接宣告的「arrest」別名；宣告的危險源在效果掃描沒認出時也能分類（醫藥 (i)）；血袋相關規則改問
  「血型」能力，不再問「有沒有 Neurotrauma」。目前裝 Neurotrauma 時行為相同。
