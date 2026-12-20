# 更新紀錄

2.6.0 以前的版本對應 Barotrauma 1.13；2.6.0 起對應 Barotrauma 1.15 與 LuaCs 外掛版。各版完整說明寫在遊戲內的 `priorities.xml`。
[English](CHANGELOG.md)
2.22.9 以前的版本在 [`docs/history/`](docs/history/README.zh-TW.md)（2.22.10 原文搬過去）。

## 2.22 一頁看完（2.21.3 → 2.22.10）

從 2.21.3 到 2.22.10，CWP 從許多各自的幫手，變成每個船上系統都發布到**一個工作板**。工作板把每件工作交給一個 NPC，當成有人盯著的租約；
用預期的人命計價（每條命一樣重，玩家 = NPC = 乘客），從不派人去變成第二個傷患，把玩家算成人手但從不指派。你的命令永遠優先。
從 2.22.9 起，**關掉功能就是原版**：2.20.7 的路徑和 `cwp_board legacy` 都沒了。2.22.10 把這條線整併起來：除了出港召回，船員沒有新行為。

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

完整清單、預設值、範圍和說明在 [docs/generated/SETTINGS.md](docs/generated/SETTINGS.md)。2.22.10：273 個功能開關（false = 那個行為用原版）、
373 個數值、16 個維運設定，以及分頁「進階（暫留，2.23 決定）」上 **48 個暫留的還原開關**，它們的 false 仍跑 2.22.8 的行為。
留著是因為擁有者還沒在 2.22.8 或 2.22.9 玩過一回合（D-10.1），由 2.23 決定。2.22.10 有五個舊還原開關改成功能開關（D-10.2）：
`<HomeFixes stationadvice endtags widthfold stationpatient>` 和 `<CombatFixes armoryammo>`。2.22.10 新增：`<Departure recall="true" recallwait="90">` 和 `<BoardFixes dockscope="true">`。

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

## [2.22.10] - 2026-12-21

整併，2.22 的最後一版。只有一個新行為：**出港召回**在任何哨站都有，而且是工作板工作，沒回船的人都點名並說明原因。其他都是把 2.22 這條線
整成一體：每條跨版本的規則都有會失敗的檢查，文件依船上系統重寫、部分從程式產生，2.22.9 暫留的還原開關也做了決定（暫留到 2.23）。
**玩家算人手但從不被指派。你的命令永遠優先。**

**測試：只有靜態檢查，從沒在遊戲裡跑過。** 一個契約步驟（C0）、四個工作包（K1-K4）、一次整合和一次複查修正，每一步都通過 pre-commit 的選定檢查；
沒有完整的 check-all（擁有者的規則）、沒有測試伺服器、沒有單元測試、沒有遊玩。2.22.8 和 2.22.9 也還沒玩過。

### 更正
- F-28（2.22.7 和 2.22.8 的「D2 仍未達成」）已經在 2.22.9 的「更正」裡更正；那兩段現在原文搬到 `docs/history/CHANGELOG-2.22.zh-TW.md`。
  沒有其他要更正的。

### 你會注意到
- **出港召回**（`<Departure recall="true" recallwait="90">`，新；要工作板的 job）：回合開始五分鐘後，玩家在靠港後坐上船員潛艇的駕駛台滿
  `<Home recalldwell>` 秒，停靠任何哨站或自己的站時，在船外的每個船員 NPC 都會拿到一件釘住的工作板工作回船。照玩家命令做事的 NPC 只點名、不移動；
  正在做救命工作的 NPC 有寬限時間。`recallwait` 秒後，沒回來的人點名一次並說明原因（倒下了、受傷、被命令了、走不到、在救人、還在路上）。只要還有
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
- 回合報告多了「出港」（`召回 n 次、回船 a 人、沒回 m 人（…在路上 k…）、離港時在外面 l 人`），「效能」多了「計時器」（錯開的計時器、同一幀最多幾個），
  「庫存」多了重算時間。RESULT 多了 `recalls recall_back recall_missing recall_left recall_unknown timers_peak why_none invariant_fail dock_scoped`。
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

### 效能目標 T1-T9（§11）
2.22.9 和 2.22.10 都還沒有回合，所以基準是 2.22.6 的 12-18 回合。2.22.10 拿掉了量到最差的幾項（追蹤事故紀錄移出 AI 補丁、海圖防抖、停靠時的名冊範圍、
路徑快取同一起點、不配置記憶體的重算）；這些都還沒量過。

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
