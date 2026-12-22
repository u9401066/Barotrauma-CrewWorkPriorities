# 路線圖

2.22.10 之後要做什麼、照什麼順序、每一步對船員有什麼改變。已經發布的內容在[更新紀錄](CHANGELOG.zh-TW.md)；2.22 這條線的
理由在 [2.22 設計](docs/design/2.22-DESIGN.zh-TW.md)。[English](ROADMAP.md)

**現況（2026-12-22）：** 2.22.8、2.22.9 和 2.22.10 已發布（2026-12-21）；2.22.10 結束 2.22 這條線。
作者在 12-21 玩了 2.22.10 的第一局（停在自家哨站、Neurotrauma），它的緊急修正是 2.22.10.1；2.22.10.2（作者要求的新行為）是救命的醫官。暫留的還原開關還在等走到它們那條路的回合；
下一步是更多回合，然後是 2.23。到目前為止每個 2.22.x
都只做了離線檢查，由作者在實際遊戲裡測。下面的版本號和日期是計畫，不是承諾：審查或實際玩的一局說還沒好，項目就往後移，
而且會寫在這一頁。

## 總覽

**接下來的版本會動到遊戲、CWP 和你的檔案的哪些部分？**

```mermaid
flowchart LR
  subgraph Files["房主的檔案"]
    PX["priorities.xml（預設值）<br/>ModConfigs/CrewWorkPriorities/settings.xml（你的設定）"]
    CF["consumption.xml + trips.jsonl<br/>2.22.7，D8：只在房主電腦，不進存檔"]
  end
  subgraph Board["工作板（cwp_board）"]
    WF["WorkFeed：工作提案"]
    LS["租約 + 日誌<br/>cwp_board why"]
  end
  SL["庫存帳（2.22.7）<br/>F3：[CWP 庫存]"] --> WF
  SV["沉船和遺跡拾回（2.22.7）"] --> WF
  HH["Integrations/HomeAndHarbor（2.22.7）"] --> SL
  FT["救火隊、門的工作（2.22.8）"] --> WF
  RO["反應爐：一個主人（2.22.8）"] --> WF
  SL -->|"回合結束時寫入"| CF
  CF -->|"載入時讀取"| SL
  PX --> Board
  WF --> LS
  LS --> VO["原版目標：<br/>滅火、修理、搬東西"]
  PL["玩家：算人手，不派工作"] -.-> LS
  LG["cwp_board legacy + 有證據的還原開關"] -.->|"2.22.9 刪除（D1）"| LS
  KB["48 個暫留的還原開關"] -.->|"2.22.10 暫留，2.23 決定"| LS
```

**每個版本怎麼從計畫走到你的遊戲裡？在哪裡會停下來？**

```mermaid
flowchart TD
  S["先寫規格和文件：<br/>ROADMAP、設計、更新紀錄草稿"] --> B["在 dev-2.22 上做、合併"]
  B --> R["一輪審查"]
  R --> Q{"有重要的問題？"}
  Q -->|有| FX["修正"] --> R
  Q -->|沒有| OR{"只限 2.22.7：出艙救援<br/>沒有重要的問題？"}
  OR -->|有問題| OFF["照 outsideretry=false 發布，<br/>留在這一頁"]
  OR -->|"沒有，或其他版本"| C
  OFF --> C["提交 chore(X.Y.Z)：<br/>版本號、更新紀錄、記憶庫"]
  C --> H["sh .githooks/pre-commit --range<br/>上一版標籤..HEAD"]
  H --> HQ{"工作目錄不乾淨，或選到的檢查<br/>有失敗、有略過？"}
  HQ -->|是| STOP["停：不發布；修好再跑"]
  HQ -->|否| T["推送、標籤 vX、GitHub Release"]
  T --> G{"遊戲關了嗎？"}
  G -->|沒有| W["等，之後再安裝"] --> I
  G -->|關了| I["install-to-game.ps1"]
  I --> P["作者實際玩：約 60 秒時 cwp_board check，<br/>回合結束 [CWP 回合]"]
  U["遊戲或 LuaCs 更新"] --> CA["手動全部檢查：<br/>先 publicize.ps1，再 check-all.ps1"]
```

