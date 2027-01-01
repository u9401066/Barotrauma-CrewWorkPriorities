# 相容性說明

**模組更新比對（2.28.5）**。沿用「模組清單比對」開關（`SafetyFixes modlist`）。單人遊戲或伺服器首次啟動時，CWP 會在背景為各模組建立基準。之後重啟時，依版本與遊戲提供的雜湊略過未變動的模組。檔案雜湊缺失時重新讀取。若某個模組讀取失敗，會保留其上次基準並繼續處理其他模組。

CWP 只檢查遊戲已啟用的物品與病症 XML（`ItemFile` 和 `AfflictionsFile`）。`cwp_mods` 會提示哪些功能可能受物品、配方或醫療效果變動影響。請進遊戲驗證是否真的衝突。這項檢查不執行或推斷腳本行為，也不會自動修補模組。

在單人遊戲或伺服器的 `ModConfigs/CrewWorkPriorities/` 下，`mods/impact/` 儲存基準，`reports/mod-impact.txt` 列出本次結果。只有偵測到異動，才會更新 `reports/mod-impact-last.txt`。

**[支援範圍圖](../workshop/mod-support.png)** 列出各模組啟用時才套用的規則。部分規則只協助船員排除不適用的治療。EK 3.4 的雷射步槍仍可由玩家操作，也可用於戰鬥。Crew Initiative 3.2.1 啟用時，CWP 只查詢人員預留與派工狀態。兩者仍可能同時派人急救、收納或移動個人配裝。

**2.28.4 裝備比較**。需要用戶端啟用 LuaCs C#。只讀取目前載入的物品資料，不依賴其他預覽模組。無法對齊部位或單位時不計差值。腳本、天賦或臨時狀態可能改變實際效果。若其他提示視窗重疊，可在單人設定「後勤」關閉裝備比較。

[English](COMPATIBILITY.md)

## 2.28.1 的背包相容性

可手動取用、供醫療或手術器械使用的小包可直接放在主欄或放入背包一層。隱藏格、自動注射與武器供彈不參加整理。
多人遊戲建議主機與客戶端一同更新以顯示請示。

## 需求

| | 版本 |
| --- | --- |
| Barotrauma | 1.15.x（開發與檢查版本 1.15.40.0；更早 1.15.33.2、1.15.34.1） |
| Lua For Barotrauma（LuaCs） | 外掛版 1.0.12x（檢查版本 1.0.125），允許執行 C#（`CsRunPolicy` = `Enabled`） |

LuaCs 在遊戲啟動時用它自帶的遊戲參考編譯 CWP。遊戲或 LuaCs 更新後，CWP 沒載入時主控台會出現
`Package Error: Crew Work Priorities: Compilation failed`；只有某個補丁目標改名時是 `[CWP] 找不到 X.Y`（只停用那一部分）。

## CWP 怎麼保持相容

**CWP 在哪裡碰到遊戲和其他模組？每個接觸點由誰回報？**

```mermaid
flowchart LR
    subgraph V["Barotrauma（原版）"]
        VM["98 個遊戲方法"]
        VC["物品、病症、<br/>指令、潛艇"]
    end
    subgraph C["CWP（伺服器或單人遊戲）"]
        CP["伺服器 101 個補丁<br/>客戶端 104 個補丁<br/>（tools/patchlist.txt）"]
        CR["依功能辨識：<br/>ItemCatalog、Weapons、medical.xml"]
        CI["認得的模組一張表：<br/>Integrations/（模組）/integration.xml，<br/>每個一個開關，auto 或 off"]
        CC["相容性報告：<br/>[CWP 相容]、cwp_compat"]
    end
    subgraph M["其他模組"]
        NT["Neurotrauma<br/>（程式轉接，用反射讀它的外掛）"]
        EA["Enhanced Armaments"]
        HW["HaloWeapons<br/>（UNSC 止血泡沫：只用在自己身上）"]
        HH["Home & Harbor（DLC）：<br/>Team2 的攻擊船"]
        OM["其他 C# 和 Lua 模組"]
    end
    CP --> VM
    CR --> VC
    CI --> NT
    CI --> EA
    CI --> HW
    CI --> HH
    OM -->|"改到同一個方法"| VM
    OM -.->|"跳過原版：照 Compat.Skips 的規則"| CP
    OM -.->|"重疊，第一回合開始時"| CC
    NT -.->|"每回合一行版本檢查"| CC
    CI -.->|"[CWP 整合] 每個一行、修了什麼和「未修」"| CC
```

