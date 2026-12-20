# 更新紀錄

2.6.0 以前的版本對應 Barotrauma 1.13；2.6.0 起對應 Barotrauma 1.15 與 LuaCs 外掛版。各版完整說明寫在遊戲內的 `priorities.xml`。
[English](CHANGELOG.md)
2.22.9 以前的版本在 [`docs/history/`](docs/history/README.zh-TW.md)（2.22.10 原文搬過去）。

## [2.22.9] - 2026-12-21

關掉就是原版（決定 D1）。2.20.7 的路徑都刪了：損管派工的舊挑人 P1／P2、`cwp_board legacy`、駕駛台自己的備援挑人、主刀自己的挑人。
工作板的某一種工作被關掉、只算不做、或本回合連續出錯，那份工作就交給原版（紅字說一次），不再交給 CWP 的舊程式。
2.22.6 的 12-18 遊戲紀錄證明有效的 97 個修正開關（加上 `<Board claims>`）退役、一律開；舊的設定檔照樣讀得進來。
主刀和縫合的人改由工作板授予，「船上留人」（keepaboard）成為工作板的預算，bot 拖傷患撤離、時間來得及時不再轉身去換氧氣瓶。
**玩家只被計算，從不被指派；你的命令永遠優先。**

**測試：只做了靜態檢查，從沒在遊戲裡跑過。** 一個合約步驟（C0）、四個工作包（K1–K4）、一次整合（自檢和回合行），和一輪整體審查，
修正列在下面。每個工作包、每次合併、整合和審查提交都通過 pre-commit hook 選的檢查（審查提交：XML、SCRIPTS、GREPS A8/A4、整份 LINT、
SETTINGS、BUILD DedicatedServer、INSPECT、BINDCHECK、CHECKPATCH）。沒有跑完整的 check-all（擁有者的規定）、沒有測試伺服器、沒有單元測試、
沒有實玩。2.22.9 沒有新增 Harmony 補丁（伺服器 90 個，遊戲本體 91 個）。擁有者還沒在 2.22.8 上玩過，所以照規格的退路：還沒有遊戲紀錄
佐證的 53 個還原開關留到 2.22.10 再決定。

### 更正
- 2.22.7 和 2.22.8 的說明寫「D2 還沒達成（2.22.2 以後還沒有玩過的回合）」，這是錯的：12-18 的幾場是在 2.22.6 上玩的，回合報告是
  損管舊路徑 P1 0 秒、P2 0、執行器退回 0，工作板授予 39／27／2。D2 在 2.22.7 發布前就已達成（decisionLog G20）。

### 你會注意到的
- **關掉就是原版。** `<Board mode="off">`、`mode="shadow"`、`kinds` 裡沒有的種類，或本回合連續出錯 `strikes` 次的種類：
  CWP 不派人做那份工作，由原版的船員 AI 自己做。工作板說一次「[種類]連續出錯，本回合交給原版：[原因]」（紅字）。
  下面暫留的還原開關只有自己是 false 時才跑舊的挑人；開關開著但工作板關掉時，交給原版。
- **`cwp_board legacy` 退役。** 只回一行（「關掉某個功能現在就是原版行為」），什麼都不改。
- **退役的設定。** 97 個修正開關和 `<Board claims>` 一律開（清單和說明見 `Fixes.Retired.cs`；各區：ActuatorFixes 1、BoardFixes 11、
  CareFixes 17、CombatFixes 9、DamageFixes 5、GearFixes 4、HandoverFixes 8、HomeFixes 8、IncidentFixes 7、KnowingFixes 4、
  MachineFixes 4、MindFixes 4、RuntimeFixes 1、ShipFixes 6、StationFixes 8）。設定檔還寫著它們也讀得進來；每次伺服器啟動說一次，
  你關掉過的排最前面（「…現在一律開」；2.22.2 的戰鬥設定寫「2.22.2 已移除」）。下一次寫設定時從 `settings.xml` 拿掉，原檔留在
  `settings.retired-2.22.9.xml`，主控台會說。`cwp_config get/set` 一個退役的設定會說它已退役。`<Dispatch margin>` 也退役
  （它只給已刪除的 P1／P2 用）。
