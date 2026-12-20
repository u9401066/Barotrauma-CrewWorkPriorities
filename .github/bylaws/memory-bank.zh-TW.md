# 子法：Memory Bank

> 上位法：[憲法](../../CONSTITUTION.zh-TW.md)第三章第 9 條。[English](memory-bank.md)

`memory-bank/` 是專案的長期記憶：工作做到哪、為什麼這樣決定、程式長什麼樣子，讓下一次工作（人或程式助理）不必從零開始。
它補充已發布的文件，不取代它們。

**哪個記憶檔放什麼？記憶在哪裡結束、已發布的文件從哪裡開始？**

```mermaid
flowchart LR
    subgraph MB["memory-bank/（工作記憶）"]
        PB["projectBrief.md<br/>CWP 是什麼、目標"]
        PC["productContext.md<br/>玩家、遊戲、LuaCs、其他模組"]
        AC["activeContext.md<br/>目前焦點、待解問題"]
        PR["progress.md<br/>Done、Doing、Next、Blocked"]
        DL["decisionLog.md<br/>D1、D2 ... 和修憲"]
        AR["architect.md<br/>分層、工作板、接線"]
        SP["systemPatterns.md<br/>反覆出現的做法"]
    end
    subgraph PUB["已發布的文件（給讀者）"]
        CL["中英文 CHANGELOG"]
        RM["中英文 README、中英文 ROADMAP"]
        DOC["docs/ARCHITECTURE、docs/TESTING、<br/>docs/design"]
    end
    PR -->|完成的版本寫成| CL
    DL -->|改變行為的決定寫進| DOC
    AR -->|摘要並連到| DOC
```

**做了重要的事之後，先更新哪個檔？什麼時候要停？**

```mermaid
flowchart TD
    O["重要操作：<br/>步驟開始或結束、合併、決定、<br/>發布、遊玩回報"] --> P["1 progress.md"]
    P --> A["2 activeContext.md"]
    A --> Q{"有做決定嗎？"}
    Q -->|有| D["3 decisionLog.md"]
    Q -->|沒有| R{"分層、接線或<br/>做法有變嗎？"}
    D --> R
    R -->|有| S["architect.md、systemPatterns.md"]
    R -->|沒有| C{"內容有私人資訊嗎？<br/>姓名、路徑、Steam ID、存檔名稱"}
    S --> C
    C -->|有| X["停：先去識別化再暫存"]
    C -->|沒有| G["和它描述的修改一起暫存"]
```

## 第 1 條：檔案

| 檔案 | 放什麼 | 多久改一次 |
| --- | --- | --- |
| `projectBrief.md` | CWP 是什麼、做什麼用；擁有者的目標 | 很少 |
| `productContext.md` | 誰在玩、目標的遊戲和 LuaCs 版本、相容的模組、測試方針 | 需求改變時 |
| `activeContext.md` | 目前焦點：版本步驟、分支、待解問題、下一個具體動作 | 每次有工作時 |
| `progress.md` | `Done`（附日期和版本）、`Doing`、`Next`、`Blocked`（附原因） | 每一步 |
| `decisionLog.md` | 有編號的決定，新的在上面：設計文件的 `D1`、`D2`、`D-6.x` 沿用原編號，專案和方針的決定是 `G1`、`G2`…；每次修憲都先記在這裡再改 | 每次決定 |
| `architect.md` | 分層、工作板、接線、分格執行的簡述，連到 ARCHITECTURE | 架構改變時 |
| `systemPatterns.md` | 反覆出現的做法：共用狀態的主人、`Register()`、工作種類規格、自檢分組、先決定再套用 | 新增或淘汰做法時 |

## 第 2 條：什麼時候改哪個

✅ 必須，⚪ 有關時，– 不需要。

| 操作 | progress | activeContext | decisionLog | architect | systemPatterns | productContext |
| --- | :-: | :-: | :-: | :-: | :-: | :-: |
| 版本步驟或工作包開始 | ✅ | ✅ | – | – | – | – |
| 工作包或步驟完成 | ✅ | ✅ | – | ⚪ | ⚪ | – |
| 合併或整合一輪 | ✅ | ✅ | ⚪ | ⚪ | – | – |
| 做了決定（設計、像 D1 這樣的刪除、方針） | – | ⚪ | ✅ | ⚪ | – | – |
| 分層、委派或 `structure.txt` 例外 | – | – | ✅ | ✅ | ⚪ | – |
| 發布或熱修 | ✅ | ✅ | ⚪ | – | – | – |
| 擁有者的遊玩回報，或用 `digest.py` 讀過的紀錄 | ✅ | ✅ | ⚪ | – | – | – |
| 遊戲或 LuaCs 更新，以及那次的 `check-all.ps1` | ✅ | ✅ | ⚪ | – | – | ✅ |
| 修改憲法或子法 | – | – | ✅ | – | – | – |

**順序：** `progress` > `activeContext` > `decisionLog`。只來得及改一個的話，改 `progress`。

## 第 3 條：格式

`progress.md`：

```markdown
## Done
- [x] 2.22.6 醫療上工作板（2026-12-18，release-2.22.6）
## Doing
- [ ] 2.22.7：出艙救援定案並預設開啟
## Next
- [x] 2.22.9：刪掉 2.20.7 路徑和 Fixes 開關（D1）
## Blocked
- [ ] D2（刪 P1/P2）：要先玩過一局 2.22.2 以後的版本
```

`decisionLog.md`，每個決定一段：

```markdown
## D1 - 2026-12-18 - 刪掉 2.20.7 路徑和 Fixes 開關
- 背景：為什麼要決定
- 選項：考慮過哪些
- 決定：選了什麼
- 影響：改變什麼、在哪一版
- 狀態：未定／已定／完成（版本）
```

`activeContext.md`：焦點、分支和 worktree、相關檔案、待解問題、下一步、日期。

## 第 4 條：規則

1. **寫在這裡，不寫別處。** 本來會寫進暫存檔的筆記，改寫進 Memory Bank。
2. **事實來自儲存庫。** 版本、數字和狀態從 CHANGELOG、檢查的輸出或程式抄來，不用猜的。沒查證的內容要註明。
3. **誠實的範圍。** 記錄檢查時寫出跑了哪些檢查、哪些檔案或範圍；選測不能寫成「全部通過」（[驗證子法](verification.zh-TW.md)）。
4. **公開。** Memory Bank 會被提交：不放個人姓名、電子郵件、使用者路徑、Steam ID、伺服器或存檔名稱；紀錄片段要去識別化
   （`Player1…`、`Bot1…`）。
5. **長時間暫停之前**（或對話被摘要之前），在 `activeContext.md` 寫一個檢查點：相關檔案、改了什麼、下一步、做了哪些決定。
6. **同一個提交。** Memory Bank 的更新和它描述的修改一起暫存。只改 Memory Bank 的提交用 `docs(memory-bank): …`。
7. Memory Bank 是工作筆記，不是給讀者的文件：用英文寫，標題下有一行繁體中文摘要（`> 中文摘要：…`）；沒有 `.zh-TW.md` 版本，
   也不登記在 `.githooks/visual-docs.tsv`。
