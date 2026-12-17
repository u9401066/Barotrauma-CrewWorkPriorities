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
    /// only remembered for the round). What the crew knew only counts while it is still the blood's (Neurotrauma's
    /// revival clears the blood type and rolls a new one). A transfusion for someone whose type is known uses compatible
    /// blood, the same type first (O- is kept for the unknown); without it only O-. Packs are named after the type
    /// (bloodpacka_negative), O- is antibloodloss2.
    /// </summary>
    internal static partial class BloodTypes
    {
        internal static Module Register() => new Module("血型")
        {
            Reset = Reset,
            Tick = (m, c) => Testing(),
            Patches = p => p.Patch(typeof(Item), nameof(Item.ApplyTreatment), typeof(BloodTypes), prefix: nameof(TreatmentPrefix), postfix: nameof(TreatmentPostfix),
                args: new[] { typeof(Character), typeof(Character), typeof(Limb) })
        };

        /// <summary>Neurotrauma's blood analyser does nothing below this charge (its condition; each use drains it, 5 s later it is full).</summary>
        internal const float AnalyserCharge = 50f;
        internal static readonly Identifier Analyser = "bloodanalyzer".ToIdentifier();
        private static readonly Identifier DonorCard = "donorcard".ToIdentifier();
        /// <summary>Whose record no longer matched their blood this round (said once).</summary>
        private static readonly HashSet<Character> stale = new HashSet<Character>();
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
            stale.Clear();
            loadedFor = null;
            Load();
            ResetTesting();
        }

        /// <summary>Per character, like NT Medical Records: a renamed or same-named character keeps its own.</summary>
        private static string Key(Character c) => c?.Info == null ? null : $"i{c.Info.GetIdentifierUsingOriginalName()}";

        /// <summary>
        /// The blood type the crew knows for this person ("a_negative"…), or null. The blood itself is only looked at when
        /// something is known (first aid asks for every blood pack it considers).
        /// </summary>
        public static string Known(Character c)
        {
            if (c == null) { return null; }
            string card = FromCard(c);
            thisRound.TryGetValue(c, out var tested);
            Load();
            string key = Key(c);
            string record = key != null && known.TryGetValue(key, out var type) ? type : null;
            // Known before 2.16.1 by name: into this campaign's record.
            string old = record == null && key != null && oldByName is { Count: > 0 } && Patients.IsCrew(c) && c.Info?.Name is string name &&
                oldByName.TryGetValue(name, out var byName) && FilePath != null ? byName : null;
            if (card == null && tested == null && record == null && old == null) { return null; }
            string actual = Actual(c);
            if (Still(c, card, actual) is string fromCard) { return fromCard; }
            if (Still(c, tested, actual) is string round) { return round; }
            if (record != null) { return Still(c, record, actual); }
            if (old != null && Still(c, old, actual) != null)
            {
                known[key] = old;
                Save();
                return old;
            }
            return null;
        }

        /// <summary>
        /// The type the crew knows, while it is still the blood's. Neurotrauma's revival takes every affliction to 0, the
        /// blood type too, and rolls a new one the next time it asks (an analyser, a transfusion): until then nobody knows
        /// it, after that an old card or record may be wrong. Without Neurotrauma there is nothing to compare.
        /// </summary>
        private static string Still(Character c, string type, string actual)
        {
            if (type == null || !NtBridge.Present || type == actual) { return type; }
            if (actual != null && stale.Add(c))
            {
                Log.Problem(LogArea.Medical, $"[CWP 醫療] {c.Name} 的血型紀錄（{Display(type)}）和現在的血不符（例如 Neurotrauma 復活後會重抽血型）→ 當成沒驗過：只輸 O-，之後再驗", Color.Orange);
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

        /// <summary>
        /// What the blood really is (Neurotrauma's hidden affliction), whether anyone knows it or not. Only one that is
        /// there (above 0, as Neurotrauma asks): a mission patient's other types are set to 0 (NTCS Mission Expansion), and
        /// a revival leaves them all at 0.
        /// </summary>
        private static string Actual(Character c) =>
            c?.CharacterHealth?.GetAllAfflictions().Where(a => a.Strength > 0f).Select(a => a.Identifier.Value).FirstOrDefault(id => Parse(id) != null);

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
        /// The pack a draw from someone of this type gives, as Neurotrauma names it (NTItemsData, "emptybloodpack": O- is
        /// antibloodloss2, any other "bloodpack" + type).
        /// </summary>
        public static Identifier PackFor(string type) => (type == "o_negative" ? "antibloodloss2" : $"bloodpack{type}").ToIdentifier();

        /// <summary>Every blood type the game knows (Neurotrauma's afflictions, an add-on's too), O- first.</summary>
        internal static List<string> AllTypes() =>
            AfflictionPrefab.Prefabs.Select(p => p.Identifier.Value).Where(id => Parse(id) != null).Distinct().OrderBy(id => id == "o_negative" ? 0 : 1).ThenBy(id => id).ToList();

        /// <summary>How many types this blood may go to (O- all of them, AB+ only its own): the rarer to give away, the higher.</summary>
        internal static int Universality(string type) => type == null ? 0 : AllTypes().Count(t => FitFor(PackFor(type), t) > 0f);

        /// <summary>
        /// Whether the pack may go to this patient: 1 the same type, 0.8 compatible, 0 not (or not known to be: only O-
        /// for someone whose type nobody has checked).
        /// </summary>
        public static float Fit(Identifier pack, Character patient) => Parse(PackType(pack)) == null ? 1f : FitFor(pack, Known(patient));

        /// <summary><see cref="Fit(Identifier, Character)"/> for a patient whose known type (or null) was asked already.</summary>
        internal static float FitFor(Identifier pack, string type)
        {
            var donor = Parse(PackType(pack));
            if (donor == null) { return 1f; }
            if (type == null) { return PackType(pack) == "o_negative" ? 1f : 0f; }
            var to = Parse(type).Value;
            var d = donor.Value;
            bool fits = (!d.A || to.A) && (!d.B || to.B) && (!d.Rh || to.Rh);
            return !fits ? 0f : PackType(pack) == type ? 1f : 0.8f;
        }

        /// <summary>The analyser's charge before it is used (the use drains it before <see cref="TreatmentPostfix"/>).</summary>
        public static void TreatmentPrefix(Item __instance, out float __state) => __state = __instance?.Condition ?? 0f;

        /// <summary>
        /// A blood analyser used on someone (by anyone): the crew now knows their type. As Neurotrauma does it
        /// (NTItemsData, "bloodanalyzer"): below half charge nothing at all; from half charge the type is in the readout
        /// right away, with or without a cartridge (a cartridge, used up, only adds the donor card to the ID card a moment
        /// later: Neurotrauma queues it after 35 ms, so it is there well within half a second; or to the analyser when
        /// the ID card has one already). A patient with no type yet gets one then.
        /// </summary>
        public static void TreatmentPostfix(Item __instance, Character user, Character character, float __state, bool __runOriginal)
        {
            // 2.22.2 (K1, §11.4): Expected (the medical mod replaces vanilla's treatment): counted, runs as before.
            Compat.Seen("Item.ApplyTreatment", __runOriginal);
            try
            {
                if (!Config.IsAuthority || !NtBridge.Present || __instance?.Prefab.Identifier != Analyser || character == null || user == null) { return; }
                if (__state < AnalyserCharge) { return; }
                string type = Actual(character);
                if (type == null || Known(character) == type) { return; }
                // The record only for our own crew in a campaign; anyone else (a passenger) for this round.
                bool record = FilePath != null && Patients.IsCrew(character) && Key(character) != null;
                if (record)
                {
                    known[Key(character)] = type;
                    Save();
                }
                else { thisRound[character] = type; }
                Log.Line($"[CWP 醫療] {user?.Name ?? "?"} 驗了 {character.Name} 的血型：{Display(type)}（之後輸血照這個血型{(record ? "" : "，只記這一回合")}）", Color.LightGreen);
            }
            catch (Exception e) { ModLog.Error("BloodTypes.Treatment", e); }
        }

        /// <summary>Neurotrauma's blood type afflictions ("a_negative"…).</summary>
        internal static bool IsBloodType(string id) => Parse(id) != null;

        /// <summary>The type on the donor card in the ID card, or null (for the test harness).</summary>
        internal static string CardType(Character c) => c == null ? null : FromCard(c);

        /// <summary>The test harness: what the blood really is (known or not), to make it known for a scenario.</summary>
        internal static string ActualType(Character c) => Actual(c);

        /// <summary>
        /// The test harness: forget what this round learned about this person (the campaign record is never touched), and
        /// say what it was, to put back with <see cref="RestoreRound"/>.
        /// </summary>
        internal static (string Type, bool Stale) ForgetRound(Character c)
        {
            var was = (thisRound.TryGetValue(c, out var type) ? type : null, stale.Contains(c));
            thisRound.Remove(c);
            stale.Remove(c);
            return was;
        }

        /// <summary>The test harness: what this round knew about this person before a test, back as it was.</summary>
        internal static void RestoreRound(Character c, (string Type, bool Stale) was)
        {
            if (was.Type != null) { thisRound[c] = was.Type; } else { thisRound.Remove(c); }
            if (was.Stale) { stale.Add(c); } else { stale.Remove(c); }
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
            var crew = Character.CharacterList.Where(c => c.IsHuman && Patients.IsCrew(c) && !c.IsDead).ToList();
            int typed = crew.Count(c => Known(c) != null);
            return $"血型：船員 {typed}/{crew.Count} 人驗過{(crew.Count > typed ? $"（沒驗過：{string.Join("、", crew.Where(c => Known(c) == null).Take(4).Select(c => c.Name))}）" : "")}";
        }
    }
}
