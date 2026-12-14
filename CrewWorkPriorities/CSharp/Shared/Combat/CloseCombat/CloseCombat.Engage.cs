using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// How a held shooter moves (2.21.3), on vanilla's AIObjectiveCombat.Engage (V1, V12, V13). STANDOFF: the postfix keeps
    /// the follow's close-enough at &lt;CombatFixes standoffrange&gt; or more while a tangle holds the shot (vanilla would walk
    /// it in to its blocked distance, 3 m). BACK_OFF: the prefix skips Engage and steers away from the enemy along the
    /// floor, as vanilla's own back-off does, until the standoff range, a wall (50 px margin) or 6 s. FLANK: the prefix
    /// removes vanilla's follow once and keeps a go-to to the post in a side-table holder instead of Engage; when the flank
    /// ends the go-to is removed and vanilla adds its follow again.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>Prefix of AIObjectiveCombat.Engage: BACK_OFF and FLANK replace it; anything else runs vanilla's.</summary>
        public static bool EngagePrefix(AIObjectiveCombat __instance, float deltaTime)
        {
            if (stances.Count == 0) { return true; }
            try
            {
                var s = __instance.character;
                if (!stances.TryGetValue(s, out var rec) || rec.Enemy != __instance.Enemy || !Active) { return true; }
                rec.Combat = __instance;
                return rec.Stance switch
                {
                    Stance.Flank => FlankStep(__instance, rec),
                    Stance.BackOff => BackOffStep(__instance, rec, deltaTime),
                    _ => true,
                };
            }
            catch (Exception e)
            {
                ModLog.Error("CloseCombat.Engage", e);
                return true;
            }
        }

        /// <summary>Postfix of AIObjectiveCombat.Engage (STANDOFF): a gun held by a tangle doesn't follow its target closer than the standoff range.</summary>
        public static void EngagePostfix(AIObjectiveCombat __instance)
        {
            if (held.Count == 0 || !Fixes.Standoff.On) { return; }
            try
            {
                var s = __instance.character;
                if (!held.TryGetValue(s, out var h) || h.Enemy != __instance.Enemy || h.Kind != HoldKind.Tangled || Timing.TotalTime - h.Last >= CoordGap) { return; }
                if (stances.TryGetValue(s, out var rec) && rec.Enemy == h.Enemy && (rec.Stance == Stance.Assist || rec.Stance == Stance.Flank)) { return; }
                var follow = __instance.followTargetObjective;
                if (follow == null || __instance.WeaponComponent is not RangedWeapon) { return; }
                float range = Fixes.StandoffRange.Value;
                if (follow.CloseEnough < range) { follow.CloseEnough = range; }
            }
            catch (Exception e) { ModLog.Error("CloseCombat.EngagePost", e); }
        }

        /// <summary>FLANK: vanilla's follow removed once, then the go-to to the post kept (its own holder); Engage skipped.</summary>
        private static bool FlankStep(AIObjectiveCombat combat, ShooterRec rec)
        {
            var post = rec.Post;
            if (post == null) { return true; }
            if (!rec.FollowRemoved)
            {
                combat.RemoveFollowTarget();
                rec.FollowRemoved = true;
            }
            if (!holders.TryGetValue(combat, out var holder))
            {
                if (holders.Count > 32) { holders.Clear(); }
                holders[combat] = holder = new GoToHolder();
            }
            var s = combat.character;
            combat.TryAddSubObjective(ref holder.GoTo,
                () => new AIObjectiveGoTo(post, s, combat.objectiveManager, repeat: false, getDivingGearIfNeeded: false, minimumCloseEnoughDistance: 50f)
                {
                    UsePathingOutside = false,
                    SpeakIfFails = false,
                },
                onCompleted: () => rec.Reached = true,
                onAbandon: () => rec.Failed = true);
            combat.isMoving = true;
            return false;
        }

        /// <summary>
        /// BACK_OFF: away from the enemy along the floor (vanilla's own back-off: face it, step away). Ends: at the standoff
        /// range (STANDOFF), a wall within 50 px or on a ladder (STANDOFF, "退不了"), the enemy on it (vanilla's Engage).
        /// </summary>
        private static bool BackOffStep(AIObjectiveCombat combat, ShooterRec rec, float deltaTime)
        {
            var s = combat.character;
            var e = combat.Enemy;
            double now = Timing.TotalTime;
            if (OnMe(s, e))
            {
                SetStance(s, rec, Stance.Hold, null, now);
                return true;
            }
            float d = Vector2.Distance(s.WorldPosition, e.WorldPosition);
            if (d >= Fixes.StandoffRange.Value - 10f)
            {
                SetStance(s, rec, Stance.Standoff, "退到了", now);
                return true;
            }
            if (!RoomBehind(s, e))
            {
                Count("退不了");
                SetStance(s, rec, Stance.Standoff, "退不了", now);
                return true;
            }
            float dir = Math.Sign(s.WorldPosition.X - e.WorldPosition.X);
            combat.RemoveFollowTarget();
            combat.isMoving = true;
            if (d > 125f) { combat.ForceWalkTemporarily = true; }
            combat.HumanAIController.FaceTarget(e);
            combat.HumanAIController.AutoFaceMovement = false;
            s.ReleaseSecondaryItem();
            s.AIController.SteeringManager.SteeringManual(deltaTime, new Vector2(dir, 0f));
            return false;
        }
    }
}
