# 更新紀錄：2.22.0 到 2.22.10.2

從 `CHANGELOG.zh-TW.md` 原文搬來（憲法第 13 條：已發布的段落不改寫，只能原文搬到 docs/history/；pre-commit 的 HISTORY 檢查逐段對照標籤）：
2.22.0 到 2.22.8 在 2.22.10 搬的，2.22.9 到 2.22.10.2 和「2.22 一頁看完」在 2.26.0 搬的。之後改了什麼、哪些行為被後來的版本取代，寫在那一頁
（內容停在 2.25.2）。[哪裡有什麼](README.zh-TW.md)。[English](CHANGELOG-2.22.md)
搬來的文字裡的連結是相對於儲存庫根目錄寫的（原本寫給 `CHANGELOG.zh-TW.md`）：在這個資料夾裡，`docs/X.md` 要讀成 `../X.md`。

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

完整清單、預設值、範圍和說明在 [docs/generated/SETTINGS.md](docs/generated/SETTINGS.md)。2.25.2：320 個功能開關（false = 那個行為用原版；
後來才加的細部改進是用前一版的做法）、381 個數值、17 個維運設定，以及分頁「進階（暫留，2.23 決定）」上 **48 個暫留的還原開關**，它們的 false
仍跑 2.22.8 的行為。留著是因為擁有者當時還沒在 2.22.8 或 2.22.9 玩過一回合（D-10.1）；2.23.0 和 2.25.2 都沒有刪，還沒決定。2.22.10 有五個舊還原開關改成功能開關（D-10.2）：
`<HomeFixes stationadvice endtags widthfold stationpatient>` 和 `<CombatFixes armoryammo>`。2.22.10 新增：`<Departure recall="true" recallwait="90">` 和 `<BoardFixes dockscope="true">`。
2.22.10.1 新增四個功能開關：`<CareFixes bringacross wearoff roundclock holdround>`（都是 true）。
2.22.10.2 新增十個功能開關：`<CareFixes urgentonly cutinarrest makeroom prepurgent propofol surgerycraft clinic>`、
`<StockFixes surgical homelist>`（true）和 `<HomeStock append>`（false）。
2.23.0 新增十二個功能開關：`<HomeFixes household powersense stationdefence cleaning nests stationhands responseorder>`、`<StockFixes bulkhaul>`、
`<Purchase lifesaving fuel>`（true）、`<HomeFixes wiring>` 和 `<Purchase materials>`（false）。
2.25.2 新增 21 個功能開關：`<CombatFixes fightback laneplayers>`、`<Partners medic spotter sonar ammo asks split share>`、`<Surgery carryplayers>`、
`<Teamwork ashore>`、`<Speech perplayer>`、`<StockFixes assign armorykey>`、`<Sites mend offisland>`、`<SelfRescue routes>`、`<Doorways idlespread>`、
`<BoardFixes idlewalk>`、`<HomeFixes outposthands>`（true）和 `<Sidearm guards>`（false）；數值 `<Sidearm peace heavyfor>`、`<StockFixes seakeep>`、
`<Partners gap>`；以及 `<RuntimeFixes modsettings>`。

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
| 2.21.2 倒下的玩家從不搬動 | 2.25.2：來得及、路上安全就搬到病床（`<Surgery carryplayers>`） |
| 2.21.0 全部台詞用同一種語言（`<Speech language>`） | 2.25.2：每個玩家自己的語言（`<Speech perplayer>`、`!語言`） |
| 2.9.0 平時每個人都帶最好的武器 | 2.25.2：平時帶手槍，重火力留在軍械庫（`<Sidearm peace>`） |
| 挨打時開砲和搶修的固定比例（`<Gunnery repairshare crisisshare>`） | 2.25.2：用預估決定人手怎麼分（`<CombatFixes fightback>`） |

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
| `<Speech>` | 2.25.2 | language（不再讀取，改由每個玩家自己選，`!語言`） |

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
  （胸腔撐開後 Neurotrauma 不准插針）；20 秒內拿不到針就不插，手術照開。主刀會說「繼續 CPR」（呼吸停止時是另一句）。下刀之後只有
  心跳停止會讓手術停；開刀中途才發生的呼吸停止不會（同 2.22.10.1；留到 2.23）。
- **拿器械前先騰位置**（`<CareFixes makeroom>`）：先拿手術包，再收起一件不在計畫裡的東西，最後才丟（從不丟武器、潛水裝或別人的東西）；
  拿一件把另一件計畫要用的擠掉，馬上換方法。
- **醫官拿的就是判定的那一件。** 缺什麼一次說完；缺好幾件手術包的工具時先拿手術包；挑好的那件為這次手術認領，跑腿、補給和整備都不會
  拿走它。唯一的一件正被別的差事拿著時，醫官等它（最多到拿東西的時限），不取消手術；自己身上已有一件、或隊友身上有一件時也一樣；只等差事放手後拿得到的那件（不等碼頭另一側或站方的），不然馬上照那個原因停。船上只有
  一件時，沒拿到會再去拿同一件（最多三次），不取消手術。重挑次數每一件分開算，不是整台手術一起算。接手縫合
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
  耗材各 2；骨內固定只報告。庫存帳不會搬走正在開刀的房間裡要用的縫線或引流管：已在路上的搬運在拿起之前停下；散落的都被留著用時，那一列照實說，不建議做或買。`<HomeStock append="true">` 讓你寫的 `<Target>` 加在預設之後，不取代（預設 false：照舊）。
- **缺手術用品時做**（`<CareFixes surgerycraft>`）：救命手術缺的東西（兩側能用的不夠，例如兩肢只有一條縫線）交給危機做藥。碼頭另一側
  有的改成送過來。主刀打不開的那件也算缺，但另一個能開刀的醫護拿得到時不算。
- **在家說下個港口要買什麼**（`<StockFixes homelist>`）：停在你的哨站時，每次停靠一次，說家裡補不到、下個港口要買的（家裡有商店時附價格）。
- **前哨站診所建議**（`<CareFixes clinic>`）：停在有診所的前哨站，醫官對每個病人每次停靠說一次：船上治不了、或要開很久的刀，這裡的診所
  治得好，大約多少錢（遊戲自己的價格）。你在診所排了之後，bot 不開那台不急的刀。
- **原因只寫一個、寫清楚。** 物資被拒只寫一個原因：另一側、上鎖、站方、危險源旁、已有人去拿，船上一件都沒有時寫「船上沒有」（以前寫「走不到」）；唯一的一件在主刀自己身上時寫「船上沒有別的」。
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
  交東西時走到搆不到的櫃子；開刀中途發生、沒人做 CPR 的呼吸停止時停刀（CWP 只在氧氣低時才為它派 CPR）。

### 文件和圖片

- 文件：十二張依程式碼繪製的示意圖（工作板與租約的一生、分層與進入點、醫療照護與手術、船上與船員的狀態機、戰鬥、相容性、
  母港、後勤），原始檔在 `docs/diagrams/*.mmd`，另有字至少 12 px 的 1920x1080 工作坊圖庫卡片；放在 README、ARCHITECTURE
  兩種語言版和工作坊說明裡（每張都連到原尺寸 PNG），上傳順序寫在 `workshop/README.md`。hook 的 `DIAGRAMS` 檢查也會抓到主題或
  圖表工具的變更。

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

## [2.22.8] - 2026-12-19

每個裝置一個主人。救火隊、每一扇門、反應爐、缺電的負載和每一個破洞，現在都只有一個由工作板授予的主人，門和反應爐的控制台也只有一個
寫入者。12-18 的遊戲紀錄還帶來戰鬥協助的修正（砲塔、掩護、護衛、擊殺台詞），以及可以在 F3 稽核的給藥順序：bot 每給一次藥就印一行，
只有違規時才有紅字。D2 還沒達成（2.22.2 以後還沒有玩過的回合），所以舊的損管路徑 P1／P2 仍留在開關後面。**玩家只被計算，從不被指派；
你的命令永遠優先。**

**測試：只做了靜態檢查，從沒在遊戲裡跑過。** 一個合約步驟（C0）、六個工作包（K1–K6）、一次整合（自檢和回合行），和一輪整體審查，
修正列在下面。每個工作包、每次合併和整合都通過 pre-commit hook 選的檢查（合併：K4 8/8、K1 9/9、K2 8/8、K3 9/9、K5 10/10、K6 9/9；
整合 11/11；審查的提交列出自己的）。遊戲本體版另外手動編譯過。沒有跑 check-all（擁有者的規則）、沒有測試伺服器、沒有單元測試、沒有實際玩過。
2.22.8 沒有新增 Harmony 補丁（伺服器 90 個，遊戲本體 91 個）。

### 你會注意到的
- **救火隊由工作板決定**（`<BoardFixes fireboard>`，下一回合）。每間著火的房間最多三個人（第二、三個人的份量減半、再減半），依房間裡和
  隔壁的人、火還能燒到什麼來計價；有自己走不了的人時算人命等級。20 秒沒讓火變小就換人。「X 著火了，現在沒人能去：<原因>」每個事故說一次。
- **門的工作由工作板決定**（`<BoardFixes doorboard>`，下一回合）。淹水、火災、壓力門、事故後重開、巡門、救援開門和戰備門都只說想要什麼；
  每扇門一個決定（人命優先於船，再比命數，同分關門），派一個人去。只有一個寫入者會動門。玩家動過的門 10 秒內不碰（沒有人命危險時 45 秒）。
  按鈕只在一邊的門，在路線規劃裡是單向的。
- **反應爐只有一個主人**（`<BoardFixes reactorowner>`）。降溫、上電、換燒完的燃料棒、改回自動、看燃料都是同一個人；破洞或火災更急時會讓出
  （只有真的操作過控制台才會說）。保留你的設定（`Override` 關），玩家的命令優先，有 bot 奉命操作反應爐時主人退開。關著的備用反應爐和由
  你的電路控制的反應爐不碰。
- **缺電有人處理**（`<ShipFixes powerfeed>`，需要 `starvedwhy`）。路上的電箱壞了就派人修，繼電器開著只問玩家，停掉的反應爐交給主人、
  停掉的燃料發電機交給加燃料；反應爐有餘力時把低於目標的電池充起來。抽水機 0/秒會說原因。
- **每個破洞都上工作板**（`<BoardFixes weldboard>`，下一回合）。工作板替每個人選最快的方法：從裡面焊、穿潛水衣從船外焊，或丟泡沫手榴彈；
  焊槍沒燃料或 15 秒沒進展就換人。
- **協作工作上工作板**（`<BoardFixes helpboard>`）：接手、遞物、清路、送電池和帶武器的增援出艙。擔架和醫療補給留在醫療的路徑。
- **戰鬥協助**（12-18 遊戲紀錄）：被壓制、砲塔沒人也沒開火的敵船不再讓大家都待在船裡（`armedwindow`）；掩護或拖出的人 30 秒內（準備中 40 秒）
  不換，除非倒下、受傷或沒子彈（`covertenure`）；在水裡的護衛會從破洞游進你所在的房間（`escortgap`）；沒子彈的護衛丟掉最沒用的雜物換彈藥
  （`escortammo`）；第二砲手不會每次重算都換人（`gunnergrace`）；倒下的玩家聽到「船上穩住了，你撐著，X 過去了」而不是「穩定下來了」
  （`stableline`）；船員自行出艙會替手上的槍補彈藥（`armoryammo`）。致命的一槍說成擊殺，中彈很久後才死的說成傷重。人類敵人說成「N 名敵人（最近的是 X）」。
- **給藥順序**（12-18 遊戲紀錄）：每次給藥一行 `[CWP 給藥]`（誰、給誰、部位、什麼藥、為了什麼、技能、是否心跳停止或危急、生命 %）；八項檢查
  只在違規時印紅字。有 Neurotrauma 時：呼吸或心跳停止、缺氧 30 以上（Deep Sea Warfare 的強效鴉片 20 以上）或鴉片過量 10 以上不給鴉片
  （`opiateguard`；手術麻醉只看過量 25）；危急時先救命（`lifefirst`）；胸針快退掉前就換（`needlerenew`）；神效劑只在失血 40 以上
  （`deusizine`）；上石膏前先用普通繃帶（`castbandage`）；只把合血型的血袋列為缺的（`bloodfit`）；真的缺才說缺藥（`missingnow`）；
  選藥快取更準（`memokey`）；心跳停止時派 CPR 較好的人去，也不開始不救命的製作（`arrestfirst`）。
- **哨站和港口**（12-18 遊戲紀錄）：留船值班的人只要在船上、在牽繩內就繼續值班，戰鬥或淹水時不換人（`keepwatch`）；在哨站受傷的玩家
  30 秒內有醫官在病床旁，或說明原因（`stationpatient`）；開刀的醫官自己說「躺上去，我來開刀」（`surgerycall`）；港口通道不再把房間混在一起
  （`dockhulls`）。

### 開關（預設值；false＝2.22.7）
- `<BoardFixes fireboard="true" doorboard="true" reactorowner="true" weldboard="true" helpboard="true" dockhulls="true">`
  （fireboard、doorboard、weldboard、helpboard 下一回合生效）。
- `<ShipFixes powerfeed="true">`（需要 `starvedwhy`；關著時只剩電池充電，會印一行自檢）。
- `<CombatFixes armedwindow escortgap escortammo gunnergrace stableline armoryammo>` 和 `<IncidentFixes covertenure>`，全部 true。
- `<CareFixes opiateguard lifefirst needlerenew deusizine castbandage bloodfit missingnow memokey arrestfirst>` 和
  `<HomeFixes keepwatch stationpatient>`，全部 true。
- `cwp_board legacy` 把 25 個全部關掉（審查後連已鎖定的門、焊補、協作開關也一起關）。

### F3 要看的
- `[CWP 火場]`、`[CWP 門]`、`[CWP 反應爐]`、`[CWP 電力]`、`[CWP 焊補]`、`[CWP 給藥]`、`[CWP 擊殺]`、`[CWP 陪同]`。
- 回合行：火場、門、反應爐、電力、給藥（有記到給藥才印）、哨站、戰鬥協助（第二砲手換上次數和最短間隔、掩護任期擋下、提早交還、一分鐘內第三人
  接手、護衛從破洞進房、丟雜物換彈藥、自行出艙補到彈藥、敵船壓制後解除留艙、倒地改說有人過去）。
- RESULT 多了 `fire_leases fire_unstaffed door_jobs door_refused door_writers2 door_src_unknown reactor_owners reactor_nonowner
  power_feed power_fixed battery_jobs welders_zeroed dose_logged dose_wrong`。
- `cwp_board check`：火場 (a)–(c)、門 (a)–(d)、反應爐、電力 (a)–(c)、焊補 (a)–(c)、認領 (a)–(b)、醫藥 (k)–(l)、戰鬥協助 (a)–(b)。只印失敗。

### 已知問題和估計
- 估計（程式裡標 APPROX，列在 ARCHITECTURE）：**A-8.1** 火災利害；**A-8.2** 救火的人 20 秒卡住；**A-8.3** 份量 1、½、¼；**A-8.4** 門的
  來源（1 秒內上游，6 跳、32 個物品）；**A-8.5** 門的工作到現場 15 秒卡住；**A-8.6** 同分關門、意圖活 2.5 秒；**A-8.7** 缺電處理的利害；
  **A-8.8** 充電看反應爐餘量；**A-8.9** 按鈕在哪一側看一跳；**A-8.10**「焊槍歸零」；**A-8.K6a–e** CPR 機率上限、點名的醫官、快取跳過、
  暫時處置的時限、「哨站有人照顧」；審查：**A-8.11** 不能再掩護的人（受傷、下班、沒裝彈的槍），不重算路線；**A-8.12** 範圍內每艘有武裝的都要
  安靜；**A-8.13**「在房間裡」看位置；**A-8.14** 危急削減記 2 秒。
- 刻意保留：`AIObjectiveSwapRod` 仍是主人換燃料的執行者（D-8.29 的刪減；D-8.32）；`ClaimBook` 留給舊路開關和 P2，等 D2 達成（D-8.17；沒人用的
  `Kind` 已刪）；泡沫不是滅火方法（D-8.34：原版的泡沫手榴彈滅不了火，火場那行的泡沫一直是 0）。
- 缺電原因的閘：缺電有人處理用的是 2.22.3 的診斷，`starvedwhy` 關著時只剩電池充電（每回合一行自檢說明）。
- 封洞和反應爐的無線電台詞保留自己的發話鍵；只有火災和門的台詞用事故的鍵（D-8.37）。
- 船員自行出艙的補彈藥排在護衛後面，所以護衛結束後才去；補到彈藥才算一次（2.22.9：出艙時就補）。
- armedwindow、escortgap、escortammo、stableline 有回合行的次數，還沒有即時檢查（2.22.9）。
- 照護計畫或手術的原因如果是別的模組給的文字，中文房主聽到中文，其他語言聽到通用的詞（「需要開刀」「更急的事」）（2.22.9：原因 id）。
- 以上全部都還沒在遊戲裡看過。

### 給開發者
- 新的：`FireFighting.Board*`、`AIObjectiveFireTeam`、`FireStake`、`DoorIntents*`、`DoorGate`、`DoorTouch`、`Doorways.Sides`／`PatrolBoard`、
  `AIObjectiveDoor`（取代 `AIObjectiveCloseDoor` 和 `AIObjectiveOpenDoor`）、`ReactorOwner`、`ReactorFuel.Owner*`、`ReactorRules`、
  `AIObjectiveReactorOwner`、`PowerFeed*`、`Dispatch.PowerFeed`、`Dispatch.Seal`、`WeldReach.Board`、`Teamwork.HelpJobs`、`Escort.Sortie`、
  `RosterSweep.Counts`、`DoseLog*`、`SubWatch.Keep`、`HullChart.Keys`、`Boarding.Tenure`、`InjuryLog.Kill`、`Outcomes.DamageWork`、
  `DevTest.DamageWorkSmoke`。
- 新的委派（App/Wiring）：`HullChart.DoorSide`、`WorkBoard.QuietPosts`；BoardJobs 來源 `Teamwork.HelpJobs`、`PowerFeed.Batteries`。
- inspect 規則 CWP120（單一寫入者；審查加了繼電器的 `IsOn`，沒有寫入者）。lint R35（舊路標記外的認領）12 → 0；R23 9 → 8；R22 397 → 396。
- REFERENCES R100–R128（R53 延伸；R116–R121 在審查時改引官方原始碼）。

### 審查修正（同樣的開關；新增台詞 id，沒有新開關）
- 門：巡門關門不再在關的人走近時被收回；戰備或收尾重開的門，事故結束後不會再被關上；隔火關門記下燒的那一側，重開的台詞說對房間；
  回合中 `cwp_board legacy` 也關掉單向門圖（還有已鎖定的焊補、協作開關）。
- 火：因為敵人、目標消失或人在船外而放棄的，不記成「拿不到滅火器」。
- 反應爐（重大）：房間只因為著火而危險時，FireSafety 允許的話主人照樣操作，過熱的反應爐不再沒人管；沒燃料的反應爐先要求換燃料再上電，
  不會加燃料的人不會成為空反應爐的主人；改自動只對運轉中、手動、不是電路控制的反應爐；只有主人佔著控制台時才把別人歸 0（哨站反應爐和空檔
  回到原版，D-8.31）；有 bot 奉命操作時主人退出；只有操作過控制台的主人才說讓出，原因用房主的語言；被工作板收回的船外焊不算失敗；
  缺電紀錄不再說交給主人卻沒有交。
- 戰鬥：致命的一槍在死亡觸發前就記下（不再誤說傷重）；受傷、下班或沒子彈的掩護者交出去；「在房間裡」看位置而不是慢半拍的房間，破洞計時
  不因閃動重來；範圍內每艘有武裝的敵船都穩住才解除留艙；「緩衝擋下」每次等待算一次；被暫停的幫手不會被說成「X 過去了」；出艙補彈藥補到才算；
  即時檢查戰鬥協助 (a) 最短間隔 10 秒、(b) 一分鐘內沒有第三個掩護者；K5 的次數上了回合行。
- 醫療：手術麻醉不受 opiateguard 的缺氧和停止條件限制（只看過量 25），拒絕時說出原因；給藥檢查 (2) 只在真的削減過清單後還給別的藥才算；
  用呼吸器撐著的呼吸停止不再停掉醫療製作、不再觸發檢查 (8)，(8) 也略過已經有人在救或在別艘船上的；胸針快沒的警告只對插過的；血袋檢查 (6)
  和缺藥清單照 `<Medical safeblood>`；留船值班換人的提醒只在前一個人還能值班時才印。
- 文字：火災和哨站的原因、醫官的開刀通知都有翻譯；護衛的敵人人數不再中英混雜；給藥那行有記到給藥才印，哨站的次數另起一行；dockhulls 處理掉
  的港口 ID 撞號改成 Detail；armoryammo、opiateguard 的設定說明照實寫；powerfeed 和 starvedwhy 寫出彼此的依賴；電力和損管的領域格描述 2.22.8。
- 整理：刪掉沒用的泡沫程式和沒用的 `fire.team.foam` 台詞；12-18 的名字去識別化；兩個照抄原版公式的檔案加上 Derived-from 標頭；工具文件
  （A4、A8、CWP120、R35）和規則一致。
- 複查：船外掩護者還在去拿船上的槍時，保有準備中的任期；掩護者倒下、受傷、下班、沒子彈或被叫走後的正常交接，以及派不出去的指派，不算換人
  太頻繁；反應爐主人只在反應爐出狀況（降溫、上電）時才進著火的房間，改自動的雜務不進；只看燃料的看守不再把別人的操作歸 0；壞掉或沒燃料
  的反應爐，缺電紀錄改成只回報，不交給主人；來源不明（例如延遲電路）動過的門也照玩家剛動過的規則；滅火隊依需要分滅火器（每間著火的房間
  先分一人，有人困住的優先），不再照房間清單順序；給藥檢查：中止的腹腔清洗縫合不算 (5)，開刀需要消失了不算 (1)，探查或驗血、抽血、
  解藥不算 (2)，胸針快沒的警告不再因為壓住的數值上下跳而漏掉，(8) 每個心跳停止的病人各自計時。
- 第三次複查：沒人接的反應爐主人工作不再讓所有 bot 都不准操作反應爐（只有真的拿著租約的主人才佔控制台）；沒有別人可以時，正在逃離火場
  的 bot 或正在開刀的醫官仍可當主人，和 2.22.7 的備用人手一樣；反應爐那行多記工作沒有主人的秒數（有工作沒主人）。手榴彈或爆炸彈打死的
  算擊殺，不再說成「打傷的…傷重死了」；放棄從破洞游進去之後，護衛之後經由氣閘進房不再算成破洞進入；休克那一列或過期的掃描蓋住了仍在的
  開刀需要時，給藥檢查 (1) 不再被丟掉。

## [2.22.7] - 2026-12-18

物流第二波。一本庫存帳管整趟航程，海上和港口都用同一張目標表：潛水衣、氧氣瓶、焊槍燃料、滅火器、燃料棒、電池電量、砲彈、藥品、
收納空間。少了就變成工作板上的工作（搬、充、回收、做、拾回）；船上怎樣都補不到時，到下一個有商店的港口建議購買一次。每團的用量
記在房主電腦上的檔案裡學。剩下的物流雜務（收納、掃地、整理、空罐、換燃料、充電、保養、物歸原主、清製造機、借東西、砲彈、配槍、軍需、
戰備、解藥）都是工作板的工作，由同一個執行器跑；CWP 的行程不再默默蓋掉別的工作的行程。船員進去過的沉船和遺跡可以拾回（預設關），
從不拿前哨站、友方、中立的東西，也不碰玩家的遺體。Home & Harbor 的名稱移出母港程式（R26＝0）。D2 還沒達成（2.22.2 以後還沒有玩過的
回合），所以舊的損管路徑 P1／P2 仍留在開關後面。**玩家只被計算，從不被指派；你的命令永遠優先。**

**2.22.7 包含 2.22.6.1 熱修**（它的全部修正和 15 個開關，見下面的 [2.22.6.1]），以及 12-18 遊戲紀錄的修正（FIXPLAN-1218 第 2 節）：
收納、空罐與哨站、專用伺服器的全形聊天指令、停靠中換輪也記原處、執行器的母港搬運與手術台整備字樣，共 12 個新開關（見三個「12-18 遊戲紀錄」小節）。

每一項都有自己的開關（預設值見下），**`cwp_board legacy` 照樣讓整個回合回到 2.20.7**（那行也列出 2.22.7 的開關）。

**測試：只做了離線檢查，從沒在遊戲裡跑過。** 先做合約（C0），四個工作包平行開發、整合，然後整體一輪審查（見「審查修正」）。
每個提交跑 pre-commit 挑選的檢查（XML、A4／A8 搜尋、lint 和棘輪、設定鍵與三種語言的名稱、伺服器編譯、結構與綁定檢查、補丁檢查、
Domain 有改時的狀態機檢查器），整個版本再跑一次範圍檢查；玩家端編譯手動跑過。沒有跑完整的 check-all（擁有者的規則：只在遊戲或 LuaCs
更新後跑）、沒有對安裝的遊戲編譯、沒有 HarmonyX 檢查、沒有實玩。2.22.7 沒有新增補丁；併入 2.22.6.1 熱修後伺服器 90、玩家端 91。

