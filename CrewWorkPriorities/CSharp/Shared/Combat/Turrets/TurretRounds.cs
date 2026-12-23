using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a turret's loaded round can reach, read from the content (cached per turret and round prefab): a hitscan beam
    /// its HitScanMaxRange, a kinetic round its muzzle speed (turret + round launchimpulse, m/s) times its life (the
    /// shortest timed removal on it) times the water drag, less when the turret or the round spreads; never past vanilla's
    /// 100 m consideration radius. 2.22.2 (SPEC M2, ADDENDUM §13 C3): moved unchanged out of TurretReach.Rules.cs when far
    /// fire was deleted; its readers are the firing lanes (the round's travel and spread) and the enemy-vessel signals.
    /// </summary>
    internal static class TurretRounds
    {
        /// <summary>Vanilla's consideration radius in CrewAIOperate (100 m): no reach beyond it.</summary>
        internal const float MaxReach = 10000f;
        /// <summary>A turret or round spreading more than this (degrees) loses <see cref="SpreadFactor"/> of its reach.</summary>
        private const float SpreadLimit = 3f;
        private const float SpreadFactor = 0.6f;
        /// <summary>
        /// A kinetic round with no timed removal counts as flying this long (s) for its reach: a railgun shell (80 m/s)
        /// still reaches the 100 m cap, a depth charge (8 m/s) stays inside its own 20 m.
        /// </summary>
        private const float UntimedFlight = 2.5f;
        /// <summary>…and this long for the friendly check of its full travel (it flies on until it hits something).</summary>
        private const float UntimedTravel = 6f;
        /// <summary>The longest travel checked for crew in the way (vanilla's hitscan maximum).</summary>
        private const float MaxTravel = 50000f;
        /// <summary>Barotrauma: 100 px per metre.</summary>
        private const float PxPerMetre = 100f;
        /// <summary>Share of a kinetic round's raw travel counted as its reach (the water drag; the deleted &lt;FarFire drag&gt;'s default).</summary>
        private const float Drag = 0.6f;

        /// <summary>One round's reach from one turret.</summary>
        internal sealed class RoundReach
        {
            /// <summary>The reach counted for far fire (px, ≤ <see cref="MaxReach"/>; 0: unknown).</summary>
            public float Reach;
            /// <summary>How far the round really goes (px): speed × life, a hitscan's range; the friendly check covers all of it.</summary>
            public float Travel;
            /// <summary>Muzzle speed (px/s; 0 for a hitscan).</summary>
            public float Speed;
            /// <summary>Seconds until the round removes itself (NaN: no timed removal).</summary>
            public float Life = float.NaN;
            public bool Hitscan;
            /// <summary>Half-width of the cone the round can stray into (radians): the turret's and the round's spread together.</summary>
            public float HalfAngle;
            /// <summary>Why the reach is what it is, for the console and the smoke check.</summary>
            public string How = "";
        }

        private static readonly Dictionary<(ItemPrefab Turret, ItemPrefab Round), RoundReach> reachCache = new Dictionary<(ItemPrefab Turret, ItemPrefab Round), RoundReach>();
        /// <summary>An ammo box that spawns its rounds when fired (coilgun, chaingun, flak, pulse laser): the round it spawns (null: none).</summary>
        private static readonly Dictionary<ItemPrefab, ItemPrefab> spawnedRound = new Dictionary<ItemPrefab, ItemPrefab>();

        /// <summary>
        /// The round the turret fires next: a projectile already loaded, the round an active ammo box spawns, a shell that
        /// is its own projectile, or the last one fired; null when nothing is loaded.
        /// </summary>
        internal static ItemPrefab RoundOf(Turret turret)
        {
            if (turret?.Item == null || turret.Item.Removed) { return null; }
            foreach (var p in turret.GetLoadedProjectiles())
            {
                if (p?.Item?.Prefab != null) { return p.Item.Prefab; }
            }
            var ammo = turret.GetActiveAmmo();
            if (ammo?.Prefab != null)
            {
                if (ProjectileElement(ammo.Prefab) != null) { return ammo.Prefab; }
                if (Spawned(ammo.Prefab) is ItemPrefab spawned) { return spawned; }
            }
            return turret.lastProjectile?.Item?.Prefab;
        }

        /// <summary>The reach of <paramref name="round"/> fired from <paramref name="turret"/> (cached per prefab pair).</summary>
        internal static RoundReach ReachOf(Turret turret, ItemPrefab round)
        {
            var key = (turret.Item.Prefab, round);
            if (reachCache.TryGetValue(key, out var cached)) { return cached; }
            var r = Derive(turret, round);
            reachCache[key] = r;
            return r;
        }

        private static RoundReach Derive(Turret turret, ItemPrefab round)
        {
            var r = new RoundReach();
            var proj = ProjectileElement(round);
            if (proj == null)
            {
                r.How = "不是砲彈";
                return r;
            }
            // A depth charge sinks, a boarding pod is for subs: the launcher keeps vanilla's range whatever it holds.
            if (FieldsOfFire.Classify(turret.Item.Prefab, turret.RotationLimits) == GunKind.DepthCharge)
            {
                r.How = "深水炸彈發射管不延伸";
                return r;
            }
            float roundSpread = Attr(proj, "spread", 0f);
            float spread = Math.Max(turret.Spread, roundSpread);
            r.HalfAngle = MathF.PI / 180f * Math.Min(Math.Abs(turret.Spread) + Math.Abs(roundSpread), 60f);
            bool wide = spread > SpreadLimit;
            if (Bool(proj, "hitscan"))
            {
                r.Hitscan = true;
                float range = Attr(proj, "hitscanmaxrange", 50000f);
                r.Travel = Math.Min(range, MaxTravel);
                bool fixedSpread = Bool(proj, "staticspread");
                r.Reach = Math.Min(range, MaxReach) * (wide && !fixedSpread ? SpreadFactor : 1f);
                r.How = $"光束 {Math.Min(range, MaxReach) / PxPerMetre:0} 公尺" + (wide && !fixedSpread ? $"、散布 {spread:0.#}°" : "");
                return r;
            }
            r.Speed = (turret.LaunchImpulse + Attr(proj, "launchimpulse", 0f)) * PxPerMetre;
            if (r.Speed <= 0f)
            {
                r.How = "沒有初速";
                return r;
            }
            r.Life = Life(round.ConfigElement?.Element, proj);
            bool timed = !float.IsNaN(r.Life);
            r.Travel = Math.Min(r.Speed * (timed ? r.Life : UntimedTravel), MaxTravel);
            float raw = r.Speed * (timed ? r.Life : UntimedFlight);
            r.Reach = Math.Min(raw * Drag * (wide ? SpreadFactor : 1f), MaxReach);
            r.How = $"初速 {r.Speed / PxPerMetre:0} 公尺/秒 × {(timed ? $"{r.Life:0.##} 秒" : $"約 {UntimedFlight:0.#} 秒（沒有定時消失）")} × 水阻 {Drag:0.##}" +
                (wide ? $" × 散布 {spread:0.#}°" : "");
            // A harpoon's rope snaps past its length.
            var rope = round.ConfigElement?.Element?.Elements().FirstOrDefault(e => Named(e, "Rope"));
            float ropeLength = rope == null ? 0f : Attr(rope, "maxlength", 0f);
            if (ropeLength > 0f && ropeLength < r.Reach)
            {
                r.Reach = ropeLength;
                r.How += $"，繩長 {ropeLength / PxPerMetre:0} 公尺";
            }
            return r;
        }

        /// <summary>
        /// Seconds until the round removes itself: the smallest positive delay of an OnNotContained/OnActive status effect
        /// that removes it (&lt;Remove/&gt;, &lt;RemoveItem/&gt;) or sets its condition to −100 or less, or the projectile's
        /// deactivationtime; NaN when there is none. Conditional ones count too (the shorter life is the safer guess).
        /// </summary>
        internal static float Life(XElement root, XElement proj)
        {
            float life = float.NaN;
            float deactivation = Attr(proj, "deactivationtime", 0f);
            if (deactivation > 0f) { life = deactivation; }
            if (root == null) { return life; }
            foreach (var e in root.Descendants())
            {
                if (!Named(e, "StatusEffect")) { continue; }
                string type = AttrText(e, "type");
                if (!string.Equals(type, "OnNotContained", StringComparison.OrdinalIgnoreCase) && !string.Equals(type, "OnActive", StringComparison.OrdinalIgnoreCase)) { continue; }
                float delay = Attr(e, "delay", 0f);
                if (delay <= 0f) { continue; }
                bool removes = e.Elements().Any(c => Named(c, "Remove") || Named(c, "RemoveItem")) || Attr(e, "condition", 0f) <= -100f;
                if (!removes) { continue; }
                life = float.IsNaN(life) ? delay : Math.Min(life, delay);
            }
            return life;
        }

        /// <summary>The &lt;Projectile&gt; element of an item prefab (null: not a projectile).</summary>
        internal static XElement ProjectileElement(ItemPrefab prefab) =>
            prefab?.ConfigElement?.Element?.Elements().FirstOrDefault(e => Named(e, "Projectile"));

        /// <summary>Round start (the firing lanes' module): forgets the reaches and what an ammo prefab spawns.</summary>
        internal static void Reset()
        {
            reachCache.Clear();
            // 2.21.1 (E-06; contentcache retired in 2.22.9, always on): what an ammo prefab spawns is read again each round.
            spawnedRound.Clear();
        }

        /// <summary>What this ammunition fires: itself, or what its box spawns (null: not known). 2.26.0.</summary>
        internal static ItemPrefab ProjectileOf(ItemPrefab ammo) => ProjectileElement(ammo) != null ? ammo : Spawned(ammo);

        /// <summary>The projectile an ammo box spawns when used (its &lt;SpawnItem&gt;), cached per box prefab.</summary>
        private static ItemPrefab Spawned(ItemPrefab ammo)
        {
            if (spawnedRound.TryGetValue(ammo, out var found)) { return found; }
            found = null;
            var root = ammo.ConfigElement?.Element;
            if (root != null)
            {
                foreach (var e in root.Descendants().Where(e => Named(e, "SpawnItem")))
                {
                    string ids = AttrText(e, "identifiers") ?? AttrText(e, "identifier");
                    foreach (var id in Config.SplitIds(ids))
                    {
                        if (ItemPrefab.Prefabs.TryGet(id, out ItemPrefab p) && ProjectileElement(p) != null)
                        {
                            found = p;
                            break;
                        }
                    }
                    if (found != null) { break; }
                }
            }
            spawnedRound[ammo] = found;
            return found;
        }

        internal static bool Named(XElement e, string name) => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

        internal static string AttrText(XElement e, string name) =>
            e?.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        internal static float Attr(XElement e, string name, float fallback) =>
            float.TryParse(AttrText(e, name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;

        private static bool Bool(XElement e, string name) => string.Equals(AttrText(e, name)?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }
}
