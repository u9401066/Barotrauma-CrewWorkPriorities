using Barotrauma;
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
    /// wrenches, its settings and the add-ons registered with it, its surgery skill, and a surgical kit's tool used as
    /// its own buttons do (the item code run without an item). Most of its item code is opaque; that knowledge is in
    /// medical.xml. Anything missing (another version, renamed members) reads as empty.
    /// </summary>
    internal static partial class NtBridge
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
                    // The last one: after LuaCs reloaded its mods the one before may still be in memory, and nothing runs it.
                    assembly = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "Neurotrauma");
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

        /// <summary>
        /// Items with Neurotrauma code behind them (it, its add-ons): by identifier (NTItemsRegistry) and, 2.22.10.2 K4, by a
        /// tag it runs code for (NTTagItemsRegistry, <see cref="AddTagCoded"/>).
        /// </summary>
        public static List<string> CodedItems()
        {
            var items = Dictionary("NTItems", "NTItemsRegistry")?.Keys.Cast<object>().Select(k => k.ToString()).ToList() ?? new List<string>();
            AddTagCoded(items);
            return items;
        }

        /// <summary>
        /// Entries of Neurotrauma's suture and drainage tables that only count with one of its settings (NTItemsData;
        /// NT_HardmodeAorticRupture keeps suture from closing an aortic rupture). Kept when the setting (false when missing)
        /// equals When. The tamponade changed twice: 2.0.13 suture with the setting off and drainage with it on; 2.0.14h1
        /// both with it off; 2.0.18 drainage with it off, suture only with it on ("Open / Close Surgery" cures it). This is
        /// 2.0.18's; until 2.20.1 it was 2.0.13's, which hid the drainage that works by default.
        /// </summary>
        private static readonly (string Affliction, bool Drainage, string Setting, bool When)[] ClearGates =
        {
            ("tamponade", false, "NT_OpenCloseTamponade", true),
            ("tamponade", true, "NT_OpenCloseTamponade", false),
            ("aorticrupture", false, "NT_HardmodeAorticRupture", false),
        };

        private static bool Gated(string affliction, bool drainage) =>
            ClearGates.Any(g => g.Affliction == affliction && g.Drainage == drainage && (Setting(g.Setting) is true) != g.When);

        /// <summary>Effective entries for knowledge and diagnostics, after NT settings. Case is the prerequisite for drainage.</summary>
        public static List<(string Affliction, string Case)> Clears(bool drainage)
        {
            var table = Dictionary("NTItems", drainage ? "DrainageAfflictions" : "SutureAfflictions");
            if (table == null) { return new List<(string, string)>(); }
            return table.Values.Cast<object>().Select(v => (Member(v, "AfflictionID")?.ToString(), Member(v, "Case")?.ToString() ?? ""))
                .Where(p => !string.IsNullOrEmpty(p.Item1) && !Gated(p.Item1, drainage)).ToList();
        }

        public static List<string> AnalyzerShows() => Strings("NTItems", "HematologyDetectable");

        public static List<string> BloodPacks() => Strings("NTItems", "BloodPacks");

        public static List<string> Wrenches() => Strings("NTItems", "WrenchItems");

        /// <summary>A Neurotrauma setting as it is now (null: no such setting).</summary>
        public static object Setting(string key) => Dictionary("NTConfig", "Entries") is IDictionary d && d.Contains(key) ? Member(d[key], "Value") : null;

        private static MethodInfo surgerySkill, ntHuman;
        private static Type infosType;
        private static bool skillLooked, kitLooked;

        /// <summary>
        /// Neurotrauma's surgery skill (HF.GetSurgerySkill: medical, or the surgery skill with NT Surgery Plus switched to
        /// it), talents and gear included; the medical skill when it can't be asked.
        /// </summary>
        public static float SurgerySkill(Character c)
        {
            if (c == null) { return 0f; }
            if (!skillLooked)
            {
                skillLooked = true;
                surgerySkill = Assembly?.GetType("Neurotrauma.HF")?.GetMethod("GetSurgerySkill", Any, null, new[] { typeof(Character) }, null);
            }
            try
            {
                if (surgerySkill?.Invoke(null, new object[] { c }) is float skill) { return skill; }
            }
            catch (Exception e)
            {
                ModLog.Error("NtBridge.SurgerySkill", e);
                surgerySkill = null;
            }
            return c.GetSkillLevel("medical".ToIdentifier());
        }

        private static readonly Dictionary<string, bool> kitTools = new Dictionary<string, bool>();

        /// <summary>Neurotrauma's code runs this tool from a surgical kit's buttons (its item registry has it; asked once per id).</summary>
        public static bool HasKitTool(string id)
        {
            if (kitTools.TryGetValue(id, out bool known)) { return known; }
            bool has = Dictionary("NTItems", "NTItemsRegistry") is IDictionary d && d.Contains(id) && d[id] is Delegate;
            if (Present) { kitTools[id] = has; }
            return has;
        }

        /// <summary>
        /// Uses a surgical kit's tool on the limb the way the kit's button does on the server: Neurotrauma's item code with
        /// no item. The caller checks first what the server checks (the kit carried, within 200 px and in sight, both
        /// alive, the user not down). False with why when it couldn't be run.
        /// </summary>
        public static bool KitTool(string id, Character user, Character target, Limb limb, out string why)
        {
            why = null;
            try
            {
                if (!kitLooked)
                {
                    kitLooked = true;
                    ntHuman = Assembly?.GetType("Neurotrauma.NTHuman")?.GetMethod("getNTHumanFromCharacter", Any, null, new[] { typeof(Character) }, null);
                    infosType = Assembly?.GetType("Neurotrauma.NTItems+ItemUpdateFunctionInfos");
                }
                if (Dictionary("NTItems", "NTItemsRegistry") is not IDictionary registry || !registry.Contains(id) || registry[id] is not Delegate tool) { why = $"Neurotrauma 沒有 {id} 的程式"; return false; }
                if (ntHuman == null || infosType == null) { why = "Neurotrauma 的版本不同（找不到手術包的呼叫方式）"; return false; }
                object u = ntHuman.Invoke(null, new object[] { user }), t = ntHuman.Invoke(null, new object[] { target });
                if (u == null || t == null) { why = "Neurotrauma 還沒登記這個人"; return false; }
                tool.DynamicInvoke(Activator.CreateInstance(infosType, new object[] { null, u, t, limb }));
                return true;
            }
            catch (Exception e)
            {
                ModLog.Error($"NtBridge.KitTool {id}", e);
                why = $"例外：{e.GetBaseException().Message}";
                return false;
            }
        }

        /// <summary>
        /// Everything read here by name, each with what is lost when it is gone (null: it is there), for the contract
        /// check (<see cref="NtContract"/>): a type, a static member of the expected shape, a method, a constructor.
        /// </summary>
        internal static List<(string Member, string Cost)> Probe()
        {
            var list = new List<(string, string)>();
            void Table(string type, string member, string cost, bool filled = true)
            {
                object value = Static(type, member);
                bool ok = value is IEnumerable && (!filled || ((IEnumerable)value).Cast<object>().Any());
                list.Add(($"{type}.{member}", ok ? null : value == null ? cost : $"{cost}（是空的）"));
            }
            Table("NTAfflictions", "NTAfflictionsPrefabRegistry", "不知道哪些病症是症狀、在哪個部位");
            Table("NTAfflictions", "NTAfflictionsPrefabModDefinerRegistry", "不知道病症是哪個附加模組的", filled: false);
            Table("NTItems", "NTItemsRegistry", "手術包的工具不能用、不知道哪些物品有 Neurotrauma 的程式");
            Table("NTItems", "NTItemsModDefinerRegistry", "不知道物品是哪個附加模組的", filled: false);
            // 2.22.10.2 K4: the tag registry (empty in Neurotrauma itself) and the buttons the kit's tools are read from.
            Table("NTItems", "NTTagItemsRegistry", "不知道哪些物品依標籤有 Neurotrauma 的程式", filled: false);
            Table("ButtonDefinitions", "Entries", "不知道手術包有哪些工具（手術包不能代替工具）");
            Table("NTItems", "SutureAfflictions", "不知道縫合能清掉什麼（開刀的報告會少）");
            Table("NTItems", "DrainageAfflictions", "不知道引流能清掉什麼");
            Table("NTItems", "HematologyDetectable", "不知道血液分析儀看得到什麼");
            Table("NTItems", "BloodPacks", "不認得血袋（輸血不看血型、血庫不動作）");
            Table("NTItems", "WrenchItems", "不認得能復位的扳手");
            Table("NTConfig", "Entries", "讀不到 Neurotrauma 的設定（都當成關閉）");
            Table("NTInfo", "RegisteredAddons", "不知道裝了哪些附加模組", filled: false);
            Table("NTInfo", "LuaRegisteredAddons", "不知道裝了哪些 Lua 附加模組", filled: false);
            var registry = Dictionary("NTAfflictions", "NTAfflictionsPrefabRegistry");
            object first = registry?.Values.Cast<object>().FirstOrDefault();
            list.Add(("NTAfflictionPrefab.Symptom", first == null || Member(first, "Symptom") is bool ? null : "症狀會被當成要治的病"));
            object suture = Dictionary("NTItems", "SutureAfflictions")?.Values.Cast<object>().FirstOrDefault();
            list.Add(("ItemsAfflictionInfos.AfflictionID", suture == null || Member(suture, "AfflictionID") != null ? null : "不知道縫合能清掉什麼"));
            object button = (Static("ButtonDefinitions", "Entries") as IEnumerable)?.Cast<object>().FirstOrDefault();
            list.Add(("ButtonData.ItemIdentifier/RequiredItemIdentifier", button == null || (Member(button, "ItemIdentifier") != null && Member(button, "RequiredItemIdentifier") != null) ? null : "不知道手術包有哪些工具"));
            list.Add(("HF.GetSurgerySkill(Character)", Assembly?.GetType("Neurotrauma.HF")?.GetMethod("GetSurgerySkill", Any, null, new[] { typeof(Character) }, null) != null ? null : "手術技能改看醫療技能"));
            list.Add(("NTHuman.getNTHumanFromCharacter(Character)", Assembly?.GetType("Neurotrauma.NTHuman")?.GetMethod("getNTHumanFromCharacter", Any, null, new[] { typeof(Character) }, null) != null ? null : "手術包的工具不能用"));
            var infos = Assembly?.GetType("Neurotrauma.NTItems+ItemUpdateFunctionInfos");
            list.Add(("NTItems.ItemUpdateFunctionInfos(Item, NTHuman, NTHuman, Limb)", infos != null && infos.GetConstructors(Instance).Any(c => c.GetParameters().Length == 4) ? null : "手術包的工具不能用"));
            return list;
        }

        public static List<string> Addons() =>
            (Dictionary("NTInfo", "RegisteredAddons")?.Keys.Cast<object>() ?? Enumerable.Empty<object>())
            .Concat(Dictionary("NTInfo", "LuaRegisteredAddons")?.Keys.Cast<object>() ?? Enumerable.Empty<object>())
            .Select(k => k.ToString()).ToList();
    }
}