### 你會注意到的
- **一本庫存帳，海上和港口都用**（`<StockFixes ledger>`）：目標照 D5：潛水衣＝船員＋1、每件 2 罐氧氣、2 罐滿的焊槍燃料、滅火器和燃料棒的
  最低量；在港口再依這團的用量 × 一般航程補足。缺口交給現在做得到的第一個補救：把散落的搬回架上、把空的拿去充或回收、做（`<HomeFixes craft>`
  現在也管海上的製作：只在平靜時、不吃救命保留量、而且計畫真的做得出來）、拾回、或建議購買。電池電量和血袋只回報。藥品只計數：醫官照舊
  自己做，只有船上做不出來的才建議購買。
- **採購清單**（`<StockFixes advisebuy>`）：停靠在有商店的地方（不是自己的站點），每次停靠一次、靠港 30 秒後，bot 說還缺什麼；讀得到商店
  價格時附上總價：「船上缺潛水衣 ×1、氧氣瓶 ×4，這裡買得到（約 1200 馬克），要買嗎？」。CWP 從不替你買或賣。收納空間、電池電量、血袋、
  砲彈不會列進清單。
- **每團學用量**（`<StockFixes persist>`）：房主在 `ModConfigs/CrewWorkPriorities/campaigns/<存檔>_<種子雜湊>/` 存 `consumption.xml` 和
  `trips.jsonl`（不進存檔，玩家端不讀不寫）。在海上不到 0.1 小時的回合不學。讀不到的檔案那回合絕不覆寫（歷史保留）；寫入先寫暫存檔再換。
  `triphours`（預設 1 小時）是還沒有紀錄時假設的航程；`keeptrips`（200）是每趟帳最多幾行。
- **收納空間**（`<StockFixes storage>`）：每 30 秒數一次各區的空位。空位不到 10% 算滿，要回到 15% 才算有空位（不會一直來回跳）。在家時多的搬去
  哨站、等拆的放去拆解，能賣的多餘東西放到你用 **`cwp_storage sale <id>`** 指定的待售櫃（`cwp_storage sale off <id>` 取消）。只搬超過庫存
  目標（或散落的拾回物）、能賣、不是玩家的，而且絕不搬藥品、武器、彈藥、爆裂物。船上怎樣都騰不出空間時，bot 每區每小時說一次
  「貨艙的櫃子滿了，多的東西要賣掉或拆掉嗎？」。
- **第二波雜務上工作板**（`<BoardFixes jobswave2>`，下一回合生效）：收納、掃地、整理、空罐、換燃料、充電、保養（補貨、巡檢、大修）、物歸原主、
  清製造機、借東西、砲彈、彈藥庫存、配槍、軍需、戰備、解藥，誰去做都由工作板決定（每種最多 8 個工作同時在板上）。失敗的雜務由工作板的
  失敗記憶暫停。關掉：照 2.22.6 各功能自己挑人，那個 bot 也照舊登記成忙碌。
- **只有一個執行器**：CWP 的行程如果沒有比同類型、還在跑的 CWP 目標更重要（原版每種目標只留一個），就拒絕，不再默默蓋掉。工作板把工作收回
  時不算 bot 自己放棄，不扣士氣和信心。
- **沉船與遺跡拾回**（`<IncidentFixes salvagewrecks>`，**預設關**，全自主預設開）：只去這回合有船員站進去過、核心已死、守衛已不在、30 秒內沒看到
  敵人的沉船或遺跡，而且本船靜止或已對接。從不拿哨站、友方、中立的東西，不碰玩家或船員的遺體，也不拿玩家 60 秒內拿過的東西。穿潛水衣的
  bot 游過去，重型潛水衣用雙手抱，一趟帶口袋放得下的量，回家收好；氧氣瓶要有半罐才出發，低於 30% 就回船。一看到敵人整個地點停止
  （`salvage.stop`）；中途被叫回的人，手上的東西在船上乾的房間放下並計數。能補庫存缺口的東西（氧氣瓶、焊槍燃料、滅火器）也會拿。
- **2.22.2 的敵船拾回現在真的會出發**（之前它的行程沒登記，優先度一直低於閒置）。
- **借東西**：30 秒都沒有忙得過來的同伴回應，就照 2.22.6 改問身上有的玩家。
- **出艙救援**：沒有人能出去時，放棄說「沒有人能出去」，同一個原因只說一次；守衛在病人旁被打倒時，即使還有別的掩護在外面，這個病人的
  救援也會先等；被原版戰鬥反應拉走的救援者，算是被那隻怪擋住。**`<CareFixes outsideretry>` 從 2.22.7 起預設開**（見已知問題）。
- **醫療延續**：檢傷徵象、手術的出血判斷、血庫都讀整合模組的病症別名；手術、手術台準備、生命徵象在宣告了相應能力的身體模組下也會啟用
  （有 Neurotrauma 時不變）。

### 開關（預設值；false＝2.22.6）
- `<StockFixes ledger="true" persist="true" advisebuy="true" storage="true" triphours="1" keeptrips="200">`。`advisebuy` 需要 `ledger`；
  `persist` 改了下一回合生效。
- `<BoardFixes jobswave2="true">`（下一回合生效）。
- `<IncidentFixes salvagewrecks="false">`（搭配 2.22.2 的 `salvagehands`、`salvagetime`、`salvageminprice`）。
- `<HomeFixes craft>` 預設不變，現在也管庫存帳在海上的製作（D-7.4）。
- `<CareFixes outsideretry="true">`（2.22.6 是 false；false＝2.22.5 的等待、放棄與重試）。
- 12-18 遊戲紀錄：`<StockFixes noplace="true" mainrepick="true" emptybin="true" shelfswap="true" cellsuse="true">`、
  `<HomeFixes cleanupcrates="true" stationcap="true" stationspares="true" stationfuel="true" stationadvice="true">`
  （false＝這幾場之前的 2.22.7）。
- `<HomeFixes widthfold="true" endtags="true">`（12-18 遊戲紀錄；都馬上生效）。
- `cwp_board legacy` 全部關掉（`persist` 也關：舊版回合不改用量）。

### F3 要看的
- `[CWP 庫存]` 缺口和補救方式，或為什麼沒辦法；`[CWP 採購]` 採購清單（每次停靠一次）；`[CWP 收納] <區>（<地點>）滿了（剩 n%）→ …` 和
  `… 有空位了`，只在變化時印，另有 10 分鐘摘要；`[CWP 拾回]` 地點、一趟、停止、帶回；`[CWP 執行器]` 被拒絕的行程。
- 回合報告：庫存（`缺口 N（工作 a、建議購買 b、沒辦法 c）｜本趟用掉…｜補回…`）、雜務（`工作 N（…）｜結束…；被同類取代 0`）、
  收納（`…滿了的區 f、待售 p；[CWP 收納] 行數 L`）、拾回（`地點 n…帶回 k 件…；因敵人中止 h；預算用完 t`）；cwp_board 總覽印出執行器的
  拒絕、默默取代、放置失敗次數。
- RESULT 多了 `stock_gaps stock_jobs stock_advise stock_none stock_rows_known persist_ok stock_turret_rows chores_jobs chores_capped
  exec_refused exec_replaced exec_placefail storage_full storage_lines salvage_sites salvage_items salvage_aborts`。
- `cwp_board check`：物流 (a)–(e)、執行器 (a)–(c)、雜務 (a)–(b)、拾回 (a)–(d)；有問題才印。`exec_replaced` 和執行器 (b) 必須是 0。

### 已知問題和估計
- 估計（程式裡標 APPROX，列在 ARCHITECTURE）：**A-7.1** 每回合用量和 α 0.3 平滑；**A-7.2** 依用量和航程算的補貨點和港口補足量；**A-7.3**
  自己的庫存算已知；**A-7.4** 預設用量；**A-7.5** 改上工作板的雜務沿用舊的優先度區間；**A-7.6** 船員站進去過才算知道的地點；**A-7.7**
  沒有已知守衛的遺跡算死的；**A-7.8** 一趟的量照 `HowManyCanBePut`、不算重量、重型潛水衣用手抱；**A-7.9** 電池目標 50%；**A-7.10** 空位
  不到 10% 算滿（15% 才算有空位）；**A-7.11** 玩家的遺體＝這回合有玩家操控過的角色；**A-7.12** 商店價格取有貨的最便宜商店；**A-7.13** 每缺
  一件的保留人命值；審查新增：**A-7.14** 一個缺口的人命值每輪報價只花一次（同一列的東西分它缺的件數）；**A-7.15** 待售櫃一次收一件多的、
  能賣的東西，絕不收藥品、武器、彈藥、爆裂物；**A-7.16**「醫官做得出來」＝知道配方而且材料在船上；**A-7.17** 拾回的氧氣下限（出發 50%、
  回船 30%）。
- **`<CareFixes outsideretry>` 從 2.22.7 起預設開（決定 G15，接續 G12）。** 出艙救援的審查找到 3 個問題（一個重要：守衛在病人旁被打倒，
  這個病人的救援卻沒有先等；兩個小問題），都在 2.22.7 收尾時修好，第 2–5 輪複查都沒有再找到問題，所以 2.22.6 以預設關發布的救援狀態機
  現在預設開。設 `outsideretry="false"` 回到 2.22.5 的等待、放棄與重試。
- 這一版沒做、已記在路線圖：
  - 第二波各功能自己的行程表還留在工作板租約旁邊（D-7.2 要刪；約 1,200 行，2.22.9）；
  - 多數逐件的暫停（換燃料的壞備品、砲彈重試、配槍標記、空罐的拆解保留、保養跳過）仍用各自的表，沒改成 `FailMemory` 原因（W5，2.22.8）；
  - 軍械配發和屍化解藥的劑量仍用舊的空閒判斷（W4，2.22.8）；
  - RESULT 的 I6 監看只讀停靠時的列；海上的缺口由 物流 (b) 看（2.22.8）；
  - 庫存帳每 5 秒的重數仍用 2.22.6 帶 LINQ 的計數（不是每秒的路徑；2.22.10）；
  - 只能「回報」的列印一行 F3，不在工作板放死信（I1 只在主控台看得到；2.22.8）；
  - 被敵人叫回的拾回者不會再回去收好；手上的東西在船上乾的房間放下並計數（2.22.8：只回程的搬運）；出發前不換氧氣瓶，只是不派。
- 還沒在遊戲裡看過：海上的補救、真實商店的採購清單、整團的 D8 檔、待售櫃、15 個 bot 時的第二波上限、有怪物時的沉船與遺跡拾回。
- 和規格不同、刻意保留的：收納列最後是「回報」不是「建議購買」（空間買不到）；D8 的鍵先用存檔路徑再用載入路徑（載入路徑可能是備份存檔）；
  庫存帳一次搬一件（規格允許 2 件）；拾回的敵人掃描用伺服器的真實狀況，比 A29 嚴（沒看到的怪也會停止地點）；戰備的工作放在 Rest 層、用舊的
  優先度區間（規格寫 Alert 時 Ship 層）；Home & Harbor 的事實在舊版回合也宣告（2.22.6 也認得同樣的圈、機器和害蟲）。

### 給開發者
- 新增：`Logistics/Stock`（`StockLedger` 各分檔、`PurchaseList`、`ConsumptionFile`、`TripLedger`）、`StockTargets.Sea`、`Storage.Room`／
  `Storage.Board`（列、待售櫃）、`BoardJobs` 第二波（`Legacy`、`Chores`、`SelfCheck`、`LegacyClaim`）、`Executor.Trips` 和 `TripGuard`
  （Work/Scheduling/Managed 搬進 Board/Execution）、`AIObjectiveSwap`（取代 `AIObjectiveSwapCharge`）、`SalvageSites`、
  `WreckSalvage.Bundles/Sites/Aftercare`、`Haul.ForSalvage`、`HomeFacts` 和 Home & Harbor 轉接、`Compat.StoreOffer`、`Triage.Aliases`。
- 刪除：`Work/Loadout/ItemIndex.cs`、`Managed*` 型別（改名）、`ItemScan.CopyInto`。
- 新委派（App/Wiring）：`Executor.Trips.Forget`、`Executor.Trips.DamageActive`、`BoardJobs.LegacyClaim`。
- 棘輪（只降）：R20 126、R22 397、R23 9、R26 0、R29 169、R34 0（新：沒標記的物流自己挑人）。
- `inspect.ps1 compare`（伺服器）：C0 → K2 535、K2 → K1 353、K1 → K4 420、K4 → K3 233 個差異。
- REFERENCES R80–R99（R78 擴充）。
- 提交紀錄說明（不改寫歷史）：四個工作包提交和 C0 的標題超過 72 字元，工作包提交沒有 Checked／Not checked 區塊，C0 標成 `refactor`
  但加了開關和名稱。

### 審查修正（同樣的開關；新增一組台詞 id，沒有新開關）
- 庫存帳：待售櫃的補救會指名一件多的東西（ledger-1、spec-2、experience-2）；收納、電池、血袋、砲彈列不進採購清單，收納最後是回報
  （ledger-2、experience-1）；材料只算自己的物品（ledger-3）；保留的、玩家放的、排隊中的空罐不算用完（ledger-4）；讀取錯誤絕不讓存檔蓋掉
  歷史，寫入是整檔替換（ledger-6）；缺口的人命值每輪只花一次（ledger-7、A-7.14）；焊槍燃料 50% 以上、滅火器高於回收線才算有（ledger-8）；
  醫官做得出的藥不建議購買（ledger-9、experience-7）；停靠時要計畫真的做得出才算能做（ledger-10）；上次計數後開工的製作會扣掉（ledger-11）；
  站點分到的份量以庫存帳補足後的目標計算（ledger-13）；材料目標有搬、做、建議購買（ledger-14）。
- 工作：每次加行程都檢查是否被拒，執行器不會再加回被拒的目標（jobs-1）；工作板收回不算 bot 放棄（jobs-2）；舊路徑照舊登記忙碌（jobs-3、
  experience-4）；庫存帳的搬運和掃地不會搶同一件（jobs-4）；上板 30 秒沒人接的工作休息 60 秒讓後面的上板，`Capped` 算不同的鍵（jobs-5）；
  換電池不拿玩家剛放下的（jobs-6）；完整整理的需求不被輕掃蓋掉（jobs-7）；戰備工作每筆只建一次（jobs-8）；舊路徑轉接不再加暫停門檻
  （jobs-12）；默默取代的計數看得到被丟掉的行程（jobs-10）；借東西的評估不再每次配置閉包、待售搜尋不再每秒配置（jobs-14）。
- 拾回：出發前的氧氣下限和回船線（salvage-1、A-7.17）；游過去以穿潛水衣評估風險（salvage-2）；能補缺口的東西可拿（salvage-3）；重型潛水衣
  算雙手（salvage-4）；玩家碰過的東西離開清單（salvage-5）；歸屬自檢不算玩家撿走或漂在水裡的（salvage-6）；被叫回的人手上的東西放下並計數
  （salvage-7）；用途和地點名稱照玩家語言（salvage-8）；沒有空手時不掃描地點（salvage-9）。
- 出艙救援：守衛在病人旁倒下就等（rescue-1）；被戰鬥搶走時記下位置（rescue-2）；整段都沒派出人時以「沒有人能去」放棄一次（rescue-3）。
- 台詞和主控台：採購清單用玩家的語言（experience-3）；`storage.full` 和 `stock.refill` 會說出來（experience-8、spec-3）；收納滿／有空位的
  遲滯（experience-9）；借東西改問玩家（experience-10）；短程不縮短航程長度（experience-11）；放置失敗的自檢依回合長度換算，第一回合前印
  「—」（experience-12）；全自主預設的說明寫出沉船拾回（experience-6）。

### 第二次複查（同樣的開關；新增一個台詞 id，沒有新開關）
- **功能自己的逾時又算數了**：執行器因為功能自己的逾時或中止（例如一直拿不到的空罐）或卡住而停下的雜務，不再記成「工作板收回」，功能的退避
  照舊生效，拿不到的同一件不會每分鐘又派一次；一直卡住的換回裝備會照舊在第三次交出去（r2a-1）。
- **常備武器**：去拿或遞交時被更急的事、玩家命令或工作板打斷，不會再把那把武器記成「路線不通」並 5 分鐘不拿（r2b-1）。
- **救命和保船的雜務不受上限**：緊急換氧、殭屍解藥、火場滅火器和軍需交付一定上板，即使已有 48 件一般雜務；補上救命缺口的換罐不會被一般空罐擠去休息
  （r2b-2、r2a-3）。
- **拾回**：穿上半空氣瓶潛水衣、在船上就停下的人不再算拾回完成，改記成收回，氣瓶補滿前不再派他（r2a-2）。補缺口的無用途物品（氧氣瓶、焊槍燃料、
  滅火器）在地點計數和 `salvage.back` 那句話裡算「其他物品」（新台詞 id `salvage.role.other`，三種語言）（r2a-7）。拾回工作每件只建一次，
  每秒重用（r2b-3）。
- **焊槍燃料**：用過一部分的罐子（高於回收線、低於一半）按剩下的燃料算，合起來每 50% 算一罐可用的，四罐 30% 不會再叫人去做或買新的（r2a-6，A-7.18）。
- **jobswave2 關閉時**：保養巡檢的逾時照 2.22.6 結束巡檢，舊路徑登記的逾時記成差事逾時，不是交接（r2a-5）。
- **自檢 執行器 (c)**：上一回合的長度在回合結束時取，大廳和戰役地圖的時間不再算進去（r2a-4）。

### 第三次複查（同樣的開關；沒有新台詞，沒有新開關）
- **被叫走不算失敗**：因為平時結束、要開船、地點有敵人或被叫回而停下的雜務，又記成收回，不扣心情和信心；只有人正在做、功能自己的時限到了才算失敗
  （r3a-2）。`<HandoverFixes endcause="false">` 時，被工作板拿去做更急的事的雜務又算中斷，那件東西不會被退避（r3a-1）。
- **補缺口的空罐輪流上板**：補帳本缺口的空罐沒人接 30 秒、同一缺口還有別的在等時，會讓出位子，被指定或走不到的那幾件不再擋住其他的（r3a-3）。
- **拾回**：因為潛水衣氣瓶不夠而在船上停下的人，2 分鐘內不再派去那個地點，不會馬上又被派（r3a-4）。
- **殭屍解藥**：只有真的有事做（有做好的解藥要取出，或船上解藥比需要的少）才上板，也不派給在做更急的事的醫官，醫官不會每秒被拉走又放回（r3b-1）。
- **清製造機**：玩家剛做好、還不能拿的東西不上板，不會每秒拉一個人過去又放掉（r3b-2）。

### 第四次複查（同樣的開關；沒有新台詞，沒有新開關）
- **待售櫃**：放進待售櫃的東西不再算庫存，搬運中的待售也先從多出來的數量扣掉，所以一種東西只搬帳上超過目標的件數（氧氣瓶多 1 個就搬 1 個，
  不會搬 3 個）（r4b-1）。哨站自己的氧氣瓶和反應爐燃料不會從哨站的櫃子搬去待售（r4b-2）。船上和哨站各指定一個待售櫃時，各自收自己那邊滿了的區；
  `cwp_storage sale` 兩個都列出來（r4b-3）。
- **拾回**：氣瓶不夠的 2 分鐘休息改成整個地點，不會換一包同地點的東西又派他帶著同一個半空氣瓶去（r4a-1）。
- **補缺口的空罐輪流上板（修正）**：讓出位子的那幾件會休息滿一分鐘，不會因為上限剛好空出來就每隔一秒又回來（r4a-2）。
- **時限**：清製造機（90 秒）和補貨到哨站（180 秒）在人正在做時超時，和其他雜務一樣記成逾時，不再記成被叫走（r4a-3）。

### 第五次複查（同樣的開關；沒有新台詞，沒有新開關）
- **待售櫃**：哨站的備用反應爐燃料棒真的會留著了（第四次複查漏了它）（r5a-1）。多出來的數量按整列算，同一列的不同東西一起扣，
  潛水衣多 1 件時不會把一般潛水衣、戰鬥潛水衣和模組潛水衣都搬走（r5a-3）。哨站櫃子裡的東西只在哨站多過它幫船留的數量、而且船上不缺時才搬（r5a-2）。
  剛搬完的待售不會被扣兩次，待售櫃這個辦法不會因此空掉一輪（r5a-4）。
- **`cwp_board legacy`**：這一回合不再因為同類的 CWP 行程還在跑就拒絕新的行程，照 2.22.6 加上去（r5b-1）。
- **消耗紀錄**：回合中途才打開 `<StockFixes persist>` 時下一回合才生效，回合結束不會再用這一回合的資料蓋掉整個戰役的紀錄（r5b-2）。

### 12-18 遊戲紀錄（空罐與哨站）
新開關都預設開；false＝這幾場之前的 2.22.7；`cwp_board legacy` 全部關。
- **空罐箱收得下氧氣瓶**（`<StockFixes emptybin>`）：空罐箱要放得下空氧氣瓶。12-18 那幾場選到只收貨箱的箱子貨架，之後每個空罐都沒有去處。
  F3：`[CWP 回收] 空罐箱 … 放不進氧氣瓶這類小東西（只收貨箱），改選別的櫃子`。自檢「空罐箱：收得下 …」。
- **架子滿了就換位**（`<StockFixes shelfswap>`）：會充的架子都被充好的佔滿時，一趟把空罐拿到最近的架子換下一個充好的，再把充好的收好；
  每種架子留一格，集中收納不會把架子最後一格填滿。F3：`… 換上 …，充好的 … 拿去 …（架子滿了，一趟換位）`。
- **一次性氧氣電池用到底**（`<StockFixes cellsuse>`）：一次性的氧氣來源（沒有 `refillableoxygensource`）離港前不換下來補滿；換下的半顆
  跟同一處同一種的半顆合併（原版的合併，記在 `cwp_items`）。F3：`換下的 … 併進 … 裡的同一種（現在 …%）`。
- **待售櫃只收賣得掉的**（`<StockFixes storage>`，沒有新開關）：只放原版商店真的收的（能賣、沒被標成不能賣、狀況 90% 以上，除非壞了也能賣），
  待售櫃本身不能有 `dontsellitems`；能充的氧氣瓶從不放進去。停靠摘要的「要你決定」多一行收納：船上和哨站的空格、最多的東西、沒地方放的種類、滿了的區怎麼辦。
- **不往原版會清空的貨箱搬**（`<HomeFixes cleanupcrates>`）：哨站搬運和收納最後的貨箱，不選原版「收拾東西」會清空的貨箱（`allowcleanup`）；
  歸處就是這種貨箱的東西，原版收拾不拿。自檢「哨站搬運：不搬進原版會清空的貨箱」。
- **哨站多的有上限**（`<HomeFixes stationcap>`）：哨站已經有「船上要留的量＋哨站自己的目標」以上時，船上多的就不再搬去。
  F3：`[CWP 哨站] 多的 … 不再搬去哨站：哨站已經有 N 個（上限 M…）`。
- **哨站換下的半罐留著用**（`<HomeFixes stationspares>`）：哨站沒有會充的架子時，換下 40% 以上的氧氣瓶收進哨站的櫃子（最多 `<Home reserveoxygen>` 個）、機器比它少 15% 時先用，不再交給回收
  （12-18 那幾場把 57%–94% 的瓶子都交給回收）；離港前補滿只要撐到到港後第一次換瓶。F3：`換下的 …（…%）放進 …，留在這裡當備品（這裡沒有會充的架子）`。
- **哨站發電機空了從船上拿**（`<HomeFixes stationfuel>`）：哨站的酒精發電機空了、哨站沒有備品時，從船上超過要留的燃料拿去換上，換上就算哨站的。
  F3：`（船上多的，轉給哨站）`。
- **哨站空罐怎麼辦的建議**（`<HomeFixes stationadvice>`）：停靠摘要的「要你決定」寫出：哪個哨站氧氣瓶架要連製氧機或進氣口；哨站空的焊接燃料罐、
  液氧罐（留在哨站，要回收請搬上船）；用完的一次性氧氣電池（要拆請放進拆解箱）；能充的氧氣瓶遠超過哨站目標。只是建議，不拿哨站的東西去回收。
- 沒改：跨架子充氣本來就等真的有空格；一次帶一批空罐留到以後（一趟只帶一件，真正的原因是架子滿了）。

### 12-18 遊戲紀錄（收納）
收納（FIXPLAN-1218 S7-1、S7-4、S7-5、S7-6、S7-12）。兩個新開關 `<StockFixes noplace mainrepick>`（預設開；false＝這些修正之前的 2.22.7；
`cwp_board legacy` 兩個都關）；其他的放在 `<StockFixes storage>` 裡。只做了離線檢查（pre-commit hook），沒在遊戲裡跑過。
- **「沒地方放」全船共用（`noplace`）**：一種東西在船上或哨站沒地方放，而且原因是那個地方的事實（收它的櫃子都滿了、沒有櫃子收這種東西、
  沒有櫃子、火場或輻射範圍），全船記一次。整理、掃地和原版的收拾（不再一直走去撿同一件）都先跳過，直到有人把同種東西放進那裡的櫃子、
  收這種東西的櫃子又放得下（每 30 秒數一次，所以拿走東西也看得到；那裡的櫃子數量變了也算），或時間到（滿 10 分鐘、沒有櫃子收 20 分鐘、火場 1 分鐘）。
  上鎖、走不到只算那個 bot 自己的。12-18 第一場有 374 行「沒有地方收」，其中 277 行是原版的收拾問的。
