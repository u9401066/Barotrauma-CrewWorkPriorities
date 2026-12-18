# NOTES-K3 — requests to the integrator (2.22.8, reactor owner and power)

K3 touched only K3-owned files. These are the edits it needs in files it does not own.

## 1. Work/Priorities/PriorityRules.cs (task 7: a non-owner's autonomous reactor operate at 0)

In `GetPriority`'s reactor branch (`else if (reactor != null)`, about line 305), before the existing `hand` logic:

```csharp
// 2.22.8 K3 (reactorowner): one owner per reactor; another bot's autonomous operate on it is 0. Orders are untouched
// (this branch only sees autonomous objectives).
if (!ReactorOwner.MayOperate(character, reactor.Item))
{
    ReactorOwner.NoteNonOwnerZero(character);
    Set(__instance, ref __result, 0f);
    return;
}
```

- `ReactorOwner.MayOperate` is true when the switch is off or there is no owner yet, so 2.22.7 behaviour is kept with
  `reactorowner="false"`.
- The owner's own objective is `AIObjectiveReactorOwner`, a type from this assembly. `Executor.CwpOwned` therefore
  skips it in the profile rules, and only `Executor.Adjust` ranks it.
- `DamageControl.ReactorHand` already returns the owner (or an ordered bot) when the owner is on, so the existing
  `hand != character ? 0f` line agrees.
- The 反應爐 self-check (a) counts a non-owner's autonomous operate with priority > 0. Until this change is merged, a bot
  can still operate a stopped reactor with no hand, and that check can print it.

## 2. ErrandSource (enum, integrator)

Please append `PowerRepair = 41`. `PowerFeed.RepairSource` is the const `41` today and keys the BrokenLink repair job
`WorkKey(Job, blocker.ID, 41)`. Once the enum value exists, replace the const with `(int)ErrandSource.PowerRepair`.

## 3. Wiring / Dev / Outcomes

- **Self-check groups (Dev/):**
  - 反應爐 → `ReactorOwner.SelfCheck(List<string> problems)`.
  - 電力 → `PowerFeed.SelfCheck(List<string> problems)`.
  - Both only add lines when something is wrong.
- **Round lines (Outcomes, round end):** `ReactorOwner.RoundLine()` and `PowerFeed.RoundLine()`. Each returns null or
  empty when there is nothing to say.
- **RESULT fields:**
  - `reactor_owners=ReactorOwner.Owners`
  - `reactor_nonowner=ReactorOwner.NonOwnerZeroed`
  - `power_feed=PowerFeed.Answered`
  - `power_fixed=PowerFeed.Fixed`
  - `battery_jobs=PowerFeed.BatteryJobs`
- **Round reset:** `PowerFeed.Reset()` is optional. PowerFeed already resets itself when the round changes. ReactorFuel's
  existing `Reset()` resets the owner.
- **I6 at sea (monitor only):** `StockLedger.UncoveredAtSea(List<string> into)` fills one line per uncovered row while
  the ledger is on and the ship is calm.
- **I1 quiet dead letter for Announce rows:** `StockLedger.AnnounceLetters(List<StockLetter> into)` fills
  `(NeedKey Key, string Label, string Why, double Since)` for every row whose remedy fell back to Announce. The Board has
  no quiet dead-letter post API that K3 may call (Board/ is integrator-owned). Please post these from the I1 monitor's
  tick, or add `DeadLetters.Quiet(key, label, why)`, and feed it from here. It rides on `<StockFixes ledger>`.

## 4. docs/REFERENCES.md (new rows, FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb13))

