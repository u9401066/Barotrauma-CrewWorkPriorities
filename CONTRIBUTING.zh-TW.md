# 貢獻指南

歡迎回報問題、提供想法或送 pull request。[English](CONTRIBUTING.md)

程式怎麼組成請看[程式架構](docs/ARCHITECTURE.zh-TW.md)，測試方式看[測試說明](docs/TESTING.zh-TW.md)，
遊戲本身容易踩到的問題看[原版注意事項](docs/VANILLA-NOTES.zh-TW.md)。

## 一個修改怎麼進來

**貢獻可以動到哪些地方？會跨過哪些邊界？**

```mermaid
flowchart LR
    subgraph R["repo（以這裡為準）"]
        S1["程式：CrewWorkPriorities/CSharp/Shared<br/>App、功能、Board、Crew、Foundation、Domain"]
        S2["內容：priorities.xml、Orders.xml、<br/>Texts/、medical.xml、Integrations/"]
        S3["文件：README、CHANGELOG、docs/<br/>（英文＋.zh-TW.md 成對）"]
        S4["記憶庫：memory-bank/"]
        S5["工具規則：tools/structure.txt、<br/>tools/lint_cwp.py、tools/ratchet.txt"]
        S6["自動產生：tools/patchlist.txt、<br/>docs/MODULES.md"]
        S7["可重現的案例：tools/samples、<br/>cwp_board check 的檢查組（Dev/）"]
    end
    H["pre-commit hook：<br/>.githooks/pre-commit"]
    subgraph X["repo 以外"]
        X1["遊戲裡的副本：<br/>LocalMods/CrewWorkPriorities"]
        X2["Steam 工作坊"]
        X3["GitHub：標籤和 Release"]
    end
    S5 -->|"只往下層呼叫、lint 規則"| S1
    S1 -->|"inspect.ps1 update 產生，不手改"| S6
    R -->|"git commit：只看暫存的檔案"| H
    R -->|"install-to-game.ps1"| X1
    X1 -->|"sync-from-game.ps1，邊玩邊調的設定"| R
    R -->|"發布"| X2
    R -->|"發布"| X3
```

**一個修改從想法到發布依序經過哪些步驟？在哪裡會停下來？**

```mermaid
flowchart TD
    A["一個修改：先寫文件和規格，再寫程式"] --> B{"放在對的層嗎？<br/>（資料夾只用自己這層和下層）"}
    B -->|"需要上層"| B1["停：在 App 接線<br/>（下層呼叫上層）"] --> B
    B -->|"是"| C["開發中跑 inspect.ps1 check；<br/>改了補丁或類別就跑 inspect.ps1 update"]
    C --> D["git add：程式、自動產生的檔案、<br/>成對的兩份文件、記憶庫"]
    D --> E["git commit 觸發 .githooks/pre-commit：<br/>只依暫存的檔案挑檢查"]
    E -->|"挑中的檢查失敗"| E1["停：修好，再暫存一次"]
    E1 --> D
    E -->|"挑中的檢查通過"| F{"文件、圖和記憶庫<br/>跟上這次修改了嗎？"}
    F -->|"沒有"| F1["停：在同一個提交裡補上"]
    F1 --> D
    F -->|"有"| G["提交：type(scope): subject"]
    G --> H["install-to-game.ps1、實際遊玩、<br/>回合裡的 cwp_board check"]
    H --> I["發布：.githooks/pre-commit --range<br/>上一個標籤..HEAD"]
    I -->|"失敗"| E1
    I -->|"通過"| J["打標籤 vX.Y.Z、GitHub Release、<br/>Steam 工作坊"]
    U["遊戲或 LuaCs 更新了，<br/>或維護者要求"] -.-> U1["publicize.ps1，再跑 check-all.ps1：<br/>全量檢查"]
```

## 回報問題

請使用 issue 範本，並附上：

