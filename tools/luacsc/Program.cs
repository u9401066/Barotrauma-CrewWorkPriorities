// Compiles the mod with the compiler LuaCs itself ships, the way LuaCs does it in the game (PluginManagementService,
// LoadAndCompileScriptAssemblies and CompileScriptAssembly of LuaCs 1.0.125). build.ps1 runs it after the SDK's csc: the two
// are different versions of Roslyn and don't read every line alike. 2.26.0 was built without an error offline and could not
// be loaded in the game: in a tuple, "load < TurretAmmo.LowShare * slots" is a comparison for the one and a declaration
// "load<TurretAmmo.LowShare*> slots" for the other.
//   cwp-luacsc <rsp file of build.ps1> <SERVER|CLIENT>     exit code 1 on an error
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class Program
{
    private static int Main(string[] args)
    {
        var references = new List<MetadataReference>();
        var sources = new List<string>();
        foreach (var line in File.ReadAllLines(args[0]))
        {
            var word = line.Trim();
            if (word.StartsWith("-r:", StringComparison.Ordinal)) { references.Add(MetadataReference.CreateFromFile(word.Substring(3).Trim('"'))); }
            else if (!word.StartsWith("-", StringComparison.Ordinal) && word.Trim('"').EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) { sources.Add(word.Trim('"')); }
        }
        var parse = CSharpParseOptions.Default.WithPreprocessorSymbols(args[1]);
        var trees = sources.AsParallel().AsOrdered().Select(f => SyntaxFactory.ParseSyntaxTree(File.ReadAllText(f), parse, f, Encoding.Default)).ToArray();
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithMetadataImportOptions(MetadataImportOptions.All)
            .WithOptimizationLevel(OptimizationLevel.Release).WithAllowUnsafe(true);
        using var memory = new MemoryStream();
        var emitted = CSharpCompilation.Create("InternalsAwareAssembly", trees, references, options).Emit(memory);
        var errors = emitted.Diagnostics.Where(d => d.IsWarningAsError || d.Severity == DiagnosticSeverity.Error).ToList();
        foreach (var error in errors.Take(40)) { Console.WriteLine(error); }
        int bad = emitted.Success ? 0 : Math.Max(1, errors.Count);
        Console.WriteLine($"LUACSC {args[1]} compiler={typeof(CSharpCompilation).Assembly.GetName().Version} files={sources.Count} references={references.Count} errors={bad}");
        return bad == 0 && sources.Count > 0 ? 0 : 1;
    }
}
