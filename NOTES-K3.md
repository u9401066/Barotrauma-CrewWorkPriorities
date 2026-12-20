# NOTES-K3 — requests to the integrator and to K1 (2.22.9)

K3 edited only K3-owned files: `Combat/**` (not AmmoStock, Armory, Husks or TurretAmmo*), `Navigation/**`, `Escort/**`
and `Duties/**`. It also regenerated `docs/MODULES.md`, which the integrator regenerates again at the merge. The edits K3
needs in files it does not own are listed below.

## 0. What K3 did

| Area | Change |
|---|---|
| Helm (§3.7, never cut) | **Deleted:** the 2.20.7 fallback (`FallbackAfter`, `FallbackDue`, `Adopt` with its `Leases.Request`, `PickHelmsman`) and the 照 2.20.7 自己挑 line.<br>**Helm kind not on** (off, shadow or isolated): no bot is seated, and a seated helmsman leaves with 駕駛交給原版.<br>**15 s on offer with no grant:** `HelmWatch.NoGrant.cs` writes one journal line per stretch, `駕駛：工作板 15 秒沒派到人（原因）→ 交給原版｜<why>`. While a clock runs, one bot (the captain first) also says `helm.none` on the radio.<br>`helmhold` is retired. |
| Gunnery (§3.6) | **Cut item 1, deferred to 2.22.10:** Gun and Watch stay owner-solved, so R23 keeps `Gunnery.Leases.cs` `Ask`'s `Leases.Request`.<br>**Never-cut parts are done:**<br>- All five `WorkBoard.Guard` calls take two arguments.<br>- A kind that is not on means vanilla (`PostsOn`, `WatchKept`): posts, the watch and the second gunner are let go with 砲位／值班交給原版, `CanMan` is false, and the pairwise swap does not run.<br>- `BoardFree` no longer falls back to the 2.20.7 answer on an exception.<br>- `Roster.Free` takes three arguments (`Common` and `OnDamageLease` are deleted).<br>**Deleted:** the C0 stubs `GunNeedOf`/`GunCostOf`/`WatchNeedOf`/`WatchCostOf` (unused, with the flip deferred). |
| keepaboard (§3.10) | `Boarding.Spec().Budget = Water.Budget` (WaterFromAboard: unheld water places only, cap = `Water.SpareHands()`).<br>`Escort.SortieBudget(WorkKey)` gives the sortie jobs' open hands the same budget (see §1).<br>**Deleted:** `RankPlaces`, the Want/fit ranking and `NoteFit`.<br>The per-cell floor stays: blocked at 0 spare hands, with the old words.<br>`Escort.SpareAboard` now uses the same count; it also subtracts the sorties still aboard when the water offers are not live.<br>`Water.KeepAboardBroken()` is available for the live check. |
| Retired reads | Removed with their false branches:<br>- `incidentfixes` boarding/extract/waterparty/survey/turretfirst<br>- `combatfixes` gatecache/standaside/muzzlelanes/lanerescue/playerguard/turretlane/stayinside/stayholes<br>- `boardfixes` events/helmhold/poststakes/damageboard/risk<br>- `stationfixes` gunpost/track/sonarhide/contentcache<br>- `shipfixes` outsideedge |
| Investigation | **Deleted:** the own pick (Job, jobs, Start, PickBot, Follow, the R35 legacy survey claim).<br>`OnBoard` is now `BoardJobs.On`. With the board's jobs off, nobody is sent (vanilla has no such work).<br>`QuietLetter` and `Summary` no longer read survey. |
| Kept Tier B | `Escort.Reinforce` `ClaimSortie` and `PickReinforcement` (helpboard), and `Doorways.Patrol` `Send` (doorboard): tagged `// R36 kept <key> 2.22.10`.<br>`FreeNeed.Legacy` is replaced by `new FreeNeed(...)`. `PickReinforcement` now uses the identical `SortieNeed`. |
| playerguard hint | The player line `combat.guard.howto` ("set playerguard to false") is no longer said, because no switch turns the guard off any more. |

**Ratchets.** The full Shared count, measured with `tools/lint_cwp.py CrewWorkPriorities/CSharp/Shared`:

