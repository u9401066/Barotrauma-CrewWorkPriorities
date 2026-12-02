param([string]$Dll, [string]$GameDir = '')
. "$PSScriptRoot\env.ps1"
if (-not $GameDir) { $GameDir = $Game }
# Run-time binding check. LuaCs compiles the mod against the publicized game it ships, which can be an older build than
# the installed one; every type/member the compiled mod references in the game assemblies must still exist (same
# signature) in the INSTALLED game, or the calling method throws MissingMethodException/MissingFieldException/
# TypeLoadException when it is first run. Resolves each reference against the real game dlls with Cecil.
[void][System.Reflection.Assembly]::LoadFrom("$GameDir\Mono.Cecil.dll")
$resolver = New-Object Mono.Cecil.DefaultAssemblyResolver
foreach ($d in $resolver.GetSearchDirectories()) { $resolver.RemoveSearchDirectory($d) }
$resolver.AddSearchDirectory($GameDir)
$rp = New-Object Mono.Cecil.ReaderParameters
$rp.InMemory = $true
$rp.AssemblyResolver = $resolver
$m = [Mono.Cecil.ModuleDefinition]::ReadModule($Dll, $rp)
$game = @('Barotrauma', 'DedicatedServer', 'BarotraumaCore')
function Get-Scope($t) {
    while ($t -is [Mono.Cecil.TypeSpecification]) { $t = $t.ElementType }
    while ($t.DeclaringType) { $t = $t.DeclaringType }
    if ($t.Scope -is [Mono.Cecil.AssemblyNameReference]) { return $t.Scope.Name }
    return $null
}
$bad = New-Object System.Collections.Generic.List[string]
$nTypes = 0; $nMembers = 0
foreach ($t in $m.GetTypeReferences()) {
    if ((Get-Scope $t) -notin $game) { continue }
    $nTypes++
    $r = $null
    try { $r = $t.Resolve() } catch { }
    if (-not $r) { $bad.Add("TYPE   $($t.FullName)") }
}
foreach ($mr in $m.GetMemberReferences()) {
    if ((Get-Scope $mr.DeclaringType) -notin $game) { continue }
    $nMembers++
    $r = $null
    try { $r = $mr.Resolve() } catch { }
    if (-not $r) { $bad.Add("MEMBER $($mr.FullName)") }
}
$asm = $resolver.Resolve([Mono.Cecil.AssemblyNameReference]::Parse(($m.AssemblyReferences | Where-Object { $_.Name -in $game } | Select-Object -First 1).FullName))
$bad | Sort-Object -Unique
"BINDCHECK $(Split-Path $Dll -Leaf) vs installed $($asm.Name.Name) $($asm.Name.Version): types=$nTypes members=$nMembers missing=$(@($bad | Sort-Object -Unique).Count)"
$m.Dispose()
