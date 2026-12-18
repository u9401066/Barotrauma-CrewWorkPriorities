# NOTES-K4 (2.22.6, work package K4: blood, crafting, evacuation carry)

Requests to the integrator for files K4 does not own. K4 edited no file outside its ownership list.

## 1. App/Outcomes/Outcomes.Care.cs (round line and RESULT)

- `CareReport()`, the part 做藥（危機中）k: `k = MedicalCrafting.CrisisCrafts`. This counts the crisis craft grants this round (one batch each; the take-out step is not counted).
- `CareResultFields()`:
  - `care_craft_crisis=MedicalCrafting.CrisisCrafts`
  - `evac_kept=SuitRun.CarriesKept`
  - `evac_dropped_intime=SuitRun.DroppedInTime`
- The 撤離 line needs no Outcomes change. K4 extended `SuitRun.EvacRoundLine()` in its own file. It now appends `；帶著傷患撤 c、放下傷患 dp（來得及卻放下 n）` when a casualty was kept or let go.

## 2. Dev/DevTest.CareBoardSmoke.cs

- No change is needed. 醫藥 (d) already reads `MedicalCrafting.CrisisWrong` (gated on craftincrisis && rescueboard), and 撤離 (a) reads `SuitRun.DroppedInTime` (gated on evaccarry).
- Each violation is also printed at the moment it happens:
  - `[CWP 醫藥] 危機做藥不合規則：…` (Problem, red);
  - `[CWP 撤離] X 放下 P 先撤，但…，原本來得及（自檢 撤離 (a)）` (Problem, red).

## 3. Foundation/Diagnostics/LogAreas.cs

- Add the tag "醫藥" to `LogArea.Medical`'s `Put(...)` list (line 73). The new lines `[CWP 醫藥] …` already pass `LogArea.Medical` explicitly, so this only matters for the tag map.

## 4. tools/ratchet.txt

- Lower R33 from 11 to 8. K4's three claims are now tagged `// R23 legacy rescueboard` and run only off the board:
  - `MedicalCrafting.Jobs.cs` (Assign);
  - `BloodBank.Board.cs` (Claim, moved from BloodBank.Drawing.cs);
  - `BloodTypes.Testing.cs`.
- All other ratchets are unchanged: R17 202, R19 12, R20 127, R22 424, R23 10, R29 177.

## 5. docs/REFERENCES.md (cited at the use sites as R66 / R67; renumber if needed)

