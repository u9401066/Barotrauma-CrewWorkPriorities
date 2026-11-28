using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
        private static readonly List<(MethodBase Method, string Module)> targets = new List<(MethodBase, string)>();
        private static bool reported;

        /// <summary>From <see cref="Patcher.Patch"/>: a vanilla method CWP patched.</summary>
        internal static void Record(MethodBase method, string module)
        {
            if (method != null && !targets.Any(t => t.Method == method)) { targets.Add((method, module)); }
        }

        internal static void RoundStarted()
        {
            if (reported) { return; }
            reported = true;
            try { DebugConsole.NewMessage(Build(), Color.LightBlue); }
            catch (Exception e) { DebugConsole.NewMessage($"[CWP 相容] 檢查失敗：{e.Message}", Color.Orange); }
        }

        private sealed class Other
        {
            public string Owner;
            public string Kind;
        }

        public static string Build()
        {
            var lua = ScanLua(out int luaFiles, out int luaPackages);
            var sb = new StringBuilder();
            var cwpTypes = new HashSet<Type>(targets.Select(t => t.Method.DeclaringType).Where(t => t != null));
            int shared = 0;
            var sameLines = new List<string>();
            foreach (var (method, module) in targets)
            {
                var others = Others(method);
                string key = Key(method);
                var luaMods = lua.TryGetValue(key, out var names) ? names : new HashSet<string>();
                // A Lua patch shows up in Harmony as LuaCs itself: name the Lua mods instead.
                if (luaMods.Count > 0) { others.RemoveAll(o => IsLuaCs(o.Owner)); }
                if (others.Count == 0 && luaMods.Count == 0) { continue; }
                shared++;
                var who = others.Select(o => $"{o.Owner}（{o.Kind}）").Concat(luaMods.Select(m => $"{m}（Lua）"));
                bool skips = others.Any(o => o.Kind == "prefix") || luaMods.Count > 0;
                sameLines.Add($"  {key}（CWP：{module}）← {string.Join("、", who)}{(skips ? "｜前置補丁可能讓原版或 CWP 的修改不執行" : "")}");
            }
            // Other methods of the classes CWP works on (bot AI): not the same method, but they can still interact.
            var nearLines = new List<string>();
            int otherMethods = 0;
            foreach (var method in Harmony.GetAllPatchedMethods())
            {
                if (targets.Any(t => t.Method == method)) { continue; }
                var others = Others(method);
                if (others.Count == 0) { continue; }
                otherMethods++;
                if (method.DeclaringType == null || !cwpTypes.Contains(method.DeclaringType)) { continue; }
                nearLines.Add($"  {Key(method)} ← {string.Join("、", others.Select(o => o.Owner).Distinct())}");
            }
            foreach (var pair in lua)
            {
                string type = pair.Key.Split('.')[0];
                if (targets.Any(t => Key(t.Method) == pair.Key) || !cwpTypes.Any(t => t.Name == type)) { continue; }
                nearLines.Add($"  {pair.Key} ← {string.Join("、", pair.Value.Select(m => $"{m}（Lua）"))}");
            }

            sb.Append($"[CWP 相容] CWP 改了 {targets.Count} 個原版方法；");
            sb.Append(shared == 0 ? "沒有其他模組改到同一個方法。" : $"其中 {shared} 個也被其他模組改了（可能互相影響，有問題時先停用該模組測試）：");
            foreach (var line in sameLines) { sb.Append('\n').Append(line); }
            if (nearLines.Count > 0)
            {
                sb.Append($"\n  同一個類別的其他方法（不同方法，通常不衝突）：");
                foreach (var line in nearLines.Distinct().Take(20)) { sb.Append('\n').Append("  ").Append(line); }
            }
            sb.Append($"\n  其他模組另外改了 {otherMethods} 個和 CWP 無關的原版方法；Lua 檔 {luaFiles} 個（{luaPackages} 個模組）都已讀過。");
            return sb.ToString();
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
                    if (p.owner == CrewWorkPrioritiesPlugin.HarmonyId) { continue; }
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
        private static Dictionary<string, HashSet<string>> ScanLua(out int files, out int packages)
        {
            var result = new Dictionary<string, HashSet<string>>();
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
                    foreach (Match m in LuaPatch.Matches(text))
                    {
                        string key = $"{m.Groups[1].Value.Split('+').Last()}.{m.Groups[2].Value}";
                        if (!result.TryGetValue(key, out var set)) { result[key] = set = new HashSet<string>(); }
                        set.Add(package.Name);
                    }
                }
            }
            return result;
        }

        /// <summary>For cwp_compat.</summary>
        public static string Command()
        {
            try { return Build(); }
            catch (Exception e) { return $"[CWP 相容] 檢查失敗：{e.Message}"; }
        }
    }
}
