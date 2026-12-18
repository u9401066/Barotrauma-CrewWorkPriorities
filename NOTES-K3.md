# NOTES-K3 (2.22.5 K3: wraps, escort/warden mirrors, MemberRow bits)

Branch `wf/K3`, based on C0 `87dbf81`. K3 touched only its own files, plus `docs/MODULES.md`, which `inspect.ps1 update`
regenerated. Everything below is for the integrator.

## 1. Changes needed in files K3 does not own

1. **tools/check-all.ps1**: set `$WrapsEnforced = $true` when K3 merges. The grep already reads `wraps=7/7`.

2. **tools/inspect/Compare.cs, `Build.Put`**: without this change, `compare` with `renames-2.22.5.txt` stops with
   `twice: CwpRetreat::goTo`. C0's base already declares the protected `goTo`, and each class's private `goTo` is renamed
   onto it, so it gets one key with two shapes. A duplicate member key can only come from a many-to-one rename, because
   method keys carry their parameter lists. Keeping the first value of such a key is enough:
   ```csharp
   private static void Put(Dictionary<string, string> map, string key, string value)
   {
       // 2.22.5 K3: several old members renamed onto one base member (renames-2.22.5.txt) come out under one key: the
       // first is kept (a member key can only come out twice from a many-to-one rename).
       if (map.TryGetValue(key, out var had) && (had == value || key.Contains("::"))) { return; }
       if (map.ContainsKey(key)) { throw new InvalidDataException($"twice: {key}"); }
       map[key] = value;
   }
   ```
   K3 ran it with exactly this change, in a scratch copy of tools/inspect (section 3).

3. **docs/REFERENCES.md**:
   - New row (next number, R60): FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb13).
     - `Characters/AI/Objectives/AIObjective.cs`: `character` :154, `objectiveManager` :155, ctor :224,
       `RemoveSubObjective` :266, `TryAddSubObjective` :506–546, `Reset` :575, `CheckObjectiveState` :627.
     - `Characters/AI/Objectives/AIObjectiveGoTo.cs`: `SpeakIfFails`/`DebugLogWhenFails` :61–62, ctor defaults :209,
       repeat never completes :960–982.
     - Used in `Board/Execution/CwpRetreat.cs`, `Board/Execution/CwpGoHold.cs` (2.22.5 K3) and `Board/Machines/Mirrors.cs`
       (`character`, `objectiveManager`).
     - Type: derived (only the default values and the completion rule are relied on). Terms: R5.
   - Extend **R34**: add `AIObjectiveManager.cs` `Objectives` :60 and `Order.Objective` (read at :295, :353).
     Use site: `Board/Machines/Mirrors.cs` `Held` (2.22.5 K3). Type: API use.

4. **Foundation/Configuration/Fixes.Machine.cs:15**: the mirrors switch is no longer a stub. Change its label from
   `陪同與看守的狀態鏡像（未實作）` to `陪同與看守的狀態鏡像（唯讀；不合法的轉移只記一行問題）`.
   - **priorities.xml `<MachineFixes mirrors>` note (zh-TW)**: 開：陪同出艙的階段與顧反應爐的狀態各有一台唯讀的狀態機鏡像（狀態機檢查、cwp_board check 看得到）；表上不允許的轉移只記一行「[CWP 狀態] 鏡像不合法的轉移」並計數，不改變陪同或顧爐的行為。關：不追蹤。
   - **Texts/Settings labels** (three languages, plus `.desc`):
     - en: "Escort and reactor-warden state mirrors (read-only)" / "Each escort phase change and reactor-warden state change is checked against its state table. A move the table does not allow is logged once and counted; the bot's behaviour never changes."
     - zh-TW: 「陪同與顧爐的狀態鏡像（唯讀）」／「陪同出艙的階段與顧反應爐的狀態，每次改變都對照狀態表；表上不允許的轉移只記一行並計數，不會改變機器人的行為。」
     - zh-CN: 「陪同与看炉的状态镜像（只读）」／「陪同出舱的阶段与看守反应堆的状态，每次改变都对照状态表；表上不允许的转移只记一行并计数，不会改变机器人的行为。」

5. **Domain/Machines/Hysteresis.cs**: the Warden horizons are confirmed: Stage 600, Recall 300, Hold 900, Swapped 60.
   - Drop the "provisional" wording.
   - `WardenNearHorizon` (3600) is no longer read, because Near is the warden mirror's Ground state (D10). Delete it, or
     mark it unused.
   - Reasons (from ReactorFuel.Warden*):
     - The leash is 10–120 s and the margin 5–60 s, so a recall walk takes minutes at most.
     - The hold waits for the swap point, at most about leash + margin at the planned burn. It is longer only when the burn drops.
     - The reactor fuel's own NoRodFor (15 s) watches the pickup; the pickup itself is a walk.
     - After a swap, the reactor fuel decides within its 1 s tick.

6. **Self-check (optional; Dev/DevTest.StateMachineSmoke.cs, group 狀態機)**: one line that prints only when something is wrong:
   ```csharp
   Check("狀態機：陪同與顧爐鏡像沒有不合法的轉移", Mirrors.Illegal == 0, $"不合法 {Mirrors.Illegal} 次");
   ```
   - **Round line or RESULT field (optional, Outcomes.Round.cs)**: ` mirror_illegal={Mirrors.Illegal} mirror_late={Mirrors.PastHorizon(now)}`.
   - Without these, the problem line `[CWP 狀態] 鏡像不合法的轉移：<機器> A → B（<bot>）` (Log.Problem, LogArea.Board,
     once per machine/from/to per round) is the self-check.

