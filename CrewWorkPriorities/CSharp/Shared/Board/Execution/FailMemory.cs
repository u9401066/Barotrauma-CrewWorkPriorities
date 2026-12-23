// 2.22.2 K4 (SPEC-2.22.2.md §2.5 "Failure memory"; contract C0). Wiring connects Leases.Blocked to Blocked: the lease core
// asks it in Ask (after StalledRecently), so the board's solve and an owner's Request both see it.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The failure memory (SPEC-2.22.2 §2.5): the same bot is kept off the same task for a while after its lease ended for a
    /// cause (<see cref="Cooldowns"/>). 2.22.2 notes only the actuated kinds' ends (Actuator.Ended); the features' own
    /// back-offs moved here by 2.22.6 (the medical ones, behind &lt;CareFixes rescueboard&gt;: RescuePause, FetchFailed,
    /// TreatBackOff on sub-keys the lease core doesn't read). Keyed by the bot and the task, not the task alone: another bot may take it.
    /// </summary>
    internal static partial class FailMemory
    {
        /// <summary>One remembered end.</summary>
        private readonly struct Entry
        {
            /// <summary>Game seconds until which the bot stays off the task.</summary>
            public readonly double Until;
            /// <summary>The cause.</summary>
            public readonly EndCause Cause;
            /// <summary>The risk abort (Revoked "太危險：…").</summary>
            public readonly bool Danger;

            /// <summary>An entry.</summary>
            public Entry(double until, EndCause cause, bool danger)
            {
                Until = until;
                Cause = cause;
                Danger = danger;
            }
        }

        /// <summary>The remembered ends by (bot id, task).</summary>
        private static Dictionary<(ushort, WorkKey), Entry> entries => Mine.entries;
        /// <summary>Entries past their time (reused by the purge).</summary>
        private static readonly List<(ushort, WorkKey)> stale = new List<(ushort, WorkKey)>();
        /// <summary>Times a bot was kept off a task (the round line's "記住失敗擋下 N").</summary>
        internal static int Refusals { get => Mine.Refusals; private set => Mine.Refusals = value; }
        /// <summary>Ends remembered this round.</summary>
        internal static int Noted { get => Mine.Noted; private set => Mine.Noted = value; }
        /// <summary>The purge runs at most this often (entries are few; seconds).</summary>
        private const double PurgeEvery = 10.0;
        /// <summary>Game seconds of the last purge.</summary>
        private static ref double lastPurge => ref Mine.lastPurge;

        /// <summary>
        /// Why <paramref name="bot"/> must not take <paramref name="key"/> at <paramref name="now"/>: "&lt;cause&gt;（N 秒後再試）";
        /// null: it may. A DamageDuty slot key is matched by its duty and target (the dispatch's slots move between bots).
        /// </summary>
        public static string Blocked(Character bot, WorkKey key, double now)
        {
            string why = Holds(bot, key, now);
            if (why != null) { Refusals++; }
            return why;
        }

        /// <summary>
        /// 2.22.4 review (paths-5): <see cref="Holds"/> as a yes or no, with no words built (vanilla's per-gap leak target test
        /// asks it, many times a second).
        /// </summary>
        internal static bool IsHeld(Character bot, WorkKey key, double now) =>
            bot != null && entries.Count > 0 && !key.IsEmpty && entries.TryGetValue((bot.ID, Norm(key)), out var e) && now < e.Until;

        /// <summary>The same test without counting a refusal (the kinds' appraisals ask it for every bot every second).</summary>
        internal static string Holds(Character bot, WorkKey key, double now)
        {
            if (bot == null || entries.Count == 0 || key.IsEmpty) { return null; }
            if (!entries.TryGetValue((bot.ID, Norm(key)), out var e) || now >= e.Until) { return null; }
            string words = e.Danger ? "太危險，剛撤出來" : EndCauses.Words(e.Cause);
            return $"{words}（{Math.Ceiling(e.Until - now):0} 秒後再試）";
        }

        /// <summary>
        /// Remembers that <paramref name="bot"/>'s lease on <paramref name="key"/> ended with <paramref name="cause"/> for
        /// <see cref="Cooldowns.Of"/> seconds (the risk abort: <see cref="Cooldowns.TooDangerous"/>); a cause without a
        /// cool-down (done, handed, outranked, ordered…) forgets an earlier one. 2.22.6 (C0, SPEC-2.22.6 §3.11): a feature whose
        /// old back-off was a setting passes its <paramref name="seconds"/> (NaN: the cause's; 0 or less forgets), so the
        /// medical back-offs keep their configured length (&lt;RescueGate wait&gt;).
        /// </summary>
        public static void Note(Character bot, WorkKey key, EndCause cause, double now, string why = null, float seconds = float.NaN)
        {
            if (bot == null || key.IsEmpty) { return; }
            bool danger = cause == EndCause.Revoked && why != null && why.StartsWith(Actuator.RiskWhy, StringComparison.Ordinal);
            if (float.IsNaN(seconds)) { seconds = danger ? Cooldowns.TooDangerous : Cooldowns.Of(cause); }
            var k = (bot.ID, Norm(key));
            if (seconds <= 0f)
            {
                entries.Remove(k);
                return;
            }
            entries[k] = new Entry(now + seconds, cause, danger);
            Noted++;
            if (now - lastPurge >= PurgeEvery) { Purge(now); }
        }

        /// <summary>A DamageDuty key without its slot (the duty's family stays): the same leak or device for whichever slot.</summary>
        private static WorkKey Norm(WorkKey key) =>
            key.Kind == WorkKind.DamageDuty ? new WorkKey(key.Kind, key.Target, WorkKey.Family(key.Sub) * WorkKey.FamilySlots) : key;

        /// <summary>Drops the entries past their time.</summary>
        private static void Purge(double now)
        {
            lastPurge = now;
            stale.Clear();
            foreach (var pair in entries)
            {
                if (now >= pair.Value.Until) { stale.Add(pair.Key); }
            }
            foreach (var k in stale) { entries.Remove(k); }
            stale.Clear();
        }

        /// <summary>Live entries (cwp_board, the smoke checks).</summary>
        internal static int Count => entries.Count;

        /// <summary>For the live check (SPEC P4): every remembered failure carries a cause with a cool-down (or the risk abort).</summary>
        internal static bool AllCaused()
        {
            foreach (var e in entries.Values)
            {
                if (!e.Danger && Cooldowns.Of(e.Cause) <= 0f) { return false; }
            }
            return true;
        }

        /// <summary>2.22.6 (live check 醫藥 (h)): the most seconds left on any hold for this cause (0: none). Allocates nothing.</summary>
        internal static double LongestLeft(EndCause cause, double now)
        {
            double most = 0.0;
            foreach (var e in entries.Values)
            {
                if (e.Cause == cause && !e.Danger && e.Until - now > most) { most = e.Until - now; }
            }
            return most;
        }

        /// <summary>Round start: forgets everything.</summary>
        public static void Reset()
        {
            entries.Clear();
            stale.Clear();
            Refusals = 0;
            Noted = 0;
            lastPurge = 0;
        }
    }
}