- **說出原因**：原因只寫一個（滿、上鎖、標籤不收、走不到、火場），不再全部列出；回合的收納那行有計數（`沒地方放 滿 N、標籤不收 N…`，以及記憶本身的次數）。
- **走得遠不等於走不到（`noplace`）**：整理、掃地、歸位停在離櫃子很遠的地方時，只有沒比出發時更近，才把那個櫃子當成那個 bot 走不到。
- **主櫃會換（`mainrepick`）**：主櫃滿了 5 分鐘，或一個櫃子當的主櫃類數超過它的大小（每 4 格一類），就把一類交給同區、收得下、空格多很多的櫃子
  （至少 3 格，而且是舊的兩倍加 2）；你用 `cwp_storage home` 指定的主櫃從不換。新選主櫃看空格，不看大小。12-18 的哨站，一個 6 格的補給櫃當 7 類的主櫃、
  一格都不剩，旁邊的醫藥存放箱卻是空的。滿了的主櫃只交給放得下那裡這類全部疊數、還多一格的櫃子，這一回合不交回它離開的櫃子，
  每類 30 分鐘最多換一次；充氣架或冷藏當主櫃不算「滿」，主櫃那裡有火或輻射時暫停計時。
- **收納容量只算能用的（`storage`）**：充氣架、充電座、冷藏、拿不到（NonInteractable）、上鎖、火場、輻射範圍的櫃子不算空間。「滿了」那行寫還差幾格（不是百分比）、
  同種疊上還放得下幾件、最多的是什麼。待售櫃先收最低一層（戰利品和衣物，再原料、工具零件，最後才是救命類多出來的），而且只收狀況 90% 以上的。
  停到哨站的空格、指定溢出櫃等你決定（D6）。
- **比較安靜（`storage`）**：「沒有櫃子放得下這種東西」和整理、掃地的其他「沒地方放」，每種東西一回合只印一次（Crate Transport Mule 印了 24 次）；
  砲彈箱寫「砲彈」，不再寫「手持彈藥」。
- **自檢**：「物流」多一項「收納：沒地方放的記憶和現在的搜尋一致」（記憶對照重新搜尋）。「戰備換裝（歸處）」只算有防護的（制服、土匪套裝不是護甲），
  櫃子全滿列成備註，不算失敗。
- F3：`[CWP 地板] 沒有地方收 X（船上能放它的櫃子都滿了）→ 大家先不收這種東西，直到有地方放`（每種一次）、`[CWP 收納] 主櫃換了：…`、
  `[CWP 收納] 醫療區（船上）滿了（可用空格 1/40，還差 3 格；…）`，日誌裡有 `[CWP 收納] 記住：…`／`忘掉：…`。

### 12-18 遊戲紀錄（聊天、原處、執行器字樣）
- **專用伺服器讀得懂全形聊天指令（`<HomeFixes widthfold>`，新開關，預設 true）**：聊天指令自己把全形字母、數字、標點（U+FF01–U+FF5E）
  和全形空白轉成半形。專用伺服器用 invariant 文化執行，原本靠的 NFKC 正規化在那裡什麼都不做，所以「！bring steel x3」「Brady；拿 鋼」「５」
  都讀不懂（12-18 每一輪自檢「P2 聊天指令文法」都失敗）。自檢多測「！拿 鋼 ５」「Brady；拿 鋼」，失敗時逐例寫出讀成什麼。
  false＝2.22.6（只靠 NFKC）（S7-13）。
- **停靠中換輪也記原處（`<HomeFixes endtags>`，新開關，預設 true）**：還停靠在自家哨站時結束回合，也像離港時一樣把放在另一邊的東西
  記在物品上（`cwporigin_*`，要 `<Empties origintags>`）；船員身上帶著的算船上。12-18 哨站的 Gel Pack 在 bot 口袋裡，停靠中換輪後
  失去來源紀錄，被收進船上的櫃子。F3：`[CWP 回收] 回合結束時還停靠在 …`；自檢「endtags 停靠中結束回合：放錯邊的東西都帶著原處記號」。
  false＝2.22.6（只在離港時記）（analysis-b cold-3）。
- **執行器的字樣（跟著 `<BoardFixes jobswave2>`）**：哨站搬運、補貨到哨站、從哨站補在 F3 寫成 `母港搬運(…)`，手術台整備寫成
  `手術台整備(…)`，不再叫 `整理彈藥(…)`；損管時照樣延後（S7-11）。
- **這裡沒做**：power-2（電源停了交給換燃料或反應爐的負責人）留在 2.22.8，它是新的派工，不是小修正。

### 12-18 修正的審查（同樣的開關；沒有新台詞，沒有新開關）
- **「沒地方放」記得住（`noplace`）**：「滿」的記憶要等收這種東西的櫃子（或已經裝著它的貨箱）又放得下、或那裡的櫃子數量變了才忘，不再是那裡拿走任何東西就忘
  （大多撐不過下一次 30 秒的計數）。一個在火場、一個是這個 bot 用不了的，不再當成「火場」記給全船。`noplace` 關掉時，回合的收納那行
  不再有「沒地方放」的計數，也不去查原因。
- **主櫃不再換來換去（`mainrepick`）**：見上面收納一節；比任何櫃子都多的那類（氣閘櫃裡 94 個氧氣瓶）不再每幾分鐘換一次主櫃、每次都掀起一波集中。
- **哨站的半罐（`stationspares`）**：留著的半罐不再算進哨站的氧氣備量、船上的保留數和抵達報告，所以滿的照樣會搬過去。留著的半罐比機器裡的
  多 15% 以上就用它（45% 的換給剩 30% 的機器；原本要多 25%）；哨站最多留 `<Home reserveoxygen>` 個，多的照舊交給回收，不再堆在哨站的櫃子裡。
- **架子換位（`shelfswap`）**：空的潛水衣櫃那一格不再算成氧氣架的空格。
- **一次性電池（`cellsuse`）**：用過的電池不再併進原版會清空的貨箱裡的，也不跨過船和哨站的歸屬線。
- **哨站發電機從船上拿（`stationfuel`）**：船上也留著庫存帳的補足量，和備品搬運一樣。
- **全形名稱（`widthfold`）**：物品、別名和 bot 名字也照聊天那行一樣轉半形，專用伺服器上「！拿 手槍（消音）」又對得上。
- **出艙救援（`outsideretry`）**：病人起來了、因為別的原因放棄過、或機器關過之後，「沒有人能出去」會再說一次（規則 R3）。
- **手術（`surgerycall`）**：玩家叫開刀和抵達那行，和 2.22.7 其他地方一樣看手術能力（有 Neurotrauma 時不變）。
- 字樣：`cwp_board legacy` 那行用每個開關自己的名字；簡體中文的守衛台詞寫「米」。

## [2.22.6.1] - 2026-12-18

12-18 三場（第 1 場遇到敵船 Dugong_NPC，第 2、3 場停在自家哨站 Milda）的緊急修正。玩家開刀從來沒跑過：「躺上去，我來開刀」說了 15 次，
一次手術都沒有。手術台整備把船上唯一一套手術包（玩家放的）搬到哨站地上。登艦掩護一直沒到敵船上的玩家身邊。在玩家脈衝鐳射下方焊外牆的人
被算成「在砲口前 0 公尺」擋住砲。哨站搬運每次換手都失敗。每一項行為改變都有自己的開關（false＝2.22.6），全部預設開；
**`cwp_board legacy` 照樣讓整個回合回到 2.20.7**（那行也列出 15 個新開關）。**玩家只被計算，從不被指派；你的命令永遠優先。**

**實測：只做了離線檢查。** 2.22.6.1 沒有在遊戲裡或測試伺服器上跑過；是照 12-18 的伺服器紀錄、CWP 紀錄、四份存檔和反編譯的原版程式推出來的。
三個工作包平行開發後合併；每個 commit 都過了 pre-commit hook（只查暫存的檔案）：XML、A4 和 A8 搜尋、改到的檔案的 lint（棘輪沒有上升）、
設定鍵和三種語言的名稱（761 個鍵，沒有孤兒）、狀態機檢查器、對遊戲 1.15.40.0 和 LuaCs 1.0.125 編伺服器版、inspect、綁定檢查（276 型別、
1474 成員，都沒缺）、補丁（伺服器 90 個，都找得到）。發布關卡（`--range v2.22.6..HEAD`）另外編了遊戲本體（309 型別、1567 成員，都沒缺；
91 個補丁都找得到），並對全部原始碼跑 lint（沒有問題）。`check-all.ps1` 沒有跑。

### 你會注意到的
- **玩家開刀真的會跑**（`<CareFixes playergates>`）：以前在讀到 2.21.2 的玩家規則之前，三道舊關卡就把所有玩家擋掉了。現在躺上病床或手術台的玩家、
  在家倒下的玩家都會進開刀關卡。倒下的玩家不搬動，昏迷夠深（0.5）就就地開刀，不再卡在「先送到病床旁」。玩家不開刀的原因每分鐘最多一行寫在
  主控台：`[CWP 手術] <你> 不開刀：<原因>`（例如「在病床旁，但還沒有 safesurgery」「醫療技能不夠」）。被一分鐘限制壓住的原因，一分鐘到了就會寫出來；
  只有數字變了的原因（就地開刀的「昏迷夠深（0.3，要 0.5）」）不再重寫。
- **「躺上去，我來開刀」只在做得到時才說**（`<CareFixes surgerycall>`）：戰鬥中、生命 0%、或現在沒有醫官能替你開刀時不說，改在主控台寫原因。
- **手術台整備守本分**（`<CareFixes prepsafe>`）：只拿自己那一處（船或哨站）的器械，不拿玩家放的、拿著的、剛碰過的；只用 bot 打得開的櫃子
  （裝飾用、鎖著、沒權限、起火的不算）。放不進的東西和那個櫃子各等 10 分鐘；失敗時東西留在 bot 身上由收納收好，不再丟在地上。
- **要冷藏的東西進冷藏**（`<CareFixes coldstore>`）：物品自己的 XML 寫明不在 `refrigerated` 容器裡會壞的（Neurotrauma 的凝膠冰袋、器官、斷肢；
  血袋不算），只收進冷藏容器（NT 可攜式的器官冷藏盒放在櫃子裡也算）。沒有冷藏空間就留在 bot 身上（身上和地上不會壞）。bot 放錯的會被集中收進
  冷藏容器；玩家放的只回報。
- **在哨站受傷的玩家有人治**（`<HomeFixes playercare>`）：哨站的人手上限（`stationhands`）不再讓所有醫官都不去治哨站裡的玩家傷患；
  留船值班、顧反應爐的看守、船上同類工作先做、要開船的召回照舊。
- **哨站搬運換手不砍新的人**（`<HomeFixes handover>`）：搬運換手給別人時，舊的人只收好自己身上的，不再把新的人剛接的工作砍掉；換手不算失敗、
  不擱置 5 分鐘。玩家剛放、拿著的東西不派；留船值班和顧反應爐的人不接哨站搬運；沒人接的搬運會放掉。
- **砲塔射線從砲口起算**（`<CombatFixes muzzlefrom>`）：射線從砲彈離開的地方（砲口；砲管穿過牆時是那面牆）往前算。砲口後方只算砲彈的爆炸範圍
  （脈衝鐳射 1.5 公尺），轉軸後面都不算。玩家的防誤傷、bot 開砲當下的檢查和 bot 砲手決定開砲時的檢查用同一條射線。紀錄寫「砲口前／砲口後 x 公尺」。
  擋下玩家的砲改成算扳機次數，不再每一格加一。
- **牆後的人不算在射線上**（`<CombatFixes lanewall>`）：剛出房間的人（原版在缺口 1.5 公尺內仍算在房間裡）和射線之間有完整的牆或門，就不算。
- **擋住砲的人馬上被叫開**（`<CombatFixes laneshoo>`）：寫一行，玩家的砲時用無線電說「[player]，我擋到你的砲口了，馬上讓開！」（每個 bot 每 30 秒一次）；
  bot 重新規劃路線，在船外又不是有理由出去的就回船內。剛被擋下的砲 3 秒內射線照留。叫開這一步跟著 `<CombatFixes muzzlelanes>`：
  muzzlelanes="false" 時不叫開、不改路、不回船（3 秒射線照留）。
- **護衛交戰時先讓開你的射線**（`<CombatFixes combataside>`），再照原版開火。
- **水中的登艦掩護**（`<IncidentFixes boardwater>`）：在敵船船殼 30 公尺內水裡、或已經有掩護的玩家，不論手上拿什麼（12-18 是電漿切割器）都保留掩護。
  在已經壓制（我方穩住或之後）的敵船旁，「不出艙」的時段不再擋船外掩護、也不叫回（和登艦一樣的例外）。無線電的原因改成
  「不出艙的時段（敵船砲塔在射程內）」，不再寫「砲火射界」（只改字）。
- **工作板自己派的掩護不算玩家命令**（`<IncidentFixes ownsortie>`）：登艦和拖出的租約只有玩家真的下了命令才算「玩家命令」暫停，不再 3 秒內換 7 個人；
  開船的人被救命工作調走算船的需要，不算「一分鐘內沒理由換手」。護衛那行寫「自行出艙陪同 X（船員自己派的，不是玩家命令）」（只改紀錄）。
  持有登艦或拖出租約的人，在工作板問的每個地方（名冊列、對自己那張工作的出價、bot 狀態機）都不算在聽命令，下一次分派會讓掩護留在他身上，
  不會再以「沒出價」交給下一個 bot；別的原因派出去的人，或租約已經結束的人，仍算在聽命令。
- **電力診斷**：繼電器由開關、拉桿或按鈕控制時，負載沒電的原因是「開關關著（設計）」，不算缺電，不進回合的缺電行和收尾清單（`<ShipFixes switchrelay>`）。
  bot 不再去「充」酒精發電機這類燃料發電機（`<ShipFixes fuelgens>`）。燃料發電機沒燃料時寫「發電機沒燃料（酒精發電機，在 <房間>）」，不再寫
  「電池沒電」（只改字，沒有開關）。還不會派人去處理電源（2.22.8）。
- **一次性的氧氣電池當廢料回收**（`<ShipFixes refilltag>`）：安全拆解只把充氣架自己的條件收得下的（`refillableoxygensource`）算可充，
  所以用完的 EK Oxygen Cell 在船上照空罐回收（哨站的照舊不動）。

### 開關（預設值；false＝2.22.6）
- `<CareFixes playergates="true" surgerycall="true" prepsafe="true" coldstore="true">`
- `<HomeFixes playercare="true" handover="true">`
- `<CombatFixes muzzlefrom="true" lanewall="true" laneshoo="true" combataside="true">`
- `<IncidentFixes boardwater="true" ownsortie="true">`
- `<ShipFixes switchrelay="true" fuelgens="true" refilltag="true">`

### F3 要看的
- 手術：`[CWP 手術] <醫官> 替 <你> 開刀：…`，或 `[CWP 手術] <你> 不開刀：<原因>`；surgerycall：`[CWP 病床] <你> 不送病床：先不叫玩家去開刀：<原因>`。
- 手術台整備：同一件東西 10 分鐘內不再重複「…放不進」；`[CWP 手術台] <房間> 沒有 bot 能用的櫃子放 <物品>` 最多每 10 分鐘一次。
- 冷藏：`[CWP 收納] 冷藏：<物品> ×N 在 <櫃子> @ <房間> 正在壞（…）`，每次停留每件一行。
- 哨站：玩家不再出現「先不做哨站的照顧傷患：哨站已經有 N 人在做」；`[CWP 交班] …：A → B｜原因：…｜原本 A：<原因>`，接著
  `[CWP 哨站] A：… 放進 n/m（Relieved：交給 B），B 接著搬`。
- 砲塔：`[CWP 砲口] … 在砲口前/後 x 公尺 …（本回合擋下玩家 N 次扳機、bot M 次）`、`[CWP 砲口] <bot> 擋住 <砲>（… 在開砲）→ 叫他讓開、改走射線外的路`、
  `[CWP 友傷] <操作者> @ <砲塔>：<誰> 在射線或落點上（砲口前 x 公尺）→ 不開砲`。
- 陪同：`[CWP 陪同] X：交戰中讓開 Y 的射線（combataside）`（最多每 10 秒一行）、`[CWP 陪同] X：自行出艙陪同 Y（船員自己派的…）`；
  沒人下命令時不再有「登艦掩護：X 暫停｜玩家命令」，出艙一開始也不再有登艦或拖出掩護以「→ Y｜…｜原本 X：沒出價」換手，
  已壓制的敵船旁不再被「不出艙」擋，「換手太快」變少。
- 電力：`[CWP 電力] … 沒電：電源沒電：發電機沒燃料（…）`、`[CWP 電力] X（房間）沒電：開關關著（設計）（…），不算缺電`。
- 回合結束：回合報告和 `[CWP RESULT]` 又會出現在主控台（以前被每秒 20 行的上限吃掉）。
- `cwp_board check`（開局約 60 秒和回合結束自動跑，只印失敗的）多了：手術（玩家）、手術台整備、哨站（玩家傷患）、冷藏（兩項）、砲口射線、
  登艦掩護、工作板自己派的掩護不算玩家命令、哨站搬運（換手）、電力（燃料發電機）、安全拆解（只有標成可充的才算可充）。

### 自檢和回合報告（沒有開關）
- 回合報告和 `[CWP RESULT]` 不受主控台行數上限（`Log.Report`）。
- 修掉誤報：SetOrder 補丁是 Escort 合併的那個；電力的產出只算帳本；bot 狀態機的等候寫「狀態機等候」；兩邊的空氣時鐘都很遠（超過 600 秒或沒有）
  算一致；哨站多出物品的檢查只算玩家拿著的並寫出是誰；哨站的應變格本來就是 Partial（「哨站被攻擊時沒有專門的對策」）；同樣的失敗每次只報一次。
  Perf 的 trace 和事故紀錄兩格標成診斷用，不算進 `perf_max`。

### 已知問題和估計
- 被搬到 Milda 哨站地上的手術包會留在那裡：CWP 從不動玩家放的東西，請自己搬回船上。
- 清醒的玩家要「躺上」病床（選取病床），Neurotrauma 才給 safesurgery；只站在旁邊不夠。修好之後下一個擋你的可能是醫官技能（打肋骨骨釘要醫療 45）：
  看「醫療技能不夠」。
- 手術台整備仍只算手術台容器裡有的，不算整個房間（次要，這次沒改）。
- 護衛交戰中讓開射線沒有即時自檢：要看實際戰鬥的瞄準和站位。
- 12-18 船員的射線檢查為什麼沒抓到那個焊外牆的人，原因沒找到；laneshoo 和被擋下的砲保留 3 秒射線直接涵蓋這個情況。
- 電力只做診斷，不派人去補燃料或關繼電器（2.22.8）。
- 冷藏沒有自己的搬運；冷藏空間滿了東西就留在 bot 身上。
- 軍械庫「只補彈藥、不拿武器」是 2.22.8；這次只改了軍械庫的說明文字。
- 補丁：伺服器 89 → 90 個（遊戲本體 90 → 91 個），原版方法 87 → 88 個（新增 `AIObjectiveChargeBatteries.IsValidTarget`，給 `fuelgens`）。

## [2.22.6] - 2026-12-18

醫療上工作板。每個傷患一張治療計畫：下一步做什麼、誰去；沒人來時只說一個原因。救治、抬人、自己找人治療都和損管一樣由工作板求解，
每條命都算 1（玩家＝bot＝乘客），病人的時限來自檢傷，救的人技能高低換算成「平均要重來幾次」。互助、巡房、醫官補給、抽血驗血、
出艙救援、延後的確定治療都是工作板的工作。出艙救援會換出口、等水中小隊掩護，放棄一定說原因；危機中缺的那一樣救命藥會有人去做；
撤離時拖得出去的傷患會一起帶走。D2 還沒達成（2.22.2 以後還沒有玩過的回合），所以舊的損管路徑 P1／P2 仍留在開關後面。
**玩家只被計算，從不被指派；你的命令永遠優先。**

每一項都有自己的開關（預設值見下），**`cwp_board legacy` 照樣讓整個回合回到 2.20.7**（那行也列出 2.22.6 的開關）。

**測試：只做了離線檢查，從沒在遊戲裡跑過。** 四個工作包平行開發、整合，然後整體一輪審查（見「審查修正」）。check-all：對遊戲
1.15.40.0 和 LuaCs 1.0.125 編四份（伺服器和玩家端）、綁定檢查（伺服器 274 型別、1471 成員；玩家端 307 型別、1564 成員；都沒缺）、
補丁全部找到（伺服器 89、玩家端 90）、兩份的結構、lint 和棘輪、CWP100–CWP103／CWP200、XML、設定鍵清單和三種語言的名稱（746 個鍵，
沒有孤兒）、digest 自測、重播工具編譯、狀態機檢查器（`MACHINES specs=13 states=86 edges=253 problems=0`）、HarmonyX 版本、A4、A8、A10
搜尋。伺服器版在每次合併和審查後都用 `inspect.ps1 compare` 比過（見「給開發者」）。

### 你會注意到的
- **每個傷患一張計畫**（`<CareFixes careplan>`）：下一步（拖到有空氣的地方、CPR、止血、輸血、抬去醫務室、開刀）和誰去，在 F3 是一行，例如
  「[CWP 急救] Lindy（生命 41%，90 秒內昏迷）→ 計畫：止血 → 輸血；Liza 去（0.42 條命）」。沒人來時只有一個原因並標出來源（缺藥、工作板、
  出艙、手術…），不再是九個地方每秒各說一套。清醒、有生命危險、10 秒都沒人到的玩家，會有 bot 用你的語言簡短告訴你原因：
  「Lindy，現在沒人能過去治你（船上沒有止血帶）。你身上有繃帶，先自己用。」。有人（包括玩家）正在治你、或有人能去只是在做更急的事時不說。
- **延後的治療不會被忘掉**：暫時處置之後的確定治療（繃帶之後的石膏、止痛之後的復位）留在計畫裡。沒有時限的，等下一次平靜由 bot 走過來治：
  「我來幫 Brady 做之前延後的打石膏。」。只有原版急救真的能幫上忙時才派，做完（那一步消失）才算完成。
- **誰去救、誰去抬由工作板決定**（`<CareFixes rescueboard>`）：看走過去多久、路上的風險、救的人醫療技能（技能低就要多試幾次），每條命一樣重。
  玩家在治一個沒有危險的人時，bot 讓給你。2.21.2 的手術規則不變，選誰主刀這次也不改。
- **明訂的人命計價**（`<CareFixes explicitstakes>`）：每條命 S＝1，機率和時限來自檢傷；沒有預測的 Neurotrauma 急症也有時限。
- **互助、巡房、補給、抽血、驗血都上工作板**：替快沒氣的人送空氣算救命工作，時限依原版的缺氧速度。巡房、補庫存的抽血和驗血型只在平靜時；
  傷患急需的抽血在戰鬥、進水、棄船或附近有敵船時不做（捐血的人會變成第二個傷患）。
- **出艙救援不會一聲不吭就放棄**（`<CareFixes outsideretry coverwait>`，**2.22.6 預設關**：試驗中，要用請設 `outsideretry="true"`；2.22.7 收斂後改成預設開）：走不通就換一個出口，最多兩次，不再走失敗過的出口。附近有敵人時等
  2.22.5 的水中小隊一起出去，最多等 `coverwait`（60 秒）。放棄一定說原因：「我沒辦法把 X 帶回來（等不到掩護（Crawler 12 公尺）），需要別人幫忙！」，
  同一段等待只說一次：同一隻怪還在時，下一次就安靜地等。
- **危機中缺的救命藥會有人去做**（`<CareFixes craftincrisis>`）：只在傷患的救命步驟缺一樣船上沒有、但製造機一批就做得出來的東西時：派一個有空的人
  （不在救命／救船工作、崗位或損管上），用 10 秒內沒有玩家碰過的製造機，只做那一樣：「船上沒有[item]，[patient]等著用，我去做！」。
  做好由能治療的人從製造機取出。血袋永遠不這樣做。
- **撤離時帶著傷患**（`<CareFixes evaccarry>`）：正在拖人的 bot 用拖人的速度算撤離時間，所以會提早走；拖著也來得及走出房間就帶著一起撤：
  「機艙快撐不住了，我帶著 Lindy 一起撤！」。只是在原地治療、手上抓著病人的 bot 不算在拖人，照舊先撤。
- **你看不到的內部整理**：醫療補丁從 24 個併成 15 個，行為不變（伺服器 98 → 89）；選藥結果在同一遊戲秒內快取；醫療回報一步只算一個病症
  （重傷患不再讓畫面卡一下）；擔架併進送病床的拖運；開始讀 Neurotrauma 轉接宣告的別名和能力（現在結果一樣）。

### 開關（預設值；false＝2.22.5）
- `<CareFixes careplan="true" explicitstakes="true" rescueboard="true" outsideretry="false" coverwait="60" evaccarry="true"
  craftincrisis="true">`，都立刻生效。
- `outsideretry` 和 `coverwait` 只在 `rescueboard` 開時有用；`craftincrisis` 也需要 `rescueboard`，關掉 `craftincrisis` 時平時做藥也回到舊的挑人。
- 設定視窗裡 `craftincrisis` 在「醫療」分頁（功能），其他在「進階」分頁。

