# Publishing on the Steam Workshop

Barotrauma uploads through its own menu with the Steam account the game runs under; there is no command-line upload.

1. Close the game, run `tools/check-all.ps1` (must end with `CHECK OK`) and the live tests in `tools/README.md`.
2. Make sure `LocalMods/CrewWorkPriorities` is the version to publish (`filelist.xml` `modversion`), with
   `PreviewImage.png` (`tools/make-preview.ps1`), and without `devtest.flag`, `devtest_cmd.txt`, `catalog.txt`.
3. In the game: **Mods → Publish** (工作坊 → 發布), pick *Crew Work Priorities*.
   - Title: `Crew Work Priorities — coordinated AI crew`
   - Description: paste `workshop/description.bbcode`
   - Tags: `Mechanics`, `Quality of life` (and `Lua`/`C#` if offered)
   - Preview: `PreviewImage.png`; screenshots: see below
   - Visibility: **Unlisted / Friends only** for the first upload; test it, then switch to Public on the workshop page.
   - Change notes: `workshop/changenote.txt`
4. After the first upload the game writes the workshop id into `filelist.xml` (`steamworkshopid`): sync it into the
   repo (`tools/sync-from-game.ps1`) and commit, so later updates go to the same item.
5. Test the upload: on a save without the local copy (or rename `LocalMods/CrewWorkPriorities` temporarily), subscribe,
   enable LuaCs + the workshop copy, start a round, look for `[CWP] 已載入設定 … 28/28 段模組設定` and `[CWP 相容]`.

## Screenshots worth adding (F12 in Steam)

- The command menu on an item showing **Haul it aboard / 搬回船上**
- An escort following you outside (suited, with a cutter or a gun)
- Battle stations: several bots at the turrets with monsters on sonar
- The console after the first round start: `[CWP] 已載入設定…` and `[CWP 相容]`
- A medic treating a crewmate behind the line
