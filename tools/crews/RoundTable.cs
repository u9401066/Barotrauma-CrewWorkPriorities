using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CwpCrews
{
    /// <summary>
    /// rounds compile.rsp tools/crews out-folder: what a round's start makes of every crew's field (rounds.tsv: a new object, what
    /// a Begin puts into it, what outlives the round and why, and what the steps do to that) and what each step does, line by line
    /// (lines.tsv). "dirty" then asks the build the same.
    /// </summary>
    internal static class RoundTable
    {
        public static int Run(string[] args)
        {
            var state = new State(args[0], args[1]);
            var rounds = state.Rounds;
            var source = state.Source;
            var fields = new List<string> { "field\tlives\tafter the start\ttype\tfirst value\tby\twhat\twhy it lives on\tfile" };
            foreach (var v in state.Crew)
            {
                var (after, by) = rounds.Final(v.Field, !state.Lasts(v.Field));
                fields.Add(string.Join("\t", v.Field.Key, state.Lasts(v.Field) ? "session" : "round", after.ToString().ToLowerInvariant(), v.Field.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), FirstValue.Words(v.Field),
                    by == null ? "" : source.At(by.At), by == null ? "" : by is Effect e ? e.Words : ((Work)by).Words, state.Decisions.Of(v.Field)?.Why, $"{v.Field.File}:{v.Field.Line}"));
            }
            var statements = state.Statements;
            var lines = new List<string> { "step\tof\twhat\tdoes\tstatement\tfault" };
            lines.AddRange(statements.Select(s => string.Join("\t", s.Phase, s.Of, source.At(s.Node), s.Does, FirstValue.Short(s.Node.ToString()), s.Fault)));
            Directory.CreateDirectory(args[2]);
            File.WriteAllLines(Path.Combine(args[2], "rounds.tsv"), fields, new UTF8Encoding(false));
            File.WriteAllLines(Path.Combine(args[2], "lines.tsv"), lines, new UTF8Encoding(false));

            foreach (var root in rounds.Roots) { Console.WriteLine($"{root.Phase} 「{root.Module}」 {source.At(root.Given)} {FirstValue.Short(root.Given.ToString())}"); }
            foreach (var h in Holders.Find(state)) { Console.WriteLine($"held elsewhere: {h.Field.Key} by {h.By} ({source.At(h.At)}){(h.Beyond ? ", which outlives the round" : "")}"); }
            var afters = state.Crew.GroupBy(v => rounds.Final(v.Field, !state.Lasts(v.Field)).After).ToDictionary(g => g.Key, g => g.Count());
            Console.WriteLine($"ROUNDS fields={state.Crew.Count} {string.Join(" ", Enum.GetValues<After>().Select(a => $"{a.ToString().ToLowerInvariant()}={afters.GetValueOrDefault(a)}"))} steps: {string.Join(" ", rounds.Roots.GroupBy(r => r.Phase).Select(g => $"{g.Key}={g.Count()}"))} lines={statements.Count} at fault={statements.Count(s => s.Fault != null)}");
            return 0;
        }
    }
}
