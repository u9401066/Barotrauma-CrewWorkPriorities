// contract 2.22.2 C0 (SPEC-2.22.2.md §3.2; the jitter moved to 2.22.4 with the slicer, ADDENDUM §2). Owner after fan-out: K1.
// 2.22.4 K1 (SPEC-2.22.4 §3.6, D11): a timer's first due time is spread over its step by a fixed offset, hash(key or the
// caller's member and line) ^ the round's seed, mod step, in eighths of a second (the phases' grid). No Random (lint R32):
// rates stay exact, and the same level and code give the same offsets. Steps of 1 s or less get no offset (round-start
// modules keep their first run). Since 2.22.9 (the slicer retired, always on) every Due with a step over 1 s gets the offset;
// DueNow never does (2.22.10 audit timers-2).
// Idea only (no code copied): deterministic hashed offsets for periodic jobs, as Jenkins' "H" cron syntax (Ref R40).
// Lint R20: new module timers use this instead of a raw "if (now < next) return; next = now + step" pair.
// 2.22.10 K1 (SPEC-2.22.10 §3.4, §10.3 計時器): the timers due on one frame are counted (two ints, no allocation), the peak after
// the first minute is kept for the self-check (a) and the 效能 line; DueNow records its sites' files once (a small set, filled at
// the first call of each site) for the self-check (b) against C0's life-critical table (decisionLog G23, LifeFiles below).
// 2.22.10 review (invariants-1): only the timers the offset can spread are counted (Due with a step over 1 s). The 1 s and
// faster module timers and the DueNow ones fire every second by design, on the first module tick after their time (Modules.Tick
// runs when a bot re-ranks its work, so with few bots one frame holds them all, about 30); counting them made the check fail
// in every round. The check now asks what V1b is about: that the slower timers do not pile up on one frame.
using System;
using System.Collections.Generic;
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

        /// <summary>2.22.10: the peak is read only after the round's first minute (the round-start burst is by design).</summary>
        private const double SettleSeconds = 60.0;
        /// <summary>2.22.10 (§10.3 計時器 (a)): more timers due on one frame than this is a failure.</summary>
        public const int FrameLimit = 12;

        /// <summary>
        /// 2.22.10 (C0's table, NOTES-C0-timers "life-critical"; self-check 計時器 (b)): the files whose timers may use
        /// <see cref="DueNow"/> (Life publishers and safety watches). A package that reclassifies a site adds its file here.
        /// </summary>
        private static readonly string[] LifeFiles =
        {
            "Board/Runtime/WorkBoard.Compute.cs", "Combat/Husks/HuskMeds.cs", "DamageControl/Reactor/Meltdown.cs",
            "Logistics/DivingGear/SuitRun.Plan.cs", "Logistics/Refuel/Refuel.AirWarn.cs", "Medical/FirstAid/Passengers.cs",
            "Medical/FirstAid/Resuscitation.cs", "Medical/OutsideRescue/OutsideRescue.cs", "Medical/Rounds/Rounds.cs",
            "Medical/Supplies/MedicalCrafting.cs", "Medical/Surgery/Surgery.cs", "Medical/Triage/Triage.cs", "Medical/Watch/Watch.cs",
            "Navigation/Doorways/Doorways.Patrol.cs", "Navigation/Return/StayInside.cs", "Teamwork/Assistance/Teamwork.cs",
        };

        /// <summary>The frame being counted (its game time; NaN: none yet).</summary>
        private static double frameAt = double.NaN;
        /// <summary>Timers due on that frame so far.</summary>
        private static int frameDue;
        /// <summary>The round's first counted frame (NaN: none yet this round).</summary>
        private static double roundStart = double.NaN;
        /// <summary>DueNow's sites seen (file paths as the compiler gave them), checked once each.</summary>
        private static readonly HashSet<string> nowSites = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>DueNow sites outside <see cref="LifeFiles"/> (their relative paths; self-check 計時器 (b)).</summary>
        private static readonly List<string> strayNow = new List<string>();

        /// <summary>2.22.10: the most spread timers (Due, step over 1 s) due on one frame after the round's first minute (self-check (a), the 效能 line).</summary>
        public static int FramePeak { get; private set; }
        /// <summary>2.22.10: the round second of <see cref="FramePeak"/> (since the first counted frame).</summary>
        public static double FramePeakAt { get; private set; }
        /// <summary>2.22.10: timer sites whose first due time got an offset this round (the 效能 line's 錯開 count).</summary>
        public static int Staggered { get; private set; }
        /// <summary>2.22.10: DueNow sites outside C0's life-critical table (self-check 計時器 (b); empty: fine).</summary>
        public static IReadOnlyList<string> StrayNowSites => strayNow;

        /// <summary>
        /// True when <paramref name="now"/> reached <paramref name="next"/>; then <paramref name="next"/> becomes now + step.
        /// A timer at its round-start value (<paramref name="next"/> 0) with a step over 1 s first waits its offset (APPROX A-10.1).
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
                    Staggered++;
                    return false;
                }
            }
            if (now < next) { return false; }
            next = now + step;
            if (step > 1.0) { CountDue(now); }
            return true;
        }

        /// <summary>
        /// 2.22.10 (C0, SPEC-2.22.10 §3.4, D-10.3): <see cref="Due"/> without the first-run offset, for a life-critical module (a
        /// Life publisher or a safety watch): true when <paramref name="now"/> reached <paramref name="next"/>, then
        /// <paramref name="next"/> becomes now + step. Nothing life-related waits an offset at round start (K-2). Lint R20 counts
        /// it as converted; self-check 計時器 (b) names a non-life site that uses it (C0's table, NOTES-C0-timers).
        /// </summary>
        /// <remarks>
        /// 2.22.10 K1: <paramref name="file"/> (the compiler fills it) records the site once for self-check 計時器 (b). Not
        /// counted for 計時器 (a): a DueNow timer is unspread on purpose (review invariants-1).
        /// </remarks>
        public static bool DueNow(ref double next, double now, double step, [CallerFilePath] string file = "")
        {
            if (now < next) { return false; }
            if (next == 0.0) { NoteNowSite(file); }
            next = now + step;
            return true;
        }

        /// <summary>One spread timer (Due, step over 1 s) fell due at <paramref name="now"/>: counted on its frame; a closed frame's count raises the peak after the first minute.</summary>
        private static void CountDue(double now)
        {
            if (now != frameAt)
            {
                ClosePeak();
                frameAt = now;
                frameDue = 0;
                if (double.IsNaN(roundStart)) { roundStart = now; }
            }
            frameDue++;
        }

        /// <summary>Folds the counted frame into the peak when it is past the round's first minute.</summary>
        private static void ClosePeak()
        {
            if (double.IsNaN(frameAt) || double.IsNaN(roundStart) || frameAt - roundStart < SettleSeconds || frameDue <= FramePeak) { return; }
            FramePeak = frameDue;
            FramePeakAt = frameAt - roundStart;
        }

        /// <summary>Records a DueNow site's file once: outside C0's life-critical table it is a stray (self-check (b)).</summary>
        private static void NoteNowSite(string file)
        {
            if (string.IsNullOrEmpty(file) || !nowSites.Add(file)) { return; }
            string path = file.Replace('\\', '/');
            int at = path.IndexOf("/Shared/", StringComparison.Ordinal);
            string rel = at >= 0 ? path.Substring(at + "/Shared/".Length) : path;
            foreach (var life in LifeFiles)
            {
                if (rel.EndsWith(life, StringComparison.Ordinal)) { return; }
            }
            strayNow.Add(rel);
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
        internal static void NewRound(string levelSeed)
        {
            roundSeed = string.IsNullOrEmpty(levelSeed) ? 0 : SiteHash(levelSeed, 0);
            frameAt = roundStart = double.NaN;
            frameDue = 0;
            FramePeak = 0;
            FramePeakAt = 0.0;
            Staggered = 0;
        }

        /// <summary>
        /// 2.22.10 (§10.3 計時器; registered by the live check): (a) after the round's first minute no frame had more
        /// than <see cref="FrameLimit"/> spread timers (Due, step over 1 s) due; (b) no DueNow site is outside C0's life-critical table. Each part runs only
        /// once it has something to look at (no frame past the first minute, no DueNow site: nothing to check).
        /// </summary>
        internal static void SelfCheck(Action<string, bool, string> check)
        {
            if (check == null) { return; }
            int peak = Peak;
            if (peak > 0) { check("計時器 (a)：錯開的計時器（步長超過 1 秒）同一幀到期不超過 " + FrameLimit + " 個", peak <= FrameLimit, $"同一幀到期最多 {peak} 個（第 {FramePeakAt:0} 秒）"); }
            if (nowSites.Count > 0) { check("計時器 (b)：不延後的計時器都是救命的", strayNow.Count == 0, string.Join("、", strayNow)); }
        }

        /// <summary>2.22.10: the 效能 line's part ("計時器：錯開 k 個、同一幀最多 p 個"; the peak counts after the first minute).</summary>
        internal static string Words() => $"計時器：錯開 {Staggered} 個、同一幀最多 {Peak} 個";

        /// <summary>2.22.10: the peak with the frame still being counted (the self-check and the round line read this).</summary>
        public static int Peak
        {
            get
            {
                ClosePeak();
                return FramePeak;
            }
        }
    }
}
