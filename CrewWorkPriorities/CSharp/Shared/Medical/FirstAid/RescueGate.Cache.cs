// 2.22.6 K2 (SPEC-2.22.6 §3.9 "RescueGate cache", §4.3, P2): the board's Treat appraisal (K1) asks the gate for every bot
// and patient every second; the answer is kept for the rest of that game second. It is forgotten with the second, on any
// note in the failure memory (FailMemory.Noted moved: a pause, a back-off or a risk abort may change the answer), and for
// the pair when the gate's own pause for it begins or ends (NotePause / ForgetPause / ClearWait). APPROX A52 (new in K2): an answer at
// most one second old, as the caregiver order's once-a-second sweep already was. Hot path (tools/hotpaths.txt): no LINQ, no
// lambda, no allocation after the first second (the dictionary keeps its capacity).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The rescue gate's per-second answer for the board's appraisal (2.22.6 §3.9, P2).</summary>
    internal static partial class RescueGate
    {
        /// <summary>This second's answers by (bot id, patient id).</summary>
        private static Dictionary<(ushort, ushort), bool> allowsCache => Mine.allowsCache;
        /// <summary>The game second <see cref="allowsCache"/> belongs to.</summary>
        private static ref long allowsSecond => ref Mine.allowsSecond;
        /// <summary>The failure memory's note count <see cref="allowsCache"/> was filled under.</summary>
        private static ref int allowsNoted => ref Mine.allowsNoted;

        /// <summary>Answers from the cache this round.</summary>
        internal static int CacheHits { get => Mine.CacheHits; private set => Mine.CacheHits = value; }
        /// <summary>Questions to <see cref="AllowsCached"/> this round.</summary>
        internal static int CacheAsks { get => Mine.CacheAsks; private set => Mine.CacheAsks = value; }

        /// <summary><see cref="Allows"/>, kept per (bot, patient) for the current game second (see the file's header).</summary>
        internal static bool AllowsCached(Character bot, Character patient)
        {
            if (bot == null || patient == null) { return Allows(bot, patient); }
            CacheAsks++;
            long second = (long)Math.Floor(GameClock.Now);
            if (second != allowsSecond || FailMemory.Noted != allowsNoted)
            {
                allowsCache.Clear();
                allowsSecond = second;
                allowsNoted = FailMemory.Noted;
            }
            var key = (bot.ID, patient.ID);
            if (allowsCache.TryGetValue(key, out bool known))
            {
                CacheHits++;
                return known;
            }
            bool answer = Allows(bot, patient);
            // Allows may have noted (a pause forgotten): kept only when the memory is as it was.
            if (FailMemory.Noted == allowsNoted) { allowsCache[key] = answer; }
            return answer;
        }

        /// <summary>The pair's kept answer is forgotten (its pause began or ended).</summary>
        private static void Forget(Character bot, Character patient)
        {
            if (bot != null && patient != null) { allowsCache.Remove((bot.ID, patient.ID)); }
        }

        /// <summary>Round start: nothing kept, the counters at zero.</summary>
        private static void ResetCache()
        {
            allowsCache.Clear();
            allowsSecond = long.MinValue;
            allowsNoted = -1;
            CacheHits = CacheAsks = 0;
        }
    }
}
