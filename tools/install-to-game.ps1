# Installs the repo's mod into the game as a local mod (LocalMods\CrewWorkPriorities), for testing a checkout. Keeps a
# backup of what was there. Close the game first: LuaCs compiles the C# when the game (or a server) starts.
. "$PSScriptRoot\env.ps1"
if (Get-Process -Name Barotrauma, DedicatedServer -ErrorAction SilentlyContinue) { "close the game first"; exit 1 }
if (Test-Path $GameMod) {
    $backup = "$GameMod.backup-$(Get-Date -Format yyyyMMdd-HHmmss)"
    Copy-Item $GameMod $backup -Recurse
    "backup: $backup"
}
robocopy $ModSource $GameMod /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { "robocopy failed ($LASTEXITCODE)"; exit 1 }
"installed $ModSource -> $GameMod"
