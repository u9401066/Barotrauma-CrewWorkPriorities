# The manual full run (there is no unit-test suite and no CI; these catch what has broken CWP before). Not routine and
# not the release gate (2.22.7): every commit and every release goes through .githooks/pre-commit, which runs only the
# checks the changed files call for (the release gate: sh .githooks/pre-commit --range <previous release tag>..HEAD; the
# selection table is in tools\README.md). Run this after a game or LuaCs update, when every binding may break, or when
# the owner asks for it. What it runs:
#  1. builds: server and client, against LuaCs's publicized references (what the game uses) and against the installed game;
#     2.27.0: and with the test harness (tools\devtest) against the first
#  2. binding check: every game type/member the built mod references still exists in the installed game
#     (LuaCs's references can be an older game build: a removed member is a MissingMethodException in play)
#  3. patch check: every Harmony target and patch method signature in patchlist.txt
#  4. inspect.ps1 check: patchlist.txt is what the source registers, the structure (layers, one folder per class, file
#     names and lengths, summaries) holds, and docs/MODULES.md is up to date
#  5. lint_cwp.py: static rules for bugs that shipped once
#  6. every XML file parses
#  7. digest.py --selftest: the log digest reproduces the known numbers of the committed, de-identified samples
#  8. (2.22.2) the replay runner compiles (tools\replay: the pure Domain alone; 2.22.4: and its machines mode passes, the
#     static machine checker over MachineCatalog), and the game's HarmonyX is the version on
#     which CWP's postfixes taking `bool __runOriginal` were verified (2.16.0: HarmonyManipulator.WritePostfixes declares
#     the variable for postfixes; Ref R6). Another HarmonyX: verify again, then update $HarmonyVerified below.
#  9. (2.22.3) the settings window's labels: inspect settings writes the key list, settings_labels.py checks the three
#     Texts\Settings\Labels files against it (SPEC-2.22.3 A6)
# 10. (2.22.3) the A8 greps: settings writes only through ConfigConsole, Compat.Settings and the window's single-player path;
#     settings.xml written only by UserSettingsFile; ErrandSource.PressureDoor only in DamageControl\Pressure; 2.22.8:
#     ErrandSource.ReactorRod only in DamageControl\Reactor (the reactor owner's legacy path)
# 11. (2.22.4, SPEC-2.22.4 A10) the docs grep: ARCHITECTURE (both languages) and the design doc name the ship mode, the
#     bots' states, the breach and fire incidents and the frame driver's phases
# 12. (2.22.5, SPEC-2.22.5 A4) the wraps grep: each of the 7 leave/hold objectives derives from CwpRetreat or CwpGoHold
#     (an error since K3 merged: $WrapsEnforced), and no door is written with TrySetState outside
#     the door gate (2.22.8: Navigation\Doorways\DoorGate*.cs; BattleDoors and the caught-in-a-hatch release write through
#     it)
# Run publicize.ps1 once per game update first: the builds against the installed game use its copy in tools\work\pub,
# and fail here when that copy is from another game version. Exit code 1 if anything failed.
. "$PSScriptRoot\env.ps1"
$failed = 0
foreach ($target in 'DedicatedServer', 'Barotrauma') {
    $installed = (Get-Item "$Game\$target.dll").VersionInfo.FileVersion
    $copy = if (Test-Path "$Work\pub\$target.dll") { (Get-Item "$Work\pub\$target.dll").VersionInfo.FileVersion } else { 'missing' }
    if ($copy -ne $installed) { "PUB tools\work\pub\$target.dll is $copy, the game is ${installed}: run publicize.ps1"; $failed++ }
}
foreach ($target in 'DedicatedServer', 'Barotrauma') {
    foreach ($refs in 'luacs', 'game') {
        $line = & "$PSScriptRoot\build.ps1" -Target $target -RefSet $refs | Select-Object -Last 1
        $line
        if ($line -notmatch 'errors=0') { $failed++ }
    }
}
# 2.27.0: the mod with the test harness copied in (tools\devtest); in files of its own, read by nothing below.
foreach ($target in 'DedicatedServer', 'Barotrauma') {
    $line = & "$PSScriptRoot\build.ps1" -Target $target -DevTest | Select-Object -Last 1
    $line
    if ($line -notmatch 'errors=0') { $failed++ }
}
foreach ($target in 'DedicatedServer', 'Barotrauma') {
    $dll = Join-Path $Work "cwp_luacs_$target.dll"
    $line = & "$PSScriptRoot\bindcheck.ps1" -Dll $dll | Select-Object -Last 1
    $line
    if ($line -notmatch 'missing=0') { $failed++ }
    $out = & "$PSScriptRoot\checkpatch.ps1" (Join-Path $PSScriptRoot 'patchlist.txt') "$Game\$target.dll" $dll
    $bad = @($out | Where-Object { $_ -like 'FAIL*' })
    "PATCHES $target ok=$(@($out | Where-Object { $_ -like 'ok *' }).Count) fail=$($bad.Count)"
    $bad
    if ($bad.Count -gt 0) { $failed++ }
}
& "$PSScriptRoot\inspect.ps1" check -NoBuild
if ($LASTEXITCODE -ne 0) { $failed++ }
$lint = & python (Join-Path $PSScriptRoot 'lint_cwp.py') (Join-Path $ModSource 'CSharp\Shared') | Select-Object -Last 1
$lint
if ($lint -notmatch 'findings=0') { $failed++ }
$xmlBad = 0
foreach ($f in Get-ChildItem $ModSource -Recurse -Filter *.xml) {
    try { [xml](Get-Content $f.FullName -Raw -Encoding UTF8) | Out-Null } catch { "XML ERROR $($f.FullName): $($_.Exception.Message)"; $xmlBad++ }
}
"XML files=$(@(Get-ChildItem $ModSource -Recurse -Filter *.xml).Count) bad=$xmlBad"
if ($xmlBad -gt 0) { $failed++ }
# 2.21.1: the log digest against its samples (a real 2.20.7 cut, de-identified, and the 2.21.1 line formats).
foreach ($sample in 'digest-sample', 'digest-format') {
    $digest = & python -I (Join-Path $PSScriptRoot 'digest.py') --selftest (Join-Path $PSScriptRoot "samples\$sample.txt") (Join-Path $PSScriptRoot "samples\$sample.expected.json") | Select-Object -Last 1
    "$digest ($sample)"
    if ($LASTEXITCODE -ne 0 -or $digest -notmatch 'fail=0') { $failed++ }
}
# 2.22.2: the replay runner (compile only) and the HarmonyX version the __runOriginal postfixes rely on.
$replayLog = & dotnet build (Join-Path $PSScriptRoot 'replay') -c Release -v q -nologo -o (Join-Path $Work 'replay') 2>&1
if ($LASTEXITCODE -ne 0) { $replayLog | Select-Object -Last 5; 'REPLAY build failed'; $failed++ }
else {
    'REPLAY build ok'
    # 2.22.4 (C0, §3.1): the static machine checker: every spec of MachineCatalog validated; any problem fails the check.
    $machines = @(& dotnet (Join-Path $Work 'replay\cwp-replay.dll') machines)
    $machines
    if ($LASTEXITCODE -ne 0 -or -not ($machines -match '^MACHINES .* problems=0$')) { 'MACHINES failed'; $failed++ }
}
$HarmonyVerified = '2.16.0+5939772c9fbef2554147c68f7ca81949b1ffade8'
$harmony = (Get-Item (Join-Path $Game '0Harmony.dll')).VersionInfo.ProductVersion
if ($harmony -ne $HarmonyVerified) { "HARMONY 0Harmony $harmony is not the verified $HarmonyVerified (postfixes take __runOriginal: verify HarmonyManipulator.WritePostfixes, then update check-all.ps1)"; $failed++ }
else { "HARMONY 0Harmony $harmony verified (__runOriginal in postfixes)" }
# 2.22.3 (A6): the settings window's labels. The static key list from the source (inspect settings -> work\settings.tsv),
# then every key, section, tab and choice named in English, Traditional and Simplified Chinese (settings_labels.py).
$tsv = Join-Path $Work 'settings.tsv'
$settingsOut = @(& "$PSScriptRoot\inspect.ps1" settings (Join-Path $ModSource 'CSharp\Shared') $tsv)
if ($LASTEXITCODE -ne 0) { $settingsOut; 'SETTINGS key list failed'; $failed++ } else { $settingsOut | Select-Object -Last 1 }
$labels = @(& python -I (Join-Path $PSScriptRoot 'settings_labels.py') $tsv (Join-Path $ModSource 'Texts\Settings'))
$labels
if ($LASTEXITCODE -ne 0 -or ($labels[-1] -notmatch '^labels: (\d+)/\1/\1, orphans 0$')) { $failed++ }
# 2.22.3 (A8): who writes the settings and who uses the pressure doors' errand source, on code lines (whole-line comments
# skipped). The SP-only use in App\Settings is K1's rule, not checked here; GUI. outside #if CLIENT is lint R28.
$a8Rules = @(
    @{ Name = 'SettingsService writes'; Pattern = 'SettingsService\.(Apply|Reset|ApplyPreset|Import)\(';
       Allowed = '\\Foundation\\Configuration\\ConfigConsole\.cs$|\\Foundation\\Compatibility\\Compat\.Settings\.cs$|\\App\\Settings\\(SettingsWindow\.Footer|MainMenuStore)\.cs$' },
    @{ Name = 'settings.xml writes'; Pattern = '(File\.(Write|Replace|Move|Copy|Delete|Append|Create)\w*\(|\.Save\(|WriteText\().*(UserSettings\.FilePath|PrevPath|settings(\.prev)?\.xml)';
       Allowed = '\\Foundation\\Configuration\\UserSettingsFile\.cs$' },
    @{ Name = 'ErrandSource.PressureDoor'; Pattern = 'ErrandSource\.PressureDoor\b'; Allowed = '\\DamageControl\\Pressure\\' },
    @{ Name = 'ErrandSource.ReactorRod'; Pattern = 'ErrandSource\.ReactorRod\b'; Allowed = '\\DamageControl\\Reactor\\' }
)
$a8 = 0
$code = Get-ChildItem (Join-Path $ModSource 'CSharp\Shared') -Recurse -Filter *.cs
foreach ($rule in $a8Rules) {
    foreach ($hit in ($code | Select-String -Pattern $rule.Pattern)) {
        if ($hit.Line.TrimStart().StartsWith('//') -or $hit.Path -match $rule.Allowed) { continue }
        "A8 $($rule.Name): $($hit.Path.Substring($ModSource.Length + 1)):$($hit.LineNumber): $($hit.Line.Trim())"
        $a8++
    }
}
"GREPS A8 rules=$($a8Rules.Count) findings=$a8"
if ($a8 -gt 0) { $failed++ }
# 2.22.4 (A10; review spec-3): every doc that describes the play loop names the 2.22.4 parts (a term missing is a doc not updated).
$a10Terms = @('ShipMode', 'Roster.WhyNot', 'Breach', 'Fire', 'FrameDriver', 'phase|相位')
$a10Docs = @('docs\ARCHITECTURE.md', 'docs\ARCHITECTURE.zh-TW.md', 'docs\design\2.22-DESIGN.zh-TW.md')
$a10 = 0
$repoRoot = Split-Path $PSScriptRoot -Parent
foreach ($doc in $a10Docs) {
    $text = Get-Content -Raw -Encoding UTF8 (Join-Path $repoRoot $doc)
    foreach ($term in $a10Terms) {
        if ($text -notmatch $term) { "A10 $doc does not mention $term"; $a10++ }
    }
}
"GREPS A10 docs=$($a10Docs.Count) terms=$($a10Terms.Count) missing=$a10"
if ($a10 -gt 0) { $failed++ }
# 2.22.5 (A4): the wraps (K3) and the door writes. $WrapsEnforced: true since K3 merged (a missing base is an error).
# The files are the 7 classes of SPEC-2.22.5 §3.7 by path.
$WrapsEnforced = $true
$wrapFiles = @('DamageControl\Fire\AIObjectiveLeaveFire.cs', 'DamageControl\Reactor\AIObjectiveLeaveBlast.cs',
    'Exploration\Hazards\AIObjectiveLeaveHazard.cs', 'Logistics\DivingGear\AIObjectiveAirPocket.cs',
    'Medical\Briefing\AIObjectiveStandBy.cs', 'Escort\Tasks\AIObjectiveEscortReach.cs', '..\..\..\tools\devtest\AIObjectiveTestGo.cs')