7. **Legacy line**: no new switch. `<MachineFixes mirrors>` is already in the 2.22.4 legacy set.

8. **ROADMAP / SPEC table 7.3**: the escort/warden mirrors carry-in was done by K3, not K1/K4. C0 had already reassigned it.

## 2. Contract deviations (all inside K3's own files)

1. **CwpRetreat / CwpGoHold have no `Reset` override.**
   - LeaveBlast and TestGo had no reset, so a base reset would change behaviour: the go-to would start one frame sooner
     after a re-selection.
   - The other five keep `goTo = null` in their own Reset, as before.
2. **Base API extended, all protected and used by K3's subclasses only.**
   - CwpRetreat:
     - `NewGoTo(target)`: the vanilla-default go-to, quiet.
     - `LogFails`: default true; LeaveHazard false.
     - `Follow(previous)`: drop the go-to when the destination changed.
     - `StopHere()`.
     - `GoToward(target, onAbandon = null, onCompleted = null)`.
     - `CloseEnough` defaults to **0**, vanilla's default (C0 had 40). LeaveHazard overrides it to 40.
   - CwpGoHold:
     - `CheckObjectiveState` is sealed and returns `Released()`.
     - `GoToward(Func<AIObjectiveGoTo>, onAbandon = null)`.
     - `StopHere()`.
3. **Mirrors.Escort / Mirrors.Warden gained an optional trailing `AIObjective source = null`.**
   - The C0 calls still compile, and only K3's hooks call them.
   - With it, a run follows one objective: a new objective on the same bot starts a new run.
   - The module's 1 s sweep ends the run once vanilla no longer holds the objective, or the bot is dead or removed.
     The objective is held if it is in `Objectives`, in an order's `Objective`, or the `ForcedOrder`.
4. **Mirrors also exposes** `EscortRuns`, `WardenRuns` and `PastHorizon(now)`, for the integrator's check and round line.
5. **EscortMirror**:
   - Start is now **Prepare**, the objective's initial phase (AIObjectiveEscort.cs:121).
   - The words are the escort's own Status words.
   - The Held holder is "陪同命令或出艙增援的租約".
6. **WardenMirror**: Near is now Ground.

## 3. Compare (C0 87dbf81 vs K3)

`cwp-inspect compare c0.dll k3.dll tools/inspect/renames-2.22.5.txt`, run with the Put change from 1.2. Both DLLs are the
luacs DedicatedServer build.

**Wraps only** (the 7 objectives and the 2 bases, before the mirrors and the row bits): `COMPARE methods=10882/10898
same=10860 members=23689/23708 differences=53 (gone 3, new 22, shape 9, changed 19)`. Every difference is explained:

- **GONE** CwpGoHold::Reset, CwpRetreat::Reset: the C0 stubs; see 2.1. CwpRetreat::GoToward(ISpatialEntity): replaced by
  the overload with the two optional handlers.
- **NEW**:
  - Destination/Spot of each class: the base's abstract target.
  - LeaveFire NewGoTo (its FreshPath first) and Reached (the old onCompleted lambda, now a method).
  - LeaveHazard CloseEnough/LogFails (its old 40 px and DebugLogWhenFails = false).
  - The base helpers from 2.2.
- **SHAPE**:
  - The 7 classes now derive from CwpRetreat or CwpGoHold.
  - StandBy and EscortReach `Released` is protected where `CheckObjectiveState` was public, because the base's sealed
    CheckObjectiveState now calls it.
- **CHANGED**, all the same operations in a different shape:
  - 7 constructors: the `Identifier` local disappeared because the `AbandonWhenCannotCompleteSubObjectives = false`
    line moved to the base ctor.
  - Act/Plan/GiveUp bodies of each class: `RemoveSubObjective(ref goTo)` is now `Retarget()`, `if (x != previous)
    RemoveSubObjective` is now `Follow(previous)`, the TryAddSubObjective lambdas are now the base's GoToward with the
    same handlers, and RemoveSubObjective + SteeringManager.Reset is now StopHere. The display-class locals of the old
    lambdas are gone.
  - StandBy GetPriority: `Retarget()`.
  - TestGo Act: the base's GoToward also passes onCompleted = Retarget, which never runs on its repeating go-to
    (AIObjectiveGoTo.cs:960–982).
  - CwpRetreat get_CloseEnough: 40 → 0; see 2.2.
- **The go-to each class builds is unchanged** (vanilla ctor defaults, AIObjectiveGoTo.cs:209, :61–62):
  - LeaveFire and LeaveBlast: (room, repeat false, diving gear false, 1, 0), SpeakIfFails false.
  - LeaveHazard: (spot, false, false, 1, 40), SpeakIfFails false, DebugLogWhenFails false.
  - AirPocket: (room, false, false, 1, 0), SpeakIfFails false.
  - StandBy, EscortReach and TestGo build theirs in their own factories, exactly as before.

**Final K3** (with the mirrors and the row bits): `differences=103 (gone 7, new 49, shape 11, changed 36)`. Beyond the wraps:

- Mirrors: all its members; Escort/Warden have the new parameter.
- EscortMirror and WardenMirror: .cctor and Spec; WardenMirror::Horizons is gone.
- AIObjectiveEscort::SetPhase: the hook call.
- AIObjectiveFuelWatch: a backing field `state`; get/set_State is no longer compiler-generated; the ctor's initializer
  writes the field.
- Roster: BotRow, Refresh, Reset, .cctor, the new BitsOf and the botRows list.
- BotStates: Read(bot) became Read(bot, index, now); Tick passes them.

## 4. Settle text

See the final report (CHANGELOG English and Traditional Chinese).