| Id | File and site | Use site | Kind |
|---|---|---|---|
| R102 | `BarotraumaShared/SharedSource/Items/Components/Power/ReactorBase.cs`: `LastAIUser` :84, `LastUserWasPlayer` :87, `MaxPowerOutput` :112, `AutoTemp` :130, `Load` :148, `Update` :168-180 (automatic control back on when the AI user leaves), `CrewAIOperate` :401-571 (:527-539 `Override`/`autoTemp`) | `DamageControl/Reactor/ReactorFuel.Owner*.cs`, `AIObjectiveReactorOwner.cs`, `DamageControl/Assessment/PowerFeed.Batteries.cs` `Headroom` | idea-only (API use) |
| R103 | `BarotraumaShared/SharedSource/Characters/AI/Objectives/AIObjectiveOperateItem.cs`: `OverridePriority` :53, `GetPriority` :67 (:81-83 the override, :128 the LastUserWasPlayer zero, :176/:188 the autonomous zero of a running reactor's "powerup", skipped with an OverridePriority), constructor :200 | `DamageControl/Reactor/AIObjectiveReactorOwner.cs`, `ReactorFuel.Owner.cs` | API use |
| R104 | `BarotraumaShared/SharedSource/Items/Components/Power/PowerContainer.cs`: `RechargeRatio` :134, `aiRechargeTargetRatio` 0.5, `CrewAIOperate` :314 ("charge" sets half the maximum recharge speed) | `DamageControl/Assessment/PowerFeed.Batteries.cs` | API use |
| R105 | `BarotraumaShared/SharedSource/Characters/AI/Objectives/AIObjectiveChargeBatteries.cs`: option "charge" :46/:73 (the same operate objective per battery) | `DamageControl/Assessment/PowerFeed.Batteries.cs` `ActCharge` | idea-only |
| R106 | `BarotraumaShared/SharedSource/Characters/AI/Objectives/AIObjectiveRepairItem.cs`: constructor :33 (`isPriority` :29/:67/:72, a priority repair walks to another room) | `DamageControl/Assessment/PowerFeed.Repairs.cs` `ActRepair` | API use |
| R107 | `BarotraumaShared/SharedSource/Items/Components/Machines/Pump.cs`: `FlowPercentage` :47, `Disabled` :67, `HasPower` :97, `IsAutoControlled` :98, `Update` gate :154 | `DamageControl/Assessment/DamageControl.PumpWhy.cs` | API use |

The spec's provisional rows for RelayComponent and PowerTransfer are not needed: the relay and junction reading is
2.22.2's StarvedTick, unchanged.

## 5. Deviations from the spec (decisions, please record in decisionLog)

1. **Cut D-8.29 taken.** `AIObjectiveSwapRod` is kept as the Swap executor. The owner's Swap runs the 2.20.7 rod job,
   bound to the owner lease (`Job.Owned`, `Executor.Bind`), so no second lease exists. `AIObjectiveSwap` was not given a
   rod mode. Acceptance S9 therefore applies only to `AIObjectiveOpenDoor.cs` (K2).
2. **The BrokenLink repair is a BoardJob**, keyed `(Job, blocker, 41)`, not `(DamageDuty, blocker, PowerFeed)`.
   - DamageDuty keys belong to the dispatch (K4).
   - The dispatch publishes them only while damage control is active and withdraws any key it did not publish.
   - A blocker that already has a dispatch Device job is left to the dispatch: one job per item.
3. **The Leave mode publishes no offer.** Meltdown's evacuation already moves everyone, so there is no separate
   LeaveBlast executor behind the owner.
4. **The Auto mode's class is `WorkClass.Upkeep`** with a Rest-layer stake at `Config.MinPriority`. No `WorkClass.Rest`
   exists.
5. **The owner needs `reactorowner` and the Fuel kind (the warden) on.**
   - The owner kind is the Fuel kind: one key per reactor.
   - The seat in `ReactorFuel.Watch` runs the mode objectives, so `ReactorOwner.Act` returns null by design.
   - With `reactorowner="false"`, 2.22.7's warden and `PickHand` are unchanged.
6. **`ReactorFuel.Errand.cs` is legacy-tagged** (`// R35 legacy reactorowner`) and moved from `Leases.Request` to
   `RosterSweep.Claim`, so R23 falls by 1 (9 → 8). Please lower the R23 baseline at the merge.