### F3 要看的
- `[CWP 急救] <病人> … → 計畫：<步驟>；<bot> 去`；有生命危險時橘字 `<病人> 沒人治：<原因>（來源：…）`（沒有生命危險的寫成細節）。
- `[CWP 急救] <病人> 的延後治療：<步驟> → <bot> 去`、`… 的延後治療做完了：<步驟>`。
- `[CWP 出艙救援] <救援者> 放棄救 <病人>：<原因>`（每段等待一次）、換路、`水中小隊 <警衛> 已出發，一起出去`。
- `[CWP 醫藥] …：<bot> 做 1 批 <藥>（擋住 <病人> 的救命治療；…）`、`<bot> 去<製造機>取出 <藥>`，紅字 `危機做藥不合規則`（不該出現）。
- `[CWP 撤離] <bot>：拖著 <病人> …`，紅字 `放下 … 原本來得及（自檢 撤離 (a)）`（不該出現）。
- 回合結算：醫療（`病人 N、計畫 M、死信 d（最常見原因：…）｜做藥（危機中）k｜延後治療 x（完成 y）｜選藥快取命中 h%`）、
  出艙救援（`N 次，帶回 a、換路 r、等掩護 w、放棄 g；沉默放棄 0`），撤離那行多了 `帶著傷患撤 c、放下傷患 dp（來得及卻放下 0）`。
- RESULT 多了 `care_patients care_plans care_dead care_craft_crisis care_deferred care_memo_hit out_retry out_giveup out_silent
  evac_kept evac_dropped_intime`。
- `cwp_board check`：醫藥 (a)–(j)、出艙救援 (a)–(c)、撤離 (a)；有問題才印。

### 已知問題和估計
- 估計（程式裡標 APPROX，列在 ARCHITECTURE）：**A41** 只看生命趨勢的死亡預測 q 0.7；**A42** 沒有預測的 NT 急症給 60 秒、q 0.5；**A43** 技能換算成
  平均重來次數，成功率最低算 0.25；**A44** 計畫的技能門檻取最重病症的最佳藥；**A45** 沒有時限的延後治療是平靜時的休息層 30 點；**A46** 傷患事故的
  時間；**A47** 做出缺的藥算救命的一半；**A48** 拖人速度照原版拖人的限制；**A49** 分好幾格做的醫療回報可能混到兩個時間點；**A50** `coverwait` 60 秒；
  **A51** 選藥快取最多一遊戲秒；**A52** 急救判定快取；**A53**–**A57** 出艙救援的兩段路、出口排序、送空氣時限、裝備秒數、巡房偏好換成秒數；
  審查新增：**A58** 計畫的「規則」原因是哨站規則，「不知道」來自評估，被固定（休眠袋）或沒人知道的傷患沒有計畫；**A59** 救治退讓的救命底線晚一次求解才放行；
  **A60** 危機做好的藥最多在製作時間 ×1.5＋120 秒內派人取出；**A61** 延後治療只在原版急救會收這個病人時才派（每 10 秒問一次）；**A62** 出艙救援的
  安靜放棄持續到那段等待解除為止。
- 結案：**A28**（醫療回報一步一個病症）和 **A38**（戰鬥關門的回報直接讀 BattleDoors 自己的清單）。2.22.3 的「撤離會把傷患丟下」已修好（`evaccarry`）。
- 留到以後（記在路線圖）：手術自己挑主刀（2.22.9）；畫皮解藥（不在 2.22.6 的清單）；R23 的舊路徑標記要等舊路徑刪掉（2.22.9）；骨折、出血、器官的判斷讀
  轉接別名，手術和檢傷的判斷改問 `Capabilities`（2.22.7；現在只有心跳停止和血型的判斷這樣做）；沒有補丁的模組的 `Modules.Patched`、每段舊程式一筆綁定紀錄
  （2.22.10）；抽血目標的合併（AIObjectiveDrawBlood 的模式、AIObjectiveBloodTest、AIObjectiveDose）照刪減順序第一項刪掉了。
- DivingGear 自己開始的穿潛水衣行程（優先度 59.6）還是可能蓋過正在拖的傷患，和 2.22.5 一樣。
- 合併後的醫療補丁有一個綁不上（原版改名）時，那個方法上的每段舊程式會一起關掉（以前只關那個模組的）。綁定報告在「醫療補丁」下算 8 筆，不是原本各模組的 17 筆。
- 還沒在遊戲裡看過：真的傷患時的計畫和單一原因、交火中工作板挑的救治、出艙換路和掩護、危機做藥、帶著傷患撤離。
- 刻意和規格不同的地方：
  - D-6.12：補庫存的抽血和驗血型只在平靜時；傷患急需的抽血保留 2.22.5 的限制（被登艦時不做），`rescueboard` 開時也在戰鬥、進水、棄船、附近有敵船時不做，
    但死信不擋（那個病人自己的死信會擋住能結束它的抽血）；
  - 只有醫官補給搬到工作板；接手、補給、彈藥、清路、電池這些差事照 2.22.5；
  - 「抬人」工作仍由協作的擔架掃描發布（目的地是協作決定的），只由工作板指派；
  - 「抬人」的評估只算走到病人身邊的時間，拖的部分對每個 bot 都算 WorkCarry（A48）；
  - 危機做藥會接手還沒做完的平常做藥（「危機做藥優先」），不算失敗；
  - 計畫的「規則」原因是哨站規則，「不知道」從評估讀（A58）；被固定或沒人知道的傷患沒有治療工作，所以沒有計畫；
  - 不是工作板發的出艙救援，原因的文字由那條路徑自己寫（`OutsideRescue.Status`）。

### 給開發者
- 新增：`CarePlan`（Medical/Plan：步驟、原因、延後治療、說話、自檢）、`CareStakes`、`CareStep`／`CareBlock`、`Patients.Appraise`（Treat／Carry／SeekCare
  的評估）、`Casualty.Feed`（IncidentKind.Casualty）、`RescueRunMachine` 和 `OutsideRescue.Board/Grant/Ends`、`BuddyAid.Board`、`Rounds.Board`、
  `Teamwork.Board`、`MedicalCrafting.Crisis/CrisisJob`、`BloodBank.Board`、`BloodTypes.Board`、`SuitRun.EvacCarry`、`RescuePatches`／`TreatPatches`
  （模組「醫療補丁」）、`MemoSuitable`、`RescueGate.AllowsCached`、`MedicalKnowledge.ConceptSet/HasBloodTypes`、`FailMemory.LongestLeft`、
  `ShipMode.EnemyOpen`、`Leases.AllInto`。
- 合併規則：每個原版方法只有一個 CWP 補丁；每段舊程式照原本的順序、只在原本的模組開著時執行（`RescuePatches.OwnerOn`：沒有補丁的模組看
  `!Modules.Gated`，其他看 `Modules.Patched`）。醫藥 (c) 會抓到夾進合併優先範圍的別人的補丁。
- `rescueboard` 開時，醫療的暫停改記在 `FailMemory`，各用病人 Treat 鍵的一個子鍵（1 急救不空轉的暫停、2 拿東西失敗、3 救治退讓），租約核心不會被它們擋住。
- 棘輪（只降不升）：R17 201、R29 173、R33 0（新：沒標記的醫療自己挑人）；R19 仍是 12（選藥快取的五個方法在熱路徑清單上）。
- 伺服器版 `inspect.ps1 compare`，每次合併：C0 → K2 244、K2 → K4 148、K4 → K3 333、K3 → K1 239 個差異（C0 → 整合 955：消失 41、新增 770、改變 144；
  每個差異都在新開關後面）；整合 → 審查 124（消失 6、新增 58、改變 60）。
- REFERENCES R64–R79。

### 審查修正（同樣的開關）
- **治療計畫**：別的玩家正在治的玩家（或身邊已有 bot、只是還沒拿到租約）算有人在處理，計畫、F3 和傷患事故說法一致，不會有人在無線電說「沒人能過去」；
  care.nobody 改說簡短、照語言的原因（新的 `care.why.*`），不說內部原因；不知道有人受傷或只是排在後面時不說；由 bot 說（不會選到玩家醫官），真的說出口
  才佔掉那一分鐘；橘字「沒人治」只給有生命危險的計畫，回合的「最常見原因」每張計畫每種只算一次；有生命危險的計畫只列救命病症缺的藥，危機做藥不會在病人
  死於心包填塞時去做石膏；原因有快取（不再每秒組字串）；出艙原因由計畫依救援狀態組成。
- **延後治療**：只有某個 bot 的原版急救會收這個病人時才派；那一步消失才算做完，沒改變什麼的探視在病況改變前不再派。
- **救治退讓**：記在自己的子鍵，唯一能救的人剛被退讓時，救命底線又會放行（2.21.1 的保證）；租約核心不再拒絕他。
- **血**：血型相關判斷改問 `NtBridge.Present || Capabilities.Has(BloodTypes)`，`cwp_board legacy` 或 `<Integrations neurotrauma="false">` 不會再關掉
  輸血；附近有敵船時也不做急需的抽血。
- **出艙救援**：等待和出發用同一個敵人距離（不再每秒來回跳），等待時間跨回合累計，`coverwait` 會用完；掩護那行每個警衛只說一次，有掩護的救援者
  不會在 8 公尺被中止；因威脅中止不再讓唯一穿潛水衣的人 60 秒不能去；在氣閘短暫鬆手不會把傷患丟在沒安頓的房間就算完成；放棄時說出真的出去的人；
  掩護自檢 (b) 檢查水中小隊，不是檢查有沒有原因字串；等掩護那句由這次的救援者說；工作板關掉工作時救援行動會取消；只因砲塔射線在等的也在 `coverwait` 放棄，只說一次（見下方第二次複查）。
- **互助**：被叫去別的工作的幫手保留開門的請求（不再誤報失敗、不再暫停 30 秒）；只有沒有任何 bot 能帶裝備時才說「船上沒有」。
- **危機做藥**：從開始的那一批發取出工作，直到取走；只有能治療的人取出（藥才會在能用的人手上）；「正在做」是指有製造機在做，不再看平常做藥的重試表；
  租約規則和自檢看同一組租約。
- **撤離帶著傷患**：只有倒地的病人、而且路真的走出房間才算，路程照爬梯和游泳加權；原地治療不算拖人。
- **文件和設定**：`coverwait` 有說明；outsideretry、coverwait、craftincrisis 寫明需要 `rescueboard`；Cooldowns 和 FailMemory 的說明列出醫療的暫停；
  戰鬥關門的回報讀 BattleDoors 自己的清單（A38 結案）。
- 沒改，原因：拖人對房間時限的餘裕照規格維持 0（撤離本來就提早 `evacmargin` 開始，再加餘裕會讓每次一開始就放下傷患）。

### 第二次複查（同樣的開關）
- **救治退讓和救命底線**：底線看上一次求解的結果，不管兩次求解隔多久（`events` 開時最多隔 `solvemax` 秒），唯一能救垂死病人的人被退讓後，
  下一次求解就放行；已經拿著這個病人救治工作的人不會被退讓擋掉，底線關上時不會在半路丟掉工作。
- **怪物附近的出艙救援**：病人在失血時，派出去的救援者用跟等待一樣的距離中止（5 公尺，不是 8 公尺）；因威脅中止後要等怪物離開 8 公尺外才再出發，
  不會再每兩秒派出去、叫回來、又派出去。
- **砲塔射線上的出艙救援**：只因砲塔射線在等，也在 `coverwait` 放棄，說「等不到開火停下」一次；射線還在時，之後的救援安靜地等、安靜地放棄。
  不會再有誤報的「等掩護 已 N 秒」自檢行。
- **回合行**：安靜的出艙救援後來真的出去了，也算一次（「n 次」不再少於結束的次數）。
- **搬運**：工作板派了卻開始不了的搬運（別人已經抓著病人、沒有更好的地方）立刻放掉，計畫和傷患事故不會有幾秒顯示有人在搬。
- **說明**：治療計畫的例子改用船員名字。

### 第三次複查（同樣的開關）
- **怪物附近的出艙救援**：派出去的救援者又改回只要敵人離救援者或病人 8 公尺內就中止，不管 `hostilegap` 設多少、病人有沒有在失血
  （第二次複查把它縮成 5 公尺，`hostilegap` 設 0 時完全不中止）；中止後的等待照樣不會讓救援立刻又被派出去。
- **出艙救援的話**：安靜放棄之後，如果等待的原因換了（砲塔射線換成怪物，或換了另一種怪物），會重新說一次，放棄時也會說。
  無線電裡放棄的原因改成說話語言的短句（英文、繁中、簡中），詳細原因留在記錄裡。
- **延後治療那句話**：英文和簡中改說「之前延後的治療」，不再夾著 medical.xml 的繁中步驟名稱。
- **治療計畫的原因**：計畫的卡住原因和缺藥清單讀最近一次求解的統計，不管求解隔多久，平靜時 F3 不會在「還沒有人接」和「缺藥」之間來回跳。
- **搬運**：一回合內擔架三次都做不出來後，這回合剩下的時間改回舊的挑人方式，不會再每秒派了又放。

### 第四次複查（同樣的開關）
- **氣閘附近的出艙救援**：救援者因為怪物靠近「自己」（不是病人）而中止後，不會再立刻被派出去：只要有敵人還在救援者放手的地方 8 公尺內，
  救援就繼續等，等滿 `coverwait` 後說一句放棄，不會再派出去、中止、又派出去一直循環。
- **出艙救援的等待**：等掩護的距離不會小於 8 公尺的中止距離，病人在失血時也一樣（失血仍會把等待從 `hostilegap` 縮短，最短到 8 公尺）；
  記錄不會再先寫「附近沒有敵人」接著又等敵人。
- **出艙救援的話**：安靜的後續等待，只要當初等的那隻怪物還在附近就保持安靜，不管現在哪一隻最近；那隻離開、換另一隻擋著時才重新說
  （同種的兩隻算兩隻）。
- **治療計畫的原因**：計畫不會再讀到上一回合留下的統計。
- **回合中打開 `rescueboard`**：舊路徑標成「沒人能接」的救治或抬人工作會解除，工作板會替那個病人派救治和搬運；如果還有被擋著的，
  `cwp_board check` 的醫藥 (j) 會說出來。

### 第五次複查（同樣的開關）
- **氣閘附近的出艙救援**：只因救援者上次放手的地方有怪物（病人附近沒有）而在等時，不會再觸發出艙救援 (b) 自檢、也不會說「水中小隊還沒有人去」
  （水中小隊掩護的是病人附近，不是出口）。記錄、放棄原因和治療計畫會註明距離是從那個地方算的（「…，在上次放手的地方」），不是離病人。
- **怪物離開後的出艙救援**：那個地方沒有敵人了或等待解除，就不再記著它，而且它跟著船移動；之後有怪物經過舊位置，不會再把救援送回等待、幾秒內就放棄。
- **工作板上的巡房**：原版重排醫官的自主工作時（某件工作失敗後、或最後一個命令被取消後），巡房不會再以「醫官被叫走了」結束、也不會讓醫官被暫停接巡房；
  這一輪收掉，還沒看的人下一輪馬上可以開始巡。

### 第六次複查（同樣的開關）
- **氣閘附近的出艙救援**：怪物要離病人、或離上次救援者放手的地方 11 公尺（不是 8 公尺）以上，救援才會再出發；在 8 公尺附近繞的怪物不會再讓救援者
  一直出去又退回來。安靜的後續等待，只要那裡的怪物還在就記著那個地方，即使有另一隻離病人更近。
- **出艙救援自檢**：等的是水中小隊不會處理的怪物（Swarmfeeder 之類的弱怪、船內的入侵者、Boarding 或增援沒開）時，出艙救援 (b) 不會再變紅，
  也不會說「水中小隊還沒有人去」。
- **命令取消後的出艙救援**：原版重排救援者的工作時，不會再把他當成失敗、一分鐘內不讓他去救同一個人。

### 第七次複查（同樣的開關）
- **帶回途中的出艙救援**：抓著病人的救援者倒下或在怪物附近鬆手時，要等怪物離病人、也離救援者放手的地方 11 公尺以上，才會再派人出去；
  以前會每秒派一個人出去又叫回來。這樣等到時間用完而放棄時，原因會寫出是哪隻怪物。
- **巡房**：巡房中被打倒的醫官，這一輪會以「醫官被叫走了：倒下了」結束，下一輪照常隔一段時間再開始。

### 第八次複查（同樣的開關）
- **救援者被怪物打倒**：出艙途中的救援者在怪物 11 公尺內倒下時，救援回到等掩護，並記住他倒下的地方；以前會立刻再派下一個人走同一條路出去。
  因為怪物而沒人把病人帶回時，狀態和計畫會寫出是哪隻怪物。
- **帶回途中等不到掩護而放棄**：同一隻怪物還在時，接下來的救援保持安靜，也記得救援者放手的地方，和等掩護時放棄一樣（不會再說一次等待和放棄）。

### 整併（同樣的開關）
- **出艙救援每一步用同一套規則**：救援者在怪物附近被叫走（原版、命令或危險監看，不只是被打倒）時，救援也會回到等掩護並記住放手的地方；怪物回來的那一秒不會再派人出去；
  病人自己起來、被別人帶回或死亡時，安靜的後續救援就結束，之後再倒下會重新說出來。

## [2.22.5] - 2026-12-18

回到備戰。在船外被圍的玩家、或倒在船外的任何人，由工作板派武裝增援，風險上限和登敵船一樣。每個破洞、火災、敵船戰鬥結束後都有收尾清單：
重開船員關的門、再巡一次被打到的房間、收好潛水衣、放回滅火器，做完時船員會說回到備戰。線索交給工作板派人查看，潛水衣有收好的期限，
出港檢查列出狀況偏低的引擎、壓艙泵、聲納。2.22.4 順延的也補上了：陪同與顧爐的狀態鏡像、名冊裡沒合併的位元。D2 還沒達成
（2.22.2 以後還沒有玩過的回合），所以舊的損管路徑 P1／P2 仍留在開關後面。**玩家只被計算，從不被指派；你的命令永遠優先。**

每一項都有自己的開關（預設值見下），**`cwp_board legacy` 照樣讓整個回合回到 2.20.7**（那行也列出 2.22.5 的開關）。

**測試：只做了離線檢查，從沒在遊戲裡跑過。** 四個工作包平行開發、整合，然後整體一輪審查（見「審查修正」）。check-all：對遊戲
1.15.40.0 和 LuaCs 1.0.125 編四份（伺服器和玩家端）、綁定檢查（伺服器 274 型別、1468 成員；玩家端 307 型別、1561 成員；都沒缺）、
補丁全部找到（伺服器 98、玩家端 99）、兩份的結構、lint 和棘輪、CWP100–CWP103／CWP200、XML、設定鍵清單和三種語言的名稱（739 個鍵，
沒有孤兒）、digest 自測、重播工具編譯、狀態機檢查器（`MACHINES specs=11 states=72 edges=223 problems=0`）、HarmonyX 版本、A4、A8、A10
搜尋（`wraps=7/7`）。伺服器版用 `inspect.ps1 compare` 和 2.22.4 比過（見「給開發者」）。

### 你會注意到的
- **船外增援走工作板**（`<IncidentFixes waterparty waterrange>`）：在船外（開放水域、殘骸、遺跡）的玩家，或倒在船外的任何人，30 公尺內
  有敵人時，工作板發一份登艦工作：怪物照原版的戰鬥力換算（Crawler 約一個武裝的人，Hammerhead 約三個），扣掉在外面和他一起、有武器的船員
  （你手上有武器也算）。有人倒下一定發。去的人自身風險有上限，和登艦一樣，不會派人去送死。沒人能去時 bot 會說
  「[player]，船上派不出人去支援你（原因），先往船上撤！」。敵船開火時不准出艙，已經出去的人叫回來，正把倒下的人拖回船的警衛除外。
  `<Escort keepaboard>` 的人照樣留在船上。舊的增援規則只在旁邊比對（「舊規則/工作板不同」）。
- **收尾清單**（`<IncidentFixes recovery recoverydeadline>`）：破洞、火災或敵船戰鬥控制住、船也安靜了（航行、警戒或靠港）以後，列一張清單：
  - 破洞：重開船員關的門、再巡被打到的房間、收好潛水衣；回報焊槍燃料、氧氣瓶、電池；
  - 火災：重開防火門、滅火器放回架上、巡房間、收好潛水衣；
  - 敵船：補彈、護甲換回、巡被打到的房間、收好潛水衣；回報破洞、抽水、傷員、可拾回的東西（取代戰後的「[CWP 戰後]」那行）。

  一有新事故清單就立刻暫停。全部做完時 F3 印「[CWP 收尾] 破洞 機艙 → 門 3/3、巡查 2/2、潛水衣 5/5 → 完成（用時 N 秒）」，bot 說
  「機艙破洞收尾完成，回到備戰。」（只在平靜時）。超過 `recoverydeadline`（600 秒）算逾時，但仍繼續做；再過 600 秒才放棄，用紅字寫出卡在哪一項。
  收尾除了重開門不自己派工：待辦的項目把同類的既有工作往前排。
- **重開門**（`<IncidentFixes recoverydoors>`）：只開船員關的門（進水門、火災門、撤離時工作板關的門），而且兩邊水都低於 5%、沒有火、
  沒有規則還要它關著、不是通往船外的門、氣閘或濕艙、關門後沒有玩家動過、門邊也沒有玩家。bot 說「[room]那邊乾了，我去把[door]打開。」，
  火災門說「[room]的火滅了，我去把[door]打開。」。
- **線索查看走工作板**（`<IncidentFixes survey cluehorizon>`）：煙、敲擊聲、爆炸聲保留 600 秒（原本 120 秒），是工作板的工作；平常是雜事，
  只有開著的破洞旁邊的敲擊或爆炸聲優先（可能是第二個洞）。事故後巡視先走被打到的房間。
- **潛水衣期限**（`<ShipFixes suitdeadline suitminutes>`）：事故穿上的潛水衣在船安靜後 5 分鐘內收好；超過就放最近有空位的櫃子。你身上的不會動。
- **出港裝置**（`<ShipFixes readydevices>`）：出港檢查列出低於整修門檻（95%）的引擎、壓艙泵、聲納，每次靠港 bot 說一次。
- **鏡像**（`<MachineFixes mirrors>`）：陪同目標的階段和反應爐看守的狀態當成唯讀的狀態機記錄；不合法的轉移印問題行。

### 開關（預設值；false＝2.22.4）
- `<IncidentFixes waterparty="true" waterrange="30" recovery="true" recoverydeadline="600" recoverydoors="true"
  survey="true" cluehorizon="600">`；`recoverydeadline` 和 `cluehorizon` 下一回合生效。
- `<ShipFixes suitdeadline="true" suitminutes="5" readydevices="true">`。
- `<MachineFixes mirrors="true">` 現在有作用了。
- 包裝沒有開關（設計上行為不變）。

### F3 要看的
- `[CWP 登艦] <名字> 在水中（敵人：…，q …）→ <bot> 跟出去（自身風險 …，上限 …）` 和 `… 派不出人：<原因>`。
- `[CWP 收尾] <事故>：等事故穩定 → 收尾中（清單：…）`、`→ 完成（用時 N 秒）`、紅字 `逾時放棄：<項目>（原因）`；細節 `重開 <門>（<bot>）`。
- `[CWP 查看] 線索 <線索>@<房間> → 派 <bot> 查看`／`… 過期（N 秒沒人去看：原因）`。
- `[CWP 潛水衣] 平息 5 分鐘：還有 n 件沒收 → 改放最近的櫃子`。
- `[CWP 狀態] 鏡像不合法的轉移`（不應該出現）。
- 回合行：開放水域（求援、有人去、死信和最常見的理由、和舊規則不同、舊增援自己派：0）、收尾（事故、完成、逾時放棄、進行中、最常卡的項目、
  重開門、玩家動過略過）、查看（線索、看過、過期、事故後先巡），狀態機多「鏡像 不合法轉移 m、同時超過觀察時限最多 h」。
- RESULT 多了 `water_cover water_nobody water_diff recov_done recov_overdue recov_doors clue_expired mirror_illegal mirror_late`。
- `cwp_board check` 多三組：開放水域、收尾、查看；狀態機組多一行鏡像（規格 11/11）。

### 已知問題和估計
- 估計（程式裡標 APPROX，列在 ARCHITECTURE）：**A29** waterrange 內的威脅算已知；**A30** 游出去當直線；**A31** 船外有武器的人權重 0.3、
  危險 0.05；**A32** 船務層查看的利害；**A33** 電池低於 50% 才回報；**A34** 怪物照原版戰鬥力；**A35** 「留在船上」那句只算一次；
  **A36** 只有船外的船員抵銷威脅；**A37** 直接從進行中消失的破洞或火災也開清單；**A38** 敵船清單的門回報數門控紀錄沒有的關門；
  **A39**（審查）keepaboard 留下的名額在解題前排好；**A40**（審查）玩家拿著不放回的滅火器算放回。
- 沒做、已記在路線圖：`BattleDoors.KeptShut` 唯讀清單（A38，2.22.6）；keepaboard 改成工作板內的名額預算（A39，2.22.9）；`water.why.*` 台詞
  和把 `Recovery.Tick` 搬到 `App/Wiring.cs`（2.22.10）。IL 比對沒辦法把新開關關掉，所以 A1「新開關全關」的證明留給遊戲裡的
  `cwp_board legacy` 回合。
