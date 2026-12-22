// 2.25.2 (package F, <CombatFixes fightback>): losing a fight under fire, a helm that only holds the position (our own hold: nobody
// steers) moves that hold away from the attacker. A player at the helm, a course a player set on the autopilot, a player out in the
// water and the ascend are never touched: they are told the way instead (Gunnery.WayOut).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Opening the range with a helm nobody steers.</summary>
    internal static partial class HelmWatch
    {
        /// <summary>How far away the hold is put at a time (px).</summary>
        private const float RangeStep = 6000f;
        /// <summary>The hold is moved on once the sub is this near to it (px).</summary>
        private const float RangeNear = 1500f;
        /// <summary>Turns tried from straight away (degrees) until the way is clear.</summary>
        private static readonly float[] RangeTurns = { 0f, 25f, -25f, 50f, -50f, 75f, -75f };

        /// <summary>Who holds the helm for us (null: nobody).</summary>
        internal static Character Helmsman => helmsman;

        /// <summary>Moves our hold away along <paramref name="away"/>; false: a player steers, no hold of ours, or no clear way.</summary>
        internal static bool OpenRange(Vector2 away, double now)
        {
            var sub = helm?.ControlledSub ?? Submarine.MainSub;
            if (!Settings.Enabled || helm == null || sub == null || Level.Loaded == null || ascending || PlayerOutside || PlayerAtHelm()) { return false; }
            if (!holdSet || !helm.AutoPilot || !helm.MaintainPos || helm.Item.Condition <= 0f || !helm.HasPower) { return false; }
            var at = sub.WorldPosition;
            var line = holdPos - at;
            if (line.Length() > RangeNear && Vector2.Dot(line, away) > 0f) { return true; }
            away.Normalize();
            foreach (float turn in RangeTurns)
            {
                var to = at + Turned(away, MathHelper.ToRadians(turn)) * RangeStep;
                if (!Level.Loaded.IsPositionWithinBounds(to) || Level.Loaded.IsPositionInsideWall(to) || !helm.CanSeePosition(to)) { continue; }
                if (sub.RealWorldDepth + (at.Y - to.Y) * Physics.DisplayToRealWorldRatio > sub.RealWorldCrushDepth * 0.95f) { continue; }
                holdPos = to;
                helm.PosToMaintain = holdPos;
                helm.unsentChanges = true;
                Log.Key(LogArea.Movement, $"[CWP 掌舵] 沒有人開船、這樣打船會先撐不住 → 自動駕駛的待命點往{Gunnery.Bearing(to - at)}方移 {RangeStep / 100f:0} 公尺，拉開距離", Color.Orange);
                Actuate.Wrote(helm.Item, "駕駛值班", "挨打時拉開距離", true, now);
                return true;
            }
            return false;
        }

        private static Vector2 Turned(Vector2 v, float angle)
        {
            float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
            return new Vector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
        }
    }
}
