// 2.25.0 (W1): which weapons are worn in peace and which stay in the armory. Pure: plain values only.
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What part a weapon plays in the crew's armament.</summary>
    internal enum WeaponTier
    {
        /// <summary>No weapon.</summary>
        None,
        /// <summary>A pistol-type gun: worn in peace.</summary>
        Sidearm,
        /// <summary>A rifle, a shotgun, a submachine gun: kept in the armory, drawn for a fight.</summary>
        Heavy,
        /// <summary>A launcher, a flamer, an explosive, a stunner, a tool that shoots: never taken without being told.</summary>
        Special,
        /// <summary>A blade or a club.</summary>
        Melee,
    }

    /// <summary>What a weapon's definition says about it (<c>WeaponReader</c> reads it).</summary>
    internal sealed class WeaponTraits
    {
        /// <summary>Has a ranged or melee weapon component.</summary>
        public bool Known;
        public bool Ranged, Melee, Tool, Throwable;
        /// <summary>The fewest hands it is held with (0: in none).</summary>
        public int Hands;
        /// <summary>Goes into a backpack slot.</summary>
        public bool Stows;
        public string[] Tags = Array.Empty<string>();
        /// <summary>Seconds between shots or swings.</summary>
        public float Reload = 1f;
        /// <summary>The usual round's (or the swing's) damage, stun as damage, damaging blast (px) and damage to walls.</summary>
        public float Hit, Stun, Blast, Wall;
        /// <summary>The usual round sets things on fire.</summary>
        public bool Burns;
        /// <summary>Kinds of rounds found for it (0: nothing known about what it fires).</summary>
        public int Rounds;
        /// <summary>Damage a second.</summary>
        public float Dps => (Hit + Stun) / Math.Max(0.02f, Reload);
    }

    /// <summary>
    /// The tier of a weapon from its traits, and why. Blast, fire, stun and a shot that hardly wounds put a gun apart; then the
    /// hands and the backpack decide between a sidearm and a heavy weapon (how the game holds it, which a definition can't
    /// fake); tags only settle what these leave open: the pistols some mods aim with both hands, the short shotguns and
    /// submachine guns held with one.
    /// </summary>
    internal static class WeaponTierRules
    {
        /// <summary>A blast this wide (px) or damage to walls this high makes a launcher of any gun (these limits: APPROX A-25.2).</summary>
        internal const float BigBlast = 200f, BigWall = 100f;
        /// <summary>A shot that does less than this, and less than <see cref="WeakDps"/> a second, isn't meant to wound.</summary>
        internal const float WeakHit = 10f, WeakDps = 20f;
        /// <summary>One-handed without a pistol tag: a shot this strong is a shotgun's or a rifle's, a combat value this high a submachine gun's.</summary>
        internal const float StrongHit = 80f, StrongCombat = 75f;

        /// <summary>A pistol with a shot this strong isn't worn in peace.</summary>
        internal const float HugeHit = 120f;

        private static readonly string[] PistolTags = { "pistolitem", "pistol", "handgun", "sidearm" };
        private static readonly string[] BulkyTags = { "mediumitem", "largeitem", "bulkyweapon" };
        private static readonly string[] LauncherTags = { "explosive", "demolitionsexpert", "launcher", "grenadelauncher", "rocketlauncher", "flamethrower", "flamer" };

        /// <summary>A weapon's tier, why (words for the table), and how doubtful that is (0: clear, 1: a guess).</summary>
        internal readonly struct Verdict
        {
            public readonly WeaponTier Tier;
            public readonly string Why;
            public readonly float Doubt;
            public Verdict(WeaponTier tier, string why, float doubt = 0f)
            {
                Tier = tier;
                Why = why;
                Doubt = doubt;
            }
        }

        /// <summary>The tier of a weapon with these traits; <paramref name="combat"/>: vanilla's combat value.</summary>
        public static Verdict Of(WeaponTraits t, float combat)
        {
            if (t == null || !t.Known) { return new Verdict(WeaponTier.None, "不是武器"); }
            if (!t.Ranged) { return new Verdict(WeaponTier.Melee, "近戰"); }
            if (t.Throwable) { return new Verdict(WeaponTier.Special, "投擲物"); }
            if (t.Tool) { return new Verdict(WeaponTier.Special, "工具"); }
            // Vanilla's AI never fights with it (an instrument, a syringe gun, a creature's part).
            if (combat <= 0f) { return new Verdict(WeaponTier.Special, "原版不拿它打（戰鬥值 0）"); }
            bool pistol = Has(t, PistolTags), bulky = Has(t, BulkyTags);
            if (t.Burns) { return new Verdict(WeaponTier.Special, "會點火", 0.3f); }
            if (t.Blast >= BigBlast) { return new Verdict(WeaponTier.Special, $"爆炸範圍 {t.Blast:0}", Near(t.Blast, BigBlast)); }
            if (t.Wall >= BigWall) { return new Verdict(WeaponTier.Special, $"打穿牆（{t.Wall:0}）", Near(t.Wall, BigWall)); }
            if (Has(t, new[] { "stunner" })) { return new Verdict(WeaponTier.Special, "電擊用", combat >= StrongCombat ? 0.5f : 0f); }
            if (Has(t, LauncherTags)) { return new Verdict(WeaponTier.Special, "標籤：爆裂物或發射器", t.Rounds > 0 && t.Blast <= 0f ? 0.7f : 0.2f); }
            if (t.Rounds > 0 && t.Hit < WeakHit && t.Dps < WeakDps) { return new Verdict(WeaponTier.Special, $"幾乎沒有傷害（一發 {t.Hit:0.#}）", t.Hit > 0f ? 0.4f : 0.2f); }
            // What it fires isn't in the definition (a script's): the hands decide, and the table says so.
            float unknown = t.Rounds == 0 ? 0.6f : 0f;
            float blast = t.Blast > 0f ? 0.3f + 0.5f * t.Blast / BigBlast : 0f;
            float doubt = unknown > blast ? unknown : blast;
            if (t.Hands == 0) { return new Verdict(WeaponTier.Heavy, "不是拿在手上", Max(doubt, 0.5f)); }
            if (!t.Stows) { return new Verdict(WeaponTier.Heavy, "放不進背包", Max(doubt, t.Hands == 1 || pistol ? 0.5f : 0f)); }
            if (pistol && !bulky)
            {
                // Mods aim their big pistols with both hands; one that hits like a rifle isn't worn all the same.
                if (t.Hit >= HugeHit) { return new Verdict(WeaponTier.Heavy, $"手槍，但一發 {t.Hit:0} 是步槍以上", Max(doubt, 0.7f)); }
                return new Verdict(WeaponTier.Sidearm, t.Hands == 1 ? "單手、手槍" : "手槍（雙手瞄準）", Max(doubt, combat >= 90f || t.Dps >= 300f ? 0.6f : t.Hands == 1 ? 0f : 0.4f));
            }
            if (t.Hands != 1) { return new Verdict(WeaponTier.Heavy, "雙手拿", doubt); }
            if (bulky) { return new Verdict(WeaponTier.Heavy, "單手但大型", Max(doubt, 0.6f)); }
            if (combat >= StrongCombat) { return new Verdict(WeaponTier.Heavy, $"單手，但戰鬥值 {combat:0} 是衝鋒槍等級", Max(doubt, 0.9f)); }
            if (t.Hit >= StrongHit) { return new Verdict(WeaponTier.Heavy, $"單手，但一發 {t.Hit:0} 是霰彈槍等級", Max(doubt, 0.8f)); }
            return new Verdict(WeaponTier.Sidearm, "單手、小型", Max(doubt, 0.7f));
        }

        private static bool Has(WeaponTraits t, string[] tags) => t.Tags.Any(x => Array.IndexOf(tags, x) >= 0);

        /// <summary>How close a value above a limit is to it (0.8 at the limit, 0 at twice it).</summary>
        private static float Near(float value, float limit) => Math.Max(0f, 0.8f * (2f - value / limit));

        private static float Max(float a, float b) => a > b ? a : b;
    }
}
