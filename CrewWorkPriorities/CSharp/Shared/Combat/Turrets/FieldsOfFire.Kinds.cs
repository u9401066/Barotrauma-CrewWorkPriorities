using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The kinds of turret weapon.</summary>
    internal enum GunKind { Other, Coilgun, DoubleCoilgun, Chaingun, PulseLaser, Flak, Railgun, DepthCharge, Fixed }

    /// <summary>
    /// What one kind of turret weapon covers: reach (a factor on vanilla's AI range), a minimum range, a direction limit
    /// (depth charges only go down), what it's a match for, and the projectile (kept for later rules; only shown now).
    /// </summary>
    internal sealed class GunProfile
    {
        public GunKind Kind;
        public string Name;
        public float Reach = 1f;
        /// <summary>Closer than this (pixels) it doesn't count: the explosion or a slow barrel.</summary>
        public float MinRange;
        /// <summary>Only below the gun, within <see cref="Cone"/> of straight down, whichever way it was placed.</summary>
        public bool DownOnly;
        /// <summary>Half-width (radians) of the line a fixed or downward gun hits along.</summary>
        public float Cone = MathHelper.ToRadians(10f);
        /// <summary>A match for small, quick hostiles (crawlers, swarms) / for large ones (combat strength from &lt;FieldsOfFire large&gt;).</summary>
        public bool Small = true, Large = true;
        public string Projectile = "彈頭";

        public GunProfile Copy() => (GunProfile)MemberwiseClone();

        public string Against => Small && Large ? "all" : Small ? "small" : Large ? "large" : "none";
    }

    /// <summary>The weapon kinds: the defaults, recognising a turret, and the &lt;Gun&gt; overrides in the settings.</summary>
    internal static partial class FieldsOfFire
    {
        /// <summary>The defaults per kind; &lt;Gun kind="…"&gt; without items changes them.</summary>
        internal static Dictionary<GunKind, GunProfile> DefaultKinds() => new Dictionary<GunKind, GunProfile>
        {
            [GunKind.Coilgun] = new GunProfile { Kind = GunKind.Coilgun, Name = "線圈砲", Projectile = "砲彈" },
            [GunKind.DoubleCoilgun] = new GunProfile { Kind = GunKind.DoubleCoilgun, Name = "雙管線圈砲", Projectile = "砲彈" },
            [GunKind.Chaingun] = new GunProfile { Kind = GunKind.Chaingun, Name = "機砲", Projectile = "連射彈" },
            [GunKind.PulseLaser] = new GunProfile { Kind = GunKind.PulseLaser, Name = "脈衝雷射", Projectile = "雷射" },
            // Shrapnel bursts in front of the barrel: right next to it, it isn't cover.
            [GunKind.Flak] = new GunProfile { Kind = GunKind.Flak, Name = "防空砲", MinRange = 300f, Projectile = "破片" },
            // Turns slowly and its shell explodes: not for a crawler at a diver's side.
            [GunKind.Railgun] = new GunProfile { Kind = GunKind.Railgun, Name = "軌道砲", MinRange = 500f, Small = false, Projectile = "砲彈（爆炸）" },
            // Sinks from the tube: below the sub only, and too slow for small, quick ones.
            [GunKind.DepthCharge] = new GunProfile { Kind = GunKind.DepthCharge, Name = "深水炸彈", DownOnly = true, Cone = MathHelper.ToRadians(30f), Small = false, Projectile = "深水炸彈" },
            [GunKind.Fixed] = new GunProfile { Kind = GunKind.Fixed, Name = "固定砲" },
            [GunKind.Other] = new GunProfile { Kind = GunKind.Other, Name = "其他砲塔" },
        };

        private static readonly (string Id, GunKind Kind)[] VanillaIds =
        {
            ("depthchargetube", GunKind.DepthCharge), ("railgun", GunKind.Railgun), ("doublecoilgun", GunKind.DoubleCoilgun),
            ("coilgun", GunKind.Coilgun), ("chaingun", GunKind.Chaingun), ("pulselaser", GunKind.PulseLaser), ("flakcannon", GunKind.Flak),
        };
        private static readonly Identifier DepthChargeTag = "depthchargelauncher".ToIdentifier();
        private static readonly Identifier SlowTag = "slowturret".ToIdentifier();

        /// <summary>
        /// The kind of a turret: vanilla's by identifier (or what it's a variant of) and tag; a modded one by its data: a
        /// fixed barrel pointing down is a depth charge launcher, another fixed one fires along its barrel, a slow turret is
        /// railgun-like, anything else gets the plain default. <paramref name="limits"/>: its rotation limits in degrees.
        /// </summary>
        internal static GunKind Classify(ItemPrefab prefab, Vector2 limits)
        {
            if (prefab != null)
            {
                foreach (var (id, kind) in VanillaIds)
                {
                    if (prefab.Identifier == id || prefab.VariantOf == id) { return kind; }
                }
                if (prefab.Tags.Contains(DepthChargeTag)) { return GunKind.DepthCharge; }
            }
            float min = MathHelper.ToRadians(limits.X), max = MathHelper.ToRadians(limits.Y);
            if (IsFixed(min, max)) { return Apart(min, Down) <= MathF.PI / 4f ? GunKind.DepthCharge : GunKind.Fixed; }
            if (prefab != null && prefab.Tags.Contains(SlowTag)) { return GunKind.Railgun; }
            return GunKind.Other;
        }

        internal static bool TryKind(string text, out GunKind kind)
        {
            kind = GunKind.Other;
            if (string.IsNullOrWhiteSpace(text)) { return false; }
            string t = text.Trim().ToLowerInvariant();
            if (!char.IsLetter(t[0])) { return false; }
            if (t == "flakcannon") { t = "flak"; }
            if (t == "depthchargetube" || t == "depthchargelauncher") { t = "depthcharge"; }
            return Enum.TryParse(t, ignoreCase: true, out kind) && Enum.IsDefined(typeof(GunKind), kind);
        }

        /// <summary>One &lt;Gun&gt;: for some items (or for a whole kind when items is empty), what to change.</summary>
        internal sealed class GunRule
        {
            public Identifier[] Items = Array.Empty<Identifier>();
            public GunKind? Kind;
            public float? Reach, MinRange, Cone;
            public bool? DownOnly;
            public string Against;

            public void Apply(GunProfile p)
            {
                if (Reach is float r) { p.Reach = r; }
                if (MinRange is float m) { p.MinRange = m; }
                if (Cone is float c) { p.Cone = c; }
                if (DownOnly is bool d) { p.DownOnly = d; }
                if (Against != null)
                {
                    p.Small = Against == "all" || Against == "small";
                    p.Large = Against == "all" || Against == "large";
                }
            }
        }

        private static readonly Dictionary<Item, GunProfile> profiles = new Dictionary<Item, GunProfile>();

        /// <summary>The profile of one turret on our sub (cached until the round ends or the settings change).</summary>
        internal static GunProfile ProfileOf(Item item, Turret turret)
        {
            if (profiles.TryGetValue(item, out var cached)) { return cached; }
            var rule = Settings.Rules.LastOrDefault(r => r.Items.Length > 0 && r.Items.Any(id => item.Prefab.Identifier == id || item.HasTag(id)));
            var kind = rule?.Kind ?? Classify(item.Prefab, turret.RotationLimits);
            var profile = (Settings.Kinds.TryGetValue(kind, out var k) ? k : Settings.Kinds[GunKind.Other]).Copy();
            rule?.Apply(profile);
            profiles[item] = profile;
            return profile;
        }
    }
}
