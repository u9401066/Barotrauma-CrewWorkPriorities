using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 自動判讀 (2.20.5) in the medical knowledge: every item with no declaration of its own and no medical.xml row is
    /// judged by <see cref="Derivation"/>, medical.xml's &lt;Derive&gt; rows switch it off or correct a value, and what is
    /// left is added to each affliction it treats as a <see cref="Source.Derived"/> entry (by identifier, or by type
    /// unless the affliction is kept from vanilla bots; one reached only through the limb used on only to an affliction
    /// on a limb). From there it goes through the same doors as declared items: the candidate lists, the item scores,
    /// the skill gate (strict: only someone with the item's own skill), the watch, the reserves and the efficacy learner.
    /// It is never in the kit, never crafted and never named as missing. Only managed bots see it
    /// (<see cref="DropDerived"/>), and <see cref="Allowed"/> is the one place that says whether an item may be used.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>&lt;Medical derive derivedweight&gt; (2.20.5).</summary>
        internal static partial class Settings
        {
            /// <summary>Use other mods' medical items that declare nothing, by what their own effects do.</summary>
            public static bool Derive = true;
            /// <summary>A derived item scores at most this share of a declared or known one for the same affliction.</summary>
            public static float DerivedWeight = 0.5f;

            private static void LoadDerivation(SectionReader r)
            {
                Derive = r.Bool("derive", true);
                DerivedWeight = r.Float("derivedweight", 0.5f, 0f, 1f);
            }
        }

        /// <summary>One item the derivation looked at this round, after medical.xml's corrections.</summary>
        internal sealed class DerivedItem
        {
            public ItemPrefab Prefab;
            public Derivation.Result Result;
            public bool Used;
            public string Why;
            /// <summary>What it is used for (ids or types; negative: what it adds), after &lt;Derive&gt;.</summary>
            public readonly Dictionary<Identifier, float> Treats = new Dictionary<Identifier, float>();
        }

        /// <summary>medical.xml &lt;Derive use="false"&gt;: never derived, and why.</summary>
        private static readonly Dictionary<Identifier, string> deriveOff = new Dictionary<Identifier, string>();
        /// <summary>medical.xml &lt;Derive affliction effect&gt;: a derived value set by hand (0: cancelled).</summary>
        private static readonly Dictionary<(Identifier Item, Identifier Key), float> deriveFix = new Dictionary<(Identifier, Identifier), float>();
        private static readonly Dictionary<Identifier, DerivedItem> derivedItems = new Dictionary<Identifier, DerivedItem>();
        private static readonly HashSet<Identifier> derivedUsed = new HashSet<Identifier>();
        /// <summary>
        /// Every item ever written into vanilla's lists as derived this session (never cleared): vanilla rebuilds those
        /// lists only at a round start, before CWP's reset, so one switched off (derive="false", &lt;Derive use="false"&gt;)
        /// stays on them for a round and is masked by this.
        /// </summary>
        private static readonly HashSet<Identifier> everDerived = new HashSet<Identifier>();

        /// <summary>
        /// 2.22.10.2 K4 (WP-C item 4): items whose declaration names something no loaded affliction is (an id or type that
        /// matches nothing: Enhanced Armaments' comma-joined "lacerations, gunshotwound, …"), with those dead keys and the
        /// afflictions their own effects were derived for in its place, for cwp_medical and the NT contract check.
        /// </summary>
        private static readonly List<(Identifier Item, string Dead, string Filled)> deadDeclared = new List<(Identifier, string, string)>();

        private static void ResetDerived()
        {
            deadDeclared.Clear();
            deriveOff.Clear();
            deriveFix.Clear();
            derivedItems.Clear();
            derivedUsed.Clear();
        }

        /// <summary>
        /// Whether bots may use this item at all: not &lt;Avoid&gt;ed everywhere in medical.xml. The one predicate for a
        /// ban list; a derived item is only added when allowed (a declared one is dropped where it is avoided, in Adjust).
        /// </summary>
        internal static bool Allowed(Identifier item) => Avoided(item, null) == null;

        /// <summary>
        /// &lt;Derive item="…" use="false" why="…" /&gt; switches the derivation off for those items;
        /// &lt;Derive item="…" affliction="id or type,…" effect="N" /&gt; sets a derived value (0 cancels it, a new key adds one).
        /// </summary>
        private static void DeriveElement(XElement e)
        {
            var items = Ids(e, "item");
            if (items.Length == 0)
            {
                tableWarnings.Add($"medical.xml：<Derive> 要有 item（{e}）");
                return;
            }
            foreach (var item in items.Where(i => !ItemPrefab.Prefabs.ContainsKey(i))) { tableWarnings.Add($"medical.xml：沒有物品 {item}（<Derive>）"); }
            if (string.Equals((string)e.Attribute("use"), "false", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var item in items) { deriveOff[item] = (string)e.Attribute("why") ?? ""; }
                return;
            }
            var keys = Ids(e, "affliction");
            if (keys.Length == 0 || !float.TryParse((string)e.Attribute("effect"), NumberStyles.Float, CultureInfo.InvariantCulture, out float effect))
            {
                tableWarnings.Add($"medical.xml：<Derive> 要有 use=\"false\"，或 affliction 和 effect（{e}）");
                return;
            }
            foreach (var key in keys)
            {
                if (!AfflictionPrefab.Prefabs.Any(p => p.Identifier == key || p.AfflictionType == key)) { tableWarnings.Add($"medical.xml：沒有病症或類型 {key}（<Derive>）"); continue; }
                foreach (var item in items) { deriveFix[(item, key)] = effect; }
            }
        }

        /// <summary>
        /// From Build, after the table and Neurotrauma: every item with no declaration and no row of its own is judged,
        /// corrected by medical.xml and, when used, added to the afflictions it treats. 2.22.10.2 K4 (WP-C item 4): per item
        /// and affliction, an item whose declaration has a key no loaded affliction matches (<see cref="DeadKeys"/>) is
        /// judged too, and added only to the afflictions its live declaration doesn't cover.
        /// </summary>
        private static void AddDerived()
        {
            var (table, nt) = Vouched();
            var heals = new Dictionary<AfflictionPrefab, float>();
            var liveKeys = new HashSet<Identifier>();
            foreach (var p in AfflictionPrefab.Prefabs)
            {
                liveKeys.Add(p.Identifier);
                liveKeys.Add(p.AfflictionType);
            }
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                var id = prefab.Identifier;
                var declared = ItemCatalog.Of(prefab)?.Treats;
                string dead = declared != null && declared.Count > 0 ? DeadKeys(declared, liveKeys) : null;
                if ((declared != null && declared.Count > 0 && dead == null) || table.Contains(id) || nt.Contains(id)) { continue; }
                var result = Derivation.Of(prefab);
                if (!result.Used && !Derivation.LooksMedical(prefab)) { continue; }
                var d = new DerivedItem { Prefab = prefab, Result = result, Why = result.Why };
                derivedItems[id] = d;
                if (!result.Used)
                {
                    if (dead != null) { deadDeclared.Add((id, dead, $"沒有補（{result.Why}）")); }
                    continue;
                }
                foreach (var (key, value) in result.Treats) { d.Treats[key] = value; }
                foreach (var ((item, key), value) in deriveFix)
                {
                    if (item != id) { continue; }
                    if (value == 0f) { d.Treats.Remove(key); }
                    else { d.Treats[key] = value; }
                }
                d.Why = deriveOff.TryGetValue(id, out var off) ? $"medical.xml 關掉了（{off}）"
                    : !Allowed(id) ? $"medical.xml 的 <Avoid>：{Avoided(id, null)}"
                    : ItemBans.Banned(id) ? $"medical.xml 的 <Ban>：{ItemBans.Why(id)}"
                    : !d.Treats.Values.Any(v => v > 0f) ? "medical.xml 把推得的都取消了"
                    : !Settings.Derive ? "自動判讀關著（<Medical derive=\"false\">）"
                    : result.Why;
                d.Used = d.Why == result.Why;
                if (!d.Used)
                {
                    if (dead != null) { deadDeclared.Add((id, dead, $"沒有補（{d.Why}）")); }
                    continue;
                }
                d.Used = false;
                List<string> filled = dead != null ? new List<string>() : null;
                foreach (var c in conditions.Values)
                {
                    float effect = DerivedPart(d, c.Prefab, c.Prefab.Identifier) +
                        (c.Prefab.AfflictionType != c.Prefab.Identifier ? DerivedPart(d, c.Prefab, c.Prefab.AfflictionType) : 0f);
                    if (effect == 0f) { continue; }
                    // A live declaration for this affliction stays the item's word on it (only the dead keys are filled).
                    if (filled != null && (effect < 0f || c.Remedies.Exists(r => r.Item == id && r.Source == Source.Declared))) { continue; }
                    // Not for what heals by itself (only above where it stops doing so; never when it always does).
                    float from = 0f;
                    if (effect > 0f)
                    {
                        if (!heals.TryGetValue(c.Prefab, out float below)) { heals[c.Prefab] = below = Derivation.HealsBelow(c.Prefab); }
                        from = Derivation.DerivedFrom(below, c.Prefab.TreatmentThreshold, c.Prefab.MaxStrength);
                        if (float.IsNaN(from)) { continue; }
                    }
                    int before = c.Remedies.Count;
                    Add(c, new Remedy { Item = id, Effect = effect, From = from, Source = Source.Derived, Skill = result.Skill, Strict = result.Skill.Length > 0, Kit = false,
                        Note = filled != null ? "自動判讀：宣告對不上載入的病症，依物品自己的效果補上" : "自動判讀：依物品自己的效果推得" });
                    if (effect > 0f && c.Remedies.Count > before)
                    {
                        filled?.Add(c.Prefab.Identifier.Value);
                        derivedUsed.Add(id);
                        d.Used = true;
                    }
                }
                if (filled != null) { deadDeclared.Add((id, dead, filled.Count > 0 ? string.Join("、", filled) : "沒有補（效果推不出宣告以外的病症）")); }
            }
        }

        /// <summary>
        /// 2.22.10.2 K4: the declared keys (vanilla's SuitableTreatment identifier or type, one Identifier each: Ref R153,
        /// ItemPrefab.cs "suitabletreatment") that no loaded affliction has as its id or type (<paramref name="live"/>), joined; null: none.
        /// </summary>
        private static string DeadKeys(Dictionary<Identifier, float> declared, HashSet<Identifier> live)
        {
            string dead = null;
            foreach (var key in declared.Keys)
            {
                if (!live.Contains(key)) { dead = dead == null ? key.Value : $"{dead}｜{key.Value}"; }
            }
            return dead;
        }

        /// <summary>Items whose declaration matches no loaded affliction, what was dead and what was derived in its place.</summary>
        internal static IReadOnlyList<(Identifier Item, string Dead, string Filled)> DeadDeclared
        {
            get
            {
                Build();
                return deadDeclared;
            }
        }

        /// <summary>
        /// The derived value of one key for this affliction: a gain reached only through the limb used on counts only for
        /// an affliction on a limb, and none for an affliction kept from vanilla bots (threshold above its maximum: a
        /// bandage, a cast, an arterial cut, or what heals by itself, which its mod treats otherwise or not at all: by its
        /// identifier as much as by its type, since a mod's "type=nausea" equals the identifier). A harm always counts.
        /// </summary>
        private static float DerivedPart(DerivedItem d, AfflictionPrefab affliction, Identifier key)
        {
            if (!d.Treats.TryGetValue(key, out float value)) { return 0f; }
            if (value <= 0f) { return value; }
            if (d.Result.LimbOnly.Contains(key) && !affliction.LimbSpecific) { return 0f; }
            return affliction.TreatmentThreshold > affliction.MaxStrength ? 0f : value;
        }

        /// <summary>What the derivation made of this item this round (null: it has a declaration or a row, or looks nothing like medicine).</summary>
        internal static DerivedItem DerivedOf(Identifier item)
        {
            Build();
            return derivedItems.TryGetValue(item, out var d) ? d : null;
        }

        /// <summary>Every item the derivation looked at this round.</summary>
        internal static IReadOnlyCollection<DerivedItem> DerivedItems
        {
            get
            {
                Build();
                return derivedItems.Values;
            }
        }

        /// <summary>
        /// Derived items are on every affliction's list, but only CWP's own bots use them: a user CWP doesn't manage
        /// (another team's bot, a player's health window in single player) never sees one, ever derived this session;
        /// a managed bot doesn't see one that isn't derived any more (switched off since vanilla last built its lists:
        /// nothing would use it, so a bot fetched it in vain). An item that declares a treatment now keeps it.
        /// </summary>
        internal static void DropDerived(Dictionary<Identifier, float> suitability, bool managed)
        {
            if (!Active || suitability.Count == 0 || everDerived.Count == 0) { return; }
            Build();
            foreach (var item in suitability.Keys.Where(i => everDerived.Contains(i) && !(managed && derivedUsed.Contains(i)) && !Declares(i)).ToList())
            {
                suitability.Remove(item);
            }
        }

        /// <summary>The item declares a treatment of its own (then it isn't a derived one, whatever it was before).</summary>
        private static bool Declares(Identifier item) => ItemPrefab.Prefabs.TryGet(item, out var prefab) && (ItemCatalog.Of(prefab)?.Treats.Count ?? 0) > 0;

        /// <summary>From vanilla's list refresh: this item goes on an affliction's list as derived (<see cref="everDerived"/>); returns it.</summary>
        private static Identifier WroteDerived(Identifier item)
        {
            everDerived.Add(item);
            return item;
        }

        /// <summary>The used ones and what they treat ("bleeding、burn"), for the efficacy learner's kinds.</summary>
        internal static IEnumerable<(Identifier Item, string Claims)> DerivedClaims()
        {
            Build();
            return derivedUsed.Select(id => (id, string.Join("、", derivedItems[id].Treats.Where(p => p.Value > 0f).Select(p => p.Key.Value))));
        }
    }
}