## 2.22 已發布的版本

| 版本 | 日期 | 主題 |
| --- | --- | --- |
| 2.22.0（+ .0.1、.0.2） | 2026-12-17 | 骨架（14 個船的領域、帳本、監視器）、沉船和空氣；敵船戰和射擊線的熱修 |
| 2.22.1 | 2026-12-17 | 母港自主、聊天要東西 |
| 2.22.2 | 2026-12-18 | 工作板成為唯一的仲裁，以「命」計價；型別化設定、模組安全、敵船事故 |
| 2.22.3 | 2026-12-18 | 遊戲內設定視窗、水壓撤離、關門保乾、缺電的原因 |
| 2.22.4 | 2026-12-18 | 全船狀態和船員狀態、破洞和火災事故、畫格驅動；刪掉 2.17.1 的損管路徑 |
| 2.22.5 | 2026-12-18 | 回到備戰：船外武裝支援、收尾清單 |
| 2.22.6 | 2026-12-18 | 醫療上工作板：每個傷患一張照護計畫 |
| 2.22.6.1 | 2026-12-18 | 12-18 幾場的緊急修正：玩家開刀、手術台整備、冷藏、砲塔射線、哨站搬運（15 個開關） |
| 2.22.7 | 2026-12-19 | 後勤第二波：庫存帳、一個執行器、沉船和遺跡拾回；出艙救援預設開（G15）；12-18 的收納和空罐修正 |
| 2.22.8 | 2026-12-21 | 救火隊、門、反應爐一個主人、缺電處理、每個破洞一個封補；12-18 的戰鬥、給藥和哨站修正 |
| 2.22.9 | 2026-12-21 | 關掉就是原版（D1）：刪 P1／P2 和 `cwp_board legacy`，97 個有證據的開關退役；主刀和縫合上工作板 |
| 2.22.10 | 2026-12-21 | 整併：任何哨站的出港召回、不變式變成檢查、原因編號、產生的文件、CHANGELOG 拆分；B 批暫留到 2.23 |
| 2.22.10.1 | 2026-12-21 | 2.22.10 第一局的緊急修正：救命藥從碼頭另一側送過來、胸針快失效算救命並說期限、120 秒回合鐘和延長（4 個開關） |
| 2.22.10.2 | 2026-12-22 | 救命的醫官：一條物資規則、以 Neurotrauma 的資料為準、醫官開刀時助手去拿、手術耗材列、前哨站診所建議（10 個開關） |
| 2.23.0 | 2026-12-22 | 哨站就是家：家務清單、哨站用電建議、守站和應變順序、打掃和燒巢、整箱搬空罐、居民幫忙；採購、開刀同意、接線由玩家選 |

## 2.22.8：救火隊、門、反應爐一個主人

**已發布（2026-12-21）。** 改了什麼寫在[更新紀錄](CHANGELOG.zh-TW.md)。這裡計畫的都做了（工作包 K1–K6，決定
D-8.1 到 D-8.41），刻意保留的有：`AIObjectiveSwapRod` 仍是主人換燃料棒的執行者（D-8.32）、`ClaimBook` 留給舊路開關（D-8.17）、
泡沫不是滅火方法（D-8.34）。審查留下的移到 2.22.9（標「2.22.8 移來」）。

- **救火隊**（`<BoardFixes fireboard>`）：每間著火的房間最多三個人，依誰有危險計價；由原版的滅火目標去做。完成。
- **門的工作**（`doorboard`）：淹水、火災、壓力、重開、巡門、救援、戰備每扇門一個決定；`DoorGate` 是唯一的寫入者（inspect 規則
  CWP120）；玩家碰過的門不動。完成。
- **反應爐只有一個主人**（`reactorowner`）：降溫、上電、換燃料棒、改回自動、看燃料是同一個租約；只有主人佔著控制台時才把別人歸 0
  （D-8.31）。完成。
