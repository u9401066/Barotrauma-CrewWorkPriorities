// Derived from Barotrauma Barotrauma/BarotraumaShared/SharedSource/Items/ItemPrefab.cs (v1.15.40.0, 0d8280eb13), modified for CWP. Barotrauma © FakeFish / Undertow Games, see EULA.txt (Ref R5).
// (Known(): ItemPrefab.Find without its error line, one alias set. Under the EULA's terms, outside the MIT grant of LICENSE.)
// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §11.2): unknown items in the save, and a backup before vanilla drops them. Vanilla drops an
// item whose prefab is not loaded (Item.Load returns null when ItemPrefab.Find finds nothing; Ref R2:
// Barotrauma/BarotraumaShared/SharedSource/Items/Item.cs:4656 @ v1.15.40.0), and the loss reaches the disk at the next save.
// At the first round start after a campaign load, the items of the loaded submarine XML (SubmarineInfo.SubmarineElement,
// SubmarineInfo.cs:255: the loaded document until the round-end save rewrites it) and of the multiplayer character data
// file (MultiPlayerCampaign.GetCharacterDataSavePath, MultiPlayerCampaign.cs:177, Ref R15) are checked with a quiet copy of
// ItemPrefab.Find's rule (Ref R2, derived code, "modified": ItemPrefab.cs:1733 — the identifier, else the legacy identifier
// from the name, then the aliases by name and by identifier, without the error line). Switches <SafetyFixes unknownitems
// backups>. Never restores or deletes.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Unknown items in the save and a backup before vanilla drops them (2.22.2 §11.2): at the first round start after a
    /// campaign load, items whose prefab is not loaded are counted by owner (prefab-owners.txt) and the save is copied once
    /// per save and set of unknown items; a red line and a server message to the managing clients say how to get them back.
    /// </summary>
    internal static class SaveGuard
    {
        /// <summary>Over this many bytes in backups/ a line asks the host to clean up (1 GB).</summary>
        private const long BackupLimit = 1L << 30;

        /// <summary>The session the last scan was for (a new GameSession is a campaign load).</summary>
        private static object scannedSession;

        /// <summary>The last scan: unknown items by owner ("不明" when the owner isn't recorded).</summary>
        private static readonly Dictionary<string, int> byOwner = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>The last scan: unknown identifiers and how many of each.</summary>
        private static readonly Dictionary<string, int> byId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The folder of the backups.</summary>
        internal static string Folder => Path.Combine(SaveUtil.DefaultSaveFolder, "ModConfigs", "CrewWorkPriorities", "backups");

        /// <summary>The last scan found this many unknown items.</summary>
        internal static int Unknown => byOwner.Values.Sum();

        /// <summary>The last scan ran (at least once this session).</summary>
        internal static bool Scanned => scannedSession != null;

        /// <summary>The first round start after a load: scans and backs up (once per loaded session).</summary>
        public static void RoundStarted()
        {
            var session = GameMain.GameSession;
            if (!Fixes.SafetyUnknownItems.On || session?.Campaign == null || ReferenceEquals(session, scannedSession)) { return; }
            scannedSession = session;
            try
            {
                Scan(session);
                if (Unknown == 0)
                {
                    if (Fixes.SafetyBackups.On) { MarkClean(session); }
                    return;
                }
                bool before = false;
                string backup = Fixes.SafetyBackups.On ? Backup(session, out before) : null;
                string owners = string.Join("、", byOwner.OrderByDescending(p => p.Value).Select(p => $"{p.Key}：{p.Value} 件"));
                // 2.22.2 review (consistency-11): the managers' message is language-neutral ("X ×3, ? ×2"), it fills the English line too.
                string ownersNeutral = string.Join(", ", byOwner.OrderByDescending(p => p.Value).Select(p => $"{(p.Key == UnknownOwner ? "?" : p.Key)} ×{p.Value}"));
                // 2.22.2 deep review 3: the same set seen again means this save still holds them (an owned sub not loaded keeps
                // them): enabling the mods again is enough; the earlier copy is only the fallback (it loses the rounds since).
                if (before)
                {
                    Log.Problem(LogArea.Safety, $"[CWP 模組安全] 存檔裡還有 {Unknown} 件物品的模組沒載入（{owners}）；原版載入它們後，下次存檔就會刪掉（目前這艘潛艇的在這回合結束時）。" +
                        $"這個存檔還留著它們：重新啟用模組再載入它就好。已經被刪掉的，在之前的備份裡：{backup}（蓋回存檔會失去那之後的回合）。");
                    ModList.TellManagers(ModList.Text("safety.unknownitems.kept", "[CWP] 存檔裡還有 [count] 件物品的模組沒載入（[owners]）；原版載入它們後，下次存檔就會刪掉（目前這艘潛艇的在這回合結束時）。這個存檔還留著它們：重新啟用模組再載入它就好。已經被刪掉的，在之前的備份裡：[path]（蓋回存檔會失去那之後的回合）。",
                        new[] { ("count", Unknown.ToString()), ("owners", ownersNeutral), ("path", backup) }));
                    WarnSize();
                    return;
                }
                string where = backup == null ? "（備份關閉：<SafetyFixes backups=\"false\">）" : $"已備份到 {backup}。";
                string text = $"[CWP 模組安全] 存檔裡有 {Unknown} 件物品的模組沒載入（{owners}）；原版載入它們後，下次存檔就會刪掉（目前這艘潛艇的在這回合結束時）。{where}要救回：重新啟用模組，再把備份蓋回存檔後載入。";
                Log.Problem(LogArea.Safety, text);
                string place = backup == null ? ModList.Text("safety.backup.off", "（備份關閉）", Array.Empty<(string, string)>())
                    : ModList.Text("safety.backup.done", "已備份到 [path]。", new[] { ("path", backup) });
                ModList.TellManagers(ModList.Text("safety.unknownitems", "[CWP] 存檔裡有 [count] 件物品的模組沒載入（[owners]）；原版載入它們後，下次存檔就會刪掉（目前這艘潛艇的在這回合結束時）。[where]要救回：重新啟用模組，再把備份蓋回存檔後載入。",
                    new[] { ("count", Unknown.ToString()), ("owners", ownersNeutral), ("where", place) }));
                WarnSize();
            }
            catch (Exception e) { ModLog.Error("SaveGuard", e); }
        }

        /// <summary>Counts the unknown items of the main sub, the owned subs and the character data file.</summary>
        private static void Scan(GameSession session)
        {
            byOwner.Clear();
            byId.Clear();
            aliases = null;
            var subs = new List<SubmarineInfo>();
            if (session.SubmarineInfo != null) { subs.Add(session.SubmarineInfo); }
            foreach (var s in session.OwnedSubmarines ?? new List<SubmarineInfo>())
            {
                if (s != null && !subs.Contains(s) && s.Name != session.SubmarineInfo?.Name) { subs.Add(s); }
            }
            foreach (var sub in subs) { Count(sub.SubmarineElement); }
            string data = CharacterData(session);
            if (data == null || !File.Exists(data)) { return; }
            // 2.22.2 review (foundation-8): an unreadable character data file costs only its own items; the subs' count, the
            // red line and the backup still happen.
            try { Count(XDocument.Load(data).Root); }
            catch (Exception e) { Log.Problem(LogArea.Safety, $"[CWP 模組安全] 讀不了角色資料檔 {Path.GetFileName(data)}（只查了潛艇裡的物品）：{e.Message}", Microsoft.Xna.Framework.Color.Orange); }
        }

        /// <summary>The owner of an item whose package isn't recorded.</summary>
        private const string UnknownOwner = "不明";

        /// <summary>Every &lt;Item&gt; under the element whose prefab vanilla would not find.</summary>
        private static void Count(XElement root)
        {
            if (root == null) { return; }
            foreach (var e in root.Descendants().Where(d => d.Name.LocalName.Equals("Item", StringComparison.OrdinalIgnoreCase)))
            {
                string name = (string)e.Attribute("name") ?? "", id = ((string)e.Attribute("identifier") ?? "").Trim();
                if (name.Length == 0 && id.Length == 0) { continue; }
                if (Known(name, id)) { continue; }
                string key = id.Length > 0 ? id : name;
                string owner = ModList.OwnerOf(key) ?? UnknownOwner;
                byOwner[owner] = byOwner.TryGetValue(owner, out int n) ? n + 1 : 1;
                byId[key] = byId.TryGetValue(key, out int m) ? m + 1 : 1;
            }
        }

        /// <summary>
        /// ItemPrefab.Find's rule without its error line (Ref R2: ItemPrefab.cs:1733 and :1187 @ v1.15.40.0, derived, modified): the
        /// identifier (or "legacyitem_" + the name without spaces when there is none), else an alias equal to the lower-case
        /// name, else an alias equal to the identifier.
        /// </summary>
        private static bool Known(string name, string id)
        {
            var identifier = id.Length > 0 ? id.ToIdentifier() : ("legacyitem_" + name.Replace(" ", "")).ToIdentifier();
            if (ItemPrefab.Prefabs.ContainsKey(identifier)) { return true; }
            string lower = name.ToLowerInvariant();
            // 2.22.2 review (runtime-6): every prefab's aliases in one set, built once per scan at the first miss (it was a walk
            // over all prefabs per unknown item). The same ordinal test as the aliases' own sets.
            if (aliases == null)
            {
                aliases = new HashSet<string>(StringComparer.Ordinal);
                foreach (var p in ItemPrefab.Prefabs)
                {
                    if (p.Aliases != null) { aliases.UnionWith(p.Aliases); }
                }
            }
            return (lower.Length > 0 && aliases.Contains(lower)) || aliases.Contains(identifier.Value);
        }

        /// <summary>Every item prefab's aliases (null until the scan's first miss).</summary>
        private static HashSet<string> aliases;

        /// <summary>The multiplayer character data file next to the save (null outside a multiplayer campaign).</summary>
        private static string CharacterData(GameSession session)
        {
            if (session.Campaign is not MultiPlayerCampaign) { return null; }
            string load = session.DataPath.LoadPath;
            return string.IsNullOrEmpty(load) ? null : MultiPlayerCampaign.GetCharacterDataSavePath(load);
        }

        /// <summary>
        /// Copies the save (and the character data file) to backups/ once per save and set of unknown items (§11.2; 2.22.2 deep
        /// review 2: the key is the save's name and the unknown items, not its write time, which every round-end save changes
        /// while an owned sub that is not loaded keeps its unknown items). Only the save's latest index line counts, and a
        /// clean load writes a clean line (<see cref="MarkClean"/>), so a later loss of the same mods is copied again
        /// (foundation-4). The path written, or with <paramref name="before"/> the copy made earlier; null when there is no
        /// save file to copy.
        /// </summary>
        private static string Backup(GameSession session, out bool before)
        {
            before = false;
            string save = session.DataPath.LoadPath;
            if (string.IsNullOrEmpty(save) || !File.Exists(save)) { return null; }
            Directory.CreateDirectory(Folder);
            string stem = Path.GetFileNameWithoutExtension(save);
            string key = stem + "|" + string.Join(",", byId.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Select(p => $"{p.Key}={p.Value}"));
            string index = Path.Combine(Folder, "index.txt");
            // One line per copy: "key<TAB>path"; a clean load: "stem|<TAB>" (older lines never match the new key).
            string last = LastLine(index, stem);
            int tab = last?.IndexOf('\t') ?? -1;
            if (tab > 0 && last.Substring(0, tab) == key && File.Exists(last.Substring(tab + 1)))
            {
                before = true;
                return last.Substring(tab + 1);
            }
            string target = Path.Combine(Folder, $"{stem}_{DateTime.Now:yyyyMMdd_HHmmss}_{Unknown}items{Path.GetExtension(save)}");
            File.Copy(save, target, overwrite: false);
            string data = CharacterData(session);
            if (data != null && File.Exists(data)) { File.Copy(data, Path.ChangeExtension(target, null) + "_CharacterData.xml", overwrite: false); }
            File.AppendAllText(index, key + "\t" + target + "\n", Encoding.UTF8);
            return target;
        }

        /// <summary>The latest index line of this save (null: none).</summary>
        private static string LastLine(string index, string stem)
        {
            if (!File.Exists(index)) { return null; }
            string last = null, prefix = stem + "|";
            foreach (var line in File.ReadAllLines(index, Encoding.UTF8))
            {
                if (line.StartsWith(prefix, StringComparison.Ordinal)) { last = line; }
            }
            return last;
        }

        /// <summary>A load with no unknown items after a backup of this save: a clean line, so the next loss is copied again.</summary>
        private static void MarkClean(GameSession session)
        {
            string save = session.DataPath.LoadPath;
            string index = Path.Combine(Folder, "index.txt");
            if (string.IsNullOrEmpty(save) || !File.Exists(index)) { return; }
            string stem = Path.GetFileNameWithoutExtension(save);
            string last = LastLine(index, stem);
            if (last == null || last.StartsWith(stem + "|\t", StringComparison.Ordinal)) { return; }
            File.AppendAllText(index, stem + "|\t\n", Encoding.UTF8);
        }

        /// <summary>A line when backups/ holds more than 1 GB (the host deletes old ones; CWP never does).</summary>
        private static void WarnSize()
        {
            if (!Directory.Exists(Folder)) { return; }
            long bytes = new DirectoryInfo(Folder).GetFiles().Sum(f => f.Length);
            if (bytes > BackupLimit) { Log.Problem(LogArea.Safety, $"[CWP 模組安全] 備份資料夾已有 {bytes / (1024.0 * 1024 * 1024):0.0} GB：{Folder}（CWP 不會自己刪，請手動清掉舊的）", Microsoft.Xna.Framework.Color.Orange); }
        }

        /// <summary>cwp_items unknown: scans the current session now and lists the unknown items by identifier and owner.</summary>
        internal static string Command()
        {
            var session = GameMain.GameSession;
            if (session?.Campaign == null) { return "[CWP 模組安全] 不是戰役，沒有存檔可查"; }
            Scan(session);
            if (Unknown == 0) { return "[CWP 模組安全] 存檔裡的物品都有載入的模組"; }
            var lines = byId.OrderByDescending(p => p.Value).Take(40).Select(p => $"  {p.Key} ×{p.Value}（{ModList.OwnerOf(p.Key) ?? "不明"}）");
            return $"[CWP 模組安全] 存檔裡有 {Unknown} 件物品的模組沒載入：\n{string.Join("\n", lines)}";
        }
    }
}