- **不覆寫任何內容。** CWP 只新增四個指令（陪同出艙、搬回船上、採礦、探索工作）和文字，2.21.0 起還有 `Texts/Lines/` 裡自己的 bot 台詞
  （只有 `cwpline.*` 標籤），不覆寫物品、狀態、職業、角色，跟內容類模組不會有 XML 衝突。
- **依功能辨識模組內容，不靠名稱。** 武器看元件和彈藥需求（照原版的讀法，`tags=` 也讀）、藥品看治療資料、潛水裝和氧氣瓶看標籤、
  櫃子看裝什麼和放在哪、出口看門和開口。`cwp_catalog` 會輸出每個物品被歸成什麼；辨識錯的武器用 `priorities.xml` 的 `<Weapon>` 修正。
  每個部分的細節和哪些不是自動的：[其他模組的物品](MOD-ITEMS.zh-TW.md)。
- **只改行為，補丁彼此隔離。** 伺服器用 101 個補丁修改 98 個方法，客戶端用 104 個補丁修改 101 個方法（2.27.0，`tools/patchlist.txt`），幾乎都只針對 bot 行為（工作優先度與條件、戰鬥、急救、移動、收納）。
  某個功能出錯會被記錄下來，不影響其他功能；某個原版方法不存在了只停用那一個補丁。
- **只在伺服器端執行。** 全部在模擬 bot 的那一端（伺服器或單人遊戲）；只在用戶端的模組（畫面、HUD、效能外掛）碰不到它。
- **每個功能都能關**（該段 `enabled="false"`），跟別的模組打架時可以只關那一部分。
- **相容性報告。** `cwp_compat` 列出改到同一個方法的其他模組（C# 和 Lua；`[CWP 相容] CWP 改了 N 個原版方法；…`）；第一回合開始後紀錄檔裡也有，F3 只有一行數量。
  2.26.0 起也列出「CWP 開始預先編譯後才被改的小方法」：CWP 可能看不到那個改動，`<RuntimeFixes warmup="false">` 可以退回。
  載入時就裝好補丁的模組不受影響。
- **存檔裡留下什麼。** 只有物品標籤：`cwphome:`（每類的主櫃）、`cwpemptybin`、`cwpplayerplaced`，以及 2.21.0 起的 `cwporigin_station`／`cwporigin_sub`
  （離港時還放錯邊的哨站氧氣瓶；`<Empties origintags="false">` 就不寫）。原版會忽略不認得的標籤。性格特質只讀不寫；心智、租約、工作板每回合都從空的開始。

### 各種玩法（2.25.1）

| 玩法 | CWP |
| --- | --- |
| 單人戰役、多人戰役、任務、沙盒 | 開；聊天指令（`!拿 鋼 5`、`!語言`、`Brady; 拿 鋼`）在單人遊戲也能用，回答在聊天框 |
| PvP、教學 | 那一回合關著，不管設定怎麼寫：bot、物品和指令選單都是原版的。主控台說一次；下一回合換成別的模式就恢復。 |
| 潛艇編輯器的測試 | 開，可以帶船員試船；在那裡學到的東西不寫檔（路線記憶、模組清單） |
| 沒有房主的專用伺服器 | 開；有全部權限的玩家可以改設定，用視窗或 `cwp_config` |

### 遊戲、LuaCs 或模組更新後

**遊戲、LuaCs 或模組更新後，要依序看什麼？什麼時候停下來？**

```mermaid
flowchart TD
    U["遊戲、LuaCs 或某個模組更新了"] --> L{"CWP 有載入嗎？"}
    L -->|"Package Error: Crew Work Priorities:<br/>Compilation failed"| X["停：CWP 整個都沒跑。<br/>玩家：回報，等 CWP 更新。<br/>維護者：publicize.ps1、手動跑 check-all.ps1，<br/>修正那個呼叫（Compat）"]
    L -->|"有"| B["載入時一行：[CWP] … 已載入：…｜綁定 N/N"]
    B -->|"綠色"| R
    B -->|"紅色：[CWP 相容] 紅：…（找不到）→ 停用：…<br/>或 [CWP] 找不到 X.Y"| P["只停用那一部分；<br/>記下那一行寫的名字"]
    P --> R["第一回合開始，一行：[CWP 相容] 你的模組 N 個…共用 N 個原版方法，<br/>已知問題各一行 [CWP 相容]；清單在紀錄檔"]
    R --> C["cwp_mods：每個模組怎麼照顧；<br/>cwp_compat：修正和「未修」、被跳過的方法"]
    C --> D{"bot 在某個模組旁邊行為不對？"}
    D -->|"沒有"| OK["照常玩"]
    D -->|"有"| F["關掉其中一邊：該功能 enabled=false，<br/>或那個模組的 Integrations 開關；附紀錄回報"]
```

