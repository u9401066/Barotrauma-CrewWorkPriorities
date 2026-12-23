using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CwpCrews
{
    /// <summary>
    /// resets compile.rsp tools/crews out-folder: what the round's resets do, proven field by field (resets.tsv) and line by line
    /// (lines.tsv), and what that means when a new round makes new state objects: which lines go, which stay and on which side of
    /// the new objects (or both, then a person looks), and which fields need a decision (rounds.txt).
    /// </summary>
    internal static class Resets
    {
        public static int Run(string[] args)
        {
            var state = new State(args[0], args[1]);
            var rounds = state.Rounds;
            var source = state.Source;
            var fields = new List<string> { "field\tafter the resets\tlives\ttype\tfirst value\tby\twhat\tthen\tdecided\tfile" };
            foreach (var v in state.Crew)
            {
                var (after, by) = rounds.Final(v.Field);
                var decision = state.Decisions.Of(v.Field);
                fields.Add(string.Join("\t", v.Field.Key, Words(after), state.Lives(v.Field), v.Field.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), FirstValue.Words(v.Field),
                    by == null ? "" : source.At(by.At), after == After.Late ? rounds.LateAt(v.Field) : by?.Words, rounds.Then(v.Field), decision?.Why, $"{v.Field.File}:{v.Field.Line}"));
            }
            // A scratch buffer stays where it is, but every use empties it first: the reset needn't.
            var renewed = state.All.Where(v => v.Crews ? !state.Decisions.Session(v.Field) : v.Kind == "scratch").Select(v => v.Field).ToHashSet();
            // Only the resets that have to do with a crew: the log's, the measuring's and the world's own stay as they are.
            var crew = state.Crew.Select(v => v.Field).ToHashSet();
            var statements = rounds.Statements(renewed.Contains).GroupBy(s => s.Of).Where(g => g.Any(s => s.Fields.Any(crew.Contains))).SelectMany(g => g).ToList();
            var also = rounds.AlsoCalled();
            var lines = new List<string> { "reset\tline\twhat\twhy\tstatement" };
            lines.AddRange(statements.Select(s => string.Join("\t", s.Of, s.Line.ToString().ToLowerInvariant(), source.At(s.Node), s.Why, FirstValue.Short(s.Node.ToString()))));
            Directory.CreateDirectory(args[2]);
            File.WriteAllLines(Path.Combine(args[2], "resets.tsv"), fields, new UTF8Encoding(false));
            File.WriteAllLines(Path.Combine(args[2], "lines.tsv"), lines, new UTF8Encoding(false));

            foreach (var g in statements.Where(s => s.Line != Rounds.Line.Goes).GroupBy(s => s.Of)) { Console.WriteLine($"stays {g.Key}: " + string.Join("; ", g.Select(s => $"[{s.Line.ToString().ToLowerInvariant()}] {Source.Line(s.Node)} {s.Why}"))); }
            foreach (var (m, by) in also.Where(p => statements.Any(s => s.Of == $"{Source.Chain(p.Key.ContainingType)}.{p.Key.Name}")).OrderBy(p => $"{p.Key.ContainingType.Name}.{p.Key.Name}", StringComparer.Ordinal)) { Console.WriteLine($"also called while playing: {m.ContainingType.Name}.{m.Name} by {by}"); }
            foreach (var h in Holders.Find(state.Facts, state.Crew.Select(v => v.Field))) { Console.WriteLine($"held elsewhere: {h.Field.Key} by {h.By} ({source.At(h.At)})"); }
            foreach (var v in state.Crew.Where(v => rounds.Doubt(v.Field) != null)) { Console.WriteLine($"doubt: {v.Field.Key}: {rounds.Doubt(v.Field)}"); }

            var afters = state.Crew.GroupBy(v => rounds.Final(v.Field).After).ToDictionary(g => g.Key, g => g.Count());
            var bodies = statements.GroupBy(s => s.Of).ToList();
            Console.WriteLine($"LINES of a crew's round resets: methods={bodies.Count} (all lines go: {bodies.Count(g => g.All(s => s.Line == Rounds.Line.Goes))}) lines={statements.Count} go={statements.Count(s => s.Line == Rounds.Line.Goes)} stay before={statements.Count(s => s.Line == Rounds.Line.Before)} after={statements.Count(s => s.Line == Rounds.Line.After)} both={statements.Count(s => s.Line == Rounds.Line.Both)}");
            Console.WriteLine($"RESETS fields={state.Crew.Count} {string.Join(" ", Enum.GetValues<After>().Select(a => $"{Words(a)}={afters.GetValueOrDefault(a)}"))} decided round={state.Decisions.All.Count(d => !d.Value.Session)} session={state.Decisions.All.Count(d => d.Value.Session)}");
            return 0;
        }

        public static string Words(After after) => after switch { After.First => "first", After.Late => "late", After.Set => "set", After.Sometimes => "sometimes", _ => "untouched" };
    }
}
