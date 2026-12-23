using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// Pairs the classification may tear apart: "if (source != madeFrom) { madeFrom = source; table = …; }" with the mark shared
    /// and the table per crew. The second crew's table would never be made, because the mark says it is.
    /// </summary>
    internal static class Beside
    {
        public static List<string> Find(Facts facts, Dictionary<Field, Verdict> verdicts)
        {
            var found = new SortedSet<string>(System.StringComparer.Ordinal);
            var state = new Dictionary<Microsoft.CodeAnalysis.SyntaxTree, List<(Field Field, Reference Reference)>>();
            foreach (var f in facts.Fields.Values.Where(f => verdicts[f].Class is Class.Crew or Class.Entity))
            {
                foreach (var r in f.References.Where(r => !r.Dev && (r.Use & (Use.Write | Use.Mutate)) != 0))
                {
                    if (!state.TryGetValue(r.Node.SyntaxTree, out var list)) { state[r.Node.SyntaxTree] = list = new List<(Field, Reference)>(); }
                    list.Add((f, r));
                }
            }
            foreach (var mark in facts.Fields.Values.Where(f => verdicts[f].Class == Class.Shared && verdicts[f].Kind != "setting" && !Facts.IsCollection(f.Type)))
            {
                foreach (var set in mark.References.Where(r => !r.Dev && r.Use == Use.Write && r.Method != null))
                {
                    var branch = set.Node.Ancestors().OfType<IfStatementSyntax>().FirstOrDefault(i => mark.References.Any(r => r.Node.SyntaxTree == i.SyntaxTree && i.Condition.Span.Contains(r.Node.Span)));
                    if (branch == null || !state.TryGetValue(branch.SyntaxTree, out var near)) { continue; }
                    foreach (var (f, r) in near.Where(n => branch.Statement.Span.Contains(n.Reference.Node.Span))) { found.Add($"{f.Key} is made only when {mark.Key} changes, which every crew shares ({facts.Source.At(r.Node)})"); }
                }
            }
            return found.ToList();
        }
    }
}
