# Copies the mod as the game loads it (LocalMods\CrewWorkPriorities, where it is developed and tested) into the repo,
# leaving out the dev harness switches and generated files. Mirror: files deleted in the game copy go here too.
. "$PSScriptRoot\env.ps1"
if (-not (Test-Path $GameMod)) { "no mod at $GameMod"; exit 1 }
robocopy $GameMod $ModSource /MIR /NFL /NDL /NJH /NJS /NP /XF devtest.flag devtest_cmd.txt devtest_cmd.tmp catalog.txt *.bak | Out-Null
if ($LASTEXITCODE -ge 8) { "robocopy failed ($LASTEXITCODE)"; exit 1 }
"synced $GameMod -> $ModSource ($(@(Get-ChildItem $ModSource -Recurse -File).Count) files)"
