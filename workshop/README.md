# Publishing on the Steam Workshop

Barotrauma uploads through its own menu with the Steam account the game runs under; there is no command-line upload.
The owner publishes (Constitution Art. 26); this page is the checklist.

| File | What it is | Limit |
| --- | --- | --- |
| `description.bbcode` | the Workshop page: the README's structure in short form, English first, then Traditional Chinese | at most 7,800 UTF-8 bytes |
| `changenote.txt` | **this release only** (English, then Traditional Chinese), with a link to the full changelog on GitHub; the history is `CHANGELOG.md` and `docs/history/`, not this file | at most 7,800 UTF-8 bytes |
| `github-about.txt` | the GitHub repository's description and topics, applied by the owner with `gh repo edit` | description at most 350 characters, 1-20 topics |
| `../CrewWorkPriorities/PreviewImage.png` | the preview, drawn by `tools/make-preview.ps1` (1280x720) | a PNG of at most 1 MiB |

The pre-commit hook's STEAM check enforces the limits whenever one of these files is staged. Steam keeps at most 8,000
characters of a description or a change note (Ref R141); 7,800 bytes stays under that whether Steam counts characters
or bytes (A-10.3). The game's publish tab sets no length of its own but refuses a preview over 1 MiB (Ref R140).

1. Close the game. The version's release gate must have passed: the release commit (`chore(X.Y.Z): ...`) is made, then
   `sh .githooks/pre-commit --range <previous release tag>..HEAD` on a clean working tree ends with `failed=0` and
   `skipped=0` ([verification bylaw](../.github/bylaws/verification.md), Article 3). `tools/check-all.ps1` is run only
   after a game or LuaCs update, or when the owner asks; the [live tests](../docs/TESTING.md#live-tests) only when the
   owner asks. The owner has played the version (`cwp_board check` about 60 s into a round, the `[CWP 回合]` lines at
   its end).
2. If the features changed, redraw the preview into the repository:
   `powershell.exe -NoProfile -File tools\make-preview.ps1 -Out CrewWorkPriorities\PreviewImage.png` (it never writes
   into the game folder) and commit it. Then run `tools/install-to-game.ps1`: `LocalMods/CrewWorkPriorities` must be the
   version to publish (`filelist.xml` `modversion`), with `PreviewImage.png`, and without `devtest.flag`,
   `devtest_cmd.txt`, `catalog.txt` (the install leaves those out).
3. In the game: **Mods → Publish** (工作坊 → 發布), pick *Crew Work Priorities*.
   - Title: `Crew Work Priorities — coordinated AI crew`
   - Description: paste `workshop/description.bbcode`
   - Tags: `gameplay mechanics` and `qol` (the game's tag ids, `Workshop.cs` :42 and :46, Ref R140)
   - Preview: `PreviewImage.png`; screenshots: see below
   - Visibility: **Unlisted / Friends only** for the first upload; test it, then switch to Public on the workshop page.
   - Change notes: paste `workshop/changenote.txt` (this release only)
4. After the first upload, the game writes the workshop id (`steamworkshopid`) into its copy of `filelist.xml`. Copy that
   attribute into the repository's `filelist.xml` and commit it, so later updates go to the same item.
   (`tools/sync-from-game.ps1` also works if the repository has no newer changes.)
5. Test the upload: on a save without the local copy (or rename `LocalMods/CrewWorkPriorities` temporarily), subscribe,
   enable LuaCs + the workshop copy, start a round, look for `[CWP] 已載入設定：…` and `[CWP 相容]`.
6. The GitHub description: `gh repo edit --description "<the description line of github-about.txt>"` and
   `--add-topic <topic>` for each topic.

## Screenshots for the owner to take

The Workshop page and the README carry no screenshot until the owner takes real ones in play (Constitution Art. 24: no
invented demo). Press F12 in Steam during a round; each shot below shows something the description names.

| # | Shot | Where it is used |
| --- | --- | --- |
| 1 | The pause menu's **CWP Settings** window on a system tab, with the search box | Settings |
| 2 | Battle stations: several bots at the turrets with a threat on the sonar | Combat |
| 3 | A breach being sealed while the flooding compartment's doors are shut (F3 open on `[CWP 破洞]`) | Damage and pressure |
| 4 | A medic treating a crewmate where they lie, the F3 console showing `[CWP 急救]` with the care plan | Medical |
| 5 | An escort following you outside, suited, with a cutter or a gun | Outside |
| 6 | Docked at an outpost with a player at the helm: the `[CWP 出港]` recall line, and the missing line if someone stays out | Departure (2.22.10) |
| 7 | `cwp_board why <bot>` in the console: the lives gained, what was subtracted, the runner-up | The work board |
| 8 | The end of a round: the `[CWP 回合]` report and the `[CWP RESULT]` line | Reading a round |
| 9 | The command wheel on an item showing **Haul it aboard / 搬回船上** | New orders |

A shot that shows a player's or a server's name is cropped or blurred before it is uploaded (the repository is
public).
