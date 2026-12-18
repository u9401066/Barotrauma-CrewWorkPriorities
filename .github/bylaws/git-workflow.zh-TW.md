# 子法：Git 工作流程

> 上位法：[憲法](../../CONSTITUTION.zh-TW.md)第三、四、六章。[English](git-workflow.md)

分支、每次提交前要更新什麼、提交訊息的格式，以及怎麼發布一個版本。

**有哪些分支？工作怎麼在它們之間流動？**

```mermaid
flowchart LR
    K["wf/K1 ... wf/K4<br/>每個一個工作包，<br/>各自一個 worktree"] -->|整合者合併| D["dev-X.Y<br/>一條設計路線的整合"]
    T["主題分支<br/>一個修改，例如 wp-medical"] --> D
    D -->|通過發布關卡| R["release-X.Y.Z<br/>加附註標籤 vX.Y.Z"]
    R --> M["main<br/>玩家手上的版本"]
    R -->|已發布版本的錯誤| H["hotfix-X.Y.Z.N"]
    H --> R2["release-X.Y.Z.N<br/>加標籤 vX.Y.Z.N"]
    R2 --> M
    R -.->|說明取自中英文 CHANGELOG| G["GitHub Release<br/>先繁體中文，再英文"]
```

**提交前、發布前要依序做什麼？什麼會擋下我？**

```mermaid
flowchart TD
    A["1 memory-bank：progress、activeContext、decisionLog"] --> B["2 README.md 和 README.zh-TW.md"]
    B --> C["3 CHANGELOG.md 和 CHANGELOG.zh-TW.md"]
    C --> D["4 ROADMAP.md 和 ROADMAP.zh-TW.md"]
    D --> E["5 文件和 Mermaid 圖，<br/>inspect.ps1 update 產生 MODULES.md 和 patchlist.txt"]
    E --> F["git add，pre-commit hook<br/>跑暫存檔案選到的檢查"]
    F -->|檢查失敗| X["停：修好，重新暫存"]
    F -->|通過| G["git commit：type(scope): subject"]
    G --> H{"要發布嗎？"}
    H -->|不用| Z["完成"]
    H -->|"要：這次是 chore(X.Y.Z) 提交"| R["工作目錄乾淨後<br/>sh .githooks/pre-commit --range 上一個標籤..HEAD"]
    R -->|"工作目錄不乾淨、檢查失敗或略過"| X
    R -->|"failed=0 而且 skipped=0"| T["在那個提交上建發布分支和附註標籤、推送、<br/>GitHub Release，再由擁有者在遊戲裡上傳"]
```

## 第 1 條：分支

| 分支 | 是什麼 | 規則 |
| --- | --- | --- |
| `main` | 玩家手上的版本：最新的發布 | 只有發布和熱修會進來。不強制推送。 |
| `dev-X.Y`（單一步驟可用 `dev-X.Y.Z`） | 一條設計路線的整合，例如 `dev-2.22` | 整合者在這裡合併工作包、跑審查。 |
| `wf/K1` … `wf/K4` | 一個版本步驟的一個工作包，各自在自己的 git worktree | 從該步驟的契約提交（`C0`）開始，交回時附上自己的 `NOTES-K*`，由整合者合併。 |
| 主題分支 | 一個修改（`wp-medical`、`feature/surgery-bed`…） | 短期使用；合併進 `dev-X.Y`。 |
| `hotfix-X.Y.Z.N` | 已發布版本的修正 | 只修錯；之後成為 `release-X.Y.Z.N`，並合併進下一個步驟（2.22.1 包含 2.22.0.1 和 2.22.0.2）。 |
| `release-X.Y.Z(.N)` | 發布時的那個提交 | 永久保留，不移動。 |

1. 2.22.6 起，每次發布都在發布提交上打**附註標籤** `vX.Y.Z` 或 `vX.Y.Z.N`（`git tag -a v2.22.7 -m "CWP 2.22.7"`）。
   標籤不移動、不刪除。
2. 只有整合者在合併時改 `tools/ratchet.txt`，而且只能往下調。
3. 會毀掉東西的操作（`reset --hard`、強制推送、刪掉別人在用的分支）要擁有者要求才能做。

## 第 2 條：每次提交前

照這個順序。只有修改真的沒碰到某一步時才跳過。

| # | 什麼 | 什麼時候 |
| --- | --- | --- |
| 1 | **Memory Bank**（`memory-bank/`） | 重要操作一律要；見 [Memory Bank 子法](memory-bank.zh-TW.md)。不能跳過。 |
| 2 | **README 中英文** | 玩家會看到新東西、指令或設定改了、裡面的數字變了 |
| 3 | **CHANGELOG 中英文** | 玩家感受得到的變化；給開發者的說明放在該版的開發者段落 |
| 4 | **ROADMAP 中英文**（`ROADMAP.md`、`ROADMAP.zh-TW.md`） | 計畫中的項目完成、延後或取消 |
| 5 | **文件和圖** | ARCHITECTURE、TESTING、COMPATIBILITY、設計文件、`priorities.xml` 說明、`tools/README.md`，兩種語言，加上兩張 Mermaid 圖（[圖解文件子法](docs-visual.zh-TW.md)）。刻意改了類別或補丁：`inspect.ps1 update`，再看 diff。 |