### 2.21.0 新增或改變的補丁

補丁數變成 112 個，方法仍是 86 個：兩個新補丁都加在 CWP 原本就有補丁的方法上。

| 方法 | CWP 類別 | 做什麼 | 同一個方法上還有 |
| --- | --- | --- | --- |
| `AIObjectiveManager.SetOrder` prefix／postfix | `Minds` | 帶性格的命令回話：只有 CWP 的台詞現在說得出來時才壓掉原版那句；命令和它的工作目標不動，一定只回一句 | `Escort` 的 prefix／postfix（解除陪同） |
| `Turret.CrewAIOperate` prefix／postfix／finalizer，排在 `Last`（**2.22.2 已移除**，M2） | `TurretReach` | 遠距開火：被標記的砲塔只在那一次呼叫把 `AIRange` 拉長到砲彈射程，postfix 和 finalizer 都會改回（原版出錯也一樣）；每次拉長前先記下原本的值，所以別的模組改過的 `AIRange` 不會被蓋掉 | `TurretAmmo` 的 prefix（`First`）、`Gunnery` 的掃描（`Middle`） |
| `AIObjective.CalculatePriority` postfix（原有） | `PriorityRules` | 最後交給 `Executor.Adjust`：工作板的租約調整規則算出的值，不碰命令，不會到 60 以上 | – |
| `AIObjectiveFixLeaks`、`AIObjectiveRepairItems`、`AIObjectiveExtinguishFires`、`AIObjectiveCleanupItems`（現在也讀 `character`）的 `IsValidTarget` postfix，以及 `AIObjectiveRescueAll` 的兩個 postfix（原有） | `TaskSpawner`、`RepairRules`、`FireSafety`、`FloorSweep`、`FirstAidRules`、`NeurotraumaCare` | 燃料留守的人，原版的迴圈不會挑栓繩範圍外的目標（有生命時鐘的病人例外） | – |

要注意的是同樣在 `CrewAIOperate` 裡改 `AIRange`、或自己回答命令的模組；相容性報告會列出它。

### 2.21.3：AIObjectiveCombat 上的四個新補丁（2.22.2 已移除）

2.22.2 拿掉了這四個補丁和 `<CombatFixes>` 的近戰協同（M1：原版自己會處理）；下面的說明留給舊版參考。

2.21.3 有 90 個方法上的 116 個補丁（`tools/patchlist.txt`；2.21.2 是 86 個方法上的 112 個）。新的四個都是開火協同的（`<CombatFixes>`），都在
`AIObjectiveCombat` 上：`Attack`（postfix：記下原版自己的射線測試擋下的射擊）、`Act`（prefix：退開的 bot 對那個敵人的戰鬥改成撤退；除了傷兵撤退之外唯一會改 `Mode` 的地方）、
`Engage`（prefix：後退或繞門時取代它；postfix：守距時跟隨不靠太近）、`GetPriority`（postfix，最後執行（`Patcher.Last`）：轉目標的射手，迎戰迴圈裡被擋目標的優先度減半）。
別的戰鬥 AI 模組若也補 `AIObjectiveCombat`（模式、選武器、移動或優先度），可能會互相影響：一起用時戰鬥不對勁，先關掉那一部分的功能開關（`<CombatFixes>` 還沒退役的屬性），
或用 `cwp_board off <種類>`、`<Board mode="off">` 把那一種交給原版比較（2.22.9 退役的設定一律開，`cwp_board legacy` 已退役）。另一個和原版新的接觸不是補丁：bot 拿著租約時，
CWP 訂閱那個目標自己的 `Selected`、`Deselected`、`Completed`、`Abandoned` 事件（2.22.9 起一律開，`<HandoverFixes selected>` 已退役；原版觸發後會把訂閱清掉，
所以 CWP 每秒在原版迴圈之外重新掛上）。處理函式只寫欄位。別的模組若在 CWP 的目標上觸發或清掉這些事件，租約會提早或延後結束；
`<Board mode="off">` 時工作板沒有租約，也就不訂閱。存檔裡唯一新的東西是回合結束時 bot 還穿著的戰備護甲上的物品標記 `cwpcombatgear`。

