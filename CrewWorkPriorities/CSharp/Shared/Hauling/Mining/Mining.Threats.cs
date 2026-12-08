using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What keeps a miner aboard or sends it home: a hostile outside near where it works that no turret covers
    /// (<see cref="FieldsOfFire"/>) and that isn't too weak to matter for an armed miner. Aboard the distance is measured
    /// to where it will be out there (the way from the exit to the nearest spot, and every spot on its list), outside from
    /// the miner itself.
    /// </summary>
    internal static partial class Mining
    {
        /// <summary>
        /// The nearest hostile within &lt;Mining safedistance&gt; of where the miner works (<paramref name="distance"/> from a
        /// hostile's position to there) that keeps it from going (null: none). Covered ones (a manned turret, or one the
        /// battle stations would man now) don't, and cover is asked for every hostile that close.
        /// <paramref name="why"/>: for the log and the radio ("藻鬃爬行者 離出口和礦區 12 公尺"); <paramref name="detail"/>: why no
        /// turret covers it; <paramref name="covered"/>: who covers which.
        /// </summary>
        internal static Character Threat(Character bot, Func<Vector2, float> distance, string where, out string why, out string detail, out string covered)
        {
            why = detail = covered = null;
            float range = Settings.SafeDistance;
            if (range <= 0f || bot == null) { return null; }
            bool armed = bot.Inventory?.FindItem(Weapons.IsWeapon, recursive: true) != null;
            Character worst = null;
            float worstDistance = float.MaxValue;
            string worstNote = null;
            foreach (var c in Character.CharacterList)
            {
                if (!c.Enabled || c.IsIncapacitated || !HomeScope.HostileHere(c) || c.CurrentHull != null) { continue; }
                float d = distance(c.WorldPosition);
                if (d >= range) { continue; }
                if (IsWeak(c.MaxVitality, Settings.Weak, armed))
                {
                    covered = Join(covered, $"{c.DisplayName} 太弱（生命 {c.MaxVitality:0}，身上有武器）");
                    continue;
                }
                FieldsOfFire.RequestCover(c, bot, $"要在{where}附近工作");
                if (FieldsOfFire.Covers(c, out string byGun, includeMannable: true))
                {
                    covered = Join(covered, $"{c.DisplayName} 由 {byGun} 掩護");
                    continue;
                }
                if (d >= worstDistance) { continue; }
                worst = c;
                worstDistance = d;
                worstNote = byGun;
            }
            if (worst != null)
            {
                why = $"{worst.DisplayName} 離{where} {worstDistance / 100f:0} 公尺";
                detail = worstNote;
            }
            return worst;
        }

        private static string Join(string a, string b) => a == null ? b : $"{a}；{b}";

        /// <summary>Too weak to wait for: the miner carries a weapon and the hostile has at most &lt;Mining weak&gt; vitality (0: off).</summary>
        internal static bool IsWeak(float maxVitality, float weak, bool armed) => weak > 0f && armed && maxVitality <= weak;

        /// <summary>How far <paramref name="p"/> is from the line between <paramref name="a"/> and <paramref name="b"/>.</summary>
        internal static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float length = ab.LengthSquared();
            if (length < 0.0001f) { return Vector2.Distance(p, a); }
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / length, 0f, 1f);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
