# NOTES-K2 (2.22.9): requests to the integrator

K2 touched only `Medical/**` and `Teamwork/**`. Everything below is outside K2's files and is
for the integrator (or K1 where noted) at the K2 merge.

## §1 Wire the surgery jobs (App/BoardKinds.cs, K1 file; REQUIRED)

Without this line no operation starts: `Surgery.Operations` now only records wants, and the
board grants the surgeon. Self-check (手術 e) prints when a want exists and `Offer` has not run
for 10 s.

In `App/BoardKinds.cs` `MedicalJobs(double now)`, after the `BloodTypes.Publish` line:

```csharp
// 2.22.9 (K2, D-6.16): the surgeon and the closer on the board (Medical/Surgery/SurgeryJobs.cs).
try { SurgeryJobs.Offer(); } catch (System.Exception e) { ModLog.Error("手術工作", e); }
```

## §2 Drop the superseded owner specs (App/BoardKinds.cs:16-18)

`Executor.Define(Patients.TreatSpec())`, `CarrySpec()` and `SeekCareSpec()` are replaced at
definition by the board specs (a spec without `When` replaces the earlier one). Remove the three
lines; then delete `TreatSpec`, `CarrySpec` and `SeekCareSpec` in
`Medical/FirstAid/Patients.Board.cs` (lines 15-35; K2 left them so the build stays green).

## §3 Dev (self-check, round line, RESULT)

- Round line: add `SurgeryJobs.RoundLine()` next to the medical round lines. It returns null
  when nothing happened. Example:
  `手術：開刀租約 2、縫合 1、沒人能做 1（醫療技能不足 1）；反應爐交接 1`.
- RESULT fields: `surgery_leases=SurgeryJobs.RoundLeases`, `surgery_none=SurgeryJobs.RoundNone`.
- LiveCheck group `手術` → `SurgeryJobs.Check(now)` (null = fine). Findings (a)-(e):
  - (a) `#<id> 有 2 個手術租約`
  - (b) `<p> 開刀中還有治療租約 N 秒` (grace 3 s)
  - (c) `<p> 傷口開著沒人縫 N 秒，也沒有原因` (after 20 + 5 s)
  - (d) `<p> 的開刀租約是 A，叫玩家的卻是 B`
  - (e) `有 N 個開刀需求，手術工作卻 N 秒沒上工作板（BoardKinds 沒接 SurgeryJobs.Offer？）`
- Round reset: `SurgeryJobs.Reset()` is already called from `Surgery.ResetOps`; nothing to add.
- `Dev/DevTest.CareSmoke.cs:191` reads `Patients.PassedOver(p)`. It now always returns null
  (the legacy pass-over is gone); remove that sweep, then delete `Patients.PassedOver` in
  `Medical/FirstAid/Patients.Treat.cs:178`.
- `Dev/DevTest.CareBoardSmoke.cs:19,29,34,99,111` read retired switches
  (`CareCarePlan`, `CareRescueBoard`, `CareEvacCarry`); they are constant on now. Drop the
  conditions when the constants are deleted.

## §4 Other packages' files

- `Work/RosterSweep/RosterSweep.cs:53-57` (K1): these site names are no longer used:
  `BuddyAid.PickHelper`, `BloodTypes.Testing`, `BloodBank.PickDrawer`,
  `MedicalCrafting.DutyOf`, `Surgery.PickSurgeon`, `Surgery.PickCloser`. Still used:
  `HealthScanner.TryStart`, `Teamwork.PickHelper`, `Lending.FindLender`, `Surgery.Examine`,
  `Surgery.BedReady`.
- `DamageControl/Reactor/ReactorFuel.Owner.cs:116` and `ReactorFuel.WardenSpec.cs:54` (K4)
  read the retired `Fixes.SurgeryRoster`; it is constant on now, so the condition reduces to
  `Surgery.Operates(bot)`.

## §5 priorities.xml `<CareFixes>` notes

- Line ~3185, craftincrisis: replace "需要 rescueboard；false＝事故中不做藥，平時做藥也回到舊的挑人。"
  with "false＝事故中不做藥（平時做藥照常在工作板上）。"
- Line ~2023 (surgeryroster): "可以等的手術就等，不叫顧爐的人" is no longer what happens. Use:
  "開刀和縫合是工作板上的工作：緊急或病人快死時算救命（工作板會放下顧爐的栓繩，由開刀的人說交接），
  不急時算支援，等有空的醫官；正在開刀的人不會被選去顧爐。"
- Line ~2187 (rescueboard) "主刀的人選不變" is now wrong. Use "主刀和縫合的人也由工作板選".

## §6 docs/REFERENCES.md rows

| Repo | Tag | File | Use site | Kind |
|---|---|---|---|---|
| FakeFishGames/Barotrauma | v1.15.40.0 | Barotrauma/BarotraumaShared/SharedSource/Characters/AI/Objectives/AIObjectiveRescueAll.cs (IsValidTarget) | Medical/Surgery/Surgery.Board.cs (the patient gate in StartGranted) | idea only |
| Neurotrauma (Workshop) | CS 2.1.1 | HF.GetSurgerySkillRequirementMet | Medical/Surgery/SurgeryJobs.cs (`SureSkill`, A-9.2 skill risk) | API semantics |

## §7 New line id (Texts/Lines/Care.*.xml)

`care.need.surgery` is used in the surgery prompt (`Surgery.SurgeonCall`) for non-Chinese
speech languages. `[what]` is the affliction's game-localized name.

- TraditionalChinese: `<cwpline.care.need.surgery>要開刀：[what]</cwpline.care.need.surgery>`
- SimplifiedChinese: `<cwpline.care.need.surgery>要开刀：[what]</cwpline.care.need.surgery>`
- English: `<cwpline.care.need.surgery>need surgery for [what]</cwpline.care.need.surgery>`

Chinese hosts still read the full need text (with the limb). A medical.xml `<Bed reason>` stays
free text (`Lines.Free` → `care.bed.need`) because it is data.

`care.surgery.none`'s `[reason]` is the gate's zh text; a non-Chinese host gets `care.why.busy`.

## §8 Ratchet deltas (lint on CrewWorkPriorities/CSharp/Shared)

R20 −1 (126→125), R22 −9 (396→387), R23 −4 (8→4), R36 −97 (562→465). R33, R34, R35 stay 0.

## §9 Tier B sites kept in K2 files (tagged `// R36 kept <key> 2.22.10`)

- `Teamwork/Assistance/Teamwork.cs:168` helpboard (the old claim; carries R35 and R33 tags too)
- `Teamwork/Assistance/Teamwork.cs:190` helpboard (`RosterSweep.PickWithFloor`)
- `Teamwork/Lending/Lending.Board.cs:129` jobswave2 (`BoardJobs.Legacy`)
- The Tier B switch reads (outsideretry, the 2.22.6.1/2.22.7/2.22.8 switches) are unchanged.

## §10 Deferred to 2.22.10 (ROADMAP, with reason)

- Reason ids for medical.xml `<Bed reason>` rows: the text is data the host edits; it needs
  per-language attributes in medical.xml, which is a data-format change outside K2.
- `Patients.TreatSpec/CarrySpec/SeekCareSpec` and `Patients.PassedOver` deletion: waits for §2
  and §3, which are in files K2 does not own.
