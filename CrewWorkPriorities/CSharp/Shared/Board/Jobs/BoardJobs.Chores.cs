// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, §10.2); body K2. The signature of ChoresRoundLine is frozen: App/Outcomes prints it as
// the round line 雜務. The wave-2 jobs (BoardJob.Closed set) are counted here by their report group (the features' Group
// words, in the line's fixed order), with their ends by EndCause only (§3.8), and capped per second (§3.7 "Republish cost",
// §11): at most Weights.MaxLivePerSource live jobs per source (ErrandSource as the key's Sub) and Weights.Wave2MaxLive
// together; a key a live lease or legacy run carries out is always admitted. The older sources (Closed null) are not capped.
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): the wave-2 chores' round line and their republish caps.</summary>
    internal static partial class BoardJobs
    {
        /// <summary>The round line's groups in order (the wave-2 features' BoardJob.Group words, §10.2).</summary>
        private static readonly string[] ChoreGroups =
        {
            "收納", "掃地", "整理", "空罐", "換燃料", "充電", "保養", "物歸原主", "滅火器", "清製造機", "借出", "砲彈", "配槍", "軍需", "戰備", "解藥",
        };

        /// <summary>Runs started this round per group (index of <see cref="ChoreGroups"/>; the last slot: any other group).</summary>
        private static readonly int[] granted = new int[ChoreGroups.Length + 1];
        /// <summary>Ends this round: done, failed, taken away, stuck, other (unknown cause).</summary>
        private static int endDone, endFailed, endTaken, endStuck, endOther;
        /// <summary>Wave-2 jobs admitted this second per source.</summary>
        private static readonly Dictionary<int, int> admittedBySource = new Dictionary<int, int>();
        /// <summary>Wave-2 jobs admitted this second in all.</summary>
        private static int admitted;
        /// <summary>Wave-2 publishes refused by a cap this round (cwp_board, the perf line's reading).</summary>
        internal static int Capped { get; private set; }

        /// <summary>Wave-2 runs started this round (leased and legacy; RESULT chores_jobs).</summary>
        internal static int ChoresGranted
        {
            get
            {
                int n = 0;
                foreach (int g in granted) { n += g; }
                return n;
            }
        }

        /// <summary>
        /// The round line 雜務 (§10.2): the wave-2 runs started by group, their ends by cause, the objectives replaced by one of
        /// their type (Executor.Trips.SilentReplaced, self-check 執行器 (b)) and the legacy adapter's runs; "" when nothing ran.
        /// </summary>
        internal static string ChoresRoundLine()
        {
            int total = ChoresGranted;
            if (total == 0 && Executor.Trips.SilentReplaced == 0 && Executor.Trips.Refused == 0) { return ""; }
            var sb = new StringBuilder("雜務：工作 ").Append(total);
            bool any = false;
            for (int i = 0; i <= ChoreGroups.Length; i++)
            {
                if (granted[i] == 0) { continue; }
                sb.Append(any ? "、" : "（").Append(i < ChoreGroups.Length ? ChoreGroups[i] : "其他").Append(' ').Append(granted[i]);
                any = true;
            }
            if (any) { sb.Append('）'); }
            sb.Append("｜結束：完成 ").Append(endDone).Append("、失敗 ").Append(endFailed).Append("、被搶 ").Append(endTaken).Append("、卡住 ").Append(endStuck);
            if (endOther > 0) { sb.Append("、不明 ").Append(endOther); }
            sb.Append("；被同類取代 ").Append(Executor.Trips.SilentReplaced);
            if (Executor.Trips.Refused > 0) { sb.Append("、拒絕取代 ").Append(Executor.Trips.Refused); }
            if (LegacyRuns > 0) { sb.Append("；舊路徑派人 ").Append(LegacyRuns); }
            if (Capped > 0) { sb.Append("；超過上限沒上板 ").Append(Capped); }
            return sb.ToString();
        }

        /// <summary>A wave-2 run started (a grant or a legacy pick): counted under its group.</summary>
        private static void NoteGranted(BoardJob job, Character bot)
        {
            if (job.Closed == null) { return; }
            int i = System.Array.IndexOf(ChoreGroups, job.Group);
            granted[i < 0 ? ChoreGroups.Length : i]++;
            if (job.Offer.PinnedTo != 0) { Log.Detail(LogArea.Board, $"[CWP 雜務] {job.Offer.Label} {bot?.Name}（只給自己）"); }
        }

        /// <summary>A wave-2 run ended with <paramref name="cause"/>: counted by cause only (§3.8).</summary>
        private static void NoteEnd(BoardJob job, EndCause cause, string why)
        {
            switch (cause)
            {
                case EndCause.Done: endDone++; break;
                case EndCause.Failed or EndCause.Unreachable: endFailed++; break;
                case EndCause.Stalled or EndCause.NoShow: endStuck++; break;
                case EndCause.Unknown: endOther++; break;
                default: endTaken++; break;
            }
        }

        /// <summary>
        /// A wave-2 job may be published this second: its source below <see cref="Weights.MaxLivePerSource"/> and the wave below
        /// <see cref="Weights.Wave2MaxLive"/>, or its key carried out now (always kept). Counted when admitted.
        /// </summary>
        private static bool Admit(WorkKey key)
        {
            var w = Weights.Default;
            admittedBySource.TryGetValue(key.Sub, out int mine);
            if (!Busy(key) && (mine >= w.MaxLivePerSource || admitted >= w.Wave2MaxLive))
            {
                Capped++;
                return false;
            }
            admittedBySource[key.Sub] = mine + 1;
            admitted++;
            return true;
        }

        /// <summary>Every second (Tick, before the sources): the caps count again.</summary>
        private static void ResetCaps()
        {
            if (admitted == 0) { return; }
            admittedBySource.Clear();
            admitted = 0;
        }

        /// <summary>Round start: the counters start again (from ResetLegacy).</summary>
        private static void ResetChores()
        {
            System.Array.Clear(granted, 0, granted.Length);
            endDone = endFailed = endTaken = endStuck = endOther = 0;
            admittedBySource.Clear();
            admitted = 0;
            Capped = 0;
        }
    }
}
