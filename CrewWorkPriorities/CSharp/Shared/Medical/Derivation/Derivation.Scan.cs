using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Reading an item for 自動判讀: its own definition turned into the plain description <see cref="Derive"/> judges.
    /// Read as vanilla's Item.ApplyTreatment applies it (decompiled 1.15): every component's OnSuccess or OnFailure (by
    /// the skill roll), OnUse and OnTreatment effects, on the patient as UseTarget and the limb used on; an effect aimed at
    /// Character without UseTarget goes to the user (ItemComponent.ApplyStatusEffects), This, Contained and the like to
    /// the item. A component that has to hold something first (RequiredItem type="Contained") does nothing empty. The
    /// afflictions are looked up once here (defined at all, a buff or a resistance, whether they ever wear off), so the
    /// rule itself needs no game data.
    /// </summary>
    internal static partial class Derivation
    {
        private static readonly Identifier WeaponTag = "weapon".ToIdentifier(), ExplosiveTag = "explosive".ToIdentifier(), PoisonTag = "poison".ToIdentifier();

        /// <summary>Conditional attributes that say what to test, not a property and a value.</summary>
        private static readonly string[] ConditionalSettings = { "targettype", "targetitemcomponent", "targetcontaineditem", "targetself", "targetgrandparent", "comparison" };

        /// <summary>Every identifier and type of an affliction a human can have (not a buff), built with the cache.</summary>
        private static HashSet<Identifier> humanKeys;

        /// <summary>The item as <see cref="Derive"/> reads it. Nothing is read from an item that can't be judged anyway.</summary>
        private static Input Describe(ItemPrefab prefab, ICollection<Identifier> coded)
        {
            var input = new Input
            {
                HealthInterface = prefab.UseInHealthInterface,
                CodeDriven = coded.Contains(prefab.Identifier),
                Weapon = prefab.Tags.Contains(WeaponTag) || Weapons.Get(prefab)?.IsWeapon == true,
                Explosive = prefab.Tags.Contains(ExplosiveTag),
                Poison = prefab.Tags.Contains(PoisonTag),
                Medicine = IsMedicine(prefab),
            };
            var root = prefab.ConfigElement?.Element;
            if (root == null || !input.HealthInterface || input.CodeDriven) { return input; }
            input.Explosive |= root.Descendants().Any(e => Is(e, "Explosion"));
            // What the item reduces anywhere: a condition on one of these is about the affliction it is given for.
            var reduced = root.Elements().SelectMany(c => c.Elements().Where(e => Is(e, "StatusEffect")))
                .SelectMany(e => e.Elements().Where(r => Is(r, "ReduceAffliction")))
                .Select(r => (Attr(r, "identifier") ?? Attr(r, "type") ?? "").ToIdentifier()).Where(k => !k.IsEmpty).ToHashSet();
            foreach (var component in root.Elements())
            {
                bool reaches = false;
                foreach (var element in component.Elements().Where(e => Is(e, "StatusEffect")))
                {
                    if (Read(element, reduced) is not Effect effect) { continue; }
                    input.Effects.Add(effect);
                    reaches |= effect.Patient || effect.User;
                }
                if (!reaches) { continue; }
                input.NeedsContained |= component.Elements().Any(e => (Is(e, "RequiredItem") || Is(e, "RequiredItems")) &&
                    string.Equals(Attr(e, "type"), "Contained", StringComparison.OrdinalIgnoreCase));
                int skills = 0;
                foreach (var skill in component.Elements().Where(e => Is(e, "RequiredSkill") || Is(e, "RequiredSkills")))
                {
                    float level = Number(skill, "level", 0f);
                    if (level > 0f) { skills++; }
                    if (level > input.SkillLevel) { (input.Skill, input.SkillLevel) = ((Attr(skill, "identifier") ?? "").ToIdentifier(), level); }
                }
                input.Skills = Math.Max(input.Skills, skills);
            }
            return input;
        }

        /// <summary>One StatusEffect element, or null when the health interface never applies it.</summary>
        private static Effect Read(XElement element, ICollection<Identifier> reduced)
        {
            When? when = (Attr(element, "type") ?? "").ToLowerInvariant() switch
            {
                "onuse" or "ontreatment" => When.Use,
                "onsuccess" => When.Success,
                "onfailure" => When.Failure,
                _ => null,
            };
            if (when == null) { return null; }
            var targets = new HashSet<string>((Attr(element, "target") ?? Attr(element, "targettype") ?? "")
                .Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim().ToLowerInvariant()));
            bool useTarget = targets.Contains("usetarget"), limb = targets.Contains("limb"), nearby = targets.Contains("nearbycharacters");
            // 2.21.1: vanilla turns only Character onto the user; AllLimbs stays on the patient's limbs (it was read as the user's).
            bool character = targets.Contains("character"), allLimbs = targets.Contains("alllimbs");
            var effect = new Effect
            {
                When = when.Value,
                Patient = useTarget || limb || nearby || allLimbs,
                LimbOnly = limb && !useTarget && !nearby,
                User = character && !useTarget,
                Duration = Number(element, "duration", 0f),
            };
            foreach (var child in element.Elements())
            {
                if (Is(child, "ReduceAffliction"))
                {
                    var key = (Attr(child, "identifier") ?? Attr(child, "type") ?? "").ToIdentifier();
                    if (key.IsEmpty) { continue; }
                    effect.Reduces.Add(new Reduced { Key = key, Amount = Amount(child, "amount", "strength", "reduceamount"), Known = humanKeys.Contains(key) });
                }
                else if (Is(child, "Affliction") && (Attr(child, "identifier") ?? "").ToIdentifier() is Identifier id && !id.IsEmpty)
                {
                    effect.Adds.Add(DescribeAdded(id, Amount(child, "amount", "strength"), Number(child, "probability", 1f)));
                }
            }
            var parts = new List<Holds>();
            foreach (var child in element.Elements())
            {
                if (Is(child, "RequiredItem") || Is(child, "RequiredItems")) { parts.Add(Holds.Unknown); }
                if (!Is(child, "Conditional")) { continue; }
                foreach (var a in child.Attributes())
                {
                    if (ConditionalSettings.Contains(a.Name.LocalName.ToLowerInvariant())) { continue; }
                    parts.Add(Conditional(a.Name.LocalName, a.Value, reduced));
                }
            }
            effect.Holds = Combine(parts, string.Equals(Attr(element, "comparison"), "or", StringComparison.OrdinalIgnoreCase));
            return effect;
        }

        /// <summary>An added affliction: defined at all, what it is, and whether it ever goes down by itself.</summary>
        private static Added DescribeAdded(Identifier id, float amount, float probability)
        {
            var added = new Added { Id = id, Amount = amount, Probability = probability };
            if (!AfflictionPrefab.Prefabs.TryGet(id, out var prefab))
            {
                added.Known = false;
                return added;
            }
            added.Kind = !prefab.IsBuff ? Kind.Harm : Protects(prefab) ? Kind.Protection : Kind.Buff;
            // Neurotrauma works its own afflictions out in code: whether they go down isn't in their definition.
            bool driven = NtBridge.Affliction(id.Value) != null; // null without its assembly (2.22.10, §3.10)
            added.Lasting = !driven && !Decays(prefab);
            return added;
        }

        /// <summary>
        /// <see cref="SelfHealsBelow"/> for this affliction, from its definition's &lt;Effect&gt; rows (vanilla loads the
        /// effects only in a round). Neurotrauma's own afflictions are worked out in its code: 0 (not known to heal).
        /// </summary>
        internal static float HealsBelow(AfflictionPrefab prefab)
        {
            if (prefab?.configElement?.Element is not XElement element || NtBridge.Affliction(prefab.Identifier.Value) != null) { return 0f; }
            var ranges = element.Elements().Where(e => Is(e, "Effect"))
                .Select(e => (Number(e, "minstrength", 0f), Number(e, "maxstrength", 0f), Number(e, "strengthchange", 0f))).ToList();
            return SelfHealsBelow(ranges);
        }

        /// <summary>Some stage of it lowers its strength over time (read from its definition: vanilla only loads the effects in a round).</summary>
        private static bool Decays(AfflictionPrefab prefab) =>
            prefab.configElement?.Element?.Descendants().Any(e => Is(e, "Effect") && Number(e, "strengthchange", 0f) < 0f) == true;

        /// <summary>Some stage of it gives a resistance (resistancefor: a protection, not a performance buff).</summary>
        private static bool Protects(AfflictionPrefab prefab) =>
            prefab.configElement?.Element?.Descendants().Any(e => Is(e, "Effect") && !string.IsNullOrWhiteSpace(Attr(e, "resistancefor"))) == true;

        /// <summary>Tagged medical, chem or syringe, or in the Medical category: what a medic would hand out.</summary>
        private static bool IsMedicine(ItemPrefab prefab) =>
            prefab.Tags.Contains(MedicalTag) || prefab.Tags.Contains(ChemTag) || prefab.Tags.Contains(SyringeTag) || prefab.Category.HasFlag(MapEntityCategory.Medical);

        /// <summary>The identifiers and types of every affliction a human can have.</summary>
        private static HashSet<Identifier> HumanKeys()
        {
            var keys = new HashSet<Identifier>();
            foreach (var p in AfflictionPrefab.Prefabs)
            {
                if (p.IsBuff) { continue; }
                keys.Add(p.Identifier);
                keys.Add(p.AfflictionType);
            }
            return keys;
        }

        private static bool Is(XElement e, string name) => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

        private static string Attr(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        private static float Number(XElement e, string name, float fallback) =>
            float.TryParse(Attr(e, name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;

        /// <summary>The first of these attributes that is there (vanilla's default 1).</summary>
        private static float Amount(XElement e, params string[] names)
        {
            foreach (var name in names)
            {
                if (Attr(e, name) != null) { return Number(e, name, 1f); }
            }
            return 1f;
        }
    }
}