### 2.22.2：補丁變少、被跳過的原版、模組轉接、settings.xml

- **88 個方法上的 90 個補丁**（2.22.6.1 加了 `AIObjectiveChargeBatteries.IsValidTarget`，`<ShipFixes fuelgens>`；2.22.2 的工作把 124 個減到 98 個；2.22.6 再減到 89 個：`AIObjectiveRescue` 上 CWP 的 13 個補丁合成每個方法一個，`Item.ApplyTreatment` 的 4 個合成 2 個，模組「醫療補丁」）：M1 拿掉 2.21.3 在 `AIObjectiveCombat` 上的補丁（`Attack`、`Act`、`Engage`、`GetPriority`），
  M2 拿掉遠距開火（`<FarFire>`，`Turret.CrewAIOperate` 拉長 `AIRange`），M3 只留一個選武器的 postfix 和一個砲塔政策 prefix（`Gunnery.TurretPolicyPrefix`），
  M4 把同一個方法上的補丁合併（`IndoorsSteeringManager.GetNodePenalty` 5 → 1、`HumanAIController.Update` 3 → 1、`Inventory.PutItem` 一個放東西的觀察者）。
  戰鬥 AI 模組在 `AIObjectiveCombat` 裡只會碰到 CWP 的開火判斷（`UseWeapon` prefix）。
- **別的模組跳過原版**（`<SafetyFixes skippedoriginal>`）：CWP 掛在共用方法上的 postfix 會讀 HarmonyX 的 `__runOriginal`。別的模組的 prefix 跳過原版方法時，
  CWP 依方法計數，照一張政策表處理（`Foundation/Compatibility/Compat.Skips.cs`）：大多數照舊，「守門」的 postfix 只會收窄、不記錄沒發生的事（沒放進去的放東西）。
  回合報告的 `[CWP 相容]` 那行會列出方法。
- **其他模組**（`<Integrations>`，一個模組一個開關）：見下面「CWP 認得的模組」。`cwp_compat` 列出每個轉接的修正和沒修的（「未修」）。
- **你的設定**放在 `ModConfigs/CrewWorkPriorities/settings.xml`，蓋在模組附的 `priorities.xml` 上（`cwp_config`）；更新模組不會再蓋掉。
- **模組安全**（`<SafetyFixes>`）：CWP 開伺服器時記下啟用的模組，上次有、這次沒有的會點名；存檔裡模組沒載入的物品會列出，並先把存檔備份到 `ModConfigs/CrewWorkPriorities/backups`。

### CWP 認得的模組（2.27.0）

一張表，一個模組一列：`CrewWorkPriorities/Integrations/<模組>/integration.xml`。先照**工坊編號**找（改了名字也找得到），再照 DLC 編號，再照名字；
Neurotrauma 還會照它的程式找，所以換了名字的本機複本也行。**預設自動：**模組有啟用，它的功能就開；沒有啟用就什麼都不做、不花成本、也不說話。
`<Integrations>` 每個模組一個字，`auto` 或 `off`；舊設定檔的 `true`、`false` 照樣當成這兩個。Enhanced Immersion 和 Global Darkness 的開關
在 2.27.0 拿掉了：它們從來沒有作用。

**在設定視窗的「你的模組」分頁看得到：**找到哪些、版本、CWP 為它做什麼、開關、知道會出的問題。設定需要的模組沒裝時是灰的，寫著需要哪一個
（「需要 Neurotrauma」）。**加入別人的伺服器？**這一頁列的是伺服器的模組，因為船員由伺服器指揮；說明文字是你自己那份 CWP 的。其他模組在那裡用
一行數字帶過，`cwp_mods` 逐一列出怎麼照顧（也寫到 `reports/mods.txt`）。

「照哪一版寫」是讀資料時的版本（Ref R8、R14、R88、R143、R280）；你的比較新時，那一頁會說。

