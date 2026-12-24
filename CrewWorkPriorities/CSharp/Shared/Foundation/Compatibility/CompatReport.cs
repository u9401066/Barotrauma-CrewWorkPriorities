using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 相容性報告: which other mods change the vanilla methods CWP patches. C# mods and plugins show up in Harmony's
    /// patch info (by owner and the assembly of the patch method); Lua mods patch through LuaCs's own Harmony instance,
    /// so they are also found by reading the enabled packages' Lua files for Hook.Patch("Type", "Method"). Run once at
    /// the first round start (Lua scripts have run by then) and with cwp_compat.
    /// </summary>
    internal static class CompatReport
    {
        /// <summary>
        /// 2.22.2 (§24.4): more for cwp_compat from a higher layer (the integrations' fixes and "未修" entries; set by
        /// Integrations.Register, since Foundation can't name it).
        /// </summary>
        internal static Func<string> Extra;

        private static readonly List<(MethodBase Method, string Module)> targets = new List<(MethodBase, string)>();
        private static bool reported;
        /// <summary>2.26.0 (H3): what was patched when CWP began to be compiled ahead of the round (null: it isn't, or not yet).</summary>
        private static HashSet<MethodBase> patchedThen;
        /// <summary>.NET 8 puts a method of up to this many bytes of code into its callers (JitExtDefaultPolicyMaxIL), a longer one only when told to.</summary>
        private const int Inlined = 128;

        /// <summary>2.22.0: the vanilla methods CWP patched, each with the first module that did (the binding self check reads Harmony's table for them).</summary>
        internal static IReadOnlyList<(MethodBase Method, string Module)> Targets => targets;

        /// <summary>From <see cref="Patcher.Patch"/>: a vanilla method CWP patched.</summary>
        internal static void Record(MethodBase method, string module)
        {
            if (method != null && !targets.Any(t => t.Method == method)) { targets.Add((method, module)); }
        }

        /// <summary>
        /// 2.26.0 (H3): CWP is compiled from now on (<see cref="WarmUp"/>), small game methods inside the CWP methods that call them.
        /// Those patched already are safe (Harmony marks them); one patched later is named (<see cref="PatchedLate"/>).
        /// </summary>
        internal static void NoteCompiling() => patchedThen = new HashSet<MethodBase>(Harmony.GetAllPatchedMethods());

        /// <summary>How many of CWP's vanilla methods another mod patches too, as the last <see cref="Build"/> found.</summary>
        internal static int Shared { get; private set; }

        /// <summary>The first round's report, into the log file (2.27.0; the console gets one line, App/Reports/LoadLines); false: it was made before, or failed.</summary>
        internal static bool RoundStarted()
        {
            if (reported) { return false; }
            reported = true;
            try { Log.Detail(LogArea.Safety, Build(), Color.LightBlue); return true; }
            catch (Exception e) { Log.Problem(LogArea.Safety, $"[CWP 相容] 檢查失敗：{e.Message}", Color.Orange); return false; }
        }

        private sealed class Other
        {
            public string Owner;
            public string Kind;
        }

        public static string Build()
        {
            var live = Live();
            var lua = ScanLua(out int luaFiles, out int luaPackages, out var framework);
            Shared = 0;
            var sb = new StringBuilder();
            var cwpTypes = new HashSet<Type>(live.Select(t => t.Method.DeclaringType).Where(t => t != null));
            int shared = 0;
            var sameLines = new List<string>();
            var frameworkLines = new List<string>();
            foreach (var (method, module) in live)
            {
                var others = Others(method);
                string key = Key(method);
                var luaMods = lua.TryGetValue(key, out var names) ? names : new HashSet<string>();
                // A Lua patch shows up in Harmony as LuaCs itself: name the Lua mods instead. LuaCs's own event hooks
                // (item.drop, item.equip...) only matter when some Lua mod handles that event, which the scan would name.
                if (luaMods.Count > 0 || framework.Contains(key)) { others.RemoveAll(o => IsLuaCs(o.Owner)); }
                if (others.Count == 0 && luaMods.Count == 0)
                {
                    if (framework.Contains(key)) { frameworkLines.Add(key); }
                    continue;
                }
                shared++;
                var who = others.Select(o => $"{o.Owner}（{o.Kind}）").Concat(luaMods.Select(m => $"{m}（Lua）"));
                bool skips = others.Any(o => o.Kind == "prefix") || luaMods.Count > 0;
                sameLines.Add($"  {key}（CWP：{module}）← {string.Join("、", who)}{(skips ? "｜前置補丁可能讓原版或 CWP 的修改不執行" : "")}");
            }
            Shared = shared;
            // Other methods of the classes CWP works on (bot AI): not the same method, but they can still interact.
            var nearLines = new List<string>();
            int otherMethods = 0;
            foreach (var method in Harmony.GetAllPatchedMethods())
            {
                if (live.Any(t => t.Method == method)) { continue; }
                var others = Others(method);
                if (others.Count == 0) { continue; }
                otherMethods++;
                if (method.DeclaringType == null || !cwpTypes.Contains(method.DeclaringType)) { continue; }
                // LuaCs's own hooks (its events; the Lua mods are named by the Lua scan below).
                var named = others.Where(o => !IsLuaCs(o.Owner)).Select(o => o.Owner).Distinct().ToList();
                if (named.Count > 0) { nearLines.Add($"  {Key(method)} ← {string.Join("、", named)}"); }
            }
            foreach (var pair in lua)
            {
                string type = pair.Key.Split('.')[0];
                if (live.Any(t => Key(t.Method) == pair.Key) || !cwpTypes.Any(t => t.Name == type)) { continue; }
                nearLines.Add($"  {pair.Key} ← {string.Join("、", pair.Value.Select(m => $"{m}（Lua）"))}");
            }

            if (Modules.Gated) { sb.Append($"[CWP 相容] 本回合 CWP 停用（{(PlayMode.LeftAlone ? "PvP 和教學 CWP 不插手" : "enabled=\"false\"")}）：行為修補已拿掉，下面只算還掛著的（設定選單、相容修正）。\n"); }
            sb.Append($"[CWP 相容] CWP 改了 {live.Count} 個原版方法；");
            sb.Append(shared == 0 ? "沒有其他模組改到同一個方法。" : $"其中 {shared} 個也被其他模組改了（可能互相影響，有問題時先停用該模組測試）：");
            foreach (var line in sameLines) { sb.Append('\n').Append(line); }
            if (frameworkLines.Count > 0)
            {
                sb.Append($"\n  LuaCs 本身的事件掛鉤（{string.Join("、", frameworkLines.Distinct())}）：正常，只有別的 Lua 模組攔截這些事件時才有影響，那種模組會列在上面。");
            }
            if (nearLines.Count > 0)
            {
                sb.Append($"\n  同一個類別的其他方法（不同方法，通常不衝突）：");
                foreach (var line in nearLines.Distinct().Take(20)) { sb.Append('\n').Append("  ").Append(line); }
            }
            var late = PatchedLate(lua);
            if (late.Count > 0)
            {
                sb.Append($"\n  CWP 開始預先編譯後才被改的小方法（CWP 編譯好的部分可能仍跑原本的版本；那個模組的效果沒作用在 bot 身上時，把 <RuntimeFixes warmup> 設成 false）：{string.Join("；", late)}");
            }
            sb.Append($"\n  其他模組另外改了 {otherMethods} 個和 CWP 無關的原版方法；Lua 檔 {luaFiles} 個（{luaPackages} 個模組）都已讀過。");
            return sb.ToString();
        }

        /// <summary>2.26.0 (H3): the game methods small enough to be inside CWP's compiled code that another mod patched after it was made, with who did.</summary>
        private static List<string> PatchedLate(Dictionary<string, HashSet<string>> lua)
        {
            var found = new List<string>();
            if (patchedThen == null) { return found; }
            foreach (var method in Harmony.GetAllPatchedMethods())
            {
                if (patchedThen.Contains(method) || !MayBeInlined(method)) { continue; }
                var others = Others(method);
                if (others.Count == 0) { continue; }
                var who = lua.TryGetValue(Key(method), out var mods) ? mods.Select(m => $"{m}（Lua）") : others.Select(o => o.Owner).Distinct();
                found.Add($"{Key(method)} ← {string.Join("、", who)}");
            }
            return found;
        }

        /// <summary>.NET may put this method into its callers' code (by its size and its own marks; it says no to some of them for other reasons).</summary>
        private static bool MayBeInlined(MethodBase method)
        {
            try
            {
                var marks = method.GetMethodImplementationFlags();
                if (marks.HasFlag(MethodImplAttributes.NoInlining)) { return false; }
                return marks.HasFlag(MethodImplAttributes.AggressiveInlining) || method.GetMethodBody()?.GetILAsByteArray()?.Length <= Inlined;
            }
            catch (Exception) { return false; }
        }

        private static string Key(MethodBase method) => $"{method.DeclaringType?.Name}.{method.Name}";

        private static bool IsLuaCs(string owner) => owner.IndexOf("luacs", StringComparison.OrdinalIgnoreCase) >= 0 || owner.IndexOf("lua", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Patches on the method that aren't CWP's, named by their Harmony owner and the assembly they come from.</summary>
        private static List<Other> Others(MethodBase method)
        {
            var list = new List<Other>();
            var info = Harmony.GetPatchInfo(method);
            if (info == null) { return list; }
            void Add(IEnumerable<Patch> patches, string kind)
            {
                foreach (var p in patches)
                {
                    if (p.owner == Patcher.HarmonyId) { continue; }
                    string assembly = p.PatchMethod?.DeclaringType?.Assembly?.GetName()?.Name ?? "?";
                    string owner = assembly.IndexOf(p.owner, StringComparison.OrdinalIgnoreCase) >= 0 ? assembly : $"{assembly} [{p.owner}]";
                    if (!list.Any(o => o.Owner == owner && o.Kind == kind)) { list.Add(new Other { Owner = owner, Kind = kind }); }
                }
            }
            Add(info.Prefixes, "prefix");
            Add(info.Postfixes, "postfix");
            Add(info.Transpilers, "transpiler");
            Add(info.Finalizers, "finalizer");
            return list;
        }

        private static readonly Regex LuaPatch = new Regex(
            @"Hook\.Patch\s*\(\s*(?:""[^""]*""\s*,\s*)?""(?:[A-Za-z0-9_]+\.)*([A-Za-z0-9_+]+)""\s*,\s*""([A-Za-z0-9_]+)""", RegexOptions.Compiled);

        /// <summary>"Type.Method" → the enabled packages whose Lua scripts patch it.</summary>
        private static readonly Regex LuaBlockComment = new Regex(@"--\[(=*)\[.*?\]\1\]", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex LuaLineComment = new Regex(@"--[^\n]*", RegexOptions.Compiled);

        /// <summary>LuaCs itself (its default event hooks are part of the framework, not a mod's change).</summary>
        private static bool IsLuaCsPackage(string name) =>
            name != null && (name.IndexOf("luacs", StringComparison.OrdinalIgnoreCase) >= 0 || name.Equals("Lua For Barotrauma", StringComparison.OrdinalIgnoreCase));

        private static Dictionary<string, HashSet<string>> ScanLua(out int files, out int packages, out HashSet<string> framework)
        {
            var result = new Dictionary<string, HashSet<string>>();
            framework = new HashSet<string>();
            files = 0;
            packages = 0;
            foreach (var package in ContentPackageManager.EnabledPackages.All)
            {
                string dir = package?.Dir;
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) { continue; }
                string[] scripts;
                try { scripts = Directory.GetFiles(dir, "*.lua", SearchOption.AllDirectories); }
                catch { continue; }
                if (scripts.Length == 0) { continue; }
                packages++;
                foreach (var file in scripts)
                {
                    files++;
                    string text;
                    try { text = File.ReadAllText(file); }
                    catch { continue; }
                    // Commented-out patches don't run.
                    text = LuaLineComment.Replace(LuaBlockComment.Replace(text, ""), "");
                    bool luacs = IsLuaCsPackage(package.Name);
                    foreach (Match m in LuaPatch.Matches(text))
                    {
                        string key = $"{m.Groups[1].Value.Split('+').Last()}.{m.Groups[2].Value}";
                        if (luacs)
                        {
                            framework.Add(key);
                            continue;
                        }
                        if (!result.TryGetValue(key, out var set)) { result[key] = set = new HashSet<string>(); }
                        set.Add(package.Name);
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// The patched methods that are patched now: all of them, or while the master gate holds the patches off only the
        /// kept modules' (2.22.3 review, settings-7: cwp_compat names no conflicts on methods CWP no longer touches).
        /// </summary>
        private static List<(MethodBase Method, string Module)> Live()
        {
            if (!Modules.Gated) { return targets.ToList(); }
            var kept = new HashSet<string>(Modules.All.Where(m => m.KeepWhenDisabled).Select(m => m.Name), StringComparer.Ordinal);
            return targets.Where(t => kept.Contains(t.Module ?? "")).ToList();
        }

        /// <summary>For cwp_compat: the patches, then other mods' definitions repaired this session (<see cref="ContentFixes"/>).</summary>
        public static string Command()
        {
            try
            {
                string skips = Compat.SkipLine() is string line ? "\n" + line : "";
                string extra = Extra?.Invoke() is string more && more.Length > 0 ? "\n" + more : "";
                return Build() + "\n" + ContentFixes.Summary() + skips + extra;
            }
            catch (Exception e) { return $"[CWP 相容] 檢查失敗：{e.Message}"; }
        }
    }
}
