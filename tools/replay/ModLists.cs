// 2.27.0 (M20): which of a player's mods CWP knows, by the mod's own rule (Domain/Mods/ModTable) on its own table
// (CrewWorkPriorities/Integrations). Two ways to ask: the made-up lists of tools/samples/mods.tsv, each with what must be found (a
// renamed upload, a fork under another id, a mod switched off, an empty list), or the mods a game has enabled (its config_player.xml
// and the folder of installed Workshop mods; read only). The one thing it can't see is a program that runs (ModRow.Program).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>inspect.ps1 mods: the samples (exit 1 on a difference), or a real mod list.</summary>
    internal static class ModLists
    {
        public static int Run(string mod, string[] args)
        {
            if (args[0].EndsWith(".tsv", StringComparison.OrdinalIgnoreCase)) { return Samples(mod, args[0]); }
            var mods = Installed(args[0]).ToList();
            var rows = Table(mod, mods, "");
            Console.WriteLine($"MODS enabled={mods.Count}\nfound\t{Found(rows)}\npacks\t{Packs(mod, rows, mods)}\nproblems\t{Problems(rows)}");
            return 0;
        }

        private static int Samples(string mod, string file)
        {
            int n = 0, bad = 0;
            foreach (var cells in File.ReadLines(file).Where(l => l.Length > 0 && l[0] != '#').Skip(1).Select(l => l.Split('\t')))
            {
                var mods = cells[1].Split('|', StringSplitOptions.RemoveEmptyEntries).Select(m => m.Split(';')).Select(f => new SeenMod { Name = f[0], Id = f[1], Dlc = f[2], Version = f[3] }).ToList();
                var rows = Table(mod, mods, cells[2]);
                var got = new[] { Found(rows), Packs(mod, rows, mods), Problems(rows) };
                n++;
                for (int i = 0; i < got.Length; i++)
                {
                    if (got[i] == cells[3 + i].Trim()) { continue; }
                    bad++;
                    Console.WriteLine($"MODS {cells[0]}: {new[] { "found", "packs", "problems" }[i]} '{got[i]}', expected '{cells[3 + i].Trim()}'");
                }
            }
            Console.WriteLine($"MODS lists={n} differ={bad}");
            return bad == 0 ? 0 : 1;
        }

        private static List<ModRow> Table(string mod, List<SeenMod> mods, string off)
        {
            string dir = Path.Combine(mod, "Integrations");
            var rows = Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.Ordinal).Select(d => Path.Combine(d, "integration.xml")).Where(File.Exists)
                .Select(p => ModTable.Read(XDocument.Load(p).Root, false))
                .Concat(XDocument.Load(Path.Combine(dir, "neighbours.xml")).Root.Elements("Integration").Select(e => ModTable.Read(e, true))).ToList();
            foreach (var row in rows)
            {
                row.Found = ModTable.Find(row, mods);
                row.Off = off.Split(',').Contains(row.Key);
            }
            return rows;
        }

        private static string Words(IEnumerable<string> words) => string.Join(",", words.DefaultIfEmpty("-"));

        private static string Found(List<ModRow> rows) => Words(rows.Where(r => r.Found != null).Select(r => r.Key + (r.Off ? "(off)" : "")));

        private static string Problems(List<ModRow> rows) => Words(rows.SelectMany(r => ModTable.ProblemsOf(r).Select(p => $"{r.Key}:{p.Line}")));

        /// <summary>The medicine packs medical.xml gives for these mods, in its order (Foundation/Compatibility/Facts/IntegrationData.cs).</summary>
        private static string Packs(string mod, List<ModRow> rows, List<SeenMod> mods) => Words(XDocument.Load(Path.Combine(mod, "medical.xml")).Root.Elements()
            .SelectMany(e => e.Name.LocalName == "Include" ? XDocument.Load(Path.Combine(mod, (string)e.Attribute("file"))).Root.Elements("Pack") : new[] { e }.Where(p => p.Name.LocalName == "Pack"))
            .Select(p => (string)p.Attribute("mod")).Select(m => ModTable.PackOf(m, rows, mods, out bool whole) == null ? null : whole ? m : m + "(avoid)").Where(m => m != null));

        /// <summary>The packages a game's config_player.xml enables, the core one first.</summary>
        private static IEnumerable<SeenMod> Installed(string config)
        {
            string game = Path.GetDirectoryName(Path.GetFullPath(config));
            foreach (var e in XDocument.Load(config).Descendants().Where(e => e.Name.LocalName is "corepackage" or "package"))
            {
                string path = Path.Combine(game, (string)e.Attribute("path") ?? "");
                if (!File.Exists(path)) { continue; }
                var list = XDocument.Load(path).Root;
                yield return new SeenMod
                {
                    Name = ((string)list.Attribute("name") ?? "").Trim(), Id = (string)list.Attribute("steamworkshopid") ?? "", Dlc = (string)list.Attribute("steamappid") ?? "",
                    Version = (string)list.Attribute("modversion") ?? "", AltNames = ModTable.Words((string)list.Attribute("altnames")),
                };
            }
        }
    }
}