| # | Repo | Tag / commit | File | Use site | Kind |
|---|---|---|---|---|---|
| R66 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Fabricator.cs` `GetRequiredTime` :861-876 (private; DegreeOfSuccess² below 0.5, else ×2; FabricationSpeed; talent tags; LINQ Sum, so it allocates), `FabricationDegreeOfSuccess` :878-889 | `Medical/Supplies/MedicalCrafting.Crisis.cs` (`CraftSeconds`: τ and the normal job's batch time, cached per (recipe, bot) for 10 s) | API use (publicized private) |
| R67 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Character.cs` `CanRunWhileDragging` :2306-2312; `AnimController.cs` `GetCurrentSpeed` :305; `HumanoidAnimController.cs` `DragCharacter` mass clamp :1565-1567 (`targetMovement *= Clamp(Mass / target.Mass, 0.5, 1)` when it can't run); `AIObjectiveRescue.cs` (OnDeselected → DeselectCharacter: another objective taking over drops the patient) | `Logistics/DivingGear/SuitRun.EvacCarry.cs` (`Dragged`, `DragSpeed`, `EvacSpeed`; why the urgent run waits while a carry is kept) | derived (the drag speed formula) / idea |

## 6. ARCHITECTURE A-list (A41–A50)

- **A47** (CraftShare 0.5). It is used by the crisis craft and also by the blood bank's emergency draw or test for a patient. That job is Life class with `CareStakes.Craft`'s stake when the patient's plan gives a clock; otherwise it gets Rest points of a life (400).
- **A48** (drag speed). It is vanilla's walk speed × Clamp(bot mass / patient mass, 0.5, 1), taken from HumanoidAnimController.DragCharacter. When the bot's own path stays in the room, the evacuation's walk out (timed at drag speed) is used instead.

## 7. Decisions K4 took where the spec's premise did not hold (please carry into the settle docs)

- **D-6.12 "blood draws never in a crisis"**:
  - The stock draw is a Rest 20 job in `ShipMode.Calm` only. When the ship mode is not live, the old flags apply.
  - The emergency draw or test for a dying patient keeps 2.22.5's gate (not while boarded). With rescueboard on, it is also blocked in a hard ship mode: Combat, Flooding or Abandon. That block is the donor's second-casualty risk named in D-6.12.
  - Why it is not blocked on `ShipMode.Crisis`: Crisis turns on for any dead letter, including that very patient's. A patient whose transfusion waits for blood would block the draw that ends the dead letter.
  - The spec's line "the ward round, BloodBank and BloodTyping were already peace-only" was not true for the emergency draw (`BloodBank.Drawing.cs` Decide: only `WorldState.Boarded` stopped it).
- **P3 (objective merges: AIObjectiveDrawBlood modes, deleting AIObjectiveBloodTest and AIObjectiveDose) is cut**, as item 1 of the cut order (SPEC §7.2). Deleting the two classes needs edits in files K4 does not own:
  - `Medical/Rounds/Rounds.cs:239` (K3);
  - `Combat/Husks/HuskMeds.cs:53` and `HuskMeds.Doses.cs:64` (nobody's);
  - `Dev/DevTest.BloodBank.cs:23,33` and `Dev/DevTest.MedReports.cs:39,157,169,172,176` (integrator).
  - It brings no player-visible gain. The objectives are unchanged; A1's compare shows no deleted classes from K4.
- **Board mode of the crafting** = rescueboard && craftincrisis && the board's jobs on. The spec says the old pick and the put-down stay "with craftincrisis=false or rescueboard=false". So with craftincrisis off, the 2.22.5 module pick and its put-down run unchanged.
- **Crisis job vs. a running normal job**: the module keeps one crafting job crew-wide. A normal (Rest) job not yet finished is released as Preempted "危機做藥優先" when a crisis craft for a life is available. It is put down, not counted as a failure, and the medicine is looked at again 60 s later.
- **Crisis job's second step**: what the crisis batch made is taken out of the fabricator by the same per-patient Life job. Vanilla's first aid does not take from a fabricator's output, and the normal take-out job runs only when quiet.

## 8. Known limit (not changed; outside §3.8)

- A diving-suit trip that DivingGear itself starts runs at `Managed.DivePriority` (59.6). That can still take over from a kept carry (vanilla then drops the patient), as in 2.22.5. Only the evacuation's own urgent run waits for the carry. When the carry is no longer in time, it is released and counted in `CarriesDropped`.

## 9. Generated files

- `docs/MODULES.md` needs regenerating (`tools\inspect.ps1 update`) for the new files:
  - `Medical/Supplies/MedicalCrafting.Crisis.cs`
  - `Medical/Supplies/MedicalCrafting.CrisisJob.cs`
- `tools/patchlist.txt`: unchanged (no patches added or removed).
- `tools/hotpaths.txt`: no additions. No K4 code runs per tick: the publishers run once a second and the appraisals once per solve.

## 10. CHANGELOG / docs text for the settle step

English:
- Medical crafting is on the work board (`<CareFixes rescueboard>` + `<CareFixes craftincrisis>`):
  - The normal job (Rest, 40 points, only when quiet) goes to the medic the board picks by the walk to the fabricator and the batch time at its skill.
  - In a crisis, when a patient's life-saving step waits for a remedy nobody aboard has and one fabricator batch makes it, one Life-layer job is published for that item only. It goes to a bot without a Life/Ship lease, a post or a damage-control job, at a fabricator no player touched in the last 10 s. Its stake is half a life at the patient's odds, due a treatment's time before the patient's clock.
  - The crafter says "We're out of [item] and [patient] needs it, I'll make some!" and takes the item out of the machine. Blood is never made this way.
- The blood bank's draws and blood typing are board jobs (`<CareFixes rescueboard>`):
  - Stock draws (Rest, 20 points) and typing (Rest, 10) only in calm.
  - A dying patient's draw is never made in combat, flooding or abandon-ship (the donor would become a second casualty).
- Evacuation keeps the casualty (`<CareFixes evaccarry>`):
  - A bot dragging someone times its way out at drag speed, so it leaves earlier.
  - If it can drag the patient out of the room before the pressure clock, it keeps the carry and says "[room] won't hold much longer, I'm taking [patient] out with me!".
  - If it can't, it drops the patient and runs, as before.
  - The round line counts kept and dropped casualties; the self-check flags any casualty dropped in time.

Traditional Chinese:
- 做藥上工作板（`<CareFixes rescueboard>` + `<CareFixes craftincrisis>`）：
  - 平常的做藥（休息層 40 點，只在平靜時）由工作板依走到製造機的時間和技能下的製作時間挑醫官。
  - 危機中，如果傷患的救命步驟缺一樣船上沒有、但一批就做得出來的藥，就只為那一樣發一個救命層工作，派給手上沒有救命／救船工作、不在崗位或損管的人，製造機必須 10 秒內沒有玩家動過。價值是半條命（用病人的機率），時限是病人時限減一次治療的時間。
  - 做的人會說「船上沒有[item]，[patient]等著用，我去做！」，做好後自己從機器取出。血袋永遠不這樣做。
- 血庫抽血和驗血型改由工作板派人（`<CareFixes rescueboard>`）：
  - 補庫存（休息層 20 點）和驗血型（10 點）只在平靜時。
  - 傷患急需輸血的抽血在戰鬥、進水、棄船時不做（捐血的人會變成第二個傷患）。
- 撤離帶著傷患（`<CareFixes evaccarry>`）：
  - 正在拖人的 bot 用拖人的速度算撤離時間，所以會提早走。
  - 拖著也來得及離開房間就繼續拖，並說「[room]快撐不住了，我帶著[patient]一起撤！」。
  - 來不及才照舊放下先撤。
  - 回合結算列出帶著撤／放下的人數，自檢會抓「來得及卻放下」。
