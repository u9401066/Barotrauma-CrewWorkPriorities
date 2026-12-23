using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace CwpCrews
{
    /// <summary>
    /// check compile.rsp tools/crews ratchet.txt repo [since]: the CREWS line of inspect.ps1 check. The table of static fields is
    /// made anew; a crew's state may only move into the CrewState objects, never the other way:
    ///   CWP130  more static fields hold a crew's state than ratchet.txt allows (a ratchet: the number may only fall)
    ///   CWP131  a field that outlives the round without a reason in rounds.txt, or stands in the other object than rounds.txt says
    ///   CWP132  a mark that every crew shares says a crew's own table is made: the second crew's never would be
    ///   CWP133  a CrewState without a slot of its own
    ///   CWP134  something that outlives the round holds on to an object that is made anew each round
    ///   CWP135  a rule or decision for a field that is gone or no longer needs one
    ///   CWP136  a field in a crew's object that is no crew's, by crews.txt or by its uses
    ///   CWP137  a first value that asks for a crew's state, which is the last round's then
    ///   CWP138  a line of a module's Release, Reset or Begin that is needless, lost, or in the wrong one of the three
    /// "since" (a git revision, HEAD when left out) only names the new fields in CWP130's message.
    /// </summary>
    internal static class Check
    {
        public static int Run(string[] args)
        {
            var state = new State(args[0], args[1]);
            var problems = new List<string>();
            void Problem(string code, string where, string what) => problems.Add($"PROBLEM {code} {where} {what}");
            string At(Field f) => $"{f.File}:{f.Line}";

            // CWP130
            var statics = state.Static.ToList();
            int most = Baseline(args[2], "CWP130");
            if (statics.Count > most)
            {
                Problem("CWP130", "tools/ratchet.txt", $"{statics.Count} static fields hold a crew's state, {most} are allowed (the number may only fall). With a second crew aboard each of them would be both crews' at once.");
                var added = Added(args[3], args.Length > 4 ? args[4] : "HEAD", statics);
                foreach (var v in added ?? statics.Take(0)) { problems.Add($"  new: {At(v.Field)} {v.Field.Key} ({v.Why})"); }
                if (added == null) { problems.Add("  (git can't say which are new: compare inspect.ps1 crews fields of both versions)"); }
                problems.Add("  What to do, the first that fits: keep it in an object there is one of per thing (the job, the lease, the objective); put it into its class's CrewState");
                problems.Add("  (git add the change, then \"inspect.ps1 crews convert <Class>\" does it, also for a class that has none yet; one that must outlive the round needs its reason in rounds.txt first); or, when it is the world's, a prefab's or the mod's own and not a crew's,");
                problems.Add("  add a line with the reason to tools/crews/crews.txt (shared, or helper for a scratch buffer). The number in ratchet.txt is only ever lowered, by the integrator.");
                foreach (var guess in statics.Where(v => !v.Crews)) { problems.Add($"  only a guess, so convert leaves it until you say whose it is: {guess.Field.Key} ({guess.Why}). {Convert.Whose}"); }
            }

            // CWP131, CWP135: a field is new each round, or says why it isn't; no line is left over.
            var crew = state.Crew.ToDictionary(v => v.Field.Key);
            foreach (var v in state.Crew.Where(v => v.Field.State.Length > 0 && state.Lasts(v.Field) != state.Decisions.Session(v.Field)))
            {
                Problem("CWP131", At(v.Field), state.Lasts(v.Field)
                    ? $"{v.Field.Key} stands in SessionState: the next round starts with what the last one left in it. When that is meant, say why in tools/crews/rounds.txt (\"session {v.Field.Key} | …\"); else it belongs into CrewState, which is new each round (inspect.ps1 crews convert {v.Field.Outer.Name} moves it)."
                    : $"{v.Field.Key} stands in CrewState, new each round, but tools/crews/rounds.txt says it outlives one: inspect.ps1 crews convert {v.Field.Outer.Name} moves it, or the line goes.");
            }
            foreach (var (field, d) in state.Decisions.All.Where(d => !crew.ContainsKey(d.Key))) { Problem("CWP135", $"tools/crews/rounds.txt:{d.Line}", $"{field} is no crew's field (any more): take it out or name it right."); }
            foreach (var w in state.Decisions.Wrong) { Problem("CWP135", "tools/crews/" + w, ""); }
            foreach (var unused in state.Classifier.Unused) { Problem("CWP135", "tools/crews/crews.txt", $"the rule for {unused} fits no field that changes: take it out or name it right."); }

            // CWP132, CWP134
            foreach (var torn in Beside.Find(state.Facts, state.All.ToDictionary(v => v.Field))) { Problem("CWP132", "tools/crews/crews.txt", $"{torn}: say in crews.txt that both are shared, or keep both per crew."); }
            foreach (var h in Holders.Find(state.Facts, state.Crew.Select(v => v.Field)).Where(h => !state.Lasts(h.Field) && !(h.Holder != null && state.Of(h.Holder).Crews && !state.Lasts(h.Holder))))
            {
                Problem("CWP134", state.Source.At(h.At), $"{h.By} keeps the object of {h.Field.Key} beyond the round, which gets a new one: ask the field each time, or make it \"session\" in tools/crews/rounds.txt.");
            }

            // CWP136
            foreach (var v in state.All.Where(v => v.Field.State.Length > 0 && !v.Crews))
            {
                Problem("CWP136", At(v.Field), $"{v.Field.Key} stands in {v.Field.State}, one per crew, but it is no crew's: {v.Why}. \"inspect.ps1 crews convert {v.Field.Outer.Name}\" makes it a static field again; if it is a crew's after all, say so: {Convert.Whose}.");
            }

            // CWP137
            foreach (var (field, asked, through) in Asks.Find(state))
            {
                Problem("CWP137", $"{state.Source.At(field.Initializer)}", $"the first value of {field.Key} asks {asked.Key}{through}. It is worked out while the new round's objects are made, when a crew's state is still the last round's (and there is none while the mod loads). Set it in the module's Begin, or work it out on the first use.");
            }

            // CWP138
            foreach (var s in state.Statements.Where(s => s.Fault != null))
            {
                Problem("CWP138", state.Source.At(s.Node), $"\"{FirstValue.Short(s.Node.ToString())}\" in {s.Of}, which runs in {s.Phase} when a round starts: {s.Fault}.");
            }

            // CWP133
            var slots = Slots.Read(state.Source);
            foreach (var none in slots.Where(s => s.Slot < 0)) { Problem("CWP133", none.At, $"{none.Name} has no \"public const int Slot = n\"."); }
            foreach (var twice in slots.Where(s => s.Slot >= 0).GroupBy(s => s.Slot).Where(g => g.Count() > 1)) { Problem("CWP133", twice.Last().At, $"{string.Join(" and ", twice.Select(s => s.Name))} have the same slot {twice.Key}: give the newer one the next free number ({slots.Max(s => s.Slot) + 1})."); }

            foreach (var p in problems) { Console.WriteLine(p); }
            Console.WriteLine($"CREWS fields={state.All.Count} a crew's={state.Crew.Count} new each round={state.Crew.Count(v => v.Field.State == "CrewState")} for the session={state.Crew.Count(v => v.Field.State == "SessionState")} static={statics.Count}/{most} problems={problems.Count(p => p.StartsWith("PROBLEM"))}" + (statics.Count < most ? $" (ratchet.txt can go down to {statics.Count})" : ""));
            return problems.Count == 0 ? 0 : 1;
        }

        /// <summary>"CWP130 3038  # …" in tools/ratchet.txt.</summary>
        private static int Baseline(string file, string rule)
        {
            foreach (var line in File.ReadAllLines(file))
            {
                var words = line.Split('#')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 1 && words[0] == rule) { return int.Parse(words[1]); }
            }
            throw new InvalidOperationException($"{rule} has no line in {file}");
        }

        /// <summary>The fields that no changed file had at that revision; null when git can't say.</summary>
        private static List<Verdict> Added(string repo, string since, List<Verdict> statics)
        {
            const string shared = "CrewWorkPriorities/CSharp/Shared/";
            var changed = Git(repo, "diff", "--name-only", "--no-renames", since, "--", shared);
            var untracked = Git(repo, "ls-files", "--others", "--exclude-standard", "--", shared);
            if (changed == null || untracked == null) { return null; }
            var files = (changed + "\n" + untracked).Split('\n').Select(l => l.Trim()).Where(l => l.EndsWith(".cs")).ToHashSet();
            var had = new HashSet<string>();
            foreach (var file in files)
            {
                if (Git(repo, "show", $"{since}:{file}") is not string old) { continue; }
                foreach (var type in CSharpSyntaxTree.ParseText(old, new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: new[] { "SERVER" })).GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
                {
                    string chain = string.Join(".", type.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Reverse().Select(t => t.Identifier.ValueText));
                    foreach (var member in type.Members.Where(m => m.Modifiers.Any(SyntaxKind.StaticKeyword)))
                    {
                        if (member is FieldDeclarationSyntax f) { had.UnionWith(f.Declaration.Variables.Select(v => $"{chain}.{v.Identifier.ValueText}")); }
                        else if (member is PropertyDeclarationSyntax p) { had.Add($"{chain}.{p.Identifier.ValueText}"); }
                    }
                }
            }
            return statics.Where(v => files.Contains(shared + v.Field.File) && !had.Contains(v.Field.Key)).ToList();
        }

        private static string Git(string repo, params string[] arguments)
        {
            try
            {
                var start = new ProcessStartInfo("git") { WorkingDirectory = repo, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
                foreach (var a in arguments) { start.ArgumentList.Add(a); }
                using var git = Process.Start(start);
                git.ErrorDataReceived += (_, _) => { };
                git.BeginErrorReadLine();
                string text = git.StandardOutput.ReadToEnd();
                git.WaitForExit();
                return git.ExitCode == 0 ? text : null;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { return null; }
        }
    }
}