- **船外焊補和泡沫** 是每個破洞一個封補工作的不同做法（`weldboard`）。完成；`ClaimBook` 保留（D-8.17）。
- **缺電的負載有人處理**（`<ShipFixes powerfeed>`，需要 `starvedwhy`）：斷線派人修、繼電器只問、停掉的電源交給反應爐主人或加燃料、
  電池充電。完成。
- **2.22.7 移來（審查）：** W4、W5、海上的 I6、Announce 死信、拾回的只回程搬運和換氣瓶。完成。
- **12-18 幾場：** 戰鬥協助（FIXPLAN 3.2：8C-1 到 8C-10）、給藥順序、手術檢查和哨站照護（3.1、3.3）。完成。
- 在作者的一局裡檢查：不變式 I1 和 I7 都是 0，`door_writers2` 和 `door_src_unknown` 是 0，沒有紅色的 `[CWP 給藥]` 行。

## 2.22.9：拆掉舊路徑和還原開關（D1）

**2026-12-21 發布。** 改了什麼寫在[更新紀錄](CHANGELOG.zh-TW.md)。D2 在 2.22.6 的 12-18 回合就達成了（P1 0 秒、
P2 0、執行器退回 0；2.22.7 和 2.22.8 的條目說「沒玩過」是錯的）。作者還沒玩過 2.22.8，所以照規格的退路，只退役有回合證據的還原開關。

- 刪掉 `cwp_board legacy`、`WorkBoard.Guard` 的退路和舊的「有沒有空」判斷；出錯或關掉的種類把工作交給**原版**（隔離，一行紅字）。完成。
- 97 個還原開關和 `<Board claims>` 退役（一律開；舊設定檔照讀，說一次，依版本備份）。沒有證據的 53 個暫留到 2.22.10（見下）。完成。
- 刪掉 P1／P2；共用判斷和 A2 封洞安全留著。完成。
- R23 為 2（Gunnery 的 Ask，延後；jobswave2 的差事登記，暫留）、R26 為 0、R36 為 0；R33–R35 的標記豁免拿掉。
  `tools/lint_cwp.py` 保留（G10）。完成。
- 文件裡「兩條路」的段落拿掉了；暫留的開關放在設定視窗的進階分頁。完成。
- 手術的主刀和縫合上工作板（D-6.16）。完成。
- 留船人數變成工作板求解的預算；拖人來得及時潛水裝行程等一下；駕駛沒有舊的退路。完成。
- 2.22.7 移來：加燃料、隨身武器、砲塔彈藥、空瓶的行程表併進去了（K4）；整修和軍需官移到 2.22.10。2.22.8 移來：封洞台詞用破洞事故的鍵。
  其餘的附原因移到 2.22.10。

## 2.22.10：整併

**2026-12-21 發布。** 改了什麼在[更新紀錄](CHANGELOG.zh-TW.md)：任何哨站都有、由工作板派工的出港召回（B7），不變式和它們的自檢，三種語言的
原因編號，改用 `Cadence` 的計時器，不配置記憶體的庫存重算，產生的文件和 CHANGELOG 拆分。B 批（D-10.1）：53 個暫留開關一個都沒退役，5 個改成
功能開關（D-10.2），48 個等 2.23。沒做到的每一項都列在下面 2.23 並附原因。效能目標 T1-T9 對照 12-18 的基準寫在更新紀錄（T1、T2、T3、T7 未達）。

### 延後（2.22.9，附原因）

- **砲位和值班由工作板求解**（砍掉的第 1 項）：座位規劃是砲位、第二砲手和值班的聯合規劃，F-4 的列要有 2.22.8 的實際回合，
  DivingGear 還經 `Gunnery.Ask` 要人（lint R23 為 2）。`gun.none`、「砲位」回合行和 RESULT 的 `gun_board`／`gun_none` 一起等，A-9.1 也是。
