# Active Context

> 中文摘要：目前的焦點：2.23.0（哨站就是家：家務清單、哨站用電建議、守站和應變順序、打掃和燒巢、裝箱搬、居民幫忙，採購、開刀同意、接線由玩家選）在 dev-2.23 上，審查和複查的修正都併入，等範圍檢查、發布和作者的第一局；2.22.10.2 已發布、還沒玩過。

## Current focus

- **2.23.0.1 hotfix** (2026-12-23) on `dev-2.23`: the published copy is named after the Workshop title, so `Config.ModDir` missed the
  package and fell back to LocalMods: no priorities.xml, medical.xml, Integrations or Presets for any subscriber. `Config.Package`
  finds it by name, Workshop id or a title starting with the name. Reported by a subscriber as a preset error.
- **2.23.0** (2026-12-22) on `dev-2.23`: the station is home. The crew keeps one household list (`Logistics/HomeLoop/Household`),
  reads the station's power (`StationPower` over `Domain/Home/PowerBook`, also the wiring help's overload check), defends the
  station (`Combat/StationDefence`, `StationAlarm`), cleans rooms and burns nests (`Logistics/Cleaning`), hauls piles by crate
  (`Logistics/BulkHaul`), and idle residents help (`StationHands`). Purchases, consent to surgery and wiring are the player's
  choices, as shipped unchanged (`Domain/Home/DecisionGrammar`: a yes is only the bare word). Review round 1 and recheck 1 are
  fixed (G49). Next: the range gate from `v2.22.10.2`, push, tag, install, then the owner's first round.
- **2.22.10.2** (2026-12-22) on `dev-2.22`: the life-critical medic, one supply rule (`Logistics/Supply/SupplySource`
  over `Domain/Supply/SupplyRules`), Neurotrauma data as the source, assistants fetch while the medic operates,
  surgical consumables in the stock ledger, outpost-clinic advice. C0 is committed (contracts and switches, no
  behaviour change; G44); the five packages K1-K5 are merged in order K4, K1, K2, K3, K5 and wired (G45); the review
  round (37 findings) and the settle are one commit (G46): table prep finds through its hand, the surgeon's pick is
  claimed, the closer's own ask, the arrest needle optional, `<StockFixes homelist>` new, `pressure` removed, version
  2.22.10.2 and the docs pairs. The release gate in range mode passed (failed=0 skipped=0). Recheck 2 (G47): the
  surgeon waits for a claimed copy even when it or a crewmate carries one, fetches a single copy again after an
  abandon, MissingFor asks as the surgeon, the stock ledger leaves an operation's kept items; a respiratory arrest
  mid-operation is left for 2.23. Recheck 3 (G48): a granted ledger or StockTargets move of a kept item stops
  before the pickup, MissingFor ignores a refusal while another caregiver's gate passed, the surgeon waits only for a
  claimed copy it could take once the claim lapses. Next: the range gate again, then the owner's push, tag
  `v2.22.10.2` and install.
