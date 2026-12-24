param([string]$Target = "DedicatedServer", [string]$RefSet = "luacs", [string]$Source = "", [switch]$ShowWarnings, [switch]$DevTest)
# Compiles CrewWorkPriorities offline the way LuaCs does in the game: every .cs under CSharp/Shared (recursively), LuaCs's
# injected global usings and its source rewrite GameMain.LuaCs -> LuaCsSetup.Instance.
#   -Target DedicatedServer | Barotrauma (server / client build)
#   -RefSet luacs (default): against the publicized game LuaCs ships (what the game really compiles against; it can be an
#           older build than the installed one); game: against tools\work\pub (run publicize.ps1 first).
#   -Source another CSharp\Shared folder (default: the repo's; tools\work\pub must exist either way for the other dlls).
#   -DevTest with the test harness (tools\devtest, 2.27.0), copied in beside the self-check as install-to-game.ps1 -DevTest does.
#           Files of its own (work\cwp_<refs>_devtest_<target>.dll): what the mod's own build made stays for the checks that read it.
. "$PSScriptRoot\env.ps1"
if (-not $Source) { $Source = Join-Path $ModSource 'CSharp\Shared' }
$pub = Join-Path $Work 'pub'
$side = if ($Target -eq 'DedicatedServer') { 'Server' } else { 'Client' }
$luacs = Join-Path $LuaCsWorkshop "Windows\$side"
$name = "$(if ($DevTest) { 'devtest_' })$Target"
$srcDir = Join-Path $Work "src_$name"
Remove-Item -Recurse -Force $srcDir -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $srcDir | Out-Null
$root = (Resolve-Path $Source).Path.TrimEnd('\')
$found = @(Get-ChildItem $root -Recurse -Filter *.cs)
foreach ($f in $found) {
    # Same folders as the source: by name alone, two files of the same name overwrote each other without a word.
    $to = Join-Path $srcDir $f.FullName.Substring($root.Length + 1)
    New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null
    $text = [IO.File]::ReadAllText($f.FullName).Replace('GameMain.LuaCs', 'LuaCsSetup.Instance')
    [IO.File]::WriteAllText($to, $text)
}
if ($DevTest) {
    # Nothing is replaced: a file of the harness that is in the mod too is a mistake (sync-from-game.ps1 from a game with the harness in it).
    foreach ($f in $HarnessFiles) {
        $to = Join-Path $srcDir "Dev\$($f.Name)"
        if (Test-Path -LiteralPath $to) { "BUILD Dev\$($f.Name) is in the mod and in tools\devtest: errors=1"; exit 1 }
        [IO.File]::WriteAllText($to, [IO.File]::ReadAllText($f.FullName).Replace('GameMain.LuaCs', 'LuaCsSetup.Instance'))
    }
    $found += $HarnessFiles
}
Set-Content "$srcDir\_luacs_globalusings.cs" @"
global using LuaCsHook = Barotrauma.LuaCs.Compatibility.ILuaCsHook;
global using System.Reflection;
global using Barotrauma;
global using Barotrauma.LuaCs;
global using Barotrauma.LuaCs.Compatibility;
"@
# The game ships its own .NET runtime.
$refs = @(Get-ChildItem "$Game\System*.dll" | Where-Object { $_.Name -notmatch 'Native' } | ForEach-Object FullName)
$refs += "$Game\mscorlib.dll", "$Game\netstandard.dll"
$luacsPub = Join-Path $LuaCsInstalled 'Content\Publicized\Windows'
$refs += @("0Harmony", "XNATypes", "Farseer.NetStandard", "Lidgren.NetStandard", "Microsoft.CodeAnalysis",
    "MonoGame.Framework.Windows.NetStandard") | ForEach-Object { "$pub\$_.dll" }
if ($RefSet -eq 'luacs') { $refs += "$luacsPub\BarotraumaCore.dll", "$luacsPub\$Target.dll" }
else { $refs += "$pub\BarotraumaCore.dll", "$pub\$Target.dll" }
$refs += @(Get-ChildItem "$luacs\*.dll" | Where-Object { $_.Name -notmatch 'CodeAnalysis|Basic.Reference' } | ForEach-Object FullName)
$refs = $refs | Where-Object { Test-Path $_ }
$define = if ($Target -eq 'DedicatedServer') { 'SERVER' } else { 'CLIENT' }
$src = @(Get-ChildItem $srcDir -Recurse -Filter *.cs | Sort-Object FullName | ForEach-Object FullName)
if ($src.Count -ne $found.Count + 1) { "BUILD copied $($src.Count - 1) of $($found.Count) files: errors=1"; exit 1 }
$dll = Join-Path $Work "cwp_${RefSet}_$name.dll"
$cscArgs = @('-noconfig', '-nostdlib', '-target:library', '-nullable:disable', '-langversion:preview', "-define:$define",
    "-out:$dll", '-nowarn:CS1701,CS1702,CS1705') + ($refs | ForEach-Object { "-r:$_" }) + $src
# Arguments in a file: with a few hundred sources they are too long for a command line. And never an old dll: the
# compiler not even starting used to count as "errors=0", and whatever was built before was checked instead.
if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll -Force }
$response = Join-Path $Work "csc_${RefSet}_$name.rsp"
[IO.File]::WriteAllLines($response, [string[]]($cscArgs | Where-Object { $_ -ne '-noconfig' } | ForEach-Object { if ($_ -match '\s') { if ($_ -match '^(-(?:r|out):)(.*)$') { "$($Matches[1])`"$($Matches[2])`"" } else { "`"$_`"" } } else { $_ } }))
$lines = @(& dotnet $Csc -noconfig "@$response" 2>&1 | ForEach-Object { "$_" })
$exit = $LASTEXITCODE
$errors = @($lines | Where-Object { $_ -match 'error' })
if (($exit -ne 0 -or -not (Test-Path -LiteralPath $dll)) -and $errors.Count -eq 0) { $errors = @("the compiler failed (exit code $exit)") + $lines }
$warnings = $lines | Where-Object { $_ -match 'warning CS' -and $_ -match [regex]::Escape($srcDir) }
$errors | Select-Object -First 40
if ($ShowWarnings) { $warnings | Select-Object -First 30 }
# 2.26.0.1: once more with the compiler LuaCs itself ships (tools\luacsc). It is another version of Roslyn than the SDK's and
# decides whether the mod loads in the game: 2.26.0 was fine for csc and could not be loaded.
if (@($errors).Count -eq 0 -and $RefSet -eq 'luacs') {
    $roslyn = Join-Path $LuaCsInstalled "Windows\$side"
    $tool = Join-Path $Work 'luacsc'
    $toolDll = Join-Path $tool 'cwp-luacsc.dll'
    $toolSource = Join-Path $PSScriptRoot 'luacsc\Program.cs'
    $toolKey = (Get-FileHash $toolSource).Hash + ' ' + (@('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') | ForEach-Object { if (Test-Path "$roslyn\$_") { (Get-FileHash "$roslyn\$_").Hash } else { 'missing' } }) -join ' '
    $keyFile = Join-Path $tool 'key.txt'
    if (-not (Test-Path $toolDll) -or -not (Test-Path $keyFile) -or (Get-Content $keyFile -Raw).Trim() -ne $toolKey) {
        Remove-Item -Recurse -Force $tool -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Force $tool | Out-Null
        Copy-Item "$roslyn\Microsoft.CodeAnalysis.dll", "$roslyn\Microsoft.CodeAnalysis.CSharp.dll", "$Game\System.Collections.Immutable.dll", "$Game\System.Reflection.Metadata.dll" $tool -ErrorAction SilentlyContinue
        $toolRefs = @(Get-ChildItem "$Game\System*.dll" | Where-Object { $_.Name -notmatch 'Native' } | ForEach-Object { "-r:`"$($_.FullName)`"" }) + "-r:`"$Game\mscorlib.dll`"", "-r:`"$Game\netstandard.dll`""
        $toolRsp = Join-Path $tool 'tool.rsp'
        [IO.File]::WriteAllLines($toolRsp, [string[]](@('-nostdlib', '-target:exe', '-langversion:10', '-nowarn:CS1701,CS1702,CS1705', "-out:`"$toolDll`"", "-r:`"$tool\Microsoft.CodeAnalysis.dll`"", "-r:`"$tool\Microsoft.CodeAnalysis.CSharp.dll`"") + $toolRefs + "`"$toolSource`""))
        $made = @(& dotnet $Csc -noconfig "@$toolRsp" 2>&1 | ForEach-Object { "$_" })
        if ($LASTEXITCODE -ne 0) { $made | Where-Object { $_ -match 'error' } | Select-Object -First 5; Remove-Item $toolDll -ErrorAction SilentlyContinue }
        else {
            [IO.File]::WriteAllText((Join-Path $tool 'cwp-luacsc.runtimeconfig.json'), '{"runtimeOptions":{"tfm":"net8.0","rollForward":"Major","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
            # Two of the libraries are newer than the ones of .NET 8: only with their versions in a deps file does dotnet take the copies here.
            $libs = 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp', 'System.Collections.Immutable', 'System.Reflection.Metadata'
            $runs = [ordered]@{ 'cwp-luacsc/1.0.0' = @{ runtime = @{ 'cwp-luacsc.dll' = @{} } } }
            $known = [ordered]@{ 'cwp-luacsc/1.0.0' = @{ type = 'project'; serviceable = $false; sha512 = '' } }
            foreach ($lib in $libs) {
                $version = [Reflection.AssemblyName]::GetAssemblyName("$tool\$lib.dll").Version.ToString()
                $file = (Get-Item "$tool\$lib.dll").VersionInfo.FileVersion
                $runs["$lib/$version"] = @{ runtime = @{ "$lib.dll" = @{ assemblyVersion = $version; fileVersion = $file } } }
                $known["$lib/$version"] = @{ type = 'reference'; serviceable = $false; sha512 = '' }
            }
            $deps = [ordered]@{ runtimeTarget = @{ name = '.NETCoreApp,Version=v8.0'; signature = '' }; targets = @{ '.NETCoreApp,Version=v8.0' = $runs }; libraries = $known }
            [IO.File]::WriteAllText((Join-Path $tool 'cwp-luacsc.deps.json'), ($deps | ConvertTo-Json -Depth 8))
            [IO.File]::WriteAllText($keyFile, $toolKey)
        }
    }
    if (Test-Path $toolDll) {
        $second = @(& dotnet $toolDll $response $define 2>&1 | ForEach-Object { "$_" })
        $code = $LASTEXITCODE
        $said = $second | Where-Object { $_ -like 'LUACSC *' } | Select-Object -Last 1
        if ($code -ne 0 -or -not $said) { $errors = @($second | Where-Object { $_ -match 'error' -and $_ -notlike 'LUACSC *' }); if ($errors.Count -eq 0) { $errors = @("LuaCs's compiler failed (exit code $code)") + $second } }
        if ($said) { $said }
    }
    else { $errors = @("LuaCs's compiler could not be used (looked in $roslyn)") }
    $errors | Select-Object -First 40
}
"BUILD $Target$(if ($DevTest) { ' with tools\devtest' }) refs=$RefSet files=$($src.Count - 1) errors=$(@($errors).Count) warnings=$(@($warnings).Count) -> $dll"
