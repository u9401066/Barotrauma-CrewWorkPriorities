---
name: Bug report / 回報問題
about: A bot does something wrong, or the mod doesn't work / bot 行為不對，或模組無法運作
labels: bug
---

<!-- English or 中文 are both fine. / 用英文或中文都可以。 -->

**What happened, and what did you expect? / 發生了什麼事？你預期會怎樣？**

**When did it happen? (roughly what time, what was going on) / 什麼時候發生的？（大約幾點、當時在做什麼）**

**Versions / 版本**
- Barotrauma (game version, as in the main menu) / 遊戲版本（主選單上的）:
- LuaCs:
- Crew Work Priorities (`modversion`, also on the `[CWP 回合] 開始：CWP …` line and as `v=` on `[CWP RESULT]`) / CWP 版本（`modversion`，`[CWP 回合] 開始：CWP …` 那一行和 `[CWP RESULT]` 的 `v=` 也有）:
- Single player, hosting, or dedicated server / 單人、自己開房，還是專用伺服器:
- Submarine / 潛艇:

**What changed since it last worked? / 上次正常之後改了什麼？**
- Mods added, removed, updated or reordered / 新增、移除、更新或調整順序的模組:
- Game or LuaCs updated / 遊戲或 LuaCs 有沒有更新:
- Switches you changed (Settings window preset, `cwp_config set …`, `ModConfigs/CrewWorkPriorities/settings.xml`, `cwp_board off <kind>` or `cwp_board legacy`) / 改過的開關（設定視窗的預設組合、`cwp_config set …`、`settings.xml`、`cwp_board off <種類>` 或 `cwp_board legacy`）:

**The F3 lines around the problem / 問題前後的 F3 主控台行**
<!-- Paste the [CWP …] lines from a little before to a little after (red ones especially), and the round's [CWP RESULT] line.
     貼上問題發生前後的 [CWP …] 行（尤其是紅色的），以及那一局的 [CWP RESULT] 行。 -->

```text
[CWP …]
[CWP RESULT] v=…
```

**Please attach / 請附上**
- [ ] The console log of that session (`Barotrauma/ConsoleLogs/DebugConsoleLog_*.txt`; if you host, the one with `Server` in its name) / 那一局的主控台紀錄（自己開房時，請附檔名有 `Server` 的那一份）
- [ ] Output of `cwp_status` and `cwp_compat` / `cwp_status` 和 `cwp_compat` 的輸出
- [ ] Your mod list / 模組清單

<!-- This repository is public. Logs can contain your player name, other players' names and Steam IDs: replace them
     (for example Player1, Player2) before posting. Bot names can stay.
     這個倉庫是公開的。紀錄裡可能有你和其他玩家的名字、Steam ID：貼上前請換掉（例如 Player1、Player2）。bot 的名字可以留著。 -->

<!-- If you can make it happen again, turn on cwp_trace first. / 如果問題可以重現，請先開啟 cwp_trace。 -->
