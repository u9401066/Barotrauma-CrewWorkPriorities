# 貢獻指南

歡迎回報問題、提供想法或送 pull request。[English](CONTRIBUTING.md)

程式怎麼組成請看[程式架構](docs/ARCHITECTURE.zh-TW.md)，測試方式看[測試說明](docs/TESTING.zh-TW.md)，
遊戲本身容易踩到的問題看[原版注意事項](docs/VANILLA-NOTES.zh-TW.md)。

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
.\check-all.ps1     # 最後一行必須是 CHECK OK
```

Steam、LuaCs 或 SDK 裝在別的位置時，請設定 `BAROTRAUMA_DIR`、`LUACS_DIR` 或 `CSC_DLL`（見 `tools/env.ps1`）。

## 開發流程

**以 repo 為準。** 遊戲執行的是 `LocalMods/CrewWorkPriorities` 裡的副本。

1. 開新分支，在 repo 裡修改。
2. 開發途中用 `.\inspect.ps1 check` 檢查（只編譯一次，幾秒完成）。如果是刻意新增或修改補丁、類別，就執行
   `.\inspect.ps1 update`，再查看 `tools/patchlist.txt` 和 `docs/MODULES.md` 的差異。這兩個檔案都不要手動修改。
3. 提交前執行 `.\check-all.ps1`。
4. 關閉遊戲，執行 `.\install-to-game.ps1`。它會換掉 `LocalMods` 裡的模組，並把舊版保留在 `tools/work/backups`。
5. 在遊戲或專用伺服器上測試（見[測試說明](docs/TESTING.zh-TW.md)）。LuaCs 會在遊戲或伺服器啟動時編譯，所以每次修改後都要重新啟動。

只有遊戲裡的副本改過內容時，才使用 `sync-from-game.ps1`，例如邊玩邊調整的 `priorities.xml`。它會讓 repo 變得和遊戲副本一模一樣，
所以可能蓋掉你的修改時會拒絕執行。

## 新增功能

每項功能都是一個靜態類別，放在所屬領域的資料夾。下面是完整的範例，可以通過所有檢查：

```csharp
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>A bot that was just treated thanks whoever did it.</summary>
    internal static class Thanks
    {
        internal static Module Register() => new Module("道謝")
        {
            Reset = () => said = 0,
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

        private static int said;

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
   - `Reset`：每回合開始時呼叫，清掉只屬於上一回合的資料。忘了清，問題可能到第二回合才出現。
   - `Sections`：你在 `priorities.xml` 裡用的元素。沒有登錄的元素會被當成打錯字。
   - `Patches`：見下方說明。
3. **加進 `App/ModuleList.cs`**。位置決定 `Tick` 的順序，只有當功能會決定 bot 下一步要做什麼時，順序才重要。
4. 在 `priorities.xml` **寫下設定說明**：加進說明文字，並用註解附上一行預設值。每項功能都要能關閉。
5. 如果有值得看的資訊，在 `Reports.Status` 加一行，讓 `cwp_status` 顯示。
6. 執行 `.\inspect.ps1 update`，再執行 `.\check-all.ps1`，並查看索引和補丁清單的變化。
7. 在 `Dev/DevTest.Scenarios.cs` 加入測試情境。最好也提供 `off` 對照，讓人看到沒有這個功能時的情況。

### 可以少走冤枉路的規則

- **只在模擬 bot 的那一端執行**：檢查 `Config.IsAuthority` 和 `Config.Enabled`；判斷 bot 用 `Config.IsManagedBot`。
- **玩家指令永遠優先**：自動工作的優先度要低於 60。
- **不要讓 bot 全知**：對某件事做出反應前，先問 `Awareness`。
- **依功能辨識物品**（`ItemCatalog`、`Weapons`、標籤），不要看名稱或識別碼。
- **拿放東西都透過 `Managed` 安排**，不要直接用原版的 `AddObjective`，否則新的一趟會取代 bot 正在做的事。
- **說話一律用 `Speech.Say`**，並給一個識別碼（`cwp…`），系統才能避免重複。
- **不要往上層呼叫**。下層真的需要某個功能時，請看[程式架構](docs/ARCHITECTURE.zh-TW.md#下層呼叫上層)。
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

指令是遊戲內容，要加進 `Orders.xml` 和 `Texts/` 裡的三個語言檔。現有的四個指令都是在原版 `CreateObjective` 的 prefix
（`Escort.CreateObjectivePrefix`）中建立工作目標。再次下達同一道指令時，原版會在呼叫 `CreateObjective` **之前**，
先從 `CurrentOrders` 移除舊指令。所以要找正在執行的目標，請自己另外記錄。

## 程式風格

- 註解和 `<summary>` 用英文；遊戲內的文字（名稱、bot 對話、主控台、設定說明）全部用繁體中文。
- 註解說明**為什麼**這樣寫，特別是為了避開原版行為的程式，不要只是重複程式碼的意思。
- 維持現有寫法：縮排 4 個空格，大括號獨立一行，型別很明顯時用 `var`。檔案使用不含 BOM 的 UTF-8。
- 檔案最多 400 行，檔名是 `Type.cs` 或 `Type.Part.cs`。細節請看[程式架構](docs/ARCHITECTURE.zh-TW.md#檔案)。

## Pull request

- `check-all.ps1` 最後必須是 `CHECK OK`。
- 說明對玩家有什麼影響、測試了什麼、怎麼測的，也寫出還沒測試的部分。
- 如果會改變 bot 的行為，請附上紀錄片段或情境測試結果；可以的話，也附上 `off` 對照。
- 如果只是移動程式碼，請附上 `inspect.ps1 compare` 的結果，並說明每一項差異（[做法](docs/TESTING.zh-TW.md#檢查重構)）。
- 玩家會感受到的變化，要寫進中英文兩份更新紀錄。

## 發布新版本

1. 更新 `CrewWorkPriorities/filelist.xml` 的版本（`modversion`）。如果已在更新的遊戲版本上測過，也更新 `gameversion`。
2. 把變更寫進 `CHANGELOG.md`、`CHANGELOG.zh-TW.md`、`workshop/changenote.txt` 和 `priorities.xml` 裡的說明。
   需要時，也更新兩份 README、`docs/COMPATIBILITY*.md` 和工作坊說明。請特別核對數字：設定段落（`44/44`）和補丁修改的方法數（`59`）。
3. 執行 `check-all.ps1` 和[實測](docs/TESTING.zh-TW.md)。
4. 提交並推送，再[發布到 Steam 工作坊](workshop/README.md)。

## 授權

貢獻的內容適用本專案的 [MIT 授權](LICENSE)。
