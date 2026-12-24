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
        /// <summary>2.27.0 (M20): the mods found where CWP decides (null: not told).</summary>
        public ModsPage Mods;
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
        /// <summary>
        /// 2.22.3 review (client-1): what happened as codes the window turns into the player's language (the first: changed,
        /// nochange, reset, preset, prev, stale, notowner, disabled, malformed, badfile, nothing, nofile, noreset, prevfail,
        /// previo (recheck r3b-1), badpreset, presetmissing; then ",saved" when settings.prev.xml was written, ",keptprev" when a preset or 全部重設 left
        /// it as it was, ",reloadfail", ",fileoff"); "": unknown
        /// (the window shows <see cref="Line"/>).
        /// </summary>
        public readonly string Code;
        /// <summary>2.22.3 review (client-1): how many settings the code speaks of (changed, reset).</summary>
        public readonly int Count;
        /// <summary>2.22.3 review (client-1): the code's argument (a preset's name).</summary>
        public readonly string Arg;

        /// <summary>Builds a verdict.</summary>
        public SettingsVerdict(bool ok, int revision, string line, IReadOnlyList<(string Key, string Why)> rejected = null, string code = "", int count = 0, string arg = "")
        {
            Ok = ok;
            Revision = revision;
            Line = line ?? "";
            Rejected = rejected ?? Array.Empty<(string, string)>();
            Code = code ?? "";
            Count = count;
            Arg = arg ?? "";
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

        /// <summary>2.27.0 (M20): the page "Your mods" now (Integrations.Register sets it).</summary>
        internal static Func<ModsPage> ModsNow;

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
            if (root == null) { return Refuse(bad, "[CWP 設定] " + bad, "badfile"); }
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
            if (taken == 0) { return new SettingsVerdict(false, Revision, refused ?? "[CWP 設定] 沒有要改的項目", rejected, "nothing"); }
            var changes = Commit(root, baseRevision < 0);
            var done = Done(ChangeLine(Who(who), "改了", changes), changes.Count, ChangeCode(changes), rejected: rejected);
            return refused == null ? done : new SettingsVerdict(true, done.Revision, done.Line + "\n" + refused, rejected, done.Code, done.Count);
        }

        /// <summary>
        /// Removes keys from the host's file (their shipped values apply again; null: every key the schema lists, the root's
        /// preset name too, and the file kept first as settings.prev.xml), then reloads. A key the schema doesn't know is
        /// still removed when the file has it (a typo left behind).
        /// </summary>
        public static SettingsVerdict Reset(IReadOnlyList<string> keys, int baseRevision, string who)
        {
            if (Stale(baseRevision)) { return StaleVerdict(baseRevision); }
            if (!File.Exists(UserSettings.FilePath)) { return new SettingsVerdict(false, Revision, "[CWP 設定] 還沒有使用者設定檔，沒有東西要還原", code: "nofile"); }
            var root = UserSettingsFile.TryLoadUser(out string bad);
            if (root == null) { return Refuse(bad, "[CWP 設定] " + bad, "badfile"); }
            int removed = 0;
            // 2.22.3 review (settings-3): 全部重設 also forgets the preset the file named (a preset no longer in force).
            if (keys == null && root.Attribute("preset") is XAttribute named)
            {
                named.Remove();
                removed++;
            }
            foreach (var key in keys ?? Schema.All.Select(s => s.Key).ToList())
            {
                if (string.IsNullOrEmpty(key)) { continue; }
                var info = Schema.ByKey(key);
                int dot = key.LastIndexOf('.');
                string section = info?.Section ?? (dot < 0 ? "" : key.Substring(0, dot)), attr = info?.Attr ?? (dot < 0 ? key : key.Substring(dot + 1));
                if (RemoveAttribute(root, section, attr)) { removed++; }
            }
            if (removed == 0) { return new SettingsVerdict(false, Revision, "[CWP 設定] 使用者設定裡沒有要還原的項目", code: "noreset"); }
            // 2.22.3 review (experience-6): 全部重設 keeps the file it replaces as settings.prev.xml (上一份 brings it back).
            bool saved = keys == null && KeepPrev(root);
            var changes = Commit(root, baseRevision < 0);
            // 2.22.3 recheck (r2a-4): 全部重設 that left settings.prev.xml as it was says so, as a preset does.
            string kept = keys == null ? Kept(saved) : "";
            string line = ChangeLine(Who(who), "還原了", changes) + kept;
            return Done(line, changes.Count, (changes.Count == 0 ? "nochange" : "reset") + (keys == null ? KeptCode(saved) : ""));
        }

        /// <summary>
        /// Applies a preset (§3.4: vanilla | balanced | autonomy): the host's file is copied to settings.prev.xml, its schema-listed
        /// attributes removed (profiles and other elements stay), the preset's laid over, preset="name" set; one write, one
        /// reload. "prev" swaps settings.xml and settings.prev.xml. 2.22.3 review (settings-1): settings.prev.xml is written only
        /// when the file changes and is not just an unmodified preset (that one can be made again), so applying a preset twice
        /// never loses the host's own settings kept there.
        /// </summary>
        public static SettingsVerdict ApplyPreset(string name, int baseRevision, string who)
        {
            name = (name ?? "").Trim().ToLowerInvariant();
            if (Stale(baseRevision)) { return StaleVerdict(baseRevision); }
            bool console = baseRevision < 0;
            if (name == "prev")
            {
                var before = Values();
                // 2.22.3 recheck (r3b-1): a read or write failure says what is left on disk (code previo), also a key line.
                if (!UserSettingsFile.SwapPrev(out string why, out bool ioFailed))
                {
                    if (ioFailed) { Log.Key(LogArea.Safety, "[CWP 設定] 換回上一份失敗：" + why, Color.Orange); }
                    return new SettingsVerdict(false, Revision, "[CWP 設定] " + why, code: ioFailed ? "previo" : "prevfail");
                }
                Reload(console);
                var swapped = Changes(before);
                presets++;
                return Done($"[CWP 設定] {Who(who)} 換回上一份設定（剛才的存為 settings.prev.xml）{Summary(swapped)}{PresetTail()}{Tail()}", 0, "prev", count: swapped.Count);
            }
            if (Array.IndexOf(SettingsPresets.Names, name) < 0)
            {
                return new SettingsVerdict(false, Revision, $"[CWP 設定] 不認得預設組合「{name}」（可用 vanilla、balanced、autonomy、prev）", code: "badpreset", arg: name);
            }
            var preset = SettingsPresets.Load(name);
            if (preset == null) { return new SettingsVerdict(false, Revision, $"[CWP 設定] 讀不到預設組合檔 Presets/{name}.xml（模組檔案不完整？）", code: "presetmissing", arg: name); }
            var root = UserSettingsFile.TryLoadUser(out string bad);
            if (root == null) { return Refuse(bad, "[CWP 設定] " + bad, "badfile"); }
            SettingsPresets.Strip(root);
            SettingsPresets.Overlay(root, preset);
            root.SetAttributeValue("preset", name);
            bool saved = KeepPrev(root);
            var changes = Commit(root, console);
            presets++;
            // 2.22.3 review (settings-6, experience-12): what the master gate leaves (said in the window's confirm too).
            string vanilla = name == "vanilla" ? "｜CWP 的動作立刻停下，下一回合起拿掉修補（其他模組的物品定義修正照常；其他模組的轉接仍掛著但不動作）" : "";
            return Done($"[CWP 設定] {Who(who)} 套用預設組合「{Display(name)}」{Kept(saved)}{Summary(changes)}{vanilla}{Tail()}", 0, "preset" + KeptCode(saved), name, changes.Count);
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
            return Done(ChangeLine(Who(who), "匯入，改了", changes), changes.Count, ChangeCode(changes));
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
        internal static SettingsVerdict Refuse(string why, string shown, string code = "")
        {
            refusals++;
            Log.Key(LogArea.Safety, $"[CWP 設定] 拒絕：{why}", Color.Orange);
            return new SettingsVerdict(false, Revision, shown, code: code);
        }

        /// <summary>The first code of a write that changed <paramref name="changes"/> (2.22.3 review, client-1).</summary>
        private static string ChangeCode(List<string> changes) => changes.Count == 0 ? "nochange" : "changed";

        /// <summary>
        /// 2.22.3 review (settings-1, experience-6): before a preset or 全部重設 replaces the host's file, it is kept as
        /// settings.prev.xml, unless the new file is the same or the old one is a preset nobody changed (that one can be applied
        /// again; settings.prev.xml may hold the only copy of the host's own settings). True: written.
        /// </summary>
        private static bool KeepPrev(XElement root)
        {
            if (!UserSettingsFile.Differs(root)) { return false; }
            var (name, modified) = PresetNow();
            if (name.Length > 0 && !modified && File.Exists(UserSettingsFile.PrevPath)) { return false; }
            UserSettingsFile.SavePrev();
            return true;
        }

        /// <summary>The log's tail on what <see cref="KeepPrev"/> did (written, or left as it was).</summary>
        private static string Kept(bool saved) =>
            saved ? "（舊檔存為 settings.prev.xml）" : "（settings.prev.xml 沒動：剛才的檔沒有改變，或只是沒改過的預設組合）";

        /// <summary>The verdict's extra code on what <see cref="KeepPrev"/> did (2.22.3 recheck r2a-4: ",keptprev" when left as it was).</summary>
        private static string KeptCode(bool saved) => saved ? ",saved" : ",keptprev";

        /// <summary>A write based on another revision than the current one (the console passes a negative one: never stale).</summary>
        private static bool Stale(int baseRevision) => baseRevision >= 0 && baseRevision != Revision;

        /// <summary>The refusal of a stale write (§8.1: "拒絕：版本過期（基準 12，目前 13）"; the sender sees <see cref="StaleLine"/>).</summary>
        private static SettingsVerdict StaleVerdict(int baseRevision) => Refuse($"版本過期（基準 {baseRevision}，目前 {Revision}）", StaleLine, "stale");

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

        /// <summary>
        /// A successful write: the revision, the round's counts, the line in the log, the listeners told. <paramref name="code"/>
        /// gets the reload's codes appended (2.22.3 review, client-1); <paramref name="count"/>: the settings it speaks of
        /// (default <paramref name="keys"/>).
        /// </summary>
        private static SettingsVerdict Done(string line, int keys, string code, string arg = "", int count = -1, IReadOnlyList<(string Key, string Why)> rejected = null)
        {
            Revision++;
            if (keys > 0)
            {
                edits++;
                keysChanged += keys;
            }
            Log.Key(LogArea.Safety, line, Color.LightGreen);
            Raise();
            return new SettingsVerdict(true, Revision, line, rejected, code + TailCode(), count < 0 ? keys : count, arg);
        }

        /// <summary>Tells the listeners (the server's sync), each failure caught.</summary>
        private static void Raise()
        {
            try { Changed?.Invoke(); }
            catch (Exception e) { ModLog.Error("SettingsService.Changed", e); }
        }
    }
}
