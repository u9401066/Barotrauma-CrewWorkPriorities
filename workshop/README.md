# Publishing on the Steam Workshop

Barotrauma uploads through its own menu with the Steam account the game runs under; there is no command-line upload.
The owner publishes (Constitution Art. 26); this page is the checklist.

| File | What it is | Limit |
| --- | --- | --- |
| `description.bbcode` | the Workshop page: the README's structure in short form, each line in English with its Traditional Chinese line under it | at most 7,800 UTF-8 bytes |
| `changenote.txt` | **what is new since the last upload to Steam** (English, then Traditional Chinese; in the form of a release announcement: summary, New, Improved, Fixed, Before you update, Known limitations; Steam shows [b], [list] and [hr] there), with a link to the full changelog on GitHub; the history is `CHANGELOG.md` and `docs/history/`, not this file | at most 7,800 UTF-8 bytes |
| `github-about.txt` | the GitHub repository's description and topics, applied by the owner with `gh repo edit` | description at most 350 characters, 1-20 topics |
| `preview.gif` | the animated preview, a diagram drawn by `tools/make-preview.py` (640x640), not gameplay | a GIF of at most 1 MiB |
| `../CrewWorkPriorities/PreviewImage.png` | the still preview in the mod folder, drawn by the same script (1280x720) | a PNG of at most 1 MiB |
| `../docs/images/scenes/*.png` | the gallery's first images: five picture stories and the replay of a real round, drawn by `tools/make-scenes.py` (see [Gallery images](#gallery-images)) | 1920x1080, at most 1 MiB each |
| `../docs/images/scenes/breach.gif` | the moving story, shown in the description and the READMEs | 960x540, a GIF of at most 1 MiB |
| `../docs/images/cards/*.png` | the gallery images after them: one card per rendered diagram | 1920x1080, at most 1 MiB each |

The pre-commit hook's STEAM check enforces the limits whenever one of these files is staged. Steam keeps at most 8,000
characters of a description or a change note (Ref R141); 7,800 bytes stays under that whether Steam counts characters
or bytes (A-10.3). The game's publish tab sets no length of its own but refuses a preview over 1 MiB (Ref R140).

