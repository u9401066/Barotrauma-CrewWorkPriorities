# Paths shared by the CWP tools (dot-source it). Override with environment variables when Steam, LuaCs or .NET live
# elsewhere: BAROTRAUMA_DIR, LUACS_DIR (the LuaCs workshop folder), CSC_DLL (Roslyn's csc.dll).
$Game = if ($env:BAROTRAUMA_DIR) { $env:BAROTRAUMA_DIR } else { 'C:\Program Files (x86)\Steam\steamapps\common\Barotrauma' }
# steamapps\common\Barotrauma -> steamapps\workshop\content\602960\<LuaCs>
$LuaCsWorkshop = if ($env:LUACS_DIR) { $env:LUACS_DIR } else { Join-Path (Split-Path (Split-Path $Game)) 'workshop\content\602960\2559634234' }
# The copy the game installs from the workshop; its Content\Publicized holds the references LuaCs compiles mods against.
$LuaCsInstalled = "$env:LOCALAPPDATA\Daedalic Entertainment GmbH\Barotrauma\WorkshopMods\Installed\2559634234"
$Repo = Split-Path $PSScriptRoot
$ModSource = Join-Path $Repo 'CrewWorkPriorities'
$GameMod = Join-Path $Game 'LocalMods\CrewWorkPriorities'
# The test harness (2.27.0): not part of the mod; -DevTest copies it into the mod's CSharp\Shared\Dev.
$HarnessFiles = @(Get-ChildItem (Join-Path $PSScriptRoot 'devtest') -Filter *.cs)
# Generated files (publicized assemblies, build output): git-ignored.
$Work = Join-Path $PSScriptRoot 'work'
$Csc = if ($env:CSC_DLL) { $env:CSC_DLL } else {
    $preferred = 'C:\Program Files\dotnet\sdk\6.0.408\Roslyn\bincore\csc.dll'
    if (Test-Path $preferred) { $preferred } else { (Get-ChildItem 'C:\Program Files\dotnet\sdk\*\Roslyn\bincore\csc.dll' -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -Last 1).FullName }
}
New-Item -ItemType Directory -Force $Work | Out-Null
