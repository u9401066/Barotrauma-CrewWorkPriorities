# 歷史紀錄：哪裡有什麼

[English](README.md)

根目錄的 `CHANGELOG.zh-TW.md` 只放最新版和前一版。更早的段落都**原文**搬到這裡（憲法第 13 條：已發布的段落不改寫，只能原文搬到 docs/history/）：
2.22.8 以前在 2.22.10 搬的，2.22.9 到 2.23.0.1 和「2.22 一頁看完」在 2.26.0 搬的。檔案沿用 Keep a Changelog 的格式，每個版本一段 `## [x.y.z] - 日期`，
新的在前（Ref R142）。

| 檔案 | 內容 |
| --- | --- |
| [CHANGELOG-2.25-2.26.zh-TW.md](CHANGELOG-2.25-2.26.zh-TW.md) | 2.25.2 – 2.26.2 |
| [CHANGELOG-2.23.zh-TW.md](CHANGELOG-2.23.zh-TW.md) | 2.23.0 和 2.23.0.1 |
| [CHANGELOG-2.22.zh-TW.md](CHANGELOG-2.22.zh-TW.md) | 2.22 一頁看完（總覽，內容停在 2.25.2），接著 2.22.0 到 2.22.10.2 |
| [CHANGELOG-2.20-2.21.zh-TW.md](CHANGELOG-2.20-2.21.zh-TW.md) | 2.20.0 到 2.21.3 |
| [CHANGELOG-2.1-2.19.zh-TW.md](CHANGELOG-2.1-2.19.zh-TW.md) | 2.1.0 到 2.19.1，以及簡短的「更早」 |
| [TESTING-first-rounds.zh-TW.md](TESTING-first-rounds.zh-TW.md) | 2.21.3 到 2.22.8 的「前幾回合要看的行」，從 `docs/TESTING.zh-TW.md` 搬來 |

每個檔案都有英文版（不帶 `.zh-TW`）。

讀舊段落時：

- 段落裡的開關和主控台行是那個版本的。很多後來退役了；總覽的「移除的設定」表和 [docs/generated/SETTINGS.md](../generated/SETTINGS.md)
  說明還剩哪些。
- 後來的版本取代某個行為時（例如 2.22.2 的發話上限被 2.22.3 的危機模式取代），說明寫在總覽的「被取代」表，不寫進舊段落。
- 後來證明說錯的地方，在新版本的「更正」裡更正（例如 2.22.9 更正了 2.22.7 和 2.22.8 的「D2 未達成」），從不改舊文字。

pre-commit 的 HISTORY 檢查（暫存 `CHANGELOG*.md` 或 `docs/history/**` 時選上）把這裡每個 `## [x]` 段落，和含有它的最新 `v*`
標籤的同一段逐位元組比對（換行先統一），還在 `CHANGELOG` 裡的已發布段落也和最新標籤比對；一個版本出現兩次，或最新標籤有的版本在 `CHANGELOG` 和這個資料夾都找不到，
都會失敗。

搬來的段落裡的連結是相對於儲存庫根目錄寫的（原本寫給 `CHANGELOG.zh-TW.md`）：在這個資料夾裡，`docs/X.md` 要讀成 `../X.md`。