- **損管** 沒有 P1／P2 了；共用規則（P3）和 A2 封洞安全保留。工作板關掉、只算不做或本回合交給原版時，損管交給原版。
- **手術上工作板。** 工作板授予主刀（緊急或快死時算救命，不然算支援）和開著的傷口的縫合者。「[病人]要開刀，我來。」／「…的傷口還開著，
  我來縫合。」／「…需要開刀，可是沒人能做：[原因]。」被拉去開刀的反應爐留守者在同一次分派裡交接反應爐並說出來。工作板的 job 不開時
  CWP 不開刀（F3 說一次）；bot 開到一半的傷口仍每分鐘用無線電求助一次。
- **駕駛台。** 沒有 2.20.7 的備援：工作板掛出駕駛 15 秒都沒派到人時，紀錄寫原因；有時鐘在跑時一個 bot 說「駕駛台沒人能去：[原因]。
  需要的話請下令。」之後交給原版。
- **砲位、值班的種類不開**（關、影子模式或被隔離）：崗位、值班和第二砲手說明原因後放手，交給原版的砲手。砲位和值班仍由砲位規劃器決定
  （見已知問題）。
- **「船上留人」是預算。** 一次要派好幾個人出水（船外救援和船員自己的增援出艙）時，名額先給最要緊的地方。船上至少留
  `<Escort keepaboard>` 個能行動的人；玩家算在內，但不會被派工。
- **換潛水裝等撤離。** bot 拖著傷患撤離、照自己的時間還來得及時，不會轉去換潛水衣或氧氣瓶；撤離結束或來不及時、或自己的氧氣瓶會先用完時
  立刻去換。
- **CPR 的幫手。** 工作板的幫忙不開、或 3 秒內沒派到人時，做 CPR 的 bot 呼叫隊友、繼續 CPR；CWP 不再自己挑人去跑。
- **查看線索** 只由工作板派人。

### 開關
- 新增：無。改成功能開關（保留；false 時那個行為不跑 CWP 的程式）：actuatorfixes.labels、incidentfixes.checklist 和 enemyvessel、
  homefixes.requests、fabhelp、craft、deconbin、stock、summary 和 rest、shipfixes.ascend 和 airalert、gearfixes.approach。
- 暫留到 2.22.10（設定視窗「進階」頁，「暫留，2.22.10 決定」；53 個，`Fixes.KeptRestore`）：jobswave2、fireboard、doorboard、
  reactorowner、weldboard、helpboard、dockhulls、outsideretry、2.22.6.1 和 2.22.7 的開關，以及 2.22.8 那 24 個開關裡其餘的。
  開著但它的工作板種類不開時，交給原版（2.22.9 審查）。
- 退役：見上面「退役的設定」。

### F3 要看的
- `[CWP 工作板] … 本回合交給原版`（紅字，每種一次）、`[CWP 設定] 已退役的設定 …`（每次啟動一次）、`[CWP 手術]`、
  `[CWP 駕駛] … 15 秒沒派到人 … → 交給原版`、`[CWP 留船]`、`[CWP 潛水裝]`。
- 回合行：工作板「交給原版：<種類> n 次」（n > 0 才印）、手術、留船、潛水裝、駕駛，以及損管那行的「共用規則 n 秒、A2 封洞安全 s 秒」。
  「損管舊路徑」和「派工比對」兩行刪了。
- RESULT：`oldpath` 刪了；新增 `shared sealsafety board_vanilla surgery_leases surgery_none keepaboard_cut helm_none retired_keys
  suit_held`。
- `cwp_board check`（只印失敗）：舊路徑 (a) 交給原版都有說明且保持關閉、(b) 暫留清單以外沒有還原開關，暫留的都還在；派工 (a) 工作板
  解出來的租約都來自求解；手術 (a)–(f)；留船 (a) 出水預算、(b) 船上已經不夠人時沒有再派人出艙；潛水裝 (a)–(b)；設定 (a) 退役的設定
  都有說明、(b) 設定說明沒有承諾已刪除的退路。