$wraps = 0
foreach ($rel in $wrapFiles) {
    $path = Join-Path $ModSource "CSharp\Shared\$rel"
    if (-not (Test-Path $path)) { "WRAPS $rel is missing (moved? update check-all.ps1)"; $wraps++; continue }
    if (-not (Select-String -Path $path -Pattern ':\s*(CwpRetreat|CwpGoHold)\b' -Quiet)) { "WRAPS $rel does not derive from CwpRetreat or CwpGoHold"; $wraps++ }
}
$doorWrites = 0
foreach ($hit in ($code | Select-String -Pattern '\.TrySetState\(')) {
    if ($hit.Line.TrimStart().StartsWith('//') -or $hit.Path -match '\\Navigation\\Doorways\\DoorGate[^\\]*\.cs$') { continue }
    "A4 TrySetState: $($hit.Path.Substring($ModSource.Length + 1)):$($hit.LineNumber): $($hit.Line.Trim())"
    $doorWrites++
}
"GREPS A4 wraps=$($wrapFiles.Count - $wraps)/$($wrapFiles.Count)$(if (-not $WrapsEnforced) { ' (warning until K3 merges)' }) doorwrites=$doorWrites"
if (($WrapsEnforced -and $wraps -gt 0) -or $doorWrites -gt 0) { $failed++ }
if ($failed -gt 0) { "CHECK FAILED ($failed)"; exit 1 } else { "CHECK OK" }