| 模組 | 開關 | 工坊／DLC 編號 | 照哪一版寫 | CWP 從它得到什麼、替它做什麼 |
| --- | --- | --- | --- | --- |
| Neurotrauma | `neurotrauma` | 3744761298 | 2.1.0 | 它的傷病、血型、器官和手術（來自它自己的程式）、醫療包、病名別名 |
| Enhanced Armaments | `enhancedarmaments` | 2764968387 | 1.46 | 醫療包；護甲、武器、彈藥的角色；一把武器的分級 |
| HaloWeapons | `haloweapons` | 2613399046 | 1.2 | 物品角色；`hemostaticfoam` 只對自己用 |
| Home & Harbor (DLC) | `homeandharbor` | 3714450 | – | 自己的哨站：居民的機器和害蟲、裝置目錄、蓋模組和哨站要什麼（一直都認），通風口蟲巢和會長巢的髒房間（跟著開關；用反射讀，成員改了就印一行紅字並關掉那一部分） |
| Deep Sea Warfare | `deepseawarfare` | 3147664299 | 1.1.41 | 醫療包 |
| Artifacts and Ruins Enhanced | `artifactsandruins` | 3218219821 | 1.0.20 | 醫療包 |
| EK Mods - Definitive Edition | `ekmods` | 3454053631 | 2.6.10 | 醫療包 |
| Improved Husks | `improvedhusks` | 2085783214 | 1.0.121 | 醫療包 |
| Barotraumatic | `barotraumatic` | 2518816103 | 1.0.283 | 醫療包 |
| NT Medical Records | `ntrecords` | 3843082391 | 1.4.1 | 醫療包 |
| NTCS Mission Expansion | `ntmissions` | 3835893756 | 0.3.0 | 醫療包 |
| NTCS Gene Adaptation | `ntgenes` | 3774500993 | 1.5.0 | 醫療包 |
| Real Sonar | `realsonar` | 2936760984 | 2.1.1 | 只辨認已啟用套件的一般與定向聲納脈衝。`off` 恢復原本的爆炸判定。聲音、受傷與暈眩照原模組運作。 |
| Enhanced Immersion | – | 2968896556 | 1.0.27 | 只認出 |
| Complete Global Darkness | – | 2874526487 | 1.0.6 | 只認出 |

**關掉**的意思：不讀它的醫療包、它的物品沒有角色、沒有武器分級；只有絕不能用在人身上的東西（醫療包的 `<Avoid>`，例如會當場爆炸的火藥）
照樣不用。**Neurotrauma** 只少了病名別名：它的程式對人做的事照樣認得（手術、血型、骨折、
器官、意識），醫療包也照讀。要在 Neurotrauma 下停掉 CWP 的醫療，用 `<Medical enabled>`、`<Surgery enabled>`、`<BloodBank enabled>` 和 profile 的
`firstaid`。

**知道會出的問題**（同一張表的列；CWP 沒有為它做什麼的模組在 `Integrations/neighbours.xml`）。每次開遊戲在第一回合的主控台說一次，
`<Facts neighbours="false">` 就不說；分頁上都會寫。CWP 絕不替你關掉別的模組。

| 模組 | 到哪一版 | 會怎樣 | 依據 |
| --- | --- | --- | --- |
| More Informative Descriptions 3647060108 | 0.0.89 | 每 2 秒印一行 | 玩過的客戶端紀錄 |
| Complete Global Darkness 2874526487 | 1.0.6 | 它的程式在這版遊戲編不過；房間照樣變暗 | 每一份客戶端紀錄 |
| NT Medical Records 3843082391 | 1.4.1 | 只有戰役會嘗試存檔，重啟後可能找不到病歷 | 請先核對 ModConfigs/MedicalRecords 的戰役 JSON 檔。沙盒與任務模式不存檔 |
| Quality Ammo Boxes LUA 2954460511 | 1.1.2 | 每做一箱彈藥印一行紅字，箱子照樣做好 | 遊玩時看到 |
| Advanced AI 3822006749、Crew Initiative 3852883015、Crew Mining 3850406123、Improved Bots 3852045630、PathFinding Overhaul 3853853786、NTCS Bot AI Support 3853158818、Smarter Bot AI 3343911734 和分支、AI NPCs 3074046183、AICRew 3850056821 | – | 指揮同一批 bot；也會用伺服器訊息告訴房主 | 它們的工坊頁面 |
| Enhanced Reactors: Reactor Management 3354732876、Hazardous Reactors 2547888957 | – | 作者說 bot 顧不了那個反應爐 | 它們的工坊頁面 |

### 2.27.0：玩家自己的主控台

