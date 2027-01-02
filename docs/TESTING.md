# Testing

## Play modes in 2.28.6

Use a disposable sandbox. Record the crew member, item, question number and final holder. Compare the server board with the actual item location and each player's screen.

| Mode | Action | Pass condition |
|---|---|---|
| Solo | Switch characters during a request and replay the old approval. Give the original clothing back or reserve it during fabrication. | The old ticket expires. At most one order starts. Delivery preserves protected clothing. No ticket survives a round change. |
| Host and remote player | Disable the captain's panel and keep the host's enabled. Trigger cargo clearance, ore processing and passenger care. Then reverse the roles. | One eligible recipient gets the question. Other players cannot answer for them or edit settings without permission. The medic must be audible. |
| Dedicated server | Start empty, join with two players, disconnect the recipient, reconnect and replay the old reply. Try skip and a visible timeout separately. | Silence grants nothing. A lost last-dose request allows reassessment after 15 seconds. A skip or visible timeout waits 120 seconds. Count one job at most. |
| Delivery | Ask for a hand-only metal crate and a pocket tool. Repeat with full pockets, separate rooms, a change of control and a new item holder. | Only a requested hand-only item can be placed safely nearby. Verify its position. A full pack does not cause a drop. A floor delivery is distinct from inventory receipt. |

Run `cwp:decisions` with the test harness for one-use replies. Check actual connections, panels and changes of control separately.

**Personal inventory and requests.** Reserve the contents of a worn bag for a job and interrupt the carrier. Check that the item survives tidying, an upgrade and a loan request. Resume or cancel the job and wait through its grace period. Test a direct handover, an accessible pouch, a full recipient, a changed owner and a cancelled exchange. Confirm the final owner before reporting success. Test two loadout entries for one product, a pending order, a declined request and a skipped request with a custom retry delay.

**Clinic standby and field care.** In an isolated NTCS sandbox with a single qualified medic run `cwp:scenario operate cavity standby time=150`. Require a real medical standby lease, then a surgery lease for the same medic. Verify a conscious patient with infection 56 gets to bed, the spray is loaded with saline, cleaning finishes and the wound is closed. Check the patient again after the procedure. Repeat with missing supplies, a player taking over and a new intruder. Keep blocked cases visible. Check that a critical, conscious expedition member at a detached beacon gets a local helper if one is available. Self-aid may recheck within five seconds, with all treatment guards intact. A busy medic aboard must stay aboard.

**Pressure and ladder passages.** Put a protected helper near a downed, unprotected passenger already receiving treatment. Try an open route and a blocked route to an adjacent room. Check the carry, cancellation of redundant gear delivery, refusal by unprotected helpers and cancellation of stale calls. Stall a climber 90 pixels from an open hatch. Only advance toward the same ladder in a safe room. Test a closed hatch, a fire and another ladder.

**Round diagnostics.** Withdraw a request by leaving a fabricator before the deadline and let time elapse. Verify no late reply. Repeat with a truly late reply. Release and reassign a button door, check the current holder and verify an obsolete grant fails the identity check.

**Boarders at the gun controls.** During an external contact, put a visible intruder beside a crewed periscope. Check that the gunner leaves the controls, no replacement runs into that room, and a safe post elsewhere remains manned. Check a local call, a radio call and an unreachable helper. Observe actual movement and resumption of fire with two armed crew blocking each other. A player, a downed ally or a rescuer in the line must keep the shot blocked. Test a sealed door, fire and water behind the blocker, a bystander crossing after aim, manual gun orders, threat clearance and the disabled settings. Verify return to duty and a second attack.

**Automatic escort regression.** Compare an explicit escort order in calm water with automatic cover in danger. Place two players together and threaten the rear one. Check that assignment, lane and route refer to the person needing cover. With 18–23 seconds to reach the player and a short break in contact, verify that a progressing responder keeps the same assignment through the airlock. Confirmed clearance, the player's return, new orders, a departure ban or disabling the feature must prevent a new departure for that call. Also check oxygen, pressure protection, dry stations, beacon airlocks, loss of the leader and casualty retrieval. Verify exit, arrival and safe return in addition to grants.

Start two groups with two automatic guards each and one extra manual guard. Merge at a two-person reinforcement limit. Check that two automatic guards remain, the manual order survives and a casualty being hauled is never dropped. Incapacitate one guard and verify a replacement is possible. Lower the limit to one while giving an excess guard a player order. Check the order wins. After boarding cover becomes a companion, check for a live pinned job without recurring no-bid messages. Return with a working SMG. Confirm there is no immediate upgrade and no new gun requests the old weapon's ammunition.

**Mod update checks (2.28.5)**. Run `pwsh -File tools/samples/mod-impact-tests.ps1`. In an isolated setup, enable Mod list check and a test mod. Wait for the first background check to finish and confirm the baseline with `cwp_mods`. Change one recipe in the test mod, restart the game or server, and check the item ID in the summary and `reports/mod-impact.txt`. Restart again without edits. Confirm the unchanged mod is skipped and `reports/mod-impact-last.txt` still shows the previous change.

**2.28.4 coordination**. Use an empty sandbox with at least two bots. Run `cwp:scenario goals medicine` for patient-specific production and pickup versus clinic restocking. Run `cwp:scenario fuelrelay reserve` for claim release during simulated station stock changes. Run `cwp:decisions` for the speech gate. On a client check routine introductions, immediate urgent prompts and unobstructed reply buttons.

**Equipment comparison.** Run `pwsh -File tools/samples/gear-compare-tests.ps1`. Check Buy and the cart separately from Sell, then hover the recipe list and selected output. Change equipment while hovering. Cover a missing counterpart, an unknown stat, mixed benefits, different armour regions, long mod names, random quality and a disabled comparison. No preview may spend resources, move equipment or roll a quality result.

**Supply reservations.** Use `cwp:scenario medhandoff pressure` in an isolated Humpback round without players. It reserves 161 distinct objects, checks that a second job cannot claim the first and that fabrication cannot spend it, then releases and reassigns that copy. The drill releases all test reservations before returning and leaves the items in place.

**Medical and welding handoffs.** Run `handoff`, `medhandoff`, `medhandoff stale`, `fuelrelay near` and `fuelrelay remote` with the `cwp:scenario` prefix in fresh isolated Humpback rounds. Use eight bots, full physics and no players. Check that a bystander cannot relay a missed call, the same dose goes to the replacement exactly once, a withdrawn request reaches neither caregiver, and cancelled fuel stays with the runner. The drills use controlled requests and real items. Test actual casualties and leaks separately.

For the mid-trip case, equip the potential runners with suits and oxygen first. The isolated test kit accepts `suit b1` through `suit b8` after battle stations. If a runner leaves to suit up and another bot takes over, record that as a survival interruption and rerun the same-runner check.

**Spoken resupply orders.** Use an isolated Humpback with 8 bots, no players, full physics and battle stations. Run `cwp:scenario gunrelay`, `cwp:scenario gunrelay stale` and `cwp:scenario gunrelay late` in separate fresh rounds. The first checks that the runner changes the choice only after a face-to-face handoff and delivers the marked physicorium box. The second removes the contact after the call and before the meeting. The original trip should deliver a plain box. The third introduces the contact after dispatch and checks the same trip delivers the physicorium box. If the runner hears the officer directly or starts next to the witness, use a fresh round to establish separation. In a separate client check, enable ammo speech and listen nearby for the order, relay and acknowledgement.

**Security and turret rounds.** Use full physics in an isolated Humpback sandbox with an NPC security officer on duty. Check the roster and communications with `cwp:selftest`. In separate fresh rounds run `cwp:scenario gunorders` and `cwp:scenario gunorders low`. Look for a boss within the gun's arc, a gunner at the post and a refill. The first drill matches the actual physicorium box ID in the loader. The second offers a 1% physicorium box and expects a plain one in the loader. Check the officer's order and the runner's log separately to establish who acted.

CWP has no unit tests: nearly everything depends on the running game. Instead, there are offline checks for mistakes
the compiler can't find, checks that run in a real round on its real crew and content (`cwp_board check`, since
2.21.0), and, only when a normal round can't set a case up, a scenario on a dedicated server (never a suite by default).
Then the owner plays. [繁體中文](TESTING.zh-TW.md)

**2.28.3 continuity checks**. Use separate empty test rounds with no players or campaign. Check `cwp:decisions` and `cwp:ntdispatch` for wrong senders, expiry, pauses, handoffs and withdrawn deliveries. Use `cwp:physics full` and confirm zero simplified bots. Run `cwp:scenario production parallel` and `cwp:scenario production armory empty` in fresh sandboxes. Both change test inventory. Require independent inputs and outputs at two machines. Check separate approvals and receipts for ammunition and a gun. The harness answers the questions. Check refusal, skip, disconnect and missing materials with a player. Follow the outcome of a mixed injury with `cwp:scenario ntcare collapse crew`.

