# 子法：驗證

> 上位法：[憲法](../../CONSTITUTION.zh-TW.md)第六章。[English](verification.md)

檢查什麼、什麼時候、用哪個工具，以及回報可以宣稱什麼。每項檢查找得到什麼，寫在 [TESTING](../../docs/TESTING.zh-TW.md)；
工具本身的說明在 [tools/README](../../tools/README.md)。

**有哪些檢查？各讀什麼？哪些會自己跑？**

```mermaid
flowchart LR
    subgraph OFF["離線，在貢獻者的電腦上"]
        IDX["暫存的檔案<br/>git index"] --> HOOK[".githooks/pre-commit<br/>選檢查"]
        RNG["--range 上一個標籤..HEAD"] --> HOOK
        HOOK --> SEL["選到的檢查<br/>inspect.ps1 check、lint_cwp.py、<br/>XML、grep、建置、digest.py、<br/>MACHINES、VISUALDOCS"]
        GAME["安裝的遊戲和 LuaCs<br/>tools/work/pub"] --> ALL["tools/check-all.ps1<br/>手動完整檢查"]
    end
    subgraph LIVE["在擁有者的回合裡"]
        BC["cwp_board check<br/>唯讀，隨時可以跑；<br/>回合結束時自動跑一次"]
        RR["F3 主控台：CWP 回合、CWP RESULT、<br/>CWP 稽核、紀錄行"]
        LOG["ConsoleLogs"] --> DG["tools/digest.py 摘要"]
    end
    SEL -.->|看不到遊玩中的行為| BC
```

**檢查依什麼順序跑？什麼會讓工作停下來？**

```mermaid
flowchart TD
    C["修改已暫存"] --> H["hook 印出每項選到的檢查<br/>和 PRECOMMIT 那一行"]
    H -->|選到的檢查失敗| X1["停：修好，重新暫存"]
    H -->|通過| M["提交；回報寫出選到的檢查"]
    M --> U{"遊戲或 LuaCs 更新了嗎？"}
    U -->|是| P["publicize.ps1，再跑 check-all.ps1"]
    P -->|不是 CHECK OK| X2["停：修綁定或補丁；<br/>HarmonyX 換版：先查證，再改 HarmonyVerified"]
    P -->|CHECK OK| R
    U -->|否| R{"要發布嗎？"}
    R -->|是| RC["提交 chore(X.Y.Z)"] --> G["hook 範圍模式，工作目錄要乾淨：<br/>--range 上一個標籤..HEAD"]
    G -->|"工作目錄不乾淨、有檢查失敗或略過"| X1
    G -->|通過| PL["發布；擁有者遊玩"]
    R -->|否| PL
    PL -->|cwp_board check 失敗或稽核行| HF["修正或熱修 X.Y.Z.N"]
```

## 第 1 條：沒有 CI

沒有 CI，也不會加：沒有 `.github/workflows`，沒有排程、遠端或雲端執行，沒有 pre-push hook。檢查需要安裝好的遊戲和 LuaCs，
只有貢獻者的電腦上有。

## 第 2 條：pre-commit hook

1. 每個 clone 設定一次：`git config core.hooksPath .githooks`。之後每次 `git commit` 都會跑 `.githooks/pre-commit`
   （一個小的 `sh` 腳本，呼叫 `.githooks/precommit.py`，Python 3.8 以上，只用標準函式庫）。手動跑：`sh .githooks/pre-commit`；
   加 `--dry-run` 只印出選了什麼。`precommit.py` 不用比 Python 3.8 新的語法（`SCRIPTS` 只用跑 hook 的那個 Python 編譯它，
   所以改它時也要用舊一點的版本解析一次，例如 `py -3.11`）。
2. 它**只讀改過的檔案**（暫存的，或一個範圍），選出這些檔案需要的檢查。從不跑 `check-all.ps1`、不開測試伺服器、不需要網路。
3. 每項選到的檢查印一行（`ok`、`FAILED` 或 `skipped` 加摘要）；最後一行是
   `PRECOMMIT selected=N results=N ok=N failed=N skipped=N (scope: …; only the checks above ran, not a full check)`。
   `selected` 是選到幾項檢查，`results` 是結果有幾行（`BUILD` 每次建置一行，再加 `INSPECT`、`BINDCHECK`、`CHECKPATCH`）。
   有檢查失敗時結束碼是 1，提交會停下來。
4. 需要這台電腦沒有的東西（`publicize.ps1` 產生的 `tools/work/pub`、LuaCs、遊戲、.NET SDK、PowerShell、`dotnet`）的檢查
   會標成 `skipped` 並寫出原因。暫存模式下它不會擋下提交，但回報必須寫出它被跳過；範圍模式（發布關卡）下，略過算失敗。
5. 只有擁有者要求時才用 `git commit --no-verify`，而且回報要寫出這次跳過了 hook。

