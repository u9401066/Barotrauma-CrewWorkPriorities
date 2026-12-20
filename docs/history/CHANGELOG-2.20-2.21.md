# Changelog: 2.20.0 to 2.21.3

Moved verbatim from `CHANGELOG.md` at the `v2.22.9` tag in 2.22.10 (Constitution Art. 13, v1.0.2: a published
section is never rewritten, only moved verbatim to docs/history/; the pre-commit hook's HISTORY check compares every section with that tag). What changed
later, and which of these behaviours a later version replaced, is in the roll-up at the top of
[`CHANGELOG.md`](../../CHANGELOG.md). [What is where](README.md). [繁體中文](CHANGELOG-2.20-2.21.zh-TW.md)
Links inside the moved sections are relative to the repository root (they were written for `CHANGELOG.md`): from
this folder, read `docs/X.md` as `../X.md`.

## [2.21.3] - 2026-12-17

Comes after the 2.21.1 (medical, scanners, gear), 2.21.2 (Team2 enemies, surgery for players, operating tables) and
2.21.2.1 (game 1.15.40.0) hotfixes below and keeps them.

Fixes for what 2.21.0's work board got wrong, a fire clock and real clocks for repairs and doors, and a round record that
says which mechanism decided and how the round ended. Three new features from the 12-10 game: fire coordination when
crewmates fight hand to hand, the combat loadout and its change back, and armour rated by the fight's threats (switch
false = 2.21.2). Every behaviour fix has its own switch (true = the fix, false = 2.21.0), all on by default, and **`cwp_board legacy` still puts the whole round back to 2.20.7**, the
2.21.3 fixes and the 2.21.1/2.21.2 hotfixes that have a switch included (the few hotfixes without one stay on; the
console line names them). The line "一群廢物，我去啦。" is unchanged.