`<RuntimeFixes quietf3>`（預設關）在遊戲本體私有的 `DebugConsole.AddMessage` 上放一個前置補丁（`App/Settings/QuietConsole.cs`）：重複的行、模組的一般通知不進
F3 的清單，只計數。只有那個清單少了它：遊戲自己的 `ConsoleLogs`、它的訊息列表（當機報告、`dumptofile`）和每個 `MessageHandler` 監聽者都照樣收到，CWP 也全部寫進
`logs/console_cl_*.log`（伺服器：`console_sv_*.log`）。錯誤和橘色的行第一次一定顯示，一分鐘後再來會附上次數再顯示；警告到你打開 F3 看過一次為止
（`logs/console_seen.txt`，刪掉就全部再出現一次）；輸入指令後 30 秒內、以及 F3 一直開著的時候，全部顯示。模組作者要找自己印的東西：`cwp_log f3`。
檔案寫不進去時（磁碟滿了），F3 什麼都不收，恢復每一行都顯示。
設定關著時，補丁第一個判斷就返回，也不寫檔。

### 2.27.0：在物品做出來之前修好定義

回合的物品出現之前（`RoundGate.Check`，每次載入一次），CWP 在記憶體裡修好其他模組的定義（`Foundation/Compatibility/ContentFixes.Source.cs`），伺服器和每個有裝 CWP 的
用戶端都做。只改屬性，不增減任何元素，也不改檔案；CWP 卸載或不插手的模式會改回原樣。

| 改什麼 | 什麼時候 | 遊戲的行為 |
| --- | --- | --- |
| 防護把病症名稱寫在類型欄，或反過來 | `<ContentFixes wearables>`（開），2.27.0 以前是在做好的物品上修 | 防護照作者的意思作用，每件物品一行的警告消失 |
| 有使用目標的效果上的 `tags`，改寫成 `statuseffecttags` 和 `settags` | `<RuntimeFixes quietf3>` | 一樣：遊戲本來就這樣解讀 |
| 效果裡的音效上的 `type`（用戶端） | `<RuntimeFixes quietf3>` | 一樣：遊戲不看它 |

## 測試過的環境

2.27.1 的重傷情境使用 NT CS 2.1.2、LuaCs 1.0.125、EK Mods、Deep Sea Warfare、HaloWeapons、Enhanced Armaments 與其 NTCS 補丁。從助手倒下開始追蹤送件、供氧、治療與轉送。測試的 AutoPulse 使用普通電池。加入其他裝備包、玩家接手與實際戰役都可能改變結果。

