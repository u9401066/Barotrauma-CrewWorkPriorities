// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §7.1). Owner after fan-out: K2 (writes the dead letters; DeadLetterOpen's
// signature is frozen: IncidentBook.Calm and K3's enemy-vessel signals read it). 2.22.4 K2: a dead letter's line also lets
// a bot under a player's order ask him (WorkBoard.OrderAsk.cs).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The board's dead letters (2.22.2 §7.1): a Life or Ship task with a clock that nobody can reach in time, named with its reason.</summary>
    internal static partial class WorkBoard
    {
        /// <summary>A dead letter's line is said again at most this often per (key, reason).</summary>
        private const double DeadLetterRepeat = 60;
        /// <summary>
        /// 2.26.0: a Ship letter younger than this (seconds) is kept and counted, but neither printed nor asked about: the crew has
        /// only just learnt of the task (12-23: red a second before the mechanic went). A life is said at once.
        /// </summary>
        private const double ShipLetterSettle = 2;
        /// <summary>Where a reason's kind ends.</summary>
        private static readonly char[] ReasonCut = { '：', '（' };

        /// <summary>One open dead letter.</summary>
        internal sealed class DeadLetter
        {
            /// <summary>The task.</summary>
            public WorkKey Key;
            /// <summary>Its label.</summary>
            public string Label = "";
            /// <summary>Its layer (Life or Ship).</summary>
            public Layer Layer;
            /// <summary>Why nobody can go.</summary>
            public string Reason = "";
            /// <summary>
            /// 2.22.10 (C0, SPEC-2.22.10 §3.7): the reason as a typed id for the spoken line (WhyWords); <see cref="Reason"/>
            /// stays the journal's detail. None until the site that writes the letter sets it (K1 board-side, the publishers theirs).
            /// </summary>
            public WhyId Why;
            /// <summary>Seconds left on its clock at the last solve.</summary>
            public float Clock;
            /// <summary>Since when it has been open.</summary>
            public double Since;
            /// <summary>2.22.2 review fix: the task's room id (0: none), so a dead letter aboard our sub can be told apart.</summary>
            public int Site;
            /// <summary>2.22.5 recheck 5 (r5b-1): a quiet letter (<see cref="QuietLetter"/>): kept and counted, but no crisis signal.</summary>
            public bool Quiet;
            /// <summary>2.22.8: the area a quiet letter is from, in its words ("查看": a survey; "庫存": a posted stock row; "損管": a breach without the alarm).</summary>
            public string Area = "";
        }

        /// <summary>
        /// 2.22.8 (integrator, ROADMAP §2.22.8 "From 2.22.7 (review)", ARCHITECTURE 2.22.8 stock ledger): one quiet dead letter posted from outside the
        /// feed (a stock row nobody can close: StockLedger's Announce rows): kept, counted and named like a survey's, no crisis.
        /// </summary>
        internal readonly struct QuietPost
        {
            /// <summary>Its key (a kind and target of the poster's own, never an offer's).</summary>
            public readonly WorkKey Key;
            /// <summary>Its label.</summary>
            public readonly string Label;
            /// <summary>Why nobody can close it.</summary>
            public readonly string Reason;
            /// <summary>The area, in words ("庫存").</summary>
            public readonly string Area;
            /// <summary>Since when it has been open (game seconds).</summary>
            public readonly double Since;

            /// <summary>Builds a post.</summary>
            public QuietPost(WorkKey key, string label, string reason, string area, double since)
            {
                Key = key;
                Label = label ?? "";
                Reason = string.IsNullOrEmpty(reason) ? "沒有人能處理" : reason;
                Area = area ?? "";
                Since = since;
            }
        }

        /// <summary>Set by App/Wiring: fills this solve's quiet posts into the list (null: none).</summary>
        internal static Action<List<QuietPost>> QuietPosts;
        /// <summary>This solve's quiet posts (reused).</summary>
        private static readonly List<QuietPost> posts = new List<QuietPost>();

        /// <summary>
        /// 2.22.5 recheck 5 (r5b-1), set by App/Wiring: a key whose dead letter is quiet (a 查看 survey with &lt;IncidentFixes
        /// survey&gt; on): it stays a dead letter (the board line, the round tally, F3's 為什麼), said once instead of every
        /// minute, and is left out of <see cref="DeadLetterOpen"/> and <see cref="DeadLetterAboard"/>, so a low-value survey
        /// nobody can take never turns into the ship's D7 crisis or holds an enemy vessel's Recovered. Its answer is the area in
        /// words; null: a loud one.
        /// </summary>
        internal static Func<WorkKey, string> QuietLetter = key => null;
        /// <summary>The open dead letters that are not quiet (r5b-1; counted after each solve).</summary>
        private static ref int loudLetters => ref Mine.loudLetters;

        /// <summary>The open dead letters by key.</summary>
        private static Dictionary<WorkKey, DeadLetter> deadLetters => Mine.deadLetters;
        /// <summary>When each (key, reason kind) was last said.</summary>
        private static Dictionary<(WorkKey, string), double> deadSaid => Mine.deadSaid;
        /// <summary>Dead letters this round by their first reason's kind.</summary>
        private static Dictionary<string, int> deadReasons => Mine.deadReasons;
        /// <summary>Keys seen as dead letters this solve (reused).</summary>
        private static HashSet<WorkKey> deadSeen => Mine.deadSeen;
        /// <summary>Keys no longer dead (reused).</summary>
        private static readonly List<WorkKey> deadGone = new List<WorkKey>();

        /// <summary>Dead letters opened this round.</summary>
        internal static int DeadCount { get => Mine.DeadCount; private set => Mine.DeadCount = value; }
        /// <summary>Of them in the Life layer.</summary>
        internal static int DeadLife { get => Mine.DeadLife; private set => Mine.DeadLife = value; }
        /// <summary>Of them in the Ship layer.</summary>
        internal static int DeadShip { get => Mine.DeadShip; private set => Mine.DeadShip = value; }
        /// <summary>Dead letters found without a reason this round (the live check: must stay 0).</summary>
        internal static int DeadWithoutReason { get => Mine.DeadWithoutReason; private set => Mine.DeadWithoutReason = value; }

        /// <summary>A Life or Ship dead letter is open now (r5b-1: quiet ones don't count; 2.22.9: deadletter retired, always).</summary>
        internal static bool DeadLetterOpen() => loudLetters > 0;

        /// <summary>
        /// 2.22.2 review fix (§19.3 Recovered: "no Life/Ship dead letter aboard our sub"): a dead letter is open whose task is
        /// in a room of a crew sub (the enemy vessel's own boarding or extraction letters don't hold its incident back).
        /// </summary>
        internal static bool DeadLetterAboard()
        {
            foreach (var d in deadLetters.Values)
            {
                if (d.Quiet) { continue; }
                if (Leases.HullOf(d.Site) is Hull hull && WorldState.IsCrewSub(hull.Submarine)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 2.22.2 review fix: an extra place of a team (a Boarding key's hand above 1) while another place of the same team is
        /// held is short-handed, not a dead letter: the work is being done. (Only Boarding keys a team by Sub, see WorkKey.)
        /// </summary>
        private static bool TeamHeld(WorkKey key)
        {
            if (key.Kind != WorkKind.Boarding) { return false; }
            foreach (var lease in Leases.Table)
            {
                if (lease != null && lease.Live && lease.Bot != null && lease.Key.Kind == key.Kind && lease.Key.Target == key.Target && lease.Key.Sub != key.Sub) { return true; }
            }
            return false;
        }

        /// <summary>The key a dead letter's line is said under: a Boarding team's places share one (one line per team, not per hand).</summary>
        private static WorkKey SaidKey(WorkKey key) => key.Kind == WorkKind.Boarding ? new WorkKey(key.Kind, key.Target, 1) : key;

        /// <summary>The open dead letters.</summary>
        internal static IReadOnlyDictionary<WorkKey, DeadLetter> DeadLetters => deadLetters;

        /// <summary>After each solve: the dead letters, the recorder's line.</summary>
        private static void Solved(ClearingPlan plan, double now)
        {
            try { FindDeadLetters(now); }
            catch (Exception e) { ModLog.Error("工作板：死信", e); }
            if (plan != null) { Record(plan, now); }
        }

        /// <summary>
        /// §7.1: every live Life or Ship offer of a kind the board decides, with a clock, without holder and without a grant
        /// this solve (also one the feed blocks) is a dead letter, with the first reason that applies. A new one is counted;
        /// its line (Key level, red) is said once per (key, reason kind) per minute, a Ship letter's first one after
        /// <see cref="ShipLetterSettle"/>.
        /// </summary>
        private static void FindDeadLetters(double now)
        {
            deadSeen.Clear();
            foreach (var entry in WorkFeed.Live())
            {
                var offer = entry.Offer;
                var key = offer.Key;
                if (entry.Dependency != null || !offer.HasClock || OpenWork.ReadOnlyNow(offer) || !IsOn(key.Kind) || Executor.Spec(key.Kind).Solver != KindSolver.Board) { continue; }
                var layer = layers.TryGetValue(key, out var l) ? l : offer.Class == WorkClass.Life ? Layer.Life : offer.Class == WorkClass.Ship ? Layer.Ship : Layer.Rest;
                if (layer == Layer.Rest || LastGrants.ContainsKey(key) || Leases.Holder(key)?.Bot != null || TeamHeld(key)) { continue; }
                string reason = DeadReason(entry, out var why);
                deadSeen.Add(key);
                if (!deadLetters.TryGetValue(key, out var d))
                {
                    d = new DeadLetter { Key = key, Since = now };
                    deadLetters[key] = d;
                    DeadCount++;
                    if (layer == Layer.Life) { DeadLife++; } else { DeadShip++; }
                    string first = ReasonKind(reason);
                    deadReasons[first] = deadReasons.TryGetValue(first, out int n) ? n + 1 : 1;
                    if (string.IsNullOrEmpty(reason)) { DeadWithoutReason++; }
                }
                d.Label = offer.Label;
                d.Layer = layer;
                d.Reason = reason;
                d.Why = why;
                d.Clock = offer.Clock;
                d.Site = offer.SiteHull;
                string area = QuietLetter(key);
                d.Quiet = area != null;
                d.Area = area ?? "";
                if (layer == Layer.Ship && now - d.Since < ShipLetterSettle)
                {
                    // A quiet second has no solve, and this is asked after a solve only: without a time of its own the line, and the
                    // question to the player whose order holds the only hand, waited for solvemax.
                    timerDue = Math.Min(timerDue, d.Since + ShipLetterSettle);
                    continue;
                }
                var said = (SaidKey(key), ReasonKind(reason));
                if (deadSaid.TryGetValue(said, out double at) && (d.Quiet || now - at < DeadLetterRepeat)) { continue; }
                deadSaid[said] = now;
                if (d.Quiet) { Log.Key(LogArea.Board, $"[CWP {Journal.Board}] 剩 {Math.Max(0f, offer.Clock):0} 秒，沒人能去：{offer.Label}：{reason}（{d.Area}，不算危機）", Color.Orange); }
                else { Log.Key(LogArea.Board, $"[CWP {Journal.Board}] 剩 {Math.Max(0f, offer.Clock):0} 秒，沒人能去：{offer.Label}：{reason}", Color.Red); }
                // 2.22.4 K2 (<MachineFixes orderask>): when the only hands are under a player's order, one of them asks him.
                AskOrdered(offer, now);
            }
            PostQuiet(now);
            deadGone.Clear();
            foreach (var k in deadLetters.Keys) { if (!deadSeen.Contains(k)) { deadGone.Add(k); } }
            foreach (var k in deadGone) { deadLetters.Remove(k); }
            loudLetters = 0;
            foreach (var d in deadLetters.Values) { if (!d.Quiet) { loudLetters++; } }
        }

        /// <summary>
        /// 2.22.8: the quiet posts (<see cref="QuietPosts"/>) as quiet dead letters: a new one is counted and said once (orange, Key
        /// level); it stays while posted. No clock, no site, never loud.
        /// </summary>
        private static void PostQuiet(double now)
        {
            if (QuietPosts == null) { return; }
            posts.Clear();
            try { QuietPosts(posts); }
            catch (Exception e)
            {
                ModLog.Error("工作板：安靜死信", e);
                return;
            }
            foreach (var p in posts)
            {
                if (p.Key.IsEmpty || !deadSeen.Add(p.Key)) { continue; }
                if (!deadLetters.TryGetValue(p.Key, out var d))
                {
                    d = new DeadLetter { Key = p.Key, Since = double.IsNaN(p.Since) ? now : p.Since };
                    deadLetters[p.Key] = d;
                    DeadCount++;
                    string first = ReasonKind(p.Reason);
                    deadReasons[first] = deadReasons.TryGetValue(first, out int n) ? n + 1 : 1;
                    Log.Key(LogArea.Board, $"[CWP {Journal.Board}] 沒人能處理：{p.Label}：{p.Reason}（{p.Area}，不算危機）", Color.Orange);
                }
                d.Label = p.Label;
                d.Layer = Layer.Rest;
                d.Reason = p.Reason;
                d.Why = WhyOfWords(p.Reason);
                d.Clock = float.PositiveInfinity;
                d.Site = 0;
                d.Quiet = true;
                d.Area = p.Area;
            }
        }

        /// <summary>A reason's kind: its words before the first "：" or "（" (the round's tally and the repeat limit).</summary>
        private static string ReasonKind(string reason)
        {
            if (string.IsNullOrEmpty(reason)) { return "?"; }
            int cut = reason.IndexOfAny(ReasonCut);
            return cut > 0 ? reason.Substring(0, cut) : reason;
        }

        /// <summary>
        /// §7.1's reasons, the first that applies: blocked on the feed (its reason); nobody passes the free test; a hard rule
        /// (stay inside, crushing pressure); every feasible bot went to more important work; the caps; too late; no way.
        /// 2.22.10 (§3.7): <paramref name="why"/> is the same reason as a typed id for the spoken line (never None: Other when
        /// the words are not the board's own; too late reads as Unreachable, APPROX A-10.9).
        /// </summary>
        private static string DeadReason(FeedEntry entry, out WhyId why)
        {
            var offer = entry.Offer;
            var key = offer.Key;
            if (entry.State == FeedState.Blocked)
            {
                string blockedWhy = string.IsNullOrEmpty(entry.Why) ? "工作被擋住" : entry.Why;
                why = entry.ReasonId != WhyId.None ? entry.ReasonId : WhyOfWords(blockedWhy);
                return blockedWhy;
            }
            // 2.22.9 (§3.10): a budget dropped its grant this solve.
            if (BudgetReason(key) is string budget)
            {
                why = WhyId.Rule;
                return budget;
            }
            int free = passed.TryGetValue(key, out int p) ? p : -1;
            if (free == 0)
            {
                why = WhyId.Busy;
                return NobodyFree;
            }
            int feasible = 0, late = 0, risky = 0, noWay = 0;
            bool riskLost = false;
            var closest = new CellTerms { Total = float.NegativeInfinity };
            string hard = null, term = "", other = null;
            float best = float.PositiveInfinity;
            foreach (var pair in cells)
            {
                if (!pair.Key.Item2.Equals(key)) { continue; }
                var cell = pair.Value;
                if (appraisals.TryGetValue(pair.Key, out var a) && !float.IsNaN(a.Seconds)) { best = Math.Min(best, a.Seconds); }
                string block = cell.Block;
                if (block == null && !float.IsNegativeInfinity(cell.Total))
                {
                    feasible++;
                    // 2.22.10 recheck 3 (r3a-1): the bot's own risk tipped the cell (without it the cell was worth doing).
                    if (cell.Risk > 0f && cell.Total < 0f && cell.Total + cell.Risk >= 0f) { riskLost = true; }
                    if (cell.Total > closest.Total) { closest = cell; }
                }
                else if (block == HazardMap.BarredOutside || block == HazardMap.Crushing) { hard ??= block; }
                else if (block == Value.TooLate) { late++; }
                else if (block == Value.NoWay) { noWay++; }
                else if (block != null && block.StartsWith("太危險", StringComparison.Ordinal))
                {
                    risky++;
                    if (term.Length == 0) { term = cell.Parts.Worst(); }
                }
                else { other ??= block; }
            }
            if (hard != null)
            {
                why = hard == HazardMap.Crushing ? WhyId.NoGear : WhyId.StayInside;
                return hard == HazardMap.Crushing ? "水壓致死，沒人有潛水衣" : hard;
            }
            if (feasible > 0) { return Committed(riskLost, closest, out why); }
            if (risky > 0 && risky >= late)
            {
                why = WhyId.Danger;
                return $"太危險：{(term.Length > 0 ? term : "自身風險")}，{risky} 人都一樣";
            }
            float d = StakeOf(offer).WorkSeconds;
            if (late > 0 || (!float.IsInfinity(best) && offer.Clock < best + d))
            {
                why = WhyId.Unreachable;
                return $"來不及：最快 {(float.IsInfinity(best) ? 0f : best):0} 秒到、要做 {d:0} 秒";
            }
            if (noWay > 0)
            {
                why = WhyId.Unreachable;
                return "到不了：沒有路";
            }
            if (other != null)
            {
                why = WhyOfWords(other);
                return other;
            }
            why = WhyId.Nobody;
            return free < 0 ? "沒有人出價" : "沒有人能做";
        }

        /// <summary>The round's dead-letter words for the report ("" when none).</summary>
        internal static string DeadLetterSummary()
        {
            if (DeadCount == 0) { return ""; }
            string top = "";
            int most = 0;
            foreach (var pair in deadReasons) { if (pair.Value > most) { most = pair.Value; top = pair.Key; } }
            return $"死信 {DeadCount}（人命 {DeadLife}、船 {DeadShip}）｜最常見原因：{top} {most} 次";
        }
    }
}
