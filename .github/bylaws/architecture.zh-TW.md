# 子法：架構

> 上位法：[憲法](../../CONSTITUTION.zh-TW.md)第二章。[English](architecture.md)

`CrewWorkPriorities/CSharp/Shared` 的原始碼怎麼分層、功能怎麼接上，以及分層檢查什麼時候可以有例外。設計理由在
[ARCHITECTURE](../../docs/ARCHITECTURE.zh-TW.md)；誰用到誰列在自動產生的[模組索引](../../docs/MODULES.md)。

**哪個資料夾可以用哪個？下層要用到功能時怎麼接？**

```mermaid
flowchart TD
    APP["6. 組裝 App、Dev<br/>CrewWorkPrioritiesPlugin、ModuleList、Wiring、<br/>BoardKinds、RosterClaims、cwp_board check"]
    FEAT["5. 功能<br/>Work、Combat、Medical、DamageControl、Escort、<br/>Logistics、Navigation、Integrations ..."]
    BOARD["4. 工作板 Board<br/>WorkFeed、Roster、Leases、Executor、<br/>WorkBoard、Journal、cwp_board"]
    CREW["3. 船員共用 Crew<br/>WorldState、ShipFacts、Awareness、Speech、Lines"]
    FOUND["2. 基礎 Foundation<br/>模組引擎、priorities.xml 設定、<br/>ItemCatalog、Compat、Audit"]
    DOM["1. 純規則 Domain<br/>ClearingHouse、LeaseRules、狀態機，<br/>只有一般數值"]
    APP --> FEAT --> BOARD --> CREW --> FOUND --> DOM
    APP -.->|在 App/Wiring.cs 接上委派| CREW
    APP -.->|App/BoardKinds.cs 每種工作一個 KindSpec| BOARD
    BOARD -.->|從不點名功能| FEAT
```

**我需要上層的東西：依序試哪些做法？在哪裡停？**

```mermaid
flowchart TD
    N["下層的程式需要某個功能"] --> F{"這是各功能<br/>共用的事實嗎？"}
    F -->|是| D["把事實移到 Crew<br/>像 ShipFacts 從 DamageControl 拆出來"]
    F -->|"不是，是決定"| W["宣告有安全預設值的委派，<br/>在 App/Wiring.cs 接上"]
    D --> C["暫存，pre-commit hook<br/>跑 inspect.ps1 check"]
    W --> C
    C -->|結構問題| S["停：改程式。<br/>不為了通過而在 tools/structure.txt<br/>加 allow"]
    C -->|通過| M["看 docs/MODULES.md 的 diff：<br/>新的依賴會出現在這裡"]
```

## 第 1 條：分層

| 層 | 資料夾 | 可以用 |
| --- | --- | --- |
| 6. 組裝 | `App`、`Dev` | 全部 |
| 5. 功能 | `Work`、`Teamwork`、`Combat`、`Medical`、`DamageControl`、`Logistics`、`Escort`、`Hauling`、`Exploration`、`Navigation`、`Duties`、`Integrations` | 彼此，以及第 1–4 層 |
| 4. 工作板 | `Board` | 第 1–3 層；從不點名功能 |
| 3. 船員共用 | `Crew` | 第 1–2 層 |
| 2. 基礎 | `Foundation` | `Domain`；不知道有哪些功能 |
| 1. 純規則 | `Domain` | 只有 .NET 基本函式庫 |

1. 資料夾只能用同一層和下層，不能用上層。`tools/structure.txt` 列出各層，`inspect.ps1 check` 負責檢查。
2. 功能之間可以互相依賴；模組索引列出誰用到誰，新的依賴會出現在 diff 裡。
3. 每個領域底下的子資料夾是一個子模組（`Medical/Triage`）。CWP 只用一個命名空間，界線靠資料夾和檢查。
4. `Integrations` 每個其他模組一個資料夾。核心和功能的程式不點名其他模組（lint R26）。

## 第 2 條：`Domain` 保持純粹

不用遊戲型別、不讀時鐘也不用亂數（時間當參數傳入）、沒有可變的靜態狀態。`structure.txt` 標成 `pure Domain`；
`inspect.ps1 structure` 和 lint R13 會檢查。重播工具（`tools/replay`）只編譯 `Domain`，所以這裡出現遊戲型別，重播的建置就會失敗。

## 第 3 條：下層呼叫上層

1. 先問共用的部分是不是該往下放：**事實**通常屬於 `Crew`，**決定**留在做決定的功能裡。
2. 不適合往下放時，下層宣告一個有安全預設值的委派，由 `App/Wiring.cs` 接上。工作板的接線在 `App/BoardKinds.cs`
   （每種工作一個 `KindSpec`、回合中的檢查、legacy 回合）和 `App/RosterClaims.cs`。
