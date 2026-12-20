# Lines to look for in the first rounds: 2.21.3 to 2.22.8

Moved from [docs/TESTING.md](../TESTING.md) in 2.22.10, unchanged. Each section says what a version's first played rounds
should print; the switches and lines named here are as they were in that version (many switches were retired since: see
[docs/generated/SETTINGS.md](../generated/SETTINGS.md)). [繁體中文](TESTING-first-rounds.zh-TW.md)

### Lines to look for in the first 2.21.3 rounds

Each 2.21.3 fix leaves a trace in the log, so a round shows whether it acted and which mechanism did:

| Fix (switch) | Look for |
| --- | --- |
| Arrival watchdog (`watchdog`) | `[CWP 交班] <task>：<bot> 卡住：前往 N 秒（預估 N 秒、上限 N 秒），N 秒沒有更近（…）→ 交出｜原因：卡住沒進展`, the radio line "我過不去那邊，換人吧。", or "卡住但沒人可換（照做，不交出）"; the counts line `到達÷預估 中位 … 最大 …` (how far off the ETA is) and `繞路不算卡住：…` |
| End causes, absence budget (`endcause`, `budget`) | `[CWP 交班] …｜原因：沒出發／卡住沒進展／去做原版認為更急的／反射動作（逃生、自救）／玩家命令／規則不讓做…`; counts `結束原因：…`, `斷斷續續（不算他的錯，不交出：…）` |
| Fire clock (`fireclock`) | `[CWP 火災] <room> 火寬 N px，代理時鐘 N 秒（<what it reaches>）` |
| Fire team, open offers (`teamleased`, `openoffers`) | counts `被拒等損管放手`, `被拒換人（損管更急）`; 【時鐘沒人扛】 naming 損管派工 or "（損管未啟動）" |
| Radio catch-up, sub alert (`catchup`, `alerttell`) | `[CWP 感知] <name> 醒來，從無線電得知 …` / `回到無線電上，補聽到 …`; `[CWP 感知] 船況通報：<speaker> 告知 N 人：…` (with "（通報靜音，仍經無線電告知）" when the chat line is muted) |
| Surgery (`surgeryroster`, `bedrange`) | "先去開刀，反應爐交給 X。"; 【手術中止】 with the distance from the bed |
| Backlog speaker (`backlogspeaker`, `backlogall`) | "人手不足！…" from a free bot; "我要晚 N 秒才到得了，誰比較近？" |
| Warden (shadow only) | `[CWP 燃料] 影子：Level 1 破洞時會讓路（剩 N 秒；乾艙破洞 N 處；顧爐 X；…）` — behaviour unchanged |
| Restock (`perf`) | `[CWP 效能]` without the 47–165 ms `補貨` spikes; `perf_max` in `[CWP RESULT]` |
| Fire coordination (`<CombatFixes>`) | `[CWP 協同] <bot> <what>（<why>）：<detail>（規則：<word>）` with the words 不近身, 退開, 自衛, 叫退：bot / 叫退：玩家, 換近戰, 守距, 後退, 側翼, 側翼放棄, 轉目標, 原版擋槍, 纏鬥停火; the lines "我退開，你打！", "被纏住了，我自己打！", "[name]，退開！我來打。", "我上去幫[name]！", "我從[room]那邊打。"; the `近身協同` counts in the round report; no 【誤傷】 |
| Combat loadout (`combatgear`, `approach`) | `[CWP 戰備] 第 N 場：<trigger>（機制：戰備換裝）`, then per bot and slot `[CWP 戰備] <bot> <slot>：<step>（<state>；機制：戰備換裝）` and refusals `[CWP 戰備] <bot>：<why>（機制：戰備換裝）`; the lines "敵人還要一陣子才到，我先去穿[item]。", "來不及了，不穿了。", "打完了，[item]放回去。", "沒有可用的護甲，就這樣打。"; the round report's `戰備換裝：穿上 N、換回 M、交給平時 H、放棄 K（來不及 a、交戰 b、拿不到 c）、移位 d、未換回 r`; `[CWP 戰備] 回合結束，<bot> …` for armour still on at the end |
| Ratings (`rating`, `firstpick`) | `[CWP 裝備] 戰鬥 N：護甲照「<mix>」評分（已知敵人 …）`, `[CWP 裝備] <bot> 不拿 <item>：留給前線的 <fighter>（firstpick）`, a worn-out report when armour comes off, and the live check's `[CWP 裝備] 評分掃描：…` summary |