**Tested: one test-server run, before the last fixes; not in a played round.** The 2.21.x fixes: five packages and an
integration, each through check-all (four builds, binding check, structure, lint, XML, the digest self-test), then two
review rounds on the whole (30 and 23 findings, all fixed or answered). Fire coordination, the combat loadout and the
ratings: three packages built in parallel (the ratings twice, R3's build kept), each reviewed, an integration, two review
rounds on the whole (31 and 25 findings, all fixed or answered), then every row of the 43-row scenario table walked
against its code and monitor (eight gaps closed).

Then one run on the dedicated server, **game 1.15.38.1**, no players, K-01 Nautilus, 6 bots, full physics forced
([TESTING](docs/TESTING.md#the-tangle-scenario-2213)):
- `cwp:selftest`: **1133 passed, 10 failed**; the live check (`cwp_board check`): 128 passed, 13 failed (board, roster,
  idle test, medicine, fire coordination, ratings). Every red line was traced: one stretcher bug, two combat bugs, the
  rest checks or lists that were wrong (see "After the test-server run" and "Medical" below).
- `cwp:scenario tangle gear` (new rules): **no round fired into a tangle** in any phase (`纏鬥中擊發 0`, G fired 96
  rounds). Phase 1: A shot back within 0.2 s of a blow up close (it took 17.6 s to get clear) and never swung after
  stepping aside, but G held for **16.3 s**
  (limit 15) and fired **17.5 s** after the lane first cleared (limit 5): both failed. 2a passed (no assist from the near
  side). **1b, 2b, 3 and 4 were `無效`**: the boarder hit nobody within 10 s, because A had been down since phase 1 and F
  since 2a; phase 3 also set F's vitality to −22 % instead of 40 %. **The combat loadout never armoured anyone**: the
  boarding trigger fired, but the boarder stood 2–3 rooms away and the planner rightly refused the trip three times as
  too late ("來不及", contact 4–7 s), so the change back was skipped too. Result 7 passed, 3 failed, 4 invalid; tangled
  92 s, held 67 s, worst deadlock 16 s.
- `cwp:scenario tangle off` (the 2.21.2 baseline, same round): only two bots were aboard and on their feet (the guard
  was outside), so G was the assistant, in another room (11.7 m wide against 7.7 m), and only phases 1 and 1b ran: no
  round into a tangle, tangled 58 s, held 12 s, worst deadlock 8 s, G fired 8 rounds, its first round 4.8 s after the
  lane cleared. Not a like-for-like comparison.
- The log ends before a round report, so there is no `[CWP RESULT]` line.

Fixed after the run **without running it again**: the stretcher upstairs (`dragpath`), flank posts whose walk went through
the enemy's room (`flank`), the assist's swing judged blocked by a crewmate behind the enemy (`meleeassist`), the wrong
checks and lists, and the scenario itself (how a clear lane and a deadlock are timed, wounds healed before each phase,
phase 3's vitality, where the gear boarder stands). G's long hold and late fire were not changed: whether they were the
old measurement or a real hold needs the next run. check-all ends `CHECK OK` against game **1.15.40.0** (116 patches on
90 methods); nothing has run on 1.15.40.0 yet.

### What you notice first
- **A bot that can't get there says so, and another one goes.** A holder that has walked three times its estimate
  (+ 10 s) and hasn't got closer for 10 s says "我過不去那邊，換人吧。", the task goes to someone else, and it doesn't get
  that task back for 30 s. Fetching a suit or a tool for the work, or being sent by vanilla to something more urgent,
  doesn't count as stuck; a bot nobody could replace keeps the task (one shadow line).
- **Small crews hardly refuse, and refusals don't name anyone.** With three bots the crew almost never refuses (the
  shaken, exhausted and stress thresholds scale with the strength); a refusal gives the bot's own reason instead of
  guessing "[who] 可以去"; "怪" is now "敵人".
- **Fires by how fast they turn bad.** A fire close to an open gap, something that explodes, a critical device or a
  person is urgent; a small fire in an empty room behind shut doors can wait (`[CWP 火災]` says how its clock was
  estimated). A routine repair or door job no longer acts as if the ship had 60 s left: still never refused, but it no
  longer pulls a bot off work with a real clock.
- **The radio catches up.** A bot that comes to, puts its headset back on or comes back in range learns what was said on
  the radio meanwhile. While you are outside or at a station, the sub alert you hear also tells every bot that receives
  it; you hear the same as in 2.21.0.
- **"人手不足" comes from someone it is true of:** a free bot aboard with no order, now also on crews of more than six;
  "我要晚 N 秒才到得了，誰比較近？" from the bot that will be late; "我先放著" only when new critical work comes in.
- **Care:** a patient sliding out of the bed's reach during surgery gets 6 s and is pulled back instead of the operation
  stopping after 3 s; the reactor warden leaves to operate only to save a life and says "先去開刀，反應爐交給 X。"; a bot
  that fled a fire or followed your order is no longer put on the 20 s "took it and didn't come" back-off.
- **Stations:** a seated gunner puts the suit on by its own walk to the suit + 20 s instead of a fixed 90 s, and at once
  when the suit's room or the way there is running out of time; the gunners keep facing where a sonar contact was for
  60 s; an extinguisher is no longer put away while its bot is still fighting the fire.
- **Fewer hitches** from the restock's whole-sub scans (47–165 ms in the 2.20.7 log).
- **Nobody shoots into a wrestling match, and the wrestler gets help.** While a crewmate is hand to hand with a boarder,
  the shooters hold fire, keep their distance or go round to another door; a guard with a baton or a knife on the far
  side joins in ("我上去幫[name]！"); a crewmate who is losing is called back ("[name]，退開！我來打。"); an assistant or a
  medic steps out of an armed boarder's way ("我退開，你打！") and fights back only when grabbed or cornered.
- **Guards armour up when there is time, and change back.** Boarded, or a hostile crew's craft closing: the guard (with
  no guard, the bot first in `<Arm rank>`) puts on the best armour and helmet nearby if it gets there before the enemy
  ("敵人還要一陣子才到，我先去穿[item]。"), and after 90 quiet seconds changes back and puts the armour in its cabinet
  ("打完了，[item]放回去。"). Medics and mechanics stay light. Armour is rated against the hostiles of that fight.
- **A round report in the console:** one light-green line when the round starts (version, sub, crew, every switch) and a
  short report when it ends; during the round a red or orange `[CWP 稽核]【…】` line only when something went wrong,
  naming the mechanism that acted.

### After a round: what to paste
At the end of every round CWP prints, in light green:

```text
[CWP 回合] 開始：CWP 2.21.3｜船 …｜bot 4、玩家 1｜工作板 …｜心智 強度 0.20｜2.21.3 修正：交班 結束原因 開、…
[CWP 回合] 結束：CWP 2.21.3｜船 …｜長 42 分 10 秒｜bot 4、玩家 1
[CWP 回合] 自檢：2.21 檢查：通過 84、沒對象 1（遠射）、失敗 0
[CWP 回合] 傷亡：死亡 0（沒有）｜倒下 1 次｜記錄的損失 0
[CWP 回合] 例外：沒有
[CWP 回合] 稽核：沒有異常｜監看：時鐘監看 看了 2400 件、…
[CWP 回合] 報告：…
[CWP 回合] 計數：交班：到達÷預估 中位 1.30 最大 2.90（14 筆）｜…
[CWP 回合] 效能：單次最長 12.3 毫秒（…）｜…
[CWP RESULT] v=2.21.3 lc_fail=0 lc_none=1 lost=0 exc=0 perf_max=12.3@schedule audit=0
```

The first line comes when the round starts, the rest when it ends. Paste the `[CWP 回合] 開始` line, the block from
`[CWP 回合] 結束` to `[CWP RESULT]`, and any `[CWP 稽核]` and `[CWP 例外]` lines of the round. For a long log, `python -I tools/digest.py <log>` prints the same per round in at most 80 lines. How to read the last line:
`lc_fail` failed live checks (the red `[CWP 自檢]` lines name them; −1 = the check didn't run), `lc_none` parts with
nothing to check this round, `lost` deaths and losses recorded, `exc` exceptions CWP caught, `perf_max` the longest single
call in ms and its part, `audit` anomaly lines; ` legacy=1` at the end means the round ran `cwp_board legacy`. A monitor
listed as "看了 0 件（輸入 N 件，資料可能接錯）" had input but looked at nothing: please report it.

### Added / changed
- **Audit and round report** (new `<Audit enabled lines>`, read-only): a round-start line (version, sub, bots and
  players, the board's mode, the minds' strength, every 2.21.3 switch); during the round, only anomalies, as
  `[CWP 稽核]【category】…（機制：…）` once per thing per round: 【失手】 (a death, a reactor out of fuel, a room more than half
  flooded, with who was idle), 【傷亡】 (where, cause, suit, task, lease and order; a lost patient adds the care evidence),
  【命令】 (an order still not followed after 10 s), 【重複】 (a bot and a player on the same breach or patient for over 5 s),
  【時鐘沒人扛】 (a running clock nobody holds while the nearest idle bot can't make it anymore), 【例外】, 【不一致】, 【影子】.
  At the end, `[CWP 回合]` lines (live check, losses, errors, audit, counts per mechanism, perf) and one ASCII
  `[CWP RESULT] v=… lc_fail=… lc_none=… lost=… exc=… perf_max=…@… audit=…`. `[CWP 例外]` names the site, the count, the
  type and three stack lines; `[CWP 效能]` covers the last N seconds and names the slowest part; `cwp_status` has an audit
  line; the live check counts groups with nothing to check ("沒對象") and a group that throws as one failure.
  `tools/digest.py` summarises a console log per round (check-all runs its self-test on de-identified samples).
- **Roster check stricter:** a player in the same room no longer explains a roster difference by itself; only a player
  doing the same kind of work does. Expect a few more "無法解釋" lines in the first round.
- **Leases** (`<HandoverFixes>`): a lease ends with its cause, and owners penalise only a holder who didn't come or got
  stuck (`endcause`; journal lines end with "｜原因：…", also in `cwp_board why`); absence adds up within a window instead
  of starting over on each resume, so a flickering holder hands over (`budget`, `budgetwindow`, `budgetseconds`); a held
  lease's worth is computed again on each re-ask (`worthagain`); the arrival watchdog is live: travelling longer than
  `watchfactor` × the first ETA + `watchslack` without getting closer hands over and says "我過不去那邊，換人吧。", and the
  same bot isn't given that work again for 30 s while someone else can do it (`watchdog`; false = measured only); vanilla's
  Selected/Deselected/Completed/Abandoned events update presence, and a lease whose objective vanilla completed or
  abandoned ends at once (`selected`); the backlog is reported on crews above `smallcrew` too (`backlogall`) and said by a
  free, unordered bot aboard, a late task by the bot scheduled for it, "我先放著" only for new critical work (`backlogspeaker`,
  `leftgap`); a parked fire-team or damage-duty claim no longer holds the whole vanilla loop at 20 (`claimspecs`). The
  watchdog doesn't count fetching a suit or tool for the work, a current suit-up or own care, a shared vanilla loop (fire
  team, damage duty, treatment) at work on another target, or other work vanilla ranked higher as stuck (a loop walking to
  the lease's own target is measured), and keeps a stuck holder nobody could replace (one shadow line); the absence budget
  hands over only an absence that is the holder's own (stuck, no-show): time under an order, a reflex, more urgent work or
  the rules isn't counted and the lease is kept; a medic called to another, more urgent patient by vanilla's rescue loop,
  or a lease the mod's own rules put at 0 ("規則不讓做"), isn't penalised, but vanilla's own 0 (a patient it gave up on) is
  stuck; a bot that could take an unchecked task itself (an open offer, a large crew's row) isn't the one to say
  "沒人走得開", while one on work at least as important can. The
  draft's `nansite` switch is gone: on that path a task without a room was never beyond the leash.
- **Damage control** (`<DamageFixes>`): repairs and doors carry their real clock instead of a fake 60 s and stay
  undeclinable and, like the fake clock did, not held back by a bot's minimum tenure (`realclocks`); a fire's clock is a proxy from its size and growth and the distance to an open gap, an
  exploding item, a critical device or a person it threatens (not one fighting it), at most `fireclockmax` s, with a
  `[CWP 火災]` line (`fireclock`); the fire team and the dispatch count only members whose claim was granted and replace a
  refused one; a member refused for a damage duty the fire outweighs stays on the team, counted, a moment while the
  dispatch lets the duty go, and one whose duty is worth more stays on it (`teamleased`); threats and
  fires nobody was sent to are on the board as read-only open offers, so the backlog and the clock watch see them; the
  dispatch and the fire team still decide (`openoffers`).
- **What the crew knows** (`<KnowingFixes>`): someone who comes to, puts the headset back on or comes back in range
  catches up on what was broadcast (`catchup`); the sub alert counts as telling: the speaker and everyone who receives it
  on the radio learn its news, also when its chat line is muted, and what you hear is unchanged (`alerttell`). The alert's
  fires, breaches and boarders are ones a crewmate already knows, so this spreads them to bots that missed the general
  broadcast; an unseen fire is in neither (only the downed are named from the truth); the
  parasite is named only above vanilla's icon threshold, not from 5 % (`parasite`); a room nobody has seen for 60 s keeps
  its last water and air for `stalehold` s (300), then is unknown, not dry (`stale`).
- **Care** (`<CareFixes>`): the 20 s "took it and didn't come" back-off and an errand's timeout only for a real no-show
  (not a reflex, an order or something more urgent) (`treatbackoff`, `errandlapse`); surgery, lending and the husk cure
  pick through the roster, and a warden goes to operate only for a life (an urgent operation, a patient with a death
  clock), saying who has the reactor, and a surgeon at work isn't picked as warden (`surgeryroster`,
  `lendroster`, `huskroster`); a patient drifting out of the bed's range gets 6 s and is pulled back instead of aborting
  after 3 s (`bedrange`). Read-only: two caregivers on one patient for over 5 s is a 【重複】 line.
- **Minds and lines** (`<MindFixes>`): the shaken, exhausted and stress thresholds scale with the strength (a 3-bot crew
  almost never refuses; 6+ bots at the default strength as 2.21.0) (`statescale`); a cover request takes the class and
  clock of the work it protects, and only an armed, unshaken bot counts as cover; it takes only a bot on nothing more
  important than Support and not on standby (never off a patient, ship work, a gun, the helm or the watch), nor a warden
  off the reactor (`coverclass`); a refusal no longer
  guesses "[who] 可以去" (`noguess`); no space between CJK text and a filled-in Chinese name or room (`cjkspace`). Without a
  switch: "怪" is now "敵人" (monster → enemy), and `<Speech mute>` also takes the Chinese topic names. A round-end line
  shows what personality cost (refusals by reason, how long until someone took the work), also in `cwp_board minds`.
- **Stations and logistics** (`<StationFixes>`): a seated gunner puts the suit on by their own route time + 20 s instead
  of a fixed 90 s, checked again after a new breach, and goes at once when the suit's room or the way there is running out
  of time (`suitlead`); a parked gun lease isn't "at a post" for picking hands, while the gunner's rescue cap stays so the
  park can resume (`gunpost`); a
  sonar contact tells where to look for `trackseconds` s while firing, the alarm, a second gunner and the battle-value watch
  still need one seen within 15 s (`track`), and a
  creature vanilla hides from the sonar isn't "seen on the sonar" (`sonarhide`); 2.21.0's recall rules for empties now
  have a switch, the undocking line included (`recall`); three content caches (battery cells, ammunition spawns, fuel-rod
  recycling) are rebuilt every round (`contentcache`); the restock's whole-item scans use an index by prefab and spread
  their expiries (the 47–165 ms hitches) (`perf`); an extinguisher isn't stowed while its bot is still fighting the fire
  (`stowfire`). The warden still burns every rod to 0; yielding to a Level-1 breach is only counted (shadow).

### New: fire coordination, combat loadout, armour ratings
- **Fire coordination when crewmates fight hand to hand** (new `<CombatFixes>`; 12-10: the guard emptied an SMG into a
  boarder the assistant was wrestling, 15 friendly hits). 2.21.2's zero-tolerance hold and the shooter cap stay. Now a
  held shooter with a melee weapon, on the far side and close, helps hand to hand (`meleeassist`); the others keep
  `standoffrange` away (`standoff`), back off when too close (`backoff`), go round to another doorway instead of piling
  into one, never the opposite one (`flank`), or take another intruder when the target already has its shooters
  (`retarget`). Non-combat roles don't wrestle an armed boarder while someone shoots at it: they step out and say
  "我退開，你打！", and still defend themselves when grabbed, chased or cornered (`standaside`; `standasideall` for every
  enemy, off by default). A shooter calls back a tangled crewmate who is hurt or losing, and fires once the lane is clear
  (`callback`). A shot vanilla holds itself counts as a hold (`holdsee`). Log `[CWP 協同]`; anomalies 【誤傷】【協同】
  【僵持】【交叉火線】【擠在門口】.
- **Combat loadout** (new `<GearFixes>`): when boarded, or a hostile crew's craft will reach us within `approachwindow`
  seconds, the fighters (security; with none, the bot first in `<Arm rank>`) put on the best armour and helmet nearby,
  only when the walk and the swap end `margin` seconds before the nearest known hostile can reach them or the armour and
  the way doesn't pass an intruder's room; never while engaged, wounded, at a turret, under an order, in a diving suit or
  a wet room; weapons first. Medics and mechanics stay light. After `restoreafter` quiet seconds (never before the
  armory's weapon return), out of danger, the bot changes back: the everyday garment on, the armour into its home
  cabinet, pockets moved both ways (nothing left on the floor; a lost item is put back and reported). A fight within
  `flapwindow` after a change back makes the next one wait `flapquiet`. A monster alarm armours security only with
  `alarm="true"` (off by default). Log `[CWP 戰備]`; anomalies 【戰備】.
- **Armour ratings for a fight** (`<GearFixes rating firstpick>`): protection weighed by the known hostiles (boarders:
  gunshots and blades; husks: bites and the infection; monsters: bites and lacerations); vanilla armour doesn't lose
  protection with condition, so condition breaks ties, and a mod item whose effect depends on condition is scaled by it;
  worn-out armour is reported when it comes off (no repair errand). In peace the fighters' top picks are left to them.
  Enhanced Armaments' vests (also holdable in both hands) are rated by their worn slot for the combat loadout only; the
  everyday swaps still leave them alone, as in 2.21.2. No radiation or Ignis Latex gear swap. Log `[CWP 裝備]`.

### Review fixes 1 (same switches)
- **Stand aside** (`standaside`, `callback`): a stood-aside bot defends itself only when hit hand to hand with nowhere to
  go (12-10 again: the first blow after turning away sent the assistant back in with a knife); a shot from afar sends its
  retreat to another room; "chased" means the enemy is after this bot. Only grabbed or cornered may it swing at an armed
  boarder someone shoots; a losing crewmate who is only chased is still called back. A non-fighter holding a loaded gun,
  not wrapped up, isn't made to step aside by distance alone: it backs away firing (vanilla).
- **Melee assist** (`meleeassist`): starts only when a swing from where it would stand isn't blocked by the crewmate
  in the fight, the melee slot is free, a stun baton is charged and (a weak weapon) vanilla calls the enemy close; ends
  after 3 s of refused swings or no swing within `meleestick` ("換近戰被擋"), or as soon as a weak weapon's enemy isn't
  close (vanilla would leave the fight to fetch another weapon).
- **Flank** (`flank`): no post whose walk goes by the enemy's room ("要穿過敵人"); one shooter firing in a doorway and
  one held behind it now counts as a pile-up. **Retarget** (`retarget`): a shooter held 3 s by a tangle also takes
  another intruder nobody fights; none is claimed when its combat on the held one is top-level ("轉目標：上層戰鬥，不改").
- **Combat loadout** (`combatgear`, `approach`): guards armour up when boarded (the fight loop's own combats no longer
  count as "busy"); a `fightintruders` order blocks neither the swap nor the change back; before boarding it waits only
  for a weapon being fetched; a player's gift and several-slot armour stay on; speed and weapons skill are limited over
  the whole body (three pieces added past `combatslow`), and the score costs 1.5 per weapons point; armour the everyday
  swaps can't see (Enhanced Armaments' vests) is never handed to them, is tried again later and carries its change back
  over the round's end (item tag `cwpcombatgear`); a full cabinet takes the armour once the uniform is out; a new fight
  during the return isn't a change back ("fight's over" no longer said); a craft not closing isn't T2.
- **Elsewhere**: a boarder in a burning room no longer shortens the fire clock (`fireclock`); a shot is recorded once
  per round that leaves (the monitors counted frames); two monitors that read back their own enforcer are replaced (M-A2:
  the injury log's melee hits; M-A5c: sampled), and new ones watch a stand-aside that turns to self-defence within 3 s
  and a tangle-held shooter while another intruder goes unfought.

### Review fixes 2 (same switches)
- **Stand aside** (`standaside`, `callback`): a stood-aside bot carrying a loaded gun shoots back at once when the boarder
  hits it up close or chases it ("近身開槍還擊", still no melee; 12-10 again: the assistant was knifed in the back for
  5 s while the guard was held by him and nobody fired); "chased" takes 1 s once the boarder has hit it; chased or
  shooting back, then cornered or knifed with no gun and no way out, it may swing ("自衛升級"); it isn't called back
  while the boarder is on it. When a latch ends, a fight loop's combat gets its first mode back (its cool-down had
  ended it, and vanilla then dropped the boarder from every bot's targets). A blast (a grenade, an explosive round) is
  a hit "up close" only within 1.6 m; a syringe gun is no gun.
- **Melee assist** (`meleeassist`): a crewmate fighting the boarder from the other side no longer blocks the helper's
  swing (it hits the boarder first), so the assist can start at all; a peer's call-back ends an assist at once
  ("被叫退", 10 s before the next), and a helper above 35 % isn't called back for one exchange's loss.
- **Retarget** (`retarget`): a tangle hold sends the shooter to another intruder only after 8 s (counted from its last
  call-back), never while the crewmate wrapped up with the boarder is losing, was just called back or stands aside,
  nor from an assist or a far-side flank; it comes back once that crewmate is losing or hit.
- **Combat loadout** (`combatgear`, `approach`): a bot whose order has a target (60-70, e.g. fight intruders once one is
  known) isn't sent for armour ("命令迎戰中": the trip never ran and held the armour reserved), nor waits for a weapon the
  armory won't issue (armory off, a player's order); a guard held back by arming or a more urgent job keeps its best
  pick for up to 30 s ("留給保安"); a guard standing in as the acting medic still armours and fights; a docked hostile
  craft counts as an approach (fetches aren't dropped at contact). The change back waits while the crew is in combat or
  a known hostile craft is near or docked ("還在交戰", "敵船還在附近"), finishes as soon as its last step is done, holds
  only its own slot (the everyday swaps go on for the others), and hands armour over only when the everyday swaps would
  take it off (not with them off). The speed and weapons-skill limits count the bag and headset too.
- **Ratings** (`firstpick`): nothing is kept for a fighter's slot the planner never changes (a gift, a several-slot
  suit, diving gear); the yield never takes a piece kept for a fighter.
- **Elsewhere**: `cwp_board legacy` (and a settings reload) re-reads the radiation sources aboard (a latex canister was
  called a radiation source in a legacy round); monitors: a stood-aside bot hit while nobody fires (M-A5n), a boarder
  dropped from every bot's targets (M-A5t), a gear trip that isn't current for 10 s (M-B2), and two false alarms fixed
  (M-A5f flagged the 2 s self-defence the rule allows; M-A4p paired a cap- or tangle-held shooter with a firing one).

### Scenario gaps (same switches)

Every row of the 2.21.3 scenario table was walked against the code and its monitor; what was missing:
- **Fire coordination** (`retarget`): a retarget ends as soon as the shooter gets a player order ("轉目標結束：有命令");
  monitor M-A4 also reports a retarget under an order; M-A3's stalemate line says when the tangled crewmate is grabbed.
- **Combat loadout** (`combatgear`, `approach`): no fetch from a room that is flooded, burning, at lethal pressure or near a
  hazard source, and a fetch stops when the armour's room turns so ("東西在危險房間"); the bot's own room is judged the same
  way (it was water only). The return of the armour to its cabinet holds an errand lease like the fetch and the change back.
  Monitors: a fetching bot standing in such a room (M-B2), a fetch replaced by another clothes trip (V17), who moved a
  recorded armour out of its slot (M-B8: diving gear, a player, the holder, the everyday swaps, or unknown), and a hostile
  craft within 30 m whose crew nobody tracks, so the approach trigger can't fire for it (M-B10, "敵船沒被追蹤到").
- **Lint**: R6 also checks the combat loadout's armour home (`CombatGear.Restore.cs` `HomeOf`).

### After the test-server run (same switches; not run again)
- **Flank posts** (`flank`, bug): the "no walk through the enemy's room" rule only measured how close the walk came to the
  enemy itself, so in a big room the walk passed through it anyway (K-01: 反應堆機房, 下層對接艙口, 槍炮庫). A post is
  now refused when the shortest walk to it, avoiding the enemy's room, is longer than the plain one (hull chart:
  `HullGraph.SecondsAvoiding`).
- **Melee assist** (`meleeassist`, bug): a crewmate wrestling the boarder from the other side was counted as blocking
  the helper's swing when part of it stuck out beyond the boarder's collider; the boarder's body now covers it from
  head to feet, so the assist can start where the rule meant it to.
- **Checks that were wrong** (no behaviour change): S-CC 5 put the shooter at the gap's centre, which counts as the
  enemy's room (now the next room); S-WR 5 called Enhanced Armaments' four diving suits unexplained (they are real
  pressure suits; "潛水裝" is accepted when the definition itself gives pressure protection); the errand-lease check
  flagged a lease that had just ended and whose clean-up runs on the holder's next step (now "ending" for 10 s, an
  error after that: "收尾一直沒跑"); the roster check compared the gunner planner's verdict with its whole old test
  instead of the part the roster also asks (Hal Planck on a 59.5 armour trip was "不一致" although the planner never took
  him; the decision and the warden's tether line are unchanged); the board's tick cost counted the round's first tick
  (61 ms: the chart's first build), now only ticks after the warm-up, naming the slowest tick and part; the board's
  sweep and invariants have their own perf parts.
- **The tangle scenario**: a clear lane is now nobody tangled, G armed on the boarder and seeing it, no crewmate near
  the line of fire and the shooter cap not full, and G's wait is timed per clear stretch (a 0.1 s gap had counted as
  "clear"); held and deadlock are counted the same way with the switches off, so `off` is comparable; every phase starts
  with the bots' wounds healed, and a phase whose G or target is dead is `無效`; phase 3 measures what one strength of
  internal damage costs before setting 40 %; `gear` puts the boarder in the dry room farthest from G and the armour by
  the hull chart (the test clock only when even that leaves no margin) and names the planner's verdict when the trip
  fails.

### Medical: the first test run's red lines
Checked against the decompiled Neurotrauma CS 2.1.1 and vanilla; four were checks or lists that were wrong (also in 2.21.2.1),
one was a real bug:
- **Stretcher to a bed or medbay upstairs** (`dragpath`, bug): with nobody carrying the downed patient yet, the drag route
  was searched with the patient's own path finder, and vanilla refuses every ladder up to someone who can't interact, so
  the stretcher never took anyone to a bed above them ("走不到那裡（找不到路）"). Now the nearest crewmate who can climb
  finds the way.
- **Drug markers aren't illnesses**: Neurotrauma's `afstreptokinase`, `afpressuredrug` and `afimmunosuppressant` (the drug
  still in the body, -0.25/s, no vitality cost, nothing lowers them) are `<Ignore>`d in medical.xml; the medicine check
  S1 called them untreatable.
- **Gangrene**: medical.xml's `<Chronic from="1">`/`from="15"` (recedes below 15, only an amputation above, which bots
  never do) now counts for S1 and `cwp_medical`; only a `<Chronic>` without `from` did.
- **Thiamine check**: it still asked for the organ-damage `<Chronic>` 2.21.1 replaced with deusizine; the rows were right.
- **AutoPulse**: its 0.0009 for a respiratory arrest is a token CWP never reads (`ItemCatalog.NegligibleSuitability`); its
  code only works on a cardiac arrest, so the life-saver check no longer asks for it.
- **`<Salvage>`**: `monstermeat` (vanilla food), `mantisroe` and `molochmilk` (food with Home & Harbor) removed; anything
  usable from the health screen was never salvaged anyway.

### Switches (old behaviour)
- Everything at once, for the round: **`cwp_board legacy`** (now also every 2.21.3 fix off, and the 2.21.1/2.21.2
  hotfixes that have a switch: `<Surgery players prep>`, `<Scanner spares players>`, `<Outfit overprofile yield>`,
  `<Hazards emitters>`, `<Medical verify>` and `<CloseCombat tooclose>`; the round-start line says
  "2.21.3 修正：本回合 legacy，全關" and `[CWP RESULT]` ends with `legacy=1`). The next round reads `priorities.xml` again.
- Per fix, an attribute set to `false` gives 2.21.0's behaviour (the numbers are the defaults):
  - `<HandoverFixes endcause budget budgetwindow="60" budgetseconds="20" worthagain watchdog watchfactor="3"
    watchslack="10" selected backlogall backlogspeaker leftgap="60" claimspecs />` (`watchdog="false"`: measured and
    written as a shadow line, never handed over)
  - `<DamageFixes realclocks fireclock fireclockmax="120" teamleased openoffers />`
  - `<KnowingFixes catchup alerttell parasite stale stalehold="300" />`
  - `<CareFixes treatbackoff errandlapse surgeryroster lendroster huskroster bedrange dragpath />`
  - `<MindFixes statescale coverclass noguess cjkspace />`
  - `<StationFixes suitlead gunpost recall contentcache perf track trackseconds="60" sonarhide stowfire />`
  - `<CombatFixes meleeassist assistrange="400" meleestick="6" standaside standasideall="false" callback
    callbackhurt="0.5" standoff standoffrange="350" backoff flank flanktime="12" retarget holdsee />` (false = 2.21.2)
  - `<GearFixes combatgear approach approachwindow="120" alarm="false" margin="8" maxtrip="40" gainmin="8"
    combatslow="0.45" priority="59.5" restoreafter="90" flapwindow="60" flapquiet="240" brokenat="5" rating firstpick />`
    (false = 2.21.2; `combatgear="false"` stops new swaps, armour already on still changes back)
- The audit (new, read-only, never changes what a bot does): `<Audit enabled="true" lines="problems" />`.
  `lines="all"` also prints every count as it changes, `lines="off"` records and prints only the round lines
  (`cwp_status` shows the audit either way), `enabled="false"` records nothing and prints no round report.
- `<CloseCombat tooclose="true">` (new): 2.21.2's hold for a crewmate wrapped up with the target or close in front of the
  muzzle (false = 2.21.1).
- Without a switch: "怪" → "敵人" in the lines, `<Speech mute>` taking the Chinese topic names, the stricter roster check,
  and the new formats of `[CWP 例外]`, `[CWP 效能]` and the live check's summary.

### Console and patches
`cwp_board check` has a "2.21.3 修正" group (the fire clock's content, the parasite threshold, every switch written in
`priorities.xml` and its element read, a legacy round all off together) and three new groups "近身協同", "戰備換裝" and
"裝備評分"; the dev scenario `cwp:scenario tangle [off] [mortal] [gear]` replays the 12-10 fight. Lint R15
(`AIObjectiveCombat.Mode` written only by the stand-aside latch and the casualty retreat) and R16 (the clothes swap called
only by the clothes trip and the combat change back). The summary counts parts with nothing to check ("沒對象").
`cwp_board why <name>` and the `[CWP 交班]` lines end with "｜原因：…"; `cwp_board minds` shows what personality cost this
round; `cwp_status` has an audit line. New log tags: `[CWP 稽核]`, `[CWP 回合]`, `[CWP RESULT]`, `[CWP 例外]`,
`[CWP 火災]`, `[CWP 感知]`, `[CWP 協同]`, `[CWP 戰備]`, `[CWP 裝備]`.

**Patches:** 116 on 90 methods (`tools/patchlist.txt`); the four new ones are fire coordination's, on
`AIObjectiveCombat` `Attack` (postfix), `Act` (prefix), `Engage` (prefix and postfix) and `GetPriority` (postfix). The only new contact
with vanilla is that a lease listens to its objective's own `Selected`, `Deselected`, `Completed` and `Abandoned`
events (`<HandoverFixes selected>`); the handlers only write fields. The only new thing written into a save is the item
tag `cwpcombatgear` on combat armour still worn at the round's end (its change back goes on next round).

### Known issues
- Fire coordination, the combat loadout and the ratings ran once, in the test-server scenario on game 1.15.38.1, before
  the fixes above; nothing was run again after them, and nothing on 1.15.40.0. What that run showed: no round into a
  tangle and a stood-aside assistant that shot back, but in phase 1 the guard held 16.3 s and fired 17.5 s after the
  lane first cleared (by the old measurement; the hold itself wasn't changed). Not seen working at all yet: the melee
  assist from the far side (2b), the call-back (3), three shooters on two boarders (4), the close shooter's standoff
  (1b), **the combat loadout actually putting armour on** and its change back, the flank walk against vanilla's own
  follow and back-off, T2 (a hostile craft's crew must be a tracked contact). A second run of `cwp:scenario tangle
  gear` and `tangle off` should come first. In the first real rounds look for `[CWP 協同]`, `[CWP 戰備]`, `[CWP 裝備]`,
  the 【誤傷】【協同】【僵持】【交叉火線】【擠在門口】【戰備】 lines and the `近身協同` / `戰備換裝` counts in the round report.
- The `off` control picks its cast from the bots inside and on their feet when it starts; after `gear` the guard may be
  outside or down (in the first run it was outside, so only phases 1 and 1b ran). Wounds are healed only at each phase's
  start, not before the cast.
- The stretcher fix (`dragpath`) and the medical list changes were checked against the code and the decompiled mods
  only; the self test that caught them wasn't run again.
- Left open after the scenario walk: the armour fetch checks the armour's room and the bot's own, not water along the way
  (monitor M-B2 reports a fetching bot standing in a wet room); a helmet and a vest in one cabinet are two trips, not one;
  worn-out armour is reported when a change back finishes, not when the armour is handed to the everyday swaps; M-B10
  ("敵船沒被追蹤到") only reports a hostile craft whose crew nobody tracks and doesn't make the approach trigger see it
  (whether a sonar contact should count is a decision still open); a flank may overlap vanilla's back-off for up to
  `flanktime`, a reached post may be picked again after 10 s, the approach trigger stays on while a hostile craft
  lingers, and a bot whose armour return was interrupted fights with the armour in hand.
- Not in 2.21.3 on purpose: no radiation or Ignis Latex gear swap (with the installed content it takes a sealed mask and
  a hazmat uniform, or a three-slot suit; the ratings check only lists them), no repair errand for worn armour (vanilla
  armour doesn't lose protection with condition), no armour for medics and mechanics even under a `fightintruders`
  order (they may fight hand to hand under it), no armour before a monster arrives unless `alarm="true"`, no
  several-slot suits, no armour taken from the downed, no armour carried in a backpack.
- Not in a played round yet. The watchdog's constants (3 × ETA + 10 s, 5 s "near enough", 10 s "not closer"), the
  fire's proxy clock, the open offers' count and how often the radio catch-up fires need a real round; look at the round
  report (`到達÷預估` in the counts line, `[CWP 火災]`, `[CWP 感知]`).
- Still not in 2.21.3: the reactor warden yielding to a Level-1 breach is only counted (`[CWP 燃料] 影子：Level 1 破洞時會
  讓路…`); the warden still burns every rod to 0. Damage control is still decided by the dispatch and the fire teams: the
  open offers on the board are read-only. No new personality behaviour.
- The sub alert's fires, breaches and boarders are ones a crewmate already knows; a fire nobody has seen is in neither the
  alert nor anyone's knowledge, so nobody goes to it until someone sees it (only the downed are named from the truth).
- With more than `smallcrew` bots an owner-solved offer counts as unstaffed for a moment before its owner asks.
- Pulling a patient back onto the bed (SelectCharacter + manual steering) is untested; if vanilla lets go, only the 6 s
  grace remains.
- The surgeon's hand-over line always says "反應爐" (the only tether today).
- Read from vanilla, not seen in a round: the objective events fire once and are armed again every second; the husk
  parasite's icon threshold comes from the content (the live check fails below 50 %); the sonar's `HideInSonar` rule
  was checked only by the member existing (vanilla's `Sonar` wasn't in the decompiled set).
- The stricter roster check will print a few more "無法解釋" lines in the first rounds; that is expected.

### Merged with the 2.21.1 and 2.21.2 hotfixes
- Everything the big branch added that asked vanilla's `IsOnPlayerTeam` now asks `OnOurTeam()` like the rest of CWP
  (the round report's crew and player counts, the radio catch-up's crew list), so Team2 enemies are not counted as crew.
  New lint rule R14: `IsOnPlayerTeam` outside `Foundation/Configuration/OurTeam.cs` fails `check-all`.
- `<CareFixes bedrange>` never pulls a player back to the bed: a player operated on under `<Surgery players>` is only
  given the grace, then the operation stops (players are never moved).
- The live check runs the 2.21.1 medicine check as its own group ("醫藥"), and the restock's fresh-cell search uses the
  scanner's lower bar (`ScannerMin`) through the shared item index.

## [2.21.2.1] - 2026-12-17

Compatibility hotfix for game 1.15.40.0 (and LuaCs 1.0.125, which compiles mods against it). Without it CWP 2.21.2
doesn't compile in the game, so the whole mod is off (`Compilation failed`).

**Tested: no.** check-all passes against game 1.15.40.0 (four builds, binding check, 112/112 patches, structure, lint).
Nothing was run in the game.

### Fixed
- `AIObjectiveRepairItems.ViableForRepair` lost its `allowInFriendlySubs` parameter (vanilla now always passes false).
  The three callers go through the new `Compat.ViableForRepair`, which applies CWP's old sub rule itself, so home
  upkeep on our own outpost still works. Lint R17 keeps direct calls out.
- Two patch targets changed signature, so the patches would have been skipped: `AIObjectiveFixLeaks.IsValidTarget`
  (no more `allowInFriendlySubs`; the leak retry pause) and `Character.DamageLimb` (new
  `ignoreFriendlyFireRestrictions`; who-hit-whom for friendly-fire and death reports).
- Checked the mod updates waiting on the workshop (Neurotrauma CS 2.1.1, EK, Deep sea Warfare, DynamicEuropa, More
  Content for Europa and others): no item or affliction id CWP uses was removed or renamed; Neurotrauma CS 2.1.1 is
  2.1.0h1 with a new version number only.

## [2.21.2] - 2026-12-10

Hotfix from the 2026-12-10 game (the Home & Harbor "deeply in debt" loan sharks' attack sub, game 1.15.38.1).

**Tested: no.** check-all passes against game 1.15.38.1 (four builds, binding check, 112 patches, structure, lint).
Nothing was run in the game.

### Fixed
- **Enemy crews of Team2 were taken for our crew.** Vanilla's `IsOnPlayerTeam` is true for Team1 and Team2 (the two
  player teams of a PvP round); Home & Harbor's attack subs (loan sharks, coalition and separatist attacks on our outpost)
  spawn their crew as Team2. CWP managed them like crew (sidearms, speech, first aid first, "retreat to our medic"),
  gave our medic their care while the captain's abdominal infection reached 100, and never counted them as a threat,
  so the watch and the turrets stayed quiet until they boarded. "Ours" is now the main sub's team in every check
  (`OurTeam.OnOurTeam`, 103 places); with a second player sub (PvP) both player teams stay ours, as before.
- **Who shot whom.** A crewmate killed by a weapon: the medical report names the last one who hit them and with what
  ("被 Jina Mendez 誤傷（衝鋒槍）"). On 12-10 a crewmate died of gunshots fired at a boarder from 1.6 m and the death
  report did not say whose.
- **Surgery for players** (`<Surgery players>`): a player at home lying on or standing by a bed or operating table, or
  down, is operated on where they are, with the same gates as the crew; walking away ends it (closed up first). The
  radio hint now says "躺上去，我來開刀". Before, players only got a radio hint, whatever the need.
- **Operating tables made ready** (`<Surgery prep>`, Neurotrauma): in peace a caregiver or an assistant puts an
  analgesic gas tank and a dialyzer or tox filter into each operating table at home, and keeps the instruments in a
  cabinet of the table's room: the surgical kit (scalpel, hemostat, retractors, drill, tweezers) and one of every other
  surgical item `<SurgeryRules lock>` names (drainage, needle, shears, antiseptic, implants, stents...), sutures ×4;
  storage leaves them there. What can't be had is said once in ten minutes (`[CWP 手術台]`).
- **No firing past a crewmate wrapped up with the target.** A crewmate within 1.6 m of the target, or within 3 m in
  front of the muzzle (about 37° either side), now stops a gun from firing at all, cone or not, and the shooter moves
  instead. On 12-10 a guard emptied an SMG into a boarder 1.6 m away while an assistant fought it hand to hand: 15 hits.

### Old behaviour
`<Surgery players="false" prep="false">`. The team rule has no switch (it only stops treating enemies as crew).

## [2.21.1] - 2026-12-09

Medical hotfix. In tonight's game (Neurotrauma CS 2.1.0, Enhanced Armaments, about 78 mods) **Ignis Latex Burns could not
be cured and the whole crew nearly died.** What was wrong: the burn (`scp_firelatexburn`) has type `burn`, and
`medical.xml` only had rows for the affliction *named* `burn`, so CWP never knew that Neurotrauma's ointment and
Plastiseal lower it (Neurotrauma's code calls vanilla's `ReduceAfflictionOnLimb("burn")`, which matches the type too);
the UNSC Hemostatic Foam declares burns but every effect of it lands on its user, so the medic kept asking for it; and
two Ignis Latex Canisters in a medkit kept contaminating everyone within 2 m, but 2.21.0 only knew radiation sources,
so nobody found them, the medkit was stowed in the cargo hold and the medic kept going there for medicine.

**Tested: no.** check-all passes (four builds, binding check, 112 patches unchanged, structure, lint). Nothing was run
in the game or on a server. `cwp_board check` now has a medicine part that fails on exactly tonight's bug.

### Fixed / changed
- **`<Treat type="…" except="…">`** in `medical.xml`: one row for every affliction of a type that has no row of its own
  for the item. Neurotrauma's ointment, Plastiseal and antibiotic glue now treat every `burn`-type affliction
  (Ignis Latex Burns, EK frostbite…) from strength 2, with Neurotrauma's own limits (nothing while the limb's plain burn
  is above 50; Plastiseal not on an opened limb). `cwp_medical` lists what each type row was put on.
- **Declarations are checked against the item's own effects** (`<Medical verify="true">`): a declaration its effects
  don't back is not used, one whose effects only reach the user (the Foam, Halo beer) is used on oneself only; never
  asked for as missing. The missing list leaves out avoided and banned items and names first what the medic can make.
- **Sources of harm aboard, not only radiation** (`<Hazards emitters="true">`): an item that always gives nearby people
  something that costs vitality (or leads to it: contamination → latex burn) is found once someone's affliction rises
  near it; a container tagged to stop it (the Containment Toolbox) stops it, a CBRN suit keeps it off. The radio says
  where to put it. Bots no longer stow, move or fetch medicine from it or what holds it, and a patient down in its reach
  is dragged out before being treated. Items that hurt whoever is near are never stored as medicine.
- **Every Neurotrauma CS 2.1.0 affliction checked**: antidotes from 10 for the three poisons Neurotrauma hides,
  deusizine for organ damage, liquid oxygenite, the stent after an aortic balloon, suture on wounds only from medical 30,
  fluids that don't worsen acidosis/alkalosis, alkalosis, acidosis and the three poisons as vital signs, and explicit
  decisions (`<Ignore>`/`<Chronic>`) for markers, addictions and the afflictions of EK, Barotraumatic, Improved Husks
  and Artifacts and Ruins Enhanced. `<Ignore>` now also means bots don't use an item only for it.
- **Applying**: "left to the medic" only when the medic has something to give; a downed patient who needs no CPR and has
  nothing usable waits `<RescueGate wait>` seconds instead of being visited again and again; with no vitality left,
  what is taking it counts as life-saving; the efficacy learner doesn't judge a drug while the cause is still feeding
  the affliction; a surgeon's whole run of fetches has a time limit; the incident log names CWP's own reasons first
  (no more "不符原版急救條件" for them) and has no side effects; the vanilla treatment threshold check uses vanilla's
  adjusted strength.
- New medicine check in `cwp_board check` and `cwp:selftest` (S1–S4; full list in `medcheck.txt`).
- Old behaviour: `<Medical verify="false">`, `<Hazards emitters="false">`; delete a type row or add `from="999"` for one pair.
### Health scanners
- **Health scanners kept charged** (`<Scanner spares below players>`): the scanners the sub came with lay in the medbay
  without a cell all evening and the players took exactly those. Every scanner at home that nobody carries (cabinet,
  crate, medic crate, floor) now gets a charged cell when its slot is empty or its cell is below `below` (80 %), the
  medbay's first, by anyone free (a medic only after `wait` seconds; assistants first); the spent cell goes to a dock.
  The medic swaps its own when free instead of waiting for a crewmate nobody had asked; while it is busy (rounds,
  treatment) a free crewmate brings the cell and it is put in on the spot. With `players="true"` a player's scanner (no cell, or below 30 %) gets
  one brought and put in too. A medic picking a scanner takes a charged one first. No charged cell aboard: an empty slot
  takes the fullest cell there is, and if there is none it is said once in ten minutes (`[CWP 掃描器] 船上沒有充飽的電池…`,
  with the fullest cell and the docks) instead of a silent 5-minute skip. `spares="false"`: the spares as in 2.21.0 (only a stored one with a low cell).

### Gear
- **Outfit: bots now wear the bags, pockets and armour that are clearly better** (`<Outfit>`, new `slotvalue overprofile
  yield hold playerwait maxslow`). Before, only a bag's slots counted (a uniform's or vest's pockets counted 0, and a
  pocket with something in it kept that piece on for good), medicine-only slots counted as ordinary ones for everyone, the
  first bot to look took an item and kept it (an assistant wore the medical backpack the medic needed), the guard's
  profile pinned the plain body armour (DSW's heavy armour vest and EA's rigs were never worn), and a player's freshly
  made backpack was taken within seconds. Now every worn item's slots are counted one by one (ordinary in full,
  medicine-only in full for the medic, ammo-only two thirds for the guard, a third otherwise; tank/ore-only slots 0);
  protection counts half again for the guard; speed counts more for the medic and less for the guard (an always-on speed
  multiplier included); attack, repair and treatment stats count by job; healing while worn and buffs earn points.
  Never worn: an item giving a harmful affliction while worn (psychosis, internal damage, radiation, NT's wheelchair and
  body bag), locking the hands, a loss of 10 or more of the main skill, clothing slowing more than `maxslow` (0.2; the
  medic 0.1, the guard 0.3). A swap moves what was in the old pockets (any slot) into the new item, the other bags or the
  backpack, or is refused with everything put back. An item worth clearly more to a crewmate is left for them, and with
  `yield` a worn one is handed over (the bot puts on its next best choice and the item is kept for the crewmate 3 min).
  With `overprofile` a `<Wear upgrade="true">` listing armour is a floor (the guard's `bodyarmor` now has `upgrade`), and
  the profile counts the better item as worn. A changed slot holds for `hold` s; the gain must beat the margin and a
  tenth of the current score; what a player took or put down is left alone for `playerwait` s. Log:
  `[CWP 換裝] X：A → B（外衣：多 N 格／防護 +p／速度 -s%；評分 a→b）`, plus why a better-scoring item is never worn.
## [2.21.0] - 2026-12-09

The crew work board. Until now every feature picked its own bot with its own "is this bot free?" test (about 110 of
them), so two features could take the same bot, nobody could see who was busy with what, and a player at the helm or a
turret was invisible to most of them. Now features **publish** their work on one board, and the board (or the feature
that owns the work) **grants** it as a lease that is watched: a bot that stops doing its task loses it after a few
seconds, and every grant, pause, hand-over and refusal is written in the journal. On top of that: the bots' own
personalities, a reactor warden that burns every rod to 0, turrets that fire at what closes in beyond 35 m, a CPR
runner, scrapping that is safe enough to be on by default, and station tanks that find their way home.

**Tested: no.** Every package passed check-all (four builds, binding check, structure, lint; now 112 patches on 86
methods) and a review. Nothing was run in the game or on a server, and the board path has never executed in a round.
The 10 h server baseline of the plan was waived; instead `cwp_board check` runs the read-only checks of every part in
your own round (automatically once, about 60 s in). Every change has an old-behaviour switch, and **`cwp_board legacy`
puts all of 2.21.0 back to 2.20.7 for the round.**

### Added / changed
- **The work board** (new `<Board mode kinds shadow claims backlog backloggap smallcrew strikes log>`, `cwp_board`):
  the board holds the open tasks (who needs what, how urgent, by when), the roster (who is free, and why not) and the
  leases (who does what). A lease counts only while its holder is at it or on the way: absent for 3 s (a life), 5 s (a
  post), 10 s (support) or 30 s (chores) it is paused, then ended and reopened (`[CWP 交班] 租約逾時：…（在做 X）→ 開放`).
  A player's order or an escape reflex pauses a lease, which resumes afterwards; work taken over by something more urgent
  comes back when that is done. The board adjusts priorities after every 2.20.7 rule and never above 60, so player
  orders and emergencies still win. On crews of up to six bots it plans each bot's next three tasks, and when work that
  matters for a life or the ship has nobody or will be late, the nearest bot says so on the radio ("人手不足！…我先放著，
  …我先去。", once per set of tasks, at most every 30 s). A kind that throws three times in a row goes back to 2.20.7
  (shadow) for the round, with a red line.
- **Players count as hands, never as workers** (`<Board players>`): the roster sees you at the helm, a turret, the
  reactor, treating someone or welding a breach. Bots don't take the seat you sit at (5 s grace after you leave), damage
  control sends one bot less to the room you weld, and the reactor's hand limit counts you. Nothing is ever assigned to a
  player.
- **Care on the board** (kinds `treat`, `carry`, `seekcare`, `selfcare`): one caregiver per patient, kept while they
  are at it. A player treating a patient who isn't urgent keeps the bots away, but a patient who is urgent or in arrest
  is treated whoever holds them, and anyone in the same room may help save a life without a lease. **Caregivers by
  skill** is an option (`<Medical caregivers="skill">`: the best medical skill among the free bots with first aid goes
  first; for a life with nobody like that free, the others, said in the log); the default stays 2.20.7's order
  (`profile`).
- **Stations on the board** (kinds `gun`, `watch`, `helm`, `standby`, `suit`): 2.20.7's turret planner, watch rotation
  and their combat rules still decide. The board adds that a bot saving a life or on emergency repairs isn't pulled to a
  gun; a gunner called away is paused after 5 s and gives the seat up 10 s later; the helm goes to a free bot (captain
  first, medic last) while you are outside or left the sub moving; damage control keeps its reserve hands (best repair
  skill); and a seated gunner with no flood clock in its room puts the suit on later.
- **Personalities** (new `<Minds strength refuse orders lines>` with `<Trait>`, `<Character>`; `<Speech language>`):
  each bot's vanilla personality trait (professional, laid-back, rude, tough, joker, broken English, fearful, crazy; read,
  never written) shapes how it bids, refuses, volunteers, asks for cover and answers your orders; every trait has a gain
  and a cost. **Floors:** a running life or ship clock, a player as the one who gains, a chore, or nobody else able can
  never be refused, and when every bot refuses one is drafted within 10 s ("…好吧，我去", logged as a rule). The strength
  shrinks on small crews (×0.4 on three bots, so the default 0.5 becomes 0.2: refusals are rare, and personality shows
  mostly in the lines, who seeks care or suits up first, and who volunteers). Your orders are always obeyed at once and
  always answered: only the reply is in character, and vanilla's answer is used when the CWP line can't be said.
- **Reactor warden: rods burn to 0** (`<ReactorFuel warden horizon leash margin swapat lastswapat stage stagewalk
  chain>`, kind `fuel`): on a reactor that can only swap one for one (full slots, manual or signal control, someone at
  the controls; main sub only, one reactor at a time), for the last 180 s of a rod or for a leftover, one bot becomes the
  warden. The next rod waits in its cabinet near the reactor or in its pocket; the warden stays within 45 s of the reactor
  (escorts, station chores and far errands are refused: "我在顧反應爐，走不開。"; vanilla's own far repairs, leaks, fires
  and cleaning aren't picked either; idle, it waits in the reactor room), heads back in time by vanilla's real fuel use,
  and swaps at about 1 s left (5 s on the last burning rod): the pulled rod has about 0.1-1 % left instead of 5-9 %.
  Leftovers are loaded one after another until all are burnt. In combat, while boarded, in a boss fight, in a
  damage-control crisis, or with fire or water in the reactor room or on the way, there is no warden and 2.20.7's early
  swap is used, said on the radio and in `[CWP 燃料]`. Called away by your order or to save a life, the warden hands
  over or swaps early first. Also fixed (with the warden on): seconds left counted in condition points (thorium and
  quality rods were under-rated), the burn rate read each second, a fuel swap no longer put off during a flood when the
  rod is about to run dry, and no rods taken out of a worn suit (Enhanced Immersion).
- **Far fire** (new `<FarFire enabled arrival drag railgun>`): vanilla's gunner AI targets hostiles within 100 m but only
  aims and fires within 35 m, and drops the farther target in the same call, so a monster charging from 40-100 m was
  watched, not shot. Now, every 2 s, each turret with a CWP gunner (not one you ordered there) may flag one hostile the
  crew knows that is in its arc, closing in (at the hull within 25 s) and within the loaded round's reach. For that one
  call the turret's AI range is raised to the reach and set back right after (also when vanilla throws), so battle
  stations and every other reader still see 35 m. The far trigger is stricter: only the flagged hostile, the barrel
  steady on it, nothing in the way, never a wall or an ice spire, and nobody of the crew (divers, escorts, players) in the
  cone of the round's whole flight. Reach comes from the content: pulse laser 100 m, coilgun and railgun 100 m, chaingun
  about 72 m; flak and depth charges are never extended. Bosses only in a boss fight, not below half ammo with no spares,
  the railgun only at threat 2 or more. One line per fight: `[CWP 射界] 遠距開火 N 次（最遠 X 公尺）、遠距停火（瞄準未穩）M 次`.
- **CPR runner** (`<Resuscitation runner fetchwithin callwait>`): a lone rescuer no longer stops CPR to fetch adrenaline
  from a cabinet. A free crewmate brings it (straight from someone who carries one, in a fight too). When a runner would
  be much slower or nobody can go, the rescuer fetches it itself if it is near (15 s); otherwise it keeps up CPR, calls on
  the radio, and only goes itself after 20 s with no answer. CPR isn't stopped for a bandage, and a life-saver handed
  over beats CPR's score when oxygen is below 0.
- **Safe scrap, on by default** (`<Empties scrap="safe|spent|off">`, default `safe`): a used-up item goes to the
  deconstructor only if seven rules, read from the loaded content, all hold: used up by its own function; no other way
  out (no refill, no recycle recipe, no recipe taking it at 0 %, no container that tops it up); this deconstructor really
  gives something for it now (vanilla eats it even when nothing comes out); nothing special (alien, medical, weapon,
  quality, precious, player-placed, worn, not empty); never a player's (on a player, or touched by one this round); ours,
  at home, in peace; and checked again at the machine (only this item in the input, nobody using it, not running), else
  taken back and said why. In vanilla that is in practice the empty extinguisher (aluminium back). `cwp_board check`
  prints the list for your mods.
- **Station tanks come home** (`<Empties backevery origintags>`): during the departure recall nothing is taken to the
  other side to be filled; things lent to the other side and filled are taken back within 15 s; bots in the station on
  the recall pick up the sub's tanks and cells on their way aboard; things still on the wrong side at undocking get a
  saved tag (`cwporigin_station` / `cwporigin_sub`) and go home on the next visit. The tag is the only thing 2.21.0
  writes into a save. This fixes the 2.20.7 known issue (station tanks filled on the sub stayed there).
- **The 2.20 claims become leases** (`<Board claims>`): fire teams, damage-control duties, door jobs and the errands
  (escort sorties, station chores, empties, rod trips…) are still chosen by their owners but registered on the board, so
  posts and watches pause for them, an absent holder is replaced, and the journal says so.
- **New bot lines in three languages:** every 2.21 line (board, care, stations, minds, fuel, gaps) is in English,
  Traditional and Simplified Chinese and follows the game's language (`<Speech language="auto">`); the older lines stay
  Traditional Chinese.
- New patches: `AIObjectiveManager.SetOrder` prefix/postfix (minds: the order answer) and `Turret.CrewAIOperate`
  prefix/postfix/finalizer (far fire), both on methods CWP already patched: 112 patches on 86 methods. The
  `AIObjective.CalculatePriority` postfix now ends with the board's executor, and the target filters of leaks, repairs,
  fires, cleanup and rescue keep a warden's vanilla loops inside its leash.

### Switches (old behaviour)
- Everything at once, for the round: **`cwp_board legacy`** (board off, minds neutral with vanilla's order answer, no
  CPR runner, caregivers in 2.20.7's order, no warden, no far fire, `scrap="off"`, no back trips or origin tags, damage
  control ignores players). The next round reads `priorities.xml` again.
- `<Board mode="off">` (or `cwp_board off`): the board and all ~110 free tests back to 2.20.7; `mode="shadow"` (or
  `cwp_board shadow`): computed and logged ("影子：會給 X …"), 2.20.7 decides. One kind: remove it from `kinds`, list it in
  `shadow`, or `cwp_board off <kind>`. `claims="false"`: the 2.20 claims aren't registered. `players="false"`: damage
  control ignores players.
- `<Minds strength="0" orders="vanilla">` (strength 0 is exactly neutral), `<Speech language="Traditional Chinese">`.
- `<Medical caregivers="profile">` (the default), `<Resuscitation runner="false">`, `<ReactorFuel warden="false">` (or
  `cwp_board off fuel`), `<FarFire enabled="false">`, `<Empties scrap="off" origintags="false" backevery="0">`.

### Console
`cwp_board` (open tasks, leases, the backlog line), `cwp_board who` (each member: job, trait, stress, doing now, next,
refusals), `why <name>`, `log [n]`, `check` (the read-only 2.21 checks; prints only failures and `[CWP 自檢] 2.21 檢查：通過
N、失敗 M`), `on|off|shadow [kind]` and `legacy` (this round only), `minds <0..1>`, `trait <name> <trait|clear>` (round-only
override; the save is never touched), `dump` (the board as JSON in `ModConfigs/CrewWorkPriorities`). `cwp_status` has a
board line per bot. New log tags: `[CWP 工作板]`, `[CWP 交班]`, `[CWP 人手]`, `[CWP 名冊]`, `[CWP 心智]`, `[CWP 性格]`,
`[CWP 自檢]`.

### Known issues
- Nothing tested in the game or on a server; the board path, the warden, far fire and the CPR runner have never run in a
  round. Look at the `[CWP 自檢]` line about 60 s into your first round, and use `cwp_board legacy` if something is wrong.
- Board: a hand-over before the break (relief) exists only for the watch and the warden; the hand-over line has no
  overlap seconds. The small-crew agenda is advice only (`cwp_board who`, the backlog line). Walking times use a fixed
  speed, and a known hostile adds time only in the start and end rooms. Sealing, pumps, repairs, power and the other
  damage-control work are still decided by their 2.20 owners (only registered as leases); fire containment and coming
  aboard from a site keep their own free tests (they are reflexes).
- Care: the CPR runner needs only one free hand (2.20.7's rule); a refused carry lease never stops a drag to air; the
  "player is treating" test is coarse (a treatment in the last 3 s within about 2 m).
- Stations: putting the suit on later uses a fixed 90 s lead, not the suit route's own time; a second gunner is
  released about 15 s after leaving (was 20); the helm's choice ignores helm skill.
- Minds: lease outcomes don't feed a bot's confidence; relief is only proposed by the watch and the warden; a refusal
  doesn't ask cover for whoever goes instead; no thanks or chatter lines yet.
- Warden: in danger the early swap only loads the rod in hand if it outlasts the critical one (otherwise the lease is
  released and 2.20.7's swap fetches the fullest); an overheat surplus isn't moved while a warden holds the reactor; the
  relief is named by the warden's own cost, but the board may give it to another bot; the far refusals have no summary
  line; no trait-coloured fuel lines yet.
- Far fire: the hit rate, the 0.6 drag guess and how often the steady-aim rule holds fire are unverified; the per-fight
  line comes 20 s after the last far shot.
- Station tanks: not crossing during the recall, taking the sub's tanks along and the console line have no switch; a
  crossing already under way when the recall starts still finishes (the tag brings the item back next visit); the tags
  with Home & Harbor's station are untested. In a round away from home a tag only keeps a station thing from being
  scrapped, recycled or used as an ingredient; fuel, storage and restock use it as the sub's (as 2.20.7 did).
- The older bot lines are still in Traditional Chinese only.

## [2.20.7] - 2026-12-09

From the user's last play session: escorts got stuck; medical care was too slow for passengers and for the people of
our own station (three people who weren't crew died, and a rescued survivor in cardiac arrest was dragged to a surgery
that never happened and got no CPR); things were stored all over the sub; nobody looked after the home; empty tanks and
spent rods piled up instead of being recycled as a daily routine; the turret watch was slow and didn't move to a turret
that could see the threat; gear swaps failed and pockets filled up with things nobody needed; leftover fuel rods were
never used up (always a new one).

The answer is not one more special case per feature. What every feature touched without an owner now has one: the
bot's inventory (a carry ledger: who wants each carried item, and why), item homes (`Storage.HomeFor`: one home per kind
of stock, asked by every put-away path), the exit for empties (`Empties`) and the turret seats (one planner). Each
managed trip also records why it ended (`Managed.EndOf`), so a failure is judged by what really happened.

**Tested: no.** Each part passed check-all (four builds, binding check, structure, lint; now 110 patches on 86 methods)
and brought a smoke check that runs in `cwp:selftest` on the real content, sub and crew of a round. Nothing was run in
the game or on a server, and the new smoke checks have never run in a round. Every change has an old-behaviour switch.

### Added / changed
- **Escorts don't get stuck** (`<Sites siteidle holdsteer outsidedoors>`, `<Escort dismisshome airfirst scooteron
  scooteroff scooterhold scooterhatch asideclear asidemax>`, `<Trail settle>`, `<SuitChoice keep>`): a bot dismissed in
  a wreck or ruin, or idle there for 9 s, comes aboard (a player's own shuttle or drone isn't a site). Following into a
  site from the water has one steering owner (vanilla while it has a path, CWP otherwise), and the site's closed doors
  are opened from outside. The kit no longer loops on items no cabinet takes: for the spare tank, one stray item goes
  into a plain container in the room (never a fabricator's or deconstructor's input) or onto its floor. One scooter rule
  with a hold time for every bot; stepping out of a player's line of fire only when really in it, 5 s at most; coming
  aboard ends in a proper room, not the hatch shaft; a chosen suit is kept after an interruption.
- **Passengers and our station's people are patients** (`<Passengers dispatch airlife mission>`, `<Rounds passengers>`,
  `medical.xml <Treat reusable>`): one definition of who is a patient and who is urgent for all of medical care
  (`Patients.Kinds.cs`, `Patients.Urgency.cs`; there were about 15). Passengers and dwellers enter the crew's
  "known → dispatched" flow, ward rounds and forecasts include them, someone down or with an acute vital sign is urgent,
  and nothing is kept back "for the crew" from them. Reusable devices (defibrillators, AED, AutoPulse, Ambu bag) are
  never rationed. Dwellers now get full care by default. A mission's people (escort passengers, abandoned-outpost
  hostages, NTCS Mission Expansion survivors) get everything.
- **Resuscitation** (new `<Resuscitation cpr lifefirst watch mission holdguns>`, `<Surgery outsiders arrestfirst>`,
  `<Triage arrest>`, `<MedReport outsiders>`, `<Awareness playercalls>`, `<Speech ownlines>`, `<BuddyAid awake>`):
  someone in arrest is treated where they lie, not dragged to a bed for an operation (a breathing-only arrest on a
  ventilating bed still gets its surgery). The rescuer does CPR whenever vanilla wouldn't (nothing within reach to give,
  or about to hand over a bandage first) and gives life-savers (adrenaline, defibrillator…) before anything else,
  fetching them if needed; Neurotrauma's manual defibrillator treats an arrest and stands in for a missing AED.
  Passengers and dwellers are operated on like the crew. If nobody acts for 10 s the console and radio say why; their
  deaths are reported; the forecast counts an arrest down; a player's call for first aid reaches a medic; a rescue
  mission's start names what to take; a medic saving someone isn't sent to a turret; an awake dweller short of air gets
  a mask.
- **Storage: one home per kind** (`<Storage homes gather moves idlescan refillcheck workshop>`): each kind of stock
  (medicine, diving and oxygen, rods, cells, weapons, ammo, tools, materials…) has one main cabinet per place (sub, our
  joined station), kept by a saved tag; `cwp_storage home <kind> <id>|auto` overrides it. Every put-away path (tidying,
  floor sweep, reshelving, carry-back, suits, weapons, precious tools, ammo) asks `Storage.HomeFor`; with nowhere to put
  something a bot keeps it instead of letting vanilla stuff it into a suit, a gun or a crate. Quiet times gather
  scattered stock into the main cabinet without back-and-forth. A refill shelf counts only when it really refills (a
  charged cell on an unpowered dock is still a fresh cell). `cwp_storage` lists the main cabinets, `cwp_status` the share
  in them (`主櫃集中`).
- **Home upkeep** (new `<Upkeep>`): docked at a friendly outpost or our station, worn devices are topped up (below 95 %;
  vanilla leaves anything above 80 %), one bot each, at most two; an engineer or mechanic walks an upkeep round every
  10 min and logs what needs repair, refuel or emptying; the station's spares are restocked from the sub above the sub's
  own keep. `<Refuel>`: oxygen at 50 %, ethanol by time (90 s ahead, the emptiest spare still worth it) instead of at
  25 %, a top-up before leaving (60 % / 50 %), a re-check at the machine. The reactor swap waits for the recycle line.
- **Empties as a daily routine** (new `<Empties enabled recycle scrap bin interval priority cross batch>`): one exit for
  spent oxygen tanks, cells, fuel rods and welding or fuel tanks: a working shelf of its own place, a shelf of the other
  place when its own has none, the fabricator's recycle recipe (read from every mod, several at once, never below the
  sub's keep of a material), else the empties bin of its place (one plain cabinet by the workshop; recycle-kind empties
  wait there too). Every 10 min a routine clears pockets, floors, dead shelves and cabinets, one trip at a time; tank
  and cell swaps, refuels, rod swaps and tidying hand their empties over. A failed one waits 10 min, whoever sends it.
- **Fuel rods: leftovers first** (`<ReactorFuel leftovers minleft burndown putaway wait burnup>`): any rod with fuel
  left counts, the most used one that lasts first (the heat doesn't depend on what is left), but not one so low it is
  due again at once. On automatic control with a free slot a second rod goes in beside the old one, which burns to 0;
  otherwise one for one at the recycle line (about 10 %). In quiet times leftovers aboard (pockets too) are burnt up one
  extra rod at a time and burnt-out rods taken out; what comes out is put away by the bot that took it.
- **Turret watch: one planner** (`<Gunnery plan planhold switchcost sectorhold second>`): the lead enemy is the one that
  reaches the hull first, and "can aim" is the turret's own arc at the predicted point. The watch keeps its turret while
  it covers the lead, else moves to the nearest free one that does; a better gunner goes to a second covering turret
  instead of standing the seated watcher up; battle stations are one seat assignment for all gunners and turrets,
  applied as differences, and the watch stays put as a post. Seats and the lead have a hold so nobody is moved back and
  forth; one line per fight counts the moves and the seconds from sonar to a seated gun.
- **Carry ledger** (new `<Carry ledger grace unequipped free summary>`, `cwp_carry [name]`): every item put on a
  managed bot is recorded; tasks, escorts, armory issues, precious tools and gifts claim what they need, and tidying
  gives back what nobody claims, bags included. Equipping frees the slot first (packing into a bag), vanilla's "put it
  back on later" list lets go after 60 s, and each bot has one locked sidearm (`<Sidearm lock margin>`) that changes
  only when lost, broken, out of ammo or clearly beaten twice in a row.
- New patches: `AIObjectiveManager.SetOrder` (escort dismissal), `AIObjectiveRescue.GiveTreatment`,
  `ApplyTreatment` and `OnAbandon` (CPR, who gave what, CPR after a failed fetch), `AIController.TakeItem` (freeing the slot), `AIObjective.CalculatePriority`
  (overhaul). Nine smoke checks in `cwp:selftest` (see TESTING).

### Old behaviour
`<Storage homes="false">` (and `gather="false"`), `<Carry ledger="shadow">` (logs what it would return) or `"off"`,
`<Sidearm lock="false">`, `<Empties enabled="false">`, `<Gunnery plan="false">`, `<Upkeep enabled="false">`,
`<Refuel oxygen="35" fuel="25" fuellead="0" leaveoxygen="0" leavefuel="0">`, `<ReactorFuel leftovers="false"
burndown="false" putaway="false" wait="false" burnup="false">`, `<Passengers dwellers="air" dispatch="false"
airlife="false" mission="false">` (the default for dwellers is now `care`), `<Rounds passengers="false">`,
`<Resuscitation cpr="false" lifefirst="false">`, `<Surgery arrestfirst="false" outsiders="false">`, `<Triage
arrest="false">`, `<Sites siteidle="0" holdsteer="false" outsidedoors="false">`, `<Escort dismisshome="false"
airfirst="false" asideclear="false" scooterhold="0" scooteron="500" scooteroff="500">`, `<Trail settle="false">`,
`<SuitChoice keep="1">`.

### Known issues
- Nothing tested in the game; the new smoke checks have never run in a round. Run `cwp:selftest` (or watch the console
  lines named in `priorities.xml`) in the first session.
- Turrets: the planner seats a gunner at a turret that can aim, but vanilla still picks its own target and only fires
  within the turret's AI range (35 m); one lead enemy outside battle stations (watch plus a second gunner); walking time
  is estimated at a fixed speed.
- Fuel rods: with no free slot or on manual control, the rod is still pulled at the recycle line and recycled when the
  reactor can't take one more (up to about 10 % lost); a bot operating the reactor removes rods vanilla's way; station
  reactors aren't managed; switching to manual turns small leftovers into spent rods.
- Resuscitation: a lone rescuer stops CPR while fetching adrenaline (no split between two helpers yet); something in a
  locked cabinet can still make vanilla's fetch fail and retry; the forecast keeps blood pressure and blood loss fixed.
- Carry ledger: Loadout, the medic's medicine, deliveries and job items still keep through `Tidy.KeptWhy` (the fallback,
  with reasons); spare magazines beyond `<Sidearm ammo>` are now given back; mod clothes no bag takes are still dropped
  by vanilla; that the gift tag survives a campaign save is unverified.
- Empties: scrapping is off by default (`scrap="spent"`), so 0 % items without a recipe go to the bin; station tanks
  refilled on the sub stay there if the sub leaves first, and were **not** taken back on the next visit (the record
  lasted only the round; fixed in 2.21.0 by saved origin tags); empty tanks in cabinets wait
  there while no shelf anywhere has room; deconstructor output isn't collected.
- Storage: when no cabinet takes an item, vanilla's unequip drops it on the floor instead (watch for piles when storage
  is really full); loot from away goes to the sub first while docked at home.
- Upkeep: the top-up before leaving is only done by bots already in the station; Home & Harbor's connection level still wears devices while docked.
- A dweller dragged aboard the sub stops counting as a dweller. Passengers are now urgent below 50 % (was 40 %).

## [2.20.6] - 2026-12-08

The user asked: "When the sub is docked at home, shouldn't everyone be one community handling the whole station and the
sub, still in an order (the crew puts the sub first, the station starts short-handed so the crew helps), so that all our
settings apply and there is no second set?" This release does that: 2.20.5's separate own-outpost life support is gone,
replaced by one "home" scope.

**Tested: no.** Build, binding check (both targets, all 104 patches), structure and lint (CHECK OK), and pure-rule
selftests only; the rules were also run outside the game against the built DLL and passed. Docking at an own outpost has
not been seen in the game: watch the console for "[CWP 哨站]", "[CWP 收納]" and "[CWP 損管] 哨站".

### Added
- **Home scope** (`<Home enabled stationhands="2" subwatch="2" linger="10" recalldwell="8" reserveoxygen reservefuel>`,
  `Crew/HomeScope/`): while the sub is joined to the crew's own outpost, both are one home. Fire fighting, leaks, doors,
  damage control, alarms, senses, medical care (first aid, rounds, standby, surgery, blood bank), supplies, repairs and
  refuelling cover the station with the same settings. After undocking only life support (air, oxygen and fuel swaps,
  taking people to air) looks after crew left in the station.
- **Order:** people in danger come first wherever they are; ordinary work in the station waits until the sub has no open
  work of the same kind. At most `stationhands` bots do ordinary station work (no cap when the sub is quiet) and
  `subwatch` stay aboard; a fire, damage-control escalation or boarders on the sub release station work, last in first out.
- **Ownership** (`Logistics/Ownership/`): every item remembers whether it is the sub's or the station's. Stowing, floor
  sweeping and reshelving never cross the dock (the 2.20.3 bug can no longer happen), and things left on the wrong side
  are carried back. Crossing is allowed only to save a life (a mask for someone suffocating, medicine for a waiting
  patient) or for a critical shortage (no spare for an oxygen machine feeding an occupied room); the station keeps
  `reserveoxygen` 3 tanks and `reservefuel` 2 fuels except for rescue. Vanilla load/refuel tasks no longer cross either.
- **Refuel** (`<Refuel enabled station="true" sub="critical" …>`): 2.20.5's station oxygen and fuel upkeep is now a
  general module for station and sub; sub machines by default only when an occupied room's air is failing. Old
  `<HomePort>` settings are still read and mapped.
- **Station dwellers** (H&H): not commanded by CWP, but they count as people (their room running out of air counts as
  occupied) and get a mask or a drag to air when suffocating (`<Passengers dwellers="air">`, or care/report/none); a
  dweller who sees a fire, a breach or someone down tells the nearest crew member.
- **Departure recall:** with sub and station joined, a player at the helm for 8 s calls the crew aboard; station
  property (a worn station suit too) is left in the station; a life-critical station job gets up to 60 s. Leaving the
  helm for 15 s cancels it. A station fire is a notice, not a stop.
- New profile condition `when="home"`.

### Fixed
- Turrets no longer fire at creatures inside the crew's own docked outpost; other docked outposts as before.

### Known issues
- Nothing tested in the game. Watch: the arrival report, the dispenser swapped before 35 %, no "[CWP 收納]" line moving
  things across the dock, the recall at the helm and its release.
- Fetching a specific item (weapon ammo, transfusion gear, fabricators) still needs the bot on the sub side (vanilla
  searches only the side the bot is on); station deconstructors are not used.
- Products left in a station fabricator during a recall stay there.
- 2.20.5's known issues still apply.

## [2.20.5] - 2026-12-08

Ten requests from the user, plus one urgent one: at their own Home & Harbor outpost nobody swapped the oxygen or refuelled
the generator, and they ran out of air in their own station.

**Tested: no.** The user asked to keep testing for real play. This release had the build, the binding check (both
targets, all 102 patches), the structure and lint checks (CHECK OK) and the pure-rule selftests only; the rotation,
ban-list, derivation and content-fix rules were also run outside the game against the built DLL and all passed. None of
what follows has been seen in the game yet.

### Fixed
- **Own-outpost life support** (new module, `<HomePort enabled oxygen="35" fuel="25" air="40">`, `Logistics/HomePort/`):
  CWP turned off vanilla's refuel task and, since 2.20.3, an outpost isn't our sub, so 31 oxygen tanks sat in the station
  while its only dispenser ran dry. Now, at an outpost on the crew's team only (never an NPC outpost), while the sub is
  docked or crew are inside: when an oxygen machine is below 35% or empty within 120 s, or a generator is below 25% fuel,
  the nearest free bot fetches the fullest suitable spare (the station's first) and swaps it in, stowing the old one;
  never welding fuel or incendium. With people in a room below 50% oxygen, or the source about to run out, its priority
  is just under the reactor refuel. Radio and console "[CWP 哨站]" warnings below 40% air in a room, a report on
  arrival, and a departure warning when fewer than 3 oxygen spares or 2 fuels remain.
- **Suffocating crew are taken to air** (`BuddyAid.ToAir.cs`): first aid used to stay where the patient lay and gave no
  mask, and at the outpost nobody counted as a helper. Now a mask first, otherwise a drag to a connected room with air
  (the sub, or a station room at 60% or more). This part works without the DLC.
- **Neurotrauma treatment coverage** (`medical.xml`): internal bleeding operated from 12, also awake; needle only from
  pneumothorax 15 and tamponade 5; blood packs 45 → 40; no saline or Ringer above blood pressure 110; new rows for ice
  packs, acidosis and alkalosis, traumatic shock, alcohol withdrawal, husk infection, and stroke, burn, deep-wound and
  limb-fixation operations; one tourniquet only; several false declarations by mods cancelled. New vital signs: blood
  loss, arterial cuts. Not done: hard-mode aorta, hypertension drugs, propofol, dialysis, transplants, amputation.

### Added
- **Ward rounds** (`<Rounds>`) and **medicine stock** (`<Medical chains salvage>`, medical.xml `<Salvage>`): in quiet
  times the medic visits every crew member; when medicine runs short the medic deconstructs spare items, fabricates, and
  collects the products.
- **Watchful waiting** (`<Watch rise hold recheck players reserve>`, medical.xml `<Watch>`): minor wounds are watched for
  their trend and treated only when they grow, time runs short or they stop healing; the last dose is kept for those who
  need it.
- **Ineffective treatments** (`<Medical learn foreignweight settle>`): an item that did nothing twice for an affliction is
  not used for it again that round; other mods' unproven claims rank below proven items.
- **Other mods' medicine without declarations** (`<Medical derive derivedweight>`, medical.xml `<Derive>`,
  `cwp_meditems`): CWP reads the item's effects and works out what it treats, ranked below declared items; weapons,
  explosives, poisons, items whose buffs outweigh the benefit or that leave a permanent effect are not used.
- **Ban list** (medical.xml `<Ban item store loot>`, `<Bans>`): bots don't use, fetch or make a listed item; stores don't
  sell it and the level doesn't spawn it. Empty by default.
- **Turret watch rotation** (`<Gunnery shift="480">`, `<Profile watch>`): everyone takes turns, by watch time over their
  share (medic 0); busy bots are skipped and someone stands in; on contact the best gunner takes over, and the rotation
  resumes after 60 s of quiet; at a change the old watcher stays until the new one is seated. Security officers also
  load turret ammo.
- **Other mods' clothing repaired** (`<ContentFixes wearables extinguisher skillaliases>`, `cwp_compat`): protections
  written in the wrong list (Abyss Combat Engineer and Project Assistant radiation, HaloWeapons concussion…) and misspelt
  skills (`medic` → `medical`) are corrected on load; Enhanced Immersion's extinguisher gets back its effect on burning
  people. Each repaired item is named once in the console.
- **Docs:** `docs/MOD-ITEMS.md` (and `.zh-TW`) explains how CWP uses other mods' weapons, medicine, gear, tools, fuel and
  cells, with checklists for mod authors and players.

### Known issues
- Nothing was tested in the game. The outpost matters most: search the console for "[CWP 哨站]".
- On a one-turret sub the turret is unmanned while the new watcher walks over at a shift change.
- The clothing repair leaves alone: a mod overridden by another (Abyss's exosuit over Better Exosuit), missing tags,
  recipes, sprites, descriptions; also Neurotrauma's head fall-damage sign and EK Utility Mk-I's slowdown. Abyss diving
  masks don't supply air from an EK rebreather.
- As before: nobody guards against a hostile outside a breach; `burn reactor order` loses a bot to pressure.

## [2.20.4] - 2026-12-07

From a third session: three guards with the captain mining 80 m from the sub; one was poisoned by a bite and stopped
breathing. The other two "treated" him in the water for 40 s; the captain dismissed the escort orders to go on mining and
both swam home. The captain dragged the casualty in himself and kept hold of him; vanilla's first aid gives a patient up
while a player holds them, so the medic's started and stopped eleven times. A minute later he was dead, and the medic's
next line was "nobody is seriously ill".

**Hardly tested** (the user asked to leave testing to play): the selftest (529 of 529) and one run of `escortmate`. That
run failed and showed that with two guards out and one down the other never drags; fixed, not run again. Everything else
has been compiled, bind-checked and covered by pure-rule selftests only.

### Fixed
- **What can't be treated in the water is dragged at once** (`AIObjectiveEscort.Casualties.cs`): someone down in open water
  and not breathing doesn't count as treatable there (CPR takes a floor): 3 s, not 40; the last escort leaves the charge
  for a dying mate; a dying mate is pulled out with hostiles near.
- **Scooters while towing** (`Scooters`).
- **Dismissing an escort doesn't abandon a casualty** (`OutsideRescue.PickRescuer`): a bot already out there and only
  heading home takes the downed along.
- **Ranges**: outside rescue 50 → 150 m, reinforcements 60 → 150 m, and reinforcements may be bots already out there.
- **Fading warning** (`WarnFading`): someone about to pass out with nothing in the party to treat it: called on the radio
  with who, what, how long and how far home.
- **First aid while a player holds a downed patient** (`FirstAidRules.Held.cs`).
- **Deaths are reported** (`MedBrief.Deaths.cs`) with the cause and the last state; no all-clear for three minutes after.

### Added
- **Fire discipline** (`<CloseCombat discipline="true" minhit="0.15">`, `CloseCombat.Discipline.cs`): no shot unless
  enough of the cone lands on the enemy (except within 2.5 m or when it has hold of the bot); automatic weapons fire in
  bursts by skill (3 rounds / 0.75 s to 6 rounds / 0.35 s).
- **Danger avoidance** (`<Dangers>`, `Exploration/Hazards/LevelDangers.cs`): the level's own triggers that hurt people, and
  spots where one of ours was hurt out there by something with no attacker, are steered round.

### Known issues
- As in 2.20.3. Almost nothing new here has been seen working: towing speed with a scooter, who takes over after a
  dismissal, first aid beside a player, how the discipline feels with modded weapons, whether the avoidance pushes bots
  off where they have to go. The "bots kept hitting spikes" of that session left no trace in the log (damage without an
  attacker wasn't logged), so the avoidance is built on a guess; from this version such damage is written to the console.
- Planned for 2.20.5: the medic keeping stock by deconstructing and fabricating, ward rounds, a full check of
  Neurotrauma's afflictions against the treatments and stop-gaps, and timing treatment by the trend.

## [2.20.3] - 2026-12-07

Five things from the same session's log, and the user's remark on 2.20.2: "won't just holding fire get me killed by the
monsters? The NPC could move to avoid it."

**Tested** (dedicated server without players, K-01, Neurotrauma CS 2.0.18, nine bots, runs 148–151): selftest 520 of 520 (run 148; on run 150 519 passed and the "stretcher to the bed" check failed, see the known issues).
`operate pneumothorax awake` passed 7 of 7: the patient walked to the bed, the medic gave a painkiller first (overdose 15
at most), cut after 36 s, drained the pneumothorax and closed up. `escortdown` passed 7 of 7 (354 shots, no friendly hit,
the drag started in 1 s, the charge was inside in 19 s). `operate pneumothorax`, `operate cavity`, `medrules` (67),
`minecover cover` and `recharge` (one cell swapped) pass.
Performance (same map, nine bots, 200 s each): 15.1 → 5.5 ms a second overall; "work scheduling and restocking"
9.5 → 2.2 ms a second, calls over 8 ms 77 → 1.
Fixed while testing: on run 148 the patient already stood at the bed and nobody operated (the second cause fixed here);
the paralysis `escortdown` picked differed from round to round (the test's own fault, now fixed).

### Fixed
- **Guards move to where they can shoot** (`AIObjectiveEscort.Formation.cs`): the longer a crewmate (the one escorted,
  mostly) is in a guard's line of fire, the farther ahead and out its place moves, up to 3.3 m ahead of the charge and
  3.5 m to the side: the charge is then behind the muzzle. It used to move out sideways only.
- **Conscious patients with a pneumothorax or tamponade get their operation** (`medical.xml`: `awake="true"` on `drain`
  and `tamponade`; `Surgery.Walk.cs`): a needle only holds a pneumothorax around 15, drainage is the cure. A conscious
  patient walks to the bed and waits; one already standing at the bed now counts as waiting for surgery too (it didn't,
  so the medic never cut).
- **A docked outpost is not our sub** (`WorldState.IsCrewSub`): an outpost on the crew's own team is no longer tidied,
  swept, restocked from, or searched for suits and cells (in play bots carried the station's goods aboard and stowed
  the sub's oxygen tanks in the station).
- **"Won't treat …" no longer floods the console** (`RescueGate`): once per patient and reason for the whole crew in
  five minutes.
- **Items that can't be stowed** (`FloorSweep`): a kind that failed three times last round gets one try in the next;
  a trip given up at once counts as three and says so.

### Performance
- With nine bots CWP's share of the server went from about 15 ms to about 5.5 ms a second, and calls over 8 ms from 77
  to 1 in 200 s. `Recharge.CellContainer` went through every item prefab for every container (now once per kind of
  item); `Armory.AmmoSupply` and the sidearm search went through every item aboard per bot and kind of gun (now one
  shared list). `cwp_perf` lists the parts (`Perf.Part`).

### Known issues
- As before: nobody guards against a hostile outside a breach; `burn reactor order` loses a bot to pressure; the
  selftest's "stretcher to the bed" check fails from some starting positions; the `guards` scenario is out of date.
- The outpost rule has its selftest only: no docked outpost was tested (the sandbox has none). The guards' move was seen
  in the log and the evacuation scenario still passes; how much shorter a guard is held up was not measured.

## [2.20.2] - 2026-12-07

From the second session of the same day: the captain (the player) went out on a scooter with one guard carrying a
submachine gun and met eight fish. The guard had just said "you are in my line of fire"; four seconds later a burst hit the
captain in the head from 1.4 m, which with Neurotrauma put him down at once. The guard then "cleared the hostiles first"
while the captain bled out beside it for 68 s. Four of the crew were standing by aboard and nobody came out; the medic had
been sent to a turret.

**Tested** (dedicated server without players, K-01, Neurotrauma CS 2.0.18, runs 141–147): selftest 516 passed, 1 failed (six bots; 508 of 508 with four, see the known issues).
`escortdown` passed 7 of 7 twice: with the charge 1.4 m beside the guard the guard fired 289 / 351 times with no friendly
hit; after the charge went down the drag started in 1 s, a reinforcement was sent in 1 s, and the charge was inside in
18–20 s; the medic never held a turret post. `escortdown off` (the control): nobody is sent, the guard starts dragging
after 52 s when its rounds are gone, and the charge isn't home within 140 s. Regression: `minecover cover`,
`radiation nomeds`, `ntcare infection`, `operate ribs`, `medrules` (67), `escape`, `breachorder ballast threat` pass;
`breachorder ballast threat outside` is still 2.20.0's known issue (two checks fail, as on run 136).
**Not reproduced**: the control (the old rules) didn't hit the charge in this scenario either, so the very round that hit
the player wasn't reproduced; what changed are three gaps found in vanilla's code and the logs (rounds fired from the held
key without a check, an accepted chance that applied to players too, a cone checked for 15 m only), two of which (the
stray round, the turret) did happen in testing before they were fixed. The `guards` scenario is out of date (its guards
have no suits, and the air rule sends them home first); its result this time means nothing. What a human player changes
has to come from play.

### Fixed
- **Shot gate** (`<CloseCombat gate="true">`, `Combat/CloseCombat/CloseCombat.Gate.cs`): vanilla's
  `AIObjectiveCombat.UseWeapon` holds the Shoot key down as well as firing, and the character's own update fires the held
  gun from that key on the next frame (most rounds of an automatic weapon leave that way) with no friendly-fire check; a
  bot stunned by a bite gets no AI update, keeps the key, and fires wherever the gun points when it comes to. Every round
  is now checked as it is fired, and a held key with no fight behind it fires nothing.
- **No chances** (`playerrisk="0"`, `closerange="300"`): with a player, the one escorted, someone down or badly hurt, or
  anyone within 3 m of the muzzle in the cone, nothing is fired. `risk` (the accepted chance per second of hitting a
  crewmate) now only applies to able bots further away, and its default goes from 0.1 to 0.05. Players get twice the
  berth; crewmates within 5 m are no longer put to vanilla's sight check (its answer is cached for a second).
- **Length of the cone**: out in open water crewmates are looked for as far as the round flies (60 m at most); it was 15 m
  past the enemy (in testing a stray round hit a reinforcement 34 m off).
- **Turrets** (`turretmargin="250"`): bot gunners hold fire while one of ours out in the water is within 2.5 m of the line
  or the landing point (in testing a pulse laser burned the guard beside its target).
- **Evacuation** (`<Escort evacuate="true">`): with the one escorted down and hostiles still at them, guards clear for 6 s
  at most (2 s when the casualty is dying); against three or more, or with nobody left who can fight, the drag starts at
  once. Whoever can't fight drags, the others cover; the dragger isn't pulled back into a fight, and the drag isn't
  dropped because a hostile is near.
- **Reinforcements** (`<Escort reinforce="true" reinforcements="2" keepaboard="1" reinforcerange="6000">`,
  `Escort/Order/Escort.Reinforce.cs`): when someone is down out there with hostiles around, or the hostiles are three or
  more and over twice those who can fight, the crew sends armed hands out on its own (never the medic, one stays aboard,
  within 60 m of the sub) with a tank, a gun and rounds only. It is a plain objective, not an order: nothing is saved
  with the campaign, a player's order replaces it, and it ends when the casualty is aboard. The gunners are asked to
  cover. Also for someone down in the water with no escort (the outside rescue waits for hostiles to leave).
- **No medic at the turrets**: battle stations and the turret watch take the medic only with no other hands and no
  serious patient; a medic at a turret leaves it when one comes up. (In that session the medic was posted five times with
  four to seven hands standing by and two pneumothorax patients waiting.)
- **Vital signs no longer flap**: a patient off duty because a sign was rising stays off for 90 s after it last rose.
- **Missing medicine** is only reported for items tagged medical or chem (no more "no Beer aboard").

### Known issues
- From 2.20.0: nobody guards against a hostile outside a breach; `burn reactor order` loses a bot to pressure.
- Seen in the same session, not handled yet: a pneumothorax marked "needs surgery" got a needle only; docked at an outpost,
  bots took items from the outpost's cabinets and stowed the sub's oxygen tanks there; about 450 lines of "won't treat …
  nothing usable" in one session; items that don't fit any cabinet are retried every round; "work scheduling and
  restocking" took 118 ms once.
- The selftest's "stretcher to the bed" check fails at the start of a six-bot round (that bot has no path to the bed at
  that moment) and passes with four; unrelated to this version.

## [2.20.1] - 2026-12-07

From a real session (campaign, K-01, Neurotrauma CS 2.0.18 and about 80 mods): "nearly the whole crew was dying and
nobody said of what". The captain brought an EK Mods *Incendium Fuel Rod* back from a wreck and stored it in a cabinet
in engineering. That item's effect is "always, everyone within 1.25 m: radiation sickness +2 a second", and vanilla
applies an item's Always effects wherever it is, a cabinet or a bag included. The crew stowed loot in the cabinets next
to it 119 times in 25 minutes. Neurotrauma's radiation sickness takes no vitality, shows no icon, fades 0.02 a second,
damages lungs, bones and organs above 25 and causes seizures from 50 (ten seconds out cold, again and again). There was
no antirad aboard; the one bottle of another mod's pills was carried around as clutter. The medic ran to every seizure,
had nothing to give and left; 187 console lines said "nothing usable", and the captain was told nothing.
Not caused by the mod updates of that morning: radiation sickness is the same code in Neurotrauma 2.0.14h1 and 2.0.18.

**Tested** on a dedicated server without players (K-01, Neurotrauma CS 2.0.18, runs 138-140): all 498 self-test checks
pass, and so do `radiation`, `radiation nomeds`, `radiation off`, `breachorder high beam|water|outside|none`,
`ntcare infection`, `operate ribs`, `bed breath`, `breachorder ballast threat`, `escape`, `minecover cover` and `medrules`
(67 checks). `breachorder high foam` can't be set up on the K-01 (no dry room high enough) and wasn't run. Three things
were fixed during these runs: the outside weld went round the sub's bounding box and never reached the spot outside the
breach; the medic's standby ended every time a patient fainted, and blood typing and tidying took it for walks; the
`radiation` scenario needed five bots (four will do now). Known issues carried over from 2.20.0: a hostile outside a
breach isn't guarded against, and `burn reactor order` loses a bot to pressure. Anything with human players aboard
needs reports from real play.

### Added
- **Radiation sources aboard** (`<Hazards aboard="true" dose="50">`, `Exploration/Hazards/Hazards.Aboard.cs`): an item
  whose own Always effect irradiates whoever is near, wherever it lies (found by what it does). Once someone's
  radiation rises within its reach the crew knows it: said on the radio once (the item, the room, the cabinet or who
  carries it, "take it apart or throw it out"), every bot goes round it, stops at its edge and drops the trip after 8 s,
  nothing is stowed into containers in its reach, and a bot standing in it leaves (`AIObjectiveLeaveHazard`). Only a job
  with a clock goes in: a player's order, an escape, and for bots below `dose` radiation a fire, a fight, someone down,
  damage control in a crisis. Whoever wears gear that takes nine tenths of it isn't kept out. A rise nothing explains
  (three seconds in a row) makes a learned place for `memory` seconds.
- **Radiation sickness and repeated fainting as vital signs** (Neurotrauma): serious from 25 (the medic looks), critical
  and off duty from 50 or while it rises; passing out twice within five minutes with vitality left is critical too.
- **Medical report** (`<MedReport>`, `Medical/Briefing`): the medic says a diagnosis the first time it is with a patient
  ("確診：X 輻射病 101（缺消輻靈）、肺損傷 62（用 …）"), radios the crew's state when it changes materially (at most every
  `gap` seconds, again every `interval` while someone is serious), and says once per missing item how to get it (the
  recipe with what of it is aboard, a store). Console command `cwp_medreport`: the full list, and said now.
- **The medic stands by** while a serious patient can be given nothing: by the treatment bed, or the worst patient
  without one, instead of wandering, blood typing or tidying (`standby`); making and fetching medicine still come first,
  and patients that can be treated are treated, after which it comes back.
- **Light duty**: a bot off duty by its signs alone that nobody can give anything goes back to its own jobs after 45 s
  (still no helm, turrets or dispatch), and returns to the medic as soon as something for it can be had.
- **Borrowed medicine**: what a caregiver needs and only a crewmate carries is asked for (`<Lending>`).
- **A dose that still works isn't repeated**: an item whose own lasting effect is running on the patient and covers
  what it is for is not given again (vanilla looks 10 s ahead; a 120 s medicine was given every 2 s).
- **Neurotrauma contract check**: at the start of a round CWP checks every member it reads by reflection, the settings
  it reads, the ids of the vital signs and medical.xml's ids, and prints `[CWP 相容] Neurotrauma 2.0.18：… 都對得上`, or
  one red line per problem with what it costs; a version newer than the one checked (2.0.18) is noted.
- medical.xml: antirad for radiation sickness (from 25; two in the kit, made by the medic when the ingredients are
  aboard), a procedure note for radiation.
- Dev harness: `cwp:scenario radiation [nomeds|off]`, and self-test checks for all of the above.

### Changed
- A Neurotrauma seizure's ten seconds out cold is no reason for a medic to run there with nothing to give, and isn't
  "passing out soon".
- The "nothing usable" line names what the patient has and what is missing.
- "Not aboard: …" names the most effective missing item first (it used to follow the list order and named a beer).
- In wrecks an Always source inside a cabinet is recognised as the item it is, and radiation is never a "mild" hazard.

### Fixed
- "約 5 秒後昏迷" said about someone already out cold: Neurotrauma's unconsciousness marker (a paralysis at its maximum)
  was taken for a paralysis about to peak.
- Neurotrauma 2.0.18: the tamponade is cleared by drainage unless `NT_OpenCloseTamponade` is on (then by opening and
  closing); CWP's table had the 2.0.13 meaning (the other way round), which hid the drainage entry by default.
- medical.xml: alien blood's note (it no longer adds blood loss since 2.0.14; still never used).

### Weld reach (breaches high up in tall rooms)
In play, three small holes in the K-01's reactor room ceiling stayed open a whole session while the bots took turns standing
under them, 34 times. Vanilla decides a welder's reach from a number that adds the arm's length in metres to pixels: 186 px for
the welding tool, while its beam ends about 245 px from the shoulder and only has to touch the wall. A player aiming up seals
such a breach; a bot was stopped by that number.
- Weld reach (`<WeldReach>`): a bot whose path ends under a breach beyond vanilla's reach but within the beam's welds it from
  where it stands (8 s of that without the breach getting smaller counts as a miscalculation).
- A breach beyond the beam is judged once and held for the whole crew, then in this order: swum up to when the water is deep
  enough, waited for when the water gets there within 90 s, a foam grenade in a crisis, someone in a diving suit welding it
  from outside; only then is it left alone, with one radio line saying why and what would work.
- Welding from outside (`AIObjectiveOutsideWeld`): not during a fight, while the sub moves, or with a hostile no turret covers
  within 20 m of the breach; back in for a hostile close by, little air or health, no way there, or no progress. The way
  there is searched round the hull as it really is and the rock near it (`WeldReach.Route`: a 1.5 m grid joined by rays
  as wide as a swimmer, planned again every 3 s); walled in outside, the bot is back within 6 s and says why.
- No welder is sent to a breach whose spot is inside a known hazard (radiation, a discharge coil…) until it has passed (unless
  the room is about to be lost and the hazard doesn't kill).
- A foam grenade is dropped straight under the breach (it had to be within 2 m, so never for a ceiling) and may be used for a
  single breach nothing else reaches (still in a crisis only).
- The weld watch now only handles blocked welds; "held for everyone after two finds, for three minutes" is replaced by the weld reach.
- `cwp:scenario breachorder high beam|water|foam|outside|none`; 19 more self-test checks (WeldChecks).

## [2.20.0] - 2026-12-04

Part 1 of the medical core, from the death analysis of a real session (with Neurotrauma): a crewman shot in the torso
(most likely friendly fire while five bots crowded a ballast tank) got Neurotrauma's abdominal infection, which one dose
of antibiotics cures while it is 20 or less, but nothing told the bots so; it became sepsis, antibiotics were stacked five
doses deep (each one harms the liver, kidneys, heart and lungs), he gave himself mannitol at medical 30 (it needs 60), and
his heart, lungs, liver and kidneys reached 100 while CWP, reading vitality only (84-100 %), said "stable, back to work",
sent him to weld and left him at the helm for 12 minutes; the medic manned a gun, and vanilla refused to treat a patient
running its own "find safety". Also merged: the fourth round of damage-control fixes (after live runs 128 and 129).

Part 2, from the same session (13:40:58 to 13:41:10): six breaches into a ballast tank that only cost buoyancy started
damage control, six and then seven bots were sent to seal them while a monster was in the tank and another bit through a
breach, five drew guns in the tank at once, five of the session's nine new injuries were bots sent there, and that is
where the torso gunshot came from. The causes: damage control started at three known breaches whatever they led to, the
buoyancy job took one hand per breach without a limit, a dispatched job (59.15) outranked fighting intruders (59), nothing
looked at hostiles when sending someone, and vanilla's own limit (nobody joins when more than five others are on the
leaks) was switched off for dispatched bots. Now the seal guard decides who is sent to which breached room, only a few
bots fire at one hostile inside the sub, and the abdominal infection above 20 is operated on.

**Live tests (test server, no players, K-01, 4 bots, runs 135–137):** the self-test passes (475 checks).
- Pass: the four vital-sign cases (abdominal infection, sepsis, organ failure, respiratory arrest in a suit; the control
  with the feature off fails as it should), both light-wound cases, the four escapes (leaving before the first burn), no
  unarmed bots sent into a ballast tank with a hostile in it, the per-room welder cap, the abdominal wash operation, a
  battery brought for an empty scanner, all six meltdown scenarios (no deaths), the suit run, mining cover, operations
  (ribs, artery), the medical rules 67/67; a big fire is now fought by three bots from the corridor and its door is shut.
- Known issues (next version): a hostile outside a breach isn't held back by the seal guard and no cover is asked for;
  in the scenario that forces a meltdown with fire and flooding at once (`burn reactor order`) one bot still got no suit
  and was crushed; an extinguisher was stowed once while the fire burned; a patient taken to the bed sometimes leaves
  its range for a few seconds; two scanner scenarios ran out of their 90 s (the medic types blood first, which is the
  intended order; the limit is too short). Real players and other submarines are untested.

### Added
- **Neurotrauma's vital signs** (`Medical/Triage/Triage.Neurotrauma.cs`, `<Triage vitals="true">`): one classifier by
  affliction id, whatever the vitality. Serious: an organ at 60 or more, sepsis, an abdominal infection, gangrene from 10,
  pneumothorax or tamponade from 5, internal bleeding from 20, hypoxemia from 10, brain damage from 5, a stroke,
  fibrillation, traumatic shock from 20. Critical: an organ at 90, an arrest, hypoxemia from 50, brain damage from 30, a
  ruptured aorta, a heart attack, sepsis from 50. Acute (as urgent as passing out within the minute): an arrest, heart or
  lungs at 99, hypoxemia or brain damage rising over five seconds (not in a room without air: that is for diving gear).
  Off duty: critical, or serious and getting worse. Without Neurotrauma nothing changes.
- **Injury log** (`<Injuries>`): `[CWP 受傷] X ← Y (weapon, limb, afflictions)` for every hit on a crewmate by someone or
  a weapon, throttled per attacker and weapon; friendly fire is marked with what the shooter was doing, how far, in which
  room (the basis for the friendly-fire rules of part 2). Log only.
- **Health scanner choice** (`<Scanner>`): what a scanner is comes from the item (a StatusHUD, head-worn or held, a
  battery slot), not its id. A head-worn one is worn while no helmet is needed; with combat, boarders or a dive a helmet
  aboard goes on and the scanner into the bag; a handheld one is carried and kept charged. Scanner chores rank 21, below
  blood typing and blood-bank draws (22); the scanner never takes the hands; an empty or low battery is brought by an
  idle crewmate (assistants first) before the medic walks for it (`wait`, 90 s).
- **medical.xml:** `upto` (only up to a strength), `medic="true"` (caregivers only), forbids with limits (`id:n` above n,
  `id<n` below n), `<Chronic from>`, and `from` below vanilla's treatment threshold now treats early.
- **Tests:** `cwp:selftest` (the classifier on made-up affliction sets, off duty and back to work, the rescue-target
  override, the forbids grammar and mannitol's gates, the scanner plan, charged versus empty, the empty cell slot; with a
  round and Neurotrauma, antibiotics offered, no second dose, mannitol by the medic only, the report naming the organs);
  `cwp:scenario ntcare infection|sepsis|organs|arrestsuit [off]` and `cwp:scenario scanner helmet|nohelmet|empty`.
- **Seal guard** (part 2; new module `DamageControl/SealGuard`, `<SealGuard>`): once a second every room with known
  breaches gets a verdict, enforced where vanilla asks whether a leak is a bot's target, so it holds with and without
  damage control. Players and bots under a player's order to fix leaks are never limited.
  - *Danger rule:* with a known hostile in the room, or one outside within 4 m of a breach (`reach`), no unarmed bot is
    sent. Inside: nobody seals; one armed bot clears the room first (its fight ranks 59.75, above the dispatched jobs)
    and the room opens again once it is clear. Outside: at most one armed welder, and the turrets are asked for cover
    (`FieldsOfFire.RequestCover`) every second. When the room's clock is under 90 s (`force`), or a dry room has been
    held for 120 s (`maxwait`), armed welders go anyway and the crew calls for help on the radio when there are none;
    unarmed welders go only when the sub itself is lost within 90 s (buoyancy, crush depth, the last dry rooms) and
    nobody armed could go for 15 s (`lastresort`, 0: never). Console: `[CWP 損管] X 不派去 房間：裡面有 敵人（…）→ …`.
  - *Welders per room:* a ballast tank or airlock 1 (2 with the buoyancy at risk), a dry room 2, a room of 25 m² or more
    3, never more than its breaches, one room per welder, 6 ship-wide (vanilla's "more than five others"); a room lost
    within 90 s takes a welder per breach, up to five, whatever its size and the ship-wide number. The rest wait their
    turn; a welder that doesn't go for 12 s gives its room to the next. The dispatch's sealing job goes to those bots
    only.
  - *Buoyancy-only breaches* (ballast tanks, airlocks) wait during a fight or boarding and while anything has a shorter
    clock, unless the sub loses its buoyancy within 300 s (`buoyancyrisk`); and they no longer start damage control by
    themselves.
  - A device or reactor job in a room with a known hostile isn't given to an unarmed bot (unless its clock is under 90 s).
- **Shooters inside the sub** (`<CloseCombat roomshooters crowd crowdrisk toolsdown>`): at most 2 bots fire at one hostile
  inside the sub at a time (the one it has hold of or goes for always may); with 3 or more of the crew in the room the
  accepted chance of a wasted round on a crewmate drops from 10 % to 2 % a second, rounds through a crewmate aren't
  accepted, and a bot that just hit a crewmate (the injury log) holds its fire for 5 s; a welder or cutter isn't used as
  a weapon while a crewmate shares the room (an unarmed repairer backs away, as vanilla does with nothing to fight with).
- **Abdominal wash** (medical.xml `<Operation id="cavity">`, Neurotrauma): above 20 antibiotics do nothing, so the medic
  opens the torso, retracts, uses the antiseptic sprayer loaded with saline (`antibloodloss1`; the medic loads it), waits
  until the infection is gone (Neurotrauma clears it when `caviclean` reaches 100; the suture would clear the wash) and
  closes. The same gates as every operation. `<Operation awake="true">`: a conscious bot with it (seen by the medic's
  scanner) walks to the bed and waits, also with `<Surgery surgery="downed">`. New in medical.xml: `<Do loaded>`, a step
  with both `state` and `cures`, `<Operation awake>`.
- **Tests (part 2):** `cwp:selftest` (what starts damage control, the deferral, the welders per room, the danger rule,
  who gets which room and who queues, the dispatch's sealing and device jobs, the shooters' rule and the crowd, the
  wash's plan and steps); `cwp:scenario breachorder ballast threat [outside] [off]`, `breachorder crowd [off]` and
  `operate cavity`.

### Changed
- **Casualty care** takes a bot unfit by the vital signs off duty at any vitality and never says "stable, back to work"
  while it is; what is left that doesn't get worse (old organ damage, gangrene) is named when it goes back. Steering is
  left too.
- **No duty for the unfit:** the damage-control dispatch, the helm watch and the turret posts and watch skip them, and
  relieve one who becomes so. Their diving suit isn't stowed meanwhile.
- **The medic's first aid** ranks 59.35 with a serious or urgent patient: above battle stations (59.2), the dispatch,
  stowing, crafting and restocking; below the fire team, suiting up, the downed, escaping and the player's orders. A
  serious patient ranks before the merely hurt among the medic's patients.
- **Vanilla's first-aid refusals:** a patient running "find safety" only for its own breath (Neurotrauma's breathing in a
  room with air, no fire or water) or treating itself with nothing that helps is still a target for the medic;
  Neurotrauma's arrests pass the rescue gate (CPR needs no item).
- **The "left over" report** names Neurotrauma's hidden vital signs (organs, infection); what only a scanner shows
  counts only with a charged scanner (`MedicalKnowledge.HasScanner`, the patient assessment).
- **Damage control starts** at three breaches that count: those into ballast tanks and airlocks only while the sub loses
  its buoyancy within 300 s. The dispatch's sealing job takes as many hands as the seal guard gave its rooms, not one per
  breach; vanilla's limit on welders is no longer lifted without a bound for dispatched bots.
- **The buoyancy clock** counts a breached ballast tank only for the room it has left: with nothing coming into the dry
  rooms and less room in the tanks than the buoyancy budget, "the sub loses its buoyancy in N s" no longer counts down
  while a tank fills up.
- **The vital signs** say "藥沒用了，要開刀" for an abdominal infection above 20, the "left over" report "要開刀", and such a
  patient counts as a surgical need (a surgical entry now has to apply at the strength there is). The antiseptic sprayer
  is part of the medical kit list (1) and locked for first aid on an opened patient.
- **Antibiotics** treat the abdominal infection from 1 up to 20 and, like sepsis, one dose at a time (`given`); **mannitol**
  only by a caregiver with medical 60, never with hypoxemia above 30 or blood pressure below 70; **thiamine** not on an
  organ at 99 or more; an organ at 99+ is "only a transplant", gangrene from 15 "only an amputation", below 15 "recedes by
  itself"; respiratory arrest with the lungs at 99+ isn't taken to the bed.
- **Recharge** also fills an empty battery slot in powered gear a bot carries.
- **The medic's Neurotrauma scanner entry:** `fill="mobilebattery"`, priority 35 → 21 (the vanilla head scanner too).
- **Damage control, round 4 (merged):** after damage control ends, a breach into a dry room stays ahead of routine
  repairs (up to 5 minutes); a breach out of reach is put down after 15 s without progress and given to someone else
  after two tries; device jobs only go to bots vanilla would let repair them and are moved after 10 s unused; an
  ordered reactor repairer counts against the reactor's hands. Fire: bots in a burning room are checked 20 times a
  second and taken out before vanilla's escape leads them into flames; "can't win" only after the whole team sprayed
  (up to two more hands) or when a boundary door is about to be lost, the compartment is emptied before its doors are
  shut, the verdict holds at least 15 s, and extinguishers aren't stowed while it burns. Light wounds wait for the suit
  when the bot's own room floods within 60 s, and for a duty only when that duty really ranks. Emergency scenarios lock
  the sub's vertical movement (`sink` keeps it).

### Fixed
- Neurotrauma's abdominal infection was untreated (no known treatment); antibiotics were stacked at high sepsis.
- A crewman with failing organs was sent back to work, to weld and to steer; the medic manned a gun first.
- The report said "nobody knows how to treat" gangrene and organ failure.
- Six ballast breaches that only cost buoyancy started damage control and sent seven bots into a tank with a monster in
  it; unarmed bots were sent to seal and repair next to hostiles; any number of bots piled into one room to weld.
- Five bots fired at one monster in one room; a welder was used as a weapon in a crowd.
- Nothing could be done about an abdominal infection above 20.

### Fixed (live run 135)
Live run 135 tested part 1 and the fourth damage-control round. The fixes below were spot-checked in live run 137
(12 scenarios; see the test note above); not every item was re-run.
- **Meltdown:** a bot waited out of the blast in the engine bay, a dead end behind the reactor room; the blast breached
  both and it was crushed 9 s later with no suit and no way out. A room that leads on only through rooms wholly inside
  the blast is now the last choice for a bot without a suit (crossing flames it holds out for comes first). A bot
  already out of the blast's reach no longer leaves its spot to cross flames, and vanilla's "find safety" waits while
  it holds there.
- **Fire, nobody sprayed:** a spray spot was only looked for in the burning room and the one next to it, so a wide
  fire next to a short room had "no safe spot" and was never fought. Spots are now looked for along the whole floor
  within the extinguisher's reach.
- **Fire doors:** the "door about to be lost" verdict waited for the sprayed part to stop shrinking while other flames
  grew to the door; it now also counts the fire as a whole. A fire door is only given to someone who gets to its button
  without crossing the burning compartment (a hatch in its floor was given to bots on the wrong side, twice). A fire
  door found open again after the crew shut it, unless a player opened it, is shut again after 5 s and logged (it was
  left alone 45 s; what run 135's log suggests happened), and bots only walking past don't open the doors of a
  compartment being shut in.
- **Reactor behind a fire:** with the controls clear but flames on the only way there, every hand was turned back as
  it stepped into their reach. The hand of an overheating reactor now crosses them when it holds out for it.
- **Breach out of reach:** outside damage control a put-down weld wasn't counted, so the same bot went back to stand
  under the same hole again and again. It is counted now, and a hole found out of reach twice is left alone by the
  whole crew for 3 minutes.
- **Test scenarios:** `breachorder` opened its holes with vanilla's wall burst (14 at once cut a bot to 32 %) and some
  out of the welders' reach (never sealed); `blasttrap` never exercised its trapped rule; several measurements counted
  the wrong thing. See [TESTING](docs/TESTING.md).
