# Bylaw: Git workflow

> Parent: [CONSTITUTION](../../CONSTITUTION.md), Chapters 3, 4 and 6. [繁體中文](git-workflow.zh-TW.md)

Branches, what to update before each commit, the commit message, and how a version is released.

**Which branches exist, and which way does work flow between them?**

```mermaid
flowchart LR
    K["wf/K1 ... wf/K4<br/>one package each,<br/>its own worktree"] -->|merged by the integrator| D["dev-X.Y<br/>integration of a design line"]
    T["topic branch<br/>one change, e.g. wp-medical"] --> D
    D -->|release gate passed| R["release-X.Y.Z<br/>plus annotated tag vX.Y.Z"]
    R --> M["main<br/>what players have"]
    R -->|a released bug| H["hotfix-X.Y.Z.N"]
    H --> R2["release-X.Y.Z.N<br/>plus tag vX.Y.Z.N"]
    R2 --> M
    R -.->|notes from the CHANGELOG pair| G["GitHub Release<br/>zh-TW notes, then English"]
```

**What do I do, in which order, before a commit and before a release, and what stops me?**

```mermaid
flowchart TD
    A["1 memory-bank: progress, activeContext, decisionLog"] --> B["2 README.md and README.zh-TW.md"]
    B --> C["3 CHANGELOG.md and CHANGELOG.zh-TW.md"]
    C --> D["4 ROADMAP.md and ROADMAP.zh-TW.md"]
    D --> E["5 docs and their Mermaid diagrams,<br/>inspect.ps1 update for MODULES.md and patchlist.txt"]
    E --> F["git add, then the pre-commit hook<br/>runs the checks the staged files select"]
    F -->|a check fails| X["Stop: fix, stage again"]
    F -->|passes| G["git commit: type(scope): subject"]
    G --> H{"Releasing?"}
    H -->|no| Z["Done"]
    H -->|"yes: this was the chore(X.Y.Z) commit"| R["clean tree, then<br/>sh .githooks/pre-commit --range previous tag..HEAD"]
    R -->|"tree not clean, a check failed or skipped"| X
    R -->|"failed=0 and skipped=0"| T["release branch and annotated tag on that commit, push,<br/>GitHub Release, then the owner uploads in game"]
```

## Article 1: Branches

| Branch | What it is | Rules |
| --- | --- | --- |
| `main` | What players have: the latest release | Only releases and hotfixes reach it. Never force-pushed. |
| `dev-X.Y` (or `dev-X.Y.Z` for one step) | Integration of a design line, e.g. `dev-2.22` | The integrator merges packages here and runs the review rounds. |
| `wf/K1` … `wf/K4` | One package of a version step, each in its own git worktree | Built from the step's contracts commit (`C0`), handed back with its `NOTES-K*`, merged by the integrator. |
| topic branches | One change (`wp-medical`, `feature/surgery-bed`, …) | Short-lived; merged into `dev-X.Y`. |
| `hotfix-X.Y.Z.N` | A fix to a released version | Fixes only; becomes `release-X.Y.Z.N` and is merged into the next step (2.22.1 contains 2.22.0.1 and 2.22.0.2). |
| `release-X.Y.Z(.N)` | The exact released commit | Kept forever, never moved. |

1. Every release has an **annotated tag** `vX.Y.Z` or `vX.Y.Z.N` on its release commit (`git tag -a v2.22.7 -m "CWP
   2.22.7"`), from 2.22.6 on. Tags are never moved or deleted.
2. Only the integrator edits `tools/ratchet.txt`, at a merge, and only downwards.
3. Destructive operations (`reset --hard`, force-push, deleting a branch someone else uses) need the owner's request.

## Article 2: Before each commit

In this order. Skip a step only when the change really doesn't touch it.

| # | What | When |
| --- | --- | --- |
| 1 | **Memory bank** (`memory-bank/`) | Always for an important operation; see the [memory bank bylaw](memory-bank.md). Never skipped. |
| 2 | **README pair** | When players see something new, a command or setting changes, or the numbers in it change |
| 3 | **CHANGELOG pair** | When a player can notice the change; developer notes go in the version's developer section |
| 4 | **ROADMAP pair** (`ROADMAP.md`, `ROADMAP.zh-TW.md`) | When a planned item is done, moved or dropped |
| 5 | **Docs and diagrams** | ARCHITECTURE, TESTING, COMPATIBILITY, the design doc, `priorities.xml` notes, `tools/README.md`, both languages, with their two Mermaid diagrams ([visual docs bylaw](docs-visual.md)). After intended class or patch changes: `inspect.ps1 update`, then read the diff. |

