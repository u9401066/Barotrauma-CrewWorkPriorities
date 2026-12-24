# Bylaw: Verification

> Parent: [CONSTITUTION](../../CONSTITUTION.md), Chapter 6. [繁體中文](verification.zh-TW.md)

What is checked, when, by which tool, and what a report may claim. What each check finds is described in
[TESTING](../../docs/TESTING.md); the tools themselves in [tools/README](../../tools/README.md).

**Which checks exist, what does each one read, and which run on their own?**

```mermaid
flowchart LR
    subgraph OFF["Offline, on the contributor's computer"]
        IDX["Staged files<br/>git index"] --> HOOK[".githooks/pre-commit<br/>selects checks"]
        RNG["--range prev tag..HEAD"] --> HOOK
        HOOK --> SEL["Selected checks<br/>inspect.ps1 check, lint_cwp.py,<br/>XML, greps, builds, digest.py,<br/>MACHINES, VISUALDOCS"]
        GAME["Installed game and LuaCs<br/>tools/work/pub"] --> ALL["tools/check-all.ps1<br/>manual full run"]
    end
    subgraph LIVE["In the owner's round"]
        BC["cwp_board check<br/>read-only, at any time; runs<br/>by itself at the round's end"]
        RR["F3 console: CWP 回合, CWP RESULT,<br/>CWP 稽核, journal lines"]
        LOG["ConsoleLogs"] --> DG["tools/digest.py summary"]
    end
    SEL -.->|cannot see play| BC
```

**In what order do the checks run, and what stops the work?**

```mermaid
flowchart TD
    C["Change staged"] --> H["Hook prints each selected check<br/>and the PRECOMMIT line"]
    H -->|a selected check fails| X1["Stop: fix and stage again"]
    H -->|passes| M["Commit, report names the selected checks"]
    M --> U{"Game or LuaCs updated?"}
    U -->|yes| P["publicize.ps1, then check-all.ps1"]
    P -->|not CHECK OK| X2["Stop: fix bindings or patches,<br/>new HarmonyX: verify, then update HarmonyVerified"]
    P -->|CHECK OK| R
    U -->|no| R{"Releasing?"}
    R -->|yes| RC["Commit chore(X.Y.Z)"] --> G["Hook in range mode, clean tree:<br/>--range previous tag..HEAD"]
    G -->|"tree not clean, a check failed or skipped"| X1
    G -->|passes| PL["Release, the owner plays"]
    R -->|no| PL
    PL -->|cwp_board check failures or audit lines| HF["Fix or hotfix X.Y.Z.N"]
```

## Article 1: No CI

There is no CI and none is added: no `.github/workflows`, no scheduled, remote or cloud runs, no pre-push hook. The
checks need the installed game and LuaCs, which only the contributor's computer has.

## Article 2: The pre-commit hook

1. Set it up once per clone: `git config core.hooksPath .githooks`. Then every `git commit` runs `.githooks/pre-commit`
   (a small `sh` script calling `.githooks/precommit.py`, Python 3.8+, standard library only). By hand:
   `sh .githooks/pre-commit`; `--dry-run` prints the selection only. `precommit.py` uses no syntax newer than Python 3.8
   (the `SCRIPTS` check compiles it with the Python that runs the hook only, so an edit is also parsed with an older
   one, e.g. `py -3.11`).
2. It reads **the changed files only** (staged, or a range) and selects the checks they call for. It never runs
   `check-all.ps1`, never starts a test server and never needs the network.
3. Each selected check prints one line (`ok`, `FAILED` or `skipped` with its summary); the last line is
   `PRECOMMIT selected=N results=N ok=N failed=N skipped=N (scope: …; only the checks above ran, not a full check)`.
   `selected` counts the selected checks, `results` their result lines (`BUILD` gives one line per build, then
   `INSPECT`, `BINDCHECK` and `CHECKPATCH`). Exit code 1 when a check failed: the commit stops.
4. A check that needs what the computer doesn't have (`tools/work/pub` from `publicize.ps1`, LuaCs, the game, a .NET SDK)
   (PowerShell, `dotnet`) is `skipped` with its reason. In staged mode it doesn't stop the commit, and the report must
   say it was skipped; in range mode (the release gate) a skipped check counts as failed.
