// 2.27.0 (M20): what CWP knows about other mods is one table, a row per mod (Integrations/<Mod>/integration.xml, and
// Integrations/neighbours.xml for mods CWP only has a word of warning about). How a row finds its mod is here, on plain values: the
// Workshop id first (a renamed upload keeps it), then the DLC's app id, then a name. Pure: the enabled packages are given
// (Foundation/Compatibility/Facts/Mods.cs reads them), and tools can ask the same questions of a mod list on disk.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One enabled package: its name (and earlier names it lists), Workshop id, DLC app id and version ("" for none).</summary>
    internal class SeenMod
    {
        /// <summary>The package's name as enabled, its Workshop id, its DLC app id and its version.</summary>
        public string Name = "", Id = "", Dlc = "", Version = "";
        /// <summary>Earlier names the package itself lists (filelist.xml altnames).</summary>
        public string[] AltNames = Array.Empty<string>();

        /// <summary>The word is the package's name, one of its earlier names, or its Workshop id.</summary>
        public bool Is(string word) => word.Length > 0 && (Same(Name, word) || AltNames.Any(n => Same(n, word)) || Id == word);

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Something known to go wrong with a mod: the line that says it, and the last version it is true for ("": every version).</summary>
    internal readonly struct ModProblem
    {
        /// <summary>The line's id ("mods.flood").</summary>
        public readonly string Line;
        /// <summary>The last version it happens in ("" for every one): the line goes away when the author has fixed it.</summary>
        public readonly string UpTo;

        public ModProblem(string line, string upTo)
        {
            Line = line ?? "";
            UpTo = upTo ?? "";
        }
    }

    /// <summary>One row of the table: how the mod is found, what CWP does with it, what is known to go wrong; and what was found this time.</summary>
    internal sealed class ModRow
    {
        /// <summary>The row's name in the settings and in the medicine packs ("ekmods"), and the mod's own name.</summary>
        public string Key = "", Name = "";
        /// <summary>The Workshop ids and the package names the mod is found by.</summary>
        public string[] Workshop = Array.Empty<string>(), Packages = Array.Empty<string>();
        /// <summary>The DLC's Steam app id, and the program the mod can't do without ("" for none).</summary>
        public string Dlc = "", Program = "";
        /// <summary>What CWP gets from the mod or does for it (a capability's name, "medicine", "roles"…). Empty: CWP only recognises it.</summary>
        public string[] Gives = Array.Empty<string>();
        /// <summary>Afflictions carried by this package's sonar pulses.</summary>
        public string[] PingEffects = Array.Empty<string>();
        /// <summary>What the mod's own program brings, and its whole medicine pack, stay when the player switches the row off.</summary>
        public bool Keeps;
        /// <summary>The version CWP's data was read from ("" when none was noted).</summary>
        public string Tested = "";
        /// <summary>What is known to go wrong with it.</summary>
        public List<ModProblem> Problems = new List<ModProblem>();
        /// <summary>Only a word of warning: not a mod CWP does anything for.</summary>
        public bool Neighbour;

        /// <summary>The enabled package this row is (null: not enabled).</summary>
        public SeenMod Found;
        /// <summary>The player switched it off.</summary>
        public bool Off;

        /// <summary>There is something to switch.</summary>
        public bool HasSwitch => Gives.Length > 0;
        /// <summary>Enabled and not switched off.</summary>
        public bool On => Found != null && !Off;

        /// <summary>CWP gets this from the mod, or does it for it.</summary>
        public bool Does(string what) => Gives.Contains(what, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The questions the table answers.</summary>
    internal static class ModTable
    {
        /// <summary>A row's key as written.</summary>
        internal static string KeyOf(XElement e) => ((string)e.Attribute("key") ?? "").Trim().ToLowerInvariant();

        /// <summary>One &lt;Integration&gt; element as a row (the attributes are explained in Integrations/neighbours.xml).</summary>
        internal static ModRow Read(XElement e, bool neighbour)
        {
            string Text(string name) => ((string)e.Attribute(name) ?? "").Trim();
            return new ModRow
            {
                Key = KeyOf(e), Name = Text("name"), Workshop = Words(Text("workshop")), Packages = Words(Text("packages")),
                Dlc = Text("dlc"), Program = Text("program"), Gives = Words(Text("gives")), Keeps = Text("keeps") == "true", Tested = Text("tested"),
                PingEffects = Words(Text("pingeffects")),
                Problems = e.Elements("Problem").Select(p => new ModProblem((string)p.Attribute("line"), (string)p.Attribute("upto"))).ToList(), Neighbour = neighbour,
            };
        }

        /// <summary>The enabled package a row means: by Workshop id, else by DLC app id, else by name; null when it isn't enabled.</summary>
        internal static SeenMod Find(ModRow row, IReadOnlyList<SeenMod> mods) =>
            mods.FirstOrDefault(m => m.Id.Length > 0 && row.Workshop.Contains(m.Id)) ??
            mods.FirstOrDefault(m => row.Dlc.Length > 0 && m.Dlc == row.Dlc) ??
            mods.FirstOrDefault(m => row.Packages.Any(name => name.Length > 0 && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase))) ??
            mods.FirstOrDefault(m => row.Packages.Any(m.Is));

        /// <summary>The row a word in a data file means: its key, one of its names or one of its ids; null when no row is meant.</summary>
        internal static ModRow Named(IReadOnlyList<ModRow> rows, string word) => rows.FirstOrDefault(r =>
            r.Key.Equals(word, StringComparison.OrdinalIgnoreCase) || r.Packages.Contains(word, StringComparer.OrdinalIgnoreCase) || r.Workshop.Contains(word));

        /// <summary>One of the comma-separated mods is enabled, each a row of the table or any other package by its name or id.</summary>
        internal static bool Enabled(string words, IReadOnlyList<ModRow> rows, IReadOnlyList<SeenMod> mods) =>
            Words(words).Any(w => Named(rows, w)?.Found != null || mods.Any(m => m.Is(w)));

        /// <summary>
        /// The enabled mod a medicine pack belongs to (its mod="…" names it as above), as its package is named; null when none is
        /// enabled. Not <paramref name="whole"/>: the player switched the mod off and the pack isn't one that stays
        /// (<see cref="ModRow.Keeps"/>), so only what must never be used on a patient counts of it.
        /// </summary>
        internal static string PackOf(string words, IReadOnlyList<ModRow> rows, IReadOnlyList<SeenMod> mods, out bool whole)
        {
            string off = null;
            whole = true;
            foreach (string word in Words(words))
            {
                var row = Named(rows, word);
                if (row?.Found == null)
                {
                    if (mods.FirstOrDefault(m => m.Is(word)) is SeenMod mod) { return mod.Name; }
                    continue;
                }
                if (row.On || row.Keeps) { return row.Found.Name; }
                off ??= row.Found.Name;
            }
            whole = off == null;
            return off;
        }

        /// <summary>The problems a found mod has in the version that is enabled.</summary>
        internal static IEnumerable<ModProblem> ProblemsOf(ModRow row) =>
            row.Found == null ? Enumerable.Empty<ModProblem>() : row.Problems.Where(p => p.UpTo.Length == 0 || !Newer(row.Found.Version, p.UpTo));

        /// <summary>A version is newer than another: number by number, a suffix such as "h1" ignored.</summary>
        internal static bool Newer(string version, string than)
        {
            int[] Parts(string v) => (v ?? "").Split('.').Select(p => int.TryParse(new string(p.TakeWhile(char.IsDigit).ToArray()), out int n) ? n : 0).ToArray();
            int[] a = Parts(version), b = Parts(than);
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
                if (x != y) { return x > y; }
            }
            return false;
        }

        /// <summary>A comma list, trimmed, empties dropped.</summary>
        internal static string[] Words(string list) => (list ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
