# Diagram sources / 圖表原始檔

[English](#english) · [繁體中文](#繁體中文)

## English

This folder holds the Mermaid sources of the diagrams shown on the Steam Workshop page and as Workshop gallery images.
They are drawings of the code at the version they are committed with, labelled as diagrams; never a mock screenshot
(Constitution Art. 24, [bylaw docs-visual](../../.github/bylaws/docs-visual.md) Article 8). Every box and arrow must
match the code at that commit.

| What | Where | Made by |
| --- | --- | --- |
| Source | `docs/diagrams/<name>.mmd` (Mermaid 11) | by hand |
| Rendered diagram | `docs/images/<name>.png`, about 2000 px wide, at most 1 MiB | `tools/render-diagrams.ps1` |
| Manifest | `docs/images/diagrams.tsv`: name, SHA-256 of the source, PNG bytes, PNG width x height | `tools/render-diagrams.ps1` |
| Gallery card | `docs/images/cards/<name>.png`, 1920x1080, at most 1 MiB | `tools/make-cards.ps1` |
| Card manifest | `docs/images/cards/cards.tsv`: name, SHA-256 of the source the card was made from, bytes, size | `tools/make-cards.ps1` |

**Writing a source.**

- File name: lower-case words joined by hyphens (`work-board.mmd`); the name is also the PNG's and the card's.
- Labels: short English first, then Traditional Chinese, on one line or split with `<br/>`, for example
  `B["Work board<br/>工作板"]` or `-->|expires 到期|`. Use names a reader can find in the game, the F3 console, the
  config or the code (bylaw docs-visual, Article 4).
- No colours or `%%{init}%%` in the source: the shared theme is `tools/diagrams/theme.json`, with a light background
  baked in so the PNG reads the same on a white page and on Steam's dark one.
- Prefer `flowchart LR` or a short `TD`: a diagram more than twice as tall as wide is shown narrow by Steam, and on a
  card it shrinks until its text cannot be read (both tools warn).
- The first line is the card header, a Mermaid comment with four parts separated by `|`:

```text
%% card: <EN title> | <ZH title> | <EN caption> | <ZH caption>
```

Example (the format only, not a diagram of this repository):

```text
%% card: The work board | 工作板 | One sentence on what the picture shows. | 一句話說明這張圖畫的是什麼。
flowchart LR
    ...
```

A source without the header is still rendered, but gets no card.

**Rendering and committing.**

```powershell
powershell.exe -NoProfile -File tools\render-diagrams.ps1              # every source (or -Only name1,name2)
powershell.exe -NoProfile -File tools\make-cards.ps1                   # cards for every rendered diagram with a header
```

Commit the source, its PNG, its card and both manifests together. The pre-commit hook's `DIAGRAMS` check fails a
source whose hash is not the one in the manifest (re-render), a PNG that is not the one in the manifest, a card made
from an older source, a row without its file, and any PNG under `docs/images/` over 1 MiB. The hook only compares
hashes; it never renders.

## 繁體中文

這個資料夾放 Steam 工作坊頁面和工作坊圖庫用的圖表 Mermaid 原始檔。它們是「和它一起提交的那一版程式碼」的示意圖，並標明是示意圖；
絕不做成假的遊戲截圖（憲法第 24 條、[docs-visual 細則](../../.github/bylaws/docs-visual.zh-TW.md)第 8 條）。每個方塊、每支箭頭都
必須和那次提交的程式碼一致。

| 什麼 | 在哪裡 | 誰產生 |
| --- | --- | --- |
| 原始檔 | `docs/diagrams/<名稱>.mmd`（Mermaid 11） | 手寫 |
| 算繪好的圖 | `docs/images/<名稱>.png`，寬約 2000 px，不超過 1 MiB | `tools/render-diagrams.ps1` |
| 清單 | `docs/images/diagrams.tsv`：名稱、原始檔的 SHA-256、PNG 位元組數、PNG 寬 x 高 | `tools/render-diagrams.ps1` |
| 圖庫卡片 | `docs/images/cards/<名稱>.png`，1920x1080，不超過 1 MiB | `tools/make-cards.ps1` |
| 卡片清單 | `docs/images/cards/cards.tsv`：名稱、做卡片時原始檔的 SHA-256、位元組數、尺寸 | `tools/make-cards.ps1` |

**寫原始檔。**

- 檔名：小寫英文單字用連字號連接（`work-board.mmd`）；PNG 和卡片也用這個名稱。
- 標籤：先寫簡短英文，再寫繁體中文，同一行或用 `<br/>` 分行，例如 `B["Work board<br/>工作板"]` 或 `-->|expires 到期|`。
  用讀者在遊戲、F3 主控台、設定檔或程式碼裡找得到的名稱（docs-visual 細則第 4 條）。
- 原始檔裡不寫顏色、不寫 `%%{init}%%`：共用主題是 `tools/diagrams/theme.json`，底色固定是淺色，所以 PNG 放在白色頁面和
  Steam 的深色頁面上看起來都一樣。
- 優先用 `flowchart LR` 或短的 `TD`：高度超過寬度兩倍的圖，Steam 會顯示得很窄，放進卡片也會縮到字看不清楚（兩個工具都會提醒）。
- 第一行是卡片標頭：一行 Mermaid 註解，四個部分用 `|` 分開：

```text
%% card: <英文標題> | <中文標題> | <英文說明> | <中文說明>
```

範例（只示範格式，不是本儲存庫的圖）：

```text
%% card: The work board | 工作板 | One sentence on what the picture shows. | 一句話說明這張圖畫的是什麼。
flowchart LR
    ...
```

沒有標頭的原始檔一樣會算繪，只是不做卡片。

**算繪與提交。**

```powershell
powershell.exe -NoProfile -File tools\render-diagrams.ps1              # 全部原始檔（或 -Only 名稱1,名稱2）
powershell.exe -NoProfile -File tools\make-cards.ps1                   # 替每張有標頭、已算繪的圖做卡片
```

原始檔、它的 PNG、它的卡片和兩份清單一起提交。pre-commit hook 的 `DIAGRAMS` 檢查會擋下：雜湊和清單不符的原始檔（要重新算繪）、
不是清單記錄的那張 PNG、用舊原始檔做的卡片、找不到檔案的清單列，以及 `docs/images/` 底下任何超過 1 MiB 的 PNG。hook 只比對雜湊，
從不算繪。
