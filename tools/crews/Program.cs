using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CwpCrews
{
    /// <summary>2.26.0: from one crew to several (tools/README.md, "The crews tool"). Each command is described in its class's summary.</summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            switch (args.Length > 0 ? args[0] : "")
            {
                case "check": return Check.Run(args[1..]);
                case "fields": return Table(args[1..]);
                case "rounds": return RoundTable.Run(args[1..]);
                case "convert": return Convert.Run(args[1..]);
                case "restore": return Restore.Run(args[1..]);
                case "waits": return Waits.Run(args[1..]);
                case "start": return Start.Run(args[1..]);
                case "dirty": return Start.Dirty(args[1..]);
                case "cost": return Cost.Run(args[1..]);
                case "lookups": return Lookups.Run(args[1..]);
                default:
                    Console.WriteLine("commands: check, fields, rounds, convert, restore, waits, start, dirty, cost, lookups (run through inspect.ps1 crews)");
                    return 2;
            }
        }

        /// <summary>fields compile.rsp tools/crews out.tsv: the class of every static field, with the reason.</summary>
        private static int Table(string[] args)
        {
            var state = new State(args[0], args[1]);
            var all = state.All;
            var lines = new List<string> { "class\tkind\tsure\tround\tfield\ttype\treadonly\tuses\tin\tfile\twhy" };
            lines.AddRange(all.Select(v => string.Join("\t", v.Class, v.Kind, v.Sure, v.Life, v.Field.Key,
                v.Field.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), v.Field.Once ? "ro" : "", v.Field.References.Count, v.Field.State, $"{v.Field.File}:{v.Field.Line}", v.Why)));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[2])));
            File.WriteAllLines(args[2], lines, new UTF8Encoding(false));
            foreach (var g in all.GroupBy(v => v.Class).OrderBy(g => g.Key))
            {
                Console.WriteLine($"{g.Key,-7} {g.Count(),5}  " + string.Join(", ", g.GroupBy(v => v.Kind).OrderByDescending(k => k.Count()).ThenBy(k => k.Key).Select(k => $"{k.Key} {k.Count()}")));
            }
            Console.WriteLine("sure    " + string.Join(", ", all.GroupBy(v => v.Sure).OrderByDescending(g => g.Key).Select(g => $"{g.Key}: {g.Count()}")));
            foreach (var g in state.Crew.GroupBy(v => v.Field.Area).OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
            {
                Console.WriteLine($"  {g.Key,-14} crew {g.Count(v => v.Class == Class.Crew),4}  entity {g.Count(v => v.Class == Class.Entity),4}  in CrewState {g.Count(v => v.Field.State.Length > 0),4}");
            }
            // Filled once at start-up, for the crew there is then: a second crew would miss it.
            foreach (var v in state.Crew.Where(v => v.Field.References.Any(r => !r.Dev && r.Method != null && r.Method.MethodKind != MethodKind.StaticConstructor && state.Facts.Wires.Contains(r.Method) && (r.Use & (Use.Write | Use.Mutate)) != 0)))
            {
                Console.WriteLine($"set at start-up, a second crew would miss it: {v.Field.Key} ({v.Field.File}:{v.Field.Line})");
            }
            Console.WriteLine($"FIELDS all={all.Count} crew={all.Count(v => v.Class == Class.Crew)} entity={all.Count(v => v.Class == Class.Entity)} shared={all.Count(v => v.Class == Class.Shared)} helper={all.Count(v => v.Class == Class.Helper)}");
            return 0;
        }
    }
}
