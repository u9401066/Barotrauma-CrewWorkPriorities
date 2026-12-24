param([switch]$DevTest)
# Installs the repo's mod into the game as a local mod (LocalMods\CrewWorkPriorities). Mirror: files the repo doesn't
# have are removed there (left behind, old source files would be compiled as well). What was there is kept in
# tools\work\backups, outside LocalMods: the game lists every folder in there as a mod. Close the game first: LuaCs
# compiles the C# when the game (or a server) starts.
#   -DevTest  with the test harness (tools\devtest) beside the self-check, for a test server. An install without it takes it out again.
. "$PSScriptRoot\env.ps1"
if (Get-Process -Name Barotrauma, DedicatedServer -ErrorAction SilentlyContinue) { 'close the game first'; exit 1 }
$strays = @($HarnessFiles | Where-Object { Test-Path -LiteralPath (Join-Path $ModSource "CSharp\Shared\Dev\$($_.Name)") })
if ($strays.Count -gt 0) { "the test harness is in the mod: delete CSharp\Shared\Dev\$($strays[0].Name)$(if ($strays.Count -gt 1) { " and $($strays.Count - 1) more" }) (they live in tools\devtest)"; exit 1 }
if (Test-Path $GameMod) {
    $backup = Join-Path $Work "backups\CrewWorkPriorities-$(Get-Date -Format yyyyMMdd-HHmmss)"
    New-Item -ItemType Directory -Force (Split-Path $backup) | Out-Null
    Copy-Item $GameMod $backup -Recurse -ErrorAction Stop
    $before = @(Get-ChildItem $GameMod -Recurse -File).Count
    $saved = @(Get-ChildItem $backup -Recurse -File).Count
    if ($saved -ne $before) { "the backup is incomplete ($saved of $before files), nothing was installed"; exit 1 }
    "backup: $backup ($saved files)"
    $settings = Join-Path $GameMod 'priorities.xml'
    if ((Test-Path $settings) -and (Get-FileHash $settings).Hash -ne (Get-FileHash (Join-Path $ModSource 'priorities.xml')).Hash) {
        "note: the game's priorities.xml was different; yours is in the backup"
    }
}
robocopy $ModSource $GameMod /MIR /NFL /NDL /NJH /NJS /NP /XF devtest.flag devtest_cmd.txt devtest_cmd.tmp catalog.txt medical.txt | Out-Null
if ($LASTEXITCODE -ge 8) { "robocopy failed ($LASTEXITCODE)"; exit 1 }
# 2.27.0: one text file per language in the installed copy (the game prints a console line for each file it reads late).
if (Get-Command python -ErrorAction SilentlyContinue) {
    & python -I (Join-Path $PSScriptRoot 'texts.py') pack $GameMod
    if ($LASTEXITCODE -ne 0) { "installed, but with the repository's split text files (above: why): it works, repair the texts and install again"; exit 1 }
} else { "note: no Python here, so the text files stay split; it works, F3 prints more lines while the game starts" }
if ($DevTest) { Copy-Item $HarnessFiles.FullName (Join-Path $GameMod 'CSharp\Shared\Dev') -ErrorAction Stop }
"installed $ModSource -> $GameMod$(if ($DevTest) { " with the test harness ($($HarnessFiles.Count) files): install again without -DevTest before playing" })"
exit 0
