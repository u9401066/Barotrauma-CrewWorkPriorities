# Crew Work Priorities：原始碼

LuaCs 會在遊戲啟動時，把 `Shared` 底下（含所有子資料夾）的 `.cs` 編譯成同一個組件。程式只在模擬 bot 的那一端運作，
也就是伺服器或單人遊戲。設定和中文說明在 `../priorities.xml`，主控台指令（`cwp_status`、`cwp_compat` 等）在
`../Lua/Autorun/crewworkpriorities.lua`。

## 分層

每個資料夾只能使用同一層和下層的程式。發布前會自動檢查。

| 層 | 資料夾 | 內容 |
| --- | --- | --- |
| 4 | `App/` | 外掛進入點、功能清單與順序（`ModuleList.cs`）、下層呼叫上層的接線（`Wiring.cs`）、報告與事件紀錄 |
| 4 | `Dev/` | 回合中的自檢（`cwp_board check`，回合結束時也會自己跑），只讀不改。測試通道不在模組裡（儲存庫的 `tools/devtest`） |
| 3 | `Work/` | 接下來做什麼工作、身上要帶什麼 |
| 3 | `Teamwork/` | 互相幫忙、借用物品、船況通報 |
| 3 | `Combat/` | 武器、砲塔與彈藥、近身戰、登艦、畫皮、擊殺歡呼 |
| 3 | `Medical/` | 傷勢預測、急救、傷兵後送、同伴互助、出艙救援 |
| 3 | `DamageControl/` | 損管、隔艙、滅火、泡沫手榴彈、反應爐、維修規則 |
| 3 | `Logistics/` | 分區收納、工具與口袋、充電換氣、潛水裝、換裝、出港準備 |
| 3 | `Escort/` | 陪同出艙：指令、各個階段、出艙與其他子工作、燈具與助推器 |
| 3 | `Hauling/` | 搬回船上、採礦、採集 |
| 3 | `Exploration/` | 沉船、遺跡與信標站：移動、環境危害、補給與撤退、探索工作 |
| 3 | `Navigation/` | 門與艙口、卡住自救、游泳、駕駛值班、回船路線 |
| 2 | `Crew/` | 各功能共用的狀況、感知和對話 |
| 1 | `Foundation/` | 模組引擎、設定與 profile、物品用途、相容性、效能量測 |

資料夾裡的子資料夾就是子模組。每個類別的用途、登錄的內容，以及哪些子模組使用它，都列在自動產生的
[模組索引](https://github.com/u9401066/Barotrauma-CrewWorkPriorities/blob/main/docs/MODULES.md)。

## 開發文件

這些文件都在 [GitHub](https://github.com/u9401066/Barotrauma-CrewWorkPriorities)：

- [程式架構](https://github.com/u9401066/Barotrauma-CrewWorkPriorities/blob/main/docs/ARCHITECTURE.zh-TW.md)：執行流程、分層、設計原因
- [貢獻指南](https://github.com/u9401066/Barotrauma-CrewWorkPriorities/blob/main/CONTRIBUTING.zh-TW.md)：準備環境、新增功能（附可直接編譯的範例）、發布
- [測試說明](https://github.com/u9401066/Barotrauma-CrewWorkPriorities/blob/main/docs/TESTING.zh-TW.md)：離線檢查、檢查重構、伺服器實測
- [原版注意事項](https://github.com/u9401066/Barotrauma-CrewWorkPriorities/blob/main/docs/VANILLA-NOTES.zh-TW.md)：容易踩到的原版與 LuaCs 行為
