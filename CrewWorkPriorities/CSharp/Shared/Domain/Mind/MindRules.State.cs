// 2.21.0 minds (WP7): how events and time move a mind's state (DESIGN P.3, trimmed by refresh-minds 5: no pain).
// Pure: BCL only, no game type, no clock.
using System;

namespace CrewWorkPriorities
{
    /// <summary>Appraisal and decay: the numbers of <see cref="MindState"/>, bounded, reset each round.</summary>
    internal static partial class MindRules
    {
        /// <summary>
        /// Moves the state for one perceived event (stress divided by calm, fatigue by stamina, both at strength
        /// <paramref name="s"/>). <paramref name="other"/>: for HostileNear 1 when it is alone in the room; for FriendlyHit,
        /// Helped and Refused the crewmate bot's entity id (0: a player or nobody: no trust change); for TaskDone and
        /// TaskFailed the <see cref="WorkKind"/> as a number.
        /// </summary>
        public static void Appraise(MindState state, MindEvent ev, in TraitVector v, float s, int other)
        {
            if (state == null) { return; }
            float calm = Math.Max(0.5f, Scale(v.Calm, s));
            switch (ev)
            {
                case MindEvent.HostileNear:
                    state.Stress += (15f + (other == 1 ? 10f : 0f)) / calm;
                    break;
                case MindEvent.Boss:
                    state.Stress += 30f / calm;
                    break;
                case MindEvent.CrewDown:
                    state.Stress += 20f / calm;
                    state.Morale -= 10f;
                    break;
                case MindEvent.CrewDead:
                    state.Stress += 35f / calm;
                    state.Morale -= 25f;
                    break;
                case MindEvent.FriendlyHit:
                    state.Stress += 10f / calm;
                    if (other != 0) { AddTrust(state, other, -0.5f); }
                    break;
                case MindEvent.TaskFailed:
                    AddConfidence(state, (WorkKind)other, -0.1f);
                    state.Morale -= 5f;
                    break;
                case MindEvent.TaskDone:
                    AddConfidence(state, (WorkKind)other, 0.03f);
                    state.Morale += 3f;
                    break;
                case MindEvent.Kill:
                    state.Morale += 8f;
                    break;
                case MindEvent.Ordered:
                    state.Morale += 5f;
                    break;
                case MindEvent.ReflexEnded:
                    state.Stress += 25f / calm;
                    break;
                case MindEvent.Helped:
                    if (other != 0) { AddTrust(state, other, 0.2f); }
                    break;
                case MindEvent.Refused:
                    if (other != 0) { AddTrust(state, other, -0.1f); }
                    break;
            }
            Bound(state);
        }

        /// <summary>Time passing: stress and fatigue fall at rest, fatigue rises on a continuous lease.</summary>
        public static void Decay(MindState state, in TraitVector v, float seconds, bool onContinuousLease, bool safeRoom) =>
            DecayWith(state, v, seconds, onContinuousLease, safeRoom, false);

        /// <summary>
        /// <see cref="Decay"/> with a joker in the room: stress -15 per minute in a safe room (-25 with a joker there),
        /// fatigue +4 per minute on a continuous lease (divided by stamina) and -10 per minute off it, morale back toward 60
        /// by 2 per minute.
        /// </summary>
        public static void DecayWith(MindState state, in TraitVector v, float seconds, bool onContinuousLease, bool safeRoom, bool jokerNear)
        {
            if (state == null || !(seconds > 0f)) { return; }
            float minutes = Math.Min(seconds, 60f) / 60f;
            if (safeRoom) { state.Stress -= (jokerNear ? 25f : 15f) * minutes; }
            if (onContinuousLease) { state.Fatigue += 4f * minutes / Math.Max(0.5f, v.Stamina); }
            else { state.Fatigue -= 10f * minutes; }
            float toRest = 60f - state.Morale;
            state.Morale += Math.Sign(toRest) * Math.Min(Math.Abs(toRest), 2f * minutes);
            Bound(state);
        }

        /// <summary>Keeps every number in its range.</summary>
        private static void Bound(MindState state)
        {
            state.Stress = Clamp01(state.Stress);
            state.Fatigue = Clamp01(state.Fatigue);
            state.Morale = Clamp01(state.Morale);
        }

        /// <summary>0..100, NaN as 0.</summary>
        private static float Clamp01(float x) => float.IsNaN(x) ? 0f : Math.Max(0f, Math.Min(100f, x));

        /// <summary>Trust toward a crewmate bot, kept within -1..1.</summary>
        private static void AddTrust(MindState state, int id, float delta) =>
            state.Trust[id] = Math.Max(-1f, Math.Min(1f, state.TrustIn(id) + delta));

        /// <summary>Confidence at a kind, kept within 0.8..1.1.</summary>
        private static void AddConfidence(MindState state, WorkKind kind, float delta) =>
            state.Confidence[kind] = Math.Max(0.8f, Math.Min(1.1f, ConfidenceOf(state, kind) + delta));
    }
}