- **整修和軍需官的行程表**（砍掉的第 5 項）：讀的地方多，併過去的表還沒在回合裡跑過。
- **換燃料棒併進 `AIObjectiveSwap`（D-8.32）和刪 `ClaimBook`（D-8.17）**：兩個都在服務暫留的 `reactorowner`、`fireboard`、`doorboard`。
- **船員出艙時就補彈藥**：會和護衛的裝備搶；`armoryammo` 是暫留開關，還沒有回合證據。
- **`armedwindow`、`escortgap`、`escortammo`、`stableline` 的即時檢查**：每一個都要有戰鬥才看得到；先保留回合行的次數。
- **`medical.xml` 的 `<Bed reason>` 和其他模組自由文字原因的台詞 id**：要改資料格式；2.22.9 只加了 `care.need.surgery`，不是中文的主機
  遇到自由文字原因時仍看到 `care.why.busy`。
- **反應爐的事故種類（D-8.37 後半）**：反應爐沒有事故機器，要先決定它算不算事故。
- **`MindContext.StateScale` 和 `Pending.Neutral`**：legacy 回合拿掉後已經沒用；刪掉會動到心智的紀錄測試。
- **`<ReactorFuel warden="false">` 或燃料種類關著時，`<ReactorFuel>` 自己仍會提早換燃料**：要決定這是否改成原版。
- **53 個暫留的還原開關**（`Fixes.KeptRestore`：jobswave2、fireboard、doorboard、reactorowner、weldboard、helpboard、dockhulls、
  outsideretry、2.22.6.1 和 2.22.7 的開關、2.22.8 其餘的）：在含有它的版本上，作者的一局裡開著、沒有退回或失敗行（A-9.5）就退役，
  否則附原因保留。
- **可選的 `evac.carry.suitlater` 台詞**（拖人的人說搬完再穿潛水裝）。
- **board-2（2.22.9 審查，不確定）**：撤離留下拖人之前就加上的潛水行程不會被擋；會不會因此放下病人還沒證實（原版只取消選取最上層的
  工作目標，見 VANILLA-NOTES 2.22.9）。
- **D10 說明**：敵船的狀態維持監看（2.22.4 r2a-6）；保持的只有玩家命令、倒地、靠港。

### 每一項去了哪裡（2.22.10 C0）

SPEC-2.22.10 的工作包：K1 工作板核心、K2 醫療／砲位／導航、K3 損管與後勤、K4 文件。

- 砲位和值班上工作板、`gun.none`、「砲位」回合行、A-9.1：**K2**（時間不夠時第一個延到 2.23）。
- 整修和軍需官的行程表：**K3**。
- 換燃料棒併進 `AIObjectiveSwap`、刪 `ClaimBook`：**2.23**（它們服務暫留的 `reactorowner`、`fireboard`、`doorboard`）。
- 出艙時就補彈藥：**K3**（`armoryammo` 已改成功能開關，D-10.2）。
- `armedwindow`、`escortgap`、`escortammo`、`stableline` 的即時檢查：**K2**（寫在 NOTES，由整合者加進 `Dev/`）。
- `<Bed reason>` 和水中小隊的原因台詞 id：**K2**（C0 已加 `WhyId`、`why.*`、`water.why.*`）。
- 反應爐的事故種類：**K3** 決定；沒有狀態機就 **2.23**，附原因。
- `MindContext.StateScale` 和 `Pending.Neutral`：**K1**（死程式碼清單）。
- `<ReactorFuel warden="false">` 的提早換：**K3** 決定（決定前說明維持「暫留，2.22.10 決定」）。
- 53 個暫留的還原開關：**C0** 已決定（D-10.1，見下）：一個都不退役，5 個改成功能開關，48 個留到 2.23。
- `evac.carry.suitlater` 和 board-2：**K3**（DivingGear），或附原因延到 2.23。
- D10 說明（敵船的狀態維持監看）：**K4**（文件）。
- `Modules.Patched`、每段舊程式一筆綁定紀錄：**K1** + **K2**；`Recovery.Tick` 搬進 `App/Wiring.cs`：**K3** + 整合者；
  出港狀態機和庫存帳重算：**K3**。