- 焊槍燃料、電池、手動的反應爐只回報（2.22.7 才有人補焊料，反應爐單一負責人在 2.22.8）。
- 遊戲裡還沒看過：真的怪物和玩家時的水中工作、真的破洞和火災後的清單、有玩家在旁邊時重開門、模組潛水衣的期限、相位 4 和 6 新工作的耗時。
- 刻意和規格不同的地方：
  - 事故又起時，活著的清單裡已完成的關卡（巡查、潛水衣、滅火器）重新確認，不再一直算完成（審查 recovery-3），第二場火也會再檢查；
  - 查看：只有開著的破洞旁的敲擊或爆炸聲是船務層（照中文摘要的說法；§3.4 也允許任何敲擊聲）（審查 survey-3）；
  - 線索狀態機放在 `Investigation.Board`，不在 `Awareness.Clues`（Awareness 屬於 Crew 層，不能持有 Board 的追蹤器）；改了
    `cluehorizon` 會重建追蹤器並帶著每份的狀態；
  - `StowDeadline` 涵蓋收尾在等的、bot 穿著的每一件潛水衣，不只發現後才穿的；「改給另一個 bot 收」對穿在身上的潛水衣做不到；
  - 各領域的 Recover 格子數開著的清單；自檢「查看」(a) 接受只在工作板上的一般查看；出港裝置那行是整備清單的問題，前綴「整修：」，每次靠港說一次；
  - `DoorControl.Release` 保留關門紀錄並標成已放開，直到看到門開了（按失敗時清單仍知道這扇門）；
  - `CwpRetreat`／`CwpGoHold` 沒有 `Reset`（基底重設會讓走路早一格開始）；`CwpRetreat.CloseEnough` 預設是原版的 0（LeaveHazard 保留 40）；
    陪同鏡像從 Prepare（目標的第一個階段）開始；顧爐鏡像的 Near 是平時狀態；
  - 舊的增援迴圈只在 `Boarding.Water.Live` 成立時跳過（waterparty、boarding、工作板管登艦、伺服器）；boarding 關著時仍由舊觸發派人。

### 給開發者
- 新增：`Boarding.Water`（第二個登艦發布者、`Boarding.WaterWay`、`WaterLines`）、`HazardMap.HostileOutside`；`RecoveryMachine`、
  `RecoveryBook`（清單、行）、`Recovery`（項目、檢查、門、電力、行）；`ClueMachine` 和 `Investigation.Board`；`DivingGear.StowDeadline/WornSince`；
  `Readiness.Devices`；`Mirrors`、`EscortMirror`、`WardenMirror`；`MemberRow` 的 `MemberBits`；`CwpRetreat`、`CwpGoHold`；
  `Upkeep.InsertFirst/Visited/Surveyable`。
- check-all 強制包裝（`$WrapsEnforced`，A4 `wraps=7/7`）。`tools/hotpaths.txt` 加了水中的 tick、收尾的 tick、影子比對、舊增援迴圈、查看的發布、
  重開門的發布；R19 維持 12。
- `inspect.ps1 compare`，伺服器版，a815f0f（2.22.4）→ 這一版：`differences=987 (gone 6, new 858, shape 14, changed 109)`。消失：舊的
  `AIObjectiveCloseDoor` 建構子（多了 `open` 參數）、`BotStates.Read(bot)`（改讀名冊的列）、`DivingGear.StowFailed`、`Escort.Parties()`（改成影子的）、
  `Extinguishers.PickBot`、舊的 `MemberRow` 建構子（位元）。形狀：七個包裝的目標和兩個基底、`AIObjectiveFuelWatch.State`（鏡像的掛點）。
  依工作包的變更：船外（Boarding 11、Escort 4、HazardMap 2）、收尾和門（DoorControl 6、AIObjectiveCloseDoor 4、Extinguishers 4、DivingGear 2、
  Doorways 1）、查看（Investigation 5、Awareness 4）、包裝和鏡像（七個目標、AIObjectiveEscort、AIObjectiveFuelWatch、BotStates）、接線
  （BoardKinds、ModuleList、MachineCatalog、Fixes、LogAreas、各領域、DevTest）。C0 → 整合、K3 → 整合的比對在合併提交 ead1777；
  兩者的差異都不碰包裝的類別。
- REFERENCES R48–R63（原版的目標過濾和危險尺度、收尾的實務、`FindSuitableContainer`、壓艙泵的判斷、`AIObjective`／`AIObjectiveGoTo`、
  濕艙和重生穿梭艇）。

### 審查修正（同樣的開關）
- **船外：**
  - 已經在外面、正把倒下的人拖回船的警衛，敵船開火時不再被放掉，StayInside 也放行這種救人（2.22.4 本來就會救）；新的出艙照樣擋；
  - keepaboard 留下的名額先給有人接得到的位置（然後是每個人的第一個名額、再來是威脅高的），擋在砲塔射線上或在 Moloch 旁邊的人
    不再佔掉接得到的人唯一的名額；
  - 船外敵人項不算敵船房間裡的敵人（房間自己的敵人項已經算了），登敵船的風險和 2.22.4 一樣；
  - 需要消失後保留的 10 秒裡，沒人拿的位置收回（「不需要再派人」）；
  - 只有真的要派新的人出去時才讀（和問）砲手的射線；
  - 影子比對看工作板的任何回應，包括敵船那邊的（`water_diff` 不再把登艦戰算進去）；
  - 重生穿梭艇裡的玩家不算水中要救的人。
- **收尾：**
  - 只有新的「控制住」才開清單，完成或放棄的清單不會在事故還在「結束」時每幾秒重開一次（附近漂著的敵船 10 分鐘會完成約 60 次）；
  - 巡查項目待辦時每 15 秒再問一次巡視（原本問一次被接受後 60 秒就丟掉）；巡視永遠走不到的房間（壓載艙、氣閘這種濕艙，或沒有路點）
    略過「巡查到不了的房間」，不再卡住清單；
  - 被戰鬥打斷的時間累計、不重算期限，逾時每張清單只算一次；
  - 事故又起時已完成的關卡重新確認（見「刻意不同」）；
  - 每次檢查都更新潛水衣期限，第二件事故穿上的潛水衣也有期限；
  - 滅火器項目把玩家拿著不放回的那支算放回，滅火器整備關閉時略過；
  - 門只在 bot 自己按開時才算重開（你自己開的門不算，自檢也不再報），玩家最後碰門的時間從按下那刻算；
  - 開門那句說對房間：火災門說燒過的房間（新台詞 `recovery.door.fire`），撤離關的門說水多的那邊；
  - 每扇門的重開工作只建一次再更新（不再每秒配置），和線索查看一起放在新的效能欄「收尾工作」，並列入熱路徑清單。
  - 複查 2：清單被打斷後再開始，不會再出現假的紅色「I2 收尾」行（累計的時間不會讓狀態超過自己的時限）；巡查只替有空的人現在進得去的房間
    再問巡視，還在淹水的隔壁房間不會再引來一輪接一輪的提早巡視，被打斷後也會再問；同一回合巡查兩次的房間兩次都寫進日誌；上一張清單還顯示
    「完成」時事故又被控制，會開新清單；剩下的裝填器沒有滿的備用彈藥箱時，補彈關卡略過「n 座沒有可換的滿箱」（打光備用彈後不再逾時放棄）；
    潛水衣關卡不再等刻意留著的潛水衣（受傷、下崗、昏迷、缺氧的 bot，或回不去的哨站潛水衣）；收尾時補滅火器只比設定高一個優先度級距，
    不再加上工作板點數（不會再把 bot 從修理上拉走）。
  - 複查 3：補彈關卡要在 4 分鐘內都沒有裝填器補得到、補彈手也沒事做，才因缺彈略過（正在做彈藥箱、補滿或合併殘彈時會繼續等），
    不會再在補彈手還在補的時候就說「收尾完成，回到備戰」；這個略過在敵人回來或下一場戰鬥的清單開始時會再確認；
    提早巡視交給進得去那些房間的人（不會交給被自己的危險擋在外面的人）。
  - 複查 4：只有替「有裝填器缺彈的那種彈藥」做事（做、補滿、合併或收取它的彈藥箱）才讓補彈關卡繼續等，回收別種空箱不會再讓清單逾時；
    等待最多是 recoverydeadline 的一半，被打斷後再問、缺彈情況沒變就立刻略過；補彈、護甲、潛水衣關卡在被打斷後、或別的事故清單接手時
    會再確認，後來的戰鬥打空裝填器時不會再說「回到備戰」。船外：在敵船上、而敵船事故還沒由登艦支援接手（剛發現、沒人手、已指派但砲塔
    沒開火，或 enemyvessel 關閉）的玩家，會照 2.22.4 再派增援（開放水域回合行記「敵船空檔舊規則派」）；在沉船、遺跡或前哨房間裡的
    船外支援者，用他自己的潛水衣和氧氣瓶判讀那個房間，那裡致命時會觸發風險撤退。
  - 複查 5：倒在敵船上、已經有拖出工作（敵船開火時暫停）的玩家，不會再被舊規則越過暫停派增援；敵船空檔派的增援和船外支援
    不再把對方正要出艙的人算成還在船上，keepaboard 守得住；補彈關卡的缺彈略過在裝填器有變化（平靜時補滿）後就忘掉，
    之後戰鬥打空的裝填器會重新完整等待；沒人能去的線索查看只記一次，不再算危機（不壓無線電聊天、不擋敵船收尾）。
- **包裝和鏡像：** `CwpGoHold.GoToward` 照原樣傳完成處理：StandBy 和 EscortReach 照舊移掉 go-to，TestGo 保留它重複的 go-to
  （重複的 go-to 會經由 `IsDoneFollowing` 完成；R62 和 VANILLA-NOTES 已更正）。鏡像的不合法寫入和同時超過時限的最多數量寫進狀態機回合行和 RESULT。
- **設定說明：** recoverydeadline 的說明和新的描述寫明到期算逾時、再 600 秒才放棄、下一回合生效；waterparty 的描述寫明需要 boarding 和工作板管登艦。
- **文件：** 版本 2.22.5；ARCHITECTURE（仲裁一節的船外發布者、船外收尾和鏡像一節、十一份規格、A39–A40）；設計文件的「善後」欄、2.22.5 列、
  D-5.6／D-5.7；TESTING 的 2.22.5 要看的行；VANILLA-NOTES；REFERENCES 更正 R62、新增 R63；工作包筆記（NOTES-K1..K4）併進文件後刪除。

## [2.22.4] - 2026-12-18

狀態機上線。整艘船有一個狀態（L0），每個 bot 有一個狀態（L3，只會比以前更嚴），每次租約狀態的寫入都照它的表檢查（L2），破洞和火災
像敵船一樣變成追蹤中的事故。CWP 每秒的工作由畫格驅動分散到伺服器的每一格，一格最多 6 毫秒。2.17.1 的「據點」損管路徑（P0）刪除；
後來的兩條舊路（P1、P2）留在開關後面並計數，因為 D2 還沒達成（2.22.2 以後還沒有玩過的回合）。**玩家只被計算，從不被指派；你的命令
永遠優先**：照你命令做事的 bot 只會問。

每一項都有自己的開關（預設值見下），**`cwp_board legacy` 照樣讓整個回合回到 2.20.7**（那行現在也列出 2.22.4 的開關）。

**測試：只做了靜態檢查，從沒在遊戲裡跑過。** 四個工作包平行做、整合，再對整體做兩輪審查（見「審查修正」）。check-all：用遊戲 1.15.40.0
和 LuaCs 1.0.125 編譯四次（伺服器和玩家端）、綁定檢查（伺服器 274 個型別、1465 個成員；玩家端 307 個型別、1558 個成員；都沒有缺）、
補丁都找得到（伺服器 98 個、玩家端 99 個）、兩種編譯的結構、lint 和棘輪、CWP100–CWP103／CWP200、XML、設定鍵和名稱（729 個鍵、三種語言、
沒有多出來的）、紀錄摘要自我測試、重播工具編譯、狀態機檢查器（`MACHINES specs=7 states=50 edges=152 problems=0`）、HarmonyX 版本、
A8 和 A10 的 grep。伺服器編譯跑過 `inspect.ps1 compare`（見「給開發者」）。

### 你會注意到的
- **整艘船一個狀態**（`<MachineFixes shipmode>`）：靠港、航行、警戒、戰鬥、進水、棄船。以前分開看各種旗標的三件事改由它回答：無線電要不要
  進危機模式（D7：閒聊停、有上限）、戰後的補彈和做藥能不能開始、基地能不能借人。火只算潛艇上的，破洞只算沒人寫明原因的（壓載艙
  「只影響浮力」、交給原版、沒有焊槍燃料都不算），所以靠港時壓載艙小漏水或基地房間著火，基地的工作照做。安靜 5 秒才往下降。舊旗標照樣算、
  照樣比較：「與舊旗標不一致」算的是和 2.22.3 真正不一樣的地方。
- **每個 bot 一個狀態**（`<MachineFixes botmachine leasemachine>`）：有空、工作中、照玩家命令、反射、不能工作、在哨站、在船外、倒地。工作板挑人前
  先問它，它只會在舊判斷說「有空」時說「等一下」（剛照完你的命令、剛逃生完或剛起來的人等 2–10 秒）。比舊判斷鬆是紅字，不應該出現。
- **照命令時問玩家**（`<MachineFixes orderask>`）：人命或船的工作快要沒人做，而唯一能去的 bot 正在照你的命令時，他問你一次：
  「[player]，[room]的[what]需要人，只有我走得開，但我還在照你的命令做。要我去嗎？」。他不會自己丟下命令；真的說出口才算一次。
- **破洞和火災事故**（`<IncidentFixes breach fire>`）：每個破洞的艙、每場火一件事故：發現、沒人管（附負責功能的原因）、已派、處理中、控制住、
  恢復、結束。真的沒人能去時，最近知道的 bot 在無線電說「[room]破了洞，現在沒人能去補（原因）！」／「[room]著火了，現在沒人能去滅（原因）！」；
  這句真的說出口之前，工作板照舊說「沒人走得開，誰能去？」。沒人派、沒說原因、又有人真的能去時，印紅字「沒人派也沒說原因（有空：…）」。
  焊槍燃料的庫存照焊工人數消耗（A25）。
- **戰鬥時的砲位和舵位**（`<BoardFixes poststakes>`）：戰鬥狀態下這兩個崗位算船的份量、有時鐘（領頭敵人的到達時間，沒有就 60 秒），
  有空的砲手不會被叫去做雜事。
- **畫格驅動**（`<RuntimeFixes slicer framecap slicedms phasebudget>`）：不再每秒一次做完一大串，而是分成 8 個相位，伺服器每格跑一個（物品快照、
  情勢、損管評估、火警與派工、全船領域和事故、工作板名冊、工作板求解、結果監看），各有預算；大掃描（物品、空罐、出航檢查、醫療回報）
  一步一步在每格剩下的時間裡跑，一格不超過 6 毫秒。某個相位連續 3 秒超過預算印橘字「[CWP 效能] 相位「…」連續 3 秒超過預算」。關掉＝2.22.3 的鏈。
- **放棄兩次的破洞**（`<DamageFixes leakmemory>`）：那個 bot 180 秒內交給別人，記在工作板的失敗記憶裡，他的補洞工作也一起等。關＝2.22.3 自己的表。
- **`<Dispatch enabled>` 退休**，和 P0 一起：設定檔還寫著時印一次「設定 Dispatch.enabled 已退休（2.17.1 據點路徑已刪除，可以從設定檔刪掉）」。

### 為什麼刪 P0、留下什麼
- P0 是 2.17.1 的「據點」順序，只在 `<Dispatch enabled="false">` 時用。你的三個回合紀錄（p1217、p1217b、p1217c）分別印了 94／125／139 行
  「[CWP 損管] 指派：」，這行只有 enabled 那條路才會印，也沒有設定檔蓋掉它，所以 P0 在實際玩過的回合裡從沒跑過。刪除（D1）；它的符號是棘輪 R31 = 0。
- P1（`<ActuatorFixes damage="false">`：Dispatch.Rank 抬升、A3 強修、A5/A6 權重、A2 派工那半）和 P2（`<BoardFixes damageboard="false">`：
  Dispatch 自己派）保留。回合行
  「損管舊路徑：P1 Rank 抬升 a 秒、A3 強修 b 秒、A5/A6 權重 c 秒、A2 派工 d 秒（A2 封洞安全 e 秒，仍在用）、P2 Dispatch 自己派 f 次、執行器退回 g 次｜工作板授予 h 次、P3 共用 i 秒」
  和 RESULT 的 `oldpath=a/…/i` 計數。同樣的決定點在預設路徑上也會跑，那時算「P3 共用」，不算 P1。預設下 a–d 和 f 應該是 0。D2（刪 P1／P2）
  在 2.22.9 依這些數字決定。

### 開關（預設值；false＝2.22.3）
- `<MachineFixes shipmode="true" botmachine="true" leasemachine="true" orderask="true" mirrors="true">`；`mirrors` 在 2.22.4 沒有作用
  （陪同和看守的鏡像沒有做；視窗裡也這樣寫）。
- `<IncidentFixes breach="true" fire="true">`。
- `<BoardFixes poststakes="true">`。
- `<RuntimeFixes slicer="true" framecap="6" slicedms="1" phasebudget="2" patchclock="false">`；`patchclock`（診斷用）下一回合開始時生效，視窗也這樣寫。
- `<DamageFixes leakmemory="true">`（審查時新增）。
- 退休：`<Dispatch enabled>`。

### F3 要看的
- `[CWP 船況] 船況：<原本> → <之後>（原因）`；細節行「與舊旗標不一致」。
- `[CWP 事故] 破洞 <房間>：開始 發現`、`→ 沒人管（原因）`、`→ 控制住`：重點行，每件最多 3 行；其他轉換是工作板細節（`cwp_log board detail`）。
  紅字「沒人派也沒說原因」是 bug，請傳回來。
- 橘字 `[CWP 效能] 相位「…」連續 3 秒超過預算`（I8）；`[CWP 名冊] 狀態機比舊判斷鬆`（不應該出現）；`[CWP 狀態] 不變式：…`（某次轉換違反不變式）。
- 回合行：效能（最慢畫格、超過 8 毫秒的格數、最慢的相位、退回舊路、過期）、船況（各狀態秒數、轉換、不一致）、名冊（等候擋下、不一致、
  比舊的鬆 0、照命令時問玩家 n）、狀態機（規格 7/7、違反、不合法租約轉移、逾時未報）、事故（破洞、火災、沒說原因的沒人管 0）、損管舊路徑。
- RESULT 多了 `frame_max frame_slow phase_max lazy board_avg board_max depart_max l3_looser mach_bad mach_inv lease_bad ship_diff
  inc_breach inc_fire inc_unexplained oldpath`；2.22.2 的 `phase_max` 改名 `world_max`。
- `cwp_board check` 多四組：效能、狀態機、事故、損管舊路徑。

### 已知問題和估計
- 估計（程式裡標 APPROX，列在 ARCHITECTURE）：**A20** 全船狀態安靜 5 秒才降、各狀態上限；**A21** 船員狀態機的停留時間；**A22** 事故的時限、
  恢復門檻和艙外焊工 300 像素；**A23** 崗位份量（船上人數 × 0.15／0.2、時鐘 60 秒）；**A24** 抽樣的補丁不算進畫格；**A25** 每個焊工每秒 0.5 點燃料；
  **A26** 物品快照大約晚 1 秒加上掃描、最多 10 秒；**A27** 畫格驅動下輪流的四個監看各 4 秒一次；**A28** 分段工作的一步不會被切開（醫療回報看一個
  Neurotrauma 傷患可能超過畫格上限幾毫秒）。
- 只有五個計時器用 `Cadence.Due` 的固定錯開（Armory、Husks、死亡監看、Gunnery、CombatGear）；127 個模組自己的計時器還沒錯開，2.22.10 再搬。
- 船員狀態機每秒重新問一次各項判斷，沒有直接讀名冊的列：列把倒地和不適合、命令和反射合在一起，狀態機需要分開。花的時間在效能那行
  （相位 工作板：名冊）；把分開的位元存進列裡排在 2.22.5。
- 陪同出艙和反應爐看守的鏡像（刪減項目 1）沒有做，排在 2.22.5。
- 還沒在遊戲裡看過：15 個 bot、78 個模組時各相位的實際時間、模組船上的全船狀態、大量破洞時的事故行、問玩家的措辭、海盜戰時的崗位份量。
- 刻意和規格不同的地方：船員狀態機多五條邊（在船外／在哨站 → 反射、倒地、不能工作），規則 7 需要；問玩家的句子用名詞（「[room]的[what]需要人」）；
  戰鬥的自檢也接受「敵船已派／交戰中」。

### 給開發者
- 新增：`Domain/Machines` 的狀態種類（定時、監看、保持、平時、結束）和 `MachineCatalog` 的靜態檢查器（check-all 的 `MACHINES`、
  `inspect.ps1 machines`）；`Tracked.Check` 轉換時的不變式；`ShipMode`、`ShipSignalSource`、`BotStates`、租約鏡像；`IncidentKind.Breach/Fire`
  和 `Breach.Feed`、`Fire.Feed`、`HazardIncidents`；`FrameDriver`、`Phases`、`Spread`、`Cadence.Due`；`OldPathMeter`。
- check-all 多了狀態機檢查器和 A10 文件檢查（兩種語言的 ARCHITECTURE 和設計文件都要提到 ShipMode、BotStates、破洞和火災事故、FrameDriver 和相位）。
- 棘輪：R17 202（原本 204）、R20 127、R22 424、R29 177（記下）、R30 0、R31 0。
- `inspect.ps1 compare`（伺服器編譯）：4ac993e（2.22.3）→ 合併 ebd465c：改 175、刪 17、新 888、形狀 2，都在四個工作包負責的類別裡；
  ebd465c → 這一版：改 65、刪 11、新 61、形狀 2，每一個都對到下面的審查修正。
- REFERENCES R36–R47（LuaCs think、伺服器迴圈、Nystrom 的遊戲迴圈、Jenkins `H`、`Structure.SetDamage`、焊槍燃料、`SubmarineInfo.IsOutpost`、
  Harel 狀態圖、遲滯、消防事故階段、`SortTimer`）。

### 審查修正（同樣的開關）
- **無線電和比較**：`IncidentBook.Calm()` 回到 2.22.3 的意思（敵船和死信），所以 shipmode=false 就是 2.22.3 的無線電，「與舊旗標不一致」和真正的
  2.22.3 旗標比。
- **基地人手和戰後安靜**：只有潛艇上的火和沒寫原因的破洞才算「潛艇需要人手」或打斷戰後安靜；只有 DamageControl.Breaches 不再算。
- **I1 和有空名單**：拿著船層以上租約的 bot 不算另一個破洞或火災的「有空」，也用負責功能自己的資格（`Dispatch.CanSealFor`：職業的補漏、焊槍、
  急救中的醫官、失敗記憶、補洞工作本身的阻擋；`FireFighting.CanJoin`：被留下、知道這場火、能打、受傷、職業）。滅火隊滿了在別的房間是寫明的原因
  （「滅火隊滿了，先打別的房間」），暫停中的補洞或滅火租約也是（「… 的補洞工作暫停中」）。
- **I2**：有寫明原因的破洞或火災超過時限不算卡住。「逾時未報」把監看自己的節奏算進去。
- **無線電那句**：事故自己那句真的說出口後，工作板的「沒人走得開」才不說；被危機上限擋掉的下次再試。問玩家也要真的說出口才記、才算。
- **破洞狀態**：同一間裡焊完一個洞換下一個時，事故維持處理中（2 秒寬限），不再閃一下沒人管。從隔壁噴的滅火隊員算到場。
- **回合中檢查**跳過剛結束的事故，用 feed 上一次讀到的租約判斷。
- **回歸計數**「破洞沒人管先修裝置」只算沒寫原因的破洞。
- **效能**：物品快照掃完就換上（又回到最多晚約 1 秒）；醫護做裝置前後直接數，剛做好的不會被當成取消、再做一次。架子盤點每 16 個架子停一次。
  焊槍檢查讀快照的標籤清單，不再掃全部物品。畫格驅動下結果監看每秒看名單、時鐘、傷亡、近身協同，其他四個輪流；相位 7 被延後時，每秒那四個照跑。
  做一半停超過 0.5 秒的分段（分段或驅動關了）整個丟掉，不拿舊讀數做完。
- **紀錄**：破洞和火災的重點行只有開始、轉成沒人管、轉成控制住（每件最多 3 行）；損管那行不再印據點／下一圈。
- **設定**：`patchclock` 從下一回合起生效（視窗和名稱）；`mirrors` 標成「2.22.4 未實作」；新開關 `<DamageFixes leakmemory>`（放棄的破洞記在失敗記憶，
  不配置記憶體）；退休的 `<Dispatch enabled>` 用規格的句子；`cwp_board legacy` 列出 2.22.4 的開關。
- **舊路計數**：P1 只在執行器沒在跑時才算；共用的算「P3 共用」；A2 派工那半標成 P1。
- **文件**：版本 2.22.4；ARCHITECTURE 的「遊戲進行中」改成畫格驅動，新增狀態機、事故、畫格驅動和舊損管路徑一節；D11 縮小到五處 `Cadence.Due`；
  設計文件的 2.22.4 狀態、狀態種類、D10／D11；TESTING 的 2.22.4 要看的行；VANILLA-NOTES；REFERENCES R45–R47；工作包筆記（NOTES-K1..K4）
  併入文件後刪除。

