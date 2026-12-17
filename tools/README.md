# Tools

PowerShell scripts, a small .NET tool and a Python script for checking CWP. PowerShell 7 is recommended;
`check-all.ps1` also runs in Windows PowerShell 5.1. Paths default to a standard Steam install. If yours is different,
set `BAROTRAUMA_DIR`, `LUACS_DIR` (the LuaCs workshop folder) or `CSC_DLL` (Roslyn's `csc.dll` from a .NET SDK).
Generated files go to `work/` (git-ignored).

How they're used is described in [CONTRIBUTING](../CONTRIBUTING.md) (daily work) and
[TESTING](../docs/TESTING.md) (what each check finds, checking a refactoring, live tests).

## Checks

| Script | What it does |
| --- | --- |
| `check-all.ps1` | Everything below, plus whether every XML file can be read. Run it before every commit. It must end with `CHECK OK`; otherwise the exit code is 1. |
| `publicize.ps1` | Makes copies of the installed game's assemblies with everything public. Run it once, and again after every game update. |
| `build.ps1 -Target DedicatedServer\|Barotrauma -RefSet luacs\|game` | Compiles the mod the way LuaCs does: every `.cs` in `CSharp/Shared`, with LuaCs's global usings. `luacs` uses the references LuaCs ships (as in the game), `game` the installed game. |
| `bindcheck.ps1 -Dll <built dll>` | Checks that every game type and member the build uses exists in the installed game. Otherwise there'd be a `MissingMethodException` in play. |
| `checkpatch.ps1 patchlist.txt <game dll> <built dll>` | Checks that every patched method exists with the listed argument types, and that the patches use the parameter names Harmony injects. |
| `lint_cwp.py <CSharp/Shared>` | Looks for mistakes that once made it into a release. |
| `digest.py --selftest <log> <expected.json>` | Checks the log digest (below) against a sample: every number in the JSON must come out the same. `check-all.ps1` runs it on both samples in `samples/`. |
| `REPLAY build` (in `check-all.ps1`, 2.22.2) | Compiles `replay/` (the replay runner, below) so a change to `Domain` that breaks it fails at once. |
| `HARMONY` (in `check-all.ps1`, 2.22.2) | The game's `0Harmony.dll` must be the HarmonyX build on which CWP's postfixes taking `bool __runOriginal` were verified (2.16.0: `HarmonyManipulator.WritePostfixes` declares the variable for postfixes). After a game or LuaCs update that changes it: verify again, then update `$HarmonyVerified`. |

## Lint ratchets (2.22.2)

`lint_cwp.py` has error rules (any finding fails) and **ratchets**: counts of an old pattern that may only go down.
`ratchet.txt` holds the baseline per rule (`R14 146`, …); a count above it fails, a count below it prints a hint to lower
the line. Only the integrator edits `ratchet.txt` (at a merge, never upward). `hotpaths.txt` lists the methods that run
every frame or every tick (`Class.Method`, one per line); R19/R20 count allocations and LINQ inside them. Every lint run
prints `RATCHET R14=n/base …` before the `LINT` line. The rules are described at the top of `lint_cwp.py`.

## Replay runner: replay/ (2.22.2)

`inspect.ps1 replay <record_*.jsonl> [-Weights <weights.xml>]` builds `replay/` (it compiles the mod's own pure
`CSharp/Shared/Domain` code next to `Runner.cs`, nothing else) and re-solves the board rounds recorded with
`<BoardFixes record="true">`, printing `REPLAY solves=N differ=…`. It is for calibrating the weights offline; it is not a
test suite. `-Weights` overrides `Weights` fields by name.

## Reading a play log: digest.py

`python -I tools/digest.py <log> [<log> ...]` reads console or server logs (`ConsoleLogs`, the dedicated server's
`DebugConsoleLog_Server_*.txt`) and prints at most 80 lines: per round its time span, the `[CWP 效能]` lines and the
longest single call per feature, the problem lines (audit, exceptions, failed live checks, broken invariants, strikes)
with the most frequent one, the exceptions per call site, the journal counts (leases, backlog, roster, minds, audit), the
trace's A→B→A flips with idle within 10 s, and the `[CWP RESULT]` line. Rounds are split at `[CWP 回合] 開始` (2.21.1),
in older logs at vanilla's `Round started.`. Standard library only; no JSON output.

| Sample | What it is |
| --- | --- |
| `samples/digest-sample.txt` | 290 lines cut from a real 2.20.7 play log (two rounds, the 164.8 ms hitch), **de-identified**: every player name is `Player1…`, every bot or NPC name `Bot1…`. The repository is public: a new sample must be de-identified the same way before it is committed. |
| `samples/digest-format.txt` | Synthetic lines in the exact formats 2.21.1 prints (`[CWP 回合]`, `[CWP 例外]`, `[CWP 稽核]`, `[CWP RESULT]`), so a change to one of them that the digest no longer reads fails `check-all`. |

## inspect.ps1

Checks that need to understand the code. The tool itself is in `inspect/` and is built automatically when it changes.

| Command | What it does |
| --- | --- |
| `inspect.ps1 check` | Checks the source against `patchlist.txt`, `structure.txt` and `docs/MODULES.md`, and runs the semantic rules below. Part of `check-all.ps1`. Builds first; `-NoBuild` uses the last server build. |
| `inspect.ps1 update` | Rewrites `patchlist.txt` and `docs/MODULES.md` from the source. Use it after intended changes, then look at the diff. |
| `inspect.ps1 replay <record_*.jsonl> [-Weights <file>]` | Builds and runs the replay runner (above). |
| `inspect.ps1 compare old.dll new.dll [renames.txt]` | Compares two builds method by method, to check a refactoring. |
| `inspect.ps1 registry [order]` | Lists what each feature registers. `order` shows it in the order it runs instead. |
| `inspect.ps1 bands <dll> [reference dir]` | The priority table read from a build's IL (2.22.0): every float constant in [40, 70) used as an objective priority, by value, with its name in `Foundation/Priorities/Bands.cs` and where it's used; the sums on the `toppriority` setting; the other floats in that range by count. Pass `tools\work\pub` as the reference dir so vanilla's parameter names resolve. A report: exit code 0. |

- The semantic rules run on the compiler's model of the source (`inspect/Analyzers.cs`); each finding is a
  `PROBLEM CWPnnn path:line` line, and the summary is the `RULES` line:
  - **CWP100**: no float literal between 59 and 60 outside `Foundation/Priorities/Bands.cs`. That band is the executor's
    (above the fight loop's 59, below the player orders' 60); name a new value in `Bands` and use `Bands.X`.
    Comments and strings don't count. A priority the code works out (`Config.TopPriority + 0.15f`,
    `AIObjectiveManager.LowestOrderPriority - 0.1f`) isn't a literal and stays as it is; `Bands` documents it.
  - **CWP200**: the ship's domains (`Board/Domains`). The note of `Stage.Partial`/`NotCovered`/`Vanilla`/`Off` is a
    literal or a const (so `cwp_matrix` prints what the code says); every concrete `ShipDomain` is created in
    `DomainList.Create`; no stage method is only a `throw`.
  - They live in the inspect tool rather than in a csc analyzer DLL because the tool already builds the whole
    compilation and runs in `check-all`; `lint_cwp.py` keeps the regex rules (R1–R26; see its header).
  - **CWP102** (2.22.2): no numeric literal other than 0, 0.5 and 1 in the cost model files (`Value.cs`, `Risk.cs`,
    `ClearingHouse.Layers.cs`, `PathCache.cs`, `HazardMap.cs`, `Dispatch.Board.cs`, `Domain/**/Stake*.cs`); every
    number is named in `Domain/Scheduling/Weights.cs`, so the replay runner can override it.
- `structure.txt` is edited by hand: the layers, the maximum file length, descriptions for the index, and exceptions with their
  reasons (currently none).
- `patchlist.txt` is generated. Each line is
  `vanilla type|method|argument types (* = any)|class with the patch|prefix=…;postfix=…`.

## Installing and syncing

| Script | What it does |
| --- | --- |
| `install-to-game.ps1` | Replaces the mod in `LocalMods` with the one in the repository. The old one is kept in `work/backups`. Close the game first. |
| `sync-from-game.ps1` | The other way round, for changes made only in the game's copy. It refuses if it would overwrite work in the repository: uncommitted changes, an older version in the game, or different source files. `-Force` skips that check. |
| `make-preview.ps1` | Draws `PreviewImage.png`, the workshop preview. Run it with `powershell.exe` (5.1). |
