// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, §10.2); body K2. The signature of ChoresRoundLine is frozen: App/Outcomes prints it as
// the round line 雜務. The wave-2 jobs (BoardJob.Closed set) are counted here by their report group (the features' Group
// words, in the line's fixed order), with their ends by EndCause only (§3.8), and capped per second (§3.7 "Republish cost",
// §11): at most Weights.MaxLivePerSource live jobs per source (ErrandSource as the key's Sub) and Weights.Wave2MaxLive
// together; a key a live lease or legacy run carries out is always admitted. The older sources (Closed null) are not capped.
using Barotrauma;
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
            "收納", "掃地", "整理", "空罐", "換燃料", "充電", "保養", "物歸原主", "滅火器", "清製造機", "借出", "砲彈", "配槍", "軍需", "戰備", "解藥", "蟲巢",
        };

        /// <summary>Runs started this round per group (index of <see cref="ChoreGroups"/>; the last slot: any other group).</summary>
        private static int[] granted => Mine.granted;
        /// <summary>Ends this round: done, failed, taken away, stuck, other (unknown cause).</summary>
        private static ref int endDone => ref Mine.endDone;
        private static ref int endFailed => ref Mine.endFailed;
        private static ref int endTaken => ref Mine.endTaken;
        private static ref int endStuck => ref Mine.endStuck;
        private static ref int endOther => ref Mine.endOther;
        /// <summary>Wave-2 jobs admitted this second per source.</summary>
        private static Dictionary<int, int> admittedBySource => Mine.admittedBySource;
        /// <summary>Wave-2 jobs admitted this second in all.</summary>
        private static ref int admitted => ref Mine.admitted;
        /// <summary>Wave-2 jobs refused by a cap this round, each key once (cwp_board, the round line; 2.22.7 review jobs-5).</summary>
        internal static int Capped => cappedKeys.Count;
        /// <summary>The keys a cap refused this round (counted once each; at most <see cref="CappedKeysMax"/> kept).</summary>
        private static HashSet<WorkKey> cappedKeys => Mine.cappedKeys;
        /// <summary>The most keys <see cref="cappedKeys"/> keeps (the count stops growing there).</summary>
        private const int CappedKeysMax = 4096;
        /// <summary>
        /// 2.22.7 review (jobs-5): since when each admitted key has been live with nobody carrying it out (first admitted, last
        /// admitted), so a key nobody takes cannot hold its source's slot forever.
        /// </summary>
        private static Dictionary<WorkKey, (double Since, double Seen)> liveSince => Mine.liveSince;
        /// <summary>Keys resting after they held a slot <see cref="StarveAfter"/> seconds untaken while their source was capped.</summary>
        private static Dictionary<WorkKey, double> restUntil => Mine.restUntil;
        /// <summary>The sources a cap refused a key of this second and the last one.</summary>
        private static HashSet<int> cappedNow => Mine.cappedNow;
        private static HashSet<int> cappedLast => Mine.cappedLast;
        /// <summary>2.22.7 recheck 3 (r3a-3): the sources a cap refused a key that prevents lives of, this second and the last one.</summary>
        private static HashSet<int> cappedPreventNow => Mine.cappedPreventNow;
        private static HashSet<int> cappedPreventLast => Mine.cappedPreventLast;
        /// <summary>Scratch: keys to forget (no allocation per second).</summary>
        private static List<WorkKey> staleKeys => Mine.staleKeys;
        /// <summary>A key live this long untaken, while its source has more jobs than slots, gives its slot up (s).</summary>
        private const double StarveAfter = 30.0;
        /// <summary>How long a key that gave its slot up stays off the board (s).</summary>
        private const double StarveRest = 60.0;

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
            if (EmptyGrants > 0) { sb.Append("、派了沒得做 ").Append(EmptyGrants); }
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
        /// <see cref="Weights.Wave2MaxLive"/>, or its key carried out now (always kept). Counted when admitted. 2.22.7 recheck 2
        /// (r2b-2): an offer in the Life or Ship layer is never capped (it would lose its slot to the Rest chores published before
        /// it); (r2a-3) it never rests for starving either. Recheck 3 (r3a-3): one that prevents lives (a ledger gap) starts a rest
        /// only while another of its source that prevents lives was capped, so a chore never takes its slot but the gap's keys
        /// rotate. Recheck 4 (r4a-2): a rest, once begun, is kept to its end whatever the caps say later, and an untaken key's
        /// clock runs on while its source has no cap this second (it was decided when the rest began).
        /// </summary>
        private static bool Admit(in WorkOffer offer)
        {
            var key = offer.Key;
            var w = Weights.Default;
            double now = GameClock.Now;
            bool busy = Busy(key);
            bool vital = offer.Stake.Explicit && offer.Stake.Layer != Layer.Rest && offer.Stake.Lives > 0f;
            bool prevents = offer.Stake.Prevented > 0f;
            // 2.22.7 review (jobs-5): a key that held a slot untaken while others of its source waited rests, so the rest are offered.
            if (!busy && !vital && restUntil.TryGetValue(key, out double until) && now < until) { return false; }
            admittedBySource.TryGetValue(key.Sub, out int mine);
            if (!busy && !vital && (mine >= w.MaxLivePerSource || admitted >= w.Wave2MaxLive))
            {
                if (cappedKeys.Count < CappedKeysMax) { cappedKeys.Add(key); }
                cappedNow.Add(key.Sub);
                if (prevents) { cappedPreventNow.Add(key.Sub); }
                return false;
            }
            if (busy || vital) { liveSince.Remove(key); }
            else if (!liveSince.TryGetValue(key, out var live)) { liveSince[key] = (now, now); }
            else if (now - live.Since >= StarveAfter && (prevents ? cappedPreventLast : cappedLast).Contains(key.Sub))
            {
                liveSince.Remove(key);
                restUntil[key] = now + StarveRest;
                return false;
            }
            else { liveSince[key] = (live.Since, now); }
            admittedBySource[key.Sub] = mine + 1;
            admitted++;
            return true;
        }

        /// <summary>Every second (Tick, before the sources): the caps count again; keys no longer offered or done resting are forgotten.</summary>
        private static void ResetCaps()
        {
            cappedLast.Clear();
            foreach (int source in cappedNow) { cappedLast.Add(source); }
            cappedNow.Clear();
            cappedPreventLast.Clear();
            foreach (int source in cappedPreventNow) { cappedPreventLast.Add(source); }
            cappedPreventNow.Clear();
            double now = GameClock.Now;
            staleKeys.Clear();
            foreach (var pair in liveSince)
            {
                if (now - pair.Value.Seen > 2.0) { staleKeys.Add(pair.Key); }
            }
            foreach (var key in staleKeys) { liveSince.Remove(key); }
            staleKeys.Clear();
            foreach (var pair in restUntil)
            {
                if (now >= pair.Value) { staleKeys.Add(pair.Key); }
            }
            foreach (var key in staleKeys) { restUntil.Remove(key); }
            staleKeys.Clear();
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
            cappedKeys.Clear();
            liveSince.Clear();
            restUntil.Clear();
            cappedNow.Clear();
            cappedLast.Clear();
            cappedPreventNow.Clear();
            cappedPreventLast.Clear();
        }
    }
}
