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
| Manifest | `docs/images/diagrams.tsv`: name, render key, PNG bytes, PNG width x height, Mermaid scale | `tools/render-diagrams.ps1` |
| Gallery card | `docs/images/cards/<name>.png`, 1920x1080, at most 1 MiB, text at least 12 px | `tools/make-cards.ps1` |
| Card manifest | `docs/images/cards/cards.tsv`: name, card key, bytes, size | `tools/make-cards.ps1` |

The render key is the SHA-256 of the SHA-256s (each followed by LF) of the source, `tools/diagrams/theme.json` and
`tools/render-diagrams.ps1`, each text as UTF-8 without a BOM with CRLF as LF; the card key adds `tools/make-cards.ps1`.
So a changed theme or tool makes every diagram out of date, not only a changed source.

**Writing a source.**

- File name: lower-case words joined by hyphens (`work-board.mmd`); the name is also the PNG's and the card's.
- Labels: short English first, then Traditional Chinese, on one line or split with `<br/>`, for example
  `B["Work board<br/>工作板"]` or `-->|expires 到期|`. Use names a reader can find in the game, the F3 console, the
  config or the code (bylaw docs-visual, Article 4).
- No colours or `%%{init}%%` in the source: the shared theme is `tools/diagrams/theme.json`, with a light background
  baked in so the PNG reads the same on a white page and on Steam's dark one.
- Prefer `flowchart LR` or a short `TD`: a diagram more than twice as tall as wide is shown narrow by Steam, and on a
  card it shrinks until its text cannot be read (both tools warn).
- Keep it small enough to read: `make-cards.ps1` prints how many px high the text is on the card and warns below 12 px.
  At the theme's spacing that is about 15-20 boxes; a denser picture is split into two sources that point at each other
  in a `%%` line (`work-board` and `work-board-lease`, `architecture` and `entry-points`, `medical-care` and
  `medical-surgery`, `state-machines` and `crew-machines`).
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
source whose render key is not the one in the manifest (re-render; also after a theme or renderer change), a PNG that
is not the one in the manifest, a card made from an older source, theme or tool, a row without its file, and any PNG
under `docs/images/` over 1 MiB. The hook only compares hashes; it never renders. At a version bump, make the cards
again: their footer names the version.

## 繁體中文

這個資料夾放 Steam 工作坊頁面和工作坊圖庫用的圖表 Mermaid 原始檔。它們是「和它一起提交的那一版程式碼」的示意圖，並標明是示意圖；
絕不做成假的遊戲截圖（憲法第 24 條、[docs-visual 細則](../../.github/bylaws/docs-visual.zh-TW.md)第 8 條）。每個方塊、每支箭頭都
必須和那次提交的程式碼一致。

| 什麼 | 在哪裡 | 誰產生 |
| --- | --- | --- |
| 原始檔 | `docs/diagrams/<名稱>.mmd`（Mermaid 11） | 手寫 |
| 算繪好的圖 | `docs/images/<名稱>.png`，寬約 2000 px，不超過 1 MiB | `tools/render-diagrams.ps1` |
| 清單 | `docs/images/diagrams.tsv`：名稱、算繪鍵、PNG 位元組數、PNG 寬 x 高、Mermaid 縮放 | `tools/render-diagrams.ps1` |
| 圖庫卡片 | `docs/images/cards/<名稱>.png`，1920x1080，不超過 1 MiB，字至少 12 px | `tools/make-cards.ps1` |
| 卡片清單 | `docs/images/cards/cards.tsv`：名稱、卡片鍵、位元組數、尺寸 | `tools/make-cards.ps1` |

算繪鍵是原始檔、`tools/diagrams/theme.json` 和 `tools/render-diagrams.ps1` 各自的 SHA-256（每個後面接 LF）再取一次 SHA-256；
每份文字都當成不含 BOM 的 UTF-8、CRLF 視為 LF。卡片鍵再加上 `tools/make-cards.ps1`。所以主題或工具改了，每張圖都會過期，不只是改了原始檔的那張。

**寫原始檔。**

- 檔名：小寫英文單字用連字號連接（`work-board.mmd`）；PNG 和卡片也用這個名稱。
- 標籤：先寫簡短英文，再寫繁體中文，同一行或用 `<br/>` 分行，例如 `B["Work board<br/>工作板"]` 或 `-->|expires 到期|`。
  用讀者在遊戲、F3 主控台、設定檔或程式碼裡找得到的名稱（docs-visual 細則第 4 條）。
- 原始檔裡不寫顏色、不寫 `%%{init}%%`：共用主題是 `tools/diagrams/theme.json`，底色固定是淺色，所以 PNG 放在白色頁面和
  Steam 的深色頁面上看起來都一樣。
- 優先用 `flowchart LR` 或短的 `TD`：高度超過寬度兩倍的圖，Steam 會顯示得很窄，放進卡片也會縮到字看不清楚（兩個工具都會提醒）。
- 小到看得清楚：`make-cards.ps1` 會印出卡片上字有幾 px 高，低於 12 px 會警告。以主題的間距來說大約是 15-20 個方塊；更密的圖拆成兩個
  原始檔，用 `%%` 行互相指向（`work-board` 和 `work-board-lease`、`architecture` 和 `entry-points`、`medical-care` 和
  `medical-surgery`、`state-machines` 和 `crew-machines`）。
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

原始檔、它的 PNG、它的卡片和兩份清單一起提交。pre-commit hook 的 `DIAGRAMS` 檢查會擋下：算繪鍵和清單不符的原始檔（要重新算繪；
主題或算繪工具改了也是）、不是清單記錄的那張 PNG、用舊原始檔、舊主題或舊工具做的卡片、找不到檔案的清單列，以及 `docs/images/`
底下任何超過 1 MiB 的 PNG。hook 只比對雜湊，從不算繪。改版本號時要重做卡片：頁尾寫著版本。