- **2.22.10.1 hotfix** (2026-12-21) on `dev-2.22`, from the owner's first 2.22.10 round (docked at the home station,
  Neurotrauma; the player waited 10 min with a chest needle while the needles were on the sub, then vanilla ended the
  round 120 s after he went down). Three commits plus the release commit:
  - `fix(medical): bring life-savers across the dock` (`<CareFixes bringacross>`): the side rule in
    `HomeScope.RescueSource` stays (vanilla's search by identifier skips a docked outpost: `IsEntityFoundOnThisSub`
    checks the sub type; Ref R151); a runner fetches that one item (`RescueGate.NearestAcross`,
    `Resuscitation.AskAcross` via the Help kind), the surgeon fetches a tool or suture across, crisis crafting counts
    a remedy missing when every copy is hard-gated (`RescueGate.HardGatedOnly`).
  - `fix(medical): wearing-off chest needle …` (`<CareFixes wearoff>`): `Triage.Lapse.cs` (lapse clock), the Treat
    task Life within 300 s, `MedicalKnowledge.Known` and `OpOrder`, the call's deadline and escalation; needlerenew
    rows renew from needlec 30.
  - `feat(medical): round clock …` (`<CareFixes roundclock>`, `<CareFixes holdround>`): `Triage.Round.cs`,
    server only; pricing by `EndRoundTimeRemaining`; the hold at 45 s left, 300 s a round, chat lines.
  - Review round 1 (G35): `fix(2.22.10.1): over-the-dock errand brings the best life-saver …` (CanGive asks beside a
    minor remedy, one id, `NearestAcross` in order, `RequestLifeSaver` takes `f.Item`, `FirstAidRules.MayGo`,
    `HardGatedOnly` only when no errand can bring it, kit across in `ToFetch`, operate fetch looked up once);
    `fix(2.22.10.1): needle deadline said without the surgery call …` (`Surgery.Renew`, `care.bed.renew`,
    `Triage.RenewBelow` replaces `LapseLife`); `fix(2.22.10.1): round hold says its start once …` (announced once per
    fall, 30 s restart wait, CPR keeps it, `notsavable` after 5 s falling, runs before the `<Triage>` switch, reasons
    `up`/`gone`/`stopped`); VANILLA-NOTES free cam corrected.
  - Review round 2 (G36): `fix(2.22.10.1): CPR errand picks as 2.22.10 with bringacross off` (D1 for the grant's item
    and the sort); `fix(2.22.10.1): crisis craft counts a wearing-off needle …` (`lifeCase` + `Triage.WearingOff`);
    `fix(2.22.10.1): over-the-dock errand survives a pause, a Help switch-off and no runner` (`Resuscitation.Across.cs`:
    `OwnFetch` after the board's 3 s grace, `AcrossErrand` skips the abandon pause, `AcrossStuck` feeds
    `HardGatedOnly`, Help off lets a run finish); `fix(2.22.10.1): round hold end lines wait for no restart …`
    (`holdEndPending`, Describe says "預估").
  - Review round 3 (G37): `fix(2.22.10.1): a wearing-off needle passes the station gate and the leash`
    (`FirstAidRules.LifeWork`); `fix(2.22.10.1): over-the-dock errand follows the Treat lease, stops with bringacross
    off`; `fix(2.22.10.1): needle renewal line only once it may be renewed …` (`Surgery.LapseKey`); `fix(2.22.10.1):
    round hold end lines never contradicted by another player's hold` (`Triage.OtherDown`, master switch, "最多約").
  - Review round 4 (G38): `fix(2.22.10.1): CPR medic fetches a life-saver over the dock itself …`
    (`CprFetch.OwnAcross`, `Resuscitation.CprOwnFetch`, `CprAcrossStuck`; the across errand ends on undock or runner
    off); `fix(2.22.10.1): needle deadline in minutes, no CJK space …` (`care.bed.deadline.min`, `OpOrder` keeps a more
    urgent need, start line `ReachableOrAcross`); `fix(2.22.10.1): a held sign wears off only from the strength its
    needle row starts at` (`Triage.RenewFrom`); `fix(2.22.10.1): round hold says the death after a held-back end …`
    (`SayPendingEnds`, `HoldLeast`).
  - Review round 5 (G39): `fix(2.22.10.1): CPR medic's failed fetch over the dock is noted at once …` (`OwnFailed` on
    abandon, `SettleOwn` instead of a silent clear); `fix(2.22.10.1): a needle to renew makes the patient a first-aid
    target at full vitality` (`RescueTargetRules`, `RescueDonePrefix`, `Patients.Bar` Life, medrules case);
    `fix(2.22.10.1): a held sign counted for its lapse stays counted …` (`Triage.Counted` latch, `Lapse.From`,
    `Operated`/`OpOrder` `atLeast`); `docs(2.22.10.1): vanilla's round-end branches in their real order` (R152).
  - Review round 6 (G40): `fix(2.22.10.1): CPR on a patient of an over-the-dock errand starts its fetch clock fresh`
    (`DecideFetch`); `fix(2.22.10.1): needle renewal offered on Neurotrauma's low step …` (`MedicalKnowledge.FromOn`,
    `RenewSwing`, `RescueDonePrefix` `CarriesRenewal`, `RescueGate.Retry`, medrules 4.3 case); `fix(2.22.10.1): the
    surgery plan keeps a held sign's drain …` (`Triage.HeldFrom` in `Surgery.Findings`); `fix(2.22.10.1): a lapsed
    needle's renewal said in one sentence …` (`care.bed.renew.lapsed`); `fix(2.22.10.1): round hold end line re-arms
    every player's start, getting up is debounced` (`holdAnnounced.Clear`, `holdUp`; no selftest: needs connected clients).
  - Review round 7 (G41): `fix(2.22.10.1): the renewal's lower start only for a hold marker, under needlerenew and
    wearoff` (`Triage.IsHoldMarker`, medrules saline case, `DevTest.MedRenew.cs`); `fix(2.22.10.1): the crisis craft
    sees a wearing-off needle's renewal before it runs out` (`Triage.RenewingSign` in `CarePlan.MissingNow`);
    `fix(2.22.10.1): a round hold's end line waits out a bounce, as its start does` (`holdEndPending` `Quiet`,
    `Triage.Unheld`; no selftest).
  - Review round 8 (G42): `fix(2.22.10.1): an over-the-dock errand that turns into CPR keeps its runner's trip`
    (`Teamwork.RunSeconds` on the live run); `fix(2.22.10.1): a copy by a source of harm is brought or made, nothing
    brought for a treatment away` (`NearestAcross` risky pass, `RescueGate.Stuck`, `Where(..., out place)`; selftest
    rows in PeopleChecks); `fix(2.22.10.1): a needle renewal is offered while the old needle is still in`
    (`MedicalKnowledge.LiftRenewals`, `RenewOffered`; VANILLA-NOTES); `fix(2.22.10.1): a held player's leaving is
    said, another player's bounce no longer repeats the start` (`care.roundhold.end.gone`, `clockStoppedSince`,
    `VanillaRepeats`, `Triage.RoundEnds.cs`; no selftest).
  - Review round 9 (G43): `fix(2.22.10.1): a held-back end line keeps its wait when it turns into a death or a leave`
    (`SayPendingEnds`: original `at` kept for "dead"/"gone", a reconnected "gone" becomes "up"; doc comment on free
    cam; no selftest); the changelogs' needlec penalty is -3000 at the renewal point (30), -2500 at 25.
  - Not done (left for later): the station-care reminder said again when its reason changes, the ward round counting
    a wearing-off hold as news, CarePlan's operate step for a held sign, `DoseLog` (7)'s "planned" knowing the
    deadline call; the surgery "缺 Suture" of that round was not proven to be the side gate (no stock line logged).