選擇表在 [tools/README](../../tools/README.md#the-pre-commit-hook)（`.githooks/precommit.py` 的 `select()` 是同一張表的程式版本，
兩者一起改）。簡單說：

| 改了 | 選到 |
| --- | --- |
| 登記在 `.githooks/visual-docs.tsv` 的文件 | `VISUALDOCS` |
| `*.xml`；`tools/` 或 `.githooks/` 裡的腳本 | `XML`；`SCRIPTS` |
| `CrewWorkPriorities/CSharp/Shared` 底下的 `*.cs` | `GREPS`（A4、A8）、對這些檔案跑 `LINT` 和棘輪、`BUILD DedicatedServer` + `INSPECT`、`SAID`（2.23.1；`Texts/Lines/Said.*` 和 `medical*.xml` 也會選到）、`BINDCHECK`，碰到補丁時加 `CHECKPATCH` |
| `tools/devtest/`（2.27.0，測試通道；範圍模式下，會選到 `BUILD` 的檔案都算） | `HARNESS`（兩個版本都用 `-DevTest` 建置，再做綁定檢查）、對這些檔案跑 `LINT` |
| 客戶端程式（`CSharp/Client`、`#if CLIENT`） | 再加 `BUILD Barotrauma` |
| `tools/crews/`、`tools/ratchet.txt`（2.26.0） | `BUILD DedicatedServer` + `INSPECT`，其中 `CREWS` 那一行說明每個 static 欄位屬於誰、沒有一個記著船員隊伍的狀態，以及新回合怎麼處理那些狀態（CWP130 到 CWP138） |
| `CSharp/Shared/Domain/`、`tools/replay/`（重播建置會編譯的部分） | `MACHINES` |
| 設定相關程式（`Foundation/Configuration/`、`SchemaLayout*.cs`、功能的 `*.Settings.cs`，或含有 `new SettingsSection(`、`Fixes.Add…(`、`new SettingInfo`、`r.Bool("…")` 這類讀取呼叫的 `.cs`）、`Texts/Settings/`、模組的 `medical*.xml` | `SETTINGS`（標籤，以及每個 `fix=` 都指向現存開關） |
| `docs/generated/`、設定和狀態機的程式、`Texts/Settings/`、DOCGEN 讀的手寫文件、含 `[CWP ` 標籤、`Journal.Note(`、`Ref Rn` 或 `new SettingsSection(` 的模組 `.cs`／`.lua`（2.22.10） | `DOCGEN`（`inspect.ps1 docs -Check`：產生的文件等於程式；手寫文件提到的設定存在；A 清單和參考資料對得上） |
| `Texts/`、`tools/texts-families.txt`、呼叫 `Lines.` 的 `.cs`（2.22.10） | `TEXTS`（`Texts/Languages.xml` 的語言、同樣的 id 和佔位符、沒有沒用的 id） |
| `CHANGELOG*.md`、`docs/history/`（2.22.10） | `HISTORY`（搬過去的段落和標籤逐位元組相同；每個版本一次；最新標籤的每個版本都還找得到） |
| `workshop/`、預覽圖（2.22.10） | `STEAM`（工作坊文字的大小、預覽圖、GitHub 說明） |
| `docs/diagrams/`、`docs/images/`、`tools/diagrams/`、`render-diagrams.ps1`、`make-cards.ps1`、`make-scenes.py`、`drawing.py`、`tools/scenes/` | `DIAGRAMS`（每個圖表原始檔都算繪過：涵蓋原始檔、主題和算繪工具的算繪鍵記在 `docs/images/diagrams.tsv`，PNG 和卡片都是最新的；每張圖畫故事都是 `docs/images/scenes/scenes.tsv` 記錄的那張；每張圖片不超過 1 MiB；只比對雜湊，不算繪） |
| `tools/digest.py`、`tools/samples/` | `DIGEST` |
| `lint_cwp.py`、`ratchet.txt`、`hotpaths.txt`、某個 `Integrations/*/integration.xml` | 對整個原始碼跑 `LINT` |
| 從不 | `HARMONY`、`PUB`、對安裝遊戲的建置、檢查每一個 XML、以及（linter 和它的清單沒改時）對整個原始碼跑 lint：只在 `check-all.ps1` |

`LINT` 跑的是 `tools/lint_cwp.py`。它會一直留著，直到 Roslyn 分析器在同一份原始碼上找出一樣的問題（`memory-bank/decisionLog.md`
的決定 G10）；讓它退役的那個提交，要把這一列改成分析器建置。

## 第 3 條：發布關卡

一個版本要發布，必須讓同一個 hook 以範圍模式，對這一版改過的所有檔案通過。先做發布提交（`chore(X.Y.Z): …`，它已經以暫存模式
過了 hook），讓工作目錄是乾淨的，再跑：

```bash
sh .githooks/pre-commit --range v2.22.6..HEAD    # 在 Git Bash，從儲存庫根目錄
```

關卡要 **failed=0 而且 skipped=0**。範圍模式讀的是工作目錄，所以 `git status --porcelain` 不是空的時候，hook 會直接停下
（`STOP`，結束碼 1）；範圍模式下，略過的檢查算失敗。起點是上一個發布標籤（從 `v2.22.6` 起才有標籤；更早用上一個發布提交）。
`check-all.ps1` 不是發布關卡。2.22.7 是第一個這樣過關的版本（`docs/governance` 在它的關卡之前合併進 `dev-2.22`，決定 G1）。

## 第 4 條：`check-all.ps1`，手動的完整檢查

`tools/check-all.ps1` 全部都跑：六次建置（伺服器版和客戶端版，各對 LuaCs 參照、安裝的遊戲，2.27.0 起再加上帶測試通道的）、綁定檢查、補丁檢查、
`inspect.ps1 check`、lint、XML、紀錄摘要自我檢查、重播建置和狀態機檢查、HarmonyX 版本、設定標籤和各個 grep。
最後一行是 `CHECK OK` 或 `CHECK FAILED (n)`。

**只有**這些時候手動跑：

1. 遊戲或 LuaCs 更新之後，所有綁定都可能壞掉：先跑 `publicize.ps1`；HarmonyX 換版時先查證，再更新 `$HarmonyVerified`；
2. 擁有者要求時。

結果連同遊戲和 LuaCs 版本，寫進 `memory-bank/progress.md`。

## 第 5 條：在遊戲裡

1. 沒有單元測試。不寫重述程式自身邏輯的測試；檢查要比較兩條獨立的路，或讀回合裡真正發生的事。不可能失敗的檢查要刪掉。
2. `cwp_board check` 對擁有者真正的回合跑唯讀檢查，隨時可以打；沒有失敗時摘要行是 `[CWP 自檢] … 失敗 0`。每回合結束時也會自己跑，
   摘要寫在回合報告裡（`[CWP 回合] 自檢：… 失敗 0`）；回合進行中不跑。到 2.25.2 為止，開局約 60 秒也會跑一次，遊戲會停一下；
   哪天需要在回合中就看到結果，用 `<Board livecheck>` 打開。
3. 回合報告（`[CWP 回合]`、`[CWP RESULT]`、`[CWP 稽核]`）和紀錄說明發生了什麼；`python -I tools/digest.py <紀錄>` 可以摘要一份紀錄。
4. 擁有者在遊玩中測試。測試伺服器情境（`devtest.flag`、`cwp:scenario`）預設不跑；只在擁有者要求時，照
   [TESTING](../../docs/TESTING.zh-TW.md) 的安全步驟跑（關閉遊戲、備份、沙盒模式、絕不載入戰役、結束後還原、確認簡化物理那一行）。

## 第 6 條：可以重現的案例放哪裡

發現過一次的案例，放在之後會再跑的地方，不要在主控台試完就丟：

| 案例 | 放進 |
| --- | --- |
| 紀錄摘要必須讀得懂的紀錄格式 | `tools/samples/`（去識別化的片段加上預期的 JSON） |
| 要重新求解的工作板決定 | 給 `tools/replay/` 的錄製回合 |
| 回合裡可能被破壞的規則 | `cwp_board check` 的一個部分 |
| 曾經發布出去的錯誤 | `lint_cwp.py` 的規則或 `inspect` 的規則（CWPnnn） |

## 第 7 條：什麼算證據

| 宣稱 | 證據 |
| --- | --- |
| 修改編譯得過，結構沒壞 | hook 的輸出：選到的檢查和它們的結果行 |
| 重構沒改變任何東西 | `inspect.ps1 compare` 的輸出，每個差異都有說明 |
| 行為在遊玩中正常 | 擁有者的回合：`cwp_board check` 摘要、紀錄行和回合報告，最好同一回合有 `off` 對照 |
| 紀錄裡看得到某件事 | 對那份紀錄跑 `digest.py` 的輸出 |
| 遊戲或 LuaCs 更新後還能用 | `check-all.ps1` 的 `CHECK OK`，附上版本 |

不算證據：只有建置 0 錯誤（補丁靠名稱找目標）、沒有對照的單次執行、重述程式的測試、「應該可以」。

## 第 8 條：回報範圍

每份回報、提交內文和發布說明都要寫：

```text
Checked: pre-commit hook (staged | range v2.22.6..HEAD): <選到的檢查>; PRECOMMIT selected=N results=N ok=N failed=0 skipped=N
Skipped: <被跳過的檢查和原因，如果有>
Not checked: <例如對安裝遊戲的建置、HarmonyX、遊玩>
```

選測不能說成全部通過，被跳過的檢查不能報成通過；沒有實際玩過一局，就不能說在遊戲裡測過。
