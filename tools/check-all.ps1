# The full offline check before a release (there is no unit-test suite; these catch what has broken CWP before):
#  1. builds: server and client, against LuaCs's publicized references (what the game uses) and against the installed game
#  2. binding check: every game type/member the built mod references still exists in the installed game
#     (LuaCs's references can be an older game build: a removed member is a MissingMethodException in play)
#  3. patch check: every Harmony target and patch method signature in patchlist.txt
#  4. inspect.ps1 check: patchlist.txt is what the source registers, the structure (layers, one folder per class, file
#     names and lengths, summaries) holds, and docs/MODULES.md is up to date
#  5. lint_cwp.py: static rules for bugs that shipped once
#  6. every XML file parses
#  7. digest.py --selftest: the log digest reproduces the known numbers of the committed, de-identified samples
#  8. (2.22.2) the replay runner compiles (tools\replay: the pure Domain alone), and the game's HarmonyX is the version on
#     which CWP's postfixes taking `bool __runOriginal` were verified (2.16.0: HarmonyManipulator.WritePostfixes declares
#     the variable for postfixes; Ref R6). Another HarmonyX: verify again, then update $HarmonyVerified below.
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
if ($LASTEXITCODE -ne 0) { $replayLog | Select-Object -Last 5; 'REPLAY build failed'; $failed++ } else { 'REPLAY build ok' }
$HarmonyVerified = '2.16.0+5939772c9fbef2554147c68f7ca81949b1ffade8'
$harmony = (Get-Item (Join-Path $Game '0Harmony.dll')).VersionInfo.ProductVersion
if ($harmony -ne $HarmonyVerified) { "HARMONY 0Harmony $harmony is not the verified $HarmonyVerified (postfixes take __runOriginal: verify HarmonyManipulator.WritePostfixes, then update check-all.ps1)"; $failed++ }
else { "HARMONY 0Harmony $harmony verified (__runOriginal in postfixes)" }
if ($failed -gt 0) { "CHECK FAILED ($failed)"; exit 1 } else { "CHECK OK" }
