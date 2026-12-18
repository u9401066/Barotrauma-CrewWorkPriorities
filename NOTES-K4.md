# NOTES-K4 (2.22.7, work package K4: jobs part 2 and R26)

Requests for the integrator: these are shared files that K4 does not own. The integrator deletes this file at settle.

## 1. Edits made outside K4's list (please review at the merge)
- `Crew/HomeScope/HomeScope.Rules.cs`: one line. `IsHarborMachineType` now asks `HomeFacts.KindOfChain(typeNames) != 0` and no longer compares literals. Without this, R26 could not reach 0 for Home & Harbor, because integration.xml `owns` now lists the type names.
- `Dev/DevTest.OwnershipChecks.cs`: the literals were replaced by `HomeAndHarbor.ResourceGenerator` / `HomeAndHarbor.CreatureGenerator`. The H&H gate is now `HomeFacts.MachineTypeCount > 0`.

## 2. Wiring requests (App/Dev, integrator-owned)
- **Self-check 物流 (e)**: call `HomeAndHarbor.FactsProblem()`, which returns null when everything is fine. Otherwise it returns a zh-TW line, for example: the DLC is enabled but HomeFacts holds no machine type or pest tag. Print it only when it is non-null.
- **cwp_board / F3**: `AmmoStock.TurretRows` is the number of per-turret rows written to `StockLedger.Turret` in the last survey. It could go in the 庫存 detail line.

## 3. Ratchets (tools/ratchet.txt, lower only)
- R34: 18 → **10**. K4 retagged 8 legacy claims with `// R34 legacy jobswave2`: Refuel, Recharge, Extinguishers, TurretAmmo, AmmoStock, Sidearm (×2: own and handover), Armory quartermaster, and HuskCure.
  - The lint counts what is left after the K2 merge. Lower the ratchet to that measured number.
- R29: 173 → **170**. TurretAmmo now reads `WorldState.InCombat` once per Update.
- R26 stays at **1**. Home & Harbor has no literal left outside Integrations/.
  - The remaining hit is `"Enhanced Armaments"` in `Dev/DevTest.WearRatingSmoke.cs:313`, which is integrator-owned.
  - Moving it to an Integrations fact (for example an EnhancedArmaments package-name const) brings R26 to 0.
- lint R6 CHOOSERS: no change is needed. `Extinguishers.Start` still lives in Extinguishers.cs and calls `HomeScope.MayStore`.

## 4. Board groups (Texts/F3 labels if the board list shows them translated)
These are the new BoardJob groups. They are zh-TW constants, as the medical groups are:
- 換燃料 (Refuel)
- 換電池 (Recharge)
- 滅火器 (Extinguishers)
- 送彈 (TurretAmmo)
- 彈藥庫存 (AmmoStock keeper)
- 常備武器 (Sidearm)
- 代領 (Armory quartermaster)
- 屍化解藥 (HuskCure)

The existing group 裝填 (AmmoStock reload) is unchanged.

## 5. Not done or deviations
- **W4 (FreeNeed → BotStates.Free)**: `BotStates.Free` does not exist at C0.
  - HuskMeds.Doses and Armory.Arming keep `FreeNeed.Legacy`, unchanged.
  - If the integrator adds the accessor, this is a two-line change.
- **FailMemory**: the per-bot back-offs on the board come from the actuator's automatic note with `lease.EndCause` (Failed/Stalled/Unreachable…).
  - The item-level back-offs stay as they were in 2.22.6: Refuel `badSpares`, Extinguishers `skip`, TurretAmmo `NoRunnerUntil`, Sidearm/Armory per-weapon marks.
  - The new EndCauses BadSpare/Taken/RetryAmmo/TurretRun/CraftRetry/Refused are not noted explicitly by K4. Their Cooldowns entries stay available.
- **ItemIndex readers**:
  - `PlayerRequests.Ask` walks `ItemScan.World`.
  - FabHelp/Route use `ItemScan.Candidates` / the snapshot's ByPrefab.
  - `Recharge.AnyFresh` uses `ItemScan.Candidates`.
  - No `ItemIndex.` reference is left in K4 files, so ItemIndex.cs can be deleted at settle (K2's files permitting).
- **HomeAndHarbor's constructor declares the base facts whenever the DLC is enabled**, legacy round or not. A legacy round therefore keeps the 2.22.6 answers (pens, machines and pests were recognised in 2.22.6 too).
