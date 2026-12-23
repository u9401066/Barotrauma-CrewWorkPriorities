param([string]$Command = 'check', [switch]$NoBuild, [switch]$ServerOnly, [switch]$Check, [Parameter(ValueFromRemainingArguments = $true)][string[]]$Rest = @())
# Checks of the source and the builds that need a compiler (the tool in tools\inspect, built when its source changed).
#   .\inspect.ps1 check     the structure (structure.txt), the module index (docs\MODULES.md) and patchlist.txt against the
#                           source; the pre-commit hook's INSPECT check and part of check-all.ps1. Builds first (-NoBuild: use the last builds). 2.22.3: the client
#                           build's structure too (without the index). 2.22.7: -ServerOnly builds and checks the
#                           DedicatedServer build alone (the pre-commit hook, when no changed file is client code).
#   .\inspect.ps1 update    writes docs\MODULES.md and patchlist.txt anew from the source; look at the diff
#   .\inspect.ps1 registry [order]                       what the mod registers, read from the source (see inspect\Registry.cs)
#   .\inspect.ps1 compare old.dll new.dll [renames.txt]  do two builds do the same? (see inspect\Compare.cs). Before a
#                           refactoring, keep the builds: copy tools\work\cwp_*.dll to another folder.
#   .\inspect.ps1 replay <record_*.jsonl> [-Weights <weights.xml>]   2.22.2: replays recorded board solves with the mod's
#                           own Domain code (tools\replay; <BoardFixes record>), for calibrating the weights only.
#   .\inspect.ps1 deadcode [out.md]   2.22.10 (C0): members with no reference in the server or the client build (a report,
#                           never a failure; inspect\DeadCode.cs). Builds both first (-NoBuild: use the last builds).
#   .\inspect.ps1 docs [-Check]   2.22.10 (C0): the generated docs: the settings key list (work\settings.tsv), the machine
#                           diagrams (replay machines --diagrams, K1) and python tools\docgen.py (K4; -Check compares, writes nothing).
#   .\inspect.ps1 texts     2.23.1 (L1): work\texts.tsv, every Traditional Chinese literal that reaches a player (inspect\Texts.cs), for
#                           python tools\texts.py (translations of the crew's lines). Builds first (-NoBuild: use the last builds;
#                           -ServerOnly: without the client's build).
. "$PSScriptRoot\env.ps1"
# 2.22.4 (C0, §3.1): .\inspect.ps1 machines — the static machine checker (tools\replay's machines mode over MachineCatalog.All):
#   "MACHINES specs=N states=S edges=E ignored=I problems=P", exit 1 on a problem; the pre-commit hook runs it (MACHINES) when Domain\ or tools\replay changes, and check-all runs it.
# 2.25.2: .\inspect.ps1 fight [facts.tsv] - the guns/leaks balance (Domain/Ship/FightRepair) on tools\samples\fight.tsv, exit 1 on a bad row.
if ($Command -eq 'fight') { $file = if ($Rest.Count -gt 0) { $Rest[0] } else { Join-Path $PSScriptRoot 'samples\fight.tsv' }; $Command = 'replay'; $Rest = @('fight', $file) }
if ($Command -eq 'machines') { $Command = 'replay'; $Rest = @('machines') }
# 2.26: .\inspect.ps1 sim run|compare|sweep|calibrate|params ... - the crew simulator (tools\replay\Sim): an evening of a boat and its crew
#   with the mod's own Domain rules, for trying parameters over many seeds. A tool, never a check. .\inspect.ps1 sim shows its words.
if ($Command -eq 'sim') { $Command = 'replay'; $Rest = @('sim') + $Rest }
# 2.22.10 (C0, SPEC-2.22.10 §3.13, §4.4): docs runs the three generators in order; each says its own last line.
if ($Command -eq 'docs') {
    $failed = 0
    $tsv = Join-Path $Work 'settings.tsv'
    $settingsOut = @(& "$PSCommandPath" settings (Join-Path $ModSource 'CSharp\Shared') $tsv)
    if ($LASTEXITCODE -ne 0) { $settingsOut; 'DOCS settings list failed'; $failed = 1 } else { $settingsOut | Select-Object -Last 1 }
    # 2.22.10 (K1): the machine documents (states, edges, Mermaid) as JSON in work\machines.json, which docgen.py reads.
    $machinesOut = @(& "$PSCommandPath" replay machines --diagrams (Join-Path $Work 'machines.json'))
    if ($LASTEXITCODE -ne 0) { $machinesOut; 'DOCS machines failed'; $failed = 1 } else { $machinesOut | Select-Object -Last 1 }
    $docgen = Join-Path $PSScriptRoot 'docgen.py'
    if (Test-Path $docgen) {
        [string[]]$mode = if ($Check) { @('--check') } else { @() }
        & python -I $docgen $Repo $tsv @mode
        if ($LASTEXITCODE -ne 0) { $failed = 1 }
    }
    else { 'DOCGEN tools\docgen.py not there yet' }
    exit $failed
}
# 2.25.0 (W1): .\inspect.ps1 weapons [out.tsv] — every weapon of vanilla and of every installed mod with its tier and the reason,
# made by the mod's own reader and rule (tools\weapons); a report for the eye, never a check.
if ($Command -eq 'weapons') {
    $weaponsOut = Join-Path $Work 'weapons'
    $log = & dotnet build (Join-Path $PSScriptRoot 'weapons') -c Release -v q -nologo -o $weaponsOut 2>&1
    if ($LASTEXITCODE -ne 0) { $log; 'WEAPONS build failed'; exit 1 }
    [string[]]$to = if ($Rest.Count -gt 0) { $Rest } else { @(Join-Path $Work 'weapons.tsv') }
    & dotnet (Join-Path $weaponsOut 'cwp-weapons.dll') $Game (Split-Path $LuaCsInstalled) $ModSource @to
    exit $LASTEXITCODE
}
if ($Command -eq 'replay') {
    $replayOut = Join-Path $Work 'replay'
    $log = & dotnet build (Join-Path $PSScriptRoot 'replay') -c Release -v q -nologo -o $replayOut 2>&1
    if ($LASTEXITCODE -ne 0) { $log; 'REPLAY build failed'; exit 1 }
    & dotnet (Join-Path $replayOut 'cwp-replay.dll') @Rest
    exit $LASTEXITCODE
}
$project = Join-Path $PSScriptRoot 'inspect'
$out = Join-Path $Work 'inspect'
$exe = Join-Path $out 'cwp-inspect.dll'
# 2.22.4 (C0): the tool's sources in subfolders too (Analyzers\), never its obj\ or bin\.
$newest = (Get-ChildItem $project -File -Recurse -Include *.cs, *.csproj, *.props | Where-Object { $_.FullName -notmatch '\\(obj|bin)\\' } |
    Sort-Object LastWriteTime | Select-Object -Last 1).LastWriteTime
