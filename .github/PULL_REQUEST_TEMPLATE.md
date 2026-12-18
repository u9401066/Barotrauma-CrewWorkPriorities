<!-- English or 中文 are both fine. See CONTRIBUTING.md / 用英文或中文都可以，請參考 CONTRIBUTING.zh-TW.md -->
<!-- Rules: CONSTITUTION.md and .github/bylaws/ / 規則：CONSTITUTION.zh-TW.md 和 .github/bylaws/ -->

**What changes for the player? / 對玩家有什麼影響？**

**How did you test it, and what isn't tested? / 怎麼測試的？哪些還沒測？**
<!-- Paste the pre-commit hook's lines: which checks it selected, on which files, and their results. -->
<!-- 貼上 pre-commit hook 的輸出：選了哪些檢查、哪些檔案、結果。 -->
<!-- Changes to bot behaviour: a log excerpt or a cwp_board check line from a real round, ideally with an "off" control. -->
<!-- 改變 bot 行為時，附上實際回合的紀錄片段或 cwp_board check 那一行，最好有 off 對照。 -->

**Checklist / 檢查項目**
- [ ] Committed through the pre-commit hook (`git config core.hooksPath .githooks`); every selected check passed and is listed above / 經過 pre-commit hook 提交，選到的檢查都通過，並列在上面
- [ ] No claim of a full pass: what was not checked is said / 沒有宣稱全部通過，沒檢查的部分有寫出來
- [ ] Docs first: design doc, ARCHITECTURE, TESTING or `priorities.xml` notes updated, in both languages / 文件先行：設計文件、ARCHITECTURE、TESTING 或 `priorities.xml` 說明已更新，中英文都改了
- [ ] Changed docs keep their two Mermaid diagrams, updated with the behaviour; no invented screenshots / 改到的文件仍有兩張 Mermaid 圖並跟著行為更新；沒有編造的截圖
- [ ] Memory bank updated (`progress`, `activeContext`; `decisionLog` if something was decided) / 已更新 Memory Bank
- [ ] Both changelogs updated, if players will notice / 玩家會感受到的變化已寫進中英文更新紀錄
- [ ] Commit messages are `type(scope): subject` / 提交訊息是 `type(scope): subject`
- [ ] Only moved code: `inspect.ps1 compare` result, with every difference explained / 只移動程式碼：附上 `inspect.ps1 compare` 的結果並說明每項差異
- [ ] New settings are described in `priorities.xml` and can be switched off / 新設定已寫進 `priorities.xml`，而且可以關閉
- [ ] No personal names, e-mail addresses, user paths, Steam IDs or save names; log excerpts de-identified / 沒有個人姓名、電子郵件、使用者路徑、Steam ID 或存檔名稱；紀錄片段已去識別化
