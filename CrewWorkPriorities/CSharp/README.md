# Crew Work Priorities：程式結構

LuaCs 會把 `CSharp/Shared` 底下（含子資料夾）所有 `.cs` 編成同一個組件，伺服器與單人遊戲都跑同一份；
所有類別都在 `CrewWorkPriorities` 命名空間，搬資料夾不影響程式。設定與中文說明在 `../priorities.xml`，
主控台指令（`cwp_status`、`cwp_compat`…）在 `../Lua/Autorun/crewworkpriorities.lua`。

## 資料夾

| 資料夾 | 內容 |
| --- | --- |
| `Core/` | 外掛進入點（Plugin）、功能清單與補丁安裝（Modules）、設定讀取（Config、Settings、Profiles）、原版優先度與急救補丁總入口（Patches）、版本相容（Compat）、相容性報告（CompatReport）、受管理工作佇列（Managed）、世界狀態（WorldState）、感知（Awareness）、對話（Speech）、報告與事件紀錄（Reports、Incidents）、補位與補貨排程（TaskSpawner）、物品目錄（ItemCatalog）、協作（Teamwork）、效能量測（Perf）、向隊友借用（Lending） |
| `Combat/` | 登艦配槍（Armory）、武器辨識（Weapons）、常備武器（Sidearm）、砲塔值班與戰鬥崗位（Gunnery）、砲塔送彈與彈藥庫存（TurretAmmo、AmmoStock）、近身混戰（CloseCombat、RescueFight）、戰備水密門（BattleDoors）、畫皮（Husks、HuskMeds）、擊殺歡呼（Kills） |
| `Medical/` | 傷兵後送（Casualty）、危急自救（SelfAid）、同伴互助（BuddyAid）、後排救護（RearAid）、出艙救援（OutsideRescue；拖人的物理）、乘客照護（Passengers）、傷勢預測（Triage） |
| `DamageControl/` | 損管與反應爐（DamageControl）、燃料管理（ReactorFuel）、關門隔艙（DoorControl）、滅火班（FireFighting）、滅火器整備（Extinguishers）、泡沫手榴彈（FoamGrenades） |
| `Logistics/` | 分區收納（Storage）、身上雜物（Tidy）、地板巡查（FloorSweep）、口袋（Pockets）、換裝（Outfit）、充電換氣（Recharge）、潛水裝（DivingGear）、出港前整備（Readiness）、出航安全檢查（Departure）、珍貴工具（Precious）、潛水裝的挑選（SuitChoice）、維修工具（Toolkit） |
| `Escort/` | 陪同出艙指令（Escort；目標拆成 EscortObjective.cs / .Field.cs / .Kit.cs / .Act.cs / .Space.cs：空位、讓開射線、推進器）、共用子工作（EscortTasks：到達、出船、採礦、交物品）、搬回船上指令（Haul）、採礦指令（Mining：AIObjectiveHaul 的另一半）、回航路線（Trail）、自動回船（Stranded）、船況通報（SubAlert）、護衛隊形與通報（EscortObjective.Formation）、燈具（Lights）、採集與切割器（Gathering）、環境危害（Hazards）、補給與撤退（Supplies）、探索工作指令（SiteWork） |
| `Navigation/` | 沉船、遺跡裡的移動（Travel）、近距離找路（LocalPath）、游泳順暢化（Swimming）、卡住偵測（Unstuck）、卡住自救（SelfRescue）、門口禮讓與巡艙口（Doorways）、駕駛值班（HelmWatch） |
| `Dev/` | 開發測試通道（DevTest；只有 `devtest.flag` 存在時才啟用）。.Outside：船外；.Sites：探索、危害、傷患、補給、探索工作；.SiteFights：地點裡的戰鬥、焊死的門、共用氧氣；.Medical：傷勢預測。沒有玩家時原版會讓 bot 進入簡化物理（拉不動拖著的人），測試預設強制完整物理，`cwp:physics real` 切回原版 |

## 新增一個功能

1. 在合適的資料夾新增一個 `static class`（狀態用 `Reset()` 清掉，每回合開始會呼叫）。
2. 在 `Core/Modules.cs` 的清單加一個 `Module`：`Tick`（每個 bot 重新排序工作時呼叫）、`Reset`、
   `Patches`（用 `p.Patch(...)` 裝原版方法補丁，找不到方法只停用這一個並在主控台說明）、
   `Sections`（`priorities.xml` 裡的設定元素；沒列在這裡的元素載入時會被當成打錯字）。
3. 補丁一律經過 `Patcher.Patch`，相容性報告才會把它算進去（開回合時列出「哪些模組也改了 CWP 用到的方法」）。
4. 新設定寫進 `priorities.xml` 的說明與預設值；主控台訊息用 `[CWP …]` 開頭，方便從 log 追。

## 驗證

沒有單元測試；每次修改後：用 LuaCs 自帶的參考與遊戲本體各編一次（伺服器、用戶端）、執行期綁定檢查、
補丁簽章檢查、`lint_cwp.py` 靜態規則，必要時在專用伺服器用 `Dev/DevTest.cs` 的情境實測。
