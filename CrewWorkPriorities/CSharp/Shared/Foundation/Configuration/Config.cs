using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// priorities.xml: the core work-priority settings and the profiles are read here; every feature's own element
    /// (&lt;Gunnery&gt;, &lt;Husks&gt;…) is read by that feature's Settings class, named in its
    /// <see cref="Module.Sections"/>. The file is polled and reloaded when it changes.
    /// </summary>
    internal static class Config
    {
        private const string PackageName = "Crew Work Priorities";
        /// <summary>CWP's Steam Workshop item (filelist.xml steamworkshopid).</summary>
        private const string WorkshopId = "3860369128";
        private const string FileName = "priorities.xml";
        private const double PollInterval = 5.0;

        /// <summary>
        /// CWP is on now: the file's enabled, held false while the master gate has the round's patches off (2.22.3 review,
        /// settings-5: a mid-round re-enable takes effect at the next round start, like the label says). A mid-round off is at
        /// once (SPEC §2.6: the board releases every lease, every rule goes quiet); the patches come off at the next round's
        /// gate (§3.7). Recheck r5a-2: recheck 4's hold until the round ended is gone (your orders always win).
        /// </summary>
        public static bool Enabled = true;
        /// <summary>The enabled the settings say, whatever the round's gate (2.22.3 review, settings-5).</summary>
        public static bool EnabledInFile = true;
        /// <summary>The master gate took the patches off for this round: <see cref="Enabled"/> stays false until it re-patches.</summary>
        public static bool HeldOff;
        /// <summary>The test harness is on (devtest.flag): nothing is written into the player's records.</summary>
        public static bool Testing;
        public static bool DisableUnlisted = true;
        public static float TopPriority = AIObjectiveManager.LowestOrderPriority - 1;
        public static float Step = 3f;
        public static float MinPriority = 5f;
        public static float CombatRange = 6000f;
        /// <summary>Log every work switch of managed bots to the console (saved to ConsoleLogs on exit).</summary>
        public static bool Trace;

        public static readonly float DefaultArmPriority = AIObjectiveManager.LowestOrderPriority - 0.5f;
        public static readonly float MaxGearPriority = AIObjectiveManager.LowestOrderPriority - 0.1f;

        public static HashSet<Identifier> ManualOnly = new HashSet<Identifier>();
        public static Dictionary<string, Profile> Profiles = new Dictionary<string, Profile>(StringComparer.OrdinalIgnoreCase);
        public static Dictionary<Identifier, Profile> JobProfiles = new Dictionary<Identifier, Profile>();
        public static Dictionary<string, Profile> CharacterProfiles = new Dictionary<string, Profile>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Profile for crew bots whose job has no &lt;Job&gt; mapping (null = vanilla behaviour).</summary>
        public static Profile DefaultProfile;
        public static List<TaskEntry> Fallback = new List<TaskEntry>();
        public static List<string> Warnings = new List<string>();

        private static DateTime lastWriteTime;
        /// <summary>The priorities.xml write time of a failed reload already tried once (said at the second failure).</summary>
        private static DateTime? failedAt;
        private static double nextPollTime;

        public static int Version { get; private set; }

        public static bool IsAuthority => GameMain.NetworkMember == null || GameMain.NetworkMember.IsServer;

        /// <summary>Any of the comma-separated package names is enabled (case-insensitive): medical.xml packs, mod="…"/notmod="…" in profiles.</summary>
        internal static bool AnyEnabled(string mods)
        {
            var names = (mods ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return names.Any(n => ContentPackageManager.EnabledPackages.All.Any(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase)));
        }

        public static readonly Identifier[] DefaultManualOnly = new[]
        {
            "follow", "wait", "return", "getitem", "findweapon", "prepareforexpedition", "setchargepct",
            "escapehandcuffs", "steer", "dismissed", "deconstructthis", "ignorethis", "unignorethis", "cwpescort"
        }.Select(s => s.ToIdentifier()).ToArray();

        /// <summary>Attributes of the root element (2.22.3: declared to the schema with their ranges; inspect settings lists them).</summary>
        internal static readonly string[] RootAttributes = { "enabled", "disableunlisted", "toppriority", "step", "minpriority", "combatrange", "trace" };

        /// <summary>Elements read here (the rest belong to the modules' settings sections).</summary>
        private static readonly string[] CoreElements = { "profile", "job", "character", "default", "fallback", "manualonly", "weapon" };

        /// <summary>
        /// 2.23.0.1: this mod's enabled package; null when none is found. The Workshop copy is named after the item's TITLE (vanilla's
        /// publish tab writes the title into the published filelist.xml), so a retitled item no longer has the name in the repo's
        /// filelist.xml, and everything read by path (priorities.xml, medical.xml, Integrations, Presets) was missing for every
        /// subscriber. By the exact name first (a local copy), then the Workshop id, then a title that starts with the name.
        /// </summary>
        internal static ContentPackage Package
        {
            get
            {
                var enabled = ContentPackageManager.EnabledPackages.All;
                return enabled.FirstOrDefault(p => p.Name == PackageName) ??
                    enabled.FirstOrDefault(p => p.UgcId.TryUnwrap(out ContentPackageId id) && id.StringRepresentation == WorkshopId) ??
                    enabled.FirstOrDefault(p => p.Name.StartsWith(PackageName, StringComparison.OrdinalIgnoreCase));
            }
        }

        public static string ModDir => Package?.Dir ?? Path.Combine("LocalMods", "CrewWorkPriorities");

        /// <summary>
        /// 2.22.3 C0 (§4.5): the shipped priorities.xml's root as the last successful load read it (never changed; the settings
        /// window's "shipped" values). Null before the first load.
        /// </summary>
        internal static XElement Shipped { get; private set; }

        /// <summary>2.22.3 C0 (§4.5): the root the last successful load used (the host's settings.xml merged over the shipped file).</summary>
        internal static XElement Merged { get; private set; }

        /// <summary>2.22.3: this package's version (filelist.xml modversion; "?" when the package isn't found).</summary>
        internal static string ModVersion => Package?.ModVersion ?? "?";

        /// <summary>New settings are in place: whatever was planned by the old ones starts over. Set in App/Wiring.cs.</summary>
        internal static Action Loaded;

        /// <summary>2.22.2 review (foundation-3): the last <see cref="Load"/> put the settings in place (false: it kept the old ones).</summary>
        internal static bool LastLoadOk { get; private set; }

        /// <summary>
        /// 2.22.2 review (foundation-3): a load's line: a failure (the old settings kept) as a problem, where the host sees
        /// it; a success as a detail line (2.27.0: the one load line says how many settings there are, LoadLines).
        /// </summary>
        internal static void Report(string line)
        {
            if (LastLoadOk) { Log.Detail(LogArea.Safety, line, Color.LightGreen); }
            else { Log.Problem(LogArea.Safety, line, Color.Orange); }
        }

        public static string Load()
        {
            string path = Path.Combine(ModDir, FileName);
            LastLoadOk = false;
            try
            {
                if (!File.Exists(path)) { return $"[CWP] 找不到設定檔：{path}"; }
                // 2.22.2 (C0, ADDENDUM §10): the host's settings.xml over the shipped file (K1; the C0 stub returns it unchanged).
                var shipped = XDocument.Load(path).Root;
                var root = UserSettings.Merge(shipped);
                if (root == null) { return $"[CWP] 設定檔是空的：{path}"; }

                var warnings = new List<string>();
                EnabledInFile = GetBool(root, "enabled", true);
                Enabled = EnabledInFile && !HeldOff;
                DisableUnlisted = GetBool(root, "disableunlisted", true);
                TopPriority = MathHelper.Clamp(GetFloat(root, "toppriority", AIObjectiveManager.LowestOrderPriority - 1), 10f, AIObjectiveManager.LowestOrderPriority - 1);
                Step = MathHelper.Clamp(GetFloat(root, "step", 3f), 0.5f, 20f);
                MinPriority = MathHelper.Clamp(GetFloat(root, "minpriority", 5f), 1f, TopPriority);
                CombatRange = Math.Max(0f, GetFloat(root, "combatrange", 6000f));
                Trace = GetBool(root, "trace", false);
                foreach (var a in root.Attributes().Where(a => !RootAttributes.Contains(a.Name.LocalName)))
                {
                    string meant = RootAttributes.FirstOrDefault(n => n.Equals(a.Name.LocalName, StringComparison.OrdinalIgnoreCase));
                    warnings.Add($"<{root.Name.LocalName}> 不認得的屬性 {a.Name.LocalName}" + (meant != null ? $"（大小寫不對，要寫成 {meant}；這個設定不會生效）" : "（打錯字？這個設定不會生效）") +
                        UserMark("", a.Name.LocalName));
                }

                var manual = new HashSet<Identifier>(DefaultManualOnly);
                foreach (var e in Children(root, "manualonly"))
                {
                    foreach (var id in SplitIds(e.Attribute("orders")?.Value)) { manual.Add(id); }
                }
                ManualOnly = manual;

                // Every module's own element. The weapon rules feed the item catalog; everything after them asks the
                // catalog what an item is good for (weapons, medicine, cures, antibiotics).
                var sections = Modules.All.SelectMany(m => m.Sections.Select(s => (Module: m, Section: s))).ToList();
                foreach (var (module, section) in sections.Where(x => x.Section.BeforeCatalog)) { LoadSection(module, section, root, warnings); }
                ItemCatalog.Build(force: true);
                foreach (var (module, section) in sections.Where(x => !x.Section.BeforeCatalog)) { LoadSection(module, section, root, warnings); }
                foreach (var e in root.Elements())
                {
                    string name = e.Name.LocalName;
                    if (CoreElements.Contains(name, StringComparer.OrdinalIgnoreCase) ||
                        sections.Any(x => x.Section.Tag.Equals(name, StringComparison.OrdinalIgnoreCase))) { continue; }
                    warnings.Add($"設定檔有不認得的 <{name}>（打錯字？這段不會生效）" + (UserSettings.TouchedElement(name) ? UserTag : ""));
                }

                var defs = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in Children(root, "profile"))
                {
                    string id = e.Attribute("id")?.Value?.Trim();
                    if (string.IsNullOrEmpty(id)) { warnings.Add("有 <Profile> 缺少 id，已略過"); continue; }
                    if (defs.ContainsKey(id)) { warnings.Add($"Profile \"{id}\" 重複定義，使用最後一個"); }
                    defs[id] = e;
                }

                var fallback = new List<TaskEntry>();
                foreach (var f in Children(root, "fallback"))
                {
                    foreach (var t in Children(f, "task"))
                    {
                        var entry = ProfileParser.ParseTask(t, "Fallback", warnings);
                        if (entry == null) { continue; }
                        entry.IsFallback = true;
                        if (!entry.Priority.HasValue)
                        {
                            entry.Priority = 30f;
                            warnings.Add($"Fallback {entry} 沒有 priority，預設 30");
                        }
                        fallback.Add(entry);
                    }
                }

                var resolved = new Dictionary<string, Profile>(StringComparer.OrdinalIgnoreCase);
                foreach (var id in defs.Keys.ToList())
                {
                    ProfileParser.Resolve(id, defs, resolved, new HashSet<string>(StringComparer.OrdinalIgnoreCase), warnings);
                }

                var jobs = new Dictionary<Identifier, Profile>();
                foreach (var e in Children(root, "job"))
                {
                    string id = e.Attribute("identifier")?.Value?.Trim();
                    if (string.IsNullOrEmpty(id)) { continue; }
                    var p = ProfileParser.ResolveInline($"job:{id}", e, defs, resolved, warnings);
                    if (p != null) { jobs[id.ToIdentifier()] = p; }
                    if (!JobPrefab.Prefabs.ContainsKey(id.ToIdentifier()))
                    {
                        warnings.Add($"職業 \"{id}\" 目前未載入（對應的模組沒啟用？），設定保留但不會生效");
                    }
                }

                var chars = new Dictionary<string, Profile>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in Children(root, "character"))
                {
                    string name = e.Attribute("name")?.Value?.Trim();
                    if (string.IsNullOrEmpty(name)) { continue; }
                    var p = ProfileParser.ResolveInline($"character:{name}", e, defs, resolved, warnings);
                    if (p != null) { chars[name] = p; }
                }

                Profile defaultProfile = null;
                var defaultElement = Children(root, "default").LastOrDefault();
                if (defaultElement != null)
                {
                    defaultProfile = ProfileParser.ResolveInline("default", defaultElement, defs, resolved, warnings);
                }

                foreach (var p in resolved.Values.Concat(jobs.Values).Concat(chars.Values).Append(defaultProfile).Where(p => p != null).Distinct())
                {
                    p.Effective = p.Tasks
                        .Concat(fallback.Where(f => !p.Tasks.Any(t => t.Overlaps(f.Order, f.Option))))
                        .ToList();
                }

                Profiles = resolved;
                JobProfiles = jobs;
                CharacterProfiles = chars;
                DefaultProfile = defaultProfile;
                Fallback = fallback;
                Warnings = warnings;
                lastWriteTime = File.GetLastWriteTimeUtc(path);
                Shipped = shipped;
                Merged = root;
                LastLoadOk = true;
                Version++;
                Loaded?.Invoke();
                // 2.22.2 (K1, §11.1): the enabled-mod snapshot, once per server start (the first load has the switches read).
                ModList.Snapshot();
                foreach (var w in warnings) { Log.Problem(LogArea.Safety, $"[CWP] {w}", Color.Orange); }
                // 2.22.2 (K1, §10): what the host's settings.xml changed and which of its entries nobody knows.
                string userLine = UserSettings.LoadLine(warnings.Where(w => w.EndsWith(UserTag, StringComparison.Ordinal)).ToList());
                if (userLine != null) { if (warnings.Any(w => w.EndsWith(UserTag, StringComparison.Ordinal))) { Log.Problem(LogArea.Safety, userLine, Color.Orange); } else { Log.Detail(LogArea.Safety, userLine, Color.LightGreen); } }
                // 2.22.9 (C0, SPEC-2.22.9 §3.2): one note per server start about retired keys the files still set.
                string retired = SectionReader.RetiredNote(Fixes.RetiredWords, Fixes.RetiredForcedOn);
                if (retired != null) { Log.Key(LogArea.Safety, "[CWP 設定] " + retired, Color.LightGreen); }
                return $"[CWP] 已載入設定：{resolved.Count} 個 profile、{jobs.Count} 個職業、{chars.Count} 個角色、{(defaultProfile != null ? $"其他職業用 {defaultProfile.Id}、" : "")}{fallback.Count} 個補位工作、{sections.Count(x => Children(root, x.Section.Tag).Any())}/{sections.Count} 段模組設定、{warnings.Count} 個警告（enabled={Enabled}{(!EnabledInFile && !HeldOff ? "，CWP 的動作已經停下，修補下一回合拿掉" : "")}{(Trace ? "，工作追蹤開啟" : "")}）";
            }
            catch (Exception e)
            {
                return $"[CWP] 讀取設定失敗（沿用舊設定）：{e.Message}";
            }
        }

        /// <summary>One module's element: a failure only affects that section (its remaining values stay as they were).</summary>
        private static void LoadSection(Module module, SettingsSection section, XElement root, List<string> warnings)
        {
            var elements = Children(root, section.Tag).ToList();
            if (elements.Count > 1 && !section.Merged) { warnings.Add($"<{section.Tag}> 出現 {elements.Count} 次，只用最後一個"); }
            // 2.22.3: a section that names its window tab says so before its reads are classified.
            if (section.Tab.HasValue) { SchemaLayout.Map(section.Tag, section.Tab.Value); }
            var reader = new SectionReader(section.Tag, elements.LastOrDefault(), root, warnings);
            try { section.Load(reader); }
            catch (Exception e)
            {
                warnings.Add($"<{section.Tag}>（{module.Name}）讀取失敗，這段還沒讀到的設定沿用舊值：{e.Message}");
                return;
            }
            foreach (var name in reader.Unread())
            {
                string meant = reader.CaseOf(name);
                warnings.Add($"<{section.Tag}> 不認得的屬性 {name}" + (meant != null ? $"（大小寫不對，要寫成 {meant}；這個設定不會生效）" : "（打錯字？這個設定不會生效）") +
                    UserMark(section.Tag, name));
            }
        }

        /// <summary>2.22.2 (§10): the mark of a warning about an entry of the host's settings.xml.</summary>
        internal const string UserTag = "（使用者設定）";

        /// <summary>" （使用者設定）" when the host's settings.xml set this attribute, else "".</summary>
        private static string UserMark(string tag, string attr) => UserSettings.FromUser(tag, attr) ? UserTag : "";

        /// <summary>
        /// Every 5 s: reloads when priorities.xml or (2.22.2) the host's settings.xml changed. 2.22.3 C0 (§3.7, §4.5):
        /// <paramref name="force"/> looks now (the master gate at the round start, when the heartbeat may be unpatched); a
        /// reload of an edited file is a new settings revision (<see cref="SettingsService.NoteExternalReload"/>).
        /// </summary>
        public static void PollForChanges(bool force = false)
        {
            if (!force && GameClock.Now < nextPollTime) { return; }
            nextPollTime = GameClock.Now + PollInterval;
            try
            {
                string path = Path.Combine(ModDir, FileName);
                if (File.Exists(path) && (File.GetLastWriteTimeUtc(path) != lastWriteTime || UserSettings.Changed()))
                {
                    var at = File.GetLastWriteTimeUtc(path);
                    string line = Load();
                    if (LastLoadOk)
                    {
                        failedAt = null;
                        Report(line);
                        SettingsService.NoteExternalReload();
                        return;
                    }
                    // 2.22.2 deep review 2: a failed load is first tried again quietly at the next poll (the editor may still
                    // hold the file or be writing it), and only a second failure of the same file is said.
                    if (failedAt != at) { failedAt = at; return; }
                    Report(line);
                    // A failed edit is said once: the next try waits for the next change of either file (settings.xml's
                    // write time too, which Merge never reached when priorities.xml did not parse).
                    lastWriteTime = File.GetLastWriteTimeUtc(path);
                    UserSettings.MarkSeen();
                }
            }
            catch (Exception e)
            {
                Log.Problem(LogArea.Other, $"[CWP] 檢查設定檔失敗：{e.Message}", Color.Orange);
            }
        }

        // ---------------------------------------------------------------- xml helpers

        internal static void WarnUnknownItems(IEnumerable<Identifier> ids, string owner, string tag, List<string> warnings)
        {
            foreach (var id in ids)
            {
                bool known = ItemPrefab.Prefabs.ContainsKey(id) || ItemPrefab.Prefabs.Any(p => p.Tags.Contains(id));
                if (!known) { warnings.Add($"{owner}：<{tag}> 找不到物品或標籤 \"{id}\"（對應模組沒啟用？）"); }
            }
        }

        public static IEnumerable<XElement> Children(XElement parent, string name) =>
            parent.Elements().Where(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));

        internal static IEnumerable<Identifier> SplitIds(string text) =>
            (text ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim().ToIdentifier());

        internal static bool GetBool(XElement e, string name, bool defaultValue) => GetNullableBool(e, name) ?? defaultValue;

        internal static bool? GetNullableBool(XElement e, string name) =>
            bool.TryParse(e.Attribute(name)?.Value?.Trim(), out bool v) ? v : null;

        internal static float GetFloat(XElement e, string name, float defaultValue) =>
            float.TryParse(e.Attribute(name)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : defaultValue;

        // ---------------------------------------------------------------- lookups

        public static bool IsManagedBot(Character character) =>
            character != null &&
            !character.Removed &&
            !character.IsDead &&
            character.IsBot &&
            character.OnOurTeam() &&
            character.AIController is HumanAIController;

        /// <summary>Returns the profile for a bot, or null when the bot keeps vanilla behaviour.</summary>
        public static Profile GetProfile(Character character)
        {
            if (!Enabled || character?.Info == null) { return null; }
            if (CharacterProfiles.TryGetValue(character.Name ?? "", out var byName)) { return byName; }
            var job = character.Info.Job?.Prefab?.Identifier ?? Identifier.Empty;
            if (!job.IsEmpty && JobProfiles.TryGetValue(job, out var byJob)) { return byJob; }
            // Unmapped jobs (captain, modded jobs) on our crew still work instead of idling.
            return character.OnOurTeam() ? DefaultProfile : null;
        }

        public static float PriorityFor(Profile profile, TaskEntry entry)
        {
            if (entry.Priority.HasValue) { return entry.Priority.Value; }
            int rank = profile.ListedRank(entry);
            return Math.Max(MinPriority, TopPriority - Math.Max(0, rank) * Step);
        }
    }
}
