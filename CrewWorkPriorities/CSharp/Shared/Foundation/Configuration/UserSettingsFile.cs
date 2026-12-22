// contract 2.22.3 C0 (SPEC-2.22.3 §4.4): ConfigConsole's private file helpers, extracted with their behaviour unchanged, so
// the settings service and cwp_config write settings.xml through one place (A8: File. writes to settings.xml only here).
// Owner after C0: K2. Ref R30: SaveUtil.cs DefaultSaveFolder (the same folder on a listen server's client and server).
// 2.22.3 K2: a write that changes nothing is skipped (WriteIfChanged), the preset's settings.prev.xml (SavePrev) and the
// "上一份" swap (SwapPrev); a file that does not parse is never overwritten by either. 2.22.3 review: Differs (settings-1),
// the copies written as UTF-8 text with a UTF-8 declaration (settings-8).
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The host's settings.xml as a document (2.22.3 §4.4): loaded with its comments and spacing, a section's element found
    /// or made, and written atomically (a temp file, then a replace); the previous file a preset leaves behind.
    /// </summary>
    internal static class UserSettingsFile
    {
        /// <summary>The previous file a preset leaves behind (ModConfigs/CrewWorkPriorities/settings.prev.xml).</summary>
        public static string PrevPath => Path.Combine(UserSettings.Folder, "settings.prev.xml");

        /// <summary>
        /// The host's file's root (comments and spacing kept; its <see cref="XObject.Document"/> is the file), or a new
        /// &lt;CrewWorkPriorities version="&lt;mod version&gt;"&gt; when there is none.
        /// </summary>
        public static XElement LoadUser()
        {
            if (File.Exists(UserSettings.FilePath))
            {
                var doc = XDocument.Load(UserSettings.FilePath, LoadOptions.PreserveWhitespace);
                if (doc.Root != null) { return doc.Root; }
            }
            return Empty();
        }

        /// <summary>2.22.3 (K2): <see cref="LoadUser"/>, or null with the reason when the host's file does not parse (it is then never written).</summary>
        public static XElement TryLoadUser(out string why)
        {
            why = null;
            try { return LoadUser(); }
            catch (Exception e)
            {
                why = $"{UserSettings.Shown} 讀不懂（{e.Message}），先修好或刪掉它；沒有寫入";
                return null;
            }
        }

        /// <summary>A new root for the host's file (no settings, this version).</summary>
        private static XElement Empty() => new XDocument(new XElement("CrewWorkPriorities", new XAttribute("version", Config.ModVersion))).Root;

        /// <summary>The section's element in the host's file (the root for ""), created at the end when asked.</summary>
        public static XElement ElementOf(XElement root, string section, bool create)
        {
            if (string.IsNullOrEmpty(section)) { return root; }
            var e = Config.Children(root, section).LastOrDefault();
            if (e == null && create)
            {
                e = new XElement(section);
                root.Add(e);
            }
            return e;
        }

        /// <summary>Writes the host's file from its root (its document, so the declaration and comments stay), atomically, UTF-8.</summary>
        public static void WriteAtomic(XElement root)
        {
            Directory.CreateDirectory(UserSettings.Folder);
            WriteText(UserSettings.FilePath, Text(root));
        }

        /// <summary>
        /// 2.22.3 (K2, §8.3 item 4): writes the host's file only when the document differs from the file (a missing file: when
        /// the root holds anything but its version); false when nothing was written, so a no-op edit leaves the file as it was.
        /// </summary>
        public static bool WriteIfChanged(XElement root)
        {
            DropRetired(root);
            if (!Differs(root)) { return false; }
            WriteAtomic(root);
            return true;
        }

        /// <summary>
        /// The host's file as it was before a write of this CWP version dropped its retired keys
        /// (ModConfigs/CrewWorkPriorities/settings.retired-&lt;version&gt;.xml; 2.22.9 review, settings-9: one per version, so the
        /// keys a later version retires get their own copy). 2.22.9 recheck 2 (r2a-8): the version is made file-name safe
        /// (<see cref="SafeVersion"/>), so a package not found ("?") never gives an invalid path.
        /// </summary>
        public static string RetiredBackupPath => Path.Combine(UserSettings.Folder, $"settings.retired-{SafeVersion(Config.ModVersion)}.xml");

        /// <summary>2.22.9 recheck 2 (r2a-8): the failed retired-keys backup was said (once per session).</summary>
        private static bool backupFailSaid;

        /// <summary>
        /// 2.22.9 recheck 2 (r2a-8): <paramref name="version"/> for a file name: letters, digits, '.', '-' and '_' kept, anything
        /// else '_'; "unknown" when nothing is left (no version, or the "?" of a package not found).
        /// </summary>
        internal static string SafeVersion(string version)
        {
            if (string.IsNullOrEmpty(version)) { return "unknown"; }
            var sb = new StringBuilder(version.Length);
            bool any = false;
            foreach (char ch in version)
            {
                bool keep = (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || ch == '.' || ch == '-' || ch == '_';
                sb.Append(keep ? ch : '_');
                any |= keep && ch != '.';
            }
            return any ? sb.ToString() : "unknown";
        }

        /// <summary>
        /// 2.22.9 (C0, SPEC-2.22.9 §3.2, D1): retired keys (<see cref="SectionReader.IsRetired"/>) leave the host's file at its
        /// next write by the settings window or cwp_config; the file as it was is copied once per CWP version to
        /// <see cref="RetiredBackupPath"/> first (an existing copy of this version is kept: it is the oldest), and one line says so.
        /// </summary>
        private static void DropRetired(XElement root)
        {
            var gone = root.Elements().SelectMany(e => e.Attributes().Where(a => SectionReader.IsRetired(e.Name.LocalName, a.Name.LocalName))).ToList();
            if (gone.Count == 0) { return; }
            string backup = RetiredBackupPath;
            bool copied = false;
            if (File.Exists(UserSettings.FilePath) && !File.Exists(backup))
            {
                // 2.22.9 recheck 2 (r2a-8): a failed copy is said once and the retired keys stay (ignored on load), so the write
                // goes on and the backup rule holds (no key leaves the file without its copy).
                try
                {
                    Directory.CreateDirectory(UserSettings.Folder);
                    WriteText(backup, Normalised(File.ReadAllText(UserSettings.FilePath)));
                    copied = true;
                }
                catch (Exception e)
                {
                    if (!backupFailSaid)
                    {
                        backupFailSaid = true;
                        Log.Problem(LogArea.Safety, $"[CWP 設定] 退役設定的備份寫不進 {backup}（{e.Message}）→ 先不移除，退役的設定照樣不讀");
                    }
                    return;
                }
            }
            foreach (var a in gone) { a.Remove(); }
            // 2.22.9 review (settings-9): the host is told where the old file is.
            Log.Key(LogArea.Safety, $"[CWP 設定] 已從 {UserSettings.Shown} 移除 {gone.Count} 個退役的設定，原檔{(copied ? "存在" : "已存在")} {backup}",
                Microsoft.Xna.Framework.Color.LightGreen);
        }

        /// <summary>
        /// 2.22.3 review (settings-1): the document differs from the host's file (a missing file: the root holds anything but its
        /// version; a file that does not parse: differs), so writing it would change something.
        /// </summary>
        public static bool Differs(XElement root)
        {
            if (File.Exists(UserSettings.FilePath))
            {
                try
                {
                    var now = XDocument.Load(UserSettings.FilePath, LoadOptions.PreserveWhitespace).Root;
                    if (now != null && XNode.DeepEquals(now, root)) { return false; }
                }
                catch (Exception) { /* the file changed under us and does not parse: written from the loaded document */ }
                return true;
            }
            return root.HasElements || root.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name.LocalName != "version");
        }

        /// <summary>
        /// 2.22.3 (K2, §3.4 step 1): the host's file copied to settings.prev.xml (overwritten); with no file, an empty root, so
        /// "上一份" goes back to no settings of the host's own. 2.22.3 review (settings-8): written as UTF-8 with a UTF-8
        /// declaration (<see cref="Normalised"/>), so a file saved as UTF-16 still loads after 上一份.
        /// </summary>
        public static void SavePrev()
        {
            Directory.CreateDirectory(UserSettings.Folder);
            WriteText(PrevPath, File.Exists(UserSettings.FilePath) ? Normalised(File.ReadAllText(UserSettings.FilePath)) : Text(Empty()));
        }

        /// <summary>
        /// 2.22.3 (K2, §3.4 "上一份"): swaps settings.xml and settings.prev.xml (a missing settings.xml becomes an empty
        /// settings.prev.xml); false with the reason when there is no previous file or it does not parse (nothing is written).
        /// 2.22.3 recheck (r3b-1): the backup (settings.prev.xml) is written first and settings.xml last, so a failed write never
        /// loses the current settings; a read or write failure is false with what is left on disk (<paramref name="ioFailed"/>
        /// true), and a failed settings.xml write puts the old settings.prev.xml back.
        /// </summary>
        public static bool SwapPrev(out string why, out bool ioFailed)
        {
            why = null;
            ioFailed = false;
            if (!File.Exists(PrevPath)) { why = "還沒有上一份設定（settings.prev.xml；套用預設組合時才會留下）"; return false; }
            string prev, current;
            // 2.22.3 recheck (r4a-5): a read failure (locked, no access) is an I/O failure like settings.xml's, not "unreadable".
            try { prev = File.ReadAllText(PrevPath); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ioFailed = true;
                why = $"settings.prev.xml 讀不到（{e.Message}）；沒有換，兩個檔都沒動";
                return false;
            }
            try { XDocument.Parse(prev); }
            catch (Exception e) { why = $"settings.prev.xml 讀不懂（{e.Message}）；沒有換"; return false; }
            try { current = File.Exists(UserSettings.FilePath) ? Normalised(File.ReadAllText(UserSettings.FilePath)) : Text(Empty()); }
            catch (Exception e)
            {
                ioFailed = true;
                why = $"settings.xml 讀不到（{e.Message}）；沒有換，兩個檔都沒動";
                return false;
            }
            try { WriteText(PrevPath, current); }
            catch (Exception e)
            {
                ioFailed = true;
                why = $"settings.prev.xml 寫不進去（{e.Message}）；沒有換，兩個檔都沒動";
                return false;
            }
            try { WriteText(UserSettings.FilePath, Normalised(prev)); }
            catch (Exception e)
            {
                ioFailed = true;
                string back;
                try
                {
                    WriteText(PrevPath, Normalised(prev));
                    back = "settings.prev.xml 已放回原本的上一份";
                }
                catch (Exception) { back = "settings.prev.xml 現在是目前設定的副本（原本的上一份放不回去）"; }
                why = $"settings.xml 寫不進去（{e.Message}）；沒有換：settings.xml 沒動，{back}";
                return false;
            }
            return true;
        }

        /// <summary>
        /// 2.22.3 review (settings-8): a file's text as <see cref="WriteText"/> stores it (UTF-8): parsed and written again with
        /// a UTF-8 declaration (a "utf-16" one would make the UTF-8 bytes unreadable); text that does not parse is kept as it is.
        /// </summary>
        private static string Normalised(string text)
        {
            try { return Text(XDocument.Parse(text, LoadOptions.PreserveWhitespace).Root); }
            catch (Exception) { return text; }
        }

        /// <summary>A root's document as the file's text (UTF-8 declaration, spacing as loaded).</summary>
        private static string Text(XElement root)
        {
            var doc = root.Document ?? new XDocument(root);
            var sb = new StringBuilder();
            using (var w = new StringWriter(sb)) { doc.Save(w, SaveOptions.DisableFormatting); }
            return sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"");
        }

        /// <summary>Writes a file (its folder made when missing) through a temp file and a replace, so a crash never leaves half a file (also schema.json and, 2.25.0, the main menu's copy).</summary>
        public static void WriteText(string file, string text)
        {
            string temp = file + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            if (File.Exists(file)) { File.Replace(temp, file, null); }
            else { File.Move(temp, file); }
        }
    }
}
