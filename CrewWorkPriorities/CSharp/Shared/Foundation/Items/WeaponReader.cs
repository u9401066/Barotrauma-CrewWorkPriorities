// 2.25.0 (W1): a weapon's traits from its definition's XML. System.Xml.Linq only, no game type: tools/weapons compiles this
// file and Domain/Gear/WeaponTierRules.cs as they are, so the offline table is made by the code the game runs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Reads <see cref="WeaponTraits"/> from an item's definition (variants already merged with their base) and the
    /// definitions of the rounds it takes: hands, slots, rate, damage, blast, what it does to walls. The XML helpers here
    /// are the ones <see cref="Weapons"/> reads ammunition with.
    /// </summary>
    internal static class WeaponReader
    {
        /// <summary>A second of stun counts as this much damage (the item catalog's own worth).</summary>
        private const float StunWorth = 20f;
        /// <summary>Vanilla's reload when a definition gives none: a ranged weapon's, a melee weapon's.</summary>
        private const float RangedReload = 1f, MeleeReload = 0.5f;
        /// <summary>Rounds looked at per weapon (a tag can cover a whole workshop of them).</summary>
        private const int MaxRounds = 48;
        /// <summary>A round that wounds this much without a blast is a plain bullet.</summary>
        private const float PlainHit = 4f;

        /// <summary>
        /// The traits of the item <paramref name="root"/> defines. <paramref name="find"/>: the definitions with this identifier
        /// or tag; <paramref name="wound"/>: this affliction is a wound or burn (counts in full; anything else a quarter).
        /// </summary>
        public static WeaponTraits Read(XElement root, Func<string, IEnumerable<XElement>> find, Func<string, bool> wound)
        {
            var t = new WeaponTraits { Tags = List(Attr(root, "tags")).Select(s => s.ToLowerInvariant()).ToArray() };
            var ranged = Children(root, "RangedWeapon").FirstOrDefault();
            var melee = Children(root, "MeleeWeapon").FirstOrDefault();
            var weapon = ranged ?? melee;
            t.Ranged = ranged != null;
            t.Melee = melee != null;
            t.Tool = Children(root, "RepairTool").Any();
            t.Throwable = Children(root, "Throwable").Any();
            t.Known = weapon != null;
            Hands(root, melee, t);
            if (weapon == null) { return t; }
            t.Reload = Math.Max(0.02f, Float(weapon, "reload", t.Ranged ? RangedReload : MeleeReload));
            if (!t.Ranged)
            {
                foreach (var attack in Children(melee, "Attack")) { Harm(attack, wound, ref t.Hit, ref t.Stun); }
                foreach (var effect in Children(melee, "StatusEffect").Where(OnHit)) { Harm(effect, wound, ref t.Hit, ref t.Stun); }
                return t;
            }
            float modifier = Float(weapon, "weapondamagemodifier", 1f) * Math.Max(1f, Float(weapon, "projectilecount", 1f));
            var rounds = Rounds(root, weapon, find).Select(r => Round(r, wound)).ToList();
            t.Rounds = rounds.Count;
            // A rifle that can also fire a grenade is a rifle: with a plain round that wounds, only those count.
            var plain = rounds.Where(r => r.Blast <= 0f && !r.Fire && !r.Grenade && r.Hit >= PlainHit).ToList();
            var usual = plain.Count > 0 ? plain : rounds;
            if (usual.Count == 0) { return t; }
            t.Hit = Median(usual.Select(r => r.Hit)) * modifier;
            t.Stun = Median(usual.Select(r => r.Stun)) * modifier;
            t.Blast = Median(usual.Select(r => r.Blast));
            t.Wall = Median(usual.Select(r => r.Wall)) * modifier;
            t.Burns = usual.Count(r => r.Fire) * 2 > usual.Count;
            return t;
        }

        /// <summary>Whether the weapon's reload runs its own condition down to 0 and back up when a magazine goes in.</summary>
        public static bool DipsOnReload(XElement root) =>
            Children(root, "ItemContainer").SelectMany(c => Children(c, "Containable")).Any(slot =>
            {
                var own = Children(slot, "StatusEffect").Where(e => Is(Attr(e, "type"), "OnInserted") && Is(Attr(e, "target"), "This")).ToList();
                return own.Any(e => Float(e, "condition", 0f) < 0f) && own.Any(e => Float(e, "condition", 0f) > 0f && Float(e, "delay", 0f) > 0f);
            });

        /// <summary>The fewest hands it is held with, whether it goes into a backpack slot, and whether it is worn.</summary>
        private static void Hands(XElement root, XElement melee, WeaponTraits t)
        {
            var held = melee ?? Children(root, "Holdable").FirstOrDefault() ?? Children(root, "Pickable").FirstOrDefault() ?? Children(root, "Wearable").FirstOrDefault();
            foreach (string way in List(Attr(held, "slots") ?? "Any"))
            {
                var parts = way.Split('+').Select(p => p.Trim()).ToList();
                if (parts.Any(p => Is(p, "Any"))) { t.Stows = true; continue; }
                int hands = parts.Any(p => Is(p, "BothHands")) ? 2 : parts.Count(p => Is(p, "RightHand") || Is(p, "LeftHand"));
                if (hands > 0) { t.Hands = t.Hands == 0 ? hands : Math.Min(t.Hands, hands); }
            }
        }

        /// <summary>What one round does.</summary>
        private struct RoundTraits
        {
            public float Hit, Stun, Blast, Wall;
            public bool Fire;
            /// <summary>Tagged a grenade (one of gas or smoke has no blast).</summary>
            public bool Grenade;
        }

        /// <summary>
        /// The definitions of the rounds the weapon fires: what its ammunition is, and what a magazine of it holds when the
        /// magazine is no projectile itself.
        /// </summary>
        private static IEnumerable<XElement> Rounds(XElement root, XElement weapon, Func<string, IEnumerable<XElement>> find)
        {
            var required = Contained(weapon).ToList();
            var ids = (required.Count > 0 ? required : Children(root, "ItemContainer").SelectMany(c => Children(c, "Containable")))
                .SelectMany(e => RelatedIds(e)).Distinct().ToList();
            var seen = new HashSet<XElement>();
            foreach (var ammo in ids.SelectMany(find))
            {
                if (seen.Count >= MaxRounds) { yield break; }
                if (Children(ammo, "Projectile").Any())
                {
                    if (seen.Add(ammo)) { yield return ammo; }
                    continue;
                }
                foreach (var id in Children(ammo, "ItemContainer").SelectMany(c => Children(c, "Containable")).SelectMany(e => RelatedIds(e)).Distinct())
                {
                    foreach (var round in find(id))
                    {
                        if (Children(round, "Projectile").Any() && seen.Add(round)) { yield return round; }
                    }
                }
            }
        }

        /// <summary>What a weapon is fed with (<see cref="FeedOf"/>).</summary>
        internal sealed class Feed
        {
            /// <summary>The identifiers and tags of its rounds that fit it (empty: it asks for none).</summary>
            public string[] Ids = Array.Empty<string>();
            /// <summary>What it leaves out although a tag fits.</summary>
            public string[] Excluded = Array.Empty<string>();
            /// <summary>The definitions of the rounds a bot may carry for it.</summary>
            public readonly HashSet<XElement> Rounds = new HashSet<XElement>();
        }

        /// <summary>
        /// 2.26.2: what a bot may carry for a weapon, by its own requirement (one inside a status effect is for that effect), each
        /// thing judged by itself: it has a tag the weapon asks for, isn't excluded, and one of its slots takes it (the slots for a
        /// second magazine count: a rifle's bullets go there, its first slot is for grenades). Of these only what shoots, where anything
        /// does (not the battery of a coil gun); no grenades for a gun that fires bullets too; and no loose cartridge that goes
        /// into one of its magazines: 114 guns of 77 mods list both, and a bot that found 30 cartridges inside another gun's magazines
        /// thought itself supplied and carried a single one. When nothing would be left, the step isn't taken.
        /// </summary>
        public static Feed FeedOf(XElement root, Func<string, IEnumerable<XElement>> find)
        {
            var feed = new Feed();
            var required = Children(root, "RangedWeapon").Concat(Children(root, "MeleeWeapon")).SelectMany(Contained).ToList();
            var ids = required.SelectMany(RelatedIds).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (ids.Count == 0) { return feed; }
            feed.Excluded = required.SelectMany(ExcludedIds).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var containers = Children(root, "ItemContainer").ToList();
            var slots = new HashSet<string>(containers.Concat(containers.SelectMany(c => Children(c, "SubContainer")))
                .SelectMany(c => Children(c, "Containable")).SelectMany(RelatedIds), StringComparer.OrdinalIgnoreCase);
            var excluded = new HashSet<string>(feed.Excluded, StringComparer.OrdinalIgnoreCase);
            var rounds = new HashSet<XElement>(ids.SelectMany(find).Where(r => !Named(r, excluded)));
            Narrow(rounds, r => Named(r, slots));
            Narrow(rounds, r => Children(r, "Projectile").Any() || IsMagazine(r));
            Narrow(rounds, r => !Named(r, "grenade"));
            Narrow(rounds, r => !Named(r, "mobilebattery"));
            var loaded = new HashSet<string>(rounds.Where(IsMagazine).SelectMany(Holds), StringComparer.OrdinalIgnoreCase);
            Narrow(rounds, r => IsMagazine(r) || !Named(r, loaded));
            // Nor the odd cartridge no magazine takes: one shot, counted as a whole load (a depleted uranium round for a rifle).
            int magazines = rounds.Count(IsMagazine);
            if (magazines * 2 >= rounds.Count) { Narrow(rounds, IsMagazine); }
            feed.Rounds.UnionWith(rounds);
            feed.Ids = ids.Where(id => rounds.Any(r => Named(r, id))).ToArray();
            if (feed.Ids.Length == 0) { feed.Ids = ids.ToArray(); }
            return feed;
        }

        /// <summary>Keeps what <paramref name="keep"/> says, unless that is nothing.</summary>
        private static void Narrow(HashSet<XElement> rounds, Func<XElement, bool> keep)
        {
            if (rounds.Any(keep)) { rounds.RemoveWhere(r => !keep(r)); }
        }

        /// <summary>A magazine: it holds rounds and is none itself (a railgun shell with a payload is one).</summary>
        private static bool IsMagazine(XElement item) => !Children(item, "Projectile").Any() && Holds(item).Any();

        /// <summary>Only infer a magazine's contents when its own container declares a slot for a projectile.</summary>
        internal static bool HoldsProjectiles(XElement item, Func<string, IEnumerable<XElement>> find) =>
            IsMagazine(item) && Holds(item).SelectMany(find).Any(p => Children(p, "Projectile").Any());

        /// <summary>What goes into the item.</summary>
        private static IEnumerable<string> Holds(XElement item) => Children(item, "ItemContainer").SelectMany(c => Children(c, "Containable")).SelectMany(RelatedIds);

        /// <summary>The item has one of these identifiers or tags.</summary>
        private static bool Named(XElement item, ICollection<string> names) =>
            names.Count > 0 && (names.Contains(Attr(item, "identifier") ?? "") || List(Attr(item, "tags")).Any(names.Contains));

        /// <summary>The item has this identifier or tag.</summary>
        private static bool Named(XElement item, string name) => Is(Attr(item, "identifier"), name) || List(Attr(item, "tags")).Any(tag => Is(tag, name));

        /// <summary>2.26.0: what a round does where it hits, its blast included, and how far that blast reaches (px), counted as for <see cref="Read"/>.</summary>
        public static (float Hit, float Blast) Shot(XElement round, Func<string, bool> wound)
        {
            var r = Round(round, wound);
            return (r.Hit, r.Blast);
        }

        /// <summary>One round's harm: its hit (every pellet), its damaging blast, what it does to walls, fire.</summary>
        private static RoundTraits Round(XElement item, Func<string, bool> wound)
        {
            var r = new RoundTraits();
            foreach (var projectile in Children(item, "Projectile"))
            {
                float pellets = Math.Max(1f, Float(projectile, "hitscancount", 1f));
                float hit = 0f, stun = 0f;
                foreach (var attack in Children(projectile, "Attack"))
                {
                    Harm(attack, wound, ref hit, ref stun);
                    r.Wall = Math.Max(r.Wall, Float(attack, "structuredamage", 0f) * pellets);
                }
                foreach (var effect in Children(projectile, "StatusEffect").Where(OnHit)) { Harm(effect, wound, ref hit, ref stun); }
                r.Hit += hit * pellets;
                r.Stun += stun * pellets;
            }
            foreach (var blast in item.Descendants().Where(e => Is(e, "Explosion")))
            {
                float hit = 0f, stun = 0f;
                Harm(blast, wound, ref hit, ref stun);
                if (hit <= 0f && stun <= 0f) { continue; }
                r.Blast = Math.Max(r.Blast, Float(blast, "range", 0f));
                r.Wall = Math.Max(r.Wall, Float(blast, "structuredamage", 0f));
                r.Hit += hit;
                r.Stun += stun;
            }
            r.Grenade = List(Attr(item, "tags")).Any(tag => Is(tag, "grenade"));
            r.Fire = item.Descendants().Any(e => Is(e, "Fire"));
            return r;
        }

        /// <summary>An effect of a hit (not of being carried or aimed).</summary>
        private static bool OnHit(XElement effect) => (Attr(effect, "type") ?? "").ToLowerInvariant() is "onuse" or "onimpact" or "onsuccess" or "onfailure";

        /// <summary>The afflictions under <paramref name="e"/>: wounds and burns in full, bleeding half, stun apart, the rest a quarter.</summary>
        private static void Harm(XElement e, Func<string, bool> wound, ref float hit, ref float stun)
        {
            foreach (var a in Children(e, "Affliction"))
            {
                string id = (Attr(a, "identifier") ?? "").ToLowerInvariant();
                float strength = Float(a, "strength", Float(a, "amount", 0f));
                if (strength <= 0f) { continue; }
                if (id == "stun") { stun += strength * StunWorth; }
                else if (id == "bleeding") { hit += strength * 0.5f; }
                else { hit += wound(id) ? strength : strength * 0.25f; }
            }
        }

        /// <summary>The middle value (an even count: the lower middle one).</summary>
        private static float Median(IEnumerable<float> values)
        {
            var sorted = values.OrderBy(v => v).ToList();
            return sorted.Count == 0 ? 0f : sorted[(sorted.Count - 1) / 2];
        }

        // ---------- xml ----------

        /// <summary>A component's own "Contained" requirements (one inside a status effect is for that effect).</summary>
        internal static IEnumerable<XElement> Contained(XElement component) => component.Elements()
            .Where(e => (Is(e, "RequiredItems") || Is(e, "RequiredItem")) && Is(Attr(e, "type"), "Contained"));

        /// <summary>
        /// The items a RequiredItem/Containable lists, read the way vanilla's RelatedItem does: the first attribute present
        /// of items, item, identifiers, tags, identifier, tag (Enhanced Armaments and others use tags=).
        /// </summary>
        internal static IEnumerable<string> RelatedIds(XElement e) => List(FirstAttr(e, "items", "item", "identifiers", "tags", "identifier", "tag"));

        /// <summary>What such an element leaves out although a tag of it fits.</summary>
        internal static IEnumerable<string> ExcludedIds(XElement e) =>
            List(FirstAttr(e, "excludeditems", "excludeditem", "excludedidentifiers", "excludedtags", "excludedidentifier", "excludedtag"));

        private static string FirstAttr(XElement e, params string[] names)
        {
            foreach (var name in names)
            {
                if (Attr(e, name) is string value) { return value; }
            }
            return null;
        }

        private static IEnumerable<string> List(string text) =>
            (text ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0);

        internal static IEnumerable<XElement> Children(XElement e, string name) => e == null ? Enumerable.Empty<XElement>() : e.Elements().Where(c => Is(c, name));

        internal static bool Is(XElement e, string name) => Is(e.Name.LocalName, name);

        private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        internal static string Attr(XElement e, string name) => e?.Attributes().FirstOrDefault(a => Is(a.Name.LocalName, name))?.Value;

        internal static float Float(XElement e, string name, float fallback = 0f) =>
            float.TryParse(Attr(e, name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;
    }
}
