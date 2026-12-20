# NOTES-K4: what the integrator applies for K4 (2.22.10 docs, localisation tools, release texts)

Removed at settle with the other `NOTES-*.md` lists. K4 merges last (C0 → K3 → K2 → K1 → K4).

## 1. An edit outside K4's files (unavoidable)

- `CrewWorkPriorities/CSharp/Shared/Foundation/Diagnostics/LogAreas.cs` (K1's): `不出艙` added to the Movement area. The
  stay-inside window (`Navigation/Return/StayInside`) prints `[CWP 不出艙]`, and no area owned it, so DOCGEN's F3 tag
  list could not place it (and `cwp_log movement` did not reach it). One string in one `Put` line, a comment above it.
  On a merge conflict with K1, keep K1's file and re-add `"不出艙"` to Movement's `Put`.

## 2. The machine dump for `inspect.ps1 docs` (K1: `replay machines --diagrams`)

`tools/docgen.py` reads `tools/work/machines.json` (git-ignored) to write `docs/generated/MACHINES.md`. C0's `inspect.ps1
docs` calls `replay machines --diagrams`, which today only runs the checker. Until K1's replay writes the file, DOCGEN
prints `MACHINES.md skipped` and the hook reports DOCGEN as **skipped** (not failed) wherever the JSON is missing or
older than any `.cs` under `Domain/`, or whose spec count differs from `MachineCatalog.All()` (a stale dump is never used). K4 committed `MACHINES.md` made from a dump of C0's
`MachineCatalog.All()` (14 specs). The format (`MACHINES_JSON` at the top of `docgen.py`):

```
{"version": 1, "specs": [{"name", "start",
  "states": [{"id", "zh", "kind" (Ground|Held|Timed|Watched|None), "timeout" (s or null), "onTimeout" (Timed only),
              "dwell" (s), "holder"}],
  "edges": [{"from", "event", "to"}], "preempts": [event], "ignored": n}]}
```

in `MachineCatalog.All()` order. The scratch dumper K4 used (reflection over `MachineSpec<S,E>`: `TryRow`, `Edges`,
`IsPreempting`, `IgnoreCount`; build it with `<Compile Include="Domain/**/*.cs" />` as `replay.csproj` does). K1 may
write it without reflection inside `tools/replay` (`Runner.Machines`, `args[1] == "--diagrams"`, output
`tools/work/machines.json`):

```csharp
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace CrewWorkPriorities
{
    internal static class Dump
    {
        private static int Main(string[] args)
        {
            var specs = new List<object>();
            foreach (var entry in MachineCatalog.All())
            {
                object target = entry.Validate.Target;
                object spec = target.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Select(f => f.GetValue(target)).First(v => v != null && v.GetType().Name.StartsWith("MachineSpec"));
                specs.Add(Describe(spec));
            }
            var json = JsonSerializer.Serialize(new Dictionary<string, object> { ["version"] = 1, ["specs"] = specs },
                new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            File.WriteAllText(args[0], json, new UTF8Encoding(false));
            Console.WriteLine($"MACHINES diagrams specs={specs.Count} -> {args[0]}");
            return 0;
        }

        private static object Describe(object spec)
        {
            Type t = spec.GetType();
            Type s = t.GetGenericArguments()[0], e = t.GetGenericArguments()[1];
            var states = new List<object>();
            foreach (var st in Enum.GetValues(s).Cast<object>().Distinct())
            {
                var argsRow = new object[] { st, null };
                bool has = (bool)t.GetMethod("TryRow").Invoke(spec, argsRow);
                if (!has) { states.Add(new Dictionary<string, object> { ["id"] = st.ToString(), ["zh"] = "", ["kind"] = "None", ["timeout"] = null, ["onTimeout"] = null, ["dwell"] = 0.0, ["holder"] = "" }); continue; }
                object row = argsRow[1];
                Type rt = row.GetType();
                float timeout = (float)rt.GetField("Timeout").GetValue(row);
                string kind = rt.GetField("Kind").GetValue(row).ToString();
                states.Add(new Dictionary<string, object>
                {
                    ["id"] = st.ToString(),
                    ["zh"] = (string)rt.GetField("Zh").GetValue(row),
                    ["kind"] = kind,
                    ["timeout"] = float.IsInfinity(timeout) ? null : (object)Math.Round((double)timeout, 3),
                    ["onTimeout"] = kind == "Timed" ? rt.GetField("OnTimeout").GetValue(row).ToString() : null,
                    ["dwell"] = Math.Round((double)(float)rt.GetField("Dwell").GetValue(row), 3),
                    ["holder"] = (string)rt.GetField("Holder").GetValue(row),
                });
            }
            var edges = new List<object>();
            foreach (var edge in (IEnumerable)t.GetProperty("Edges").GetValue(spec))
            {
                var et = edge.GetType();
                edges.Add(new Dictionary<string, object> { ["from"] = et.GetField("Item1").GetValue(edge).ToString(), ["event"] = et.GetField("Item2").GetValue(edge).ToString(), ["to"] = et.GetField("Item3").GetValue(edge).ToString() });
            }
            var preempts = new List<string>();
            foreach (var ev in Enum.GetValues(e).Cast<object>().Distinct())
            {
                if ((bool)t.GetMethod("IsPreempting").Invoke(spec, new[] { ev })) { preempts.Add(ev.ToString()); }
            }
            return new Dictionary<string, object>
            {
                ["name"] = (string)t.GetField("Name").GetValue(spec),
                ["start"] = t.GetField("Start").GetValue(spec).ToString(),
                ["states"] = states,
                ["edges"] = edges,
                ["preempts"] = preempts,
                ["ignored"] = (int)t.GetProperty("IgnoreCount").GetValue(spec),
            };
        }
    }
}
```

If K1 does not land `--diagrams` in 2.22.10, the integrator runs a dumper like this before `inspect.ps1 docs`, or DOCGEN
stays `skipped` at the release gate (which counts a skipped check as failed).

## 3. Text ids (TEXTS check, `tools/texts-families.txt`)

- `unused` entries that are **contracts waiting for a package**; remove each line when its package lands (TEXTS fails on
  a stale `unused`):
  - `departure.left`, `departure.missing`, `departure.who` (K3, the departure recall);
  - `gun.none` (K2, Gun/Watch, task 8);
  - `water.why.busy`, `water.why.lane`, `water.why.nobody`, `water.why.risk` (K2, task 7).
- `unused` entries that are **dead**: `combat.assist`, `combat.callback`, `combat.callback.player`, `combat.flank` (the
  2.21.3 combat lines whose code left in 2.22.2). Delete them from `Texts/Lines/Combat.*.xml` (three languages) and the
  four lines from `texts-families.txt` in the same commit.
- `literal request.help`: its zh-TW text shows `!拿 鋼 5`-style examples in brackets that are not placeholders.
- `why.*` ids: if K1 builds an id at run time (`"why." + id`), add `family why.* <reason>`; if every id is named
  literally, nothing to do.

## 4. docs/REFERENCES.md

K4 added **R139-R143** and the section "Cited without an id" (R4, R7, R35, R43, R107 with their reasons). If a code
package's NOTES also asks for R139+, number theirs after R143 (or renumber K4's and the cites: R139 in the ARCHITECTURE
pair; R140/R141 in `.githooks/doccheck.py`, `workshop/README.md`, `tools/make-preview.ps1`; R142 in `docs/history/README.md`;
R143 in the COMPATIBILITY pair). DOCGEN fails on an uncited row or a cite without a row, so a renumbering that misses a
site is caught.

## 5. The A-list (ARCHITECTURE pair, V11)

- A-10.1 to A-10.8 are rows marked `doc-only until <package> lands`. When K1/K3 add their `// APPROX A-10.n` sites,
  change the Status cell to `code` and drop the "doc-only until …" words (both languages). DOCGEN does not fail on a
  doc-only row with a site; it fails on a `code` row without one.
- `Hauling/Haul/Haul.Salvage.cs` (K2's) has `APPROX A-8.x` (a placeholder never numbered). The A-list has it as
  **A-8.15**; ask K2 (or do it at the merge) to change the comment to `A-8.15`. DOCGEN skips `A-n.x` placeholders.
- ARCHITECTURE's CWP120 table names the writers as at C0 (doors → `DoorGate`; reactor → `ReactorOwner`,
  `ReactorFuel.Job`, `DamageControl.Reactor`; batteries and relays none). If K1 extends CWP120 (the helm), add the row.

## 6. Self-check groups and round lines named in the docs

TESTING's "The self-check groups as they are (2.22.10)" lists 不變式, 出港, 計時器, 文字 (new) and 設定 (extended) from
SPEC §10.3. If a package or the integration lands them under other names or letters, correct that table (both
languages). `tools/digest.py` reads the 2.22.10 round lines and RESULT fields as SPEC §10.2 gives them (`出港：召回 n 次、
回船 a 人、沒回 m 人（倒下 x、受傷 h、命令 y、走不到 z、在救人 s、不明 u）、離港時在外面 l 人`, `計時器：錯開 k 個、同一幀最多 p 個`,
`重算 平均 a 毫秒、最慢 b 毫秒`); a different wording needs the matching regex in `ROUND_NUMBERS` and a line in
`tools/samples/digest-format.txt` (DIGEST fails otherwise).

## 7. CHANGELOG at settle

- `docs/history/ROLLUP-draft.md` and `.zh-TW.md`: the roll-up ("The 2.22 line in one page") and a `[2.22.10]` draft. Move
  both parts into the CHANGELOG pair between the header and `[2.22.9]`, check every number against the merge, then
  delete the two draft files. The `[2.22.10]` Correction says F-28 was already corrected in 2.22.9 (both 2.22.7 and
  2.22.8 were covered there), so 2.22.10 corrects nothing else.
- The split is done: `CHANGELOG.md` keeps the header, the pointer to `docs/history/` and `[2.22.9]`; HISTORY passes
  (`moved_sections=100`). Do not edit anything under `docs/history/CHANGELOG-*`.
- `workshop/changenote.txt` is 2.22.10 only; adjust it to the merge too (it says "Not yet run in a game").

## 8. Constitution, AGENTS.md, bylaws (integrator's files)

- The four new hook checks: DOCGEN, TEXTS, HISTORY, STEAM (selection in `tools/README.md` and `.githooks/precommit.py`
  `select()`). `.github/bylaws/verification*.md` should list them with the others; AGENTS.md's "generated files" rule
  gains `docs/generated/**` (written by `tools\inspect.ps1 docs`, never by hand).
- `docs/generated/*.md` are not registered in `.githooks/visual-docs.tsv` (generated pages carry no question diagrams;
  MACHINES.md has one state diagram per machine). Nothing to add there.
- D10, as written in both ARCHITECTURE files: "Held states (player order, downed, docked, enemy vessel nearby) and one
  Ground state per machine are exempt from the state-timeout rule." In code today no Held state is held by an enemy
  vessel (the enemy-vessel incident's states are Watched); the docs say so.

## 9. What K4 did not do (by design)

- No `gh repo edit`: the main session runs it from `workshop/github-about.txt`.
- No screenshots: `workshop/README.md` lists nine shots for the owner (Art. 24).
- `filelist.xml` `modversion` stays 2.22.9 (the integrator's); the preview was drawn with `-Version 2.22.10`.
