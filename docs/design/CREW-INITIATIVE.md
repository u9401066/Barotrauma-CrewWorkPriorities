# Move Up · Crew Initiative and CWP

[繁體中文](CREW-INITIATIVE.zh-TW.md) · [Compatibility](../COMPATIBILITY.md) · [Roadmap](../../ROADMAP.md)

**For a campaign, pick one mod to direct the bots for now.** This review compares CWP 2.27.0 with the [Workshop description](https://steamcommunity.com/sharedfiles/filedetails/?id=3852883015), [FAQ](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L197-L211) and [public API 1.0](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/API.md#L1-L7) as of 2026-12-31. The two mods have not been tested together here. The Workshop page excludes mods that change bots or healing from support. The FAQ flags movement, combat, medicine and tidying as conflict risks. Changing load order cannot allocate a bot to one controller.

## CWP 2.28.0 playtest and CI 3.2.1

Downloading CI leaves CWP dispatch unchanged until the package is enabled. This comparison uses the CI 3.2.1 release notes, the [order list](https://github.com/RarestImport/crew-initiative-bugs/blob/main/FAQ.md#all-orders) and the CWP playtest build. It relies on public behaviour and interfaces.

| Scenario | Overlap | What to watch |
| --- | --- | --- |
| Wrecks, mining, escort and casualty recovery | High | CI groups individual orders under Team. Some clearance orders send the group waiting at the hatch. CWP escorts, medics and reinforcements can target the same bot. |
| Equipping and restocking | High | CI can save each bot’s everyday equipment. CWP uses roles and ammunition compatibility. `cwp_board team` reports gaps and returns without a slot editor. |
| Completing a site objective | Partial | CI offers orders for beacons, scanners and marked loot. CWP focuses on sharing people and supplies across parallel jobs and keeping hands aboard. |
| Care and tidying aboard | High risk | CI can yield automatic duties through its API. CWP has yet to declare these duties or protect CI loadout items. Test NT care and blood use separately. |

With a medic carrying a casualty, order a battle watch. Check that other hands can supply the guns, stand watch and cover the hatch while the medic stays with the casualty. Compare `cwp_board emergency`, `cwp_board battle` and `cwp_board team` against actual activity, gaps and returns. This joint scenario awaits an in-game run.

## 2.27.0 baseline

| Decision | Crew Initiative (CI) | CWP 2.27.0 | Where they can interfere |
| --- | --- | --- | --- |
| Who goes? | [Individual orders](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L35-L45) for the miner, guard and medic. [Get ready](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L59-L63) can stage several bots at a hatch and send them in together on certain clearance or arrest orders. | [Escort](../../CrewWorkPriorities/CSharp/Shared/Escort/Order/Escort.Settings.cs) controls distance, formation, support and how many stay aboard when sending reinforcements. [Mining](../../CrewWorkPriorities/CSharp/Shared/Hauling/Mining/Mining.cs) can send a miner alone. | A bot waiting at a hatch can still look available for a shipboard job. |
| What goes in the bag? | [The L window](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L67-L83) edits slots and quantities per order or bot. An optional base set is restored afterward. | [Profiles](../../CrewWorkPriorities/CSharp/Shared/Foundation/Profiles/Profile.cs) specify gear, clothes and arms. [Armory](../../CrewWorkPriorities/CSharp/Shared/Combat/Armory/Armory.Ammo.cs) matches rounds to the weapon. [Loadout](../../CrewWorkPriorities/CSharp/Shared/Work/Loadout/Loadout.PutAway.cs) resumes restocking on return. | Two routines can swap the same gear or put a required item away. CWP lacks an equivalent per-pocket editor. |
| Who brings everyone home? | [Field medic and retreat](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L233-L269) cover casualties and recall. | [Supplies](../../CrewWorkPriorities/CSharp/Shared/Exploration/Supplies/Supplies.cs) compares actual oxygen use with the route back. [OutsideRescue](../../CrewWorkPriorities/CSharp/Shared/Medical/OutsideRescue/OutsideRescue.cs) dispatches a rescuer. [StayInside](../../CrewWorkPriorities/CSharp/Shared/Navigation/Return/StayInside.cs) can restrict exits under fire. | Both controllers may attempt a rescue or disagree on whether to leave. |

**Move Up proposal.** Give a CWP expedition one roster and one return check. At the hatch show the actual bottleneck, such as a diver missing compatible rounds. Keep the guard on watch while another bot fetches supplies. On recall, account for every member and separate getting home from returning equipment. Keep enemy crews opt-in and separate from the player crew. The public interface offers no group reservation or way to edit CI's loadouts.

## Narrow 2.28 prototype

**Which part of CWP can see that another mod has a bot?**

```mermaid
flowchart LR
    P["Enabled packages"] --> N["CrewInitiative/integration.xml"]
    N --> W["mods.crewai warning"]
    C["Crew Initiative API v1"] --> I["Integrations"]
    I --> B["CWP board and leases"]
    B --> J["CWP assignment"]
    C -.-> X["Later work on item protection and duties"]
```

In 2.27.0 CWP only shows a [warning](../../CrewWorkPriorities/Texts/Lines/Ops.English.xml). The [2.28 adapter](../../CrewWorkPriorities/Integrations/CrewInitiative/integration.xml) with [`crewinitiative="auto"`](../../CrewWorkPriorities/priorities.xml) uses two read-only signals on the game thread in singleplayer or on the server. It retains the warning. CI needs version 3.2.0 or later and a compatible API major version. With no active package, leave CWP alone. With CI present but integration off, missing API or an incompatible version, keep 2.27 behaviour. A package match alone proves no handoff.

**What should happen when a bot is already on the board?**

```mermaid
flowchart TD
    A["API v1 bound"] --> R{"IsBotReserved?"}
    R -->|Yes| H["Yield CWP board work and block new grants"]
    R -->|No| D{"CanAssignExternalTask?"}
    D -->|No| K["Hold new grants only"]
    D -->|Yes or Unknown| B["Apply normal CWP checks"]
    R -->|Error| F["Delay only this check for this bot"]
    D -->|Error| F
    F -->|Life or ongoing| B
    F -->|New routine work| M["A denial lasts up to five seconds"]
    H --> T["Recheck on the next evaluation"]
    K --> T
```

[The answers](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/API.md#L17-L33) describe an instant. A positive answer grants no lock. A negative assignment hint alone must not cancel a bot's current job. A reservation can outlast the expedition while the bot travels home and restores gear. Other movement, treatment and inventory actions may still overlap.

## Handoffs left to verify before wider use

- **Return and gear.** Recheck reservations even after [release events](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/API.md#L35-L40). Events may lag by half a second. Back-to-back expeditions can skip release. If subscribed, unsubscribe on unload. Check `IsBaseLoadoutItem` before tidying, including after release. Read the loadout revision again after edits.
- **Duty owner.** [DeclareDuty](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/API.md#L55-L70) can ask CI to yield automatic shipboard care or tidying. Register only duties CWP actually covers. Declaring medical rules affects blood use. Never infer that authority from package presence. Remove registrations with `UnregisterProvider` on disable or unload. Test reserved rescuers at the hatch, even without an explicit order.
- **Player control.** [Start and cancel requests](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/API.md#L42-L53) require a living player in singleplayer and confirmation. Only orders without choices or targets can be suggested. Respect the 30-second prompt limit. An open prompt promises no action. In multiplayer, use the game's order wheel. The [host controls settings](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L170-L173) and all participants should run the same CI version.

## Isolated API checks

The 2.28 development check compiled the production `ExpeditionAdapter` and [Facts](../../CrewWorkPriorities/CSharp/Shared/Foundation/Compatibility/Facts/Facts.cs) under .NET 6 with small stand-ins for the game and the external API. Two checks passed with the provider absent and 36 passed with a simulated provider. These checks cover discovery, binding and decisions at the API boundary. They do not exercise real mod loading, board leases or in-game behaviour.

To repeat the key cases, start each run with `Facts.ClearAll()` and count calls made by `Declare` and `Bind`. Use two distinct characters.

1. Try client and server discovery with and without `CrewInitiative.CrewInitiativeAPI`. Clients must make zero calls. Reject missing methods, incompatible argument or result types, malformed versions and major versions 0 and 2.
2. Offer both a string response and an enum with `No = 18` in separate runs. On versions 1.0 and 1.3, let A answer Yes and B answer No. Only B declines new work. B may renew without consulting the advice method. Change A to Unknown and confirm ordinary CWP eligibility still applies.
3. Reserve A, release A, reserve A again. Check that the result changes immediately for A alone. A reservation blocks renewal too. Clearing registrations must stop callbacks.
4. Throw separately on A’s reservation and advice queries. B still answers. A failed query retries after two seconds. A refusal can hold ordinary new work for up to five seconds from the last denial. A live release clears it immediately. Only a live reservation ends ongoing work. New life-saving grants respect both live answers and ignore stale ones. Expect at most one error per query type per thirty seconds.

## Focused test plan

These are acceptance criteria. **No joint session has been run.** Use the same crew and loadout for each comparison. Record versions, authority, order, bot, reservation, lease, actual objective and inventory before and after each transition. With the integration enabled, run `cwp_compat` on the authority and verify that [the adapter](../../CrewWorkPriorities/CSharp/Shared/Integrations/CrewInitiative/ExpeditionAdapter.cs) has connected. Compare `cwp_board why` and `cwp_board check` with bot behaviour.

| Case | Observation required |
| --- | --- |
| CWP alone, CI alone, both with the adapter off or incompatible | Compare with each mod's baseline. When both run without a usable adapter, expect the warning and no handoff guarantee. |
| Both, compatible API, singleplayer and dedicated server | Stage a bot at a hatch, then publish a competing job. A confirmed reservation excludes it. A different free bot can still work. Verify a client cannot assign it independently. |
| Bot already working, then CI takes it | With only a negative hint, the existing lease survives. With confirmed reservation, CWP yields its board work. The player's CI order survives. Unknown advice alone leaves the board's decision intact. |
| Return, change orders immediately, cancel, end round | No early reassignment while reserved. Recheck eligibility when free. No old reservation transfers to the next round or crew. |
| Future integration tests for gear, medicine and movement | Stage missing gear, a casualty outside and one onboard. Track duplicate treatments, competing exits, item swaps and incomplete restoration. Keep the warning until these paths have been tested. |
