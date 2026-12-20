// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §10): cwp_config. No words: both paths and how much the host's file changes; get/set/
// reset <Section>.<attr> [value] (set validates against the schema and writes settings.xml atomically: a temp file, then
// replace, other content and comments kept; the settings reload after); schema writes schema.json next to settings.xml;
// import <edited priorities.xml> writes its differences from the shipped file into settings.xml (attributes, whole profiles
// and child lists; never an older version's default or a retired key, and it says what it left; one-time help, never
// automatic). The shipped priorities.xml is never written.
// 2.22.3 C0 (SPEC-2.22.3 §4.5): set/reset/import write through SettingsService (baseRevision -1: the console; one revision
// counter with the settings window), preset <name> is added, and the file helpers moved to UserSettingsFile. Owner after C0: K2.
// 2.22.3 K2: the lines stay 2.22.2's, followed by the reload's line (SettingsService.LastLoadLine; the service's own [CWP 設定]
// line goes to the log); set to the shipped value removes the override (§3.3) and says so; the overview names the preset.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The console's cwp_config (2.22.2 §10): the host's settings.xml.</summary>
    internal static class ConfigConsole
    {
        /// <summary>Elements copied whole by import (the profiles and their lists).</summary>
        private static readonly string[] wholes = { "Profile", "Job", "Character", "Default", "Fallback", "ManualOnly", "Weapon" };

        /// <summary>
        /// 2.22.2 review (consistency-1): values an older version shipped ("section.attr" in lower case → the old defaults).
        /// An edited copy that still holds one was not the host's choice, so import leaves it (the new default applies).
        /// </summary>
        private static readonly Dictionary<string, string[]> oldDefaults = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["board.kinds"] = new[]
            {
                "treat,carry,seekcare,selfcare,gun,watch,helm,standby,suit,fuel",
                "treat,carry,seekcare,selfcare,gun,watch,helm,standby,suit,fuel,keep,deliver,restock",
            },
        };

        /// <summary>The shipped file.</summary>
        private static string ShippedPath => Path.Combine(Config.ModDir, "priorities.xml");

        /// <summary>cwp_config with its words.</summary>
        internal static string Command(string arg)
        {
            var words = (arg ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            try
            {
                if (words.Length == 0) { return Overview(); }
                switch (words[0].ToLowerInvariant())
                {
                    case "get": return words.Length >= 2 ? Get(words[1]) : Usage();
                    case "set": return words.Length >= 3 ? Set(words[1], string.Join(" ", words.Skip(2))) : Usage();
                    case "reset": return words.Length >= 2 ? Reset(words[1]) : Usage();
                    case "schema": return WriteSchema();
                    case "import": return words.Length >= 2 ? Import(string.Join(" ", words.Skip(1)).Trim('"')) : Usage();
                    case "preset": return words.Length >= 2 ? Preset(words[1]) : Usage();
                    default: return Usage();
                }
            }
            catch (Exception e) { return $"[CWP 設定] cwp_config 失敗：{e.Message}"; }
        }

        private static string Usage() =>
            "[CWP 設定] 用法：cwp_config｜get <段>.<屬性>｜set <段>.<屬性> <值>｜reset <段>.<屬性>｜schema｜import <改過的 priorities.xml 路徑>｜preset vanilla|balanced|autonomy|prev（段可省略：根元素的屬性）";

        /// <summary>The console's name in the settings lines.</summary>
        private const string ConsoleName = "主控台";

        /// <summary>Both paths, the switch and the entries the host's file changes.</summary>
        private static string Overview()
        {
            string user = File.Exists(UserSettings.FilePath) ? (UserSettings.Error != null ? $"讀不懂（{UserSettings.Error}）" : $"覆蓋 {UserSettings.Overrides} 項") : "還沒有這個檔";
            string off = UserSettings.SwitchedOff ? "（<RuntimeFixes usersettings=\"false\">：不讀）" : "";
            var (preset, modified) = SettingsService.PresetNow();
            string named = preset.Length == 0 ? "" : $"｜預設組合：{SettingsService.Display(preset)}{(modified ? "（已修改）" : "")}";
            return $"[CWP 設定] 模組附的設定：{ShippedPath}（CWP 不會改它）｜使用者設定：{UserSettings.FilePath}：{user}{off}{named}｜結構：宣告 {Fixes.All.Count + Fixes.Numbers.Count} 項、讀到 {Schema.ObservedCount} 項";
        }

        /// <summary>Splits "Section.attr" (no dot: a root attribute).</summary>
        private static (string Section, string Attr) Split(string path)
        {
            int dot = path.LastIndexOf('.');
            return dot < 0 ? ("", path) : (path.Substring(0, dot), path.Substring(dot + 1));
        }

        /// <summary>The value in force (the host's value while the file is read, else the shipped one), its source and its schema.</summary>
        private static string Get(string path)
        {
            var (section, attr) = Split(path);
            if (RetiredAnswer(section, attr) is string retired) { return retired; }
            var shipped = XDocument.Load(ShippedPath).Root;
            string shippedValue = Value(shipped, section, attr);
            string userValue = UserSettings.Used && File.Exists(UserSettings.FilePath) ? Value(UserSettingsFile.LoadUser(), section, attr) : null;
            var info = Schema.Find(section, attr);
            string from = userValue != null ? "使用者設定" : shippedValue != null ? "模組附的設定" : "預設值";
            string shown = userValue ?? shippedValue ?? info?.Default ?? "（沒有）";
            string schema = info == null ? "（結構裡沒有這一項）" : $"（{info.Type.ToString().ToLowerInvariant()}，預設 {info.Default}{Range(info)}{(string.IsNullOrEmpty(info.Words) ? "" : "，" + info.Words)}）";
            return $"[CWP 設定] {Name(section, attr)} = {shown}，來自{from}{schema}";
        }

        /// <summary>
        /// 2.22.9 review (settings-7): the answer for a retired key (null: not retired): a 2.22.9 fix is always on, an older
        /// row's behaviour was removed; either way the file's value is ignored.
        /// </summary>
        private static string RetiredAnswer(string section, string attr)
        {
            if (!SectionReader.IsRetired(section, attr)) { return null; }
            string version = Fixes.RetiredVersion(section + "." + attr);
            return version == "2.22.9"
                ? $"[CWP 設定] {Name(section, attr)}（{Fixes.RetiredWords(section + "." + attr)}）已在 2.22.9 退役：一律開，設定檔裡的值被忽略"
                : $"[CWP 設定] {Name(section, attr)} 已{(version != null ? $"在 {version} " : "")}移除（那個行為已經刪掉），設定檔裡的值被忽略";
        }

        /// <summary>Writes one value into the host's file after checking it against the schema, then reloads.</summary>
        private static string Set(string path, string value)
        {
            var (section, attr) = Split(path);
            if (RetiredAnswer(section, attr) is string retired) { return retired + "；沒有寫入"; }
            var info = Schema.Find(section, attr);
            if (info == null) { return $"[CWP 設定] 不認得 {Name(section, attr)}（cwp_config schema 列出全部）；沒有寫入"; }
            // 2.22.2 review (foundation-11): this switch decides whether settings.xml is read, so only the shipped file holds it.
            if (info.Section.Equals("RuntimeFixes", StringComparison.OrdinalIgnoreCase) && info.Attr.Equals("usersettings", StringComparison.OrdinalIgnoreCase))
            {
                return $"[CWP 設定] {Name(info.Section, info.Attr)} 只從模組附的 priorities.xml 讀（它決定要不要讀 {UserSettings.Shown}）；沒有寫入";
            }
            string why = Schema.Validate(info, value, out string normal);
            if (why != null) { return $"[CWP 設定] {Name(info.Section, info.Attr)} 不能設成「{value}」：{why}；沒有寫入"; }
            var verdict = SettingsService.Apply(new[] { new SettingEdit(info.Key, normal) }, -1, ConsoleName);
            if (!verdict.Ok) { return verdict.Line; }
            // 2.22.3 (§3.3): the shipped value leaves no override behind.
            if (SettingsService.Effective(info, normal, Config.TopPriority) == SettingsService.ShippedOf(info))
            {
                return $"[CWP 設定] {Name(info.Section, info.Attr)}=\"{normal}\" 和模組附的值一樣：{UserSettings.Shown} 不留這一項{Loaded()}";
            }
            return $"[CWP 設定] 已寫入 {UserSettings.Shown}：{Name(info.Section, info.Attr)}=\"{normal}\"{Loaded()}";
        }

        /// <summary>Removes one value from the host's file (the shipped value applies again), then reloads.</summary>
        private static string Reset(string path)
        {
            var (section, attr) = Split(path);
            if (!File.Exists(UserSettings.FilePath)) { return "[CWP 設定] 還沒有使用者設定檔，沒有東西要還原"; }
            var element = UserSettingsFile.ElementOf(UserSettingsFile.LoadUser(), section, create: false);
            var a = element?.Attributes().FirstOrDefault(x => x.Name.LocalName.Equals(attr, StringComparison.OrdinalIgnoreCase));
            if (a == null) { return $"[CWP 設定] 使用者設定裡沒有 {Name(section, attr)}"; }
            var verdict = SettingsService.Reset(new[] { string.IsNullOrEmpty(section) ? attr : section + "." + attr }, -1, ConsoleName);
            if (!verdict.Ok) { return verdict.Line; }
            return $"[CWP 設定] 已從 {UserSettings.Shown} 拿掉 {Name(section, attr)}（改回模組附的值）{Loaded()}";
        }

        /// <summary>2.22.3 (K2, §3.4): applies a preset (vanilla | balanced | autonomy | prev) through the settings service.</summary>
        private static string Preset(string name)
        {
            var verdict = SettingsService.ApplyPreset(name.ToLowerInvariant(), -1, ConsoleName);
            return verdict.Ok ? verdict.Line + Loaded() : verdict.Line;
        }

        /// <summary>"\n" and the reload's line after a write ("" when the file did not change, so nothing was reloaded).</summary>
        private static string Loaded() => SettingsService.LastLoadLine.Length > 0 ? "\n" + SettingsService.LastLoadLine : "（檔案沒有變，不用重新載入）";

        /// <summary>schema.json next to settings.xml.</summary>
        private static string WriteSchema()
        {
            Directory.CreateDirectory(UserSettings.Folder);
            string file = Path.Combine(UserSettings.Folder, "schema.json");
            UserSettingsFile.WriteText(file, Schema.Json());
            return $"[CWP 設定] 已寫出 {file}（{Schema.All.Count} 項）";
        }

        /// <summary>
        /// The differences of an edited priorities.xml from the shipped one into the host's file: root and section attributes
        /// that differ, profile elements that differ (copied whole) and (2.22.2 review, foundation-10) a section's child list
        /// that differs (copied whole, as settings.xml merges it). Not imported, and said: a value an older version shipped
        /// (consistency-1), a key that is retired, and attributes the copy lacks. Never automatic.
        /// </summary>
        private static string Import(string path)
        {
            if (!File.Exists(path)) { return $"[CWP 設定] 找不到 {path}"; }
            var edited = XDocument.Load(path).Root;
            var shipped = XDocument.Load(ShippedPath).Root;
            if (edited == null || shipped == null) { return "[CWP 設定] 檔案是空的"; }
            var user = UserSettingsFile.LoadUser();
            var taken = new List<string>();
            var oldDefault = new List<string>();
            var retired = new List<string>();
            var lacking = new List<string>();
            string newKinds = null;
            void TakeAttr(XElement target, string section, XAttribute a)
            {
                string name = Name(section, a.Name.LocalName);
                if (SectionReader.IsRetired(section, a.Name.LocalName)) { retired.Add(name); return; }
                if (oldDefaults.TryGetValue(Key(section, a.Name.LocalName), out var olds) && olds.Contains(Normal(a.Value))) { oldDefault.Add(name); return; }
                target.SetAttributeValue(a.Name, a.Value);
                taken.Add(name);
                // A kinds list of the host's own still turns off what this version added: said, so he can add it back.
                if (Key(section, a.Name.LocalName) == "board.kinds")
                {
                    string now = Config.Children(shipped, "Board").LastOrDefault()?.Attribute("kinds")?.Value;
                    var added = Normal(now).Split(',').Except(Normal(a.Value).Split(',')).Where(k => k.Length > 0).ToList();
                    if (added.Count > 0) { newKinds = string.Join(", ", added); }
                }
            }
            foreach (var a in edited.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName != "version"))
            {
                if (shipped.Attribute(a.Name)?.Value != a.Value) { TakeAttr(user, "", a); }
            }
            foreach (var e in edited.Elements())
            {
                string tag = e.Name.LocalName;
                if (wholes.Contains(tag, StringComparer.OrdinalIgnoreCase))
                {
                    if (Config.Children(shipped, tag).Any(s => XNode.DeepEquals(s, e))) { continue; }
                    user.Add(new XElement(e));
                    taken.Add($"<{tag}{Id(e)}>");
                    continue;
                }
                var original = Config.Children(shipped, tag).LastOrDefault();
                foreach (var a in e.Attributes().Where(a => !a.IsNamespaceDeclaration))
                {
                    if (original?.Attribute(a.Name)?.Value == a.Value) { continue; }
                    TakeAttr(UserSettingsFile.ElementOf(user, tag, create: true), tag, a);
                }
                foreach (var a in original?.Attributes().Where(a => !a.IsNamespaceDeclaration) ?? Enumerable.Empty<XAttribute>())
                {
                    if (e.Attribute(a.Name) == null) { lacking.Add(Name(tag, a.Name.LocalName)); }
                }
                // A child list (<Escort><Carry/>…) that differs from the shipped one goes whole, as settings.xml merges it.
                foreach (var group in e.Elements().GroupBy(c => c.Name.LocalName, StringComparer.OrdinalIgnoreCase))
                {
                    var shippedGroup = original == null ? new List<XElement>() : Config.Children(original, group.Key).ToList();
                    var mine = group.ToList();
                    if (mine.Count == shippedGroup.Count && mine.Zip(shippedGroup, (x, y) => XNode.DeepEquals(x, y)).All(same => same)) { continue; }
                    var target = UserSettingsFile.ElementOf(user, tag, create: true);
                    foreach (var old in Config.Children(target, group.Key).ToList()) { old.Remove(); }
                    foreach (var child in mine) { target.Add(new XElement(child)); }
                    taken.Add($"<{tag}><{group.Key}>×{mine.Count}");
                }
            }
            var notes = new List<string>();
            if (oldDefault.Count > 0) { notes.Add($"舊版的預設值沒匯入（用這版的）：{string.Join("、", oldDefault)}"); }
            if (newKinds != null) { notes.Add($"匯入的 <Board kinds> 沒有這版的工作種類 {newKinds}：這些工作不上工作板（要的話用 cwp_config set Board.kinds 加回去）"); }
            if (retired.Count > 0) { notes.Add($"已移除的設定沒匯入：{string.Join("、", retired)}"); }
            if (lacking.Count > 0) { notes.Add($"舊檔沒有、這版有的屬性（新版加的，或你刪掉的；刪掉的請用 cwp_config set 設回）：{string.Join("、", lacking.Take(12))}{(lacking.Count > 12 ? $"…等 {lacking.Count} 項" : "")}"); }
            string said = notes.Count > 0 ? "\n[CWP 設定] " + string.Join("\n[CWP 設定] ", notes) : "";
            if (taken.Count == 0) { return "[CWP 設定] 這個檔和模組附的設定一樣，沒有要匯入的" + said; }
            var verdict = SettingsService.Import(user, -1, ConsoleName);
            if (!verdict.Ok) { return verdict.Line + said; }
            return $"[CWP 設定] 已匯入 {taken.Count} 項差異到 {UserSettings.Shown}：{string.Join("、", taken.Take(20))}{(taken.Count > 20 ? "…" : "")}" +
                $"（之後改設定請改這個檔，模組更新不會蓋掉它）{said}{Loaded()}";
        }

        /// <summary>"section.attr" in lower case.</summary>
        private static string Key(string section, string attr) => (section ?? "").ToLowerInvariant() + "." + (attr ?? "").ToLowerInvariant();

        /// <summary>A list value compared without spaces and case.</summary>
        private static string Normal(string value) => string.Join(",", (value ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

        /// <summary>" id" of a whole element (its identifier or name), for the import line.</summary>
        private static string Id(XElement e)
        {
            string id = (string)e.Attribute("id") ?? (string)e.Attribute("identifier") ?? (string)e.Attribute("name");
            return string.IsNullOrEmpty(id) ? "" : " " + id;
        }

        /// <summary>An attribute's value in a root (null: not there).</summary>
        private static string Value(XElement root, string section, string attr)
        {
            var e = string.IsNullOrEmpty(section) ? root : Config.Children(root, section).LastOrDefault();
            return e?.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(attr, StringComparison.OrdinalIgnoreCase))?.Value;
        }

        /// <summary>"&lt;Section attr&gt;" (or the root's attribute).</summary>
        private static string Name(string section, string attr) => string.IsNullOrEmpty(section) ? $"<CrewWorkPriorities {attr}>" : $"<{section} {attr}>";

        /// <summary>"，0 到 300" for a number with a range.</summary>
        private static string Range(SettingInfo s) =>
            float.IsNaN(s.Min) && float.IsNaN(s.Max) ? "" : $"，{(float.IsNaN(s.Min) ? "…" : s.Min.ToString(System.Globalization.CultureInfo.InvariantCulture))} 到 {(float.IsNaN(s.Max) ? "…" : s.Max.ToString(System.Globalization.CultureInfo.InvariantCulture))}";
    }
}