- 那一局的主控台紀錄：`Barotrauma/ConsoleLogs/DebugConsoleLog_*.txt`（如果你是房主，請附檔名有 `Server` 的那一份）。
  關閉遊戲時才會寫入。開著 `cwp_trace` 時的紀錄特別有幫助。
- `cwp_status` 和 `cwp_compat` 的輸出，以及模組清單。

## 準備環境

需要 Windows、Barotrauma 1.15.x、[LuaCs](https://steamcommunity.com/sharedfiles/filedetails/?id=2559634234)
（已訂閱並啟動過一次，電腦裡才會有參考組件）、.NET SDK（開發時使用 6.0）、Python 3，建議再安裝 PowerShell 7。

```powershell
git clone https://github.com/u9401066/Barotrauma-CrewWorkPriorities.git
cd Barotrauma-CrewWorkPriorities\tools
.\publicize.ps1     # 第一次執行，之後每次遊戲更新後再執行
git config core.hooksPath .githooks   # 只要一次：啟用 pre-commit hook（平常的檢查）
# .\check-all.ps1 不是設定步驟：只在遊戲或 LuaCs 更新後，或擁有者要求時才跑（憲法第 20 條）
```

Steam、LuaCs 或 SDK 裝在別的位置時，請設定 `BAROTRAUMA_DIR`、`LUACS_DIR` 或 `CSC_DLL`（見 `tools/env.ps1`）。

## 開發流程

**以 repo 為準。** 遊戲執行的是 `LocalMods/CrewWorkPriorities` 裡的副本。

1. 開新分支，在 repo 裡修改。
2. 開發途中用 `.\inspect.ps1 check` 檢查（只編譯一次，幾秒完成）。如果是刻意新增或修改補丁、類別，就執行
   `.\inspect.ps1 update`，再查看 `tools/patchlist.txt` 和 `docs/MODULES.md` 的差異。這兩個檔案都不要手動修改。
   改了設定、標籤、主控台標記（`LogAreas`）、狀態機或回合報告，就執行 `.\inspect.ps1 docs`：它會從程式重寫
   `docs/generated/SETTINGS.md`、`MACHINES.md` 和 `F3-TAGS.md`，以及主選單顯示的設定（`CrewWorkPriorities/Config/MainMenu.xml`、`Texts/MainMenu/`）。**產生的文件從不手改**；hook 的 DOCGEN 檢查（`inspect.ps1 docs -Check`）
   在它和程式給的內容不同時失敗，手寫文件提到不存在的設定時也會失敗。
3. 暫存修改（`git add`）後提交。pre-commit hook **只依暫存的檔案**挑檢查，會印出挑了哪些；有一項失敗就擋下提交，
   修好再暫存一次。不要跳過它（`--no-verify`）。hook 通過只代表挑中的檢查通過，不能說成全部通過。
4. 關閉遊戲，執行 `.\install-to-game.ps1`。它會換掉 `LocalMods` 裡的模組，並把舊版保留在 `tools/work/backups`。
5. 在遊戲或專用伺服器上測試（見[測試說明](docs/TESTING.zh-TW.md)）。LuaCs 會在遊戲或伺服器啟動時編譯，所以每次修改後都要重新啟動。

只有遊戲裡的副本改過內容時，才使用 `sync-from-game.ps1`，例如邊玩邊調整的 `priorities.xml`。它會讓 repo 變得和遊戲副本一模一樣，
所以可能蓋掉你的修改時會拒絕執行。

**`check-all.ps1` 不是日常步驟。** 它把所有建置和檢查全部跑一遍，只在遊戲或 LuaCs 更新後（任何綁定都可能壞掉）、
或維護者要求時才跑。

**文件先行，而且放在同一個提交。** 先改規格或文件，再改程式，然後一起提交：成對的兩份（`X.md` 和 `X.zh-TW.md`）、
這次改到的行為的 Mermaid 圖、更新紀錄，以及 `memory-bank/`（先 progress，再 activeContext，再 decisionLog）。

**直接取代，不要新舊並存。** CWP 還在早期開發，修改就是取代舊做法：刪掉被取代的程式、設定和開關，
在同一個修改裡更新所有呼叫端和文件；歷史留在更新紀錄和發布標籤裡。

**提交訊息**採用 Conventional Commits：`<type>(<scope>): <subject>`。type 是 `feat`、`fix`、`docs`、`refactor`、
`test` 或 `chore`，scope 是領域或版本（`feat(medical): …`、`fix(2.22.7): …`）。內文說明原因；有 AI 一起寫時，
加上一行 `Co-Authored-By:`。

## 新增功能

每項功能都是一個靜態類別，放在所屬領域的資料夾。下面是完整的範例，可以通過所有檢查。
它數的次數屬於船員隊伍，所以 `said` 放在它的 `CrewState`：先寫成 `private static int said;`，再用 `.\inspect.ps1 crews convert Thanks`
搬過去，這個指令也會寫好 `Thanks.CrewState.cs`（[新的欄位放哪裡](#新的欄位放哪裡2260)）。每回合開始都換新的物件，所以這裡不用把次數歸零。

```csharp
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>A bot that was just treated thanks whoever did it.</summary>
    internal static partial class Thanks
    {
        internal static Module Register() => new Module("道謝")
        {
            Sections = new[] { new SettingsSection("Thanks", Settings.Load) },
            Patches = p => p.Patch(typeof(AIObjectiveRescue), "OnCompleted", typeof(Thanks), postfix: nameof(TreatedPostfix))
        };

        /// <summary>&lt;Thanks&gt;: whether bots say thank you, and how often.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Cooldown = 120f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Cooldown = r.Float("cooldown", 120f, 10f, 3600f);
            }
        }

        private static ref int said => ref Mine.said;

        /// <summary>For cwp_status.</summary>
        internal static string Summary() => $"道謝 {said} 次";

        public static void TreatedPostfix(AIObjectiveRescue __instance)
        {
            try
            {
                if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
                var patient = __instance.Target;
                if (patient == null || !Config.IsManagedBot(patient)) { return; }
                if (Speech.Say(patient, Talk.Chatter, Topic.Medic, "謝謝，好多了！", "cwpthanks", Settings.Cooldown)) { said++; }
            }
            catch (Exception e) { ModLog.Error("Thanks", e); }
        }
    }
}
```

1. **放在適合的位置**，這裡是 `Medical/Thanks/Thanks.cs`。類別要有 `/// <summary>`，它會出現在模組索引裡。
2. **登錄功能**。`Register()` 會回傳一個 `Module`，名稱會顯示在報告中（和其他遊戲內文字一樣用繁體中文）。只寫需要的部分：
   - `Tick`：每次有 bot 重新排序工作時都會呼叫。請使用自己的計時器，每秒被呼叫幾百次都算正常。
   - `Release`、`Reset`、`Begin`：只給「換新物件」做不到的事，大多數功能都不需要。`Release` 處理上一回合的狀態，把它放到外面的東西
     收回來，例如掛在角色上的處理函式、租約。`Reset` 讓所有船員共用一份的東西重新開始。`Begin` 處理新的狀態，例如讀檔。
   - `Sections`：你在 `priorities.xml` 裡用的元素。沒有登錄的元素會被當成打錯字。
   - `Patches`：見下方說明。
3. **加進 `App/ModuleList.cs`**。位置決定 `Tick` 的順序，只有當功能會決定 bot 下一步要做什麼時，順序才重要。
4. 在 `priorities.xml` **寫下設定說明**：加進說明文字，並用註解附上一行預設值。每項功能都要能關閉。
5. 如果有值得看的資訊，在 `Reports.Status` 加一行，讓 `cwp_status` 顯示。
6. 執行 `.\inspect.ps1 update`，查看索引和補丁清單的變化，再和程式一起暫存；hook 會挑出它們需要的檢查。
7. 讓它在執行的地方查得到：在 `cwp_board check` 的某個檢查組（`Dev/DevTest.*`）加一行只讀檢查；可重現的案例放進
   `tools/samples`（附預期結果），不要寫用完就丟的腳本。不要寫重複程式邏輯的單元測試。只有要求在伺服器上跑時，
   才在 `tools/devtest/DevTest.Scenarios.cs`（不在模組裡）加情境（最好附 `off` 對照）。

### 新的欄位放哪裡？（2.26.0）

**有個值會在遊戲中改變：它是誰的，該放哪裡？**

```mermaid
flowchart TD
    F["一個會變的新值"] --> T{"每個 bot、工作、租約、<br/>目標或裝置各一個？"}
    T -->|"是，而且已有這種物件"| O["放進那個物件的欄位"]
    T -->|否| W{"不管替哪一隊做事都一樣？<br/>設定、prefab、世界、模組本身"}
    W -->|是| S["static 欄位；CREWS 檢查看不出來時，<br/>在 crews.txt 加一行 shared 和理由"]
    W -->|"否，是船員隊伍的"| R{"要留到下一回合？"}
    R -->|否| C["CrewState：每回合<br/>從初始值開始"]
    R -->|是| L["SessionState：在 rounds.txt<br/>加一行 session 和理由"]
```

最後兩種照平常寫一個 `private static` 欄位（要留到下一回合的，連同 `rounds.txt` 裡的那一行），`git add` 後執行
`.\inspect.ps1 crews convert <類別>`：它把欄位搬進 `Class.CrewState.cs`，原處留下同名的屬性，並證明其他部分沒有變。只用名稱或編號查的表
可能是大家共用的快取，所以 `convert` 要先知道它是誰的：`session` 那一行，或（每回合重新開始的）在 `crews.txt` 加一行 `crew`。自己寫也是同樣兩行：`CrewState` 裡的欄位，和類別裡的
`private static ref double next => ref Mine.next;`（`readonly` 的清單或表：`private static List<Item> found => Mine.found;`）。
hook 會擋下的：屬於船員隊伍的 static 欄位（`CWP130`）、留到下一回合卻沒寫理由的欄位（`CWP131`）、去問船員隊伍狀態的初始值（`CWP137`），
以及在 `Release`、`Reset`、`Begin` 裡設定本來就會換新的東西（`CWP138`）。原理見
[狀態放在哪裡](docs/ARCHITECTURE.zh-TW.md#狀態放在哪裡2260)。

欄位在回合開始時該是什麼，就寫成它的初始值；初始值可以問時鐘、設定或世界：`next = GameClock.Now + 30.0`。需要在**遊戲進行中**忘掉
東西時（設定改了、停靠了），另外寫一個方法，名稱說明它做什麼（`PlanAgain`、`ForgetWalks`），不要叫 `Reset`。

### 可以少走冤枉路的規則

- **只在模擬 bot 的那一端執行**：檢查 `Config.IsAuthority` 和 `Config.Enabled`；判斷 bot 用 `Config.IsManagedBot`。
- **玩家指令永遠優先**：自動工作的優先度要低於 60。
- **不要讓 bot 全知**：對某件事做出反應前，先問 `Awareness`。
- **依功能辨識物品**（`ItemCatalog`、`Weapons`、標籤），不要看名稱或識別碼。
- **拿放東西都透過 `Managed` 安排**，不要直接用原版的 `AddObjective`，否則新的一趟會取代 bot 正在做的事。
- **說話一律用 `Speech.Say`**，並給一個識別碼（`cwp…`），系統才能避免重複。
- **不要往上層呼叫**。下層真的需要某個功能時，請看[程式架構](docs/ARCHITECTURE.zh-TW.md#下層呼叫上層)。
- **船員做的事不要用 static 欄位記**（2.26.0）：兩隊船員會共用它（[該放哪裡](#新的欄位放哪裡2260)）。`Submarine.MainSub` 也一樣
  （lint R42）：用傳進來的潛艇，或問 `HomeScope`。
- **決定也要寫進紀錄**，不要只記錄錯誤。例如 `[CWP 滅火] … → …`，說明發生什麼事和原因。大部分問題都是從玩家的紀錄找到的。

### 修改原版方法

- 一律在 `Register()` 裡用 `p.Patch`。檢查原版方法是否存在、相容性報告和 `patchlist.txt` 都靠它。
- 公開的原版方法用 `nameof`，非公開的用字串。有多載時，也要指定參數型別（`args`）。
- 第三個參數必須是補丁方法所在的類別。Harmony 依名稱尋找方法，所以寫錯時編譯會過，執行時卻裝不上。`inspect.ps1 check` 會找到這種錯誤。
- Harmony 依**參數名稱**傳入資料（`__instance`、`__result`、`___私有欄位`，或和原版同名的參數）。
- 補丁要自己攔截例外，否則出錯時會弄壞原版程式。
- 如果 CWP 的其他補丁也改了同一個方法，請指定 `priority`（`Patcher.First`、`Middle`、`Last`）。
- 先看原版程式碼，可以用 `ilspycmd` 反編譯 `DedicatedServer.dll`。方法簽章會隨遊戲版本改變，LuaCs 的參考組件也可能比遊戲舊。
  兩邊不一樣時，請透過 `Compat` 呼叫。

### 新增指令

指令是遊戲內容，要加進 `Orders.xml` 和 `Texts/` 裡每種語言的檔案。現有的四個指令都是在原版 `CreateObjective` 的 prefix
（`Escort.CreateObjectivePrefix`）中建立工作目標。再次下達同一道指令時，原版會在呼叫 `CreateObjective` **之前**，
先從 `CurrentOrders` 移除舊指令。所以要找正在執行的目標，請自己另外記錄。

### 新增一種語言

語言只是資料：表裡的一列加上它的檔案，程式裡沒有寫死任何語言。

1. **表裡的一列。**在 `CrewWorkPriorities/Texts/Languages.xml` 加一個 `<language>`，檔案開頭的註解說明每個屬性。`name` 是遊戲自己對這種語言的
   名稱（遊戲 `Content/Texts/<語言>` 檔案裡的 `language="…"`），`file` 是 CWP 檔名裡用的字，`native` 是設定視窗顯示的名字。還沒翻完時不要寫 `complete`。
2. **設定視窗。**把 `Texts/Settings/Labels.English.xml` 和 `Menu.English.xml` 複製成 `….<file>.xml`，改掉開頭的 `language="…"`，翻譯標籤之間的文字。
   標籤和 `[方括號裡的字]` 不要動。
3. **船員的台詞。**每個 `Texts/Lines/*.English.xml`（`Said` 除外）和 `Texts/English.xml`（指令輪盤的指令）也一樣。
4. **寫在程式裡的台詞。**`python tools/texts.py missing <file> said > todo.tsv` 會列出來（鍵、繁體中文、位置、`[0]`、`[1]` 是什麼、英文）；把
   `鍵<TAB>譯文` 一行一句寫好，用 `python tools/texts.py fill <file> done.tsv` 交回去，它會寫出 `Said.<file>.xml` 和 `filelist.xml` 的那一行。
   把 `said` 換成 `log` 就是翻譯 F3 和紀錄檔，這部分可以不做。
5. **`filelist.xml`。**每個複製出來的檔案加一行 `<Text file="…" />`。
6. **進遊戲看。**檔案都在，視窗的「Language / 語言」清單裡就會有它。缺的文字先用那一列的 `fallback` 語言，再用英文，所以沒翻完也能試用，甚至發行。
7. **宣告翻完了。**除了 F3 之外都有就寫 `complete="lines"`（連 F3 也有就寫 `complete="true"`）：之後每句新文字，發行前都會檢查有沒有。

不用這些工具也能幫忙：開 pull request 或 issue 附上一個翻好的檔案就很歡迎，只改一句也可以。玩家、物品和房間的名稱來自遊戲或模組，不在這裡翻譯。

## 程式風格

- 註解和 `<summary>` 用英文；遊戲內的文字（名稱、bot 對話、主控台、設定說明）在程式裡用繁體中文寫，玩家看到的是自己選的語言
  （[語言](docs/ARCHITECTURE.zh-TW.md#核心概念)）。
- 註解說明**為什麼**這樣寫，特別是為了避開原版行為的程式，不要只是重複程式碼的意思。
- 維持現有寫法：縮排 4 個空格，大括號獨立一行，型別很明顯時用 `var`。檔案使用不含 BOM 的 UTF-8。
- 檔案最多 400 行，檔名是 `Type.cs` 或 `Type.Part.cs`。細節請看[程式架構](docs/ARCHITECTURE.zh-TW.md#檔案)。

## Pull request

- 每個提交都通過了 pre-commit hook。寫出它挑了哪些檢查；沒跑全量檢查就不要說全部通過。
- 說明對玩家有什麼影響、測試了什麼、怎麼測的，也寫出還沒測試的部分。
- 如果會改變 bot 的行為，請附上紀錄片段或情境測試結果；可以的話，也附上 `off` 對照。
- 如果只是移動程式碼，請附上 `inspect.ps1 compare` 的結果，並說明每一項差異（[做法](docs/TESTING.zh-TW.md#檢查重構)）。
- 玩家會感受到的變化，要寫進中英文兩份更新紀錄。

## 發布新版本

1. 更新 `CrewWorkPriorities/filelist.xml` 的版本（`modversion`）。版本號是 `主版.次版.修訂`；已發布版本的緊急修正再加第四碼（`2.22.0.2`）。如果已在更新的遊戲版本上測過，也更新 `gameversion`。
2. 把變更寫進 `CHANGELOG.md`、`CHANGELOG.zh-TW.md`、`workshop/changenote.txt` 和 `priorities.xml` 裡的說明。
   `CHANGELOG` 保留新版和前一版（目前這條線有總覽的話也留著）；更舊的段落原文搬到 `docs/history/`（HISTORY 檢查會和標籤比對）。更新說明寫**上次上傳到 Steam 之後的內容**（一版或好幾版），
   和工作坊說明一樣不超過 7,800 個 UTF-8 位元組（STEAM 檢查）。需要時，也更新兩份 README、`docs/COMPATIBILITY*.md`、
   工作坊說明和 `workshop/github-about.txt`，並執行 `.\inspect.ps1 docs`。
3. 提交（`chore(X.Y.Z): …`），再在乾淨的工作目錄上，對這個版本改過的所有檔案跑 hook：
   `sh .githooks/pre-commit --range <上一個發布標籤>..HEAD`（例如 `v2.22.6..HEAD`），最後必須是 `failed=0` 而且 `skipped=0`。
   只有從上一版到現在遊戲或 LuaCs 有更新時，才另外跑 `check-all.ps1`。接著實際遊玩測試（[測試說明](docs/TESTING.zh-TW.md)）。
4. 在那個提交上建立 `release-X.Y.Z` 分支和附註標籤（`git tag -a v2.22.7 -m "CWP 2.22.7"`）。推送它們，為這個標籤建立
   GitHub Release，再[發布到 Steam 工作坊](workshop/README.md)（[Git 流程子法](.github/bylaws/git-workflow.zh-TW.md)第 4 條）。

## 授權

貢獻的內容適用本專案的 [MIT 授權](LICENSE)。