## 2.23.0 之後

**2.23.0 留下的，附原因。**

- **48 個暫留的還原開關：** 還在等作者實際玩一局（D-10.1）；2.23.0 一個都沒刪。
- **由船員操作哨站自己的砲：** 原版的哨站指揮會派居民去；要接手得先有誰去守的規則。
- **遇襲時把走得動的傷患和居民帶到安全的地方：** 現在只用說的，或讓他們照自己的目標走。
- **警報、髒污、蟲巢、裝箱、接線、採購這幾列的英文和簡中：** 用電、氧氣、燃料、庫存、進水、設備已經有三種語言（`Worded`）；這幾列還只有繁中。
- **旁邊有活的害蟲時的治療：** 不急的傷患可能晚 20 到 30 秒，因為工作板派了人之後，原版不在有敵人的房間治療。
- **出海時整理物品和換燃料：** 讓接下的雜務不被原版整理搶走的上限只在家裡有效。
- **自動購買：** 伺服器一定先扣某個玩家自己的錢包；要先有只扣船隊帳戶的辦法。

## 2.23 之後

**2.22.10.2 留下的（規格 §5、工作包和複查），附原因。**

- **完整的 MedFetch 工作板差事：** 醫官拿東西和跑腿現在共用一條物資規則和認領；另開一種工作板差事會改變手術的時機，要先有一局。
- **把病人放上手術台做透析、解毒濾芯或麻醉氣；靜滯袋；bot 做移植和截肢；裝填消毒噴霧；Hardmode 主動脈破裂：** 新的醫療行為，
  2.22.10.2 的醫官還沒玩過一局。
- **非醫療的物資規則、SupplyNeed 列舉和全域 CheckItem 後置：** 2.22.10.2 的規則只管醫療；放寬會碰到每一件物流雜務。
- **從 Neurotrauma 的表產生術式列、把它的 ID 集中到一個轉接、對 Neurotrauma 2.1.1 重查 `NtContract.Tested`：** K4 讀了手術包工具、
  器械標籤和技能；術式列還在 medical.xml。
- **自動購買：** bot 從不花錢（作者決定）；在家的購物清單和診所建議都只是建議。
- **血壓規則（`<CareFixes pressure>`）：** Neurotrauma 的血壓是增益效果，沒有治療列能對準它；這個開關在發布前拿掉了（複查 spec-3）。
- **propofol 的保護**（血壓或氧氣已經低時不用；複查 medical-5）：要先把 Neurotrauma 的血壓讀成數字，和血壓規則是同一件事。
- **`RescueGate.Reachable` 的十個呼叫端和 `BuddyAid.FetchFilter`、`AIObjectiveBuddyAir` 搬到 `SupplySource`：** 目前是物資規則上的
  組合；搬過去是重構，行為沒有好處。
- **R40 降到基準（73）以下**，隨那些呼叫端搬走。
- **跑腿的等待改成病人自己的時鐘**（A-10.13、A-10.14；複查 spec-11）：現在是固定 30 秒／60 秒。
- **收納重新上架和整理避開 `Surgery.Keeps` 和放在旁邊的東西；交東西時走到搆不到的櫃子：** 掃地、交東西和庫存帳的搬移（第二次複查）已經避開；
  其他收納雜務還沒有。
- **開刀中途沒人掩護的呼吸停止時停刀**（第二次複查 r2a-3）：開刀前的檢查有看，開刀中只看心跳停止；CWP 只在氧氣低時才為呼吸停止派 CPR，
  Neurotrauma 的 CPR 也不會讓呼吸回來，停刀等於停掉治它的引流。要先有一局。
- **獨立的 `診所` 紀錄區；** docs/TESTING*.md 裡提到 R11 的地方。

**2.22.10 留下的（工作包和複查），附原因。**