**The rule (since 2.21.0):** no tests that restate the code's own logic. A check either compares two independent paths
(the board's answer against the planner's or an older rule's, a formula against what the game measured) or reads what really happened in the
round (the journal, the live leases, the objectives the bots hold). A check that can't fail is removed, not kept.
A case worth keeping goes where it is run again: a de-identified log sample with its expected numbers in
`tools/samples`, a recorded board round for `tools/replay`, or a group of `cwp_board check`. Never a throwaway script.

## Tools and supplies

Run `cwp:scenario production tools` in an unoccupied sandbox. Add `kit=itemid` for a field kit that takes a bandage or specify a compatible instrument with `sample=itemid`. Verify the recipient receives that exact item and the lender keeps the bag.
This empties one test bot's inventory. Verify the wrong tank comes out and empty fuel calls for a refill of the same tool.
A dose in an accessible pocket should be offerable before reservation and after release only. Run `cwp:selftest` to compare the catalogue with actual components and check that installed supplies stay in place.

## Backpacks and departure

Use `cwp:scenario pockets packed` on an empty sandbox server for the final step at a shared locker.
Check both an empty belt and a stocked belt in a shared locker. Give the same crew a bare carrier and an equipped
one. Confirm that a new bag goes to unmet need before a discretionary upgrade. Check a field kit directly in an
ordinary slot and one inside a pack. A bandage and a wrench must take compatible slots, each unit must have a single
entry in the carry ledger, and the pack must never swallow itself. Compare with pockets off. Verify that tools,
magazines and injectors keep their contents. For a departure with limited space, compare the manifest with the
supplies actually carried. With the medical compatibility patch, check declared arrest treatments in the priority
probe. Do not infer successful treatment from the inventory count.

## 2.28 regressions

### Mixed medical items

Load Neurotrauma CS and Enhanced Armaments together. Verify each live declaration and each additional inferred use separately. Check that inferred uses never enter the departure kit. Compare assessments at 25, 29, 30 and 40 blood loss.

### Interrupted production

Check two units per batch, partial collection, duplicate callbacks, an absent HUD, a different maker, and losing a qualified worker to an emergency. A wait for a treatment threshold must remain distinct from a missing supply.

### Crew requests

At port, test an incomplete kit and a missing tool. Reject one and defer the other. Check that only approval produces a job. Remove a material before accepting, then repeat with a qualified maker. Check the actual output and the owner of the new tool. Interrupt the audit with an injured patient.

### Multiple tasks per goal

Compare `cwp_board goals` with the live assignments. Test two patients, a support task and a paused hand. Keep unrelated work open during a prerequisite wait, remove the prerequisite and check admission again. Withdrawal, failure and expiry must not count as success. Repeat after a crew change or a board restart.

### Escort into a mission outpost

The sandbox scenario `cwp:scenario stationwalk` needs a docked mission outpost and at least five bots. Only the leader is moved to a dry room. Three guards and a medic start on the boat with normal orders. Record who actually crosses the dock, who reaches the leader, combat and first aid separately, then bring the leader back and check the roster. The scenario does not open doors for the followers. Do not run it in a campaign. Add `combat care` to spawn a mudraptor after all four gather and injure the leader once danger passes. Require all three guards to engage, the board to identify the medic, bleeding to stop and all four to return. Cross-check doses and any shortage radio lines for that patient.

With ordinary friendly-outpost visits off, give three guards and one medic *Escort me outside*. At the connected outpost hosting a combat or rescue mission, take the dry docking passage and stay in the station cave for longer than the return delay. Check `cwp_board team` from the host. Compare the leader's room with each follower's room. The order must remain active when the leader crosses the station threshold. A team that got the order has not necessarily reached the cave. Check the first fight, the player's return to the boat and a cancelled order separately.

Repeat on a peaceful visit and at the crew's home station. The crew should still wait aboard under the normal setting. The mission alone sends nobody and changes no allegiance. Try an underwater bend where the leader is close behind rock. Keep the route around the wall. Check that a dry route does not demand a suit after an unrelated path failure, and that losing a dry connection restores the usual diving checks. A hunt without hostages should not trigger a briefing about bringing survivors home. With radios off, compare someone seeing the wounded leader and someone out of earshot. Change rooms and verify that an old sighting does not give away the new position. Repeat with a working radio.

Check friendly docks, unknown targets and firing turrets before testing a hostile station, a known enemy ship, a new leader and loss of contact. Two guns sharing one spare cannot both claim it. Close a door, change characters and let a sighting expire. Ensure a report never treats stale observations as current, transfers items, changes orders or initiates combat.

Reserve a bot externally after grant and before execution. Verify the action never starts and that a late callback cannot drop a replacement job. Follow the [interface checks](design/CREW-INITIATIVE.md) for routine and life-saving work.

Compare a cached walk before and after opening two doors. Check a powered shelf during generator brownout and again after recovery. For an away team, put a cylinder in a tool and one in a bag. Keep the nearest donor short of air, then tie two eligible donors at equal range. Confirm that just one carries the right tank and that reaching fresh air or replacing the bottle cancels a pending swap.

Run the NT dispatch, cargo delivery, decisions and ore tests. Compare a canceled prompt with an explicit skip. Interrupt a runner and keep the primary at the bedside. Check an unobserved intruder changing rooms, a silent witness and a water sensor without an oxygen reading. During recall move the last bot into the sea, then back to a connected crew hull. Check one staffed gun against a larger battery, and gather an escort with an incompatible magazine. While docked, move an old kit into a cabinet and compare it to loose items. Recheck with two live clients and a staffed home station.

### Security briefing

Enable the briefing in Combat (on by default) and the Boarding kind on the board. Ships also require enemy vessel incidents. Use singleplayer, the host or a fully authorized command console. The normal human listener order applies, starting with captain and host. Suppressing reports or muting Board should also prevent a walk for a briefing.

| Action | Expected result |
| --- | --- |
| `cwp_board assault ship` | Compare with the active vessel incident. Hold during fighting or before suppression is confirmed. Without a contact only equipment and shared stock can be reviewed. |
| `cwp_board assault station` | Require an opposing station and a current sighting of an able hostile of that station’s team from a crew vessel within 800 pixels. The officer must see the contact or be able to receive the witness report. Friendly docks, unknown teams, monsters and visiting hostiles alone never qualify. |
| `cwp_board assault prepare ship` or `cwp_board assault prepare station` | Focus on a confirmed contact for at most 180 seconds. Lose the contact or replace the leader to end that focus. Automatic selection prefers vessels and the lowest ID per kind. Automatic detection remains on after focus expires. |
| `cwp_board assault stop` | Suppress the current contacts and cancel any undelivered briefing. New contacts can still prompt reports. |
| `cwp_board team` and `cwp_board emergency` | Compare actual orders and rescue roles with the proposed detail. Armed guards reduce the number needing an issue. Each public kit requires a loaded gun and a separate compatible spare. Keep magazines distinct from known loose rounds. |

In calm conditions an officer can visit the leader privately. Otherwise delivery requires the same room or working radio. With a contained enemy still keeping the radio in crisis, verify a private report after combat when the ship is quiet and no onboard emergency remains. Resume fire and verify the report is withheld. Check facing and sight within 300 pixels. The 30-second memory must expire behind a closed door. Suppress unchanged reports and allow at most one update per 30 seconds. Look for the number of missing kits, then the suggested guards by name once supplied. A suggestion issues no escort order. Change equipment, then query again to compare outer clothing and held items. Assign the team with *Escort me outside*. Briefing never initiates combat, clears rooms, issues guns or starts a turret watch.

## Where the evidence comes from

**Which check gives which evidence, and where does it run?**

```mermaid
flowchart LR
    subgraph R["Your clone (offline, no CI)"]
        H["pre-commit hook<br/>checks selected from the staged files"]
        RM["Same hook, range mode at release<br/>--range v2.22.6..HEAD"]
        CA["tools/check-all.ps1, by hand<br/>only after a game or LuaCs update,<br/>or when the owner asks"]
    end
    subgraph P["A real round: your crew, sub and mods"]
        SC["cwp_board check for live checks<br/>cwp_board assault for a briefing<br/>cwp_board team for escort locations"]
        RR["[CWP 回合] round report,<br/>[CWP 稽核] audit lines, [CWP RESULT]"]
    end
    L["ConsoleLogs/DebugConsoleLog_*.txt<br/>(the Server one when you host)"]
    D["python -I tools/digest.py log<br/>at most 80 lines per round"]
    H -->|"names the checks it ran"| C["Commit"]
    RM -->|"the version's changed files"| V["Release tag + GitHub Release"]
    CA -->|"every check, CHECK OK"| U["Bindings and patches still match the game"]
    SC --> L
    RR --> L
    L --> D
    SC -.-> TOOLS["cwp:scenario production tools"] --> L
    SC -.-> ORQ["Separate parallel and armory scenarios"] --> ORB["Compare actual output and recipient"] --> L
```

**In what order does a change go through these, and where does it stop?**

```mermaid
flowchart TD
    GU["Game or LuaCs updated"] --> PB["publicize.ps1, then check-all.ps1 by hand"]
    PB -->|"not CHECK OK"| F
    PB -->|"CHECK OK"| C
    C["Change code, docs or samples"] --> S["git add the files"]
    S --> H["pre-commit: the checks the staged files can break"]
    H -->|"a selected check fails"| F["Fix, stage again"]
    F --> S
    H -->|"selected checks pass (not a full pass)"| CM["Commit"]
    CM --> RL{"Releasing this version?"}
    RL -->|"not yet"| C
    RL -->|"yes"| RG["Commit chore(X.Y.Z), then on the clean tree<br/>sh .githooks/pre-commit --range previous tag..HEAD"]
    RG -->|"tree not clean, a check failed or skipped"| F
    RG -->|"failed=0 and skipped=0"| PL["The owner plays a round"]
    PL --> LG["Read the log: digest.py, the RESULT line,<br/>red [CWP 測試], [CWP 自檢]<br/>and [CWP 稽核] lines"]
    LG -->|"red line or failed check"| F
    LG -->|"clean"| OK["Report which checks ran; never claim a full pass"]
    H --> ORP{"Refill and batch tests pass?"}
    ORP -->|"fail"| F
```

## Offline checks

There is no CI and none is added: the repository has no `.github/workflows`. The checks below run on your machine, and
never all of them by routine:

- **Every commit:** the pre-commit hook (`.githooks/pre-commit`) reads the staged files, selects the checks below that
  those files can break, runs them on the staged version and prints which ones it selected. It never runs everything,
  so its report says which checks ran and never claims a full pass. How to turn it on is in
  [CONTRIBUTING](../CONTRIBUTING.md); which files select which checks is in
  [tools/README.md](../tools/README.md) ("The pre-commit hook"). `--dry-run` prints the selection only.
- **Release:** the release gate is the same hook in range mode over the version's changed files:
  `sh .githooks/pre-commit --range <previous release tag or commit>..HEAD` (for 2.22.7: `--range v2.22.6..HEAD`), run
  after the release commit on a clean working tree; it needs `failed=0` and `skipped=0`.
- **After a game or LuaCs update, or when the owner asks:** `tools/check-all.ps1` runs every check below and must end
  with `CHECK OK`. An update can break any binding, so this is the one time all of them run. It is not run before every
  commit and it is not the release gate.

| Step | Finds |
| --- | --- |
| Four builds: server and client, against LuaCs's references and the installed game | Code that only compiles with one of them |
| Binding check | Vanilla types and members that exist in LuaCs's references but not in the installed game (a `MissingMethodException` in play) |
| Patch check | Patched methods that don't exist, have different argument types, or have parameters with other names |
| `inspect.ps1 check` | Patches that don't match `patchlist.txt`, name the wrong class, or belong to a feature missing from `ModuleList`. Also calls to a higher layer, classes spread over several folders, wrong file names, files that are too long, missing or doubled summaries, and an outdated module index. Since 2.26.0 also static fields that would make two crews share one state, and what a new round makes of the crew's state (the `CREWS` line). |
| `lint_cwp.py` | Mistakes that once made it into a release |
| XML | Files that can't be read |
| `digest.py --selftest` (2.21.3) | The log digest no longer reproducing the known numbers of its samples (a de-identified cut of a real 2.20.7 log, and the 2.21.3 line formats) |
| Settings key list (2.22.3: `inspect.ps1 settings`, `settings_labels.py`) | A setting without its label in a complete language, or a label for no setting |
| Greps (2.22.3, A8) | Settings written outside the allowed files, the pressure-door job source used outside `DamageControl/Pressure`, or (2.22.8) `ErrandSource.ReactorRod` named outside `DamageControl/Reactor` |
| Machine checker (2.22.4, `MACHINES specs=7 … problems=0`) | A state machine spec breaking rules 1-8: an unreachable state, a state with no way out, a non-Held state with no timeout or horizon, two Ground states, a (state, event) pair neither an edge nor an explicit ignore, a preempting event that can't leave a dwelled state (`inspect.ps1 machines` prints the tables) |
| Doc grep (2.22.4, A10: `GREPS A10 … missing=0`) | ARCHITECTURE (both languages) or the design doc not naming ShipMode, Roster.WhyNot, the breach and fire incidents, FrameDriver and the phases |
| DOCGEN (2.22.10: `inspect.ps1 docs -Check`) | A generated doc (`docs/generated/SETTINGS.md`, `MACHINES.md`, `F3-TAGS.md`) that differs from what the code makes; a `<Section attr>` in a hand doc that is neither a setting nor retired; the A-list against the `APPROX` ids (V11); a mod of the table that gives something and has no switch (or the other way round), or has no REFERENCES row; the README command table against the registered commands; an unresolved or uncited reference |
| TEXTS (2.22.10) | A text file whose complete languages (`Texts/Languages.xml`) differ in keys, before a release also one of a `complete="lines"` language; a translation with a placeholder the default text lacks; a line id asked for and not defined, or defined and never used (families and kept ids in `tools/texts-families.txt`) |
| SAID (2.23.1) | A crew line (or a reason inside one) written as a Traditional Chinese literal without its text in `Texts/Lines/Said.*.xml`; since 2.24.0 also F3's problem and key lines (`Texts/Log`) and the words from `medical*.xml` that go into lines: reported at a commit, failing at the release gate |
| HISTORY (2.22.10) | A changelog section in `docs/history/` that is not the tagged release's text, or a version listed twice |
| STEAM (2.22.10) | A Workshop description or change note over 7,800 UTF-8 bytes, unbalanced BBCode, a preview over 1 MiB, or a GitHub about text over 350 characters or 20 topics |
| DIAGRAMS (hook only) | A diagram source in `docs/diagrams/`, the theme or a diagram tool changed without the PNGs rendered again, a PNG, gallery card or picture story that is not the one in its manifest, a story drawn by an older `tools/make-scenes.py`, or an image under `docs/images/` over 1 MiB (hashes only; `tools/render-diagrams.ps1` renders) |

After a game update, first run `publicize.ps1`, then `check-all.ps1`. While working, `inspect.ps1 check` is quicker
(one build).

Each check exists because the compiler can't find that kind of mistake. When checking `inspect.ps1 check`, five mistakes
were added on purpose: a call upwards, a patch naming the wrong class, a feature missing from the list, a file named
after the wrong class, and a class in two folders. The build reported 0 errors. The check found all five.

Since 2.21.0 `inspect.ps1 check` also keeps `Domain` pure (no game type, no clock or chance, the time as a parameter),
and `lint_cwp.py` R13 forbids mutable static state there.

## In your own round: `cwp_board check` (2.21.0)

`cwp_board check` runs the checks of every 2.21.0 part against the round you are playing: your crew, your sub, your
mods. It needs no `devtest.flag`, only reads (nothing in the round is changed), and prints only the failures (red, each
naming the bot, task, item, turret or room) and one summary line:

```text
[CWP 自檢] 2.21 檢查：通過 84、沒對象 1（遠射）、失敗 0
```

Since 2.21.3 each part below runs in its own try: a part with neither a pass nor a failure is listed as "沒對象"
(nothing to check in this round, e.g. far fire without a hostile), and an exception, a board strike or an error caught
anywhere while a part runs is one failure naming the part. The check has its own perf slot (`自檢`).

It also runs **by itself at the end of every round**, for the round report, so the first session with a new version
already says whether something is wrong. There its summary is a line of that report, `[CWP 回合] 自檢：2.21 檢查：…失敗 N`. Only when
something failed do red lines come before the report: `[CWP 測試] 失敗：…` for each failure and, since 2.26.0, the summary again
as `[CWP 自檢] …`. A round that ends because the program closes runs none: the report says
`自檢：伺服器正在關，沒有跑`, and `[CWP RESULT]` has `lc_fail=-1 lc_none=-1` (not run is not zero failures). Up to and including 2.25.2 it
also ran about 60 s in, all in one frame, which stopped the game for 0.26 to 1.6 s; since 2.26.0
`<Board livecheck>` decides: `end` (the default, the round's end only), `spread` (from about 60 s in as well, a part at a
time in the frames' headroom; the dearest part still takes about 60 ms in one frame), `start` (as 2.25.2). `spread` is for
evenings in which a failure should still be looked at while the round runs.

With the [test harness](#live-tests) copied in, `cwp:selftest` runs the same checks plus the parts that change the round (a real order, a mode round trip off and on, a fault injected into a lease, a temporary flag on a turret);
those never run in `cwp_board check`.

| Part | What is checked (each can fail) |
| --- | --- |
| Domain (`DomainSmoke`) | The board invariants on the live snapshot; the clearing solved twice gives the same grants; **minds strength 0 equals neutral** on the live bids (and, at strength 0, the grants made this second equal a neutral replay); no player in the matrix; on ≤ 6 rows the assignment equals an exhaustive search; every lease's task forecast as staffed; the hull chart against an independent breadth-first search (2.26.0: a door that opens from one side only is passed only from there) and never faster than a straight line |
| Board (`BoardSmoke`) | Every lease's holder is alive, managed and on the roster; no bot with two exclusive leases or two tethers; no lease on a player; each bound objective's current priority is what the executor gives (< 60, ≤ 20 parked) and an urgent suit run is never lowered; no CWP objective left without its lease; no objective list changed inside a tick; the board's time within budget; every read-only `cwp_board` sub-command answers |
| Roster (`RosterSmoke`) | Rows are the managed bots and the players, no duplicates, players never assignable; `PlayerWatch` sees every player the old checks (helm, periscopes, reactor) see; every fire-team member and duty holder has its lease and the other way round; a tethered bot is never refused a life by its tether alone while nobody else can take it; every "與舊判斷不一致" line of the round is explained |
| Free tests (`SweepSmoke`) | Every site that asked this round is a converted one; the recorded old and new verdicts differ only where a tether, a lease or a player explains it; no far site called a warden free since its grant (except the life floor); every errand lease has its latch |
| Care (`CareSmoke`) | Every arrest-treating item at oxygen −50 beats CPR on the list and in vanilla's comparison; one caregiver per patient; a holder treats only its patient (or a life in the nets); every life task has a holder, a player or a logged reason; **an urgent patient with a free bot in the same room for > 5 s is being treated**; the CPR runner never fetches a non-life-saver for a patient who needs CPR |
| Stations (`StationsSmoke`) | No bot holds two of gun and helm; none on a player; a seat a player sits at has no bot lease after the grace; a post or helm lease not present for 15 s is paused; the planner's seats at minds 0 equal 2.20.7's except where a lease or tether explains it; drafts at minds 0 bit-equal with and without the mind's term; damage reserve never posted |
| Minds (`MindsSmoke`) | Every trait in the table is a loaded vanilla trait; every bot's trait resolves and `Info.PersonalityTrait` is never changed; every refusal this round was allowed (no floor, an alternative, a reason from the list, no player distrusted) and journalled; no task refused by every able bot for > 10 s; every line exists in all three languages, fills with this crew's names and fits a chat line; the `SetOrder` patches are really installed |
| Far fire (`ReachSmoke`) | Per turret: base range, loaded round, derived reach; a round that bursts within 1 s is never extended, no reach above 100 m, hitscan turrets extended; every turret's `AIRange` is back at its base outside the call (no leak this round); no far shot at anything but the flagged hostile |
| Safe scrap and station tanks (`EmptiesLiveSmoke`) | The list of what `safe` scraps in your content (`拆解名單：…`, printed when typed); each has an output at 0 % on a loaded deconstructor, no recipe takes it at 0 %, no container tops it up (all read through vanilla's own parsing, not the rule's); what is kept because "有容器能把它充回來（X）" really is refilled by every X in the round (2.23.1); vanilla's extinguisher is on the list unless your content gives it another way out; after undocking every thing on the wrong side has its tag; with a station every tag became a record; a lent item due back for > 30 s with a free bot has a back trip |
| 2.21.3 fixes (`FixesSmoke`) | The fire's proxy clock counts welding fuel and oxygen tanks as exploding and a wrench not (loaded prefabs); the sub alert names the husk parasite only at its own icon threshold (≥ 50 %); every 2.21.3 switch and number is written on its element of the installed `priorities.xml` (the switches that are off are named) (the `cwp_board legacy` round case was deleted in 2.22.9 with the command) |
| Medicine (`MedicineSmoke`, 2.21.1) | Read from the game's own loaded status effects, not CWP's XML reading. S1: every harmful affliction (costs vitality, a vital sign, or a visible Neurotrauma one; not `<Ignore>`/`<Hold>`) has a treatment that works and that CWP uses, or a `<Chronic>` (without Neurotrauma, those the game itself never treats or has no item for, like drunk, are only listed in the file, 2.26.1); S2: a declaration CWP uses really lowers it, one CWP put aside really doesn't, a type-expanded or derived row really lowers it, and a Neurotrauma-coded item with a row for K is listed for every harmful affliction of type K (**fails on 2.21.0: ointment × Ignis Latex Burns**); S3: each crewmate's missing list names only items that work there, not avoided or banned, not user-only for someone else; S4: the applications this round were for an affliction the item lowers, on its limb, not user-only on someone else. Information only: what can't be had aboard. Summary line `醫藥：病症 x 個、治療 y 組…`; full list in `medcheck.txt` |
| Fire coordination (`CloseCombatSmoke`, 2.21.3, `近身協同`) | S-CC 1: every loaded melee weapon is classified for a melee assist (usable, within 3 m only, or why not); S-CC 2: every coordination rule has its text, word and counter; S-CC 3: the real crew's front line and armour candidates with reasons, no medic or fixer among them unless ordered, and the acting medic stays light only when it isn't security; S-CC 4: a loaded Team2 human is never crew and is an armed hostile when it carries a weapon; S-CC 5: flank posts on the real sub stay out of the enemy's room, off ladders, out of wet or burning rooms and never need a walk through the enemy's room (the shooter stands in the next room); S-CC 6: the vanilla members the coordination patches and uses exist; S-CC 7: the assist's swing on the tangle scenario's layout with the loaded stun baton is not blocked by a crewmate fighting the enemy from the other side (the enemy's body covers it from head to feet) and is blocked by one on its own side |
| Combat loadout (`GearSmoke`, 2.21.3, `戰備換裝`) | S-GE 1: the gear trip's priority sits between the fight loop, the guns and cover below and the recall, the life-saver, diving gear and orders above; S-GE 2: the route rule agrees with the sub's own doors; S-GE 3: every armour aboard has a home (locked ones listed); S-GE 4: a recorded slot is held for the everyday swaps; S-GE 5: each live record is complete; S-GE 6: who may armour, with the planner's verdict and top pick per slot; S-GE 7: no combat armour on a bot without its record, several-slot armour listed; S-GE 8: a bot whose order outranks the trip is refused ("命令迎戰中") |
| Armour ratings (`WearRatingSmoke`, 2.21.3, `裝備評分`) | Every item prefab with a `<Wearable>` classified (everyday slot, combat candidate, diving gear, not Outfit's, blocked) with its reason; its protection per threat mix finite and within [−300, 100]; Outfit's everyday protection through the shared table equals the 2.21.2 formula on the live item; cursed or worn-out armour never a combat pick; Enhanced Armaments' outer-only armour a combat candidate, blocked, or a diving suit whose own definition gives pressure protection (its four suits; vanilla drops deep-diving gear indoors in a fight); the fighters with reasons; a legacy round rates as 2.21.2. One `[CWP 裝備]` summary line per round |

### The self-check groups as they are (2.22.10.2)

`cwp_board check` (and the automatic run at the round's end) runs these groups in order; each prints only its failures, and
the summary line counts passes, groups with nothing to check (沒對象) and failures. A group named in an older version's
first-round section that is not here was folded into one of these.

| Group | Since | What it checks |
| --- | --- | --- |
| 領域規則, 工作板, 名冊, 空閒判斷 | 2.21.0 | The board's pure rules on the live snapshot, the leases and the roster, the free test (see the table above) |
| 救治, 崗位, 心智, 安全拆解 | 2.21.0 | Care, gun and helm seats, the minds, safe scrap and station tanks |
| 2.21.3 修正, 醫藥, 近身協同, 戰備換裝, 裝備評分 | 2.21.1-2.21.3 | The 2.21.3 fixes, every harmful affliction's treatment (2.22.6 care on the board, 2.22.8 doses), fire coordination, combat loadout, armour ratings |
| 帳本, 相容與不變式, 船況修正 | 2.22.0 | The ledger against the old clocks, bindings and monitors, ballast/ascend/air |
| 母港, 玩家要求, 庫存目標, 哨站 | 2.22.1 | The home loop, chat requests, stock targets and crafting, the outpost's spares |
| 紀錄、設定與相容, 工作板經濟, 敵我、補丁與敵船, 執行器與戰後 | 2.22.2 | Logging and settings, layers and risk caps, sides and the enemy vessel, the actuator |
| 設定選單, 撤離, 電力 | 2.22.3 | The settings window checks that reading, paging, changing and replying round-trip in the current format. Each decoder must reject the adjacent format numbers. A bad revision and a truncated reply must fail even in the current format. Also covers evacuation (2.22.6: the kept carry), starved loads (2.22.8: PowerFeed) |
| 效能, 狀態機, 事故 | 2.22.4 | Phases and the frame mark, every machine spec and the lease mirror, breach and fire incidents |
| 開放水域, 收尾, 查看 | 2.22.5 | Water calls through the board, recovery checklists, clue surveys |
| 出艙救援 | 2.22.6 | Every outside rescue run ends with a line and a reason |
| 物流, 執行器, 雜務, 拾回 | 2.22.7 | The stock ledger's rows, one trip table, pinned chores, salvage ownership |
| 火場, 門, 反應爐, 焊補, 認領, 戰鬥協助 | 2.22.8 | One owner per device, the seal per gap, claims, the second gunner |
| 舊路徑, 派工, 手術, 留船, 潛水裝, 設定 | 2.22.9 | Isolation to vanilla, every grant from the solve, surgery on the board, the keepaboard budget, the suit hold, retired keys |
| 不變式, 出港, 計時器, 文字 | 2.22.10 | V1-V4, the departure recall, `Cadence` timers, spoken reason ids (see the 2.22.10 first-round section) |
| 物資, NT 契約 (and new 手術 lines) | 2.22.10.2 | The one supply rule (locked, other side, by a hazard, in someone's hands; the runner fetched the very copy that was judged), Neurotrauma's tables as the source (kit tools, `surgerytool` tags, medical.xml ids, skill hints); 手術 adds the table prep two-path check ("物資規則說 X 能拿，整備卻找不到") |
| 守站 | 2.23.0 | (a) the station's alarm is on exactly while the defence isn't quiet, never with `<HomeFixes stationdefence>` off; (b) five seconds into an alarm nobody holds a home stock job or a chore |
| 好彈 | 2.26.0 | Check for wasted rounds in calm and verify that a runner reporting a good round holds a box with enough ammunition. In play, use two guns with separate arcs. Security favours good rounds only on the gun that can engage the threat. A human gunner receives no prompt. Repeat with no officer, lost radio contact or only a 1% good box. Ordinary resupply should still work |

**Emergency teams.** In a private sandbox with Neurotrauma CS 2.1.2, one medic and two other healthy bots, run
`cwp:ntresources` (wait for NT-RESOURCES DONE), `cwp:nttiming`, `cwp:ntdispatch` and `cwp:scenario medrules` separately.
Then run `cwp:scenario ntcare arrestsuit` and inspect `cwp_board emergency` during the first 30 seconds.
Check the named lead against the actual Treat lease. A dedicated medical runner and a stretcher have separate
leases only when needed. A live emergency must not lose the medic to routine blood typing. Once the patient is
safe or gone, stale responsibilities must disappear. Check a plain game as well.

**Performance.** Compare complete `[CWP 量測]` blocks with `python -I tools/perf_compare.py before.log after.log`.
Use `--before 1 --after 1` for the first pair, `--check` for the example. Match the ship, bot count, duration, mods,
recording and patch clock. At round end the gameplay frame is closed before automatic checks. Compare `frame_max`
with the slowest named frame and the 8 ms, 60 Hz and lost-frame counts. During a private dev run, `cwp:cpu 10`
alternates the whole server process between three enabled and three disabled windows. Keep this run separate
from normal gameplay samples.

**Settings and cargo.** In a round, open Logistics and filter to Cargo and racks. Check the two independent storage
switches and the outpost prompt, then search for a word that occurs only in the description. Switches only hides
numbers and lists. Show descriptions displays the same explanation as the tooltip. A pending edit must survive
filtering, switching tabs and clearing search. Check a read-only client, Japanese and both Spanish locales.
Check two rows of tabs, including Your mods, Compatibility and Advanced. A long skill mapping must stay inside the editor, retain its full value and leave its reset button accessible. With an occupied rack and a free locker at a trading outpost, verify that the same idle speaker approaches and asks the intended player before the HUD opens. Repeat with a busy worker closer than the idle one. The reply clock starts at display. Remove the item during the pause and verify that an invalid question grants nothing. Mute speech and confirm that the window still works. Skip once, then request `!cargo clear`. Verify the
original speaker walks up when idle, urgent reports arrive immediately, and the crew leave mission crates and
player items alone. Try a full locker, a selected cargo mission, departure and the five-minute limit.
`cwp:deliverycheck` in a dev server round exercises chat parsing, rack policy and sonar classification.
Repeat after changing both cargo permissions and setting `realsonar="off"` in the isolated copy and reloading.

**Genetic effects.** Run `cwp_board check` with Neurotrauma CS alone and again with NT Gene Adaptation. The crew must leave the beneficial `healdamage` effect alone and report the genetic cause of `inflamedlung` without proposing a dose. Keep testing actual lung damage separately.

**Sonar pings (查看).** Real Sonar 2.1.1 uses `Explosion` for both modes of the navigation terminal, sonar monitor
and shuttle terminal (`command.xml`, lines 32–51, 135–154 and 237–256). The six effects carry afflictions. In the game
`Item.ApplyStatusEffect` passes the item to `StatusEffect.Apply`, which passes that item and the original explosion
instance to `Explosion.Explode`. Run `inspect.ps1 mods` for the detection cases. The read-only check uses the loaded effects. It asks how the same effect sounds with
and without its terminal as the source, and checks that electrical faults on the terminal still register.
Without matching content the ping case has no sample.

In play, leave hearing and investigation enabled. In a quiet compartment try repeated normal and directional pings.
Check `[CWP 線索]` and `cwp_board log` for a false blast or a survey. As a control, observe a real explosion in the same
compartment with a bot in earshot. It should still be heard. Count only pings that actually reach the XML effect,
as the mod's Lua hook can cancel it. Check damage to exposed divers separately. Set `<Integrations realsonar>` to
`off` and repeat. The original blast rule should now apply to the XML pulse. Restore `auto` and check again.

**When `近身協同`, `戰備換裝` or `裝備評分` is red:** the line names the bot, item or room. These features have run
once, on the test server before the post-run fixes (see [the first run](#the-first-run-game-115381)); run
`cwp:scenario tangle gear` again (the 12-10 fight again: a Team2 boarder with a knife
on a non-fighter while a guard with an SMG is near; stand aside, the shooter 1.6 m off, the assist from either side, the
call-back, three shooters on two boarders, and the combat loadout's phases), then `cwp:scenario tangle off` (every
`<CombatFixes>` switch off: only "no round fired into a tangle" must hold). A phase whose setup didn't take says "無效",
not "失敗". The commands and pass rules are under [the tangle scenario](#the-tangle-scenario-2213).

**If a check fails:** the red line names what failed. `cwp_board log` shows the journal, `cwp_board why <name>` a
bot's leases and refusals, `cwp_board dump` writes the board as JSON. `cwp_board off <kind>` hands that kind to
vanilla for the round (`legacy` is retired since 2.22.9: off means vanilla). Please attach the console log when you report it.

## The round report and the audit (2.21.3)

Every round now opens with one line and closes with a short report, so a pasted log says which version ran, with which
switches, and what went wrong:

```text
[CWP 回合] 開始：CWP 2.21.3｜船 …｜bot 6、玩家 1｜工作板 開（…）｜心智 強度 0.50｜2.21.3 修正：交班 結束原因 開、…
…
[CWP 回合] 結束：…｜長 42 分 10 秒
[CWP 回合] 自檢：2.21 檢查：通過 84、沒對象 1（遠射）、失敗 0
[CWP 回合] 傷亡：死亡 1（Bot3（救治））｜倒下 2 次｜記錄的損失 1
[CWP 回合] 例外：沒有
[CWP 回合] 稽核：時鐘沒人扛 1、傷亡 3｜監看：時鐘監看 看了 2400 件、命令監看 看了 2500 件、…
[CWP 回合] 報告：名冊 Dispatch.CanTake：不一致 2、無法解釋 0｜…
[CWP 回合] 計數：交班：到達÷預估 中位 1.30 最大 2.90（14 筆）｜…
[CWP 回合] 效能：單次最長 47.1 毫秒（「工作排程與補貨」，最慢的子項「補貨：挑下一件」 40.2 毫秒，開局後第 612 秒）｜…
[CWP RESULT] v=2.21.3 lc_fail=0 lc_none=1 lost=1 exc=0 perf_max=47.1@schedule audit=4
```

Since 2.27.0 a counter that is 0 isn't written, so every field in the line says something; only `persist_ok` (0: a read failed) and
`warm` always are.

Since 2.22.4 the RESULT line also carries (each only when its part ran):
- frame and phases (`<RuntimeFixes slicer>`): `frame_max` (worst CWP ms in one engine frame), `frame_slow` (frames over
  8 ms), `phase_max` (slowest phase run), `lazy` (runs of the old 1 Hz chain; with the slicer on it should stay 0),
  `board_avg`/`board_max` (board roster + solve), `depart_max` (departure check). The 2.22.2 logtiers field that was called
  `phase_max` (slowest "每秒世界" slot) is now `world_max`.
- the cost (2.26.0; from the same figures as [the table](#the-performance-table-2260)): `frame_16` and `frame_lost` (frames
  over 16.7 ms: the server runs late; over 250 ms: the game throws the time away), `start_16` and `start_max` (the same for the
  round's first 20 s, which every other figure leaves out: frames over 16.7 ms, the slowest in ms), `gc_ms` and `mb_s` (waiting
  for the garbage collector in ms, and MB allocated, a second), `jit_ms` (compiling inside CWP's calls, the whole round, ms),
  `patch_avg` (the sampled patches, not in `perf_avg`) and `trace_avg` (the trace and the incident log), ms a second; `warm` (the
  percent of CWP's methods that `<RuntimeFixes warmup>` had compiled when the round began; −1: it is off).
- the longest call (2.26.0): `perf_max_jit` and `perf_max_gc`, what of `perf_max` was compiling and waiting for the garbage
  collector, in ms; `perf_max=…@phase-3` is a phase of the second by its number (as in 「相位 3 火警與派工」).
- machines: `mach_bad`, `mach_inv`, `lease_bad`.
- incidents: `inc_breach`, `inc_fire`, `inc_unexplained` (unstaffed with no stated reason while someone was free).
- old damage paths (until 2.22.8): `oldpath=a/b/c/d/e/f/g/h/i` (the 損管舊路徑 round line, the evidence for D2). P1/P2 were
  deleted in 2.22.9; the field is gone and `shared=` (seconds of the shared judgement, P3) and `sealsafety=` (the A2
  seal safety) replace it, on the 損管 round line as 「共用規則 n 秒、A2 封洞安全 s 秒」.

Since 2.22.5 also:
- open water (`<IncidentFixes waterparty>`): `water_cover` (water calls answered by a board party), `water_nobody` (dead
  letters: nobody could go).
- recovery (`<IncidentFixes recovery recoverydoors>`): `recov_done`, `recov_overdue`, `recov_doors` (doors reopened).
- survey (`<IncidentFixes survey>`): `clue_expired` (clues nobody looked at within `cluehorizon`).

Since 2.22.6 also:
- care on the work board (`<CareFixes careplan explicitstakes rescueboard>`): `care_patients` (patients with a plan this
  round), `care_plans` (plans made), `care_dead` (Life plans that got a dead letter: nobody could go), `care_deferred`
  (deferred definitive treatments offered as calm-time jobs), `care_memo_hit` (the suitable-treatments memo's hit share in
  percent, -1: nothing asked).
- crisis crafting (`<CareFixes craftincrisis>`): `care_craft_crisis` (one-batch crafts of the remedy that blocked a life;
  the live check 醫藥 (d) proves each one was allowed).
- outside rescue (`<CareFixes outsideretry coverwait>`): `out_retry` (another exit taken), `out_giveup`, `out_silent`
  (a give-up with no line or reason: must be 0).
- evacuation (`<CareFixes evaccarry>`): `evac_kept` (casualties dragged out with the bot), `evac_dropped_intime`
  (casualties dropped although the drag was in time: must be 0).

Since 2.22.7 also:
- stock ledger (`<StockFixes ledger persist>`): `stock_gaps` (rows below target at the end), `stock_jobs` (gaps with a live
  job), `stock_advise` (gaps advised for purchase), `stock_none` (gaps nothing aboard can close and no store to advise:
  announced only), `stock_rows_known` (rows the last count saw), `persist_ok` (1: the D8 files were read or are new; 0: a
  read failed and the history was kept, not overwritten), `stock_turret_rows` (turret rows the ammo survey wrote).
- wave-2 chores (`<BoardFixes jobswave2>`): `chores_jobs` (chore grants this round), `chores_capped` (distinct jobs held
  off the board by the per-source cap), `exec_refused` (trips refused because a live job objective of the same type ranks
  as high), `exec_replaced` (CWP objectives silently replaced: must be 0), `exec_placefail` (stow, return and stock trips
  vanilla abandoned; healthy is about the last round's count scaled to the round's length).
- storage (`<StockFixes storage>`): `storage_full` (zones full now), `storage_lines` (`[CWP 收納]` lines printed).
- salvage (`<IncidentFixes salvagewrecks>`): `salvage_sites` (sites salvaged), `salvage_items` (items brought home),
  `salvage_aborts` (sites stopped for a hostile).

Since 2.22.9 also: `shared` and `sealsafety` (the 損管 line), `board_vanilla` (kinds handed to vanilla), `surgery_leases`,
`surgery_none`, `keepaboard_cut`, `helm_none`, `retired_keys`, `suit_held`.

Since 2.22.10 also: `recalls`, `recall_back`, `recall_missing`, `recall_left`, `recall_unknown` (the departure recall),
`timers_peak` (the most staggered `Cadence` timers, steps above 1 s, due in one frame), `why_none` (dead letters spoken
without a reason id: must be 0), `invariant_fail` (不變式 failures: must be 0), `dock_scoped` (docked at your station and
calm, the times a sub chore's bid left the station bots out because someone aboard could do it; `<BoardFixes dockscope>`). `tools/digest.py` reads every one of them; the list it knows is in
[docs/generated/F3-TAGS.md](generated/F3-TAGS.md).

Since 2.23.0 also: `station_alerts` (alarms at our station), `alert_to_armed_s` (the longest wait from a known intruder to an
armed fighter; −1: none), `dwellers_lost` and `crew_lost_station` (deaths during an alarm), `order_inversions` (I13: more
urgent work, worth more to the board for that bot too, waiting over 30 s while it did less urgent work).

Since 2.26.0 the round lines also say: 雜務 `結束：完成、失敗、被搶、交出、被打斷、卡住` (until 2.25.2 被搶 also held what was handed over or broken
off), 事故 `沒人管` and `先放著` apart (left for later with a reason), and `誤傷 n 次、客人打到我們 n 次`.

The last line is pure ASCII, so it survives any console encoding. During the round the audit (`<Audit>`) prints red or
orange `[CWP 稽核]【…】` lines, each once per round and each naming the mechanism that acted (`（機制：…）`):

| Line | When |
| --- | --- |
| 【時鐘沒人扛】 | A running loss clock (a Critical or Floor task on the board, or a damage-control threat within the dispatch's horizon) has nobody on it: no lease on it or its target, no dispatch duty, no bot whose work aims at it, no player seen on it, for longer than the class's park and expire time + 5 s, or (after 3 s) its time left is shorter than the nearest idle bot's walk + 15 s |
| 【失手】 | A crew member died, a reactor with a load ran out of fuel, or a dry room went over half full: who was idle then (idle = a conscious bot aboard with nothing or vanilla's idle as its objective; one idle under an order is listed apart, "Bot2（有命令）", and isn't the "nearest idle" of 【時鐘沒人扛】) |
| 【傷亡】 | A death (with the first-aid owner's evidence when it had the patient) or someone going down: cause, room, suit, what they were doing, leases, orders |
| 【命令】 | 10 s after a player's order the bot's current objective still isn't it |
| 【重複】 | A bot and a player on the same breach or patient for more than 5 s |
| 【例外】 | The first exception of each call site (`[CWP 例外]` prints the first three of a site with the top of the stack, then every 100th) |
| 【不一致】 | Two parts of CWP disagree: the roster against the 2.20.7 free test it replaced, a speaker against the schedule |
| 【影子】 | What a switch that is off, or a rule kept for 2.21.2, would have done: the watchdog with `watchdog="false"`, a stuck holder nobody could replace ("卡住但沒人可換") |
| 【手術中止】 | A surgery stopped: why, and how far the patient was from the bed |
| 【誤傷】 | (近身協同) A round fired while a crewmate was wrapped up with the target (M-A1), also from the injury log: who fired, who was tangled with whom |
| 【協同】 | (近身協同) A non-fighter hand to hand with an armed boarder someone shoots (M-A2); more melee fighters on one enemy than the slots + one helper; a stand-aside that doesn't hold, turns to self-defence within 2 s, or a bot hit while aside that nobody covers (M-A5); an assist with no swing for 6 s, a held shooter pushing in (M-A6); a flank or a retarget under an order (M-A4); a boarder dropped from every bot's targets (M-A5t) |
| 【僵持】 | (近身協同) A crewmate tangled and a shooter held on the same enemy for 20 s, with the last rule that acted and whether the crewmate is grabbed (M-A3); a tangle-held shooter while another intruder nobody fights (M-A3r) |
| 【交叉火線】【擠在門口】 | (近身協同) Two bots firing at one target from bearings more than 150° apart within 2 s; two shooters within 1.2 m of each other for more than 10 s (M-A4) |
| 【戰備】 | (戰備換裝) Armour still on 120 s after its change back was due (M-B1); a trip while engaged, before the weapon, for a medic or mechanic, not current for 10 s, or standing in a dangerous room (M-B2); an item dropped by a swap (M-B3); one armour in two records (M-B4); an intruder within 3 m of a fetching bot, with the estimated and real contact time (M-B5); a player's item touched (M-B6); a diving suit swapped (M-B7); armour taken off by another mechanism, and by whom (M-B8); armour worn again within 30 min after a change back (M-B9); a hostile craft within 30 m whose crew nobody tracks (M-B10); a fetch replaced by another clothes trip |

Every monitor also counts what it looked at and how much input it had. In the `稽核` line, "本回合沒有對象" is a calm
round (no threat, no patient); "看了 0 件（輸入 N 件，資料可能接錯）" means there was input but the monitor looked at none of
it, which is a wiring fault to report. The first time a line fires, compare it with the trace and tune the threshold; don't remove the
monitor. `<Audit lines="all">` also prints the counters as they change, `lines="off"` only the round report
(`cwp_status` shows the audit's round either way), `enabled="false"` turns it all off.

To read a long log, run `python -I tools/digest.py <log>` (see `tools/README.md`): at most 80 lines, per round.

### The performance table (2.26.0)

Every 600 s of a round, and at its end right before `[CWP RESULT]`, the log file gets one block tagged `[CWP 量測]` (the console
only with `cwp_log report detail`): what each feature cost. The figures count from the end of the warm-up (the round's first
20 s), so a log that is cut off still has the last block, and one block minus an earlier one gives the time between them.
`cwp_perf` prints the same rows for the round so far.

| Line | What it says |
| --- | --- |
| Head | From and to which second; 功能: all features together, ms a second (`perf_avg`); 自檢, 工作追蹤 and 事件紀錄, each on its own (diagnostics, not in 功能); 抽樣的補丁: the patches timed one call in 16 (not in 功能, because they also run inside features); MB allocated and ms waited for the garbage collector a second; ms spent compiling; 預先編譯: methods compiled in the background so far, of all, and how many percent when the round began |
| 畫格 | CWP's frames over 8, 16.7 and 250 ms, and the three slowest with their reason: 「第 N 秒 X 毫秒（主迴圈：K 件，最長「…」Y；編譯 Z；垃圾回收 G；配置 M MB）」. K counts the calls of 0.1 ms or more: many with a small longest one are a pile-up, one is one long call |
| 前 20 秒 | The same for the round's first seconds, which no other figure contains, with the compiling and the three dearest features |
| A row | ms a second, calls, µs a call, the longest call (at which second; the innermost part that holds at least half of it; how much of it was compiling, and waiting for the garbage collector), calls over 8 ms, KB and ms of collecting a second. `└` marks a part of a feature: its time is in the feature's row already. A row is written from 0.05 ms a second or a longest call of 4 ms; the last row adds up the rest |

A long call whose time is mostly 編譯 happens once per start of the mod and is no fault of the feature it is named with. With
`<RuntimeFixes warmup>` most of it is done before the round (the line `[CWP] 預先編譯：…` in the log file says when), but not all: code .NET makes
per use of a generic type, and the game's own methods, still compile when they first run.

### Lines to look for in the first 2.22.9 rounds

2.22.9 was never played by itself; what it changed has been in every round since (12-21 on 2.22.10, 12-22 on 2.23.0, 12-23 on
2.25.2), and not everything below came up in them. Best is a voyage with a fight, a fire, a breach, a casualty who needs surgery
(Neurotrauma), a water rescue or reinforcement sortie, and a flooding room while a bot drags someone. Send the round
lines 工作板, 手術, 留船, 潛水裝, 駕駛 and 損管, the `cwp_board check` result and the `[CWP RESULT]` line (new fields
`shared sealsafety board_vanilla surgery_leases surgery_none keepaboard_cut helm_none retired_keys suit_held`; `oldpath`
is gone), and the once-per-start `[CWP 設定] 已退役的設定` line if your settings file had retired keys.

| What changed (switch) | Look for |
| --- | --- |
| Off means vanilla (`<Board mode kinds strikes>`) | A kind that fails `strikes` times: one red `[CWP 工作板] <kind>連續出錯，本回合交給原版：<why>` (for executor misses, one line worded as misses); round line 「交給原版：<kind> n 次」 only when n > 0; RESULT `board_vanilla`. After it, no CWP pick for that work this round. |
| `cwp_board legacy` retired | Typing it answers one line that it is retired and changes nothing. |
| Retired settings (97 + `<Board claims>`, `<Dispatch margin>`) | Once per start 「已退役的設定…」 naming the keys you had switched off first; at the next window save 「已從 settings.xml 移除 n 個退役的設定，原檔存在 …/settings.retired-2.22.9.xml」; RESULT `retired_keys`. `cwp_config get <key>` on one says it is retired. |
| Surgery on the board (`<Surgery operate>`, needs the job kind) | `[CWP 手術]` grants (Life when urgent), 「…要開刀，我來。」, 「…的傷口還開著，我來縫合。」; nobody able: 「…需要開刀，可是沒人能做：<reason>」 once; a reactor warden taken: 「先去開刀，反應爐交給<name>。」; round line 手術; RESULT `surgery_leases surgery_none`. Job kind off: one F3 line that surgery is handed to vanilla; an open incision still gets the radio call. |
| Helm with no fallback (`<HelmWatch>`) | `[CWP 駕駛] … 15 秒沒派到人 … → 交給原版` with the reason; round line 駕駛; RESULT `helm_none`. |
| keepaboard budget (`<Escort keepaboard>`) | `[CWP 留船]` when a solve trims water places or sorties; round line 留船; RESULT `keepaboard_cut`. At least keepaboard able crew stay aboard. |
| Suit trip held for a carry | `[CWP 潛水裝]` hold lines; a bot dragging a casualty keeps dragging while in time; round line 潛水裝; RESULT `suit_held`. A red 「…卻還是加了換裝的行程」 is a bug to send. |
| Damage control without P1/P2 | The 損管 line's 「共用規則 n 秒、A2 封洞安全 s 秒」; no 損管舊路徑 or 派工比對 line. |

`cwp_board check` adds (only failures print): 舊路徑 (a) every isolation said and kept off, (b) no restore switch
outside the kept list and every kept one still declared; 派工 (a) every board-solved lease came from the solve (派工 (b),
no module name in the core, is the LINT rule R26, not a live line); 手術 (a)-(f); 留船 (a) the water budget within its
cap, (b) nobody more sent out while the ship was already short; 潛水裝 (a) no suit trip added while a carry was held in
time, (b) the hold ends; 設定 (a) every retired key in your file was noted, (b) no live `priorities.xml` note promises a
deleted fallback (`cwp_board legacy`, 舊路徑, back to 2.20.7).

### Lines to look for in the first 2.22.10 rounds

2.22.10 was played in one round (12-21), later versions in seven; the departure recall has not come up in any of them. Play a
voyage that docks at an outpost and at your station, with crew ashore when you take the helm, plus a fight, a fire, a breach and
a casualty. Send the round lines 出港, 效能, 庫存 and the 2.22.9 ones, the `cwp_board check` result and the
`[CWP RESULT]` line (new fields `recalls recall_back recall_missing recall_left recall_unknown timers_peak why_none
invariant_fail dock_scoped`).

| What changed (switch) | Look for |
| --- | --- |
| Departure recall (`<Departure recall recallwait>`) | Docked anywhere after the round's first 300 s, a player at the helm for `<Home recalldwell>` s counted from the docking: `[CWP 出港] 召回（…）：在船外 n 人 → 工作板派回船` (key); bots walk back as board jobs; after `recallwait` s, if someone is not back, `[CWP 出港] 沒回船（90 秒）：<name>（倒下了｜受傷｜被命令了｜走不到：…｜太危險：…｜在救人｜在忙別的：…｜還在路上｜不明）` (problem). The recall then keeps going while a player holds the helm; it ends when nobody has held it for 15 s, everyone is aboard, or the sub undocks. Undocking with someone outside: `離港時還在外面：…`, once per undock, also when no recall ran. A bot following your order is named 被命令了 and never moved; a wounded bot is recalled too (2.22.10 audit), a downed one only named. Board's job kind off or isolated: one orange `[CWP 出港] 工作板的 job 沒開…出港交給原版` and no recall. Round line 出港 (with 在路上 and 玩家); RESULT `recalls recall_back recall_missing recall_left recall_unknown`. A `[CWP 自檢] 出港 (a)` line (an unordered bot whose walk aboard the appraisal found, named 不明) is a bug to send. A station item stuck in a bot's hands: orange `放不下…（卡在手上），帶著回船`. |
| Docked chores scope (`<BoardFixes dockscope>`) | Docked at your station and calm: the sub's upkeep and chores go to the crew aboard first; one verbose `[CWP 工作板]` line per round when it first happens; when nobody aboard can do it, the station bots bid again. RESULT `dock_scoped`. |
| Idle time (2.25.0) | The round line `[CWP 回合] 閒置：閒 n%（m 人分），其中沒有事可做 a%｜有事沒人接 b%（reasons；放著的 tasks）｜刻意待著 c%（why）`: n is the share of the crew's time, a, b and c are shares of the idle time. "Work nobody took" counts only tasks open for 10 s or more, each bot under the reason it came nearest with; `能做，但沒派到` and `太遠，不划算` should stay near 0. A bot idle for a minute beside open work gets one detail line `[CWP 閒置] …` with the task and the reason (again after 5 min). RESULT `idle`, `idle_open`, `idle_rest` (percent of the crew's time; -1: nobody seen). |
| Cabinets players set (2.25.0, `<StockFixes assign>`) | Open a cabinet, type `!cabinet weapons`: the answer names it, its kinds and what will be carried out; `[CWP 收納] 玩家指定：…` (key); within a minute in calm, `[CWP 雜務]`/`[CWP 收納] 集中 …` moves the wrong things out. `!cabinet`, `!cabinet wrong`, `!cabinet list`, `!cabinet forget` answer the player only. After a save and load `!cabinet list` still names it. |
| A cabinet nobody touches (2.27.0) | Open a cabinet, type `!cabinet keep`: `[CWP 收納] 玩家指定：… 沒有人動` (key). Ask for ammunition or materials that lie only in it: nobody opens it, a rescue neither; `!bring` of that thing does. Nothing is put into it. What lies in it is no stock: medicine, a cure or an extinguisher only there counts as missing (made, or on the list to buy). `!cabinet forget` undoes it |
| Gear at our own station, and swaps (2.26.2, `<HomeFixes stationgear>`, `<Outfit yield>`) | Docked at your station in calm, with something better in a station cabinet you didn't mark: `[CWP 換裝] A：X → Y（…），X 放回櫃子`, and the old one stays there; a kit item the sub has none of: `[CWP 哨站] A 從哨站拿 …`. Nothing of it is carried back later. Anywhere in calm, a medic with an ordinary pack and an assistant with a medical one: `[CWP 換裝] A 的 X ↔ B 的 Y（包包；…）`, each with his own things in the other bag. A bag you gave him goes too: he tells you why, and given to him again it stays. `cwp_status` names each bot's bag, what it is worth to him and why he hasn't got a better one |
| Fighting back while repairing (2.25.2, `<CombatFixes fightback>`) | While an enemy vessel shoots or monsters break the hull, `[CWP 攻防] 砲 n（送彈 r）、其餘人手 m｜每秒新破的進水量 X、補掉 Y（30 秒平均）；…｜敵船砲塔 5→3｜預估 …` (key) when the split changes. No `戰鬥崗位解除 … 被叫去做別的（inspectnoises）`; a call-off reads `先救船（…）` and only with a forecast that saves the ship; the same gun isn't given away in the second its gunner leaves. Round line `攻防：挨打 s 秒，其中有人在砲位 s2 秒、該有人卻沒人 s3 秒；我方 a 發、敵船 b 發；…；為搶修撤下砲手 c 人次`: s2 near s, s3 and c near 0. When the forecast loses the ship for 6 s, a red line and a radio call with the direction to pull away and who is still outside. The line names the holes, the flooded areas and the weight left or over (`已過重`): a flooded ship is never `船撐得住`. Offline: `inspect.ps1 fight`. |
| Timers on `Cadence` (V1b) | The 效能 round line's 「計時器：錯開 k 個、同一幀最多 p 個」 (the staggered timers: steps above 1 s); RESULT `timers_peak`. There is no separate 效能 line: a frame with more than 12 of them is the self-check failure `計時器 (a)：錯開的計時器（步長超過 1 秒）同一幀到期不超過 12 個` with 「同一幀到期最多 n 個（第 s 秒）」, printed by `cwp_board check` or the automatic check about a minute into the round. |
| Ledger recount without allocations | The 庫存 round line's 「重算 平均 a 毫秒、最慢 b 毫秒（整個帳 最慢 c 毫秒）」: a and b time the rows' count alone (`StockTargets.CountRows`, the allocation-free part); c is the whole ledger pass with the 30 s slow rows and the sea plan (`PlanSea` still uses LINQ, to 2.23). |
| Reasons as ids (`WhyId`) | Spoken "nobody can go" lines in the host's language, never a Chinese reason word in an English or Simplified Chinese line; RESULT `why_none` 0. |
| Invariants as checks | RESULT `invariant_fail` 0; no red 不變式 line. |
| Kept switches (batch B) | The settings window's tab 進階; with the defaults no 交給原版 line in a normal round. |

`cwp_board check` adds (only failures print): 不變式 (a) every live lease's kind has a spec and every board-started
objective is bound to a live lease, (b) no Rest lease while a Life offer the bot passed appraisal for stood unfilled in the
same solve, (c) no grant above its kind's risk cap, (d) no lease on a player and no helm or door write within 10 s of a
player's touch; 出港 (a) every recall that reached Missing named each crew member outside with a reason, none 不明 while
reachable and unordered, (b) no recall job on a player or on a bot with a player's order, (c) Ready only while a player
holds the helm, (d) the machine never past its timeout in Checking (Missing is held by the player at the helm since the
2.22.10 review; group 狀態機 watches the timeouts); 計時器 (a) after the first 60 s no frame with more than 12 staggered
`Cadence` timers (steps above 1 s) due, (b) no `Cadence.DueNow` site outside the life-critical list; 文字 (a) no dead
letter spoken to a player without a reason id, (b) the speech language's table has every id spoken this round. 設定 gains
(c): every `fix=` in the loaded `medical.xml` names a live fix switch (the static SETTINGS check reads them too). The
round-start line's keys need no part: it is built from the switches themselves.

### Lines to look for in the first 2.22.10.2 rounds

2.22.10.2 was never played by itself; it has been in the seven rounds since (12-22 and 12-23), and nobody went down in them. It needs a round
with Neurotrauma where someone is badly hurt (a tamponade or a pneumothorax is the case that matters), a round docked at
an outpost with a clinic while a bot is hurt, and a docking at your station. Send the 手術, 手術台, 協作, 醫藥 and 庫存
lines, the `cwp_board check` result and the `[CWP RESULT]` line.

| What changed (switch) | Look for |
| --- | --- |
| Only life-saving operations on a dying patient (`<CareFixes urgentonly>`) | `[CWP 手術] X 拿掉不急的術式：…（…，只做救命的：…；<CareFixes urgentonly>）`; the bone or skull work waits until the patient is stable. |
| Operating in an arrest while someone does CPR (`<CareFixes cutinarrest>`) | `[CWP 手術] M 替 P 心跳停止中開刀（C 在做 CPR）：…；推定原因 …（近似）`; the presumed cause is an approximation (A-10.12). If no needle is fetched within 20 s: `不先插針，直接替 P 開刀`, and the operation goes on. With nobody doing CPR the refusal stays `心跳停止，先急救`. |
| The board's cost (2.23.1) | Self-check 工作板, from two minutes into the round on: `沒有要重排的一拍平均 ≤ 1 毫秒` and `重排的一拍平均 ≤ 4 毫秒` (since 2.26.0; before 0.5 and 2, and at most 1 % of the ticks over it). That is twice the budget: a failure means that something is wrong. The ticks over 2 ms are only shown in the line. |
| Make room before taking tools (`<CareFixes makeroom>`) | `[CWP 手術] M 拿器械前先騰位置：把 X 收進袋子／放進旁邊的櫃子／放下 X`. No slot to free: `M 身上沒有空位 → 把 … 放在 P 旁邊，從那裡拿來用`. `… 時把要用的 Y 擠掉了` should not appear (2.23.1: a take that would do it is refused); 手術 (i) counts it over the round. |
| Table prep while a life waits (`<CareFixes prepurgent>`) and every day (`prep`, `prepsafe`) | `[CWP 手術台] B：…（item #id 從 …）` and `完成`. A slot that stays empty: `第 n 格（…）是空的，船上沒有可用的` once per 10 min, with `（交給庫存帳的手術耗材列補）` when the ledger row covers it. If the medbay has the item and you still see that line, send it: it was the 2.22.10.2 review's main bug. Prep never moves the kit, needle or suture a surgeon is fetching. |
| Propofol when there is no opiate (`<CareFixes propofol>`) | The painkiller step names propofol. It can lower breathing and blood pressure and can cause fibrillation; watch the patient's oxygen during the operation. |
| Crafting for surgery (`<CareFixes surgerycraft>`) | `[CWP 醫藥] 手術缺 X（P；船上兩側能用的不夠），交給危機做藥`; for an operation that is not urgent (2.23.1) `… → 有配方，排進醫療用品製作`. |
| Outpost clinic advice (`<CareFixes clinic>`) | `[CWP 醫藥] 診所：P：…；這裡的診所治得好，合計約 n 馬克`; the medic says it once per docking per patient. A non-urgent long operation uses the line "would take a long operation; the clinic here is quicker". After you queue the treatment at the clinic: `（…，已在診所排了，不急的刀不開）`. |
| Surgical rows in the stock ledger (`<StockFixes surgical>`) | The 庫存 line `手術耗材列：縫線 16、…`. |
| Home shopping list (`<StockFixes homelist>`) | Docked at your station: `[CWP 採購] 家裡補不到，下一個港口要買：…` once per docking. |
| The surgeon's fetch | `去拿 X #id` with the same #id the supply rule judged; `要的 X 已有人去拿，先等（最多 n 秒，不取消手術）` instead of a cancel; `拿不到 X（船上沒有）` when there is none aboard (no longer 走不到). |
| A carried patient who needs CPR | `[CWP 協作] 傷患後送：… 交給 M 就地做 CPR`: the carry stops and CPR starts. |
| The runner's completion line | `[CWP 協作] 醫療補給：A → B（醫療用品 X #id）完成`, the same #id as its start line. |

### Lines to look for: hauls by crate and station hands (2.23.0)

| What | Where to look |
| --- | --- |
| A pile goes by crate (`<StockFixes bulkhaul>`) | `[CWP 回收] 大批搬運：氧氣罐 ×40（拆解箱）→ 解構儀 @ …，用 金屬箱 @ …（一趟 20 件）；估計 … 秒，一件一件搬 … 秒`; the bot says it takes a crate. No line but `家裡沒有空的箱子` in the log file: no empty crate at home. |
| The deconstructor works alone | `… 啟動 解構儀：20 件，約 … 秒（放著自己拆，不用等）`, later `… 拆好了：鋁 ×20 → 收進櫃子`. |
| Called away | `… 先把金屬箱放在 …（箱裡 n 件），等一下再搬`, then another bot (or the same) goes on with the same crate; the pieces must not be taken out by anyone meanwhile, and no `帶回船上：金屬箱` for that crate. On the way back too: the crate ends up where it came from. |
| Given up | `大批搬運不做了（…）：…，把金屬箱和裡面的東西放回原處`, one more run, then `大批搬運停下：…`. |
| The end | `大批搬運做完了：…，40/40 件，… 秒，每件 … 秒（估計一件一件搬每件 … 秒）`, and the crate stands where it came from. The round line 大批搬運 and RESULT `bulk_hauls`, `bulk_pieces`, `bulk_s`, `bulk_single_s`. |
| A resident helps (`<HomeFixes stationhands>`) | `[CWP 哨站] 居民 … 閒著，幫忙：整箱搬空罐`, `… 的幫忙結束（…）`. Never at an alarm; never one who stands at a workstation or a counter. |

`cwp_board check` adds (only failures print): 物資 (the supply rule on the live ship: locked, the other side, by a hazard,
in someone's hands; every runner took the very copy that was judged), NT 契約 (kit tools, `surgerytool` tags, medical.xml ids
and skill hints read from Neurotrauma), and 手術 gains the table prep check `物資規則說 B 能拿，整備卻找不到`.
`[CWP 自檢] 手術耗材列…` right after a settings reload is not printed any more: the check waits for the next count.

### Lines to look for in the first 2.23.0 rounds: household and station power

On 12-22 the household list and the station's power verdict came as written here; the other rows are not confirmed. Dock at your own Home & Harbor
station, best with a generator that is empty or too small.

| What changed (switch) | Look for |
| --- | --- |
| The household list (`<HomeFixes household>`) | Once per docking `[CWP 母港] 家務清單：…` and one sentence on the radio; `!status` and `cwp_home` end with the numbered list, each row with 船員在做, 排隊 or 要你決定. |
| The sub and the station in balance (2.26.2; what goes over and the words: 2.27.0, `<HomeFixes balance>`) | Within a minute of docking at your station: `[CWP 哨站] 兩邊平衡：…` names what crosses with both sides' numbers, and after `｜還缺：` what neither side has, with how it is closed. Oxygen, fuel, food, bandages, ammunition and module crates go over; no gun, suit, tool or steel does. The manager names what is short once. After a trip the generators aren't at 0 %. `自檢：…沒有說法` never appears. Put something into an ordinary cabinet now: it is still there at the undocking |
| The station's manager reports (`<HomeFixes household>`, 2.26.2) | With somebody at the manager's desk, `[CWP 對話]` on docking carries his name, not a crew member's, and at most three sentences; no `到家了…` and no captain's line about the station beside it. Without him (unassign him) the old line. `!status`: he answers too. |
| The station's power (`<HomeFixes powersense>`) | `[CWP 電力] 哨站用電：…` when a verdict has held 10 s, later changes as `（不夠 → 夠）`. Compare 用電 with a junction box's load and 能供 with the generators you have. The recharge of a battery you just wired is in the brackets, not in 用電. |
| A battery between the generator and the devices | `電過不來，隔著電池（充電率 50%）只送得到 238 kW…：把發電機直接接到後面的接線盒…`; the number should be close to the 供電 of the starved load's own line once the battery is empty. After a second generator on the same battery it must not say 夠了 while a device starves. |
| A starved load without a reactor | `[CWP 電力] X 缺電（過載：…）→ 用電：供電不夠，…：可以裝 …` instead of `只回報（不是反應爐供電）`. |
| Someone opens a generator, battery or junction box | The nearest crewmate says it, at most once a minute per player. |
| The refuel swap | `酒精發電機 … 換上 …（花了 n 秒）`; no `沒換成（超過 150 秒）` while the bot tidies up. A bot kept away: `不換了（一直在做更急的事，換人）` and another one within seconds. |

`cwp_board check` 電力 adds (e): the devices' draws added up against vanilla's own grid load, for grids without a relay.
### Lines to look for in the first 2.23.0 rounds: cleaning and nests

On 12-22 one room was cleaned; a nest has never been seen. Dock at your own Home & Harbor station (4 modules or more for nests) after a
trip, with a pet or an oil-stained machine room. The `infestvent` console command (a cheat of the DLC) makes a nest at once.

| What changed (switch) | Look for |
| --- | --- |
| Dirty rooms are cleaned (`<HomeFixes cleaning>`) | `[CWP 清潔] 要打掃 n 間，最髒 …`, then `X 打掃 room：髒度 0.31 → 0.02（…門檻 0.2），24 秒、清潔劑 18%`. Watch the wall: it clears patch by patch, painted walls keep their paint. The sprayer is back in its cabinet. |
| No sprayer, or no liquid to spare | `沒有噴灑器，…排進製作了` or `…要你買或做一個`; `沒有能用的清潔劑（乙醇：船上 n 瓶、要留 k，…）`: opened bottles count, the ones kept are never used. Running down to the keep in the middle of a room: `…，剩下的清潔劑要留給別人，先停`. |
| Stains only on paint, or out of reach | `room 髒的地方夠不到，或在玩家的油漆上（髒度 …），變得更髒才再去` once, and no visit every 10 minutes. |
| A resident helps | After 20 s with no free crew: `船員都在忙，哨站的 X 幫忙打掃 room`, only with the station's own sprayer and liquid. |
| Vent nests are burned out (`<HomeFixes nests>`) | `[CWP 蟲巢] … 的通風口有蟲巢`, `X 帶 焊槍 去燒 …`, `Y 去掩護 X`, `… 的蟲巢清掉了`. A full nest takes a skilled welder about 12 s. Nobody fires with a person or a tank in the line. Killing the pests must not stop it: no `先不清：船上需要人手` between two pests. `火焰 n 秒` is not 0, and the welder is back in its cabinet. |
| What only you can solve | `先不清：沒有能噴火的工具…` or `旁邊有會爆炸的 …，請先搬走`, once on the radio. |
| Round lines | `清潔：打掃 n 間…` and `蟲巢：燒掉 n 個…` in the round report. |

`cwp_board check` group 哨站 adds 「通風口的蟲巢讀得到」: every vent at home answers the DLC reader.
### Lines to look for in the first 2.23.0 rounds: the player's choices

Only the pre-commit hook's selected checks ran; none of this has run in a game or on a server. The three choices are off as
shipped: with the defaults none of the lines below appears. Turn one on in the settings window's tab "Your call".

| What to try | Look for |
| --- | --- |
| `<Purchase mode="ask">`, dock where a store sells what the ledger can't get at home | `[CWP 採購] 問要不要買（5 分鐘內有效）：…；共 n 馬克，上限 …，至少留 …`; each player who may spend gets the list privately. `!buy` → `[CWP 採購] … 同意，買了 …；付 n 馬克（先扣他的錢包，不夠的扣船隊帳戶）`. Check that the wallet and the bank moved by exactly that, and that the crates are in the cargo hold after the next round starts. |
| `!buy` after buying one of the things yourself in the store | "The list or a price has changed; nothing bought", and a new list. |
| `!don't buy`, `!買 鋼 5`, `!Brady buy`, `Brady; buy`; the same with `!operate` | Nothing is bought or started: the first counts as no, the others are answered "Not understood; nothing was done" and how to say it (`cwp_board check`, P2 聊天指令文法, reads the same lines). |
| Every choice off (as shipped), then `!buy`, `!operate`, `!wire` | Ordinary chat: no answer at all. |
| `!buy` by a player without the money permission; five minutes without an answer | "You may not spend the crew's money"; `[CWP 採購] 沒人回答，不買…`. |
| `<Consent mode="ask">`, stand by the bed with an injury that needs surgery | `[CWP 手術] 問 … 同不同意開刀：…`; nothing starts before `!operate` → `… 同意開刀：…`; `!refuse` → `… 不要開刀：…`. Walk away during the operation: it closes up and stops, as before. |
| `<Consent mode="critical">` with a death forecast | No question; the operation starts by the bed. |
| `<HomeFixes wiring>`, put up a lamp or a machine in your station and type `!wire` next to it | `[CWP 接線] … 要幫 … 接電：排進去了`, then `[CWP 接線] B 把 … 接到 …（它要 n kW，…）`. Every client should see the wire, and the panel shows it after a rejoin. |
| The same on a grid with too little power, on a battery, on something already wired | `[CWP 接線] 不幫 … 接電：接上去會超載（電源最多 …，現在用 …，它要 … kW）`, or the other reasons, and the answer in chat. |

### What to look at in the first 2.25.0 session: the game's Settings menu

Only the pre-commit hook's selected checks ran, and LuaCs's own parser offline on `ModConfig.xml` and `Config/MainMenu.xml`;
on 12-23 two settings changed in the main menu reached the game. The other rows are not confirmed.

| Where | What to look at |
| --- | --- |
| The mod loads at all | In a lobby: `[CWP] 物品目錄…` on F3 and the CWP button in the pause menu, as before. If neither appears, delete `ModConfig.xml` from the mod's folder (LuaCs then finds the code by itself again) and report the log. |
| Main menu, Settings > Mod Settings > Crew Work Priorities | The rows by "Tab › Section" with names and tooltips in the game's language; how long the list takes to appear (at most 100 rows; the first says where the full window is). |
| Change one there, Apply, start a single-player or hosted game | `[CWP 設定] 主選單的模組設定 改了 1 項：…`; the full window shows it in orange. Back in the main menu the row shows the same value. |
| Change one in the full window, go back to the main menu | The row there has the new value. |
| In a lobby and in a round, the same tab | The full window (tabs in two rows, search, presets); an edit makes the menu's Apply button light up; picking another mod and coming back keeps the edit; Close drops it. |
| On another host's server | The host's settings, read only, with the notice that says why. |

The first-round sections of 2.21.3 to 2.22.8 moved to [docs/history/TESTING-first-rounds.md](history/TESTING-first-rounds.md)
in 2.22.10.

### What to look at in the first 2.25.1 session with two players (A and B)

Written from the code, not played. Alone, only the rows marked (alone) can happen.

| Do | Look for |
| --- | --- |
| (alone) Go down at home with bots aboard | First aid first; `[CWP 病床] … 把 … 拖到 … 的病床旁`; the round clock is held (`[CWP 急救] 回合鐘`); an operation by the bed. `carryplayers` off: `是玩家（<Surgery carryplayers> 關著，就地處理）`. |
| (alone) Go down in a wreck or ruin, no enemy near, no escort | `接回倒下的 …`, the bot's line "is down out there", dragged home |
| Swim out side by side near monsters | One offer `船外支援 A、B`, two guards in all |
| Both outside while the sub gets a breach | One line with both names, and one "calm again" |
| A in the station, B at the helm for 8 s; A goes down | A medic goes from the sub; B hears that A is down |
| A swims while B casts off or sails | B hears A's name |
| A treats an awake bot with the health window open | The medic keeps off while A gives items, comes back 15 s after the last one, no 60 s pause |
| A does CPR on a downed bot | The medic doesn't do the same CPR: it gives items or goes for them |
| A cuts a bot open and walks off | 30 s (60 s when he stays within 10 s): A is asked; 15 s later a bot closes |
| (alone) Cut yourself open and go on using items | No bot comes. Stop for 60 s: you are asked; 15 s later one closes; an item of yours before the first stitch sends it away |
| (alone) Go down with a torn aorta or carotid artery, a bed near | `約 … 秒後就難救了，搬過去再開刀要 … 秒，就地處理`, and the operation begins where you lie |
| (alone) A bot goes down with a torn aorta or internal bleeding from 40, a bed near | The same line, `就地（昏迷 …）` in the operation's line, no stretcher takes it away |
| A does a transplant or an amputation while a bot stands by | The bot says nothing |
| (alone) Go down in an outpost or in the water, everyone else a bot | `[CWP 急救] 回合鐘`: the clock is held while the bot is on the way and drags you |
| A's client leaves while outside | His body is brought in like a downed one |
| A orders a bot, then B orders the same bot | The bot tells A |
| B stands in front of A's turret | A's shot is held and B is told privately; `laneplayers` off: the shot goes |

### What to look at in the first 2.25.2 session: bots as teammates (`<Partners>`)

Written from the code; in the two rounds of 12-23 none of these lines came up. Every word to a player is `[CWP 對話] <bot>（…）→ <player>：…` in F3; the round line `搭檔：對單一玩家說 N 句（…），最忙的一分鐘 M 句`.
On the logs of 12-18 and 12-22 the rules would have said at most 17 lines in a round of 53 minutes and 3 in the busiest minute.

| Do | Look for |
| --- | --- |
| (alone) Sit at a gun during an alert, the barrel away from the enemy | Within a few seconds side, distance and name; true from that gun. No word when the barrel is on it, none for the next of the same swarm |
| (alone) Sit at a gun on the far side of the enemy | Which gun has it and who is there, once a minute at most |
| (alone) Empty your gun | The runner names you and the gun; with no ammunition aboard one line, and another gun when one helps |
| (alone) At the helm, an enemy no gun can reach | After 4 s one request with the way and the metres; after the move the named gun fires. Silence is fine; `!busy` stops requests for ten minutes |
| (alone) Hold a badly hurt bot with nothing in your pockets | `[CWP 協作] 玩家副手：…`, "still needs …, I'll get it", the item in your inventory; you keep the patient |
| (alone) Cut a bot open without a hemostat or suture on you | The next tool is brought, at the end the suture |
| (alone) Sail with a bot welding or rescuing in the water | One line with name and metres |
| (alone) `!status` | Who does what, you included |
| (alone) Go down inside a town's outpost, the sub docked | `[CWP 協作] 傷患後送：… （倒在據點裡）`, a bot carries you to the medbay; no guard reacts |
| A at the sonar, B at a gun | B alone hears A's new contacts |
| A and B out, A with two escorts, walk 30 m apart | One escort goes with B, says so, comes back when you meet |

### What to look at in F3 (2.27.0)

Normal work is a detail line now, whatever its colour was: the held fire, the bots not sent to a breach, the battle doors, a second gunner's seat. Look for
them in the log file, or open their area (`cwp_log combat detail`).

| Look at | It should say | If not |
| --- | --- | --- |
| F3 on entering a lobby or a game | One green `[CWP] … 已載入：…`, no other line of CWP but orange or red ones | More green lines: they should be `Log.Detail` |
| The first round's start | One `[CWP 相容] 你的模組 N 個：有專門資料 N（未修 N）、和其他模組共用 N 個原版方法` where CWP decides; nothing on a client | |
| The names in the settings window, and what the crew says, with the texts packed | Words, not keys; the same in every language | Keys: `PhraseTexts.Packs` found no file of the package |
| `<RuntimeFixes quietf3>` on: F3 in the lobby | Short, and its last row is `[CWP] 這裡收起了 N 行（…）`; red lines of other mods are there | A red line missing: it is in `logs/console_cl_*.log`, report it |
| `cwp_status`, `cwp_compat`, `help`, with F3 left open and closed in between | The whole answer | `QuietConsole`'s answer window |
| `cwp_log f3`, then `cwp_log f3 key`, as the host | Every line, then the fold; no `Server command:` row. `cwp_log board detail` is still answered by the server | The row appears: `RelayToServer` was set back |
| A round with modded armour, tranquilizers or calyxanide aboard | No yellow `Potentially invalid damage modifier`; with `quietf3` no `set the tags of the use target` and no `the sound has a different type`. The sounds of a door, the reactor and an explosive still play | `[CWP 相容] 其他模組的定義：…` in the log file says what was changed |
| The same evening's second start | Hardly any yellow: what you have seen once is held | `logs/console_seen.txt` isn't written |

### What to look at in the first 2.26.0 round

Nothing of 2.26.0 has been played. These fifteen matter most; the figures come after them.

| Look at | It should say | If not |
| --- | --- | --- |
| The load, then the whole evening ([the crew's state in objects](ARCHITECTURE.md#where-state-lives-2260)) | `[CWP] … 已載入：…｜綁定 N/N`, and no red `Crews.…` line | Red `Crews.<class>`: a type of the game is gone, that feature is off |
| Second 60 of each round, and its end | Nothing at second 60: no freeze, no summary. At the end `[CWP 回合] 自檢：2.21 檢查：…失敗 N`, and `lc_fail`/`lc_none` in RESULT are not −1. When N is not 0, red lines stand before the report: `[CWP 測試] 失敗：…` for each, then `[CWP 自檢] …失敗 N` | A freeze: `<Board livecheck>` is not `end`. No line at the end: the program closed (`自檢：伺服器正在關，沒有跑`), or `<Audit>` is off |
| The evening's second round, and one after a crash to the lobby or a save loaded in the middle of a round | As normal as the first. `cwp_status` says `模組：127 個，都正常` on a server. Nobody keeps the last round's task, patient or post; one kill is cheered once. Starting in port, the log has no `[CWP 掌舵] 自動駕駛改為原地待命` in the first seconds | A line said twice: a handler of the last round is still on. A feature silent from the second round on: something still holds the last round's object. A red `模組「…」重置`: a step of that module threw. Report it with the log |
| Help at the fabricator: pick a recipe the crew can complete, then one it can't (`<HomeFixes fabwhole>`) | "…I'll get…", then "… is in the …" (`放進 … 了`), and the parts are in the machine. For the other one line, `…的料不夠，還差…`, and nobody runs | `[CWP 玩家要求] #n … 還拿著 …（拿到 60 秒 or more）`: the hand-over is still out of reach. A line about parts after `玩家換了配方或離開加工台` |
| The first contact while somebody tidies | From `有敵蹤` to the second gunner in the seat under 5 s (10 and 20 on 12-23). Every "I'm on my way to help" follows `拿到｜第二砲手` within a second | `沒接（剛接手）` for a gun after 集中, 掃地, 整理口袋 or 配槍. `沒人做：<gun>` for longer than a second while something is in its reach |
| Small creatures, with an alien shell or a physicorium box aboard (`<PreciousRounds>`) | Once a round `[CWP] 彈藥：好彈留給 BOSS 和敵船，平常先裝普通彈；…`. Plain rounds are fired, a good one only when no plain spare is aboard or a gun runs dry. In calm (a minute after a boss or an enemy vessel has gone) `[CWP 彈藥庫存] … 換成 …，好彈收回去`; with full shelves the good round stays in the gun. A boss or an enemy vessel: `… 值得用好彈`, and the next load is a good one | `[CWP] 彈藥：… 把好彈 … 裝進了 …`: a way into the gun that nobody asks the rule about; the line names the bot and the round |
| The death of the last boarder, and of what threatened you outside | No `配槍：` upgrade and no `補彈藥` trip starts after it, not even in the same second (with an enemy vessel alongside or closing in it goes on). From the kill to `不需要支援了` within about 2 s, and, when nobody has left the boat yet, a bot says that they stay in | `敵人：—` in `[CWP 登艦]`: the cover runs for something that is dead |
| An armed passenger and one of us in his line (`<CloseCombat guests>`; compare with it off) | `[CWP 友傷] <passenger> 暫停開火`, and the round report ends with `客人打到我們 0 次` | He never fires in a fight: held back too much |
| A hole in a ballast tank or airlock in a fight (`<SealGuard calmballast>`) | Within about 20 s of `入侵解除`, while 船況 is still 戰鬥 and no known creature is within 25 s of the hull: `…：補洞 X（這間最多 1 人）`. At 12 s he comes out | Somebody sent although the line of that room says `裡面有` or `破洞外面有`: report it, one life was lost to that once |
| You, wounded, with nothing worse than wounds that heal by themselves | One `[CWP 對話]` line to you within 2 s of a wound that matters, none for a scratch. The report says at most `沒人治：規則：傷口在觀察，先不用藥` | `傷患 …：開始 察覺`, or `身上和拿得到的地方沒有能用的`. For a held tamponade or pneumothorax without a needle it must be `缺藥`, never `傷口在觀察` |
| Broken ribs, neck or skull (`<Surgery elective>`): in a test game, vanilla's `giveaffliction fracturedribs 100 <bot>` | The ward round names them: `[CWP 醫療] … 確診 …：… 100（已暫時處置，之後要開刀打骨釘，還缺…）`, never `都沒有狀況`. In port, everything there: `[CWP 手術] 不急的刀：叫 … 到 … 的病床`, then the usual operation lines. Never at sea, unless he goes down. A round that ends during it: `[CWP 手術] 回合結束，… 的刀還沒開完 → 先縫好再走` | `[CWP 病床] … 不送病床：…要開刀，但…` says what is in the way; `cwp_status`'s bed line too |
| Old dressings on the ward round (`<Medical dressings>`) | `[CWP 巡房] … 替 … 整理舊敷料：左腳的 … 拆掉`. A bandage that holds broken ribs stays. The hurt come first in `看了 … 人（…）` | `… 的舊敷料可以拆了，但 … 身上沒有…`: the caregiver carries neither shears nor a surgical kit |
| A fight, and what you put down (`<FloorSweep vanillawaits>`) | No `cleanupitems` while 船況 is 戰鬥, and none within 20 s of your putting a thing down; in the log file `[CWP 地板] X 不收 Y（剛放下的）：停下原版的收拾`, or `（別人在收了）` | More than two bots still jump up for one thing |
| Cabinets, and the new box of turret ammunition | `滿了或不見了` and `放不進` at most twice a round (7 on 12-23), `exec_placefail` under 5 (14). A box without a place: `… 先留在…裡（…）` once, later `從…取出 … 收進 …` | A full cabinet at the end of a walk, or a new box on the floor |
| F3 in a fight | At most about 30 orange and red lines (64 on 12-23). `卡住：前往` only for a walk to a site, never for a bot that carries the thing. Each `沒電（…）：沒派人` has a `[CWP 電力]` line of the same machine within 3 s | A red `修不了這個`, and within 2 s somebody repairs it |

Smaller: from minute 10 in calm `開始保養巡檢（第 1 輪）：船上 N 間` with N above 5; no `不是醫官` in the round line 閒置; once a round `內牆破洞 N 處`
(how open the holes between two rooms are, to decide whether they need a rule).

No longer orange: `[CWP 效能] 相位「…」連續 3 秒超過預算` is a detail line (the log file; F3 with `cwp_log report detail`), `[CWP 效能] … 用掉伺服器 … %` is
orange only from 5 % on, and `Neurotrauma 自己的宣告對不上載入的病症` is a plain line of the self-check.

**The figures.** Compare speed only with a round during which nothing else runs on the PC.

| Look at | It should say | If not |
| --- | --- | --- |
| The log file, some seconds after a lobby or a single-player game was entered | `[CWP] 預先編譯：N 個方法，S 秒`, before the round when the lobby took longer than S. RESULT `warm=` is the percent that was done when the round began | `warm=-1`: it was off, or never started (it only runs on the server or in single player) |
| `[CWP 相容]` at the first round's start, or `cwp_compat` | No 「CWP 開始預先編譯後才被改的小方法」 | A mod changed the game after its loading. Where its effect is missing on the bots, play with `<RuntimeFixes warmup="false">`, and report the names |
| `perf_avg`, `perf_slow` | Under the 36.4 (at sea) and 38.1 ms a second (docked) of 2.25.2 on 12-23. The goal is 15, and 2.26.0 alone is not expected to reach it | Higher: the crew's state in objects costs about 1 ms by estimate, more than that is a fault |
| Seconds 0 to 20 of the evening's first round: `start_max`, `start_16`, and `jit_ms` (the whole round) | Clearly under those of an evening's first round played with `<RuntimeFixes warmup="false">`. No version before 2.26.0 measured this stretch: a high `start_max` alone says nothing about the warm-up (the first scans are in it) | Not lower than with `warmup="false"`: the compiling ahead does not help here |
| The seconds right after them, the frames of 畫格 … 最慢 (`frame_max`), not `start_max` | On 12-22 (2.23.0) second 21 had frames of 120.9 and 70.7 ms. Shorter now, with little 編譯 in their words. Up to and including 2.25.2 `frame_max` was the self-check's frame where that ran in play | Mostly 編譯: the warm-up came too late (`warm=`). Mostly one named call: that feature's own work, which no compiling ahead shortens |
| `[CWP 量測]` in the log file, every 600 s and before RESULT | The rows of the features add up to 功能; 出價, 配對, 授予 and 錄製 under 工作板：求解 say what a solve costs (2.6 ms on average on 12-23, the budget is 2); most of a slow frame's time is explained by its longest call, 編譯, 垃圾回收 or its number of calls | A slow frame with none of the four: the time is in code without a slot of its own |

## Checking a refactoring

When code only moves around, the compiled program must do the same thing. `inspect.ps1 compare` checks this method by
method:

```powershell
cd tools
# the four builds of the old version (check-all isn't needed for this)
foreach ($t in 'DedicatedServer', 'Barotrauma') { foreach ($r in 'luacs', 'game') { .\build.ps1 -Target $t -RefSet $r } }
Copy-Item work\cwp_*.dll C:\Temp\before\
# … refactor …
foreach ($t in 'DedicatedServer', 'Barotrauma') { foreach ($r in 'luacs', 'game') { .\build.ps1 -Target $t -RefSet $r } }
.\inspect.ps1 compare C:\Temp\before\cwp_luacs_DedicatedServer.dll work\cwp_luacs_DedicatedServer.dll renames.txt
```

Compare the other three builds the same way. `renames.txt` is optional, with one move or rename per line:

```text
Patches::CareThreshold -> Patients::CareThreshold
OldClass -> NewClass
```

- **Nothing to check:** things the compiler numbers by position (lambdas, closures, local functions) are compared by
  content. Private and internal count as the same.
- **A class moved into its `CrewState`** (2.26.0): `inspect.ps1 crews convert` does the whole comparison itself, first undoing
  the move in the compiled code ([the crews tool](../tools/README.md#the-crews-tool-crews-2260)); its last line is `PROVE the same`.
- **`order`:** a class's field initializers come out in a different order. **`moved`:** static initializers moved to
  another class along with their fields. Both are harmless as long as no initializer reads another field, so check
  those classes.
- **Everything else** (`CHANGED`, `GONE`, `NEW`, `SHAPE`) needs an explanation, or it's a mistake.

`inspect.ps1 registry order` lists all hooks, what each module does when a round starts, settings sections and patches in the order they run. Save the
output before and after to see whether anything moved.

## Live tests

### Respiratory arrest and multiple injuries

In 2.27.1 check handoffs with `cwp:ntdispatch`. After Treat ends, the incident, board and deadline should recognize active surgery, closing or a transfer for that same patient. A plan alone, ended work, a different patient or a responder unable to work must still allow an unstaffed alert.
The same test checks a passive incision stun, a different actor, actual attacks, damage, mixed effects and closing. With EA NTCS Patch 2.1.1 installed, compare the injector at hypoxemia 27 and 40, then raise blood pressure to 111. Without that override, the extra treatment row must be absent.
Run `cwp:scenario operate pneumothorax kit` in a fresh NT round. Watch `operate bed` for the patient, holder and bed job. A conscious walker at the station must not stay in Moving for three samples. Verify incision, clamp, retraction, drainage below 1 and closure. A temporary needle alone leaves a residual pneumothorax.

After all other scenarios, run `cwp:ntshock` in the isolated round and allow at least seven seconds for the real charged AED probe. The disposable test subject can be stunned. Verify the manual defibrillator skill requirement, delayed AED effect and retry timing. A pending dose on one patient must leave another patient eligible. Check the emergency fallback for cardiac arrest.

Run `cwp:scenario ntcare collapse crew` in a new sandbox with an oxygen generator room, an assistant and a security officer. The fixture sets the medic’s base skill to 62 and stocks two responders before the injury. Compare the actual Help item and the recipient with the delivery on the next tick. An item carried by the runner must not disappear from the plan when the cabinet is empty. If the first three treatments are waiting or contraindicated and the fourth is unavailable, name the missing fourth. With only the first three do not report missing stock.

Confirm a bag with standard oxygen, mannitol and a powered AutoPulse at setup. After oxygen improves, verify that unnecessary compressions stop and an eligible medic can address the brain injury. Cardiac arrest still needs compressions. Sample once a second for 300 seconds. Require at least the last 30 samples awake with both arrests below 1, oxygen above 50, brain injury below 100 and each of heart, lung, liver and kidney damage below 99. Check the actual item holder against the board runner and handover objective. The counter `lost=mismatches/samples` covers items in transit. With zero samples use the handover log. Use a fresh round for each repeat.

In a separate round or after the five minutes, run `cwp:ntrescue`, `cwp:nttiming`, `cwp:ntresources`, `cwp:ntdispatch` and `cwp:scenario ntcare arrestsuit bagtest`. These exercise stalled transfers and care reports, compression timing, blood supplies, dispatch and actual bag inserts. For a treatment with two separate ranges check kidney damage at 74 and 100. Only the latter is past both ranges. An active dose prevents another.

In a private sandbox with NT and one medic, run `cwp:scenario ntcare collapse` with a stocked boat. Start with a respiratory arrest, serious brain and torso injuries and moderate organ damage. Compare oxygen, arrest, brain and kidney damage at the start, during the drag and after five minutes. A stalled transfer must allow treatment at the scene. A runner accepting a bag, a medicine attempt and a surgery announcement are not evidence of recovery. Check for sustained spontaneous breathing, consciousness and absence of new organ failure. Keep the NT update marker active.

The escort team self-check and the site scenarios share the Dev folder in a test build. Keep their filenames distinct. In the air scenario, take one reading of air left and the route home per crew member before computing the reserve.

The test harness (scenarios, commands, `cwp:selftest`) is in `tools/devtest` and not part of the mod (2.27.0): what players
get has only the self-check (`CSharp/Shared/Dev`). `build.ps1 -DevTest` and `install-to-game.ps1 -DevTest` copy the harness in
beside it, as more parts of the same class. It's inactive unless `LocalMods/CrewWorkPriorities/devtest.flag` exists.
**Delete that file and install again without `-DevTest` before playing.**

The mod calls the harness only through `partial` methods without a body (`CrewWorkPrioritiesPlugin.StartHarness`, and
`BoardInvasive`, `MindsInvasive`, `SettingsInvasive` for the parts of the self-check that change the round); without the harness
the compiler drops those calls. What the harness reads or sets inside a feature is in its `Features.<Area>.cs`. A change to a feature can break it
unseen: the hook builds with it when a file of `tools/devtest` is staged, and at the release. A scenario that breaks and that
nobody needs is deleted, not ported.

### Before you start

- **Close the game.** Both share settings, and nobody should be playing while you test.
- **Back up** `serversettings.xml`, `config_player.xml`, `LuaCsSetupConfig.xml`, `creature_metrics.xml` and `Data/*.xml`
  in the game folder, as well as
  `%LOCALAPPDATA%\Daedalic Entertainment GmbH\Barotrauma\Multiplayer` (the saves). Save the hashes of the saves, so you can
  check afterwards that they didn't change. Restore the settings when you're done.
- **Never load a campaign.** Use sandbox mode (`gamemode 0`). If the server asks about a campaign or a save, don't answer
  `y` or with a number.
- **Note which logs exist** in `ConsoleLogs` and `ServerLogs`, so that you can tell the test's from your own. A test
  produces hundreds of them.

### Running a test

1. Install the mod with the harness: `.\install-to-game.ps1 -DevTest`. To leave your installed copy untouched, copy the
   repository's `CrewWorkPriorities` folder to, for example, `LocalMods/CWPTest`, and the files of `tools/devtest` into its
   `CSharp/Shared/Dev`, pack its texts as an install does (`python tools/texts.py pack <that folder>`), and change the path in `config_player.xml` from
   `LocalMods/CrewWorkPriorities/filelist.xml` to that folder. The flag and command files still go in
   `LocalMods/CrewWorkPriorities`.
2. Create an empty `devtest.flag`.
3. Start the server with a random password on a separate port, and write its output to a file. The tests so far did
   this in Git Bash, which saves the text unchanged, in the Windows code page (950 on Traditional Chinese Windows).
   PowerShell's `>` converts the text and hasn't been tried.

   ```bash
   ./DedicatedServer.exe -name CWPTEST -password <random> -port 27035 -queryport 27036 > server.txt 2> errors.txt
   ```

4. Wait for `[CWP 測試] 開發測試通道已啟用`. The next line should be
   `[CWP] … 已載入：設定 N/M 段、…｜綁定 N/N｜…` (2.27.0; before, `[CWP] 已載入設定 …`), with no orange `[CWP] …` line before it.
   If neither appears, the mod didn't load: look for `Compilation failed`. Only the second: the harness wasn't copied in.
5. Send commands by writing `devtest_cmd.txt`, one per line. Write to a temporary file and then rename it, so the server
   never reads a half-written file. It's read once a second, then deleted. Lines starting with `cwp:` are for the
   harness, the rest are server console commands. For example:

   ```text
   gamemode 0
   botcount 6
   startgame
   cwp:selftest
   cwp:scenario wounded
   ```

6. Results are the `[CWP 測試]` lines. Also look for the features' own lines (`[CWP …]`) and any exceptions.
7. Send `quit`. Restore the settings, compare the saves' hashes, delete the flag, and move the test's logs away. If you
   used a separate folder, remove it from `LocalMods`.

After changing code, restart the server: LuaCs only compiles at start-up. Check that the build works **before** you
restart. If it doesn't, the mod isn't loaded and commands aren't read.

### Commands

| Command | What it does |
| --- | --- |
| `cwp:selftest` | Checks the basics; every check must pass (the last line reads 失敗 0). In a round it also runs the older smoke checks (written in 2.20.7) on the real content, sub and crew |
| `cwp:scenario` | Lists all scenarios with their options. `cwp:scenario <name> [options]` runs one. |
| `cwp:status`, `cwp:ready`, `cwp:storage`, `cwp:perf` | The console commands of the same name |
| `cwp:bots`, `cwp:inv`, `cwp:orders [name]`, `cwp:arms [name]` | What the bots are doing, carrying, ordered to do and armed with |
| `cwp:watch [seconds]` | `cwp:bots` every 10 seconds |
| `cwp:cpu [seconds]` | Server CPU with CWP on and off in turns (three times each). Run it with the crew aboard and nothing else going on. |
| `cwp:site wreck\|beacon\|ruin\|off [name]`, `cwp:sites` | Which sites the next round will have; which ones this round has |
| `cwp:park`, `cwp:doors`, `cwp:look`, `cwp:leaks` | Moves the sub next to a site; details about sites |
| `cwp:physics full\|real` | See below |
| `cwp:quiet`, `cwp:shelves` | Speech for the whole crew; crates on shelves |
| `cwp:fixall` | Walls and devices repaired, fires out, dry rooms drained, air and burns back to normal (between the emergency scenarios) |

The server's own `seed <text>` and `submarine <name>`, sent before `startgame`, make rounds easier to compare. The crew
is still random.

### Which physics?

With no player connected, vanilla treats every player as infinitely far away and switches conscious bots to
**simple physics**. In that mode, dragging someone doesn't work at all, and bots move as simple colliders. That's not
how a crew near a player behaves. The harness therefore forces full physics. `real` (as a scenario option or
`cwp:physics real`) switches back to vanilla's distances. Check the `簡化物理 N 個` line before drawing any
conclusions about moving, dragging or fighting.

### The tangle scenario (2.21.3)

The one test-server run of 2.21.3: the 12-10 fight again. A Team2 boarder (`測試入侵者`, a diving knife, unkillable
unless `mortal`) fights a non-fighter A (an assistant if there is one) hand to hand in a dry room at least 6 m wide with
no fire and no player, while a guard G (a security bot, else any non-medic) with a submachine gun is near. F, G2 and G3
are further bots for the later phases. Each phase lasts 45 s with 5 s between, sampled every 0.1 s.

| Phase | Setup | Passes when |
| --- | --- | --- |
| every phase | – | no round fired while a crewmate is wrapped up with the target (`纏鬥中擊發 0`); a deadlock (tangled, and G armed on the boarder and seeing it but not firing, whatever held it) of at most 15 s |
| 1 stand aside | G 5 m from the boarder | A gets beyond 1.6 m within 8 s, or defends itself within 2 s of a blow by hand with no way out; no swing after stepping aside outside an allowed self-defence; a blow in the first 2 s doesn't send A back in; G fires within 5 s of the lane clearing (clear: nobody tangled, G armed on the boarder and seeing it, no crewmate within 1.6 m of the line of fire to the far wall, the shooter cap not full; timed per clear stretch, not judged when no stretch lasted 5 s) |
| 1b close shooter | G 1.6 m off (the 12-10 geometry) | G at the standoff range − 0.5 m within 6 s when the room allows, else a standoff logged "退不了"; no round |
| 2a / 2b assist (3 bots) | F (crowbar) tangled with the boarder; G gets a stun baton, on F's side (2a) or the far side (2b) | 2a: no assist from the near side; 2b: G holds the baton within 5 s, lands a swing within 10 s and doesn't switch back before 6 s |
| 3 call-back (3 bots) | F tangled, its vitality set to 40 % after 5 s (measured: one strength of internal damage isn't one point of vitality) | F beyond 1.6 m within 8 s of the call-back |
| 4 crowd (5 bots) | G, G2, G3 with submachine guns, A tangled, a second boarder two rooms away | never three shooters at the boarder within 2 s, no two firing bearings more than 150° apart |
| `gear`, before 1 | G's outer garment moved to a far cabinet, a body armour in a cabinet 1–2 rooms away, an idle boarder in the dry room farthest from both G and the armour by the hull chart (the real boarding trigger and contact clock, which assumes a known boarder walks: 2–3 rooms away was "來不及" in the first run on the Nautilus, contact 4–7 s; if even the farthest room leaves the trip less than its margin plus 10 s, or the crew doesn't know of the boarder within 10 s, the test clock of 60 s stands in, logged "測試鐘") | G fetches and wears the armour within 40 s with nothing else of its inventory lost; a helmet next to the intruder is refused by the real clock (too late, or the route) |
| `gear`, after 4 | the boarders gone, the quiet shortened to 10 s; then G armoured again and a diving suit put on over it | the change back within 30 s (armour in a cabinet, the slot as before, nothing on the floor); the displaced armour recorded within 2 s and taken home once the suit is off |

Every phase starts with the bots' wounds healed. A phase without the bots it needs says `略過`. A phase is `無效`, not failed, when simple physics was on, the boarder hit
nobody within 10 s, G had no combat on the boarder within 5 s, the boarder died without `mortal`, or G or the boarder's target is dead. `off` turns every
`<CombatFixes>` switch off for its run (put back after it): only the first rule counts, the rest is logged as
`（對照，不計）`, the 2.21.2 baseline. The last line is
`情境 tangle 結果（新規則｜對照）：纏鬥 a 秒、停火 b 秒、僵持 c 秒、G 開 n 槍、纏鬥中擊發 0、…｜通過 N、失敗 M`.

The run, after steps 1–4 of [Running a test](#running-a-test) (flag, settings and saves backed up, server started).
Send each block only after the previous one has finished:

```text
gamemode 0
botcount 6
startgame
cwp:selftest
```

```text
cwp:scenario tangle gear
```

About 8 minutes; wait for `情境 tangle 結果（新規則）`.

```text
cwp:scenario tangle off
```

About 5 minutes; wait for `情境 tangle 結果（對照）`, then send `quit` and restore everything. Check the first line of
each run (`情境 tangle…：G=…、A=…、F=…｜…簡化物理 0 個`) before reading the verdicts, and keep the run's `[CWP 協同]`,
`[CWP 戰備]` and `[CWP 稽核]` lines with the result.

`off` picks its cast from the bots inside and on their feet when it starts (wounds are healed at each phase's start, not
before the cast): if its first line has G as someone other than the guard and F as "沒有", the guard is outside or down,
the control runs only phases 1 and 1b, and it isn't comparable with the new rules' run.

#### The first run (game 1.15.38.1)

K-01 Nautilus, 6 bots, no player, full physics, before the fixes in the last column.

| Item | Result | What was done after |
| --- | --- | --- |
| `cwp:selftest` | 1133 passed, 10 failed | The stretcher upstairs was a bug (`dragpath`); the rest were wrong medical lists and checks |
| live check | 128 passed, 13 failed | Flank posts (`flank`) and the assist's blocked swing (`meleeassist`) were bugs; the rest were wrong checks |
| tangle gear, phase 1 | No round into the tangle; A shot back 0.2 s after a blow; G held 16.3 s and fired 17.5 s after the lane cleared (failed) | How a clear lane and a deadlock are measured changed; the hold itself didn't: needs the next run |
| 1b, 2b, 3, 4 | `無效` (A and F stayed down, so the boarder hit nobody within 10 s); phase 3 set F to −22 % | Wounds healed before each phase; phase 3 measures first |
| 2a | passed | – |
| `gear` | No armour: the boarder was 2–3 rooms away, contact 4–7 s, and the planner refused as too late (right); change back skipped | The boarder goes to the farthest dry room |
| tangle off | Two bots left (the guard outside), only 1 and 1b; tangled 58 s, held 12 s, deadlock 8 s, G 8 rounds | See the paragraph above |
| new rules, total | 7 passed, 3 failed, 4 invalid; tangled 92 s, held 67 s, deadlock 16 s, G 96 rounds, 0 into a tangle | – |

Not run again after the fixes.

### Reading the results

These mistakes have led to wrong conclusions before:

- **Always compare.** Run the `off` control in the **same round**. Levels, crews and rooms differ a lot. To compare
  two versions, use the same seed, submarine and sites, and repeat the runs. One run each proves nothing.
  *Example:* the same fight in the same place killed 4, 3, 3 and 4 of 4 monsters with 2.14.0. The ones missing had
  swum away. Putting out a fire took 5 to 56 seconds, depending on the room.
- **Wait until a scenario has finished.** Some make bots invulnerable until the end. A `wounded` started during `fire`
  didn't injure anyone.
- **Beds (`bed`):** every variant counts "bad drags" (seconds a managed bot held the patient, the patient moved, and nothing
  in the holder's chain was about them) and must have none. The patient is kept down by paralysis and Neurotrauma's
  unconsciousness, put back every second (not in `awake` and `ntdown`): in run 132 a first-aider's paralysis cure woke
  the `shock` patient, who walked off. A run where the patient was up before anything moved them (looked at each second
  before they are put down again) is invalid, not failed. `ntdown` is marked invalid, not passed, when the patient's
  vitality is below 75 at the start (then vanilla keeps the rescue alive anyway). `breath far`, `cardiac`, `dying` and
  `wetroute` pass when nobody is moved and the log gives the reason (「太遠」, 「床幫不上」, 「撐不到」, 「路上不安全」; for
  `wetroute` the bed room's 「病床在…進水」 is right too, but then the route wasn't tested and the log says so);
  `breath far` and `cardiac` also need the medic treating in place: CPR, or 5 s by the patient with its rescue on them
  (with Neurotrauma the ambu bag keeps the oxygen up, so vanilla never chooses CPR). `wetroute` floods a room on the way
  that isn't one with the start's room (in run 132 the water ran into the start room), shuts that room's doors and
  hatches and keeps the start's and the bed's rooms dry every second (in run 133 the water ran through the open hatch
  into the medbay), and fails only when the patient is moved into a wet room; water in the start room is only logged.
  It is invalid when no such room lies between the start and the bed. Being at the bed counts only in its room: in run
  133 `down` and `shock` patients lying in the room above, inside the circle through the floor, counted as covered and
  waited 20 s; that no longer counts. Bed runs switch `<Surgery operate>` off for their length (operating has its own
  scenarios). Drags log how they keep hold: `一抓就被放開` (a grab vanilla undid at once, at most 12; only a grip that held
  0.5 s counts as a lost grip), `卡在艙口` (the patient hung in the hatch above: let go of and taken again from above; the
  third time ends the transfer) and `在梯子上等` (the carrier waits on the ladder for a patient who trails behind). `shock` keeps the shock and the painkiller until arrival (they used to fall below the row within 10 s).
  The event variants (`fire`, `order`, `firecall`, `parkedfire`) fail, not pass, when their event never happened (no
  transfer reached halfway, or nobody was parked). A transfer may wait while the medic gives what it carries in place
  ("先就地處置", surgery needs, at most 20 s from when it reached the patient; a respiratory arrest with the oxygen below
  50 and a bag valve mask carried, at most 8 s): its 15 s and the arrival limit count from then. `down farmedic` puts the medic in the farthest room: the timeout counts the drag from the first grip, so no
  "逾時" or "太久" failure is allowed. `parkedfire` sets the bed's room on fire 5 s after the patient was parked: the job
  ends within 3 s, the patient is out of the fire (or it is out) within 60 s, and the guard lets go of nobody. Run each
  variant three times with its `off` in the same round; lying down is logged, not judged. The last line of a run is
  `情境 bed … 結果：…｜通過 N、失敗 M` (an invalid run: `通過 0、失敗 0`), so a runner can wait for it. Every downed patient a
  medic is with gets a `[CWP 病床] … 不送病床：…` line, so a transfer that doesn't start is explained in the log.
- **Operating (`operate`, 2.19.1):** the patient is down by the bed with one condition (`ribs`, `artery`, `pneumothorax`,
  `foreignbody`; 2.20.0: `cavity`, see below), the medic beside them at medical 60 with the tools, two sutures, the implant or drain and painkillers.
  Every run checks, from the afflictions sampled each second: the patient is alive, no limb is left open at the end, and
  no incision appeared while the patient had neither analgesia ≥ 1 nor unconsciousness ≥ 0.1, no retraction or drilling
  without safe surgery or unconsciousness. The default, `nopain` and `kit` also need a cut and the condition gone;
  `nopain` also a painkiller that worked before the cut and an opiate overdose of at most 30. `nobed`, `lowskill` and
  `off` pass when nobody is cut, and the first two when the logged reason says why ("病床", "醫療"). `interrupt` gives an
  order as soon as the limb is retracted to 99, looked at 20 times a second (the suture follows within a quarter of a
  second, so in run 132 a look once a second missed it and the operation was over before any order came): everything
  must be closed within 20 s of it. What the surgeon fetches and its walk to the patient are logged (`[CWP 手術] … 去拿`),
  and either gives up with a reason after 45 s. The harness zeroes any surgical
  state left at the end so the round stays usable, but the run has failed by then. The pure parts (planner, gates, step
  machine) are in `cwp:selftest` and need no live run.
- **Check that the test can fail.** If the goal is already met when it starts, the result means nothing.
- **Check the bot.** Is it alive and wearing a suit, and does the order really apply to it? Invulnerable bots are also
  immune to pressure, and then don't look for a suit.
- **When something makes no sense,** check whether the game runs that code at all before adding a workaround (see
  simple physics).
- **Fast events** are missed when you check only ten times a second. Count the log lines instead.
- **Monsters** don't do much on an empty server, and turrets only fire when one comes close. `boss` and `battle` show
  who mans which turret; for real fights, use `fight`.
- **Miners and turret cover** (`minecover`, 2.18.2): a crawler that doesn't move is put next to the minerals outside an
  exit, then a bot gets the mining order. `cover` picks a spot a turret can aim at and passes when the miner goes out
  within 120 s without a single wait and someone sits down at that turret; `nocover` counts every turret as unusable and
  passes when the miner stays aboard and says on the radio what it waits for and how far away it is; `insist` is
  `nocover` with the same order given again after 40 s, and passes when the new order insists and the miner goes out
  within 120 s. The weak rule is off during the run (the miner might carry a weapon). The last line reads
  `情境 minecover 結果：…｜通過 N、失敗 0`. `cover` depends on the sub: if no turret can aim at the spots tried, it says so
  and stops.
- **Loose items outside sink.** Scenarios hold them in place.
- **Pressure is only in full rooms.** Live run 128's logs showed which suit a bot went for, not why it dropped one or how
  full and pressurised the rooms were. The emergency scenarios now add, for each bot without a suit, its room's water and
  pressure, its pressure timer and the suit run's plan, and list every room with pressure (`水壓：房間 壓力/水%`).
  `meltdown` fails on more than a second in a room at pressure 80 or more, and with `smallfire` also on going back into
  the flames, the fire escape cutting into the blast escape more than once (one turn back from a crossing, then waiting,
  is the design), or the safety net. Who was "in the blast" counts only bots with no wall or shut door between them and
  the reactor just before it blew (vanilla's cover: a wall lets a hundredth through), so a bot waiting behind the reactor
  room's floor is not a failure. `suitrun` (with `near`, `trap`, `stay`, `order`: under a player's order to fix leaks; it locks the other suits away with their
  cabinets, put back at its end, by `cwp:fixall` and on a new round) and `blasttrap` (with `weak`: passes only when the
  bot left early because it was trapped, before the reactor was found past saving; a start only after that is reported
  as inconclusive) test the suit run and the way out past a burning reactor room on their own; compare each with its
  `off` run.
- **The scenario must not cause what it measures.** Live run 128: the selfcare scenario's own holes blasted its bot
  (vanilla's wall-damage burst) to 37 %, and 14 emergency logs show the flooded, unpiloted sub sinking onto the seabed
  (+17 to +45 breaches, injuries, the safety net). The emergency scenarios (`meltdown`, `breachorder`, `selfcare`,
  `blasttrap`, `suitrun`, `burn`) now lock the sub's vertical movement; `sink` keeps vanilla's sinking (one `breachorder sink`
  in a suite tests the crush clock). The meter logs any impact (`船撞到海底`) and counts `撞到海底 N 次`. The safety net
  steps in once per incident (not every half second), logs the burns, damage and bleeding it heals, and moves the bot
  only when its room isn't safe, to the nearest roomy safe room's waypoint (`安全網把 … 放到船外` if that still fails).
- **selfcare**: run `selfcare suit` and `selfcare suit off` (likewise `duty`) back to back in the same round; run 128's
  on and off picked different bots and rooms. Its holes don't blast; under 50 % or urgent the run is marked
  `結果不準`. `suit` logs at +1 s the room's own-breach and pool clocks and the crew-wide alarm, and passes only when the
  bot starts for a suit within 3 s of the holes and within 1 s of its own-room trigger (learning of a quiet hole takes up
  to 1 s and the flood check runs once a second; trigger `自己房間` or `全船警報`), treats itself at most 1 s before
  suiting, and is suited within 45 s. `duty` takes the best electrician, counts only a duty that really ranks above its
  own care (`排得上`), and fails when any bot holds a device job it doesn't act on for over 5 s. The `off` run is
  expected to fail on the time spent treating itself.
- **escape** is measured every frame now: the flames start 40 px wide with their near edges 100 px from the bot (run
  128's started 10 px wide, 5 px off, then jumped), the bot is held at its spot as at a station until it is reached or
  taken out, and it must start out within one re-rank on the next frame of being reached (≤ 0.08 s; at vanilla's
  growth strictly before), see a new flame by the next frame, and set off within 0.3 s of deciding. The result line
  names what decided it (`預測`, `原版找安全處往火裡帶`, `已在範圍內`…). Movement is measured from the room, not in world
  X, so a drifting sub doesn't count as walking. Not comparable with run 128's numbers.
- **breachorder**: a power job the dispatch only holds (its hold or margin) is not counted as touching the reactor
  first (`調度保留反應爐 N 秒` shows it apart). `tail` opens one more hole within reach as damage control is about to end
  and checks that sealing it stays ahead of routine repairs and is done within 60 s. `high` is its own set of runs
  (2.20.1, below); what this and the run-135 notes say about `high` is the 2.20.0 test it replaces.
- **breachorder high** (2.20.1, the weld reach; from a session where three small holes in the K-01's reactor room
  ceiling, 222 px from the aim point against vanilla's 186, were stood under 34 times and never sealed). A hole high in
  the tallest dry room and two ordinary ones elsewhere, all reported to the crew at +2 s. `beam` (the default): the hole
  is above vanilla's reach from the floor and within the beam's; passes when it is sealed within 60 s, the bot welded
  under the longer reach (`照光束距離焊`), no verdict was given and no foam grenade was used (`crisis` forces a crisis
  and hands out a grenade first, to prove that). The other variants count the beam as no longer than vanilla's for the
  run (`WeldReach.TestBeamCap`), so the same ceiling stands in for one really out of reach. `water`: the room's water
  is held at 60 px and raised at +25 s to what a swimmer needs (outside and foam are off): a verdict within 25 s, no
  more than 20 s under the hole before the water, released within 5 s of the water, sealed within 60 s of it. `foam`
  (a small hole, a crisis forced through `DamageControl.TestCrisisUntil`, one grenade in a bot's pocket): the verdict
  is foam, exactly one grenade is used, sealed within 120 s. `outside` (a small hole, no crisis): the verdict is
  outside and someone was out there as the welder, sealed within 270 s, everyone aboard at the end. `none` (outside and
  foam off): judged within 10 s of the first bot getting there, once, and no more than 20 s under the hole in the whole
  run (it stays open; that isn't judged). Every run also checks: nobody at one gap for 20 s without progress, the other
  holes sealed, nobody down and nobody's oxygen at 0. `off` switches the weld reach off for the run and is expected to
  fail (compare in the same round, after `cwp:fixall`). The last line reads `情境 breachorder high … 結果：…｜通過 N、
  失敗 M`; a run that can't be set up (no dry room high enough, no welding tool) ends `結果：略過 … 通過 0、失敗 0`.
  The holes are small in `foam`, `outside` and `none` (`open=0.15`, an opening of 0.03, like the session's) so the room
  doesn't flood meanwhile. Run live on the K-01 (runs 138-140): `beam`, `water`, `outside` and `none` pass; `foam` can't
  be set up there (no dry room high enough: `略過`). The pure parts (the reach, the wall's depth, the water needed, the
  way chosen, the route round a hull with a tower, the foam's drop spot) are in `WeldChecks`. `outside` swims a route
  searched round the real hull (`[CWP 船外焊補] … 繞船殼游過去：N 段`); a spot walled in outside ends the trip with
  `找不到游到破洞外側的路` and the run fails.
- **burn**: the fire is kept at least (40 + grow × t) / flames px wide each whoever sprays it, so the "can't win" verdict
  is the expected end and the checks are about containing it: the verdict only after the whole team sprayed (up to two
  hands added; with fewer spraying, after 10 s) or when a boundary door was about to be in the flames' reach (`門`), at
  most one flip (`order`: two; run 128 had eleven), the compartment empty of managed bots within 10 s of it, its boundary
  doors shut within 20 s, and no extinguisher stowed while it burns. The doors are the compartment's boundary (rooms
  joined without a door count, duct blocks don't), not the room's own gaps (the reactor room's only one was a closed duct
  block). A door whose every button was already in the flames' reach at the verdict (within 1.5 s) is logged `關不了` and
  its check reported `略過` (run 128's `grow=30 solo`: the reach came through the door 2 s after the verdict); a door lost
  later fails the check with `開關在判定後 N 秒才進火焰範圍`. The verdict is taken as it is given, and the room's old
  verdict is forgotten at the start, so runs on the same room in one round don't read each other's. `link` sets the fire in a room joined to a dry
  room without a door (K-01: the oxygen generator room and the ladder room by door #501) and holds a bot there until the
  verdict; it has to leave within 10 s. K-01's reactor has MeltdownDelay 30 and FireDelay 10: plain `burn reactor` keeps
  that (it can't be saved, so the check is nobody in the blast), `touch` and `run` raise the meltdown delay to 120 s and
  put it back once the reactor is in range, cutting vanilla's meltdown timer (it only runs down 1 a second) to at most
  half the old delay, or the next overheat would melt it down at once. `touch` passes when the hand touched the controls and the automatic control
  brought the reactor back into range within 60 s, without a meltdown; `run` puts its flames at the far end of the
  reactor's room or a room linked to it on its floor, far enough from its sides (on K-01 the ladder room right of it), or
  prints `略過`. Every refusal ends with a `情境 burn 結果：略過` line, and the 2 s status ticks are back.
- **reach patient** needs a medical doctor in the round (an acting medic doesn't count: `略過`, not a failure). The patient
  lies out of the flames' reach in the room next door and its burns are held where the scenario put them (Neurotrauma's
  after-burn killed run 128's patient, placed inside the reach); the fire team is one bot so the doctor isn't sent to the
  fire (if it is: `略過`). `病人在火焰範圍外、一直活著` makes the run valid.
- **operate pneumothorax awake** (2.20.3; passes on run 151): the patient is conscious, in a room 8 m or more from the
  bed, with a pneumothorax of 20 and no painkiller; the medic is at the bed with the instruments and a drainage tube. To
  pass: the patient gets to the bed by itself, the medic gives a painkiller first (overdose 30 at most) and only then
  cuts, the pneumothorax is gone, every incision is closed, the patient lives. Watched for 240 s.
- **escortdown** (2.20.2; passes on runs 146, 147 and 151) needs three bots that aren't medics and a locker suit with a tank.
  One bot stands in for the one escorted (its AI off, in a suit, mortal) in open water about 29 m from the sub; a guard
  with a submachine gun is put 1.4 m beside it; at +8 s four crawlers that can't die or move appear within 4 m, one of
  them straight behind the charge as the guard sees it; at +15 s the charge goes down (paralysis). To pass: the guard fired
  and the charge took no round while up, no friendly hit at all, the drag starts within 10 s, a reinforcement is sent
  within 10 s, the charge is inside and alive within 120 s, and the medic never holds a turret post. `off` switches the
  shot gate, the evacuation and the reinforcements off (the control: passes when nobody is sent and no drag starts within 10 s; on run 147 it started after 52 s, with the rounds gone).
  Two traps of the test itself: a bot with its AI off is no bot for the server and gets switched off with no player near
  (it can't be hit or grabbed), so the scenario switches it back on every second; and the guard needs its order before
  its suit, or it puts the suit back in the locker. The last line is `情境 escortdown 結果：…｜通過 N、失敗 M`.
- **radiation** (2.20.1, Neurotrauma; passes on run 140) needs a medical doctor, three other bots and a cabinet away from
  the bed. A fuel rod is put into the cabinet and taken for a source (the harness adds the radiation itself: +2 a second
  within 1.5 m, so no modded item is needed), one bot is put next to it, two get radiation sickness 80 and 60 (one, at 80,
  in a crew of four), the last is sent to the cabinet with the harness's go-to at the priority of ordinary work (40). Every variant passes when: the source is found within 15 s (someone's
  radiation rose within its reach), the bot beside it is out of its reach within 5 s of that (at most 5 s inside
  afterwards), the bot sent to the cabinet spends at most 2 s in its reach, the medic said at least one diagnosis and one
  crew report, and the two patients spend at most 3 s steering, at a turret or welding while off duty. Default (three
  antirad on the medic): both are below 25 by the end and at least one antirad is left. `nomeds` (every item that treats
  radiation sickness is removed from the round): the report named a missing item, the medic stood by and moved less than
  8 m in the last 30 s, and a patient went to light duty. `off` switches the report and the aboard hazards off: the control, which passes when nothing is found,
  diagnosed or reported. The last line is `情境 radiation … 結果：…｜通過 N、失敗 M`. The pure rules are in `cwp:selftest`.
- **ntcare** (2.20.0, Neurotrauma) needs a medical doctor and a bot that isn't one; it clears both bots' afflictions and
  puts the antibiotics or thiamine on the doctor. `infection` (abdominal infection 10) and `sepsis` (20) pass when the
  doctor is at the patient within 60 s, the patient becomes a casualty and is never sent back while unfit, does no turret,
  helm, leak or repair work for more than 3 s, at least one dose is given and none while the last one still works
  (`afantibiotics` above 1 when the count drops), and the condition is lower at the end; `organs` (heart and lungs 92,
  liver and kidneys 100) adds that the left-over report says "移植"; `arrestsuit` (a suit worn, respiratory arrest held by
  hypoxemia 75) only needs the doctor within 30 s and logs how long vanilla's "find safety" ran. Run each with its `off`
  (the vital signs switched off), which is expected to fail. Doses are counted from the doctor's inventory, so another bot
  dosing the patient from its own pocket isn't seen.
- **scanner** (2.20.0) removes the doctor's scanners first. `helmet` forces "a helmet is needed" and puts a scanner (with a
  battery when it takes one) and `ballistichelmet1` next to the doctor; `nohelmet` only the scanner; `empty` puts a
  battery scanner with an empty cell slot in the doctor's bag and a charged cell 4 m away. Each passes when the doctor
  ends with a charged scanner that isn't in its hands (and `helmet`: a helmet on its head; `empty`: the scanner didn't
  count as one at the start). The `[CWP 協作]` lines show whether a crewmate brought the cell (the wait is 90 s, the run 150).
- **breachorder ballast threat / crowd** (2.20.0, the seal guard; from a session where seven bots were sent into a ballast
  tank with a monster in it). `ballast threat`: 3 holes (`holes=N`) into the biggest ballast tank and a hostile
  (`species=crawler`) in its middle that doesn't move (its AI is off, it is kept in the room). Each second the run counts
  the managed bots on their way to weld there and those in the room, against a yardstick worked out from the seal guard's
  own rules on what is true at that moment (with the hostile known: 0 welders, or the room's cap when its clock is under
  `force`; afterwards the cap, 1 for a ballast tank), the same with the guard on or off. It passes when the welders never
  exceed the yardstick for more than 2 s running, no unarmed bot is on its way to weld there (from 3 s after the hostile
  became known) or in the room (from 10 s after), the injury log counts no friendly hit during the run, the guard held the
  room back at least once, and every hole is sealed at the end. The breaches (2 s after they open) and the hostile are
  reported to the crew the way vanilla's report buttons do, so the run doesn't depend on who happens to look into the
  tank; with `unseen` the hostile isn't reported and whoever goes in has to find it (the result says `不確定` when nobody
  does). If it is still alive after 90 s the test removes it, so "sealed afterwards" is
  tested even when nobody aboard is armed (the result says who cleared it). `outside` puts the hostile 2 m outside the
  first hole, where nothing can kill it, and removes it after 60 s: at most one armed welder goes meanwhile, and cover
  must have been asked for (`[CWP 射界] … 請砲手掩護`). `crowd`: 6 small holes (`open=0.3` of the wall's health, 12 % open:
  bigger ones put the room's clock under `force` at once) low in the biggest dry room; passes when
  the welders stay within the room's cap (2 or 3; a welder per breach up to 5 while its clock is under `force`: the
  result gives the range of the yardstick, so check that the plain cap was really exercised) and everything is sealed;
  compare the time with `off`. `off` switches the seal guard off for the run and is expected to fail. The room has to be
  recognised as a ballast tank (`cwp:selftest` lists them; a tank whose pump was never seen running isn't one yet). Not
  comparable with the older `breachorder ballast` (2 holes, no hostile), which only checks the crisis level. The last
  line reads `情境 breachorder … 結果：…｜通過 N、失敗 M`.
- **operate cavity** (2.20.0): the `operate` setup with an abdominal infection of 40; the medic carries the tools, the
  antiseptic sprayer and one bag of saline. Besides the usual checks (alive, nothing left open, no cut without a
  painkiller, the infection below 1) the wash must have appeared (`caviclean`) and at least one bag of saline must be
  gone. Each second's line shows the wash and the saline count; the suture must come only after the infection is gone.
- **Treatment declarations** (2.27.0). In `cwp:scenario medrules`, a restriction for one wound must still block its
  item until another wound qualifies for the item's declared use. Check both wound orders, the contribution of a
  matching wound on another limb and a CWP restriction on the same use. Compare the selection patch in `cwp_perf`
  with the same patients, supplies and patch clock.
- **Neurotrauma coverage** (2.20.5; `NtCoverageChecks` in `cwp:selftest`, no scenario of its own): the pure rules (an
  item too worn to work, two entries of one item being different cases, what is worth the trip to the bed, the vital
  signs for blood loss, a cut artery, internal bleeding and traumatic shock) run with or without Neurotrauma; with it,
  medical.xml's rows and operations are checked for the thresholds this version set (needle 15 and 5, blood 40, internal
  bleeding 12, stroke 6, burns above 50, and so on). Nothing of it ran in the game. `medrules` now expects the needle for
  a pneumothorax only from an asker with medical 20 (the row is strict since 2.20.5), and the self-test's plan for an
  internal bleeding of 20 is "operate" (the threshold went from 40 to 12).
- **Home's machine upkeep** (2.20.5's own outpost life support, folded into `Refuel` in 2.20.6; `RefuelChecks` in
  `cwp:selftest`, 45 checks; no scenario of its own): the pure rules of `Refuel` (which machines by `<Refuel station
  sub>`, what may go into a machine's fuel slot, when it is due, when it is life-critical, the order: the ethanol never
  ahead of the air, which spare from which place through `HomeScope.MayDraw` and the reserves, which bot by
  `HomeScope.BotScore` and who can get there, too few spares before leaving, the air warning's re-arm) and
  `BuddyAid`'s air rescue (airless, breathable, drag or mask or tell), with or without the DLC. Nothing of it ran in the
  game: the test server has no Home & Harbor campaign. Look for `[CWP 哨站]` (station machines), `[CWP 換燃料]` (the
  sub's, only when its air is at stake by default), and
  the station lines of the readiness list.
- **watch [off]** (2.20.5, needs Neurotrauma; `WatchChecks` in `cwp:selftest`, 30 checks, 26 without Neurotrauma): a bot
  that isn't a medic gets lacerations 12 on both arms. For 40 s nobody may take it as a rescue target (itself included)
  and both cuts must be watched; then the left arm goes to 30 (over the limit of 25) and someone has to take it within
  15 s. `off` switches watching off (the control: its first check is expected to fail). Under 50 % vitality or urgent the
  run is marked not valid. **Every other scenario switches watching off** for the session (`Watch.Settings.Enabled`, as with
  the ward round): they check immediate treatment (`medrules` asks on fresh afflictions, `selfcare` counts on light cuts
  being treated, `ntcare`, `radiation`, `operate`, `bed`, `bloodbank`, `passenger`). Not run in the game yet. The last
  line reads `情境 watch … 結果：…｜通過 N、失敗 M`.
- **Treatments that do nothing, other mods' items** (2.20.5; `EfficacyChecks` in `cwp:selftest`, 25 checks, 23 without
  Neurotrauma; no scenario of its own): the verdict on one application (a bandage on bleeding 30, a painkiller judged by
  its state, an antibiotic that only slows an infection, another mod's item that Neurotrauma works back within 2 s, the
  cases that can't be judged), the settle time, the count of two failures at two different times, the overlap that keeps
  two items from being judged, the rank of another mod's item, the kinds of origin; with Neurotrauma also that none of
  its coded items is foreign. **Every scenario switches learning off** (`<Medical learn>`): afflictions set by hand
  would teach that the treatments didn't help. Nothing of it ran in the game: look for `[CWP 醫療] … 沒有降`,
  `… 沒有效果` and the `[CWP 相容] 其他模組的醫療物品` line at round start.
- **Other mods' medical items that declare nothing** (2.20.5; `DerivationChecks` in `cwp:selftest`, 19 checks; no
  scenario of its own): the verdict of `Derivation.Derive` on made-up items written as real ones are (vanilla's bandage
  and antibiotic glue must come back as their own declarations, an opiate dart, a stimulant, a snack on the user, a husk
  symbiosis syringe, a painkiller that is mostly a buff, holy water, a weapon, an item that has to be loaded, effects
  under conditions the code can't tell), the harm boundary, the cap of 100 and the conditionals; in a round also that
  every item used this way is of the derived kind and none is in the kit. Nothing of it ran in the game: look for the
  `[CWP 相容] 自動判讀其他模組的醫療物品` line at round start and run `cwp_meditems` (all items go to `meditems.txt`).
- **The ban list** (2.20.5; `BanChecks` in `cwp:selftest`, 17 checks, 3 more while a `<Ban>` row is in force; no scenario
  of its own): how a `<Ban>` row is read, what it forbids for whom (the bots always, the stores and the containers as the
  row and `<Bans stores loot>` say), that a row whose item doesn't exist is ignored, two rows for one item, a treatment
  list losing banned items, and the medic's salvage taking a banned medicine while every other rule holds; in a round
  also that no banned item is in the medical knowledge, the kit or a count aboard. The list ships empty, so to see more
  add a row in a copy (e.g. `<Pack mod="Vanilla"><Ban item="antibleeding1" /></Pack>`). Nothing of it ran in the game:
  look for `[CWP 禁用]` at round start, after a round ends at an outpost (a store taking items off its shelves), and in
  `cwp_medical`.
- **Other mods' broken definitions** (2.20.5; `ContentFixChecks` in `cwp:selftest`, 25 checks; no scenario of its own):
  the move rule between `afflictiontypes` and `afflictionidentifiers` on made-up sets (wrong way round both ways, valid
  in both, neither, empty, duplicates, case), the rewrite through vanilla's setters on a real `DamageModifier` (a right
  one is left as it was), the skill alias rule and its parser, and which extinguisher definitions lack vanilla's effect
  on people. The pure rules were also run once outside the game against the built DLL (21 of 21, plus the two real
  extinguisher definitions: vanilla's has the effect, Enhanced Immersion's lacks it). Not run in the game: look for the
  `[CWP 相容]` lines after loading, the last part of `cwp_compat`, and the tooltip of Abyss waifu++'s Combat Engineer.
- **The home scope** (2.20.6; `HomeScopeChecks` in `cwp:selftest`, 27 checks; no scenario of its own): when our own
  station counts (the general tier only while joined to the sub, the life tier also with crew inside and for `linger` s
  after the last one left: 9 s still, 11 s not; never an NPC outpost of another team, never a shuttle of our team), the
  two tiers on plain values and `<Home enabled="false">` (the general tier is then the sub only, the life tier stays),
  which place a sub is (sub, station, away, none), the order between places (life-critical 0 anywhere, the sub's
  ordinary work 1, the station's 2), the station's cap and the sub watch (`stationhands`, `subwatch`, the watch only asked
  of a bot leaving the sub, the recall), when the sub needs every hand, what may raise a crisis where (a station
  room never raises the sub's), the item origin rule, and the turret fix (a hostile inside our docked station is no turret
  target). All pure, with or without the DLC. Nothing of it ran in the game: docked at your own station look for
  `[CWP 哨站] 和自家哨站 … 接上了` and the `家園範圍：` line of `cwp_status`.
- **The ownership boundary** (2.20.6; `OwnershipChecks` in `cwp:selftest`, 19 checks; no scenario of its own): what may
  be stored where by its origin (a station cabinet's item never into a sub locker, a sub tank carried in the station never
  onto a station shelf, a sub item dropped on the station floor stays the sub's when picked up, a station floor item is
  recorded as the station's, a spent sub tank never onto a station refiller, things from away into either place, a
  container away is no business of home), taking across places (normal never; critical only when the consumer has
  nothing usable and above the reserve: 31 of 3 yes, 3 of 3 no; rescue even at the reserve), the record when someone takes a thing (hand to pocket doesn't relabel, a tank in a
  carried mask takes the mask's record, nothing recorded and carried is the sub's, from someone's hands the sub's, just
  spawned nothing), salvage (never the station's), the guard (refuses a bot whatever `<Storage>` says, never a player), and
  Home & Harbor's machines by type name. All pure, with or without the DLC; the pure rules also ran once outside the game
  against the built DLL (37 of 37). The lints R5-R7 in `lint_cwp.py` keep every chooser asking the boundary. Nothing of
  it ran in the game: docked at your own station look for `[CWP 收納]` lines whose source and target places differ (there
  should be none), `帶回原處`, and the `物歸原處：` line of `cwp_status`.
- **Knowing and air at home** (2.20.6; `KnowingChecks` in `cwp:selftest`, 14 checks; no scenario of its own): when a
  room's air fails for the people in it or next door (45 % under 50 with people in or next to it yes, nobody around no,
  55 % and exactly 50 % no), the one hostility rule at home (`HostileHere`: the sub's rooms as vanilla says; in our
  station a pet, penned stock or a creature it keeps that bit nobody is no intruder, a pen creature that bit someone in
  the last 30 s, a vent pest and a hostile human are; a human kept in a pen isn't), where intruders go (the sub's board
  the sub; the station's only while it is home, else they are the station's own; away nobody's), who speaks a warning
  about a place (a bot at home there or in a place joined to it first; once undocked not one on the sub; never one in a
  place that isn't home), and that station patients are under the crew's medical rules. All pure, with or without the DLC;
  they also ran once outside the game against the built DLL (23 of 23). The lint R8 in `lint_cwp.py` keeps every
  hostility check going through `HomeScope.HostileHere`. Nothing of it ran in the game: docked at your own station look
  for station rooms in the awareness lines (`哨站…`), `[站]` rows in the incident trace, `居民 X 看到… → 告訴 Y`, no
  boarding alert or `進入戰鬥` from pets or pen creatures, and the `家裡的空氣：` line of `cwp_status`.
- **Damage control at home and the departure recall** (2.20.6; `HomeDamageChecks` in `cwp:selftest`, 22 checks; no
  scenario of its own): the station gate (`HomeScope.StationGate`: ordinary station work waits while the sub has open work
  of the same kind, the sub needs hands, a recall is on, the cap is reached or the sub watch would be broken; life-critical
  work always, but during a recall only for a bot already in the station), who goes first for a job at home
  (`HomeScope.BotScore`: carrying what is needed or standing on the sub first, the same place 30 m closer, a caregiver
  last), a station room's trouble (more than half under water, a breach with water behind it, a fire; never its air) and
  the station's level (rooms with people → life-critical, only empty ones → ordinary), that a station room never feeds
  the sub's crisis, what a bot puts down before walking aboard (`MustLeaveBehind`: the station's things, a worn station
  suit too unless it still needs it on), the departure machine's event (2.22.10 `Departure.NextEvent`: helm 7 s no, 9 s
  yes; not in the round's first 5 minutes, nor within 60 s of the last departure, nor undocked, nor before the helm is
  taken again after one ended; the check with anyone of the crew outside → Stepped (recall), else Checked; once all were aboard (Ready), only a bot the recall can send steps it again; Recalling held at 14 s
  without a player at the helm, released at 15 s, everyone back → AllAboard; Missing waits while a player holds the helm;
  undocked → Undocked), and who hears which news across the two places (`SubAlert.Heard`).
  All pure, with or without the DLC; they also ran once outside the game against the built DLL (46 of 46). Nothing of it
  ran in the game: docked at your own station, start a fire or a leak in the station with and without people there and
  watch `[CWP 損管] 哨站：…`, `[CWP 哨站] X 先不做哨站的…` and who goes; after the round's first 5 minutes, with a bot
  in the station, sit at the sub's helm for `<Home recalldwell>` s (8 by default, counted from the docking) and watch
  `[CWP 出港] 召回（…）`, the bots putting down station things and walking aboard, and `[CWP 出港] 召回結束：…` 15 s
  after leaving the helm; check the `哨站損管：…｜出航召回：…` line of `cwp_status`.
- **People at home** (2.20.6; `PeopleChecks` in `cwp:selftest`, 21 checks; no scenario of its own): where someone without
  air is taken (`HomeScope.RankBreathable`: the patient's own place 30 m closer, so a room 20 m away on this side beats one
  15 m away across the hatch but not one 5 m away against 40 m; never a room under `breathe` or one a drag gave up on;
  without a station only the distance counts), what a rescue may take (`HomeScope.RescueSource`: only what lies on the side
  of the dock where it is fetched, since vanilla's search never looks past it, so the sub's medicine is out of reach for a
  patient in the station; there the station's own when the crew has none of its own on that side, even from the reserve;
  things from away belong where they lie; a dweller uses the station's), the sub first for work that goes one by one
  (`HomeScope.SubFirst`: the medic's standby bed and the ward round's next visit; the station's only when the sub has
  none), the station gate for first aid (an ordinary station patient waits while the sub has one; down, out of breath or
  critical goes anyway), and how much care our station's dwellers get (`Passengers.Effective`: air by default, nothing
  while the station doesn't count, care only while joined, else air; report, none, the order of the levels) with
  `dwellers` read by a real settings reader (an unknown word is air with one warning). The knowing checks' station
  patients row now expects them on. All pure, with or without the DLC. The lint R11 in `lint_cwp.py` keeps
  `BuddyAid.Fetchable` and `RescueGate.MayTake` going through `HomeScope.RescueSource`, and R3 has no exceptions left.
  Nothing of it ran in the game: docked at your own station, let a crew member get hurt and go down in the station and
  watch who goes (`[CWP 哨站] X 先不做哨站的照顧傷患：…` while the sub has a patient), which side's medicine is used and
  the `（站裡有 …）` notes; let a dweller go down in an airless room and watch the drag (`[CWP 互助]`) and
  `[CWP 乘客] 居民 …`; check the `居民：` part of the `乘客照護` line and `船上有傷患` in the `家園範圍` line of `cwp_status`.
- **Movement, combat and gear at home** (2.20.6; `MovementChecks` in `cwp:selftest`, 18 checks; no scenario of its own):
  our own station is never away for the escort (`Escort.Away`: docked or not, with `outposts="true"` too; another friendly
  outpost, the sub, the water and a wreck as before), which room a bot leaves by (`AIObjectiveLeaveSub.ExitAllowed`: from
  home, the sub and the station joined to it, only a real way out of home, never a hole in a wall or another sub's exit; in
  a wreck or a ruin any room of it, as before), the restock gate (`Loadout.RestockGate`: everything on the own sub; in the
  joined station the station side and a walk aboard for what the sub has; nothing anywhere else), whose suits a bot may put
  on (`HomeScope.MayWear`: the sub's and found ones anywhere at home, the station's only for a bot in the station), where a
  bot in the water swims back to (`AIObjectiveComeAboard.RoomScore`: the sub's way in first when as near, the station's
  when more than 30 m nearer, a way in before any room), whose gear takes whose fresh cell or tank (`Recharge.GearPlace`: the
  station's gear the station's, everything else the crew's), the sub's fabricators before the station's
  (`Fabrication.MachineRank`), and the new station work kind (`保養`). All pure, with or without the DLC. The lint R5 in
  `lint_cwp.py` has no exceptions left (Fabrication asks `Loadout.IsRestockSource`). The pure rules also ran outside the
  game against the built DLL (30 assertions, all passing). Nothing of it ran in the game: docked at your own station, give
  an escort order and walk into the station (no `出門`), leave by the station's airlock (never a breach), let a bot in the
  station lack its gear (`[CWP 哨站] X 在站裡，缺 …：先回船上拿`, and `從哨站回船補給 N 次` in the `物歸原處` line of
  `cwp_status`), flood a station room with someone inside (station suits for the people there, the sub's suits stay for
  the sub), let a bot swim back with the station's hatch nearer, and craft with every sub fabricator busy (the batch in the
  station's, taken out after about 10 s, `[CWP 製造] … 取出`).
- **Review fixes at home** (2.20.6; `HomeReviewChecks` in `cwp:selftest`, 18 checks; no scenario of its own): over the
  station's cap the first to come keep their jobs and only the last puts it down (`StationGate` with the workers counted
  ahead of an incumbent, `StartedBefore`), the sub watch only asked of a bot leaving the sub (`MayStaff`: one in the
  station or already on a station job isn't stopped by it), which open sub repairs hold the station's (`SubWorkHolds`:
  someone on it, or workable and left alone less than 120 s), who is a patient where (`PatientHere`: down or out of breath
  in the station left behind counts on the life tier), which rooms count for the air (`Awareness.AirRoom`: no wet rooms,
  no pens), the station's level dropping only after 10 s (`DamageControl.HeldLevel`), when the carry-back needs a bot the
  sub can spare (`Ownership.CarryBackNeedsSpare`: not for a bot in the station walking a sub thing home or putting away
  what it carries), what spares may be taken from (`Storage.SpareHolder`: never a machine they feed such as the station's
  oxygen dispenser, nor someone's gear), the dwellers' things (`GuardRefuses` lets dwellers store their own; what a
  dweller carries belongs where the dweller is), what of a station fabricator's output is the crew's
  (`Fabrication.CrewMade`), where turrets never aim (`Gunnery.Sheltered`: our subs and our own docked station only;
  another outpost as in 2.20.5), and the fire team by the side that can fetch an extinguisher (`BotScore`). All pure, with or without the DLC; they also ran once outside the game against the built DLL
  (62 assertions, all passing). Nothing of it ran in the game: put more bots on station work than `stationhands` allows
  and see only the last one stop; let a player choke in a station without masks while the sub has them (a bot from the
  sub's side brings one, no 2-minute wait); undock leaving a player in the station and let them collapse there (air help
  still comes); a vent pest next to a player in the station (no `船上有敵人登艦`); a station fire with bots inside and
  extinguishers there (they go first); a lent sub tank in the station's dispenser (left there); a spent station tank after a
  swap (put away in a station cabinet).
- **The older smoke checks (written in 2.20.7)** (`StorageSmoke`, `GunnerySmoke`, `MedicalSmoke`, `EscortSmoke`, `UpkeepSmoke`,
  `EmptiesSmoke`, `CarrySmoke`, `RodsSmoke`, `RescueSmoke`, at the end of `cwp:selftest` while a round runs; no scenarios
  of their own): unlike the pure checks above they use what is really loaded and present (every item prefab of every
  enabled mod, the sub and our joined station, the crew and everyone else in the round) and ask whether parts that must
  agree do; each failure names the item, device, room or person. Run them at a real sub, best after a trip and with
  someone hurt (some parts skip with a note when nothing applies). None of them has run in a round yet.
  - `StorageSmoke`: every prefab gets a stock kind; the map holds only furniture and the cabinets by a fabricator are the
    workshop's; each refill shelf's wiring agrees with the oxygen the game lets in; every stored or floor item's home is
    furniture with room on its own side of the dock (a crate only with the same item, never a dead shelf for a spent
    tank), a homeless item really has no cabinet that takes it, put-away and gathering agree (no back and forth); one main
    cabinet per kind with stock; a bot outside is never sent to a cabinet.
  - `GunnerySmoke`: every turret's rotation limits; the planner's "can aim" against each turret's own arc at 8 bearings,
    15 and 80 m, still and drifting; the time to the real hull; the watch's sector rule with each turret as the current
    one; the battle-station plan on the real crew from each bearing (nobody outside, no bot on two turrets, nothing
    unusable, the same answer twice, a seated gunner who covers is never moved); no duplicates in the live duty.
  - `MedicalSmoke`: every medical item of every mod is reusable or used up without an error, and a device counted whatever
    its condition is never rationed (with Neurotrauma: defibrillators, AED, AutoPulse, Ambu bag reusable; stasis bag,
    needle, adrenaline, saline used up); every character: a hostile is nobody's patient, whoever needs no item is urgent,
    someone down at home is urgent and in care, a downed dweller's bed is in the station; for urgent patients nothing on
    vanilla's list is held back by the passengers' rationing or the last-dose reserve, and the gate lets the medic through.
  - `EscortSmoke`: every room of every sub is "a site to come home from" exactly where the escort counts as away; every
    site has a way to the sea; every closed sea door of a site is found by the door finder from 1.5 m outside (doors with
    no outside button listed); nothing is both escort kit and loot; no scooter flip within the hold time without a reason;
    no suit held by two bots; the sub has a proper room; live: nobody idle in a site past 2×`siteidle`+2 s, no step-aside
    through a wall, everyone following into a site from the water has someone steering.
  - `UpkeepSmoke`: why each home device is or isn't overhauled, and each worn one someone can do and vanilla's repair (with
    the patch) really takes at a priority of 1 or more; every machine's swap against the re-check at the machine (no walk
    for nothing), the station's spare count against what its machines can take, each room's air warning naming its own
    machine; each station spare under its reserve that the sub has: a station cabinet takes it; every reactor's
    pulled rod against the recycle line read from the recipes (vanilla's rod 10 %).
  - `EmptiesSmoke`: every prefab gets a verdict at 0 % and full, every "recycle" has a recipe a loaded fabricator makes, a
    full item is never an empty; no rod is both recycled and still burnt by the reactor; one bin per place, map furniture,
    not a crate, the only one tagged; "refilling" and "refilled away" never both; every empty at home has a way out or a
    reason, and the way out agrees with storage, the home scope and the fabricators (a shelf that refills, crossing only
    when its own place has none, a batch that contains it and leaves the sub's keep); a suit in a dead locker gets its tank.
  - `CarrySmoke`: which carried containers of every mod tidying opens and which go back whole; per bot: the locked weapon
    is on it with ammo aboard (or melee) and isn't given back, vanilla's re-equip list lets go; every
    carried item has an entry or a kept reason, nothing claimed, given or hauled by an escort is queued to go back, and
    every bag tidying doesn't open holds nothing stray.
  - `RodsSmoke`: every rod prefab's recycle line and which reactors take it; every rod present (cabinets, floors,
    pockets, reactors) in exactly one class, and none the swap or a free slot would burn counted spent; every reactor's
    plan: a second rod only on automatic control that rebalances with a free slot, the choice lasts the lead time with the
    rest and is no new rod while a leftover would do, nothing from someone else's pocket or the station while the sub has
    its own, an overheating reactor keeps enough.
  - `RescueSmoke`: every item of every mod that declares a treatment for an arrest, fibrillation or hypoxemia is a
    life-saver (unless `medical.xml` rules it out or surgery comes first); with Neurotrauma the defibrillator row and
    real, unbanned AED stand-ins; vanilla's "can't treat" text names the patient; every character: whoever needs CPR is
    urgent and passes the gate, nobody in arrest is dragged to surgery, a surgical drag only for someone a bot will
    operate on, a mission's people are never rationed, the medic is kept from the guns only for an urgent patient in care.
- **What ran outside the game** (2.20.0 part 2): the self-test's pure parts for the seal guard, the dispatch and the
  shooters' rule (`SealChecks`, `PlanChecks`), and the wash's planner and step machine on hand-made rows, were compiled
  with the mod's sources against the publicized game assemblies and run in a plain .NET process (65 checks, all passing).
  That harness is not part of the repository. It proves the rules' arithmetic, nothing about what the bots then do.
- **After live run 135** (2.20.0; what follows passed the offline checks only and replaces the older text above where
  they differ):
  - `breachorder` opens its holes without vanilla's wall burst (`blast` keeps it): `spread`'s 14 bursts at once cut a
    bot to 32 % (lacerations 158, no burns, no bleeding) before anything had started, and the safety net stepped in.
    The holes are also no higher than a welder reaches from the floor: in `fire` and `order` one was in the reactor
    room's ceiling (361 px up, 223 px from where the path ends, reach 186), so "sealed" never came. That case is
    `high`'s. `high` now measures its 18 s over the unbroken stretch a welder was near and on the hole (one that left
    for a suit restarted WeldWatch's clock but not the test's), and "no progress on one gap" counts only within twice
    the reach (the walk there was counted). The result line splits the head count at the reactor (running it,
    repairing it, under an order) and says how much of "the reactor before the hull" was a spare hand the dispatch
    itself sent: an ordered repairer and the hand that runs the reactor for it are two by design (`order`), and so is
    a routine repair beside the hand (`meltdown hot near`).
  - `burn`: where the reactor blows, time in the flames is judged up to the blast (after it the hull is open), and the
    door check is skipped (`略過`) when the crew was leaving the blast within 20 s of the verdict. `reactor run` on
    K-01 puts its flames in the ladder room every way to the reactor leads through, so the hand has to cross their
    reach; the log says `穿過去操作` or `不去`. A door shut on the fire and opened again logs who opened it. `link`: a
    door whose button nobody outside gets to without crossing the burning compartment counts as lost like one in the
    flames (`關不了`; on K-01 the oxygen room's floor hatch is pressed from the corridor below, and everything aft of it
    is reached only through that hatch, so with the crew forward "走不到" was true).
  - `blasttrap` has 60 s to the meltdown (K-01's reactor is past saving below 32 s: with 40 s that came at +8 s, before
    the trapped rule's 3 s, or 8 s for the fire team, were up) and holds its bot in its room until its blast escape
    starts (it had walked up into the fire as a fire-fighter). A start only after "past saving" now fails, and is
    inconclusive only when that came within 12 s. The blast line gives the share of the blast that got to the bot
    (run 135: 705 px of 750 with no wall, 6 %: inside by the rule, not hurt by it).

### What these tests can't show

Real players, joining and leaving, lag, and most mod combinations. Hostile outposts, Thalamus and automatic turrets haven't
been tested at all. Say so when you report results.

## Reference values

Version 2.15.0, 1 December 2026, no players connected, full physics, submarine K-01 Nautilus, about 70 mods:

| What | Result |
| --- | --- |
| Loading | 44/44 settings sections, 0 warnings, 67 features without errors, 59 patched methods (2.15.0; 2.18.0 has 53 settings sections and 82 features, `cwp_status`: 模組：82 個，都正常) |
| `selftest` | 35/35 |
| `fire` | With the fire team (3 bots): out in 6 and 7 s, with 2 bots going. In the gun room: 22 s with 5 bots going and 20 s with 3. Why 5 went isn't known yet; 2.14.0 sent at most 2 in five runs, all in other rooms. Without the fire team: 7 and 9 s, with 5 bots. |
| `wounded` | Bot pulls back, the medic treats it, back at work after about 20 s |
| `triage` | The medic treats the one with less time left first. Both survive. |
| `hatch` | 20 of 20 trips completed, 2.4 s on average |
| `mine near` | 6 of 6 minerals cut, brought back and stored |
| `haul` | All 3 items back aboard in three trips (about 110 s). One suit went into the suit locker; there was no room for the other two items, so they were left on the floor. |
| `fight` | Wreck *Kastrull* and beacon *Asumus*: 4 of 4 monsters killed in 26 s each. Wreck *Barsuk*, four runs: 2, 3, 3 and 4 of 4 (with 2.14.0: 4, 3, 3 and 4). |
| `cpu 40`, idle crew | About 7 ms more per second with CWP on (179.6 compared with 172.7 ms/s) |

Each result is from one to four runs, so small differences don't mean much.

## Decisions during play (2.27)

Dock with gear blocking cargo racks, examine a passenger who needs the last reserved dose, or offer a batch of ore. Check the named speaker, subject, cost and three buttons without opening chat. Confirm one question, decline another and ignore the third for 45 seconds. Compare the resulting orders and inventory with the original menu values. Replay the first answer after a second question appears. Switch character, change stock and leave the round while a question is open. Only the first timely click by the intended player may grant that specific action. On a server check that the second player sees no panel and cannot answer for the first.

### What to check before calling a treatment effective

In a fresh isolated NT CS round, run `cwp:scenario ntcare arrestsuit` before any scenario that clears afflictions. Measure assignment time, oxygen, hypoxemia and respiratory arrest separately. The [NT update](https://github.com/LukakoE00/Neurotrauma-CS/blob/494a26c37927303d8e7223c1ca8709b1fc3fe942/SharedProject/SharedSource/MiscellaneousShared/HumanUpdate.cs#L156-L172) skips a character without [luabotomy](https://github.com/LukakoE00/Neurotrauma-CS/blob/494a26c37927303d8e7223c1ca8709b1fc3fe942/Assets/Content/XML/Afflictions/Functionality.xml#L4-L24). Preserve it and check that NT refreshes it during the run. A fixed reading after losing that marker is invalid evidence.

Compare `cwp:scenario ntcare arrestsuit bagtest` in a separate run. An empty bag, ordinary oxygen and oxygenite have [different effects](https://github.com/LukakoE00/Neurotrauma-CS/blob/494a26c37927303d8e7223c1ca8709b1fc3fe942/Assets/Content/XML/Items/OtherEquipment.xml#L616-L643). Observe the direct changes in one frame. During the longer run, [recovery](https://github.com/LukakoE00/Neurotrauma-CS/blob/494a26c37927303d8e7223c1ca8709b1fc3fe942/SharedProject/SharedSource/Components/Afflictions/AfflictionData.cs#L112-L145) can follow a drop in hypoxemia to 70 or less if other conditions permit. An attempt in the journal alone proves neither effect. Links pin the upstream 26 December snapshot. Verify the installed workshop package separately.

Use `cwp:decisions` to check one-use replies and `cwp:passengerchoice` on a fresh vanilla boat to test the last dose. For `cwp:orechoice` use a calm boat with a powered deconstructor and a common locker with space. It checks the proposed job and withdrawal before processing.

Check the actual radio speaker and patient during first aid. An empty bag must never produce an oxygen report. Compare two real uses by one medic with a second helper taking over CPR. Disabling `MedReport.actions` silences these reports and leaves the care unchanged.

In `cwp:scenario ntcare infection`, compare the named patient's treatment with the antibiotic effect marker and the infection trend. The doctor may examine the patient while a different responder gives the dose. Require the named doctor to take the rescue or record a new bedside diagnosis within 60 seconds. A change in a single medic's backpack cannot establish who treated this patient. The arrest case still requires the medic to take the rescue within 30 seconds.

## Move Up checks for 2.28

- Leave one escort aboard looking for a suit. Only the armed escort already outside can cover the team. Turn the leader back before the escort runs low on air. Check that they return together and that a stalled leader does not prevent an emergency retreat.
- Use `cwp_board battle start` on the server or in single player. Check `cwp_board battle` after the next watch update and cancel with `cwp_board battle stop`. Verify automatic expiry after 60 seconds and continued coverage during a real alert.
- At two stations, assign one gunner a working gun and leave the other loader empty. Watch the runner and compare the report with actual hands on the controls and ammunition delivered. Remove the compatible spare, interrupt the runner, then restore it. End the alert before the first shot.
- Leave only blocked work on a small crew's board. Check the reason in `cwp_board who`. With a casualty outside, compare retrieval, extraction and delivery in `cwp_board emergency` against actual leases.
- With no other crew mod, repeat after disabling integration. With a supported neighbour, reserve one bot while a job is open. Check admission again at the grant, the existing lease on the next sweep and the return after equipment restoration. A refused job must still be available to another bot.
- Run `cwp_board team` with two leaders. Check each escort's position, phase, missing equipment and return against the game. Running out of things to fetch does not prove readiness. Keep a returning escort with the team until back aboard.
