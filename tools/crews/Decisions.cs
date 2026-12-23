using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// rounds.txt: what a person decided about the fields the round's resets don't surely set back. "round" (a new object at
    /// every round start) or "session" (one object from load to unload), each with its reason.
    /// </summary>
    internal sealed class Decisions
    {
        internal sealed class Decision { public bool Session; public string Why; public int Line; }

        private readonly Dictionary<string, Decision> by = new Dictionary<string, Decision>(StringComparer.Ordinal);
        /// <summary>Lines that can't be read, or a field decided twice.</summary>
        public readonly List<string> Wrong = new List<string>();

        public Decisions(string file)
        {
            int n = 0;
            foreach (var raw in File.ReadAllLines(file))
            {
                n++;
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') { continue; }
                var halves = line.Split('|', 2);
                var words = halves[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length < 2 || words[0] is not ("round" or "session") || halves.Length < 2 || halves[1].Trim().Length == 0)
                {
                    Wrong.Add($"rounds.txt:{n}: not \"round|session <Type.field> … | why\"");
                    continue;
                }
                foreach (var field in words.Skip(1))
                {
                    if (!by.TryAdd(field, new Decision { Session = words[0] == "session", Why = halves[1].Trim(), Line = n })) { Wrong.Add($"rounds.txt:{n}: {field} is decided at line {by[field].Line} already"); }
                }
            }
        }

        public IEnumerable<KeyValuePair<string, Decision>> All => by;

        public Decision Of(Field field) => by.TryGetValue(field.Key, out var d) ? d : null;

        /// <summary>One object from load to unload; else the field is new each round.</summary>
        public bool Session(Field field) => Of(field)?.Session ?? false;
    }
}
