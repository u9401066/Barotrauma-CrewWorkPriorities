# Installs the repo's mod into the game as a local mod (LocalMods\CrewWorkPriorities). Mirror: files the repo doesn't
# have are removed there (left behind, old source files would be compiled as well). What was there is kept in
# tools\work\backups, outside LocalMods: the game lists every folder in there as a mod. Close the game first: LuaCs
# compiles the C# when the game (or a server) starts.
. "$PSScriptRoot\env.ps1"
if (Get-Process -Name Barotrauma, DedicatedServer -ErrorAction SilentlyContinue) { 'close the game first'; exit 1 }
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
"installed $ModSource -> $GameMod"
exit 0
