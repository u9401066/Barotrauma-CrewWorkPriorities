// contract 2.22.3 C0 (SPEC-2.22.3 §4.4): ConfigConsole's private file helpers, extracted with their behaviour unchanged, so
// the settings service and cwp_config write settings.xml through one place (A8: File. writes to settings.xml only here).
// Owner after C0: K2. Ref R30: SaveUtil.cs DefaultSaveFolder (the same folder on a listen server's client and server).
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The host's settings.xml as a document (2.22.3 §4.4): loaded with its comments and spacing, a section's element found
    /// or made, and written atomically (a temp file, then a replace).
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
            return new XDocument(new XElement("CrewWorkPriorities", new XAttribute("version", Config.ModVersion))).Root;
        }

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
            var doc = root.Document ?? new XDocument(root);
            var sb = new StringBuilder();
            using (var w = new StringWriter(sb)) { doc.Save(w, SaveOptions.DisableFormatting); }
            WriteText(UserSettings.FilePath, sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\""));
        }

        /// <summary>Writes a file through a temp file and a replace, so a crash never leaves half a file (also schema.json).</summary>
        public static void WriteText(string file, string text)
        {
            string temp = file + ".tmp";
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            if (File.Exists(file)) { File.Replace(temp, file, null); }
            else { File.Move(temp, file); }
        }
    }
}
