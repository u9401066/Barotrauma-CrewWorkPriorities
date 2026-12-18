# NOTES-K2 (2.22.5, recovery core and doors) — for the integrator

K2 touched only its own files (see the commit). These are the changes it needs in files it does not own, and the settle
text.

## 1. Texts/Lines (Recovery.{English,TraditionalChinese,SimplifiedChinese}.xml): four new ids

`Recovery.SayDone` merges the completions of one 10 s window into one `recovery.done` line. `[what]` is a list of the
items below, joined by `recovery.what.join`. Until these ids exist, the zh-TW fallback is spoken in every language, and
the live check group 收尾 fails its line check "收尾台詞：完成、重開門和事故名稱在三種語言都有" (it covers all six recovery ids).

| id | zh-TW | English | zh-CN |
|---|---|---|---|
| recovery.what.breach | `[room]破洞` | `the breach in [room]` | `[room]破洞` |
| recovery.what.fire | `[room]火災` | `the fire in [room]` | `[room]火灾` |
| recovery.what.vessel | `和[sub]的戰鬥` | `the fight with [sub]` | `和[sub]的战斗` |
| recovery.what.join | `、` | `, ` (with the trailing space) | `、` |

Wording change requested for the English `recovery.done`, because `[what]` now starts in lower case:
`Done cleaning up after [what]; back to readiness.` (zh-TW and zh-CN stay as C0 wrote them).

`recovery.door` is used as C0 wrote it: `[room]` is the side that was wet (DoorControl's logged dry side decides it), and
`[door]` is `ship.door.between`.

## 2. SchemaLayout and settings labels: `recoverydeadline` takes effect late

The machine (Tracked) registers with MachineWatch when it is built. So a new `recoverydeadline` applies the next time no
checklist is live, or at the next round start. This is the same pattern as the casualty machine. If the "applies" text
says "Now", it should say "next round" for this key (Applies.NextRound). `recovery` and `recoverydoors` apply Now. When
`recovery` is turned off, every live checklist ends silently in the same second. When `recoverydoors` is turned off, the
log is cleared and the Doors items are Waived "開關關閉".

## 3. BattleDoors: please add a read-only accessor (2.22.6 or later)

The EnemyVessel checklist has a report item `BattleDoors`. BattleDoors keeps its shut doors in a private set and K2 may
not edit Combat/Boarding/BattleDoors.cs. So the probe uses an APPROX (Recovery.Items.cs `KeptShut`): it counts home
room-to-room doors that are shut with water over 30 % or fire on a side, and that DoorControl's log does not have.
Wanted: `internal static int BattleDoors.KeptShut => <its set>.Count` (read only). Then replace the APPROX with it.

## 4. Hot path

`RecoveryBook.Tick` (already in tools/hotpaths.txt) has no lambda, LINQ or `new List<`; R19 stays 12/12. The per-second
work it calls (Observe, StepList, ProbeItems) uses only reused lists and dictionaries. The probes themselves
(Recovery.Probe) are feature code, outside the hot-path rule; report items are cached for 10 s.

## 5. Where Recovery's feature tick runs

`Recovery.Tick(now)` (the blackout memory, the merged done line, the survey asks to Upkeep) is called from
`DoorControl.Update()`, which is in DamageControl.Refresh (Phase.Damage, every 2 s, authority only, wrapped in try/catch
with ModLog.Error("收尾")). K2 could not add a line to App/Wiring.cs. If the integrator prefers it in the wiring
(Phase.Domains next to RecoveryBook.Tick), move that one call; nothing else depends on where it sits.
`DoorControl.Reset()` also calls `Recovery.Reset()` (the round state of the feature part).

## 6. PostBattle line

When `<IncidentFixes recovery>` is on, `PostBattle.List` still works out `LastLine` and `Lists++` (the live check reads
them). But it no longer prints "[CWP 戰後] …", writes the journal or counts Audit. The EnemyVessel checklist's `[CWP 收尾]`
lines replace it. When recovery is off, 2.22.4 behaves exactly as before. `PostBattle.Points()` is now
`max(after-battle points, RecoveryBook.Points(Reload))`.

## 7. Contract notes (no signature changed)

- `DoorControl.Release` keeps the log record, marked Released, until the door is seen open. It does not drop it at once:
  if the press fails, the door must stay known to the checklist. The C0 summary said "drops".
- K2 added these new internal members (not part of the frozen surface):
  - DoorControl: `RestoreBlock(door, shutAt, now, out bool final)`, `TwoRooms`, `OtherSide`, `LogOn`, `LoggedCount`,
    `AllLogged`, `TryLogged`;
  - RecoveryBook: `RunKey`, `Covers`, `MaxUnquiet`, `MachineProblem`, `Live`;
  - Recovery: `Tick`, `Reset`, `DoorsLine`, `DoorsRestored`, `PlayerSkipped`, `Restores`.
- Survey, Suits and Extinguishers items read K4's accessors (Upkeep.Visited, Investigation.SeenIn, DivingGear.StowDeadline
  and WornSince, Extinguishers.Returns). With C0's stubs they stay Pending, so the list goes Overdue and gives up. K4
  merges before K2, so the real accessors are present at the K2 merge.

