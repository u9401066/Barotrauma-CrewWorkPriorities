# 程式架構

說明 Crew Work Priorities（CWP）怎麼組成，以及為什麼這樣設計。每個類別的用途、登錄了什麼、被哪些子模組使用，
都列在自動產生的[模組索引](MODULES.md)（英文說明，模組名稱與遊戲內相同）；要修改程式請看
[貢獻指南](../CONTRIBUTING.zh-TW.md)。[English](ARCHITECTURE.md)

## 重點

- CWP 是 C# 外掛。LuaCs 會在遊戲啟動時編譯 `CrewWorkPriorities/CSharp/Shared` 底下所有 `.cs`，玩家不需要另外建置。
- 只在模擬 bot 的那一端運作：伺服器或單人遊戲（`Config.IsAuthority`）。
- 用 [Harmony](https://harmony.pardeike.net/) 補丁改變 bot 的行為（2.15.0 有 65 個補丁、59 個原版方法），
  並讓 bot 執行原版的工作目標（其中一些是自己的子類別）。不覆寫任何遊戲內容。
- 每項功能都會**自己登錄**：補丁、定期呼叫的函式、回合之間要清掉的資料，以及設定。功能之間彼此隔離，一個出錯不會影響其他功能。
- 原始碼分成**四層**。每個資料夾只能用同一層和下層的程式，不能用上層的。`tools/check-all.ps1` 會自動檢查。

## 分層

| 層 | 資料夾 | 內容 |
| --- | --- | --- |
| 4. 組裝 | `App`、`Dev` | `App` 把所有東西組合起來：外掛進入點、功能清單與順序、下層呼叫上層的接線、報告與事件紀錄。`Dev` 是測試通道。 |
| 3. 功能 | `Work`、`Teamwork`、`Combat`、`Medical`、`DamageControl`、`Logistics`、`Escort`、`Hauling`、`Exploration`、`Navigation` | bot 會做的事。功能之間可以互相使用。 |
| 2. 船員共用 | `Crew` | 各功能共用的資訊：狀況（`WorldState`、`ShipFacts`）、誰知道什麼（`Awareness`）、船員怎麼說話（`Speech`）。 |
| 1. 基礎 | `Foundation` | 所有程式的基礎：模組引擎、設定與 profile、物品用途、相容性和效能量測。這一層不知道有哪些功能。 |

每個領域底下的子資料夾就是一個**子模組**，例如 `Combat/Turrets`、`Medical/Triage`。

**為什麼不限制功能之間的依賴？** 它們本來就需要彼此：陪同需要武器、氧氣、急救和門，急救也要知道某人是不是正在陪同。
硬是禁止，只會多出一堆各自只有一種實作的介面，把依賴藏起來。所以改用模組索引列出「誰用到誰」，每次檢查都會核對，
新增的依賴會直接出現在 diff 裡。

**為什麼只用一個命名空間？** 有些類別和資料夾同名（`Escort`、`Hazards`、`Supplies`……）。如果 C# 命名空間也叫這個名字，
每次使用這些類別都會衝突。所以用資料夾和自動檢查來劃分界線。

## 執行流程

### 啟動時

`CrewWorkPrioritiesPlugin.Initialize`：

1. `Wiring.Connect` 把功能清單（`ModuleList`）交給引擎（`Modules`），並接好下層對上層的呼叫。
2. `Modules.PatchAll` 安裝每個功能的補丁。這個遊戲版本找不到某個原版方法時，只會略過那一個補丁，並在主控台說明。
3. 加入主控台指令（`cwp_status` 等）和回合開始時的處理。有測試旗標檔時，也會啟動測試通道。

所有模組載入後，`Config.Load` 讀取 `priorities.xml`，並建立物品目錄。

### 每回合開始

`Modules.ResetAll` 清掉每個功能記住的東西，接著相容性報告列出改到同一個原版方法的其他模組。
Lua 模組到這時才會裝好補丁，所以報告放在這裡。

### 遊戲進行中

```text
原版 AIObjectiveManager.SortObjectives       原版重新排序某個 bot 的工作時（每秒一次）
 ├─ Heartbeat（prefix）
 │   ├─ Config.PollForChanges                priorities.xml 存檔了？重新載入
 │   └─ Modules.Tick                         照 ModuleList 的順序呼叫每個功能，個別攔截錯誤
 │        TaskSpawner → SelfAid → PriorityRules → Armory → Gunnery → Husks → Escort → …
 └─ 原版依優先度排序
      └─ PriorityRules（AIObjective.CalculatePriority 的 postfix）、RepairRules、FirstAidRules……
```

- **順序很重要**：排在前面的功能先決定這個 bot 要做什麼，所以順序只由 `ModuleList.cs` 決定。兩個補丁改到同一個方法時，
  通常會明確寫出 `priority`。例外是 `AIObjectiveGoTo.Act`：`Travel` 必須排在 `Scooters` 前面，清單裡有註明。
- **每個 bot 都會呼叫一次這些函式。** 大多數其實是一次處理全船，約每秒一次（`Update()` 有自己的計時器）；參數有 bot 的才只處理那個 bot。
- **狀況**（`WorldState`）每秒更新一次，由第一個需要它的功能觸發。更新完會執行 `Refreshed`：先更新損管，再更新補洞安全（誰可以去補哪一間的破洞），然後是滅火班，最後是損管調度。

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
所以 CWP 安排的每一趟都經過 `Managed`。它知道這趟是為了什麼、有多重要，原因不存在時就會取消。這一趟怎麼結束的（完成、被打斷、被取代、
被更急的事搶先、逾時）看 `Managed.EndOf`；要把一趟從 bot 身上拿掉用 `Managed.Drop`，不要直接移除，結束的原因才不用猜。

**共用的主人（2.20.7）**：每個功能都會碰的東西各有一個主人，要問它，不要自己決定。bot 身上的東西：`CarryLedger`
（交給 bot 的東西用 `Claim` 宣告、用完 `Release`；沒人要的由順手整理收回）。東西該回哪裡：`Storage.HomeFor`。空罐、用完的東西去哪：
`Empties.Stow`。誰坐哪座砲塔：砲位規劃器（改派只能經過 `Gunnery.Move`）。誰是病人、誰危急：`Patients.KindOf`、`InCare`、`IsUrgent`
（不要自己看 `TeamID`；lint R12）。

**對話**：所有台詞都經過 `Speech.Say`，並標明類型（`Talk`）和主題（`Topic`）。它會處理重複、排隊，以及玩家設定的對話等級。

**設定**：每個功能的 `Settings.Load(SectionReader)` 讀取自己的元素。沒寫的用預設值，數字會限制在範圍內，
沒人讀取的屬性會當成打錯字回報；沒有任何功能登錄的元素也一樣。存檔後幾秒內會自動重新載入，並透過 `Config.Loaded`
讓 bot 重新安排工作。

**錯誤處理**有三道防線：

1. **定期呼叫的函式**：引擎會個別攔截每個功能的例外。`cwp_status` 會顯示次數；主控台會完整列出前三次，之後每 100 次列一次。
2. **補丁方法**：70 個中有 59 個會自己攔截例外（`ModLog.Error`），讓原版繼續執行。在補丁裡出錯，弄壞的是原版程式，
   不只是 CWP。其餘 11 個大多是只有幾行的簡單判斷。新寫的補丁都應該自己攔截。
3. **找不到原版方法**：只停用那一個補丁，`cwp_status` 會列出來。

**效能**：`Perf` 會量測每個功能和最忙的補丁，用 `cwp_perf` 查看每秒花費的時間和最長的一次。

## 下層呼叫上層

下層有時需要某個功能的資訊。這時下層會宣告一個有安全預設值的委派，由 `App/Wiring.cs` 接上。主要的是這些（全部在 `Wiring.cs`）：

| 宣告在 | 接到 | 原因 |
| --- | --- | --- |
| `Config.Loaded` | `TaskSpawner.Reset` | 設定更新後重新安排 bot 的工作 |
| `WorldState.Refreshed` | 先 `DamageControl.Refresh`，再 `SealGuard.Refresh`、`FireFighting.Refresh`，最後 `Dispatch.Refresh` | 都要依最新狀況計算，而且順序固定（補洞安全要損管的時鐘，損管調度的「封破洞」只派給補洞安全分到房間的人，滅火班看的是上一秒的損管指派） |
| `WorldState.StaysHostile` | `Husks.StaysHostile` | 昏迷的畫皮還會爬起來 |
| `Awareness.CareThreshold` | `Patients.CareThreshold` | 生命低於多少需要治療 |
| `Awareness.CaredPatient` | `Patients.KindOf`、`Passengers.Reported` | 哪些乘客、居民算船員知道的病人（2.20.7） |
| `HomeScope.CwpStationJob` | `Ownership`、`Refuel`、`Upkeep`、`Empties` 的 `OnTrip`／`OnStationJob` | CWP 自己進哨站的差事也算在 `stationhands` 裡 |
| `Speech.Replaced` | `Kills.Replaces` | 用我們的擊殺台詞取代原版的 |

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
| bot 選哪把武器 | `Combat/Armory`；辨識武器：`Foundation/Items/Weapons.cs` |
| 誰去砲塔、戰鬥崗位、BOSS 戰 | `Combat/Turrets`；誰坐哪座：`Gunnery.Planner.cs`（座位指派，純規則）、`Gunnery.Lead.cs`（領頭的敵人、「打得到」）、`Gunnery.Sector.cs`（值班的砲塔、第二砲手）、`Gunnery.Plan.cs`（戰鬥崗位）、`Gunnery.Fight.cs`（`Move`） |
| 砲塔掩護得到船外哪裡（射界、武器種類），決定船外有敵人時要不要把人留在船上 | `Combat/Turrets/FieldsOfFire*.cs` |
| 誰治療誰、先後順序 | `Medical/FirstAid`、`Medical/Triage` |
| 誰是病人、誰危急（船員、玩家、乘客、居民、任務要救的人） | `Medical/FirstAid/Patients.Kinds.cs`、`Patients.Urgency.cs`、`Patients.Mission.cs` |
| CPR、救命品先用、說明為什麼沒人救、救人任務的提醒、搶救中的醫官不去砲塔 | `Medical/FirstAid/Resuscitation*.cs`；預測裡的心跳停止：`Medical/Triage/Triage.Arrest.cs`；乘客開刀：`Medical/Surgery/Surgery.Outsiders.cs` |
| 誰病得重（不管生命多少，Neurotrauma 的生命徵象）、誰要停工 | `Medical/Triage/Triage.Neurotrauma.cs`（判斷）、`Medical/Casualty` |
| 醫官的健康掃描器和電池 | `Medical/Supplies/HealthScanner*.cs`、`Logistics/Recharge` |
| 醫官對全船說什麼（確診、醫療回報、缺的藥）、沒藥可給時待命 | `Medical/Briefing`（`MedBrief`、`AIObjectiveStandBy`）；單一病人那一行：`Medical/Knowledge/MedicalKnowledge.Brief.cs` |
| 自己船上的輻射來源（誰不進去、誰可以進去） | `Exploration/Hazards/Hazards.Aboard.cs`、`AIObjectiveLeaveHazard` |
| CWP 對 Neurotrauma 的假設（每回合核對） | `Medical/Neurotrauma/NtContract.cs`、`NtBridge.Probe` |
| 誰打傷誰（受傷紀錄、誤傷） | `Combat/Kills/InjuryLog.cs` |
| 船內同一隻敵人幾個 bot 開槍、人多的房間的射線規則 | `Combat/CloseCombat/CloseCombat.Shooters.cs`（配合 `Lanes`、`Risk`） |
| 病床、手術（Neurotrauma） | `Medical/Surgery`；資料：`medical.xml` 的 `<Station>`、`<Bed>`；誰送：`Surgery.Needs.cs`（`Decide`）、`Surgery.InPlace.cs`（先就地做什麼）；拖運：`AIObjectiveToBed`、`Surgery.Grip.cs`（照原版拖人的規則抓住病人、艙口、梯子）；開刀：`Surgery.Planner.cs`（做什麼）、`Surgery.Steps.cs`（步驟機）、`Surgery.Operate.cs`（誰做、門檻、接手縫合）、`Surgery.Operating.cs`（用物品、先裝好要裝的東西）、`AIObjectiveOperate`；資料：`<SurgeryRules>`、`<Open>`、`<Operation>`（`<Do loaded>`、`awake`） |
| 破洞、維修、反應爐 | `DamageControl` |
| 放哪根燃料棒（剩的先用、加在舊的旁邊）、把剩棒燒完、拿出來的收好 | `DamageControl/Reactor`：`ReactorFuel.Pick.cs`、`ReactorFuel.Burn.cs`（`WantsToBurn`）、`ReactorFuel.BurnUp.cs`、`ReactorFuel.Stow.cs` |
| 誰去補哪一間的破洞、去幾個人（房間裡或破洞外的敵人、每間房的名額、延後的壓載艙） | `DamageControl/SealGuard`（`SealGuard.Rules.cs`：純規則；在 `TaskSpawner.FixLeaksValidPostfix` 和 `RepairRules` 執行） |
| 焊槍搆不到的破洞（光束實際的距離、等水位、泡沫、從船外焊、告訴船員） | `DamageControl/Repairs`：`WeldReach.Rules.cs`（計算和選方法）、`WeldReach.cs`（告訴 bot 的可及距離）、`WeldReach.Verdicts.cs`（判定和擱置）、`AIObjectiveOutsideWeld`；焊了沒進展的：`WeldWatch` |
| 東西收在哪裡 | `Logistics/Storage`：`Storage.Plan.cs`（每類的主櫃）、`Storage.Home.cs`（`HomeFor`，所有收東西的路線都問它）、`Storage.Gather.cs`（集中）、`Storage.Refill.cs`（架子是不是真的會充） |
| bot 身上的東西是誰要的、順手整理收回什麼 | `Logistics/Equipment/CarryLedger*.cs`（記錄、宣告、無主的、騰出位子）；退路的原因：`Logistics/Storage/Tidy.Kept.cs`（`KeptWhy`）；鎖定的常備武器：`Combat/Armory/Sidearm.Lock.cs` |
| 用完的氧氣瓶、電池、燃料棒、燃料罐去哪（充、回收、空罐箱） | `Logistics/Empties`：`Empties.Plan.cs`（唯一的決定）、`Empties.Routine.cs`（日常）、`Empties.Bin.cs`、`Empties.Recycle.cs` |
| 家裡的保養：停靠整修、保養巡檢、哨站補貨 | `Logistics/Upkeep`；機器換燃料：`Logistics/Refuel`；整修接到原版維修的地方：`DamageControl/Repairs/RepairRules.Overhaul.cs` |
| 陪同：準備、跟隨、船外戰鬥 | `Escort/Objective`（各個階段）、`Escort/Order`（指令本身） |
| 沉船、遺跡、信標站 | `Exploration` |
| 門、卡住、回船路線 | `Navigation`；從沉船、遺跡回船：`Navigation/Return/Stranded.cs`；從水裡跟進遺跡：`Exploration/Travel/Travel.Outside.cs` |
| CWP 安排的一趟怎麼結束的 | `Work/Scheduling/Managed.Endings.cs`（`EndOf`、`Drop`） |
| bot 知道什麼 | `Crew/Awareness` |
| bot 說什麼 | `Crew/Speech`，以及說那句話的功能 |
| 某個設定 | 該功能的 `Settings` 類別，以及 `priorities.xml` 裡的說明 |
| 改了哪些原版方法 | 該功能的 `Register()`；完整清單在 `tools/patchlist.txt` |
| 測試情境 | `Dev/DevTest.Scenarios.cs`（清單）和其中註明的檔案 |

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
