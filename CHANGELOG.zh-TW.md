# 更新紀錄

2.6.0 以前的版本對應 Barotrauma 1.13；2.6.0 起對應 Barotrauma 1.15 與 LuaCs 外掛版。各版完整說明寫在遊戲內的 `priorities.xml`。
[English](CHANGELOG.md)
2.22.9 以前的版本在 [`docs/history/`](docs/history/README.zh-TW.md)（2.22.10 原文搬過去）。

## 2.22 一頁看完（2.21.3 → 2.22.10）

從 2.21.3 到 2.22.10，CWP 從許多各自的幫手，變成每個船上系統都發布到**一個工作板**。工作板把每件工作交給一個 NPC，當成有人盯著的租約；
用預期的人命計價（每條命一樣重，玩家 = NPC = 乘客），從不派人去變成第二個傷患，把玩家算成人手但從不指派。你的命令永遠優先。
從 2.22.9 起，**關掉功能就是原版**：2.20.7 的路徑和 `cwp_board legacy` 都沒了。2.22.10 把這條線整併起來：船員只有兩個新行為，出港召回和停靠時的雜事（`<BoardFixes dockscope>`）。

### 依船上系統，改了什麼

| 系統 | 船員現在做什麼 | 從哪版 |
| --- | --- | --- |
| 損管與水壓 | 破洞事件，每個破洞一個負責人；損管工作由工作板派、原版目標執行；船太重下沉時補壓艙破洞；房間變致命前先撤離；進水艙區關門（不關在玩家身上）；每扇門一個負責人；事件後的收尾清單 | 2.22.0-2.22.8 |
| 火災 | 工作板上每個房間一隊滅火，20 秒沒讓火變小就換人，滅火器放回去 | 2.22.4、2.22.8 |
| 電力與反應爐 | 一個反應爐負責人（降溫、啟動、燃料棒、自動）；每個斷電的重要裝置都有原因；餓電線路去修；電有餘時充電池 | 2.22.3、2.22.8 |
| 醫療 | 每個傷患一份照護計畫；誰治療、誰搬由工作板決定；就地 CPR 和救命藥；主刀和縫合由工作板指派；可稽核的給藥順序；抽血、驗血型、配血；延後的治療在下一個平靜時做 | 2.22.6-2.22.9 |
| 戰鬥 | 敵船事件；戰鬥崗位和一份砲手計畫；射線上有船員不開火；登船隊掩護在敵船上的玩家；玩家在外面被包圍時派武裝支援；出擊前補彈藥 | 2.22.2-2.22.8 |
| 船外 | 陪同命令、找路回船、出艙救援會換出口並說明為什麼放棄；搜刮船員進過的沉船和遺跡（預設關） | 2.22.5-2.22.7 |
| 後勤與庫存 | 整趟航程一本庫存帳；缺貨變成搬、補、回收、製作或搜刮的工作，否則一句「去買這個」；每件後勤雜事都是工作板工作 | 2.22.7 |
| 母港與哨站 | 母港留守、哨站補貨和製作、聊天要求、哨站上限、備品和燃料 | 2.22.2-2.22.8 |
| 航行與出港 | 一個 NPC 掌舵（不亂換手）；船下沉時自動駕駛上浮；**任何哨站都會出港召回**，沒回船的人點名並說明原因 | 2.22.0-2.22.9、**2.22.10** |
| 船員與發話 | NPC 只依船員能知道的事行動；個性來自原版特質；平靜時無線電自由，危機時才限制（D7） | 2.22.3-2.22.6 |

### 還剩下的開關

完整清單、預設值、範圍和說明在 [docs/generated/SETTINGS.md](docs/generated/SETTINGS.md)。2.22.10.2：287 個功能開關（false = 那個行為用原版）、
373 個數值、16 個維運設定，以及分頁「進階（暫留，2.23 決定）」上 **48 個暫留的還原開關**，它們的 false 仍跑 2.22.8 的行為。
留著是因為擁有者還沒在 2.22.8 或 2.22.9 玩過一回合（D-10.1），由 2.23 決定。2.22.10 有五個舊還原開關改成功能開關（D-10.2）：
`<HomeFixes stationadvice endtags widthfold stationpatient>` 和 `<CombatFixes armoryammo>`。2.22.10 新增：`<Departure recall="true" recallwait="90">` 和 `<BoardFixes dockscope="true">`。
2.22.10.1 新增四個功能開關：`<CareFixes bringacross wearoff roundclock holdround>`（都是 true）。
2.22.10.2 新增十個功能開關：`<CareFixes urgentonly cutinarrest makeroom prepurgent propofol surgerycraft clinic>`、
`<StockFixes surgical homelist>`（true）和 `<HomeStock append>`（false）。

### 重要指令

`cwp_board why <NPC | 工作>`（為什麼是這個 NPC、多救幾條命、第二名是誰）、`cwp_board check`（自檢）、`cwp_config`（你的設定檔：`get`、`set`、
`reset`、`import`、`preset`）、設定視窗（ESC → CWP 設定）、`cwp_items`（CWP 拆掉或合併了什麼、不認得的物品）、`cwp_compat`（改同一個方法的其他模組、
模組轉接）、`cwp_log <區域> key|detail|off`（每個主控台區域印多少）。完整表格在 README。

### 被取代

| 以前的行為 | 被什麼取代 |
| --- | --- |
| 2.17.1 先修基地的損管路徑（P0） | 2.22.4：刪除；損管工作由工作板派 |
| 2.20.7 的損管挑人 P1／P2、`cwp_board legacy` | 2.22.9：刪除；關掉就是原版 |
| 2.21.0 遠距開火（`<FarFire>`，拉長砲塔距離） | 2.22.2：移除；用原版 AI 的 35 公尺 |
| 2.21.3 `AIObjectiveCombat` 上的火力協同補丁 | 2.22.2：移除；只留 `UseWeapon` 上的開火判斷 |
| 2.22.2 一直開著的發話上限 | 2.22.3：危機模式（D7：平靜時自由聊天，只有危機時有上限） |
| 2.22.2 戰後工作（PostBattle） | 2.22.5：每次破洞、火災、敵船戰鬥後的收尾清單 |
| 2.22.6 每個後勤功能自己挑人 | 2.22.7：工作板工作（還原開關 `<BoardFixes jobswave2>`，暫留到 2.23） |
| 2.22.6 主刀自己挑人 | 2.22.9：主刀和縫合由工作板指派 |
| 2.22.6 keepaboard 是固定規則 | 2.22.9：工作板上的派工預算 |
| 2.20.6 出港召回（只在自己的站，直接命令每個 NPC） | 2.22.10：出港狀態機，任何哨站，召回是工作板工作 |
| 2.22.0-2.22.8 的修正開關（97 個）和 `<Board claims>` | 2.22.9：退役，一律開 |

### 移除的設定