## 8. CHANGELOG / docs (settle step)

English:

- Recovery "back to readiness" (`<IncidentFixes recovery>`, default on; `recoverydeadline` 600 s). Every breach, fire and
  enemy vessel that reaches Contained opens one checklist, run by its own small state machine
  (Armed → Running → Complete / Overdue → Retired):
  - Doors: open again the doors the crew shut.
  - Survey: look at the hit rooms again.
  - Suits: stow the suits worn during the incident.
  - Extinguishers back in their brackets after a fire.
  - Reload and armour after a battle.
  - Reports: welding fuel, oxygen tanks, pumps, the wounded, salvage, known breaches, batteries and a reactor left on
    manual after a blackout.

  The list waits until the incident is settled and the ship is quiet, and it holds at once when a new incident starts. A
  pending item gives the existing jobs of its kind Rest-layer points; it does not create work of its own. The list ends
  with one line: "… → 完成（用時 N 秒）", or, after the deadline plus 600 s, "逾時放棄" with the reason that kept it.
  One merged radio line, "… cleaned up, back to readiness", is spoken (chatter: never in a crisis). The enemy vessel's
  list replaces the after-battle "[CWP 戰後]" line.
- Door restore (`<IncidentFixes recoverydoors>`, default on). Only a door the crew shut is opened again: a flood or fire
  door, or a pressure-door board close. It must also meet all of these:
  - both sides are below 5 % water and have no fire;
  - no rule still wants it shut;
  - it is not a sea door, airlock or wet room;
  - no player worked it since the shut, and no player is at it or was there in the last 10 s.

  It is a board job (Rest stake, Upkeep risk cap), and the bot says "[room] is dry now, I'll open [door] again" once.
  Round line: "；重開門 r（玩家動過略過 p）".
- Live check group 收尾 (prints only on failure):
  - (a) every incident that reached Contained has a checklist;
  - (b) every item has a status, and every waived item has a reason;
  - (c) no restored door was touched by a player in the 10 s before;
  - (d) every incident kind has a builder;
  - (e) no checklist stays Running while the ship is not quiet for more than 5 s.

  RESULT gains `recov_done`, `recov_overdue`, `recov_doors`.

繁體中文：

- 收尾「回到備戰」（`<IncidentFixes recovery>`，預設開；`recoverydeadline` 600 秒）。每個到達「已控制」的破洞、火災、敵船都開一張清單，由自己的小狀態機管（待命 → 收尾中 → 完成／逾時 → 結束）：
  - 門：把船員關的門重新打開。
  - 巡查：被打到的房間再看一次。
  - 潛水衣：事故中穿上的潛水衣收好。
  - 滅火器：火災後放回架上。
  - 補彈、歸還護甲：戰鬥後。
  - 回報項目：焊槍燃料、氧氣瓶、抽水、傷員、拾回、已知破洞、電池，以及停電後還在手動的反應爐。

  事故穩定、船上安靜了才開始；一有新事故就立刻暫停。待辦項目只給同類的既有工作加休整層分數，不自己派工。清單最後只出一行：「… → 完成（用時 N 秒）」，或期限再過 600 秒後「逾時放棄」並寫出卡在哪。完成時合併成一句無線電「…收尾完成，回到備戰。」（閒聊：危機中不說）。敵船的收尾清單取代原本的「[CWP 戰後]」行。
- 重開門（`<IncidentFixes recoverydoors>`，預設開）。只重開船員自己關的門：進水門、火災門，或撤離關門的工作板關門。另外全部要符合：
  - 兩邊水都低於 5%，而且沒有火；
  - 沒有規則還要它關著；
  - 不是通往船外的門、氣閘或濕艙；
  - 關門後沒有玩家動過，現在也沒有玩家在門邊，10 秒內也沒有。

  重開是工作板的工作（休整層，船務類風險上限）；機器人會說一次「[room]那邊乾了，我去把[door]打開。」回合行：「；重開門 r（玩家動過略過 p）」。
- 自檢組「收尾」（只在有問題時印）：
  - (a) 每個到達「已控制」的事故都有清單；
  - (b) 每個項目都有狀態，略過的都有理由；
  - (c) 重開的門在重開前 10 秒內沒有玩家碰過；
  - (d) 每種事故都有清單建立器；
  - (e) 船不安靜時，沒有清單維持收尾中超過 5 秒。

  RESULT 行加上 `recov_done`、`recov_overdue`、`recov_doors`。

ARCHITECTURE A-list (APPROX), proposed:
- A-list "vanished contained": a breach or fire that IncidentBook retires straight from an open state, in the same second
  its contained count rises, opens a checklist (in vanilla terms: a hole welded by a player or a fire put out by someone
  else). If two incidents vanish together, both may get one; the probes and restore conditions still guard every action.
- A-list "battle doors report": counts home room-to-room doors shut with water over 30 % or fire on a side that are not
  in DoorControl's log, until BattleDoors exposes its own set.
- A33 (C0): battery report target 50 %.