3. 每個新的委派，在同一個提交裡加進 [ARCHITECTURE](../../docs/ARCHITECTURE.zh-TW.md#下層呼叫上層) 的表。

## 第 4 條：功能自己登錄

1. 功能是所屬領域資料夾裡的靜態類別。`Register()` 回傳一個 `Module`，名稱是報告裡顯示的（繁體中文），只放需要的東西：
   `Tick`、`Release`／`Reset`／`Begin`（第 9 條）、`Sections`（它在 `priorities.xml` 的元素）、`Patches`。
2. 列進 `App/ModuleList.cs`。位置決定它的 `Tick` 什麼時候跑；清單不排序。
3. 補丁只能透過 `p.Patch`，第三個參數必須是放補丁方法的類別。補丁方法自己接住例外（`ModLog.Error`）。
4. 設定寫進 `priorities.xml` 的說明（說明加上一行註解起來的預設值），而且可以關掉。
5. 刻意改了類別或補丁之後，用 `inspect.ps1 update` 重新產生 `docs/MODULES.md` 和 `tools/patchlist.txt`，暫存前先看 diff。
   兩個檔都不手改。

## 第 5 條：共用狀態的主人

有人搶的狀態只有一個主人，其他人去問它：bot 身上帶的東西（`CarryLedger`）、物品的歸位（`Storage.HomeFor`）、空罐
（`Empties.Stow`）、砲塔座位（`Gunnery.Move`）、病人（`Patients.KindOf`、`InCare`、`IsUrgent`）、我方隊伍（`OnOurTeam()`，
lint R14）、戰鬥模式和衣物（lint R15、R16）、bot 有沒有空（`Roster.Free`、`Roster.WhyNot`）、工作目標清單（`WorkBoard.Apply`；
任何地方都不呼叫 `SortObjectives()`）。自己另寫一份這類判斷就是錯誤。

## 第 6 條：檔案

`Type.cs` 或 `Type.Part.cs`，同一個類別的部分檔在同一個資料夾，最多 400 行，每個類別和部分檔都有 `/// <summary>`。
註解用英文、說明為什麼；遊戲內文字用繁體中文加領域標籤。靜態初始化不讀其他檔案裡的欄位（LuaCs 不保證檔案順序）。

## 第 7 條：`tools/structure.txt` 的例外

`structure.txt` 接受兩種例外：`allow <型別> <它用到的型別> | 理由`（往上呼叫）和 `long <檔案> | 理由`（超過 400 行）。
目前一個都沒有。例外：

1. 是最後手段：先試過往下移共用部分（第 3 條第 1 項）、委派（第 3 條第 2 項）和拆檔，並寫下它們為什麼不適合；
2. 理由寫在同一行，註明是哪個版本加的；
3. 記進 `memory-bank/decisionLog.md`，提交內文也要提到；
4. 不可以只為了讓檢查通過而加，讓它變得不必要的那次修改要把它刪掉。

調高 `tools/ratchet.txt` 的 lint 棘輪也一樣：只有整合者在合併時改，而且只能往下調。`tools/crews/crews.txt` 和 `rounds.txt`
的每一行（2.26.0：static 欄位記的是誰的狀態、新回合怎麼處理它）寫的是關於那個欄位的事實，理由寫在同一行；為了通過檢查而寫不實的
內容也算這種例外，而且更糟：兩隊船員會不知不覺共用同一份狀態。

## 第 8 條：直接改寫和 2.22.9 的刪除

依[憲法第 14 條](../../CONSTITUTION.zh-TW.md#第-14-條直接改寫)：2.22.9（決定 D1）刪掉了 2.20.7 路徑、`cwp_board legacy`
和有遊戲紀錄佐證的還原開關。關掉就是原版：功能有自己的功能開關，功能裡的工作板程式在 `WorkBoard.Guard(kind, board)` 裡面跑
（連續出錯時本回合把那一種交給原版），修正既有行為直接取代舊程式，呼叫端、設定說明和文件在同一個提交裡更新。還暫留的
還原開關（`Fixes.KeptRestore`，lint R36 的 `// R36 kept <key> 2.22.10` 標記）只有自己是 false 時才跑舊的挑人，由 2.22.10 決定。

## 第 9 條：狀態屬於一隊船員（2.26.0）

1. 一個類別替船員隊伍記住的東西放在它的 `CrewState`（一回合）或 `SessionState`（從載入到卸載），每個類別、每隊各一個物件，經由
   `Crews.Now` 取得；一件事一個的東西放在那件事裡（工作、租約、目標）。原理見
   [ARCHITECTURE](../../docs/ARCHITECTURE.zh-TW.md#狀態放在哪裡2260)，新欄位該用哪一種見
   [CONTRIBUTING](../../CONTRIBUTING.zh-TW.md#新的欄位放哪裡2260)。
2. static 欄位只放「不管替哪一隊做事都只有一份」的東西：設定、prefab 和其他模組是什麼、世界、模組本身。`tools/ratchet.txt` 的
   `CWP130` 是 0，而且不再調高：用 static 欄位記船員隊伍的狀態，提交會被擋下。
3. 新回合就換新的 `CrewState`（`Crews.NewRound`），沒有東西需要還原。必須留到下一回合的，在 `rounds.txt` 寫明，附理由。模組的
   `Release`（舊狀態）、`Reset`（所有船員共用一份的東西）、`Begin`（新狀態）只放新物件做不到的事（`CWP138`）。活得比回合久的東西
   不能拿著 `CrewState` 裡的物件。
4. 狀態的初始值可以問時鐘、設定和世界，不能問任何一隊的狀態（`CWP137`）。只有遊戲自己的執行緒碰船員隊伍的狀態，只有 `Crews`
   建立這些物件。
5. 改變狀態的存放方式時，用 `inspect.ps1 crews prove` 檢查（`PROVE the same`，或逐一說明差異）。
