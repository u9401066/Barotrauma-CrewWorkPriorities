param([string]$Target = "DedicatedServer", [string]$RefSet = "luacs", [string]$Source = "", [switch]$ShowWarnings)
# Compiles CrewWorkPriorities offline the way LuaCs does in the game: every .cs under CSharp/Shared (recursively), LuaCs's
# injected global usings and its source rewrite GameMain.LuaCs -> LuaCsSetup.Instance.
#   -Target DedicatedServer | Barotrauma (server / client build)
#   -RefSet luacs (default): against the publicized game LuaCs ships (what the game really compiles against; it can be an
#           older build than the installed one); game: against tools\work\pub (run publicize.ps1 first).
#   -Source another CSharp\Shared folder (default: the repo's; tools\work\pub must exist either way for the other dlls).
. "$PSScriptRoot\env.ps1"
if (-not $Source) { $Source = Join-Path $ModSource 'CSharp\Shared' }
$pub = Join-Path $Work 'pub'
$side = if ($Target -eq 'DedicatedServer') { 'Server' } else { 'Client' }
$luacs = Join-Path $LuaCsWorkshop "Windows\$side"
$srcDir = Join-Path $Work "src_$Target"
Remove-Item -Recurse -Force $srcDir -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $srcDir | Out-Null
foreach ($f in Get-ChildItem $Source -Recurse -Filter *.cs) {
    $text = [IO.File]::ReadAllText($f.FullName).Replace('GameMain.LuaCs', 'LuaCsSetup.Instance')
    [IO.File]::WriteAllText((Join-Path $srcDir $f.Name), $text)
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
$src = @(Get-ChildItem "$srcDir\*.cs" | ForEach-Object FullName)
$dll = Join-Path $Work "cwp_${RefSet}_$Target.dll"
$cscArgs = @('-noconfig', '-nostdlib', '-target:library', '-nullable:disable', '-langversion:preview', "-define:$define",
    "-out:$dll", '-nowarn:CS1701,CS1702,CS1705') + ($refs | ForEach-Object { "-r:$_" }) + $src
$lines = & dotnet $Csc @cscArgs 2>&1 | ForEach-Object { "$_" }
$errors = $lines | Where-Object { $_ -match 'error' }
$warnings = $lines | Where-Object { $_ -match 'warning CS' -and $_ -match [regex]::Escape($srcDir) }
$errors | Select-Object -First 40
if ($ShowWarnings) { $warnings | Select-Object -First 30 }
"BUILD $Target refs=$RefSet files=$($src.Count - 1) errors=$(@($errors).Count) warnings=$(@($warnings).Count) -> $dll"