退役的設定一律開；舊設定檔裡寫到的，每次啟動提醒一次並忽略那個值。每個設定和它自己的說明在
[docs/generated/SETTINGS.md](docs/generated/SETTINGS.md#retired-keys--已退役的設定)。

| 區段 | 退役版本 | 設定 |
| --- | --- | --- |
| `<ActuatorFixes>` | 2.22.9 | damage |
| `<BoardFixes>` | 2.22.9 | lives, layers, risk, paths, events, deadletter, damageboard, jobs, shadowappraise, helmhold, poststakes |
| `<Board>` | 2.22.9 | claims |
| `<CareFixes>` | 2.22.9 | treatbackoff, errandlapse, surgeryroster, lendroster, huskroster, bedrange, dragpath, selfloan, effectcheck, missingwhy, nobedcall, postbattlecare, careplan, explicitstakes, rescueboard, evaccarry, casualtymachine |
| `<CombatFixes>` | 2.22.9 | standaside, gatecache, encounterteam, stayinside, stayholes, muzzlelanes, playerguard, turretlane, lanerescue |
| `<DamageFixes>` | 2.22.9 | realclocks, fireclock, teamleased, openoffers, leakmemory |
| `<GearFixes>` | 2.22.9 | combatgear, rating, firstpick, fairyield |
| `<HandoverFixes>` | 2.22.9 | endcause, budget, worthagain, watchdog, selected, backlogall, backlogspeaker, claimspecs |
| `<HomeFixes>` | 2.22.9 | surplus, stationstock, stationtidy, departure, loop, watch, playerfirst, fabseen |
| `<IncidentFixes>` | 2.22.9 | boarding, extract, turretfirst, breach, fire, waterparty, survey |
| `<KnowingFixes>` | 2.22.9 | catchup, alerttell, parasite, stale |
| `<MachineFixes>` | 2.22.9 | shipmode, botmachine, leasemachine, mirrors |
| `<MindFixes>` | 2.22.9 | statescale, coverclass, noguess, cjkspace |
| `<RuntimeFixes>` | 2.22.9 | slicer |
| `<ShipFixes>` | 2.22.9 | ballastsinking, airneed, playersuit, outsideedge, evacuate, suitdeadline |
| `<StationFixes>` | 2.22.9 | suitlead, gunpost, recall, contentcache, perf, track, sonarhide, stowfire |
| `<Dispatch>` | （自己的說明） | margin |

2.22.10 從退役表拿掉（D-10.23）：2.22.2 隨 2.21.3 戰鬥補丁一起退役的十二個 `<CombatFixes>` 設定（meleeassist、assistrange、meleestick、callback、
callbackhurt、standoff、standoffrange、backoff、flank、flanktime、retarget、holdsee）和 `<Dispatch enabled>`。舊檔還寫著的，改成一般的「不認得的屬性」
警告，每次載入每個設定一行。

## [2.22.10.2] - 2026-12-22

救命的醫官。12-21 那局的醫官知道要做什麼，卻拿不到器械：針在停靠的船上、手術包正被助手搬走、手術還在等不急的肋骨。2.22.10.2 讓醫療
工作只有**一條物資規則**（能拿什麼、從哪裡拿、為什麼不能拿，判定一次，拿的就是判定的那一件）；讀 Neurotrauma 自己的資料，不留第二份；
醫官開刀時由助手去拿東西、整備手術台；手術耗材進庫存帳；醫官會建議前哨站的診所。這個版本由作者命名為 2.22.10.2 並要求加入新行為（記錄
在案的憲章第 11 條例外，和 2.22.10.1 一樣）。每個新行為都有功能開關，預設開；關掉就是 2.22.10.1。**玩家算人手但從不被指派。你的命令永遠
優先。bot 從不花你的錢。**

**測試：只有靜態檢查，從沒在遊戲裡跑過**（每次提交的 pre-commit 選定檢查、兩邊組建、發布前的範圍檢查）。

### 你會注意到
- **快死的病人只開救命的刀**（`<CareFixes urgentonly>`）。病人倒下或有死亡倒數時，不急的術式（固定骨頭、頭骨）留到以後，同一肢的也
  一樣；縫線數量照剩下的肢算。
- **有人做 CPR 時，心跳停止也照開救命刀**（`<CareFixes cutinarrest>`）。心跳或呼吸停止時，就地的緊急手術，只要計畫處理推定的原因
  （夠強的心包填塞或氣胸；這是近似），而且有別人（bot 或玩家，不是主刀）在做 CPR 或 AutoPulse 在跑，就繼續。手邊有針就先插再切
  （胸腔撐開後 Neurotrauma 不准插針）；20 秒內拿不到針就不插，手術照開。主刀會說「繼續 CPR」（呼吸停止時是另一句）。
- **拿器械前先騰位置**（`<CareFixes makeroom>`）：先拿手術包，再收起一件不在計畫裡的東西，最後才丟（從不丟武器、潛水裝或別人的東西）；
  拿一件把另一件計畫要用的擠掉，馬上換方法。
- **醫官拿的就是判定的那一件。** 缺什麼一次說完；缺好幾件手術包的工具時先拿手術包；挑好的那件為這次手術認領，跑腿、補給和整備都不會
  拿走它。唯一的一件正被別的差事拿著時，醫官等它（最多到拿東西的時限），不取消手術。重挑次數每一件分開算，不是整台手術一起算。接手縫合
  的人用自己的權限和救命規則去拿（可以用碼頭另一側的）。
- **助手去拿，醫官開刀。** 正在治療、開刀或有病人在等的醫官，只有沒別人能去時才被派去跑腿；助手的路程在工作板上也只算一半。收件人口袋
  滿了，東西放進他那間的櫃子（那間任何能放的收納），不然放在他腳邊，掃地不會收走。掃地也不收正在用的手術器械。
- **拖著的病人真的到手術台。** 有死亡倒數的病人，擔架的優先度高過原版急救，拖到那間有通氣的手術台；醫官到了，只有手上有能治的東西
  才接手，病人需要 CPR 時馬上接手（CPR 不用物品，而別人抓著病人時原版的醫官會等）。沒拖動病人就結束的，寫「沒拖到」，不寫「完成」。
- **手術台整備好**（`prep`，有人等救命刀時還有 `<CareFixes prepurgent>`）。手術台的格子（麻醉氣瓶、透析器或解毒濾芯）照它自己的定義，
  手術包、縫線、引流管和針放在手術台那間的櫃子，東西照物資規則拿（先選好誰去）。整備從不搬醫官正要去拿的手術包、針、縫線。`prepsafe`
  關掉時照舊跑 2.22.6 的規則（家裡任何沒人拿的，最近的先）。
- **以 Neurotrauma 的資料為準。** 手術包工具讀自 Neurotrauma 的按鈕表，手術器械讀自 `surgerytool` 標籤，治療要的技能讀自物品自己的提示
  （gelipack 現在照 Neurotrauma 要醫療 40；CWP 只留比較嚴的值）。模組的手術包照 Neurotrauma 的認法也能用。對不上已載入病症的宣告
  （Enhanced Armaments 的醫療包）改從物品效果推。移植、截肢會寫「bot 不做」。
- **沒鴉片時用 propofol**（`<CareFixes propofol>`）。它會讓呼吸變淺、血壓下降，也可能引起心室顫動；有鴉片仍先用鴉片。
- **手術耗材進庫存帳**（`<StockFixes surgical>`）：縫線（一次加工 16 條）、每張手術台一個麻醉氣瓶和一個透析器或解毒濾芯、每種緊急術式的
  耗材各 2；骨內固定只報告。`<HomeStock append="true">` 讓你寫的 `<Target>` 加在預設之後，不取代（預設 false：照舊）。
- **缺手術用品時做**（`<CareFixes surgerycraft>`）：救命手術缺的東西（兩側能用的不夠，例如兩肢只有一條縫線）交給危機做藥。碼頭另一側
  有的改成送過來。
- **在家說下個港口要買什麼**（`<StockFixes homelist>`）：停在你的哨站時，每次停靠一次，說家裡補不到、下個港口要買的（家裡有商店時附價格）。
- **前哨站診所建議**（`<CareFixes clinic>`）：停在有診所的前哨站，醫官對每個病人每次停靠說一次：船上治不了、或要開很久的刀，這裡的診所
  治得好，大約多少錢（遊戲自己的價格）。你在診所排了之後，bot 不開那台不急的刀。
- **原因只寫一個、寫清楚。** 物資被拒只寫一個原因：另一側、上鎖、站方、危險源旁、已有人去拿，船上一件都沒有時寫「船上沒有」（以前寫「走不到」）。
- **哨站照護提醒**只在原因種類變了才再說，不會因為裡面的數字變了就再說。

### 開關
新的功能開關（都是 true；false = 2.22.10.1）：`<CareFixes urgentonly cutinarrest makeroom prepurgent propofol surgerycraft
clinic>`、`<StockFixes surgical homelist>`；新的 `<HomeStock append>`（false）。功能開關現在 287 個（+10），數值 373、維運 16、
暫留還原開關 48。`<CareFixes pressure>`（降高血壓）原本計畫有，但沒做也沒有開關：Neurotrauma 的血壓是增益效果，沒有治療列能對準它。留到 2.23。

### F3 要看什麼
- `[CWP 手術] X 拿掉不急的術式：…（…，只做救命的：…；<CareFixes urgentonly>）`
- `[CWP 手術] M 替 P 心跳停止中開刀（C 在做 CPR）：…；推定原因 …（近似）`、`… 開刀前先替 P 插 …`、`… 不先插針，直接替 P 開刀`
- `[CWP 手術] M 拿 X 時把要用的 Y 擠掉了 → 之後先騰位置…`（每台手術應該最多一次）
- `[CWP 手術] M 去拿 X #id（…）`、`要的 X 已有人去拿，先等（最多 n 秒，不取消手術）`、`拿不到 X（船上沒有）`
- `[CWP 手術台] B：…（物品 #id 從 …）`、「完成」；`第 n 格（…）是空的，船上沒有可用的（交給庫存帳的手術耗材列補）` 每 10 分鐘，只在真的沒有時
- `[CWP 協作] 傷患後送：… 交給 M 就地做 CPR`；`[CWP 協作] 醫療補給：A → B（醫療用品 X #id）完成`
- `[CWP 醫藥] 手術缺 X（P；船上兩側能用的不夠），交給危機做藥`；`[CWP 醫藥] 診所：P：…；這裡的診所治得好，合計約 n 馬克`
- `[CWP 採購] 家裡補不到，下一個港口要買：…`；「庫存」行的 `手術耗材列：…`
- `cwp_board check`：新群組「物資」「NT 契約」；「手術」多了手術台整備的檢查。

### 已知問題和近似
- A-10.12：停止的原因是從針壓著、超過嚴重門檻的徵象推定的，不是診斷。
- A-10.13、A-10.14：忙碌醫官的跑腿成本是固定的等待（照護中 30 秒、正在開刀 60 秒），不是病人自己的時鐘。
- 玩家做的 CPR 也算掩護；玩家停手，1.5 秒後手術停。
- 留到 2.23：完整的 MedFetch 工作板差事；把病人放上手術台做透析、解毒濾芯或麻醉氣；靜滯袋；bot 做移植和截肢；裝填消毒噴霧；非醫療的
  物資規則、SupplyNeed 列舉和全域 CheckItem 後置；從 Neurotrauma 的表產生術式列、把它的 ID 集中到轉接；Hardmode 主動脈破裂；自動購買；
  血壓規則；血壓或氧氣低時不用 propofol；`RescueGate.Reachable` 和 `BuddyAid.FetchFilter` 搬到物資規則；收納和整理避開保留的手術器械；
  交東西時走到搆不到的櫃子。

### 給開發者
- `Domain/Supply/SupplyRules`（純的判定順序和字詞，追加 `SupplyMiss.NoneAboard`）在 `Logistics/Supply/SupplySource`（Judge、Pick、
  Count、Has、Explain、Fetch、Claim）之下；lint 棘輪 R40（物資規則以外的物資判斷；基準 73）。手術台整備用 `SupplyAsk.Table`。
- 手術：`op.Ask` 帶 `SurgeryJobs.OperateKey`；`FetchStart` 認領、`ReleasePick` 放開；`FetchWaits`、`NeedleFailed`；`CloseGranted`
  重建接手者的問法。`Surgery.ClinicQueued` 讀 `OutpostClinic.Queued`。
- REFERENCES R153–R158、R160–R170。複查修正：decisionLog G46。

## [2.22.10.1] - 2026-12-21

12-21 那局（2.22.10、Neurotrauma、停在自家哨站）的緊急修正：你待在站裡，胸針壓著心包填塞 7。沒有人換針，因為五支針都在停靠的船上，
原版找東西不會跨過碼頭；開刀提醒只講肋骨骨折；你倒下後，原版 120 秒就結束回合，CWP 還在說「約 3 分鐘後死亡」。
`<CareFixes>` 加了四個開關，預設都開；關掉就是 2.22.10（或原版）。**玩家算人手但從不被指派。你的命令永遠優先。**

**測試：只有靜態檢查**（兩邊組建、lint、設定標籤、文字、產生的文件、pre-commit 範圍模式）。沒有在遊戲裡跑過。

### 你會注意到
- **救命藥會從碼頭另一側送過來**（`<CareFixes bringacross>`）。病人危急（或那一樣現在能救命）、藥只在碼頭另一側時，工作板派一個人去拿那一件、
  交到醫官手上，CPR 中也一樣。拿的是最好的那一種（是針，不是比較近的止痛藥）、就是醫官選的那一件；身邊有繃帶之類的小東西可用時也照叫；
  只交給真的能去救你的醫官（不交給被哨站名額、反應爐看守或別的 bot 的急救工作擋下的人）。工作板 3 秒內沒派到人時，醫官自己去拿那一件；
  跑腿進行中，原版醫官在自己這一側找不到而放棄時，不會被停手一分鐘；把幫忙拿的工作關掉時，已經在路上的跑腿會送完。
  你的急救工作換給別的 bot 時，跑腿也改送給那個 bot；回合中關掉 bringacross 也一樣收掉跑腿（已經在路上的送完，不再派新的）。
  CPR 中沒人能送、或叫了沒人來時，醫官自己跨碼頭去拿那一件，跟同一側一樣（以前一直 CPR、什麼都沒來）；拿不到就繼續 CPR，做藥也算缺（現在拿不到的當下就記下來，醫官不會每一格都重新去拿同一件）。
  跑腿送藥中病人倒下要 CPR 時，醫官不會馬上停下 CPR 再去拿第二支（第一支還在路上）：CPR 的等待從 CPR 開始時算，現在也算進跑腿的路程（以前不管多遠都只等 20 秒，醫官還是跨碼頭去拿第二支）。
  哨站分開或關掉 CPR 跑腿時，跑腿也收掉。開刀的器械、縫線和工具包在另一側時，醫官也是去拿那一件。
  救命做藥時，每一份都鎖著、禁用、或在另一側又沒辦法派人送（醫官自己去拿也失敗），才算缺；胸針快失效時從可以換針就開始算，不用等病症危急（現在也真的傳到做藥那邊，針會在舊的失效前做好，不是等病症危急才做）。
  放在已知危險源（輻射源）旁邊的那一份，病人危急時當最後手段照樣送過來，跟同一側一樣；不危急的沒人會拿，做藥就做一份（以前沒人拿、也沒人做）。
  病人躺在相連、但不是我們的船也不是自家哨站的地方時，不會從碼頭另一側送東西過去。
  所有權不變：船上的一律是船員的；哨站的只在船員兩側都沒有能用的時候才拿。側別規則本身保留：原版用名稱找東西真的不找停靠的哨站
  （VANILLA-NOTES，Ref R151）。
- **胸針快失效就是救命工作**（`<CareFixes wearoff>`）。針壓住的病症有了期限（針效剩多少、每秒 0.15，再加上漲到危急的時間、每秒約 0.5）。
  可以換針時（失效前約 200 秒）或已經失效，換針就是帶著這個期限的救命工作；哨站的名額、留守、出航召回和反應爐看守都不擋醫官，跟危急一樣。換針那兩行（`needlerenew`）改成失效前約 200 秒就換，不再是 100 秒。被針壓著的病症就算
  掃描器還看不到也算開刀需要；先講最急的術式（心包引流先於肋骨）。對你的開刀提醒會加上期限（「胸針約 N 秒後失效，之後心包填塞會很快惡化」），
  越接近越常說：5 分鐘、2 分鐘、45 秒（用警告），失效後每 30 秒。沒辦法提開刀時（沒有病床、現在沒人能開、戰鬥中、不在家），
  可以換針以後，最近的醫護還是會單獨提醒期限、要換一支新的（正在挨打時不說）；不管哪一句帶著期限，每段只說一次。
  超過 90 秒的期限用分鐘說。被針壓著的氣胸從 15 才算（能插針的強度；以前從 5 算，叫你換一支沒人能插的針）。
  有更急的病床需要或術式時照樣先講那個，期限另外說。你看起來還好時也會來換針：針壓著時心包填塞大約 7、氣胸 15-20，
  低於原版急救會處理的程度，生命值滿時以前沒有 bot 會來（也不會去碼頭另一側拿針），要等針退掉。針把病症壓在剛好可以換針的強度
  （心包填塞 5、氣胸 15）時，換針不會再每秒開了又關，提醒和期限也不會在兩種需要之間輪流說。
  針插著時 Neurotrauma 每幾秒讓病症上下跳 2（心包填塞 4.3／6.3）：現在跳低的那一步也會給換針（針還在時從該列起點再低 2 起算；第一次插針還是 5 和 15），
  帶著針的醫官不會在那一步放棄或說你好了，開刀也一定包含提醒時答應的心包引流（以前可能只為肋骨開刀、打開胸腔，反而不能再插針）。
  針退掉以後的提醒只說一句（「針已經失效，心包填塞正在上升，現在就要換一支新的」）。
  低 2 起算只用在胸針、而且 needlerenew 和 wearoff 都開著：失血 28-29 不再打食鹽水或林格氏液，創傷性休克 28-29 不再給嗎啡或鴉片（那些列照舊從 30 起）。
  舊針還插著時現在真的會換：Neurotrauma 的針頭對舊針每一點扣 100 分（避免 bot 濫用），舊針 25 時約 −2500（換針點 30 時約 −3000），所以以前沒有 bot 會給、去拿或送新針，
  要等舊針退光，跟 2.22.10 同一刻。needlerenew 和 wearoff 都開著時，現在可以給的換針不再算這個扣分（還沒到換針點時照扣）。
- **回合鐘**（`<CareFixes roundclock>`）。所有玩家都倒下時，原版 120 秒後結束回合（昏迷也算，不只死亡）。倒下的玩家的急救、幫忙拿、抬人工作
  改用這個時間，算救命；傷勢描述會說「約 N 後回合結束（玩家全倒）」（死亡時間是 CWP 自己的預估，不再寫成 Neurotrauma 估的）。
- **還在救你時回合先不結束**（`<CareFixes holdround>`，要 roundclock 和傷勢預測開著）。有我們的 bot 拿著你的急救或幫忙拿工作、在替你 CPR 或開刀，
  而且預估不是 10 秒內死亡時（有 bot 在替你 CPR 時不看預估），回合鐘停在剩 45 秒，一回合最多延長 300 秒。開始在聊天室說（每次倒下只說一次），
  結束也說（過世、時間用完、開關關掉；「沒人在救」和「救不回來」要 30 秒內沒再延長才說，說的是那時剩的秒數），醒來、離線或原版鐘停了不說；之後約 45 秒結束回合。
  停了以後要過 30 秒才會再延長。你自己結束回合照樣立刻生效。兩個以上玩家時，別人正在被延長就不說結束；過世時還有別人倒著，也要等 30 秒，
  而且說「最多約 N 秒」（可能有人重生讓鐘停下）。說過要結束以後又延長，會再說一次開始。關掉 CWP 也會停止延長。
  延後要說的結束還沒說你就過世時，聊天室改說回合要結束（過世了），不再什麼都不說；原版鐘停過或你離開過之後再延長，會再說一次開始；
  延長額度剩不到 1 秒就不再開始延長。說過要結束以後，不論說的是誰，每個玩家下一次延長都會再說開始（以前兩個人倒著時，
  另一個人的延長可能在聊天室說要結束之後默默接上）；醒來要撐過 30 秒才算醒來：治療中生命值在 0 上下來回時，不會每倒一次就說一次開始。
  結束那一邊也一樣等：醒來（或原版鐘因為你醒來而停下）要撐過 30 秒，等著說的結束才取消；又倒下、30 秒內沒有人延長，聊天室就說回合要結束
  （以前聊天室可能停在「回合先不結束」，120 秒後回合一句話都沒有就結束了）。兩個以上玩家時，被延長的玩家在其他人都倒著時離線，
  現在會說結束（「離線了」；以前停在「回合先不結束」，約 45 秒後回合結束）；另一個玩家生命值在 0 上下來回時，不會每 30 秒再說一次開始
  （只有原版自己會再說「全員倒下」那句、也就是沒人能重生時，才馬上再說一次）。等著說的結束，玩家在等的時候過世或離線，
  現在照原本已經等的時間算（以前重新等 30 秒，可能回合都結束了才說）；玩家倒著又連回來時，說的是真正的原因，不是「離線了」。

### F3 要看什麼
- `[CWP 急救] <醫官>：<病人> 要的 <藥> 只在碼頭另一側（…）→ 請人送過來`，接著 `[CWP 急救] <跑腿的人> 從碼頭另一側拿 …`。
  跑腿還在路上時，正在送的那一樣，不處理的原因會寫 `在碼頭另一側，正在送過來`；跑腿的那一行是
  `[CWP 協作] 醫療補給：<跑腿的人> 替 <病人> 從碼頭另一側拿 …`。
- 沒有一起說開刀、單獨提醒期限時（可以換針以後）：`[CWP 病床] <玩家>：…的暫時處置約 N 秒後失效，已提醒要換（沒有一起說開刀）`。
- `[CWP 給藥] 提醒：… 胸針快沒了 …` 會多一段 `約 N 秒後<病症>危急`。
- 沒人接跑腿時：`[CWP 急救] <醫官>：沒人能從碼頭另一側送 <藥>，自己去拿（…）`；拿不到時：`… 自己去碼頭另一側拿 <藥> 沒拿到 … → 工作板再找人`。
  CPR 中：`[CWP 急救] <醫官>：<病人> CPR 中，<藥> 只在碼頭另一側，沒人能送 → 自己去拿（…）`，拿不到時 `… 沒拿到 … → 先 CPR`。
- 針已經退掉時：`[CWP 病床] <玩家>：…的暫時處置已失效（N，約 N 秒後危急），已提醒要換（沒有一起說開刀）`。
- `[CWP 急救] 回合鐘：<玩家> 全員倒下，<bot> 正在救 → 回合先不結束` 和 `… 不再延長（<原因>；共延長 N 秒；原版剩 N 秒）`；
  延後說的聊天室訊息在主控台是 `… 30 秒內沒再延長 → 聊天室說回合要結束`，或 `… 過世了（原本等著說「…」）→ 聊天室說回合要結束`。

### 給開發者
- `HomeScope.RescueAcross`（純規則，自檢）；`RescueGate.NearestAcross`、`ReachableOrAcross(Count)`、`HardGatedOnly`；
  `Resuscitation.AskAcross`（不喊 CPR 的 Help 工作）；`AIObjectiveOperate` 跨碼頭拿指定的那一件。
- `Triage.Lapse.cs`（`LapseOf`、`LapseSeconds` 自檢、`Deadline`）、`MedicalKnowledge.Known`、`OpOrder`；`Triage.Round.cs`（`RoundLeft`、
  `HoldRound`，只在伺服器）。REFERENCES R151、R152；VANILLA-NOTES 更正（倒下也算；有人用自由視角時鐘不走）。
- 審查修正：`FirstAidRules.MayGo`（急救判定在急救閘門之後的規則，跑腿也問）；`RescueGate.NearestAcross` 照給的順序找；
  `Teamwork.RequestLifeSaver` 先用閘門選的那一件；`Triage.WearingOff` 跟著 `Triage.RenewBelow`（needlerenew 的門檻；拿掉 `LapseLife`）；
  `HoldRound` 用自己的節拍、在 `<Triage>` 開關之前跑，結束原因多了 `up`、`gone`、`stopped`。
- 第二輪審查：Help 授權傳入選定的那一件、跑腿規則依好壞排序，都只在 bringacross 開著時（D1）；`Resuscitation.Across.cs`（從 Runner.cs 拆出：
  `AskAcross`、`AcrossErrand`、`AcrossStuck`、醫官自己去拿的 `OwnFetch`／`SettleOwn`）；`RescueGate.AbandonPostfix` 在跨碼頭跑腿時不停手；
  救命做藥的 `lifeCase` 加上 `Triage.WearingOff`；`Triage.Round.cs` 延後可能被重新延長推翻的結束訊息（`holdEndPending`）。
- 第三輪審查：`FirstAidRules.LifeWork`（`LifeCritical` 或 `Triage.WearingOff`）用在 `MayGo` 的哨站閘門和繩子、Treat 的哨站條件和 Neurotrauma 的繩子；
  `AskAcross` 在急救租約換人或原來的醫官不能去時把紀錄交出去；`RunnerTick`、`OwnFetch` 照 bringacross 開關；`Surgery.Renew` 要 `WearingOff` 才說、
  和開刀提醒共用 `LapseKey`；`Triage.OtherDown`，有人正在延長時丟掉待說的結束訊息；`HoldRound` 在 CWP 總開關之前跑。
- 第四輪審查：`CprFetch.OwnAcross` 和 `Resuscitation.CprOwnFetch`（急救自己的 get-item 去拿碼頭另一側的那一件；`Fetch.Far`、`Fetch.OwnRescue`），
  `CprAcrossStuck` 給 `HardGatedOnly`；哨站分開或跑腿關掉時 `RunnerTick`、`OwnFetch` 收掉跨碼頭跑腿；`Triage.RenewFrom`（針的 Treat 列最低的 `from`）；
  `Surgery.Players` 保留更急的 `NeedOf` 需要（`OpOrder`），期限接在中文後面不加空白；開刀開始那一行用 `ReachableOrAcross` 算；
  `SayPendingEnds` 把待說的結束改成過世；`Triage.HoldLeast`。
- 第五輪審查：`CprOwnFetch` 的 get-item 放棄時記下 `OwnFailed`，結束的那一趟交給 `SettleOwn`；`RescueTargetRules` 在原版自己的拒絕之後
  把 `Triage.WearingOff` 的病人當急救目標（`RescueDonePrefix` 不讓急救馬上結束，`Patients.Bar` 算救命）；`Triage.LapseOf` 記住算過的病症
  （`Triage.Counted`，低於 `RenewFrom` 2 以內照算，換針或危急就放掉；自檢），`Lapse.From`，`MedicalKnowledge.Operated`／`OpOrder` 多一個 `atLeast`；
  medrules 檢查換針目標。VANILLA-NOTES R152 照原版順序列出回合結束的分支（永久死亡、AutoRestart、不能重生、戰役）。
- 第六輪審查：`DecideFetch` 把跑腿紀錄的 CPR 時鐘重新起算（`Since`、`RunnerTrip`、`OwnFailed`、`Told`）；`MedicalKnowledge.FromOn` 在標記還在時
  把換針列的 `from` 降 `RenewSwing`（2）（`Enough`、`Early`、`EarliestFrom`；`Triage.LapseHysteresis` 用同一個常數；medrules 檢查心包填塞 4.3）；
  `RescueDonePrefix` 在醫官帶著救那個病症的東西時不結束急救，`RescueGate.Retry` 也收回 `WearingOff` 的病人；`Surgery.Findings` 用 `Triage.HeldFrom`
  報記住的病症；`Triage.HoldRound` 說過結束就清空 `holdAnnounced`，「醒來」要撐 30 秒（`holdUp`）。
- 第七輪審查：`MedicalKnowledge.Renews` 只算持續處置的標記（`Triage.IsHoldMarker`：needlec），`FromOn` 要 `needlerenew` 和 `wearoff` 都開
  （medrules：失血 29、血壓 100 不給食鹽水；換針的步驟搬到 `DevTest.MedRenew.cs`）；`CarePlan.MissingNow` 把 `Triage.RenewingSign` 算救命病症
  （危急做藥的 `LifeBlocks`）；`holdEndPending` 多記 `Quiet`，說過開始後的「醒來」結束也等著，來回過的那筆用 `Triage.Unheld` 的原因說。
- 第八輪審查：跑腿差事轉成 CPR 記錄時，`DecideFetch` 用正在跑的 LifeSaver 估路程（`Teamwork.RunSeconds`，沒有就 `RunnerFor`）；
  `RescueGate.NearestAcross` 先找安全的，病人危急時再找危險源旁的，`HardGatedOnly` 用 `RescueGate.Stuck` 分類（`Miss.Unsafe` 算拿不到；
  `DevTest.PeopleChecks` 有自我測試）；`Where` 給 `HomeScope.RescueAcross` 沒換算過的地點（在外面治療不送）；`MedicalKnowledge.LiftRenewals`
  拿掉可用換針列的持續處置標記負分（VANILLA-NOTES：負的適用度一定算；medrules 的 `RenewOffered` 在閘門之前跑）；`Triage.HoldRound` 把「離線」
  當「過世」處理（`care.roundhold.end.gone`），「原版鐘停了」也等 30 秒（`clockStoppedSince`、`VanillaRepeats`）；結束台詞的方法搬到 `Triage.RoundEnds.cs`。
- 第九輪審查：`Triage.SayPendingEnds` 把等著的那筆轉成「過世」或「離線」時保留原本的開始時間；等著說「離線」的玩家連回來、
  在自己角色裡又倒著時，改當「醒來」那筆（用 `Triage.Unheld` 的原因說，醒著撐過 30 秒就取消）；註解不再說旁觀模式會說「離線」
  （任何人開旁觀模式原版鐘就停）。上面的針頭扣分在換針點是 −3000、舊針 25 時 −2500（以前寫換針點 −2500）。
- 新台詞：`care.runner.across`、`care.bed.deadline`、`care.bed.deadline.min`、`care.bed.lapsed`、`care.bed.renew`、`care.bed.renew.lapsed`、`care.roundhold.start`、
  `care.roundhold.end.*`（第八輪：`care.roundhold.end.gone`）。

## [2.22.10] - 2026-12-21

整併，2.22 的最後一版。兩個新行為：**出港召回**在任何哨站都有，而且是工作板工作，沒回船的人都點名並說明原因；**停靠時的雜事**
（`<BoardFixes dockscope>`）停在自家哨站時把船上的雜事先給船上的人。其他都是把 2.22 這條線
整成一體：每條跨版本的規則都有會失敗的檢查，文件依船上系統重寫、部分從程式產生，2.22.9 暫留的還原開關也做了決定（暫留到 2.23）。
**玩家算人手但從不被指派。你的命令永遠優先。**

**測試：只有靜態檢查，從沒在遊戲裡跑過。** 一個契約步驟（C0）、四個工作包（K1-K4）、一次整合和一次複查修正，每一步都通過 pre-commit 的選定檢查；
沒有完整的 check-all（擁有者的規則）、沒有測試伺服器、沒有單元測試、沒有遊玩。2.22.8 和 2.22.9 也還沒玩過。

### 更正
- F-28（2.22.7 和 2.22.8 的「D2 仍未達成」）已經在 2.22.9 的「更正」裡更正；那兩段現在原文搬到 `docs/history/CHANGELOG-2.22.zh-TW.md`。
  沒有其他要更正的。

### 你會注意到
- **出港召回**（`<Departure recall="true" recallwait="90">`，新；要工作板的 job）：回合開始五分鐘後，玩家在靠港後坐上船員潛艇的駕駛台滿
  `<Home recalldwell>` 秒，停靠任何哨站或自己的站時，在船外、走得動的每個船員 NPC（受傷的也算）都會拿到一件釘住的工作板工作回船。照玩家命令做事、
  或在自己出擊支援的 NPC 只點名、不移動；倒下的只點名；正在做救命工作的 NPC 有寬限時間。`recallwait` 秒後，沒回來的人點名一次並說明原因（倒下了、
  受傷、被命令了、走不到、太危險、在救人、在忙別的、還在路上）。只要還有
  玩家坐在駕駛台，召回就繼續；駕駛台 15 秒沒人、大家都回船或離港才結束。離港時還在外面的人點名一次，沒有召回時也會。在自家哨站，NPC 會先把哨站的
  東西放回去、順路帶回借出的瓶子（`<Home enabled="false">` 時在那裡跟任何哨站一樣召回，只是不做這些）。關掉：任何地方都不召回、不點名（原版）。
  `<Departure enabled>` 只管出航安全檢查和它的回報。
- **停靠時的雜事**（`<BoardFixes dockscope="true">`，新功能開關）：停在自家哨站且平靜時，船上的保養和雜事先給船上的人；船上沒人能做時，
  哨站的 NPC 重新出價。
- **原因用你的語言說。** 為什麼沒人來（工作板的拒絕、水中救援隊、手術、駕駛台、照護計畫）改用三種語言的行 id，不再是繁體中文文字；工作板說不出
  原因時退回舊的通用說法，不說「原因不明」。召回時「做完就上船」那句也翻譯了。
- **B 批暫留。** 擁有者還沒在 2.22.8 或 2.22.9 玩過一回合，所以 48 個暫留的還原開關一個都沒退役；每個的原因寫在 `Fixes.Retired.cs`，分頁是
  進階（暫留，2.23 決定），ROADMAP 2.23 列出它們。五個改成功能開關，關＝原版（`<HomeFixes stationadvice endtags widthfold stationpatient>`、
  `<CombatFixes armoryammo>`）。
- **`cwp_config import`** 不再把舊版的出廠預設值當成你的選擇（依檔案的 `version` 比對；priorities.xml 沒有版本，就看內容：有 2.22.7
  新增的設定就算 2.22.7）。所以 2.22.6.x 副本裡的 `<CareFixes outsideretry="false">` 不匯入（2.22.7 改了預設），2.22.7 以後的副本裡
  同樣的值是你的選擇，照樣匯入。
- **`<Integrations neurotrauma>`** 現在只關轉接的病名別名。Neurotrauma 下 CWP 的手術、血型、骨折、器官和意識，依 Neurotrauma 有沒有載入，
  開關開或關都一樣；要關掉照護本身請用 `<Medical enabled>`、`<Surgery enabled>` 或 `<BloodBank enabled>`。
- **報告搬家。** `catalog.txt`、`meditems.txt`、`medical.txt` 改寫到主機的 `ModConfigs/CrewWorkPriorities/reports/`，不再寫進模組資料夾
  （工作坊更新不會再蓋掉）。

### F3 要看什麼
- `[CWP 出港]`：召回（誰在外面、誰有寬限、玩家只點名）、誰沒回來和原因、離港時誰還在外面；工作板的 job 關著、出港交給原版時一行橘字；
  哨站的東西卡在 NPC 手上、只好帶上船時一行橘字。
- 回合報告多了「出港」（`召回 n 次、回船 a 人、沒回 m 人（…在路上 k、玩家 p…）、離港時在外面 l 人`），「效能」多了「計時器」（錯開的計時器、同一幀最多幾個），
  「庫存」多了重算時間（只算列的清點，括號裡是整個庫存帳）。RESULT 多了 `recalls recall_back recall_missing recall_left recall_unknown timers_peak why_none invariant_fail dock_scoped`。
- 新的自檢群組（只在失敗時印）：不變式（每個租約都有工作種類規格、沒有人在有生命工作沒人做時拿休息租約、沒有派工超過風險上限、玩家身上沒有租約）、
  出港、計時器（只算步長超過 1 秒的）、文字，以及設定 (c)：載入的醫療 XML 裡每個 `fix=` 都指向現存的開關。

### 給開發者
- 文件：README 依船上系統重寫；`docs/generated/SETTINGS.md`、`MACHINES.md`、`F3-TAGS.md` 由 `tools\inspect.ps1 docs` 產生（從不手改）；
  這份 CHANGELOG 拆到 `docs/history/`（段落原文搬過去，憲法 v1.0.2 第 13 條）；ARCHITECTURE 有完整的 A 清單、分層、V1-V14、主機檔案、
  單一寫入者（加上駕駛台和抽水機）和出港狀態機。
- 四個新的 pre-commit 檢查：DOCGEN（產生的文件等於程式；手寫文件提到的設定存在、不是舊鍵；A 清單對得上程式；模組轉接和參考資料完整；有標籤、
  `Ref Rn` 或設定區段的模組檔案都會選上）、TEXTS、HISTORY（搬過去的段落和標籤逐位元組相同；最新標籤的每個版本都還找得到；CHANGELOG 裡已發布的段落沒改）、
  STEAM。
- Lint：R18、R20、R25、R26、R28、R30、R31、R33-R37、R39 改成硬規則（沒有基準線）；出港的每秒步驟、船況閘門、原因查表和物品退避加進
  `hotpaths.txt`（R19 維持 12）。SETTINGS 也檢查醫療 XML 的每個 `fix=`。
- `tools/digest.py` 讀得懂 2.22.9 和 2.22.10 的回合行和 RESULT 欄位（含 `dock_scoped`、在路上）。
- D10 寫下來了：「固定」狀態（玩家命令、倒下、停靠、附近有敵船）和每個狀態機的一個「平時」狀態不受狀態逾時規則限制。
- 各工作包的筆記（K1：不變式、檢查規則 CWP121-123、原因 id、發話規則、效能；K2：Neurotrauma 能力、原因代號、80 個裸計時器、四個戰鬥協助即時檢查、
  18 個沒用的成員；K3：出港狀態機、不配置記憶體的重算、收尾每秒工作移到第 4 階段、38 個計時器、`ShipMode.Gate`、16 個沒用的成員；K4：文件、
  產生的文件、文件檢查、發布文字）摘要寫在記憶庫（decisionLog G25-G27）。

### 2.22.10 複查修正（發布前）
- 玩家還坐在駕駛台時，召回不再在點名 30 秒後結束（「有人沒回」由駕駛台的玩家撐住）；在自家哨站不再反覆重新召回（整個出港期間哨站工作都停著）；
  靠港前的駕駛台時間不再算數；離港即時判斷，留在哨站的人會被點名；卡在手上的哨站東西不再無限遞迴；走在路上的 NPC 寫「還在路上」而不是「不明」；
  出港中改 `recallwait` 不再丟掉這次召回；工作板的 job 關著時召回乾淨地停下。
- 計時器自檢只算錯開的計時器（原本每回合都失敗）；停靠時的雜事範圍在船上沒人能做時不排除重新出價，並有自己的開關；船況出錯時無線電的危機改看
  2.22.3 的旗標；設定參考不再把別段的說明給錯開關，文字設定也顯示出廠值。

### 2.22.10 再複查修正（發布前）
- 船況出錯時，全船的閘門（雜事、隨身武器、做藥、砲位輪班、庫存帳、照護追蹤）改看舊的戰鬥、登艦、損管、火災旗標，不再卡在最後一次的答案。
- 「有人能去但不值得」只有在 NPC 自身風險是主要代價時才說「太危險」，其他時候說「人手都在忙」。
- 第一次走回船卡住、又重新走的 NPC 寫「還在路上」，不是「走不到」。
- 離港那一秒，哨站工作不再在海上多關一秒。
- 檢查回合結束後的哨站補貨又會立刻開始（原本最多多等 10 秒）。
- SETTINGS 檢查的 `fix=` 名稱分大小寫，和遊戲一樣。

### 2.22.10 第三次複查修正（發布前）
- 「有人能去但不值得」說出輸掉的那項代價：只有在 NPC 自身風險讓它不划算時（少了風險就值得去）才說「太危險」；走過去最花時間時說「走不到」；
  離崗代價最大時說「在忙」；現在去不比晚點去多救什麼時用通用說法。大家閒著時不再說「人手都在忙」。
- 停靠時的雜事：船況出錯時「平靜」改看舊旗標，停靠時起火或被登艦，哨站的 NPC 又能出價。
- 待辦那一行和 NPC 問「要我去嗎？」時，留船值班、母港工作、送給玩家、工作、登艦、拖出都用你的語言說（文字自檢不再因此失敗）。
- 合併的醫療補丁找不到目標時，綁定報告說出是哪個功能少了什麼（每個功能一行，不是同一行印三次），相容即時檢查只算一次。

### 2.22.10 第四次複查修正（發布前）
- 「有人能去但不值得」在大家有空時不再說「在忙」或「沒有人能出去」：現在去不比晚點去多救什麼時說「算起來還不急」，物資代價最大時說
  「要用掉的物資太珍貴」；NPC 自身風險是最大代價時也說「太危險」。
- 路徑快取每 30 秒的核對改用快取找路時的那套懲罰，不會因為某個 NPC 的 ID 卡開得了的門比較少，整回合一直丟掉又重找同一條路。
- 同一個治療方法上的兩個合併醫療補丁找不到目標時，相容即時檢查算成兩個。
- 船況還沒即時時，後續治療也會等損管隊和滅火隊做完（比 2.22.9 嚴；記為近似）。

### 2.22.10 第五次複查修正（發布前）
- 「算起來不值得」在 NPC 自身風險是零時不再說「太危險」；值得做但這次沒派到人（剛拒絕過、還在別的工作上、或換人上限擋下）時說「在忙」，
  不點名任何代價。
- 陪同的彈藥即時檢查（escortammo）把槍裡的子彈也算進去，並等拿彈藥那趟結束才判斷：拿到的整疊直接裝進空槍、或走去櫃子超過 30 秒，
  都不會再被報成「放下雜物卻沒換到子彈」。

### 2.22.10 發布稽核修正（發布前）
- **受傷的 NPC 又會回船了。** 召回也會帶受傷或不適合值勤的 NPC 回船（跟 2.22.9 一樣）；只有倒下的、照玩家命令做事的、自己出擊支援的留下。
- 廢棄哨站裡也能召回（以前回船的路一開始就放棄，NPC 被點名成「走不到」）。
- 駕駛在駕駛台等的時候，玩家、被命令的或倒下的 NPC 下船，不再每次都重新召回、喊一次「要開船了」；大家都回船之後，只有有 NPC 能叫回船時才重新召回。
- 出航檢查剛發現有人在船外、下一秒就離港，那些人也會被點名；離港那一秒死掉或被移除的 NPC 不再被點名成留在外面；船已經離開，就不再派人走回去。
- 沒回船的原因：因為風險被拒絕時說「太危險」，不是「走不到」；在做比回船重要的船上工作、在做站裡的工作（補滿、站裡的火、漏水、修理）或自己出擊支援時
  說「在忙別的」，不是「在救人」、「被命令了」或「原因不明」；正在走回船的即使受傷也說「還在路上」；剛叫、還沒派到的也是「還在路上」，不算出港 (a)
  自檢失敗。「出港」回合行多算玩家和新原因，數字對得起來。
- 駕駛台「沒人能去」的那句，在英文和簡體中文下，原因文字認得出來時不再說「原因不明」。
- 追蹤的事件紀錄不再算進第 7 相位的預算和 `phase_max`；「庫存」行的重算只計列的清點（不配置記憶體的部分；海上規劃的 LINQ 留到 2.23）；
  停靠時雜事的第二輪競標只重問站裡的 NPC。
- 文字：dockscope 的說明不再把關掉說成「原版的競標」；設定參考表會顯示有版本前綴或括號的說明（dockscope、armoryammo、stationpatient…）和
  toppriority 的出廠值；測試說明改成 2.22.10 的召回；註解和 2.22 設計文件裡的範例玩家名字和使用者路徑拿掉了。

### 2.22.10 第二次發布稽核修正（發布前）
- **受傷的 NPC 真的會走回船了。** 第一次稽核的修正沒有生效：回船的路才派下去一秒就被當成「受傷或不適合值勤」結束，又再派一次，一直重複。
  現在會走到底；倒下的仍然只點名。
- 出港檢查時船外只有倒下的、照命令做事的 NPC 或玩家，也會像 2.22.9 一樣開始召回：喊「要開船了」、召回那一行，`recallwait` 秒後點名沒回的人和原因。
  只有大家都回船之後，重新召回才需要有能叫回的 NPC。
- 駕駛台「沒人能去」那句在英文和簡體中文下，原因文字認不出來時又說「原因不明」，不再說成大家都在忙。
- 設定參考表不再出現從括號中間切開、或拿到別的設定那句的說明（Board backlog、ReactorFuel chain、Surgery stretcher 和 closeup、
  CloseCombat pierce 和 toolsdown、Sites 的幾個開關）。

### 效能目標 T1-T9（§11）
2.22.9 和 2.22.10 都還沒有回合，所以基準是 2.22.6 的 12-18 回合。2.22.10 拿掉了量到最差的幾項（追蹤事故紀錄移出 AI 補丁、海圖防抖、停靠時的名冊範圍、
路徑快取同一起點、不配置記憶體的列清點；海上規劃的 LINQ 留到 2.23）；這些都還沒量過。

| 目標 | 預算 | 12-18（2.22.6） | 結果 |
| --- | --- | --- | --- |
| T1 CWP 平均 | 伺服器時間 < 1.5 % | 3.75-4.44 % | 未達（2.22.10 不承諾；→ 2.23） |
| T2 單次呼叫 | 不超過 16.7 毫秒 | 79.9-97.9 毫秒（事件紀錄、追蹤開著） | 未達；追蹤紀錄已移出補丁，還沒量 |
| T3 相位 | 各自在預算內 | 情勢最慢 16-32 毫秒 | 未達 |
| T4 延遲刷新世界 | 0 | 沒有數字 | 沒量（補丁裡的刷新已刪：R18 硬規則） |
| T5 醫療回報 | 每次 ≤ 5 毫秒 | 沒有數字 | 沒量 |
| T6 主控台 | 每分鐘 ≤ 300 行 | 沒有數字 | 沒量 |
| T7 工作板 | 平均 ≤ 1.0 毫秒、最慢 ≤ 8 毫秒 | 平均 1.0-2.0 毫秒、最慢 47.4 毫秒 | 未達 |
| T8 設定選單 | 關著時什麼都不做 | 沒有數字 | 沒量 |
| T9 撤離和缺電診斷 | 合計每秒 ≤ 0.5 毫秒 | 沒有數字 | 沒量 |

### 已知問題和近似（→ 2.23）
- 48 個暫留的還原開關，以及只有它們還在跑的程式（ClaimBook、2.20.7 的門工作、`BoardJobs.Legacy`、`WeldWatch`、反應爐燃料差事）等擁有者玩一回合。
- 驗收 S2 未達：R38 = 9 個沒標的 `AddObjective`（五個暫留開關的舊路徑；畫皮解藥劑量和 CPR 救命物遞交，應該改成人命工作板工作；砲位規劃；門口巡查），
  R23 = 2（砲位和差事掃描）；ROADMAP 2.23 逐一列出原因。
- 延到 2.23（原因在 ROADMAP）：砲位和值班上工作板（`gun.none`、A-9.1）、物品退避、事故後工作合併、打撈單一發布者、整修和軍需官行程表合併、
  庫存目標單一來源、反應爐事故種類、board-2 和 `evac.carry.suitlater`、刪 `Escort.ShadowHelp`、`MedicDuty.FreeFor` 和 `TablePrep.Idle`
  自己的空閒測試、「為什麼沒人做」合併（`RescueGate.Missing`、時鐘行）。
- 出航安全檢查保留自己的觸發（開局 300 秒內在海上也會跑）。
- 優先順序登記表、哨位用真正的原版命令、CombatGear 包裝是 2.23（不在 2.22）。
- 截圖和示範段落需要擁有者（清單在 `workshop/README.md`）。
- A-10.1 到 A-10.11 是 2.22.10 的近似（ARCHITECTURE）。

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
