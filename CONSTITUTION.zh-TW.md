# CWP 專案憲法

Crew Work Priorities（CWP）儲存庫的最高規則。所有貢獻者，不論是人還是程式助理，都要遵守；細節寫在
[.github/bylaws](.github/bylaws/) 的子法裡，能檢查的部分由工具檢查。[English](CONSTITUTION.md)

版本 **v1.0.3**，2026-12-18 制定（2.22.6 發布之後），2026-12-21 修訂（v1.0.1：第 14 條的過渡已完成；v1.0.2：第 7.3、10、13 條，產生的文件和更新紀錄的歷史資料夾），2026-12-23 修訂（v1.0.3：第 21 條，自檢什麼時候自己跑；第 5 條，回合開始時的步驟）。修改方式見[第 30 條](#第-30-條修憲)。

**兩條規則衝突時聽誰的？各寫在哪裡？**

```mermaid
flowchart TD
    C["CONSTITUTION.md<br/>最高規則"] --> B[".github/bylaws/*.md 子法<br/>architecture、git-workflow、memory-bank、<br/>verification、docs-visual"]
    B --> T["工具規則<br/>tools/structure.txt、tools/lint_cwp.py、<br/>inspect.ps1 的 CWP1xx、.githooks/pre-commit"]
    T --> W["程式、設定和文件<br/>CrewWorkPriorities/、priorities.xml、docs/、README"]
    C -.->|每次修憲都記在| D["memory-bank/decisionLog.md"]
    A["AGENTS.md、CLAUDE.md<br/>給程式助理的說明"] -.->|"只能摘要，不能放寬"| C
```

**一個修改到玩家手上之前要經過哪些步驟？在哪裡會被擋下？**

```mermaid
flowchart TD
    S["文件先行：設計文件、ARCHITECTURE、<br/>TESTING、README 中英文先改"] --> K["在正確的層寫程式，<br/>在 Register() 登錄"]
    K --> G["git add，接著 pre-commit hook<br/>只跑暫存檔案選到的檢查"]
    G -->|選到的檢查失敗| X["停：修好，重新暫存"]
    G -->|選到的檢查通過| M["提交：type(scope): subject"]
    M --> I["在 dev-X.Y 整合"]
    I --> R["發布關卡：同一個 hook，<br/>--range 上一個標籤..HEAD"]
    R -->|"工作目錄不乾淨、檢查失敗或略過"| X
    R -->|"failed=0 而且 skipped=0"| T["release-X 分支、附註標籤 vX、<br/>GitHub Release；擁有者自己上傳 Steam"]
    T --> P["擁有者實際遊玩：cwp_board check<br/>和 F3 主控台的回合報告"]
    P -->|發現問題| H["hotfix-X，版本 X.Y.Z.N"]
    H --> G
```

## 第一章：規則的層級

### 第 1 條：層級

1. 本憲法最高。
2. 下一層是 `.github/bylaws/` 的子法：[架構](.github/bylaws/architecture.zh-TW.md)、
   [Git 工作流程](.github/bylaws/git-workflow.zh-TW.md)、[Memory Bank](.github/bylaws/memory-bank.zh-TW.md)、
   [驗證](.github/bylaws/verification.zh-TW.md)、[圖解文件](.github/bylaws/docs-visual.zh-TW.md)。
3. 子法之下是工具規則：`tools/structure.txt`、`tools/lint_cwp.py` 和 `tools/inspect` 的規則（CWP100…）、
   `tools/ratchet.txt`、`tools/hotpaths.txt`、`.githooks/pre-commit`。
4. `AGENTS.md`、`CLAUDE.md`、`CONTRIBUTING*.md` 和 `docs/` 說明在這些規則下怎麼工作。它們可以摘要規則，不能放寬規則。

### 第 2 條：衝突

1. 下層規則不能違反上層。衝突時以上層為準，發現衝突的那次修改就要把下層改好。
2. 不可以為了讓檢查通過而放寬工具規則（不加 `structure.txt` 例外、不調高棘輪、不為此關掉規則）。
3. 沒有規則管到的事由擁有者決定，決定寫進 `memory-bank/decisionLog.md`。

## 第二章：架構

### 第 3 條：六層，不往上呼叫

`CrewWorkPriorities/CSharp/Shared` 的原始碼分六層，由下往上：`Domain` < `Foundation` < `Crew` < `Board` < 功能
（`Work`、`Teamwork`、`Combat`、`Medical`、`DamageControl`、`Logistics`、`Escort`、`Hauling`、`Exploration`、
`Navigation`、`Duties`、`Integrations`）< `App`/`Dev`。資料夾只能用同一層和下層，**絕不呼叫上層**。下層真的需要某個功能時，
宣告一個有安全預設值的委派，由 `App/Wiring.cs` 接上（工作板用 `App/BoardKinds.cs`、`App/RosterClaims.cs`）。
`tools/structure.txt` 是這一條的書面版本。

### 第 4 條：`Domain` 是純的

`Domain` 只放處理一般數值的規則：不用遊戲型別、不讀時鐘也不用亂數（時間當參數傳入）、沒有可變的靜態狀態。
`inspect.ps1 structure` 和 lint R13 會檢查。

### 第 5 條：功能自己登錄

每個功能在 `Register()` 登錄補丁、定期呼叫的函式、回合開始時要做的步驟（需要才有）和設定，並列在 `App/ModuleList.cs`；清單的順序是刻意的。
補丁只能透過 `p.Patch`。一個功能出錯不會讓其他功能停下來。

### 第 6 條：bot 可以做什麼

1. 玩家的命令永遠優先：自動工作的優先度低於 60，玩家的命令一定照做、一定回應。
2. bot 只根據船員知道的事行動（`Awareness`）；物品依用途辨認，不看名稱。
3. 工作公告在工作板上，用租約交給 bot；玩家只算人手，從不被指派。
4. 不讓 bot 默默做事：每次授予、拒絕、徵召或退回都記進紀錄，玩家會注意到的地方要說出來。

細節在[架構子法](.github/bylaws/architecture.zh-TW.md)和 [AGENTS.md](AGENTS.md)。

## 第三章：文件與記憶

### 第 7 條：文件先行

1. 文件說程式該做什麼，程式照著做。行為改變之前，先在設計文件（`docs/design/`）、
   [ARCHITECTURE](docs/ARCHITECTURE.zh-TW.md)、[TESTING](docs/TESTING.zh-TW.md) 或 `priorities.xml` 的設定說明寫清楚要改什麼。
2. README 中英文是這個模組的門面，每次發布都要是最新的。
3. 產生的文件（`docs/MODULES.md`、`tools/patchlist.txt` 由 `inspect.ps1 update` 產生；`docs/generated/*` 由 `inspect.ps1 docs` 產生）
   不手改。

### 第 8 條：兩種語言

有 `.zh-TW.md` 版本的文件，同一個提交裡兩種語言一起改。註解和程式摘要用英文；遊戲內文字、主控台和紀錄用繁體中文，
加上領域標籤（`[CWP 急救]`…）。

### 第 9 條：Memory Bank

1. `memory-bank/`（projectBrief、productContext、activeContext、progress、decisionLog、architect、systemPatterns）
   是專案的長期記憶，放在儲存庫裡。
2. 每次重要操作都要更新，順序是：`progress` > `activeContext` > `decisionLog`。
3. 想寫筆記的時候，就更新 Memory Bank，不要另開檔案。

[Memory Bank 子法](.github/bylaws/memory-bank.zh-TW.md)說明什麼時候改哪個檔。

## 第四章：版本與歷史

### 第 10 條：更新紀錄

`CHANGELOG.md` 和 `CHANGELOG.zh-TW.md` 依照 [Keep a Changelog](https://keepachangelog.com/)：新的在上面，
每次發布一段 `## [版本] - YYYY-MM-DD`，先寫給玩家看。玩家感受得到的變化兩種語言都要寫。每次提交前都要想一下要不要加一條。
根目錄的檔案放目前這條線的總覽、最新版和前一版；更早的段落原文放在 `docs/history/`（第 13 條）。

### 第 11 條：版本號

CWP 的版本號依 [語意化版本](https://semver.org/lang/zh-TW/) 的精神，多一個部分：

| 部分 | 例子 | 意思 |
| --- | --- | --- |
| `X.Y` | `2.22` | 一條設計路線，有自己的設計文件（`docs/design/2.22-DESIGN.zh-TW.md`） |
| `X.Y.Z` | `2.22.6` | 這條路線的一個計畫步驟；可以加新行為，開關還存在時每個新行為都有自己的開關 |
| `X.Y.Z.N` | `2.22.0.2` | `X.Y.Z` 的第 `N` 個熱修：只修錯，不加新行為 |

版本寫在 `CrewWorkPriorities/filelist.xml`（`modversion`）。第一個數字只能透過修改這一條來改。

### 第 12 條：提交訊息

本憲法制定起，提交依照 [Conventional Commits](https://www.conventionalcommits.org/zh-hant/)：
`<type>(<scope>): <subject>`，scope 是領域（`medical`、`board`、`tools`…）或版本（`2.22.7`）。內文寫為什麼改、檢查了什麼。
AI 共同撰寫的提交，最後加一行 `Co-Authored-By:`。以前的提交保留 `2.22.6: …` 的寫法，不改寫歷史。

### 第 13 條：可以追查的歷史

2.22.6 起，每次發布都有 `release-X` 分支、附註標籤 `vX` 和 GitHub Release（先繁體中文說明，再英文）；更早的版本靠發布分支和更新紀錄段落追查。已發布的更新紀錄段落、
標籤和發布分支不改寫。已發布的更新紀錄段落只能從根目錄原文搬到 `docs/history/`，並逐位元組對照它的標籤（HISTORY 檢查）；標籤和發布分支不移動。
要更正就寫新的一條。

## 第五章：開發方式

### 第 14 條：直接改寫

CWP 還在早期開發。修改直接取代舊程式：被取代的 API、別名和舊分支一起刪掉，呼叫端和文件在同一次修改裡更新。
歷史靠更新紀錄、標籤和發布留下來，不靠留著沒用的程式。

**過渡（決定 D1），已在 2.22.9 完成：** 2.22.9 刪掉了 2.20.7 路徑（`WorkBoard.Guard` 的舊路徑、損管派工的 P1/P2、
`cwp_board legacy`，現在只回答它已退役）和有遊戲紀錄佐證的還原開關；它們的設定鍵已退役（說一次、忽略）。還沒有佐證的
還原開關列在 `Fixes.KeptRestore`，由 2.22.10 依實玩決定。關掉一個功能的意思是回到原版，不是回到 2.20.7；修正既有行為
直接取代舊程式，不再加還原開關。

### 第 15 條：可以重現的案例都要留下

值得檢查一次的案例就值得留下。放在之後會再跑的地方，不要在主控台試完就丟：

- 去識別化的紀錄片段和預期數字，放 `tools/samples/`；
- 錄下來的工作板回合，給重播工具用，放 `tools/replay/`；
- 遊戲內唯讀自檢（`cwp_board check`）的一組檢查。

不寫重述程式自身邏輯的測試；不可能失敗的檢查要刪掉。

### 第 16 條：保持小而乾淨

檔案最多 400 行（`Type.cs`、`Type.Part.cs`），一個類別只做一件事，每個類別和部分檔都有 `/// <summary>`。
重構用 `inspect.ps1 compare` 檢查，每個差異都要說明。每次提交都讓程式比原本乾淨一點。

## 第六章：驗證

### 第 17 條：沒有 CI

CWP 沒有持續整合，以後也不加：沒有 `.github/workflows`，沒有排程或遠端執行。檢查在貢獻者自己的電腦上跑，那裡裝了遊戲和 LuaCs。

### 第 18 條：pre-commit hook 是主要檢查

`.githooks/pre-commit` **只依暫存的檔案**選檢查，從不全部跑。第一次用 `git config core.hooksPath .githooks` 設定。
這台電腦跑不了的檢查會報成 `skipped`，不能當成通過。要跳過 hook（`--no-verify`）必須是擁有者要求的。

### 第 19 條：發布關卡

發布前用同一個 hook 的範圍模式，在發布提交之後、工作目錄乾淨時，檢查這一版改過的檔案：
`sh .githooks/pre-commit --range <上一個發布標籤>..HEAD`（例如 `v2.22.6..HEAD`）。關卡要 `failed=0` 而且 `skipped=0`：
工作目錄不乾淨時 hook 會停下，範圍模式下略過的檢查算失敗。

### 第 20 條：`check-all.ps1` 是手動的完整檢查

`tools/check-all.ps1` 不再是日常步驟，也不再是發布關卡。只有在遊戲或 LuaCs 更新之後（所有綁定都可能壞掉；先跑
`publicize.ps1`），或擁有者要求時，才手動執行。

### 第 21 條：遊戲內檢查和擁有者的遊玩

沒有單元測試，預設也不跑測試伺服器的情境組。遊戲內唯讀自檢（每回合結束時自動跑一次，隨時也可以打 `cwp_board check`）
和擁有者自己的遊玩，就是行為測試。測試伺服器情境只在擁有者要求時跑，步驟照 [TESTING](docs/TESTING.zh-TW.md)。

### 第 22 條：誠實回報

每份回報都要說選了哪些檢查、對哪些檔案或範圍、哪些沒檢查。選測通過不能說成全部通過，建置 0 錯誤也不能當成證明。

細節在[驗證子法](.github/bylaws/verification.zh-TW.md)。

## 第七章：圖解文件

### 第 23 條：重點文件兩張圖

每份 README 和重點文件，每種語言，都至少有兩張不同的 Mermaid 圖：第一張畫元件和資料邊界，第二張畫操作順序和失敗或停止條件。
每張圖前面有一行問題。圖裡用讀者在遊戲、F3 主控台或 `priorities.xml` 找得到的名稱；行為改了，圖在同一個提交裡改。

### 第 24 條：示範要是真的

示範（用 HTML 註解 `demo` 標記的段落）只用真的截圖，不用畫的或編的。重點文件和它的截圖登記在 `.githooks/visual-docs.tsv`。
細節在[圖解文件子法](.github/bylaws/docs-visual.zh-TW.md)。

## 第八章：隱私與安全

### 第 25 條：儲存庫是公開的

不放個人姓名、電子郵件、Windows 使用者路徑（`C:\Users\…`）、Steam ID、伺服器或存檔名稱：程式、文件、範例、提交訊息和
Memory Bank 都一樣。紀錄片段先去識別化（玩家 `Player1…`，bot 和 NPC `Bot1…`）；例子用文件裡已經在用的遊戲內 bot 名字。

### 第 26 條：只有擁有者發布

沒被要求就不提交、不推送、不打標籤、不發布。只有擁有者能在遊戲裡上傳到 Steam 工作坊。`install-to-game.ps1` 和實機測試會動到
擁有者的遊戲，要先經過擁有者同意。

## 第九章：子法與修憲

### 第 27 條：子法

子法要寫明它的上位章節，不能違反本憲法，用英文和繁體中文各寫一份。新增子法時，同時加進第 1 條和 `CLAUDE.md`。

### 第 28 條：工具規則

工具規則是某條子法或憲法條文的實作。每條規則都說明存在的理由（在 `structure.txt`、`lint_cwp.py` 開頭或
`tools/README.md`）。工具規則的例外要在旁邊寫理由。

### 第 29 條：中英文版本

英文和繁體中文內容不一致時，由擁有者決定哪個對，兩份在同一個提交裡改正。

### 第 30 條：修憲

1. 修憲要提出理由，記在 `memory-bank/decisionLog.md`（日期、改了哪些條文、新舊版本）。
2. 版本號跟著改：刪掉條文或意思相反是 **major**，新增條文是 **minor**，只改文字是 **patch**。
3. 兩種語言、受影響的子法和 `AGENTS.md` 在同一個提交裡改，提交訊息 `docs(constitution): …`。

目前版本：**v1.0.3**。