if (-not (Test-Path $exe) -or (Get-Item $exe).LastWriteTime -lt $newest) {
    $log = & dotnet build $project -c Release -v q -nologo -o $out "-p:RoslynDir=$(Split-Path $Csc)" "-p:GameDir=$Game" 2>&1
    if ($LASTEXITCODE -ne 0) { $log; 'INSPECT build failed'; exit 1 }
}
$source = Join-Path $ModSource 'CSharp\Shared'
# 2.22.10 (C0): deadcode compiles the server's and the client's builds (the rsp files build.ps1 writes).
if ($Command -eq 'deadcode') {
    if (-not $NoBuild) {
        foreach ($target in @('DedicatedServer', 'Barotrauma')) {
            $build = @(& "$PSScriptRoot\build.ps1" -Target $target)
            if ($build[-1] -notmatch 'errors=0') { $build; exit 1 }
        }
    }
    & dotnet $exe deadcode (Join-Path $Work 'csc_luacs_DedicatedServer.rsp') (Join-Path $Work 'csc_luacs_Barotrauma.rsp') @Rest
    exit $LASTEXITCODE
}
if ($Command -eq 'texts') {
    $targets = if ($ServerOnly) { @('DedicatedServer') } else { @('DedicatedServer', 'Barotrauma') }
    if (-not $NoBuild) {
        foreach ($target in $targets) {
            $build = @(& "$PSScriptRoot\build.ps1" -Target $target)
            if ($build[-1] -notmatch 'errors=0') { $build; exit 1 }
        }
    }
    $clientRsp = if ($ServerOnly) { '-' } else { Join-Path $Work 'csc_luacs_Barotrauma.rsp' }
    & dotnet $exe texts (Join-Path $Work 'csc_luacs_DedicatedServer.rsp') $clientRsp (Join-Path $Work 'texts.tsv')
    exit $LASTEXITCODE
}
if ($Command -in 'check', 'update') {
    if (-not $NoBuild) {
        # 2.22.3: the client build too (its structure is checked below; client-only code is under #if CLIENT).
        $targets = if ($ServerOnly) { @('DedicatedServer') } else { @('DedicatedServer', 'Barotrauma') }
        foreach ($target in $targets) {
            $build = @(& "$PSScriptRoot\build.ps1" -Target $target)
            if ($build[-1] -notmatch 'errors=0') { $build; exit 1 }
        }
    }
    [string[]]$update = if ($Command -eq 'update') { 'update' } else { @() }
    & dotnet $exe patches $source (Join-Path $PSScriptRoot 'patchlist.txt') @update
    $failed = $LASTEXITCODE
    & dotnet $exe structure (Join-Path $Work 'csc_luacs_DedicatedServer.rsp') (Join-Path $PSScriptRoot 'structure.txt') (Join-Path $Repo 'docs\MODULES.md') @update
    if ($LASTEXITCODE -ne 0) { $failed = 1 }
    # 2.22.3 (C0): the client's build has the same structure rules (layers, names, summaries); no index for it ("-").
    if (-not $ServerOnly) {
        & dotnet $exe structure (Join-Path $Work 'csc_luacs_Barotrauma.rsp') (Join-Path $PSScriptRoot 'structure.txt') '-'
        if ($LASTEXITCODE -ne 0) { $failed = 1 }
    }
    exit [int]($failed -ne 0)
}
if ($Command -eq 'registry' -and ($Rest.Count -eq 0 -or -not (Test-Path $Rest[0]))) { $Rest = @($source) + $Rest }
& dotnet $exe $Command @Rest
exit $LASTEXITCODE
