# Active Context

- 2027-01-02 • Check 2.28.6 in solo play and with two connected players. Switch control during a pending request, disconnect its recipient and verify the next decision and the number of orders. Repeat surgery with the final mod set.

- 2027-01-02 • Personal inventory on dev-2.28. Check interruptions, protected contents, handovers and gear requests together. Use `cwp_carry` and `cwp_board goals supply` during the next live round.

Check the clinic handoff with NTCS 2.1.2, confirm player takeover, and compare treatment selection cost in a busy round. In a boarding test, record the operator, room, responder, blocker, actual movement and the next shot. Check the gun order after the room clears.

Replay the automatic escort departure on K-01 Nautilus and the interior follow on ADVBS-013. Check multiplayer merging, low air, order changes and the handoff from a pinned guard to the return trip. The live game still uses the released build.

Check Medical Records persistence across a campaign restart. Recheck the optional medical packs when their item effects change. Automatic cautery needs a magazine check and a comparison with available dressings before it can be reconsidered.

2.28.5 needs a player check of the Workshop image on mobile and a single-player restart after updating mods. Use cwp_mods to review affected features. A first run establishes a baseline.

Check the physical box in a late-order drill. A direct order to the runner cannot prove a relay. A breach or unsafe air must still interrupt the run.

2.28.4 needs a player pass with a live shop and fabricator, an incoming private question, and an occupied outpost. Check small HUD scales, language changes and two clients. The fuel reserve drill simulates station ownership.

Check equipment preview placement in a real client alongside other tooltip mods. Keep the live installation separate from development.

> 中文摘要：2.28.3 驗證連續工作與授權。

## 2027-01-01 · Turret resupply

Keep crew equipment in the readiness count. A future stock view should split issued, free, reserved and in-transit supplies and show the last observation. Preserve surgery's ability to wait for reserved tools. Use `cwp:scenario medhandoff pressure` to check competition over a specific copy.

Exercise the same-runner change with a real patient and two medics. The controlled handoff drill checks custody and duplicate delivery. It does not assess clinical outcomes. Check fuel cancellation at a shared hatch and when an external mod reserves a crew member.

Check the UI from a player's seat within earshot of an officer and then a runner without a headset. The isolated server checks delivery and inventory but cannot verify a player's screen.

Verify a human-operated gun and opposing arcs with mixed communal stock in play. Exact armour matching and cross-turret reservation of the last box are separate follow-ups.

## 2027-01-01 · 2.28.3 continuity

Check personal forecasts and actual task ownership separately. Exercise supply handoffs, approval timeouts, two fabrication stations, and a return after radio loss.

## 2027-01-01 · 2.28.2 equipment and supplies

Repeat with the production tools scenario for wrong gas, an empty tank, a dry sidearm, a field kit
and its reservation. Observe the same gear in a real crew. Keep protected stock and player settings intact.

## 2027-01-01 · dev-2.28 · 2.28.1

Check the path from a player's answer through Outfit, Pockets, the carry ledger and escort pickup. Try a stocked
bag whose contents change on approach, a packed medic's kit and a cancelled departure. Next, compare a real
multiplayer panel with the actual handoff. Multi-crew automation and player votes remain future work.

## Current focus

- **Port supplies**. Test unavailable prompts, a maker called to an emergency, separate machines and same-recipe outputs. A medic must receive all doses before announcing success.

- **Crew production**. Test two different makers, decline, defer, missing ingredients, the player taking the finished item and leaving port.

- **Cooperation**. Compare `cwp_board goals` with who actually took each task. Check jobs sharing one patient, one vent, one leader or one request. A new target with the same numeric ID in another role must not inherit the first one's history. Check cancellation, expiry, relief and fresh rounds.

- **Station care**. Check the patient's treatment log against the radio and incident record. An abandoned rescue should leave the case open for a new hand. Retest the generated mine with the player's mod set, including a broken dock route and the trip back through a flooded room. Verify the gap between the last dressing and stabilisation. A new wound must end observation.

- **Station cave**. Compare three guards and one medic on a dry mining outpost mission with ordinary visits off. Check the leader's room, each escort's position, contact with enemies and casualty reports. Repeat after a real return and after cancellation. A follow transition alone proves no arrival. Check with radios off as well as on.

- **Security officer**. The armory reports what can be issued from shared stores. Loaded magazines have no inferred round count. Test `cwp_board assault` against actual escort orders, a busy medic, a locked cabinet, hostile docking and a second player taking command. Keep the current playtest installation frozen.

