// 2.27.0 (M20): the one place that asks the game which packages are enabled (lint R46). Before, five did, and the medicine packs went
// by the name alone, so a renamed upload had its program known and its medicine not. One snapshot per settings load and per round
// start, the table's rows found in it once; whoever wants to know asks here.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One enabled package with the game's own object.</summary>
    internal sealed class EnabledMod : SeenMod
    {
        /// <summary>The game's package.</summary>
        public ContentPackage Package;
    }

    /// <summary>The player's mods: the enabled packages of this load, and the table of the mods CWP knows with what was found of them.</summary>
    internal static class Mods
    {
        private static List<EnabledMod> all;
        private static List<ModRow> rows = new List<ModRow>();

        /// <summary>The enabled packages, the core one first, in load order.</summary>
        public static IReadOnlyList<EnabledMod> All => all ??= Read();

        /// <summary>The table: every mod CWP knows, found or not (empty before the first <see cref="Take"/>).</summary>
        public static IReadOnlyList<ModRow> Rows => rows;

        /// <summary>Counts the snapshots: what is worked out from one is worked out again when it changes.</summary>
        public static int Version { get; private set; }

        /// <summary>A new snapshot, and the table's mods looked for in it. The player's switches stay as they were last read.</summary>
        internal static void Take()
        {
            all = Read();
            var off = new HashSet<string>(rows.Where(r => r.Off).Select(r => r.Key), StringComparer.Ordinal);
            rows = IntegrationData.Rows();
            foreach (var row in rows)
            {
                row.Off = off.Contains(row.Key);
                row.Found = ModTable.Find(row, all) ?? ByProgram(row);
            }
            Version++;
        }

        private static List<EnabledMod> Read() => ContentPackageManager.EnabledPackages.All.Select(p => new EnabledMod
        {
            Package = p, Name = p.Name ?? "", AltNames = p.AltNames.ToArray(), Version = p.ModVersion ?? "",
            Id = p.UgcId.TryUnwrap(out var id) ? id.ToString() : "", Dlc = DlcAppId(p),
        }).ToList();

        /// <summary>The DLC app ids read, by the package's file: they don't change while the game runs.</summary>
        private static readonly Dictionary<string, string> dlcs = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// The steamappid of a package's filelist (a DLC; "" for any other). From the file: the game's own field is of a Steam type
        /// that isn't among the references LuaCs compiles a mod with. A Workshop item is no DLC, so its file isn't opened.
        /// </summary>
        private static string DlcAppId(ContentPackage p)
        {
            if (string.IsNullOrEmpty(p.Path) || p.UgcId.IsSome()) { return ""; }
            if (dlcs.TryGetValue(p.Path, out string app)) { return app; }
            try { app = (string)XDocument.Load(p.Path).Root?.Attribute("steamappid") ?? ""; }
            catch (Exception) { app = ""; }
            return dlcs[p.Path] = app;
        }

        /// <summary>
        /// A copy under another name and id (a fork, a local copy) whose program runs: the package that has the program's file. Only
        /// looked for while the program is loaded and nothing else matched.
        /// </summary>
        private static SeenMod ByProgram(ModRow row)
        {
            if (row.Program.Length == 0 || !Loaded(row.Program)) { return null; }
            try
            {
                return all.FirstOrDefault(m => Directory.Exists(m.Package.Dir) &&
                    Directory.EnumerateFiles(m.Package.Dir, row.Program + ".dll", SearchOption.AllDirectories).Any());
            }
            catch (Exception e)
            {
                ModLog.Error("整合偵測", e);
                return null;
            }
        }

        /// <summary>An assembly of this name is in memory.</summary>
        private static bool Loaded(string program) => AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == program);

        /// <summary>The row's mod is there with all it needs: its package, or, when it brings a program of its own, that program loaded.</summary>
        internal static bool Works(ModRow row) => row.Program.Length > 0 ? Loaded(row.Program) : row.Found != null;

        /// <summary>The row of a key; null when the table has none.</summary>
        public static ModRow Of(string key) => rows.FirstOrDefault(r => r.Key == key);

        /// <summary>Only the enabled adapter of the package that actually supplied this terminal can identify its pings.</summary>
        internal static string[] PingEffects(ContentPackage package)
        {
            foreach (var row in rows)
            {
                if (row.On && row.Found is EnabledMod mod && mod.Package == package && row.Does("sonarpings")) { return row.PingEffects; }
            }
            return Array.Empty<string>();
        }

        /// <summary>One of the comma-separated mods (table keys, names or Workshop ids) is enabled.</summary>
        internal static bool Enabled(string words) => ModTable.Enabled(words, rows, All);

        /// <summary>An installed override must actually own the live item, even when several patches are enabled.</summary>
        internal static bool OwnsItem(string workshopId, Identifier item) =>
            ItemPrefab.Prefabs.TryGet(item, out var prefab) && All.Any(m => m.Id == workshopId && m.Package == prefab.ContentPackage);

        /// <summary>The enabled mod a medicine pack belongs to; null: its pack isn't read. Not <paramref name="whole"/>: the player switched it off.</summary>
        internal static string PackOf(string words, out bool whole) => ModTable.PackOf(words, rows, All, out whole);

        /// <summary>The item prefabs a found mod defines (none when it isn't enabled).</summary>
        internal static IEnumerable<ItemPrefab> ItemsOf(ModRow row) =>
            row?.Found is EnabledMod mod ? ItemPrefab.Prefabs.Where(p => p.ContentPackage == mod.Package) : Enumerable.Empty<ItemPrefab>();
    }
}
