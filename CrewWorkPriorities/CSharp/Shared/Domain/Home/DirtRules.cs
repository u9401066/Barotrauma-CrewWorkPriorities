// 2.23.0 K3 (SPEC-2.23.0 §3): the arithmetic of a dirty room and of a vent nest. The numbers of the infestation (thresholds,
// what a stain counts, how fast a nest grows) are another mod's and come in as parameters (VentFacts, declared by its adapter).
// Pure: BCL only, no game type, no clock.
using System;

namespace CrewWorkPriorities
{
    /// <summary>How dirty a room counts, when it is cleaned, how much of a shared liquid may go into it, and how fast a nest burns.</summary>
    internal static class DirtRules
    {
        /// <summary>A room with a vent is cleaned from this share of the infestation threshold on (SPEC §3: half of it).</summary>
        public const float DueShare = 0.5f;
        /// <summary>The share for a room that gets dirty again between visits (a pet lives in it, it was flooded this stay).</summary>
        public const float RecurringShare = 0.25f;
        /// <summary>A room no vent of which can be infested is only cleaned for the look of it: from the whole threshold on.</summary>
        public const float LooksShare = 1f;
        /// <summary>Below this share of the wanted level a room counts as clean (what is left is out of reach or fading).</summary>
        public const float CleanShare = 0.1f;

        /// <summary>The dirt the infestation counts: the mean dirtiness (0 to 1) and each stain at <paramref name="perStain"/>.</summary>
        public static float Value(float dirtiness, int stains, float perStain) => Math.Max(0f, dirtiness) + Math.Max(0, stains) * Math.Max(0f, perStain);

        /// <summary>The dirt against the room's threshold (1: a vent there may be infested on the next arrival); 0 without a threshold.</summary>
        public static float Ratio(float value, float threshold) => threshold > 0f ? Math.Max(0f, value) / threshold : 0f;

        /// <summary>From which ratio on the room is due.</summary>
        public static float DueAt(bool vent, bool recurring) => !vent ? LooksShare : recurring ? RecurringShare : DueShare;

        /// <summary>
        /// What one round of cleaning a room is worth (1 to 3): a room whose vent may be infested counts double, a dirtier one
        /// more; a room cleaned for its looks is worth the least.
        /// </summary>
        public static float Weight(float ratio, bool vent) => Math.Min(3f, 1f + (vent ? 0.5f : 0f) + (vent ? Math.Min(1.5f, Math.Max(0f, ratio)) : 0f));

        /// <summary>How many units of a shared stock may be taken: what is above the most any of its other users keeps.</summary>
        public static int Free(int have, int keep) => Math.Max(0, have - Math.Max(0, keep));

        /// <summary>
        /// The strength one section loses in a step of <paramref name="seconds"/> (the sprayer's strength is shared by the
        /// sections it covers, as in vanilla's own spraying).
        /// </summary>
        public static float PerSection(float strength, float seconds, int sections) => sections <= 0 ? 0f : Math.Max(0f, strength) * Math.Max(0f, seconds) / sections;

        /// <summary>
        /// The share of the time a tool works in these hands: vanilla fails a tick when a throw of 0 to 0.5 is above the degree
        /// of success, so at 0.5 and above it never fails.
        /// </summary>
        public static float Steady(float degreeOfSuccess) => Math.Min(1f, Math.Max(0f, degreeOfSuccess) / 0.5f);

        /// <summary>
        /// What a nest loses per second under the flame: the tool's fire damage at the nest's rate and the hands' share, less
        /// what it grows back (its whole growth in <paramref name="growSeconds"/>). 0 or less: this tool can't burn it.
        /// </summary>
        public static float BurnRate(float fireDamage, float perDamage, float steady, float growSeconds) =>
            Math.Max(0f, fireDamage) * Math.Max(0f, perDamage) * Math.Min(1f, Math.Max(0f, steady)) - (growSeconds > 0f ? 1f / growSeconds : 0f);

        /// <summary>Seconds of flame until a nest of this progress is gone (+infinity: never).</summary>
        public static float BurnSeconds(float progress, float rate) => rate <= 0f ? float.PositiveInfinity : Math.Max(0f, Math.Min(1f, progress)) / rate;
    }
}
