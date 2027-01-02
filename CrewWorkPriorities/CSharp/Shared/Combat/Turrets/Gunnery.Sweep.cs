using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A gunner with nothing to aim at looks around.</summary>
    internal static partial class Gunnery
    {
        /// <summary>
        /// 2.22.2 M3 (SPEC-2.22.2 §4 M3): the one prefix of <see cref="Turret.CrewAIOperate"/>. Before, TurretAmmo (priority
        /// First) and Gunnery's sweep (Middle) each patched it. This HarmonyX runs every prefix even after one returned false
        /// and ANDs the results (HarmonyManipulator.WritePrefixes, 0Harmony 2.16.0, Ref R6), so both bodies run here every
        /// time in that order and the original runs only if TurretAmmo lets it.
        /// </summary>
        public static bool TurretPolicyPrefix(Turret __instance, Character character, AIObjectiveOperateItem objective, ref bool __result, out Vector2 __state)
        {
            // 2.22.2 review (spec-10, SPEC C1/M2): sampled timing of the per-frame turret patch.
            long sampled = Perf.SampleBegin(TurretSlot);
            if (PausesGun(objective))
            {
                __state = Vector2.Zero;
                __result = false;
                Perf.SampleEnd(TurretSlot, sampled);
                return false;
            }
            bool runOriginal = TurretAmmo.CrewAIOperatePrefix(__instance, character, objective, ref __result);
            // At our own berth the watch looks around and leaves alone what only swims by (the owner, 12-24); a wall that breaks raises
            // the station's alarm, and he shoots.
            if (HomeScope.Joined && !StationAlarm.On && OnlyWaits(character))
            {
                // Still the gunner (vanilla sets it first thing; skipped here).
                __instance.User = character;
                __instance.currentTarget = null;
                __result = runOriginal = false;
            }
            SweepPrefix(character, out __state);
            Perf.SampleEnd(TurretSlot, sampled);
            return runOriginal;
        }

        /// <summary>The turret patch's sampled time (cwp_perf, the round's perf line).</summary>
        private static readonly Perf.Slot TurretSlot = Perf.Sampled("砲塔操作（補丁，抽樣）");

        /// <summary>Second part of <see cref="TurretPolicyPrefix"/>: nudges the cursor so the postfix can tell whether vanilla aimed at anything.</summary>
        private static void SweepPrefix(Character character, out Vector2 __state)
        {
            __state = Vector2.Zero;
            if (!Settings.Sweep || !Config.Enabled || !Config.IsAuthority || character == null || !Config.IsManagedBot(character)) { return; }
            __state = character.CursorPosition + SweepMark;
            character.CursorPosition = __state;
        }

        /// <summary>
        /// Postfix of <see cref="Turret.CrewAIOperate"/>: with nothing to aim at (no target, no ice spire in the way), the
        /// bot sweeps the turret slowly back and forth across its arc like a lookout, instead of staring one way. 2.22.2
        /// (§20.4, &lt;IncidentFixes turretfirst&gt;): first, while an enemy vessel fires, the firing turret it can reach.
        /// </summary>
        public static void SweepPostfix(Turret __instance, Character character, AIObjectiveOperateItem objective, Vector2 __state)
        {
            try
            {
                if (PausesGun(objective) || TurretFirst.Aim(__instance, character)) { return; }
                if (character == null || __state == Vector2.Zero || character.CursorPosition != __state) { return; }
                // Only a bot actually at the periscope turns the turret.
                if (__instance.currentTarget == null && character.SelectedItem?.GetComponent<Controller>() != null && Sweep(__instance, character)) { return; }
                character.CursorPosition = __state - SweepMark;
            }
            catch (Exception e) { ModLog.Error("Gunnery.Sweep", e); }
        }

        private static bool Sweep(Turret turret, Character character)
        {
            float min = turret.minRotation, max = turret.maxRotation;
            float arc = max - min;
            if (arc < 0.2f) { return false; }
            // Turrets don't all sweep in step.
            double t = GameClock.Now + turret.Item.ID % 97;
            float angle;
            if (arc >= MathHelper.TwoPi - 0.05f)
            {
                angle = min + (float)(t * SweepSpeed % MathHelper.TwoPi);
            }
            else
            {
                float span = Math.Max(arc - 2f * SweepMargin, 0.01f);
                float phase = (float)(t * SweepSpeed % (2f * span));
                angle = min + SweepMargin + (phase < span ? phase : 2f * span - phase);
            }
            // Turret rotation r points along (cos r, -sin r) in world space (vanilla: rotation = -angle of the aim vector).
            Vector2 point = turret.Item.WorldPosition + new Vector2((float)Math.Cos(angle), -(float)Math.Sin(angle)) * 1500f;
            character.CursorPosition = character.Submarine != null ? point - character.Submarine.Position : point;
            return true;
        }
    }
}
