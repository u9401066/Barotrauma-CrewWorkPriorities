using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// First aid behind the line. Vanilla keeps rescuers out of any room with an enemy in it, drops a patient as soon
    /// as one walks in and makes a bot that spots one back off, so a wounded player at the back of a fight is left alone.
    /// Managed bots still go to a player while every enemy stays <see cref="StartGap"/> away from the patient, the bot
    /// and the straight way between them (and no armed human has either in sight), and give up as soon as one comes
    /// within <see cref="KeepGap"/>, staying out for <see cref="Pause"/> seconds. A downed player is dragged to a safe
    /// room by vanilla once reached.
    /// </summary>
    internal static class RearAid
    {
        internal static Module Register() => new Module("後排救護")
        {
            Reset = Reset,
            Patches = p =>
            {
                // Medics still reach a wounded player while the enemies keep their distance.
                p.Patch(typeof(AIObjectiveRescue), "GetPriority", typeof(RearAid), prefix: nameof(RescuePriorityPrefix));
                // 2.22.2 M4: the unsafe-room exemption runs inside FireSafety.ReactorIgnoreUnsafePostfix (one postfix on the getter).
            }
        };

        /// <summary>rearaid on &lt;CloseCombat&gt;: medics still reach a player patient during a fight while the enemies keep their distance.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
        }

        private const float StartGap = 400f;
        private const float KeepGap = 300f;
        // Enemies farther than this from both don't make it a fight.
        private const float Reach = 2000f;
        private const double Pause = 8.0;
        private const double CacheTime = 0.25;
        private const double StartForget = 5.0;

        private static readonly Dictionary<Character, double> paused = new Dictionary<Character, double>();
        private static readonly Dictionary<(Character, Character), (double Time, bool Result)> cache = new Dictionary<(Character, Character), (double Time, bool Result)>();
        private static readonly Dictionary<Character, (Character Patient, double Seen)> started = new Dictionary<Character, (Character Patient, double Seen)>();

        public static void Reset()
        {
            paused.Clear();
            cache.Clear();
            started.Clear();
        }

        /// <summary>
        /// A patient the bot may reach although enemies are around (false when there's no fight nearby): the player, or
        /// a crewmate badly hurt (down, critical, bleeding hard) — a bandage between two shots keeps them in the fight.
        /// </summary>
        public static bool Covers(Character medic, Character patient)
        {
            if (!Config.Enabled || !Settings.Enabled || !Config.IsAuthority) { return false; }
            if (medic == null || patient == null || medic == patient || patient.CurrentHull == null) { return false; }
            // Not a rescuer who is out in the water or badly hurt itself (seen: a bot at 0% sent up to treat another).
            if (medic.CurrentHull == null || BadlyHurt(medic) || Casualty.IsWounded(medic)) { return false; }
            if (!Patients.IsVipPatient(patient) && !BadlyHurt(patient)) { return false; }
            if (!Config.IsManagedBot(medic) || medic.AIController is not HumanAIController ai) { return false; }
            double now = Timing.TotalTime;
            if (cache.TryGetValue((medic, patient), out var hit) && now - hit.Time < CacheTime) { return hit.Result; }
            bool result = Evaluate(medic, patient, ai, now);
            cache[(medic, patient)] = (now, result);
            return result;
        }

        private static bool Evaluate(Character medic, Character patient, HumanAIController ai, double now)
        {
            bool on = MedicDuty.RescueTarget(ai) == patient;
            if (!on && paused.TryGetValue(medic, out double until) && now < until) { return false; }
            float gap = on ? KeepGap : StartGap;
            bool fight = false;
            Character threat = null;
            float nearest = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == medic || c == patient || c.IsDead || c.CurrentHull == null || !HumanAIController.IsActive(c)) { continue; }
                if (HumanAIController.IsFriendly(medic, c)) { continue; }
                if (Vector2.Distance(c.WorldPosition, patient.WorldPosition) > Reach && Vector2.Distance(c.WorldPosition, medic.WorldPosition) > Reach) { continue; }
                fight = true;
                if (c.LockHands) { continue; }
                float distance = SegmentDistance(c.WorldPosition, medic.WorldPosition, patient.WorldPosition);
                nearest = Math.Min(nearest, distance);
                if (distance < gap || (Armed(c) && (c.CanSeeTarget(patient) || c.CanSeeTarget(medic))))
                {
                    threat = c;
                    break;
                }
            }
            if (!fight) { return false; }
            if (threat != null)
            {
                if (on && started.Remove(medic))
                {
                    paused[medic] = now + Pause;
                    Log.Problem(LogArea.Medical, $"[CWP 後排救護] {medic.Name}：{threat.Name} 逼近 → 中止治療 {patient.Name}，{Pause:0} 秒內不再上前", Color.Orange);
                    Speech.Say(medic, Talk.Alert, Topic.Medic, $"{threat.DisplayName}逼近，我先退開，等一下再上去救{patient.DisplayName}！", "cwprearaidback", 30f);
                }
                return false;
            }
            if (on)
            {
                if (!started.TryGetValue(medic, out var last) || last.Patient != patient || now - last.Seen > StartForget)
                {
                    string distance = nearest < float.MaxValue ? $"最近的敵人 {nearest / 100f:0.0} 公尺" : "敵人已被制伏";
                    Log.Detail(LogArea.Medical, $"[CWP 後排救護] {medic.Name} 上前治療 {patient.Name}（{distance}）", Color.LightGreen);
                    Speech.Say(medic, Talk.Report, Topic.Medic, $"掩護我，我上去治療{patient.DisplayName}！", $"cwprearaid{patient.ID}", 30f, fresh: true);
                }
                started[medic] = (patient, now);
            }
            return true;
        }

        /// <summary>The bot has a player behind the line to reach: backing off from a distant enemy waits.</summary>
        public static bool Holds(AIObjectiveManager manager, Character medic)
        {
            if (!Config.Enabled || !Settings.Enabled) { return false; }
            var all = manager.GetObjective<AIObjectiveRescueAll>() ?? manager.GetOrder<AIObjectiveRescueAll>();
            return all != null && all.Priority > 0f && all.Targets.Any(p => Covers(medic, p));
        }

        /// <summary>Safe enough for the bot if it weren't for the enemies (fire, water, air and pressure still count).</summary>
        public static bool SafeButForEnemies(Character medic, Hull hull) =>
            hull != null &&
            HumanAIController.CalculateHullSafety(hull, null, medic, ignoreOxygen: HumanAIController.HasDivingGear(medic), ignoreEnemies: true) > HumanAIController.HULL_SAFETY_THRESHOLD;

        /// <summary>Vanilla drops a patient as soon as an enemy is in their room; not one the line still covers.</summary>
        public static bool RescuePriorityPrefix(AIObjectiveRescue __instance, ref float __result)
        {
            try
            {
                var medic = __instance.character;
                var patient = __instance.Target;
                if (medic?.CurrentHull == null || patient?.CurrentHull == null || __instance.Abandon || !__instance.IsAllowed) { return true; }
                if (!Character.CharacterList.Any(c => c.CurrentHull == patient.CurrentHull && !HumanAIController.IsFriendly(medic, c) && HumanAIController.IsActive(c))) { return true; }
                if (!Covers(medic, patient)) { return true; }
                // Vanilla's formula without the enemy check.
                float dx = Math.Abs(medic.WorldPosition.X - patient.WorldPosition.X);
                float dy = Math.Abs(medic.WorldPosition.Y - patient.WorldPosition.Y);
                var info = medic.Submarine?.Info;
                if (info != null && !info.IsRuin) { dy *= 2f; }
                float near = patient.CurrentHull == medic.CurrentHull ? 1f : MathHelper.Lerp(1f, 0.1f, MathUtils.InverseLerp(0f, 5000f, dx + dy));
                float severity = 1f - AIObjectiveRescueAll.GetVitalityFactor(patient) / 100f;
                __instance.Priority = MathHelper.Lerp(0f, 90f, MathHelper.Clamp(__instance.CumulatedDevotion / 100f + severity * near * __instance.PriorityModifier, 0f, 1f));
                __result = __instance.Priority;
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("RearAid.Rescue.GetPriority", e);
                return true;
            }
        }

        /// <summary>Vanilla's way to the patient fails through a room an enemy makes unsafe.</summary>
        internal static void IgnoreUnsafeHullsPostfix(AIObjective __instance, ref bool __result)
        {
            if (__result || __instance is not AIObjectiveRescueAll) { return; }
            try
            {
                var medic = __instance.character;
                if (medic?.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) is Character patient && Covers(medic, patient)) { __result = true; }
            }
            catch (Exception e) { ModLog.Error("RearAid.IgnoreUnsafeHulls", e); }
        }

        private static bool Armed(Character c) => c.IsHuman && c.HeldItems.Any(i => i.GetComponent<RangedWeapon>() != null);

        /// <summary>A crewmate of ours down, critical, bleeding hard or about to pass out.</summary>
        internal static bool BadlyHurt(Character c) =>
            c.IsHuman && Patients.IsCrew(c) && !c.IsDead && Triage.Critical(c);

        /// <summary>An active hostile within <see cref="Reach"/> of either: a fight is on (whether or not it's close).</summary>
        internal static bool InFight(Character medic, Character patient) =>
            Character.CharacterList.Any(e => e != medic && e != patient && !e.IsDead && HumanAIController.IsActive(e) && !HumanAIController.IsFriendly(medic, e) &&
                (Vector2.DistanceSquared(e.WorldPosition, patient.WorldPosition) < Reach * Reach || Vector2.DistanceSquared(e.WorldPosition, medic.WorldPosition) < Reach * Reach));

        /// <summary>An active hostile within <see cref="StartGap"/> of the character.</summary>
        internal static bool EnemyNear(Character c) =>
            Character.CharacterList.Any(e => e != c && !e.IsDead && HumanAIController.IsActive(e) && !HumanAIController.IsFriendly(c, e) && !e.LockHands &&
                Vector2.DistanceSquared(e.WorldPosition, c.WorldPosition) < StartGap * StartGap);

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float length = ab.LengthSquared();
            float t = length <= 0f ? 0f : MathHelper.Clamp(Vector2.Dot(p - a, ab) / length, 0f, 1f);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
