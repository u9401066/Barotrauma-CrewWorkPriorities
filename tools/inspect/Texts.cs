using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CwpInspect
{
    /// <summary>
    /// texts server.rsp client.rsp|- out.tsv (2.24.0): every Traditional Chinese text of the source that reaches a player,
    /// read from the compiler's model. It starts where text leaves the mod (Speech.Say/SayTo/Ack, the chat sends, the values of
    /// Lines.Get and Worded.Line; Log.*, Journal.Problem, Audit.Note, ModLog.Report) and follows the text back through locals,
    /// parameters (to every caller's argument), fields, properties, returns, conditionals, joins and builders to the literals.
    /// One row a template: key, kinds (say, problem, key, detail) each with its distance, area (the source's top folder), file:line, the template with
    /// "[0]" for each value, and the values' expressions. The key is Phrase.Key's FNV-1a over the template without its
    /// "[CWP tag] " (Foundation/Languages/Phrase.cs). An over-approximation: a text that only might be shown is listed too.
    /// Dev/ is left out. tools/texts.py turns the list into Texts/ files and the check.
    /// </summary>
    internal static partial class Texts
    {
        /// <summary>One template found: where, for what, and its values' expressions.</summary>
        private sealed class Found
        {
            public string Template;
            public string Area;
            public string Where;
            public string Holes;
            /// <summary>Each kind of line it is in, with its distance: how many symbols lie between the literal and the call that shows it.</summary>
            public readonly SortedDictionary<string, int> Kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        }

        /// <summary>The templates by key.</summary>
        private static readonly SortedDictionary<string, Found> found = new SortedDictionary<string, Found>(StringComparer.Ordinal);
        /// <summary>Two different templates with one key: the key is too short for them (none known).</summary>
        private static int collisions;

        /// <summary>Runs the extraction and writes the list; 0 when done, 1 on a key collision, 2 on bad arguments.</summary>
        public static int Run(string[] args)
        {
            if (args.Length < 3) { Console.WriteLine("texts server.rsp client.rsp|- out.tsv"); return 2; }
            foreach (var rsp in args.Take(2).Where(a => a != "-" && File.Exists(a))) { new Flow(rsp).Walk(); }
            var sb = new StringBuilder();
            foreach (var pair in found)
            {
                var f = pair.Value;
                sb.Append(pair.Key).Append('\t').Append(string.Join(",", f.Kinds.Select(k => $"{k.Key}:{k.Value}"))).Append('\t').Append(f.Area).Append('\t').Append(f.Where).Append('\t')
                    .Append(Escape(f.Template)).Append('\t').Append(Escape(f.Holes)).Append('\n');
            }
            File.WriteAllText(args[2], sb.ToString(), new UTF8Encoding(false));
            string Count(string kind) => $"{kind}={found.Values.Count(f => f.Kinds.ContainsKey(kind))}";
            Console.WriteLine($"TEXTLIST templates={found.Count} {Count("say")} {Count("problem")} {Count("key")} {Count("detail")} collisions={collisions} -> {args[2]}");
            return collisions == 0 ? 0 : 1;
        }

        /// <summary>One line of the list: tabs, newlines and backslashes written as escapes.</summary>
        private static string Escape(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "").Replace("\n", "\\n");

        /// <summary>Records a template (its tag taken off) when it has an ideograph.</summary>
        private static void Record(string template, string holes, string area, string where, string kind, int depth)
        {
            template = Untagged(template);
            if (!template.Any(c => (c >= '\u3400' && c <= '\u9FFF') || (c >= '\uF900' && c <= '\uFAFF'))) { return; }
            string key = Key(template);
            if (!found.TryGetValue(key, out var f)) { found[key] = f = new Found { Template = template, Area = area, Where = where, Holes = holes }; }
            else if (f.Template != template)
            {
                collisions++;
                Console.WriteLine($"TEXTLIST collision {key}: \"{f.Template}\" and \"{template}\"");
            }
            // The place named is the first in order, not the first met: the files of texts then don't change by themselves.
            if (string.CompareOrdinal(where, f.Where) < 0)
            {
                f.Where = where;
                f.Area = area;
                f.Holes = holes;
            }
            if (!f.Kinds.TryGetValue(kind, out int least) || depth < least) { f.Kinds[kind] = depth; }
        }

        /// <summary>The template without its "[CWP tag] " (the same rule as Phrase.TagLength).</summary>
        private static string Untagged(string t)
        {
            if (!t.StartsWith("[CWP", StringComparison.Ordinal)) { return t; }
            int end = t.IndexOf("] ", StringComparison.Ordinal);
            return end > 0 && end <= 24 ? t.Substring(end + 2) : t;
        }

        /// <summary>FNV-1a, 32 bits, over the UTF-16 units (the same as Phrase.Key).</summary>
        private static string Key(string template)
        {
            uint h = 2166136261;
            foreach (char c in template)
            {
                h = (h ^ (byte)c) * 16777619;
                h = (h ^ (byte)(c >> 8)) * 16777619;
            }
            return h.ToString("x8");
        }
    }
}
