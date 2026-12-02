# 測試說明

CWP 沒有單元測試，因為幾乎所有行為都要有遊戲在執行。所以分成兩部分：離線檢查找出編譯器發現不了的錯誤，
專用伺服器上的情境測試則確認實際行為。[English](TESTING.md)

## 離線檢查

`tools/check-all.ps1` 會執行全部檢查，最後一行必須是 `CHECK OK`：

| 步驟 | 能找到的問題 |
| --- | --- |
| 四種建置：伺服器與用戶端，各用 LuaCs 的參考組件和安裝的遊戲編譯 | 只能用其中一套編譯的程式 |
| 綁定檢查 | LuaCs 參考組件有、但安裝的遊戲沒有的型別或成員（遊戲中會出現 `MissingMethodException`） |
| 補丁檢查 | 目標方法不存在、參數型別不同，或參數名稱不同 |
| `inspect.ps1 check` | 補丁和 `patchlist.txt` 不符、寫錯類別，或功能沒列進 `ModuleList`；也會找出往上層的呼叫、分散在多個資料夾的類別、錯誤的檔名、太長的檔案、缺少或重複的說明，以及過期的模組索引 |
| `lint_cwp.py` | 曾經出現在發布版裡的錯誤 |
| XML | 無法讀取的檔案 |

遊戲更新後，請先執行 `publicize.ps1`。開發途中用 `inspect.ps1 check` 比較快（只建置一次）。

每項檢查都是為了找出編譯器看不到的錯誤。驗證 `inspect.ps1 check` 時，我們故意加入五種錯誤：往上層呼叫、補丁寫錯類別、
功能沒列進清單、檔名和類別不符、同一個類別放在兩個資料夾。編譯結果是 0 個錯誤，但檢查五個全都找到了。

## 檢查重構

如果只是移動程式碼，編譯後的行為應該完全相同。`inspect.ps1 compare` 會逐一比對每個方法：

```powershell
cd tools
.\check-all.ps1                       # 先建置舊版
Copy-Item work\cwp_*.dll C:\Temp\before\
# ……進行重構……
.\check-all.ps1
.\inspect.ps1 compare C:\Temp\before\cwp_luacs_DedicatedServer.dll work\cwp_luacs_DedicatedServer.dll renames.txt
```

另外三種建置也用同樣的方式比對。`renames.txt` 可以省略，每行寫一個移動或改名的項目：

```text
Patches::CareThreshold -> Patients::CareThreshold
OldClass -> NewClass
```

- **不用檢查**：編譯器依位置編號的內容（lambda、closure、區域函式）會比對實際內容；private 和 internal 視為相同。
- **`order`**：欄位的初始值順序變了。**`moved`**：靜態欄位和初始值一起搬到另一個類別。
  只要初始值沒有讀取其他欄位就沒有影響，請檢查列出的類別。
- **其他項目**（`CHANGED`、`GONE`、`NEW`、`SHAPE`）都要說得出原因，否則就是錯誤。

`inspect.ps1 registry order` 會依執行順序列出所有定期呼叫的函式、重置、設定段落和補丁。重構前後各存一份來比對，
就能知道順序有沒有改變。

## 實測

測試通道的程式在 `CrewWorkPriorities/CSharp/Shared/Dev`，只有在 `LocalMods/CrewWorkPriorities/devtest.flag` 存在時才會啟用。
**正式遊玩前請刪除這個檔案。**

### 開始之前

- **先關閉遊戲。** 遊戲和伺服器共用設定，測試時也不應該有人在玩。
- **備份**遊戲資料夾裡的 `serversettings.xml`、`config_player.xml`、`LuaCsSetupConfig.xml`、`creature_metrics.xml` 和
  `Data/*.xml`，以及存檔資料夾 `%LOCALAPPDATA%\Daedalic Entertainment GmbH\Barotrauma\Multiplayer`。
  另外記下存檔的雜湊值，測完就能確認存檔沒有變動。測完後請還原設定。
