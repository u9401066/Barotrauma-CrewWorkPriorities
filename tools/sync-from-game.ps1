param([switch]$Force)
# Copies the mod as the game has it (LocalMods\CrewWorkPriorities) into the repo, leaving out the dev harness switches
# (and a harness installed with -DevTest) and generated files. For changes made in the game's copy only (e.g. priorities.xml tuned while playing, or the
# workshop id the game writes after the first upload). Mirror: what isn't in the game's copy is deleted here too.
# Not synced (2.27.0): Texts and filelist.xml, because the install packs the game's texts into one file per language. Change those here.
# So it refuses (unless -Force) when it would throw work away: uncommitted changes in the repo's mod, or a game copy
# that is older than the repo, or that has other source files.
. "$PSScriptRoot\env.ps1"
if (-not (Test-Path $GameMod)) { "no mod at $GameMod"; exit 1 }
function Get-ModVersion($folder) { [version]([xml](Get-Content (Join-Path $folder 'filelist.xml') -Raw -Encoding UTF8)).contentpackage.modversion }
function Get-Sources($folder) { $root = Join-Path $folder 'CSharp\Shared'; @(Get-ChildItem $root -Recurse -Filter *.cs | Where-Object { $_.Name -notin $HarnessFiles.Name } | ForEach-Object { $_.FullName.Substring($root.Length) } | Sort-Object) }
if (-not $Force) {
    $reasons = @()
    $changed = @(& git -C $Repo status --porcelain -- $ModSource)
    if ($changed.Count -gt 0) { $reasons += "the repo's mod has $($changed.Count) uncommitted changes" }
    $here = Get-ModVersion $ModSource; $game = Get-ModVersion $GameMod
    if ($game -lt $here) { $reasons += "the game has $game, the repo is already at $here" }
    $difference = @(Compare-Object (Get-Sources $ModSource) (Get-Sources $GameMod))
    if ($difference.Count -gt 0) {
        $reasons += "$($difference.Count) source files are only in one of them: " +
            (($difference | Select-Object -First 5 | ForEach-Object { "$($_.InputObject) (only in the $(if ($_.SideIndicator -eq '<=') { 'repo' } else { 'game' }))" }) -join ', ')
    }
    if ($reasons.Count -gt 0) { 'NOT synced, the repo would lose work:'; $reasons | ForEach-Object { "  - $_" }; 'Copy what you need by hand, or use -Force.'; exit 1 }
}
robocopy $GameMod $ModSource /MIR /NFL /NDL /NJH /NJS /NP /XF devtest.flag devtest_cmd.txt devtest_cmd.tmp catalog.txt medical.txt *.bak @($HarnessFiles.Name) (Join-Path $GameMod 'filelist.xml') (Join-Path $ModSource 'filelist.xml') /XD (Join-Path $GameMod 'Texts') (Join-Path $ModSource 'Texts') | Out-Null
if ($LASTEXITCODE -ge 8) { "robocopy failed ($LASTEXITCODE)"; exit 1 }
"synced $GameMod -> $ModSource ($(@(Get-ChildItem $ModSource -Recurse -File).Count) files)"
exit 0