### 已知問題和估計（→ 2.22.10）
- 估計（ARCHITECTURE）：**A-9.2** 手術的預期人命＝規則列的風險 × 病人的份量；**A-9.3** 船上留人在求解後依價值貪婪削減（取代 A39）；
  **A-9.4** 換裝延後的「來得及」用 SuitRun 的期限估計；**A-9.5** 開關的佐證＝「在某回合開著、沒有退回或失敗」。A-9.1（砲位、值班的
  花費）等砲位上板時再加。
- 刪減，寫在 ROADMAP 2.22.10 並附原因：砲位和值班由工作板解題（規劃器是整體規劃；2.22.8 沒玩過；`gun.none` 和砲位回合行一起等）；
  保養和軍需的行程表；換燃料棒併入一般交換、刪 ClaimBook（reactorowner、fireboard、doorboard 暫留）；增援出艙途中補彈藥；armedwindow、
  escortgap、escortammo、stableline 的即時檢查；medical.xml 床位原因和別的模組的自由文字原因改成識別碼；反應爐台詞的事故種類
  （D-8.37 後半）；清掉 `MindContext.StateScale` 和 `Pending.Neutral`。
- `<ReactorFuel warden="false">` 或燃料種類不開時，仍跑 `<ReactorFuel>` 自己的提早換（它自己的功能，不是工作板）；2.22.10 決定要不要改成原版。
- 暫留的 53 個還原開關，等擁有者在含有它們的版本玩一場再決定。
- 還沒在遊戲裡看過：以上全部。

### 給開發者
- 刪除：P1／P2（`OldPathMeter`）、`WorkBoard.Shadow`、`Roster.Verdicts`、`App/BoardKinds.Legacy.cs`、`Fixes.LegacyRound`／`KeepInLegacy`、
  三個參數的 `WorkBoard.Guard`、`Actuator.FellBackFor`、`FreeNeed.Legacy`、駕駛的 `PickHelmsman`、`Surgery.PickSurgeon/PickCloser`、
  `Patients.TreatSpec/CarrySpec/SeekCareSpec/PassedOver`、退役的 `Fixes` 欄位和 `Fixes.Retire`（整理時）、砲位的 C0 空殼。
- 新增：`WorkBoard.Isolation`、`WorkBoard.Budget`（`GrantBudget`、`KindSpec.Budget`、`BoardJobs.JobBudget`）、`SurgeryJobs(.Checks)`、
  `DivingGear.CarryHold`、`HelmWatch.NoGrant`、`Dispatch.SharedRules`、`Fixes.Retired.cs`、`Leases.FaultingProbe`（Dev 的出錯注入）、
  `DevTest.OffVanillaSmoke`。
- Lint：R33／R34／R35 的 legacy 標記豁免拿掉（只剩 `// R36 kept <key> 2.22.10`）；R36 562 → 0；R23 8 → 2（砲位的 Ask，刪減項 1；
  jobswave2 的差事登記，暫留）；R22 396 → 384；R20 126 → 125。`tools/hotpaths.txt` 加了預算、手術評估、空手人數、換裝延後；R19 不變。
  SETTINGS 檢查和自檢 設定 (b) 會抓承諾已刪除退路的設定說明。
- REFERENCES R129–R135。憲法 v1.0.1（第 14 條的過渡完成；G21）。

### 審查後的修正
- 關掉真的是原版：jobswave2、helpboard、fireboard、doorboard、weldboard 開著但工作板種類關掉、只算不做或被隔離時，舊的挑人不再跑
  （BoardJobs.OldPicks、Teamwork.HelpToVanilla、救火隊交給原版、淹水／火災／巡門的關門挑人、船外焊補和泡沫）；CPR 幫手自己挑人刪了。
- 手術：工作板或 job 在開刀中途關掉時，開著的傷口仍有無線電求助和一行 F3；授予前先看病人能不能開（被拒的手術不會白白放掉反應爐的
  栓繩）；不會再說錯「反應爐交給 X」；評估每秒快取（每次求解不再對每個 bot 跑 LINQ）；乘客沒人能開刀的消息只說一次。