5. `git commit --no-verify` is used only when the owner asks, and the report says the hook was skipped.

The selection table is in [tools/README](../../tools/README.md#the-pre-commit-hook) (`select()` in
`.githooks/precommit.py` is the same table in code; they change together). In short:

| Changed | Selected |
| --- | --- |
| a doc in `.githooks/visual-docs.tsv` | `VISUALDOCS` |
| `*.xml`; scripts in `tools/` or `.githooks/` | `XML`; `SCRIPTS` |
| `*.cs` under `CrewWorkPriorities/CSharp/Shared` | `GREPS` (A4, A8), `LINT` on those files with their ratchets, `BUILD DedicatedServer` + `INSPECT`, `SAID` (2.23.1; also for `Texts/Lines/Said.*` and `medical*.xml`), `BINDCHECK`, and `CHECKPATCH` when patches are touched |
| `tools/devtest/` (2.27.0, the test harness; in range mode whatever selects `BUILD`) | `HARNESS` (both targets built with `-DevTest`, then the binding check), `LINT` on those files |
| client code (`CSharp/Client`, `#if CLIENT`) | also `BUILD Barotrauma` |
| `tools/crews/`, `tools/ratchet.txt` (2.26.0) | `BUILD DedicatedServer` + `INSPECT`, whose `CREWS` line says whose every static field is, that none of them holds a crew's state, and what a new round makes of that state (CWP130 to CWP138) |
| `CSharp/Shared/Domain/`, `tools/replay/` (what the replay build compiles) | `MACHINES` |
| settings code (`Foundation/Configuration/`, `SchemaLayout*.cs`, a feature's `*.Settings.cs`, or a `.cs` with `new SettingsSection(`, `Fixes.Add…(`, `new SettingInfo` or a reader call such as `r.Bool("…")`), `Texts/Settings/`, a mod `medical*.xml` | `SETTINGS` (labels, and every `fix=` names a live switch) |
| `docs/generated/`, settings and machine code, `Texts/Settings/`, the hand docs DOCGEN reads, any mod `.cs`/`.lua` with a `[CWP ` tag, `Journal.Note(`, a `Ref Rn` cite or `new SettingsSection(` (2.22.10) | `DOCGEN` (`inspect.ps1 docs -Check`: generated docs equal the code; hand docs name live settings; the A-list and references match) |
| `Texts/`, `tools/texts-families.txt`, a `.cs` that calls `Lines.` (2.22.10) | `TEXTS` (the languages of `Texts/Languages.xml`, the same ids and placeholders, no unused id) |
| `CHANGELOG*.md`, `docs/history/` (2.22.10) | `HISTORY` (moved sections byte-identical to their tag; each version once; every version of the newest tag still somewhere) |
| `workshop/`, the preview image (2.22.10) | `STEAM` (the Workshop texts' size, the preview, the GitHub description) |
| `docs/diagrams/`, `docs/images/`, `tools/diagrams/`, `render-diagrams.ps1`, `make-cards.ps1`, `make-scenes.py`, `drawing.py`, `tools/scenes/` | `DIAGRAMS` (every diagram source rendered: its render key, over the source, the theme and the renderer, in `docs/images/diagrams.tsv`, its PNG and card current; every picture story the one in `docs/images/scenes/scenes.tsv`; every image at most 1 MiB; hashes only, no rendering) |
| `tools/digest.py`, `tools/samples/` | `DIGEST` |
| `lint_cwp.py`, `ratchet.txt`, `hotpaths.txt`, an `Integrations/*/integration.xml` | `LINT` over the whole source |
| never | `HARMONY`, `PUB`, the builds against the installed game, XML over every file, and lint over everything unless the linter or its lists changed: only `check-all.ps1` |

`LINT` runs `tools/lint_cwp.py`. It stays until Roslyn analyzers give the same findings on the same source (decision
G10 in `memory-bank/decisionLog.md`); the commit that retires it switches this row to the analyzer build.

## Article 3: The release gate

A version is released when the same hook passes in range mode over every file the version changed. The release commit
(`chore(X.Y.Z): …`, which went through the hook in staged mode) is made first, so the working tree is clean; then:

```bash
sh .githooks/pre-commit --range v2.22.6..HEAD    # Git Bash, from the repository root
```

The gate needs **failed=0 and skipped=0**. Range mode reads the working tree, so the hook stops at once (`STOP`, exit 1)
when `git status --porcelain` is not empty, and in range mode a skipped check counts as failed. The start is the
previous release tag (tags exist from `v2.22.6`; before that, the previous release commit). `check-all.ps1` is not the
gate. 2.22.7 is the first release gated this way (`docs/governance` is merged into `dev-2.22` before its gate,
decision G1).

## Article 4: `check-all.ps1`, the manual full run

`tools/check-all.ps1` runs everything: six builds (server and client, against LuaCs's references, the installed game and,
since 2.27.0, with the test harness), the binding check, the patch check, `inspect.ps1 check`, lint, XML, the digest self-test, the replay build and
machine checker, the HarmonyX version, the settings labels and the greps. It ends with `CHECK OK` or `CHECK FAILED (n)`.

It is run by hand **only**:

1. after a game update or a LuaCs update, when every binding may break: run `publicize.ps1` first; a different HarmonyX
   is verified and then `$HarmonyVerified` updated;
2. when the owner asks.

Its result, with the game and LuaCs versions, goes into `memory-bank/progress.md`.

## Article 5: In the game

1. There are no unit tests. No test restates the code's own logic; a check compares two independent paths or reads what
   really happened in the round. A check that cannot fail is removed.
2. `cwp_board check` runs the read-only checks against the owner's real round at any time; its summary line is
   `[CWP 自檢] … 失敗 0` when nothing failed. They also run by themselves at each round's end, with the summary in the round
   report (`[CWP 回合] 自檢：… 失敗 0`), and not while the round is played: up to and including 2.25.2 they also ran about
   60 s in, which stopped the game for a moment (`<Board livecheck>` brings that back for an evening that needs it).
3. The round report (`[CWP 回合]`, `[CWP RESULT]`, `[CWP 稽核]`) and the journal say what happened;
   `python -I tools/digest.py <log>` summarises a log.
4. The owner tests in play. Test-server scenarios (`devtest.flag`, `cwp:scenario`) are not run by default; only when the
   owner asks, following the safety steps in [TESTING](../../docs/TESTING.md#live-tests) (game closed, backups, sandbox,
   never a campaign, restore afterwards, check the simple-physics line).

## Article 6: Where a reproducible case goes

A case found once is kept where it runs again, never in a throwaway console session:

| Case | Goes into |
| --- | --- |
| A log pattern the digest must read | `tools/samples/` (de-identified cut plus its expected JSON) |
| A board decision to re-solve | a recorded round for `tools/replay/` |
| A rule a round can break | a part of `cwp_board check` |
| A mistake that shipped once | a `lint_cwp.py` rule or an `inspect` rule (CWPnnn) |

## Article 7: What counts as evidence

| Claim | Evidence |
| --- | --- |
| The change compiles and keeps the structure | The hook's output: selected checks and their result lines |
| A refactoring changes nothing | `inspect.ps1 compare` output, every difference explained |
| The behaviour works in play | The owner's round: `cwp_board check` summary, journal and round-report lines, best with an `off` control in the same round |
| A log shows something | `digest.py` output on that log |
| It still works after a game or LuaCs update | `CHECK OK` from `check-all.ps1`, with the versions |

Not evidence: a build with 0 errors alone (patches find their targets by name), one run without a control, a test that
restates the code, "should work".

## Article 8: Reporting the scope

Every report, commit body and release note states:

```text
Checked: pre-commit hook (staged | range v2.22.6..HEAD): <the selected checks>; PRECOMMIT selected=N results=N ok=N failed=0 skipped=N
Skipped: <check and its reason, if any>
Not checked: <e.g. builds against the installed game, HarmonyX, play>
```

A selected run is never called a full pass, a skipped check is never reported as passed, and nothing is called tested
in game unless a round was played.