### 第二次複查（同樣的開關）
- **一個破洞或火災只說一句**：沒人管的破洞或火災，工作板的「…沒人走得開，誰能去？」說出口後，事故自己的「…現在沒人能去補／滅」就不再說（反過來也一樣）。
  F3：「工作板那句已說」。
- **沒有滅火隊員的房間**：別的房間的人比它分到的多時，不再用「滅火隊滿了，先打別的房間」帶過，那句話和 I2 檢查會再報出來。
- **問玩家**：隊友的 bot 沒能問出口（玩家在忙，或危機上限），下一分鐘換下一個照命令做事的 bot 問，不再每次都是同一個。
- **slicer=false 和 `cwp_board legacy`**：每個結果監看每秒都看，和 2.22.3 完全一樣。畫格驅動下近身協同也每秒看（它的檢查需要），其他四個輪流。
- **敵船事故**：已派、控制住、穩住回到規格的監看 600／900／900 秒（敵人留太久會印 I2 那行）；D10 的保持狀態仍只有玩家命令、倒地、靠港。
- **第二砲手**：戰鬥時只有有人操作的砲位算船的份量，第二砲手仍是待命的人手。

### 第三次複查（同樣的開關）
- **破洞和火災那句先說**：沒人有空時，「…現在沒人能去補／滅（原因）」會先說，排在工作板的「…沒人走得開，誰能去？」之前，所以聽得到原因
  （有人在附近的火災保有救命的優先）。事故那句說不出口時才由工作板那句代替。每段沒人管的時間說一句：之後滅火隊員倒下會再報，不會整段沒聲音。
- **穩定**：一個事故來源出錯，不再讓其他來源、船的模式，或（分段關閉時）工作板當秒的決定一起停掉；`[CWP 例外]` 那行會寫出是哪個來源。
- **效能**：滅火隊的「為什麼沒人去」不再每秒配置記憶體。

## [2.22.3] - 2026-12-18

遊戲內的設定視窗、在房間變成致命水壓「之前」就撤離、淹水區沒人之後關門保住乾的房間，以及重要設備缺電時寫出原因。設定視窗是 CWP
第一份玩家端程式，只在遊戲本體（玩家端）的編譯裡，專用伺服器和沒裝 CWP 的玩家都碰不到。撤離和關門都是工作板上的工作和租約
（人命層、船層，用條命計價，每條命一樣重，不製造第二個傷患）。**玩家只被計算，從不被指派，不會被關在裡面，也不會被門推開；你的
命令永遠優先。** 缺電只寫原因，不做任何處理。

每一項都有自己的開關（預設值見下），**`cwp_board legacy` 照樣讓整個回合回到 2.20.7**（設定視窗、模組安全和 `ModConfigs` 的設定照開）。

**測試：只有靜態檢查，從沒在遊戲裡跑過。** 四個工作包平行開發、整合，再對整體做一輪審查（見「審查修正」）。check-all：對遊戲
1.15.40.0 和 LuaCs 1.0.125 的四次編譯（伺服器和玩家端），綁定檢查（伺服器 273 個型別、1462 個成員；玩家端 306 個型別、1555 個成員；
都找得到），補丁全部找得到（伺服器 98 個、玩家端 99 個：暫停選單的按鈕只在玩家端），兩邊的結構、lint、CWP100/CWP102/CWP200、XML、
設定鍵清單和三種語言的名稱（716 個鍵，沒有多餘的），摘要自測、replay 工具編譯、HarmonyX 版本檢查。

### 你會注意到的
- **設定視窗**（`<RuntimeFixes settingsmenu>`）：按 ESC，暫停選單在原版「設定」下面多一顆 **CWP 設定**。九個分頁（總覽、工作板、
  損管、醫療、戰鬥、後勤、通訊、相容、進階），搜尋會找所有分頁；每一列用你的遊戲語言（繁中、簡中、英文）顯示名稱，提示裡有範圍和
  出廠值、什麼時候生效（立刻、下一回合、下次啟動），還有一顆還原鈕。改過的先排在清單裡（綠：改了，橙：改回出廠值），按 **套用**
  才寫入；**放棄修改** 或關掉視窗就丟掉。**全部重設** 讓所有設定回到出廠值（目前的檔存成 `settings.prev.xml`；目前是沒改過的預設組合時保留原本的上一份）。Profile、Job、Character
  這類清單還是在 `settings.xml` 裡編輯。
- **三個預設組合**（總覽分頁，或 `cwp_config preset`）：
  - **原版**：下一回合起 CWP 的行為修補全部拿掉，bot 就是原版 bot。保留的：設定視窗（方便改回來）、其他模組物品定義的修正
    （相容修正），其他模組的轉接仍掛著但不動作，重開遊戲才完全消失。
  - **平衡**：CWP 的出廠值。
  - **全自動**：平衡，再加上拾回肅清後敵船的物資（`<IncidentFixes salvage>`）和聽到怪物警報就換戰鬥裝備（`<GearFixes alarm>`）。
  - 套用時舊的檔存成 `settings.prev.xml`（**上一份**／`cwp_config preset prev` 換回來）。檔案沒變、或原本就是沒改過的預設組合時
    不覆蓋，所以同一個預設組合按兩次也不會弄丟你自己的設定。視窗顯示目前的預設組合，之後改過就加「（已修改）」。
- **多人遊戲誰能改：** 只有房主（自己開房的擁有者，或單人遊戲的玩家）。其他玩家看到同一個視窗，但只能看，內容是伺服器的值。
  專用伺服器沒有房主，所有人都只能看；請在伺服器主控台用 `cwp_config`，或直接改它的 `settings.xml`。沒裝 CWP 的玩家不會收到任何
  東西。跟別人同時改時，晚到的那次會被拒絕（「設定剛被別人改過，已重新載入，請再套用一次」）。每次寫入都有一行 `[CWP 設定]`
  寫明誰改了什麼。
- **總開關**（根元素 `enabled`，總覽的第一列）：關掉後，下一回合開始時 CWP 的行為修補全部拿掉，bot 身上 CWP 的目標也拿掉；關著時
  不理會聊天裡的請求。再打開也是下一回合開始才生效。
- **房間變成致命水壓之前就撤**（`<ShipFixes evacuate evacmargin>`）：沒穿潛水衣的 bot，在船員知道的「離致命水壓的時間」小於「走出去的
  時間 + evacmargin（15）秒」時離開。這算救命的工作：手上的工作先放下（「[room]大約 N 秒後水壓致命，我先撤到[dest]！」），去拿潛水衣，
  或躲到撐得住的房間。照玩家命令做事的 bot 留著，只問一次（「…我還在照你的命令做，要我撤嗎？」）。撤離一開始就會持續到 bot 走出
  那個房間，或危險明顯降低幾秒之後，bot 不會在門口來回。
- **關門保乾**（`<ShipFixes pressuredoors doorhorizon>`）：淹水的一整區裡沒有沒保護的人之後，外面的船員把通往乾燥房間的門關上
  （「[room]已經沒人了，關上[door]保住[dry]！」）。裡面還有人、有人正要出來或要經過時門保持開著。**D3：** 玩家在那一區、在門的
  300 像素內、或 10 秒內碰過那扇門，絕不關；玩家人在淹水區裡時，bot 叫他出來（最多 30 秒一次）。門口有人站著時不派人去關。
  船員關上的門被你打開，45 秒內不再關；被 bot 打開的 5 秒後再關。
- **設備為什麼沒電**（`<ShipFixes starvedwhy brokenlink>`）：開著卻沒電的重要設備，寫一行橙字和一個原因：沒電源、電源停了、過載、
  斷線（耐久度在 `brokenlink`% 以下的接線盒、繼電器、電池）、繼電器開著、不明。只診斷：不派人，也不切任何開關。

### 開關（預設值；false＝2.22.2）
- `<RuntimeFixes settingsmenu="true">`：暫停選單的按鈕；在伺服器上也決定大家能不能用設定視窗。遊戲或伺服器啟動時讀一次（在視窗裡
  關掉不會把房主鎖在外面）。legacy 回合照開。
- `<ShipFixes evacuate="true" evacmargin="15">`（5–60 秒）。
- `<ShipFixes pressuredoors="true" doorhorizon="120">`（30–600 秒：這麼多秒內會變成致命水壓的房間才算淹水區）。
- `<ShipFixes starvedwhy="true" brokenlink="0">`（0–50%）。
- 根元素 `enabled="true"`：總開關（下一回合開始生效）。

### 新的主控台指令
- `cwp_config preset vanilla|balanced|autonomy|prev`：套用預設組合，或把 `settings.prev.xml` 換回來。
- `cwp_config`（get、set、reset、schema、import）現在和設定視窗走同一個服務，寫同一種 `[CWP 設定]` 行、共用版本號。

### F3 要看的
- 每次寫入 `[CWP 設定] 房主 <名字> 改了 N 項：鍵 舊→新…（預設組合：…）`；`[CWP 設定] 拒絕…` 寫明原因；玩家端每次啟動一行
  `[CWP 設定選單] 按鈕已加入暫停選單`。
- `[CWP 撤離] <bot>：<房間> 約 N 秒後致命（走出去 a 秒，餘裕 b < 15）→ 去 <房間> 拿潛水衣（人命 1，取代 …）`；`… 照玩家 <名字> 的
  命令留在 <房間> → 只提醒`；紅字 `… 來不及`：bot 在路上就被水壓追上。
- `[CWP 撤離] <淹水房>一帶 已淨空 → 關門保乾：<門> → <bot>`、`… 保持開著：<誰> 要從這裡出來｜經過`、`… 不關：玩家 <名字> …`、
  `… 關上後又被打開（<bot>）→ 5 秒後再關`。
- `[CWP 電力] <設備>（<房間>）缺電 N 秒：原因 <原因>（<卡住的東西>）`。
- `[CWP 設定] CWP 已停用：本回合不掛 CWP 的行為修補（保留設定選單和相容修正）`、`… 已啟用：修補已重新掛上（n 個）`；停用時
  `cwp_compat` 和綁定數字會寫「本回合停用：修補已拿掉」。
- 回合報告：`設定：改了 N 次（M 項）、預設組合 x 次、拒絕 r 次｜目前：…`、`撤離 N 人（及時 a、來不及 b、危險先解除 d）、照命令留下 c 人`、
  `關門保乾 d（只喊 e 次、保持開著 f 扇門）`、`缺電：N 台（沒電源 …、不明 …）`。
- 自檢（`cwp_board check`，每回合也自動跑一次）多三組：設定選單、撤離、電力；只印失敗。

### 已知問題和估計
- 估計值（程式裡標 APPROX，列在 ARCHITECTURE）：**A15** 關門工作的船層值＝.05 × 乾燥那邊的人數＋那邊的設備；**A16** `evacmargin`
  15 秒，以及撤離的保持帶（高出餘裕 10 秒、持續 3 秒才結束）；**A17** D3 的 300 像素和 10 秒；**A18** 負載超過電網供電 1.02 倍算過載，
  電源供電不到 1 kW 算停了；**A19** 門口有人時最多等 12 秒。
- 撤離開始時，照規格放掉 bot 除了自己需要以外的所有租約，包括同一個房間裡對傷患的搬運或治療；傷患本身沒有算進去，走出去的時間也是
  用跑步速度算，不是拖人的速度。排在之後的版本。
- 船員關上的門被「set_state」輸入（很多船的面板、感應器）打開、旁邊又沒有玩家時，45 秒內不再關，而不是規格給 bot 的 5 秒：原版不會
  記下是誰用了這個輸入。
- 還沒在遊戲裡看過：按鈕和 Neurotrauma 的按鈕誰前誰後、其他解析度下的視窗、你的 LuaCs 上的多人同步（綁定失敗會有紅字 `[CWP 相容]`，
  視窗只能看）、伺服器是在載入時還是第一個回合開始時綁定同步（之前在大廳開視窗，會等 5 秒說伺服器沒有回應；按「重試」再問一次）、
  模組電網上的缺電原因（「不明」也是正確答案）。
- 設計裡「泵浦 0/s 的原因」那一行 2.22.3 沒有做，之後和缺電的處理一起做。
- 在伺服器自己的主控台上，`cwp_config preset` 的那一行會出現兩次（一次是紀錄，一次是回答）。
- 模組在回合開始時記下的設定，下一回合才生效，即使視窗寫「立刻」。

### 給開發者
- 玩家端程式：`Shared` 裡整個檔案包在 `#if CLIENT`（lint R28 不讓 GUI 型別進共用程式）；原始碼解析兩次（伺服器、玩家端），只在一邊
  找到的補丁在 `tools/patchlist.txt` 標 `[client]`／`[server]`；兩邊的結構都檢查；`docs/MODULES.md` 也列出只在玩家端的類別。
- `SettingsService` 是 `settings.xml` 唯一的寫入者（主控台、視窗、伺服器同步），共用一個版本號；網路訊息是 `cwp.cfg.get|state|set|result`，
  經 LuaCs 網路（反射），只有房主能寫，訂閱的人收到每個新版本。
- check-all 多了設定鍵清單和名稱檢查（`inspect settings`、`settings_labels.py`），並檢查只有指定的檔案能寫設定、能用關門工作的來源。

### 審查修正（同樣的開關）
- 視窗的結果行改用你的遊戲語言（網路上傳代碼，字從 Menu 文字檔來），被拒絕的項目原因和同步綁定失敗也是；伺服器的繁中行照樣寫在紀錄。
- 一秒內再開一次視窗不會再逾時：太早的讀取等那一秒過了再回答；「伺服器沒有回應」只在這個伺服器從沒回答過時才寫。
- 套用預設組合時，檔案沒變或是沒改過的預設組合就不覆蓋 `settings.prev.xml`；全部重設會把舊檔存成 `settings.prev.xml`，並拿掉舊的
  預設組合名稱；UTF-16 的 `settings.xml` 用「上一份」換回來也讀得懂。
- 在視窗裡關掉 `settingsmenu` 不會立刻把房主鎖在外面：伺服器照名稱說的，啟動時才讀。
- 回合中重新打開 CWP，不會再收下修補沒掛上的回合永遠不會執行的聊天請求。
- 相容修正在總開關關掉時照樣保留（如原版預設組合所說）；CWP 停用時綁定和補丁報告會註明。
- 關門：門口有人站著時不派（以前每秒派出又撤回）；有人在裡面的那一區每一扇門都保持開著，不只是在某人路上的那扇；在別的房間、
  靠近門的玩家不會再被喊；用「set_state」開關的門算在旁邊的玩家；bot 打開水密門規則關的門改成細節行、用自己的標籤，關門保乾的門
  每扇每分鐘最多一行重點。
- 撤離：開始後會保持（不在門口來回），bot 走出房間就算及時，回合行數的是人，不是次數。
- 「領域規則」組回到每回合自動自檢；撤離自檢改成獨立檢查目的地和路線，不再讀計畫自己的數字。
- 整數設定在視窗裡一次加減 1；繁中搜尋提示、原版預設組合的說明（其他模組的轉接仍掛著但不動作）和 legacy 行（2.22.3 的項目）改正。

### 第二輪複查修正（同樣的開關）
- 火場關門不再每秒派出又撤回：淹水區有人時只撤回隔艙（淹水）規則的關門工作，火場的只在有人要從那扇門經過時撤回。
- 「那一區有人」只算真的在那一區房間裡的人；只是路線經過其中一扇門的 bot 只讓那扇門開著，其他門照舊關。舊規則因為那一區有人才不關時，
  F3 細節行寫「先不關（隔艙規則）」。
- 門口有人站著、關門保乾先不關的門，舊的隔艙規則也不會趁機去關。
- 船員關上的門被打開、最後使用者還是關門的 bot 時，只有那個 bot 正要從那扇門經過才算它開的；遠處面板打開的當作不明，45 秒內不再關。
  玩家在開關的互動距離內（不只 100 像素）就算玩家開的。
- 全部重設的確認和結果會說：目前是沒改過的預設組合時，`settings.prev.xml` 不動；英文和簡中視窗裡「不認得」的原因不再夾繁中。

### 第三輪複查修正（同樣的開關）
- 因為門口有人而先不關的門不會再永遠開著：站在乾燥那一側的人（清醒或倒下）和生物不算，門關上時會把他們推到乾的那邊；其他人最多等
  12 秒，之後舊的隔艙規則可以關。會有一行重點（「等 … 離開門口超過 12 秒」），即時檢查也會報出等更久的門。
- 剛關好門、還站在門邊的 bot，不會再被當成之後（遠處面板或感應器）把門打開的人：走完的路線不算「正要經過」。
- 「上一份」先寫備份、最後才寫 `settings.xml`，寫入失敗也不會弄丟目前的設定；結果會說檔案現在是什麼狀態。

### 第四輪複查修正（同樣的開關）
- 沒穿潛水衣、站或倒在淹水那一側門口的船員，在他離開前門都開著；12 秒上限不再把門交給舊的隔艙規則（那會把他推進淹水的房間）。
  有人在艙口開口裡（哪一側都算）時也不派關門工作，不會有 bot 在開關旁一直等。即時檢查會報出交給隔艙規則後沒人關的門，以及在開關旁
  等超過 12 秒的人。
- bot 自己關上、又從那扇門走回去時，更常被認出來（5 秒後再關，不是 45 秒）。
- 該撤離但路太危險的 bot，每 3 秒重看一次路：火滅了或生物走了，還是會提早撤。
- 工作板正在關的門，火場規則不再派第二個 bot 去關。
- `cwp_reload` 現在會像改檔一樣，更新開著的設定視窗。
- 「上一份」：`settings.prev.xml` 讀不到（被鎖住、沒權限）時，會說是讀取失敗，不是說沒有上一份。

### 第五輪複查修正（同樣的開關）
- 回合中關掉 CWP（或套用原版）又會像 2.22.2 一樣立刻停下 CWP 的動作，只有拿掉修補要等下一回合。設定載入那一行寫「CWP 的動作已經停下，修補下一回合拿掉」。
- 門關上也傷不到的人不再讓門或艙口開著：穿潛水衣的船員（哪一側都算）、倒在乾燥那一側的人。照樣派人去關、去的人也照按（F3「照關：…」）。
- 剛關好門、往別處走的 bot，不會再被當成把門打開的人（遠處面板打開的門又是 45 秒內不再關）。
- 撤離和關門保乾的水壓預測來自潛水衣路線：`<SuitRun enabled="false">` 時，第一次進水 F3 會寫一行說明，設定說明也寫了。
- 即時檢查不再把隔艙規則故意先開著的門（水還不夠多、沒有空的 bot）報成失敗。

## [2.22.2] - 2026-12-18

「核心與工作板仲裁」。工作板（2.21.0 起）變成船員工作的單一入口：損管任務（封破口、修理、抽水）改由工作板決定誰去、交給原版自己的目標
去做；彈藥員換箱和戰後的工作也上板。工作板的價錢改成**條命**：每件事值「現在去比晚一點去多救回幾條命」，扣掉去的人自己的風險、離開崗位、
用掉的庫存和時間；先排人命，再排船，最後其他，每一層各自用匈牙利法精確求解。**每條命一樣重（玩家＝bot）**，救人時不製造第二個傷患。
另外新增：敵船事故（察覺 → 交戰中 → 壓制 → 肅清）、登艦掩護玩家、從敵船把倒下的人拖回來、砲手先打正在開火的敵船砲塔、戰後清單、
拾回敵船物資（預設關）；主控台只印問題和重點；設定放在 `ModConfigs`，模組更新不再蓋掉；存檔與模組的安全提醒；其他模組的轉接
（Integrations）；醫療上的幾個修正。補丁從 124 個減到 98 個（原版方法 94 → 87）。

每一項行為都有自己的開關（預設照下表），**`cwp_board legacy` 照樣讓整個回合回到 2.20.7**（只保護存檔的模組安全和 `ModConfigs` 設定照開）。

**測試：只做了離線的靜態檢查，從來沒有在遊戲裡或測試伺服器上跑過。** 四個工作包平行開發，各自通過 check-all，整合後再審查一輪
（14 項，全部修正，見「審查修正」）。check-all：對遊戲 1.15.40.0 和 LuaCs 1.0.125 編譯四種組合、介面核對（268 型別、1449 成員，沒有缺）、
98 個補丁全部找得到、結構、lint、CWP100/CWP102/CWP200、XML、digest 自我測試、重播工具編譯、HarmonyX 版本核對。

### 你會注意到的
- **工作板決定誰去損管**（`damageboard`、`<ActuatorFixes damage>`）：破洞、壞掉的裝置、要開的泵浦各是一件有時限的工作，工作板照「能救回幾條命」
  派最合適的人，派出去的人做的是原版自己的封破口、修理、操作目標（不是 CWP 的替代品）。已經在現場的人不會被遠處的人換掉。
- **用條命算價錢**（`lives`、`layers`）：工作板看的是「現在去 vs. 晚 20／30 秒去」差多少條命；人命層的事永遠先於船層，船層先於其他。
  兩件一樣急的事，近的人去近的。**這些數字是估計**（標成 APPROX；見「已知問題與估計」）。
- **救援者自己的風險**（`risk`）：走過去和在現場的危險（水壓、溺水、缺氧、火、輻射、敵人、我方砲塔的射線）算進去。救人最多冒 20% 的死亡風險、
  而且最多是救回條命的一半；財產和拾回最多 1%；已經救不回來的不冒任何險。走到一半風險變高超過上限 1.25 倍 2 秒，就退出來並說
  「<房間>太危險了（<原因>），我先退出來！」，30 秒內不再派他去同一件事。
- **真實的走路時間**（`paths`）：用原版的找路（和 bot 真的走的路一樣，含 CWP 的避開規則），人命和船的事用跑的速度算。
- **有事才重算**（`events`）：門、破口、進水、火、對接、射線改變時才重新求解，最多 `solvemax`（5）秒一定算一次。
- **死信**（`deadletter`）：有時限的人命或船的工作，沒人來得及時用紅字點名並說原因，例如
  `[CWP 工作板] 剩 45 秒，沒人能去：破洞@壓載艙B：太危險（水壓），沒有潛水衣的人`。
- **掌舵不再亂換手**（`helmhold`）：除非倒下、不適合、被命令或被工作板叫去更要緊的事，掌舵的人不換；玩家在別的船上時，有人去駕駛台穩住船。
- **敵船事故**（`<IncidentFixes enemyvessel>`）：`range`（200 公尺）內的敵船是一件事，F3 一行一行寫它的狀態：察覺 → 已派 → 交戰中 →
  壓制、未肅清 → 我方穩住 → 已肅清。砲塔 `silentafter`（45）秒沒開火、也沒人操作就算沒能力開火。
- **登艦掩護**（`boarding`）：你在敵船上、而且船上還有能打的敵人時，工作板派 `boardhands`（2）個有武器的人跟你上去（不在船邊時先穿潛水衣），
  「我跟你上敵船，掩護你！」。敵船砲塔還在開火時不派，已經出去的人撤回船上。
- **從敵船救人**（`extract`）：倒在敵船上的船員或玩家，由有武器的人拖回我們的船；醫官只在有掩護時去，就地治療或拖回。
- **砲手先打正在開火的砲塔**（`turretfirst`）：敵船還在開火時，我方砲手先瞄準它正在開火的那座砲塔。
- **戰後清單**（`checklist`）：敵船肅清時一行 `[CWP 戰後] 敵船 X 已肅清 → 清單：補洞 a、抽水 b、治療 c、裝填 d、歸還護甲 e、拾回 f`，
  空了的砲塔優先補彈，大家被記著的小傷各處理一次（`<CareFixes postbattlecare>`）。
- **拾回敵船物資**（`<IncidentFixes salvage="true">` 才會做，**預設關**）：肅清後 `salvagehands`（2）個人在 `salvagetime`（600）秒內，把敵船上的
  武器、彈藥、藥品、潛水衣和值錢的東西（原版價格 `salvageminprice` 200 以上）搬回我們船上收好。不拿玩家或船員身上的東西，不進還有倒地敵人的房間，
  只走確定有路、風險 1% 以下的路線；敵人又出現時立刻中斷回船。
- **醫療**：
  - 說得出為什麼沒藥（`missingwhy`）：真的沒有、留給危急的人、觀察中、在別人身上、上鎖或禁用、不安全、被驗證停用、效果不對… 一一寫出來。
  - 自己治療時身上沒藥，也向身上有藥的同伴借（`selfloan`，交戰中不借）。
  - 選藥時看藥的效果是不是真的降低那個病症（`effectcheck`）：例如 High-Grade Medical Kit 不再拿去治縫合傷口。
  - 戰鬥一停（敵船壓制、我方穩住）就可以開始補做藥；叫玩家去病床（和其他對玩家的指示）只在他人在我方潛艇或哨站、房間裡沒有能打的敵人、15 秒內沒被攻擊時才說（`nobedcall`）。
- **設定放在 `ModConfigs`**（`usersettings`）：`ModConfigs/CrewWorkPriorities/settings.xml` 蓋過模組附的 `priorities.xml`，模組更新不會蓋掉你的設定；
  `cwp_config set <段>.<屬性> <值>` 直接改、`cwp_config import <改過的 priorities.xml>` 把舊的改動搬過來。
