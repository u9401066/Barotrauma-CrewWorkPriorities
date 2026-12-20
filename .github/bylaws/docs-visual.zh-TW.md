# 子法：圖解文件

> 上位法：[憲法](../../CONSTITUTION.zh-TW.md)第七章。[English](docs-visual.md)

README 和重點文件怎麼用圖說明 CWP，以及什麼時候可以放截圖當示範。

**一份圖解文件由哪些檔案組成？誰檢查什麼？**

```mermaid
flowchart LR
    TSV[".githooks/visual-docs.tsv<br/>文件路徑，接著它的 PNG 路徑"] --> HOOK[".githooks/visual-docs<br/>由 pre-commit hook 執行"]
    DOC["重點文件，兩種語言<br/>README.md、README.zh-TW.md、docs/..."] --> HOOK
    PNG["真的截圖<br/>PNG，目前還沒有"] -.->|只在有示範標記時| DOC
    HOOK -->|"暫存的版本；--range 或 --all 讀工作目錄"| R["結果：找到的圖、<br/>登記的圖片有沒有被引用"]
    PRE["Mermaid 預覽<br/>GitHub 或編輯器"] --> REV["審閱者：標籤和箭頭<br/>和遊戲一致"]
```

**依什麼順序更新文件裡的圖？什麼時候要停？**

```mermaid
flowchart TD
    B["行為改變：工作板的工作、<br/>priorities.xml 的設定、F3 的一行"] --> D1["更新第一張圖：<br/>元件和資料邊界"]
    D1 --> D2["更新第二張圖：<br/>順序和失敗、停止條件"]
    D2 --> Z[".zh-TW.md 檔做同樣的修改"]
    Z --> V["在 Mermaid 預覽裡看畫出來的樣子"]
    V -->|圖畫不出來| X["停：修 Mermaid"]
    V --> S{"要放示範嗎？"}
    S -->|沒有真的截圖| N["不放示範，不編圖片"]
    S -->|"真的截圖，已去識別化"| P["加入 PNG，登記到 visual-docs.tsv"]
    N --> H["和行為修改一起暫存；<br/>hook 檢查暫存的文件"]
    P --> H
```

## 第 1 條：哪些文件

**重點文件**就是登記在 `.githooks/visual-docs.tsv` 的文件：README、憲法和這些子法、`AGENTS.md`，以及架構、主要入口、相容性、
操作和驗證的指南（`docs/`、`CONTRIBUTING`、`tools/README.md`）。新增重點文件時在同一個提交裡登記；搬移時也一起改。
產生的文件（`docs/MODULES.md`，以及 2.22.10 起的 `docs/generated/*`：MACHINES.md 每台狀態機一張狀態圖，沒有問句圖）和歷史紀錄
（`CHANGELOG*`、`docs/history/*`）不是重點文件。

## 第 2 條：兩張不同的圖

每份重點文件，每種語言，都至少有兩張不同的 Mermaid 圖：

1. **元件和資料邊界：** 有哪些部分、什麼東西在它們之間傳遞（例如分層和 `App/Wiring.cs`，或工作板、名冊和租約）。
2. **操作順序和失敗或停止條件：** 先發生什麼、接著什麼、最後什麼，在哪裡停下或退回（例如 pre-commit hook 擋下提交，
   或租約暫停後到期）。

把第一張圖再畫一次不算第二張。

有些重點文件只有英文，從來沒有 `.zh-TW.md` 版本（`AGENTS.md`、`tools/README.md`、`docs/REFERENCES.md`；憲法第 8 條只管有中文版的
文件）。對它們來說，「每種語言」就是那一份檔案。之後補了 `.zh-TW.md` 版本的文件，要在同一個提交裡登記。

## 第 3 條：問題行

每張圖前面緊接一行粗體問題，說明這張圖回答什麼，例如 **下一個治療工作交給誰？為什麼？** 圖就回答這個問題，不要塞其他東西。

## 第 4 條：讀者找得到的名稱

標籤用讀者在遊戲、F3 主控台或設定檔找得到的名稱：`cwp_board check`、`cwp_board why`、`[CWP 急救]`、
`<CareFixes rescueboard>`、`priorities.xml`，給開發者的文件可以用類別或檔案名稱。`.zh-TW.md` 檔用繁體中文標籤、相同的結構；
指令名稱、標籤和設定名稱保持原樣。

## 第 5 條：同一個提交

圖和它呈現的行為、結構或步驟在同一個提交裡改，兩種語言都要。行為改了而圖變成錯的，這個修改就還沒完成。

## 第 6 條：示範只用真的截圖

1. 示範用只寫著 `demo` 的 HTML 註解標記（`<!--`、`demo`、`-->` 寫在同一行），放遊戲或終端機的真實截圖：重現它的輸入或指令、要看哪裡、它的限制。用相對路徑的 Markdown
   圖片嵌入，加上替代文字。
2. 不能把繪圖、模擬畫面或編出來的主控台輸出當成示範。目前還沒有真的截圖，所以還沒有示範。
3. 截圖要去識別化：沒有玩家、Steam 或伺服器名稱，沒有 Steam ID、存檔名稱、使用者路徑。遊戲自己給的 bot 名字可以。

## 第 7 條：`.githooks/visual-docs.tsv`

每份重點文件一行：從儲存庫根目錄起算的文件路徑，後面用 Tab 分隔它顯示的 PNG 路徑（沒有也可以）。

```text
README.md
docs/ARCHITECTURE.md
docs/<doc>.md<TAB>docs/images/<screenshot>.png   （<TAB> 是 Tab 字元；有示範的文件，目前還沒有）
```

pre-commit hook 的 `VISUALDOCS` 檢查只讀改過的登記文件（暫存的內容）：每份至少兩個不同的 Mermaid 區塊、每個前面有一行文字
（問題）、登記的 PNG 存在而且有被引用、示範標記只能搭配登記的 PNG。改了清單或檢查本身時，會檢查清單上的每份文件。
單獨跑：`sh .githooks/visual-docs [--range A..B | --all]`。提交前在 Mermaid 預覽裡看過圖；審閱者確認圖和步驟一致。
