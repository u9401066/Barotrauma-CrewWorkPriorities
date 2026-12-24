# 子法：圖解文件

> 上位法：[憲法](../../CONSTITUTION.zh-TW.md)第七章。[English](docs-visual.md)

README 和重點文件怎麼用圖說明 CWP、圖怎麼算繪成 Steam 工作坊用的圖片，以及什麼時候可以放截圖當示範。

**一份圖解文件由哪些檔案組成？誰檢查什麼？**

```mermaid
flowchart LR
    TSV[".githooks/visual-docs.tsv<br/>文件路徑，接著它的 PNG 路徑"] --> HOOK[".githooks/visual-docs<br/>由 pre-commit hook 執行"]
    DOC["重點文件，兩種語言<br/>README.md、README.zh-TW.md、docs/..."] --> HOOK
    PNG["真的截圖<br/>PNG，目前還沒有"] -.->|只在有示範標記時| DOC
    HOOK -->|"暫存的版本；--range 或 --all 讀工作目錄"| R["結果：找到的圖、<br/>登記的圖片有沒有被引用"]
    PRE["Mermaid 預覽<br/>GitHub 或編輯器"] --> REV["審閱者：標籤和箭頭<br/>和遊戲一致"]
    MMD["docs/diagrams/*.mmd<br/>工作坊圖表原始檔"] -->|tools/render-diagrams.ps1| IMG["docs/images/*.png<br/>＋ diagrams.tsv"]
    IMG -->|tools/make-cards.ps1| CARD["docs/images/cards/*.png<br/>＋ cards.tsv，1920x1080"]
    IMG --> DG["hook 的 DIAGRAMS 檢查：<br/>雜湊、尺寸、不超過 1 MiB"]
    CARD --> DG
    STORY["tools/make-scenes.py、drawing.py、<br/>scenes/replay.tsv"] --> SCN["docs/images/scenes/*.png、breach.gif<br/>＋ scenes.tsv"]
    SCN --> DG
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
    B --> W{"工作坊圖表<br/>docs/diagrams/*.mmd 也有畫到嗎？"}
    W -->|有| RD["改原始檔，跑 render-diagrams.ps1，<br/>再跑 make-cards.ps1"]
    RD --> H
    H -->|"DIAGRAMS：原始檔沒重新算繪，<br/>或圖片超過 1 MiB"| X2["停：算繪，把 PNG、卡片<br/>和兩份清單一起暫存"]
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

1. 示範用只寫著 `demo` 的 HTML 註解標記（`<!--`、`demo`、`-->` 寫在同一行），放遊戲或終端機的真實截圖，或遊戲裡實拍的 GIF（`docs/images/demos/`，最多 1 MiB）：重現它的輸入或指令、要看哪裡、它的限制。用相對路徑的 Markdown
   圖片嵌入，加上替代文字。
2. 不能把繪圖、模擬畫面或編出來的主控台輸出當成示範。拍攝時安排了什麼（地點、傷勢、命令、光線）要寫在旁邊；字幕引號裡的話，必須是那一段真的說過的。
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

## 第 8 條：工作坊用的算繪圖

1. Steam 工作坊用的圖（說明裡的 `[img]` 和圖庫）是用 `tools/render-diagrams.ps1` 和一份共用主題（`tools/diagrams/theme.json`，
   底色固定是淺色），從 `docs/diagrams/<名稱>.mmd` 的 Mermaid 原始檔算繪出來的 PNG。PNG 是 `docs/images/<名稱>.png`；
   `tools/make-cards.ps1` 用它做的圖庫卡片是 `docs/images/cards/<名稱>.png`（1920x1080）。原始檔格式和指令寫在
   [docs/diagrams/README.md](../../docs/diagrams/README.md)。
2. 它們是所屬那次提交的程式碼的示意圖，並標明是示意圖（卡片上寫「Diagram / 示意圖」）；每個方塊和箭頭都和那份程式碼一致。
   絕不當成截圖或示範（第 6 條）。標籤先寫簡短英文，再寫繁體中文，用讀者找得到的名稱（第 4 條）。
3. 原始檔改了，就重新算繪，把它的 PNG、卡片和兩份清單（`docs/images/diagrams.tsv`、`docs/images/cards/cards.tsv`）和它呈現的
   行為放在同一個提交（第 5 條）；主題或兩個工具改了，每張圖都一樣要重做。pre-commit hook 的 `DIAGRAMS` 檢查會強制這一點：
   每個原始檔在清單裡有一列，記著它的算繪鍵（原始檔、主題和算繪工具合起來的 SHA-256）和 PNG 的位元組數與尺寸；卡片的鍵還涵蓋
   `make-cards.ps1`，必須相符；`docs/images/` 底下每張 PNG 都不超過 1 MiB。這項檢查只比對雜湊，從不算繪。改版本號時要重做卡片
   （頁尾寫著版本；見 `workshop/README.md`）。
5. 看得清楚：圖上的字在 1920x1080 卡片上至少 12 px 高（`make-cards.ps1` 會印出字的大小，低於這個值會警告）。太密做不到的圖，
   拆成兩個原始檔，各有自己的卡片。
4. 算繪圖不是重點文件，不需要問句；顯示它的重點文件仍然要有自己的兩張 Mermaid 圖（第 2 條）。

## 第 9 條：圖畫故事

1. 故事（`docs/images/scenes/*.png`，1920x1080，四格）、真實回合的重播（`replay.png`）和會動的故事（`breach.gif`，960x540）
   畫的是船員會做的事。`tools/make-scenes.py` 用簡單的形狀畫出來，畫圖的共用程式在 `tools/drawing.py`，`make-preview.py` 也用它。
   不複製遊戲或其他模組的圖片、貼圖、標誌。
2. 它們絕不是示範（第 6 條）。每張圖自己寫著「Illustration, not gameplay｜示意圖，不是遊戲畫面」。
3. 每一格畫的都是那次提交的船員真的會做的事；說的話是 `Texts/Lines` 裡的句子，最多縮短。行為改了、哪一格變成錯的，就在同一個提交
   重畫（第 5 條）。
4. 重播只畫 `tools/scenes/replay.tsv` 從一回合的紀錄抄下來的東西：誰、在哪一間、幾點。紀錄沒說在哪一間的人不畫，紀錄沒寫的事圖上
   會說明。玩家寫成「YOU｜你」（第 6 條第 3 項）。
5. 每張圖都有英文和繁體中文；圖說和對話在 1920x1080 的頁面上至少 22 px，名稱和標籤至少 17 px。文字超出格子、圖片超過 1 MiB，
   工具都會停下來。
6. 畫圖用的東西改了，圖和 `docs/images/scenes/scenes.tsv` 就一起重做、一起提交。`DIAGRAMS` 檢查只拿每張圖的鍵（畫圖程式、共用程式、
   `replay.tsv` 和潛艇房間合起來的 SHA-256）、位元組數和尺寸去比對清單，從不畫圖。圖上沒寫版本，所以只改版本號不用重畫。