- **砲位和值班由工作板決定**（連同 `gun.none`、「砲位」回合行和 A-9.1）：要把砲位規劃改成工作板的報價；2.22.8／2.22.9 沒有作者的一局，又不跑
  測試伺服器，整個戰鬥的改動無法在發布前確認。`Gunnery.Leases` 的 Ask 留著，所以 R23 維持 2。
- **物品退避改用 `ItemBackoff`**（刪減第 2 項）：`Rounds.retry` 和 `Stranded.retry` 以人為鍵，API 以物品為鍵；牽涉的功能多、玩家沒有好處。
  API 已經可用，還沒人呼叫。
- **事故後工作合併**（刪減第 3 項，PostBattle 併進 Recovery）：行為不同（PostBattle 發布工作，Recovery 追蹤清單）；在有回合比較之前，是
  ARCHITECTURE 寫明的刻意差異。`ErrandSource.PostBattle` 先保留。
- **打撈單一發布者**（刪減第 4 項）和 **CWP120 下除了「沒有」以外的抽水機寫入**（刪減第 5 項）：依序刪減。
- **整修和軍需官的行程表合併：** jobswave2=false 的舊挑人還寫同一張表；要等那個開關拿掉才乾淨，而且合併後的表沒有回合。
- **庫存目標單一來源：** 整備清單的最低量、善後的「補回目標」和 `Weights.ReserveThreshold` 會改數字，是沒有作者回合的行為改變
  （ARCHITECTURE 的刻意差異）。
- **反應爐事故種類（D-8.37）：** 反應爐沒有事故狀態機可以對應；先設計狀態機。
- **board-2 和 `evac.carry.suitlater`：** 撤離前加的潛水行程會不會讓傷患掉下還沒證實（原版只取消最上層的目標）；要一局來觀察，選用的那句台詞跟著它。
- **刪 `Escort.ShadowHelp`：** 它不派人，只替 `Outcomes.Water` 和 `DevTest.WaterSmoke` 數分歧，跟它們一起走。
- **出航安全檢查保留自己的觸發**（和 SPEC-2.22.10 §3.3「在出港檢查狀態跑」不同）：開局 300 秒內在海上、以及 `<Departure enabled>` 下出港狀態機停在
  平時的情況也要跑。
- **自己的空閒測試：** `MedicDuty.FreeFor` 和 `TablePrep.Idle` 沒改用 `Roster.Free`（它們在求解以外、對工作板沒估價的 bot 跑；`Roster.Free`
  需要 `FreeNeed` 和地點）。
- **「為什麼沒人做」合併：** `RescueGate.Missing` 還不是醫療死信的細節，`[CWP 時鐘沒人扛]` 仍由時鐘監看印出。
- **`ShipEventKind.StockChanged`：** 有人讀、沒人發（保留給庫存帳的重算）。
- **`Log.Line` 全面整理**（2.22.10 刪減第 1 項）：R22 維持 382。
- **文字搜尋無法證明沒用到的死程式碼：** `InjuryLog.LastHitBy`（多載）、`GunProfile.Against`、`TurretFirst.Now`、`Lights.Find`、
  `LevelDangers.Summary`、`AIObjectiveSiteWork.Status`、`CarePlan.ResultFields`、`Surgery.Describe`、`Triage.Track.Next`、`DoorTouch.Holds`、
  `LocalPath.Cancel`。
- **效能目標** T1（3.75-4.44 %，目標 < 1.5 %）、T2、T3、T7（12-18 基準），先在 2.22.10 的一局上量。

**9 個沒標記的 AddObjective（R38）和 2 個 Leases.Request（R23）**（2.22.10 沒達成驗收 S2）：

