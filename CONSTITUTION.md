# CWP Constitution

The highest rules of the Crew Work Priorities (CWP) repository. Every contributor, human or coding agent, follows them;
the bylaws in [.github/bylaws](.github/bylaws/) give the details, and the tools enforce what can be checked.
[繁體中文](CONSTITUTION.zh-TW.md)

Version **v1.0.3**, adopted 2026-12-18 (after the 2.22.6 release), amended 2026-12-21 (v1.0.1: Article 14's transition is done; v1.0.2: Articles 7.3, 10 and 13, the generated docs and the changelog history folder) and 2026-12-23 (v1.0.3: Article 21, when the self-check runs by itself; Article 5, a round's start). How to change it: [Article 30](#article-30-amendments).

**Which rule wins when two disagree, and where is each one written?**

```mermaid
flowchart TD
    C["CONSTITUTION.md<br/>highest rules"] --> B[".github/bylaws/*.md<br/>architecture, git-workflow, memory-bank,<br/>verification, docs-visual"]
    B --> T["Tool rules<br/>tools/structure.txt, tools/lint_cwp.py,<br/>inspect.ps1 rules CWP1xx, .githooks/pre-commit"]
    T --> W["Code, settings and docs<br/>CrewWorkPriorities/, priorities.xml, docs/, README"]
    C -.->|every amendment is recorded in| D["memory-bank/decisionLog.md"]
    A["AGENTS.md, CLAUDE.md<br/>notes for coding agents"] -.->|"summarise, never override"| C
```

**What does a change go through before players get it, and where does it stop?**

```mermaid
flowchart TD
    S["Docs first: design doc, ARCHITECTURE,<br/>TESTING, README pair updated"] --> K["Code in the right layer,<br/>registered in Register()"]
    K --> G["git add, then the pre-commit hook<br/>runs only the checks the staged files select"]
    G -->|a selected check fails| X["Stop: fix it, stage again"]
    G -->|selected checks pass| M["Commit: type(scope): subject"]
    M --> I["Integration on dev-X.Y"]
    I --> R["Release gate: the same hook,<br/>--range previous tag..HEAD"]
    R -->|"tree not clean, a check failed or skipped"| X
    R -->|"failed=0 and skipped=0"| T["release-X branch, annotated tag vX,<br/>GitHub Release, the owner uploads to Steam"]
    T --> P["The owner plays: cwp_board check<br/>and the round report in the F3 console"]
    P -->|a problem is found| H["hotfix-X, version X.Y.Z.N"]
    H --> G
```

## Chapter 1: Order of the rules

### Article 1: Hierarchy

1. This constitution is the top.
2. Below it are the bylaws in `.github/bylaws/`: [architecture](.github/bylaws/architecture.md),
   [git workflow](.github/bylaws/git-workflow.md), [memory bank](.github/bylaws/memory-bank.md),
   [verification](.github/bylaws/verification.md) and [visual docs](.github/bylaws/docs-visual.md).
3. Below the bylaws are the tool rules: `tools/structure.txt`, the rules in `tools/lint_cwp.py` and `tools/inspect`
   (CWP100…), `tools/ratchet.txt`, `tools/hotpaths.txt` and `.githooks/pre-commit`.
4. `AGENTS.md`, `CLAUDE.md`, `CONTRIBUTING*.md` and `docs/` describe how to work under these rules. They may summarise
   them, never loosen them.

### Article 2: Conflicts

1. A lower rule never contradicts a higher one. When they disagree, the higher one wins and the lower one is fixed in
   the same change that finds the conflict.
2. A tool rule is never loosened just to make a check pass (no `structure.txt` exception, no raised ratchet, no rule
   switched off for that reason).
3. What no rule covers is decided by the owner; the decision goes into `memory-bank/decisionLog.md`.

## Chapter 2: Architecture

### Article 3: Six layers, never upwards

The source in `CrewWorkPriorities/CSharp/Shared` has six layers, from the bottom: `Domain` < `Foundation` < `Crew` <
`Board` < the features (`Work`, `Teamwork`, `Combat`, `Medical`, `DamageControl`, `Logistics`, `Escort`, `Hauling`,
`Exploration`, `Navigation`, `Duties`, `Integrations`) < `App`/`Dev`. A folder uses its own layer and the ones below it,
**never one above**. When a lower layer really needs a feature, it declares a delegate with a safe default that
`App/Wiring.cs` connects (for the board: `App/BoardKinds.cs`, `App/RosterClaims.cs`). `tools/structure.txt` is the
written form of this article.

### Article 4: `Domain` is pure

`Domain` holds rules on plain values: no game type, no clock or chance (the time is a parameter), no mutable static
state. `inspect.ps1 structure` and lint R13 check it.

### Article 5: Features register themselves

Every feature registers its patches, hook, steps at a round's start (if it needs any) and settings in `Register()` and is
listed in `App/ModuleList.cs`, whose order is deliberate. Patches go through `p.Patch` only. A failing feature never stops
the others.

### Article 6: What bots may do

1. Player orders always win: automatic work stays below priority 60, and a player's order is always obeyed and answered.
2. Bots act only on what the crew knows (`Awareness`); items are recognised by what they do, never by name.
3. Work is published on the work board and granted as leases; players are counted as hands and never assigned.
4. No bot is made to do something silently: every grant, refusal, draft or fallback is recorded in the journal and,
   where a player would notice, said.

The details are in the [architecture bylaw](.github/bylaws/architecture.md) and [AGENTS.md](AGENTS.md).

## Chapter 3: Docs and memory

### Article 7: Docs first

1. The docs say what the code must do; the code follows them. Before a behaviour changes, its design doc
   (`docs/design/`), [ARCHITECTURE](docs/ARCHITECTURE.md), [TESTING](docs/TESTING.md) or the settings notes in
   `priorities.xml` say what will change.
2. The README pair is the face of the mod and is kept current with every release.
3. Generated docs (`docs/MODULES.md`, `tools/patchlist.txt`, produced by `inspect.ps1 update`; `docs/generated/*`,
   produced by `inspect.ps1 docs`) are never edited by hand.

### Article 8: Two languages

A document with a `.zh-TW.md` version is changed in both languages in the same commit. Comments and code summaries are
in English; in-game text, console and journal lines are in Traditional Chinese with an area tag (`[CWP 急救]`…).

### Article 9: Memory bank

1. `memory-bank/` (projectBrief, productContext, activeContext, progress, decisionLog, architect, systemPatterns) is the
   project's long-term memory, kept in the repository.
2. It is updated with every important operation, in this order: `progress` > `activeContext` > `decisionLog`.
3. When you want to write a note, update the memory bank instead of starting a new file.

The [memory bank bylaw](.github/bylaws/memory-bank.md) says which file changes when.

## Chapter 4: Versions and history

### Article 10: Changelog

`CHANGELOG.md` and `CHANGELOG.zh-TW.md` follow [Keep a Changelog](https://keepachangelog.com/): newest first, one
`## [version] - YYYY-MM-DD` section per release, written for players first. Every change a player can notice is in both.
Before each commit, check whether it needs an entry. The root files hold the current line's roll-up, the newest release
and the one before it; older sections live verbatim in `docs/history/` (Article 13).

### Article 11: Version numbers

CWP uses numbers in the spirit of [Semantic Versioning](https://semver.org/), with one addition:

| Part | Example | Meaning |
| --- | --- | --- |
| `X.Y` | `2.22` | A design line with its own design doc (`docs/design/2.22-DESIGN.zh-TW.md`) |
| `X.Y.Z` | `2.22.6` | One planned step of that line; it may add behaviour, each behind its own switch while switches exist |
| `X.Y.Z.N` | `2.22.0.2` | Hotfix `N` on release `X.Y.Z`: fixes only, no new behaviour |

The version lives in `CrewWorkPriorities/filelist.xml` (`modversion`). The first number changes only by an amendment of
this article.

### Article 12: Commit messages

From the adoption of this constitution on, commits follow [Conventional Commits](https://www.conventionalcommits.org/):
`<type>(<scope>): <subject>`, where the scope is an area (`medical`, `board`, `tools`…) or a version (`2.22.7`). The body
says why and what was checked. A commit an AI co-authored ends with a `Co-Authored-By:` trailer. Older commits keep
their `2.22.6: …` form; history is not rewritten.

### Article 13: Auditable history

From 2.22.6 on, every release has a `release-X` branch, an annotated tag `vX` and a GitHub Release (Traditional Chinese
notes first, then English); earlier releases are found through their release branches and CHANGELOG sections.
Published changelog sections, tags and release branches are never rewritten. A published changelog section may only be
moved verbatim from the root changelog to `docs/history/`, checked byte for byte against its tag (the HISTORY check);
tags and release branches are never moved. A correction is a new entry.

## Chapter 5: How we develop

### Article 14: Rewrite directly

CWP is in early development. A change replaces the old code directly: superseded APIs, aliases and legacy branches are
removed, and their callers and docs are updated in the same change. History stays auditable through the changelogs,
tags and releases, not through dead code.

**Transition (decision D1), done in 2.22.9:** 2.22.9 deleted the 2.20.7 paths (`WorkBoard.Guard`'s legacy path, the
damage dispatch's P1/P2, `cwp_board legacy`, which now only answers that it is retired) and the restore switches with
round evidence; their keys are retired (noted once, ignored). The restore switches without evidence yet are listed in
`Fixes.KeptRestore` and are decided by an owner round in 2.22.10. Switching a feature off means vanilla, not 2.20.7; a
fix to existing behaviour replaces the old code directly, with no restore switch.

### Article 15: Keep every reproducible case

A case worth checking once is worth keeping. It goes where it is run again, never into a throwaway console session:

- a de-identified log cut with its expected numbers in `tools/samples/`;
- a recorded board round for the replay runner in `tools/replay/`;
- a group of the in-game read-only self-check (`cwp_board check`).

No test restates the code's own logic, and a check that cannot fail is removed.

### Article 16: Keep it small and clean

Files are at most 400 lines (`Type.cs`, `Type.Part.cs`), one class has one job, and every class and part has a
`/// <summary>`. A refactoring is checked with `inspect.ps1 compare`, every difference explained. Each commit should
leave the code a little cleaner than it was.

## Chapter 6: Verification

### Article 17: No CI

CWP has no continuous integration and never adds one: no `.github/workflows`, no scheduled or remote runs. Checks run on
the contributor's computer, where the game and LuaCs are installed.

### Article 18: The pre-commit hook is the main check

`.githooks/pre-commit` selects its checks **from the staged files only** and never runs everything. Set it up once with
`git config core.hooksPath .githooks`. A check it cannot run on this computer is reported as
`skipped`, never as passed. Skipping the hook (`--no-verify`) needs the owner's request.

### Article 19: The release gate

A release passes the same hook in range mode over the version's changed files, after the release commit, on a clean
working tree: `sh .githooks/pre-commit --range <previous release tag>..HEAD` (for example `v2.22.6..HEAD`). The gate
needs `failed=0` and `skipped=0`: the hook stops when the tree is not clean, and in range mode a skipped check counts as
failed.

### Article 20: `check-all.ps1` is a manual full run

`tools/check-all.ps1` is no longer routine and no longer the release gate. It is run by hand only after a game or LuaCs
update (when every binding may break; run `publicize.ps1` first) or when the owner asks.

### Article 21: In-game checks and the owner's play

There are no unit tests and no test-server suites by default. The in-game read-only self-check (it runs by itself at each
round's end, and with `cwp_board check` at any time) and the owner's own play are the behaviour tests. A test-server
scenario is run only when the owner asks, following [TESTING](docs/TESTING.md#live-tests).

### Article 22: Honest reports

Every report says which checks were selected, on which files or range, and what was not checked. A selected run is
never called a full pass, and a build with 0 errors is never called proof.

The [verification bylaw](.github/bylaws/verification.md) has the details.

## Chapter 7: Visual docs

### Article 23: Two diagrams per key doc

Every README and key doc, in every language, has at least two different Mermaid diagrams: the first shows the
components and data boundaries, the second the order of operations with its failure or stop conditions. A one-line
question precedes each. Diagrams use names a reader finds in the game, the F3 console or `priorities.xml`, and change in
the same commit as the behaviour they show.

### Article 24: Demos are real

A demo (a section marked with the HTML comment `demo`) shows a real screenshot, never a drawn or invented one. Key
docs and their screenshots are registered in `.githooks/visual-docs.tsv`. The
[visual docs bylaw](.github/bylaws/docs-visual.md) has the details.

## Chapter 8: Privacy and safety

### Article 25: The repository is public

No personal names, e-mail addresses, Windows user paths (`C:\Users\…`), Steam IDs, server or save names go into the
repository: not in code, docs, samples, commit messages or the memory bank. Log cuts are de-identified (players
`Player1…`, bots and NPCs `Bot1…`); examples use the game's own bot names already used in the docs.

### Article 26: Only the owner publishes

Nothing is committed, pushed, tagged or released unless asked. Only the owner uploads to the Steam Workshop, from inside
the game. `install-to-game.ps1` and live tests touch the owner's game and need the owner's go-ahead.

## Chapter 9: Bylaws and amendments

### Article 27: Bylaws

A bylaw names its parent chapter, never contradicts this constitution, and is written in English and Traditional
Chinese. A new bylaw is added to Article 1 and to `CLAUDE.md`.

### Article 28: Tool rules

A tool rule implements a bylaw or an article. Each rule says why it exists (in `structure.txt`, at the top of
`lint_cwp.py`, or in `tools/README.md`). An exception to a tool rule carries its reason next to it.

### Article 29: Precedence of this text

Where the English and Traditional Chinese texts differ, the owner decides which is right and both are corrected in the
same commit.

### Article 30: Amendments

1. An amendment is proposed with its reason and recorded in `memory-bank/decisionLog.md` (date, articles changed, old
   and new version).
2. Its version changes: **major** when an article is removed or its meaning reversed, **minor** when an article is
   added, **patch** for wording.
3. Both language files, the affected bylaws and `AGENTS.md` change in the same commit, `docs(constitution): …`.

Current version: **v1.0.3**.
