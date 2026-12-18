# NOTES-K1 (2.22.6 work package K1, branch wf/K1)

Requests for the integrator: files that K1 does not own. Each item names the file, the exact change, and why.

## 1. App/BoardKinds.cs: wire the CareFollowUp jobs (§3.1 B9)

In `MedicalJobs(double now)`, add one more line after `BloodTypes.Publish`, inside the same perf slot:

```csharp
try { CarePlan.PublishFollowUps(now); } catch (System.Exception e) { ModLog.Error("延後治療工作", e); }
```

`PublishFollowUps` checks `careplan` and calm itself (ShipMode.Calm while the ship mode is live, else `!Speech.Crisis()`).
The jobs use `ErrandSource.CareFollowUp` (34), the Rest layer and `Weights.CareFollowUpPoints`. Their Group is "延後治療".

## 2. App/Outcomes/Outcomes.Care.cs: the 醫療 round line and the RESULT fields (§10.2)

```csharp
internal static string CareReport()
{
    string head = CarePlan.ReportHead();                 // "醫療：病人 N、計畫 M、死信 d（最常見原因：…）" or ""
    if (head.Length == 0) { return ""; }
    // K4's "｜做藥（危機中）k" and K2's "｜選藥快取命中 h%" go in their places, as the spec line orders them:
    return head /* + K4 part */ + "｜" + CarePlan.ReportDeferred() /* + K2 part */;
}
```

- `CarePlan.ReportDeferred()` returns "延後治療 x（完成 y）".
- `CareResultFields()` gets `CarePlan.ResultFields()`, which returns " care_patients=N care_plans=M care_dead=d care_deferred=x". Add K4's `care_craft_crisis` and K2's `care_memo_hit` in the spec's order: patients, plans, dead, craft_crisis, deferred, memo_hit. The simplest way is to build the fields inline from `CarePlan.PatientCount`, `CarePlan.Plans`, `CarePlan.DeadLetters` and `CarePlan.FollowUps`.

## 3. Dev/DevTest.CareBoardSmoke.cs: 醫藥 (a)(b)(e) (§10.3)

Add these checks to `CareBoardSmoke()`. Each accessor returns null when the check holds, and the failure words otherwise:

```csharp
if (Fixes.CareCarePlan.On)
{
    string a = CarePlan.CheckOneTask();
    Check("醫藥 (a)：每個病人只有一個 Treat 工作", a == null, a ?? "");
    string b = CarePlan.CheckReasons(Timing.TotalTime);
    Check("醫藥 (b)：每個「沒人治」都有一個原因（來源：計畫）", b == null, b ?? "");
    string e = CarePlan.CheckRuns(Timing.TotalTime);
    Check("醫藥 (e)：每個有生命危險的計畫都有傷患事故，沒有治療工作的事故不會一直開著", e == null, e ?? "");
}
```

## 4. Dev/DevTest.CareSmoke.cs: TreatLeaseSmoke under rescueboard

With `<CareFixes rescueboard>` on, the board grants Treat and the owner never writes `WorkFeed.Block("沒有能處理的人…")`. The reason sits on the plan instead.

- The third sweep ("每個危急的病人都有人拿著…或寫明為什麼沒人能去") must also accept `CarePlan.Why(p) != null` or `WorkBoard.DeadLetters.ContainsKey(offer.Key)` as "stated".
- `ReserveCareSmoke` reads `Patients.PassedOver`, which only the legacy order fills. With rescueboard on it has nothing to check and passes vacuously. That is fine, but you may print 沒對象.

## 5. Teamwork/Assistance/Teamwork.Stretcher.cs (K3's file): the Carry offer

K1 does not publish the (Carry, patient) offer, because the stretcher's destination is private to Teamwork. The plan reads the live feed entry as its Carry step. At K3's merge:

- `Teamwork.CarryOffer(patient, destination)` should pass `stake: Patients.CarryStake(patient)`. That is the patient's Life stake with d = WorkCarry when explicitstakes is on, and null when it is off.
- `ScanStretcher` must keep publishing the offer while `rescueboard` is on. Gate only its `Leases.Request` (R23-tagged) on rescueboard off.

The self-check 醫藥 (a) counts a (Carry, id) key whose `Offer.Source` changes within a round (`CarePlan.CarrySourceFlips`).

## 6. tools/ratchet.txt

R33 is 9 with K1 applied, down from 11. Two `Leases.Request` sites are now tagged `// R23 legacy rescueboard`: Patients.Treat.cs (Ask) and Casualty.Board.cs (SeekOnBoard). Lower R33 by 2 at the K1 merge. R19 stays at 12 and R23 stays at 10. hotpaths.txt is unchanged.

## 7. docs/REFERENCES.md (use sites; derived)

- **R64** (vanilla `Item.ApplyTreatment` / `ItemComponent.DegreeOfSuccess`): use site `Medical/FirstAid/Patients.Appraise.cs` (AppraiseTreat, through `CareStakes.SkillChance`).
- **R65** (NT 2.1.1 `NTC.GetSkillRequirementMet`, decompiled nt211.cs:6093–6102): use sites are `Medical/Plan/CarePlan.Steps.cs` (`NtVanillaCheck` and the NtRule flag) and `Patients.Appraise.cs`.
- **V8** (vanilla `Character.CanRunWhileDragging`, Character.cs:2306–2312 at v1.15.40.0): use site `Patients.Appraise.cs` (AppraiseCarry). The drag is not timed at running speed.

## 8. docs/ARCHITECTURE(.zh-TW).md APPROX notes used by K1

- **A42:** an acute NT sign without a forecast gets `CareAcuteClock` (60 s) as the Treat offer's clock. The Treat offer is the only place that uses it.
- **A44:** the plan's skill requirement is the strongest affliction's best non-surgical remedy's `medical:L` (CarePlan.Steps). Afflictions below strength 5 are ignored.
- **A45:** the follow-up's definitive step is offered only in calm. A grant walks to the patient and hands them to vanilla's rescue loop (TreatGranted). The next offer for the same patient waits 300 s.
- **A48:** the Carry appraisal times only the walk to the patient. The drag is the stake's WorkCarry for every bot (V8: no running while dragging).

## 9. CHANGELOG (settle step)

See the K1 report. The same text is in the hand-back.