- **絕對不要載入戰役。** 請用沙盒模式（`gamemode 0`）。如果伺服器詢問戰役或存檔，不要回答 `y` 或數字。
- **記下 `ConsoleLogs` 和 `ServerLogs` 裡原有的檔案**，之後才分得出哪些是測試產生的。每次測試會產生幾百個紀錄檔。

### 執行步驟

1. 用 `.\install-to-game.ps1` 安裝模組。如果不想更動已安裝的版本，可以把 repo 的 `CrewWorkPriorities` 資料夾複製到
   例如 `LocalMods/CWPTest`，再把 `config_player.xml` 裡的 `LocalMods/CrewWorkPriorities/filelist.xml` 改成新資料夾的路徑。
   旗標檔和指令檔仍要放在 `LocalMods/CrewWorkPriorities`。
2. 建立空白檔案 `devtest.flag`。
3. 用隨機密碼和其他連接埠啟動伺服器，並把輸出寫到檔案。目前的測試都在 Git Bash 裡執行，輸出會原樣存下，
   使用 Windows 的字碼頁（繁體中文 Windows 為 950）。PowerShell 的 `>` 會轉換文字，還沒有試過。

   ```bash
   ./DedicatedServer.exe -name CWPTEST -password <隨機密碼> -port 27035 -queryport 27036 > server.txt 2> errors.txt
   ```

4. 等到出現 `[CWP 測試] 開發測試通道已啟用`，下一行應該是 `[CWP] 已載入設定 … 44/44 段模組設定、0 個警告`。
   兩行都沒有出現，表示模組沒有載入，請搜尋 `Compilation failed`。
5. 把指令寫進 `devtest_cmd.txt`，每行一個。請先寫到暫存檔再改名，以免伺服器讀到只寫了一半的內容。
   伺服器每秒讀取一次，讀完就刪除。`cwp:` 開頭的是測試指令，其餘的是伺服器主控台指令，例如：

   ```text
   gamemode 0
   botcount 6
   startgame
   cwp:selftest
   cwp:scenario wounded
   ```

6. 結果在 `[CWP 測試]` 開頭的行。也請查看各功能自己的紀錄（`[CWP …]`），以及有沒有出現例外。
7. 送出 `quit`。接著還原設定、核對存檔的雜湊值、刪除旗標檔，並移走測試產生的紀錄。如果用了另一個資料夾，也要把它移出 `LocalMods`。

修改程式後一定要重新啟動伺服器，因為 LuaCs 只會在啟動時編譯。**重新啟動前**，請先確認能編譯成功；
編譯失敗時模組不會載入，指令也不會被讀取。

### 指令

| 指令 | 用途 |
| --- | --- |
| `cwp:selftest` | 檢查基本功能（35 項都要通過） |
| `cwp:scenario` | 列出所有情境和選項；`cwp:scenario <名稱> [選項]` 執行其中一個 |
| `cwp:status`、`cwp:ready`、`cwp:storage`、`cwp:perf` | 和同名的主控台指令相同 |
| `cwp:bots`、`cwp:inv`、`cwp:orders [名字]`、`cwp:arms [名字]` | bot 正在做什麼、攜帶什麼、收到的指令和武器 |
| `cwp:watch [秒數]` | 每 10 秒執行一次 `cwp:bots` |
| `cwp:cpu [秒數]` | 輪流開、關 CWP 各三次，比較伺服器的 CPU 用量。測試時船員要在船上，且不要同時進行其他測試 |
| `cwp:site wreck\|beacon\|ruin\|off [名稱]`、`cwp:sites` | 設定下一回合的地點；查看這一回合有哪些地點 |
| `cwp:park`、`cwp:doors`、`cwp:look`、`cwp:leaks` | 把潛艇停到地點旁邊；查看地點的細節 |
| `cwp:physics full\|real` | 見下方說明 |
| `cwp:quiet`、`cwp:shelves` | 測試全船台詞；查看貨架上的箱子 |

在 `startgame` 前使用伺服器的 `seed <文字>` 和 `submarine <名稱>`，可以讓不同回合更容易比較。船員仍然是隨機的。

