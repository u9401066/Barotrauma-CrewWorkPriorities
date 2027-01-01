// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §11.1): the enabled-mod snapshot. Once per server start (the first settings load):
// ModConfigs/CrewWorkPriorities/mods/enabled.xml (name, Steam id, version, hash, load order) after moving the previous one
// to enabled.prev.xml, and mods/prefab-owners.txt merged (item identifier → package, every non-vanilla package; entries of
// packages now missing are kept, so they can still be named). A package enabled last time and missing now is a red line and
// the same text as a server message to every client with ManageSettings when he connects (polled every 5 s from LuaCs's
// think hook, so the lobby counts too, and from the heartbeat; no client.connected hook is used) and once more to every
// manager at the next round start. Switch <SafetyFixes modlist>.
using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The enabled-mod snapshot (2.22.2 §11.1): written at start next to the previous one, with the prefab owners; a package
    /// enabled last time and missing now is said in red, to the console and to the clients who manage the server.
    /// </summary>
    internal static class ModList
    {
        /// <summary>The snapshot was taken this session.</summary>
        private static bool taken;

        /// <summary>The packages enabled last time and missing now ("X (Steam 123), Y"), or "".</summary>
        private static string missing = "";

        /// <summary>The snapshot of the last session (null: none).</summary>
        private static XElement last;

        /// <summary>The version a mod had in the last session, when it is another now; "" otherwise.</summary>
        internal static string Updated(SeenMod mod)
        {
            var was = last?.Elements("Mod").FirstOrDefault(m => mod.Id.Length > 0 ? (string)m.Attribute("steam") == mod.Id : (string)m.Attribute("name") == mod.Name);
            string version = (string)was?.Attribute("version") ?? "";
            return version == mod.Version ? "" : version;
        }

        /// <summary>Item identifier → owning package name (the merged prefab-owners.txt).</summary>
        private static readonly Dictionary<string, string> owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Clients told already (by connection: 2.22.2 review, runtime-5, the session id is a byte vanilla reuses, so a manager
        /// who reconnected or a new one given a freed id was never told), and the round start was told.
        /// </summary>
        private static readonly HashSet<Client> told = new HashSet<Client>();
        private static bool roundTold;

        /// <summary>When the connected clients are looked at next (wall clock ms).</summary>
        private static long nextPoll;

        /// <summary>The folder of the snapshot.</summary>
        internal static string Folder => HostFiles.Path("mods");

        /// <summary>The snapshot was written this session.</summary>
        internal static bool Taken => taken;

        /// <summary>At plugin start (the first settings load): writes the snapshot and compares it with the last one; once per session.</summary>
        public static void Snapshot()
        {
            // 2.22.2 review (runtime-5): only where CWP acts (the server, single player); a client with CWP wrote its own
            // snapshot over the server's (one machine shares the save folder) and could print the server's missing mods.
            // 2.25.1: not in an editor or its test either: it would become "last time" and hide what is missing from the save.
            if (taken || !Fixes.SafetyModList.On || !Config.IsAuthority || !HostFiles.MayWrite) { return; }
            taken = true;
            try
            {
                Directory.CreateDirectory(Folder);
                string now = Path.Combine(Folder, "enabled.xml"), prev = Path.Combine(Folder, "enabled.prev.xml");
                XElement before = null;
                if (File.Exists(now))
                {
                    try
                    {
                        before = XDocument.Load(now).Root;
                        if (before?.Name != "EnabledMods") { throw new InvalidDataException(); }
                        File.Copy(now, prev, overwrite: true);
                    }
                    catch (Exception e) when (e is System.Xml.XmlException or InvalidDataException)
                    {
                        // Never copy damaged history over the backup or compare against a stale session.
                        before = null;
                        ModLog.Error("ModList.History", e);
                    }
                }
                var packages = Mods.All;
                var root = new XElement("EnabledMods", new XAttribute("written", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
                for (int i = 0; i < packages.Count; i++)
                {
                    var p = packages[i];
                    root.Add(new XElement("Mod", new XAttribute("name", p.Name), new XAttribute("steam", p.Id),
                        new XAttribute("version", p.Version), new XAttribute("hash", p.Package.Hash?.StringRepresentation ?? ""), new XAttribute("order", i)));
                }
                UserSettingsFile.WriteText(now, root.ToString());
                missing = Missing(before, packages);
                last = before;
                if (missing.Length > 0) { Log.Problem(LogArea.Safety, MissingText()); }
            }
            catch (Exception e) { ModLog.Error("ModList.Snapshot", e); }

            // An unreadable list or owner map must not disable the independent, per-package audit.
            try { MergeOwners(); }
            catch (Exception e) { ModLog.Error("ModList.MergeOwners", e); }
            try { StartAudit(Mods.All); }
            catch (Exception e)
            {
                impact = $"模組比對未完成 / Mod check incomplete ({e.GetType().Name})";
                ModLog.Error("ModList.StartAudit", e);
            }
        }

        // Only the immutable path/hash list is collected on the game thread. No polling or external network requests.
        private static volatile string impact = "";
        internal static string Impact => Fixes.SafetyModList.On && Config.IsAuthority ? impact : "";

        private static void StartAudit(IReadOnlyList<EnabledMod> packages)
        {
            var inputs = new List<ModAudit.Source>();
            foreach (var mod in packages)
            {
                if (mod.Package == ContentPackageManager.VanillaCorePackage || mod.Package == Config.Package ||
                    CompatReport.IsLuaCsPackage(mod.Name)) { continue; }
                var input = new ModAudit.Source
                {
                    Key = mod.Id.Length > 0 ? "steam-" + mod.Id : "local-" + mod.Name.ToLowerInvariant(),
                    Name = mod.Name, Version = mod.Version, Hash = mod.Package.Hash?.StringRepresentation ?? ""
                };
                try
                {
                    foreach (var f in mod.Package.ActiveFiles)
                    {
                        if (f is ItemFile or AfflictionsFile) { input.Files.Add((f.Path?.FullPath, f.Hash?.StringRepresentation ?? "")); }
                    }
                }
                catch (Exception) { input.Incomplete = true; }
                inputs.Add(input);
            }
            string cache = HostFiles.Path("mods", "impact");
            string report = HostFiles.Path("reports", "mod-impact.txt");
            string latest = HostFiles.Path("reports", "mod-impact-last.txt");
            impact = "檢查模組變更中 / Checking mod changes…";
            System.Threading.Tasks.Task.Run(() =>
            {
                try { impact = ModAudit.Run(inputs, cache, report, latest, UserSettingsFile.WriteText); }
                catch (Exception e) { impact = $"模組比對未完成 / Mod check incomplete ({e.GetType().Name})"; }
            });
        }

        /// <summary>The packages in the last snapshot that are not enabled now ("X (Steam 123), Y").</summary>
        private static string Missing(XElement before, IReadOnlyList<EnabledMod> packages)
        {
            if (before == null) { return ""; }
            var names = new HashSet<string>(packages.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
            var ids = new HashSet<string>(packages.Select(p => p.Id).Where(s => s.Length > 0));
            var gone = new List<string>();
            foreach (var m in before.Elements("Mod"))
            {
                string name = (string)m.Attribute("name") ?? "", steam = (string)m.Attribute("steam") ?? "";
                if (names.Contains(name) || (steam.Length > 0 && ids.Contains(steam))) { continue; }
                // 2.22.2 review (consistency-11): language-neutral, it fills the English line too.
                gone.Add(steam.Length > 0 ? $"{name} (Steam {steam})" : name);
            }
            return string.Join(", ", gone);
        }

        /// <summary>prefab-owners.txt: the old entries kept, every non-vanilla package's item identifiers added or updated.</summary>
        private static void MergeOwners()
        {
            string file = Path.Combine(Folder, "prefab-owners.txt");
            owners.Clear();
            if (File.Exists(file))
            {
                foreach (var line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    int tab = line.IndexOf('\t');
                    if (tab > 0) { owners[line.Substring(0, tab)] = line.Substring(tab + 1); }
                }
            }
            var vanilla = ContentPackageManager.VanillaCorePackage;
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                var package = prefab.ContentPackage;
                if (package == null || package == vanilla) { continue; }
                owners[prefab.Identifier.Value] = package.Name;
            }
            var sb = new StringBuilder();
            foreach (var pair in owners.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)) { sb.Append(pair.Key).Append('\t').Append(pair.Value).Append('\n'); }
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
        }

        /// <summary>The package that owns an item identifier, from prefab-owners.txt (null: unknown, or vanilla).</summary>
        internal static string OwnerOf(string identifier)
        {
            if (owners.Count == 0 && File.Exists(Path.Combine(Folder, "prefab-owners.txt"))) { MergeOwners(); }
            return identifier != null && owners.TryGetValue(identifier, out var o) ? o : null;
        }

        /// <summary>The packages enabled last time and missing now ("X (Steam 123), Y"); "" when none.</summary>
        public static string MissingLine() => missing;

        /// <summary>The red line and the server message.</summary>
        private static string MissingText() => $"[CWP 模組安全] 上次啟用、這次沒有的模組：{missing}；存檔裡屬於它們的物品載入時會被原版刪除";

        /// <summary>The same for a client, in the speech language (Texts/Lines/Ops.*.xml through <see cref="Text"/>).</summary>
        private static string MissingMessage() =>
            Text("safety.modsmissing", "[CWP] 上次啟用、這次沒有的模組：[mods]；存檔裡屬於它們的物品載入時會被原版刪除", new[] { ("mods", missing) });

        /// <summary>
        /// A player-visible text by its line id (cwpline.&lt;id&gt;), its zh-TW fallback and its [key] values. Set by the App
        /// layer to the speech lines' lookup (Foundation can't name it); until then the fallback with the values filled in.
        /// </summary>
        internal static Func<string, string, (string Key, string Value)[], string> Text = (id, zhTw, vars) =>
        {
            string text = zhTw ?? "";
            foreach (var (key, value) in vars ?? Array.Empty<(string, string)>()) { text = text.Replace($"[{key}]", value ?? ""); }
            return text;
        };

        /// <summary>Round start: the missing packages are said once more (console and the managing clients).</summary>
        internal static void RoundStarted()
        {
            // A single-player load in the main menu had no writable session. Retry once the round exists.
            Snapshot();
            if (missing.Length == 0 || roundTold || !Fixes.SafetyModList.On) { return; }
            roundTold = true;
            Log.Problem(LogArea.Safety, MissingText());
            // 2.22.2 review (consistency-12, §11.1): once more to every manager, also those told when they connected.
            foreach (var client in Clients())
            {
                if (client == null || !client.HasPermission(ClientPermissions.ManageSettings)) { continue; }
                told.Add(client);
                Compat.DirectMessage(client, MissingMessage());
            }
        }

        /// <summary>From the think hook and the heartbeat, every 5 s: a client who manages the server and connected since is told once.</summary>
        internal static void Tick()
        {
            if (missing.Length == 0 || !Fixes.SafetyModList.On || Environment.TickCount64 < nextPoll) { return; }
            nextPoll = Environment.TickCount64 + 5000;
            var connected = Clients();
            if (told.Count > 0) { told.RemoveWhere(c => !connected.Contains(c)); }
            foreach (var client in connected) { Tell(client); }
        }

        /// <summary>A mod-safety text as a server message to every connected client who may manage the server's settings (§11).</summary>
        internal static void TellManagers(string text)
        {
            foreach (var client in Clients())
            {
                if (client != null && client.HasPermission(ClientPermissions.ManageSettings)) { Compat.DirectMessage(client, text); }
            }
        }

        /// <summary>Sends the text to a client with ManageSettings, once per connection.</summary>
        private static void Tell(Client client)
        {
            if (client == null || !client.HasPermission(ClientPermissions.ManageSettings) || !told.Add(client)) { return; }
            Compat.DirectMessage(client, MissingMessage());
        }

        /// <summary>The connected clients (the server build only; none elsewhere).</summary>
        private static IEnumerable<Client> Clients()
        {
#if SERVER
            return GameMain.Server?.ConnectedClients ?? (IEnumerable<Client>)Array.Empty<Client>();
#else
            return Array.Empty<Client>();
#endif
        }
    }
}
