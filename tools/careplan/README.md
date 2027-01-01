# Review a CWP care plan

[繁體中文](README.zh-TW.md)

This offline tool covers one Barotrauma game operation, Neurotrauma CS chest drainage for a bot with pneumothorax.
It uses Python 3.8 or later and only the standard library. From the repository root, run

```powershell
python -I -B tools/careplan/generate.py --check
```

This validates the reviewed recipe, checks the existing CWP XML and renders both outputs in memory.
`installed=unchecked` means no local NT package was inspected. To check a Windows installation as well,
point `--nt-root` at the package directory containing `filelist.xml`.

```powershell
$nt = Join-Path $env:LOCALAPPDATA 'Daedalic Entertainment GmbH/Barotrauma/WorkshopMods/Installed/3744761298'
python -I -B tools/careplan/generate.py --check --nt-root $nt
```

The installation check compares package ID, version and selected XML and Windows server assembly hashes
against the reviewed NT CS 2.1.2 package. The public source snapshot cited in the plan identifies itself as
2.1.1. Verify changed files and their effects in play before updating any reviewed facts.

**Which inputs are read, and where do the review copies go?**

```mermaid
flowchart LR
    P["Proposed JSON"] --> V["validate.py"]
    R["neurotrauma/drain.json<br/>reviewed.json"] --> V
    N["Optional NT package<br/>read only"] --> I["neurotrauma/package.py"]
    I -->|package checks| G["generate.py"]
    V -->|validated plan| G
    X["Current CWP medical.xml<br/>read only"] --> G
    G -->|--out| D["New review directory<br/>medical.xml and plan.md"]
    D --> H["Human review<br/>No automatic installation"]
```

## Propose a change

1. Copy [neurotrauma/drain.json](neurotrauma/drain.json) to a new file under `tools/work`, for example `tools/work/drain-review.json`.
2. Set the top-level integer `rank` to 3, 4 or 5. The default is 4. Among urgent operations CWP considers smaller
   numbers first. Step and abort notes are single-line review text. They have no effect on gameplay.
3. Generate a candidate in a new directory.

```powershell
python -I -B tools/careplan/generate.py --plan tools/work/drain-review.json --nt-root $nt --out tools/work/careplan/drain-01
```

Omit `--plan` to use the reviewed recipe. Omit `--nt-root` for an offline review without the game.
A failed validation creates no output. Existing directories are refused. Inside the repository, use a new
subdirectory of `tools/work`. The command never installs a mod.

**When does generation stop without writing files?**

```mermaid
flowchart TD
    A{"Requested package check passed or omitted?"} -->|Yes| B{"Reference, proposal and CWP rules agree?"}
    A -->|No| F["Reject without output"]
    B -->|No| F
    B -->|Yes| C{"Generated XML matches the intended changes?"}
    C -->|No| F
    C -->|Yes| M{"Mode"}
    M -->|--check| S["Report and stop in memory"]
    M -->|--out| O{"New directory outside game and mod packages?"}
    O -->|No| F
    O -->|Yes| W["Write review copies and stop"]
```

## What to review

- Compare `medical.xml` with [the current NT pack](../../CrewWorkPriorities/Integrations/Neurotrauma/medical.xml).
  The generator builds only the pneumothorax treatment and the `drain` operation with its `Do` step.
  Shared opening, closure, pain control and support rules must agree. The tamponade operation remains separate.
  With the supplied recipe and current XML, expect identical bytes. Changing only rank changes one digit.
- Read `plan.md` for the order, optional support, conditions, intermediate results, closure on interruption and sources.
  Its step conditions describe existing game logic. CWP reads XML and does not execute the JSON or Markdown.
- Run the focused regression checks with `python -B -m unittest discover -s tools/careplan`.
  This checks input handling and generation. Actual crew behaviour still needs an isolated round.

## How the review index works

[reviewed.json](reviewed.json) has one entry per reviewed combination of `schema`, `mod` and `operation`.
[validate.py](validate.py) expects exactly one match for the **reference**. It checks the structure, source
references, dependency order and paths through preparation, treatment, closure and observation. It then
checks the reference digest and compares the proposal field by field against that reference. A missing
or ambiguous entry stops generation. Both ranks must be integers in the entry's `ranks` list.

For the digest, `_contract` removes exactly `rank`, `abort.note` and each `steps[].note`. All source
locators, citations, conditions and results remain. The validator sorts object keys and keeps every
array in its original order. JSON indentation and key order do not matter. Reordering a list changes
the digest. The following read-only command prints the reference digest from the repository root.

```powershell
@'
import hashlib, json, sys
sys.path.insert(0, "tools/careplan")
import generate, validate
doc = validate._contract(generate._read(generate.REFERENCE))
text = json.dumps(doc, sort_keys=True, separators=(",", ":"), ensure_ascii=True)
print(hashlib.sha256(text.encode("ascii")).hexdigest())
'@ | python -I -B -
```

## Review a revised procedure

1. Identify the affected package version and compare the cited files, game behaviour and CWP rules.
   Update the reference steps, conditions and source locations together. Check the optional paths,
   interruptions and handoffs in an isolated round.
2. Review the diff and the allowed ranks. Once the evidence agrees, update the matching index entry's
   `sha256` with the digest above. Change `ranks` only when the allowed priorities change. Review the
   separate package hashes in [neurotrauma/package.py](neurotrauma/package.py) if the package changed.
3. Repeat the focused checks above. Confirm that changing a prerequisite or source in a proposal fails,
   then inspect the generated XML diff and the step report.

The index detects changes relative to the reviewed data. It cannot establish whether the cited facts
are correct or who approved them. Keep the evidence review separate from computing the digest.
The CLI still uses `neurotrauma/drain.json` as its sole reference. Adding another operation also needs reference
selection, matching XML and report generation, validation rules and regression cases. A new index row
alone does not enable a second operation.

## Review one isolated run

Run `python -I -B tools/careplan/replay.py <log-path>` with one CWP log containing a single `operate pneumothorax kit` test in the current Traditional Chinese or mixed Chinese and English format. The checker requires 150 consecutive samples. It reports onset and readiness for each opening step, checks for visible drainage and closure, and flags recurrence, missing samples, other limbs or repeated rounds. The samples cannot establish subsecond order, needle effect or full recovery. See the [design](../../docs/design/2.28-CARE.md).
