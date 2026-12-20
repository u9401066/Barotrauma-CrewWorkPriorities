// contract 2.22.2 C0 (SPEC-2.22.2.md §3.2; the jitter moved to 2.22.4 with the slicer, ADDENDUM §2). Owner after fan-out: K1.
// 2.22.4 K1 (SPEC-2.22.4 §3.6, D11): a timer's first due time is spread over its step by a fixed offset, hash(key or the
// caller's member and line) ^ the round's seed, mod step, in eighths of a second (the phases' grid). No Random (lint R32):
// rates stay exact, and the same level and code give the same offsets. Steps of 1 s or less get no offset (round-start
// modules keep their first run). With <RuntimeFixes slicer> off: no offset (2.22.3).
// Idea only (no code copied): deterministic hashed offsets for periodic jobs, as Jenkins' "H" cron syntax (Ref R40).
// Lint R20: new module timers use this instead of a raw "if (now < next) return; next = now + step" pair.
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A module's own timer in one call (SPEC-2.22.2 §3.2): true at most once per <c>step</c> seconds. 2.22.4 spreads the
    /// first due time of each timer site over the step (a fixed offset from its key, or from its member and line), so timers
    /// with the same step stop firing on the same frame.
    /// </summary>
    internal static class Cadence
    {
        /// <summary>Offsets are whole eighths of a second (the phases' grid).</summary>
        private const int Grid = 8;

        /// <summary>The round's seed (from the level's seed; 0 without one).</summary>
        private static int roundSeed;

        /// <summary>
        /// True when <paramref name="now"/> reached <paramref name="next"/>; then <paramref name="next"/> becomes now + step.
        /// A timer at its round-start value (<paramref name="next"/> 0) with a step over 1 s first waits its offset.
        /// <paramref name="key"/> names the timer (0: the site, from <paramref name="member"/> and <paramref name="line"/>, filled by the compiler).
        /// </summary>
        public static bool Due(ref double next, double now, double step, int key = 0,
            [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
        {
            if (next == 0.0 && step > 1.0)
            {
                double offset = Offset(key != 0 ? key : SiteHash(member, line), step);
                if (offset > 0.0)
                {
                    next = now + offset;
                    return false;
                }
            }
            if (now < next) { return false; }
            next = now + step;
            return true;
        }

        /// <summary>
        /// 2.22.10 (C0, SPEC-2.22.10 §3.4, D-10.3): <see cref="Due"/> without the first-run offset, for a life-critical module (a
        /// Life publisher or a safety watch): true when <paramref name="now"/> reached <paramref name="next"/>, then
        /// <paramref name="next"/> becomes now + step. Nothing life-related waits an offset at round start (K-2). Lint R20 counts
        /// it as converted; self-check 計時器 (b) names a non-life site that uses it (C0's table, NOTES-C0-timers).
        /// </summary>
        public static bool DueNow(ref double next, double now, double step)
        {
            if (now < next) { return false; }
            next = now + step;
            return true;
        }

        /// <summary>The offset of a timer with this hash and step: (hash ^ seed) mod (step in eighths), in seconds; 0 below 1 s steps.</summary>
        internal static double Offset(int hash, double step)
        {
            if (step <= 1.0) { return 0.0; }
            int slots = (int)(step * Grid);
            if (slots <= 1) { return 0.0; }
            uint mixed = (uint)(hash ^ roundSeed) * 2654435761u;
            return (mixed % (uint)slots) / (double)Grid;
        }

        /// <summary>A stable hash of the timer's site (FNV-1a over the member's characters and the line; string.GetHashCode varies per process).</summary>
        private static int SiteHash(string member, int line)
        {
            uint hash = 2166136261;
            if (member != null)
            {
                for (int i = 0; i < member.Length; i++) { hash = (hash ^ member[i]) * 16777619; }
            }
            hash = (hash ^ (uint)line) * 16777619;
            return (int)hash;
        }

        /// <summary>Round start (the frame driver's reset): the seed from the level's seed (stable per level, no dice).</summary>
        internal static void NewRound(string levelSeed) => roundSeed = string.IsNullOrEmpty(levelSeed) ? 0 : SiteHash(levelSeed, 0);
    }
}
