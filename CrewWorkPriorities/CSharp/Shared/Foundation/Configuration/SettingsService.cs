// contract 2.22.3 C0 (SPEC-2.22.3 §3.3, §4.3), frozen; owner after C0: K2. The only writer of settings.xml besides cwp_config,
// which routes through it since C0 (one revision counter for both). C0 implements what cwp_config did before (validate, write
// atomically, reload) plus the revision, the staleness check and Changed; K2 completes the rest (the shipped-equal removal,
// presets, the snapshot's rows, the round line and the [CWP 設定] lines). Callers of Apply (A8): ConfigConsole, Compat.Settings
// and the single-player window (App/Settings).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One edit of the settings window or the console: a key and its new value (null: back to the shipped value).</summary>
    internal readonly struct SettingEdit
    {
        /// <summary>The setting's key ("shipfixes.evacmargin"; a root attribute: "enabled").</summary>
        public readonly string Key;
        /// <summary>The new value as written in the file (null: reset to the shipped value).</summary>
        public readonly string Value;

        /// <summary>Builds an edit.</summary>
        public SettingEdit(string key, string value)
        {
            Key = key;
            Value = value;
        }
    }

    /// <summary>One row of the settings snapshot (2.22.3 §4.3): the schema's description of a setting and its values now.</summary>
    internal sealed class SettingRow
    {
        /// <summary>The key, its element and attribute, the shipped value, the value in force and the schema's words.</summary>
        public string Key, Section, Attr, Shipped, Value, Words;
        /// <summary>The allowed words (choices; null: any).</summary>
        public string[] Choices;
        /// <summary>The type.</summary>
        public SettingType Type;
        /// <summary>The kind (the window's grouping).</summary>
        public SettingKind Kind;
        /// <summary>The window's tab.</summary>
        public SettingTab Tab;
        /// <summary>The order in the window.</summary>
        public int Order;
        /// <summary>The bounds of a number (NaN: none).</summary>
        public float Min = float.NaN, Max = float.NaN;
        /// <summary>When a change takes effect.</summary>
        public SettingApplies Applies;
        /// <summary>The value comes from the host's settings.xml.</summary>
        public bool FromUser;
    }

    /// <summary>The settings as one reader sees them (2.22.3 §4.3): versions, revision, preset, access and the rows.</summary>
    internal sealed class SettingsSnapshot
    {
        /// <summary>The schema's version, the mod's version and the preset last applied ("" when none).</summary>
        public string SchemaVersion, ModVersion, Preset;
        /// <summary>The settings' revision.</summary>
        public int Revision;
        /// <summary>The preset was changed afterwards ("（已修改）"); this reader may edit.</summary>
        public bool PresetModified, MayEdit;
        /// <summary>"ok" | "noowner" | "notowner" | "disabled" | "timeout".</summary>
        public string Reason;
        /// <summary>Every setting.</summary>
        public IReadOnlyList<SettingRow> Rows;
    }

    /// <summary>The result of one write (2.22.3 §4.3): whether it went through, the revision after it, its line and the keys refused.</summary>
    internal readonly struct SettingsVerdict
    {
        /// <summary>Something was written.</summary>
        public readonly bool Ok;
        /// <summary>The revision after the write (unchanged when nothing was written).</summary>
        public readonly int Revision;
        /// <summary>The line to show (Traditional Chinese).</summary>
        public readonly string Line;
        /// <summary>The keys refused, each with why.</summary>
        public readonly IReadOnlyList<(string Key, string Why)> Rejected;

        /// <summary>Builds a verdict.</summary>
        public SettingsVerdict(bool ok, int revision, string line, IReadOnlyList<(string Key, string Why)> rejected = null)
        {
            Ok = ok;
            Revision = revision;
            Line = line ?? "";
            Rejected = rejected ?? Array.Empty<(string, string)>();
        }
    }

    /// <summary>
    /// The settings service (2.22.3 §3.3): reads the settings as a snapshot and writes the host's settings.xml for the console,
    /// the server's sync and the single-player window, with one revision counter.
    /// </summary>
    internal static class SettingsService
    {
        /// <summary>The line of a write refused because another write came first.</summary>
        internal const string StaleLine = "[CWP 設定] 設定剛被別人改過，已重新載入，請再套用一次";

        /// <summary>The settings' revision: +1 on every successful write and on every reload of an edited file.</summary>
        public static int Revision { get; private set; }

        /// <summary>After every successful write or external reload.</summary>
        public static event Action Changed;

        /// <summary>The settings now, as <paramref name="mayEdit"/> may see them (C0: no rows yet; K2 fills them).</summary>
        public static SettingsSnapshot State(bool mayEdit, string reason = "ok") => new SettingsSnapshot
        {
            SchemaVersion = Schema.Version, ModVersion = Config.ModVersion, Preset = "", Revision = Revision, MayEdit = mayEdit,
            Reason = reason ?? "ok", Rows = Array.Empty<SettingRow>(),
        };

        /// <summary>
        /// Writes the edits into the host's file (each checked against the schema; a bad one is refused alone), then reloads.
        /// <paramref name="baseRevision"/> &lt; 0: the console (no staleness check). <paramref name="who"/>: a name for the lines.
        /// </summary>
        public static SettingsVerdict Apply(IReadOnlyList<SettingEdit> edits, int baseRevision, string who)
        {
            if (Stale(baseRevision)) { return new SettingsVerdict(false, Revision, StaleLine); }
            var rejected = new List<(string, string)>();
            var root = UserSettingsFile.LoadUser();
            int written = 0;
            foreach (var edit in edits ?? Array.Empty<SettingEdit>())
            {
                var info = Schema.ByKey(edit.Key);
                if (info == null) { rejected.Add((edit.Key, "不認得")); continue; }
                // 2.22.2 review (foundation-11): this switch decides whether settings.xml is read, so only the shipped file holds it.
                if (info.Key == "runtimefixes.usersettings") { rejected.Add((edit.Key, "只從模組附的 priorities.xml 讀")); continue; }
                if (edit.Value == null)
                {
                    if (RemoveAttribute(root, info.Key)) { written++; }
                    continue;
                }
                string why = Schema.Validate(info, edit.Value, out string normal);
                if (why != null) { rejected.Add((edit.Key, why)); continue; }
                UserSettingsFile.ElementOf(root, info.Section, create: true).SetAttributeValue(info.Attr, normal);
                written++;
            }
            if (written == 0)
            {
                return new SettingsVerdict(false, Revision, $"[CWP 設定] 沒有寫入{(rejected.Count > 0 ? "：" + string.Join("、", rejected.Select(r => $"{r.Item1}（{r.Item2}）")) : "")}", rejected);
            }
            return Write(root, rejected);
        }

        /// <summary>Removes keys from the host's file (their shipped values apply again; null: every key the schema lists), then reloads.</summary>
        public static SettingsVerdict Reset(IReadOnlyList<string> keys, int baseRevision, string who)
        {
            if (Stale(baseRevision)) { return new SettingsVerdict(false, Revision, StaleLine); }
            if (!File.Exists(UserSettings.FilePath)) { return new SettingsVerdict(false, Revision, "[CWP 設定] 還沒有使用者設定檔，沒有東西要還原"); }
            var root = UserSettingsFile.LoadUser();
            int removed = 0;
            foreach (var key in keys ?? Schema.All.Select(s => s.Key).ToList())
            {
                if (RemoveAttribute(root, key)) { removed++; }
            }
            if (removed == 0) { return new SettingsVerdict(false, Revision, "[CWP 設定] 使用者設定裡沒有要還原的項目"); }
            return Write(root, null);
        }

        /// <summary>Applies a preset (vanilla | balanced | autonomy | prev; §3.4). C0: not yet (K2).</summary>
        public static SettingsVerdict ApplyPreset(string name, int baseRevision, string who) =>
            new SettingsVerdict(false, Revision, $"[CWP 設定] 預設組合「{name}」還不能套用（2.22.3 開發中）");

        /// <summary>
        /// 2.22.3 C0 (addition to §4.3, for cwp_config import): writes a whole edited document of the host's file (made from
        /// <see cref="UserSettingsFile.LoadUser"/>), then reloads.
        /// </summary>
        public static SettingsVerdict Import(XElement root, int baseRevision, string who)
        {
            if (Stale(baseRevision)) { return new SettingsVerdict(false, Revision, StaleLine); }
            return root == null ? new SettingsVerdict(false, Revision, "[CWP 設定] 沒有內容") : Write(root, null);
        }

        /// <summary>The round's line ("設定：改了 N 次…"); null when nothing changed this round (C0: always null; K2).</summary>
        public static string RoundLine() => null;

        /// <summary>Config.PollForChanges reloaded an edited file (priorities.xml or settings.xml): a new revision.</summary>
        internal static void NoteExternalReload()
        {
            Revision++;
            Raise();
        }

        /// <summary>A write based on another revision than the current one (the console passes a negative one: never stale).</summary>
        private static bool Stale(int baseRevision) => baseRevision >= 0 && baseRevision != Revision;

        /// <summary>Writes the file, reloads the settings, counts the revision and tells the listeners; the line is the load's.</summary>
        private static SettingsVerdict Write(XElement root, List<(string, string)> rejected)
        {
            UserSettingsFile.WriteAtomic(root);
            string loaded = Config.Load();
            Revision++;
            Raise();
            return new SettingsVerdict(true, Revision, loaded, rejected);
        }

        /// <summary>Removes one key's attribute from the host's file (and its element when that is left empty); false when it isn't there.</summary>
        private static bool RemoveAttribute(XElement root, string key)
        {
            if (string.IsNullOrEmpty(key)) { return false; }
            int dot = key.LastIndexOf('.');
            string section = dot < 0 ? "" : key.Substring(0, dot), attr = dot < 0 ? key : key.Substring(dot + 1);
            var element = UserSettingsFile.ElementOf(root, section, create: false);
            var a = element?.Attributes().FirstOrDefault(x => x.Name.LocalName.Equals(attr, StringComparison.OrdinalIgnoreCase));
            if (a == null) { return false; }
            a.Remove();
            if (element != root && !element.HasAttributes && !element.HasElements) { element.Remove(); }
            return true;
        }

        /// <summary>Tells the listeners (the server's sync), each failure caught.</summary>
        private static void Raise()
        {
            try { Changed?.Invoke(); }
            catch (Exception e) { ModLog.Error("SettingsService.Changed", e); }
        }
    }
}
