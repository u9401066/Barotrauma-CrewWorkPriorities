# 程式架構

說明 Crew Work Priorities（CWP）怎麼組成，以及為什麼這樣設計。每個類別的用途、登錄了什麼、被哪些子模組使用，
都列在自動產生的[模組索引](MODULES.md)（英文說明，模組名稱與遊戲內相同）；要修改程式請看
[貢獻指南](../CONTRIBUTING.zh-TW.md)。[English](ARCHITECTURE.md)

## 裝備預覽

GearCompare 於遊戲介面繪製尾端讀取本機購買列及配方，只比較當前角色的手持物或對應穿戴欄。移入品項立即重查，持續停留時每秒最多四次檢查換裝。顯示物品定義的基礎數值，另列可確定的品質。面板不參與輸入、資源預留或網路傳輸。

## 2.28.3 任務接續

同一船隊共用派工板，一件工作只有一個鍵和一名承接者。緊急及個人檢視沿用原有工作。
實際指派、預估行程分開列示。送達用品與傷患恢復分開驗收。交接時重新確認主救、外勤裝備及砲位就緒條件。
現場狀態改變後重評複查需求，各步驟由原負責功能查驗實際結果。
不同人、不同機台要做相同的單件裝備，須能區分實體材料與各自成品。整批備藥仍互斥。
請求人暫時失能時，在期限內保留已開工的訂單。維持個人物品的取用限制。

## 2.28.2 裝備選擇

工具本身的能力與相容耗材分開判斷。燃料、電量、氧氣或彈藥不足時優先補給，不能據此推論工具磨損。
領用時看眼前能否使用，提議製造時比較長期效益。保護玩家指定物品、任務保留物、治療及使用中的裝備。
讓裝和借物都要有可信的方式得知需求，交付前重驗持有人、可用存量及取用權。

## 2.28.1 背包與任務

換裝先比較能彼此通報的船員需求。請示使用共用櫃中的預裝背包時，伺服器會記住領用人、來源與內容，抵達後重驗。
收納與攜帶帳本共用小包辨識。自動存放只往背包內多看一層，通用格和指定物品能放的格子分開計算。
備藥分工依實物所有者記帳。

## 2.28 的分工與回報

**製作交接**。一隊同時一個請示視窗，分別追蹤各申請人和製造台。換人前撤銷舊工作的開工權，醫療取料時核對實物。

**請製流程**。船員請示 → 船隊內核准 → 派工 → 出料事件 → 領裝或補藥。病患交由原醫療調度處理。派工前重查配方和保留量以外的材料。

**合作派工**。App 將工作編號對應到目標。派工板在同一輪處理可並行的工作，出價前檢查前置條件，授予時再確認。相依工作可等資源釋出或主責到位。各功能仍負責現場安全與最終結果。查詢時合併待辦、實際派工與出艙令，短期結果按船隊與回合隔離。

**任務站**。陪同目標會比對領隊所在房間和當局任務選中的站點。親自指派的隊員能繼續跟隨、掩護和救護，站點權屬維持原樣。友站失去路線時可沿領隊足跡跟進，無權破門。乾路判定看兩端環境，途中的防護由原版逐段檢查。隊員必須在同一站內、距領隊 7.5 公尺以內並看得見對方才回報會合。派工會確認陪同目標裡的救護動作與現場接觸，送藥、其他患者、缺人復甦仍可求援。原版救護結束後，若清醒領隊的出血持續減少、生命回升，隨行醫護可在身邊複查最多七秒。失去視線、惡化或停止改善就重新評估。

**出擊簡報**。安全官留船籌備，由真人領隊決定是否出發。只採用可辨識的敵艦與有敵對證據的站點。建議人選與實際陪同名單分開。公庫只計可動用裝備，槍、實彈與不明容量分開列。只對可見的外穿裝備提出建議，記憶限於同一安全官和玩家的短期目擊。戰況改變、指揮官更換或失去目標時重新檢查。既有派工板保留交戰、掩護和撤離的決定權。

派工板授單及開始執行前會核對外部保留。某名船員的查詢出錯，只延後重查該項。救命任務和已在進行的工作都不會因過期回覆而停下。

路徑快取保存路線及沿途的門。派工估時與自檢都重讀門的開關狀態，原版新路徑仍以 25% 或兩秒的容差核對。充氣架本身的電壓條件和製氧機的工作門檻各自判定。停電後管內殘流不能證明還能持續補氣。

外勤交接氧氣瓶前，先扣掉要送出的那瓶，確認餘氧仍足以返航。隊員會核對誰已出艙、接近得到對方且餘氧足夠。已有合格的同伴在送氣時優先讓他完成。到達後重新確認對方是否仍缺氧，以及自己是否仍留足返程用量。

目擊者即使無法說話也能自保。轉告同伴要有人聽得到或有能通話的無線電，入侵者移動後需要新的目擊，水位警報只提供水位資訊。玩家看見視窗之前，請示仍可能中斷。急救每個角色都要分別確認有人在做。召回的船員確實登上己方船艦後才算回船。

戰鬥整備分開列出這次所需的值勤砲位和全船可用砲位。外勤隊員即使集結也可能還缺裝備。兩種報告沿用實際工作條件，查詢時不會另外派工。

搬運居民時目的地限於站內。在自家站靠泊，玩家剛移動的可攜包在保護期內連同內容物受到保護。同一固定櫃內散放的物品仍可使用。解纜後站內警報不會連帶暫停本船的日常工作。

## 重點

