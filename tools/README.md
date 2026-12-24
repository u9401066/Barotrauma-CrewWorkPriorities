# Tools

PowerShell scripts, two small .NET tools and Python scripts for checking and tuning CWP. PowerShell 7 is recommended;
`check-all.ps1` also runs in Windows PowerShell 5.1. Paths default to a standard Steam install. If yours is different,
set `BAROTRAUMA_DIR`, `LUACS_DIR` (the LuaCs workshop folder) or `CSC_DLL` (Roslyn's `csc.dll` from a .NET SDK).
Generated files go to `work/` (git-ignored).

How they're used is described in [CONTRIBUTING](../CONTRIBUTING.md) (daily work) and
[TESTING](../docs/TESTING.md) (what each check finds, checking a refactoring, live tests).

There is no CI and there won't be one. The main check is the **pre-commit hook** (below): it runs only the checks the
changed files call for. `check-all.ps1` is the manual full run, for after a game or LuaCs update or when the owner asks
for it. A case worth keeping goes into `samples/`, a `replay/` fixture or an in-game self-check group (`cwp_board check`),
never into a throwaway script.

## The pre-commit hook

Setup, once per clone: `git config core.hooksPath .githooks`. Then every `git commit` runs `.githooks/pre-commit`. It is
a small `sh` script that calls `.githooks/precommit.py` (Python 3.8+, standard library only), which calls the scripts in
this folder. It never runs `check-all.ps1`, never starts a test server and never needs the network. `precommit.py` must
stay valid Python 3.8: `SCRIPTS` compiles it with the Python that runs the hook only, so parse an edit with an older one
too (`py -3.11 -c "import ast; ast.parse(open('.githooks/precommit.py', encoding='utf-8').read())"`).

**Which parts does the hook use, and what does each part read?**

```mermaid
flowchart LR
    commit["git commit"] --> hook[".githooks/pre-commit (sh)"]
    hook --> sel[".githooks/precommit.py: selection table"]
    index[("staged text: git show :path")] -->|"lint, greps, XML, scripts, visual docs"| sel
    wt[("working tree")] --> tools
    sel --> tools["tools/: build.ps1, inspect.ps1, bindcheck.ps1, checkpatch.ps1, digest.py, settings_labels.py"]
    tools --> refs[("tools/work/pub, LuaCs references, the installed game")]
    sel --> tsv[".githooks/visual-docs.tsv"]
    sel --> line["PRECOMMIT selected=N results=N ok=N failed=N skipped=N"]
```

| Mode | Command | Files | Text read |
| --- | --- | --- | --- |
| Staged (what `git commit` runs) | `sh .githooks/pre-commit` | `git diff --cached` (renames as delete + add) | the staged text for lint, greps, XML, scripts and visual docs; the working tree for builds, inspect, the machine checker, settings labels and the digest (the hook prints a `NOTE` when a staged file also has unstaged changes, or when untracked `.cs` files would be compiled) |
| Range (the release gate) | `sh .githooks/pre-commit --range v2.22.6..HEAD` | `git diff A B` | the working tree, which must be clean (otherwise `STOP`, exit 1); old versions for the lint ratchets come from `A`; a skipped check counts as failed |
| Selection only | add `--dry-run` | as above | nothing is checked |

The release gate is the range mode over the version's changes, run after the release commit:
`sh .githooks/pre-commit --range <previous release tag or commit>..HEAD`. It needs **failed=0 and skipped=0**: it stops
at once when `git status --porcelain` is not empty, and a skipped check counts as failed. Each selected check prints one
line (`ok`, `FAILED` or `skipped` and its summary); the last line is
`PRECOMMIT selected=N results=N ok=N failed=N skipped=N (scope: staged|range A..B; only the checks above ran, not a full check)`,
where `selected` counts the selected checks and `results` their result lines (`BUILD` expands to one line per build plus
`INSPECT`, `BINDCHECK`, `CHECKPATCH`). The exit code is 1 when a check failed (in range mode also when one was
skipped). A check that needs what this machine doesn't have (`tools/work/pub` from `publicize.ps1`, LuaCs, the game, a
.NET SDK, PowerShell, `dotnet`) is `skipped` with the reason ("a build was not possible here"); in staged mode it doesn't
fail the commit, and the report must say so.

**In what order does the hook work, and where does it stop?**

```mermaid
flowchart TD
    a0{"range mode: working tree clean?"} -->|no| st["STOP: exit 1, commit or stash first"]
    a0 -->|"yes, or staged mode"| a
    a["list the changed files (staged, or --range A..B)"] --> b{"any check selected?"}
    b -->|no| z["PRECOMMIT selected=0: commit goes on"]
    b -->|yes| c["text checks: VISUALDOCS, XML, SCRIPTS, GREPS, LINT"]
    c --> d["DIGEST, SETTINGS, MACHINES (when selected)"]
    d --> e{"BUILD selected? references present?"}
    e -->|missing| s["BUILD, INSPECT, BINDCHECK, CHECKPATCH skipped: a build was not possible"]
    e -->|yes| f["build.ps1 DedicatedServer (+ Barotrauma for client code)"]
    f -->|errors| g["INSPECT, BINDCHECK, CHECKPATCH not run"]
    f -->|errors=0| h["inspect.ps1 check -NoBuild, then BINDCHECK, CHECKPATCH;<br/>HARNESS on its own builds (when selected)"]
    s --> r{"any FAILED? (range mode: or skipped)"}
    g --> r
    h --> r
    r -->|yes| x["exit 1: the commit stops; fix and stage again"]
    r -->|no| y["exit 0: only the listed checks ran"]
```

The selection table (`select()` in `.githooks/precommit.py` is the same table in code; change both together):

