// 2.22.2 (ADDENDUM §8): the replay runner, the only calibration tool (no test scaffolding). Owner after C0: K2. Each line
// of a recorder file (WorkBoard.Record.cs, <BoardFixes record>) is one board solve's primitives; the runner computes the
// cells again with the mod's own Domain code (ClearingHouse.CellsOf → Value.Cell, ClearingHouse.BidOf) under the given
// weights, solves again (ClearingHouse.SolveLayered, or Solve when the round ran with layers off) and prints the grants
// and the dead letters that differ from the recorded ones, with totals. What it can't recompute it takes as recorded
// (APPROX): the risk terms R, O and C (the game's hazards), the minds' personal term, the travel time.
// Lint R24: Weights.Override is called only here (tools/replay/).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The replay runner's entry point (tools/inspect.ps1 replay).</summary>
    internal static class Runner
    {
        /// <summary>Differences printed at most (the totals count all).</summary>
        private const int PrintMax = 40;

        /// <summary>
        /// replay &lt;file.jsonl&gt; [-Weights &lt;weights.xml&gt;]: 0 when it ran, 2 on a usage error. 2.22.4 (C0, §4.4): replay
        /// machines: the static machine checker (exit 1 on a problem); 2.22.10: replay machines --diagrams &lt;out.json&gt;.
        /// </summary>
        private static int Main(string[] args)
        {
            if (args.Length >= 1 && args[0].Equals("machines", StringComparison.OrdinalIgnoreCase))
            {
                // 2.22.10 (K1, SPEC-2.22.10 §3.13): machines --diagrams <out.json> also writes every spec's document.
                int d = Array.FindIndex(args, a => a.Equals("--diagrams", StringComparison.OrdinalIgnoreCase));
                if (d < 0) { return Machines(null); }
                if (d + 1 >= args.Length)
                {
                    Console.WriteLine("MACHINES usage: replay machines --diagrams <out.json>");
                    return 2;
                }
                return Machines(args[d + 1]);
            }
            // 2.25.2: the balance between the guns and the leaks on written-down situations (Fight.cs).
            if (args.Length >= 1 && args[0].Equals("fight", StringComparison.OrdinalIgnoreCase)) { return Fight.Run(args.Length > 1 ? args[1] : null); }
            // 2.27.0: which of a player's mods the table knows (ModLists.cs).
            if (args.Length > 2 && args[0].Equals("mods", StringComparison.OrdinalIgnoreCase)) { return ModLists.Run(args[1], args.Skip(2).ToArray()); }
            // 2.26.0: old bandages and casts, on the mod's own table (Dressings.cs).
            if (args.Length > 2 && args[0].Equals("dressings", StringComparison.OrdinalIgnoreCase)) { return Dressings.Run(args[1], args[2]); }
            // 2.26: the crew simulator, a tool for tuning (Sim/Sim.cs).
            if (args.Length >= 1 && args[0].Equals("sim", StringComparison.OrdinalIgnoreCase)) { return Sim.Run(args.Skip(1).ToArray()); }
            if (args.Length < 1 || !File.Exists(args[0]))
            {
                Console.WriteLine("REPLAY usage: inspect.ps1 replay <record_*.jsonl> [-Weights <weights.xml>]");
                return 2;
            }
            var weights = Weights.Default;
            int at = Array.FindIndex(args, a => a.Equals("-Weights", StringComparison.OrdinalIgnoreCase));
            if (at >= 0 && at + 1 < args.Length)
            {
                foreach (var w in XDocument.Load(args[at + 1]).Root?.Elements("W") ?? Enumerable.Empty<XElement>())
                {
                    weights = weights.Override((string)w.Attribute("name"), float.Parse((string)w.Attribute("value"), CultureInfo.InvariantCulture));
                }
            }
            int solves = 0, differ = 0, grants = 0, deadRecorded = 0, deadReplayed = 0, printed = 0, bad = 0;
            foreach (string text in File.ReadLines(args[0]))
            {
                if (text.Trim().Length == 0) { continue; }
                JsonDocument doc;
                try { doc = JsonDocument.Parse(text); }
                catch (JsonException) { bad++; continue; }
                using (doc)
                {
                    solves++;
                    List<string> diffs;
                    try { diffs = Replay(doc.RootElement, weights, out int g, out int dr, out int dp); grants += g; deadRecorded += dr; deadReplayed += dp; }
                    catch (Exception e) when (e is KeyNotFoundException || e is InvalidOperationException || e is FormatException)
                    {
                        bad++;
                        continue;
                    }
                    if (diffs.Count > 0) { differ++; }
                    foreach (string d in diffs)
                    {
                        if (printed++ < PrintMax) { Console.WriteLine($"REPLAY t={Num(doc.RootElement, "t"):0.0} {d}"); }
                    }
                }
            }
            Console.WriteLine($"REPLAY solves={solves} differ={differ} grants={grants} deadletters recorded={deadRecorded} replayed={deadReplayed}{(bad > 0 ? $" unreadable={bad}" : "")}");
            return 0;
        }

        /// <summary>One recorded solve again: its grants and dead letters against the recorded ones ("+": only the replay, "-": only the record).</summary>
        private static List<string> Replay(JsonElement r, Weights w, out int grantCount, out int deadRecorded, out int deadReplayed)
        {
            double now = Num(r, "t");
            bool lives = Bool(r, "lives"), layered = Bool(r, "layers");
            var offers = new List<WorkOffer>();
            var stakes = new Dictionary<WorkKey, Stake>();
            var lost = new Dictionary<WorkKey, bool>();
            var on = new Dictionary<WorkKey, bool>();
            foreach (var o in r.GetProperty("offers").EnumerateArray())
            {
                var key = Key(o.GetProperty("k"));
                var s = o.GetProperty("stake");
                var stake = new Stake((Layer)Int(s, "layer"), (float)Num(s, "S"), (float)Num(s, "q"), (float)Num(s, "d"), (float)Num(s, "prev"), (float)Num(s, "pts"), default, Bool(s, "explicit"));
                offers.Add(new WorkOffer(key, Str(o, "label"), Str(o, "src"), (float)Num(o, "v"), (float)Num(o, "clock"), Int(o, "site"), (WorkClass)Int(o, "cls"),
                    (WorkNeeds)Int(o, "needs"), (Continuity)Int(o, "cont"), Int(o, "pin"), Int(o, "hands"), (float)Num(o, "ttl"), Bool(o, "hard"), Bool(o, "floor"), false, stake));
                stakes[key] = stake;
                lost[key] = Bool(o, "lost");
                on[key] = Bool(o, "on");
            }
            var rows = r.GetProperty("rows").EnumerateArray().Select(m => new MemberRow(Int(m, "id"), Bool(m, "player"), 0, 0f, 0f, (MemberFitness)Int(m, "fit"),
                (MemberAvail)Int(m, "avail"), 0f, 0f, 0f, 0f, true, false, false)).ToList();
            var leases = r.GetProperty("leases").EnumerateArray().Select(l => new LeaseRow(Key(l.GetProperty("k")), Int(l, "m"), (WorkClass)Int(l, "c"), (LeaseHold)Int(l, "h"),
                (LeaseState)Int(l, "s"), Num(l, "g"), Num(l, "b"), (float)Num(l, "w"), Int(l, "th"), (float)Num(l, "le"))).ToList();
            var declined = new Dictionary<WorkKey, double>();
            foreach (var d in r.GetProperty("declined").EnumerateArray()) { declined[Key(d.GetProperty("k"))] = Num(d, "since"); }
            var graced = new HashSet<WorkKey>(r.GetProperty("graced").EnumerateArray().Select(Key));
            var bids = new List<BidRow>();
            var layerOf = new Dictionary<WorkKey, Layer>();
            var cells = r.GetProperty("cells").EnumerateArray().ToList();
            var into = new List<CellTerms>();
            foreach (var offer in offers)
            {
                var mine = cells.Where(c => Key(c.GetProperty("k")).Equals(offer.Key)).ToList();
                var appraisals = mine.Select(Appraisal).ToList();
                var stake = stakes[offer.Key];
                if (!lives)
                {
                    layerOf[offer.Key] = stake.Layer;
                    foreach (var c in mine) { bids.Add(new BidRow(Int(c, "m"), offer.Key, (float)Num(c, "neutral"), (float)Num(c, "personal"), 0, Bool(c, "declined"), Bool(c, "vol"))); }
                    continue;
                }
                var layer = ClearingHouse.CellsOf(offer, stake, appraisals, lost[offer.Key], w, into);
                layerOf[offer.Key] = layer;
                for (int i = 0; i < mine.Count; i++)
                {
                    var cell = into[i];
                    if (cell.Block != null || float.IsNegativeInfinity(cell.Total)) { continue; }
                    // APPROX: the minds' term as recorded (the game computes it from the cell's total).
                    cell.Personal = layer == Layer.Rest ? (float)Num(mine[i], "personal") : 0f;
                    cell.Total += cell.Personal;
                    var bid = ClearingHouse.BidOf(Int(mine[i], "m"), offer.Key, cell, Bool(mine[i], "declined"), Bool(mine[i], "vol"), "");
                    // As the game with layers off: a lives cell in the base's one matrix is converted to points.
                    if (!layered && layer != Layer.Rest) { bid = new BidRow(bid.MemberId, bid.Key, bid.Neutral * w.PointsPerLife, 0f, 0, bid.Declined, bid.Volunteer); }
                    bids.Add(bid);
                }
            }
            var plan = layered
                ? ClearingHouse.SolveLayered(offers, layerOf, rows, bids, leases, now, declined, w, graced, lives)
                : ClearingHouse.Solve(offers, rows, bids, leases, now, declined, graced);
            var replayed = new HashSet<(int, WorkKey)>(plan.Grants.Select(g => (g.MemberId, g.Key)));
            var recorded = new HashSet<(int, WorkKey)>(r.GetProperty("grants").EnumerateArray().Select(g => (Int(g, "m"), Key(g.GetProperty("k")))));
            grantCount = recorded.Count;
            var diffs = new List<string>();
            foreach (var g in replayed.Except(recorded)) { diffs.Add($"+grant {g.Item1}@{g.Item2} ({layerOf.GetValueOrDefault(g.Item2)})"); }
            foreach (var g in recorded.Except(replayed)) { diffs.Add($"-grant {g.Item1}@{g.Item2} ({layerOf.GetValueOrDefault(g.Item2)})"); }
            // Dead letters as the board finds them, without the reasons: a Life or Ship offer of a kind the board decides,
            // with a clock, neither granted nor held.
            var held = new HashSet<WorkKey>(leases.Select(l => l.Key));
            var granted = new HashSet<WorkKey>(plan.Grants.Select(g => g.Key));
            var dead = new HashSet<WorkKey>(offers.Where(o => on[o.Key] && o.HasClock && layerOf.GetValueOrDefault(o.Key, Layer.Rest) != Layer.Rest
                && !granted.Contains(o.Key) && !held.Contains(o.Key)).Select(o => o.Key));
            var deadThen = new HashSet<WorkKey>(r.GetProperty("dead").EnumerateArray().Select(Key));
            deadRecorded = deadThen.Count;
            deadReplayed = dead.Count;
            foreach (var k in dead.Except(deadThen)) { diffs.Add($"+dead {k}"); }
            foreach (var k in deadThen.Except(dead)) { diffs.Add($"-dead {k}"); }
            return diffs;
        }

        /// <summary>A recorded cell's appraisal (the primitives as the game appraised them).</summary>
        private static Appraisal Appraisal(JsonElement c)
        {
            var p = c.GetProperty("parts").EnumerateArray().Select(Num).ToArray();
            var parts = new RiskParts((float)p[0], (float)p[1], (float)p[2], (float)p[3], (float)p[4], (float)p[5], (float)p[6]);
            string block = c.GetProperty("block").ValueKind == JsonValueKind.Null ? null : Str(c, "block");
            return new Appraisal((float)Num(c, "tau"), Bool(c, "exact"), (float)Num(c, "r"), parts, (float)Num(c, "o"), (float)Num(c, "c"), Int(c, "pick"), block);
        }

        /// <summary>A key from [kind, target, sub].</summary>
        private static WorkKey Key(JsonElement k) => new WorkKey((WorkKind)k[0].GetInt32(), k[1].GetInt32(), k[2].GetInt32());

        /// <summary>A number property ("NaN", "Infinity", "-Infinity" as written by the recorder).</summary>
        private static double Num(JsonElement e, string name) => Num(e.GetProperty(name));

        /// <summary>A number, or one of the recorder's non-finite strings.</summary>
        private static double Num(JsonElement v) => v.ValueKind == JsonValueKind.String
            ? double.Parse(v.GetString() ?? "NaN", NumberStyles.Float, CultureInfo.InvariantCulture)
            : v.GetDouble();

        /// <summary>An integer property.</summary>
        private static int Int(JsonElement e, string name) => e.GetProperty(name).GetInt32();

        /// <summary>A boolean property.</summary>
        private static bool Bool(JsonElement e, string name) => e.GetProperty(name).GetBoolean();

        /// <summary>A string property.</summary>
        private static string Str(JsonElement e, string name) => e.GetProperty(name).GetString() ?? "";

        /// <summary>
        /// 2.22.4 (C0, §4.4): validates every spec of MachineCatalog.All() and prints one problem line each, then
        /// "MACHINES specs=N states=S edges=E ignored=I problems=P"; 0 when none, 1 otherwise (check-all fails on it).
        /// 2.22.10 (K1, §3.13): with <paramref name="diagrams"/>, also writes every spec's MachineDoc (states, edges, the Mermaid
        /// stateDiagram-v2) as one JSON array there, for tools/docgen.py's docs/generated/MACHINES.md, and says so on the line.
        /// </summary>
        private static int Machines(string diagrams)
        {
            int specs = 0, states = 0, edges = 0, ignored = 0, problems = 0;
            var docs = new List<MachineDoc>();
            foreach (var spec in MachineCatalog.All())
            {
                specs++;
                states += spec.States;
                edges += spec.Edges;
                ignored += spec.Ignored;
                string problem;
                try { problem = spec.Validate(); }
                catch (Exception e) { problem = $"{e.GetType().Name}: {e.Message}"; }
                if (diagrams != null) { docs.Add(spec.Doc()); }
                if (string.IsNullOrEmpty(problem)) { continue; }
                problems++;
                Console.WriteLine($"MACHINE {spec.Name}: {problem}");
            }
            string written = "";
            if (diagrams != null)
            {
                string folder = Path.GetDirectoryName(Path.GetFullPath(diagrams));
                if (!string.IsNullOrEmpty(folder)) { Directory.CreateDirectory(folder); }
                var options = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
                File.WriteAllText(diagrams, JsonSerializer.Serialize(docs, options) + "\n", new System.Text.UTF8Encoding(false));
                written = $" diagrams={docs.Count} -> {diagrams}";
            }
            Console.WriteLine($"MACHINES specs={specs} states={states} edges={edges} ignored={ignored} problems={problems}{written}");
            return problems == 0 ? 0 : 1;
        }
    }
}