- **2027-01-01**. Keep the installed 2.28.0 candidate unchanged while the owner plays. Repeat the two-door walk, low-voltage refill, two escorts sharing one tank and delayed grant scenarios on a later isolated build. Keep the CI 3.2.1 package inactive in the campaign. Test its handoff separately.

- **Move Up validation.** Use 2.27.1 as the base and keep the 2.27.2 corrections in both trees. Recheck the station and two clients with an interrupted question before release. The diagnostics are available via the privileged board console.

- **2.28 architecture.** Preserve the existing board and feature owners. [Emergency roles](../docs/design/2.28-EMERGENCY.md) and [NT review](../docs/design/2.28-CARE.md) separate assignment from attendance and available treatments from authorized procedures.

- **Care plan review** runs offline alongside Move Up. [Design](../docs/design/2.28-CARE.md) and [commands](../tools/careplan/README.md). Keep clinical state in the game integration and assignment ownership on the existing board. A successful action, readiness to continue and a stable patient are separate observations.

- **2.28.0, Move Up.** Start with battle stations. Keep one board for the crew and separate work in progress from equipment and crew actually ready. Reuse this distinction for expeditions.
  The console commands `cwp_board team`, `battle`, `emergency` and `who` expose different views of the same work. The public API contract was checked with a stand-in. Coexistence in play and squad-wide orders are still open.

- **Workshop.** Preserve the bilingual 2.27.0 introduction, examples and diagram order. Keep the combined change note back to 2.26.2 for readers coming from 2.26.1. Verify the installed version before the owner uploads. Use footage from the published build.

- **2.27.1, 2026-12-31 (G76).** Confirm bedside work through a change of surgeon. Check that a spent battery delays the next shock on that patient while other care continues. A runner can bring a loaded bag during the approach. Check the runner, item and recipient through pickup. For the EA NTCS integration, check both load orders against the actual injector owner. The same patch also replaces the surgical kit. Once oxygen is up, stop unnecessary compressions, allow eligible brain treatment and follow torso damage through recovery. Use the five-minute NT case in [TESTING](../docs/TESTING.md). Further play should check the full mod set, a player helping and supplies for rib fixation.
- **Surgery transfer.** Recheck a bot waking at the station with the previous rescuer still holding it, and a player assisting. A walk already within reach should enter Waiting. Keep emergency drags, climbing and active care protected.

- **2.27 follow-up.** Check the two-row settings tabs and the private question in an isolated client. Keep urgent requests immediate and recheck cancellation before showing a delayed panel.

- **2.27.0, 2026-12-31.** Settings, emergency dispatch and single-action questions. Run the controlled NT scenario with the NT character marker intact. Verify the panel with two clients, compare recordings with the same crew and installed packages, and have speakers of both Spanish variants review the text.

- **Sonar pings** (2026-12-31, `fix/sonar-pings`). The XML ping carries afflictions, so counting afflictions alone
  raises a false blast clue. Check both modes, the `auto` and `off` settings and a real blast near the same console in play. Local inspection found the
  package in the Workshop cache only. See the sonar case in [TESTING](../docs/TESTING.md).

- **Cargo space** (2.27 topic). A player needs room for the next delivery before taking the mission. Check only the main sub at a safe stop. Never load, unpack or dispose of mission cargo. Only a human can ask the crew to move existing gear. Check the storage paths again when integrating the other 2.27 worktrees.

- **2.27.0, the mods module** (2026-12-24, merged, G73): `Foundation/Compatibility/Facts/Mods.cs` is the only reader of the enabled packages (lint R46),
  `Domain/Mods/ModTable.cs` the rule, `SchemaNeeds.cs` which settings need a mod: a new setting that only matters at the own station or with
  Neurotrauma gets its row there, a retired one leaves. `HomeAndHarbor.DeclareNeeds` stays in `DeclareCore`: the balance needs it with the switch off too.
  To see in play: the tab strip with 11 tabs, the "needs ..." column, food and crates still reaching the station with `homeandharbor` off, and
  `ModConfigs/CrewWorkPriorities/facts/example.txt` in a single-player round. For the release texts: the settings sync is format 2, so a client and a
  server with different CWP versions can't show each other's settings; "off" now also covers a mod's medicine, except what must never be used
  on a person, and for Home & Harbor it only means the vent nests and the dirty rooms.
