# Move Up · Crew Initiative 與 CWP

[English](CREW-INITIATIVE.md) · [相容性](../COMPATIBILITY.zh-TW.md) · [路線圖](../../ROADMAP.zh-TW.md)

**目前玩戰役，建議先選一套模組指揮船員。** 本文在 2026-12-31 對照 CWP 2.27.0、[工坊介紹](https://steamcommunity.com/sharedfiles/filedetails/?id=3852883015)、[常見問題](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L197-L211) 和 [公開 API 1.0](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/API.md#L1-L7)。尚未實測雙開。工坊說明將改動船員行為或治療機制的模組列為不支援。常見問題也提醒移動、戰鬥、醫療和收納可能互相干擾。調整載入順序無法決定同一名船員該聽誰的。

## 2.28.0 實測版和 CI 3.2.1

只下載 CI 而沒有在遊戲啟用時，CWP 會照常派工。這份比較以 CI 3.2.1 的說明、[命令表](https://github.com/RarestImport/crew-initiative-bugs/blob/main/FAQ.md#all-orders)與 CWP 實測版為準。沒有檢視 CI 私有程式碼。

| 情境 | 重疊程度 | 對 2.28 的意義 |
| --- | --- | --- |
| 進沉船、採礦、護送和拖回傷員 | 高 | CI 的 Team 是指令分類。玩家分別指派角色，部分清場令可令已在門口待命的全員出動。CWP 的陪同、治療和自動增援可能碰到同一名隊員。 |
| 行前配裝、任務結束後補回物資 | 高 | CI 可按人保存日常配裝。CWP 會依職務和相容彈藥準備。用 `cwp_board team` 檢查缺件和歸隊，無法逐格編輯。 |
| 到特定地點完成整項任務 | 部分 | CI 有啟動信標、設置掃描器、指定搜刮物等指令。CWP 的設計重點是把共用的人員和物資分派給並行工作，保留船上的人手。 |
| 船內收納、醫療及交接 | 高風險 | CI 可依介面宣告讓出自動工作。CWP 目前沒有宣告這些職責，也未保護 CI 指定的隨身物。NT 的治療和用血仍需獨立測試。 |

例如醫官正在搬運傷員，玩家又命令戰鬥整備。派工板應保留醫官，讓其他人分頭查彈藥、就砲位和守艙門。測試時分別查 `cwp_board emergency`、`cwp_board battle` 和 `cwp_board team`。應核對實際有人執行、缺員有回報和撤回有點名。這是驗收情境，雙開結果仍待實測。

## 2.27.0 基準

| 玩家要決定的事 | Crew Initiative（CI） | CWP 2.27.0 | 可能互相干擾的地方 |
| --- | --- | --- | --- |
| 誰出艙？ | 礦工、護衛和醫官[分別接令](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L35-L45)。[Get ready](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L59-L63) 能讓多人在艙門集結，收到特定清場或逮捕命令後一起進入。 | [陪同出艙](../../CrewWorkPriorities/CSharp/Shared/Escort/Order/Escort.Settings.cs) 能調距離、隊形、增援和派出增援時的留守人數。[採礦](../../CrewWorkPriorities/CSharp/Shared/Hauling/Mining/Mining.cs) 能讓礦工獨自出發。 | 站在艙口等令的人可能又被派去做船內工作。 |
| 帶哪些裝備？ | [按 L 開啟裝備視窗](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L67-L83)，能依命令或個人指定欄位與數量。可另設回船後恢復的日常裝備。 | [職務設定](../../CrewWorkPriorities/CSharp/Shared/Foundation/Profiles/Profile.cs) 指定攜帶物、衣物和武器。[軍械庫](../../CrewWorkPriorities/CSharp/Shared/Combat/Armory/Armory.Ammo.cs) 配對彈藥。[裝備補給](../../CrewWorkPriorities/CSharp/Shared/Work/Loadout/Loadout.PutAway.cs) 在回船後恢復補貨。 | 兩邊可能輪流換裝或收走必需品。CWP 仍缺少同等的逐格編輯介面。 |
| 誰帶大家回來？ | [隨隊醫官和全員撤回](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L233-L269) 負責處理傷患和召回。 | [補給與撤退](../../CrewWorkPriorities/CSharp/Shared/Exploration/Supplies/Supplies.cs) 用實際耗氧與原路返回時間估算餘裕。[船外救援](../../CrewWorkPriorities/CSharp/Shared/Medical/OutsideRescue/OutsideRescue.cs) 派人拖回傷患。[禁止出艙](../../CrewWorkPriorities/CSharp/Shared/Navigation/Return/StayInside.cs) 會在敵船火力威脅下限制外出。 | 兩邊可能重複派人救同一位傷患，或一邊要求出艙、一邊召回。 |

**Move Up 提案。** 每趟 CWP 探索共用一份名冊。艙門整備時明列誰還缺相容彈藥，讓護衛繼續警戒，其他人補給。撤回時逐員點名，分別記錄已返船和已歸還裝備。敵船船員須另行啟用，名冊與玩家分開。CI 公開介面未提供整隊預約或寫入裝備預設的功能。

## 2.28 第一階段試作

**CWP 在哪裡得知其他模組正在指揮這名船員？**

```mermaid
flowchart LR
    P["已啟用的模組"] --> N["CrewInitiative/integration.xml"]
    N --> W["mods.crewai 警告"]
    C["Crew Initiative API v1"] --> I["Integrations"]
    I --> B["CWP 派工板與工作租約"]
    B --> J["CWP 派工"]
    C -.-> X["後續的裝備保護和職責交接"]
```

2.27.0 只顯示[警告文字](../../CrewWorkPriorities/Texts/Lines/Ops.TraditionalChinese.xml)。2.28 的[獨立整合](../../CrewWorkPriorities/Integrations/CrewInitiative/integration.xml) 保留警告。[設定](../../CrewWorkPriorities/priorities.xml) 中的 `crewinitiative="auto"` 會在單人遊戲或伺服器的遊戲主執行緒讀取兩項資訊。CI 至少要 3.2.0，API 主版號也要相容。CI 未啟用時，CWP 照常運作。若有 CI 但整合已關閉、找不到 API 或版本不合，維持 2.27 的行為。只認出套件仍無法交接。

**已經在派工板上工作的人怎麼處理？**

```mermaid
flowchart TD
    A["已接上 API v1"] --> R{"IsBotReserved？"}
    R -->|是| H["讓出 CWP 派工板工作，暫停新派工"]
    R -->|否| D{"CanAssignExternalTask？"}
    D -->|No| K["只暫停新派工"]
    D -->|Yes 或 Unknown| B["依 CWP 原有規則判定"]
    R -->|查詢失敗| F["只延後這人的這項查詢"]
    D -->|查詢失敗| F
    F -->|救命或已接手| B
    F -->|一般新工作| M["最近的拒絕最多有效五秒"]
    H --> T["下次評估時重新查詢"]
    K --> T
```

[查詢結果](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/API.md#L17-L33) 只代表當下。允許接單不等於已經預約，單憑不建議接單也不能取消既有工作。探索任務結束後，船員還在回程或恢復裝備時仍可能由 CI 保留。其他移動、治療和物品操作仍可能衝突。

## 擴大使用前還要驗證哪些交接

- **回船與裝備。** 即使收到[釋出事件](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/API.md#L35-L40) 也要重查保留狀態。事件可能晚半秒，連續兩趟任務時可能沒有釋出通知。若訂閱事件，卸載時須取消訂閱。收納前查 `IsBaseLoadoutItem`，釋出後也要查。玩家修改裝備後重新讀取版本。
- **職責歸屬。** [DeclareDuty](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/API.md#L55-L70) 能要求 CI 讓出船內自動醫療或收納。只宣告 CWP 確實接管的職責。宣告醫療規則會影響給血，不能只看套件是否存在。停用或卸載時用 `UnregisterProvider` 撤銷。即使沒接明確命令，也要測試 CI 保留的救援人員能否通過艙門。
- **玩家決定。** [開始和取消請求](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/API.md#L42-L53) 限單人遊戲且玩家角色存活，須由玩家確認。只能建議不需指定選項或目標的命令。請示間隔至少 30 秒，視窗打開時任務尚未開始。多人遊戲用遊戲命令輪，[房主掌管設定權限](https://github.com/RarestImport/crew-initiative-bugs/blob/194cefc0b0d1893fda68296b2168bca430abf0e9/FAQ.md#L170-L173)，全員應使用同版 CI。

## 隔離介面驗證

2.28 開發時以 .NET 6 編譯正式的 `ExpeditionAdapter` 與 [Facts](../../CrewWorkPriorities/CSharp/Shared/Foundation/Compatibility/Facts/Facts.cs)，用最小替身模擬遊戲和外部 API。無提供者時 2 項通過，模擬提供者時 36 項通過。驗證範圍是尋找介面、綁定和查詢判定。實際載入模組、派工板租約及遊戲內行為仍待驗證。

重現關鍵案例時，每輪先執行 `Facts.ClearAll()`，準備兩名不同角色，統計 `Declare` 和 `Bind` 對外呼叫的次數。

1. 分別在有無 `CrewInitiative.CrewInitiativeAPI` 的環境模擬客戶端與伺服器。客戶端的對外呼叫應為零。缺少方法、參數或回傳型別不合、版本格式錯誤、主版號為 0 或 2 都不應接上。
2. 分兩輪測試字串與 `No = 18` 的列舉回覆。分別用版本 1.0 與 1.3，讓甲回答 Yes、乙回答 No。只有乙暫停接新工作，續約時也不必查接單建議。甲改答 Unknown 時維持 CWP 原判定。
3. 保留甲、釋出甲、再保留甲。確認每次查詢都立即反映變化，且不影響乙。保留期間也不得續約。清除註冊後對外呼叫應停止。
4. 分別讓甲的保留、接單查詢拋出例外，乙仍應正常。出錯的查詢兩秒後可重試。一般新單從上次明確拒絕起最多等五秒，成功釋出就立即放行。已接工作只有明確保留才能撤下。新救命任務仍遵守即時保留或拒絕，舊回覆不能阻擋。每項查詢的錯誤訊息每三十秒最多一次。

## 聚焦測試計畫

下表列出驗收條件，**尚未實測雙開**。各組使用同一批船員和裝備，比對前後版本、執行端、命令、船員、保留狀態、租約、實際動作與物品。啟用整合時，先在伺服器或單人遊戲中用 `cwp_compat` 確認[介面](../../CrewWorkPriorities/CSharp/Shared/Integrations/CrewInitiative/ExpeditionAdapter.cs) 已連接。再將 `cwp_board why`、`cwp_board check` 的紀錄與現場行為核對。

| 情境 | 應觀察到的結果 |
| --- | --- |
| 只開 CWP、只開 CI、雙開但關閉整合或版本不合 | 各自建立基準。雙開而無可用介面時保留警告，無交接保證。 |
| 雙開且 API 相容，分別在單人和獨立伺服器測 | 讓一人在艙門等候後發布競爭工作。已確認保留的人不接單，另一名空閒船員仍可工作。確認客戶端無法自行派工。 |
| 船員已工作，CI 隨後接手 | 只有不建議接單時保留原租約，確認保留時 CWP 讓出派工板工作，玩家的 CI 命令仍有效。單憑未知建議維持原判定。 |
| 回船、立即改派、取消、回合結束 | 保留期間不提前改派，釋出後重查資格。舊回合或其他隊伍的保留狀態不外流。 |
| 後續驗證裝備、醫療和移動 | 安排缺裝備、船外倒地和船內傷患，逐項記錄重複治療、相反的進出艙命令、反覆換裝及未恢復裝備。這些路徑完成驗證前保留警告。 |