1. Close the game. The version's release gate must have passed: the release commit (`chore(X.Y.Z): ...`) is made, then
   `sh .githooks/pre-commit --range <previous release tag>..HEAD` on a clean working tree ends with `failed=0` and
   `skipped=0` ([verification bylaw](../.github/bylaws/verification.md), Article 3). `tools/check-all.ps1` is run only
   after a game or LuaCs update, or when the owner asks; the [live tests](../docs/TESTING.md#live-tests) only when the
   owner asks. The owner has played the version (the `[CWP 回合]` lines at a round's end, the self-check's among
   them: `[CWP 回合] 自檢：…`).
2. Make the gallery cards again so their footer says this version
   (`powershell.exe -NoProfile -File tools\make-cards.ps1`, see [Gallery images](#gallery-images)) and commit them. If
   the features changed, redraw the preview into the repository:
   `python tools\make-preview.py` (Pillow; both files) (it never writes
   into the game folder) and commit it. Then run `tools/install-to-game.ps1`: `LocalMods/CrewWorkPriorities` must be the
   version to publish (`filelist.xml` `modversion`), with `PreviewImage.png` and `ModConfig.xml` (since 2.25.2 LuaCs runs only what that
   file names), and without `devtest.flag`,
   `devtest_cmd.txt`, `catalog.txt` (the install leaves those out) and the test harness (install without `-DevTest`).
3. In the game: **Mods → Publish** (工作坊 → 發布), pick *Crew Work Priorities*.
   - Title: exactly `Crew Work Priorities`. The game makes the title the package's name, and LuaCs looks up the main menu's
     texts and saves its settings by that name. The longer title (`Crew Work Priorities — coordinated AI crew｜會分工的 AI 船員`)
     is typed on the item's Steam web page only (*Edit title & description*), after the upload
   - Description: paste `workshop/description.bbcode`
   - Tags: `gameplay mechanics` and `qol` (the game's tag ids, `Workshop.cs` :42 and :46, Ref R140)
   - Preview: Browse, file type *All files*, `workshop/preview.gif` (or `PreviewImage.png`); without choosing one an update
     keeps the old preview. The gallery images and screenshots are added on the Workshop page (below)
   - Visibility: **Unlisted / Friends only** for the first upload; test it, then switch to Public on the workshop page.
   - Change notes: paste `workshop/changenote.txt`
4. After the first upload, the game writes the workshop id (`steamworkshopid`) into its copy of `filelist.xml`. Copy that
   attribute into the repository's `filelist.xml` and commit it, so later updates go to the same item.
   (By hand: `tools/sync-from-game.ps1` leaves `filelist.xml` alone since 2.27.0, the installed one names the packed texts.)
5. Test the upload: on a save without the local copy (or rename `LocalMods/CrewWorkPriorities` temporarily), subscribe,
   enable LuaCs + the workshop copy, look first in the main menu at Settings > Mod Settings > Crew Work Priorities: the rows must have names, not keys (keys mean the
   package got another name than the texts expect). Then start a round and look for `[CWP] … 已載入：…` and `[CWP 相容]`.
6. The GitHub description: `gh repo edit --description "<the description line of github-about.txt>"` and
   `--add-topic <topic>` for each topic.

## What to upload for 2.27.1

The [Workshop change notes](https://steamcommunity.com/sharedfiles/filedetails/changelog/3860369128) cover changes since 2.27.0.
Keep the 2.27 introduction and existing gallery. The hotfix focuses on coordinated rescues, settings and the timing of crew questions.

Which files go to the game and which go to the website?

```mermaid
flowchart LR
    A[LocalMods 2.27.1] --> G[In-game Publish tab]
    B[Change note and preview] --> G
    C[Description] --> G
    C --> S[Steam page in English and Traditional Chinese]
    D[Gameplay from the released version] --> S
    E[Repository description and topics] --> H[GitHub About]
```

What can stop this update before upload?

```mermaid
flowchart TD
    V{Installed version matches 2.27.1?}
    V -->|No| Stop[Stop and check the package]
    V -->|Yes| T{Release checks complete?}
    T -->|No| Stop
    T -->|Yes| U[Update the existing Workshop item]
    U --> C[Verify the subscribed copy and both language pages]
```

| Where | File | What to check |
| --- | --- | --- |
| In-game Publish tab | `LocalMods/CrewWorkPriorities/filelist.xml` | The version is `2.27.1`. Keep the package name `Crew Work Priorities` and the existing Workshop item. |
| Change notes | `workshop/changenote.txt` | One bilingual announcement covering changes since the prior Workshop upload. |
| English and Traditional Chinese pages | `workshop/description.bbcode` | Paste the bilingual text on both pages. Check that the two diagram links open. |
| Preview | `workshop/preview.gif` | Keep the existing cover if unchanged. |
| Gallery | Gameplay from the released version | Lead with the emergency care demonstration. Label staged injuries, supplies and cuts. Identify the version shown in each clip. |
| GitHub About | `workshop/github-about.txt` | Use the description and topics separately. |

Update the testing note after a regular campaign session. The sandbox demonstration covers a specific patient and set of supplies.

## Gallery images

The game’s publish tab takes the preview. Use **Add/edit images & videos** on the Workshop page for the gallery.
The following illustrations and diagrams are optional reference material. Select only pictures that match the current release and check each card footer before uploading.
The illustrated scenes and diagrams are labelled separately from real gameplay
(Constitution Art. 24, [bylaw docs-visual](../.github/bylaws/docs-visual.md) Articles 8 and 9).

| Order | Picture | Title | 標題 |
| --- | --- | --- | --- |
| 1 | `docs/images/scenes/breach-in-a-fight.png` | A breach in a fight | 交戰中的破洞 |
| 2 | `docs/images/scenes/you-are-down.png` | When you go down out there | 你在船外倒下的時候 |
| 3 | `docs/images/scenes/you-at-the-gun.png` | You at the gun | 你坐砲位的時候 |
| 4 | `docs/images/scenes/you-at-the-fabricator.png` | You at the fabricator | 你在加工台的時候 |
| 5 | `docs/images/scenes/broken-ribs.png` | Broken ribs, looked after | 斷了肋骨，有人顧到好 |
| 6 | `docs/images/scenes/replay.png` | A real round, replayed | 真實回合重播 |
| 7 | `docs/images/cards/work-board.png` | How one task reaches one bot | 一件工作怎麼交到一個船員手上 |
| 8 | `docs/images/cards/work-board-lease.png` | The life of a lease | 租約的一生 |
| 9 | `docs/images/cards/architecture.png` | How CWP is built | CWP 的架構 |
| 10 | `docs/images/cards/entry-points.png` | How the game calls in | 遊戲如何呼叫進來 |
| 11 | `docs/images/cards/medical-care.png` | Medical care with Neurotrauma | Neurotrauma 醫療照護 |
| 12 | `docs/images/cards/medical-surgery.png` | Carry, surgery and the round clock | 搬運、手術與回合鐘 |
| 13 | `docs/images/cards/combat.png` | Combat and damage control | 戰鬥與損管 |
| 14 | `docs/images/cards/home-port.png` | Home port and outposts | 母港與哨站 |
| 15 | `docs/images/cards/station-home.png` | The station is home | 把哨站當家 |
| 16 | `docs/images/cards/logistics.png` | Supplies and equipment | 物資與裝備 |
| 17 | `docs/images/cards/state-machines.png` | The ship's state machines | 船上的狀態機 |
| 18 | `docs/images/cards/crew-machines.png` | The crew's state machines | 船員的狀態機 |
| 19 | `docs/images/cards/compatibility.png` | Working with other mods | 與其他模組相容 |

The stories carry no version and are drawn again only when what they show changes (`python tools\make-scenes.py`, then commit
`docs/images/scenes/`); replace them in the gallery then.

Each card's diagram text is at least 12 px high on the 1920x1080 card (`make-cards.ps1` prints it and warns below 12 px);
a diagram too dense for that is split in two, as the work board, the architecture, medical care and the state machines
are. The footer says the CWP version from `filelist.xml`: **at a version bump, make the cards again**
(`tools\make-cards.ps1`, then commit them) before uploading, and replace the cards in the gallery when they changed.

The description's languages line follows `CrewWorkPriorities/Texts/Languages.xml`, and says which texts no native speaker has read; its
testing line says plainly when the version has not been played yet: change it once it has.

The description shows two diagrams, `docs/images/work-board.png` (who gets a task, after the introduction) and `architecture.png` (under Source), and the GitHub address written out in full (the owner: nobody clicks a hidden link); each diagram is linked to
its full size; the films of the game (`docs/images/demos/`) are in the gallery and in the README, not in the description (the owner, 12-24). The
README says beside each film what was set up for it (places, wounds, orders, light; first aid needs Neurotrauma). The addresses are `https://raw.githubusercontent.com/u9401066/Barotrauma-CrewWorkPriorities/main/docs/images/...`: push
`main` to GitHub before pasting the description.

**When a diagram changes** (its source in `docs/diagrams/`, from the repository root, Windows PowerShell):

```powershell
powershell.exe -NoProfile -File tools\render-diagrams.ps1 -Only work-board    # or no -Only for every source
powershell.exe -NoProfile -File tools\make-cards.ps1 -Only work-board
```

Commit the source with its PNG, its card and both manifests (the hook's `DIAGRAMS` check); after the release, replace
that card in the gallery. The source format is in [docs/diagrams/README.md](../docs/diagrams/README.md).

## Additional gameplay screenshots

Use screenshots from a real round and describe any staged conditions (Constitution Art. 24). Press F12 in Steam during a round to capture the following examples.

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
| 10 | The settings window's first row, **Language / 語言**, open, and the game's Settings > Mod Settings tab with CWP's page | Languages, Settings (2.25.2) |
| 11 | You at a gun with the crew's line naming a target, and F3 with `[CWP 攻防]` while others weld | Combat (2.25.2) |

A shot that shows a player's or a server's name is cropped or blurred before it is uploaded (the repository is
public).