- **2.22.10 settled** (2026-12-21) on `dev-2.22`: C0, K3, K2, K1, K4 merged and wired (cf16299), constitution v1.0.2
  (G24), then the review round (53 verified findings) and the settle commit `fix(2.22.10): review fixes, version and
  docs` (G25-G27), and recheck 2 (G28: ship gates fall back to the old flags when the mode faults, import reads a
  version-less file by content, reason and departure fixes), and recheck 3 (G29: the not-worth reason names the
  cost that lost, dock scope falls back to the flags, every board kind has its line, merged-patch binding records),
  and recheck 4 (G30: NotNow and Costly reasons, risk in "largest", the path audit uses the representative's
  penalties, merged patches counted per call, the board.kind rule selected by WorkKey.cs and never silent), and
  recheck 5 (G31: no cost named when none lost, escortammo counts loaded rounds and waits for the fetch), and release
  audit 1 (G32: wounded bots recalled again, GoAboard in any sub, recall only for a sendable bot, the missing line's
  reasons and buckets, the trace after phase 7, the recount's own slot, the dock scope's station-only re-bid, texts), and release audit 2 (G33: the sweep finds the recall job by its
  lease, so wounded bots really walk aboard; the first check recalls for anyone outside; an unknown helm reason stays
  unknown; docgen's mention fallback only at a clause start).
  - The departure machine runs at any outpost: recall from the helm (dwell counted from docking, 5-minute round-start
    window), the missing line once with reasons (在路上, 在救人, 走不到, …), held while a player keeps the helm, the
    left-behind line on undock. It needs the board's Job kind; off or isolated hands departures to vanilla with one line.
  - New Feature `<BoardFixes dockscope>` (default true): in calm at our station, sub chores go to the sub's crew first,
    with a re-bid when nobody aboard can do it.
  - Batch B kept (48 switches, tab 進階（暫留，2.23 決定）); five reclassified Features; zero ratchets are hard lint rules;
    S2 not met (R38 9, R23 2) with each site's reason in ROADMAP 2.23.
  - The reports `catalog.txt`, `meditems.txt`, `medical.txt` moved to `ModConfigs/CrewWorkPriorities/reports/`.
  - CHANGELOG holds the 2.22 roll-up, [2.22.10] and [2.22.9]; older sections live verbatim in `docs/history/`.
- **2.22.9 released** (tag `v2.22.9` = 7186a72): off means vanilla.
- **Rendered diagrams** (2026-12-22, `visual-docs`): twelve diagrams (the dense ones split for 12 px text), cards and links done; the Workshop `[img]` links
  work once the release is on `main`; the owner uploads the cards in the `workshop/README.md` order.

## Relevant files

- `CHANGELOG.md` / `CHANGELOG.zh-TW.md`: the roll-up, [2.22.10.2] (what you notice, switches, F3 lines, A-10.12-14,
  2.23 leftovers), [2.22.10.1], [2.22.10].
- `CrewWorkPriorities/CSharp/Shared/Logistics/Supply/SupplySource*.cs`, `Domain/Supply/SupplyRules.cs` (the one supply
  rule), `Medical/Surgery/Surgery.Fetch.cs`, `Surgery.Arrest.cs`, `TablePrep.cs`, `Medical/Clinic/OutpostClinic*.cs`,
  `Logistics/Stock/SurgicalStock.cs`, `PurchaseList.cs`.
- `ROADMAP.md` / `ROADMAP.zh-TW.md`: 2.22 line closed; 2.23 "Left for later by 2.22.10" and the R38/R23 site table.
- `docs/TESTING.md`: the 2.22.10 RESULT fields (`recalls`, `timers_peak`, `dock_scoped`, …) and check groups 不變式,
  計時器, 文字, 出港.
- `CrewWorkPriorities/CSharp/Shared/Logistics/Departure/Departure.*.cs`, `Domain/Machines/DepartureMachine.cs`,
  `Board/Runtime/WorkBoard.Clearing.cs` (DockScope), `Foundation/Modules/Cadence.cs`.

## Open questions

- [ ] The first 2.22.10 rounds: a recall at an outpost walks everyone back (`recall_back`), `recall_unknown` 0, no red
  出港, 計時器 or 不變式 line; `timers_peak` ≤ 12; `dock_scoped` when docked at home.
- [ ] Still unplayed: 2.22.8 and 2.22.9 (the evidence for the 48 kept switches in 2.23).
- [ ] The first 2.22.10.2 rounds (Neurotrauma, a tamponade or pneumothorax, an outpost with a clinic, a home docking):
  `[CWP 手術台]` really stages the table (no false 「船上沒有可用的」), `心跳停止中開刀（… 在做 CPR）`, `先等` instead of a
  cancel, `擠掉了` at most once per operation, `診所：` once per patient per docking, no red 物資 or NT 契約 line.

## Branches

- `dev-2.23`: 2.23.0 is built there; `dev-2.22`: the finished 2.22 line.
- `main` / `release-X`: released versions; tags `vX` from `v2.22.6`.

## Next action

- 2.23.0: the range gate from `v2.22.10.2`, push, tag `v2.23.0`, Release, install with the game closed.
- The owner's first round, docked at the home station with the shipped settings: `!status`, the generator's fuel, a dirty
  room or a nest, a decon bin with six or more empties; at the end `order_inversions` 0, no red 守站, 不變式 or 物資 line.
- After that round: the 48 kept switches, then the ROADMAP list after 2.23.0.

## Context

- Game 1.15.40.0, LuaCs 1.0.125. After any game or LuaCs update: `publicize.ps1`, then the manual full run
  `check-all.ps1`, because a LuaCs update can make the installed CWP fail to compile and the whole mod is then off.
- Every 2.22.x release so far had static checks only; the owner tests in play and reports back. Releases are
  pushed and installed only with the game closed.
- 2.22.10 (consolidation) ends the 2.22 line.

## Updated

2026-12-22
