using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What happened to a reactor's warden (the record the smoke checks read).</summary>
    internal enum WardenEvent
    {
        /// <summary>A warden got the lease.</summary>
        Grant,
        /// <summary>Called back to the reactor.</summary>
        Recall,
        /// <summary>The recall ended without a swap (there was time again).</summary>
        Near,
        /// <summary>Swapped at the swap point.</summary>
        Swap,
        /// <summary>Swapped early (leaving: an order, danger, a life, the lease ending).</summary>
        Early,
        /// <summary>Not minded for a danger.</summary>
        Danger,
        /// <summary>Nobody could mind it: 2.20.7's swap.</summary>
        Fallback,
        /// <summary>Handed to another bot.</summary>
        Relief,
        /// <summary>The warden was seen outside or off the main sub while holding the lease unparked.</summary>
        FarWork,
        /// <summary>The lease ended.</summary>
        End,
    }

    /// <summary>One line of the warden record.</summary>
    internal sealed class WardenRecord
    {
        /// <summary>Game seconds.</summary>
        public double Time;
        /// <summary>What happened.</summary>
        public WardenEvent Kind;
        /// <summary>The reactor and the bot, by name.</summary>
        public string Reactor, Bot;
        /// <summary>Details in words (the pulled percent, the reason, the objective).</summary>
        public string Detail, Why;
        /// <summary>A number: the pulled percent of a swap, the expected seconds at an end.</summary>
        public float Value;
        /// <summary>A swap's seconds left at the burn then.</summary>
        public float Seconds;
        /// <summary>A swap's seconds left by the burn measured on the rods (2.20.7's sample; NaN: none measured).</summary>
        public float Measured = float.NaN;
        /// <summary>An end with little left was covered by a swap or an early swap.</summary>
        public bool Covered;
    }

    /// <summary>A live warden as the smoke check sees it.</summary>
    internal readonly struct WardenProbe
    {
        /// <summary>The reactor, its warden and its lease.</summary>
        public readonly Item Reactor;
        /// <summary>The warden.</summary>
        public readonly Character Bot;
        /// <summary>Its lease (parked or not).</summary>
        public readonly BoardLease Lease;
        /// <summary>The objective bound to it.</summary>
        public readonly AIObjectiveFuelWatch Objective;
        /// <summary>The staged rod and the cabinet it is reserved in (null: pocket).</summary>
        public readonly Item Rod, Cabinet;
        /// <summary>The pocket rod is claimed on the carry ledger.</summary>
        public readonly bool Claimed, Recalled;
        /// <summary>Walk back, leash and fetch seconds, the best walk since the recall and when it was seen.</summary>
        public readonly float Walk, Leash, Fetch;
        /// <summary>When the best walk back was last improved (presence while recalled).</summary>
        public readonly double BestWalkAt;

        /// <summary>Builds a probe.</summary>
        public WardenProbe(Item reactor, Character bot, BoardLease lease, AIObjectiveFuelWatch objective, Item rod, Item cabinet, bool claimed, bool recalled,
            float walk, float leash, float fetch, double bestWalkAt)
        {
            Reactor = reactor;
            Bot = bot;
            Lease = lease;
            Objective = objective;
            Rod = rod;
            Cabinet = cabinet;
            Claimed = claimed;
            Recalled = recalled;
            Walk = walk;
            Leash = leash;
            Fetch = fetch;
            BestWalkAt = bestWalkAt;
        }
    }

    /// <summary>The warden's record, statistics and the smoke check's view of it (2.21.0).</summary>
    internal static partial class ReactorFuel
    {
        /// <summary>How many record lines are kept.</summary>
        private const int RecordKeep = 300;

        private static List<WardenRecord> records => Mine.records;
        private static ref int stretches => ref Mine.stretches;
        private static ref int recalls => ref Mine.recalls;
        private static ref int swapCount => ref Mine.swapCount;
        private static ref int lateSwaps => ref Mine.lateSwaps;
        private static ref int earlySwaps => ref Mine.earlySwaps;
        private static ref int dangerFallbacks => ref Mine.dangerFallbacks;
        private static ref int fallbacks => ref Mine.fallbacks;
        private static ref int reliefs => ref Mine.reliefs;
        private static ref float pulledSum => ref Mine.pulledSum;
        private static ref float holdSeconds => ref Mine.holdSeconds;
        /// <summary>The safe clock against the game: rods seen burning out with the rods and control unchanged, and those that did before their safe time.</summary>
        private static List<string> clockMisses => Mine.clockMisses;
        private static ref int clockDeaths => ref Mine.clockDeaths;
        /// <summary>A rod burning out this much before its safe time counts as a miss (the 1 Hz tick sees a death up to a second late).</summary>
        private const double ClockSlack = 2.0;

        private static void ResetWardenLog()
        {
            records.Clear();
            clockMisses.Clear();
            stretches = recalls = swapCount = lateSwaps = earlySwaps = dangerFallbacks = fallbacks = reliefs = clockDeaths = 0;
            pulledSum = holdSeconds = 0f;
        }

        /// <summary>
        /// Smoke: the safe clock against the game. Every second promises the critical rod lasts at least its safe seconds; while
        /// the rods in the reactor and its control mode stay the same, the latest such promise stands, and a rod that burns
        /// out before it (no swap, no rod added or taken out) is recorded: the clock was too optimistic for this reactor.
        /// </summary>
        private static void TrackClock(Watch watch, double now)
        {
            var v = watch.View;
            var rod = v.ClockRod;
            if (rod != null && !rod.Removed && rod.Condition <= 0f && watch.Contents == v.ClockContents && watch.Container.Inventory.Contains(rod))
            {
                clockDeaths++;
                if (v.ClockBy - now > ClockSlack && clockMisses.Count < 20)
                {
                    clockMisses.Add($"{Label(watch.Item)} 的 {rod.Name}#{rod.ID} 燒完時，「最快燒完」還說它能撐 {v.ClockBy - now:0} 秒（{(v.ClockAuto ? "自動控制" : "手動／訊號／玩家控制")}）");
                }
                v.ClockRod = null;
            }
            var critical = v.Critical;
            if (critical == null || critical.Condition <= 0f || float.IsInfinity(v.Safe))
            {
                v.ClockRod = null;
                return;
            }
            double by = now + v.Safe;
            if (critical != v.ClockRod || watch.Contents != v.ClockContents || v.Reading.Auto != v.ClockAuto)
            {
                v.ClockRod = critical;
                v.ClockBy = by;
                v.ClockContents = watch.Contents;
                v.ClockAuto = v.Reading.Auto;
            }
            else if (by > v.ClockBy) { v.ClockBy = by; }
        }

        /// <summary>For the smoke checks: critical rods seen burning out untouched this round, and those that did before their safe time.</summary>
        internal static int ClockDeaths => clockDeaths;

        /// <summary>See <see cref="ClockDeaths"/>.</summary>
        internal static IReadOnlyList<string> ClockMisses => clockMisses;

        /// <summary>Adds a record line.</summary>
        private static void Note(Watch watch, WardenEvent kind, Character bot, string detail, float value = 0f, string why = null, float seconds = 0f)
        {
            if (records.Count >= RecordKeep) { records.RemoveAt(0); }
            records.Add(new WardenRecord
            {
                Time = GameClock.Now, Kind = kind, Reactor = $"{watch.Item.Name}#{watch.Item.ID}", Bot = bot?.Name ?? "", Detail = detail ?? "", Value = value, Why = why ?? "", Seconds = seconds
            });
        }

        /// <summary>Adds a swap line, with the seconds the pulled rod had left by the burn last measured on the rods (smoke S3).</summary>
        private static void NoteSwap(Watch watch, AIObjectiveFuelWatch o, Character bot)
        {
            Note(watch, o.Early ? WardenEvent.Early : WardenEvent.Swap, bot, $"{o.PulledPercent:0.0}%", o.PulledPercent, o.EarlyWhy, o.PulledSeconds);
            if (o.Pulled != null && watch.MeasuredPoints > 0f) { records[records.Count - 1].Measured = o.PulledPercent * o.Pulled.MaxCondition / 100f / watch.MeasuredPoints; }
        }

        /// <summary>Adds an end line: the expected seconds left then, and whether a swap covered it.</summary>
        private static void NoteEnd(Watch watch, Character bot, float expected, bool covered, string why)
        {
            Note(watch, WardenEvent.End, bot, why, expected);
            records[records.Count - 1].Covered = covered;
        }

        /// <summary>For the smoke checks: the record of this round.</summary>
        internal static IReadOnlyList<WardenRecord> WardenRecords => records;

        /// <summary>For the smoke checks: every warden state with a live lease.</summary>
        internal static List<WardenProbe> LiveWardens()
        {
            var list = new List<WardenProbe>();
            foreach (var w in wardens.Values)
            {
                if (!LeaseLive(w)) { continue; }
                list.Add(new WardenProbe(w.Watch.Item, w.Lease.Bot, w.Lease, w.Objective, w.Rod, w.Cabinet, w.Claimed, w.Recalled, w.Walk, w.Leash, w.Fetch, w.BestWalkAt));
            }
            return list;
        }

        /// <summary>For the smoke checks: what the warden's plan made of a watched reactor this second (false: not watched or never assessed).</summary>
        internal static bool WardenViewOf(Item reactor, out float expected, out float safe, out bool swapOnly, out Item critical, out Item next, out string danger,
            out string blocked, out string idle, out bool published, out double fallbackAt, out double dangerAt, out double noWardenSince)
        {
            expected = safe = float.PositiveInfinity;
            swapOnly = published = false;
            critical = next = null;
            danger = blocked = idle = null;
            fallbackAt = dangerAt = double.NegativeInfinity;
            noWardenSince = double.NaN;
            if (reactor == null || !watches.TryGetValue(reactor, out var watch)) { return false; }
            var v = watch.View;
            expected = v.Expected;
            safe = v.Safe;
            swapOnly = watch.SwapOnly;
            critical = v.Critical;
            next = v.Next;
            danger = v.Danger;
            blocked = v.Blocked;
            idle = v.Idle;
            published = v.Published;
            fallbackAt = v.FallbackAt;
            dangerAt = v.DangerAt;
            noWardenSince = v.NoWardenSince;
            return true;
        }

        /// <summary>For smoke S1: the last completed burn sample of a reactor, measured and predicted, in points a second per rod, and whether the fission held steady.</summary>
        internal static bool BurnSample(Item reactor, out float measured, out float predicted, out bool steady)
        {
            measured = predicted = 0f;
            steady = false;
            if (reactor == null || !watches.TryGetValue(reactor, out var watch) || watch.MeasuredPoints <= 0f && watch.PredictedPoints <= 0f) { return false; }
            measured = watch.MeasuredPoints;
            predicted = watch.PredictedPoints;
            steady = watch.SteadySample;
            return true;
        }

        /// <summary>For smoke S8: a 2.20.7 rod job runs on this reactor now (and which).</summary>
        internal static string RodJobOn(Item reactor) => reactor != null && jobs.TryGetValue(reactor, out var job) ? $"{job.Bot.Name} {job.Objective.What}" : null;

        /// <summary>
        /// For the smoke checks and BurnWhyNot: a warden would feed this reactor this rod (structural: the warden and the
        /// board's fuel kind on, the reactor swap-only, it takes the rod, like for like on manual control, and the rod outlasts
        /// the staging round trip, so leftovers stop counting spent on swap-only subs).
        /// </summary>
        internal static bool WardenFeedsRod(Item reactor, Item rod) => reactor != null && watches.TryGetValue(reactor, out var watch) && WardenFeeds(watch, rod);

        /// <summary>See <see cref="WardenFeedsRod"/>.</summary>
        private static bool WardenFeeds(Watch watch, Item rod)
        {
            if (!Fixes || rod == null || !watch.SwapOnly || watch.Item.Submarine != Submarine.MainSub || !watch.Container.CanBeContained(rod)) { return false; }
            if (!watch.Reactor.AutoTemp)
            {
                var worn = watch.View.Critical;
                if (worn != null && System.Math.Abs(Heat(watch.Container, rod) - Heat(watch.Container, worn)) > Heat(watch.Container, worn) * LikeForLike) { return false; }
            }
            if (!Settings.Chain) { return false; }
            return BurnOf(watch, System.Math.Max(LiveRods(watch.Container).Count(), 1)).Outlasts(rod, watch.View.StageSeconds);
        }

        /// <summary>
        /// For the upkeep smoke: the most a worn rod in this reactor comes out at under the rule (%): with a warden feeding
        /// it the last-rod swap point at the burn now; otherwise 2.20.7's line, or earlier when the rod would run out within
        /// the hold safety first.
        /// </summary>
        internal static float WorstPull(Item reactor, Item rod)
        {
            if (reactor == null || rod == null) { return float.NaN; }
            if (watches.TryGetValue(reactor, out var watch) && Fixes && watch.SwapOnly && watch.Item.Submarine == Submarine.MainSub)
            {
                float burn = FuelClock.BurnNow(Exempt(reactor) ? 0f : watch.Reactor.FissionRate, Consumption(watch.Reactor));
                return rod.MaxCondition > 0f ? 100f * burn * System.Math.Max(Settings.SwapAt, Settings.LastSwapAt) / rod.MaxCondition : 0f;
            }
            return System.Math.Max(PullAt(rod.Prefab), RateOf(reactor) * HoldSafety);
        }

        /// <summary>cwp_status: the warden's numbers this round.</summary>
        private static string WardenSummary()
        {
            if (!WardenOn) { return "｜燃料留守：關閉"; }
            var live = wardens.Values.FirstOrDefault(LeaseLive);
            string now = live == null ? "沒人留守" : $"{live.Lease.Bot.Name} 留守 {live.Watch.Item.Name}（最快 {live.Watch.View.Safe:0} 秒、約 {live.Watch.View.Expected:0} 秒，栓繩 {live.Leash:0} 秒{(Parked(live) ? "，暫停中" : live.Recalled ? "，回爐邊" : "")}）";
            if (stretches + fallbacks + dangerFallbacks == 0) { return $"｜燃料留守：{now}"; }
            string pulled = swapCount > 0 ? $"、平均剩 {pulledSum / swapCount:0.0}% 時換" : "";
            return $"｜燃料留守：{now}；本回合 {stretches} 段、換 {swapCount} 次{pulled}、回爐 {recalls} 次、在爐邊等 {holdSeconds / 60f:0.#} 分鐘、" +
                $"提早換 {earlySwaps} 次、交接 {reliefs} 次、危險不留守 {dangerFallbacks} 次、沒人能留守 {fallbacks} 次、燒到 0 才換 {lateSwaps} 次";
        }
    }
}