- **2.27.0, the ship's watch** (2026-12-24, merged, G72): `Duties/ShipWatch` (the `Keep` lease, a tether that means "aboard": `Leases.Beyond`),
  `Domain/Watch/WatchRules.cs`, the seat in `Gunnery.Seat.cs`. To see in play: with a creature known at sea he goes to his gun and the round ends;
  nobody is called from a carry to take the watch; a leak with only one welder aboard is sealed by the watch, a single one in calm too (he leaves
  the turret for it and comes back); docked with everybody ashore, somebody comes aboard for a leak when the watch can't weld; do bots reach every periscope while docked.
  For the owner: a longer lead for the rod (now 75 s) or a short brown-out when the one sent is knocked out in the last 20 seconds; may a lone spare
  hand on watch leave the boat to reinforce an escort. For the release texts: in port the watch now sits at a turret and doesn't fire at what
  only swims by at our own berth (bots didn't man the guns there before either); only somebody with no work in hand takes over a shift; with a
  hostile known the watch still seals a leak or takes the helm if nobody else can.
- **2.27.0, the balance without deadlock** (2026-12-24, `w2270-a2`, G71): `DockGate.May` (`Crew/HomeScope`) for whatever crosses the dock,
  `Harbor.FloorOf` for what a side keeps, `Harbor.StationWant` for what the station uses up (`HomeNeeds.UsesAlone` reads a world step's use from the
  content), `TakeGate.MarkOf` for a player's marks, `Storage.MayOffer` for what may be offered to a carrier. First stay at the station: does
  `[CWP 哨站] 兩邊平衡` send no gun, suit, tool or steel over; are the generators still running after a trip; is `自檢：…沒有說法` absent.
  A new taker or counter asks `HomeScope.NotOurs`; what a thing is put into, `HomeScope.MayStore` (it knows the kept cabinets since the second reading).
- **2.26.2, merged** (2026-12-24, `int-2.26.2`, G70). Next: start it once in the test copy at the own station and look for the manager's name on the docking
  line with what is short, `[CWP 哨站] 兩邊平衡`, a full crate going to the deconstructor and back, a bot staying as a player dressed it for two minutes.
  For the owner: a gift is changed two minutes after he gave it, not at once, because his hold on a bot's gear comes first; whether a mark "a player put it here" from
  earlier rounds should still hold back stock.
- **2.26.2 in dev-2.27** (2026-12-24): what 2.27 deleted stays deleted. The station's old one-spare restock and the surplus carry are gone on both
  sides; `<Upkeep restock>` holds back the machines' rows of the balance (`Harbor.Withheld`), the cabinet over there is `Harbor.PlaceFor`'s.
- **2.26.2, the balance** (2026-12-24): `Harbor.Balance/Needs/Count/Words.cs`; design in `docs/design/2.23-STATION.md` §7. For 2.27.0: a station
  fabricator taking the station's materials (`Fabrication.Usable`), residents' tools besides the suit, the line above which the DLC sells.
- **2.26.1** (2026-12-24): what the first starts in a copy of the game showed. `AIObjectiveLeaveSub.Clearing` (clear of the hatch
  before steering for the goal), `DoorControl.HandWorked`/`CanOpen`/`NodePenaltyPostfix` (a sea hatch without a button is no way, vanilla thinks it
  is), `Haul.EntryHull(bot)`, `Mining.FaceInSight`/`StandSpot`. Mining works from the order to the cabinet on the Typhon. Reviewed after that; the repairs
  have not run in the game: one test for a way out or in (`AIObjectiveLeaveSub.SeaGap`/`WayThrough`, `DoorControl.SeaDoors.cs`; `Escort.IsExit` = somebody
  can take it, `Escort.BySea` = the sea is behind one of its doors), `AIObjectiveHaul.TryLater`, `WorldState.MayRepairNow`, F3's own texts inside its lines.
  The last look before the release: the button found by going back along a sea door's signal (`DoorControl.WayButton`) is only for getting through; the
  door patrol shutting such a door by it would have let the airlock's water in over and over (Royal Honk 2 and eight more).
  Left for 2.27.0: a hatch no waypoint names at all (12 of 250 boats), the wrong door blamed by `SelfRescue`, crystals in caves, the stowed masks.
- **2.26.0.1** (2026-12-24): 2.26.0 was released and did not load (LuaCs's compiler refused one line that the SDK's took); found by the first start in a
  copy of the game, repaired the same hour. `build.ps1` compiles with LuaCs's compiler too now. It loads on both sides and ran a short test round.
- **2.26.0** (2026-12-24): a new inside, and the repairs of 12-23. **Nobody has played it yet.**
  - State (G56, G58): `Foundation/Crews` (`Crews.Now`, `Crews.NewRound`), `Class.CrewState.cs`; a round's start is `Release`, `Reset`, the exchange,
    `Begin`. Reviewed after the conversion (12 findings, all fixed: docked is asked of the ship, nothing counts as uncovered before the first look,
    leases leave the tables before their end is told, CWP134 follows delegates, lambdas and local functions).
  - Speed and the self-check out of play (G57), the warm-up, the meter: measured offline only.
  - The repairs, merged as packages: A board and ship (14), B guns and fight (16), C medicine (6), D stores (10), E broken bones and old
    dressings (2), G help at the fabricator (5); beside them the good turret rounds (`<PreciousRounds>`). Each package was read again against the
    logs and the decompiled game. Decisions G62 to G67.
  - The final review of everything together is done: 19 findings and two more, fixed in 21 commits (5032dde4..024faf18). Release is next.
- **State of play after 12-23.** Two rounds of 2.25.2 (one player with ten bots, about 77 mods, Neurotrauma): 9 min at sea with
  crawlers and a boarder, 23 min docked. Nobody died or went down, no exception, the audit clean. 36.4 and 38.1 ms per second (3.6 and 3.8 %; the goal is
  under 1.5 %). Worst: eleven recipes picked, no part delivered; 38 of 72 of the game's own tidying runs in a fight; one crew member with broken
  ribs for three evenings and "nothing wrong" at every ward round.
- **After it: 2.27.0** (G60, G68), then 2.28.0, enemy crews and PvP. The packages' specs of 2.27.0 are written, not in this repository.

## Relevant files

- `CHANGELOG.md` / `CHANGELOG.zh-TW.md` [2.26.0]; older releases and the 2.22 roll-up are in `docs/history/` (G69).
- `docs/TESTING.md`, "What to look at in the first 2.26.0 round": the fifteen that matter most, then the figures.
- `docs/design/2.26-CREWS.md`; `tools/crews/crews.txt` (whose a field is) and `rounds.txt` (what outlives a round, and why).

## Open questions

- [ ] The first 2.26.0 evening: the fifteen rows of TESTING; above all the fabricator, a gun in under 5 s, no tidying in a fight, the second round.
- [ ] What 2.26.0 costs per second in play (offline figures say only that the work is less), and what a solve is made of (`[CWP 量測]`).
- [ ] For the owner: may the crew refill or recycle empties a player put away; may it ask its questions at any friendly outpost; somebody at the inner door
  when an outer hatch has a hole; the kept switches, 45 left (proposal: all go in 2.27.0); the reactor's warden is gone (G72).
- [ ] Built against the word of the notes, on purpose: a player's own old bandage is cut too, and he is told (`Rounds.Dressings`, one line to change).
- [ ] Repaired on the 2.27.0 branch, never seen in play: foam grenades at a cluster (lost since 2.22.8), the outside weld in calm (since 2.22.9).
- [ ] Guesses of the final review that only play can judge: nobody into a ballast tank with a creature 25 s from the hull, out at 12 s; good rounds
  brought below half a load; the board's self-check at 1 and 4 ms; no medicine for the stock while anybody has the fabricator open.
- [ ] Three values kept over a round "for now" (`rounds.txt`: `smokeQuietUntil`, `gatherCursor`, `devicesSaid`).
- [ ] Never played: a downed player carried to a bed, the help for a player at a gun or a patient, an enemy submarine's fire, several players at once,
  single player, a dedicated server, a recall at an
  outpost, a clinic, an operation in an arrest, a station under attack.

## Branches

- `dev-2.26`: everything of 2.26.0, with the final review (024faf18) and the documents (4d43f19c, corrected after it).
- `main` / `release-X`: released versions; tags `vX` from `v2.22.6`, the newest is `v2.25.2`.

## Next action

- The range gate from `v2.25.2`, push, tag `v2.26.0`, GitHub Release, install with the game closed. The owner uploads
  (`workshop/README.md`, "What to upload for 2.26.0").
- The owner's first evening, two rounds in a row; read the log against TESTING.

## Context

- Docs and `check-all.ps1` name game 1.15.40.0 and LuaCs 1.0.125; the game installed here is 1.15.41 since 2026-12-23 (Ref R260). After any
  game or LuaCs update: `publicize.ps1`, then the manual full run `check-all.ps1`, because an update can make the installed CWP fail
  to compile and the whole mod is then off.
- An offline run of CWP's code never writes into the owner's folder (G59, systemPatterns).
- A speed figure of a played round counts only when nothing else runs on the PC: builds ran during the second round of 12-23.
- Releases are pushed and installed only with the game closed; the owner tests in play and reports back.

## Updated

2026-12-31
