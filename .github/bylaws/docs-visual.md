# Bylaw: Visual docs

> Parent: [CONSTITUTION](../../CONSTITUTION.md), Chapter 7. [繁體中文](docs-visual.zh-TW.md)

How the READMEs and key docs explain CWP with diagrams, how diagrams are rendered as images for the Steam Workshop, and
when a screenshot may be shown as a demo.

**Which files make up a visual doc, and who checks what?**

```mermaid
flowchart LR
    TSV[".githooks/visual-docs.tsv<br/>doc path, then its PNG paths"] --> HOOK[".githooks/visual-docs<br/>run by the pre-commit hook"]
    DOC["Key doc, both languages<br/>README.md, README.zh-TW.md, docs/..."] --> HOOK
    PNG["Real screenshots<br/>PNG, none yet"] -.->|only with a demo marker| DOC
    HOOK -->|"staged text, or the working tree with --range / --all"| R["Report: diagrams found,<br/>registered images referenced"]
    PRE["Mermaid preview<br/>GitHub or an editor"] --> REV["Reviewer: labels and arrows<br/>match the game"]
    MMD["docs/diagrams/*.mmd<br/>Workshop diagram sources"] -->|tools/render-diagrams.ps1| IMG["docs/images/*.png<br/>+ diagrams.tsv"]
    IMG -->|tools/make-cards.ps1| CARD["docs/images/cards/*.png<br/>+ cards.tsv, 1920x1080"]
    IMG --> DG["DIAGRAMS check in the hook:<br/>hashes, sizes, at most 1 MiB"]
    CARD --> DG
    STORY["tools/make-scenes.py, drawing.py,<br/>scenes/replay.tsv"] --> SCN["docs/images/scenes/*.png, breach.gif<br/>+ scenes.tsv"]
    SCN --> DG
```

**In what order do I update a doc's diagrams, and when must I stop?**

```mermaid
flowchart TD
    B["Behaviour changes: a board job,<br/>a setting in priorities.xml, an F3 line"] --> D1["Update diagram 1:<br/>components and data boundaries"]
    D1 --> D2["Update diagram 2:<br/>order with failure and stop conditions"]
    D2 --> Z["Same change in the .zh-TW.md file"]
    Z --> V["Check the rendering in a Mermaid preview"]
    V -->|a diagram doesn't render| X["Stop: fix the Mermaid"]
    V --> S{"Showing a demo?"}
    S -->|no real screenshot| N["No demo, no invented image"]
    S -->|"real screenshot, de-identified"| P["Add the PNG, list it in visual-docs.tsv"]
    N --> H["Stage with the behaviour change,<br/>the hook checks the staged docs"]
    P --> H
    B --> W{"Also in a Workshop diagram,<br/>docs/diagrams/*.mmd?"}
    W -->|yes| RD["Edit the source, run render-diagrams.ps1,<br/>then make-cards.ps1"]
    RD --> H
    H -->|"DIAGRAMS: a source not rendered again,<br/>or an image over 1 MiB"| X2["Stop: render, stage the PNG,<br/>the card and both manifests"]
```

## Article 1: Which docs

A **key doc** is one listed in `.githooks/visual-docs.tsv`: the READMEs, the constitution and these bylaws,
`AGENTS.md`, and the guides for architecture, entry points, compatibility, operation and verification (`docs/`,
`CONTRIBUTING`, `tools/README.md`). A new key doc is added to the list in the same commit; a moved one is moved there.
Generated docs (`docs/MODULES.md`, and since 2.22.10 `docs/generated/*`: MACHINES.md carries one state diagram per
machine, no question diagrams) and history (`CHANGELOG*`, `docs/history/*`) are not key docs.

## Article 2: Two different diagrams

Every key doc, in every language, has at least two different Mermaid diagrams:

1. **Components and data boundaries:** what the parts are and what crosses between them (for example the layers and
   `App/Wiring.cs`, or the work board, the roster and the leases).
2. **Order of operations with failure or stop conditions:** what happens first, next and last, and where it stops or
   falls back (for example the pre-commit hook stopping a commit, or a lease being paused and expiring).

A second copy of the first diagram doesn't count as the second.

Some key docs exist in English only and have never had a `.zh-TW.md` version (`AGENTS.md`, `tools/README.md`,
`docs/REFERENCES.md`; Constitution Article 8 applies only to docs that have one). For them "every language" means that
one file. A doc that gets a `.zh-TW.md` version later registers it in the same commit.

## Article 3: The question line

A one-line question in bold comes right before each diagram and says what the diagram answers, for example
**Who gets the next treatment job, and why?** The diagram answers that question and nothing much else.

## Article 4: Names readers can find

Labels use names a reader can find in the game, the F3 console or the config: `cwp_board check`, `cwp_board why`,
`[CWP 急救]`, `<CareFixes rescueboard>`, `priorities.xml`, a class or file name for developer docs. The `.zh-TW.md` file
uses Traditional Chinese labels with the same structure; command names, tags and settings stay as they are.

## Article 5: Same commit

