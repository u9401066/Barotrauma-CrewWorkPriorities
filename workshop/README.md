# Publishing on the Steam Workshop

Barotrauma uploads through its own menu with the Steam account the game runs under; there is no command-line upload.

1. Close the game. The version's release gate must have passed: the release commit (`chore(X.Y.Z): ...`) is made, then
   `sh .githooks/pre-commit --range <previous release tag>..HEAD` on a clean working tree ends with `failed=0` and
   `skipped=0` ([verification bylaw](../.github/bylaws/verification.md), Article 3). `tools/check-all.ps1` is run only
   after a game or LuaCs update, or when the owner asks; the [live tests](../docs/TESTING.md#live-tests) only when the
   owner asks. The owner has played the version (`cwp_board check` about 60 s into a round, the `[CWP 回合]` lines at
   its end).
2. Run `tools/install-to-game.ps1`. `LocalMods/CrewWorkPriorities` must be the version to publish (`filelist.xml` `modversion`), with
   `PreviewImage.png` (`tools/make-preview.ps1`), and without `devtest.flag`, `devtest_cmd.txt`, `catalog.txt`.
3. In the game: **Mods → Publish** (工作坊 → 發布), pick *Crew Work Priorities*.
   - Title: `Crew Work Priorities — coordinated AI crew`
   - Description: paste `workshop/description.bbcode`
   - Tags: `Mechanics`, `Quality of life` (and `Lua`/`C#` if offered)
   - Preview: `PreviewImage.png`; screenshots: see below
   - Visibility: **Unlisted / Friends only** for the first upload; test it, then switch to Public on the workshop page.
   - Change notes: `workshop/changenote.txt`
4. After the first upload, the game writes the workshop id (`steamworkshopid`) into its copy of `filelist.xml`. Copy that
   attribute into the repository's `filelist.xml` and commit it, so later updates go to the same item.
   (`tools/sync-from-game.ps1` also works if the repository has no newer changes.)
5. Test the upload: on a save without the local copy (or rename `LocalMods/CrewWorkPriorities` temporarily), subscribe,
   enable LuaCs + the workshop copy, start a round, look for `[CWP] 已載入設定 … 84/85 段模組設定` and `[CWP 相容]`.

## Screenshots worth adding (F12 in Steam)

- The command menu on an item showing **Haul it aboard / 搬回船上**
- An escort following you outside (suited, with a cutter or a gun)
- Battle stations: several bots at the turrets with monsters on sonar
- The console after the first round start: `[CWP] 已載入設定…` and `[CWP 相容]`
- A medic treating a crewmate behind the line
