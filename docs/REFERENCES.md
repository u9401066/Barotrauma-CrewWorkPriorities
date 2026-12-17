# References

> 中文說明：這份表列出 CWP 參考過的所有外部來源：原版原始碼、HarmonyX、LuaCs、其他模組，以及演算法和安全規則的出處。
> 每一列寫明版本、檔案、CWP 用在哪裡，以及是「呼叫 API」、「只取想法」還是「衍生程式碼」。程式裡用 `// Ref Rn: <檔案> <成員>`
> 註明出處。反編譯的輸出不放進倉庫，新程式碼也不引用反編譯的行號。

**Design decision.** CWP keeps its own design. PathFindingOverhaul and AdvancedAIFramework are not used: no code, data or
approach is taken from them. CWP's travel times come from vanilla's own path finder (R1), and its scheduling from its own
work board and clearing house.

## How to read and add rows

- **Id**: cited in code as `// Ref R3: <file> <member>`. Ids are never reused; a row that is no longer used is marked
  *retired*, not deleted.
- **Kind**:
  - **API use**: CWP calls it or relies on what it does.
  - **idea only**: nothing is copied.
  - **derived code**: ported or adapted. A file that holds code derived from Barotrauma starts with
    `// Derived from Barotrauma <path> (v1.15.40.0, 0d8280eb13), modified for CWP. Barotrauma © FakeFish / Undertow Games, see EULA.txt (Ref R5).`
- **Adding rows**: a package lists its new rows in its `NOTES-K<n>.md`. The integrator copies them here at the merge, so
  that the ids stay in order.
- **The official source** (`FakeFishGames/Barotrauma`, read with `gh api`) is the preferred reference for vanilla. A
  decompile of the installed DLLs is only a cross-check, and it stays out of the repository.

## Table

| Id | Source | Version | File / section | Used in CWP | Kind | Notes |
|---|---|---|---|---|---|---|
| R1 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `PathFinder.cs` (`FindPath`, node penalties), `SteeringPath.cs`, `IndoorsSteeringManager.cs` (`GetNodePenalty`, path following), `AnimController.cs` (walking/running speed), `HumanAIController.cs` | `Board/Chart/PathCache.cs` (K2); `Combat/Turrets/FiringLanes.cs` (node penalty) | API use | Terms: R5 |
| R2 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `ItemPrefab.cs` (prefab lookup and aliases), `Item.cs` (load), `SaveUtil.cs`, `GameSession.cs`, `SubmarineInfo.cs` | `Foundation/Safety/SaveGuard.cs` (K1) | API use; the quiet alias lookup is **derived code, modified** (K1 adds the file header) | Terms: R5 |
| R3 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `AIObjectiveFixLeak.cs`, `AIObjectiveRepairItem.cs`, `AIObjectiveOperateItem.cs`, `AIObjectiveMoveItem.cs`, `Pump.cs`, `AIObjectiveManager.cs` | `Board/Execution/Actuator.cs` (K4), `Combat/AmmoStock/AIObjectiveStockMove.cs` | API use / subclass | Terms: R5 |
| R4 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Turret.cs` (`TryLaunch`, `ReceiveSignal`), `Projectile.cs` (`DoHitscan`, `ShouldIgnoreSubmarineCollision`), `Explosion.cs`, limb colliders | `Combat/CloseCombat/CloseCombat.Shapes.cs`, `Combat/Turrets/FiringLanes*.cs` (2.22.0.2) | API use (relies on the semantics). The lane and blast geometry is CWP's own: it reads the item XML (`<Body>`, `<Explosion>`), and no vanilla formula is ported (C0 review of both files). | Terms: R5 |
| R5 | FakeFishGames/Barotrauma | v1.15.40.0 | `EULA.txt` §1.4–1.6, §2.2.6, §3.3 | the whole mod | Licence terms | The mod may only be distributed as a mod, non-commercially. Credit FakeFish / Undertow Games, mark derived code as "modified", and keep the copyright notices. |
| R6 | HarmonyX (`0Harmony.dll` shipped with the game) | 2.16.0+5939772c9fbef2554147c68f7ca81949b1ffade8 | `HarmonyManipulator.WritePostfixes`: `__runOriginal` is declared for postfixes | `Foundation/Compatibility/Compat.Skips.cs`, the four postfixes that take `bool __runOriginal` (`InjuryLog`, `FirstAidRules`, `BloodTypes`, `BloodBank`); checked by `tools/check-all.ps1` (`HARMONY`) | API use | MIT |
| R7 | LuaCsForBarotrauma | 1.0.125 (server log: commit 1db88e75e2) | hooks `think`, `chatMessage`, `client.connected` | `App` (plugin, Lua side) | API use | — |
| R8 | Neurotrauma (CS) | 2.1.1 | the public afflictions, items and Lua globals CWP reads (see `docs/COMPATIBILITY.md`) | `Integrations/Neurotrauma/*`, `Medical` | API use | Facts about its content; no code or data is copied |
| R9 | cp-algorithms, "Hungarian algorithm (Kuhn–Munkres)", the O(n²m) listing with potentials (from e-maxx.ru); Kuhn (1955), Munkres (1957) | cp-algorithms.com, page as of 2026 | the C++ listing (`u`, `v`, `p`, `way`, `minv`, `used`) | `Domain/Scheduling/ClearingHouse.cs` `Hungarian` (since 2.21.0) | **derived code**: the C0 check found the method transcribes the listing, with `p` renamed `match` and a rectangular wrapper (`Assign`) around it | CC BY-SA 4.0: attribution here and at the use site |
| R10 | Lexicographic (pre-emptive) goal programming: Charnes & Cooper; Ignizio | — | — | `Domain/Scheduling/ClearingHouse.Layers.cs` (K2) | idea only | — |
| R11 | Fire-service rules of engagement: "risk a lot to save a savable life, a little for savable property, nothing for what is already lost". IAFC Rules of Engagement for Structural Firefighting; NFPA 1500 risk management. | IAFC Rules of Engagement (2012 revision); NFPA 1500 (2021 edition) | — | `Domain/Scheduling/Risk.cs` caps (K2) | idea only | — |
| R12 | First aid "danger first" (DRSABCD; e.g. the Australian Resuscitation Council, St John Ambulance) | — | — | the rescuer risk check and the abort when risk rises (`Actuator.Watch`, K4) | idea only | — |
| R13 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `Item.cs` `ApplyTreatment`; `ItemComponent.cs` `ApplyStatusEffects` (target Character → user); `StatusEffect.cs` duration list; `AIObjectiveRescueAll.cs` `IsValidTarget`; `Turret.cs`; `AIObjectiveGetItem.cs`; `Inventory.cs` `HowManyCanBePut` | `EffectScan.cs` (K1), boarding and extraction (K3), medical supplies (K1) | API use (relies on the semantics) | Terms: R5 |
| R14 | HaloWeapons (workshop 2613399046, 1.2) `haloitem.xml`; Deep Sea Warfare (workshop 3147664299, 1.1.41) `Items/Medical/medicalitems.xml` | as installed 2026-12-18 | `hemostaticfoam`, `combatmedicalkit` | `CrewWorkPriorities/Integrations/HaloWeapons`, `CrewWorkPriorities/Integrations/DeepSeaWarfare` | Facts about their content | No code or data is copied |
