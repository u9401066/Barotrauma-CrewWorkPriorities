[CmdletBinding(PositionalBinding = $false)]
param([Parameter(Position = 0)][string]$Command = 'check', [switch]$NoBuild, [switch]$ServerOnly, [switch]$Check, [string]$Since = 'HEAD', [Parameter(ValueFromRemainingArguments = $true)][string[]]$Rest = @())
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
#   .\inspect.ps1 crews <command>   2.26.0 (E1): one engine, several crews (tools\crews; tools\README.md, "The crews tool"). The check
#                           above has its CREWS line: static fields that hold a crew's state may only become fewer (-Since <revision>
#                           names the new ones against that revision; the hook gives it). Commands:
#       fields              work\crews\fields.tsv: every static field, whose it is and why
#       rounds              work\crews\rounds.tsv, lines.tsv: what a round's start makes of every crew's field, and what each step does; then the
#                           same asked of the build (every value spoiled, a new round started, every field compared with a fresh one)
#       convert Class | Area/ ... | all   moves a crew's fields into its CrewState and SessionState, builds both sides and proves
#                           that nothing else changed. In place: the source must be committed or staged first, and "all" must be said.
#       prove               the proof again (after a change by hand), against the builds of before the last convert that moved something
#       cost | lookups      the numbers behind the design: what explicit crews would change and what every patch finds a crew by;
#                           by-key lookups in the hot paths
. "$PSScriptRoot\env.ps1"
# 2.22.4 (C0, §3.1): .\inspect.ps1 machines — the static machine checker (tools\replay's machines mode over MachineCatalog.All):
#   "MACHINES specs=N states=S edges=E ignored=I problems=P", exit 1 on a problem; the pre-commit hook runs it (MACHINES) when Domain\ or tools\replay changes, and check-all runs it.
# 2.25.2: .\inspect.ps1 fight [facts.tsv] - the guns/leaks balance (Domain/Ship/FightRepair) on tools\samples\fight.tsv, exit 1 on a bad row.
if ($Command -eq 'fight') { $file = if ($Rest.Count -gt 0) { $Rest[0] } else { Join-Path $PSScriptRoot 'samples\fight.tsv' }; $Command = 'replay'; $Rest = @('fight', $file) }
if ($Command -eq 'machines') { $Command = 'replay'; $Rest = @('machines') }
# 2.26.0: .\inspect.ps1 dressings - which old bandages and casts come off (Domain/Medical/DressingRules) on tools\samples\dressings.tsv, exit 1 on a difference.
if ($Command -eq 'dressings') { $Command = 'replay'; $Rest = @('dressings', (Join-Path $ModSource 'Integrations\Neurotrauma\medical.xml'), (Join-Path $PSScriptRoot 'samples\dressings.tsv')) }
# 2.27.0: .\inspect.ps1 mods [config_player.xml] - which mods CWP's table finds, their medicine packs and known problems: the made-up lists of
#   tools\samples\mods.tsv (exit 1 on a difference), or the mods that game has enabled (read only).
if ($Command -eq 'mods') { $list = if ($Rest.Count -gt 0) { $Rest[0] } else { Join-Path $PSScriptRoot 'samples\mods.tsv' }; $Command = 'replay'; $Rest = @('mods', $ModSource, $list) }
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
# 2.26.0 (E1): the crews tool, built like the inspect tool when its source changed.
$crewsProject = Join-Path $PSScriptRoot 'crews'
$crewsOut = Join-Path $Work 'crews'
$crewsExe = Join-Path $crewsOut 'cwp-crews.dll'
function Update-CrewsTool {
    $changed = (Get-ChildItem $crewsProject -File | Where-Object { $_.Extension -in '.cs', '.csproj', '.props' } | Sort-Object LastWriteTime | Select-Object -Last 1).LastWriteTime
    if ((Test-Path $crewsExe) -and (Get-Item $crewsExe).LastWriteTime -ge $changed) { return }
    $log = & dotnet build $crewsProject -c Release -v q -nologo -o $crewsOut "-p:RoslynDir=$(Split-Path $Csc)" "-p:GameDir=$Game" 2>&1
    if ($LASTEXITCODE -ne 0) { $log | Out-Host; 'CREWS build failed' | Out-Host; exit 1 }
}
function Invoke-Build([string[]]$Targets) {
    foreach ($target in $Targets) {
        $build = @(& "$PSScriptRoot\build.ps1" -Target $target)
        if ($build[-1] -notmatch 'errors=0') { $build | Out-Host; exit 1 }
        $build[-1] | Out-Host
    }
}
# The two builds convert kept against the last ones: undone in the compiled code (restore), compared member by member (compare) and
# method by method (waits: the same code given the same values), and every first value (start; on the .NET the game brings).
function Test-CrewsConversion {
    $pub = Join-Path $Work 'pub'
    $before = Join-Path $crewsOut 'before'
    $from = Join-Path $before 'from.txt'
    if (-not (Test-Path $from)) { 'STOP there are no builds to compare with: crews convert keeps them when it moves something'; $script:proved = 2; return }
    "-- against the source before the last conversion that moved something: $(Get-Content $from -Raw)".TrimEnd()
    $failed = 0
    foreach ($target in 'DedicatedServer', 'Barotrauma') {
        $name = "cwp_luacs_$target.dll"
        # Never the files of the last time: a restore that breaks off writes none, and those would be compared instead.
        $files = foreach ($which in 'before', 'after') { Join-Path $crewsOut "$which.$target.dll" }
        Remove-Item $files -Force -ErrorAction SilentlyContinue
        & dotnet $crewsExe restore (Join-Path $before $name) $files[0] $pub | Out-Null
        if ($LASTEXITCODE -ne 0) { "PROVE the kept $target build can't be read"; $failed = 1 }
        & dotnet $crewsExe restore (Join-Path $Work $name) $files[1] $pub | Select-Object -Last 5
        if ($LASTEXITCODE -ne 0) { $failed = 1 }
        if (@($files | Where-Object { Test-Path $_ }).Count -lt 2) { "PROVE broken off: the conversion couldn't be undone in the $target build, so nothing was compared (the error is above)"; $script:proved = 1; return }
        "-- $target, the conversion undone, against the build before:"
        # The methods it calls changed are judged by waits, and first values in another order by start. A member that is gone, new or
        # of another shape is a difference, whoever asks.
        $compared = @(& dotnet $exe compare (Join-Path $crewsOut "before.$target.dll") (Join-Path $crewsOut "after.$target.dll"))
        $compared | Where-Object { $_ -notmatch '^order ' }
        $sum = @($compared | Where-Object { $_ -match '^COMPARE ' })[-1]
        if ($sum -notmatch 'differences=0$|differences=\d+ \(changed \d+\)$') { $failed = 1 }
        & dotnet $crewsExe waits (Join-Path $crewsOut "before.$target.dll") (Join-Path $crewsOut "after.$target.dll")
        if ($LASTEXITCODE -ne 0) { $failed = 1 }
    }
    & dotnet --roll-forward LatestMajor $crewsExe start (Join-Path $before 'cwp_luacs_DedicatedServer.dll') (Join-Path $Work 'cwp_luacs_DedicatedServer.dll') $pub (Join-Path $LuaCsWorkshop 'Windows\Server') $Game
    if ($LASTEXITCODE -ne 0) { $failed = 1 }
    if ($failed) { 'PROVE differences: explain each one (tools\README.md, "The crews tool")' } else { 'PROVE the same' }
    $script:proved = $failed
}
if ($Command -eq 'crews') {
    Update-CrewsTool
    $what = if ($Rest.Count -gt 0) { $Rest[0] } else { '' }
    [string[]]$more = @($Rest | Select-Object -Skip 1)
    $rsp = Join-Path $Work 'csc_luacs_DedicatedServer.rsp'
    if ($what -in 'fields', 'rounds', 'cost', 'lookups' -and -not $NoBuild) { Invoke-Build 'DedicatedServer' }
    switch ($what) {
        'fields' { & dotnet $crewsExe fields $rsp $crewsProject (Join-Path $crewsOut 'fields.tsv'); exit $LASTEXITCODE }
        'cost' { & dotnet $crewsExe cost $rsp $crewsProject (Join-Path $crewsOut 'patches.tsv'); exit $LASTEXITCODE }
        'lookups' { & dotnet $crewsExe lookups $rsp (Join-Path $PSScriptRoot 'hotpaths.txt'); exit $LASTEXITCODE }
        'rounds' {
            & dotnet $crewsExe rounds $rsp $crewsProject $crewsOut
            if ($LASTEXITCODE -ne 0) { exit 1 }
            & dotnet --roll-forward LatestMajor $crewsExe dirty (Join-Path $Work 'cwp_luacs_DedicatedServer.dll') (Join-Path $crewsOut 'rounds.tsv') (Join-Path $Work 'pub') (Join-Path $LuaCsWorkshop 'Windows\Server') $Game
            exit $LASTEXITCODE
        }
        'convert' {
            # It changes the source where it stands: never everything because a name was forgotten.
            if ($more.Count -eq 0) { 'STOP name the classes or areas to convert (crews convert SealGuard Combat/), or say all'; exit 2 }
            if ($more -contains 'all') { $more = @() }
            # Committed or staged: what git diff then shows is the conversion and nothing else. Staged is enough, because the hook refuses
            # to commit the new static field this is asked to move (CWP130).
            $open = @(& git -C $Repo status --porcelain -- 'CrewWorkPriorities/CSharp' 2>$null | Where-Object { $_[1] -ne ' ' })
            if ($open.Count -gt 0) { "STOP $($open.Count) changed file(s) under CrewWorkPriorities/CSharp: git add them first, so that git diff shows the conversion alone"; exit 1 }
            Invoke-Build 'DedicatedServer', 'Barotrauma'
            $kept = Join-Path $crewsOut 'before.new'
            Remove-Item -Recurse -Force $kept -ErrorAction SilentlyContinue
            New-Item -ItemType Directory -Force $kept | Out-Null
            Copy-Item (Join-Path $Work 'cwp_luacs_DedicatedServer.dll'), (Join-Path $Work 'cwp_luacs_Barotrauma.dll') $kept
            $staged = if (@(& git -C $Repo diff --cached --name-only -- 'CrewWorkPriorities/CSharp').Count -gt 0) { ' + what is staged' } else { '' }
            Set-Content (Join-Path $kept 'from.txt') "$(& git -C $Repo log -1 '--format=%h %s')$staged"
            $converted = @(& dotnet $crewsExe convert $rsp $crewsProject $source @more)
            $did = $LASTEXITCODE
            $converted
            if ($did -ne 0) { exit 1 }
            # Nothing moved: the builds kept earlier stay. Taken now, they would hold whatever was changed since, and prove would call it the same.
            if ($converted[-1] -match 'moved=0 changed place=0 moved back=0') {
                Remove-Item -Recurse -Force $kept
                if ($converted[-1] -notmatch ' left=0 ') { 'nothing moved, no file changed: the lines "left" say why, and what to do'; exit 1 }
                'nothing to convert: no file changed'
                exit 0
            }
            $before = Join-Path $crewsOut 'before'
            Remove-Item -Recurse -Force $before -ErrorAction SilentlyContinue
            Move-Item $kept $before
            Invoke-Build 'DedicatedServer', 'Barotrauma'
            Test-CrewsConversion
            exit $script:proved
        }
        'prove' {
            if (-not $NoBuild) { Invoke-Build 'DedicatedServer', 'Barotrauma' }
            Test-CrewsConversion
            exit $script:proved
        }
        default { 'crews fields | rounds | convert Class | Area/ ... | all | prove | cost | lookups'; exit 2 }
    }
}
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
    # 2.26.0 (E1): whose every static field is, that a crew's become fewer, and what a new round makes of them (tools\crews).
    if ($Command -eq 'check') {
        Update-CrewsTool
        & dotnet $crewsExe check (Join-Path $Work 'csc_luacs_DedicatedServer.rsp') $crewsProject (Join-Path $PSScriptRoot 'ratchet.txt') $Repo $Since
        if ($LASTEXITCODE -ne 0) { $failed = 1 }
    }
    exit [int]($failed -ne 0)
}
if ($Command -eq 'registry' -and ($Rest.Count -eq 0 -or -not (Test-Path $Rest[0]))) { $Rest = @($source) + $Rest }
& dotnet $exe $Command @Rest
exit $LASTEXITCODE
