# 相容性說明

[English](COMPATIBILITY.md)

## 需求

| | 版本 |
| --- | --- |
| Barotrauma | 1.15.x（開發版本 1.15.33.2） |
| Lua For Barotrauma（LuaCs） | 外掛版 1.0.12x，允許執行 C#（`CsRunPolicy` = `Enabled`） |

LuaCs 在遊戲啟動時用它自帶的遊戲參考編譯 CWP。遊戲或 LuaCs 更新後，CWP 沒載入時主控台會出現
`Package Error: Crew Work Priorities: Compilation failed`；只有某個補丁目標改名時是 `[CWP] 找不到 X.Y`（只停用那一部分）。

## CWP 怎麼保持相容

- **不覆寫任何內容。** CWP 只新增兩個指令（陪同出艙、搬回船上）和文字，不覆寫物品、狀態、職業、角色，跟內容類模組不會有 XML 衝突。
- **依功能辨識模組內容，不靠名稱。** 武器看元件和彈藥需求（照原版的讀法，`tags=` 也讀）、藥品看治療資料、潛水裝和氧氣瓶看標籤、
  櫃子看裝什麼和放在哪、出口看門和開口。`cwp_catalog` 會輸出每個物品被歸成什麼；辨識錯的武器用 `priorities.xml` 的 `<Weapon>` 修正。
- **只改行為，補丁彼此隔離。** 52 個 Harmony 前置／後置補丁，只針對 bot 行為（工作優先度與條件、戰鬥、急救、移動、收納）。
  某個功能出錯會被記錄下來，不影響其他功能；某個原版方法不存在了只停用那一個補丁。
- **只在伺服器端執行。** 全部在模擬 bot 的那一端（伺服器或單人遊戲）；只在用戶端的模組（畫面、HUD、效能外掛）碰不到它。
- **每個功能都能關**（該段 `enabled="false"`），跟別的模組打架時可以只關那一部分。
- **相容性報告。** 第一回合開始時 `[CWP 相容] CWP 改了 52 個原版方法；…` 列出改到同一個方法的其他模組（C# 和 Lua），`cwp_compat` 隨時可看。

## 測試過的環境

開發和遊玩時啟用約 70 個模組，包括：Enhanced Armaments、DynamicEuropa、More Content for Europa、Barotraumatic、
EK Mods - Definitive Edition、Improved Husks、Artifacts and Ruins Enhanced、Medkits Assorted、Movable and Sellable Wrecks、
Deep Sea Warfare、Better Exosuit、Soundproof Walls、Press-R-to-Reload、HealthTimer、PerformanceEnhancement，以及多個潛艇包
（K-01 Nautilus、K-02 Cataphract、Barreleye…）。其中只有 PerformanceEnhancement 和 CWP 改到同一個原版方法
（`Ragdoll.UpdateRagdoll`），而且它只在用戶端執行，CWP 在用戶端不作用。逐一確認過的：

| 模組 | 結果 |
| --- | --- |
| Enhanced Armaments | 2.8.0 起正確讀取 `tags=` 寫法的彈藥；選武器會看彈藥量。 |
| Improved Husks | 覆寫了 `huskinfection`；CWP 的畫皮邏輯靠名稱與抗性運作，不受影響。 |
| Medkits Assorted | 它的醫療包放得進口袋；CWP 的口袋邏輯適用任何容器。 |
| PerformanceEnhancement | 只在用戶端執行，不影響跑 CWP 的伺服器。單人遊戲時不要開它的「跳過畫面外角色更新」類選項（畫面外的 bot 會變遲鈍）。 |

## 沒測過／限制

- **Neurotrauma** 等醫療大改：CWP 的急救照遊戲的治療資料判斷；換成另一套醫療系統時，bot 的治療可能不如該模組自己的 AI。
  需要時在 profile 關掉非醫師的急救（`firstaid="false"`）。
- **其他改 bot AI 的模組**（改工作優先度、跟隨、戰鬥的）可能搶同一個決定；相容性報告會列出它們，關掉其中一邊重疊的功能。
- bot 的對話和主控台紀錄目前是繁體中文（英文對話製作中）。
- 殘骸裡只有放在地上的東西能下「搬回船上」（櫃子裡的東西無法在場景中點選）。

## 回報問題

請附上當局的主控台紀錄（`Barotrauma/ConsoleLogs/DebugConsoleLog_*.txt`；自己開伺服器時是 `Server` 那份）、`cwp_compat` 的輸出和模組清單。
