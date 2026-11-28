using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What CWP knows an item is good for, read from its own definition (any content package).</summary>
    internal sealed class ItemFacts
    {
        public ItemPrefab Prefab;
        public string Package;
        /// <summary>Vanilla's treatment suitability by affliction id or type (what bots pick treatments by); nonzero only.</summary>
        public readonly Dictionary<Identifier, float> Treats = new Dictionary<Identifier, float>();
        /// <summary>Afflictions (buffs, resistances, side effects) using it puts on the target or the user, largest amount.</summary>
        public readonly Dictionary<Identifier, float> Grants = new Dictionary<Identifier, float>();
        /// <summary>Opiates and the like: using it risks an addiction or an overdose.</summary>
        public bool Addictive;
        /// <summary>Using it poisons (a venom, a toxin): never handed out as medicine.</summary>
        public bool Poisonous;
        /// <summary>Tool tags it carries that repairs or vanilla AI ask for (wrench, screwdriver, weldingequipment...).</summary>
        public readonly HashSet<Identifier> ToolTags = new HashSet<Identifier>();
        public WeaponInfo Weapon;
        /// <summary>Melee: damage per hit (stun counted as 20 a second), seconds between hits, reach; 0 when not melee.</summary>
        public float MeleeHit, MeleeReload, MeleeRange;
        /// <summary>Weapons this is ammo for.</summary>
        public readonly List<ItemPrefab> AmmoFor = new List<ItemPrefab>();
        public bool Diving, Oxygen, WeldingFuel, Battery, TurretAmmo, Recyclable, Container;
        /// <summary>Bags: slots, general-purpose ones in full.</summary>
        public float BagSlots;

        public bool IsMedicine => Treats.Values.Any(v => v > 0f) || Grants.Count > 0 && Prefab.Tags.Contains(Medical);
        private static readonly Identifier Medical = "medical".ToIdentifier();

        /// <summary>How well it treats any of these afflictions (ids or types), the way vanilla sums id and type.</summary>
        public float Suitability(IReadOnlyCollection<AfflictionPrefab> afflictions) =>
            afflictions.Count == 0 ? 0f : afflictions.Max(a => Get(a.Identifier) + Get(a.AfflictionType));

        private float Get(Identifier id) => Treats.TryGetValue(id, out float v) ? v : 0f;
    }

    /// <summary>
    /// Scans every item prefab once loading is done (vanilla and every enabled mod) and sorts them by what they do,
    /// from their own components and numbers instead of item ids: treatments by vanilla's suitability per affliction,
    /// buffs and resistances from their status effects, tools by the tags repairs and vanilla AI ask for, weapons by
    /// their components (melee by actual damage), ammo by the weapons that take it, diving gear, oxygen, fuel, bags,
    /// turret ammo boxes and their recycle recipes. Modules query it ("the best burn treatment", "what grants husk
    /// resistance") so modded items work without listing them; cwp_catalog writes it out for checking.
    /// </summary>
    internal static class ItemCatalog
    {
        /// <summary>Tags vanilla AI looks for on its own, besides those repairs ask for.</summary>
        private static readonly Identifier[] VanillaToolTags = new[]
        {
            "weldingequipment", "cuttingequipment", "fireextinguisher", "handlocker", "mobileradio", "wrenchitem", "screwdriveritem", "wrench", "screwdriver", "crowbar"
        }.Select(s => s.ToIdentifier()).ToArray();
        private static readonly Identifier[] DivingTags = { "diving".ToIdentifier(), "deepdiving".ToIdentifier() };
        private static readonly Identifier AmmoBoxTag = "ammobox".ToIdentifier();
        private static readonly Identifier WeldingFuelTag = "weldingtoolfuel".ToIdentifier();
        private static readonly Identifier BatteryTag = "mobilebattery".ToIdentifier();
        private static readonly Identifier SmallItem = "smallitem".ToIdentifier();
        private static readonly Identifier MediumItem = "mediumitem".ToIdentifier();
        private static readonly Identifier Stun = "stun".ToIdentifier();
        private static readonly Identifier Bleeding = "bleeding".ToIdentifier();
        private static readonly Identifier DamageType = "damage".ToIdentifier();
        private static readonly Identifier BurnType = "burn".ToIdentifier();
        /// <summary>Stun as damage: a second of stun is worth this much.</summary>
        private const float StunWorth = 20f;
        /// <summary>Default melee reload (vanilla MeleeWeapon).</summary>
        private const float DefaultReload = 0.5f;

        private static Dictionary<ItemPrefab, ItemFacts> facts = new Dictionary<ItemPrefab, ItemFacts>();
        private static HashSet<Identifier> toolTags = new HashSet<Identifier>();
        private static int builtFrom = -1;

        public static int Count => facts.Count;
        /// <summary>Bumped on every rebuild: caches built from the catalog compare against it.</summary>
        public static int Version { get; private set; }

        /// <summary>(Re)builds the catalog; cheap to call again, it only rescans when the item list changed.</summary>
        public static void Build(bool force = false)
        {
            int count = ItemPrefab.Prefabs.Count();
            if (!force && count == builtFrom) { return; }
            var all = new Dictionary<ItemPrefab, ItemFacts>();
            var tags = new HashSet<Identifier>(VanillaToolTags);
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                var root = prefab.ConfigElement?.Element;
                if (root == null) { continue; }
                // What repairs ask for (screwdriver, wrench, crowbar...): the same tags mods give their tools.
                foreach (var repairable in root.Elements().Where(e => Is(e, "Repairable")))
                {
                    foreach (var req in repairable.Descendants().Where(e => Is(e, "RequiredItem") || Is(e, "RequiredItems")))
                    {
                        foreach (var id in Weapons.RelatedIds(req)) { tags.Add(id); }
                    }
                }
            }
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                try { all[prefab] = Classify(prefab, tags); }
                catch (Exception e) { DebugConsole.NewMessage($"[CWP] 物品目錄：{prefab.Identifier} 分類失敗：{e.Message}", Microsoft.Xna.Framework.Color.Orange); }
            }
            // Ammo: the reverse of each weapon's ammo list.
            foreach (var weapon in all.Values.Where(f => f.Weapon?.WeaponLike == true && f.Weapon.Ammo.Length > 0))
            {
                foreach (var ammo in all.Values.Where(f => f.Prefab.Identifier.Value.Length > 0 && Weapons.IsAmmoFor(f.Prefab, weapon.Weapon)))
                {
                    ammo.AmmoFor.Add(weapon.Prefab);
                }
            }
            facts = all;
            toolTags = tags;
            builtFrom = count;
            Version++;
        }

        public static ItemFacts Of(ItemPrefab prefab)
        {
            if (prefab == null) { return null; }
            if (facts.Count == 0) { Build(); }
            return facts.TryGetValue(prefab, out var f) ? f : null;
        }

        public static ItemFacts Of(Item item) => Of(item?.Prefab);

        public static IEnumerable<ItemFacts> All
        {
            get
            {
                if (facts.Count == 0) { Build(); }
                return facts.Values;
            }
        }

        // ---------- queries ----------

        /// <summary>Afflictions matching these ids or types.</summary>
        public static List<AfflictionPrefab> Afflictions(IEnumerable<Identifier> idsOrTypes)
        {
            var set = new HashSet<Identifier>(idsOrTypes);
            return AfflictionPrefab.Prefabs.Where(a => set.Contains(a.Identifier) || set.Contains(a.AfflictionType)).ToList();
        }

        /// <summary>Items treating these afflictions, best first (addictive ones count a bit less).</summary>
        public static List<(ItemPrefab Prefab, float Suitability)> Treatments(IEnumerable<Identifier> idsOrTypes)
        {
            var afflictions = Afflictions(idsOrTypes);
            return All.Select(f => (f.Prefab, s: f.Suitability(afflictions)))
                .Where(p => p.s > 0f)
                .OrderByDescending(p => Rank(p.Prefab, p.s))
                .ToList();
        }

        /// <summary>Ranking value for a treatment: its suitability, addictive ones at 70 %.</summary>
        public static float Rank(ItemPrefab prefab, float suitability) => Of(prefab)?.Addictive == true ? suitability * 0.7f : suitability;

        /// <summary>
        /// Medicine that holds the husk infection off: grants husk resistance AND treats the infection (vanilla
        /// antibiotics: 30), neither addictive nor poisonous (modded venoms and stims also grant the resistance).
        /// </summary>
        public static List<ItemPrefab> HuskPreventives()
        {
            var infection = "huskinfection".ToIdentifier();
            return Granting("huskinfectionresistance".ToIdentifier())
                .Where(p => Of(p) is ItemFacts f && f.Treats.TryGetValue(infection, out float s) && s > 0f && !f.Addictive && !f.Poisonous)
                .ToList();
        }

        /// <summary>Items whose use puts this affliction (a buff or a resistance) on the target or the user.</summary>
        public static List<ItemPrefab> Granting(Identifier affliction) =>
            All.Where(f => f.Grants.ContainsKey(affliction)).OrderByDescending(f => f.Grants[affliction]).Select(f => f.Prefab).ToList();

        /// <summary>The items that treat this affliction best (within 80 % of the best), e.g. the husk cure.</summary>
        public static List<ItemPrefab> BestTreatments(Identifier affliction)
        {
            var list = Treatments(new[] { affliction });
            if (list.Count == 0) { return new List<ItemPrefab>(); }
            float best = list.Max(p => p.Suitability);
            return list.Where(p => p.Suitability >= best * 0.8f).Select(p => p.Prefab).ToList();
        }

        public static bool IsToolTag(Identifier tag) => toolTags.Contains(tag);

        // ---------- classification ----------

        private static ItemFacts Classify(ItemPrefab prefab, HashSet<Identifier> tags)
        {
            var f = new ItemFacts { Prefab = prefab, Package = prefab.ContentPackage?.Name ?? "?" };
            var root = prefab.ConfigElement?.Element;

            if (prefab.treatmentSuitability != null)
            {
                foreach (var pair in prefab.treatmentSuitability)
                {
                    if (Math.Abs(pair.Value) > 0.001f) { f.Treats[pair.Key] = pair.Value; }
                }
            }
            foreach (var tag in prefab.Tags)
            {
                if (tags.Contains(tag)) { f.ToolTags.Add(tag); }
            }
            f.Diving = DivingTags.Any(prefab.Tags.Contains);
            f.Oxygen = prefab.Tags.Contains(Tags.OxygenSource);
            f.WeldingFuel = prefab.Tags.Contains(WeldingFuelTag);
            f.Battery = prefab.Tags.Contains(BatteryTag);
            f.TurretAmmo = prefab.Tags.Contains(AmmoBoxTag);
            if (root == null) { return f; }

            // What using it does to the target/user: buffs, resistances, side effects.
            foreach (var effect in root.Descendants().Where(e => Is(e, "StatusEffect")))
            {
                string type = Attr(effect, "type") ?? "";
                if (!type.StartsWith("OnUse", StringComparison.OrdinalIgnoreCase) && !type.StartsWith("OnSuccess", StringComparison.OrdinalIgnoreCase) &&
                    !type.StartsWith("OnFailure", StringComparison.OrdinalIgnoreCase)) { continue; }
                foreach (var a in effect.Elements().Where(e => Is(e, "Affliction")))
                {
                    var id = (Attr(a, "identifier") ?? "").ToIdentifier();
                    float amount = Float(a, "amount", Float(a, "strength", 0f));
                    if (id.IsEmpty || amount <= 0f) { continue; }
                    f.Grants[id] = Math.Max(f.Grants.TryGetValue(id, out float old) ? old : 0f, amount);
                }
            }
            f.Addictive = f.Grants.Keys.Any(IsAddiction) || f.Treats.Any(p => p.Value < 0f && IsAddiction(p.Key));
            f.Poisonous = f.Grants.Keys.Any(IsPoison);

            f.Weapon = Weapons.Get(prefab);
            var melee = root.Elements().FirstOrDefault(e => Is(e, "MeleeWeapon"));
            if (melee != null)
            {
                f.MeleeReload = Math.Max(0.1f, Float(melee, "reload", DefaultReload));
                f.MeleeRange = Float(melee, "range", 0f);
                f.MeleeHit = AttackValue(melee.Elements().FirstOrDefault(e => Is(e, "Attack")));
            }

            float slots = 0f;
            foreach (var container in root.Elements().Where(e => Is(e, "ItemContainer")))
            {
                f.Container = true;
                int capacity = (int)Float(container, "capacity", 0f);
                var containable = container.Elements().Where(e => Is(e, "Containable")).SelectMany(e => Ids(Attr(e, "items"))).ToList();
                bool general = containable.Contains(SmallItem) || containable.Contains(MediumItem);
                slots += capacity * (general ? 1f : 1f / 3f);
            }
            var wearable = root.Elements().FirstOrDefault(e => Is(e, "Wearable"));
            if (wearable != null && (Attr(wearable, "slots") ?? "").Split(',', '+').Any(s => s.Trim().Equals("Bag", StringComparison.OrdinalIgnoreCase)) &&
                f.Weapon?.WeaponLike != true)
            {
                f.BagSlots = slots;
            }
            f.Recyclable = root.Elements().Where(e => Is(e, "Fabricate")).Any(fab =>
                fab.Elements().Where(e => Is(e, "RequiredItem")).Any(r =>
                    Float(r, "maxcondition", 1f) <= 0.1f && !string.Equals(Attr(r, "usecondition"), "true", StringComparison.OrdinalIgnoreCase)));
            return f;
        }

        private static bool IsPoison(Identifier id)
        {
            if (id.Value.IndexOf("poison", StringComparison.OrdinalIgnoreCase) >= 0) { return true; }
            return AfflictionPrefab.Prefabs.ContainsKey(id) && AfflictionPrefab.Prefabs[id].AfflictionType.Value.IndexOf("poison", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsAddiction(Identifier id) =>
            id.Value.IndexOf("addiction", StringComparison.OrdinalIgnoreCase) >= 0 || id.Value.IndexOf("overdose", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Damage of one hit: wounds and burns in full, bleeding half, stun at <see cref="StunWorth"/> a second, the rest a quarter.</summary>
        private static float AttackValue(XElement attack)
        {
            if (attack == null) { return 0f; }
            float value = 0f;
            foreach (var a in attack.Elements().Where(e => Is(e, "Affliction")))
            {
                var id = (Attr(a, "identifier") ?? "").ToIdentifier();
                float strength = Float(a, "strength", Float(a, "amount", 0f));
                if (strength <= 0f) { continue; }
                if (id == Stun) { value += strength * StunWorth; continue; }
                if (id == Bleeding) { value += strength * 0.5f; continue; }
                var type = AfflictionPrefab.Prefabs.ContainsKey(id) ? AfflictionPrefab.Prefabs[id].AfflictionType : id;
                value += type == DamageType || type == BurnType ? strength : strength * 0.25f;
            }
            return value;
        }

        /// <summary>
        /// Ranking value of a melee weapon from its numbers: half its damage per hit, half per second (a heavy slow
        /// axe and a quick knife both count), kept under the guns (vanilla ranks guns 50-80).
        /// </summary>
        public static float MeleeScore(ItemFacts f) => f == null ? 0f : MeleeScore(f.MeleeHit, f.MeleeReload);

        private static float MeleeScore(float hit, float reload)
        {
            if (hit <= 0f) { return 0f; }
            float value = 0.5f * hit + 0.5f * hit / Math.Max(0.1f, reload);
            return Math.Min(49f, 5f + value * 0.8f);
        }

        /// <summary>Vanilla's value or the damage-based one, whichever is higher (effects outside the attack aren't counted).</summary>
        internal static float MeleeRank(XElement root, float combat) => Math.Max(MeleeScore(root), combat);

        /// <summary>The same score straight from an item's definition (for <see cref="Weapons"/>, which the catalog itself uses).</summary>
        internal static float MeleeScore(XElement root)
        {
            var melee = root?.Elements().FirstOrDefault(e => Is(e, "MeleeWeapon"));
            if (melee == null) { return 0f; }
            return MeleeScore(AttackValue(melee.Elements().FirstOrDefault(e => Is(e, "Attack"))), Float(melee, "reload", DefaultReload));
        }

        // ---------- report ----------

        public static void Report(StringBuilder sb)
        {
            Build();
            sb.AppendLine($"== 物品目錄（掃描 {facts.Count} 個物品，依物品本身的設定分類，不靠物品 ID）==");
            sb.AppendLine("模組的物品只要照原版的方式定義（療效、標籤、元件），CWP 就會自動當成同一類使用。");
            sb.AppendLine();

            sb.AppendLine("-- 藥品：各症狀最適合的前 6 名（原版療效分數；* = 會成癮，排序時打 7 折）--");
            var keys = new[] { "bleeding", "burn", "damage", "bloodloss", "huskinfection", "infection", "oxygenlow", "paralysis", "radiationsickness", "poison" };
            foreach (var key in keys)
            {
                var list = Treatments(new[] { key.ToIdentifier() }).Take(6).ToList();
                if (list.Count == 0) { continue; }
                sb.AppendLine($"  {key,-18} {string.Join("、", list.Select(p => $"{p.Prefab.Name.Value}[{p.Prefab.Identifier}] {p.Suitability:0}{(Of(p.Prefab).Addictive ? "*" : "")}"))}");
            }
            sb.AppendLine();

            sb.AppendLine("-- 用了會給的狀態（抗性、增益），例如畫皮抗性 = 預防畫皮 --");
            foreach (var id in new[] { "huskinfectionresistance", "pressurestabilized", "hyperactivity", "combatstimulant", "nausea" })
            {
                var list = Granting(id.ToIdentifier()).Take(6).ToList();
                if (list.Count == 0) { continue; }
                sb.AppendLine($"  {id,-24} {string.Join("、", list.Select(p => $"{p.Name.Value}[{p.Identifier}]"))}");
            }
            var cure = BestTreatments("huskinfection".ToIdentifier());
            sb.AppendLine($"  畫皮解藥（治 huskinfection 最好的）：{(cure.Count > 0 ? string.Join("、", cure.Select(p => $"{p.Name.Value}[{p.Identifier}]")) : "無")}");
            sb.AppendLine();

            sb.AppendLine("-- 工具（修理需要的標籤＋原版 AI 會找的標籤）--");
            foreach (var tag in toolTags.OrderBy(t => t.Value))
            {
                var list = facts.Values.Where(f => f.ToolTags.Contains(tag)).Select(f => $"{f.Prefab.Name.Value}[{f.Prefab.Identifier}]").Take(8).ToList();
                if (list.Count == 0) { continue; }
                sb.AppendLine($"  {tag.Value,-20} {string.Join("、", list)}{(list.Count == 8 ? "…" : "")}");
            }
            sb.AppendLine();

            sb.AppendLine("-- 近戰武器（實際傷害：每擊、出手間隔、評分；評分低於槍）--");
            foreach (var f in facts.Values.Where(f => f.Weapon?.IsWeapon == true && !f.Weapon.Ranged && f.MeleeHit > 0f).OrderByDescending(MeleeScore).Take(20))
            {
                sb.AppendLine($"  {f.Prefab.Name.Value}[{f.Prefab.Identifier}] 每擊 {f.MeleeHit:0.#}、間隔 {f.MeleeReload:0.##} 秒、距離 {f.MeleeRange:0}、評分 {MeleeScore(f):0.#}（原版戰鬥值 {f.Weapon.Combat:0}）");
            }
            sb.AppendLine();

            sb.AppendLine("-- 包包（可放在包包欄位，格數：一般格全算、限定格 1/3）--");
            foreach (var f in facts.Values.Where(f => f.BagSlots > 0f).OrderByDescending(f => f.BagSlots))
            {
                sb.AppendLine($"  {f.Prefab.Name.Value}[{f.Prefab.Identifier}] {f.BagSlots:0.#} 格（{f.Package}）");
            }
            sb.AppendLine();

            sb.AppendLine("-- 其他 --");
            void Line(string name, Func<ItemFacts, bool> pick)
            {
                var list = facts.Values.Where(pick).Select(f => f.Prefab.Identifier.Value).Take(15).ToList();
                sb.AppendLine($"  {name,-10} {list.Count}{(list.Count == 15 ? "+" : "")}：{string.Join(", ", list)}");
            }
            Line("潛水裝", f => f.Diving);
            Line("氧氣", f => f.Oxygen);
            Line("焊槍燃料", f => f.WeldingFuel);
            Line("電池", f => f.Battery);
            Line("砲塔彈藥箱", f => f.TurretAmmo);
            Line("可回收", f => f.Recyclable && f.TurretAmmo);
            sb.AppendLine();
        }

        // ---------- xml helpers ----------

        private static bool Matches(ItemPrefab prefab, Identifier[] idsOrTags) => idsOrTags.Any(id => prefab.Identifier == id || prefab.Tags.Contains(id));

        private static bool Is(XElement e, string name) => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

        private static string Attr(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        private static float Float(XElement e, string name, float fallback) =>
            float.TryParse(Attr(e, name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;

        private static IEnumerable<Identifier> Ids(string list) =>
            string.IsNullOrWhiteSpace(list)
                ? Enumerable.Empty<Identifier>()
                : list.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).Select(s => s.ToIdentifier());
    }
}