### 使用哪一種物理

沒有玩家連線時，原版會把所有玩家都當成在無限遠的地方，清醒的 bot 因此會進入**簡化物理**。在這個模式下完全拖不動人，
移動時也只使用簡化的碰撞體，和玩家在附近時的行為不同。所以測試通道預設強制使用完整物理；加上情境選項 `real`，
或使用 `cwp:physics real`，就會切回原版的距離設定。判斷移動、拖人或戰鬥的結果前，請先看紀錄裡的「簡化物理 N 個」。

### 判讀結果

下面這些錯誤都曾經造成錯誤的結論：

- **一定要對照。** 請在**同一回合**測試 `off`，因為每次的關卡、船員和房間都差很多。比較兩個版本時，請使用相同的種子、
  潛艇和地點，並多跑幾次。各跑一次什麼都證明不了。
  *例如：*在 2.14.0 的同一個地點重複同一場戰鬥，分別打死 4、3、3、4 隻怪物（共 4 隻），沒打死的已經游走了。
  滅火時間也會隨房間不同，從 5 秒到 56 秒都有。
- **等前一個情境完全結束。** 有些情境會讓 bot 在結束前無敵。在 `fire` 進行期間執行 `wounded`，沒有人會受傷。
- **確認測試真的可能失敗。** 如果一開始就符合成功條件，結果就沒有意義。
- **確認 bot 的狀態**：還活著嗎？有穿潛水衣嗎？指令真的是下給它的嗎？無敵的 bot 也不怕水壓，所以不會去找潛水衣。
- **結果說不通時**，先確認遊戲真的有執行那段程式，再考慮補救（參考上面的簡化物理）。
- **發生很快的事情**，每秒檢查 10 次也可能漏掉，請改為計算紀錄的行數。
- **伺服器沒有玩家時，怪物很少行動**，而且要靠近潛艇，砲塔才會開火。`boss` 和 `battle` 用來看誰去操作哪座砲塔；
  真正的戰鬥請使用 `fight`。
- **船外的物品會下沉**，所以情境會把它們固定在原位。

### 這裡測不到的部分

真正的玩家、中途加入或離開、網路延遲，以及大部分的模組組合。敵對站點、Thalamus 和自動砲塔則完全沒有測過。
回報結果時請一併說明。

## 參考結果

2.15.0，2026 年 12 月 1 日。沒有玩家連線，使用完整物理，潛艇為 K-01 Nautilus，約 70 個模組：

| 項目 | 結果 |
| --- | --- |
| 載入 | 44/44 段設定、0 個警告、67 個功能都沒有錯誤、補丁修改 59 個原版方法 |
| `selftest` | 35/35 |
| `fire` | 有滅火班（3 人）：2 人前往，分別花 6 秒和 7 秒滅火。起火點在槍炮庫時：去了 5 人花 22 秒、去了 3 人花 20 秒；去了 5 人的原因還不清楚（2.14.0 測了五次，都在其他房間，最多去 2 人）。沒有滅火班：5 人前往，花 7 秒和 9 秒。 |
| `wounded` | 退下來，由醫師治療，約 20 秒後回去工作 |
| `triage` | 醫師先治療剩下時間較少的人，兩個人都活下來 |
| `hatch` | 20 趟都完成，平均每趟 2.4 秒 |
| `mine near` | 6 個礦全部採下、帶回來並收好 |
| `haul` | 分三趟把 3 件物品都帶回船上（約 110 秒）。一套潛水服收進潛水服櫃，另外兩件沒有櫃子放得下，放在地上 |
| `fight` | 沉船 *Kastrull* 和信標站 *Asumus*：各花 26 秒，4 隻怪物全部打死。沉船 *Barsuk* 測試四次：分別打死 2、3、3、4 隻（共 4 隻；2.14.0 為 4、3、3、4 隻） |
| `cpu 40`（船員閒置） | 開啟 CWP 時，每秒約多用 7 毫秒（179.6 與 172.7 ms/s） |

每項只測了一到四次，小差異不代表有變化。