**The server gate was waived.** The 2.21.0 plan had a 10 h server baseline before release; by the user's testing rule
(no long test-server suites, no tests that restate logic) it was replaced by these checks in the user's own rounds.
2.21.0 goes out after check-all and a review of every package; **nothing of it has run in the game or on a server
yet**, and none of the checks above has run in a round. 2.21.3 follows the same rule: five packages, an integration and
two review rounds, all through check-all; its round report and audit are the first real data on how the board behaves.
Its three new features (fire coordination, the combat loadout, the ratings) had three packages, an integration, two
review rounds and a walk of the 43-row scenario table. Their one exception is a single short test-server run of
[the tangle scenario](#the-tangle-scenario-2213) before the release: a dedicated server is the only place to put a
boarder, a guard and a non-fighter in one room on purpose.

### Lines to look for in the first 2.22.0 rounds

2.22.0 has only been through the offline checks. Its changes and monitors print only when they act or something is
wrong, so a calm round shows almost nothing new:

| Change (switch) | Look for |
| --- | --- |
| Load | `[CWP 相容] 綁定 N/N` (green); a red `[CWP 相容] 紅：…（找不到）→ 停用：…` names what is switched off. A red Lua line at round start means the C# part didn't load at all. |
| Ballast while sinking (`ballastsinking`) | `[CWP 損管] 船已過重下沉：壓載艙破洞照補（壓壞時鐘 N 秒；<room> 破洞 N…；舊規則看 300 秒線會延後）`, once per sinking; the deferral line names the clock it used (浮力時鐘 / 壓壞時鐘) |
| Ascend (`ascend`, `ascendat`, `ascendflood`) | `[CWP 掌舵] 船在下沉，自動駕駛往上開（… 掌舵；壓壞時鐘 N 秒、乾艙淹了 N%）（機制：上浮）`, `停止上浮：已經 N 秒沒在下沉…`, `玩家接手，交還（…）`, `…沒辦法上浮`; the radio lines once per sinking. A failed `A2 上浮：駕駛台的 velocity_y_out 接到泵浦` means this sub's helm can't drive its ballast at all. |
| Air and pressure (`airalert`, `airneed`) | `[CWP 通報] <room>一帶空氣 N 秒（N 人在裡面）`, `<room>將有致命水壓（N 秒）`, `→ 無線電：…`; `[CWP 損管] 空氣在倒數（…），<generator> 磨損／壞了／沒電 → 啟動損管派人` or `…：沒派人` with the reason |
| Casualty machine (`casualtymachine`) | `[CWP 狀態] 傷兵 <bot>：退下 → 治療中 → 觀察中 → 在崗`; `回去工作 N 秒又退下…：恢復和受傷的判斷互相矛盾` should not appear; "我過不去[醫官]那邊，誰來幫我一下！" only when the way is really blocked |
| Monitors | `[CWP 稽核]【不變式】I1 / I2 / I5 …` (red) and `inv=` in `[CWP RESULT]`. Each line names the mechanism; one that fires without a real problem is a threshold or input to fix, not a monitor to remove. |
| Matrix | `cwp_matrix` once per round: no red row (a faulted cell), and the 2.22.0 cells (維生 應對/回報, 損管 應對, 航行 應對, 醫療 善後) show their notes. |

`cwp_board check` has four new groups: 全船矩陣 (14 domains × 5 cells declared, the host ticking, the Detect counts =
the ledger), 帳本 (the ledger = the old clocks, the item buckets = a direct count, the board tick and the domains' cost),
相容與不變式 (bindings, the Lua sentinel, the monitors running, the state machines' specs) and 船況修正 (A1, A2, A4 and
the casualty machine, on this round's real state).

**No scenario run for 2.22.0.** The design's three-minute ascend scenario was dropped by the user's testing rule; what
it was meant to answer (does the server's helm write drive the ballast pumps, is it synced to clients) was read from
the decompiled vanilla code ([VANILLA-NOTES](VANILLA-NOTES.md#fire-water-and-the-reactor)).

### Lines to look for in the first 2.22.1 rounds

2.22.1 has only been through the offline checks. Dock at your own Home & Harbor outpost, let it settle for 20 s, and
work at a fabricator for a while; the home port prints one line per change and only failures from the checks:

| Change (switch) | Look for |
| --- | --- |
| Home loop (`loop`) | `[CWP 母港] 不在家 → 剛靠港 → 停靠中（…）`; `有狀況` while there is a fire, a leak, a casualty or intruders, back to `停靠中` 5 s after. `cwp_home` lists the backlog and the open home jobs with their holders. |
| Sub watch (`watch`) | `[CWP 母港] <bot> 留船值班（<room>）` and 「我留在船上值班，有事叫我。」 once; no red `I10`. |
| Rest (`rest`) | `[CWP 母港] 家裡的事都做完了：有空的人回船上休息（…）` once per empty backlog, and the radio line 「家裡的事都做完了，我們先休息，有事叫我。」; no red `I9` while the crew idles beside home work. |
| Requests (`requests`, `fabhelp`, `playerfirst`) | Type `!拿 鋼 5`: `[CWP 玩家要求] #N <you> 要 鋼 ×5`, a reply within 3 s, then 「…我去拿，馬上送到。」 and 「鋼 ×5 放進你背包了。」; `#N … → 送到了`. `!做 潛水衣`: the reply, `[CWP 庫存] <bot> 去 <fabricator> 做 …`, 「你要的潛水衣做好了」, then a delivery. Ordinary chat with 「；」 must get no reply. No red `I11`/`I12`. |
| Stock and crafting (`stock`, `craft`) | `[CWP 庫存] <bot> 收好／從哨站拿 <item> → <cabinet> (<target> 不夠)`, `… 去 <fabricator> 做 …`; oxygen tanks are never crafted; nothing is taken out of a fabricator's or deconstructor's input. No red `I6`. |
| Deconstruct bin (`deconbin`) | After `cwp_storage decon <id>`: `[CWP 庫存] <bot> 把拆解箱裡的 <item> 拿去 <deconstructor> 拆`, `… 拆好 …`; nothing that you didn't put there ever goes in. |
| The outpost (`stationstock`, `surplus`, `stationtidy`, `departure`) | `[CWP 哨站] …` carries; `[CWP 收納]` once per item per stay; on the recall, station items put back before boarding; `cwp_ready` with 「家裡補不到：…」 and 「補給中：…」. |
| Summary (`summary`) | `[CWP 母港] 停靠 N 分｜值班 …｜做完 …｜還缺 …｜要你決定 …｜要求 …｜待辦 …` at docking, at rest and in `cwp_home`. |
| Matrix | `cwp_matrix 母港`: 應對 is ◐ (no plan for an attack on the outpost); a stage with a switch off says which. |

`cwp_board check` has four new groups: 母港 (loop, watch, rest), 玩家要求 (the chat grammar on fixed lines, matching on
this round's prefabs, the take gate), 庫存目標 (counts against a direct walk, the reserve, a craft plan on loaded recipes,
the bin, "nothing crafted whose output doesn't count") and 哨站 (machines, surplus, the cleanup-spin filter, the five
stages against the switches, the summary). Only failures print.

### Lines to look for in the first 2.22.2 rounds

2.22.2 has only been through the offline checks and one review round on the code; it has never run in the game. Play a
round with a breach and an enemy submarine if you can. Only problems and key lines print by default; `cwp_log board
detail` (or `damage`, `combat`) opens an area's detail lines, and everything is in `ModConfigs/CrewWorkPriorities/logs`.

| Change (switch) | Look for |
| --- | --- |
| Load (`<Integrations>`, `<SafetyFixes>`, `usersettings`) | `[CWP 相容] 綁定 N/N`, one `[CWP 整合] <mod> <version>：啟用｜事實：…｜修正：n｜未修：m` per adapter (「沒有啟用」 for a missing mod), `[CWP 設定] …` naming `ModConfigs/CrewWorkPriorities/settings.xml`; `[CWP 模組安全] …` only when a mod disappeared or the save has unknown items. `cwp_compat` lists fixes only for mods you have. |
| Damage control on the board (`damageboard`, `<ActuatorFixes damage>`) | Grants end in `｜船層` (or `｜人命層` with somebody in the water); the welder already in the room keeps the breach; no red `[CWP 執行器] DamageDuty 退回舊路徑`; no red `[CWP 稽核] <room> 淹過一半：<bot> 有空、有損管任務能接卻沒派`. Watch for welders flipping between rooms and two bots at one device. |
| Why (`lives`, `layers`) | `cwp_board why <bot>` names the gain in lives, the subtracted terms (estimated ones say 「估計」), the runner-up and 「最快的人晚 N 秒做」. |
| Risk (`risk`, `paths`) | A rescuer backing out: 「<room>太危險了（<reason>），我先退出來！」 and no new try at that task for 30 s; the `why` risk is not near 0 in a room with able enemies. |
| Dead letters (`deadletter`) | Red `[CWP 工作板] 剩 X 秒，沒人能去：<task>：<reason>` at most once a minute per task and reason, one per boarding team; 「人手都在更要緊的事」 only when bots really hold Life or ship work. |
| Helm (`helmhold`) | No red `[CWP 掌舵] 換手太快` after a preemption, an order or an unfit helmsman. |
| Enemy sub (`enemyvessel`, `turretfirst`) | `[CWP 事故] 敵船 X：察覺 → …`, one key line per change with its reason; `[CWP 射界] 優先打敵船砲塔：…`. A silent enemy sub goes to 壓制 after 20 s. The respawn shuttle never appears as 敵船. |
| Boarding and rescue (`boarding`, `extract`) | Stand on the enemy sub with an enemy aboard: `[CWP 登艦] …` and 「我跟你上敵船，掩護你！」 from two armed bots; when its turrets fire again or the risk is too high they come home (「這裡太危險，我先回船上。」). A crewmate down there: `[CWP 救援] <name> 倒在敵船 …` and a bot dragging him home. |
| Post-battle (`checklist`, `postbattlecare`) | `[CWP 戰後] 敵船 X 已肅清 → 清單：補洞 a、抽水 b、治療 c、裝填 d、歸還護甲 e、拾回 f`. |
| Salvage (`salvage`, off by default) | With `<IncidentFixes salvage="true">`: `[CWP 拾回] 敵船 X 已肅清 → …`, items carried home and stowed, the count in `[CWP 回合]`; never from a player or a downed enemy's room. |
| Medicine (`<CareFixes>`) | `cwp_med` names why a remedy is missing; a self-treating bot borrows a dose; no kit on a stitched wound. |
| Quiet console (`logtiers`, `speechcaps`) | Awareness, sonar and tidying lines no longer print by default; the round report has the printed/skipped counts. |

`cwp_board check` has four new groups: 工作板經濟, 執行器與戰後, 敵我、補丁與敵船, 紀錄、設定與相容. Only failures print.

### Lines to look for in the first 2.22.3 rounds

2.22.3 has only been through the offline checks and one review round on the code; it has never run in the game. If you
can, open the window on the host and on a second client, and play a round with a flooding compartment and a dead power
line.

| Change (switch) | Look for |
| --- | --- |
| Settings window (`settingsmenu`) | On a client: `[CWP 設定選單] 按鈕已加入暫停選單（第 N 顆，共 M 顆）` once; the button under vanilla's Settings (with Neurotrauma's next to it). No `[CWP 設定選單] 失敗：…`, no `伺服器沒有回應` while the server runs 2.22.3, no red `[CWP 相容] 紅：… [settings]`. On the server: `[CWP 相容] 設定同步：已綁定 …` at load or at the first round start. |
| Writes and presets | One `[CWP 設定] 房主 <name> 改了 N 項：key old→new…` per Apply (`[CWP 設定] 拒絕…` with the reason for a refusal); a non-owner's window is read-only; the header line in your game language; `settings.prev.xml` next to `settings.xml` after a preset; 上一份 brings the old file back. |
| Master switch (root `enabled`) | At the next round start `[CWP 設定] CWP 已停用：本回合不掛 CWP 的行為修補（保留設定選單和相容修正）`; `cwp_compat` and the binding counts say 「本回合停用：修補已拿掉」; after turning it on, `… 已啟用：修補已重新掛上（n 個）` at the next round start. |
| Evacuation (`evacuate`, `evacmargin`) | `[CWP 撤離] <bot>：<room> 約 N 秒後致命（走出去 a 秒，餘裕 b < 15）→ …（人命 1，取代 …）` once per bot and room (later ones are detail lines); no bot turning back and forth at a door; no red `… 來不及`. A bot on your order: `… 照玩家 <name> 的命令留在 …` and one question on the radio. |
| Dry rooms (`pressuredoors`, `doorhorizon`) | `[CWP 撤離] <room>一帶 已淨空 → 關門保乾：<door> → <bot>` only after the last unprotected person is out; `… 保持開著：<who> 要從這裡出來｜經過` while someone is; never a door closed with a player in the compartment, within 300 px or just through it (`… 不關：玩家 …`); the door you reopen stays open 45 s. |
| Power (`starvedwhy`, `brokenlink`) | `[CWP 電力] <device>（<room>）缺電 N 秒：原因 <cause>（<blocker>）`: switch off a relay, cut a wire, scram the reactor and check that the cause matches. |
| Round report | `設定：…`, `撤離 N 人（及時 a、來不及 b、危險先解除 d）、照命令留下 c 人`, `關門保乾 d（只喊 e 次、保持開著 f 扇門）`, `缺電：N 台（…）`. |

`cwp_board check` has three new groups: 設定選單 (labels, tabs, presets, values, access, the master gate, the wire
format, the pause-menu button), 撤離 (each evacuation's destination and route read independently, the door jobs against a
recount, no held door with a close job, a door past its 12 s doorway wait that the flood rule
would close (water high enough, a free bot) but nobody does, a closer waiting at
the button over 12 s, the evacuee's Life lease) and 電力 (each settled cause against the grid). The
group 領域規則 runs in the round's automatic check again. Only failures print.

### Lines to look for in the first 2.22.4 rounds

2.22.4 has only been through the offline checks and two review rounds on the code; it has never run in the game. Play a
normal round with a fight, a breach or two and a small fire, then send the round lines and the `[CWP RESULT]` line.

| Change (switch) | Look for |
| --- | --- |
| Frame driver (`<RuntimeFixes slicer framecap slicedms phasebudget>`) | The round line 「效能：最慢畫格 N 毫秒、超過 8 毫秒 n 格…；相位最慢「…」…；退回舊路 0 次；過期 0」; `frame_max` and `frame_slow` on RESULT. An orange `[CWP 效能] 相位「…」連續 3 秒超過預算` names the slow phase; send it. `lazy` above 0 with the slicer on means the driver stopped. |
| Patch clock (`patchclock`, diagnostic) | From the next round after you turn it on: every patch timed (the 效能 line counts them in the frame). |
| Ship mode (`<MachineFixes shipmode>`) | `[CWP 船況] 船況：航行 → 戰鬥（…）` style key lines; the round line 「船況：靠港 a、航行 b、警戒 c、戰鬥 d、進水 e、棄船 f 秒；轉換 n 次；與舊旗標不一致 m 次」 and `ship_diff`. Disagreements are expected during a fight's tail and an undeferred breach; send them. Docked with a small ballast leak or a station-room fire: station work goes on. |
| Crew states (`botmachine`, `leasemachine`) | Round line 「名冊：狀態機 N 人；等候(dwell) 擋下 b 次；與舊判斷不一致 d 次（比舊的鬆 0）…」: 比舊的鬆 and `l3_looser` must be 0. 「狀態機：規格 7/7 通過；不變式違反 0；不合法租約轉移 0；逾時未報 0」. |
| Breach and fire incidents (`<IncidentFixes breach fire>`) | `[CWP 事故] 破洞 <room>：開始 發現`, `→ 沒人管（why）`, `→ 控制住` key lines (the rest is Board detail); a red `[CWP 事故] 破洞 <room>：沒人派也沒說原因（有空：…）` is a bug to send. The radio line 「<room>破了洞，現在沒人能去補（why）！」 when nobody can go; otherwise the board's 「沒人走得開，誰能去？」 as before. Round line 「事故：破洞 n（控制 c、沒人管 u）、火災 …；沒說原因的沒人管 0」. |
| Order ask (`orderask`) | A bot on your order asks 「[player]，[room]的[what]需要人，只有我走得開…要我去嗎？」 only when it is the only one free; it never leaves your order on its own. Round line 「照命令時問玩家 n 次」 counts only asks really said. |
| Post stakes (`<BoardFixes poststakes>`) | In a fight the gun and helm posts show on the board's Ship layer with a clock. |
| Old damage paths (P1 `<ActuatorFixes damage>`, P2 `<BoardFixes damageboard>`) | The round line 「損管舊路徑：P1 Rank 抬升 a 秒、A3 強修 b 秒、A5/A6 權重 c 秒、A2 派工 d 秒（A2 封洞安全 e 秒，仍在用）、P2 Dispatch 自己派 f 次、執行器退回 g 次｜工作板授予 h 次、P3 共用 i 秒」 and `oldpath=`. With the defaults a-d and f should be 0 and g ideally 0: these numbers decided D2 (met on 2.22.6; the line is gone since 2.22.9). |
| Retired key | A priorities.xml that still sets `<Dispatch enabled>` prints once 「設定 Dispatch.enabled 已退休（2.17.1 據點路徑已刪除，可以從設定檔刪掉）」. |

`cwp_board check` has four new groups: 效能 (the phases wired, the frame cap held, no stale pass), 狀態機 (every spec
valid, one machine per managed bot, every lease mirrored, every run past its horizon reported), 事故 (every known outer gap
and home fire has a run, Working has a lease, a declared reason or a free list for every unstaffed run) and 損管舊路徑 (the
board grants every duty when it decides, the meter's line and fields, the retired key; since 2.22.9 the group is 舊路徑,
see below). Only failures print.

### Lines to look for in the first 2.22.5 rounds

2.22.5 has only been through the offline checks and one review round on the code; it has never run in the game. Play a
normal round with a breach, a small fire and, if you can, a trip outside with a monster around (or an enemy sub), then
send the round lines 開放水域, 收尾, 查看 and 狀態機 and the `[CWP RESULT]` line.

| Change (switch) | Look for |
| --- | --- |
| Open-water backup (`<IncidentFixes waterparty waterrange>`) | `[CWP 登艦] <you> 在水中（敵人：…，q …）→ <bot> 跟出去（自身風險 …，上限 …）`, or `… 派不出人：<why>` with the radio line 「[player]，船上派不出人去支援你（why），先往船上撤！」. Round line 「開放水域：求援 N 次（有人去 a、死信 b：最常見「…」）；舊規則不同 d；舊增援自己派 0」: 舊增援自己派 must be 0 while waterparty is on. A guard dragging a downed crewmate home is never called in, even when an enemy sub opens fire. |
| Recovery (`<IncidentFixes recovery recoverydeadline>`) | `[CWP 收尾] 破洞 <room>：等事故穩定 → 收尾中（清單：…）`, then `… → 完成（用時 N 秒）` and the radio 「…收尾完成，回到備戰。」 (only when calm). A red `… 逾時放棄：<item>（why）` is worth sending. Round line 「收尾：事故 N，完成 a、逾時放棄 b、進行中 c（最常卡：…）；重開門 r（玩家動過略過 p）」. One list per incident (it no longer re-arms after it completes); a wet room (ballast, airlock) is not surveyed. |
| Door restore (`recoverydoors`) | `[CWP 收尾] 重開 <door>（<bot>）` and 「[room]那邊乾了，我去把[door]打開。」 (a fire door: 「[room]的火滅了…」). A door you opened yourself is not counted (detail line 「已經是開的（不是…按開的，不算重開）」). |
| Survey (`<IncidentFixes survey cluehorizon>`) | `[CWP 查看] 線索 敲擊聲@<room> → 派 <bot> 查看`; round line 「查看：線索 N，看過 s、過期 e；事故後先巡 h 間」. A monster ramming a dry hull is Rest work now; only a knock or blast by an open breach goes first. |
| Suit deadline (`<ShipFixes suitdeadline suitminutes>`) | `[CWP 潛水衣] 平息 5 分鐘：還有 n 件沒收 → 改放最近的櫃子`. Your own suit is never touched. |
| Departure devices (`<ShipFixes readydevices>`) | Once per docking 「出港前：…狀況偏低（低於 95%），要整修。」. |
| Mirrors (`<MachineFixes mirrors>`) | The 狀態機 round line ends 「；鏡像 不合法轉移 0、同時超過觀察時限最多 h」 and RESULT has `mirror_illegal` (must be 0) and `mirror_late`. A `[CWP 狀態] 鏡像不合法的轉移` line is a bug to send. |

`cwp_board check` has three new groups: 開放水域 (every water charge has an offer or a dead letter, no own sends while
waterparty is on, every water lease has its escort, no water offer on an enemy vessel), 收尾 (every contained incident has
a list, every item a status and every waiver a reason, no restored door touched by a player, a builder per kind, no list
running in a crisis) and 查看 (the clue machine agrees with the clue list, Ship surveys staffed or dead-lettered), and 狀態機
gains the mirrors line. The 狀態機 group's spec count is now 11/11. Only failures print.

### Lines to look for in the first 2.22.6 rounds

2.22.6 has only been through the offline checks and one review round on the code; it has never run in the game. Play a
normal round with some wounded (a fight or a breach), ideally someone down outside with a monster near and, on a Neurotrauma
ship, a patient who needs blood, then send the round lines 醫療, 出艙救援 and 撤離 and the `[CWP RESULT]` line.

| Change (switch) | Look for |
| --- | --- |
| Care plan (`<CareFixes careplan>`) | `[CWP 急救] <patient>（生命 …）→ 計畫：<steps>；<bot> 去（… 條命）`; for a life at stake nobody reached, the orange `<patient> 沒人治：<reason>（來源：計畫）` (other plans write it as detail). A conscious player waiting is told 「[player]，現在沒人能過去治你（<short reason>）。[advice]」 at most once a minute, never while someone treats them. Round line 「醫療：病人 N、計畫 M、死信 d（最常見原因：…）」. |
| Follow-ups (careplan) | `[CWP 急救] <patient> 的延後治療：<then> → <bot> 去` in calm, then `… 的延後治療做完了：<then>`; 「延後治療 x（完成 y）」 on the 醫療 line. The same patient should not get the same visit again and again. |
| Board care (`<CareFixes rescueboard explicitstakes>`) | Grants of Treat/Carry in `cwp_board` with the stake in lives; `care_dead` on RESULT. A dying patient whose only carer was just backed off still gets him. |
| Outside rescue (`<CareFixes outsideretry coverwait>`) | `[CWP 出艙救援] … 換路`, `水中小隊 <guard> 已出發，一起出去` (once per guard), `<rescuer> 放棄救 <patient>：<why>` (once per wait). Round line 「出艙救援：N 次，帶回 a、換路 r、等掩護 w、放棄 g；沉默放棄 0」: 沉默放棄 must be 0. |
| Crisis craft (`<CareFixes craftincrisis>`) | `[CWP 醫藥] …：<bot> 做 1 批 <item>（擋住 <patient> 的救命治療；…）`, then `<carer> 去<fabricator>取出 <item>`; 「做藥（危機中）k」 on the 醫療 line. A red `危機做藥不合規則` is a bug to send. |
| Evacuation carry (`<CareFixes evaccarry>`) | 「[room]快撐不住了，我帶著[patient]一起撤！」 and the 撤離 line's 「帶著傷患撤 c、放下傷患 dp（來得及卻放下 0）」: 來得及卻放下 must be 0. |

`cwp_board check`: 醫藥 (a)-(j) (2.22.8 adds (k) and (l), see the 2.22.8 section) (one publisher per key, one reason for every 沒人治, the patch spans, crisis crafts by
the rule, a casualty run for every life plan, the memo's samples, the brief's steps under the frame cap, the medical
back-offs no longer than their seconds, the declared emitters found, no Treat/Carry task left blocked by the old path), 出艙救援 (a) no silent give-up, (b) a waiting run
covered by the water party, (c) no reused exit, and 撤離 (a) no casualty dropped in time. The 狀態機 group's spec count is
now 13/13. Only failures print.

### Lines to look for in the first 2.22.6.1 rounds

2.22.6.1 is a hotfix from the 12-18 games; it has only been through the pre-commit hook's static checks. Play a round
with a wounded player who needs surgery (lie on the bed), an enemy sub or a manned turret with crew near the hull, and a
stay at your own outpost, then send the lines below and the `[CWP RESULT]` line (it reaches the console again).

| Change (switch) | Look for |
| --- | --- |
| Player surgery (`<CareFixes playergates surgerycall>`) | `[CWP 手術] <medic> 替 <you> 開刀：…`, or `[CWP 手術] <you> 不開刀：<why>` at most once a minute; with surgerycall `[CWP 病床] <you> 不送病床：先不叫玩家去開刀：<why>` instead of 「躺上去，我來開刀」 in combat, at 0 % life or with no surgeon. |
| Table prep (`<CareFixes prepsafe>`) | The same item no longer `…放不進` within 10 minutes; `[CWP 手術台] <room> 沒有 bot 能用的櫃子放 <item>` at most every 10 minutes; nothing a player placed moves. |
| Cold storage (`<CareFixes coldstore>`) | Storage decisions say 「冷藏容器（要冷藏）」; `[CWP 收納] 冷藏：<item> ×N 在 <cabinet> @ <room> 正在壞（…）` once per stay. |
| Outpost (`<HomeFixes playercare handover>`) | No 「先不做哨站的照顧傷患：哨站已經有 N 人在做」 for a player; `[CWP 交班] …：A → B｜原因：…｜原本 A：<why>` then `[CWP 哨站] A：… 放進 n/m（Relieved：交給 B），B 接著搬` and B's own 放進 N/M. |
| Turret lanes (`<CombatFixes muzzlefrom lanewall laneshoo>`) | 「砲口前／砲口後 x 公尺」 in `[CWP 砲口]` and `[CWP 友傷]`; 「本回合擋下玩家 N 次扳機」 counts presses; `[CWP 砲口] <bot> 擋住 <gun>（… 在開砲）→ 叫他讓開…`. Nobody behind the pivot or inside the hull holds a gun. |
| Escort aside (`<CombatFixes combataside>`) | `[CWP 陪同] X：交戰中讓開 Y 的射線（combataside）` at most every 10 s. |
| Boarding (`<IncidentFixes boardwater ownsortie>`) | No 不出艙 block or recall for a player at a contained vessel; no 「登艦掩護：X 暫停｜玩家命令」 without an order, and no 「→ Y｜…｜原本 X：沒出價」 hand-over right after the sortie starts; `[CWP 陪同] X：自行出艙陪同 Y（船員自己派的…）`; fewer 「換手太快」. |
| Power and tanks (`<ShipFixes switchrelay fuelgens refilltag>`) | `[CWP 電力] … 發電機沒燃料（…）`, `[CWP 電力] X（room）沒電：開關關著（設計）（…），不算缺電`; no bot charging an ethanol generator; empty single-use oxygen cells recycled aboard. |

`cwp_board check` gains, in existing groups: 手術（玩家）, 手術台整備, 哨站 (player patients), 冷藏 (two), 砲口射線, 登艦掩護,
工作板自己派的掩護不算玩家命令, 哨站搬運（換手）, 電力（燃料發電機）, 安全拆解（可充）. False failures from 2.22.6 are gone
(SetOrder patch, power ledger, state-machine dwell, far air clocks, outpost surplus holders, outpost response, duplicates).
Only failures print.

### Lines to look for in the first 2.22.7 rounds

2.22.7 has only been through the offline checks and one review round on the code; it has never run in the game. Play a
normal voyage with a stop at an outpost that has a store, ideally with some empty oxygen tanks and a full locker zone, and
(with `salvagewrecks` on) a wreck the crew has entered. Send the round lines 庫存, 雜務, 收納 and 拾回, the `cwp_board`
overview's 執行器 counts and the `[CWP RESULT]` line.

| Change (switch) | Look for |
| --- | --- |
| Stock ledger (`<StockFixes ledger>`) | `[CWP 庫存]` gap lines with their remedy; round line 「庫存：缺口 N（工作 a、建議購買 b、沒辦法 c）｜本趟用掉…｜補回…」. A gap that stays on 工作 for a whole trip with no job running is a bug to send. Off: `ledger="false"` (2.22.1's docked targets only). |
| Purchase list (`<StockFixes advisebuy>`) | `[CWP 採購]` once per stay at a store, and the bot line 「船上缺…，這裡買得到（約 … 馬克），要買嗎？」. Storage room, battery, blood and turret rounds must never be on it. Off: `advisebuy="false"`. |
| D8 files (`<StockFixes persist>`) | `persist_ok=1`; after a few trips `consumption.xml` and `trips.jsonl` under `ModConfigs/CrewWorkPriorities/campaigns/`. A Problem line about a read failure means the history was kept, not lost. Off: `persist="false"`. |
| Storage room (`<StockFixes storage>`) | `[CWP 收納] <zone>（<place>）滿了（剩 n%）→ …` once when it fills and `有空位了` once past 15 %; with `cwp_storage sale <id>` set, 待售 counts on the 收納 line. Off: `storage="false"`. |
| Wave-2 chores (`<BoardFixes jobswave2>`, next round) | Round line 「雜務：工作 N（…）｜結束…；被同類取代 0」; `exec_replaced` must be 0; `exec_placefail` near the last round's. Off: `jobswave2="false"` (each feature picks its own bot as in 2.22.6). |
| Salvage (`<IncidentFixes salvagewrecks>`, off by default) | `[CWP 拾回]` site, bundle and back lines, `salvage.go` / `salvage.back` in the players' language, 「拾回：地點 n…帶回 k 件…；因敵人中止 h」. A salvager below half a tank is not sent; one out below 30 % turns home. |
| Outside rescue (`<CareFixes outsideretry>`, on by default from 2.22.7) | 「我沒辦法把[patient]帶回來（沒有人能出去），需要別人幫忙！」 once per block, not every 210 s. |
| 12-18 storage (`<StockFixes noplace mainrepick>`, `storage`) | `[CWP 地板] 沒有地方收 X（…）→ 大家先不收這種東西，直到有地方放` once per kind; the 收納 round line's 「沒地方放 滿 N、標籤不收 N…（記住 …、放進後忘掉 …、空出位置忘掉 …）」 and 「換主櫃 N」; `[CWP 收納] 主櫃換了：…` rare, never the same kind back and forth. Self-check 「收納：沒地方放的記憶和現在的搜尋一致」. |
| 12-18 canisters (`<StockFixes emptybin shelfswap cellsuse>`) | `[CWP 回收] 空罐箱 … 改選別的櫃子`; `…（架子滿了，一趟換位）`; `換下的 … 併進 … 裡的同一種（現在 …%）`. Self-check 「空罐箱：收得下 …」. |
| 12-18 outpost (`<HomeFixes cleanupcrates stationcap stationspares stationfuel stationadvice>`) | No carry into an `allowcleanup` crate; `[CWP 哨站] 多的 … 不再搬去哨站：…（上限 …）`; `…，留在這裡當備品（這裡沒有會充的架子）`; `（船上多的，轉給哨站）`; the docked 「要你決定」 summary's outpost canister advice and storage line. |
| 12-18 chat and origins (`<HomeFixes widthfold endtags>`) | 「！拿 鋼 ５」 and 「Brady；拿 鋼」 understood on the dedicated server (self-check 「P2 聊天指令文法」 passes); `[CWP 回收] 回合結束時還停靠在 …`; F3 shows 母港搬運(…) and 手術台整備(…). |

The 2.22.6.1 checks above still apply: 2.22.7 includes the hotfix.

`cwp_board check`: 物流 (a) every stock has a target and a remedy, (b) every gap became work or advice, (c) one writer per
stock, (d) one target source, (e) the home facts match Home & Harbor; 執行器 (a) one executor, (b) no silent replacement,
(c) placing failures within the last round's scaled count + 2; 雜務 (a) no feature picked its own bot, (b) pinned jobs
held by their bot; 拾回 (a) no salvage item on friendly, neutral or outpost property or a player, (b) no live job with a
known hostile, (c) no job on a live or unvisited site, (d) no heavy suit carried on a path needing gear. Only failures
print.

### Lines to look for in the first 2.22.8 rounds

2.22.8 has only been through the offline checks (the pre-commit hook's selected checks) and one review round on the
whole; it has never run in the game. Play a voyage with a fight (an enemy sub or boarders), at least one fire and one
breach, a reactor that runs low or overheats, a casualty who needs medicine or surgery, and a stop at your own outpost.
Send the round lines 火場, 門, 反應爐, 電力, 給藥, 哨站 and 戰鬥協助, the `cwp_board check` result and the `[CWP RESULT]`
line (new fields `fire_leases fire_unstaffed door_jobs door_refused door_writers2 door_src_unknown reactor_owners
reactor_nonowner power_feed power_fixed battery_jobs welders_zeroed dose_logged dose_wrong`).

| Change (switch) | Look for |
| --- | --- |
| FireTeam on the board (`<BoardFixes fireboard>`, next round) | `[CWP 火場]` grants per burning room (up to 3 hands), 「…著火了，我去滅！」 once per incident; round line 「火場：火災 n，滅火隊租約 a（第 2 手 b、第 3 手 c、泡沫 0）；沒人能去 d（原因…）」. A hand pulled off by an enemy is not counted as 「拿不到滅火器」. Off: the 2.20.7 team. |
| DoorJob (`<BoardFixes doorboard>`, next round) | `[CWP 門] <door>：關（淹水，船 0.8 條命）← 收尾想開 → <bot>`; 門 line 「門：工作 n（關 a、開 b）、決定衝突 c…；拒絕寫入 r（玩家剛動 p…）；set_state 來源…；兩個寫入者 0」. A patrol close is no longer withdrawn as its closer walks up; doors the battle system or recovery reopened are not shut again after the incident. `cwp_board legacy` mid-round turns the one-way door chart off too. Off: each rule writes its own door. |
| Reactor owner (`<BoardFixes reactorowner>`) | `[CWP 反應爐] <reactor>：唯一主人：<bot>（降溫/上電/改自動/換燃料/看燃料）`; the 反應爐 line 「反應爐：主人 n 人次（…）；讓出 y；非主人操作歸 0 z；玩家設定保留 k；有工作沒主人 u 秒」. With fire in the reactor room the owner still runs the controls when FireSafety allows. A switched-off spare and a circuit-driven reactor are left alone (Detail 「由船上電路訊號控制」). A bot ordered onto the reactor ends the owner's lease (「有人奉命操作反應爐」). 「反應爐先交給自動」 is said only by an owner who ran the controls. Off: the four 2.22.7 hands. |
| PowerFeed (`<ShipFixes powerfeed>`, needs `starvedwhy`) | `[CWP 電力] <load>（<room>）缺電（斷線…）→ 派人修 <box>` / 問玩家繼電器 / 交給反應爐主人 / 只回報（…）; 電力 line 「電力：缺電 n（斷線修 a、繼電器問 b、反應爐 c…）；修理派出…、修好 f；電池充 g…」. With starvedwhy off, one orange 「缺電有人處理開著，但缺電原因診斷關著」 per round. Off: diagnosis only. |
| Seal per gap (`<BoardFixes weldboard>`, next round) | `[CWP 焊補] 破洞 G… → <bot> 船外焊／泡沫`; 「焊料用完 n；船外焊 o、泡沫 p」 on the damage line; a board trip the board takes back logs 「不算焊失敗、不冷卻」. Off: errands 17 and 11. |
| Help jobs (`<BoardFixes helpboard>`) | Take-over, hand-over, clear-path, battery and reinforcement sorties appear as board jobs in `cwp_board`; 認領 (b) stays quiet. |
| Medication order (`<CareFixes opiateguard lifefirst needlerenew deusizine castbandage bloodfit missingnow memokey arrestfirst>`) | One `[CWP 給藥] <bot> → <patient>（limb）：<item> …` per dose; a red `[CWP 給藥] 檢查(n)…` only when a rule is broken; 給藥 line 「給藥：記了 n 次，違規 w（…）；胸腔針警告 k」 (printed only when a dose was logged). An awake drain or tamponade operation is no longer refused for hypoxemia (surgery anaesthesia keeps the overdose-25 limit). A ventilated respiratory arrest no longer stops medical crafting. |
| Surgery call, station, dock hulls (`<CareFixes surgerycall>`, `<HomeFixes keepwatch stationpatient>`, `<BoardFixes dockhulls>`) | The surgeon's own 「…躺上去，我來開刀」 in your language; 哨站 line 「哨站：受傷說明 s；留船值班接回 r」; an orange 「留船值班 … 秒內換人」 only when the previous keeper could still hold; the dock-passage ID clash is a Detail line with dockhulls on. |
| Combat assistance (`<CombatFixes armedwindow escortgap escortammo gunnergrace stableline armoryammo>`, `<IncidentFixes covertenure>`) | 戰鬥協助 line 「戰鬥協助：第二砲手換上 n 次（緩衝擋下 h、最短間隔 s 秒、太快 0）；掩護任期擋下…、提早交還…、一分鐘內第三人接手 0；…」. A kill shot is told as a kill, not as 「傷重死了」. A cover holder who is wounded or out of rounds hands over. |

`cwp_board check` adds: 火場 (a) leases granted by the board, (b) every unstaffed fire has a reason, (c) vanilla's loop at
0; 門 (a) one deciding writer per door, (b) no Job write inside a player's touch, (c) lease want = winner, (d) no write
outside the gate; 反應爐 one owner, Override false, no spent rod left; 電力 (a) broken links answered, (b) right causes,
(c) no charging in an overload, plus a line when powerfeed is on without starvedwhy (relays: CWP120 checks statically that
no CWP file writes `IsOn`); 焊補 (a)–(c); 認領 (a) no ClaimBook hold where the board decides, (b) no claim where a board
path is on; 醫藥 (k) no dose violation, (l) no chest needle worn out; 戰鬥協助 (a) no two second-gunner picks within 10 s,
(b) no third cover holder within a minute. Only failures print.
