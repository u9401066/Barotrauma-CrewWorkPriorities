using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The files behind the languages: the table shipped with the mod and this machine's choice.</summary>
    internal static partial class Languages
    {
        /// <summary>The file of the choice (one word: auto, or a language's name).</summary>
        private static string ChoicePath => HostFiles.Path("language.txt");

        /// <summary>Reads Texts/Languages.xml; when that fails, English and the source, so the shipped texts still work.</summary>
        private static List<Entry> ReadTable()
        {
            var rows = new List<Entry>();
            try
            {
                foreach (var x in XDocument.Load(Path.Combine(Config.ModDir, "Texts", "Languages.xml")).Root.Elements("language"))
                {
                    string Read(string name) => ((string)x.Attribute(name) ?? "").Trim();
                    string language = Read("name");
                    if (language.Length == 0) { continue; }
                    rows.Add(Row(language, Read("file"), Read("native"), Read("words"), Read("command"), Read("fallback"), Read("cjk") == "true"));
                }
            }
            catch (Exception e) { ModLog.Error("Languages.ReadTable", e); }
            if (!rows.Any(r => r.Name == English)) { rows.Insert(0, Row(English, "English", "English", "en", "", "", false)); }
            if (!rows.Any(r => r.Name == Source)) { rows.Add(Row(Source, "TraditionalChinese", "繁體中文", "zh-tw", "語言", "", true)); }
            return rows;
        }

        /// <summary>One row, with what is left out filled in from the name.</summary>
        private static Entry Row(string name, string file, string native, string words, string command, string fallback, bool cjk)
        {
            file = file.Length > 0 ? file : name.Replace(" ", "");
            native = native.Length > 0 ? native : name;
            var all = new HashSet<string>(words.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal)
            {
                name.ToLowerInvariant(), file.ToLowerInvariant(), native.ToLowerInvariant(),
            };
            return new Entry { Name = name, File = file, Native = native, Words = all, Command = command.ToLowerInvariant(), Fallback = fallback.Length > 0 ? fallback : null, Cjk = cjk };
        }

        /// <summary>This machine's choice as written ("" when there is none or it can't be read).</summary>
        private static string ReadChoice()
        {
            try { return File.Exists(ChoicePath) ? File.ReadAllText(ChoicePath).Trim() : ""; }
            catch (Exception e)
            {
                ModLog.Error("Languages.ReadChoice", e);
                return "";
            }
        }

        /// <summary>
        /// 2.24.0: &lt;Speech language&gt; is gone (it ruled the crew's lines only and left the window in the game's language). A
        /// language a host had set there becomes his choice, once: when nothing was ever chosen on this machine. True when it did.
        /// </summary>
        internal static bool TakeOver(string setting)
        {
            string name = Named(setting);
            if (name == null || File.Exists(ChoicePath)) { return false; }
            Choose(name);
            return true;
        }

        /// <summary>Writes this machine's choice; a disk that refuses costs the choice at the next start, nothing now.</summary>
        private static void WriteChoice(string word)
        {
            try
            {
                UserSettingsFile.WriteText(ChoicePath, word);
            }
            catch (Exception e) { ModLog.Error("Languages.WriteChoice", e); }
        }
    }
}
