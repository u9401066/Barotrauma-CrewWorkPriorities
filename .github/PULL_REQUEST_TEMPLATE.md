<!-- English or 中文 are both fine. See CONTRIBUTING.md / 用英文或中文都可以，請參考 CONTRIBUTING.zh-TW.md -->

**What changes for the player? / 對玩家有什麼影響？**

**How did you test it, and what isn't tested? / 怎麼測試的？哪些還沒測？**
<!-- Changes to bot behaviour: a log excerpt or scenario result, ideally with an "off" control. -->
<!-- 改變 bot 行為時，請附紀錄片段或情境結果，最好有 off 對照。 -->

**Checklist / 檢查項目**
- [ ] `tools/check-all.ps1` ends with `CHECK OK` / 最後一行是 `CHECK OK`
- [ ] Only moved code: `inspect.ps1 compare` result, with every difference explained / 只移動程式碼：附上 `inspect.ps1 compare` 的結果並說明每項差異
- [ ] New settings are described in `priorities.xml` and can be switched off / 新設定已寫進 `priorities.xml`，而且可以關閉
- [ ] Both changelogs updated, if players will notice / 玩家會感受到的變化已寫進中英文更新紀錄