- **主控台安靜了**（`logtiers`、`logfile`）：主控台預設只印問題（紅、橘、黃）和重點；細節用 `cwp_log <區域> detail` 打開；
  所有等級的每一行都照樣寫進 `ModConfigs/CrewWorkPriorities/logs`（留最後 10 個檔）。
- **台詞上限**（`speechcaps`）：一件事一句話、一個人說。平時隊員對話不限量；只有戰鬥、被登艦、下沉、敵船事件（壓制、未肅清也算）或有人命／船的死信時才限量：閒聊全停，每個 bot 每分鐘最多 `botlines`（4）句、全船 `shiplines`（12）句；人命、沉船和回答玩家不受限。
- **模組安全**（`<SafetyFixes>`，`cwp_board legacy` 也照開）：上次有開、這次沒開的模組用紅字說；存檔裡屬於沒載入的模組的物品先列出來、
  並把存檔備份到 `ModConfigs/CrewWorkPriorities/backups`（CWP 從不還原或刪除）；CWP 拆掉或合併掉的每件東西都記帳（`cwp_items removed`）。
- **其他模組的轉接**（`<Integrations>`）：Neurotrauma、Enhanced Armaments、HaloWeapons、Deep Sea Warfare、Home & Harbor、Enhanced Immersion、
  Global Darkness 各一個轉接，開局時一行 `[CWP 整合] <模組> <版本>：啟用｜事實：…｜修正：n｜未修：m`（沒裝的寫「沒有啟用」）。
  只在記憶體裡修補那個模組自己宣告的用途明顯錯的地方，不改平衡，每項都能關。UNSC 止血泡沫不修補：bot 只用在自己身上。
- **移除**：2.21.3 的近戰協同（射手跟隨、回報、側翼…，交給原版）和砲手的遠距開火（`<FarFire>`，交給原版的 AI 射程）（SPEC M1/M2，沒有恢復開關）。

### 開關（預設；false＝2.22.1）
- `<BoardFixes lives layers risk paths events deadletter damageboard jobs shadowappraise helmhold>` 全部 true，`record` false，`solvemax` 5，`pathsperframe` 2。
- `<ActuatorFixes damage labels>` true。
- `<IncidentFixes enemyvessel boarding extract turretfirst checklist>` true，**`salvage` false**，`range` 200，`silentafter` 45，`boardhands` 2，
  `salvagehands` 2，`salvagetime` 600，`salvageminprice` 200。
- `<RuntimeFixes logtiers logfile speechcaps usersettings snapshot>` true，`botlines` 4，`shiplines` 12，`eventhold` 30；`<Logging detail="">`。
- `<SafetyFixes modlist unknownitems backups removals skippedoriginal>` true。
- `<CareFixes selfloan effectcheck missingwhy nobedcall postbattlecare>` true。
- `<CombatFixes gatecache>` true。
- `<Integrations neurotrauma enhancedarmaments haloweapons deepseawarfare homeandharbor enhancedimmersion globaldarkness>` true。
- 已移除的開關（M1/M2）：`<CombatFixes meleeassist assistrange meleestick callback callbackhurt standoff standoffrange backoff flank flanktime
  retarget holdsee>`、`<FarFire>`；設定檔裡還寫著也不會出錯，只是不再有作用。

### 新的主控台指令
- `cwp_board why <bot 名字 | 工作>`：這個人為什麼做這件事、這件事為什麼沒人做（得多少條命、扣掉什麼、次佳是誰；估計的項目會標「估計」）。
- `cwp_board record on|off`：每次求解寫一行 JSON 到 `ModConfigs/CrewWorkPriorities/board/`，給重播工具用。
- `cwp_log [<區域|all> key|detail|off]`：打開或關閉某一區的細節行。
- `cwp_config [get|set|reset|schema|import]`：使用者設定。
- `cwp_items removed [n] | unknown`：CWP 拆掉或合併的東西；存檔裡模組沒載入的物品。
- `cwp_med [stock <病症|物品>]`：每種藥有多少、在哪、為什麼不能用。
- `cwp_compat`：多了原版被跳過的計數和整合的修正／未修（只列有裝的模組）。

### F3 裡要看什麼
- 開局：`[CWP 相容] 綁定 N/N`（綠）、每個轉接一行 `[CWP 整合] …`、`[CWP 設定] …`、有的話 `[CWP 模組安全] …`。
- 工作板：給人時的理由多了 `｜人命層`／`｜船層`／`｜其他層`；紅字 `[CWP 工作板] 剩 X 秒，沒人能去：<工作>：<原因>`。
- 敵船：`[CWP 事故] 敵船 X：交戰中 → 壓制、未肅清（…）`、`[CWP 登艦] …`、`[CWP 救援] P 倒在敵船 …`、`[CWP 射界] 優先打敵船砲塔：…`、
  `[CWP 戰後] …`、`[CWP 拾回] …`。
- 執行器：`[CWP 執行器] DamageDuty 退回舊路徑（…）`（紅字：那一種工作這一回合退回舊做法）。
- 稽核：`[CWP 稽核] <房間> 淹過一半：<bot> 有空、有損管任務能接卻沒派`、`[CWP 掌舵] 換手太快：…`（只在真的沒有理由時才印）。
- 回合報告 `[CWP 回合]`：工作板（求解次數、死信、派工比對、路徑快取、掌舵換手）、執行器（損管完成、卡住、撤回、太危險、到不了）、
  主控台（印出／省略）、台詞（說出／省略／豁免）、`事故：敵船 N（察覺→壓制 中位 X 秒、→肅清 Y 秒；登艦 a、拖出 b、救回 c）`、
  拾回、物品移除、缺藥原因、效能。
- 自檢 `cwp_board check`（只印失敗）多四組：「工作板經濟」「執行器與戰後」「敵我、補丁與敵船」「紀錄、設定與相容」。

### 給開發者
- 新的層：`Board/Execution`（執行器、失敗記憶、標籤）、`Board/Chart/PathCache*`、`Board/Risk/HazardMap*`、`Board/Jobs/BoardJobs`、
  `Board/Incidents/IncidentBook`；純的 `Domain/Scheduling`（`Value`、`Risk`、`Stake(s)`、`ClearingHouse.Layers`、`Weights`）和
  `Domain/Machines/Incident*`；`Foundation/Diagnostics/Log*`、`Foundation/Safety/*`、`Foundation/Configuration` 的 schema 和 `UserSettings`；
  `Integrations/<模組>/`。
- 補丁 124 → 98：M1/M2 刪除、M3 一個選武器的 postfix 和一個砲塔政策 prefix、M4 同一方法的補丁合併（`GetNodePenalty` 5 → 1 等）。
- 新的 lint 規則 R14–R26 有棘輪（`tools/ratchet.txt`）；`docs/REFERENCES.md` 列出所有參考來源（R1–R21）。
- 重播工具 `tools/replay`：讀 `cwp_board record` 的檔，用模組自己的 Domain 程式重算。

### 審查修正（同樣的開關）
- 已經在現場的人不會被遠處的人換掉：「晚一點去」改成以這件工作最快的人為準（`lives`）。
- 拾回的人撿起東西後工作不再被撤掉，東西真的搬回船上；彈藥員換箱時保留的那一箱不再讓工作自己撤掉（`jobs`）。
- 登艦或拖出因為太危險或敵船又開火而結束時，人撤回船上，不再留在外面當增援（`boarding`、`extract`）。
- 多人遊戲的重生艙不再被當成敵船（`enemyvessel`）。
- 敵船上的敵人算進救援者的風險（`risk`）。
- 開著「不出艙」時，路徑快取不再把通往敵船的路記成走不到（`paths`）。
- 人命和船的工作用跑的速度算走路時間和暴露時間（`paths`、`risk`）。
- 沒有人命在上面的船的工作，風險上限照財產的 1%，不再是 0；「有空卻沒派」的稽核看工作板自己的判斷（`risk`、`damageboard`）。
- 開頭是裸「[CWP]」的例行行（感知、聲納、收雜物…）不再算重點，預設不印；感知行歸「通訊」區（`logtiers`）。
- 掌舵被工作板叫去更要緊的事、被命令或不適合時，不再被稽核當成沒理由的換手（`helmhold`）。
- `cwp_compat` 只列有裝的模組的修正和未修（`<Integrations>`）。
- 同一個玩家的第二個登艦名額湊不滿時不算死信，也不擋住「我方穩住」和戰後的醫療製作；死信一隊只印一行；「人手都在更要緊的事」的數字算上正在做的人（`deadletter`）。
- 偵測到的敵船砲塔 20 秒都沒能開火時進入「壓制」，你獨自登艦也有人來掩護；「沒人扛」的敵船不算平靜（`enemyvessel`）。
- 深度審查第 1 輪（工作板與損管）：
  - 誰都趕不上時限的人命或船的工作仍然算急，沒人去時記成「來不及」死信，不再掉到閒時工作、等時限過了才有人去；CPR 跑腿不再把送達時間算兩次（`lives`）。
  - 會讓整艘船沉的破洞，房間沒人也算全船的人；船在沉時閒著的泵浦算全船；反應爐熔毀、斷電、壞掉的泵浦比一般裝置重；登艦的敵人不再算成要救的命；停靠小艇上的船員也算在船上（`damageboard`、`lives`）。
  - 被電暈或上銬的 bot 不再讓路徑快取把同職類的路全記成走不到（`paths`）。
  - 徵召和持有人寬限到期、等待中的工作機會開始下降時，工作板準時重算；一般的門開關不再強迫重算（`events`）。
  - 因為太危險撤出來的人，在冷卻時間內不會又被派回同一件工作；風險中止跟派工一樣把玩家算在船上（`risk`）。
  - 損管：玩家正在修的裝置交給玩家（不再每秒假「完成」）；分流擱下的裝置不會又派回同一個人；去拿焊槍或工具時，封破洞和修理不再被當成卡住；原版把優先度壓到 0 的工作，過了派工的保留時間就換人（`damageboard`、`damage`）。
  - 拾回：同時最多 `salvagehands` 人；東西搬進派工時選好的我方船上的櫃子（沒地方放就不去，絕不丟在敵船上）；口袋滿的人不派；重潛水衣只走船內乾的路；回程算進度（`salvage`）。
  - 彈藥：彈藥員補滿和合併不再動工作板換箱保留的那一箱和那個裝填器；同一輪被別人搶走那一箱的換箱工作立刻放掉（`jobs`）。
  - 戰鬥護甲：已肅清的敵船不再擋住後面的第二艘敵船（`checklist`）。
- 深度審查第 1 輪（戰鬥與執行期）：
  - 我方有人在敵船上、又在射線上時，我方砲塔也會停火，不只看船外水中的人（`turretlane`、`playerguard`、砲塔安全距離）。
  - 敵船要有能開火的砲塔才進入「交戰中」：我方打沒人操作的敵船、登艦隊自己在船上交戰、已肅清的殘骸裡躲著一個敵人，都不再把登艦的人叫回來；「已派」的敵船不再每分鐘掉回「察覺」（`enemyvessel`）。
  - 已經拖出敵船的傷患，敵船再開火時照樣拖回船上，不再丟在水裡；傷患在水中、30 公尺內有武裝敵人時，不派沒帶槍的醫官（`extract`）。
  - 被「不出艙」擋下的登艦出動會留在船內（紀錄不再說是玩家的命令）；回合中關掉 `boarding` 或 `extract`，出動的人幾秒內結束；租約結束後留在外面陪人的，敵船再開火就撤回（`stayinside`、`boarding`、`extract`）。
  - 平靜時的閒聊不再用掉危機時的台詞上限；反應爐要爆、「火太大了」、房間空氣或水壓的警告不會被上限擋掉（`speechcaps`）。
  - 紀錄檔在回合結束、重新載入和關伺服器時寫出（`logfile`）；也裝了 CWP 的客戶端不再寫模組快照、不再印伺服器缺的模組，管理員重新連線會再被告知（`modlist`）。
  - 每格少做一點：出港前的燃料讀物品快照，庫存清單分幾格算（`snapshot`）；存檔裡不認得的物品用一張表查；每個人的路徑只查一次。
- 深度審查第 1 輪（基礎、一致性、規格）：
  - 房間空氣和水壓、哨站進水、陪同時「某某倒下／沒氧氣／中毒了，回船」和請求增援都算人命台詞，危機上限不會擋；房間空氣或水壓的警告沒說出口會每 5 秒再試。修裝置或抽水的撤退台詞只有在下沉時才不受上限；敵船壓制後仍算危機（`speechcaps`）。
  - 對玩家的指示不合時宜時，每一種都不說，不只叫去病床（`nobedcall`）。
  - `priorities.xml` 重新載入失敗會印一次橘字（成功印綠字）；紅字不會被主控台每秒行數上限擋掉；紀錄檔寫不進去會說（`logtiers`、`logfile`）。
  - 模組安全：缺模組的訊息在大廳就會告訴管理員，第一個回合開始時再說一次；同一組模組又不見時會再備份一次（沒備份時說舊備份在哪）；角色資料檔讀不了不再中斷掃描；給英文管理員的伺服器訊息不再夾中文標點。
  - `cwp_config`：根元素的屬性、`<Logging detail>`、`<Board kinds>` 可以設；`RuntimeFixes.usersettings` 不給設（只讀模組附的檔）；`import` 會帶子清單（`<Escort><Carry>`），不帶舊版預設的 `<Board kinds>` 和已移除的設定，並列出匯入了什麼、留下了什麼；已移除的設定只提醒一次，在 settings.xml 裡的標（使用者設定）。
  - `cwp_board legacy` 和回合中改 `<Integrations>` 會立刻作用在模組轉接的事實上。
  - 風險台詞用台詞語言說危險（英文伺服器不再出現中文字和上限數字）。
  - 工作板各功能自己的估價（損管、登艦、拾回、換彈箱）也加上唯一技能加價和缺席成本，風險中止用同一個總數；換彈箱的路上有危險時受 1% 財物上限（`risk`）。敵船壓制後彈藥員會再做彈藥，藥也真的會開始做（`checklist`、`postbattlecare`）。
  - 回合報告：最熱補丁的抽樣時間、每分鐘物品移動次數、損管回歸（焊工換洞、破洞沒人管先修裝置、第二台泵等第一台）點名；紀錄用 CWP 目標自己的名字，不是船員列表的標籤。`tools/digest.py` 會讀 `cwp_*.log`（`--latest`）。
- 深度審查第 2 輪（複查）：
  - 拾回：潛水衣、砲塔彈藥箱、雙手物品在 bot 手上或潛水衣欄空著時（或手上的東西放得進口袋）會拿；現在誰都拿不了的東西不再佔掉拾回的人手（`salvage`）。
  - 我方砲塔只為在敵船上的自己人停火；在目標後面殘骸、遺跡、信標站或哨站裡的潛水員不再讓砲塔停火（`turretlane`、`playerguard`）。
  - 模組安全：同一個存檔、同一組缺的物品只備份一次（沒用到的自有潛艇留著它們時，不再每次存檔後又複製一份）；訊息改說原版載入它們後的下次存檔會刪掉。
  - 出港檢查分幾格讀庫存時，中途有東西被移除不會再漏算別的東西（`snapshot`）。
  - `priorities.xml` 重新載入失敗會先安靜地再試一次（檔案可能還在存）才報；`settings.xml` 改過時不再每 30 秒重報一次。
  - 戰後開始的彈藥員工作，在敵船再開火、有人登艦或開始損管時結束（`checklist`）。
  - 回合報告：「破洞沒人管先修裝置」算完全沒人的破洞，不算空著的人手欄位。
  - 租約結束後留在外面陪人的登艦或拖出護衛，就算已經離敵船很遠，敵船再開火也會撤回。
- 深度審查第 3 輪：
  - 已肅清的敵船上有敵人坐在砲塔前但沒開火，跟其他狀態一樣算「壓制」（以前當成沒完沒了的交戰，倒在船上的自己人拖不出來）（`enemyvessel`）。
  - 正在水裡把倒下的人拖回船的拖出護衛，敵船再開火時不再被叫回（把傷患丟在水裡）。
  - 敵船肅清後，彈藥員和製藥的戰後工作照常進行（`checklist`、`postbattlecare`）。
  - 在殘骸、遺跡或哨站裡、房間通到海裡（破洞、牆壞了、艙門開著）的自己人，我方砲塔也會停火（`turretlane`、`playerguard`）。
  - 模組安全：同一組缺的物品再次出現時，訊息改說存檔裡還留著它們，重新啟用模組就好；之前的備份只是備案（蓋回去會失去那之後的回合）。
  - 拾回現在真的能用：這趟可以離開我們的船（bot 游過去拿東西，敵人屍體身上的也能拿，再游回來），不會被當成困在外面叫回；所有 bot 剛失敗過的東西不再佔掉拾回人手；手上拿著兩樣東西的 bot，要有兩個空口袋才拿雙手物品；「有沒有人拿得了」的檢查會暫存（`salvage`）。
- 深度審查第 4 輪：
  - 護送的人在敵船外死了，敵船再開火時，護衛跟以前一樣撤回（只有正把倒下的活人拖回船的護衛會留在外面）。
  - 拾回：從水裡在破洞旁搆到東西的 bot，會先進到艙裡再拿（以前一直漂在那裡到這趟逾時）；拿之前再確認一次身上放得下、不會掉東西（路上穿的潛水裝備可能佔掉口袋）；回程走不到的這趟，東西留在身上，bot 帶著它回船（以前丟在水裡或殘骸裡）（`salvage`）。
  - 砲手瞄準敵船正在開火的砲塔、但被地形擋住時，2 秒都打不到就先放掉它 10 秒，改打原版挑的目標（以前一直瞄著不開火）（`turretfirst`）。

### 已知問題與估計（標成 APPROX）
- 成本模型的數字都是估計：成功機率的直線斜坡和餘裕、預設的賭注、沉船分攤和裝置的命、每一項風險、唯一技能的加價、傷亡率、庫存保留、
  每個職類用一個代表 bot 找路、人命和船用跑的速度、分層的取捨、每個 bot 各自選取貨點、路徑還沒算出來時用房間圖估。
- 「不出艙」開著時，工作板把整艘船的船外路段都當成禁止（登艦和拖出另有自己的規則）；保守，`stayhold` 30 秒對 `silentafter` 45 秒應該很少遇到。
- 拾回一趟只拿一件東西；彈藥換箱先上板，充電還是自己挑人。重潛水衣只在船內乾的路上拾回（拿著它走需要潛水裝備的路，原版會放棄）；跨水路：2.22.7。
- 門的事件：「打得開」用原版的通行判斷，不分按鈕在哪一側，只有一側有按鈕的門當成兩邊都打得開（經過它的路每 120 秒更新）；分側的判斷：2.22.3。
- Neurotrauma 的能力已經宣告，還沒有程式讀它；模組轉接宣告的危險源（HazardMap 的輻射和火沒讀）和傷勢別名（醫療程式沒讀）也一樣：2.22.3。
- 焊槍燃料的庫存成本（C）有算，但還沒有功能記錄焊槍燃料的庫存量，所以是 0：2.22.4。
- 損管回歸計數：「焊槍歸零」（封洞租約結束時焊槍沒燃料）還沒算；另外三個是估計（2 個以上破洞沒人管時開始修裝置；另一台泵的工作沒人管時開始抽水）：2.22.4。
- `cwp_config import` 除了 `<Board kinds>` 以外分不出舊版預設和你自己的值；請看它列出的匯入清單。
- `Dispatch` 的派工比對自己寫一行，還沒併進工作板的派工比對行。
- 船員列表上的命令圖示（`labels`）在客戶端的樣子沒驗證過。
- **需要你在遊戲裡看的**：敵船事故的時間線、登艦和拖出的全程、砲手先打砲塔、風險中止、損管上板後焊工有沒有在房間之間來回、
  兩個人修同一個裝置、泵浦一直重開、`[CWP 稽核]` 的紅字。

## [2.22.1] - 2026-12-17

這一版包含 2.22.0.1 和 2.22.0.2 兩個 hotfix（內容見下面兩節）。水壓疏散改到 2.22.3，排在 2.22.2 的核心之後。

「母港自主」。船停靠在你自己的 Home & Harbor 哨站時，沒有任何倒數在跑，是船員最便宜的時間。以前你在哨站做東西、研究時，整艘船和哨站
都閒著；現在 bot 把這段時間拿來補下一趟和你手上工作要用的東西：船上的庫存、哨站的備品和收納，還有你在聊天裡喊要的材料。工作照價值排在
工作板上（和 2.21 起的所有工作一樣）；沒事做了就說一次、去休息。**玩家永遠優先**：bot 不拿你手上的、你正打開的櫃子或機器裡的，
也不拿你（或你開的機器）兩分鐘內放下或做好的東西。這一版排在 2.22 設計原本的水壓疏散之前，水壓疏散改到 2.22.3。

每一項行為都有自己的開關，在 `<HomeFixes>`（true＝新做法、false＝2.22.0），全部預設開；**`cwp_board legacy` 照樣讓整個回合回到 2.20.7**。

**實測：只做了離線檢查。2.22.1 從來沒有在遊戲裡或測試伺服器上跑過。** 四個平行做的套件，各自過 check-all，整合後整體審查一輪
（17 項，其中兩項重複：全部修正，見「審查修正」）。check-all：對遊戲 1.15.40.0 和 LuaCs 1.0.125 四種編譯、介面核對（252 個型別、
1421 個成員，沒有缺）、119 個補丁都找得到、結構、程式檢查、CWP100／CWP200（14 個領域、100 條格子說明）、XML、digest 自驗。

### 在母港你會注意到的
- **一個 bot 留船值班**（反應爐、火、漏水）：能做事的 bot 有 2 個以上才派；顧反應爐的人就算值班。會說一次「我留在船上值班，有事叫我。」
  其他人可以去哨站做事。
- **船上補到目標量**：潛水衣＝船員數＋1、氧氣瓶＝每件潛水衣 2 瓶（半瓶以上才算）、焊槍燃料 2、滅火器 2、備用燃料棒＝每座反應爐 2 根、
  電池＝每個船員 1 顆（`<HomeStock>`）。順序：先把船上散落的收回櫃子，再從哨站拿它留夠之後多的，最後用我們自己的加工台做
  （不用居民的工作站，不用你正開著或兩分鐘內用過的加工台），而且不吃掉救命目標（潛水衣、滅火器）要用的材料。
  氧氣瓶不自己做：原版的配方做出來是空瓶。
- **哨站有人照顧**：每台供氧和燃料機器的備品補到 2 個＋`<Home reserveoxygen reservefuel>`＋這次停靠用量的 1.5 倍，一趟搬滿口袋；
  船上超過目標量的東西搬去哨站的櫃子；哨站地上的東西放回哨站的櫃子；原版「收拾東西」對同一件東西拿起又放下的空轉不再發生；
  居民正在修的東西讓居民修。
- **拆解箱**：`cwp_storage decon <櫃子編號>` 指定一個櫃子，你放進去的東西由 bot 拿去最近的空解構儀，拆出來的收進櫃子。其他東西一律不拆，
  bot 也從不把東西放進拆解箱。
- **做完就休息**：待辦清空 30 秒後，一個 bot 說一次「家裡的事都做完了，我們先休息，有事叫我。」，有空的人去 idleroom（沒有就是靠碼頭
  最大的乾房間）休息，有新工作再起來。
- **停靠摘要**（主控台、`cwp_home`、`!狀態`，每次停靠無線電說一次）：`[CWP 母港] 停靠 N 分｜值班 …｜做完 …｜還缺 …｜要你決定 …｜要求 …｜待辦 …`。
- **出港**：召回時哨站的工作收工，身上帶著哨站東西的 bot 先放回哨站；出港整備清單多「家裡補不到：…」和「補給中：…」。

### 在聊天裡叫 bot 拿東西
一行開頭打 `!` 或 `！`（全形半形都可以；中文動詞後面不必空格；數量可以寫 `5`、`x5`、`×5` 或全形數字）。東西的名字可以用伺服器語言的
名稱、英文名稱或物品識別碼；`<HomeRequests>` 可以加自己的別名。不確定是哪一個時會私訊列出候選。

| 指令 | 英文 | 會怎樣 |
| --- | --- | --- |
| `!拿 鋼 5`（`!拿鋼5`、`!要 鋼 5`、`!送 鋼`） | `!bring steel 5`、`!get steel x5`、`!fetch`、`!give` | 有空的 bot 從船上或哨站拿 5 個鋼（最近的先）：放進你的背包，放不下就放進你正開著、沒在跑的加工台，再不行放你腳邊。一次最多 `requestmax`（20）個。 |
| `!做 潛水衣 2` | `!craft divingsuit 2`、`!make` | 用我們的加工台做，做好送過去。用到救命材料、一次最多 5 個、加工台都在忙時，回覆裡會說。 |
| `!缺`（站在加工台前）、`!缺 潛水衣` | `!need`、`!missing` | 把配方缺的材料拿來，加工台沒在跑時放進輸入格。 |
| `!取消` | `!cancel` | 取消你還沒完成的要求。 |
| `!狀態`（`!家裡`） | `!status`、`!home` | 私訊停靠摘要和你的要求。 |
| `!說明`（`!?`） | `!help` | 私訊指令說明。 |