| Ratchet | C0 | After K3 | Change |
|---|---|---|---|
| R23 | 8 | 7 | **−1** (the helm's `Adopt`) |
| R36 | 562 | 502 | **−60** |
| R22 | 396 | 394 | −2 (incidental: lines deleted with the helm and investigation picks) |

All other ratchets are unchanged.

## 1. K1: the Job kind's budget hook (`Board/Jobs/BoardJobs.cs`, K1-owned)

The sortie jobs are Job-kind offers, and `BoardJob` has no budget field. Please add a static hook and read it in `Spec()`:

```csharp
/// <summary>2.22.9 (K3, §3.10): the budget of a Job key (null: none); App wires Escort.SortieBudget.</summary>
internal static Func<WorkKey, GrantBudget> JobBudget;

public static KindSpec Spec() => new KindSpec(WorkKind.Job)
{
    // ... as now ...
    Budget = key => JobBudget != null ? JobBudget(key) : GrantBudget.NoBudget,
};
```

**Wiring (integrator, `App/Wiring.cs`):** `BoardJobs.JobBudget = Escort.SortieBudget;`

**The post-pass (K1, `WorkBoard.Clearing`):**
- Read each grant's `Executor.Spec(key.Kind).Budget` **before** the solve's grants are applied. `Water.Budget` and `SortieBudget` read `Leases.Holder(key) == null` as "a new bot leaves from aboard".
- Count the dropped grants of the WaterFromAboard group for the round line `留船：出水預算削掉 n 次（留 k 人）` and for RESULT `keepaboard_cut`. k is `Escort.Settings.KeepAboard`.

Until the post-pass is live, the per-cell floor (0 spare hands → blocked) still holds. One solve could then grant one hand too many when spare ≥ 1. Self-check 留船 (b) prints that case.

## 2. Integrator: round lines, RESULT, self-checks

**Round line (工作板 or 駕駛 area).** `HelmWatch.NoGrantSummary()` returns "" or `駕駛沒派到人 n 次（交給原版）`. `HelmWatch.NoGrants` is the count, for RESULT (`board_vanilla` may add it).

**Self-check 留船 (b):**
```csharp
if (Boarding.Water.KeepAboardBroken() is string why) { problems.Add($"留船：{why}"); }
```
It prints only when someone is leaving from aboard and the spare hands fell below 0. Players are counted, never assigned.

**Self-check 留船 (a):** water grants from aboard ≤ the budget after every solve. This needs the post-pass's own data, so it is K1's or the integrator's.

**Live checks for the 2.22.8 K5 switches** (ROADMAP "From 2.22.8"; Dev is the integrator's). Each prints only when wrong:

| Switch | Check | Data it reads |
|---|---|---|
| armedwindow | With `StayInside.Holds != null`, at least one hostile craft in stay range must be Armed and not Settled. Otherwise: 「敵船已穩住仍擋出艙」. | `StayInside` has the pieces (`Refresh`, `Settled`); a small accessor can be added in 2.22.10 if wanted. Counter `StayInside.SettledCloses`. |
| escortgap | A guard escort in the water whose charge is inside a room for more than 20 s without `AIObjectiveEscort.GapEntries` growing, while a gap to the sea exists. | — |
| escortammo | `AIObjectiveEscort.AmmoDrops` grows only in combat (the objective checks `InCombat` itself). | Read with the ship mode at the moment. |
| stableline | `SubAlert.StableHeld` (K2's Teamwork) | Counts only; no check proposed from K3. |

## 3. Texts (integrator)

- No new ids. `helm.none` (Stations) is now used. `gun.none` stays unused until the Gun flip (2.22.10).
- `cwpline.combat.guard.howto` (Combat.*.xml, 3 languages) is no longer said, because it tells players to set the retired `playerguard`. Please delete it in all three languages, or reword it at settle.

## 4. priorities.xml notes (integrator, by section)

| Location | Now says | Should say |
|---|---|---|
| Board note, about line 1877 (helm) | 「15 秒沒派到人就照 2.20.7 自己挑」 | 「15 秒沒派到人就說一次原因、交給原版（下令開船或船長自己的工作）」 |
| Board note, about line 1870 (gun) | — | Should say the Gun/Watch kinds off means vanilla's gunners (posts and watch let go). |
| `<IncidentFixes>` note, about line 2218 | 「能派出去的名額先給真的派得到、又不太危險的人（不照名單順序）」 | 「一次派好幾個人時，名額先給最要緊的（工作板的出水預算；船上至少留 keepaboard 人）」 |
| `survey` bullet, about line 3522 | 「false＝舊的自己挑人、120 秒忘掉」 | Drop it: the retired-key marker line already says that "false" no longer applies. |

## 5. Deferred to ROADMAP 2.22.10 (with reasons)

1. **Gun and Watch board-solved** (§3.6, cut item 1; R23 ends at 1 at `Gunnery.Leases.cs` `Ask`). Reasons:
   - The seat planner is a joint plan, not a per-cell cost: sectors, the boss mode, sticky posts with a release delay, the make-before-break watch hand-over, the second gunner with its grace, and the medic and reserve rules.
   - F-4's 26 unexplained roster rows still need a cost term or an A-9.1 label.
   - No round has been played on 2.22.8, the last version whose gunnery assistance (8C) changed.
   - `Gunnery.Ask` is also called by `Logistics/DivingGear/DivingGear.Board.cs` (K4).

   The flip should land with `gun.none`, the 砲位 round line `砲位：租約 a（工作板授予 a、規劃器自派 0）…` and self-checks 砲位 (b)/(c).

   K3 already did the never-cut part (no 2.20.7 delegate; a struck-out or off Gun/Watch kind is vanilla). The C0 stubs were deleted, not left as placeholders. decisionLog line 63 names them, so please note their removal there.
2. **The crew sortie's ammo top-up during the sortie** (from 2.22.8, `armoryammo`). Reasons:
   - The trip and its rank are in `Combat/Armory/Armory.Arming.cs` (K4).
   - The escort's own kit already fetches rounds aboard before the exit (`AIObjectiveEscort.KitNeeds.cs` :175-186, an ammo KitNeed of `<Escort ammo>` rounds). The top-up after the escort covers what is left.
   - Running the two at once raced for the same stack (8C-12's note).
   - `armoryammo` is Tier B and unproven: no round on 2.22.8.
3. **Live checks for armedwindow, escortgap, escortammo and stableline:** §2 proposes them. They are Dev code, so they are the integrator's or 2.22.10's.

## 6. docs (settle)

- ARCHITECTURE (EN :502-504, zh-TW :401): A39 ("the spare hands … in a fixed order", `Boarding.Water.RankPlaces`) is replaced by **A-9.3**: keepaboard is the clearing house's WaterFromAboard budget. It trims greedily by value after the solve, so the highest-stake water place gets the spare hand. It is read per key:
  - an unheld place's grant counts as one more bot from aboard, even when granted to a bot already near outside (conservative);
  - a held place's transfer is not counted.
- ARCHITECTURE helm/gunnery: there is no 2.20.7 fallback any more; a kind off means vanilla.

## 7. docs/REFERENCES.md rows (please number them)

| Repo | Version | File and lines | Use site | Kind |
|---|---|---|---|---|
| FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `BarotraumaShared/SharedSource/Characters/AI/AIObjectiveManager.cs` `CreateAutonomousObjectives` :148-218 (the job's AutonomousObjectives made through `CreateObjective`), the `"steer"` case :599-610 | `Navigation/Helm/HelmWatch.NoGrant.cs` (what vanilla does after the no-grant line) | idea only |
| Barotrauma content | 1.15.40.0 (installed) | `Content/Jobs.xml` :78-86 (captain: `<Order identifier="steer" option="maintainposition" prioritymodifier="1"/>`) | same | idea only (content fact, nothing copied) |

## 8. CHANGELOG text for settle

**English**
- The helm's 2.20.7 fallback is gone. When the work board has offered the helm for 15 s without seating anyone:
  - the journal says why, once (`駕駛：工作板 15 秒沒派到人（原因）→ 交給原版`);
  - while a player's air or the combat clock runs, one bot says "Nobody can take the helm: [reason]. Order someone if you need it.";
  - after that, vanilla acts: a steer order, or the captain's own job objective.
- With the Helm, Gun or Watch kind off (board mode off or shadow, or struck out for the round), CWP seats nobody. The helmsman, the battle-station posts, the watch and the second gunner it had are let go with a reason, and vanilla's gunners take over. Gun and Watch are still planned by the seat planner, not solved by the board: that move is deferred to 2.22.10 (R23 ends at 1).
- keepaboard is a budget on the work board. When one solve would send several bots out into the water (water rescues and the crew's reinforcement sorties), the spare hands go to the most urgent places, not in a fixed order. At least `<Escort keepaboard>` able crew stay aboard; players count but are never assigned.
- 查看 (clues) goes through the work board only. With the board's jobs off nobody is sent, as in vanilla.
- The retired switches in combat, navigation and investigation are always on. The player's turret hint no longer tells you to turn off `playerguard`, because that switch is retired.

**繁體中文**
- 駕駛台不再有 2.20.7 的備援挑人。工作板掛出駕駛 15 秒都沒派到人時：
  - 紀錄寫一次原因（`駕駛：工作板 15 秒沒派到人（原因）→ 交給原版`）；
  - 玩家在水裡的氧氣、或戰鬥時鐘在跑時，一個 bot 說「駕駛台沒人能去：[原因]。需要的話請下令。」；
  - 之後交給原版：下令開船，或船長自己的工作。
- 駕駛、砲位或值班的工作板關閉（關、影子模式，或本回合出錯被隔離）時，CWP 不派人。原本的駕駛、戰鬥崗位、值班和第二砲手會說明原因後放手，交給原版的砲手。砲位和值班仍由砲位規劃器決定，還沒改成由工作板解題；這一步延到 2.22.10（R23 剩 1）。
- 「船上留人」（keepaboard）改成工作板的預算。一次要派好幾個人出水（船外支援和船員自己派的增援）時，名額先給最要緊的地方，不照固定順序。船上至少留 `<Escort keepaboard>` 個能行動的人；玩家算在內，但不會被派工。
- 查看線索只由工作板派人。工作板的差事關閉時不派人，和原版一樣。
- 戰鬥、航行、查看的已退役開關一律開。玩家開砲被擋時，不再提示「把 playerguard 設成 false」，因為這個開關已退役。
