// contract 2.22.3 C0 (SPEC-2.22.3 §3.3, §4.3), frozen; owner after C0: K2. The only writer of settings.xml besides cwp_config,
// which routes through it since C0 (one revision counter for both). C0 implements what cwp_config did before (validate, write
// atomically, reload) plus the revision, the staleness check and Changed; K2 completes the rest (the shipped-equal removal,
// presets, the snapshot's rows, the round line and the [CWP 設定] lines). Callers of Apply (A8): ConfigConsole, Compat.Settings
// and the single-player window (App/Settings).
// 2.22.3 K2: complete (§3.3, §3.4, §8.1): a value equal to the shipped one removes its override, a write that changes nothing
// leaves the file alone (the revision still rises), presets with settings.prev.xml, the [CWP 設定] lines with what changed,
// refusals counted for the round line. The reading half (snapshot rows, values as the readers read them, the round line) is
// in SettingsService.State.cs.
using Microsoft.Xna.Framework;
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
    /// the server's sync and the single-player window, with one revision counter. This part: the writes.
    /// </summary>
    internal static partial class SettingsService
    {
        /// <summary>The line of a write refused because another write came first.</summary>
        internal const string StaleLine = "[CWP 設定] 設定剛被別人改過，已重新載入，請再套用一次";

        /// <summary>The one setting only the shipped file holds (it decides whether settings.xml is read; 2.22.2 foundation-11).</summary>
        private const string UserSettingsKey = "runtimefixes.usersettings";

        /// <summary>The settings' revision: +1 on every successful write and on every reload of an edited file.</summary>
        public static int Revision { get; private set; }

        /// <summary>After every successful write or external reload.</summary>
        public static event Action Changed;

        /// <summary>2.22.3 (K2): the last write's reload line (Config.Load's text; "" when the write changed no file); cwp_config prints it.</summary>
        internal static string LastLoadLine { get; private set; } = "";

        /// <summary>
        /// Writes the edits into the host's file (each checked against the schema; a bad one is refused alone; a value equal to
        /// the shipped one, or null, removes the override), then reloads. <paramref name="baseRevision"/> &lt; 0: the console
        /// (no staleness check). <paramref name="who"/>: a name for the lines.
        /// </summary>
        public static SettingsVerdict Apply(IReadOnlyList<SettingEdit> edits, int baseRevision, string who)
        {
            if (Stale(baseRevision)) { return StaleVerdict(baseRevision); }
            var root = UserSettingsFile.TryLoadUser(out string bad);
            if (root == null) { return Refuse(bad, "[CWP 設定] " + bad); }
            var rejected = new List<(string, string)>();
            var shown = new List<string>();
            void Reject(string key, string value, string why)
            {
                rejected.Add((key, why));
                shown.Add(value == null ? $"{key}（{why}）" : $"{key}={value} {why}");
            }
            int taken = 0;
            foreach (var edit in edits ?? Array.Empty<SettingEdit>())
            {
                var info = Schema.ByKey(edit.Key);
                string value = edit.Value?.Trim();
                if (info == null) { Reject(edit.Key ?? "", value, "不認得"); continue; }
                if (info.Key == UserSettingsKey) { Reject(info.Key, value, "只從模組附的 priorities.xml 讀"); continue; }
                string normal = null;
                if (value != null)
                {
                    string why = Schema.Validate(info, value, out normal);
                    if (why != null) { Reject(info.Key, value, why); continue; }
                }
                // §3.3: back to the shipped value leaves no override behind (and the element goes when it is left empty).
                if (normal == null || Effective(info, normal, Config.TopPriority) == ShippedOf(info)) { RemoveAttribute(root, info.Section, info.Attr); }
                else { SetAttribute(root, info, normal); }
                taken++;
            }
            string refused = null;
            if (rejected.Count > 0)
            {
                refusals++;
                refused = $"[CWP 設定] 拒絕 {rejected.Count} 項：{string.Join("、", shown.Take(8))}{(shown.Count > 8 ? "…" : "")}";
                Log.Key(LogArea.Safety, refused, Color.Orange);
            }
            if (taken == 0) { return new SettingsVerdict(false, Revision, refused ?? "[CWP 設定] 沒有要改的項目", rejected); }
            var changes = Commit(root, baseRevision < 0);
            var done = Done(ChangeLine(Who(who), "改了", changes), changes.Count, rejected);
            return refused == null ? done : new SettingsVerdict(true, done.Revision, done.Line + "\n" + refused, rejected);
        }

        /// <summary>
        /// Removes keys from the host's file (their shipped values apply again; null: every key the schema lists), then
        /// reloads. A key the schema doesn't know is still removed when the file has it (a typo left behind).
        /// </summary>
        public static SettingsVerdict Reset(IReadOnlyList<string> keys, int baseRevision, string who)
        {
            if (Stale(baseRevision)) { return StaleVerdict(baseRevision); }
            if (!File.Exists(UserSettings.FilePath)) { return new SettingsVerdict(false, Revision, "[CWP 設定] 還沒有使用者設定檔，沒有東西要還原"); }
            var root = UserSettingsFile.TryLoadUser(out string bad);
            if (root == null) { return Refuse(bad, "[CWP 設定] " + bad); }
            int removed = 0;
            foreach (var key in keys ?? Schema.All.Select(s => s.Key).ToList())
            {
                if (string.IsNullOrEmpty(key)) { continue; }
                var info = Schema.ByKey(key);
                int dot = key.LastIndexOf('.');
                string section = info?.Section ?? (dot < 0 ? "" : key.Substring(0, dot)), attr = info?.Attr ?? (dot < 0 ? key : key.Substring(dot + 1));
                if (RemoveAttribute(root, section, attr)) { removed++; }
            }
            if (removed == 0) { return new SettingsVerdict(false, Revision, "[CWP 設定] 使用者設定裡沒有要還原的項目"); }
            var changes = Commit(root, baseRevision < 0);
            return Done(ChangeLine(Who(who), "還原了", changes), changes.Count);
        }

        /// <summary>
        /// Applies a preset (§3.4: vanilla | balanced | autonomy): the host's file is copied to settings.prev.xml, its schema-listed
        /// attributes removed (profiles and other elements stay), the preset's laid over, preset="name" set; one write, one
        /// reload. "prev" swaps settings.xml and settings.prev.xml.
        /// </summary>
        public static SettingsVerdict ApplyPreset(string name, int baseRevision, string who)
        {
            name = (name ?? "").Trim().ToLowerInvariant();
            if (Stale(baseRevision)) { return StaleVerdict(baseRevision); }
            bool console = baseRevision < 0;
            if (name == "prev")
            {
                var before = Values();
                if (!UserSettingsFile.SwapPrev(out string why)) { return new SettingsVerdict(false, Revision, "[CWP 設定] " + why); }
                Reload(console);
                var swapped = Changes(before);
                presets++;
                return Done($"[CWP 設定] {Who(who)} 換回上一份設定（剛才的存為 settings.prev.xml）{Summary(swapped)}{PresetTail()}{Tail()}", 0);
            }
            if (Array.IndexOf(SettingsPresets.Names, name) < 0)
            {
                return new SettingsVerdict(false, Revision, $"[CWP 設定] 不認得預設組合「{name}」（可用 vanilla、balanced、autonomy、prev）");
            }
            var preset = SettingsPresets.Load(name);
            if (preset == null) { return new SettingsVerdict(false, Revision, $"[CWP 設定] 讀不到預設組合檔 Presets/{name}.xml（模組檔案不完整？）"); }
            var root = UserSettingsFile.TryLoadUser(out string bad);
            if (root == null) { return Refuse(bad, "[CWP 設定] " + bad); }
            UserSettingsFile.SavePrev();
            SettingsPresets.Strip(root);
            SettingsPresets.Overlay(root, preset);
            root.SetAttributeValue("preset", name);
            var changes = Commit(root, console);
            presets++;
            string vanilla = name == "vanilla" ? "｜下一回合起 CWP 停用（載入時已做的內容修正要重開遊戲才會拿掉）" : "";
            return Done($"[CWP 設定] {Who(who)} 套用預設組合「{Display(name)}」（舊檔存為 settings.prev.xml）{Summary(changes)}{vanilla}{Tail()}", 0);
        }

        /// <summary>
        /// 2.22.3 C0 (addition to §4.3, for cwp_config import): writes a whole edited document of the host's file (made from
        /// <see cref="UserSettingsFile.LoadUser"/>), then reloads.
        /// </summary>
        public static SettingsVerdict Import(XElement root, int baseRevision, string who)
        {
            if (Stale(baseRevision)) { return StaleVerdict(baseRevision); }
            if (root == null) { return new SettingsVerdict(false, Revision, "[CWP 設定] 沒有內容"); }
            var changes = Commit(root, baseRevision < 0);
            return Done(ChangeLine(Who(who), "匯入，改了", changes), changes.Count);
        }

        /// <summary>Config.PollForChanges reloaded an edited file (priorities.xml or settings.xml): a new revision.</summary>
        internal static void NoteExternalReload()
        {
            Revision++;
            Raise();
        }

        /// <summary>
        /// 2.22.3 (K2, §8.1): a refused write: "[CWP 設定] 拒絕：<paramref name="why"/>" in the log, counted for the round line;
        /// the verdict carries <paramref name="shown"/> (the line the sender sees).
        /// </summary>
        internal static SettingsVerdict Refuse(string why, string shown)
        {
            refusals++;
            Log.Key(LogArea.Safety, $"[CWP 設定] 拒絕：{why}", Color.Orange);
            return new SettingsVerdict(false, Revision, shown);
        }

        /// <summary>A write based on another revision than the current one (the console passes a negative one: never stale).</summary>
        private static bool Stale(int baseRevision) => baseRevision >= 0 && baseRevision != Revision;

        /// <summary>The refusal of a stale write (§8.1: "拒絕：版本過期（基準 12，目前 13）"; the sender sees <see cref="StaleLine"/>).</summary>
        private static SettingsVerdict StaleVerdict(int baseRevision) => Refuse($"版本過期（基準 {baseRevision}，目前 {Revision}）", StaleLine);

        /// <summary>
        /// Writes the host's file when it differs and reloads the settings then; returns what changed in force ("key a→b", in
        /// the window's order; empty when nothing did or the reload failed).
        /// </summary>
        private static List<string> Commit(XElement root, bool console)
        {
            var before = Values();
            LastLoadLine = "";
            if (UserSettingsFile.WriteIfChanged(root)) { Reload(console); }
            return Changes(before);
        }

        /// <summary>Reloads the settings; the load line goes to the log unless the console prints it itself (<see cref="LastLoadLine"/>).</summary>
        private static void Reload(bool console)
        {
            LastLoadLine = Config.Load() ?? "";
            if (!console) { Config.Report(LastLoadLine); }
        }

        /// <summary>A successful write: the revision, the round's counts, the line in the log, the listeners told.</summary>
        private static SettingsVerdict Done(string line, int keys, IReadOnlyList<(string Key, string Why)> rejected = null)
        {
            Revision++;
            if (keys > 0)
            {
                edits++;
                keysChanged += keys;
            }
            Log.Key(LogArea.Safety, line, Color.LightGreen);
            Raise();
            return new SettingsVerdict(true, Revision, line, rejected);
        }

        /// <summary>"[CWP 設定] 房主 Eric 改了 3 項：shipfixes.evacmargin 15→20、…（預設組合：平衡（已修改））" (§8.1).</summary>
        private static string ChangeLine(string who, string did, List<string> changes) => changes.Count == 0
            ? $"[CWP 設定] {who} 套用：沒有改變（和現在一樣）{Tail()}"
            : $"[CWP 設定] {who} {did} {changes.Count} 項：{List(changes)}{PresetTail()}{Tail()}";

        /// <summary>"｜改了 N 項：…" after a preset's line ("｜設定沒有改變" when none).</summary>
        private static string Summary(List<string> changes) => changes.Count == 0 ? "｜設定沒有改變" : $"｜改了 {changes.Count} 項：{List(changes)}";

        /// <summary>The first eight changes, then how many in all.</summary>
        private static string List(List<string> changes) =>
            string.Join("、", changes.Take(8)) + (changes.Count > 8 ? $"…等 {changes.Count} 項" : "");

        /// <summary>"（預設組合：平衡（已修改））" while the host's file names a preset, else "".</summary>
        private static string PresetTail()
        {
            var (preset, modified) = PresetNow();
            return preset.Length == 0 ? "" : $"（預設組合：{Display(preset)}{(modified ? "（已修改）" : "")}）";
        }

        /// <summary>What the line must also say: the reload failed (the old settings stay), or the file isn't read at all.</summary>
        private static string Tail() =>
            (LastLoadLine.Length > 0 && !Config.LastLoadOk ? "（重新載入失敗：舊設定照用，原因見上面）" : "") +
            (UserSettings.SwitchedOff ? $"（priorities.xml 設了 usersettings=\"false\"：{UserSettings.Shown} 現在不會被讀）" : "");

        /// <summary>A name for the lines ("有人" when none was given).</summary>
        private static string Who(string who) => string.IsNullOrWhiteSpace(who) ? "有人" : who.Trim();

        /// <summary>
        /// Sets a setting's attribute in the host's file on the section's last element (made when missing), the same name in
        /// any other case removed first from every element of the section (the readers read the exact name only).
        /// </summary>
        private static void SetAttribute(XElement root, SettingInfo info, string normal)
        {
            foreach (var e in Elements(root, info.Section))
            {
                foreach (var a in e.Attributes().Where(a => a.Name.LocalName.Equals(info.Attr, StringComparison.OrdinalIgnoreCase)).ToList()) { a.Remove(); }
            }
            UserSettingsFile.ElementOf(root, info.Section, create: true).SetAttributeValue(info.Attr, normal);
        }

        /// <summary>
        /// Removes one attribute (any case) from every element of its section in the host's file, and an element left with
        /// nothing (no attribute, child or comment); false when it isn't there.
        /// </summary>
        private static bool RemoveAttribute(XElement root, string section, string attr)
        {
            bool removed = false;
            foreach (var e in Elements(root, section))
            {
                var found = e.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName.Equals(attr, StringComparison.OrdinalIgnoreCase)).ToList();
                if (found.Count == 0) { continue; }
                foreach (var a in found) { a.Remove(); }
                removed = true;
                if (e != root && !e.HasAttributes && !e.HasElements && !e.Nodes().OfType<XComment>().Any()) { e.Remove(); }
            }
            return removed;
        }

        /// <summary>The section's elements in the host's file (the root itself for "").</summary>
        private static List<XElement> Elements(XElement root, string section) =>
            string.IsNullOrEmpty(section) ? new List<XElement> { root } : Config.Children(root, section).ToList();

        /// <summary>Tells the listeners (the server's sync), each failure caught.</summary>
        private static void Raise()
        {
            try { Changed?.Invoke(); }
            catch (Exception e) { ModLog.Error("SettingsService.Changed", e); }
        }
    }
}
