// 2.22.10 (K1, SPEC-2.22.10 §3.2 V9, F-23): host files. Called by Analyzers.Check.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpInspect
{
    /// <summary>
    /// CWP123 (V9: nothing in the save, host files only under ModConfigs/CrewWorkPriorities/): (a) a file-writing call
    /// (System.IO File's and Directory's writers, a StreamWriter or FileStream made, an XDocument or XElement saved to a
    /// path) only in the files of <see cref="Writers"/> (F-23's 16) or Dev/; (b) <c>SaveUtil.DefaultSaveFolder</c> only in
    /// Foundation/Safety/HostFiles.cs (every host path is built by HostFiles.Path or Root); (c) no write in a method that
    /// builds its path from <c>Config.ModDir</c> (the mod's own folder is not the host's). A finding in a file of
    /// <see cref="Pending"/> is printed with its owner and not counted: the conversion is that package's (NOTES-K1), and the
    /// entry goes when it lands.
    /// </summary>
    internal static class Cwp123
    {
        /// <summary>The rule runs.</summary>
        public const bool On = true;

        /// <summary>The one builder of the host paths.</summary>
        private const string HostFiles = "Foundation/Safety/HostFiles.cs";

        /// <summary>F-23: the files outside Dev/ that may write files.</summary>
        private static readonly HashSet<string> Writers = new HashSet<string>(StringComparer.Ordinal)
        {
            "App/CrewWorkPrioritiesPlugin.cs", "App/Reports/Reports.Catalog.cs", "Board/Journal/BoardConsole.Dump.cs",
            "Board/Runtime/WorkBoard.Record.cs", "Foundation/Configuration/ConfigConsole.cs", "Foundation/Configuration/SettingsService.cs",
            "Foundation/Configuration/UserSettingsFile.cs", "Foundation/Diagnostics/Log.cs", "Foundation/Diagnostics/LogFile.cs",
            "Foundation/Safety/ModList.cs", "Foundation/Safety/SaveGuard.cs", "Logistics/Stock/ConsumptionFile.cs",
            "Logistics/Stock/TripLedger.cs", "Medical/Derivation/Derivation.Report.cs", "Medical/Knowledge/BloodTypes.cs",
            "Medical/Knowledge/MedicalKnowledge.Report.cs",
        };

        /// <summary>2.22.10: the conversions another package makes (file → owner); their findings are listed, not counted.</summary>
        private static readonly Dictionary<string, string> Pending = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Foundation/Configuration/UserSettings.cs"] = "integrator",
            ["App/Reports/Reports.Catalog.cs"] = "integrator",
            ["Logistics/Stock/ConsumptionFile.cs"] = "K3",
            ["Medical/Knowledge/BloodTypes.cs"] = "K2",
            ["Medical/Derivation/Derivation.Report.cs"] = "K2",
            ["Medical/Knowledge/MedicalKnowledge.Report.cs"] = "K2",
        };

        /// <summary>System.IO.File's methods that write, create, move or delete.</summary>
        private static readonly HashSet<string> FileWrites = new HashSet<string>(StringComparer.Ordinal)
        {
            "WriteAllText", "WriteAllLines", "WriteAllBytes", "AppendAllText", "AppendAllLines", "AppendText", "Copy", "Delete", "Move",
            "Replace", "Create", "CreateText", "OpenWrite", "SetLastWriteTime", "SetLastWriteTimeUtc",
        };

        /// <summary>System.IO.Directory's methods that write.</summary>
        private static readonly HashSet<string> DirectoryWrites = new HashSet<string>(StringComparer.Ordinal) { "CreateDirectory", "Delete", "Move" };

        /// <summary>Adds the problems (a)-(c); returns the write calls looked at, with the pending findings counted apart.</summary>
        public static int Check(Compilation compilation, IEnumerable<SyntaxTree> trees, string root, List<string> problems, out int pending)
        {
            int writes = 0;
            pending = 0;
            var listed = new List<string>();
            foreach (var tree in trees)
            {
                string path = Path.GetRelativePath(root, tree.FilePath).Replace('\\', '/');
                if (path.StartsWith("Dev/", StringComparison.Ordinal)) { continue; }
                var node = tree.GetRoot();
                string At(SyntaxNode n) => $"{path}:{tree.GetLineSpan(n.Span).StartLinePosition.Line + 1}";
                bool owned = Pending.TryGetValue(path, out var owner);
                void Report(string text)
                {
                    if (owned) { listed.Add($"{text} [pending: {owner}]"); }
                    else { problems.Add(text); }
                }
                // (b) the save folder, by name (syntax: comments are not code).
                if (path != HostFiles)
                {
                    foreach (var name in node.DescendantNodes().OfType<IdentifierNameSyntax>().Where(i => i.Identifier.Text == "DefaultSaveFolder"))
                    {
                        Report($"CWP123 {At(name)}: SaveUtil.DefaultSaveFolder outside {HostFiles}: build the path with HostFiles.Path(…) (V9)");
                    }
                }
                SemanticModel model = null;
                foreach (var expr in node.DescendantNodes().Where(n => n is InvocationExpressionSyntax || n is ObjectCreationExpressionSyntax))
                {
                    if (!MayWrite(expr)) { continue; }
                    model ??= compilation.GetSemanticModel(tree);
                    if (!Writes(model, expr)) { continue; }
                    writes++;
                    // (a) the writer list.
                    if (!Writers.Contains(path)) { Report($"CWP123 {At(expr)}: a file write outside the host-file writers (F-23): move it to one or add the file with its reason"); }
                    // (c) the mod folder is not a host folder.
                    var method = expr.Ancestors().FirstOrDefault(a => a is BaseMethodDeclarationSyntax || a is AccessorDeclarationSyntax || a is LocalFunctionStatementSyntax);
                    if (method != null && method.DescendantNodes().OfType<IdentifierNameSyntax>().Any(i => i.Identifier.Text == "ModDir"))
                    {
                        Report($"CWP123 {At(expr)}: writes under Config.ModDir (the mod's folder): host files go under HostFiles.Path(…) (V9)");
                    }
                }
            }
            pending = listed.Count;
            foreach (var line in listed.Distinct()) { Console.WriteLine("  " + line); }
            return writes;
        }

        /// <summary>A cheap syntax filter before the semantic test: a call or creation whose name could be a writer.</summary>
        private static bool MayWrite(SyntaxNode expr)
        {
            if (expr is ObjectCreationExpressionSyntax creation)
            {
                string type = creation.Type.ToString();
                return type.EndsWith("StreamWriter", StringComparison.Ordinal) || type.EndsWith("FileStream", StringComparison.Ordinal);
            }
            var call = (InvocationExpressionSyntax)expr;
            string name = call.Expression is MemberAccessExpressionSyntax m ? m.Name.Identifier.Text : call.Expression.ToString();
            return FileWrites.Contains(name) || DirectoryWrites.Contains(name) || name == "Save";
        }

        /// <summary>The call or creation writes a file (by its symbol).</summary>
        private static bool Writes(SemanticModel model, SyntaxNode expr)
        {
            var symbol = model.GetSymbolInfo(expr).Symbol as IMethodSymbol;
            if (symbol == null) { return false; }
            string type = symbol.ContainingType?.ToDisplayString() ?? "";
            if (expr is ObjectCreationExpressionSyntax) { return type == "System.IO.StreamWriter" || type == "System.IO.FileStream"; }
            if (type == "System.IO.File") { return FileWrites.Contains(symbol.Name); }
            if (type == "System.IO.Directory") { return DirectoryWrites.Contains(symbol.Name); }
            // An XDocument or XElement saved to a path (a string first parameter), not to a stream or writer.
            if (symbol.Name == "Save" && (type == "System.Xml.Linq.XDocument" || type == "System.Xml.Linq.XElement"))
            {
                return symbol.Parameters.Length > 0 && symbol.Parameters[0].Type.SpecialType == SpecialType.System_String;
            }
            return false;
        }
    }
}