| 位置 | 為什麼還是直接加 | 跟著什麼一起走 |
| --- | --- | --- |
| `DamageControl/Doors/DoorControl.cs:171` | 2.20.7 的門工作，只在 `doorboard="false"` 時跑 | 暫留開關 |
| `DamageControl/Doors/DoorControl.FireDoors.cs:101` | 同一條路的防火門關閉 | 暫留開關 |
| `DamageControl/Foam/FoamGrenades.cs:190` | 泡沫差事，`weldboard="false"` | 暫留開關 |
| `DamageControl/Repairs/WeldReach.Outside.cs:115` | 船外焊補差事，`weldboard="false"` | 暫留開關 |
| `Logistics/Upkeep/Upkeep.Round.cs:159` | 保養巡查的舊挑人，`jobswave2="false"` | 暫留開關 |
| `Navigation/Doorways/Doorways.Patrol.cs:153` | 門口巡查的挑人，`doorboard="false"` | 暫留開關 |
| `Combat/Turrets/Gunnery.Assignment.cs:180` | 砲位規劃 | 砲位上工作板 |
| `Combat/Husks/HuskMeds.Doses.cs:65` | 救命解藥劑量的自己挑人；需要人命的工作板工作 | 劑量的人命工作種類 |
| `Teamwork/Lending/Lending.cs:111` | CPR 救命物遞交；釘住的工作會給 CPR 加上沒量過的延遲 | 量過的一局 |
| R23 `Combat/Turrets/Gunnery.Leases.cs:131` | `Gunnery.Ask`（DivingGear 透過它問） | 砲位上工作板 |
| R23 `Work/RosterSweep/RosterSweep.Errands.cs:256` | `jobswave2="false"` 的差事登記 | 暫留開關 |

**暫留的還原開關（2.22.10，D-10.1）。** 作者沒有玩過 2.22.8 或 2.22.9 的回合，所以一個都沒有退役；每一個的原因寫在
`Fixes.KeptRows`（「kept: no owner round on 2.22.8/2.22.9」加上 false 時還會跑什麼），放在設定視窗的「進階（暫留，2.23 決定）」頁。
2.23 時，作者的一局裡開著、沒有退回或失敗行（A-9.5）的就退役；其中四個沒通過重新分類的規則（keepwatch、stableline、surgerycall、
cleanupcrates：false 會跑較舊的規則）。這 48 個：jobswave2、fireboard、doorboard、reactorowner、weldboard、helpboard、dockhulls；outsideretry；2.22.6.1 的 playergates、surgerycall、prepsafe、coldstore、muzzlefrom、lanewall、laneshoo、combataside、handover、playercare、boardwater、ownsortie、switchrelay、fuelgens、refilltag；2.22.7 的 cleanupcrates、stationcap、stationspares、stationfuel、noplace、mainrepick、emptybin、shelfswap、cellsuse；2.22.8 的 armedwindow、covertenure、escortgap、escortammo、gunnergrace、stableline、keepwatch、opiateguard、lifefirst、needlerenew、deusizine、castbandage、bloodfit、missingnow、memokey、arrestfirst。換燃料棒併進 `AIObjectiveSwap`、刪 `ClaimBook` 跟著它們一起等。

取自設計的缺口清單，還沒排順序：

- 任務狀態那一行、依任務備裝（C5）。
- 沒人坐聲納時的聲納值更（C6）。
- 休息和輪班、跨回合的疲勞（C8）。
- 離家時估算哨站的存量（C9）。
- 經濟：讀錢和商店，只給建議（不替你買賣）。
- 大船：超過 6 個 bot 的排程器，先量再改（B14）。
- 2.21 以前的台詞走 `Lines`，三種語言（C7）。
- 之後再看：崗位改用真的原版命令、一張優先度表。

## 不做的事

- 替玩家買賣或升級；Home & Harbor 的機械（只讀）；自己開船到目的地。
- 讓 bot 知道船員不可能知道的事。
- 大爆炸式重寫：每一步只包住或取代一個已知的部分，並刪掉被取代的東西。
- 複製程式邏輯的單元測試、預設的測試伺服器套組、CI。

## 這一頁怎麼保持最新

計畫改了，這一頁就在同一個提交裡改：發布一版時（移到上面的表）、一個項目換版本時（寫出原因）、一個決策改變計畫時（記在
[memory-bank/decisionLog.md](memory-bank/decisionLog.md)）。進度記在 [memory-bank/progress.md](memory-bank/progress.md)。
