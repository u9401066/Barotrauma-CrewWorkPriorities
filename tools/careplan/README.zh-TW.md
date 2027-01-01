# 審查 CWP 救治計畫

[English](README.md)

這是 Barotrauma 的離線開發工具，目前只支援 Neurotrauma CS 中 NPC 的氣胸引流。使用 Python 3.8 以上版本，無須安裝額外套件。在專案根目錄執行以下指令。

```powershell
python -I -B tools/careplan/generate.py --check
```

工具會核對已審查的流程、現有 CWP XML，並在記憶體產生兩份候選內容。`installed=unchecked` 表示尚未核對本機安裝的 NT。若也要檢查 Windows 版套件，請用 `--nt-root` 指向含有 `filelist.xml` 的目錄。

```powershell
$nt = Join-Path $env:LOCALAPPDATA 'Daedalic Entertainment GmbH/Barotrauma/WorkshopMods/Installed/3744761298'
python -I -B tools/careplan/generate.py --check --nt-root $nt
```

安裝檢查會核對 NT CS 2.1.2 套件的工坊編號、版號、指定 XML 與 Windows 伺服器組件的檔案雜湊。計畫引用的公開原始碼快照標示為 2.1.1。來源有變時，需要重新核對差異並在遊戲內確認效果，才能更新已審查資料。

**工具讀取哪些資料，審查副本會寫到哪裡？**

```mermaid
flowchart LR
    P["提案 JSON"] --> V["validate.py"]
    R["neurotrauma/drain.json<br/>reviewed.json"] --> V
    N["選用的 NT 套件<br/>唯讀"] --> I["neurotrauma/package.py"]
    I -->|套件檢查結果| G["generate.py"]
    V -->|已驗證的流程| G
    X["現有 CWP medical.xml<br/>唯讀"] --> G
    G -->|--out| D["全新審查目錄<br/>medical.xml 與 plan.md"]
    D --> H["交給人員審查<br/>不會自動安裝"]
```

## 提出變更

1. 在 `tools/work` 下建立 [neurotrauma/drain.json](neurotrauma/drain.json) 的副本，例如 `tools/work/drain-review.json`。
2. 將最外層的 `rank` 設為整數 3、4 或 5，預設為 4。緊急手術中數字小的優先。步驟及中止條件的 `note` 可以改為單行說明，僅供審查，不影響遊戲。
3. 指定全新的資料夾產生候選檔。

```powershell
python -I -B tools/careplan/generate.py --plan tools/work/drain-review.json --nt-root $nt --out tools/work/careplan/drain-01
```

省略 `--plan` 會採用已審查的流程。省略 `--nt-root` 可在未安裝遊戲的環境離線審查。驗證失敗時不會輸出，已有的目錄也不會覆寫。在專案內只能輸出到 `tools/work` 之下的新目錄。工具不會安裝模組。

**遇到哪些情況會停止且不寫入檔案？**

```mermaid
flowchart TD
    A{"套件檢查已通過或未指定？"} -->|是| B{"基準檔、提案與 CWP 規則一致？"}
    A -->|否| F["拒絕輸出"]
    B -->|否| F
    B -->|是| C{"產生的 XML 符合預期變更？"}
    C -->|否| F
    C -->|是| M{"執行模式"}
    M -->|--check| S["只在記憶體核對，回報後停止"]
    M -->|--out| O{"位於遊戲與模組套件外的新目錄？"}
    O -->|否| F
    O -->|是| W["寫入審查副本後停止"]
```

## 審查重點

- 將 `medical.xml` 與[目前的 NT 對應檔](../../CrewWorkPriorities/Integrations/Neurotrauma/medical.xml) 比對。產生範圍僅限氣胸引流的治療列、`drain` 手術與內部的 `Do` 步驟。共用的切開、收刀、止痛和支援條件須一致，心包引流則保留獨立流程。預設流程產生的檔案應與目前原檔完全相同。單改排序時只會改一個數字。
- 閱讀 `plan.md` 的步驟順序、可選支援、前提、中間結果、中斷收刀方式及來源。這份說明整理既有遊戲邏輯，CWP 讀取 XML，不會執行 JSON 或 Markdown。
- 執行 `python -B -m unittest discover -s tools/careplan` 檢查輸入與產生行為。實際船員行為仍需在隔離回合驗證。

## 審查索引如何運作

[reviewed.json](reviewed.json) 的每一筆資料由 `schema`、`mod` 與 `operation` 三個欄位共同識別。[validate.py](validate.py) 要求**基準檔**在索引中恰好對應一筆資料。它會核對資料結構、來源引用、相依順序及從準備、處置、收刀到觀察的路徑，接著比對基準檔雜湊，並逐欄核對提案。查無對應或找到多筆時會停止。基準檔和提案的 `rank` 都必須是該筆 `ranks` 允許的整數。

計算雜湊時，`_contract` 只排除 `rank`、`abort.note` 和各步驟的 `steps[].note`。來源位置、引用、條件及驗收結果都會保留。標準化時會排序物件鍵，並保留陣列順序。因此 JSON 縮排和物件鍵的排列不影響雜湊，調換陣列順序就會影響結果。在專案根目錄執行下列唯讀指令，即可印出基準檔的 SHA-256。

```powershell
@'
import hashlib, json, sys
sys.path.insert(0, "tools/careplan")
import generate, validate
doc = validate._contract(generate._read(generate.REFERENCE))
text = json.dumps(doc, sort_keys=True, separators=(",", ":"), ensure_ascii=True)
print(hashlib.sha256(text.encode("ascii")).hexdigest())
'@ | python -I -B -
```

## 審查流程變更

1. 確認受影響的套件版本，對照引用檔案、遊戲行為及 CWP 規則。一起更新基準檔的步驟、條件和來源位置，並在隔離回合檢查可選支線、中斷及交接。
2. 審查差異和允許的排序值。確認證據一致後，以前述雜湊更新對應索引的 `sha256`。只有允許的排序範圍變更時才調整 `ranks`。若套件也有更新，另行核對 [neurotrauma/package.py](neurotrauma/package.py) 中的套件檔案雜湊。
3. 重跑上面的聚焦檢查。確認擅改提案前提或來源會被擋下，再檢查產生的 XML 差異與步驟報告。

索引能辨識與已審查資料之間的差異，無法證明引用內容正確或審查者身分。計算雜湊前仍要獨立核對證據。命令列目前只用 `neurotrauma/drain.json` 作為基準。支援另一種手術時，除了新增索引，也要實作基準檔選擇、對應的 XML 與報告產生方式、驗證規則及回歸案例。

## 回看一次隔離測試

執行 `python -I -B tools/careplan/replay.py <日誌路徑>`，傳入只含一次 `operate pneumothorax kit` 測試的 CWP 日誌。使用目前繁中或中英混合的測試輸出。檢查器會核對 150 個連續秒數、切開、止血和撐開開始生效與達標的時間，再檢查氣胸歸零、縫合及後續有無復發。缺值、其他部位、未完成引流或重複回合都會回傳失敗。此處只檢查取樣值，無法確認每個操作的精確時序、完整針效和病患恢復情形。詳見[設計](../../docs/design/2.28-CARE.zh-TW.md)。
