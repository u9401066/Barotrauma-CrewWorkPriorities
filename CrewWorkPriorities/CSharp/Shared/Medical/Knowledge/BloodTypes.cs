using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 血型 (blood types, Neurotrauma). Everyone has a blood type (a hidden affliction such as a_negative), but nobody
    /// knows it until a blood analyser was used on them, by a player or a bot. From then on the crew remembers it, across
    /// rounds (ModConfigs/CrewWorkPriorities/bloodtypes.xml, by name: reinstalling the mod doesn't lose it). A transfusion
    /// for someone whose type is known uses compatible blood, the same type first (O- is kept for the unknown); without
    /// it only O-. Packs are named after the type (bloodpacka_negative), O- is antibloodloss2.
    /// </summary>
    internal static partial class BloodTypes
    {
        internal static Module Register() => new Module("血型")
        {
            Reset = Reset,
            Tick = (m, c) => Testing(),
            Patches = p => p.Patch(typeof(Item), nameof(Item.ApplyTreatment), typeof(BloodTypes), postfix: nameof(TreatmentPostfix),
                args: new[] { typeof(Character), typeof(Character), typeof(Limb) })
        };

        private static readonly Dictionary<string, string> known = new Dictionary<string, string>();
        private static bool loaded;

        private static string FilePath => Path.Combine(SaveUtil.DefaultSaveFolder, "ModConfigs", "CrewWorkPriorities", "bloodtypes.xml");

        public static void Reset()
        {
            Load();
            ResetTesting();
        }

        private static string Key(Character c) => c?.Info?.Name;

        /// <summary>The blood type the crew knows for this person ("a_negative"…), or null.</summary>
        public static string Known(Character c)
        {
            Load();
            return Key(c) is string key && known.TryGetValue(key, out var type) ? type : null;
        }

        /// <summary>What the blood really is (Neurotrauma's hidden affliction), whether anyone knows it or not.</summary>
        private static string Actual(Character c) =>
            c?.CharacterHealth?.GetAllAfflictions().Select(a => a.Identifier.Value).FirstOrDefault(id => Parse(id) != null);

        /// <summary>"a_negative" → (A: true, B: false, Rh: false); null if it isn't a blood type.</summary>
        private static (bool A, bool B, bool Rh)? Parse(string type)
        {
            if (string.IsNullOrEmpty(type)) { return null; }
            int cut = type.LastIndexOf('_');
            if (cut <= 0) { return null; }
            string abo = type.Substring(0, cut), rh = type.Substring(cut + 1);
            if (rh != "positive" && rh != "negative") { return null; }
            return abo switch
            {
                "o" => (false, false, rh == "positive"),
                "a" => (true, false, rh == "positive"),
                "b" => (false, true, rh == "positive"),
                "ab" => (true, true, rh == "positive"),
                _ => null,
            };
        }

        /// <summary>The type a blood pack carries ("a_negative"), or null if it isn't one.</summary>
        public static string PackType(Identifier pack) =>
            pack == "antibloodloss2" ? "o_negative" : pack.Value.StartsWith("bloodpack") && Parse(pack.Value.Substring("bloodpack".Length)) != null ? pack.Value.Substring("bloodpack".Length) : null;

        /// <summary>
        /// Whether the pack may go to this patient: 1 the same type, 0.8 compatible, 0 not (or not known to be: only O-
        /// for someone whose type nobody has checked).
        /// </summary>
        public static float Fit(Identifier pack, Character patient)
        {
            var donor = Parse(PackType(pack));
            if (donor == null) { return 1f; }
            string type = Known(patient);
            if (type == null) { return PackType(pack) == "o_negative" ? 1f : 0f; }
            var to = Parse(type).Value;
            var d = donor.Value;
            bool fits = (!d.A || to.A) && (!d.B || to.B) && (!d.Rh || to.Rh);
            return !fits ? 0f : PackType(pack) == type ? 1f : 0.8f;
        }

        /// <summary>A blood analyser used on someone (by anyone): the crew now knows their type.</summary>
        public static void TreatmentPostfix(Item __instance, Character user, Character character)
        {
            try
            {
                if (!Config.IsAuthority || __instance?.Prefab.Identifier != "bloodanalyzer" || character == null || Key(character) is not string key) { return; }
                string type = Actual(character);
                if (type == null || (known.TryGetValue(key, out var had) && had == type)) { return; }
                known[key] = type;
                Save();
                DebugConsole.NewMessage($"[CWP 醫療] {user?.Name ?? "?"} 驗了 {character.Name} 的血型：{Display(type)}（之後輸血照這個血型）", Color.LightGreen);
            }
            catch (Exception e) { ModLog.Error("BloodTypes.Treatment", e); }
        }

        public static string Display(string type) => type == null ? "未知" : type.Replace("_positive", "+").Replace("_negative", "-").ToUpperInvariant();

        private static void Load()
        {
            if (loaded) { return; }
            loaded = true;
            try
            {
                if (!File.Exists(FilePath)) { return; }
                foreach (var e in XDocument.Load(FilePath).Root?.Elements("Person") ?? Enumerable.Empty<XElement>())
                {
                    if ((string)e.Attribute("name") is string name && (string)e.Attribute("type") is string type && Parse(type) != null) { known[name] = type; }
                }
            }
            catch (Exception e) { ModLog.Error("BloodTypes.Load", e); }
        }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                new XDocument(new XElement("BloodTypes", known.OrderBy(p => p.Key).Select(p => new XElement("Person", new XAttribute("name", p.Key), new XAttribute("type", p.Value)))))
                    .Save(FilePath);
            }
            catch (Exception e) { ModLog.Error("BloodTypes.Save", e); }
        }

        public static string Summary()
        {
            Load();
            var crew = Character.CharacterList.Where(c => c.IsHuman && c.IsOnPlayerTeam && !c.IsDead).ToList();
            int typed = crew.Count(c => Known(c) != null);
            return $"血型：船員 {typed}/{crew.Count} 人驗過{(crew.Count > typed ? $"（沒驗過：{string.Join("、", crew.Where(c => Known(c) == null).Take(4).Select(c => c.Name))}）" : "")}";
        }
    }
}
