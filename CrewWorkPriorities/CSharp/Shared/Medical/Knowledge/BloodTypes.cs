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
    /// knows it until it was tested. What the crew knows, in this order: the donor card in the person's ID card
    /// (Neurotrauma puts it there when blood is drawn and analysed; NT Medical Records reads the same card), then what a
    /// blood analyser showed this round, then the campaign's own record (ModConfigs/CrewWorkPriorities/
    /// bloodtypes_[mp_]save.xml, per character, written only in a campaign and never while testing; passengers are
    /// only remembered for the round). A transfusion for someone whose type is known uses compatible blood, the same
    /// type first (O- is kept for the unknown); without it only O-. Packs are named after the type
    /// (bloodpacka_negative), O- is antibloodloss2.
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

        private static readonly Identifier DonorCard = "donorcard".ToIdentifier();
        /// <summary>The campaign record, by character (<see cref="Key"/>).</summary>
        private static readonly Dictionary<string, string> known = new Dictionary<string, string>();
        /// <summary>Tested this round but not for the record (passengers, outside a campaign, while testing).</summary>
        private static readonly Dictionary<Character, string> thisRound = new Dictionary<Character, string>();
        /// <summary>The old shared file (by name, before 2.16.1): taken over into the campaign record when the name turns up there.</summary>
        private static Dictionary<string, string> oldByName;
        private static string loadedFor;

        private static string Folder => Path.Combine(SaveUtil.DefaultSaveFolder, "ModConfigs", "CrewWorkPriorities");

        /// <summary>This campaign's record, or null outside a campaign or while testing.</summary>
        private static string FilePath
        {
            get
            {
                if (Config.Testing || GameMain.GameSession?.GameMode is not CampaignMode) { return null; }
                string save = GameMain.GameSession.DataPath.SavePath;
                if (string.IsNullOrEmpty(save)) { return null; }
                return Path.Combine(Folder, $"bloodtypes_{(GameMain.NetworkMember != null ? "mp_" : "")}{Path.GetFileNameWithoutExtension(save)}.xml");
            }
        }

        public static void Reset()
        {
            thisRound.Clear();
            loadedFor = null;
            Load();
            ResetTesting();
        }

        /// <summary>Per character, like NT Medical Records: a renamed or same-named character keeps its own.</summary>
        private static string Key(Character c) => c?.Info == null ? null : $"i{c.Info.GetIdentifierUsingOriginalName()}";

        /// <summary>The blood type the crew knows for this person ("a_negative"…), or null.</summary>
        public static string Known(Character c)
        {
            if (c == null) { return null; }
            if (FromCard(c) is string card) { return card; }
            if (thisRound.TryGetValue(c, out var tested)) { return tested; }
            Load();
            if (Key(c) is not string key) { return null; }
            if (known.TryGetValue(key, out var type)) { return type; }
            // Known before 2.16.1 by name: into this campaign's record.
            if (FilePath != null && c.IsOnPlayerTeam && oldByName != null && c.Info?.Name is string name && oldByName.TryGetValue(name, out type))
            {
                known[key] = type;
                Save();
                return type;
            }
            return null;
        }

        /// <summary>The donor card in the ID card ("o_negativecard" → "o_negative"), or null.</summary>
        private static string FromCard(Character c)
        {
            var card = c.Inventory?.GetItemInLimbSlot(InvSlotType.Card)?.OwnInventory?.AllItems.FirstOrDefault(i => i.HasTag(DonorCard));
            string id = card?.Prefab.Identifier.Value;
            if (id == null || !id.EndsWith("card", StringComparison.OrdinalIgnoreCase)) { return null; }
            string type = id.Substring(0, id.Length - 4).ToLowerInvariant();
            return Parse(type) != null ? type : null;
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
                if (!Config.IsAuthority || __instance?.Prefab.Identifier != "bloodanalyzer" || character == null) { return; }
                string type = Actual(character);
                if (type == null || Known(character) == type) { return; }
                // The record only for our own crew in a campaign; anyone else (a passenger) for this round.
                bool record = FilePath != null && character.IsOnPlayerTeam && Key(character) != null;
                if (record)
                {
                    known[Key(character)] = type;
                    Save();
                }
                else { thisRound[character] = type; }
                DebugConsole.NewMessage($"[CWP 醫療] {user?.Name ?? "?"} 驗了 {character.Name} 的血型：{Display(type)}（之後輸血照這個血型{(record ? "" : "，只記這一回合")}）", Color.LightGreen);
            }
            catch (Exception e) { ModLog.Error("BloodTypes.Treatment", e); }
        }

        public static string Display(string type) => type == null ? "未知" : type.Replace("_positive", "+").Replace("_negative", "-").ToUpperInvariant();

        private static void Load()
        {
            string path = FilePath;
            if (loadedFor == (path ?? "")) { return; }
            loadedFor = path ?? "";
            known.Clear();
            try
            {
                if (oldByName == null)
                {
                    oldByName = new Dictionary<string, string>();
                    string old = Path.Combine(Folder, "bloodtypes.xml");
                    if (File.Exists(old)) { Read(old, "name", oldByName); }
                }
                if (path != null && File.Exists(path)) { Read(path, "key", known); }
            }
            catch (Exception e) { ModLog.Error("BloodTypes.Load", e); }
        }

        private static void Read(string path, string by, Dictionary<string, string> into)
        {
            foreach (var e in XDocument.Load(path).Root?.Elements("Person") ?? Enumerable.Empty<XElement>())
            {
                if ((string)e.Attribute(by) is string id && (string)e.Attribute("type") is string type && Parse(type) != null) { into[id] = type; }
            }
        }

        private static void Save()
        {
            string path = FilePath;
            if (path == null) { return; }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                // The name only to make the file readable; the key is what counts.
                var names = Character.CharacterList.Where(c => Key(c) != null).GroupBy(Key).ToDictionary(g => g.Key, g => g.First().Info.Name);
                new XDocument(new XElement("BloodTypes", known.OrderBy(p => p.Key).Select(p => new XElement("Person", new XAttribute("key", p.Key),
                    new XAttribute("name", names.TryGetValue(p.Key, out var n) ? n : ""), new XAttribute("type", p.Value))))).Save(path);
            }
            catch (Exception e) { ModLog.Error("BloodTypes.Save", e); }
        }

        public static string Summary()
        {
            var crew = Character.CharacterList.Where(c => c.IsHuman && c.IsOnPlayerTeam && !c.IsDead).ToList();
            int typed = crew.Count(c => Known(c) != null);
            return $"血型：船員 {typed}/{crew.Count} 人驗過{(crew.Count > typed ? $"（沒驗過：{string.Join("、", crew.Where(c => Known(c) == null).Take(4).Select(c => c.Name))}）" : "")}";
        }
    }
}