- NT CS 2.1.2 的 XML/Afflictions/Surgical.xml 第 5–20 行規定切口會讓 NPC 定期暈眩。只有切口仍開著、來源相同、無攻擊且傷害為零、效果只有強度 1 的暈眩時，才略過誤傷計數。換人縫合不改變切口來源。出血、休克、攻擊和混合傷害仍要處理。
- Enhanced Armaments NTCS Patch 2.1.1 的 Medical/drugoverrides.xml 第 203–249 行列出濃縮針劑需要醫療 75，成功仍會造成燒傷。CWP 只讓照護者考慮使用，血壓超過 110 不用，治療失血或缺氧血症時達 40 才評估。這些門檻由 CWP 設定。EA 整合和神效劑保護都須啟用，補丁停用或由其他套件覆寫時不套用。
- Medkits Assorted 1.2.0 的客戶端可顯示 NT 手術按鈕。[NT 多人伺服器](https://github.com/LukakoE00/Neurotrauma-CS/blob/494a26c37927303d8e7223c1ca8709b1fc3fe942/ServerProject/ServerSource/InitializationServerside.cs#L54-L70)仍會檢查必要物品。請備妥實體工具或 NT 手術包，縫線另備。

開發和遊玩時啟用約 70 個模組，包括：Enhanced Armaments、DynamicEuropa、More Content for Europa、Barotraumatic、
EK Mods - Definitive Edition、Improved Husks、Artifacts and Ruins Enhanced、Medkits Assorted、Movable and Sellable Wrecks、
Deep Sea Warfare、Better Exosuit、Soundproof Walls、Press-R-to-Reload、HealthTimer、PerformanceEnhancement，以及多個潛艇包
（K-01 Nautilus、K-02 Cataphract、Barreleye…）。PerformanceEnhancement 0.89.7 與 CWP 都掛接用戶端的
`Ragdoll.UpdateRagdoll` 和 `GUI.TogglePauseMenu`。後者會新增選單控制項，宜在單人遊戲核對。

| 模組 | 結果 |
| --- | --- |
| Enhanced Armaments | 2.8.0 起正確讀取 `tags=` 寫法的彈藥；選武器會看彈藥量。它的背心和戰術背心（也能雙手拿著、只能穿外衣格、沒有 `Any` 格）只在 2.21.3 的戰備換裝時照穿的位置評分；平時換裝照舊不碰，所以為了打仗穿上的背心由戰備換裝換回，下一回合也會接著換回（物品標記 `cwpcombatgear`）。它的 `cbrnsuit` 防護要密封面罩加防護服或三格的全身裝，所以 2.21.3 不為輻射或 Ignis Latex 換防護裝。從它的 XML（工作坊 2764968387）核對，沒在遊戲裡看過。 |
| Home & Harbor（DLC） | 攻擊艇（「債台高築」的債主、聯盟和分離派的攻擊）的船員是 Team2，原版的 `IsOnPlayerTeam` 把它算成玩家隊；2.21.2 起 CWP 改問 `OnOurTeam()`（主艦那一隊），所以他們是敵人：開火協同裡是有武器的敵人，值班和砲塔看得到的威脅。2.21.3 的戰備換裝要等這種船的船員成為追蹤中的接觸，接近時才會先換；30 公尺內有敵人卻沒人追蹤的船會回報（【戰備】「敵船沒被追蹤到」，監看 M-B10）。還沒在回合裡看過。 |
| Improved Husks | 覆寫了 `huskinfection`；CWP 的畫皮邏輯靠名稱與抗性運作，不受影響。 |
| Medkits Assorted | 它的醫療包放得進口袋；CWP 的口袋邏輯適用任何容器。 |
| PerformanceEnhancement | 只在用戶端執行。若提示 LuaCs 也掛接 `MapEntity.UpdateAll`，將 `clientMapEntityUpdateInterval` 設為 1，可能增加 CPU 負載。單人遊戲請保留畫面外角色更新。 |

## 換潛艇

CWP 每回合開始時讀取潛艇的實際配置，不靠固定名稱，原版和工作坊的潛艇用法一樣：

- **收納分區**：依房間名稱、櫃子標籤和房間裡的設備（醫療、工程、主控、出入口、軍械、貨艙）判斷。
  開局主控台的「[CWP 收納] 分區：…」會寫出這艘船怎麼分；`cwp_storage` 列出每個櫃子。每類東西在每一處有一個主櫃（`cwphome:` 標籤，跟著存檔；打開櫃子說 `!櫃子 武器`，或用 `cwp_storage home` 可以改），
  工作檯旁一個一般櫃子是空罐箱（`<Empties bin>`）。
- **砲塔**：連同潛望鏡（控制台）、裝填器、射界一起掃描（每 10 秒重掃）；值班和戰鬥崗位用船上有的砲塔。
- **出口**：有按鈕可以開的通海門和艙口（按鈕接在氣閘另一扇門上的也算）、月池、敞開的豎井。對接口的艙門不算：只有對接才會打開。
- 反應爐、水泵、製氧機、潛水衣櫃都依元件辨識，不看名稱。
- 和你的船對接、同一隊的船（接駁艇、無人機）在收納和砲塔上算在同一艘；它們留著自己的一份東西，收得下潛水衣的運貨艇也一樣（`<StockFixes craftset>`）。

2.10.0 在專用伺服器測過 K-01 Nautilus（工作坊）、Humpback、Typhon：自我測試都是 35/35，分區和砲塔值班正常。

會因船而異的地方：
- 潛水衣櫃很少的船，潛水服會留在地上；地板巡查的報告會列出沒有櫃子放得下的東西。
- 沒有連接控制台的砲塔 bot 不會操作（原版也一樣）。
- 戰鬥崗位要等已知敵人進到某座砲塔的射程才啟動；小船、短射程砲塔會比大船晚一點開始，這是設計。

## 會造成麻煩的模組

- **More Informative Descriptions**（3647060108）：沒寫完；它一直等一個不會載入的設定，每 2 秒印一次「Конфиг еще не готов, ждем еще 2 секунды...」
  （一場就 2500 行），功能還要 Neurotrauma。不是和 CWP 衝突，但會淹沒 CWP 寫進主控台的紀錄，建議停用。

## 沒測過／限制

- **Neurotrauma** 等醫療大改：CWP 的急救照遊戲的治療資料判斷；換成另一套醫療系統時，bot 的治療可能不如該模組自己的 AI。
  需要時在 profile 關掉非醫師的急救（`firstaid="false"`）。物品資料以外、CWP 對醫療模組知道的東西寫在 `medical.xml`，
  每個模組一段：Neurotrauma CS，以及它的 add-on NT Medical Records、NTCS Mission Expansion、NTCS Gene Adaptation
  （只在模組啟用時讀；`cwp_medical` 會列出讀到的內容和寫錯的 ID）。裝了 Neurotrauma 時船上做不出血袋，
  醫官還會維持海上血庫（`<BloodBank>`）：從健康的 bot 船員抽血（絕不抽玩家；客運乘客只在緊急時），捐血者抽掉的血不會被輸回去。
  沒裝 Neurotrauma 時它什麼都不做。
  已依 **Neurotrauma CS 2.0.18** 核對（2.20.1；之前是 2.0.13、2.0.14h1）。CWP 用反射讀 Neurotrauma 的外掛、用 ID 指它的病症和物品，
  所以每回合開始都會核對一次並印 `[CWP 相容] Neurotrauma <版本>：…`：都在就一行綠字，少了成員或 ID 就每項一行紅字並說影響，
  裝的版本比核對過的新也會提醒。2.0.18 對 CWP 的變化：心包填塞由引流清除（`NT_OpenCloseTamponade` 開著才是撐開後縫合）、
  出血換成失血的速度剩一半（原版自己的那一份被跳過）、多兩個預設關閉的設定。輻射病、癲癇、健康掃描器都沒變。
- **放在容器裡照樣放輻射的物品**（EK Mods 的 Incendium Fuel Rod：1.25 公尺內每秒 +2，一直都有）：裝了 Neurotrauma 時這種輻射不會自己退。
  CWP 會在有人被照到後找出船上這種物品、說在哪裡、讓 bot 不靠近（`<Hazards aboard>`），但只有你能處理掉它：拆解或丟出船外。
- **其他改 bot AI 的模組**（改工作優先度、跟隨、戰鬥的）可能搶同一個決定；相容性報告會列出它們，關掉其中一邊重疊的功能。
- bot 台詞有英文、繁體中文、簡體中文、日文、俄文（2.24.0），每位玩家看到自己的語言；遊戲是其他語言時用英文。後三種還沒有母語者看過。
  F3 的問題和重點行有英文和中文，大部分細節行和 `cwp_` 指令的輸出是繁體中文。
- 2.21.0 的工作板、性格、燃料留守、遠距開火、CPR 跑腿，和 2.21.3 的修正，都還沒在遊戲裡跑過。和別的模組衝突時，關掉那個功能的開關（2.22.9 起關掉就是原版），或用 `cwp_board off <種類>` 把工作板的那一種交給原版；已經沒有回到 2.20.7 的方法。
- （2.21.3 在 `AIObjectiveCombat` 上的開火協同補丁 2.22.2 已經拿掉；`UseWeapon` 的開火判斷還在。）
- 2.21.3 的戰備換裝用傷害修正、速度和技能效果判斷模組的護甲：詛咒的、全身加起來比 `combatslow` 慢的不選，多部位的全身裝不碰，效果隨耐久變的照耐久打折，
  上鎖的護甲櫃跳過。`cwp_board check` 的 `[CWP 裝備] 評分掃描` 那一行列出你的模組每件穿戴物怎麼分類。
- 2.21.3 火的時鐘從內容認出「在火裡會爆」的物品（有 `OnFire` 狀態效果而且帶 `Explosion`），所以模組的爆裂物照原版的寫法就算得到；
  `cwp_board check` 用焊接燃料罐和氧氣瓶核對一次。
- 探索（2.14.0）只在沒有玩家連線的伺服器上測過一座沉船、一座信標站和一座遺跡；敵對站點、Thalamus、自動砲塔和真實玩家都還沒測，
  細節見更新紀錄。
- 砲塔：CWP 讓值班和砲手坐在打得到威脅的砲塔，但目標還是原版自己選。CWP 的砲手只在原版的 AI 射程（35 公尺）內開火
  （2.21 的遠距開火 `<FarFire>` 在 2.22.2 拿掉了）。
- 殘骸裡只有放在地上的東西能下「搬回船上」（櫃子裡的東西無法在場景中點選）。

## 回報問題

請附上當局的主控台紀錄（`Barotrauma/ConsoleLogs/DebugConsoleLog_*.txt`；自己開伺服器時是 `Server` 那份）、`cwp_compat` 的輸出和模組清單。
2.21.3 起，一回合的 `[CWP 回合]`（開始一行、結束一段報告）、`[CWP RESULT]` 和那回合的 `[CWP 稽核]` 通常就夠開始查了。
