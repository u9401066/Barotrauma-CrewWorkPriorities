using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What Neurotrauma's plugin tells about itself while the game runs, read by reflection only (CWP doesn't reference
    /// it, and works the same without it): which of its afflictions are symptoms, which mod defined an affliction or an
    /// item (its add-ons too), what suture and drainage close, what the blood analyser shows, its blood packs and
    /// wrenches, its settings and the add-ons registered with it. Most of its item code is opaque; that knowledge is in
    /// medical.xml. Anything missing (another version, renamed members) reads as empty.
    /// </summary>
    internal static class NtBridge
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private static Assembly assembly;
        private static bool looked;

        private static Assembly Assembly
        {
            get
            {
                if (!looked)
                {
                    looked = true;
                    assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Neurotrauma");
                }
                return assembly;
            }
        }

        public static bool Present => Assembly != null;

        private static object Static(string type, string member)
        {
            try
            {
                var t = Assembly?.GetType("Neurotrauma." + type);
                if (t == null) { return null; }
                return t.GetField(member, Any)?.GetValue(null) ?? t.GetProperty(member, Any)?.GetValue(null);
            }
            catch (Exception e)
            {
                ModLog.Error($"NtBridge {type}.{member}", e);
                return null;
            }
        }

        private static object Member(object owner, string member)
        {
            if (owner == null) { return null; }
            var t = owner.GetType();
            return t.GetField(member, Instance)?.GetValue(owner) ?? t.GetProperty(member, Instance)?.GetValue(owner);
        }

        private static IDictionary Dictionary(string type, string member) => Static(type, member) as IDictionary;

        private static List<string> Strings(string type, string member) =>
            Static(type, member) is IEnumerable list && list is not string ? list.Cast<object>().Where(o => o != null).Select(o => o.ToString()).ToList() : new List<string>();

        /// <summary>Neurotrauma's own flags for one of its afflictions (null: not one of its own).</summary>
        public static (bool Symptom, bool LimbSpecific)? Affliction(string id)
        {
            var registry = Dictionary("NTAfflictions", "NTAfflictionsPrefabRegistry");
            if (registry == null || !registry.Contains(id)) { return null; }
            var prefab = registry[id];
            return (Member(prefab, "Symptom") is bool symptom && symptom, Member(prefab, "LimbSpecific") is bool limb && limb);
        }

        /// <summary>The mod that registered this affliction (or item) with Neurotrauma (null: none did).</summary>
        public static string AfflictionMod(string id) => Dictionary("NTAfflictions", "NTAfflictionsPrefabModDefinerRegistry") is IDictionary d && d.Contains(id) ? d[id]?.ToString() : null;

        public static string ItemMod(string id) => Dictionary("NTItems", "NTItemsModDefinerRegistry") is IDictionary d && d.Contains(id) ? d[id]?.ToString() : null;

        /// <summary>Items with Neurotrauma code behind them (it, its add-ons).</summary>
        public static List<string> CodedItems() => Dictionary("NTItems", "NTItemsRegistry")?.Keys.Cast<object>().Select(k => k.ToString()).ToList() ?? new List<string>();

        /// <summary>What the suture (or drainage) clears, and what must be there for it (Case: drainage).</summary>
        public static List<(string Affliction, string Case)> Clears(bool drainage)
        {
            var table = Dictionary("NTItems", drainage ? "DrainageAfflictions" : "SutureAfflictions");
            if (table == null) { return new List<(string, string)>(); }
            return table.Values.Cast<object>().Select(v => (Member(v, "AfflictionID")?.ToString(), Member(v, "Case")?.ToString() ?? ""))
                .Where(p => !string.IsNullOrEmpty(p.Item1)).ToList();
        }

        public static List<string> AnalyzerShows() => Strings("NTItems", "HematologyDetectable");

        public static List<string> BloodPacks() => Strings("NTItems", "BloodPacks");

        public static List<string> Wrenches() => Strings("NTItems", "WrenchItems");

        /// <summary>A Neurotrauma setting as it is now (null: no such setting).</summary>
        public static object Setting(string key) => Dictionary("NTConfig", "Entries") is IDictionary d && d.Contains(key) ? Member(d[key], "Value") : null;

        public static List<string> Addons() =>
            (Dictionary("NTInfo", "RegisteredAddons")?.Keys.Cast<object>() ?? Enumerable.Empty<object>())
            .Concat(Dictionary("NTInfo", "LuaRegisteredAddons")?.Keys.Cast<object>() ?? Enumerable.Empty<object>())
            .Select(k => k.ToString()).ToList();
    }
}