A diagram is updated in the same commit as the behaviour, structure or procedure it shows, in both languages. A
behaviour change whose diagram is now wrong is not finished.

## Article 6: Demos only with real screenshots

1. A demo is marked with an HTML comment holding only the word `demo` (`<!--`, `demo`, `-->` on one line) and shows a
   real screenshot of the game or a terminal, or a GIF filmed in the game (`docs/images/demos/`, at most 1 MiB): the input or command to reproduce it, what to look at, and its limits.
   It is embedded with a relative Markdown path and alt text.
2. A drawing, a mock-up or an invented console output is never presented as a demo. What was set up for a film (places,
   wounds, orders, light) is said beside it; the words in a caption's quotation marks were really said in that take.
3. A screenshot is de-identified: no player, Steam or server names, no Steam IDs, no save names, no user paths. Bot names
   the game gave are fine.

## Article 7: `.githooks/visual-docs.tsv`

One line per key doc: the doc's path from the repository root, then tab-separated PNG paths it shows (none is fine).

```text
README.md
docs/ARCHITECTURE.md
docs/<doc>.md<TAB>docs/images/<screenshot>.png   (<TAB> is a tab character; a doc with a demo, none exists yet)
```

The pre-commit hook's `VISUALDOCS` check reads only the registered docs that changed (their staged text): each needs at
least two different Mermaid blocks with a text line (the question) before each, its registered PNGs present and
referenced, and a demo marker only with a registered PNG. A change to the list or to the check itself checks every
listed doc. Alone: `sh .githooks/visual-docs [--range A..B | --all]`. Before committing, look at the diagrams in a
Mermaid preview; the reviewer checks that the pictures match the steps.

## Article 8: Rendered diagrams for the Workshop

1. Diagrams for the Steam Workshop (the description's `[img]` and the gallery) are PNGs rendered from Mermaid sources in
   `docs/diagrams/<name>.mmd` with `tools/render-diagrams.ps1` and one shared theme (`tools/diagrams/theme.json`, a
   light background baked in). The PNG is `docs/images/<name>.png`; the gallery card made from it by
   `tools/make-cards.ps1` is `docs/images/cards/<name>.png` (1920x1080). The source format and the commands are in
   [docs/diagrams/README.md](../../docs/diagrams/README.md).
2. They are diagrams of the code at the commit they are part of, labelled as diagrams (the card says "Diagram /
   示意圖"); every box and arrow matches that code. They are never presented as screenshots or demos (Article 6).
   Labels give short English, then Traditional Chinese, with names a reader can find (Article 4).
3. A source change is rendered again and committed with its PNG, its card and both manifests
   (`docs/images/diagrams.tsv`, `docs/images/cards/cards.tsv`) in the same commit, together with the behaviour it shows
   (Article 5); so is a change to the theme or to either tool, for every diagram. The pre-commit hook's `DIAGRAMS` check
   enforces it: every source has a manifest row with its render key (a SHA-256 over the source, the theme and the
   renderer) and the PNG's bytes and size, every card's key also covers `make-cards.ps1` and matches, and every PNG under
   `docs/images/` is at most 1 MiB. The check compares hashes only and never renders. The cards are made again at a
   version bump (their footer names the version; `workshop/README.md`).
5. Legible: a diagram's text is at least 12 px high on its 1920x1080 card (`make-cards.ps1` prints the size and warns
   below it). A diagram too dense for that is split into two sources, each with its own card.
4. Rendered diagrams are not key docs and need no question line; a key doc that shows one still has its own two
   Mermaid diagrams (Article 2).

## Article 9: Picture stories

1. The stories (`docs/images/scenes/*.png`, 1920x1080, four panels), the replay of a real round (`replay.png`) and the moving
   story (`breach.gif`, 960x540) show what the crew does. `tools/make-scenes.py` draws them from simple shapes with the helpers in
   `tools/drawing.py`, which it shares with `make-preview.py`. No picture, texture or logo of the game or of a mod is copied.
2. They are never a demo (Article 6). Each says "Illustration, not gameplay｜示意圖，不是遊戲畫面" in the picture itself.
3. Every panel shows something the crew does at the commit it is part of; what is said is a line of `Texts/Lines`, shortened at
   most. A behaviour change that makes a panel wrong redraws it in the same commit (Article 5).
4. The replay draws only what `tools/scenes/replay.tsv` took from a round's log: who, in which room, when. Nobody stands in a
   room the log doesn't name, and the picture says what the log doesn't tell. The player is "YOU｜你" (Article 6, 3).
5. English and Traditional Chinese in every picture, captions and speech at least 22 px on the 1920x1080 page, names and
   labels at least 17 px. The script stops at a text that leaves its panel and at a picture over 1 MiB.
6. The pictures and `docs/images/scenes/scenes.tsv` are committed with a change to anything they are drawn from. `DIAGRAMS`
   compares each picture's key (a SHA-256 over the script, the helpers, `replay.tsv` and the submarine's rooms), bytes and size
   with its row; it never draws. They name no version, so a version bump alone doesn't redraw them.