- 執行器建不起原版目標只寫一行交給原版，寫的是「建不起」，不是「出錯」。
- 自檢：舊路徑 (b) 暫留的開關不見了也算失敗；潛水裝 (a) 用延後本身的條件（換氧氣瓶是對的就不再紅字）；留船 (b) 只在船上已經不夠人
  還又派人出艙時才算失敗；新增 設定 (b)；派工 (b)（R26）仍是 LINT 規則，不做即時行。
- 設定：退役設定的說明把你關掉過的全部排在最前面，用房主的語言；備份每個版本一份並說出來；`cwp_config get/set` 會說「已退役」；
  strikes、outsideretry、coverwait、craftincrisis、手術 operate 的說明照實寫；`<Dispatch margin>` 退役。
- 文字：`priorities.xml` 的設定說明、主控台說明和兩個主控台回覆不再承諾 `cwp_board legacy` 或 2.20.7 的退路；README、COMPATIBILITY、
  TESTING、ARCHITECTURE 和問題回報範本改成「關掉就是原版」。
- 協作挑人、借東西、健康掃描器的名冊判斷重新記進 RosterSweep。

### 複查後的修正
- 救火：fireboard 開著、救火隊交給原版時，不會再 3 秒後把每場火都判成「沒人能去」而圍堵（那會讓所有人都不救火）；改用真的能去的
  人數。火場自檢多一行。
- 第二波雜務（換燃料、換電池、滅火器、砲彈、彈藥管理、隨身武器、代領武器、殭屍病解藥）和戰備換裝：jobswave2 開著但工作板的雜務關掉、
  只算不做或被隔離時，不派人（原版）；舊的挑人只在 jobswave2 本身關掉時跑，並算進 雜務 (a)。
- 搆不到的破洞：weldboard 開著但工作板沒在排損管時，不再定沒人會執行的泡沫或船外計畫，判定也不再擋原版的焊工。
- CPR 幫手：授予的跑腿拿不到東西時，工作留在工作板上給別人（那個 bot 一陣子不再被派），救人的只呼叫一次。
- 抬人在「只算不做」時重新發出工作（影子紀錄和病人的計畫看得到）；新增自檢 醫藥 (k)。
- 留船 (b)：船上不夠人時，出艙的人回到船上不再被當成失敗。
- 設定：退役設定的備份檔名一定合法（找不到版本時用 "unknown"）；備份寫不進去時說一次，退役的設定先留著，設定照樣存得進去。
- 手術：傷口開著卻沒人在做（醫官倒下或被叫走、沒人來縫）的病人，重新有人急救、也會呼叫 CPR；只有真的有人在開刀或縫合時才先不治療。
  手術 (b) 會報告傷口開著沒人在做、治療卻還被收回的情況。
- 救火：交給原版時（fireboard 開著、救火隊沒在排），傷兵重新把火交給沒受傷的人。
- 搆不到的破洞：weldboard 開著但工作板沒在排損管時，不再做「搆不到、全船擱置」的判定和無線電（那會擋住全船，原版焊工卻照樣去）；
  改用每個焊工自己的放棄紀錄。
- 留船 (b)：工作板的出艙轉成一般護衛後回到船上的人，不再被算成新出艙。
- 手術：醫官被叫離開著的傷口（逃火、逃水、打仗）時不再算還在做，病人在等人縫合的期間有人急救、也會呼叫 CPR。
- 給藥自檢：只有這台手術自己的醫官或縫合的人不檢查；替同一個病人治療的其他醫護照常檢查。
- 出艙救援：工作板的雜務關掉或被隔離時，救援行動馬上結束（原版接手時 F3 和逾時監看不再顯示過期的「等待中」「前往中」）。
- 留船：船外的人手上的水中位置或出艙交給船上的人時，算成新出艙；一次派好幾個人時 `<Escort keepaboard>` 也守得住。
- 留船：水中位置或出艙交給已經在船外的人時，不算進 `<Escort keepaboard>`（沒有人離船），不會被削掉，也不會用掉最後一個空出來的人手。
- 出艙救援：交給原版後，F3 和病人計畫裡舊的「等待：附近還有 X」「出艙救援失敗，稍後重試」也會清掉。
- 給藥自檢：手術停了、傷口還開著，原本的醫官改以醫護身分治療這個病人時，照一般醫護檢查。
