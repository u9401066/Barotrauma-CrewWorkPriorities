param([string]$List, [string]$GameDll, [string]$ModDll)
# Every Harmony target CWP patches (patchlist.txt: [side] Type|Method|arg types or *|host class|prefix=..;postfix=..) must exist in
# the game with those argument types, and the host must have the patch methods with the parameter names Harmony injects.
. "$PSScriptRoot\env.ps1"
[void][System.Reflection.Assembly]::LoadFrom("$Game\Mono.Cecil.dll")
# In memory: an open file can't be replaced by the next build from the same PowerShell.
$reader = New-Object Mono.Cecil.ReaderParameters
$reader.InMemory = $true
$resolver = New-Object Mono.Cecil.DefaultAssemblyResolver
$resolver.AddSearchDirectory((Split-Path $GameDll))
$reader.AssemblyResolver = $resolver
$g = [Mono.Cecil.ModuleDefinition]::ReadModule($GameDll, $reader)
$mod = [Mono.Cecil.ModuleDefinition]::ReadModule($ModDll, $reader)
$types = @{}; foreach ($t in $g.GetTypes()) { if (-not $types.ContainsKey($t.Name)) { $types[$t.Name] = @() }; $types[$t.Name] += $t }
$modTypes = @{}; foreach ($t in $mod.GetTypes()) { $modTypes[$t.Name] = $t }
function Find($tn, $mn, $argList) {
  foreach ($t in $types[$tn]) {
    $cur = $t
    while ($cur -ne $null) {
      $ms = @($cur.Methods | Where-Object { $_.Name -eq $mn })
      if ($argList -ne '*') { $ms = @($ms | Where-Object { (@($_.Parameters | ForEach-Object { $_.ParameterType.Name }) -join ',') -eq $argList }) }
      if ($ms.Count -ge 1) { return $ms }
      try { $cur = if ($cur.BaseType -ne $null -and $cur.BaseType.Scope.Name -match 'Barotrauma|DedicatedServer') { $cur.BaseType.Resolve() } else { $null } } catch { $cur = $null }
    }
  }
  return @()
}
# 2.22.3 (C0): a line may start with "[client] " or "[server] " (a patch in one build only, inspect's Registry): it is checked
# against that side's game only (skipped for the other), and the prefix is stripped before the 5-field split.
$side = if ((Split-Path $GameDll -Leaf) -like 'DedicatedServer*') { 'server' } else { 'client' }
foreach ($raw in Get-Content $List) {
  $line = $raw
  if ($line -match '^\[(client|server)\] (.*)$') {
    if ($Matches[1] -ne $side) { continue }
    $line = $Matches[2]
  }
  $p = $line.Split('|'); $tn, $mn, $argList, $hostName, $pats = $p
  $ms = Find $tn $mn $argList
  if ($ms.Count -eq 0) { "FAIL target  $tn.$mn($argList)"; continue }
  if ($ms.Count -gt 1) { "FAIL ambiguous ${tn}.${mn}: $(@($ms | ForEach-Object { '(' + (@($_.Parameters | ForEach-Object { $_.ParameterType.Name }) -join ',') + ')' }) -join ' ')"; continue }
  $target = $ms[0]
  $names = @($target.Parameters | ForEach-Object { $_.Name })
  $fields = @(); $tt = $target.DeclaringType; while ($tt -ne $null) { $fields += @($tt.Fields | ForEach-Object { $_.Name }); try { $tt = if ($tt.BaseType -ne $null -and $tt.BaseType.Scope.Name -match 'Barotrauma|DedicatedServer') { $tt.BaseType.Resolve() } else { $null } } catch { $tt = $null } }
  $ok = $true
  foreach ($pp in ($pats -split ';' | Where-Object { $_ })) {
    $kind, $pm = $pp.Split('=')
    if ($kind -eq 'transpiler') { continue }
    $hm = @($modTypes[$hostName].Methods | Where-Object { $_.Name -eq $pm })
    if ($hm.Count -ne 1) { "FAIL host    $hostName.$pm not found"; $ok = $false; continue }
    foreach ($hp in $hm[0].Parameters) {
      $n = $hp.Name
      if ($n -in '__instance', '__result', '__state', '__originalMethod', '__args', '__runOriginal') { continue }
      if ($n.StartsWith('___')) { if ($n.Substring(3) -notin $fields) { "FAIL field   $tn.$mn <- $hostName.$pm($n)"; $ok = $false }; continue }
      if ($n.StartsWith('__')) { continue }
      if ($n -notin $names) { "FAIL param   $tn.$mn($($names -join ',')) <- $hostName.$pm($n)"; $ok = $false }
    }
  }
  if ($ok) { "ok  $tn.$mn" }
}