接著暫存，讓 pre-commit hook 跑（[驗證子法](verification.zh-TW.md)）。只提交暫存過、檢查過的內容。

## 第 3 條：提交訊息

```text
<type>(<scope>): <subject>

<內文：為什麼改、玩家會感受到什麼、hook 選了哪些檢查、哪些沒檢查>

<結尾：Refs、BREAKING CHANGE、Co-Authored-By>
```

| type | 用途 |
| --- | --- |
| `feat` | 新行為（新的工作板工作、命令、設定） |
| `fix` | 修錯 |
| `docs` | 只改文件（README、docs/、子法、憲法） |
| `refactor` | 搬移或重整程式，行為不變（附 `inspect.ps1 compare`） |
| `perf` | 行為不變，更快或更省 |
| `test` | 一組自檢、`tools/samples` 的範例、重播用的資料 |
| `chore` | 工具、版本號、產生的檔案、hook |
| `revert` | 撤回先前的提交 |

- **scope** 是領域（`medical`、`board`、`damagecontrol`、`escort`、`logistics`、`tools`、`hook`、`governance`…）或版本
  （`2.22.7`、`2.22.0.3`）：`feat(medical): …`、`fix(2.22.7): …`、`chore(2.22.7): version and changelogs`。
- **subject**：英文、祈使句、不加句點，大約 72 字元以內。
- **內文**：和文件一樣，每行最多 120 字元。
- **Co-Authored-By**：AI 助理共同撰寫的提交，最後加 `Co-Authored-By: <助理名稱> <它的 no-reply 地址>`。
- 訊息的任何部分都不放個人姓名、電子郵件、使用者路徑或 Steam ID。
- 本憲法之前的提交保留 `2.22.6: …` 的寫法，不改寫歷史。

## 第 4 條：發布一個版本

1. 改 `CrewWorkPriorities/filelist.xml` 的 `modversion`（測過新版遊戲時也改 `gameversion`）。
2. 在 `CHANGELOG.md`、`CHANGELOG.zh-TW.md`、`workshop/changenote.txt` 和 `priorities.xml` 說明裡寫這一版；需要時更新 README 中英文、
   `docs/COMPATIBILITY*.md` 和工作坊說明，並核對裡面的數字（設定段數、補丁方法數）。
3. 更新 Memory Bank（`progress`、`activeContext`；這一版做的決定寫進 `decisionLog`）和 ROADMAP 中英文。
4. 把以上全部提交（`chore(X.Y.Z): …`）；hook 照一般提交檢查暫存的檔案。範圍模式讀工作目錄、只列出已提交的修改，
   所以改版號的修改必須在關卡之前提交。
5. **發布關卡**，在現在已經乾淨的工作目錄上：`sh .githooks/pre-commit --range <上一個發布標籤>..HEAD`（在 Git Bash；例如
   `v2.22.6..HEAD`）。要 `failed=0` 而且 `skipped=0`：工作目錄不乾淨時 hook 會停下，範圍模式下略過的檢查算失敗。前一版沒有標籤時，
   用前一個發布提交。`check-all.ps1` 不是關卡；只在遊戲或 LuaCs 更新後，或擁有者要求時才跑。
6. 在那個提交上建立 `release-X.Y.Z` 和附註標籤（`git tag -a vX.Y.Z -m "CWP X.Y.Z"`）；擁有者要求時推送分支和標籤。
7. 為這個標籤建立 GitHub Release：先繁體中文說明，再英文，都取自中英文 CHANGELOG，並誠實寫出檢查範圍。
8. 擁有者在遊戲裡上傳到 Steam 工作坊（[步驟](../../workshop/README.md)）。

## 第 5 條：平行的工作包

分成工作包的版本步驟，照 2.22.5 和 2.22.6 的做法：

1. `dev-X.Y` 上的 `C0`：各工作包共用的契約、開關和接線。
2. `wf/K1` … `wf/K4`，各自在自己的 worktree，各自有 `NOTES-K*`（做了什麼、要整合者處理什麼）。工作包不碰其他工作包的檔案。
3. 整合者逐一合併（`merge K1: …`），回應說明，對合併進來的修改用範圍模式跑 hook，計數下降的地方調低 `ratchet.txt`。
4. 接著在 `dev-X.Y` 上審查和複查（`fix(2.22.7): recheck 2 …`），直到通過發布關卡。
