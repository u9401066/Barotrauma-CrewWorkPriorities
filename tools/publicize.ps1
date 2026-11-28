# Makes publicized copies of the installed game's assemblies (all types/methods/fields public, event backing fields
# skipped) in tools\work\pub, for compiling CWP offline against the installed game version (build.ps1 -RefSet game).
# Run again after every game update.
. "$PSScriptRoot\env.ps1"
$out = Join-Path $Work 'pub'
New-Item -ItemType Directory -Force $out | Out-Null
$cecil = "$Game\Mono.Cecil.dll"
[void][System.Reflection.Assembly]::LoadFrom($cecil)
if (-not ("CwpPub" -as [type])) {
    Add-Type -ReferencedAssemblies @($cecil, "netstandard", "System.Linq", "System.Collections", "System.Runtime", "System.Core") -TypeDefinition @"
using System.Collections.Generic; using System.Linq; using Mono.Cecil;
public static class CwpPub {
  public static string Run(string input, string output, string dir) {
    var resolver = new DefaultAssemblyResolver(); resolver.AddSearchDirectory(dir);
    var m = ModuleDefinition.ReadModule(input, new ReaderParameters { AssemblyResolver = resolver });
    int n = 0;
    foreach (var t in m.GetTypes()) {
      if (t.IsNested) t.IsNestedPublic = true; else t.IsPublic = true;
      var events = new HashSet<string>(t.Events.Select(e => e.Name));
      foreach (var f in t.Fields) { if (events.Contains(f.Name)) continue; f.IsPublic = true; n++; }
      foreach (var me in t.Methods) { me.IsPublic = true; n++; }
    }
    m.Write(output);
    return input + " -> " + n + " members";
  }
}
"@
}
foreach ($name in 'Barotrauma', 'DedicatedServer', 'BarotraumaCore') {
    [CwpPub]::Run("$Game\$name.dll", "$out\$name.dll", $Game)
}
foreach ($name in '0Harmony', 'XNATypes', 'Farseer.NetStandard', 'Lidgren.NetStandard', 'MoonSharp.Interpreter', 'Microsoft.CodeAnalysis', 'MonoGame.Framework.Windows.NetStandard', 'FluentResults') {
    if (Test-Path "$Game\$name.dll") { Copy-Item "$Game\$name.dll" "$out\$name.dll" -Force } else { "missing $name" }
}