| Check | Selected when a changed path is | What runs |
| --- | --- | --- |
| `VISUALDOCS` | a doc listed in `.githooks/visual-docs.tsv`; the list itself, `.githooks/visual-docs` or `precommit.py` (then every listed doc) | at least two different `mermaid` code blocks, a text line (the question) before each, registered PNGs present and referenced, a `<!-- demo -->` only with a registered PNG. Alone: `sh .githooks/visual-docs [--range A..B \| --all]` |
| `XML` | any `*.xml` | parses it |
| `SCRIPTS` | `*.py` under `tools/` or `.githooks/`, `.githooks/pre-commit`, `.githooks/visual-docs` | Python compiles; `sh -n`; hook scripts stay LF |
| `GREPS A8` | `*.cs` under `CrewWorkPriorities/CSharp/Shared` | `check-all.ps1`'s A8 rules on those files (settings writes, the pressure-door job source outside `DamageControl/Pressure`, and since 2.22.8 `ErrandSource.ReactorRod` outside `DamageControl/Reactor`) |
| `GREPS A4` | the same, or one of the seven wrap objectives | `TrySetState(` outside `Navigation/Doorways/DoorGate*.cs` (the one door writer since 2.22.8); the wraps' `CwpRetreat`/`CwpGoHold` base |
| `GREPS A10` | `docs/ARCHITECTURE(.zh-TW).md`, `docs/design/2.22-DESIGN.zh-TW.md` | the 2.22.4 terms in that doc |
| `LINT` (changed files) | `*.cs` under `CSharp/Shared` or `tools/devtest` | `lint_cwp.py --files`: the error rules on those files; each ratchet counted in the old and new versions of those files, an increase fails |
| `LINT` (whole source, the mod only) | `lint_cwp.py`, `ratchet.txt`, `hotpaths.txt`, an `Integrations/*/integration.xml` or `Integrations/neighbours.xml` | `lint_cwp.py` against `ratchet.txt`, as in `check-all.ps1` |
| `DIGEST` | `digest.py`, `samples/` | `digest.py --selftest` on both samples |
| `SETTINGS` | `CSharp/Shared/Foundation/Configuration/`, a `SchemaLayout*.cs`, a feature's `*.Settings.cs`, a `.cs` under `CSharp/Shared` whose old or new text has `new SettingsSection(`, `Fixes.Add(`/`AddKept(`/`AddNumber(`, `new SettingInfo` or a reader call (`r.Bool("…")`, `Float`, `Int`, `Choice`, `Ids`, `Text`, `Priority`); `Texts/Settings/`, `settings_labels.py`, `inspect/Settings.cs`; a mod `medical*.xml` (2.22.10) | `inspect.ps1 settings`, then `settings_labels.py` (2.22.10 review: also every `fix=` of a medical XML names a live fix switch) |
| `MACHINES` | `CSharp/Shared/Domain/`, `replay/` (what `replay.csproj` compiles; the checker runs `Domain/Machines/MachineCatalog.All()`) | `inspect.ps1 machines` (builds `replay/`, runs the static machine checker) |
| `BUILD DedicatedServer` + `INSPECT` | any `.cs` under `CrewWorkPriorities/CSharp`; `build.ps1`, `luacsc/`, `env.ps1`, `inspect.ps1`, `inspect/`, `structure.txt`, `patchlist.txt`, `docs/MODULES.md`, `bindcheck.ps1`, `checkpatch.ps1`; `crews/`, `ratchet.txt` (2.26.0) | one build against LuaCs's references, then `inspect.ps1 check -NoBuild -ServerOnly` (patch list, structure, module index, semantic rules, and the crews' state: [the crews tool](#the-crews-tool-crews-2260)) |
| `BUILD Barotrauma` (client) | a changed `.cs` under `CSharp/Client` or with an `#if`/`#elif` naming `CLIENT` (old or new version); `build.ps1`, `env.ps1`, `inspect.ps1`, `inspect/`, `structure.txt` | the client build too, and `inspect.ps1 check -NoBuild` checks both structures |
| `SAID` (2.23.1) | whatever selects `BUILD`; `Texts/Lines/Said.*.xml`, `texts.py`, a `medical*.xml` (then the client build too) | `inspect.ps1 texts -NoBuild`, then `texts.py check`: every line written as a Traditional Chinese literal has its text in the complete languages of `Texts/Languages.xml` (a `complete="lines"` one: without F3's lines), no text is left of a literal that is gone, no `[number]` its source lacks. What is missing is **reported** at a commit (the line is said in Traditional Chinese until then) and fails in range mode |
| `BINDCHECK` | any `.cs` under `CSharp`; `bindcheck.ps1`, `build.ps1`, `env.ps1` | `bindcheck.ps1` on each dll just built |
| `CHECKPATCH` | a `.cs` with `.Patch(` or a `…Prefix`/`…Postfix`/`…Finalizer`/`…Transpiler` method (old or new version); `patchlist.txt`, `checkpatch.ps1` | `checkpatch.ps1` on each dll just built |
| `HARNESS` (2.27.0) | anything under `tools/devtest/`; in range mode whatever selects `BUILD` | `build.ps1 -DevTest` for both targets and `bindcheck.ps1` on the results, which are deleted again. A file that is in the mod and in `tools/devtest` too fails it |
| `TEXTS` (2.22.10) | anything under `CrewWorkPriorities/Texts/`, `tools/texts-families.txt`, `.githooks/doccheck.py`, or a staged `.cs` under `CSharp/Shared` with `Lines.` | `doccheck.py` TEXTS on the staged text: every line file and settings label file has the same ids in the complete languages of `Texts/Languages.xml` (what a `complete="lines"` one lacks is counted at a commit and fails in range mode); a translation's `[placeholders]` are a subset of the Traditional Chinese ones (`literal` ids exempt); every `Lines.Get("id"…)` the code asks for exists, or matches a declared `family` glob (ids built at run time); an id nothing asks for fails unless listed as `unused` with a reason; a stale `unused`/`literal` entry fails. Why: a line missing in one language prints the zh-TW fallback in play, which no build notices |
| `HISTORY` (2.22.10) | `CHANGELOG.md`, `CHANGELOG.zh-TW.md`, anything under `docs/history/`, `.githooks/doccheck.py` | `doccheck.py` HISTORY: every `## [x]` section in `docs/history/CHANGELOG-*.md` is byte-identical (newlines normalised) to the same section at the newest `v*` tag that has it, each version appears once per language across the changelog and the history, every version of the newest tag's changelog is still in one of them, and a published section still in `CHANGELOG.md` equals the newest tag's (2.22.10 review). Why: Constitution Art. 13 (v1.0.2), a published section is never rewritten, only moved verbatim to `docs/history/` |
| `STEAM` (2.22.10) | anything under `workshop/`, `CrewWorkPriorities/PreviewImage.png`, `.githooks/doccheck.py` | `doccheck.py` STEAM: `description.bbcode` and `changenote.txt` at most 7,800 UTF-8 bytes (Steam takes 8,000; A-10.3) with balanced `[tags]`; the preview a PNG of at most 1 MiB (the game's publish tab refuses more); `github-about.txt` a `description:` of at most 350 characters and 1-20 `topics:`. Why: the upload fails or cuts the text, and only the owner would notice, in the game |
| `DIAGRAMS` | anything under `docs/diagrams/`, `docs/images/`, `tools/diagrams/` or `tools/scenes/`; `render-diagrams.ps1`, `make-cards.ps1`, `make-scenes.py`, `drawing.py`, `replay/boats/played.tsv`, `.githooks/doccheck.py` | `doccheck.py` DIAGRAMS on the staged files: every `docs/diagrams/<name>.mmd` has a row in `docs/images/diagrams.tsv` whose render key (SHA-256 over the SHA-256s of the source, `diagrams/theme.json` and `render-diagrams.ps1`, each text UTF-8 without a BOM, CRLF as LF) is current and whose bytes and size are those of `docs/images/<name>.png`, which exists, then the Mermaid scale; every card `docs/images/cards/<name>.png` is 1920x1080 with a row in `cards.tsv` whose card key (the same inputs and `make-cards.ps1`) is current; every picture story `docs/images/scenes/<name>.png\|gif` has a row in `scenes.tsv` whose key (the same hash over `make-scenes.py`, `drawing.py`, `scenes/replay.tsv` and `replay/boats/played.tsv`), bytes and size are current; no row without its file; every PNG and GIF under `docs/images/` at most 1 MiB. It never renders (no browser in a hook). Why: a diagram on the Workshop page that no longer matches its source, or an image Steam refuses, is only seen after the upload (bylaw docs-visual, Articles 8 and 9) |
| `DOCGEN` (2.22.10) | anything under `docs/generated/`, `Foundation/Configuration/`, `Domain/Machines/`, `Texts/Settings/`, `tools/replay/`; an `Integrations/*/integration.xml`; `ModConfig.xml`, `Config/MainMenu.xml`, `Texts/MainMenu/`, `filelist.xml` (2.25.0); the README, ARCHITECTURE, TESTING and COMPATIBILITY pairs, `docs/REFERENCES.md`, `priorities.xml`, the Lua command table, `LogAreas.cs`, `digest.py`, `docgen.py`, `mainmenu.py`, `inspect.ps1`, `inspect/Settings.cs`; any `.cs` or `.lua` of the mod that has a `[CWP ` tag, `Journal.Note(`, a `Ref Rn` cite or a `new SettingsSection(` (2.22.10 review) | `inspect.ps1 docs -Check`: the settings key list, the machine dump, then `docgen.py --check`. Fails when a generated doc differs from what the code gives, a hand doc names a setting that is neither live nor retired (V8), an `A-n.m` cited in code has no A-list row or a `code` row has no site (V11), an adapter has no REFERENCES row (V6), the README command table differs from the registered commands, a REFERENCES row is cited nowhere without a reason, or (2.25.0) `ModConfig.xml` leaves out a folder with code. A generated doc it cannot make (no machine dump yet) makes it `skipped`. Why: the docs are the player's manual; a doc that disagrees with the code is a bug |
| never | | `HARMONY` (the HarmonyX version), `PUB` (the publicized copy against the game), the builds against the installed game's references (`-RefSet game`), XML over every file, and lint over everything unless the linter or its lists changed: only in `check-all.ps1` |

## Checks

| Script | What it does |
| --- | --- |
| `check-all.ps1` | The manual full run: everything below, plus whether every XML file can be read. Not before every commit and not the release gate (that is the hook, above): run it after a game or LuaCs update, when every binding may break, or when the owner asks. It must end with `CHECK OK`; otherwise the exit code is 1. |
| `publicize.ps1` | Makes copies of the installed game's assemblies with everything public. Run it once, and again after every game update. |
| `build.ps1 -Target DedicatedServer\|Barotrauma -RefSet luacs\|game` | Compiles the mod the way LuaCs does: every `.cs` in `CSharp/Shared`, with LuaCs's global usings. `luacs` uses the references LuaCs ships (as in the game), `game` the installed game. With `luacs`, 2.26.0.1: a second time with the compiler LuaCs ships (`luacsc/`, its line `LUACSC SERVER\|CLIENT … errors=`), because that one decides whether the mod loads. `-DevTest` (2.27.0): with the test harness of [`devtest/`](../docs/TESTING.md#live-tests) copied in, into files of its own (`work/cwp_<refs>_devtest_<target>.dll`). |
| `bindcheck.ps1 -Dll <built dll>` | Checks that every game type and member the build uses exists in the installed game. Otherwise there'd be a `MissingMethodException` in play. |
| `checkpatch.ps1 patchlist.txt <game dll> <built dll>` | Checks that every patched method exists with the listed argument types, and that the patches use the parameter names Harmony injects. |
| `lint_cwp.py <CSharp/Shared>` | Looks for mistakes that once made it into a release. `--files <list> [--new <dir>] [--old <dir>]` (2.22.7, the hook): the same rules on the listed files only, the ratchets compared between their old and new versions. |
| `digest.py --selftest <log> <expected.json>` | Checks the log digest (below) against a sample: every number in the JSON must come out the same. `check-all.ps1` runs it on both samples in `samples/`. |
| `REPLAY build` (in `check-all.ps1`, 2.22.2) | Compiles `replay/` (the replay runner, below) so a change to `Domain` that breaks it fails at once. |
| `HARMONY` (in `check-all.ps1`, 2.22.2) | The game's `0Harmony.dll` must be the HarmonyX build on which CWP's postfixes taking `bool __runOriginal` were verified (2.16.0: `HarmonyManipulator.WritePostfixes` declares the variable for postfixes). After a game or LuaCs update that changes it: verify again, then update `$HarmonyVerified`. |

## Lint ratchets (2.22.2)

`lint_cwp.py` has error rules (any finding fails) and **ratchets**: counts of an old pattern that may only go down.
`ratchet.txt` holds the baseline per rule (`R14 146`, …); a count above it fails, a count below it prints a hint to lower
the line. Only the integrator edits `ratchet.txt` (at a merge, never upward). `hotpaths.txt` lists the methods that run
every frame or every tick (`Class.Method`, one per line); R19/R20 count allocations and LINQ inside them. Every lint run
prints `RATCHET R14=n/base …` before the `LINT` line. The rules are described at the top of `lint_cwp.py`.

2.22.10 adds three ratchets and narrows one (C0 baselines; the packages bring them down):

| Rule | Counts | C0 baseline |
| --- | --- | --- |
| R20 | raw module timers (`if (now - last < gap) return;`); `Cadence.cs`, `Perf.cs` and lines tagged `// R20 instance:` (a per-entity field) or `// R20 hold:` (a dwell or hysteresis) are exempt; new periodic work goes through `Cadence.Due` | 122 |
| R37 | `NtBridge.Present` outside `Integrations/` and `Dev/` not tagged `// R37 nt-presence:` (ask `Capabilities.Has` instead) | 25 |
| R38 | `.AddObjective(` outside `Board/Execution/` and `Dev/` not tagged `// V1 reflex:`, `// V1 order:` or `// V1 grant:` (the board is the one broker, V1) | 31 |
| R39 | a bool method or property named `Calm`, `Quiet` or `Crisis` outside `Board/Ship/` and `Domain/Ship/` (the ship-wide questions are `ShipMode`'s) | 13 |

2.26.0 adds two for "one engine, several crews": a second crew can only work if nothing says "the" crew.

| Rule | Counts | C0 baseline |
| --- | --- | --- |
| R42 | `Submarine.MainSub` (or `MainSubs`) outside `Dev/`: each crew has a main sub of its own. The message names the new lines and what to ask instead | 200 |
| CWP130 | static fields that hold a crew's state, or are only guessed to be the world's. It needs types, so `inspect.ps1 check` counts it (the `CREWS` line), against the same `ratchet.txt`; the message names the new fields and the three ways out | 3039 |

A ratchet that reaches 0 becomes a hard rule at the release that gets it there (the integrator converts it, never a
package). **2.22.10 settle:** R18, R20, R25, R26, R28, R30, R31, R33-R37 and R39 are hard rules now (`HARD` in
`lint_cwp.py`; `RATCHET … R18=0/hard`): any site fails, in a whole-source and in a scoped run, and their old baseline
lines are history comments at the end of `ratchet.txt`. Ratchets left: R14, R17, R19, R22, R23 (2, Gun/Watch, 2.23), R29
and R38 (9 sites, each with its reason in ROADMAP 2.23).

## Replay runner: replay/ (2.22.2)

`inspect.ps1 replay <record_*.jsonl> [-Weights <weights.xml>]` builds `replay/` (it compiles the mod's own pure
`CSharp/Shared/Domain` code next to `Runner.cs`, nothing else) and re-solves the board rounds recorded with
`<BoardFixes record="true">`, printing `REPLAY solves=N differ=…`. It is for calibrating the weights offline; it is not a
test suite. `-Weights` overrides `Weights` fields by name.

## The crew simulator: replay/Sim/ (2.26)

`inspect.ps1 sim` plays whole evenings of a boat, its crew and what goes wrong, second by second, with the mod's own `Domain`
code deciding. It is for tuning: does another value of a parameter help, over many evenings, by more than chance? It is no
check, never a gate and not in the hook, and what it finds is a reason to look or to try it in play, not a proof.

**What decides in a simulated evening, and what only stands in for the game?**

```mermaid
flowchart LR
    subgraph IN["Measured, numbers only"]
        BOAT["replay/boats/*.tsv<br/>rooms, ways, devices (boats.py)"]
        EVE["samples/evening-*.tsv<br/>rates and times of a played log (evening.py)"]
    end
    subgraph REAL["The mod's Domain code"]
        COST["cost model, layers, assignment,<br/>lease rules, HullGraph walks"]
        CARE["patients (LifeLine, CareStakes),<br/>fires (FireStake), guns or leaks (FightSeats)"]
    end
    subgraph STAND["Stand-ins, named in every report"]
        BOARD["solve gate, lease sweep, stakes of holes and devices,<br/>who sits at which gun, watch, repairs in passing, players"]
        PHYS["water, fire, wear, stores, blows"]
    end
    BOAT --> BOARD
    EVE --> PHYS
    PHYS --> BOARD
    BOARD --> COST
    BOARD --> CARE
    COST --> OUT["figures per evening:<br/>compare, sweep, calibrate"]
    CARE --> OUT
```

| Command | What it does |
| --- | --- |
| `.\inspect.ps1 sim run [--boat played --crew 10 --evening 1218 --seed 1 --lines 80] [set]` | One evening told as a timeline, with its figures. For looking at how something comes about, never for judging a value. |
| `.\inspect.ps1 sim compare <set> [<set> ...]` | Each set against the present parameters: 3 boats × 3 kinds of evening × 24 seeds, 5 to 8 s per set on 16 threads. A set is `Key=value` or `name:Key=value,Key=value`. `--kinds 1` adds the table per kind of task. |
| `.\inspect.ps1 sim sweep <Key=v1,v2,...>` | The same for the values of one parameter. |
| `.\inspect.ps1 sim calibrate` | The played evenings beside simulated ones with the same boat, crew and minutes, and where the simulator is wrong. Look at it before believing anything else, and again after changing the simulator. |
| `.\inspect.ps1 sim params [part]` | What can be set, with the present value: every weight of `Weights.cs`, the holder's stick, the tenures, the reserve. |

**Reading a comparison.** Every set is dealt the same evenings: when something wears down, somebody is hurt or an enemy comes,
how strong it is and how long a hand takes for a given way depend on the seed and on what, where and when, never on how much the
crew did before. What the crew does still changes the evening, as it should: an enemy silenced sooner makes fewer holes. So each
figure is compared evening by evening. The line `Dealt the same: … moved 0 of 36 evenings` is that premise, tried every time with a
set that changes nothing but the tasks' numbers; if it moves anything, the comparison stops there, because chance would answer
instead of the parameter. `**` is a difference of three standard errors or more, `*` of two; many figures are looked at together,
so one `*` alone means nothing. The first seven figures decide (boat, water, crew, too late, first hand, done, guns). A set is
called better only when a deciding figure is clearly better, none is worse and no single situation leans the other way, and worse
only when a deciding figure is clearly worse; one that moves no figure at all can't be judged here. **Then run it again with other seeds** (`--from 1001`): the best of ten tries always
looks good, and what turns round with the seeds is no finding, better or worse.

Some figures need a word. *Urgent work* is holes, fires, broken devices, fuel rods and patients who had a clock when they were
hurt; a patient who dies counts with the time he waited. *Work for nothing* is the bots' way to a task they didn't finish, and
their work where the next one begins anew (chores, looks, stock); a hole half shut, a device half mended and a wound half dressed
keep what was done. *Idle* leaves out the hands kept in reserve; `calibrate` adds them, because the played log calls both idle.

**What it can't say.** Every report ends with the list: what is the mod's code, what stands in, what is missing (minds,
boarders, going outside, doors, surgery, ...), what is a guess. Docked time isn't worth reading, and small crews and crises are
less busy than in play (`sim calibrate`). A few constants can't be tried because the rules read them inside
(`ClearingHouse.ChurnCap`, `ClearingHouse.Horizon`, `LeaseRules.ClockLead`, `ClockWorth`). A surprising result was more than once a fault
of a stand-in (hands kept in reserve once stood still while idle ones wandered, so a reserve looked harmful): run
`sim run`, find the case, and only then believe it.

**Another evening or boat.** `python -I tools/evening.py <log> --write tools/samples/evening-<date>.tsv` reads the mod's own log
file (`ConsoleLogs/cwp_*.log`) into rates, times and shares; only numbers and the names of job families are written, no
person's name, no text. `--evening <date>` then uses its dangers, `<date>x3` three times as many. `python -I tools/boats.py <file.sub> --write
tools/replay/boats/<name>.tsv` measures a submarine file: room sizes, where rooms meet, device kinds by component, nothing
else of the file.

| File | What it is |
| --- | --- |
| `samples/evening-1222.tsv` | 12-22, version 2.23.0: five rounds, 42 min at sea and 77 docked, 8 to 10 bots, monsters only. The jobs' rates and lengths come from it. |
| `samples/evening-1218.tsv` | 12-18, version 2.22.6: 53 min at sea, 8 bots, one enemy vessel (47 rooms breached in nine minutes), three flooding crises (218 s together). |
| `replay/boats/played.tsv`, `small.tsv`, `large.tsv` | The boat of both evenings (31 rooms), a small scout (16) and a large transport (33). |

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
| `samples/digest-format.txt` | Synthetic lines in the exact formats 2.21.1 prints (`[CWP 回合]`, `[CWP 例外]`, `[CWP 稽核]`, `[CWP RESULT]`), so a change to one of them that the digest no longer reads fails the hook's `DIGEST` check (and `check-all`). |

## The talk meter: talk.py (2.26)

`python -I tools/talk.py [--lines 20] [--names] <log> [<log> ...]` measures how the crew talked in a played log, one column per log, so a
change of its texts can be seen in numbers. It reads the `[CWP 對話]` lines of the mod's own log file (`ConsoleLogs/cwp_*.log`;
the console leaves most of them out): lines per minute (all, in a fight, the fullest minute), **repeats** (the same line
with names and numbers masked), **near repeats** (alike by 72 % or more within a topic: mostly one sentence with another item in
it), how soon a line comes again, how many different lines there are per hundred, and the share and the repeats of each kind,
topic and speaker, with the small talk among a fight's lines. Only rounds count, from their first line to their last; the lobby between them doesn't. Speakers are numbered unless `--names` is given.

| | 12-18 (2.22.6, 53 min, a hard fight) | 12-22 (2.23.0, 119 min) |
| --- | --- | --- |
| lines a minute (in a fight) | 6.6 (9.7) | 3.5 (8.4) |
| repeats + near repeats | 42 % + 20 % | 31 % + 18 % |
| the same again within ten minutes | 49 % | 38 % |
| different lines per hundred | 58 | 63 |

## The lines written as literals (2.23.1, 2.24.0)

Many lines of the crew are written in the code as Traditional Chinese literals, and so are the reasons and conditions put
into them. `inspect.ps1 texts` reads the source with the compiler's model, starts at every call that says something and
follows the text back (locals, parameters, fields, returns, `?:`, joins) to the literals; `Texts/Lines/Said.<Language>.xml`
holds their texts, keyed by the literal's own words, so call sites need no id and a changed literal can't keep an old text.
The same is done for what F3 and the log file show as a problem or a key line (`Texts/Log/<Area>.<Language>.xml`; the
literals at most `LOG_DEPTH` steps from the call, the rest stays as written). The words of the data files that go into lines
(an operation's name, a step's label in `medical*.xml`; `DATA` in `texts.py`) are in `Said` too.

```powershell
.\inspect.ps1 texts                                  # the list (work\texts.tsv)
python texts.py update                               # new literals into the files; 简体中文 is made from them
python texts.py missing English > work\todo.tsv      # key, Traditional Chinese, place, what [0], [1]… are, English
python texts.py missing Russian said                 # one language, one set (said or log)
python texts.py fill English work\done.tsv           # lines of "key<TAB>text"
python texts.py check
```

**In the installed mod there is one text file per language** (2.27.0): `texts.py pack <mod folder>` puts all the files its `filelist.xml`
names together as `Texts/<Language>.xml`, because the game prints a white console line for every English text file it reads late. It
compares both sides tag for tag first and changes nothing when one differs, comes twice or is missing. `install-to-game.ps1` calls it;
the repository keeps its split files (`pack` refuses to run there).

In a text, `[0]`, `[1]`… may stand in any order or be left out; a text that is put after a name begins with a space, one put
after a sentence doesn't.

## inspect.ps1

Checks that need to understand the code. The tool itself is in `inspect/` and is built automatically when it changes.

| Command | What it does |
| --- | --- |
| `inspect.ps1 check` | Checks the source against `patchlist.txt`, `structure.txt` and `docs/MODULES.md`, runs the semantic rules below and (2.26.0) looks at whose every static field is (the `CREWS` line, [below](#the-crews-tool-crews-2260)). Part of `check-all.ps1` and of the hook. Builds first; `-NoBuild` uses the last builds; `-ServerOnly` (2.22.7) builds and checks the server build alone; `-Since <revision>` (2.26.0; the hook gives it) names the static fields that are new against that revision instead of `HEAD`. |
| `inspect.ps1 update` | Rewrites `patchlist.txt` and `docs/MODULES.md` from the source. Use it after intended changes, then look at the diff. |
| `inspect.ps1 docs [-Check]` | 2.22.10: writes the generated docs: `inspect settings` (the key list, `work/settings.tsv`), `replay machines --diagrams` (the machine dump, `work/machines.json`), then `python -I tools/docgen.py <repo> <tsv>`, which writes `docs/generated/SETTINGS.md`, `MACHINES.md` and `F3-TAGS.md`, and through `mainmenu.py` (2.25.0) the settings the game's main menu shows: `CrewWorkPriorities/Config/MainMenu.xml` and `Texts/MainMenu/*.xml`. Run it after adding or relabelling a setting. `-Check` writes nothing and fails on a difference or a problem (the hook's DOCGEN). Never edit a generated doc by hand. |
| `inspect.ps1 deadcode [out.md]` | 2.22.10: builds the server and the client and lists the methods, properties, fields, types and enum values with no reference in either build (`inspect/DeadCode.cs`; overrides, Harmony hosts and the like are left out). A report, never a failure: reflection targets and XML-named members still need a human reading before anything is deleted. `-NoBuild` uses the last builds. |
| `inspect.ps1 texts` | 2.23.1: lists every Traditional Chinese literal that reaches a player in `work/texts.tsv` (below). `-NoBuild` uses the last builds, `-ServerOnly` leaves the client's out. |
| `inspect.ps1 weapons [out.tsv]` | 2.25.0: the tier (sidearm, heavy, special, melee) of every weapon of vanilla and of every installed mod, with the reason and the numbers, made by the mod's own reader and rule (`tools/weapons` compiles them); prints the counts per package and the 20 most doubtful, writes the table to `work/weapons.tsv`. A report, not a check: run it after a weapon mod was added or updated. In a round `cwp_weapons` shows the same for the loaded mods. |
| `inspect.ps1 replay <record_*.jsonl> [-Weights <file>]` | Builds and runs the replay runner (above). |
| `inspect.ps1 fight [facts.tsv]` | 2.25.2: the balance between the guns and the leaks (`Domain/Ship/FightRepair`, compiled into `replay/`), three parts, exit 1 when one fails: the situations of `samples/fight.tsv` (seconds of the 12-18 fight and made-up ones, compartments and all, each with the hands at guns a player would expect); 20,000 mixed situations searched for a crew at the guns while fewer guns would have kept the ship, a flooded or overweight ship called afloat, or holes nobody is on; and the closed loop (`replay/Fight.Loop.cs`): 2,304 runs of 240 s with irregular salvos, counting seat changes, call-offs and ships lost against the fixed shares of 2.25.1. About 12 s. Run it after changing the rule or what it is told. |
| `inspect.ps1 mods [config_player.xml]` | 2.27.0: which mods CWP's table finds (`Domain/Mods/ModTable` on `CrewWorkPriorities/Integrations` and `medical.xml`), whose medicine packs count and which known problems apply: for the made-up lists of `samples/mods.tsv` (a renamed upload, a local copy, a mod switched off, an empty list; exit 1 on a difference), or for the mods a game has enabled (read only). It can't see which programs run, so a mod found only by its program is missing here |
| `inspect.ps1 dressings` | 2.26.0: which old bandages and casts the ward round takes off, changes or leaves (`Domain/Medical/DressingRules`, on the rows of `Integrations/Neurotrauma/medical.xml`), for the bodies of `samples/dressings.tsv`: the crew of a save, and what must stay (the last bandage over broken ribs, a cast on a fracture, a tourniquet). Exit 1 on a difference. Run it after changing the rule or those rows. |
| `inspect.ps1 sim run\|compare\|sweep\|calibrate\|params` | 2.26: the crew simulator (above): parameters tried over many simulated evenings. A tool, never a check. |
| `inspect.ps1 compare old.dll new.dll [renames.txt]` | Compares two builds method by method, to check a refactoring. |
| `inspect.ps1 crews fields \| rounds \| convert <Class \| Area/ … \| all> \| prove \| cost \| lookups` | 2.26.0: from one crew to several: [the crews tool](#the-crews-tool-crews-2260). |
| `inspect.ps1 registry [order]` | Lists what each feature registers. `order` shows it in the order it runs instead. |
| `inspect.ps1 bands <dll> [reference dir]` | The priority table read from a build's IL (2.22.0): every float constant in [40, 70) used as an objective priority, by value, with its name in `Foundation/Priorities/Bands.cs` and where it's used; the sums on the `toppriority` setting; the other floats in that range by count. Pass `tools\work\pub` as the reference dir so vanilla's parameter names resolve. A report: exit code 0. |

- The semantic rules run on the compiler's model of the source (`inspect/Analyzers.cs`); each finding is a
  `PROBLEM CWPnnn path:line` line, and the summary is the `RULES` line:
  - **CWP100**: no float literal between 59 and 60 outside `Foundation/Priorities/Bands.cs`. That band is the executor's
    (above the fight loop's 59, below the player orders' 60); name a new value in `Bands` and use `Bands.X`.
    Comments and strings don't count. A priority the code works out (`Config.TopPriority + 0.15f`,
    `AIObjectiveManager.LowestOrderPriority - 0.1f`) isn't a literal and stays as it is; `Bands` documents it.
  - They live in the inspect tool rather than in a csc analyzer DLL because the tool already builds the whole
    compilation and runs in the hook's `INSPECT` check and in `check-all`; `lint_cwp.py` keeps the regex rules (R1–R35; see its header; R35, 2.22.8: a damage-control or teamwork claim outside a `// R35 legacy <switch>` tag, ratchet 0).
  - **CWP102** (2.22.2): no numeric literal other than 0, 0.5 and 1 in the cost model files (`Value.cs`, `Risk.cs`,
    `ClearingHouse.Layers.cs`, `PathCache.cs`, `HazardMap.cs`, `Dispatch.Board.cs`, `Domain/**/Stake*.cs`); every
    number is named in `Domain/Scheduling/Weights.cs`, so the replay runner can override it.
  - **CWP120** (2.22.8): the single-writer rule. A door's `TrySetState(`, the reactor's `AutoTemp`, `TargetFissionRate`,
    `FissionRate`, `TargetTurbineOutput`, `PowerOn` and player flag, a battery's `RechargeSpeed` and (2.22.8 review) a
    relay's `IsOn` are written only in their writer's files (`Navigation/Doorways/DoorGate*`; `DamageControl/Reactor/ReactorOwner*`,
    `ReactorFuel.Job.cs`, `DamageControl.Reactor.cs`; nobody for batteries and relays) or `Dev/`. The `RULES` line prints `CWP120 write points=n problems=k`.
- `structure.txt` is edited by hand: the layers, the maximum file length, descriptions for the index, and exceptions with their
  reasons (currently none).
- `patchlist.txt` is generated. Each line is
  `vanilla type|method|argument types (* = any)|class with the patch|prefix=…;postfix=…`.

## The crews tool: crews/ (2.26.0)

CWP kept the state of "the" crew in about 3,000 static fields. For a second crew (an enemy's, the other PvP team's) each
class's state moved into an object, one per crew: `CrewState` for a round and `SessionState` for what outlives one
([where state lives](../docs/ARCHITECTURE.md#where-state-lives-2260)). A new round makes a new `CrewState` of every class, so no
class sets its fields back. Where a field was declared, a property of the same name stays (`private static ref double next => ref
Mine.next;`), so nothing that uses it changes. The tool says which fields those are, moves them, proves that nothing else
changed by the move, and shows what a new round makes of each of them. It works on the compiler's model of the source, like
`inspect/`.

**Which static field goes where, and who decides it?**

```mermaid
flowchart LR
    SRC["CSharp/Shared<br/>every static field and its uses"] --> CL{"whose is it?"}
    TXT["crews/crews.txt<br/>what the code can't show"] --> CL
    CL -->|"settings, prefabs, the world,<br/>the mod itself, constants"| ST["stays static"]
    CL -->|"a crew's, or in doubt<br/>(a list in an array, the first bot found)"| DEC{"a session line in<br/>crews/rounds.txt?"}
    DEC -->|"no"| CS["CrewState<br/>new at every round's start"]
    DEC -->|"yes, with the reason"| SS["SessionState<br/>from load to unload"]
```

**I added a static field, or I convert a class: what happens, and where does it stop?**

```mermaid
flowchart TD
    A["change the code, git add"] --> C["INSPECT: the CREWS line"]
    C -->|"CWP130: a static field holds a crew's state"| F1{"what is it?"}
    F1 -->|"one per job, lease, objective;<br/>or the world's, a prefab's"| F3["a field there;<br/>or a line in crews.txt"]
    F3 --> C
    F1 -->|"the crew's"| V["inspect.ps1 crews convert Class"]
    C -->|"CWP131: it stands in the other object<br/>than rounds.txt says"| F2["a session line with the reason,<br/>or crews convert Class"]
    F2 --> C
    C -->|"CWP137, CWP138: a first value or a step<br/>works on the wrong round"| F4["Release: the old state. Begin: the new one.<br/>Reset: what is there once"]
    F4 --> C
    C -->|"problems=0"| OK["commit"]
    V -->|"changes not staged"| S1["STOP: git add first"]
    V -->|"nothing to move"| S3["no file changes, and the builds<br/>prove compares with stay the old ones"]
    V --> B["build both sides, undo the change in the compiled code,<br/>compare every method and every first value"]
    B -->|"PROVE differences"| S2["Stop: explain each one, or fix it"]
    B -->|"PROVE the same"| U["inspect.ps1 update, split a file over 400 lines, git add"]
    U --> C
```

| Command (`.\inspect.ps1 crews …`) | What it does |
| --- | --- |
| `fields` | `work/crews/fields.tsv`: every static field of the server build with its class (`Crew`, `Entity`: a crew's state asked only by its key, `Shared`, `Helper`), how sure that is (3 sure, 1 a guess: look at it), what a new round does to it, where it is and why. Also which are set at start-up (a second crew would miss that). |
| `rounds` | What a round's start makes of every crew's field, and what the three steps of the modules do (`Release` on the old state, `Reset` on what is there once, `Begin` on the new state; followed in `ModuleList`'s order, statement by statement). `work/crews/rounds.tsv`: per field `new` (a new object, its first value), `begun` (a `Begin` puts something in), `kept` (it outlives the round, with the reason) or `changed` (it does, and a step changes it), and where. `work/crews/lines.tsv`: per statement what it does, and why it must not stand there. Then the same is asked of the build: every value of every crew's object is spoiled, the mod's own `Modules.NewRound` runs, and every field of a `CrewState` must be what a fresh object has, in another object, and every field of a `SessionState` what it was, in the same one. When next to nothing could be spoiled, that is a failure, not a pass. |
| `convert <Class \| Area/ … \| all>` | Moves the fields of the named classes or areas into `Class.CrewState.cs`, builds both sides and runs the proof. It changes the source where it stands, so the source must be committed or staged first (`git diff` then shows the conversion alone) and everything is only converted when you say `all`. It can be run again at any time, on newer source too: a class that has its objects gets its new fields added, a field whose decision changed moves between the two, one that is no crew's any more (a new line in `crews.txt`) becomes a static field again, slots keep their numbers, whatever else somebody wrote into `Class.CrewState.cs` stays, and with nothing to do no file is written. What it can't move it leaves and names, with the reason: a first value that asks a crew's state (CWP137), and a field that is only guessed to be everyone's (below). |
| `prove` | The proof alone, after a change by hand: against the builds in `work/crews/before`, those of the source before the last conversion that moved something (its first line names the commit, and whether something was staged on top). |
| `cost`, `lookups` | The numbers behind the design: what handing the crew on explicitly would change, and by what every patch finds a crew; by-key lookups in the hot paths. |

- **`crews.txt`** (by hand): `shared|helper|crew|entity <Type | Type.field | Folder/ | file> … | why`. In doubt a field counts as
  a crew's: a crew's state called shared mixes two crews without a word, the other way round only costs memory. A table that is
  asked only by a name or a number may be a cache: the check counts it as a crew's, and `convert` leaves it until a line here
  (`crew` or `shared`) or a `session` line in `rounds.txt` says whose it is.
- **`rounds.txt`** (by hand): `session <Type.field> … | why`, the fields that outlive a round. Every other field of a crew's is
  made anew. "for now:" marks a field that is kept only because forgetting it would change what the crew does.
- **What `check` finds** (`PROBLEM CWPnnn`):
  - **CWP130** a crew's state in a static field (a ratchet, at 0 since every class is converted). One whose first value asks the
    clock counts too, set later or not: static, it is worked out once, not at every round's start;
  - **CWP131** a field that outlives the round without a reason, or stands in the other object than `rounds.txt` says;
  - **CWP132** a mark that every crew shares says a crew's own table is made (the second crew's never would be);
  - **CWP133** a state class without a slot of its own;
  - **CWP134** something that outlives the round holds on to an object made anew each round: it would write where nobody reads. An
    object is followed through locals, parameters and what the mod's own objects keep; a delegate on it (`claims.Contains`) and a
    lambda or local function that caught it in a local hold it too, one that names the field asks each time;
  - **CWP135** a line in one of the two files for a field that is gone or needs none any more;
  - **CWP136** a field in a crew's object that is no crew's (`convert` takes it out again);
  - **CWP137** a first value that asks a crew's state: at a round's start that is still the last round's;
  - **CWP138** a line in a module's step that is needless (it sets what is new anyway), lost (it writes into the old state) or in
    the wrong step (`Reset` touches a crew's state). A method that also runs while playing may set back what it likes.
- **What counts as a constant.** A readonly list, table or object only when nothing changes what stands in it. The value is
  followed through locals, loops, lambdas, parameters and the mod's own fields and methods; what can't be followed counts as
  changed. "Made once, on the first use" is a cache only for what is there for everyone (prefabs, names, reflection): the first
  bot found is a crew's.
- **Only the server build is read** for the table, the ratchet and what a new round does. The client build has 65 static fields
  more, all of the settings window and the language choice (`App/Settings`): one player's own. `convert` and `prove` compare
  the compiled code of both builds, but the first values only of the server's.
- **What the proof rests on.** `restore` turns every property access of the new build back into the static field and moves the
  first values back. `inspect compare` must then find no member gone, new or of another shape. The methods it calls changed are
  judged by `waits`: the same instructions, and each given the same values, which are followed through locals and stack (a value
  stored through a reference waits in a local where it waited on the stack); so another local read, another jump or another
  lambda is a difference. The first values a constructor gives are compared field by field. `start` loads both builds beside the
  game's assemblies, on the .NET the game brings, and compares the first value of every static field, moved or not; a second crew
  may share no list or object with the first, but for empty arrays and the few named with their reason in `Start.cs`. The premise
  is one crew. What a second crew does is not shown by any of this.

## Installing and syncing

| Script | What it does |
| --- | --- |
| `install-to-game.ps1` | Replaces the mod in `LocalMods` with the one in the repository. The old one is kept in `work/backups`. Close the game first. The installed copy gets one text file per language (`texts.py pack`, 2.27.0; without Python they stay split, which works too). `-DevTest` (2.27.0): with the test harness (`devtest/`), for a test server; an install without it takes it out again. Refuses when a file of the harness is in the repository's mod. |
| `sync-from-game.ps1` | The other way round, for changes made only in the game's copy. It refuses if it would overwrite work in the repository: uncommitted changes, an older version in the game, or different source files. `-Force` skips that check. `Texts` and `filelist.xml` are never synced (2.27.0: the installed ones are packed); change those in the repository. A harness installed with `-DevTest` stays out. |
| `make-preview.py` | Draws the workshop previews: `workshop/preview.gif` (an animated diagram) and `CrewWorkPriorities/PreviewImage.png`. Needs Python 3.9+ with Pillow. |
| `make-scenes.py [name ...] [--frame s]` | Draws the picture stories (`docs/images/scenes/*.png`, 1920x1080: five stories and the replay of a real round, from `scenes/replay.tsv` and `replay/boats/played.tsv`) and the moving one (`breach.gif`, 960x540), and writes `docs/images/scenes/scenes.tsv`. Stops at a text that leaves its panel and at a picture over 1 MiB. Needs Python 3.9+ with Pillow and Windows' fonts. |
| `drawing.py` | The palette, the pen, the people, monsters and ship parts that `make-preview.py` and `make-scenes.py` draw with. Not a command. |
| `render-diagrams.ps1 [-Only a,b] [-Mmdc <mmdc>] [-Browser <exe>]` | Renders every `docs/diagrams/*.mmd` to `docs/images/<name>.png` (about 2000 px wide, at most 1 MiB) with the theme `diagrams/theme.json`, and writes `docs/images/diagrams.tsv` (render key, bytes, size, scale). Mermaid CLI 11: `-Mmdc`, else `CWP_MMDC`, else `npx -y @mermaid-js/mermaid-cli@11`; the installed Edge or Chrome (or `-Browser`, `CWP_BROWSER`) goes into a temporary copy of `diagrams/puppeteer.json`. `powershell.exe` (5.1) or later. See [docs/diagrams/README.md](../docs/diagrams/README.md). |
| `make-cards.ps1 [-Only a,b] [-Version x]` | Draws a 1920x1080 Workshop gallery card per rendered diagram (`docs/images/cards/<name>.png`, at most 1 MiB, the preview's style, title and caption from the source's `%% card:` line, the version from `filelist.xml`), prints how many px high the diagram's text is on the card (warns below 12 px: split the diagram) and writes `docs/images/cards/cards.tsv`. Make them again at a version bump. `powershell.exe` (5.1). |