指名：`!Brady 拿 鋼 5`、`!拿 鋼 5 @Brady`、`Brady; 拿 鋼` 或 `Brady；拿 鋼`（沒有 `!` 時，分號前面要是我們的 bot 名字才算指令，
所以平常聊天的「好；要先補氧氣」不會被當成指令）。主機也可以用 `cwp_home bring 鋼 5`。玩家端有跑 CWP 的 Lua 時，在加工台選著一個配方
6 秒（`fabdwell`）會自動把缺的材料送來；換配方或離開加工台就撤掉。

### 開關（false＝2.22.0）
`<HomeFixes loop watch rest requests fabhelp playerfirst fabseen stock craft deconbin surplus stationstock stationtidy summary
departure>`，數值 `settle`（20 秒）、`busyabove`（30）、`jobpriority`（24）、`restafter`（30 秒）、`deliverpriority`（45）、
`playerhold`（120 秒）、`fabdwell`（6 秒）、`requestmax`（20）、`surplusmargin`（1）。新元素 `<HomeRequests>`（別名）和
`<HomeStock>`（目標量、`stationkeep`、`maxjobs`）。工作板的種類 `keep`、`deliver`、`restock` 在 `<Board kinds>`。全部列在回合開始那一行，
`cwp_board legacy` 一起關。

### 新的主控台指令
- `cwp_home`：狀態（不在家／剛靠港／停靠中／有狀況／準備出港）、值班的人、待辦、家裡的工作和誰在做、休息、停靠摘要；
  `cwp_home bring <東西> [數量]` 替主機的角色要東西。
- `cwp_storage decon [<編號> | off <編號>]`：列出、指定、取消拆解箱。

### F3 裡要看什麼
- `[CWP 母港]` 每次狀態改變一行、停靠摘要、休息那一行；`[CWP 玩家要求] #N …` 每個要求和結果；`[CWP 庫存]` 目標補齊、開始補、補不到；
  `[CWP 哨站]` 哨站的搬運；`[CWP 收納]` 在家時每件東西每次停靠一行。
- 新的不變式監視器（紅字 `[CWP 稽核]【不變式】`）：I6 庫存有路（船上某個目標缺了 60 秒沒人補）、I9 在家不閒（有家裡的工作，有空的 bot 卻閒著）、
  I10 留船值班（停靠時船上沒人值班）、I11 有求必應（要求 3 秒內沒回覆）、I12 不拿玩家的東西（家裡的工作拿了不該拿的）。
- `cwp_board check` 多四組：母港、玩家要求、庫存目標、哨站，只印失敗。

### 給開發者
- 新的：`Logistics/HomeLoop`（`HomeLoop`、`HomeJobs`、`SubWatch`、`HomeBacklog`）、`Logistics/Harbor`（哨站備品、搬多的、收納、出港放回、
  摘要）、`Teamwork/Requests`（`PlayerRequests`、`AIObjectiveDeliver`）、`Work/StockTargets`（`StockTargets`、`DeconBins`）、
  `Crew/Ledger/TakeGate`、`Domain/Home`（聊天文法、物品比對、庫存目標、玩家優先規則、家裡工作的價值；純規則）。家裡的工作只經
  `HomeJobs.Publish` 上工作板的 Deliver 和 Restock 兩種。見 [ARCHITECTURE](docs/ARCHITECTURE.zh-TW.md)。
- 補丁 116 → 119：`Inventory.PutItem` 前置（I12，只讀）、`AIObjectiveCleanupItems.ObjectiveConstructor` 和 `AIObjective.OnAbandon` 後置（收拾空轉）。

### 審查修正（同樣的開關）
- bot 收東西時不會選拆解箱（以前收好的潛水衣、氧氣瓶可能被拆掉）。
- 加工台、解構儀的輸入格和正在跑的機器裡的東西，不算庫存也不收：補庫存不再把你的材料或排著要拆的東西從機器裡拿出來。
- 平常聊天裡的全形「；」不再被當成指令；沒有 `!` 時只認「我們的 bot 名；…」。
- 你自己要東西時，只有「你自己」剛做好、剛放的不受兩分鐘限制，別的玩家剛做好的照樣不拿。
- bot 送進加工台或放在你腳邊的東西算你的（`playerhold` 秒內不會被收走）。
- `!做` 的東西真的會送過去；成功時也說出排程的提醒；工作板沒開時回覆說會放在加工台。
- 2.22.0 一次搬一個的哨站補貨，只有工作板真的接 Restock 時才讓出（`cwp_board off|shadow` 或連續失敗被擋下時照舊搬）。
- 氧氣瓶不再為了目標量去做（原版做出來是空的，缺口永遠補不起來、鋁會被用光）；做出來不算數的目標都不做，並說明原因。
- 自動送材料在你換配方或離開加工台時撤掉。
- 送東西給玩家不受哨站人手上限限制，正在做家裡雜事的 bot 也可以接（排在有空的人後面 60 秒），不會一邊收地板一邊說「大家都在忙更急的事」。
- I12 只看家裡的工作本身拿的；原版自己拿的（潛水衣換氧氣瓶、加燃料）不再被當成違反玩家優先。
- 整修的待辦只算有人修得了的裝置，沒人技能夠的不再讓大家一直不休息。
- 送東西要真的在做滿 5 分鐘才放棄（被擋下、暫停的時間不算）；一次走不到、之後走到了，不會再被送回去；送回去的原因不是你走遠時，照實說原因並再試一次。
- 全船矩陣的「母港」：有套件關著時是「部分」並寫出哪些開關關了，不再是「有做」；「應對」永遠是「部分」（哨站被攻擊沒有專門對策；哨站的研究和居民的工作站不碰）。
- `cwp_home` 的「做完」算上哨站的搬運；I6 同一個目標每次停靠最多一行。

### 已知問題
- 這一版完全沒在遊戲裡跑過。各個數值（`settle` 20、`busyabove` 30、`jobpriority` 24、`deliverpriority` 45、`playerhold` 120、
  `fabdwell` 6、`restafter` 30、送東西時雜事的 60 秒）是推想的，沒有量過。
- 哨站被攻擊沒有專門的對策；哨站的研究和居民的工作站不用。
- 放在你腳邊的東西只保留 `playerhold`（120 秒）；之後地板巡查可能收走。
- 要做好幾個的 `!做`，做好的會陸續送；還在跑的加工台裡的要等它停；一直找不到做好的東西時 10 分鐘後取消並說一聲。
- 原版自己拿東西（潛水衣的氧氣、反應爐燃料、滅火器）還是不經過「不拿玩家的東西」的把關，可能拿走你剛放好的氧氣瓶；I12 不報這些。
- 水壓疏散、不是反應爐造成的缺電，改到 2.22.3。

## [2.22.0.2] - 2026-12-17

12-17 第二局（K-01 Nautilus 對敵船）的緊急修正：艦長用我們唯一的脈衝鐳射打敵船，打中在船外補洞的船員；去救她的 bot 卡在船外，
接著又站到砲口前（一分鐘內光束打中倒下的人和救她的人 35 次）。每一項都有自己的開關（false＝2.22.0.1），全部預設開；
`cwp_board legacy` 照樣讓整個回合回到 2.20.7。

**實測：只做了離線檢查。** 2.22.0.2 沒有在遊戲裡或測試伺服器上跑過；是照 12-17 的伺服器紀錄、K-01 的潛艇檔和反編譯的原版程式推出來的。
check-all：對遊戲 1.15.40.0 和 LuaCs 1.0.125 四種編譯、介面核對、121 個補丁（92 個方法）都找得到、結構、程式檢查、XML、digest 自驗。

### 修正
- **玩家開砲不再打穿自己的船員。** 玩家操作我們的砲塔開砲時，只要這一砲的路線上（砲管方向、砲彈整段射程、散布）有我們的人在水裡
  （活著，倒著也算），這一砲就不發：不耗彈藥、不耗電，充能照留，射線一清下一次按就會發。玩家會收到伺服器訊息，說誰擋在哪座砲前
  （最多每 4 秒一次；第一次附上怎麼關掉）。原版每一發砲都在伺服器的 `Turret.TryLaunch` 發射，所以不用動用戶端，也不會不同步。
  開關：`<CombatFixes playerguard>`（設 false 就照開）。
- **bot 砲手開砲那一刻照實際射線再查一次。** bot 砲手開砲前的檢查只看砲塔到目標中心那條線、多 2.5 公尺。12-17 操作同一座脈衝鐳射的
  bot 打中船外補洞的人：鐳射是光束，打偏就一直飛；砲管在瞄準點 10 度內 bot 就開；剛從破口游出去的人（離缺口 1.5 公尺內）原版仍算在船內，
  檢查就把她略過了。現在發射那一刻再照砲管實際方向、整段射程查一次。開關：`<CombatFixes turretlane>`。
- **有人操作的砲塔射線上不站人。** 我們的砲塔正在開、在充能或（bot）瞄著目標時有一條射線：從砲塔沿砲管、長 `lanerange`（100 公尺）、
  寬 `lanewidth`（1 公尺）再加砲彈本身的碰撞體和爆炸半徑（脈衝鐳射 1.5 公尺），隨散布變寬。船員用每個肢體的碰撞體判斷，跟遊戲判命中一樣；
  在完整房間裡的人有牆擋，不算。船外身體在射線裡的 bot 重新規劃路線（射線裡的船外路點跟致命水壓一樣貴），對操作那座砲的玩家說
  「[player]，我在砲口前面，先別開砲！」（每 30 秒一次），不是在救人、陪同或切開進來的就回船內（「我在砲口前面，先回船內！」）。
  開關：`<CombatFixes muzzlelanes lanerange lanewidth>`。
- **沒有防誤傷的射線，救人先等。** 倒在一座沒有防誤傷的砲（關了 `playerguard` 的玩家）射線裡的人，出艙救援和 CWP 的增援先等，
  最近的 bot 用無線電請砲手先別開砲；有防誤傷就照救，出去的人說「[player]，我要出去救 X，先別開砲！」。開關：`<CombatFixes lanerescue>`。
- **不出艙期間補洞的人也留在船內。** 12-17 不出艙的期間補洞的人還是出去了：原版焊槍在水裡是手動轉向（直直游向缺口、再沿缺口橫移），
  不走路點，所以 2.22.0.1 管船外路點的規則看不到；那段牆又已經被打穿。現在不出艙期間，在水裡補外牆破洞的 bot 身體一離開房間，
  先往房間中間游回去。開關：`<CombatFixes stayholes>`。讓救人的人出去的例外也照實標示：是 CWP 自己派的增援
  （「增援 X（船員自己派的…）」），不是「玩家的命令」。
- **船外過不去的路段改走別條。** 兩個 bot（一個拖著另一個）在 K-01 同一段船外路點（貼在斜船殼板下 0.1–0.4 公尺、就在左下脈衝鐳射底下）
  卡了三分多鐘，要去的入口換了四個都走這段。現在船外的 bot 重新規劃也沒用而放棄一段路時，`edgememory`（300）秒內大家船外的路線都避開那一段
  （沒別的路才走），下一個入口、拖人回船都改繞別邊。說一次：[CWP 卡住] … 和「這邊過不去，我換條路回船！」。
  開關：`<ShipFixes outsideedge edgememory>`。

## [2.22.0.1] - 2026-12-17

12-17 那局（敵船任務）的緊急修正。每一項都有自己的開關（false＝2.22.0），全部預設開；`cwp_board legacy` 照樣讓整個回合回到 2.20.7。

**實測：只做了離線檢查。** 2.22.0.1 沒有在遊戲裡或測試伺服器上跑過；是照 12-17 的伺服器紀錄和反編譯的原版程式推出來的。
check-all：對遊戲 1.15.40.0 和 LuaCs 1.0.125 四種編譯、介面核對、117 個補丁（90 個方法）都找得到、結構、程式檢查、XML、digest 自驗。

### 修正
- **敵船的船員被當成自己人。** CWP 把「有第二艘主船」當成 PvP，就把兩隊都當成船員。可是敵船任務也會佔那一格（原版
  `SubmarineEncounterMission` 會設 `Submarine.AnotherMainSub`），所以 12-17 那局 CWP 發隨身武器給敵船船員、整理他們的口袋、
  管他們的砲塔開火、把他們當病人，也從來不把他們和敵船當威脅（開局自檢就說了：「近身協同（Team2）…被當成船員」）。
  現在只有真的 PvP 回合才兩隊都算自己人。開關：`<CombatFixes encounterteam>`。
- **有武裝的敵船在附近時，沒人出艙。** 兩個補洞的人在船外被敵船的電磁槍打死。原版從船內補船殼破洞；他們是原版的「找安全處」
  帶出去的，穿著潛水衣的 bot 找路可以走船外。現在只要有砲塔能用的敵方船艇在 `stayrange`（80 公尺）內，或最近 `stayhold`（30）秒內
  有船員被敵方船艇上的人打中，bot 的路線就不准離開船殼，已經在船外的叫回船內（「敵船在開火，我先回船內！」），CWP 的出艙焊補也先等。
  例外：玩家下的陪同命令、出艙救倒下的人、從外面切開進來的人。開始和結束時主控台會說（[CWP 不出艙]）。
  開關：`<CombatFixes stayinside stayrange stayhold>`。
- **讓出好裝備的人不會因此吃大虧。** 12-17 有個 bot 把 Combat Engineer 脫下來讓給隊友，自己換成司務長服裝（評分 19.8→2.8）。
  現在只有換上的東西差不多好（最多少 25% 或兩個差距），或自己不是前線而對方多的分至少是自己少的兩倍，才會讓。
  會被留給前線的裝備也不讓出去（12-17 那件留給前線的人，結果他從來沒拿），別人也不把留給前線的裝備算成自己的。
  主控台說原因（「X 不把 … 讓給 Y：…（fairyield）」）。開關：`<GearFixes fairyield>`。
- **玩家沒有潛水衣時，bot 拿一件給他。** 12-17 艦長沒穿潛水衣被水壓壓死；互助差事要等房間已經致命才開始，又找不到有氧氣瓶的潛水衣。
  現在船上清醒的玩家身上沒穿也沒帶潛水衣，而他的房間已經致命、或 `playersuitahead`（120）秒內會致命時，最近的空閒 bot 去拿潛水衣，
  沒有氧氣瓶就先裝一瓶，交給玩家（放進背包，放不下就放在腳邊）。每個玩家一個 bot，走原本的互助差事；絕不從別人身上拿。
  無線電：「[player]，你沒有潛水衣，我去拿一件給你！」。開關：`<ShipFixes playersuit playersuitahead>`。

### 沒改，記下來
- 完好或受損的牆段在整段打穿以前都擋得住子彈（見 [VANILLA-NOTES](docs/VANILLA-NOTES.zh-TW.md)）；補洞的人是在船外被打中的。

## [2.22.0] - 2026-12-17

2.22 全船設計的第一步「骨架＋沉船與空氣」（[設計文件](docs/design/2.22-DESIGN.zh-TW.md)）。全船分成 14 個領域，每個領域回答五格
（準備、察覺、應對、善後、回報），加上一本全船帳（倒數和存量）和三個只讀的不變式監視器。行為上只改四件事：船已過重下沉時壓載艙的破洞
不再延後、沒人掌舵時自動駕駛把下沉的船往上開、空氣和致命水壓上船況通報（加上製氧機的需求）、傷兵退下改成有逾時的狀態機。每一項都有自己的開關
（true＝新做法、false＝2.21.3），全部預設開；**`cwp_board legacy` 照樣讓整個回合回到 2.20.7**。2.20.7 的舊路和之前所有修正開關都保留
（拆掉排在 2.22.7）。

**實測：只做了離線檢查。2.22.0 從來沒有在遊戲裡或測試伺服器上跑過。** 四個平行做的套件，各自過 check-all，整合後整體審查一輪
（16 項，其中兩項重複：全部修正，其中三項只修一部分，見「審查修正」）。check-all：對遊戲 1.15.40.0 和 LuaCs 1.0.125 四種編譯、
介面核對（247 個型別、1400 個成員，沒有缺）、116 個補丁（90 個方法）都找得到、結構、程式檢查、新的語意規則 CWP100／CWP200、XML、digest 自驗。
設計裡上浮的 3 分鐘情境短跑取消了；「伺服器寫入駕駛台會不會真的帶動壓載泵浦、多人時會不會同步到玩家」改用反編譯的原版程式回答（見下面）。

### 你會注意到的
- **沒人掌舵時，下沉的船會往上開。** 沒有玩家在導航終端、沒有 bot 奉命駕駛、船過重在下沉，而且到壓壞深度不到 `ascendat`（600）秒、
  或乾艙淹過 `ascendflood`（一半）時，自動駕駛把目標定在船上方 20 公尺，壓載艙就會排水。每次下沉在無線電說一次：「船在下沉，我把船往上開！」。
  你一碰駕駛台就馬上交還（「[你]，船交給你開了；剛才船在下沉，我在往上開。」），你離開 10 秒後 CWP 才會再碰。駕駛台沒電或壞了會說沒辦法。
  不再下沉 5 秒（還是過重時要 60 秒）就停止，改回原地待命；停下後一分鐘內只有壓壞時鐘夠短才會再開。
- **船已過重下沉時，壓載艙的破洞照補。** 以前船已經太重時，拿到壓壞深度的時鐘去比 300 秒的浮力線，壓載艙的破洞就延後
  （12-10：壓壞時鐘 1712 秒時，壓載艙 B 的 8 個破洞「先不派人補」）。
- **船況通報有空氣和水壓。**「X 一帶空氣 N 秒」「Y 將有致命水壓（N 秒）」（5 分鐘內、船員知道的房間；已經發生的寫成「空氣不夠了」
  「已經是致命水壓」）。有人在、剩不到 2 分鐘的房間上無線電，每間每次一句（決定 D7）；其他只上船況通報和 F3。
- **空氣在倒數時，磨損或壞掉的製氧機會啟動損管**，由損管的空氣任務去修；反應爐沒供電、製氧機沒電時，派人去反應爐。
- **傷兵不會一秒內來回。** 生命要高出受傷門檻 `casualtymargin`（10）點、維持 `casualtysettle`（20）秒才回去工作；
  去醫官那邊的路真的走不通，才喊一次人幫忙。

### 開關（false＝2.21.3）
- `<ShipFixes ballastsinking ascend ascendat ascendflood airalert airneed>`；`<CareFixes casualtymachine casualtysettle casualtymargin>`。
  `<Helm enabled="false">` 也讓上浮不碰駕駛台。全部列在回合開始那一行，`cwp_board legacy` 一起關。

### 新的、只讀
- **`cwp_matrix`**：全船能力矩陣，14 個領域 × 5 格，每格是 ●（有做）◐（部分）○（只有原版）✕（沒有）或「關」（開關關掉）；
  `cwp_matrix <領域或編號>` 看那一列每一格的原因，`cwp_matrix 全部` 看全部。這張表由程式每秒的回答產生，不是手寫的。
- 載入時一行 **`[CWP 相容] 綁定 N/N`**：CWP 用到的原版方法都找得到；找不到的每個一行紅字，寫出因此停用了什麼。C# 部分完全沒有載入時，
  Lua 會在回合開始印一行紅字（多人遊戲也告訴房主）。
- **不變式監視器**（`[CWP 稽核]【不變式】`，紅字；`[CWP RESULT]` 多 `inv=N`）：I1 10 分鐘內的空氣、致命水壓、壓壞深度倒數，要有人在處理，
  或說了為什麼沒人能處理；I2 狀態機不會卡在某個狀態超過逾時；I5 玩家正在用或 10 秒內用過的裝置，CWP 不會沒先說就改。
- `cwp_board check` 多四組：全船矩陣、帳本、相容與不變式、船況修正。只印失敗。

### F3 裡要看什麼
- 載入時 `[CWP 相容] 綁定 N/N` 是綠的。
- 船進水時：`[CWP 損管] 船已過重下沉：壓載艙破洞照補…`、`[CWP 掌舵] 船在下沉，自動駕駛往上開…`、`停止上浮：…`、`玩家接手，交還…`；
  `[CWP 通報]` 有空氣或水壓項。
- 打完一場：`[CWP 狀態] 傷兵 X：退下 → 治療中 → 觀察中 → 在崗`，而且沒有 `【不變式】I2` 那一行。
- 回合結束：`inv=` 的數字。每一行 `【不變式】` 都應該對得到一個已知的缺口；請貼上來。

### 給開發者
- 新增：`Domain/Ship`（倒數、存量、需求、違規；純）、`Domain/Machines`（狀態機規格和傷兵狀態機；純）、`Board/Domains`（`ShipDomain`、
  `Stage`、`DomainHost`、`cwp_matrix`）、`Board/Machines`（`Tracked`、`MachineWatch`）、`Crew/Ledger`（`ShipLedger`、`ItemScan`、
  `PlayerTouch`、`Actuate`）、`Foundation/Compatibility/Bindings.cs`、`Foundation/Priorities/Bands.cs`、`App/Domains`（14 個轉接領域）、
  `App/Outcomes`（監視器）。見 [ARCHITECTURE](docs/ARCHITECTURE.zh-TW.md#全船領域和帳本2220)。
- `inspect` 有兩條語意規則：CWP100（`Bands.cs` 以外不能有 59.x 的優先度常值）和 CWP200（每格的說明是常數、每個領域都在
  `DomainList.Create` 建立、沒有只會 `throw` 的格子），以及 `bands` 指令。

### 審查修正（同樣的開關）
- 傷兵狀態機：昏迷、癱瘓或被擊暈的 bot（原版這時不跑它的 AI）先放下它的狀態機，I2 不會再報它卡住，醒來也不會喊「過不去」；
  只有去醫官那邊的路真的走不通才喊人。
- 上浮：船還過重時不會和原地待命輪流切換（過重時要 60 秒沒下沉才停，停下後一分鐘的遲滯）；`<Helm enabled="false">` 時不碰駕駛台；
  沒在下沉的那一秒不去找駕駛台；只有自己船員的駕駛命令會擋住它（海盜永遠有駕駛命令）。
- 2.20 的駕駛值班原地待命不會再被當成 I5（它自己那一行先印）。
- I1 不看損管 horizon（600 秒）以外的倒數；斷電時，電力任務也算有人在處理空氣。
- 製氧機的需求只看 horizon 內的倒數，磨損的製氧機寫成磨損（附出力），不寫成壞了；派不了人時每一間的倒數都宣告。
  倒數已經是 0 的寫成正在發生，不寫「0 秒後」。
- 壓載那一行要一分鐘沒下沉才算新的一次；2.22.0 開關關掉時，矩陣那一格寫出還在跑的舊做法；效能自檢的工作板和全船領域各自有預算。
- 部分不採納：低於原版維修線（80%）的製氧機照樣算要修（這是損管自己的裝置規則，改了需求和威脅會不一致）；
  已知破洞、但幾分鐘沒人看的房間，致命水壓預測照樣不動（那是從船員知道的東西算出來的預測；自檢改成已知破洞也算知道這間）；
  `<Upkeep enabled="false">` 時「保養・應對」照樣是 ●（修理的排序不看這個開關）。

### 上浮的原版依據（反編譯，1.15.40.0）
- `Steering.Update` 沒電時在送出任何訊號之前就返回。自動駕駛開著、一秒內沒有 `velocity_in` 訊號時跑 `UpdateAutoPilot`；有要維持的位置時，
  `TargetVelocity` 往 `GetSteeringVelocity(pos, 10)` 靠（目標在 500 單位以外就是全速）。每一格送出
  `velocity_y_out = lerp((中性壓載 × 100 − 50) × 2, −100 × sign(y), |y| / 100)`；泵浦的 `set_targetlevel` 把它變成目標水位
  `InverseLerp(−100, 100, v) × 100`，全速「往上」就是 0%：壓載排水。
- 手動駕駛每一格都把 `TargetVelocity` 拉回玩家的輸入，所以上浮寫的是 `AutoPilot`、`MaintainPos`、`PosToMaintain`。多人時 `unsentChanges`
  讓終端送出伺服器事件（最多每 0.1 秒一次），帶著自動駕駛和位置；泵浦和船都在伺服器上模擬。玩家在終端操作時用 `ServerEventRead`
  蓋掉自動駕駛：這就是交還。
- 上浮需要駕駛台的 `velocity_y_out` 接到泵浦；沒接的船，`cwp_board check` 會印「A2 上浮：駕駛台的 velocity_y_out 接到泵浦」失敗。

### 已知問題
- 這裡的東西都沒有在遊戲裡跑過。門檻（`ascendat` 600、`ascendflood` 0.5、過重時 60 秒、I1 裡駕駛台寫入算 5 秒、`casualtysettle` 20、
  `casualtymargin` 10）是推出來的，不是量出來的。
- 上浮只會直直往上：不閃避地形、冰刺或洞頂，之後也不會繼續開（2.23）。駕駛台沒接到壓載泵浦的船不會動。
- 致命水壓來之前沒人撤離或關門（2.22.1）；反應爐以外原因的缺電只宣告（2.22.1）。過不去的傷兵只記成搬運需求，照顧計畫（2.22.4）之前沒人接。
- 製氧機低於原版維修線（80%）就算要修，和損管原本一樣；它的出力是照耐久的平方下降，那一行會寫還有多少出力。
- 房間的致命水壓預測用船員最後看到的水量（沒看過＝乾的），所以沒人去看的房間，已知破洞的預測會一直不變，直到有人看到。