Then stage and let the pre-commit hook run ([verification bylaw](verification.md)). Commit only what was staged and
checked.

## Article 3: Commit message

```text
<type>(<scope>): <subject>

<body: why, what changed for the player, which checks the hook selected, what was not checked>

<footer: Refs, BREAKING CHANGE, Co-Authored-By>
```

| Type | For |
| --- | --- |
| `feat` | New behaviour (a new board job, order, setting) |
| `fix` | A bug fix |
| `docs` | Docs only (README, docs/, bylaws, constitution) |
| `refactor` | Moved or reshaped code, no behaviour change (with `inspect.ps1 compare`) |
| `perf` | Faster or cheaper with the same behaviour |
| `test` | A self-check group, a sample in `tools/samples`, a replay fixture |
| `chore` | Tools, version numbers, generated files, the hook |
| `revert` | Undoing an earlier commit |

- **Scope** is an area (`medical`, `board`, `damagecontrol`, `escort`, `logistics`, `tools`, `hook`, `governance`…) or a
  version (`2.22.7`, `2.22.0.3`): `feat(medical): …`, `fix(2.22.7): …`, `chore(2.22.7): version and changelogs`.
- **Subject:** English, imperative, no full stop, at most about 72 characters.
- **Body:** wrapped at 120 characters, like the docs.
- **Co-Authored-By:** a commit an AI assistant co-authored ends with the trailer `Co-Authored-By: <assistant name>
  <its no-reply address>`.
- No personal names, e-mail addresses, user paths or Steam IDs in any part of the message.
- Commits before this constitution keep their `2.22.6: …` form; history is not rewritten.

## Article 4: Releasing a version

1. Set `modversion` in `CrewWorkPriorities/filelist.xml` (and `gameversion` if a newer game was tested).
2. Write the version in `CHANGELOG.md`, `CHANGELOG.zh-TW.md`, `workshop/changenote.txt` and the notes in
   `priorities.xml`; update the README pair, `docs/COMPATIBILITY*.md` and the workshop description where needed, and
   check the numbers in them (settings sections, patched methods).
3. Update the memory bank (`progress`, `activeContext`; `decisionLog` for decisions taken in the version) and the ROADMAP
   pair.
4. Commit all of it (`chore(X.Y.Z): …`); the hook checks the staged files as for any commit. Range mode reads the
   working tree and lists only committed changes, so the version bump must be committed before the gate.
5. **Release gate**, on the now clean working tree: `sh .githooks/pre-commit --range <previous release tag>..HEAD` (Git
   Bash; e.g. `v2.22.6..HEAD`). It needs `failed=0` and `skipped=0`: the hook stops when the tree is not clean, and in
   range mode a skipped check counts as failed. For a version without a previous tag, use the previous release commit.
   `check-all.ps1` is not the gate; it is run only after a game or LuaCs update or when the owner asks.
6. On that commit: create `release-X.Y.Z` and the annotated tag (`git tag -a vX.Y.Z -m "CWP X.Y.Z"`); push branch and
   tag when the owner asks.
7. Create the GitHub Release for the tag: the Traditional Chinese notes first, then the English ones, both from the
   CHANGELOG pair, with the scope of the checks stated honestly.
8. The owner uploads to the Steam Workshop from inside the game ([steps](../../workshop/README.md)).

## Article 5: Packages in parallel

A version step built in packages works like 2.22.5 and 2.22.6:

1. `C0` on `dev-X.Y`: contracts, switches and wiring the packages share.
2. `wf/K1` … `wf/K4`, each in its own worktree, each with its own `NOTES-K*` (what it did, what it asks of the
   integrator). A package doesn't touch another package's files.
3. The integrator merges them one by one (`merge K1: …`), answers the notes, runs the hook in range mode over the merged
   changes, and lowers `ratchet.txt` where counts went down.
4. Review rounds and rechecks follow on `dev-X.Y` (`fix(2.22.7): recheck 2 …`) until the release gate passes.