- CWP 是 C# 外掛。LuaCs 會在遊戲啟動時編譯 `CrewWorkPriorities/CSharp/Shared` 底下所有 `.cs`，玩家不需要另外建置。
- 只在模擬 bot 的那一端運作：伺服器或單人遊戲（`Config.IsAuthority`）。
- 它的時鐘是 `GameClock.Now`（`Foundation/Modules`，2.25.1），單人遊戲暫停時停住；那時每一格的掛鉤只寫紀錄檔。伺服器不會暫停。
- 用 [Harmony](https://harmony.pardeike.net/) 補丁改變 bot 的行為（2.26.0 在伺服器上有 101 個補丁、98 個原版方法，遊戲本體 102 個、99 個（2.27.0 起 103 個、100 個：玩家自己 F3 的 `QuietConsole`）；2.25.2 是 99 個、97 個；2.22.6.1 是 90 個、88 個；2.22.6 是 89 個、87 個：醫療的同方法合併；2.22.2 是 98 個；之前 124 個、94 個），
  並讓 bot 執行原版的工作目標（其中一些是自己的子類別）。不覆寫任何遊戲內容。
- 每項功能都會**自己登錄**：補丁、定期呼叫的函式、回合開始時要做的事，以及設定。功能之間彼此隔離，一個出錯不會影響其他功能。
- 2.21.0 起，**誰做什麼**由**工作板**決定：功能把要做的事公告出來，每件事用一個有人盯著的租約交給一個 bot（見[工作板](#工作板2210)）。
- 原始碼分成**六層**。每個資料夾只能用同一層和下層的程式，不能用上層的。`tools/inspect.ps1 check` 會照 `tools/structure.txt` 的分層自動檢查。

## 分層

**哪一層可以用哪一層？遊戲、LuaCs 和你的設定從哪裡進來？**

```mermaid
flowchart TB
    subgraph G["Barotrauma + LuaCs（伺服器或單人遊戲）"]
        G1["原版 AI：SortObjectives、<br/>CalculatePriority、工作目標"]
        G2["LuaCs think（伺服器每一格）、<br/>roundStart"]
    end
    subgraph C["CWP：CrewWorkPriorities/CSharp/Shared"]
        L6["6 組裝 App、Dev<br/>ModuleList、Wiring、Heartbeat、<br/>BoardKinds、RosterClaims、cwp_board check"]
        L5["5 功能<br/>Work、Combat（含出擊簡報）、Medical、DamageControl、<br/>Escort（含站內任務）、Logistics……Integrations"]
        L4["4 工作板 Board<br/>WorkFeed、Roster、Leases、Executor、<br/>WorkBoard、ShipMode、Machines"]
        L3["3 船員共用 Crew<br/>WorldState、ShipFacts、Awareness、<br/>Speech、Ledger"]
        L2["2 基礎 Foundation<br/>Modules、Config、ItemCatalog、<br/>Compatibility、FrameDriver、Phases"]
        L1["1 純規則 Domain<br/>ClearingHouse、Machines、船的模型<br/>（不用遊戲型別、不讀時鐘）"]
    end
    S["priorities.xml +<br/>ModConfigs 的 settings.xml"]
    L6 -->|"可以用"| L5
    L5 -->|"可以用"| L4
    L4 -->|"可以用"| L3
    L3 -->|"可以用"| L2
    L2 -->|"可以用"| L1
    L6 -.->|"Wiring.Connect 接上<br/>下層宣告的委派"| L3
    L5 -->|"Harmony 補丁改 98 個方法<br/>（Modules.PatchAll 安裝）"| G1
    G1 -->|"SortObjectives 的 prefix"| L6
    G2 -->|"FrameDriver.Frame：每格一個相位"| L2
    L4 -->|"WorkBoard.Apply：建立、綁定、<br/>移除工作目標"| G1
    S -->|"Config.Load、PollForChanges"| L2
    L5 -.-> TOOL["工具效益與耗材分開核對"] --> ORQ["StockTargets 與 CrewDecisions"] --> ORB["核對授權、物資與交接"] --> L4
```

| 層 | 資料夾 | 內容 |
| --- | --- | --- |
| 6. 組裝 | `App`、`Dev` | `App` 把所有東西組合起來：外掛進入點、功能清單與順序、下層呼叫上層的接線（包括工作板接到各功能的 `BoardKinds`、`RosterClaims`）、報告與事件紀錄。`Dev` 是回合中的自檢（`cwp_board check`）；測試通道在 `tools/devtest`，不在模組裡（2.27.0）。 |
| 5. 功能 | `Work`、`Teamwork`、`Combat`、`Medical`、`DamageControl`、`Logistics`、`Escort`、`Hauling`、`Exploration`、`Navigation`、`Duties`、`Integrations` | bot 會做的事。功能之間可以互相使用。它們把工作公告到工作板，向工作板要租約。`Integrations`（2.22.2）每個其他模組一個資料夾：`integration.xml`（怎麼偵測）、它的醫療資料包，有程式轉接的話也在這裡（Neurotrauma）。 |
| 4. 工作板（2.21.0） | `Board` | 工作板：待辦（`WorkFeed`）、名冊（`Roster`、`PlayerWatch`：誰有空、看得到哪些玩家在做事）、租約（`Leases`）、把租約套到優先度上的執行器（`Executor`）、船艙圖（`HullChart`）、每秒的計算（`WorkBoard`）、心智（`Minds`、`TraitSource`）、紀錄和 `cwp_board`（`Journal`、`BoardConsole`）；還有全船狀態（`Board/Ship`）和追蹤中的狀態機（`Board/Machines`）。這一層從不直接叫功能的名字。 |
| 3. 船員共用 | `Crew` | 各功能共用的資訊：狀況（`WorldState`、`ShipFacts`）、誰知道什麼（`Awareness`）、船員怎麼說話（`Speech`，以及 2.21 多語台詞用的 `Lines`）；2.22.0 起還有全船帳本（`Crew/Ledger`：`ShipLedger`、`ItemScan`、`PlayerTouch`、`Actuate`）。 |
| 2. 基礎 | `Foundation` | 所有程式的基礎：模組引擎、設定與 profile、物品用途、相容性和效能量測。這一層不知道有哪些功能。 |
| 1. 純規則（2.21.0） | `Domain` | 不碰遊戲、只處理一般數值的規則：工作的鍵和公告、租約的准入、指派（`ClearingHouse`、匈牙利演算法）、人少時的排序、工作板的不變量、船艙圖的距離、心智的規則和特質表、反應爐的燃料時鐘；2.22.0 起還有船的模型（`Domain/Ship`：倒數、存量、需求、違規）和狀態機（`Domain/Machines`）。**會檢查是不是純的：** 不用遊戲型別、不讀時鐘也不用亂數（時間當參數傳入）、沒有可變的靜態狀態（`inspect structure`、lint R13）。 |

每個領域底下的子資料夾就是一個**子模組**，例如 `Combat/Turrets`、`Medical/Triage`。

**為什麼不限制功能之間的依賴？** 它們本來就需要彼此：陪同需要武器、氧氣、急救和門，急救也要知道某人是不是正在陪同。
硬是禁止，只會多出一堆各自只有一種實作的介面，把依賴藏起來。所以改用模組索引列出「誰用到誰」，每次檢查都會核對，
新增的依賴會直接出現在 diff 裡。

**為什麼只用一個命名空間？** 有些類別和資料夾同名（`Escort`、`Hazards`、`Supplies`……）。如果 C# 命名空間也叫這個名字，
每次使用這些類別都會衝突。所以用資料夾和自動檢查來劃分界線。

**同樣的分層，算繪成圖**（每張也做成工作坊圖庫卡片，在 `docs/images/cards/`；原始檔和對照過的檔案在
[docs/diagrams/architecture.mmd](diagrams/architecture.mmd) 和 [docs/diagrams/entry-points.mmd](diagrams/entry-points.mmd)）：
六層和每層可以用什麼；再來是呼叫進來的主控台指令、LuaCs 掛鉤、Harmony 補丁、每 tick 掛鉤和設定檔。

[![CWP 的架構：六層](images/architecture.png)](images/architecture.png)

[![遊戲如何呼叫進來：掛鉤、補丁、設定](images/entry-points.png)](images/entry-points.png)

## 執行流程

### 啟動時

`CrewWorkPrioritiesPlugin.Initialize`：

1. `Wiring.Connect` 把功能清單（`ModuleList`）交給引擎（`Modules`），並接好下層對上層的呼叫。船員隊伍的狀態物件也在這時做好
   （`Crews`，[見下方](#狀態放在哪裡2260)）。
2. `Modules.PatchAll` 安裝每個功能的補丁。這個遊戲版本找不到某個原版方法時，只會略過那一個補丁，並在主控台說明。
3. 加入主控台指令（`cwp_status` 等）和回合開始時的處理。有把測試通道複製進來（`-DevTest`）而且有測試旗標檔時，也會啟動它。

所有模組載入後，`Config.Load` 讀取 `priorities.xml`，並建立物品目錄。

### 每回合開始

`Modules.NewRound` 替船員隊伍換一份新的物件，裝這一回合要記住的所有東西（[做法](#狀態放在哪裡2260)），接著相容性報告列出改到同一個原版方法的其他模組。
Lua 模組到這時才會裝好補丁，所以報告放在這裡。

### 遊戲進行中

**遊戲進行中的一秒裡，什麼依序執行？某部分出錯或太慢時會怎樣？**

```mermaid
flowchart TD
    T["LuaCs think，伺服器每一格一次"] --> Q{"RuntimeFixes slicer 開著，<br/>畫格驅動也啟動了？"}
    Q -->|"否"| LZ["2.22.3 的懶惰鏈：第一個需要的人觸發<br/>WorldState.Refresh，Refreshed 照同樣順序跑<br/>（RESULT 行的 lazy=）"]
    Q -->|"是"| P0["相位 0–3：ItemScan.Swap、WorldState.Situation、<br/>DamageControl + SealGuard、FireFighting + Dispatch"]
    P0 --> P4["相位 4 全船帳本：ShipPicture.Tick、<br/>IncidentBook.Tick、ShipMode.Tick"]
    P4 --> P5["相位 5 名冊：Roster.Refresh、HullChart、<br/>WorkFeed 和 Leases 清理、Minds"]
    P5 --> P6["相位 6 求解：指派、排序、<br/>BoardInvariants.Check、Actuator.Watch"]
    P6 --> P7["相位 7 Outcomes.Slice"]
    LZ --> DQ
    P6 --> DQ["決定排進佇列：WorkBoard.Compute 只做決定"]
    DQ --> AP["那個 bot 下一次 SortObjectives：Heartbeat →<br/>WorkBoard.Apply 建立、綁定、移除工作目標"]
    AP --> MT["照 ModuleList 順序跑 Modules.Tick，原版再排序：<br/>PriorityRules → Executor.Adjust（一定低於 60）"]
    P6 -.->|"任一相位連續 3 秒超過預算"| OB["「相位…超過預算」（I8）；只有相位 7 會延到<br/>每 5 秒一次，它的每秒核心照跑"]
    P6 -.->|"不變量不成立"| IV["問題行，同一句每回合只寫一次"]
    MT -.->|"某個功能的函式丟出例外"| EX["每個功能各自攔截，其他照跑；<br/>cwp_status 計數，前 3 次印完整內容"]
    P7 -.->|"相位之間的分段工作"| SJ["物品掃描、空罐盤點、出航檢查、醫療回報、庫存集中：<br/>不超過 framecap；做到一半超過 0.5 秒<br/>就當過期丟掉"]
    ORP{"仍需要且已核准請製？"} -->|"同意"| DQ
    ORP -->|"否或失效"| ORN["不開工"]
```

```text
原版 AIObjectiveManager.SortObjectives       原版重新排序某個 bot 的工作時（每秒一次）
 ├─ Heartbeat（prefix）
 │   ├─ Config.PollForChanges                priorities.xml 存檔了？重新載入
 │   ├─ WorkBoard.Apply                      工作板替「這個」bot 排好的決定：建立、綁定、移除工作目標
 │   └─ Modules.Tick                         照 ModuleList 的順序呼叫每個功能，個別攔截錯誤
 │        TaskSpawner → SelfAid → PriorityRules → Armory → Gunnery → Husks → Escort → …
 │        各功能「公告」工作（WorkFeed.Publish），負責的功能「要求」租約（Leases.Request，包在 WorkBoard.Guard 裡）
 └─ 原版依優先度排序
      └─ PriorityRules（AIObjective.CalculatePriority 的 postfix）：Rank（所有規則）→ Executor.Adjust（租約）
         RepairRules、FirstAidRules……

LuaCs think（2.22.4，伺服器每一格呼叫一次）→ FrameDriver.Frame：每格跑一個相位，再跑分段工作到畫格上限
 （<RuntimeFixes slicer>，framecap 6 毫秒）；每秒一輪 8 個相位，各有預算（phasebudget × 比重）：
 0 物品快照      ItemScan.Swap：開始下一次分段掃描物品（掃完就馬上換成讀的那份）
 1 情勢          WorldState.Situation：各種旗標
 2 損管評估      DamageControl.Refresh、SealGuard.Refresh
 3 火警與派工    FireFighting.Refresh、Dispatch.Refresh
 4 全船領域      ShipPicture.Tick、IncidentBook.Tick（敵船、破洞、火災）、ShipMode.Tick（L0）
 5 工作板：名冊  WorkBoard.ComputeRoster（下面 1–5 步）
 6 工作板：求解  WorkBoard.ComputeSolve（6–9 步）、Actuator.Watch
 7 結果監看      Outcomes.Slice：名單、時鐘、傷亡、近身協同每秒看，其他監看輪流每秒一個（可延後）
 分段工作        物品掃描、空罐盤點、出航檢查、醫療回報、找散落的庫存來集中（2.26.0）、<Board livecheck="spread"> 時的自檢（2.26.0，一步一組）：一次一步，不超過畫格上限（2.22.6 起醫療回報一步一個病症：A28 結案）
分段關掉（或驅動沒在跑）時：2.22.3 的懶惰鏈，WorldState.Refresh（每秒一次，第一個需要的人觸發）
 → Refreshed：DamageControl、SealGuard、FireFighting、Dispatch、ShipPicture.Tick、IncidentBook.Tick、ShipMode.Tick，
 再 WorkBoard.Compute，最後 Outcomes.Tick。兩種方式 WorkBoard.Compute 裡面都是：
 1 Roster.Refresh        名冊：CWP 管的 bot（能不能工作、位置、技能、性格）和玩家（PlayerWatch 看到他在做什麼）
 2 HullChart.Refresh     房間和通道（門、火、水、停靠有變才重建）
 3 WorkFeed.Sweep        過期的待辦
 4 Leases.Sweep          在場：心跳、暫停、逾時；被命令、反射 → 暫停；不能工作 → 釋出
 5 Minds.Tick            依 bot 知道的事更新壓力、疲勞、士氣
 6 指派                  工作板決定的種類：出價（路程、價值、時鐘、性格項）→ ClearingHouse.Solve → 給租約
 7 排序                  6 個 bot 以下：每個 bot 接下來三件事；會遲到、沒人做 → [CWP 人手]、無線電
 8 不變量                BoardInvariants.Check，同一句每回合只寫一次
 9 回合中檢查            只在 <Board livecheck="spread"> 或 "start" 時（2.26.0），約 60 秒：cwp_board check
```

- **順序很重要**：排在前面的功能先決定這個 bot 要做什麼，所以順序只由 `ModuleList.cs` 決定。兩個補丁改到同一個方法時，
  通常會明確寫出 `priority`。一個功能必須接在另一個後面做時，由同一個補丁依序呼叫兩者：
  `AIObjectiveGoTo.Act` 上由 `Travel.GoToActPrefix` 先決定怎麼走，再問 `Scooters`。
- **每個 bot 都會呼叫一次這些函式。** 大多數其實是一次處理全船，約每秒一次（`Update()` 有自己的計時器）；參數有 bot 的才只處理那個 bot。
- **狀況**（`WorldState`）每秒更新一次。分段開著時（2.22.4 預設），由畫格驅動當作相位 1 跑，舊鏈的其餘部分是相位 2–7，
  每個伺服器格跑一個，順序不變（先決定再套用也不變）；某個相位連續 3 秒超過預算會寫「相位…超過預算」（I8；2.26.0 起是細節行）。分段關著時就是 2.22.3 的鏈：
  第一個需要的功能觸發更新，然後 `Refreshed` 依序跑損管、補洞安全、滅火班、損管調度、領域和事故，最後是工作板的計算。
- **先決定，再套用**：原版的迴圈裡也會呼叫 `WorldState.Refresh`（目標過濾要問狀況），所以 `WorkBoard.Compute` 只做決定、排進佇列；
  工作目標在 `WorkBoard.Apply` 建立、綁定、移除，也就是那個 bot 下一次排序一開始、沒有任何迴圈在走訪它們的時候。

## 狀態放在哪裡（2.26.0）

一個類別替船員隊伍記住的東西，放在「每個類別、每隊各一個」的物件裡，不放在 static 欄位：以後的第二隊（敵方船員、PvP 的另一隊）就有
自己的一份，程式不用寫兩次。原本宣告欄位的地方改成同名的屬性，用到它的程式讀起來和以前一樣。

**會變的值放在哪裡、程式怎麼找到它、誰負責忘掉它？**

```mermaid
flowchart LR
    CODE["類別的程式，<br/>nextUpdate = now + 1"] -->|"屬性 nextUpdate<br/>指向 Mine.nextUpdate"| NOW["Crews.Now[Slot]<br/>模組現在代表的那一隊"]
    subgraph CREW["每隊各一份（Class.CrewState.cs）"]
        CS["CrewState，用 Mine 取得<br/>計時、計畫、次數、清單"]
        SS["SessionState，用 Lasting 取得<br/>上一回合的數字、狀態機"]
    end
    NOW --> CS
    NOW --> SS
    CODE --> THING["一件事一個：<br/>BoardLease、BoardJob、工作目標"]
    CODE --> ONCE["static，大家共用一份：<br/>設定、prefab、ItemScan、PlayerTouch、<br/>RouteMend、模組本身"]
    ROUND["每回合開始：<br/>Crews.NewRound"] -.->|"換一個新的"| CS
    LOAD["載入：Wiring.Connect"] -.->|"兩種都做出第一個"| NOW
```

- **只有一隊時什麼都沒變。** `Crews.Now` 只在遊戲自己的執行緒上設定：模組載入時一次，每回合開始時一次，每次都整組一起換。
  CWP 的其他執行緒（`WarmUp`、`GameNames`）不碰任何一隊的狀態。
- **新回合就換新的 `CrewState`**，每個類別都是；`SessionState` 留著。所以沒有類別要自己還原欄位，也就不會有漏掉的。回合開始時的值
  如果和平常的初始值不同，直接寫在初始值裡（`next = GameClock.Now + 30.0`）。
- **做不出來的狀態**（遊戲更新後少了某個型別）會是一行紅色的綁定訊息，只有那個類別用到時失敗；兩個類別用同一個 slot 則整個模組不載入
  （`Crews`，`Foundation/Crews`）。
- **代價**，用 LuaCs 編譯和載入的方式量真正的版本（.NET 8，Ryzen 9 3900X）：用到狀態的小方法每次呼叫多 0.6 到 2.9 奈秒，每次都去取的迴圈
  每個元素多 0.4 到 0.7 奈秒，載入多 25 毫秒，每隊 168 KB；一回合的新物件全部做好要 0.1 毫秒（第一次 0.7 到 0.9 毫秒）。迴圈前先寫 `var s = Mine;` 可以省掉迴圈那部分；
  目前沒有值得這樣做的迴圈：最忙的補丁（路徑成本，每條邊一次）從 37 變成 40 奈秒。

**回合開始時依序發生什麼？程式看到的是哪一個物件？**

```mermaid
sequenceDiagram
    participant V as 原版
    participant P as 補丁、報告
    participant M as Modules.NewRound
    participant O as 舊的 CrewState
    participant N as 新的 CrewState
    V->>P: 上一回合結束、存檔、大廳、地圖
    P->>O: 讀和寫
    V->>P: 做出關卡、潛艇、船員和身上的東西
    P->>O: 寫：馬上就會消失，放在 SessionState 才會留下
    V->>M: LuaCs roundStart
    M->>O: 1. 每個 Release：解除掛勾、結束租約、替下一回合留下數字
    M->>M: 2. 每個 Reset：不管有幾隊都只有一份的東西
    M->>N: 3. Crews.NewRound：初始值；SessionState 不動
    M->>N: 4. 每個 Begin：初始值做不到的事
    V->>P: 開始玩這一回合
    P->>N: 讀和寫
```

- **換的時刻**是 LuaCs 的 `roundStart`，這時原版已經把回合做好了。在那之前跑的程式，包括兩回合之間的，用的都是舊物件。
  補丁在原版替船員穿裝備時記下的東西，要放在 `SessionState` 才留得住（`CarryLedger.entries`）。
- **不需要上一回合先結束。** 當掉回到大廳、回合中途讀檔、開新戰役，都走同一個開頭，而且不向舊回合要任何東西。
- **模組的三個步驟**只給新物件做不到的少數事情，大多數模組一個都沒有（伺服器上 127 個裡有 32 個有）。`Release` 處理舊狀態：把它放到外面的東西收回來。
  `Reset` 讓「所有船員共用一份」的東西重新開始。`Begin` 處理新狀態。LuaCs 卸載模組時，`Release` 和 `Reset` 會再跑一次。
- **舊物件不再和任何人說話。** 活得比回合久的東西（static 欄位、`SessionState`、原版留著的物件）不能拿著 `CrewState` 的清單或表，
  否則會一直寫到沒有人讀的地方。指向它的委派（`claims.Contains`），或先存進區域變數再抓住它的 lambda，也算拿著；直接寫欄位名稱的 lambda 每次都會重新問。
- **初始值**可以問時鐘、設定和世界，因為每回合開始時才算；不能問船員隊伍的狀態，包括自己類別的：那時還是上一回合的。

新欄位該用哪一種：[CONTRIBUTING](../CONTRIBUTING.zh-TW.md#新的欄位放哪裡2260)。工具證明了什麼、怎麼執行：
[船員隊伍工具](../tools/README.md#the-crews-tool-crews-2260)。為什麼這樣做、怎麼檢查的、第二隊還缺什麼：
[2.26-CREWS](design/2.26-CREWS.zh-TW.md)。

## 核心概念

**優先度**：`priorities.xml` 的 profile 列出 bot 的工作，排越前面優先度越高。原版仍然依優先度決定誰做什麼，
所以玩家的指令和緊急狀況一定優先：

| 優先度 | 內容 |
| --- | --- |
| 90 以上 | 原版的緊急狀況：逃命、自己受傷、被攻擊 |
| 60–70 | 玩家的手動指令（最多三個） |
| 1–59 | 自動工作 |

**感知**：bot 只對船員知道的事情反應，也就是看到、聽到、無線電聽說、警報顯示或靠技能察覺的。任何要找目標的程式，
都應該先問 `Awareness.Known` 或 `Awareness.Knows`，否則 bot 又會變成全知。`ShipFacts` 是不管有沒有人知道的實際狀況，
只能用來偵測，不能拿來決定 bot 要做什麼。

**物品用途**：`ItemCatalog` 和 `Weapons` 依元件和資料辨識物品（包括模組物品），從不看名稱。用 `cwp_catalog` 可以輸出結果。
辨識錯誤時，可以在 `priorities.xml` 用 `<Weapon>` 修正。

**一次只跑一趟**：原版的每個 bot 只能有一個拿東西（`GetItem`）和一個放東西（`ContainItem`）的工作，新的會取代舊的。
所以 CWP 安排的每一趟都經過唯一執行器的行程表 `Executor.Trips`（Board/Execution；2.22.6 以前叫 Work/Scheduling 的 `Managed`）。它知道這趟是為了什麼、
有多重要，原因不存在時就會取消。2.22.7 起（`<BoardFixes jobswave2>`），`Executor.Trips.Add` 會拒絕一趟「會丟掉另一個工作、一樣重要以上、還在跑的
CWP 目標」的行程並回傳 false；每個呼叫的地方都檢查，執行器也不會把被拒的目標加回去。這一趟怎麼結束的（完成、被打斷、被取代、被更急的事搶先、
逾時）看 `Executor.Trips.EndOf`；要把一趟從 bot 身上拿掉用 `Executor.Trips.Drop`，不要直接移除，結束的原因才不用猜。工作板收回或被更重要的
工作蓋過而由執行器停下的目標，記成「被搶先」，不算 bot 自己放棄。

**共用的主人（2.20.7）**：每個功能都會碰的東西各有一個主人，要問它，不要自己決定。bot 身上的東西：`CarryLedger`
（交給 bot 的東西用 `Claim` 宣告、用完 `Release`；沒人要的由順手整理收回）。東西該回哪裡：`Storage.HomeFor`。空罐、用完的東西去哪：
`Empties.Stow`。誰坐哪座砲塔：砲位規劃器（改派只能經過 `Gunnery.Move`）。誰是病人、誰危急：`Patients.KindOf`、`InCare`、`IsUrgent`
（不要自己看 `TeamID`；lint R12）。

**對話**：所有台詞都經過 `Speech.Say`，並標明類型（`Talk`）和主題（`Topic`）。它會處理重複、排隊，以及玩家設定的對話等級。

**語言（2.24.0）**：`Texts/Languages.xml` 是 CWP 會說的語言表；一種語言就是表裡的一列加上它的文字檔，不用改程式
（[怎麼新增](../CONTRIBUTING.zh-TW.md#新增一種語言)）。每個玩家自己選，或跟著自己的遊戲語言：`Languages.Choice` 存在他的電腦
（`ModConfigs/CrewWorkPriorities/language.txt`），在設定視窗第一列或用「!語言」選。那台電腦的設定視窗、F3 和紀錄檔都用
`Languages.Here`。伺服器從原版知道每個客戶端的遊戲語言，從 `cwp.lang` 訊息或聊天知道他的選擇（`PlayerLanguages`，按帳號記住）。

- **船員的話，每個玩家各自的語言**：bot 用伺服器的遊戲語言說話（`Languages.Speech`；單人時是玩家的）。`SpokenLines` 掛在原版把聊天訊息
  送給單一客戶端的地方（`GameServer.SendDirectChatMessage`），在那裡換成他的語言，所以誰聽得到、無線電距離和雜訊都還是原版的。失敗就照原文送出。
- **一句話怎麼換成別的語言**：有編號的台詞由 `Lines.Get` 取得；較早的呼叫處直接寫繁體中文，常是 `$"…"`，裡面有原因或名稱。這些呼叫處不改：
  呼叫處的 `$"…"` 會走 `LineText` 版本，把句型和填進去的值分開記下（`Phrase`，用完成的句子記在 `PhraseBook`）；先組好再說的句子寫成
  `PhraseBook.Text($"…")`。句型本身的字就是它的鍵（`Texts/Lines/Said.*.xml` 的 `cwptext.<雜湊>`、`Texts/Log` 的 `cwplog.<雜湊>`），改了字就不會留著舊譯文。
- **已經組好才傳進來的句子**（`?:`、`+`）會切回組成它的句型（`PhraseTexts.Cut.cs`）。先認名稱（`GameNames`：物品、症狀、房間、生物、職業、人、
  潛艇、哨站）：認得的名稱絕不會被當成句子裡的字，遊戲自己的名稱會換成讀的人的語言。
- **沒有譯文**就用那個語言的備用語言，再來英文，最後照原句：絕不會少一句。全部人都用繁體中文時完全不跑這一段（`Languages.Wanted`）。
- **F3 和紀錄檔**：問題和重點行和台詞一樣查；細節行只有句型本身有譯文才換。`[CWP …]` 標籤和數字不變（[標籤的英文](generated/F3-TAGS.md)）。

`tools/inspect/Texts.cs` 從每一句說出口或寫進紀錄的話往回追，找出原始碼裡的句型；
[`tools/texts.py`](../tools/README.md#the-lines-written-as-literals-2231-2240) 維護這些檔案，提交檢查 SAID 會說缺什麼。
安裝好的模組每種語言只有一個文字檔（2.27.0，安裝時由 `texts.py pack` 合併）：CWP 的檔案靠所屬的內容包辨認，不看路徑；`PhraseTexts` 只留
`cwpline.`、`cwptext.`、`cwplog.` 開頭的標籤。

**設定**：每個功能的 `Settings.Load(SectionReader)` 讀取自己的元素。沒寫的用預設值，數字會限制在範圍內，
沒人讀取的屬性會當成打錯字回報；沒有任何功能登錄的元素也一樣。存檔後幾秒內會自動重新載入，並透過 `Config.Loaded`
讓 bot 重新安排工作。

**錯誤處理**有三道防線：

1. **定期呼叫的函式**：引擎會個別攔截每個功能的例外。`cwp_status` 會顯示次數；主控台會完整列出前三次，之後每 100 次列一次。
2. **補丁方法**：70 個中有 59 個會自己攔截例外（`ModLog.Error`），讓原版繼續執行。在補丁裡出錯，弄壞的是原版程式，
   不只是 CWP。其餘 11 個大多是只有幾行的簡單判斷。新寫的補丁都應該自己攔截。
3. **找不到原版方法**：只停用那一個補丁，`cwp_status` 會列出來。

**效能**：`Perf` 會量測每個功能和最忙的補丁，用 `cwp_perf` 查看每秒花費的時間和最長的一次。2.26.0 起每一次計時也記下其中有多少是編譯
（某個方法第一次執行）、多少在等垃圾回收，以及配置了多少記憶體（`Perf.Cost`）；最長的一次點名的子項，是佔它一半以上的最裡面那一段；
慢畫格寫出原因：有幾件、最長的是哪一件、編譯、回收。不是某個項目的計時用 `Perf.Now()`，不要用 `Perf.Begin()`。
全部以一張表寫進紀錄檔，標籤 `[CWP 量測]`（[怎麼看](TESTING.zh-TW.md#效能表2260)）。

**開局前先編譯（2.26.0，`<RuntimeFixes warmup>`）**：LuaCs 載入的模組可以卸載，.NET 對這種程式是每個方法第一次執行時才完整編譯，而且在遊戲的
主執行緒上，每次載入模組都要重來：約 26,000 個方法。`WarmUp`（`Foundation/Modules`，由外掛物件持有的一般物件）改在背景先編譯好：在
載入後的第一格畫面開始，只在伺服器或單人遊戲（多人遊戲的玩家端不做決定），兩個低於一般優先權的執行緒，大的方法先做，測試工具最後。
它不執行任何一個方法，也不執行靜態建構式。關卡載入和回合中繼續做，因為剩下的都會落到遊戲的主執行緒上；`Dispose` 第一件事就是停掉它。
`Perf.Compiled` 讓效能表知道做到哪裡。

**為什麼不在 `OnLoadCompleted` 開始**：.NET 會把遊戲的小方法（128 位元組以內的程式碼）直接放進呼叫它的 CWP 方法裡，約 1,000 個不同的方法，而且模組的
方法只編譯一次。Harmony 改過的方法會做記號，所以仍然是呼叫；編譯之後才裝的補丁，CWP 的程式永遠看不到。LuaCs 在每個 C# 模組的
`OnLoadCompleted` 之後、同一次呼叫裡才執行 Lua 模組的程式，而那些程式會改遊戲的方法；第一格畫面在兩者之後。其他模組更晚才裝的補丁（在
`roundStart`、用計時器）仍可能被繞過：不先編譯的話，補丁只要早於那個 CWP 方法的第一次執行就行。相容性報告會列出這種方法
（`CompatReport.PatchedLate`：第一回合開始時，以及 `cwp_compat`），`warmup="false"` 可以退回。所以編譯不能再提早開始。

## 工作板（2.21.0）

2.21.0 以前，每個功能用自己的「這個 bot 有沒有空」挑人（約 110 處），所以不同功能會搶同一個 bot、沒有任何地方記錄誰在忙什麼，
大部分功能也看不到玩家。工作板讓這個問題只有一個主人。

- **工作是公告的，不是指派的**：有工作的功能把它公告到待辦（`WorkFeed.Publish`：一個 `WorkKey`（種類、目標、位置），重複公告不會重複；
  類別（人命、船、崗位、支援、保養、雜務）、價值、時鐘、地點、存活時間）。它不會叫某個 bot 去做。
- **誰做是一份租約**：工作板決定的種類（Help、Helm、Standby、Fuel、Cover）由指派決定（`ClearingHouse.Solve`：出價 = 價值和對時鐘的延誤，
  減去船艙圖上的路程，加上性格項；一次匈牙利指派；底線）。負責的功能自己決定的種類（Treat、Carry、SeekCare 到 2.22.6 的 `rescueboard` 為止；Gun、Watch、SuitUp、StowSuit，
  以及暫留到 2.23（D-10.1）的 2.20 認領：滅火隊、關門、差事）自己挑人，再呼叫 `Leases.Request(bot, offer, need, …)`；`LeaseRules.Admit`
  依 bot 現在的租約決定（給、給並暫停舊的、拒絕）。租約只在持有者在場時算數；不在場就暫停，再久就逾時、工作重新開放。命令和反射讓它暫停，
  結束後接著做。
- **只有一個「有沒有空」**：`Roster.Free(bot, need, site)`／`Roster.WhyNot` 回答所有改過的判斷點（約 110 個舊判斷，`Work/RosterSweep`，
  它也記下詢問和拒絕給掃描檢查用）。舊判斷和 `Roster.Verdicts`（新舊比對）在 2.22.9 刪了（D1，關掉就是原版）。
- **玩家被看到，從不被指派**：`PlayerWatch` 看得到玩家在某個物品前（駕駛台、砲塔、反應爐）、在治療、在焊；名冊把他算成人手，損管少派一人，
  玩家坐的位子不給 bot。玩家身上永遠不會有租約（工作板的不變量）。
- **執行器保留原版的排序**：`Executor.Adjust` 在 `PriorityRules.Rank` 之後執行、從它的結果開始，不動命令、緊急狀況（90 以上）和規則給
  60 以上或 0 以下的值，最高 59.9，暫停中的租約的工作目標壓到 20 以下。被栓住的 bot（值班的人）沒有租約、又在船外的工作目標降到 14 以下。
- **心智**：`Minds.Term` 是加在出價或成本上、有上限的個人項（強度 0 時是 0，人命或船的時鐘在跑時也是 0）；`Minds.Consider` 可以用固定清單裡的
  原因拒絕。**底線**在給租約的地方檢查（Request、Draft、Solve），不在心智裡：時鐘、受益者是玩家、雜務、沒有別人能做都不能拒絕；
  全船都拒絕的事 10 秒內指派一人。
- **決定要有紀錄**：每次拿到、暫停、繼續、結束、拒絕、指派和人手變化都經過 `Journal`（`[CWP 交班]`、`[CWP 心智]`、`[CWP 人手]`……），
  `cwp_board why <名字>` 說明 bot 為什麼拿著它拿的東西。
- **NPC 從不默默被叫去做事**：拒絕、被指派、自願、留守的人離開或某一種交給原版，都會說出來（經過 `Speech`／`Lines` 的無線電台詞，至少寫進紀錄），
  命令一定回話。
- **關掉就是原版（2.22.9，第 14 條）**：每條工作板路徑都在 `WorkBoard.IsOn(kind)`（或它自己的功能開關）後面；off、shadow 或 `kinds`
  沒列的種類，CWP 不替那種工作挑人，原版動手。負責的功能把工作板的程式包在 `WorkBoard.Guard(kind, board)` 裡；連續 `strikes` 次出錯
  或執行器建不起目標，那一種本回合隔離（`WorkBoard.Isolation`：租約結束、一行紅字、原版動手）。暫留到 2.23（D-10.1）的還原開關
  （`Fixes.KeptRestore`）只在自己的開關是 false 時跑舊的挑人，不會因為工作板關著就跑。`cwp_board legacy` 在 2.22.9 退役。
- **不呼叫 `SortObjectives`**：要讓 bot 馬上重排，設 `HumanAIController.SortTimer = 0`。規格的回呼（`KindSpec.OnGrant/OnPark/OnResume/OnEnd`）
  排進佇列，在 `WorkBoard.Apply` 執行。
- **不存檔**，只有哨站氧氣瓶的原處標籤（`cwporigin_station`／`cwporigin_sub`）。心智、租約、工作板每回合都從空的開始；
  `Info.PersonalityTrait` 只讀不寫。

**工作板算繪成圖**（每張也做成工作坊圖庫卡片，在 `docs/images/cards/`；原始檔和對照過的檔案在
[docs/diagrams/work-board.mmd](diagrams/work-board.mmd) 和 [docs/diagrams/work-board-lease.mmd](diagrams/work-board-lease.mmd)）：
發布者、每格價值、分層求解和功能自派的路徑，兩條路都要通過租約准入；再來是租約的原版目標和它的巡查、玩家的命令，以及關掉的種類。

[![一件工作怎麼交到一個船員手上](images/work-board.png)](images/work-board.png)

[![租約的一生](images/work-board-lease.png)](images/work-board-lease.png)

## 稽核和 2.21.3 修正

- **各套件回報，一個地方印**：各套件呼叫 `Foundation/Diagnostics` 的只讀 `Audit`（`Note` 印異常、`Count`／`Sample`／`Watched` 依機制計數、
  `Lost` 記死亡和證據、`Report` 登記回合結束的一行，安裝時登記一次）。`ModLog` 依位置計算錯誤。`App/Outcomes` 在工作板的一拍之後每秒跑監看
  （時鐘沒人扛、失手、傷亡、命令、重複），回合開始印一行、結束印 `[CWP 回合]`／`[CWP RESULT]`。`Outcomes.Register` 接上 Foundation 不能知道的事：
  `Audit.Describe`（船員的租約、命令、目標）和名冊、心智代價的報告行。每一行都寫出動手的機制（`Audit.Mechanism`）；稽核不改任何行為。
- **每項修正一個開關**：開關在 `Foundation/Configuration/Fixes*.cs`，每個區域一個設定元素；程式問 `Fixes.X.On`。2.22.9 起修正直接
  取代舊程式、不再有開關；退役的鍵是 `Fixes.Retired.cs` 的列（開服說一次，下一次寫設定時移除並依版本備份）。開局行列出每個開關
  （`Fixes.Describe`）；自檢的「2.21.3 修正」組在某個開關沒寫進安裝的 `priorities.xml` 時失敗。
- **租約結束帶原因**：`Leases.End` 在排結束回呼之前設好 `BoardLease.EndCause`（暫停的 `Cause` 保留），所以擁有者（滅火隊、損管、關門、救治、差事）
  只罰 `EndCauses.Penalised` 的原因（沒出發、卡住、做不下去）。在場除了擁有者的判斷，還有原版目標的事件（`ObjectiveWatch`，只寫欄位）、
  到達看門狗和缺席預算；因為卡住而交出的人，30 秒內有別人能做就不會再拿到同一件事。
  看門狗量的是「現在要走到哪裡」（2.26.0，`Leases.GoalOf`）：東西已經在手上時量到要放的地方（原版的 `AIObjectiveMoveItem`，
  或功能自己的目標用 `ICarryRun` 說明），不是東西原本躺的地方。
- **開放工作只供檢視**：`WorkOffer.Advisory`（key 的 slot 是 `WorkKey.OpenSlot`）把沒派到人的損管威脅和火掛上待辦，給人手不足和時鐘監看看；
  指派會跳過，`Leases.Ask`／`Award` 會拒絕（「只供檢視」）。`WorkOffer.Floor` 讓沒有時鐘的修理、關門照樣不能被拒絕。
- **時鐘是真的或估的，不是編的**：`realclocks` 開時，修理和關門帶擁有者自己的時鐘（沒有東西會用完就是 ∞），加上 `WorkOffer.Floor`：
  不能被拒絕，也可以略過「剛接手」的最短任期（`LeaseRules.SkipsTenure`），但不會因此變成 Critical。火的時鐘是代理值：`Domain/Fire/FireClock.cs`
  （純函式：距離 ÷ 原版火焰每側的成長速度，限制在 10 秒到 `fireclockmax`），由 `FireFighting.Clock` 餵進最近的開著的門縫、
  會爆的物品、會燒的關鍵裝置和沒在滅火的人；`FireFighting.ClockFor(房間)` 是滅火隊、防火門和開放工作共用的那一個值。
- **誰在做一件工作只有一條規則**：`Board/Feed/OpenWork.cs` 判斷一件工作有沒有人扛（同一件工作的租約、原版目標對著它的 bot、看得到在做的玩家）。
  人手不足和時鐘監看都問它，所以「人手不足」和【時鐘沒人扛】對同一件工作不會說法不同。
- **消息仍然只靠「告知」傳**：真的經過無線電的感知事件標成 `Radioed`；`Awareness.CatchUp` 在船員醒來、重新戴上耳機或回到範圍時補給他，
  判斷和廣播一樣用 `Receives`（戴著耳機、原版的 `CanReceive`）。船況通報（`SubAlert.Tell`）也算廣播：說話的人和收到的人都記下它的內容。
  通報只帶船員已經知道的事（破洞、火、入侵者），倒地的人照實點名，所以不會讓船員變成全知。
- **掩護跟著被保護的工作**：掩護的工作複製被保護工作的類別和時鐘（`coverclass`），所以為救人求的掩護是心智不能拒絕的人命；
  指派也不會把掩護的人從傷患、船務、砲位、駕駛、待命或反應爐拉走。
- **開火協同是一張規則表、一個寫入者**：`CloseCombat.Rules.cs` 列出每條協同規則和它的字、說明、稽核計數，每一行 `[CWP 協同]` 和每個計數都寫出規則。
  停火從兩條路都看得到：CWP 自己的 `UseWeapon` 關卡，和原版 `Attack` 裡的射線（用 postfix，因為原版在 `UseWeapon` 之前就 return）。
  退開是每個（bot、敵人）一個鎖定，放在 `CloseCombat.StandAside.cs`，每次 `Act` 的 prefix 重新套上，因為原版的冷卻會在約 10 秒後結束外面設的 Retreat，
  第二個登艦者也會取代那個目標；這個鎖定和傷兵撤退是唯二會寫 `AIObjectiveCombat.Mode` 的地方（lint R15），鎖定結束時迎戰迴圈裡的戰鬥改回原本的模式。
  退開的 bot 什麼時候可以再打，由自衛（`.SelfDefence.cs`）決定。後退和繞門在 `Engage` 的 prefix 取代它；轉目標在最後註冊的 `GetPriority` postfix
  把迎戰迴圈裡一個戰鬥的優先度減半，從不放棄它。誰上前線、誰維持輕裝在 `Combat/Roles/CombatRoles*.cs`，戰備換裝也用同一份。
- **戰備換裝是每個 bot 每一格一筆紀錄**：`CombatGear` 替每個換上護甲的格子留一筆 `GearRecord`（Claimed → Fetching → Worn → RestoreDue → Restoring
  → Returning，或 Displaced、HandedOver、Dropped）；紀錄還在時，平時換裝（`Outfit`、`Loadout` 的 `<Wear>` 經 `WearDone`）不動那一格（`CombatGear.Holds`）。
  那一趟是 CWP 的 `AIObjectiveChangeClothes`，優先度 `priority` 59.5（高於沒命令的迎戰迴圈、砲位和掩護，低於召回、救命、潛水裝和命令），並拿一張差事租約；
  換衣服本身是 `Outfit.PutOn`／`TakeOffInto`，只有那一趟和換回會呼叫（lint R16）。來不來得及由 `Domain/Gear/ContactClock.cs`（純規則）算：
  走過去加換裝的時間，對最近的已知敵人什麼時候到；敵船接近時用那艘船自己的速度（`Gunnery.Craft.cs`）。回合結束還穿著的護甲帶物品標記 `cwpcombatgear`，
  這是這個功能唯一寫進存檔的東西；下一回合接手並換回。
- **只有一張防護表**：`Outfit.Rating.cs` 每種物品只讀一次它的傷害修正（`ModifiersOf`）；平時的分數（2.21.2 的公式，在實際物品上核對過相同）和依威脅組合的
  戰鬥分數（`Domain/Gear/ThreatMix.cs`，從這場已知的敵人來）都用它。耐久對原版護甲只在同分時決定（原版不看耐久），會隨耐久變效果的模組物品照耐久打折
  （`Outfit.Durability.cs`）。

## 全船這一秒的一輪和帳本（2.22.0、2.27.0）

2.22.0 把船分成 14 個領域，每個領域回答五格（[設計文件](design/2.22-DESIGN.zh-TW.md)）。70 格裡有 61 格只回一句說明，
所以 2.27.0 只留真的會跑的：一張清單，十一個呼叫。

- **`ShipPicture`（`App/ShipPicture.cs`）每秒跑一次**（`WorldState.Refreshed`，在損管派工之後、工作板之前），順序是：
  `PlayerTouch.Refresh`；寫帳本的（`DamageControl.LedgerAir`、`SuitRun.LedgerPressure`、`DamageControl.LedgerFlood`、`LedgerHull`、
  `LedgerPower`、`StockLedger.Count`）；封存帳本；回應的（`Dispatch.AirRespond`、`HelmWatch.AscendStage`、`StockLedger.Respond`、
  `Casualty.RecoverStage`）；公布需求；最後 `SubAlert.AirReport`。順序不能換：回應的讀的是這一秒的倒數，空氣需求在同一秒就啟動損管。
- **每個呼叫各自 try。** 連續三次出錯，那一個本回合停用，印一行紅字。耗時記在效能項「全船領域」。
- **呼叫直接寫 `ShipLedger`**，在倒數或需求的 `source` 寫上自己是誰（維生、損管、電力、航行、後勤、醫療），I1 監視器的那一行會印出來。
- **帳本**（`Crew/Ledger/ShipLedger.cs`）是這一秒全船存量和倒數的唯一一份，每一筆都有來源（`Known` 船員看到的、`Estimated` 從船員知道的推算、`Truth` 真值）和類別；
  `Known` 是船員可以據以行動的部分。2.22.0 的寫入只是把損管和潛水衣調度本來就算的時鐘抄進來（`DamageControl.Ledger.cs`、
  `SuitRun.Ledger.cs`），沒有算新的東西。需求和「沒人能處理」的宣告會記下來，但還沒有功能把需求當成工作來接（2.22.2 以後）；
  2.22.0 的行為改變仍然走原本的路。
- **`ItemScan`** 每秒最多走一次 `Item.ItemList`，分成幾桶（泵浦、製氧機、電源容器、反應爐、駕駛台、電箱、門），新的每秒讀取不會多走一次；
  自檢把每一桶和直接數的結果比對。2.26.0：掃描時算出來的事（這件物品屬於哪幾桶、有沒有自己的標籤）會留著，等物品的 `TagsVersion` 或元件數量變了才重算；
  一直重複問的「這種物品算不算」（庫存目標、配裝項目、標籤）改成 `ItemScan.PrefabFilter`：每種物品一回合只問一次，掃描時只讀通過的那幾種。
  兩者的結果和每次重問完全一樣；只有禁用清單每次都問。
- **寫入裝置都經過 `Actuate`。** 人類玩家在 `PlayerTouch.Window`（10 秒）內用過的裝置，`Actuate.May(item)` 是 false；CWP 每一次寫入裝置
  （上浮、駕駛值班的原地待命）都用 `Actuate.Wrote` 記下（誰、為什麼、有沒有先說），給 I5 監視器看。
- **有逾時的狀態機。** `Domain/Machines` 是純的規格（`MachineSpec`：狀態、事件、每個計時狀態的逾時和出口，會驗證），
  `Board/Machines/Tracked` 每個 key 一條執行，每次轉換寫一行紀錄（`[CWP 狀態]`）。`MachineWatch` 列出所有追蹤中的機器給 I2 監視器。
  第一個用的是傷兵後送（`Medical/Casualty/Casualty.Machine.cs`）；bot 的 AI 停了（昏迷、被擊暈）時沒人能推它，那條執行就先放下。
- **不變式監視器**（`App/Outcomes/Outcomes.Invariants.cs`、`InvariantMonitor`）：工作板之後每秒一次，只讀，各自 try；違反時每個 key
  每回合一行紅字 `[CWP 稽核]【不變式】`，計入 `[CWP RESULT] inv=`。I1（`Outcomes.ClockOwner.cs`）：損管 horizon 內、船員知道的空氣、
  致命水壓、壓壞深度倒數，要有人扛（在那間的租約或工作目標、玩家在那裡、同類的損管任務、深度則是駕駛台）或宣告了沒人能處理、原因寫在紀錄裡。
  I2（`Outcomes.Progress.cs`）：沒有一條執行超過狀態的逾時 2 秒以上。I5（`Outcomes.PlayerFirst.cs`）：玩家正在用、或 10 秒內用過的裝置，
  沒先說就不寫。
- **綁定**（`Foundation/Compatibility/Bindings.cs`）：每個補丁目標、`FindPath` 的反射查找、Neurotrauma 的探測，都記成綁上或找不到，
  附上模組和因此停用了什麼；載入時一行（2.27.0：`[CWP] … 已載入：…｜綁定 N/M`），每個失敗一行紅字。Lua 部分在回合開始問 `cwp.alive` 這個掛勾，
  C# 部分沒載入時印一行紅字。
- **優先度帶**（`Foundation/Priorities/Bands.cs`）：執行器在 59 和 60 之間的優先度集中在一張表（從 IL 取出，數值不變）；
  `inspect` 的 CWP100 規則在其他地方看到 59.x 的常值就失敗，`inspect bands` 從編譯結果印出這張表。

## 母港自主（2.22.1）

停靠在自家 Home & Harbor 哨站時沒有倒數在跑，bot 閒著的時間拿來補下一趟的庫存、幫玩家手上的工作。全部由 `<HomeFixes>` 的開關控制
（false＝2.22.0）。

- **`HomeLoop` 是每秒一次的心跳**（`Logistics/HomeLoop`）。狀態是不在家、剛靠港、停靠中、有狀況（火、漏水、傷患、入侵：之後 5 秒不接新的
  家裡工作）、準備出港（出航召回）；每次改變寫一行 `[CWP 母港]`。`HomeBacklog` 收各功能自己回報的待辦（家裡的工作、玩家要求、補庫存、
  拆解箱、哨站、整修、離家補滿、空罐、收納）；清空 `restafter` 秒就休息（`HomeLoop.Rest.cs`：經 `TaskSpawner.ApplyIdle`
  把 idleroom 釘住）。
- **家裡的工作只經 `HomeJobs.Publish` 上工作板**，兩種：`Deliver`（玩家要求；不在家也跑）和 `Restock`（其他全部；只在停靠時）。
  `HomeJobs.Spec` 是它們的 `KindSpec`：空閒判斷、成本（值班的人接哨站工作、雜事被哨站閘門擋、雜事時手上有 2.20.7 的家裡差事，都是 +∞；
  送東西給玩家不看哨站人手上限，有差事的人只加 60 秒）、優先度（`jobpriority`、`deliverpriority`）、拿到、在場、結束。失敗 3 次撤掉。
- **值班**（2.27.0，`Duties/ShipWatch`）取代燃料留守、留船值班和砲塔自己的輪值：停靠、要開船、航行都是同一個人留在船上，由工作板派一張
  `Keep` 租約。它是栓繩，意思就是「在船上」（`Leases.Beyond`）。沒有人派工作給他：換燃料棒（`Fuel`，現在是獨占的工作）、破洞、火、巡船、
  整修都是報價，他和大家一樣競標。什麼事叫得動他是一張表（`Domain/Watch/WatchRules.Leaves`，經 `Roster.KeptAtPost` 問）：停靠時船上的事都行；
  海上只有人命和船自己的事；知道外面有敵人時，只有別人做不了的；損管這時還是把他算成人手，排在最後（`Dispatch.IsHand`），因為別人會不會焊只有損管知道。
  平時只有一兩個破洞時沒有報價，照各人自己的清單：補洞安全把哪一間算給他（`SealGuard.CountsOn`），他就離開砲塔去補；知道外面有敵人時，只有那一間沒有別人才去。
  船上沒有人能焊時，在哨站的 bot 會上船來補（`Dispatch.SealsLeaks`）。
  值滿 `<Gunnery shift>`、而且平靜一分鐘以前沒有人接他的班，之後由值最少、手上沒有工作的人接；他不得不放手時，在哨站做事的人最後才輪到。
  沒事時他坐砲塔（`Combat/Turrets/Gunnery.Seat.cs`），戰鬥崗位開始時那個座位就地變成崗位。有人值班時不用 `<Home subwatch>`（`HomeScope.WatchHeld`）。
- **拿東西的把關**（`Crew/Ledger/TakeGate.cs`，純規則 `Domain/Home/PlayerFirstRule.cs`）：每個家裡會拿東西的地方都問它
  （收納、地板巡查、哨站、加工、醫療加工、庫存目標、送東西）：不拿玩家手上或正打開的、居民的、拆解箱裡的（拆解箱自己的工作除外）、
  玩家 `playerhold` 秒內動過或做好的。玩家自己的要求只放寬「他自己」動過或做好的（`Ownership.PlayerToucher`、`Fabrication.MadeFor`）。
  I12 看家裡的工作本身拿了什麼。
- **玩家要求**（`Teamwork/Requests`）：聊天（LuaCs `chatMessage`）→ `ChatGrammar`（純）→ `ItemMatch`（純）→ 要求簿 → 每一趟一件
  Deliver 工作 → `AIObjectiveDeliver`（背包，不行就沒在跑的加工台輸入格，再不行放腳邊；放在背包以外的算玩家動過）。機器和櫃子以原版自己走到的地方為準（`CanInteractWith`），人是 130 px 內（2.26.0）。鎖著的櫃子裡的東西，
  要在家的人有人打得開才算拿得到，排在沒鎖的後面，也只派給打得開的人（2.26.0）。`!做` 交給
  `StockTargets.TryCraftFor`，做好時 `Fabrication.Made` 開一件送過去的要求。玩家端可選的 Lua 傳 `cwp.fabsel`（選中的配方），伺服器再核對；
  選的配方換了，自動送的就撤掉；而且（`fabwhole`，2.26.0）船員湊得齊的配方才自動送，湊不齊就只說缺什麼。加工台裡、連著的櫃子裡、玩家身上的
  算已經有了，不會再去拿那些；剛做好、還在成品格裡的不會說成「還差」。自動送的正在送，玩家又打「!缺」要同一樣，就是同一件要求：不送第二份，也不再撤掉。
- **庫存目標**（`Work/StockTargets`）：`<HomeStock>` 蓋在 `StockRules.Defaults` 上，每 5 秒由庫存帳數一次（2.22.7；`ItemScan`，`ItemIndex` 已刪除）；缺口照順序補：收好散落的、
  哨站多的搬上船（哨站那邊的「互相補給」）、再做（`CraftPlanner`、救命材料保留；配方做出來不算數的不做）。`DeconBins` 跑拆解箱的拆解工作；收納從不把拆解箱當成家。
- **哨站**（`Logistics/Harbor`）：兩邊的庫存互相補給（2.26.2，`<HomeFixes balance>`）：一張表寫兩邊有多少、要多少、至少留多少，一條純規則
  （`Domain/Home/BalanceRules.cs`），來回同一種搬運；哨站只補那裡會用掉的（2.27.0），DLC 多出來的需要由 `HomeNeeds` 說；過橋只有一道門 `DockGate`（`Crew/HomeScope`），一邊至少留幾個只有一張表 `FloorOf`
  （[設計](design/2.23-STATION.zh-TW.md#7-船和哨站互相補給2262)）；收納、
  收拾空轉的過濾（`FloorSweep.Harbor.cs`）、出港放回、停靠摘要。
- **監視器**：I6 庫存有路、I9 在家不閒、I10 留船值班、I11 有求必應、I12 不拿玩家的東西（`App/Outcomes/Outcomes.HomeStock.cs`、
  `Outcomes.HomeLoop.cs`、`Outcomes.Requests.cs`）。

## 仲裁和成本模型（2.22.2）

工作板成為船員工作的單一入口，也是唯一決定誰去做的地方。以下每一項都在 `<BoardFixes>`、`<ActuatorFixes>`、`<IncidentFixes>`、
`<RuntimeFixes>`、`<SafetyFixes>`、`<CareFixes>` 或 `<Integrations>` 有開關（2.22.9 把有證據的退役成一律開，關掉就是原版）。

- **單一仲裁。** 功能只公告（`WorkFeed`），不挑人。`BoardJobs` 是功能工作的通用轉接：每秒重新公告，沒再聽到的鍵就撤掉；但拿到的人
  還要它時不撤（拾回撿起之後、換彈箱預留了箱子之後）。功能只聽到 `Granted` 和 `Ended`。
- **成本模型**（`Domain/Scheduling/Value.cs`，純規則）：一格（bot，工作）值 `Gain = S·q·(P(τ) − P(τ+H))` 條命，減去去的人的風險 `R`、
  離開的崗位 `O`、用掉的庫存 `C` 和 `κ·τ`。`P` 是對著工作時鐘的線性成功率；「晚一點」從這件工作最快的人算起，所以已經在現場的人
  不會比遠處的人便宜。每條命一樣重（玩家＝bot）。每一項都是估計，程式裡標 APPROX（`// APPROX:`），每一項都是下面[近似清單](#近似清單a-清單)的一列。
- **風險上限**（`Risk.WithinCap`）：人命和船的工作最多 `min(20%, ½·可救的命)`，但不低於財產的 1%；財產和拾回 1%；已經沒救的不冒險。
  路上的風險連續 2 秒超過上限的 1.25 倍，執行器和 `Boarding.Watch` 就中止；`FailMemory` 讓那個 bot 30 秒內不再接這件事。
- **分層精確求解**（`ClearingHouse.Layers`）：人命、船、其他，依序在上一層剩下的人裡各做一次匈牙利指派；任期和換手上限維持穩定，
  緊急的不受限；手上只是工作板雜務的人，任期也不擋他上砲位（2.26.0，`LeaseRules.TenureHolds`：`Admit` 和矩陣問同一條）。
- **輸入。** `PathCache` 用原版 `PathFinder`，每個職類一個代表 bot，連同它的節點懲罰（CWP 的迴避規則經 `GetNodePenalty` 加入；查詢時
  不套用留在船內的屏障）；`HullChart.Seconds` 用走路或跑步速度把路線換成秒數。`HazardMap` 給每間艙房的風險項（水壓、溺水、缺氧、火、
  輻射、我方船和敵船上能打的敵人、我方砲塔射線）。`WorkBoard.Events` 遇到門、破洞、淹水、火、對接、射線和死亡就重算，至少每
  `solvemax` 秒一次。
- **死信**（`WorkBoard.DeadLetters`）：有時鐘、沒人接得了的人命或船層工作，每個（工作，原因）每分鐘一條紅字；同一支登艦隊共用一條，
  已有隊友拿到時，沒補上的第二名不算死信。
- **執行器**（`Board/Execution`）：拿到的損管任務（封破口、修理、抽水）交給原版自己的目標；執行器看進度、卡住和風險，同一種一再失敗
  就整回合退回舊路徑（紅字 `[CWP 執行器]`）。
- **事故狀態機**（`Domain/Machines/IncidentMachine`，純規則；`Board/Incidents/IncidentBook`）：`range` 內的敵船走 察覺 → 指派／沒人 →
  交戰 → 壓制、未肅清 → 我方穩住 → 已肅清（戰後階段）→ 結束，每次改變一條重點行。砲手或登艦租約讓它進入指派；20 秒沒有能開火的砲塔就算壓制。`Boarding`、`Extract`、
  `TurretFirst`、`PostBattle`、`WreckSalvage` 和戰後醫療都看它的狀態。登艦和拖出是在 `BoardKinds.Connect` 定義一次的工作種類；
  出擊走護送，因危險或敵船重新開火而結束時，bot 回船（`Escort.EndBoardSortie`）。什麼是敵船由 `Sides.PlaceOf` 決定（重生穿梭艇不算）。
- **紀錄分級**（`Foundation/Diagnostics/Log*`）：每個區域分問題、重點、細節；`cwp_log` 和 `<Logging detail>` 打開細節；每一行都寫進
  `ModConfigs` 的紀錄檔。一切正常時，載入和第一回合各只印一行重點（`App/Reports/LoadLines.cs`，2.27.0）；`Log.News` 給每回合都一樣的行：
  重點只說一次，之後算細節。
- **玩家的 F3**（`<RuntimeFixes quietf3>`，預設關；2.27.0）：規則在 `Domain/Console/ConsoleFold.cs`，看一行的顏色和用字，沒有任何訊息或模組的清單；
  `App/Settings/QuietConsole.cs`（用戶端）把它用在遊戲的主控台上，維持那一行計數，回答 `cwp_log f3`；`Foundation/Diagnostics/ConsoleLog.cs` 在兩邊用遊戲自己的
  掛勾（`DebugConsole.MessageHandler`）把全部寫進檔案。前置補丁呼叫到的東西都不可以寫主控台。紀錄資料夾只由 `RollingFile` 寫。
- **設定**（`Foundation/Configuration/Schema.cs`、`UserSettings.cs`）：每一段一份結構描述；`ModConfigs/CrewWorkPriorities/settings.xml`
  蓋過模組附的 `priorities.xml`；`cwp_config`。
- **模組安全**（`Foundation/Safety`）：模組清單差異、存檔裡不認得的物品和存檔備份、拆解和合併的物品帳。
- **玩家的模組**（`Integrations`；2.27.0，M20：一個模組）：啟用的套件一份快照（`Mods`，唯一向遊戲問的地方，lint R46），加一張表，CWP 認得的
  模組一個一列（`Integrations/<Mod>/integration.xml`；只有提醒的在 `Integrations/neighbours.xml`）。怎麼找到模組寫在 `Domain/Mods/ModTable`：
  先照工坊編號，再照 DLC 編號，再照名字，最後照它自己的程式。一列寫明它帶來什麼（`gives`：能力、醫療包、物品角色）、有沒有開關、CWP 的資料照
  哪一版寫、知道會出的問題。只有四個模組需要程式（`CodeAdapter`：Neurotrauma、Enhanced Armaments、HaloWeapons、Home & Harbor），啟用時才建。
  修正只在記憶體裡、只修違反那個 mod 自己宣告意圖的明確缺陷，每項都寫紀錄、可關。沒有啟用的模組不花成本也不寫紀錄。`Integrations.Cover` 說明
  其他每個模組怎麼照顧（`cwp_mods`、設定視窗的「你的模組」）；`PlayerFacts` 讀玩家自己的更正。設定需要模組帶來什麼是 `SettingInfo.Needs`（`SchemaNeeds`）。
- **補丁**：124 → 98 個，原版方法 94 → 87 個（刪掉 M1/M2、M3 改成策略掛點、M4 合併同一方法的補丁）。重播工具 `tools/replay`
  用同一份 Domain 程式重算錄下的求解。
- **船外：第二個登艦發布者（2.22.5，`<IncidentFixes waterparty>`）**：`Boarding.Water` 為船外的玩家或倒在船外的人（開放水域、殘骸、遺跡；
  不含重生穿梭艇、不含敵船上）發布 Vessel 0 的登艦工作：和敵船掩護同一種工作、同一個執行器、同一套風險上限，所以同一次解題一起權衡。
  見「船外和收尾（2.22.5）」。船外敵人項（`HazardMap.HostileOutside` = `Boarding.Water.Danger`）把水中敵人的危險加到路線的船外節點；
  我方房間和敵船房間裡的敵人交給房間自己的敵人項。

## 近似清單（A 清單）

成本模型和狀態機裡每一個估計，都在程式的位置標 `APPROX <編號>`。這張表是唯一的清單（2.22.10 把 2.22.2 到 2.22.9 分散的條列
整併成一張，並加上 A-10.n）。pre-commit hook 的 DOCGEN 檢查（V11）拿它對照英文版和程式：程式提到的每個編號都要有一列，每一列都要
有程式位置，或寫明 `doc-only`（只在文件）或 `retired`（退役）。「版本」是加入的版本，之後的修改寫在該列的文字裡。

| 編號 | 版本 | 近似 | 程式 |
| --- | --- | --- | --- |
| A1 | 2.22.2 | 成功率斜坡 `P(τ)`：直線，加上餘裕 | code |
| A2 | 2.22.2 | 發布者沒說明的工作種類用的預設利害（`Stakes.Default`） | code |
| A3 | 2.22.2 | 沉船分攤（下沉、壓壞）和裝置的命（依威脅的 `DeviceLives*`） | doc-only |
| A4 | 2.22.2 | 每一項風險（水壓、溺水、缺氧、火、輻射、敵人、砲塔射界） | code |
| A5 | 2.22.2 | 唯一技能加價、傷亡率、保留量的數值 | code |
| A6 | 2.22.2 | 路徑快取裡每職類一個代表 bot | code |
| A7 | 2.22.2 | 其他工作用走的速度，人命和船的工作用跑的速度 | code |
| A8 | 2.22.2 | 逐層定案（人命、再來船、最後其他）和同分的處理 | code |
| A9 | 2.22.2 | 每個 bot 各自選取貨點，不管別人 | code |
| A10 | 2.22.2 | 原版路徑還沒算出來時用房間圖估（`Appraisal.ExactPath` false） | code |
| A11 | 2.22.2 | 敵船上「能開火的砲塔」（有電、有人操作，或 `silentafter` 秒內開過火） | code |
| A12 | 2.22.2 | 能打的敵人用伺服器的真實狀態（倒下的可能醒來） | code |
| A13 | 2.22.2 | 登艦的利害（玩家的命放在人命層，加上損失的機率） | code |
| A14 | 2.22.2 | 瞄準敵方砲塔的座（打中會損壞砲塔、可能傷到操作的人，不保證打死） | code |
| A15 | 2.22.3 | 關門工作的船層利害：`FloodSpreadShare` .05 × 乾燥那邊的人數，加上那邊設備的命 | code |
| A16 | 2.22.3 | 走出去的時間再加 `evacmargin` 15 秒，以及撤離的保持帶（高出 10 秒、持續 3 秒）；出發前路太危險的，每 3 秒重看一次（複查 4） | code |
| A17 | 2.22.3 | D3 邊界門周圍 300 像素，玩家碰門算 10 秒 | code |
| A18 | 2.22.3 | 負載超過電網供電 1.02 倍算過載；供電不到 1 kW 算電源停了 | code |
| A19 | 2.22.3 複查 | 邊界門最多等 12 秒讓門口的人離開（複查 4：會被推到淹水那邊、沒保護的人，或艙口禮讓規則要等的人，不設上限） | code |
| A20 | 2.22.4 | 全船狀態安靜 5 秒才往下降，I2 上限（警戒 900 秒、戰鬥和進水 1800 秒、棄船 300 秒）是逾時，不是保持時間；「聲納範圍內的怪」用砲術的戰鬥警報（`Gunnery.AlarmOn`） | code |
| A21 | 2.22.4、2.27.0 | 從開始那一刻算起，玩家命令至少 2 秒、逃生反射 3 秒、不適合工作或剛起來 10 秒內不派別的工作（`Hysteresis`、`Roster.Held.cs`）；只擋有問到那一項的工作 | code |
| A22 | 2.22.4 | 破洞和火災事故的時限與保持時間；破洞的艙已知水位低於 5% 算恢復，火災的艙 30 秒沒火、已知氧氣至少 50% 算恢復，恢復要維持 10 秒才結案（`IncidentRules.RecoveredFor`）；在艙外有租約的焊工，離已知外破口 300 像素（約 3 公尺）內算到場 | code |
| A23 | 2.22.4 | 戰鬥時的崗位利害：砲 0.15、舵 0.2 × 船上人數（`Weights.PostShare*`）；時鐘是領頭敵人的到達時間，沒有就 60 秒；舵取玩家剩下的空氣和 60 秒較短的 | code |
| A24 | 2.22.4 | 抽樣的補丁（16 次量 1 次）不算進畫格計時（`Perf.FrameMark`）；`patchclock` 讓一回合完整計時（回合開始時生效） | code |
| A25 | 2.22.4 | 一個焊工每秒燒 0.5 點（一罐 100 點；原版從 200 耐久的罐子每秒取 1）：處理中的每件破洞事故讓焊槍燃料庫存這樣減少（`DamageControl.WeldBurnPerSecond`） | code |
| A26 | 2.22.4 | 分段的物品快照是最後一份完整的掃描，掃完馬上換上，所以最多晚大約 1 秒加上掃描本身，最多 10 秒（`ItemScan.FrontCeiling`），超過就讀的人自己同步掃；讀的人本來就會檢查 `Removed`；前後比較的數量（醫護做的醫療裝置）直接數 | doc-only |
| A27 | 2.22.4 審查 | 畫格驅動下的結果監看：名單、時鐘、傷亡、近身協同（它的時間窗假設每秒看一次）每秒看，其他四個（命令、重複、戰備換裝、不變式）每秒輪一個，所以各 4 秒一次；相位 7 被延後時，每秒那四個照跑（`Outcomes.Core`）；舊的連鎖（slicer 關）每秒全部看，和 2.22.3 一樣（`Outcomes.Tick`） | code |
| A28 | 2.22.4 審查；2.22.6 結案 | 分段工作的一步不會被切開：醫療回報改成一步一個病症（`MedicalKnowledge.BriefSteps`，醫藥 (g) 檢查最長的一步；A49）；架子盤點每 16 個架子停一次。 | code |
| A29 | 2.22.5 | 水中被圍的人 `waterrange`（30 公尺）內的敵人算船員都知道：不看視線（`Boarding.Water.Read`）；被圍的人看得到，船員和原版一樣從無線電聽到，風險上限擋住壞處 | code |
| A30 | 2.22.5 | 船外支援的水中那段當直線游過去：HullChart 的直線距離、`HullGraph.DefaultSpeed`（地圖不認得水，不用穿潛水衣的速度）；航道和敵人項每隔 `HostileReach` 取一點，最多 10 點，最後一點是目標（`HazardMap.AppraiseOutside`） | code |
| A31 | 2.22.5 | 船外有武器的人算 `BoardThreat` 0.3，和登敵船一樣；船外的危險是 `WaterHumanDanger` 0.05，在原版戰力 / 5000 的尺度上介於 Crawler（0.02）和 Hammerhead（0.1）之間 | code |
| A32 | 2.22.5 | 船務層查看的利害（開著的破洞旁的撞擊或爆炸聲；審查 survey-3）：S = 0.02 × 船上人數、q 0.3、時鐘 120 秒（`Weights.Survey*`）；一般層的查看沿用舊的優先度當分數：煙 50、聲響 40 | code |
| A33 | 2.22.5 | 收尾的電力回報列出低於 50% 的電池（`Recovery.Power`）；只回報，2.22.7 的帳本會取代它 | code |
| A34 | 2.22.5 | 水中被圍的人附近的怪物算 `BoardThreat` × min(3, 戰力 / 100) 個武裝的人（一隻 Crawler 算一個）；船外的危險照原版戰力 / 5000（Ref R48） | code |
| A35 | 2.22.5 | `water.nobody` 的「不准出艙」理由：敵船那句已經說過「留在船上」時，從 StayInside 開始的 30 秒內算已經說過，玩家不會聽兩次 | code |
| A36 | 2.22.5 | 抵銷威脅的能打的人只算在船外、在被圍的人附近的船員，不算船裡的人（`q_raw = Σ 權重 − 0.3 × 武裝的人`） | code |
| A37 | 2.22.5 | 事故簿直接從進行中的狀態收掉的破洞或火災（玩家焊好的洞、別人滅掉的火），在它「已控制」計數增加的那一秒也開收尾清單；兩件同時消失可能都開；每個動作仍由檢查和重開門的條件把關（`RecoveryBook.Lists`） | code |
| A38 | 2.22.5；2.22.6 結案 | 敵船收尾清單的「戰鬥關門」回報原本數自己船上房間之間、一邊水超過 30% 或有火、而門控紀錄沒有的關著的門；現在直接讀 BattleDoors 自己的清單（`BattleDoors.KeptShut`、`Recovery.KeptShut`） | retired |
| A39 | 2.22.5 審查；2.22.9 退役，由 A-9.3 取代 | `<Escort keepaboard>` 留下的可派名額照固定順序給水中支援的位置，代替工作板依利害選：先給上一次解題有人能接的位置，再給每個人的第一個名額，再給 q 高的（`Boarding.Water.RankPlaces`；能不能接的記號是上一次解題的） | retired |
| A40 | 2.22.5 審查 | 架子上最後看到的那支滅火器（每 3 秒看一次）在活著的玩家身上時，這個架子算放回了：船員拿不回來（`Extinguishers.PlayerKeeps`） | code |
| A41 | 2.22.6 | 只靠生命值趨勢的死亡預測比依規則的不可靠：q 0.7（`Weights.CareTrendQ`、`CareStakes`） | code |
| A42 | 2.22.6 | 沒有預測的 Neurotrauma 急性徵象給 60 秒時限、q 0.5（`CareAcuteClock`、`CareAcuteQ`），讓這條命在救命層定價，不是用點數；只有 Treat 工作用它 | code |
| A43 | 2.22.6 | 技能當成預期重試：τ += WorkTreat × (1/P − 1)，P 最低 0.25（`CareStakes.SkillChance`；原版的擲骰 Ref R64，或 Neurotrauma 自己的規則 Ref R65） | code |
| A44 | 2.22.6 | 計畫的技能需求是最強病症最好的非手術藥的 `medical:L`（`CarePlan.Steps`）；強度低於 5 的病症不算；後面的步驟等計畫走到再評估 | code |
| A45 | 2.22.6 | 沒有時限的延後正式治療是休息層 30 點的工作，只在平靜時提出；接了就走到病人身邊交給原版的急救迴圈；同一個病人 300 秒後才再提，探視後沒有改變的要等病況變了才再提（`CarePlan.Deferred`） | code |
| A46 | 2.22.6 | 傷患事故的時間 5 / 60 / 60 / 900 / 30 / 30 / 5 秒（`Hysteresis.Casualty`） | code |
| A47 | 2.22.6 | 做出缺的藥算救這條命的一半（`Weights.CraftShare` 0.5、`CareStakes.Craft`）；血庫替病人急抽血或驗血型，病人計畫有時限時用同樣的利害，否則用一條命的休息層點數（400） | code |
| A48 | 2.22.6 | 拖人速度 = 原版走路速度 × Clamp(bot 質量 / 病人質量, 0.5, 1)（`SuitRun.DragSpeed`，Ref R67）；bot 自己走出房間的路照撤離的走法加權（爬梯 ×2.5、游泳 ×1.5），沒有走出房間的路就不算拖人（2.22.6 審查：原地治療不是拖）；抬人的評估只算走到病人身邊，拖的那段對每個 bot 都是利害裡的 WorkCarry | code |
| A49 | 2.22.6 | 分好幾格做的醫療回報（一步一個病症）可能混到同一個病人前後兩個時刻，最多約 2 秒（`MedicalKnowledge.BriefSteps`、`MedBrief.Slices`）；只有做完、而且中途病症沒變的回報才留下 | code |
| A50 | 2.22.6 | 出艙救援等掩護 `coverwait` 60 秒：比水中小隊出發久，比多數潛水衣裡倒下的人的空氣短（`OutsideRescue.Run`） | code |
| A51 | 2.22.6 | 選藥快取用最多一遊戲秒前的答案，條件是同一個救護者、病人、部位、旗標、病症、生命值、氧氣和原版答案；規則讀的其他東西（庫存、預備、急迫度、救護者的口袋）可能在這一秒內變了；每 64 次抽一次比對，不一致就本回合停用（`MemoSuitable`，醫藥 (f)） | code |
| A52 | 2.22.6 | `RescueGate.AllowsCached` 用最多一遊戲秒前的答案（失敗記憶有新紀錄、或這一對的暫停開始或結束時清掉） | code |
| A53 | 2.22.6 | 換路後的救援分兩段：從選定的出口出去，再用原版的走過去；回來時先走到選定的出口房間；原版的路走哪個出口，從路徑的節點讀回來（`AIObjectiveOutsideRescue.Run`，Ref R77） | code |
| A54 | 2.22.6 | 船外風險相差不到 0.05 的出口只比時間；在船上穿潛水衣算 10 秒（`OutsideRescue.Board`） | code |
| A55 | 2.22.6 | 送空氣的時限依原版的缺氧速度（Ref R75）；致命水壓算 10 秒；不模擬 Neurotrauma 對氧氣的改變（`BuddyAid.Board.AirClock`） | code |
| A56 | 2.22.6 | 互助：身上沒有裝備要另外拿算 15 秒，帶著但自己沒穿算 5 秒（2.22.5 的 −150 / −1000 偏好改成秒數，`BuddyAid.Board`） | code |
| A57 | 2.22.6 | 巡房 2.22.5 的偏好順序改成秒數：不在船上 +30、沒有能用的掃描器 +20、不是真正的醫官 +10（`Rounds.Board`） | code |
| A58 | 2.22.6 審查 | 治療計畫的「規則」原因是哨站規則，「不知道」來自評估的統計（第一個 bot 的原因），兩者都排在缺藥之前；被固定在休眠袋或船員不知道的病人沒有 Treat 工作，所以沒有計畫；不是工作板的出艙救援保留自己的文字（`OutsideRescue.Status`）（`CarePlan.Explain`） | doc-only |
| A59 | 2.22.6 審查 | 救治退讓的救命底線在上一次求解找不到別的可行 bot 時才放行，比 2.21.1 的底線晚一次求解（`Patients.TreatBlock`） | code |
| A60 | 2.22.6 審查 | 危機做的那一批，取出工作從紀錄派到製作時間 ×1.5＋120 秒，期間病人的計畫要是救命層（`MedicalCrafting.Crisis`） | code |
| A61 | 2.22.6 審查 | 延後治療只在某個受管 bot 的原版急救會收這個病人時才派（`AIObjectiveRescueAll.IsValidTarget` 含 CWP 的 postfix，Ref R79），每 10 秒問一次；那一步從計畫消失才算做完（`CarePlan.Deferred`） | code |
| A62 | 2.22.6 審查 | 因為等不到掩護（第二次複查：或只因砲塔射線，同樣在 `coverwait`）而放棄，同一段等待只說一次：這個病人下一次救援安靜地等、安靜地放棄，直到等待解除（敵人離開、射線空出或掩護到了）；第三次複查：或等待的原因換了（射線換成怪物；第四次複查：當初等的那隻怪物離開、換另一隻擋著，看是哪一隻而不是名字），那就重新說一次（`OutsideRescue.Ends`）。第五次複查：只因上次放手的地方有敵人（病人附近沒有）而等，水中小隊無從掩護（它顧的是病人附近），所以出艙救援 (b) 自檢不算它，距離註明是從那個地方算的；那個地方以救援者所在的船為準，那裡沒有敵人了或等待解除就忘掉，安靜的後續救援只要那裡還有敵人就保留。第六次複查：等待至少看病人和那個地方 11 公尺內（8 公尺中止距離加 3 公尺緩衝；出發後在 8 公尺退回），出艙救援 (b) 只算水中小隊的規則會回應的等待（`Boarding.Water.Needs`）。整併（第二到第八次複查整理成一張決策表）：每個狀態和派工本身都用同一個等待判斷（`OutsideRescue.Held`，被擋住時不派人，帶回途中沒人抓著也一樣）；帶回途中沒人抓著時和等待用同一個距離；救援者在救援中於敵人附近被迫停下（自己的威脅判斷、被打倒、或被原版、風險監看拿掉；交接、被更急的工作或命令叫走不算）都記下那個地方；安靜名單只有一個寫入點（`QuietEpisode`）：只有等不到掩護的放棄會寫入，其他結束方式、或病人已經不倒在船外，都會忘掉；安靜的後續救援出發後就是自己的一次救援，之後再等會說出來。整併複查：被打倒的救援者由救援下一秒就結算（它的 AI 停住，原本要等 2 秒以上，期間工作板會再派人進去），水中小隊掩護在外時仍被打倒的地方照樣擋住（停著的護衛不算掩護），帶回的時限不算沒人抓著而等掩護的秒數。2.22.7 審查：水中小隊的人在另一個病人旁（一個病人的等待距離內）被打倒，即使還有別的掩護在外面，那個病人的救援也先等（`OutsideRescue.Hold` 的掩護被突破名單）；被原版戰鬥反應拉走的救援者算被那隻怪擋住（`OutsideRescue.FoughtOff`，Ref R99）。 | code |
| A-5.4 | 2.22.5 | 程式裡的船層巡查利害編號：和 A32 是同一個近似（SPEC-2.22.5 的編號，留在 `Investigation.Board`） | code |
| A-7.1 | 2.22.7 | 每回合用量＝開始−結束＋做的＋充的＋拾回的＋從站點搬來的，每趟以 α 0.3 平滑（玩家自己做和買的看不到；`StockLedger.Usage`、`ConsumptionFile`） | code |
| A-7.2 | 2.22.7 | 補貨點＝用量 × 前置時間＋基本量，港口目標＝max(基本量, 用量 × 航程小時＋額外)，預設航程 1 小時（`StockLedger.Count`） | code |
| A-7.3 | 2.22.7 | 自己的庫存不必看到也算已知 | doc-only |
| A-7.4 | 2.22.7 | 預設用量（氧氣 1/小時、焊料 0.5/小時、滅火器 0.2/小時、潛水衣 0；`Weights`），有 D8 紀錄後換掉 | code |
| A-7.5 | 2.22.7 | 改上工作板的雜務沿用舊的優先度區間（`Bands`） | code |
| A-7.6 | 2.22.7 | 船員這回合站進去過才算知道的拾回地點（不探索） | doc-only |
| A-7.7 | 2.22.7 | 沒有已知活著的守衛、沒有守衛艙有人，就算死的遺跡（Ref R87） | doc-only |
| A-7.8 | 2.22.7 | 一趟的量＝`HowManyCanBePut` 讓搬的人空口袋放得下的，不算重量，最多一件重型潛水衣、用手抱（Ref R83） | doc-only |
| A-7.9 | 2.22.7 | 電池目標 50%（原 A33），2.22.8 前只回報 | doc-only |
| A-7.10 | 2.22.7 | 空位不到 10% 算滿（2.22.7 審查：超過 15% 才算有空位，`Storage.FreeAgainShare`；2.26.0：只看收一般東西的格子） | code |
| A-7.11 | 2.22.7 | 玩家的遺體＝這回合有玩家操控過的角色 | doc-only |
| A-7.12 | 2.22.7 | 商店價格取這個地點有貨的最便宜商店（Ref R84） | doc-only |
| A-7.13 | 2.22.7 | 每缺一件的保留人命值（潛水衣 0.05、氧氣 0.02、焊料 0.02、其他 0.005；`Weights`） | code |
| A-7.14 | 2.22.7 審查 | 一個缺口的人命值每輪報價只花一次：相符的東西分這一列缺的件數，其餘只算物品價值（`StockLedger.Spend`） | doc-only |
| A-7.15 | 2.22.7 審查 | 待售櫃一次收滿區裡一件多的、能賣的東西（超過目標加餘量，或散落的拾回物），絕不收藥品、醫療器材、武器、彈藥、爆裂物（`Storage.SaleCandidate`，Ref R97） | doc-only |
| A-7.16 | 2.22.7 審查 | 「醫官做得出來」＝知道配方而且材料在船上（`MedicalCrafting.MakesAboard`） | doc-only |
| A-7.17 | 2.22.7 審查 | 拾回的人身上潛水衣的氧氣至少半罐才出發，低於 30% 就回船（`Haul.SalvageAirLeave`／`SalvageAirTurn`，Ref R98） | code |
| A-7.18 | 2.22.7 | （第二次複查）用過一部分的焊槍燃料罐（高於回收線、低於一半）按燃料算，合起來每 50% 算一罐可用的（`StockTargets.PartlyFull`）。 | code |
| A-8.1 | 2.22.8 | 火災利害 ＝（房間裡的人 ＋ `FireNeighbourShare` × 敞開門口連到的房間裡的人）× 滅掉前傷到人的機率 ＋ 範圍內裝置的命＋ `FireSpreadLives` × 蔓延比例 × 船上人數；傷到人的機率 ＝ 打火時間 ／（打火時間 ＋ 時鐘），蔓延比例 ＝ 滅掉前蔓延的機率 ×波及房間 ／ 全船房間，機率 ＝ 1 − 0.85^((打火時間 − 到門口)/5)（Ref R104）；房間裡（或火在時鐘內會到門口的隔壁）有自己走不了的人時是人命等級（D-8.26） | code |
| A-8.2 | 2.22.8 | 救火的人 20 秒內沒讓火的總寬度少 1 就算卡住 | doc-only |
| A-8.3 | 2.22.8 | 第一到第三個人的份量 1、½、¼，每間最多 3 人（`Weights.HandShare`） | doc-only |
| A-8.4 | 2.22.8 | 門的來源：1 秒內上游的按壓（最多 6 跳、32 個物品；`Hysteresis.DoorTouchTrace`）就是那個人，動作感應器或計時器算自動，其他算不明（安全的 45 秒）；按壓記錄留 32 筆，同一個人重按同一個東西只更新時間 | code |
| A-8.5 | 2.22.8 | 門的工作到現場後 15 秒沒進展算卡住（走路不算）；沒有自己的進度量時用「門是不是想要的樣子」（0/1） | doc-only |
| A-8.6 | 2.22.8 | 門的決定同分時關門；一個意圖沒再說的話活 2.5 秒（巡門每 2 秒說一次） | code |
| A-8.7 | 2.22.8 | 缺電有人處理的利害 ＝ 缺電製氧機空氣時鐘上的人，或抽水機那池水的淹水份量 | code |
| A-8.8 | 2.22.8 | 反應爐餘量 ＝ 最大輸出 − 目前負載；餘量夠電池的充電用量才充電 | code |
| A-8.9 | 2.22.8 | 按鈕所在的房間是門那一側的房間或那一側的鄰房（一跳）就算在那一側；兩側都沒有按鈕的門照兩向算 | code |
| A-8.10 | 2.22.8 | 「焊槍歸零」＝ 封洞租約結束時持有人的焊槍燃料是 0、破洞還開著 | doc-only |
| A-8.11 | 2.22.8 審查 | 掩護的人受傷（`Casualty.IsWounded`）、下班，或沒有裝彈的槍（拖出的醫護除外）時就不能再掩護；不重算路線（`Boarding.CannotCover`） | code |
| A-8.12 | 2.22.8 審查 | 留艙窗口把沒武裝或已穩住的敵船算安靜；範圍內每一艘有武裝的都安靜才關窗口 | code |
| A-8.13 | 2.22.8 審查 | 陪同對象「在房間裡」看位置是否在房間的矩形內，不看 `CurrentHull`（Ref R128） | code |
| A-8.14 | 2.22.8 審查 | 危急時的削減（`Resuscitation.CutFor`）每個病人和救護者記 2 秒，給檢查 (2) 用。 | code |
| A-8.15 | 2.22.8 | 打撈的人的氣瓶夠去現場再回來還有餘量，且高於回程線，免得換兩次（`Haul.Salvage`；2.22.10 合併時在程式裡編為 A-8.15） | code |
| A-8.K6a | 2.22.8 | 心跳停止的治療 τ 以 bot 的原版 CPR 救回機率（除以 `ReviveChanceMax`）為上限；低於 `DamageSkillThreshold` 時 CPR 造成的傷害不計價（Ref R122） | code |
| A-8.K6b | 2.22.8 | 開刀通知裡點名的醫官是最近、能用、通過 `SurgeonGate` 的醫護；不問名冊的牽繩和空閒 | code |
| A-8.K6c | 2.22.8 | CWP 記到給藥後 20 秒內和手術進行中不用選藥快取；玩家給的藥不記，救護者口袋裡容器內的東西不算進口袋戳記 | code |
| A-8.K6d | 2.22.8 | 止血帶 300 秒、胸針 600 秒沒有排定根治就違反檢查 (7)；插過的胸針在 needlec < 15 持續 60 秒、心包填塞 ≥ 5 或氣胸 ≥ 15 時算快沒了（警告） | doc-only |
| A-8.K6e | 2.22.8 | 「哨站有人照顧」＝ 開過刀、有走路或病床工作、有治療租約，或同一間房的病床旁有醫護；只在病床使用中時檢查 | doc-only |
| A-9.1 | 2.22.9 | （和砲位、值班一起延到 2.23）砲位和值班在工作板上的成本 | doc-only |
| A-9.2 | 2.22.9 | 開刀的期望人命 = 規則列的風險 × 病人的利害（`SurgeryJobs.AppraiseOperate`） | code |
| A-9.3 | 2.22.9 | 留船人數在求解後依價值貪婪地刪，不在指派裡（取代 A39） | code |
| A-9.4 | 2.22.9 | 潛水裝等待的「來得及」是 SuitRun 自己的期限估計，「撐得過」用氣瓶最後一次的讀數 | doc-only |
| A-9.5 | 2.22.9 | 開關的證據是「在擁有者的回合裡開著，沒有退回或失敗行」（2.22.6 的 12-18 回合）。 | doc-only |
| A-10.1 | 2.22.10 | 改成 Cadence 的模組計時器，回合開始後第一次執行等一個固定偏移（不超過它的步長；Cadence 的 D11 規則）；攸關人命的模組用 `Cadence.DueNow`（沒有偏移）（`Cadence.Due`） | code |
| A-10.2 | 2.22.10 | `ShipMode.Gate` 每秒在第 4 階段算一次；閘門的答案最多舊 1 秒（`ShipMode.Gate`）。船況不即時時（回合剛開始、tick 出錯）閘門改看舊旗標（`ShipSignalSource.FlagGate`）；其中「平靜」是 2.22.9 的退路再加上沒有損管隊或滅火隊在做事，比 2.22.9 嚴（後續治療等他們做完；2.22.10 第四次複查） | code |
| A-10.3 | 2.22.10 | Steam 說明和更新說明保持在 7,800 個 UTF-8 位元組內，不論 Steam 的 8,000 指字元或位元組都在限制內（`.githooks/doccheck.py` 的 STEAM，Ref R141）。doc-only：位置在 hook 腳本 | doc-only |
| A-10.4 | 2.22.10 | 出港召回沒回來的船員，依固定順序取第一個符合的原因：倒下、還在路上（回船的工作還在走，或叫了不到 5 秒、還沒派到；2.22.10 複查和稽核）、受傷、命令、走不到或太危險（回船那趟的結束，或估價的擋下原因由 `WhyOfWords` 判讀）、在救人（人命租約、互助，或 60 秒寬限內的救人、換氧氣瓶）、在忙別的（船的租約、寬限內其他站內工作、自己出擊支援）、不明（`Departure.Missing`；這次召回的估價找得到路時才算出港 (a) 自檢失敗） | code |
| A-10.5 | 2.22.10 | 收尾的每秒一次改在第 4 階段而不是第 2 階段跑（同一秒內晚 2/8 秒）（`Recovery.Tick`，App/Wiring） | code |
| A-10.6 | 2.22.10 | 點名誰沒回來前的召回等待（`<Departure recallwait>`，90 秒）（`Hysteresis`） | code |
| A-10.7 | 2.22.10 | 水量超過 60% 的區間和 `Passable` 變化的圖表簽章延遲 2 秒才重建；致命的變化立刻重建（`HullChart`） | code |
| A-10.8 | 2.22.10 | 召回的「在船外」＝不在船員的船或與它對接的船的艙房裡；玩家和前哨站居民不會有召回工作（`Departure.Recall`） | code |
| A-10.9 | 2.22.10 | 自由文字的原因（其他模組的繁中句子或死信）取固定表裡它包含的第一個片段的 `WhyId`；「來不及」和「到不了」都算走不到（2.22.10 複查：「走不到」→ Unreachable、「走不開」→ Busy、「自己受傷」→ Hurt、沒有有子彈的槍 → NoTool、沒有能穿的潛水衣 → NoGear；可行卻沒派到、也沒有 bot 在做人命或船的工作的死信：某一格少了自身風險就值得去，或自身風險是最接近那一格最大（且不是零）的代價時，是 Danger；否則看最接近的一格：現在去沒有得 → NotNow（「算起來還不急」）、值得去（總值 ≥ 0）但在矩陣裡被擋（剛拒絕還沒到期、換人上限、忙碌或任期）→ Busy，不點名任何代價，其餘看最大的代價：時間項 → Unreachable、離崗 → Busy、物資 → Costly（2.22.10 第三到五次複查）；仍是 Other 的句子退回舊的通用說法，不說「原因不明」；但 `FreeWhy.Words` 拿到標成 Other、文字裡又沒有認得的片段的死信時說「原因不明」，不去猜呼叫者的預設原因，第二次發布稽核）。繁中照原句，其他語言聽 `WhyWords`（`FreeWhy`、`WorkBoard.DeadLetters`） | code |
| A-10.10 | 2.22.10 | 停靠自家哨站且平靜時，只有在站外也有 bot 通過空閒測試時，站內的 bot 才不參加船上的保養和雜務報價；保存、送貨、補貨和指定人的報價從不排除；排除後沒有任何一列（船上沒人通過估價）時，連同站內的 bot 重新出價（2.22.10 複查）；`<BoardFixes dockscope>` 可關（`WorkBoard.DockScope`） | code |
| A-10.11 | 2.22.10 | 路徑快取從起點艙房的錨點比較快取和重找的路（bot 走到錨點的那段不比）；連續三次偏差（超過 25% 且 2 秒）就丟掉那對艙房的路；每 30 秒核對一個有租約的 bot 的路（`PathCache.Verify`），用該類代表的節點懲罰，也就是快取找路時用的那一套（2.22.10 第四次複查） | code |
| A-10.12 | 2.22.10.2 | cutinarrest 的心跳停止「病因」是推定的：胸針壓得住的病症（心包填塞、氣胸）到「嚴重」的強度（5）以上、計畫裡有急迫的術式在治它；Neurotrauma 沒有替心包填塞訂心跳停止的門檻，所以失血之外又有嚴重的心包填塞時仍算它是病因（開刀照樣要有人在做 CPR；F3 寫「推定」）（`Surgery.ArrestCause`） | code |
| A-10.13 | 2.22.10.2 | 派醫護去跑腿，對現在需要醫官的病人的代價固定 30 秒（A2 的 WorkTreat），不是那個病人自己的期限（`Teamwork.CareWait`；真正的等待留到 2.23） | code |
| A-10.14 | 2.22.10.2 | 病人的照護已經在他手上的人（治療、開刀、縫合的租約，手術的那雙手，等著的手術可能分到的主刀）去跑腿，代價是 A-10.13 的兩倍（`Teamwork.HoldWait`） | code |
| A-23.21 | 2.23.0 | 哨站警戒：2.26.2：水裡的生物 30 秒內那一擊打破了牆，或在有破洞的房間 10 公尺內要進來；敵對的人在攻擊，或船員知道的、半個有武裝的人以上的（人）在 60 公尺內、比 5 秒前近了 5 公尺；30 秒沒有這種敵人就解除，最多 180 秒；之後把牠擱著，直到牠又打破牆、進來或離開到 90 公尺外（`StationDefence.OutsideThreat`、`Hysteresis.StationAlertSettle`、`.StationAlertCeiling`） | code |
| A-23.22 | 2.23.0 | 攻擊後，哨站的雜事最多等 120 秒，讓船員的急傷、火和破洞先處理（`Hysteresis.StationClearCeiling`） | code |
| A-23.23 | 2.23.0 | 守站的人：人不夠時每次警報只等一次，最多 10 秒；每一波的前 45 秒，還在拿武器的人算能打；低於原版危險下限的生物算四分之一個有武裝的人；5 秒都打不過就算守不住，10 秒都打得過就回去（`StationDefence.Force`、`.Withdraw`） | code |
| A-23.24 | 2.23.0 | 連續 3 次（每秒一次，回合前 15 秒不算）看到不在任何房間裡的生物，就算從海裡來的；進到我們哨站、又不是圈養或寵物，就是入侵者（`HomeScope.TrackWild`） | code |
| A-23.25 | 2.23.0 | 崗位房間離第一個入侵者至少走 4 秒，而且在牠去目標的路上最多多繞 1 秒（`StationDefenceRules.OnTheWay`） | code |
| A-25.1 | 2.25.0 | 敵人已經在船內時，身上有手槍的 bot 只有在走到櫃子（最多 30 秒）再加 4 秒還比最近的入侵者早時才去拿重火力，同時最多一半能打的人去；馬上要出去支援的人，12 秒內走得到才繞去拿（`Armory.Draw`）。拿備彈照同一條規矩；槍裡、口袋、船上都沒有子彈的槍算沒有武器 | code |
| A-25.2 | 2.25.0 | 武器分級：爆炸 200 px 或對牆 100 以上算特殊；一發不到 10、每秒不到 20 的不算傷人的武器；單手、沒標手槍的，戰鬥值 75 是衝鋒槍等級、一發 80 是霰彈槍等級；一發 120 以上的手槍平時不帶（`WeaponTierRules`；整張表：`inspect.ps1 weapons`） | code |
| A-25.3 | 2.25.0 | 在海上補庫存的製作，每種材料留 6 個在船上（`<StockFixes seakeep>`）；救命的庫存、焊槍燃料、燃料棒除外（`StockTargets.SeaKeep`） | code |
| A-25.4 | 2.25.0 | 跟著帶路的人往下跳，一次最多 2.8 公尺、一層平台一層平台下：落地快過 7.5 m/s（不計阻力約落 2.87 公尺）原版就會受傷（`Travel.StepDrop`） | code |
| A-25.20 | 2.25.2 | 砲位和破洞的預估一區一區往前算 240 秒，超過 480 秒的戰鬥當成打不完，離「過重」還有三成才算浮著（要重新算浮著得有四成五），占乾艙體積 5 % 以下的小區淹滿不算，砲手走回去補洞算 8 秒。多一人上砲要多出 5 % 的「每秒戰鬥換到的船」、挨 1.6 倍的打也撐得住，而且連續 10 秒都這樣算；撤一人要多出 50 % 或讓下場更好，持續時間是船還能撐的十二分之一（4 到 20 秒）；已經過重的船，砲只算它真的打出來的效果；低於預期的 0.41 就當沒用（`FightRepair`、`FightSeats`；在 `inspect.ps1 fight` 的閉環裡試過） | code |
| A-25.21 | 2.25.2 | 一座敵船砲塔算一座砲打 60 秒，怪物每 100 生命 8 秒（最多 240），再用砲真的打停了多少來修正（和 90 秒的預期比）；一人補一個洞 12 秒，比同一區最大的洞小 5 % 的不算一個；速率是 30 秒平均，破洞打開 5 秒內才算「正在挨打」；水漲得比已知的洞多 1,000/s 就是還有沒找到的洞；最後一發、一咬或新破洞後 20 秒內算挨打，8 秒沒動靜算對方停了；過重的船在量到以前當成每秒沉 3 公尺；離船殼近側 3 公尺內的砲座才算朝著我們（`Gunnery.Balance`、`DamageControl.Attack`、`TurretFirst`） | code |
| A-25.22 | 2.25.2 | 挨打時：要緊的房間倒數算一半，5 秒內被打中的房間能等就不再加人，空砲的彈藥和讓砲沒電的東西各值船上一半的人（`SealGuard.UnderFire`、`TurretAmmo.Board`、`PowerFeed.Guns`） | code |
| A-25.30 | 2.25.2 | 對單一玩家的話：戰鬥中和砲位上隔 15 秒，平時 8 秒，人命的話馬上說；目標要現在和 3 秒後都打得到，40 度內的同類 45 秒內不算新的；請船移動最多 60 公尺（`Speech.Private`、`Partners.Spotter`、`Gunnery.Spotting`） | code、12-18 和 12-22 的紀錄 |
| A-25.31 | 2.25.2 | 副手在手放上傷患 3 秒後才看；分數到最好的一半就算一樣好；每位傷患最多 5 趟、隔 12 秒；4 公尺內他自己拿（`Partners.Medic`） | code |
| A-25.40 | 2.25.2 | 病人還救得回來多久：Neurotrauma 的速率攤成每秒，當作沒有人幫他，往前算 300 秒；界線是低血氧 70、腦損傷 100 或三成機會心跳、呼吸停止（`Domain/Medical/LifeLine`、`Triage.Line`） | code |
| A-25.41 | 2.25.2 | 把倒下的人搬到病床：還沒選到搬的人算 10 秒，床邊 10 秒（床本身就能治的 2 秒），緊急開刀 65 秒，治療 20 秒；剩不到 9 秒的路就一定搬到床邊（`Surgery.TimeForBed`） | code |
| A-26.2 | 2.26.2 | 替槍拿備彈：上一趟有拿到（空槍的：或中途被打斷），5 秒後才再去；沒拿到、或拿到的又不見了，30 秒後；口袋沒位子就不去，只有空槍的第一份例外（`GunRules.MayGoForRounds`）。沒有路的櫃子只有那個 bot 60 秒內不再去（敵人在船內而他什麼都沒有時 15 秒）；大家都有槍、裡面沒有敵人時，軍械庫每 5 秒才安排一次（`Armory`） | code |
| A-26.71 | 2.26.2 | 自家哨站沒人在幾個世界步：上次離開多久（Home & Harbor 自己數的），最少 3、最多 15；不知道就當 3。照這個備發電機燃料（每台每步 1 瓶）和食物（每步居民的三分之一）（`BalanceRules.UsualSteps`、`MostSteps`） | 程式 |
| A-27.10 | 2.27.0 | 哨站機器的耗用備停靠 20 分鐘的份，照量到的速度；還沒量到的一台 2 個（`BalanceRules.StaySeconds`） | 程式 |
| A-27.11 | 2.27.0 | 哨站的止血和止痛藥：夠三分之一的人用，至少 2（`Harbor.LeastCare`）；用得多快沒有量過 | 程式 |

## 設定視窗、撤離和保乾（2.22.3）

開關：`<RuntimeFixes settingsmenu modsettings>`、`<ShipFixes evacmargin pressuredoors doorhorizon starvedwhy brokenlink>` 和根元素 `enabled`。
已退役（一律開，舊設定檔的鍵會被忽略）：2.22.9 起的 `<ShipFixes evacuate>` 和 `suitdeadline`。

- **玩家端程式。** CWP 第一份遊戲本體（玩家端）程式是設定視窗（`App/Settings`：`SettingsMenu`、`SettingsWindow`、`SettingsClient`）。
  每個檔案整個包在 `Shared` 裡的 `#if CLIENT`，專用伺服器的編譯完全沒有它，沒裝 CWP 的玩家也碰不到；lint R28 不讓 GUI 型別出現在其他
  檔案。`tools/inspect` 把原始碼解析兩次（SERVER、CLIENT）：只在一邊找到的補丁在 `tools/patchlist.txt` 標 `[client]` 或 `[server]`，
  只對那一邊的遊戲檢查；兩邊的結構都檢查；`docs/MODULES.md` 也列出只在玩家端的類別。**各邊的補丁數（2.22.6.1）：** 專用伺服器 90 個，遊戲本體
  91 個（`GUI.TogglePauseMenu` 的後置補丁，模組「設定選單」）；2.25.0 玩家端再多一個（原版的 `SettingsService.Save`，模組「模組設定分頁」）。
- **遊戲自己的「設定」選單（2.25.0，`<RuntimeFixes modsettings>`）。** 同一個視窗也是原版「模組設定」分頁裡的一頁。`App/Settings/ModSettingsTab`
  替 CWP 的套件加一個原版的 `SettingsService`，它的 `OverrideUI` 把視窗開在那一頁的框裡（`SettingsWindow.Tab`：沒有外框，分頁和按鈕各排兩列）；
  內容只有一份程式，放在兩個地方。那一頁在第一次更新時才建，也就是玩家真的看到它的時候；原版或 LuaCs 把框丟掉後再建一次，還沒套用的修改留著。
  選單的「套用」就是視窗的「套用」，分頁的重設按鈕就是「全部重設」（會先問），關掉選單就丟掉修改。這個服務從 CWP 載入到 `Dispose` 為止都在
  （大廳、回合、編輯器）；原版呼叫進來的每個入口都接住例外，出錯只會是一頁空白和一行 F3。
- **主選單（2.25.0）。** CWP 的程式在主選單不會執行，LuaCs 只顯示套件宣告的設定。`ModConfig.xml` 宣告 `Config/MainMenu.xml`（由 `tools/mainmenu.py`
  從結構描述產生，`inspect.ps1 docs`：最多 100 項、玩家最常改的，列在那支腳本裡；第一列說完整的視窗在哪裡），並設 `AllowChangesWhileExecuting="false"`，
  所以那些列只出現在主選單。**有了 `ModConfig.xml`，LuaCs 只執行它寫到的東西：** 它也宣告 C# 和 Lua 的資料夾，檔案和順序與 LuaCs 自己找的完全相同
  （R262）；有程式的資料夾沒寫進去時 DOCGEN 會失敗。LuaCs 把值存在 `Data/Mods/<套件>/SettingsData.xml`；`settings.xml` 仍是唯一的依據，那個檔只是
  它的副本（`App/Settings/MainMenuStore`）：CWP 以權威端啟動時，值和 CWP 寫在旁邊的記號不同，就是在主選單改過的，那一項以它為準，經
  `SettingsService` 寫進 `settings.xml`；接著，以及之後每次寫入後，副本照現行的設定重寫。在別人的伺服器上不搬（等玩家自己的下一場遊戲）；
  `settings.xml` 讀不懂或 `usersettings="false"` 時兩邊都不動。
- **唯一的寫入者。** `Foundation/Configuration/SettingsService` 是房主 `settings.xml` 唯一的寫入者（主控台 `cwp_config`、伺服器同步、
  單人遊戲的視窗），共用一個版本號。每次寫入都帶著它根據的版本，過期的拒絕。改回出廠值就拿掉覆蓋；沒有改變的寫入不動檔案；讀不懂的
  檔案絕不覆寫。預設組合（`Presets/*.xml`）先拿掉結構描述列出的屬性，再蓋上預設組合，舊檔存成 `settings.prev.xml`（檔案沒變、或原本
  就是沒改過的預設組合時不存）。檔案的寫入全部經過 `UserSettingsFile`（原子寫入、UTF-8）。`Schema` 和 `SchemaLayout` 描述每一項設定
  （型別、範圍、字詞、分頁、種類、何時生效）；`SettingsService.State` 照讀取者讀的方式算出值給視窗。
- **設定的網路格式**（`SettingsWire`；伺服器端 `Foundation/Compatibility/Compat.Settings`，玩家端 `App/Settings/SettingsClient`），
  經 LuaCs 網路（反射，R31）：`cwp.cfg.get`（玩家→伺服器：結構描述和模組版本）、`cwp.cfg.state`（伺服器→玩家：每頁最多 12 000 位元組；
  第一次或版本不同送完整列，之後送精簡列）、`cwp.cfg.set`（玩家→伺服器：根據的版本、apply｜reset｜preset、參數、請求編號、修改）、
  `cwp.cfg.result`（伺服器→送出的人：成功與否、版本、請求編號、結果代碼、數量、參數、繁中行、被拒絕的鍵和原因）。標頭用 `|` 分隔，
  欄位 U+001F，列 U+001E。伺服器回答每一次讀取（每個玩家每秒一次；太早的等那一秒過了再回答），只接受自己開房的房主、或（2.25.1）有全部權限的玩家
  送來的寫入（`SettingsAccess`；專用伺服器沒有房主），有改變就把新版本送給所有訂閱的人。視窗用結果代碼以玩家的語言顯示
  （`SettingsWindow.Verdict`），繁中行寫在紀錄。伺服器自己的 `settingsmenu` 只在啟動時讀一次（關著就回 `reason=disabled`）。
- **總開關**（`App/RoundGate`，`GameSession.StartRound` 的前置補丁，在回合的任何東西做出來之前；CWP 被載入到已經在跑的回合時也判斷一次，
  LuaCs 對教學就是這樣）：`enabled="false"`（權威端），或 CWP 不插手的模式（2.25.1，`PlayMode.LeftAlone`：PvP 和教學；每台電腦）時，
  拿掉 CWP 所有補丁（`UnpatchSelf`），拿掉 bot 身上 CWP 的目標，只重新掛上標了 `KeepWhenDisabled` 的模組：閘門自己、設定選單
  （才能再打開 CWP）和相容修正（其他模組的定義；不插手的模式裡什麼都不修）。不插手的模式裡，指令選單也沒有 CWP 的命令。
  `Config.Enabled` 一直是 false，直到之後某個回合開始時重新掛上補丁，所以 Lua 掛鉤的入口（聊天請求）不會收下修補沒掛上的回合永遠
  不會執行的工作。載入時綁好的 Integrations 仍掛著但不動作。停用時 `Bindings` 和 `cwp_compat` 會註明補丁已拿掉。回合中關掉：`Config.Enabled` 立刻變成 false
  （SPEC §2.6：工作板放掉所有租約，各規則停下），只有拿掉補丁要等下一回合開始（複查 5 取消了複查 4 的「撐到回合結束」）。
- **回合結束**（`App/RoundClose`，2.25.1），每回合一次：LuaCs 的 `roundEnd`（在 `EndRound` 和 `LoadPreviousSave` 之前），再加上
  兩個都不經過就離開的情況：單人遊戲的「儲存並離開」「離開」、關掉遊戲，和回合中的 `GameServer.Quit`（自己開房的玩家按「離開」時，他的伺服器
  就是這樣關的；不跑自檢，因為他的遊戲兩秒後會強制結束伺服器）。路線記憶每種情況都記。航程那一行和每小時用量要等原版存檔才寫
  （`Logistics/Stock/CampaignSave`，`SaveUtil.SaveGame` 的後置補丁）：原版沒存的回合就不記。
- **撤離**（`Logistics/DivingGear/SuitRun.Evac`）：每秒在潛水衣計畫之後，沒穿潛水衣的 bot 在它房間船員知道的「離致命水壓的時間」
  小於「走出去的時間 + `evacmargin`」（或已經在受水壓）時該撤。該撤的 bot 釘住的 SuitUp 工作帶人命層的利害（`DivingGear.Board`），
  除了它自己需要的以外，其他租約都以 Preempted 撤離 放掉，用逃生優先度去做。玩家的命令讓它留著（只問一次）。撤離會持續到 bot 走出
  房間、房間不再會變成致命，或餘裕高出 margin 10 秒並持續 3 秒（A16）。回合行數的是人。
- **保乾**（`DamageControl/Pressure/PressureDoors`）：每秒算出淹水的一整區（`doorhorizon` 秒內會變成致命、由開著的通道連起來的房間）、
  通往乾燥房間的邊界門、裡面的人（沒保護、活著，清醒與否都算）、在某人路上的門（潛水衣計畫的路線、租約快取的路線）和 D3 的門（玩家
  在那一區、在 300 像素內，或 10 秒內碰過那扇門）。沒人的一區其餘的門變成船層的工作板工作（`WorkKey(Job, door, ErrandSource.PressureDoor)`，
  利害 A15），給外面、走到開關不必穿過那一區的 bot；門口站著會被門推到淹水那邊的人（玩家，或不在乾燥那一側的人；原版把人推向他身體中心
  那一側）時不派，最多等 12 秒（A19），之後交給隔艙規則；沒保護、會被推到淹水那邊的人，或站在艙口開口裡的人（去關的人會在開關旁一直等），等到他離開（複查 4）；門推開也不會出事的人不等：不怕水壓的人、倒在乾燥那一側的人（複查 5，去關的人也照按）。`doorhorizon` 的預測來自潛水衣路線：`<SuitRun enabled="false">` 時只有已知淹滿受壓的房間算淹水區，也不會撤離（第一次進水時 F3 寫一行；複查 5）。由 `AIObjectiveCloseDoor` 去做，有人走進門口或玩家靠近的那一格
  就停。`DoorControl` 的淹水規則不碰有人那一區的每一扇門和被保持開著的門；船員關上又被打開的門，玩家（或不知道是誰的「set_state」）
  打開的 45 秒內不再關，bot 打開的 5 秒後再關（它正在走的路線經過這扇門，從往回兩個節點到往前一個；路線走完了、門是路線終點、門的節點已經在目前節點後面（複查 5），或是關門時那條路線，要它已經走到門的另一邊才算）。工作板正在關的門，火場規則不再派第二個人（複查 4）。
- **缺電**（`DamageControl/Assessment/DamageControl.Starved*`）：開著、電壓低於最低值的重要設備，從它所在的電網和沿電線走到第一個卡住的
  東西，給一個原因：沒電源、電源停了、過載（A18）、斷線、繼電器開著、不明。原因持續 2 秒才說，回合開始的 10 秒內不說。只診斷。

## 狀態機、事故和畫格驅動（2.22.4）

- **狀態種類**：狀態機規格（`Domain/Machines`，用 `MachineSpec.Builder` 建）的每個狀態是其中一種：定時（Timed，逾時就離開）、
  監看（Watched，可以停著，但超過時限 I2 監看會印紅字「沒往下走也沒交出」）、保持（Held，被 CWP 以外的東西留住：玩家命令、倒地、
  靠港、附近有敵船；D10，沒有逾時）、平時（Ground，每個機器一個，沒有逾時）、結束（Terminal）。每一對（狀態, 事件）不是一條邊就是
  寫明原因的 `Ignore`；搶先事件（`Preempts`）不等停留時間。狀態機的數字只放在 `Hysteresis.cs`（CWP101）。
- **目錄和檢查器**：`MachineCatalog` 列出各份規格（十二份；2.22.10 加出港，2.23.0 加哨站防守，2.27.0 拿掉船員、陪同和顧爐的鏡像；圖由程式產生到
  [docs/generated/MACHINES.md](generated/MACHINES.md)）；其他的是：傷兵、敵船、破洞、火災、全船狀態（L0）、租約鏡像（L2），
  2.22.5 再加收尾清單和線索，2.22.6 再加傷患事故（用事故表）和出艙救援行動。check-all 的 `MACHINES specs=12 … problems=0` 就是靜態檢查器（規則 1–8：到得了、非結束狀態都有出口、逾時或時限、一個平時、每一對
  都有決定、搶先事件離得開每個有停留時間的狀態……）；`inspect.ps1 machines` 印出表格。轉換時的不變式（`Tracked.Check`）每次狀態改變都會檢查，
  違反印「[CWP 狀態] 不變式：…」。
- **全船狀態（L0，`<MachineFixes shipmode>`）**：整艘船一個答案：靠港、巡航、警戒、戰鬥、進水、棄船。`ShipSignalSource.Read`
  收集訊號（只算潛艇上的火、沒寫原因的破洞、敵船、死信、進水、召回）；`ShipModeRules` 安靜 5 秒才往下降（A20）。它回答無線電危機（D7）、
  戰後安靜的關卡和基地的「船上需要人手」。`IncidentBook.Calm()` 維持 2.22.3 的意思（敵船和死信）。
  它停止更新時，讀的人退回舊旗標。
- **還留住船員的事（2.27.0，`Board/Roster/Roster.Held.cs`）**：`Roster.WhyNot` 先問現在有沒有玩家命令、適不適合工作、是不是在逃生；其中一項開始時，
  名冊記下它留到什麼時候（A21），訊號一閃一閃時人才不會每秒被叫走又放回來。到 2.26.1 為止這是一台八個狀態的狀態機（`BotStates`，L3）；
  用和遊戲裡差不多的訊號問 580 萬次，三個時間的答案有 99.92% 一樣。
- **租約鏡像（L2）**用它的表檢查每一次租約狀態的寫入。
- **破洞和火災事故（`<IncidentFixes breach fire>`）**：潛艇上每個有已知外破口的艙、母港每個著火的艙各一份（`Breach.Feed`、
  `Fire.Feed`）：發現 → 沒人管或已派 → 處理中 → 控制住 → 恢復 → 結束 → 移除。沒人派的事故帶著負責功能寫明的原因
  （`Dispatch.WhyUnstaffed`、`FireFighting.WhyUnstaffed`，`Deferred`）；沒原因超過 30 秒（火 15 秒）就是紅字 I1
  「沒人派也沒說原因」，I2 不管有原因的。逾時轉成沒人管的那行寫出原因（2.26.0，`Tracked.TimeoutWhy`，細節行），
  回合結算把這種算成「先放著」，不算「沒人管」。無線電「[room]破了洞，現在沒人能去補」在沒人有空時就說（發現時也說，在工作板解題之前），
  真的說出口之後取代工作板的「沒人走得開」；它說不出口時才由工作板那句代替。每段沒人管的時間只說一句。
  重點行：開始、轉成沒人管、轉成控制住（每份最多 3 行）；其他是工作板細節。
- **畫格驅動（`<RuntimeFixes framecap slicedms phasebudget patchclock>`；`slicer` 在 2.22.9 退役，一律開）**：見「遊戲進行中」。連續 3 秒超過預算的相位
  改成每 5 秒跑一次（只有相位 7 可以；它每秒的核心照跑）。分段工作：做一半停超過 0.5 秒（分段或驅動關了）就丟掉、算過時，
  不會拿舊的讀數做完。分段工作只讀遊戲狀態，找到的事由主人在下一個安全點處理。只有一個例外（2.26.0）：找散落庫存的那一輪可能替某類物品選定主櫃
  （`Storage.PlanFor` 在櫃子上加標籤，和每次收東西時一樣），這一輪被丟掉時，選好的主櫃仍然留著。
- **舊的損管路徑**：P0（2.17.1 的據點順序和它的 `Dispatch.enabled` 開關；2.22.10 起不在退役表，D-10.23）在 2.22.4 刪除（D1）：使用者的三個回合紀錄（p1217、p1217b、
  p1217c）分別印了 94／125／139 行「[CWP 損管] 指派：」，這行只有 `Dispatch.enabled=true` 才會印，也沒有使用者設定覆蓋，所以 P0
  從來沒跑過。P1（`<ActuatorFixes damage>` 關：Dispatch.Rank 抬升、A3、A5/A6、A2 派工那半）和 P2（`<BoardFixes damageboard>`
  關：Dispatch 自己派）到 2.22.8 為止由 `OldPathMeter` 計數（「損管舊路徑」、`oldpath=`）。D2 在 2.22.6 達成（P1 0 秒、P2 0、
  執行器退回 0），2.22.9 刪了 P1、P2 和計數器；共用判斷（P3，`Dispatch.SharedRules`，`shared=`）和 A2 封洞安全（`sealsafety=`）留著。

## 船外和收尾（2.22.5）

- **船外支援（`Combat/Boarding/Boarding.Water*`，`<IncidentFixes waterparty waterrange>`）**：相位 4、全船狀態之後，每秒一次：每個被支援的人
  （船外的玩家，或倒在船外的任何人；`IsCharge`）算 q_raw = `waterrange` 內威脅權重的和（人 0.3，怪物 0.3 × min(3, 戰力 / 100)，A34）
  − 0.3 × 附近有武器的船員（A36）；q_raw > 0 或人倒下就發布最多 `boardhands` 個 Vessel 0 的登艦工作（人命層）。評估（`WaterAppraise`）
  走出艙的路（出口，然後直線游，A30），檢查射線、StayInside 和風險，最後是 `<Escort keepaboard>`：2.22.9 起是工作板求解的預算（A-9.3；之前是 A39）。
  拿到的人跑護送的警衛目標（登艦出擊）；需要沒了、風險超過上限 1.25 倍、或 StayInside 禁止出艙時租約結束，但已經在外面
  把倒下的人拖回船的不叫回（2.22.5 審查 water-2；StayInside 也放行這種救人）。舊的增援迴圈只管兩邊都沒管到的人
  （`Escort.VesselGap`）。派不到人的是死信並寫原因，`water.nobody` 叫玩家往船上撤。
- **收尾（`Board/Incidents/RecoveryBook*`、`DamageControl/Recovery/Recovery*`，`<IncidentFixes recovery recoverydeadline recoverydoors>`）**：
  破洞、火災或敵船事故「轉成已控制」（從進行中轉成非進行中，或復發後再控制住）時開一張清單，同一個鍵併進還活著的那張。
  它的狀態機（`RecoveryMachine`，待命是監看狀態）：待命 → 事故穩定、船安靜（`RecoveryQuiet`：航行、警戒、靠港）時收尾中 → 完成（5 秒）
  → 結束；或在 `recoverydeadline` 逾時 → 600 秒後結束。被戰鬥打斷的時間累計、不重算，每張清單的逾時只算一次（審查 recovery-4）。
  項目分**關卡**（門、巡查、潛水衣、滅火器、補彈、護甲）和**回報**（焊槍燃料、氧氣、抽水、傷員、拾回、已知破洞、電池、手動的反應爐）。
  收尾除了重開門不自己派工：待辦項目給同類的既有發布者加 `RecoveryBook.Points`（補彈、換滅火器、用 `Upkeep.InsertFirst` 先巡、線索查看、
  潛水衣期限）。檢查是 App 接上的委派（`RecoveryBook.Probe`）；完成和略過不再改回，門除外，事故又起時已完成的關卡重新確認（審查 recovery-3）。
  巡查永遠走不到的房間（濕艙、沒有路點）略過（`Upkeep.Surveyable`）。重開門是每扇記錄的門一份快取的工作板工作（休整層、船務風險上限），
  由 `AIObjectiveCloseDoor` 的開門模式做；只算 bot 自己按開的。完成行和一句合併的無線電結束清單。
- **查看（`Duties/Investigation/Investigation.Board`，`<IncidentFixes survey cluehorizon>`）**：每條線索跑線索狀態機（沒看 → 已派 → 看過，
  或 `cluehorizon` 後過期），是一份由 `AIObjectiveInvestigate` 做的工作板工作；平常是休整層，開著的破洞旁的敲擊或爆炸聲是船務層（A32）。
  期限從第一次聽到算起；沒有路點的窄艙從相連、最近、走得到的那一間看（`Upkeep.Lookout`，2.26.2）。
- **包裝（`Board/Execution/CwpRetreat`、`CwpGoHold`）**：四個撤離目標（LeaveFire、LeaveBlast、LeaveHazard、AirPocket）繼承 `CwpRetreat`，
  三個走過去待命的（StandBy、EscortReach、TestGo）繼承 `CwpGoHold`；設計上行為不變（沒有開關），用 `inspect.ps1 compare` 和 check-all
  的 A4 搜尋（`wraps=7/7`）檢查。go-to 完成時怎麼處理由各目標自己決定：重複的 go-to 會經由 `IsDoneFollowing` 完成（Ref R62）。
  ComeAboard/GoAboard（救命的回船路）不包（D-5.11，2.22.10 確認：原版回船在船外三次找不到路後，
  就改用其他友方船的氣閘，Ref R139）。

## 醫療上工作板（2.22.6）

**2.27.1 的急救怎樣從一件工作接到下一件？**

```mermaid
flowchart TD
    T[指派主救] --> B{需要已裝氣瓶的甦醒球？}
    B -->|是| H[主救趕往現場，同步發布送件工作]
    H --> V{送件人、實物與收件人仍相符？}
    V -->|否| R[重新評估送件]
    V -->|是| G[確認交付]
    B -->|否| A[評估呼吸和其他傷勢]
    G --> A
    A --> M{正轉送通氣床？}
    M -->|停滯| A
    M -->|到達| S[檢查該傷患的實際照護者]
    M -->|否| S
    S -->|無人接手且仍危急| T
```

幫忙任務追蹤實際交件。NT 整合會核對氣瓶，確認電擊器耗電後才對同一位傷患暫緩再次電擊。救治工作結束時，傷患事故、待辦和時限檢查也會核對實際的床邊處置。

2.28 的 `InjuryLog` 只在沒有攻擊、傷害為零且僅有一項效果時，才交給醫療整合層判斷。
`Integrations/Neurotrauma` 會核對 NPC 身上仍有未縫合的切口、開刀者與效果來源相同，且暈眩強度正好為 1。
未載入這項整合或無法確認來源時，照常檢查受傷與誤傷。

- **治療計畫（`Medical/Plan/CarePlan*`、`<CareFixes careplan>`）**：醫療的讀取模型。每個有 Treat 工作的病人一張計畫：步驟（送到有空氣的地方、
  CPR、止血、治療、輸血、抬、從船外帶回、手術）、一個時限、一個原因，原因照固定順序（玩家、規則、不知道、缺藥、出艙、工作板、手術）並標來源。
  文字只在 `CarePlan.Explain` 組（出艙救援只給狀態和參數，`OutsideRescue.PlanState`），而且只在計畫的輸入改變時組。Treat 工作沒了、但還有
  延後的確定治療的計畫留下來當延後治療：平靜時是 CareFollowUp 工作板工作，只在某個船員的原版急救會收這個病人時才提（A61）。傷患事故
  （`Casualty.Feed`，事故表上的 IncidentKind.Casualty）把計畫的原因當 `Deferred`，所以 I1／I2 和計畫說的一樣。care.nobody 用簡短、照語言的
  文字告訴等著的清醒玩家（`care.why.*`）。
- **工作板求解的救治（`<CareFixes rescueboard explicitstakes>`）**：Treat、Carry、SeekCare 由工作板求解：評估是 `Patients.Appraise`（2.22.5
  負責人的規則變成評估的擋法，急救判定快取一秒，A52），利害是 `CareStakes`（每條命 S＝1，q 和時限來自檢傷，技能換算成平均重來次數，A41–A43）。
  救治退讓記在失敗記憶自己的子鍵，上一次求解找不到別人時救命底線會放行（A59）。互助、巡房、協作的醫官補給、血庫抽血、驗血型、出艙救援、
  延後治療、危機做藥都是 `BoardJobs`；舊的挑人是標了 R23 的舊路徑，只在 `rescueboard`（或工作板的 Job 種類）關掉時跑。醫療的暫停（急救不空轉的
  暫停、拿東西失敗、救治退讓）記在 `FailMemory`，用病人 Treat 鍵的子鍵 1–3，租約核心不會被它們擋住。
  2.27.0，一個人對一個病人只有一個答案：評估、被派的人的再看一眼、紀錄檔（`Incidents.Crew`）都問 `Patients.Verdict`；
  `Patients.CanReach` 就是原版自己的「過得去嗎」，以前工作板沒問（病人在船外的水裡時，救治只列出來不派，`BeyondReach`：
  那是出艙救援的事）；不扣生命值的傷，優先度的底線也給被派的人（`FirstAidRules.Goes`）；到了那裡已經幫不上忙的人馬上放手。
  `MedicDuty.HasFreeMedicFor` 和「一個病人一個幫手」留著：沒有人接的病人靠它們擋住一窩蜂。
- **出艙救援行動（`Medical/OutsideRescue`、`RescueRunMachine`、`<CareFixes outsideretry coverwait>`；2.22.6 預設關，試驗中；2.22.7 起預設開）**：等掩護（觀察 `coverwait`）→ 出艙 →
  換路（換出口，最多兩次，不走失敗過的）→ 帶回 → 完成，或放棄，放棄一定說原因。等待和出發用同一個敵人判斷（等待不小於 11 公尺，即 8 公尺中止距離加緩衝，病人在失血時也一樣；出發後 8 公尺；上次救援者被迫放手的地方也算，只要那裡還有敵人；這種等待不歸水中小隊掩護，A62）；等待時間跨回合累計；因為等不到
  掩護而放棄，同一段等待只說一次（A62）。每個狀態和派工都用同一個等待判斷（`OutsideRescue.Hold`）。水中小隊的掩護傳給救援目標，有掩護時不會在 8 公尺中止。
  2.22.6 最終審查：帶回途中等掩護另計時間（I2 不把等的秒數算成逾時）；掩護放行時保留放手地點；救援者倒下時，在它或病人附近、病人等待距離內有敵人就等；
  在掩護下出去（或當掩護）而倒下的人，自己的救援在掩護下也照樣等；正在救的人不因派工門檻（氧氣瓶、受傷）被換掉；從站著的失敗出口出到水裡不算重走（(c)）。
- **D4：危機做藥（`MedicalCrafting.Crisis*`、`<CareFixes craftincrisis>`）**：只做擋住救命步驟的那一樣（計畫缺的藥，只限救命病症的），一批，
  派手上沒有救命／救船租約、不在崗位或損管的人，不用玩家碰過的製造機；開始的那一批會記下來，取出（由能治療的人）一直派到取走為止（A60）。
- **撤離帶著傷患（`SuitRun.EvacCarry`、`<CareFixes evaccarry>`）**：拖人速度照原版拖人的限制（A48）；只有倒地的病人、而且路在房間時限前走得出房間才帶著。
- **補丁瘦身和合併規則（`Medical/Patches`，模組「醫療補丁」）**：每個原版方法只有一個 CWP 補丁：`RescuePatches` 管 AIObjectiveRescue 的六個，
  `TreatPatches` 管 Item.ApplyTreatment 的兩個。每段舊程式照原本的順序呼叫（HarmonyX 每個 prefix 都會跑，bool prefix 用 AND 決定 runOriginal，
  Ref R71），而且只在原本的模組開著時：`RescuePatches.OwnerOn` 對沒有自己補丁的模組問 `!Modules.Gated`（合併後 `Modules.Patched` 對它們永遠答
  false；Foundation 的修正暫留到 2.23），其他問 `Modules.Patched`。醫藥 (c) 會抓到夾進合併優先範圍的別人的補丁。合併後的一個註冊失敗，那個方法上
  的每段舊程式會一起關掉；綁定報告在「醫療補丁」下算 8 筆。選藥快取（`MemoSuitable`，A51）把 CWP 對救護者藥單的處理記一遊戲秒；原版本體每次照跑。
- **讀取**：`MedicalKnowledge.ConceptSet` 把轉接宣告的病症別名加進字面清單（目前只有心跳停止的判斷用）；宣告的危險源在效果掃描沒認出時也能分類；
  血型相關的判斷問 `MedicalKnowledge.HasBloodTypes`（`NtBridge.Present || Capabilities.Has(BloodTypes)`）。
- **下層呼叫上層**：沒有新增（工作板不點名功能；醫療的公告在 `App/BoardKinds.MedicalJobs` 接上）。

## 物流第二波（2.22.7）

- **庫存帳（`Logistics/Stock`，`<StockFixes ledger>`）**：整趟航程一張目標表，海上和港口都用。`StockLedger.Count`（每 5 秒，經 `StockTargets.CountRows`、
  `ItemScan`）每種庫存一列（`StockId`：種類、範圍、細項）：現有、目標（D5 基本量；在港口再依用量 × 航程補足，A-7.2）、補貨點、缺幾件、每件的人命值
  （A-7.13）。每種庫存只有一個寫入者（`ShipLedger.Want/TryWant`；庫存帳開著時焊料的量由它寫）。`Respond` 依那一列的順序選第一個現在做得到的補救
  （搬、充、回收、拆解箱、待售櫃、做、拾回、建議購買、回報；`StockRules.Remedies`），每個缺口一個 `Need` 給負責的功能讀（`StockLedger.Needs(補救)`：
  空罐讀充和回收、收納讀待售櫃、拾回經 `StockLedger.SpendGapLives` 讀價值）。庫存帳自己在海上的搬運和製作是工作板的工作（只在平靜時，Rest 層）。
  讀它的：收尾、出港檢查、港口、HazardMap 的焊料保留量讀目標；採購清單（`PurchaseList`）在商店每次停靠列一次買得到的「建議購買」列；
  `ConsumptionFile`／`TripLedger` 把 D8 紀錄留在房主電腦（讀不到的檔絕不覆寫，寫入先寫暫存檔）。
- **只有一個執行器（`Board/Execution/Executor.Trips`）**：原本的 `Managed` 行程表；`<BoardFixes jobswave2>`（回合開始時讀）開著時，會丟掉另一個
  一樣重要以上、還在跑的 CWP 目標的行程會被拒絕（`TripGuard`），每個呼叫都檢查 `Trips.Add`，`ChoreBoard.Bound` 和 `Actuator.Begin` 不會啟動被拒的目標，
  執行器停下的行程記成被搶先（不算任務失敗）。每回合計數：拒絕、默默取代（必須是 0）、放置失敗。
- **工作板第二波**：收納搬運（8）、掃地（35）、整理（36，指定）、空罐（27）、保養巡檢／大修（14／15；補哨站的 13 從 2.27.0 起是母港的「哨站備品」工作）、物歸原主（12）、清製造機（7）、
  借東西（37）、換燃料、充電（指定）、滅火器、砲彈、彈藥庫存、配槍（指定）、軍需、戰備（29，指定）、解藥都發工作板工作（每種最多 `Weights.MaxLivePerSource` 個、全部最多 `Wave2MaxLive` 個；
  30 秒沒人接的休息 60 秒）。`jobswave2` 關掉時，舊的挑人經 `BoardJobs.Legacy`（沒有租約的執行器執行），2.22.6 有差事認領的那幾種照舊認領
  （`BoardJobs.LegacyClaim`，接到 `RosterSweep.Claim`）。
- **拾回地點（`Logistics/Salvage`，`<IncidentFixes salvagewrecks>`）**：`SalvageSites` 記下船員站進去過的沉船和遺跡，以及現在能不能拾回（核心已死、
  沒有守衛、30 秒沒敵人、本船靜止或對接；有遲滯的判斷，不是狀態機，D-7.14）。`WreckSalvage.Bundles/Sites` 每個工作發一趟；乾路線單件用 StockMove，
  其他用 `Haul.ForSalvage`（穿裝備、重型潛水衣用手抱、回家收好、氧氣低就回船）。`WreckSalvage.Aftercare` 把被叫回的人手上的東西放下並計數。
- **母港事實**：`HomeFacts` 放 Home & Harbor 轉接（`Integrations/HomeAndHarbor`）宣告的機器類型和害蟲標籤（開關關掉時照留，目錄和哨站的需要也是，只有蟲巢和髒污不算）；母港程式只問它，不寫模組的名稱（R26＝0）。

### 12-23 那一局之後的收納（2.26.0）

- **原版收拾也照規矩**（`FloorSweep.Vanilla.cs`，`<FloorSweep vanillawaits>`）。`AIObjectiveCleanupItems` 和閒著的 bot 在房間裡順手撿的，在
  `ShipGate.Chores` 關著時（戰鬥、有人登艦、損管）先停；放下不到 `settle` 秒的、這段時間玩家拿過的、別人或掃地工作正在收的都不碰。
  在原版挑目標時問，另外每 2 秒問一次正在做的，因為原版的迴圈會留著它認得的目標（R166）。玩家下令的整理、玩家標記要拆解的東西不受影響。
- **任務的貨不當材料**（`HomeScope.NotOurs`：原版的 `Illegitimate`，或它的標籤，因為在我們自己隊伍的哨站裡遊戲不會說任何東西是不該拿的）。誰要拿東西或清點庫存都問它，
  2.27.0 起藥、血袋、解藥、燃料棒、武器、滅火器、氣瓶也是，掃地問 `HomeScope.Foreign`（只看任務的貨）。玩家說好不動的櫃子（`TakeGate.IsKept`）裡的東西答案一樣：
  沒有人拿，所以也不算庫存，缺的照樣去做或買。東西要放到哪裡問 `HomeScope.MayStore`，它不讓人放進這種櫃子。
- **留給隊友的衣服不動**（`Outfit.Claimed`）：有人正要去穿的，集中、掃地和原版收拾都不碰，profile 的 `<Wear>` 也不拿（2.26.2）。前線的人不讓出會少超過兩倍 margin 分的東西，
  也不讓出比換來的更能擋的（`Outfit.Yield.cs`）。
- **玩家替 bot 弄的裝備先照他的意思**（2.26.2，`Armory.LeftBe`）：玩家扶著他、開著他身上的東西時，和替他放上或拿下槍、彈藥、穿戴的東西之後
  `<HomeFixes playerhold>` 秒內，沒有人替他去拿、交換、代領或放回：軍械庫、常備武器（隊友拿來的也算）、陪同的裝備（他要呼吸的空氣除外）、戰後換回、
  互相交換、收口袋都一樣。走到一半的作罷，不算失敗。敵人在船內時只有「扶著、開著」算。
- **兩個 bot 直接交換身上穿的**（2.26.2，`Outfit.Exchange.cs`），包包連同裡面的東西一起整理。跟誰換由 `Outfit.TryYield` 決定：先給穿了更能擋的前線的人，
  再給增益最大的隊友；讓的人不會虧超過 `Unfair` 允許的。脫下來之前 `PackPlan`（Domain）先替兩人的每一疊東西排好位置，再一次全部換過去，
  不行就全部還原。隊友身上那件自己不合用時，照舊經過櫃子，而且只挑收得下舊那件的櫃子。
- **玩家給的，有需要就換**（2.26.2，`Outfit.Gifts.cs`）：平時換裝會把它換成好得多的（增益要平常的兩倍），或讓給更需要的隊友，玩家最後一次動他的裝備 `playerhold` 秒後就換，並告訴給的人原因。
  同一種再給同一個 bot 一次就是命令（`Tidy.IsOrdered`，記在物品上）：一直穿著。戰備換裝和 `<Wear>` 清單照舊不動玩家給的。
- **自己的哨站是船員補給的地方**（2.26.2，`<HomeFixes stationgear>`）。什麼時候由 `HomeScope.Supply.cs` 每秒決定：接上、平時、站裡沒有警報、船上不缺人手、
  沒有召回；在船上的 bot 要船上派得出來才去。給什麼由 `Loadout.StationGives` 決定：居民、機器、玩家的都不拿（包括玩家指定的櫃子），潛水裝不拿，
  而且只拿哨站保留量以上的（`StockTargets.StationSpares`）；衣服、包包和更好的工具不算保留量，因為舊的會留在那裡。補貨、換用和平時換裝都經
  `Loadout.IsRestockSource`、`MayFetch` 問它，做東西的材料不問。這種差事帶著 `TripInfo.FromStation`：拿走的記成船上的，留下的記成哨站的，
  所以「帶回原處」不會再搬回去。哨站不再供應時差事就結束（`Executor.Trips.Applies`）。船上的東西不會因此搬去哨站。
- **空位是收一般東西的格子**（`Storage.Slots.cs`、`Storage.Capacity.cs`）。格子收什麼自己會說：原版寫大小標籤（`smallitem`、`mediumitem`）或什麼都不寫；
  只收背包的格子、棧板、砲彈架、武器架、潛水衣櫃寫的是它的用途。各區的空位和主櫃的空格只算一般的，任務的貨連格子一起不算，
  任何一個 bot 打得開的櫃子就算。「要賣掉或拆掉嗎」只在靠港時問。
- **做好的彈藥箱留在加工台裡，直到有地方放**（`AmmoStock.CollectMade`）；裝填器缺的時候直接從那裡拿（`Fetchable`），它在等的時候同一種先不再做。這時有別的工作要用那台機器，由清製造機的工作取出來。
  沒有目標櫃子的 `StockMove` 找不到地方放就是失敗。
- **小艇留著自己的一份**（2.26.2，`Storage.Craft.cs`，`<StockFixes craftset>`）：收得下潛水衣的運貨艇（搬得動、有 `Propulsion` 的容器），或對接在主艦上的自己的船。
  船上不算它們也達到自己的目標以後，它們放潛水衣的位子在收納的順序裡排第一，否則排最後。除了戰利品和原料，不從上面搬東西走；
  主櫃不選在上面；只接在哨站上的船不進櫃子地圖。
- **自己那一區放不下的，放到用它的人打得開的櫃子**（`Storage.MostOpen`，跟著 `<StockFixes armorykey>`）：同一級的兩個別區櫃子，先選用它的人一半以上打得開的；
  藥和醫療器材看會治療的人。
- **有人正要放東西的位子算有人的**（`Storage.Arriving.cs`）。正在路上的東西每 0.5 秒從 bot 手上的搬運讀一次，原版的收拾也算（它也是用 `MoveItem` 搬），
  一有人排了新的行程就馬上重讀（`Executor.Trips.Added`）：登艦結束後大家會同時替手上的步槍找櫃子。空格不比要來的多，`HomeFor` 就跳過那個櫃子；只剩這種櫃子時那件東西等 15 秒（「空位都有人要放了」），
  全船共用的「沒地方放」記憶不記這種情形。早先選好的櫃子出發前再問一次；位子沒了的搬運就停下、東西留在手上，不讓原版走到了才丟地上（`LostPlace`）。
  穿上的潛水衣，櫃子的位子替它留 10 分鐘（`KeepSlot`）。
- **散落的潛水衣算船上有的**（`StockLedger.LooseOnes`）。用不掉的東西，散落的不算缺：不排搬運、不建議買，寫「10＋散落 6/12」。`Have` 仍是收好的數量，
  算多出來的用它。套數比放得下的多時，每回合寫一次（`Storage.PlacesFor`）。
- **搬運怎麼結束就怎麼說。** 東西在別人身上：`EndCause.Taken`，不算他失敗（`Actuator.Watch.cs`）；東西在櫃子裡：不算放置失敗（`Executor.Trips.InPlace`）；
  原版自己放棄：寫是拿的時候還是放的時候、離什麼多遠。走不到、或真的拿著走過一段的，那個櫃子 10 分鐘不給他用，其他情形只有 45 秒（`Storage.LeaveOut`）。

## 每個裝置一個主人（2.22.8）

救火隊、門、反應爐、缺電的負載和破洞，各自只有一個由工作板授予的主人；2.22.7 的舊路留在開關後面
（`<BoardFixes fireboard doorboard reactorowner weldboard helpboard>`、`<ShipFixes powerfeed>`；依 D-10.1 暫留到 2.23，見 2.22.9 和 2.22.10）。
12-18 的項目（戰鬥協助、給藥順序、港口通道的房間編號）是各功能裡有開關的修正。

誰決定一扇門要怎樣、誰可以寫它？

```mermaid
flowchart LR
  P[淹水、火災、壓力、收尾、巡門、救援、戰備] -->|DoorIntents.Want| A[DoorIntents：每扇門一個決定]
  A -->|一個 DoorJob| B[工作板]
  B -->|授予| X[AIObjectiveDoor]
  X -->|DoorGate.Press Job| G[DoorGate：唯一的寫入者]
  BD[BattleDoors] -->|DoorGate.Set Battle| G
  G --> D[門]
  D -->|SetState postfix| T[DoorTouch：真正的來源]
  T -->|玩家剛動 10 秒／45 秒| G
```

- **救火隊（`DamageControl/Fire`，D-8.1–D-8.3、D-8.26）**：`FireFighting.Publish` 每間著火的房間最多 3 個鍵（不超過能用的滅火器），
  利害 A-8.1 乘上份量 A-8.3。`Appraise` 問 FireSafety、拿滅火器的時間和路程；`AIObjectiveFireTeam` 是原版的滅火目標去掉遠火放棄（V1），
  照 A-8.2 判卡住；因為敵人或目標消失而放棄時會標記，不會記成「拿不到滅火器」。泡沫不是滅火方法（D-8.34）：原版的泡沫手榴彈滅不了火。
- **門的工作（`DamageControl/Doors`、`Navigation/Doorways`，D-8.4–D-8.7、D-8.28）**：每個門規則只說意圖；`DoorIntents` 每扇門選一個
  決定（人命 > 船 > 其他，再比命數，同分關門），發一個 DoorJob；`DoorGate` 是唯一的寫門者（CWP120），和決定不符或玩家剛動過時拒絕
  工作的按壓；`DoorTouch` 找出誰真的動了門（A-8.4），只有通行才算「事故中船員開的門」，戰備和收尾的寫入不算。巡門的「還需要」不算
  自己派去關門的人。`Doorways.OpenableFrom`（接成 `HullChart.DoorSide`）讓按鈕只在一邊的關著的門在海圖上是單向的。
- **反應爐唯一主人（`DamageControl/Reactor`，D-8.8–D-8.10、D-8.27、D-8.31、D-8.36、D-8.39）**：每個看守的反應爐一個 Fuel 種類的鍵；
  `ReactorRules.Wanted` 選降溫、上電、換燃料（沒燃料時排在上電前）、改自動（只對運轉中、手動、不是電路控制的）或看守，停留 10 秒。
  主人跑 `AIObjectiveReactorOwner`（`Override = false`）；房間只因為著火而危險時，FireSafety 允許就不歸 0。`ReactorOwner.MayOperate`
  只在主人佔著控制台時把別人的自主操作歸 0；有人奉命操作時主人讓出。換燃料沿用原版的燃料棒工作（D-8.32；併入等 2.22.10）。
- **缺電有人處理（`DamageControl/Assessment/PowerFeed*`、`Dispatch.PowerFeed`，D-8.11–D-8.14、D-8.25、D-8.35）**：每個缺電負載
  （2.22.3 的診斷，所以需要 `starvedwhy`）：斷線發修理工作 `(Job, 電箱, 41)`，繼電器只問，停掉的反應爐交給主人、燃料發電機交給加燃料，
  過載只在手動的反應爐時交給主人；電池低於帳本目標、反應爐有餘量時充電（A-8.8）。抽水 0/秒的原因只回報（PumpWhy）。
- **每個破洞上工作板（`DamageControl/Dispatch/Dispatch.Seal`、`Repairs/WeldReach.Board`，D-8.15、D-8.16）**：每個開著的破洞一個封洞工作；
  工作板依每個人選最快的方法（艙內焊、船外焊、泡沫），焊槍沒燃料就以 WeldDry 結束（A-8.10）。被工作板收回的船外焊不算失敗。
  2.27.0 補上兩個漏洞。*泡沫*：沒有判定的破洞，`BoardMethod` 拿手榴彈（`FoamGrenades.Method`：危急、`radius` 內有 `minbreaches` 個、
  一次只有一顆在路上）和「範圍內一個一個焊」比時間；以前負責看密集破洞的那個差事拿掉了。*平時從船外焊*：`Dispatch.SealsOnBoard`
  就是不看警報的 `BoardDecides`。判定會擋住所有焊工，所以 `PublishHeld` 替每個這樣的破洞單獨發一個工作：一個人、用破洞自己的時鐘、
  不管 `SealGuard` 給了那間幾個名額（一個都不會給），有沒有警報都發。平時，現在沒有辦法的（等水位、船在開、附近有敵人）不發，
  `Review` 找到辦法才發；沒有人能去的只記一次、不算危機（`Dispatch.QuietLetter`）。因為會過去的事折返（`Interrupted`）不算試過（第三趟才算）；
  拿不到手榴彈的人照樣可以焊那個洞。`Dispatch.Unfinished`
  在焊工回到船上以前一直續發：那時洞已經封好，沒有人續發的工作 6 秒後租約就會結束。出艙的那一趟不算「走不到」（`Actuation.GoesOut`）。
- **協作工作和認領（D-8.17、D-8.18）**：接手、遞物、清路、送電池和增援出艙在 `helpboard` 下是工作板的工作。ClaimBook 只留給暫留的開關，
  到 2.23 決定（D-10.1；P2 已刪）；認領那組算工作板路徑開著時的直接指派。
- **單一寫入者（CWP120、I7）**：規則裡的表（`tools/inspect/Analyzers/CWP120.cs`）列出誰可以寫門、反應爐和駕駛台；它擋下寫入者檔案以外的寫入點，
  繼電器的 `IsOn` 完全沒有寫入者。
- **海上的庫存帳**：I6 讀 `StockLedger.UncoveredAtSea`；只能宣布的列經 `WorkBoard.QuietPosts` 變成安靜的工作板死信
  （鍵 `restock:<庫存>/-1`，區域 庫存）。
- **港口通道的房間編號（8S-3）**：`HullChart.KeyOf`／`HullOfKey` 給港口通道釋放了 ID 的房間自己的鍵（Ref R124）。
- **戰鬥協助和給藥順序（K5、K6）**：每一項都是各功能裡有開關的修改（見 CHANGELOG 2.22.8）；次數在「戰鬥協助」「給藥」「哨站」回合行，
  檢查在 `cwp_board check`（TESTING 2.22.8）。

## 關掉就是原版（2.22.9）

D1：2.20.7 的路徑都沒了。P1/P2、`cwp_board legacy`、`Roster.Verdicts`、駕駛自己挑人和醫官自己挑人都刪了；97 個有證據的修正開關
（和 `<Board claims>`）先退役成一律開，結算時刪掉（`Fixes.Retired.cs` 留著它們的列給舊設定檔）。53 個還沒有回合證據的還原開關
暫留；2.22.10 把其中 5 個改成功能開關（D-10.2），其餘 48 個暫留到 2.23（D-10.1：2.22.8／2.22.9 還沒有擁有者的回合；`Fixes.KeptRestore`，
分頁「進階（暫留，2.23 決定）」）。

- **隔離（`Board/Runtime/WorkBoard.Isolation`）**：連續 `strikes` 次出錯或執行器建不起目標（`Actuator.Miss`），那一種的租約結束、本回合一直關著；
  一行紅字 `board.isolated`；RESULT `board_vanilla`。自檢「舊路徑」。
- **暫留的開關（removal-1，2.22.9 審查）**：暫留開關是 true、但它的工作板種類沒開時，什麼都不發布、CWP 也不挑人
  （`BoardJobs.OldPicks => !Wave2Switch`、`Teamwork.HelpToVanilla`、`FireFighting.RefreshToVanilla`、`DoorIntents.SwitchOn`、
  `WeldReach.BoardSwitch`）；舊的挑人只在自己的開關是 false 時跑（R36 標記 `// R36 kept <key> 2.22.10`）。
- **預算（`Board/Runtime/WorkBoard.Budget`）**：求解後依價值貪婪地刪，讓同一預算組的授予不超過上限（`KindSpec.Budget`；Boarding 的水中位置和
  經 `BoardJobs.JobBudget` 的船員出艙）：留船人數。
- **開刀（`Medical/Surgery/SurgeryJobs`）**：開刀和縫合是 Job 的工作（ErrandSource 42/43）；開刀的授予可以在同一次授予裡放下反應爐栓繩
  （會說出來）。Job 關著時，bot 開了沒縫的傷口照樣每分鐘無線電求助一次，F3 一行（`SurgeryJobs.OffBoard`）。
- **潛水裝等拖人（`Logistics/DivingGear/DivingGear.CarryHold`）**：拖著傷患出去的 bot，只要 SuitRun 說來得及、氣瓶撐得過，就繼續拖；
  一不成立就馬上加行程。
- **退役的設定（`SectionReader.RetireQuiet`／`RetiredNote`、`UserSettingsFile.DropRetired`）**：開服用主機的語言說一次，先列關掉的；
  `cwp_config get/set` 回答「已退役」；下一次寫設定前依版本備份，再移除。

近似（CHANGELOG 也有）：
  - A-9.1 到 A-9.5 在[近似清單](#近似清單a-清單)。

## 整併（2.22.10）

2.22 的最後一版只加一個行為（出港召回），其餘是把 2.22 一路長出來的規則變成會失敗的檢查。各工作包沒做完的，寫在 ROADMAP 2.23 並附原因。擁有者沒有在 2.22.8 或 2.22.9 玩過回合，
所以 53 個暫留的還原開關一個都沒退役（D-10.1）：五個改成功能開關（stationadvice、endtags、widthfold、stationpatient、armoryammo；D-10.2），
48 個留到 2.23，原因寫在 `Fixes.KeptRows`，放在設定分頁「進階（暫留，2.23 決定）」；它們的 false 仍跑 2.22.8 的行為。

### 實際的分層

| 層 | 資料夾 | 可以引用 | 檢查 |
| --- | --- | --- | --- |
| 1 Domain | `Domain` | 不碰遊戲；沒有時鐘、亂數或可變的靜態狀態 | `inspect structure`、lint R13 |
| 2 Foundation | `Foundation` | Domain | `inspect structure` |
| 3 Crew | `Crew` | Foundation、Domain | `inspect structure` |
| 4 Board | `Board` | Crew 以下；絕不提到功能的型別（`ShipGate`、`WhyId` 是 Domain 的列舉，召回是一個 `ErrandSource` 值） | `inspect structure`、lint |
| 5 船上系統 | `DamageControl`、`Medical`、`Combat`、`Logistics`、`Navigation`、`Escort`、`Teamwork`、`Work`、`Hauling`、`Exploration`、`Duties`、`Integrations` | 彼此和下層；其他模組只經 `Integrations/` | `inspect structure`、lint R26、R37 |
| 6 App、Dev | `App`、`Dev` | 全部；`App/Wiring.cs` 填入下層宣告的委派 | `inspect structure` |

### 不變式和它們的檢查

每個不變式都有一個會失敗的檢查（憲法第 15 條）。靜態檢查在 pre-commit hook 依暫存檔案選到時跑；執行時的自檢只在失敗時印出
（`cwp_board check`，以及回合結束時自動一次）。

| # | 不變式 | 靜態檢查 | 自檢 |
| --- | --- | --- | --- |
| V1 | 工作板是唯一的派工者 | lint R23、R38（`Board/Execution/` 以外的 `.AddObjective(` 要標 `// V1 reflex:`、`order:` 或 `grant:`）；INSPECT CWP121（每種工作都有 `KindSpec`） | 不變式 (a) |
| V1b | R20 認得的模組計時器（單獨的 `if (now < next) return;` 或 `if (now - last < gap) return;`）都走 `Cadence`；寫在複合條件或 `now >= next` 區塊裡的還沒涵蓋（2.23） | lint R20（`Cadence.Due`／`DueNow`，或 `// R20 instance:`／`hold:`） | 計時器 (a)、(b) |
| V2 | 每條命都算 1；人命 > 船 > 其他 | CWP102 | 不變式 (b) |
| V3 | 絕不製造第二個傷患 | INSPECT CWP122（每個 `KindSpec` 設風險或說明為何不用） | 不變式 (c) |
| V4 | 玩家優先：算人手、絕不指派；玩家的命令優先 | 租約保護；CWP120 | 不變式 (d)、出港 (b) |
| V5 | 每個裝置只有一個寫入者 | INSPECT CWP120（見下） | 門、反應爐、電力 |
| V6 | 其他模組只經轉接 | lint R26、R37（`Integrations/` 以外的 `NtBridge.Present`）；R46（只有 `Mods` 問哪些啟用了）；DOCGEN（有帶來東西的模組有開關，每個都有 REFERENCES 列） | — |
| V7 | 危急只有一個來源；一件事一個人說 | lint R39（`Board/Ship/`、`Domain/Ship/` 以外沒有 `Calm`／`Quiet`／`Crisis` 成員） | 台詞 |
| V8 | 每個設定都在 schema 裡、有三種語言標籤；退役的鍵只在退役表 | SETTINGS、DOCGEN（手寫文件提到的每個 `<段 屬性>` 存在或已退役）、XML | 設定 |
| V9 | 存檔裡不放東西；主機檔案只在 `ModConfigs/CrewWorkPriorities/` | INSPECT CWP123（見下） | — |
| V10 | 不默默移除物品 | lint R25 | — |
| V11 | 每個近似都有標示和列表 | DOCGEN（[近似清單](#近似清單a-清單)對照 `APPROX` 編號） | — |
| V12 | 每個計時狀態都有出口；停留短於逾時 | MACHINES、CWP101 | 狀態機 |
| V13 | 出錯的階段把工作交還原版 | lint R31、R36 | 舊路徑 |
| V14 | Domain 是純的；Board 不提功能 | `inspect structure`、lint R13 | — |

文字和文件有自己的檢查：TEXTS（各語言的鍵相同、譯文的佔位符都在預設文字裡、每個台詞編號都有用到或列在 `tools/texts-families.txt`）、
HISTORY（搬走的更新紀錄段落和標籤時的原文相同）、STEAM（工作坊文字的長度）和 DOCGEN（產生的文件就是程式產生的樣子）。選擇表在
[tools/README](../tools/README.md)。

### 主機檔案（V9）

CWP 不往存檔裡寫任何東西。它寫的每個檔案都在主機的 `ModConfigs/CrewWorkPriorities/` 底下，路徑都由 `HostFiles.Path`
（`Foundation/Safety/HostFiles.cs`）組出來。INSPECT CWP123 只允許這些檔案（`Dev/` 以外）呼叫寫檔：`App/CrewWorkPrioritiesPlugin.cs`、
`App/Reports/Reports.Catalog.cs`、`Board/Journal/BoardConsole.Dump.cs`、`Board/Runtime/WorkBoard.Record.cs`、
`Foundation/Configuration/ConfigConsole.cs`、`SettingsService.cs`、`UserSettingsFile.cs`、`Foundation/Diagnostics/Log.cs`、`RollingFile.cs`、
`Foundation/Safety/ModList.cs`、`SaveGuard.cs`、`Logistics/Stock/ConsumptionFile.cs`、`TripLedger.cs`、`Medical/Derivation/Derivation.Report.cs`、
`Medical/Knowledge/BloodTypes.cs`、`MedicalKnowledge.Report.cs`。寫的是：`settings.xml` 和每個版本的備份、`logs/cwp_*.log`（多人遊戲的玩家端：`client_*.log`）、`logs/console_*.log` 和 `console_seen.txt`（2.27.0，`quietf3`）、
`routes.xml`、`consumption.xml` 和 `trips.jsonl`（D8）、各種報告（`catalog.txt`、`medical.txt`、`meditems.txt`、工作板傾印和紀錄）、模組清單快照、
存檔保護的備份。`HostFiles.MayWrite`（2.25.1）：CWP 自己學到的東西，在編輯器、編輯器的測試和教學裡不寫。

### 單一寫入者（V5）

船員操作的每個裝置只有一個主人寫入；INSPECT CWP120 在主人的檔案以外發現寫入點就失敗。

| 裝置 | 唯一的寫入者 | 說明 |
| --- | --- | --- |
| 門 | `Navigation/Doorways/DoorGate` | 每條門的規則只說意圖；`DoorIntents` 挑出贏家；玩家動過的門不碰 |
| 反應爐 | `DamageControl/Reactor/ReactorOwner`（加上換棒工作、接手時的清除） | 只有在主人拿著控制台時，其他人才被歸零 |
| 電池 | CWP 裡沒有 | 原版的操作目標設定充電速度；PowerFeed 只發工作 |
| 繼電器 | 沒有 | PowerFeed 只問一聲開著的繼電器 |
| 駕駛 | `Navigation/Helm/`（`HelmWatch`，自動駕駛原地待命） | 2.22.10：自動駕駛、原地位置和目的地的寫入（`AutoPilot`、`MaintainPos`、`PosToMaintain`、`LevelStartSelected`／`LevelEndSelected`、`SetDestination…`、`SetMaintainPosition`、`DockingModeEnabled`、`TargetVelocity`、`SteeringInput`）是 CWP120 的寫入點（Ref R144）；玩家在駕駛台時永遠優先 |
| 抽水機 | CWP 裡沒有 | 原版的 `AIObjectivePumpWater` 設 `FlowPercentage` 和 `IsOn`；CWP 只發工作、回報 0/s 的原因（PumpWhy）；CWP 的任何寫入都會讓 CWP120 失敗（Ref R145） |

### 刻意保留的差異

看起來像、但回答不同問題的兩個部分，就保留兩個，寫在這裡（SPEC-2.22.10 §3.6）：

- **執行器。**`Executor` 綁定租約、調整優先度；`Executor.Trips` 跑行程工作；`Actuator` 啟動並盯著由執行器驅動的工作種類的原版目標。
  合併會動到優先度登錄，那是 2.23 的事。
- **設定說明。**`priorities.xml` 的說明是遊戲內的長文件（繁體中文）；`Texts/Settings/*` 是三種語言的短標籤。
  `docs/generated/SETTINGS.md` 由兩者產生。
- **路徑模型。**`PathCache`（原版尋路）是主要答案，`HullChart` 是冷啟動的備援（A10），`HullGraph` 是純的圖，`SuitRun.Routes` 回答的
  是另一個問題（離開房間要多久）。
- **事故後的工作。**`PostBattle` 在敵船戰後發布工作；善後清單追蹤一份項目清單。除非某個工作包在行為不變下合併了它們（更新紀錄會寫），
  就保留兩個；2.22.10 沒有合併（ROADMAP 2.23）。
- **庫存目標（2.22.10 複查 spec-11）。**`StockTargets`（帳本）、整備清單的最低量、善後的「補回目標」數量和 `Weights.ReserveThreshold`
  還是各有各的數字。合成一個來源會改變每個地方補多少，是還沒有回合證據的行為改變，所以等 2.23（ROADMAP 2.23、decisionLog G26）。
- **空閒測試（spec-9）。**`MedicDuty.FreeFor`（照護者問「有沒有空著的醫官」）和 `TablePrep.Idle`（誰準備手術台）保留自己的測試：兩者都在
  求解以外、對工作板沒估價過的 bot 跑，而工作板的 `Roster.Free` 需要它們沒有的 `FreeNeed` 和地點。改過去是 2.23 的事。
- **為什麼沒人做（spec-10）。**`RescueGate.Missing`（救護缺什麼）供回合行的「缺藥原因」和醫療庫存；死信的細節來自工作來源的原因編號。
  `[CWP 時鐘沒人扛]` 仍由時鐘監看（`Outcomes.Clocks`）印出，不是死信。合併會改變哪一行點名缺的東西；2.23。

### 狀態機

`Domain/Machines` 有十二份規格（`MachineCatalog.All`），出港是 2.22.10、哨站防守是 2.23.0 新加的。它們的圖（每個狀態的種類、逾時、停留、持有者，以及每條邊）
從程式碼產生到 [docs/generated/MACHINES.md](generated/MACHINES.md)；這一頁不再手畫。出港：平時（Ground）→ 出港檢查（安全檢查，15 秒）→
待命出港（玩家在駕駛台時 Held）或召回中（釘住的工作板工作，`ErrandSource.Recall`，每個在船外的船員一件；時限 `<Departure recallwait>`）→
有人沒回（說一次誰沒回來和原因，A-10.4；2.22.10 複查後由駕駛台的玩家撐住，召回工作繼續）→ 駕駛台 15 秒沒人或離港時回到平時，大家都回船時
到待命出港。駕駛台的停留從靠港起算；離港時有人在外面會點名一次，從平時離港也一樣。照玩家命令行動的 bot 只點名、不召回。
`<Departure recall="false">` 就是原版：沒有召回、也沒有點名；工作板的 job 關掉或被隔離時，狀態機停在平時並說一次（decisionLog G25）。

## 醫官和同一條物資規則（2.22.10.2）

作者要求在這個 hotfix 加新行為（decisionLog G44，偏離憲法第 11 條），每一項都有自己的功能開關（關＝2.22.10.1）。
既有行為的修正直接取代舊程式（第 14 條）。

- **同一條物資規則。** `Domain/Supply/SupplyRules` 是純規則（這一件能不能為這個請求拿，不能就給一個原因：`SupplyMiss`，
  只能往後加；2.22.10.2 複查加了 `NoneAboard`「船上沒有」）。`Logistics/Supply/SupplySource` 是唯一收集物品事實的地方
  （鎖、權限、禁用、在誰身上、製造機成品槽、危險源、認領、碼頭哪一側、所有權、備量），回答 `Judge`、`Pick`、`Count`、
  `Has`、`Explain`、`Fetch` 和 `Claim`。判斷的那一件就是去拿的那一件：`Pick` 指定一件，`Fetch` 就拿那一件。lint R40
  （ratchet）：`Logistics/Supply` 以外自己掃物品清單、自己判斷鎖和所有權的程式只能變少。緊急時（`Life` 的請求）在
  `<CareFixes bringacross>` 開著時碼頭兩側都算。
- **請求。** 每個請求寫明誰去拿（算他的權限）、誰用、替誰、在哪裡用。沒有拿的人的請求是「送貨」（只看所有權）。
  複查後手術台整備先選好人手再為他判斷（`SupplyAsk.Table`：平時只拿手術台那一處的，有人等救命時是救命的拿法）。
- **認領。** 跑腿的會先認領要去拿的那一件（`SupplySource.Claim`，最多 90 秒，到了別人手上就失效）。複查後主刀選定的那一件
  用 `SurgeryJobs.OperateKey` 認領，CPR 跑腿、補給、手術台整備都不會拿走；要的那件只因為別人認領了才拿不到時，
  手術先等（不超過拿東西的時限），不取消。
- **醫官開刀，助手跑腿。** `Teamwork.MayRun`／`RunWait` 把醫護去跑腿的代價算在等他的病人身上（A-10.13、A-10.14）；
  交東西時對方身上放不下就放進他那個房間的櫃子或腳邊；地上清理和整理不拿進行中手術要用的東西（`Surgery.Keeps`）。
- **以 Neurotrauma 的資料為準**（`Integrations/Neurotrauma/NtBridge`：手術包的器械、surgerytool 標籤、技能提示）。
- **哨站診所**（`Medical/Clinic/OutpostClinic`）：讀原版的 `MedicalClinic`（治得好的、價格、玩家排的），只給建議；bot 從不花錢。

近似：A-10.12 到 A-10.14 在 [A 清單](#近似清單a-清單)。

## 家務清單和哨站用電（2.23.0）

`<HomeFixes>` 上兩個功能開關（關＝原版，什麼都不跑）：`household` 和 `powersense`。兩個都只讀、只說：不買、不接線、不動開關、不搬東西。

**家務清單的每一行和用電的結論從哪裡來，誰會讀？**

```mermaid
flowchart LR
    G["原版的電網<br/>Powered.Grids、每台設備的用電"] --> R["StationPower.Read<br/>系統、電源、負載、充電"]
    R --> V["StationPower.Links、Solve、PowerNet<br/>繼電器和電池各送得到多少"]
    V --> B["Domain/Home/PowerBook<br/>Through、Judge、Cheapest（純規則）"]
    C["DLC 的設備目錄<br/>ItemCatalog、CatalogItem"] -->|"HomeAndHarbor.Catalog"| H["HomeCatalog<br/>價格、材料、研究"]
    H --> A["StationPower.Advice"]
    B --> A
    A --> L["Household.Register<br/>用電、氧氣、燃料、庫存、進水、<br/>設備、空罐、其他功能的行"]
    A --> F["Dispatch.PowerFeed<br/>缺電負載的回答"]
    L --> S["!狀態、cwp_home、<br/>停靠摘要、靠港說一句"]
    L -->|"Bulletin"| M["哨站管理員回報<br/>（HomeScope.Manager）"]
```

- **清單。** `Household`（`Logistics/HomeLoop`）每一行一個來源（`Register(name, order, Func<HouseRow?>)`），只有要顯示或要說時才問。
  每一行說哪裡不對、怎麼做、誰做：船員在做、排隊、要你決定。`HouseWeight` 照在家時的回應順序；最重的那一行就是靠港時說的那一句
  （清單開著時不再另外說 2.22.1 的「還缺」那句，它是清單裡的一行）。
- **由哨站管理員說（2.26.2）。** 有居民在 DLC 的管理員工作站上班時（`HomeScope.Manager`），靠港的回報由他說：`Household.Bulletin` 把最多三行變成短句
  （`HouseRow.Brief`、`Ask`），`ManagerSays` 決定用無線電、當面說或由船員轉告，`Speech.ForStation` 讓他說哨站的警報。沒有他就照舊
  （[什麼時候、怎麼說](design/2.23-STATION.zh-TW.md#2262管理員是哨站的聲音)）。
- **讀電網。** 停靠時每 5 秒，`StationPower.Read` 照原版的每一個電網，把電源能給的和設備用的加起來；電池充電分開算。電網之間是單向的連接
  （`StationPower.Links`）：開著的繼電器只從輸出端給電，最多 MaxPower；電池也只從輸出端給，長期只給得出它充進來的電（充電率 × 效率；
  存著的電能撐一陣子，會說幾分鐘）。所以接在艙口繼電器輸出端的船只會從哨站拿電，不會供電給哨站。
- **電到得了哪裡**（`StationPower.Solve`、`Domain/Home/PowerNet`）。算出設備最多拿得到多少電，每個電網先用自己的電源。結論說的是哨站最缺的那個電網
  和所有供電給它的。其他問題都是同一個算法換數字：空的發電機加滿後、把電池當成電線（是不是它擋著）、原版有的每一格充電率（十分之一一格），
  所以說出來的充電率一定調得到、也有用。
- **不管或說得保守的。** 沒有電源的電網，如果設備是因為接線盒壞了、繼電器開著斷路或開關關著而缺電，交給那些回答。哨站有接線盒壞著時，只說修好再看。
  隔著配電器時不知道分到多少，只說「看中間」，不說缺多少。
- **結論**（`PowerBook.Judge`，純規則），照順序取第一個：全部開著也不夠（Undersized，寫差多少 kW）、沒燃料、壞了或停著、沒接線；
  合起來夠、但有一路不夠（Blocked）；每一路都夠時：同一個電網上設備夠用、加上電池充電就不夠（RechargeHeavy；兩邊接在同一個電網的電池，
  拿多少就還多少，只算損耗），再來才是現在沒用到的問題。有設備缺電時絕不說「夠」（Unclear，只在沒有別的原因時）。
  改變撐住 10 秒才說一次；玩家打開哨站的發電機、電池、接線盒時最多每分鐘說一次；家裡在忙或哨站有警報時不說。
- **步驟**（`StationPower.Advice`）照該做的順序：燃料（誰去了，或缺什麼）、修理或打開、沒接線的發電機、繞過電池（把發電機接到電池後面的接線盒，
  充電率調高就夠時也說），最後才是全部做完還差多少。哨站裡的反應爐是玩家的：反應爐主人只管船員的船。
- **一次兩種語言。** 每個詞句是一個 `Worded`（`Crew/Speech/Worded.cs`）：主控台用繁體中文，無線電和「!狀態」用說話的語言（`HouseRow.Said`）。
- **要買什麼**從遊戲內容讀（`HomeCatalog`，由 Home & Harbor 的轉接程式填）：`PowerBook.Cheapest` 從研究已完成的電源裡挑蓋得過缺口的最便宜組合，
  沒有就說要先做哪個研究。沒有設備目錄時只說缺多少、可以先關掉什麼。
- **接了的雜務不會被整理搶走。** 手上有工作板雜務（`Job` 租約）的人，原版「整理物品」的優先度壓在那件雜務之下
  （`HomeLoop.CleanupCap`；到 2.22.10.2 為止只有「送」和「補庫存」有這個上限，2.26.0 起在海上也有）。讓重要設備沒電的空發電機，換燃料的優先度至少 45；
  換燃料的 150 秒只算真的在做的時間，被別的事拖住 30 秒（維生 10 秒）就換人。

近似：缺電的電網先留自己的電，後面的就沒有；原版是兩邊的電壓一起掉（合起來缺的一樣多）；材料一律用基本價，不扣現有的；每個模組的上限當成還能放一個模組的量。
## 打掃和通風口蟲巢（2.23.0）

Home & Harbor：回合在自己的哨站開始、離上次停靠至少過了一個世界步時，髒房間的通風口可能長蟲巢，蟲巢再放出害蟲。`Logistics/Cleaning`
裡的兩個功能分別處理原因和結果：`Cleaning`（`<HomeFixes cleaning>`）和 `Nests`（`<HomeFixes nests>`）。它們只透過 `VentFacts` 認識 DLC，
由它的轉接程式填（`HomeAndHarbor.Infestation.cs`，用反射）；沒有 DLC 時兩個都不做事。

**打掃和燒蟲巢讀什麼、改什麼、經過誰？**

```mermaid
flowchart LR
    HH["Home & Harbor<br/>InfestableVentComponent"] -->|反射| AD["HomeAndHarbor.Infestation.cs"]
    AD --> VF["VentFacts<br/>門檻 0.2／0.5、污漬 1/20、通風口狀態"]
    HULL["原版 Hull<br/>髒度、污漬"] --> CL["Cleaning<br/>該掃的房間，最髒的先"]
    VF --> CL
    VF --> NE["Nests<br/>知道的蟲巢"]
    ST["SupplySource、TakeGate、<br/>StockLedger、Harbor"] -->|"什麼能拿、<br/>什麼要留"| CL
    ST --> NE
    CL -->|HomeTask.Clean| HJ["HomeJobs，restock 類"]
    HJ -->|"哨站的房間先問"| SH["StationHands<br/>有空的居民"]
    NE -->|"NestBurn、NestGuard"| BJ["BoardJobs，job 類"]
    HJ --> CR["AIObjectiveCleanRoom<br/>Hull.CleanSection"]
    SH --> CR
    BJ --> BN["AIObjectiveBurnNest 和<br/>AIObjectiveGuardNest"]
    CL --> HO["家務清單的列"]
    NE --> HO
```

**船員照什麼順序處理蟲巢，什麼時候停？**

```mermaid
flowchart TD
    S["有船員看過那間"] --> A{"警戒、失火、淹水或召回？"}
    A -->|"是，而且不是只有害蟲的戰鬥"| W["等：先不清"]
    A -->|否| T{"有噴火的工具、旁邊沒有會爆炸的？"}
    T -->|沒有| P["無線電說一次，家務清單寫出來"]
    T -->|有| B["一個人去燒：拿工具，焊槍優先"]
    B --> G["一個帶武器的人帶滅火器掩護"]
    G --> C{"20 秒內有人掩護？"}
    C -->|"沒有：工具會起火，或房間有害蟲"| F["放棄，1 分鐘後再試，之後更久"]
    C -->|"有，或用焊槍且沒有害蟲"| L{"火焰路上沒有人和會爆炸的？"}
    L -->|"25 秒都有"| F
    L -->|沒有| H["燒到蟲巢不見"]
    H -->|"8 秒沒變小"| F
    H --> D["工具放回櫃子：清掉了"]
    A -.->|"途中每秒再問"| H
```

- **房間什麼時候該掃**（`Domain/Home/DirtRules.cs`）：髒度＝平均髒度＋污漬數 ÷ 20，和 DLC 自己的門檻比。哨站裡通風口會長巢的房間從一半開始
  （會再髒的，也就是有寵物或這次停靠淹過水的，從四分之一）；家裡其他房間到整個門檻才掃。DLC 從不弄髒停靠的船、也不在船上長巢：
  原版找物品時不算接在一起但種類不同的船。
- **不用掉別人的量**：清潔劑（原版是乙醇）也是燃料和藥材。每一瓶都算，開過的和滿的一樣（發電機換燃料會拿開過的，最空的先），只用超過各方要留的，
  最空的先（船上：整備清單加醫官的份、庫存帳目標、醫療包；哨站：會燒它的機器的備品目標，`<Refuel station>` 關著也算）。每拿一瓶重算一次：
  掃到一半沒有多的就停在那裡。裝著油漆的噴灑器和油漆過的牆不碰。
- **bot 清不了的就留著**：只剩油漆上或夠不到的污漬時，房間變得比那更髒才再去；什麼都沒噴到的一趟不算打掃過。
- **沒有噴灑器**就多一個庫存目標（`StockTargets.Settings.House`）：現有的計畫會去做，做不了的在採購清單上。
- **一小步一小步**：伺服器自己的噴灑器程式什麼都不塗，所以 CWP 呼叫 `Hull.CleanSection`：每 0.5 秒最多 32 格（兩個網路事件），每格分到噴灑器力道的一份。
- **蟲巢是工作板的工作，不是家裡的工作**：害蟲會讓母港循環一直「有狀況」，不燒掉就一直來，所以整場只有害蟲的戰鬥照做
  （`Nests.Fight.cs`：從開始到現在沒有別的敵人，含最後一隻死後全船還在戰鬥中的 35 秒）。優先度 40，高於換燃料和家裡的工作，低於傷患和修理。
  工作板的風險不把害蟲當成會死人的房間（`HazardMap.Facts`）。有人開始燒之後，工作到工具放回櫃子才結束。
- **火焰是原版的**：bot 按住瞄準和開火；通風口每秒少「火焰傷害 × 0.01」、長回 1/60。焊槍燒滿的約 12 秒、不起火；噴火器約 4 秒、會起火，所以焊槍優先。
## 由玩家決定的事（2.23.0）

有三件事會讓玩家付出代價，所以由玩家決定，出廠值都和以前一樣。它們放在設定選單的「你決定」分頁（`SettingTab.Choices`），共用一條純規則
`Domain/Home/PlayerQuestion`：回答只對問的那件事有效，而且會過期；沒回答永遠不算同意。

**同意只認單獨的那個字。** 回答有自己的純文法 `Domain/Home/DecisionGrammar`；要東西的文法會在動詞前後接 bot 的名字和參數，從不讀這些字。
同意是一行剛好只有 `!` 加那個字的聊天（全形半形、大小寫、頭尾空格不論；無線電前綴 `r;` 是頻道）。`!don't buy`、`!不要 買` 算不要；
`!買 鋼 5`、`!Brady buy`、`Brady; buy` 什麼都不做，並回答該怎麼說。同意的人還要本人收過問題、而且過了 3 秒（擋重複或遲到的訊息）。
伺服器主控台不收同意：任何有主控台權限的玩家送的指令，在那裡都以房主的身分執行。這些字只在那一項打開、而且 `<HomeFixes requests>`
會讀聊天時才存在；否則那一行和 2.22.10.2 一樣。

**船員什麼時候會花玩家的錢、替他開刀，什麼會擋下來？**

```mermaid
flowchart TD
    A["有事要決定：<br/>[CWP 採購] 清單或開刀計畫"] --> M{"Purchase mode=ask／<br/>Consent mode=ask、critical？"}
    M -->|"off／lie（出廠值）"| O["和 2.22.10.2 一樣：只建議／<br/>在病床旁就算同意"]
    M -->|是| Q["問一次：說一句，<br/>並私訊完整清單／傷勢"]
    Q -->|"沒回答：5 分／2 分"| X["什麼都不做"]
    Q -->|"!不買、!不開刀"| X
    Q -->|"剛好是 !買、!開刀"| C{"是對的人、3 秒前就問過他本人，<br/>而且清單、價格或術式都沒變？"}
    Q -->|字的前後還有別的| H["什麼都不做，<br/>告訴他怎麼回答"]
    C -->|沒有權限／不是病人| X
    C -->|變了、太舊、沒問過他| Q
    C -->|是| D["用他的錢呼叫 PurchaseItems／<br/>工作交給工作板"]
```

- **代為採購**（`Logistics/Purchase`、`<Purchase>`，關）。在有商店賣「家裡補不到的東西」的地方，每次停靠問一次，取代原本的建議句。
  `Domain/Home/PurchaseRules` 把清單裁到每次停靠的 `cap`，以及最有錢的付款人留下 `keep` 之後付得出的數目，順序是救命、燃料、材料。
  只有 `Compat.Purchase` 會呼叫原版的 `CargoManager.PurchaseItems`；只列商店選單真的賣的（聲望、解鎖、庫存扣掉已訂的、商人還活著）。
  誰能回答用原版自己的判斷 `CampaignMode.AllowedToManageWallets`。付錢的是打 `!買` 的人：先扣自己的錢包，不夠的扣船隊帳戶。
  貨在下一回合開始時產生。**沒有 `auto`：**伺服器上 `GetWallet(null)` 會丟例外，而且一定先扣某位客戶端自己的錢包，
  沒人看著的採購等於沒問就花一位玩家的錢。CWP 從不直接改餘額。
- **開刀同意**（`Medical/Surgery/Surgery.Consent.cs`、`<Consent>`，`lie`）。這一關排在 Neurotrauma 和安全的每一關之後、手術排上工作板之前，
  派工時再問一次。簽章是每一項術式加部位；變少的計畫算同意過，變多就重問。只有病人自己說的算；昏迷的人（生命 0，或 Neurotrauma 的昏迷
  0.1 以上，和它自己的檢查一樣）照以前救，癱瘓但醒著的照樣問。聊天要求關著時收不到回答：醒著的人不開刀，並告訴他。已經動刀的一定縫好。
- **接線幫手**（`Logistics/PowerWiring`、`<HomeFixes wiring>`，關）。我們哨站裡一條線都沒有的裝置變成一件家裡的工作（`HomeTask.Wire`）：
  打 `!接線`，或這一回合裝上 60 秒後自動。不接的理由在 `Domain/Home/WireRules`。一個兩邊面板技能都夠的 bot 帶一條新電線，
  在接線盒旁一次接好兩端，用的是原版改線的呼叫和網路事件，所以中途被叫走什麼都沒改。電網的加總用
  `StationPower.Capacity`，和用電建議是同一個算法（那個電網自己的電源能給多少，對上現在的負載，充電也算）；繼電器後面的不算；靠繼電器、配電器或只靠電池送電的電網當成算不出來，不接。
  `StationAlarm.On` 時停手。
## 整箱搬運和哨站的幫手（2.23.0）

原版的拆解命令、空罐日常和拆解箱都是一趟一件；四十個空氧氣瓶要搬大半個小時。`<StockFixes bulkhaul bulkmin>` 把去處相同的一大批
用箱子搬。

**一批東西怎麼到它的去處？bot 被叫走時怎麼辦？**

```mermaid
stateDiagram-v2
    [*] --> 等人: 找到一批、用箱子划算，東西和箱子先留著
    等人 --> 收齊: 工作板派人，或閒著的居民接手
    收齊 --> 送去: 箱子滿了，或沒有剩的
    送去 --> 收齊: 箱子空了，還有剩
    送去 --> 等機器: 拆解機滿了或在忙超過 20 秒，箱子放在旁邊
    等機器 --> 等人: 又放得下了
    收齊 --> 等人: 警報、命令、更急的事，箱子放在乾燥的房間
    送去 --> 等人: 警報、命令、更急的事，箱子放在乾燥的房間
    送去 --> 還箱子: 全部送到
    還箱子 --> [*]: 箱子回到原來的櫃子或房間
    還箱子 --> 等人: 路上被叫走，箱子先放下，下一個人去拿
    等人 --> 不做了: 10 分鐘沒人、失敗 2 次，或剩下的沒地方放
    不做了 --> [*]: 只做一次，箱裡的放回原來的櫃子、箱子放回原處，改回一件一件搬
    等人 --> [*]: 箱子不見，或出航召回
```

- **新的只有搬運。** 一件東西去哪裡還是 `Empties.PlanFor` 決定（先充、先回收）；`BulkHaul.FromSurvey` 把日常的盤點照去處分組。
  玩家的拆解箱和玩家標記要拆的（`Item.DeconstructItems`）也算一批。要回收的放到合成機旁邊的空罐箱，之後的批次就近拿：
  放進合成機的輸入格會擋住別的配方。
- **划不划算**是 `Domain/Home/BulkRules.cs` 的算術：至少 `bulkmin` 件、有放得下的箱子、比一件一件搬少秒數。第二個 bot 要能讓結束提早 60 秒
  才加入；拆解機慢的時候就不會有第二個。
- **放得下多少看內容。** 箱子是手提物品，氧氣瓶在手提物品裡一格只能疊 1 個：金屬箱一趟 20 個，不是 160 個。原版拆解機的輸入放得下 24 個
  （3 格各 8 個），放好就自己拆，不用有人在。
- **一批的安全拆解（S7）。** 輸入格裡每一件都必須是這一批放進去的，放進去前再各判斷一次（自己用完的、不是玩家的、這台拆得出東西），
  沒有別人在用機器，也不是在替別人跑。不合的放在機器旁邊。箱子本身從不放進去：原版會把裡面的東西倒進輸出格、把箱子毀掉。
- **留住。** 東西和箱子都在 `BulkHaul.Claims`，問它的有 `FloorSweep.Kept`（所以原版的收拾——它會清空每個放著的、有 `allowcleanup`
  標籤的箱子——和拆解命令都不碰）、`Fabrication.ClaimedItems` 和 `Usable`、`Storage.Movable`、
  帶回原處（`Ownership.Lying`、`Valid`）、`CarryLedger.KeptBy`（自己手上的箱子）、彈藥庫存、哨站補貨、換好裝備，家裡其他會拿東西的都經
  `TakeGate.Hauled`。不擋的：玩家的要求和命令，以及急需（人或機器的氧氣、藥、打鬥時的武器），那一件就不算在這一批裡。出航召回時，
  碰到哨站的搬運結束、全部放開。彈藥庫存會留一個空貨箱不拿去拆。
- **換人不用重來。** 它是工作板的工作（`ErrandSource.BulkHaul`）；目標物件只記自己的走路，下一個 bot 用同一個箱子接著做。
  還箱子的路上也一樣：先放下的箱子會有人去拿、放回原處（`BulkHaul.CrateBack`）。不做了的一批（`BulkHaul.Return.cs`）再跑一趟還東西和
  箱子，不管成不成就結束。警報期間不算「沒人接手」。
- **打不打得開。** `CanInteractWith` 不看櫃子要的識別證，所以挑東西時（至少有一個 bot 全部拿得到）、工作板或居民要接手時、
  拿每一件之前，都問 `Item.HasAccess`。
- **裝滿的貨箱就是一趟（2.26.2）。** 哨站的貨箱裝的正是要搬的空罐，沒有空箱就一趟都開始不了。`AdoptCrates`：一個放著的貨箱裡至少有 `bulkmin` 件去處相同的，
  就整箱端走；箱裡別的東西跟著回來。送去充的算同一處所有會充的架子，不只第一個架子的 3 格。
- **哨站的幫手**（`Logistics/HomeLoop/StationHands.cs`，`<HomeFixes stationhands>`，2.26.2）：哨站的工作是一件工作、兩群人手。工作的 `HandPart` 寫明居民怎麼做，
  用的是船員的同一個目標；`BoardJobs.Publish` 和 `HomeJobs.Step` 先問 `StationHands.Takes`，居民在做時就不在板上（家務在工作來源上擋著）。誰去由那件工作自己的估算決定。
  優先度由 `StationHands.Rank` 決定（`PriorityRules` 的 postfix）：比他工作站的命令高 2（沒有工作站時 3.5，高於閒晃和收拾），他自己有任何事時是 0（`OwnWork`）。
  工作站的命令不會被拿走：Home & Harbor 靠它計算產出。`MayTouch` 讓他們不碰船和玩家的東西、藥品、武器和彈藥。做哪些工作、找誰、什麼會讓他們停：
  [2.23-STATION](design/2.23-STATION.zh-TW.md)。

## 哨站遇襲（2.23.0）

`Combat/StationDefence` 每秒走一次狀態機（`StationDefenceMachine`：平時、警戒、守站、清理），也是 `StationAlarm`（Crew）唯一的寫入者；
家裡的雜事各自問它：`HomeJobs`、`BoardJobs.Suspended`、哨站保養的閘門和原版的收拾。`Cond.Peace` 不問：拿武器和做藥照做。它最多讓戰鬥員先等一下、只一次
（`PriorityRules`）、把崗位當成閒置房間（`TaskSpawner.ApplyIdle`）、發布撤回船上的工作；自己不排班。`HomeResponse`（Domain）是寫下來的
應變順序，不變式 I13 只檢查。盤點、居民自己的行為和限制在設計文件：[2.23-STATION](design/2.23-STATION.zh-TW.md)。

## 邊打邊修（2.25.2）

12-18 敵船第一次攻擊打了 K-01 366 發，我方只還了 70 發。固定比例（`<Gunnery repairshare crisisshare>`）把射得最快的那座砲撤空了，
工作板把砲手叫去看「撞擊聲」（就是被打中的聲音），船況從戰鬥變成進水時砲位的份量歸零，危急時也沒有人送彈。
`<CombatFixes fightback>` 在挨打時取代固定比例；關掉，或最後一發、一咬、新破洞過了 20 秒後，一切照舊。
一個人補一個洞，所以沒有洞可補的砲手不會因為漏水被叫離砲塔。

**船挨打時，誰決定什麼？**

```mermaid
flowchart LR
    AT["DamageControl.Attack<br/>每秒打壞和補好多少、還能進多少水"] --> BA
    EV["EnemyVessel、怪物、TurretFirst<br/>誰在打、哪些砲打得到"] --> BA
    BA["Gunnery.Balance<br/>每 2 秒讀一次"] --> FR["Domain/Ship/FightRepair<br/>每種分法往前推 240 秒"]
    FR --> BA
    BA -->|"幾座砲、撤不撤人"| PL["Gunnery.Plan<br/>派誰坐哪裡"]
    BA -->|"留在砲位"| RO["Roster.WhyNot<br/>（KeptAtPost）"]
    BA -->|"挨打中"| SG["SealGuard.UnderFire<br/>先補哪些洞"]
    BA --> AM["TurretAmmo、PowerFeed.Guns<br/>彈藥和電"]
    BA -->|"船會先撐不住"| WO["Gunnery.WayOut<br/>告訴大家；HelmWatch.OpenRange"]
```

**什麼時候把人從砲位叫走，什麼時候不叫？**

```mermaid
flowchart TD
    A["挨打：每種分法都往前推算"] --> B{"少幾座砲，<br/>船的下場會比較好？"}
    B -->|"會，而且持續 4 到 20 秒"| C["撤下砲手，先補洞"]
    B -->|不會| D{"有會在打停對方以前<br/>弄沉船的洞沒人補？"}
    D -->|"有：只留最後一座砲"| E["人先給那個洞"]
    D -->|沒有| F["選每一秒戰鬥<br/>換到最多秒船的分法"]
    F --> G{"有 3 人以上，而且<br/>有砲打得到對方？"}
    G -->|是| H["至少一座砲有人、有彈"]
    G -->|否| I["照比較好的分法"]
```

- **照規則不會出現「船在淹水還在打砲」：** 先比船的下場（浮著、過重一陣子、沉沒），再比別的，所以多留人在砲位的分法，只有在沒有任何
  少留人的分法能讓船下場更好時才會被選。`inspect.ps1 fight` 會在兩萬種混合情況（包括淹水和過重的船）裡找反例。規則不知道的是它被告知錯的事：
  還沒人發現的破洞，以及 A-25.20 到 A-25.22 的估計值。
- **一區一區往前算**，和損管的倒數看的一樣：淹滿的區不再進水，但破洞還在；泵只抽自己那一區；船過重以後，重量的餘裕是負的。
  「沒有」「不知道」「滿了」在告訴規則的資料裡是三件事（`FightRepairFacts`）：第一版把三個都當成 0，把淹水的船說成浮著。
- **砲的效果是量出來的。** 打不停對方的砲份量越來越小；那時會告訴你往哪裡撤，而不是再加砲。已經過重的船，只算砲真的打出來的
  效果。沒電或沒彈藥的砲不算砲，也不會把人留在那裡。
- **別的事可能先弄沉船：** 快熔毀的反應爐、一分鐘內會用完的電、空氣或沒開的泵，分人以前先扣掉那雙手。
- **很少換位子：** `FightSeats` 要預估連續夠久都這樣算，才撤人或加人。`inspect.ps1 fight` 的閉環在不規則的齊射下數換了幾次，
  也比較沉了幾艘船和以前固定比例沉了幾艘。
- **規則不分敵我。** 進去的是人手、打得到的砲、速率和存量，出來的是分法；以後可以用一個選項拿它給別的船的船員用。
- **玩家**算人手、可以被請求，從不被指派：坐在砲位的玩家算一座有人的砲，在焊的玩家算一雙手；玩家設的航向從不更動，
  只有沒人開船時自動駕駛的待命點會往外移。
- **原版的指揮官**（`ShipCommandManager`，敵船用的）按種類給武器、破洞、反應爐、維修一個重要度，不看船還撐多久，而且下的是和玩家
  同級的命令；CWP 只用它對「開砲位置」的評分，當成給駕駛的建議（`FiringSpot`，R270）。

## 好幾位玩家（2.25.1）

誰是玩家、誰跟誰一組，只有一個地方說；所有要問玩家、保護玩家、通知玩家的都經過它。一個人玩時一組就是一個人、也沒有別人可問，所以這一節多半不會動作。

**玩家倒在家裡：誰來搬？什麼時候留在原地？**

```mermaid
flowchart TD
    D["玩家倒在家裡"] --> A{"心跳或呼吸停止、大出血，<br/>或胸腔的針快失效？"}
    A -->|是| F["先就地急救"] --> A
    A -->|否| B{"有能用的床、路上乾燥沒有火和敵人，<br/>剩下的時間、傷勢預測和回合鐘都夠<br/>走過去、搬到床邊再開刀？"}
    B -->|否| P["就地治療、就地開刀"]
    B -->|是| H{"有玩家抓著他或正在治療？"}
    H -->|是| W["等"] --> H
    H -->|否| C["一個人搬：醫官，不然擔架手"]
    C -->|10 秒沒有人| Q["點名最近、有空的玩家幫忙"]
    C -->|20 秒沒有人| P
    C --> T["在病床旁治療、開刀"]
    C -->|途中醒來| L["放手"]
    C -->|剩下的時間不夠了| P
```

- **作者的決定（2026-12-23）：bot 把倒下的玩家搬到病床**（`<Surgery carryplayers>`，「你決定」分頁，出廠值開）。取代 2.21.2 的「倒下的玩家不搬動」。
  走的是搬倒下 bot 的同一條路（`Surgery.Needs.Evaluate`），只屬於玩家的部分在 `Surgery.CarryPlayers.cs`。關：照舊不搬，改請附近的玩家幫忙。
  搬的人，和正要去前哨站、沉船或水裡接他的人（2.25.2，`Triage.Worker`），都算「正在救他」，所以 `<CareFixes holdround>` 不會讓原版 120 秒的回合鐘在路上結束回合；一到床邊，開刀那一關馬上重新看。
- **搬動不能害死就地處理救得回來的人**（2.25.2；玩家、bot、乘客、居民同一條規則：`Surgery.TimeForBed.cs`）。Neurotrauma 最快致命的傷不扣生命值，傷勢預測會說他「穩定」。`Triage.Line`（`Domain/Medical/LifeLine`）
  改用 Neurotrauma 自己的速率往前算（Ref R135），算到船員救不回來的那一點：低血氧 70、腦損傷 100，或心跳、呼吸有三成機會已經停了。
  搬的人走過去（還沒選到人時算 10 秒）、搬到床邊、床邊 10 秒，再加上開刀 65 秒（現在就能就地開的話）或治療 20 秒，全部要來得及（`NoTimeForBed`）；
  每秒重看一次，搬的路上也看（`Worsened`）。床本身就能治的不算：床的通氣，和有鎮靜的人的休克。只能在床邊開的刀（昏得不夠深、`inplace="never"`）沒有時間上限。來不及的馬上就地治療、就地開刀。秒數是「沒有人幫他」的模型算出來的，沒有實測（A-25.40、A-25.41）：

  | 致命的傷 | 多快（Neurotrauma） | 還剩幾秒 | 在哪裡處理 |
  | --- | --- | --- | --- |
  | 主動脈或頸動脈破裂 | 每秒失血 2、內出血 4 | 28 | 一定就地開刀 |
  | 四肢動脈，沒有止血帶 | 每秒失血 1.5 | 58；兩條 32 | 就地上止血帶或開刀；止血帶綁好就搬 |
  | 內出血 | 每秒失血 0.025 × 強度 | 12：超過 300；20：173；30：114；40：86；70：51；100：37 | 約 30 以下搬（路程 29 秒內）；40 以上就地開刀 |
  | 外出血 | 每秒失血 強度 ÷ 60 | 30：224；60：90；100：54 | 先就地止血再搬 |
  | 心包填塞 | 每秒 +0.5，血壓少掉強度的一半 | 30：188；50：147；80：104 | 路程 103、62、19 秒內就搬；針扎好就不急 |
  | 張力性氣胸 | 每秒 +0.5，氧氣少掉強度的一半 | 單獨不會；60 加失血 40：112 | 搬（針快失效先補針）；有失血時路程 27 秒內 |
  | 呼吸停止、鴉片過量超過 60 | 每秒氧氣 -15，之後低血氧 +6 | 16 | 有人帶著甦醒球就先用（8 秒），再搬到拖行 20 秒內會通氣的床，低血氧多高都有效；不然就地用甦醒球、CPR、納洛酮 |
  | 心跳停止 | 沒有氧氣、血壓 0 | 不到 5 | 一定就地 CPR |
  | 心室顫動 | 停止的機會隨強度四次方上升 | 20：不會；30：68；40：29；60：8 | 30 以下搬（路程 28 秒內）；40 以上就地電擊 |
  | 中風 | 每秒腦損傷 0.1 × 強度，慢慢退 | 10 以下：不會；12：130；15：85；20：57 | 12 以下搬；15 以上就地開刀 |
  | 敗血症 | 每秒腦損傷 0.004 × 強度 | 50：不會；100：超過 300 | 搬；用抗生素，不開刀 |
  | 創傷性休克 | 30 以上每 2 秒 20 % 停止呼吸，40 以上心跳 10 % | 25：不會；35：4；45：3 | 超過 30 先就地鎮靜；鎮靜後搬到 20 秒內的床，那裡休克退得快四倍 |
  | 昏迷超過 40 | 每 2 秒 3 % 停止呼吸 | 45：24 | 就地處理 |
  | 失血（已經不流血） | 血壓和帶氧量跟著血量降 | 30：不會；40：162；50：100；60：58；70：14 | 50 以下搬；60 時路程 18 秒內；不然就地輸血 |
  | 酸中毒 | 讓心跳變快 | 60：254 | 搬 |

  只屬於玩家的：回合鐘、他的同意、請別的玩家搬，以及 20 秒沒有人來搬就就地開刀。bot 和乘客在時間還夠時會一直等人來搬。
  戰鬥中哪裡都不開刀，所以只算路程和治療；沒有醫官能開刀時也一樣。
- **`Players`（`Crew/Identity`）**：`Is`（是玩家的角色）、`Present`（人還連著線）、`Able`（站著、有手、60 秒內有操作）、`Helpless`（倒下，或人離線了：
  原版讓那個身體一直暈著）。離線的身體在 `WorldState.IsAble` 是 false；它在船外或在會要命的房間時，照倒下的船員救回安全的地方。
- **`Party`（`Crew/Identity`）**：20 公尺內（已經在一起的放寬到 30 公尺）算一組。船外支援一組只發一份工作（`Boarding.WaterParty.cs`），
  船況通報一組只說一次、寫上名字（`SubAlert.Groups.cs`）。
- **倒在沉船或遺跡、旁邊沒有敵人**：2.25.1 以前沒有人去接。原版急救只在自己和停靠的船上做，`OutsideRescue` 只管開放水域，船外支援要有敵人才派。
  現在派一個 bot 去，不需要槍（`Boarding.Water.Fetch`）。友善前哨站裡面不用游過去：2.25.2 起從那裡抬回來（`Teamwork.Ashore.cs`，見下一節）。
- **玩家在病人旁邊**：`PlayerWatch.HandsOn`（抓著、拖著、開著傷勢視窗）和 `Treating`（3 秒內用過東西，視窗開著時 15 秒，或在做 CPR）。能等的病人在他治療時歸他，
  危急或倒下的一起救。他做的 CPR 算數：心跳停止時的開刀、看護紀錄、醫官自己去拿藥都看得到（`Resuscitation.PlayerCpr.cs`）。
- **玩家開到一半的刀**（`Surgery.LeftOpen.cs`）：60 秒沒有碰（人在 10 秒路程外時 30 秒，沒有人能繼續時 15 秒）先問他，再過 15 秒把「只縫合」的工作放上工作板；
  第一針之前他又去碰病人或用了東西，就還給他。開自己的刀也一樣：他用在自己身上的東西就是他的工作。
  2.26.0：不急的刀開到一半回合就結束時，存檔前先把打開的部位縫好（`RoundClose.Run`、`Surgery.RoundEnding`）；回合前 10 秒就發現身上開著的 bot，馬上派人縫。
- **駕駛的人**：停靠時，哨站裡我方船員的命在離港前不受召回限制（`HomeScope.StationGate`），並告訴駕駛誰倒下、誰還在外面（`Departure.Pilot.cs`）；
  航行中他把船開走時也會說（`HelmWatch.PlayersOut.cs`）。

## bot 是玩家的隊友（2.25.2）

作者的原則：船上每個人都是同一隊，艦長和玩家也是。船員請玩家幫忙，從不指派；不搶玩家的傷患、崗位和工具；只問一次，不回答也算回答。
`Teamwork/Partners` 決定什麼值得說，知識都是各功能自己的。

**哪個模組知道什麼？一句話怎麼到一位玩家耳裡？**

```mermaid
flowchart LR
    G["Gunnery：敵蹤、追蹤、最危險的敵人<br/>FieldsOfFire：射程、射界、岩壁、彈藥"] --> P
    M["MedicalKnowledge、Resuscitation、Surgery.Next<br/>傷患下一樣要什麼"] --> P
    W["PlayerWatch：每位玩家在做什麼"] --> P
    B["WorkBoard.Voice：沒人能去的工作"] -->|"PlayerFor（App/Wiring）"| P
    P["Teamwork/Partners"] -->|"他缺的東西：一份幫忙工作"| H["工作板上的 Teamwork.Help"]
    P --> T["Speech.Tell"]
    A["TurretAmmo、HelmWatch"] --> T
    T -->|"等級、靜音、他自己的間隔"| C["Compat.Voice：只給他的用戶端，<br/>用他的語言、那個 bot 的名字"]
```

**觀測手什麼時候對砲位上的玩家說話？什麼時候不說？**

```mermaid
flowchart TD
    S["戰鬥崗位中，玩家坐在砲位滿 2 秒"] --> B{"有這座砲現在和 3 秒後都打得到、<br/>4.5 秒內有人看到的目標？"}
    B -->|沒有| L{"最危險的敵人在它轉不過去的方向，<br/>而別座砲打得到？"}
    L -->|是| O["說哪座在打，或哪座沒人<br/>（每分鐘一次）"]
    L -->|否| X["不說話"]
    B -->|有| V{"砲口已經對著它，<br/>或 45 秒內同一邊的同類？"}
    V -->|是| X
    V -->|否| N{"第一個？上一個死了或打不到滿 4 秒？<br/>或這個 5 秒內到船邊？"}
    N -->|否| X
    N -->|是| D{"離上一句滿 15 秒，有他聽得到的人？"}
    D -->|否| R["下一秒再看"] --> B
    D -->|是| Y["從那座砲算的方向、距離和名字"]
```

- **說話不是一份工作。** 沒有 bot 為了當觀測手離開手上的事：船員的敵蹤本來就是大家知道的。真的要有人走一趟的（玩家缺的藥、一箱彈藥）
  和其他差事一樣由工作板派。
- **`Speech.Tell`**（`Speech.Private.cs`）：只給一位玩家的話。戰鬥中只有 `Word.Life` 和 `Word.Gun` 能說，其他只在平時；戰鬥中或砲位上至少隔
  `<Partners gap>`（15 秒），平時 8 秒；人命的話不等間隔。只有他聽得到，所以危急時的台詞上限和無線電的間隔都不算它（那是給全船台詞的）。被擋下就在還是事實時再問。單人遊戲直接說。回合行 `搭檔：…` 記數。
- **先求對，再求有用。** `FieldsOfFire.Hits` 就是判斷掩護的那個測試（狀況、彈藥、電力、種類、射程、射界），岩壁一定查；`Gunnery.Aimable` 問現在和
  3 秒後。「你那座轉不過去」只來自原版自己的射界測試。
- **傷患旁的副手**（`Partners.Medic.cs`）：和醫官同一個查詢，救命的先；玩家在開刀時看同一個步驟機的下一步（`Surgery.PlayerStep`）。他有最好的那幾種之一：
  不說話。沒有：`Teamwork.BringToPlayer` 發一份幫忙工作，救命的算 Life 和病人的代價，但沒有時鐘（不會變死信：玩家就在他身邊）。
- **開船的人**（`Partners.AskPilot`）：4 秒沒有砲打得到最危險的敵人，而且它還沒到船邊。`FieldsOfFire.MoveToBear` 算最短要移多少，才會在射界內側 15 度、射程內
  （船不會轉向）；60 公尺以內才開口。挨打又還不了手時照舊由 `Gunnery.WayOut` 說。`HelmWatch.PlayersOut` 現在說每個人離船多遠，水裡的 bot 也算。
- **有空的玩家**（`PlayerWatch`：沒在做船員需要他做的事）：請他坐 bot 去不了的砲；工作板那句「沒人走得開」改成指名問他。`!沒空`（`DecisionAbout.Help`）：
  十分鐘不打擾。
- **護衛分開**（`AIObjectiveEscort.Split.cs`）：兩個以上護衛中的一個改跟落單的玩家，會合再回來。命令還是第一位玩家的。
- **倒在友善據點**（`Teamwork.Ashore.cs`，`<Teamwork ashore>`）：一份抬人工作，岸上或船上的人都能接，送到醫務室。不碰據點的任何東西；15 公尺內有敵人或船沒停靠著就不派。
- **關掉**：每個開關單獨回到 2.25.1 的行為。開船那句話裡的距離沒有開關。

## 下層呼叫上層

下層有時需要某個功能的資訊。這時下層會宣告一個有安全預設值的委派，由 `App/Wiring.cs` 接上。主要的是這些（全部在 `Wiring.cs`）：

| 宣告在 | 接到 | 原因 |
| --- | --- | --- |
| `LogConsole.F3`（null：這裡沒有 F3） | `QuietConsole.Command`（用戶端；`QuietConsole.Start`） | `cwp_log f3` 說的是這台電腦的主控台視窗（2.27.0） |
| `Config.Loaded` | `TaskSpawner.PlanAgain` | 設定更新後重新安排 bot 的工作 |
| `WorldState.Refreshed` | 先 `DamageControl.Refresh`，再 `SealGuard.Refresh`、`FireFighting.Refresh`，最後 `Dispatch.Refresh` | 都要依最新狀況計算，而且順序固定（補洞安全要損管的時鐘，損管調度的「封破洞」只派給補洞安全分到房間的人，滅火班看的是上一秒的損管指派） |
| `WorldState.StaysHostile` | `Husks.StaysHostile` | 昏迷的畫皮還會爬起來 |
| `Awareness.CareThreshold` | `Patients.CareThreshold` | 生命低於多少需要治療 |
| `Awareness.CaredPatient` | `Patients.KindOf`、`Passengers.Reported` | 哪些乘客、居民算船員知道的病人（2.20.7） |
| `HomeScope.CwpStationJob` | `Ownership`、`Refuel`、`Upkeep`、`Empties` 的 `OnTrip`／`OnStationJob` | CWP 自己進哨站的差事也算在 `stationhands` 裡 |
| `Speech.Replaced` | `Kills.Replaces` | 用我們的擊殺台詞取代原版的 |
| `WorldState.Refreshed`（損管調度之後） | `ShipPicture.Tick` | 全船帳本，用這一秒的時鐘，排在工作板前面（2.22.0） |
| `WorldState.Refreshed`（最後） | `WorkBoard.Compute` | 工作板在最新狀況上計算，排在損管調度後面（2.21.0） |
| `Board` 的委派（每種工作的 `KindSpec`、`BoardConsole.Check`、`BoardConsole.CheckSteps`（2.26.0）、`Minds.Boss`、`Journal.Describe`） | `App/BoardKinds.cs` | 工作板從不直接叫功能：每種工作的規格（需求、成本、在場、拿到／暫停／結束）、回合中檢查、給心智看的 BOSS、紀錄裡 CWP 行程的名稱（legacy 回合 2.22.9 刪了） |
| `BoardConsole.TeamReport`、`BoardConsole.BattleReport`、`BoardConsole.RetrievalSource`（2.28） | `App/BoardKinds.cs` | 探索隊按船員當下陪同的領隊分組。砲位各自回報現況，只有明確輸入 `battle start` 或 `battle stop` 才會改變臨時命令。急救分工依工作來源辨識出艙救援。 |
| `Facts.RegisterAssignments`（2.28） | 選用模組的整合程式 | 外部模組可保留船員或拒接新工作。保留時也會解除既有的工作板派工。由主機查詢，重建模組清單時清除查詢入口。 |
| `Roster.KeptAtPost`（預設：不留任何人） | `App/RosterClaims.cs`：先 `ShipWatch.Stays`，再 `Gunnery.KeptAtPost` | 值班的人不會被哪些事叫走（2.27.0）；挨打時，砲打得到對方的砲手不會被叫去做船上別的事（2.25.2） |
| `Roster` 的認領（`RosterClaims.Connect`） | `App/RosterClaims.cs` | 各功能的認領（滅火隊、損管任務、陪同、反射）給名冊的空閒判斷用 |
| `HomeScope.Tethered` | `Roster.TetherReason` | 被栓住的 bot（值班的人）不接一般的哨站工作 |
| `HomeScope.WatchHeld`、`TakeGate.PlayerMovedWithin`／`MovedBy`／`InDeconBin`／`Hauled`（`PlayerMade`／`MadeFor` 由 `Fabrication` 設） | `ShipWatch.Watcher`、`Ownership.PlayerTouchedWithin`／`PlayerToucher`、`DeconBins.Holds`、`BulkHaul.Claims`（2.23.0） | 哨站閘門算進值班的人；拿東西把關的事實由各功能提供（2.22.1） |
| `DockGate.FloorOf`/`StaysPut`/`Crossed`、`TakeGate.StaySince`（2.27.0） | `Harbor.FloorOf`、`.StaysPut`、`.Crossed`、`.StaySince` | 船和自家哨站之間過橋的東西只有一道門（在 `Crew`）；一邊至少留幾個、什麼永遠不過橋、什麼這次停靠過過橋，是兩邊平衡知道的事 |
| `Phases.Set` × 8 | 每秒的連鎖分成第 0–7 段（`ItemScan.Swap` … `Outcomes.Slice`） | `<RuntimeFixes slicer>` 開著時，畫格驅動（think 掛鉤）每格畫面跑一段；`WorldState.Refreshed` 留作 slicer=false 的舊路（2.22.4） |
| `ShipMode.Signals` | `ShipSignalSource.Read` | 全船狀態（L0）讀事故、交戰、進水和召回，不直接叫功能（2.22.4） |
| `Speech.ShipCrisis`、`HomeScope.SubNeedsHands` | `ShipMode.Live` 時接 `ShipMode.Crisis`、`ShipMode.NeedsHands` | 無線電的危急和哨站人手照全船狀態；`shipmode` 關時照舊旗標（2.22.4） |
| `IncidentBook.Sources` | `EnemyVessel.Feed`、`Breach.Feed`、`Fire.Feed` | 事故簿（L1）從 App 拿每種事故的訊號（2.22.2；破洞和火災 2.22.4） |
| `HazardMap.HostileOutside`（`App/RiskSources.cs`） | `Boarding.Water.Danger` | 船外的風險項算開放水域這一秒快取的敵人，每次估算每個只算一次（2.22.5） |
| `RecoveryBook.Builders`／`Probe`／`Quiet`／`SayDone` | 每種事故的 `Recovery.Build`、`Recovery.Probe`、`ShipSignalSource.RecoveryQuiet`、`Recovery.SayDone` | 收尾清單（工作板層）拿到項目、檢查、安靜條件和合併的完成句，不直接叫功能（2.22.5） |
| `BoardJobs.Sources`（2.22.5 新增） | `Recovery.PublishJobs`、`Investigation.Publish` | 重開門和查看線索是工作板的工作（2.22.5） |
| `BoardJobs.Sources`（2.22.7 新增，`App/BoardKinds.Logistics.cs`） | 第二波的發布者（收納、掃地、整理、空罐、保養、物歸原主、清製造機、借東西、換燃料、充電、滅火器、砲彈、彈藥庫存、配槍、軍需、戰備、解藥）、`StockLedger.Publish`、`WreckSalvage.Publish` | 每個來源一個 try 和一個效能槽；工作板不寫功能的名字（2.22.7） |
| `Executor.Trips.Forget`、`Executor.Trips.DamageActive` | `TaskSpawner.Forget`、`() => DamageControl.Active` | 行程表搬進 Board（2.22.7 C0）後，仍要告訴排程器行程沒了、問損管有沒有在跑 |
| `BoardJobs.LegacyClaim` | `RosterSweep.Claim`（bot 是工作持有人時保持；逾時取消執行） | `jobswave2` 關掉時，物歸原主、保養、空罐、清製造機的舊路徑照 2.22.6 再認領差事（2.22.7 審查） |
| `BoardJobs.JobBudget`（2.22.9） | `Escort.SortieBudget` | 船員出艙增援的人手算進工作板求解的留船預算（A-9.3） |
| `SectionReader.Say`、`SectionReader.Language`（2.22.9） | `Lines.Get`、`Lines.Language` | 退役設定的說明用主機的語言 |
| `Languages.OtherReaders`、`Languages.OfClient`、`Compat.LanguageTold`（2.24.0） | `PlayerLanguages.Others`、`.Of`、`.FromClient` | 有沒有人讀別的語言、誰讀哪一種、客戶端說它選了什麼 |
| `HullChart.DoorSide` | `Doorways.OpenableFrom` | 按鈕只在一邊的關著的門在海圖上是單向的（2.22.8，doorboard；D-8.41） |
| `WorkBoard.QuietPosts` | `BoardKinds.StockQuietPosts`（`StockLedger.AnnounceLetters`） | 帳本只能宣布的列變成 `cwp_board why` 找得到的安靜死信（2.22.8 審查延後項；D-8.41） |
| `BoardJobs.Sources`（2.22.8 新增） | `Teamwork.HelpJobs`（含 `Escort.PublishSorties`）、`PowerFeed.Batteries` | 協作工作和電池充電是工作板的工作（2.22.8） |
| `WorkBoard.PlayerFor`（2.25.2；預設：沒有人） | `Partners.AskedByBoard` | 工作板的「沒人走得開」指名問有空的玩家 |
| `BoardJobs.Suspended`（2.23.0） | `StationDefence.Suspends` | 哨站遇襲或清理時，工作板上的雜事停；電力、門、彈藥和救治照做 |
| `BoardJobs.Sources`（2.23.0 新增） | `StationDefence.Publish` | 守不住哨站時，走回船上和把倒下的人拖回去 |
| `Perf.Compiled`（2.26.0；預設：沒有先編譯） | `WarmUp.Progress`，由外掛物件接上 | 效能表和 `warm=` 說明 CWP 有多少在回合前編譯好 |

只有在共用的部分不適合往下層移時，才新增這種接線。通常「事實」放在 `Crew`，「決定」留在做決定的功能裡。
`ShipFacts` 就是這樣從 `DamageControl` 拆出來的，`MedicDuty` 則是從 `WorldState` 拆出來的。

## 檔案

- **檔名**：`Type.cs` 是類別的主檔，`Type.Part.cs` 是其中一部分，同一個類別的檔案都放在同一個資料夾。類別拆成好幾個檔案時，
  設定通常放在 `Type.Settings.cs`。相關的小型別可以共用一個檔案，檔名用其中一個型別的名稱。
- **長度**：最多 400 行。超過時，依各部分的工作拆開。真的需要例外，就把檔案和原因寫進 `tools/structure.txt`。
- **說明**：每個類別都要有 `/// <summary>` 說明用途；拆開的類別，每個部分也要各有一段。模組索引就是從這些說明產生的。
- **靜態欄位**：靜態初始值不要讀取另一個檔案裡的欄位。LuaCs 不保證檔案的順序，另一個欄位可能還沒有設定好。

## 要改什麼，去哪裡找

| 想改的內容 | 位置 |
| --- | --- |
| bot 接下來做什麼、每項工作有多重要 | `Work/Scheduling`、`Work/Priorities` |
| bot 攜帶和穿戴的東西 | `Work/Loadout`、`Logistics/Equipment`、`Logistics/Outfit` |
| bot 選哪把武器 | `Combat/Armory`；身上留幾把槍、多少彈藥、誰還能再拿一把：`Domain/Gear/GunRules.cs` 和 `Combat/Armory/Armory.Carried.cs`；辨識武器、哪種彈藥合用：`Foundation/Items/Weapons.cs`、`WeaponReader.FeedOf` |
| 隊友跟敵人纏鬥時的開火紀律（`<CombatFixes>`；2.21.3 的跟隨、呼叫和包抄在 2.22.2 拿掉了） | `Combat/CloseCombat/CloseCombat.StandAside.cs`（退開的鎖定；除了 Casualty 之外唯一改 Mode 的地方：lint R15）、`.Rules.cs`（規則表）、`.Gate.cs`、`.GateCache.cs`；角色：`Combat/Roles/CombatRoles*.cs` |
| 成本模型、風險上限、分層求解（2.22.2） | `Domain/Scheduling/Value.cs`、`Risk.cs`、`Weights.cs`、`ClearingHouse.Layers.cs`；每一格：`Board/Runtime/WorkBoard.Cells.cs`；why：`Board/Journal/BoardConsole.Why.cs` |
| 路徑、風險項、死信（2.22.2） | `Board/Chart/PathCache*.cs`、`HullChart.cs`；`Board/Risk/HazardMap*.cs`；`Board/Runtime/WorkBoard.DeadLetters.cs` |
| 敵船事故、登艦、拖出、拾回（2.22.2） | `Domain/Machines/Incident*.cs`、`Board/Incidents/IncidentBook.cs`、`App/Incidents/EnemyVessel*.cs`；`Combat/Boarding`；`Combat/Turrets/TurretFirst.cs`；`Logistics/Salvage` |
| 玩家的模組（2.22.2；2.27.0 起一個模組） | `Integrations/`（`Integrations.cs`、`Integrations.Cover.cs`，有程式的模組各一個資料夾）；快照和表：`Foundation/Compatibility/Facts/Mods.cs`、`Domain/Mods/ModTable.cs`；`cwp_mods`、`cwp_compat` |
| 戰備換裝和換回（2.21.3，`<GearFixes>`） | `Logistics/CombatGear`（`.Plan.cs` 觸發和規劃、`.Trip.cs`、`.Restore.cs`；`.Ports.cs` 對其他模組的呼叫）；接敵時鐘：`Domain/Gear/ContactClock.cs`；敵船：`Combat/Turrets/Gunnery.Craft.cs`；換衣服本身：`Logistics/Outfit/Outfit.Swap.cs`（lint R16） |
| 護甲在戰鬥中的評分（2.21.3，`<GearFixes rating firstpick>`） | `Logistics/Outfit/Outfit.Threats.cs`、`.Durability.cs`、`.Rating.cs`（同一張防護表）；敵人組合：`Domain/Gear/ThreatMix.cs` |
| 誰去砲塔、戰鬥崗位、BOSS 戰 | `Combat/Turrets`；誰坐哪座：`Gunnery.Planner.cs`（座位指派，純規則）、`Gunnery.Lead.cs`（領頭的敵人、「打得到」）、`Gunnery.Seat.cs`（值班的座位）、`Gunnery.Sector.cs`（照敵蹤轉向、第二砲手）、`Gunnery.Plan.cs`（戰鬥崗位）、`Gunnery.Fight.cs`（`Move`） |
| 砲塔掩護得到船外哪裡（射界、武器種類），決定船外有敵人時要不要把人留在船上 | `Combat/Turrets/FieldsOfFire*.cs` |
| 誰治療誰、先後順序 | `Medical/FirstAid`、`Medical/Triage` |
| 誰是病人、誰危急（船員、玩家、乘客、居民、任務要救的人） | `Medical/FirstAid/Patients.Kinds.cs`、`Patients.Urgency.cs`、`Patients.Mission.cs` |
| CPR、救命品先用、說明為什麼沒人救、救人任務的提醒、搶救中的醫官不去砲塔 | `Medical/FirstAid/Resuscitation*.cs`；預測裡的心跳停止：`Medical/Triage/Triage.Arrest.cs`；乘客開刀：`Medical/Surgery/Surgery.Outsiders.cs` |
| 誰病得重（不管生命多少，Neurotrauma 的生命徵象）、誰要停工 | `Medical/Triage/Triage.Neurotrauma.cs`（判斷）、`Medical/Casualty` |
| 醫官的健康掃描器和電池 | `Medical/Supplies/HealthScanner*.cs`、`Logistics/Recharge` |
| 醫官對全船說什麼（確診、醫療回報、缺的藥）、沒藥可給時待命 | `Medical/Briefing`（`MedBrief`、`AIObjectiveStandBy`）；單一病人那一行：`Medical/Knowledge/MedicalKnowledge.Brief.cs` |
| 自己船上的輻射來源（誰不進去、誰可以進去） | `Exploration/Hazards/Hazards.Aboard.cs`、`AIObjectiveLeaveHazard` |
| CWP 對 Neurotrauma 的假設（每回合核對） | `Integrations/Neurotrauma/NtContract.cs`、`NtBridge.Probe`（2.22.2 從 `Medical/Neurotrauma` 搬來） |
| 誰打傷誰（受傷紀錄、誤傷） | `Combat/Kills/InjuryLog.cs` |
| 船內同一隻敵人幾個 bot 開槍、人多的房間的射線規則 | `Combat/CloseCombat/CloseCombat.Shooters.cs`（配合 `Lanes`、`Risk`） |
| 病床、手術（Neurotrauma） | `Medical/Surgery`；資料：`medical.xml` 的 `<Station>`、`<Bed>`；誰送：`Surgery.Needs.cs`（`Decide`）、`Surgery.InPlace.cs`（先就地做什麼）；拖運：`AIObjectiveToBed`、`Surgery.Grip.cs`（照原版拖人的規則抓住病人、艙口、梯子）；開刀：`Surgery.Planner.cs`（做什麼）、`Surgery.Steps.cs`（步驟機）、`Surgery.Operate.cs`（誰做、門檻、接手縫合）、`Surgery.Operating.cs`（用物品、先裝好要裝的東西）、`AIObjectiveOperate`；資料：`<SurgeryRules>`、`<Open>`、`<Operation>`（`<Do loaded>`、`awake`、`elective`）；可以等到靠港平靜時再開的（2.26.0）：`Surgery.Elective.cs`（叫誰、什麼時候取消）、`Surgery.ElectiveGates.cs`（什麼時候） |
| 只是暫時撐著的傷，照實說出來（2.26.0） | `Medical/Knowledge/MedicalKnowledge.OpenCase.cs`；那台刀還缺什麼：`Surgery.Lacks`（`Surgery.Supply.cs`） |
| 舊繃帶和石膏（2.26.0） | 規則：`Domain/Medical/DressingRules.cs`；資料：`medical.xml` 的 `<Dressing>`、`<Undress>`（`MedicalKnowledge.Dressings.cs`）；巡房時做：`Medical/Rounds/Rounds.Dressings.cs` |
| 破洞、維修、反應爐 | `DamageControl` |
| 放哪根燃料棒（剩的先用、加在舊的旁邊）、把剩棒燒完、拿出來的收好 | `DamageControl/Reactor`：`ReactorFuel.Pick.cs`、`ReactorFuel.Burn.cs`（`WantsToBurn`）、`ReactorFuel.BurnUp.cs`、`ReactorFuel.Stow.cs` |
| 誰去補哪一間的破洞、去幾個人（房間裡或破洞外的敵人、每間房的名額、延後的壓載艙、戰鬥空檔去補它的那一個人） | `DamageControl/SealGuard`（`SealGuard.Rules.cs`：純規則；`SealGuard.Lull.cs`：`calmballast`，2.26.0；在 `TaskSpawner.FixLeaksValidPostfix` 和 `RepairRules` 執行） |
| 焊槍搆不到的破洞（光束實際的距離、等水位、泡沫、從船外焊、告訴船員） | `DamageControl/Repairs`：`WeldReach.Rules.cs`（計算和選方法）、`WeldReach.cs`（告訴 bot 的可及距離）、`WeldReach.Verdicts.cs`（判定和擱置）、`AIObjectiveOutsideWeld`；焊了沒進展的：`WeldWatch` |
| 東西收在哪裡 | `Logistics/Storage`：`Storage.Plan.cs`（每類的主櫃）、`Storage.Home.cs`（`HomeFor`，所有收東西的路線都問它）、`Storage.Arriving.cs`（有人正要放的位子）、`Storage.Slots.cs`（什麼算空位）、`Storage.Gather.cs`（集中）、`Storage.Refill.cs`（架子是不是真的會充） |
| bot 身上的東西是誰要的、順手整理收回什麼 | `Logistics/Equipment/CarryLedger*.cs`（記錄、宣告、無主的、騰出位子）；退路的原因：`Logistics/Storage/Tidy.Kept.cs`（`KeptWhy`）；鎖定的常備武器：`Combat/Armory/Sidearm.Lock.cs` |
| 用完的氧氣瓶、電池、燃料棒、燃料罐去哪（充、回收、空罐箱） | `Logistics/Empties`：`Empties.Plan.cs`（唯一的決定）、`Empties.Routine.cs`（日常）、`Empties.Bin.cs`、`Empties.Recycle.cs` |
| 大批空罐用箱子搬；幫忙的居民（2.23.0） | `Logistics/BulkHaul`，算術在 `Domain/Home/BulkRules.cs`；`Logistics/HomeLoop/StationHands.cs` |
| 家裡的保養：停靠整修、保養巡檢 | `Logistics/Upkeep`；補哨站（`<Upkeep restock>`，互相補給裡機器的那幾列）：`Logistics/Harbor`（`Harbor.Balance.cs`、`Harbor.Spares.cs`）；機器換燃料：`Logistics/Refuel`；整修接到原版維修的地方：`DamageControl/Repairs/RepairRules.Overhaul.cs` |
| 陪同：準備、跟隨、船外戰鬥 | `Escort/Objective`（各個階段）、`Escort/Order`（指令本身） |
| 沉船、遺跡、信標站 | `Exploration` |
| 門、卡住、回船路線 | `Navigation`；從沉船、遺跡回船：`Navigation/Return/Stranded.cs`；從水裡跟進遺跡：`Exploration/Travel/Travel.Outside.cs`；武裝敵船在附近時不出艙：`Navigation/Return/StayInside*.cs`；船外過不去的路段：`Navigation/Stuck/OutsideEdges.cs` |
| CWP 安排的一趟怎麼結束的 | `Board/Execution/Executor.TripEndings.cs`（`Executor.Trips.EndOf`、`Drop`）；不默默取代的規則在 `Executor.TripGuard.cs` |
| 工作板：模式、每秒的計算、指派、人手不足那一行 | `Board/Runtime`（`WorkBoard.Compute.cs`、`.Clearing.cs`、`.Backlog.cs`、`.Apply.cs`、`.Settings.cs`）；純規則：`Domain/Scheduling`（`ClearingHouse*`、`ClearingMatrix*`、`LeaseRules`、`Sequencer*`、`BoardInvariants`） |
| 租約（在場、暫停、逾時、栓繩）和租約怎麼改優先度 | `Board/Leases`；`Board/Execution`（`Executor`、`Executor.Tether.cs`、`KindSpec`）；每種工作的規格：`App/BoardKinds.cs` |
| 誰有空（唯一的判斷）、看得到的玩家、2.20 的認領變成租約 | `Board/Roster`（`Roster.Free.cs`、`Roster.Verdicts.cs`、`PlayerWatch*.cs`、`ClaimBook.cs`）；改過的判斷點：`Work/RosterSweep`；認領：`DamageControl/*/*.Leases.cs` |
| 工作板上的走路時間 | `Board/Chart/HullChart.cs`、`Domain/Chart/HullGraph*.cs` |
| 紀錄和 `cwp_board` | `Board/Journal`（`Journal*.cs`、`BoardConsole*.cs`）；`cwp_board check`：`Dev/DevTest.LiveCheck.cs` 和它呼叫的 `DevTest.*Smoke.cs` |
| 性格：特質、拒絕、自願、掩護、回答命令 | `Board/Minds`（`SetOrder` 在 `Minds.Orders.cs`）、`Domain/Mind`（`TraitTable`、`MindRules*`）；台詞：`Texts/Lines/Minds.*.xml` |
| 新增一種語言（2.24.0） | `Texts/Languages.xml` 和它的檔案（[貢獻指南](../CONTRIBUTING.zh-TW.md#新增一種語言)） |
| 新增一句每種語言都有的 bot 台詞 | `Crew/Speech/Lines.cs`（`Lines.Get`）、`Texts/Lines/<套件>.<語言>.xml`（列在 `filelist.xml`） |
| 直接寫在程式裡的台詞的譯文（2.23.1） | 用 `tools/texts.py` 改 `Texts/Lines/Said.<語言>.xml`（F3 的在 `Texts/Log/`）；`Foundation/Languages` |
| 救治、抬人、求醫上板；依技能選照顧者 | `Medical/FirstAid/Patients.Publish.cs`、`Patients.Appraise.cs` |
| CPR 跑腿 | `Medical/FirstAid/Resuscitation.Fetch.cs`（決定）、`Teamwork/Assistance/Teamwork.LifeSaver.cs`（工作板關掉時的跑腿） |
| 砲位、駕駛、待命、潛水衣的租約 | `Combat/Turrets/Gunnery.Board.cs`、`Gunnery.Leases.cs`；`Navigation/Helm/HelmWatch.Board.cs`；`Logistics/DivingGear/DivingGear.Board.cs` |
| 反應爐的燃料棒（2.27.0：`Fuel` 種類是獨占的工作，不再有留守） | `DamageControl/Reactor/ReactorFuel.Watching.cs`（什麼時候）、`.Pick.cs`（哪一根）、`.Job.cs` 和 `AIObjectiveSwapRod.cs`（那一趟、在爐邊等）、`.Owner*.cs`（誰去）；計算：`Domain/Fuel/FuelClock.cs` |
| 砲口射線：有人操作的砲塔射線上不站人、有人在射線上就不發（2.22.0.2，`<CombatFixes muzzlelanes playerguard turretlane lanerescue>`；2.22.6.1：從砲口起算、轉軸後不算、牆後的人不算、叫擋砲的人讓開，`<CombatFixes muzzlefrom lanewall laneshoo>`） | `Combat/Turrets/FiringLanes.cs`（射線、路線加權）、`.Muzzle.cs`（2.22.6.1：砲彈離開的位置、牆的判斷、bot 砲手的檢查）、`.Guard.cs`（`TryLaunch` 擋砲、按扳機計數、叫人讓開）、`.Crew.cs`（離開射線、救人等待）；肢體膠囊和爆炸範圍：`Combat/CloseCombat/CloseCombat.Shapes.cs` |
| 安全拆解 | `Logistics/Empties/Empties.Safe.cs` |
| 哨站的氧氣瓶回家 | `Logistics/Empties/Empties.Back.cs`（帶回）、`Logistics/Departure/Departure.Home.cs`（召回時順路帶上船）、`Crew/HomeScope/HomeScope.Origin.cs`（存檔的標籤） |
| bot 知道什麼 | `Crew/Awareness` |
| bot 說什麼 | `Crew/Speech`，以及說那句話的功能 |
| 某個設定 | 該功能的 `Settings` 類別，以及 `priorities.xml` 裡的說明 |
| 改了哪些原版方法 | 該功能的 `Register()`；完整清單在 `tools/patchlist.txt` |
| 測試情境 | `tools/devtest/DevTest.Scenarios.cs`（清單）和其中註明的檔案 |
| 每秒誰寫全船帳本、照什麼順序（2.27.0） | `App/ShipPicture.cs` |
| 全船帳本、物品分桶、寫入裝置（2.22.0） | `Crew/Ledger`（`ShipLedger`、`ItemScan`、`Actuate`、`PlayerTouch`）；寫入帳本的：`DamageControl/Assessment/DamageControl.Ledger.cs`、`Logistics/DivingGear/SuitRun.Ledger.cs` |
| 不變式監視器 I1、I2、I5（2.22.0） | `App/Outcomes/Outcomes.Invariants.cs`、`Outcomes.ClockOwner.cs`、`Outcomes.Progress.cs`、`Outcomes.PlayerFirst.cs` |
| 船下沉時上浮（2.22.0，`<ShipFixes ascend>`） | `Navigation/Helm/HelmWatch.Ascend.cs`、`HelmWatch.AscendHelm.cs` |
| 下沉時壓載照補、空氣和水壓通報、空氣需求（2.22.0） | `DamageControl/SealGuard/SealGuard.Sinking.cs`；`Teamwork/SubAlert/SubAlert.Air.cs`；`DamageControl/Dispatch/Dispatch.AirNeed.cs` |
| 母港心跳、家裡的工作、休息、`cwp_home`（2.22.1） | `Logistics/HomeLoop` |
| 值班：誰值、什麼叫得動他、他的座位（2.27.0） | `Duties/ShipWatch`（`ShipWatch.cs` 角色、`.Spec.cs` 誰來值）、`Domain/Watch/WatchRules.cs`（數字和那張表）、`Combat/Turrets/Gunnery.Seat.cs`（座位） |
| 聊天要東西、送東西、加工台缺料（2.22.1） | `Teamwork/Requests`；文法和比對：`Domain/Home/ChatRequest.cs`、`ItemMatch.cs` |
| 玩家的回答 `!買` `!開刀` `!接線`、代為採購、開刀同意、接線幫手（2.23.0） | `Teamwork/Requests/PlayerRequests.Decisions.cs`；`Logistics/Purchase`、`Medical/Surgery/Surgery.Consent.cs`、`Logistics/PowerWiring`；共用的提問：`Domain/Home/PlayerQuestion.cs` |
| 拿東西的把關、不拿玩家的東西（2.22.1） | `Crew/Ledger/TakeGate.cs`、`Domain/Home/PlayerFirstRule.cs` |
| 庫存目標、在家製作、拆解箱（2.22.1） | `Work/StockTargets`、`Domain/Home/StockTarget.cs`；玩家開的機器：`Work/Fabrication/Fabrication.Players.cs` |
| 船和哨站互相補給（2.26.2）、哨站收納、出港、停靠摘要（2.22.1） | `Logistics/Harbor`，規則：`Domain/Home/BalanceRules.cs`；收拾空轉：`Logistics/Storage/FloorSweep.Harbor.cs` |
| 家務清單、哨站用電和該買什麼（2.23.0） | `Logistics/HomeLoop`（`Household`、`StationPower`），規則：`Domain/Home/PowerBook.cs`；DLC 的設備目錄：`Integrations/HomeAndHarbor/HomeAndHarbor.Catalog.cs` |
| 打掃髒房間、燒掉通風口蟲巢（2.23.0，`<HomeFixes cleaning nests>`） | `Logistics/Cleaning`；算式：`Domain/Home/DirtRules.cs`；DLC 的事實：`Integrations/HomeAndHarbor/HomeAndHarbor.Infestation.cs`，經由 `Foundation/Compatibility/Facts/VentFacts.cs` |
| 傷兵狀態機（2.22.0，`<CareFixes casualtymachine>`） | `Domain/Machines/CasualtyMachine.cs`（規格）、`Medical/Casualty/Casualty.Machine.cs` |
| 可能隨遊戲版本變動的原版介面、載入時的綁定那一行 | `Foundation/Compatibility/Compat.cs`、`Bindings.cs` |

## 其他設計決定與原因

- **使用工作目標，不直接控制 bot**：bot 用的是原版的工作目標（或它的子類別），不是直接操控。這樣中斷、玩家指令和緊急狀況都仍由原版處理。
- **補丁大多用名稱找目標，編譯器檢查不到**：目標不見了或參數改了，編譯器都不會發現。所以 `check-all.ps1` 會拿每個目標、
  參數型別和注入的參數名稱，和安裝的遊戲比對。
- **兩套參考組件**：LuaCs 編譯模組時，用的是它自帶的遊戲版本，可能比實際安裝的舊。所以每次檢查都用兩套各編譯一次。
  簽章不同的地方，統一透過 `Foundation/Compatibility/Compat.cs` 用反射呼叫。
- **讀取實際登錄的補丁**：`patchlist.txt` 以前是手動維護的，所以補丁寫錯類別也不會有人發現。現在會從各個 `Register()` 產生，
  也會檢查補丁的類別和方法是不是同一個類別的。這種錯誤編譯器不會報，但補丁會裝不上。
- **重構時比對編譯後的程式**：`inspect.ps1 compare` 會逐一比對兩份建置的每個方法，確認行為是否一樣（見
  [測試說明](TESTING.zh-TW.md#檢查重構)）。2.15.0 拆分子模組時就是這樣驗證的：2385 個方法中有 2361 個完全相同，
  其餘 24 個都是刻意修改的。
- **計時器固定錯開，不用亂數（D11，2.22.4）**：`Cadence.Due` 把計時器第一次到期的時間在一個週期內以 1/8 秒為單位錯開，
  用它的計時器就不會擠在同一格畫面。不用 `Random`：頻率不變，同一回合重播結果一樣。2.23.1：同一週期的計時器平均排開（黃金比例數列，
  照第一次執行的順序，起點由這回合的 `Level.Seed` 決定；以前用呼叫處的雜湊，好幾個可能排在同一個 1/8 秒），而且每個計時器保持自己的相位
  （下次到期落在自己的格線上，不是「現在加週期」）：模組一秒只輪到大約十次，以前兩個計時器一旦碰在一起，整回合都分不開（12-22 同一幀到期 13、14 個）。2.22.9 起（分段已退役）每個週期超過 1 秒的 `Due` 都錯開；週期 1 秒以內的和 `Cadence.DueNow` 都不錯開。2.22.4 只有五處用 `Cadence.Due`（Armory、Husks、死亡監看、Gunnery、
  CombatGear）；127 個模組自己的計時器（棘輪 R20）沒有錯開。2.22.10 把模組計時器改用 `Cadence.Due`，攸關人命的模組用
  `Cadence.DueNow`（第一次不偏移）；每個物件自己的退避留著，標 `// R20 instance:`（A-10.1、lint R20、自檢「計時器」）。
- **「保持」和「平時」狀態沒有逾時（D10，2.22.4；2.22.10 的寫法）**：保持狀態（玩家命令、倒下、停靠、附近有敵船）和每台狀態機唯一的
  平時狀態不受「每個狀態都要能逾時」的規則限制；其他狀態不是定時（逾時就離開）就是監看（時限是 I2 警報）。保持狀態在規格裡寫明持有者
  （[docs/generated/MACHINES.md](generated/MACHINES.md) 看得到）。敵船自己的事故狀態仍是監看（2.22.4 r2a-6）：它的時限是警報，不是保持。
  靜態檢查器（`MACHINES`，`Domain/` 有變動時 pre-commit hook 會選到）用這些規則檢查 `MachineCatalog` 裡的每一份規格；出港狀態機有一個
  平時（Idle）和兩個保持（Ready 和 Missing，都由駕駛台的玩家撐住）。Missing 是保持狀態，與 SPEC-2.22.10 §3.3（定時 30 秒 → Idle）
  不同，所以自檢「出港」(d) 只檢查 Checking（decisionLog G25）。
