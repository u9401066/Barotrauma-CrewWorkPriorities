// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §3.5). The shadow appraisal of the owners' picks: every Leases.Request from an owner
// (a feature that still picks its own bot) is compared, read-only, with the cost model's best bot for that offer (the same
// appraisal and cell the board's solve uses, without a global solve). A difference is a Detail line; the round report counts
// agreements and differences per owner: the evidence for each later migration. <BoardFixes shadowappraise>.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The shadow appraisal of the owners' picks (2.22.2 §3.5).</summary>
    internal static partial class WorkBoard
    {
        /// <summary>One (bot, key) is compared at most this often (an owner asks again every tick for the same pick).</summary>
        private const double ShadowGap = 30;
        /// <summary>Two cells closer than this share of the larger are the same pick.</summary>
        private const float ShadowTie = 0.05f;

        /// <summary>When each (bot, key) was last compared.</summary>
        private static readonly Dictionary<(int, WorkKey), double> shadowAt = new Dictionary<(int, WorkKey), double>();
        /// <summary>Per owner (the offer's source): agreements and differences this round.</summary>
        private static readonly Dictionary<string, (int Same, int Differ)> shadowBySource = new Dictionary<string, (int, int)>();
        /// <summary>The bots compared (the owner's pick first) and their appraisals (reused).</summary>
        private static readonly List<Character> shadowBots = new List<Character>();
        private static readonly List<Appraisal> shadowAppraisals = new List<Appraisal>();
        private static readonly List<CellTerms> shadowCells = new List<CellTerms>();
        /// <summary>A comparison is running (no re-entry through a spec callback).</summary>
        private static bool shadowing;

        /// <summary>Owners' picks that matched the board's best this round.</summary>
        internal static int ShadowSame { get; private set; }
        /// <summary>Owners' picks that differed this round.</summary>
        internal static int ShadowDiffer { get; private set; }

        /// <summary>
        /// The hook in Leases.Request (§3.5): compares the owner's <paramref name="bot"/> for <paramref name="offer"/> with the
        /// best cell of every bot that passes the owner's free test. Read-only: nothing is granted, struck or remembered but
        /// the counts and the time of the comparison. Not for a heartbeat (the bot already holds it), a player or a pinned offer.
        /// </summary>
        internal static void ShadowAppraise(Character bot, in WorkOffer offer, in FreeNeed need)
        {
            if (!Fixes.ShadowAppraise.On || !Active || shadowing || bot == null || bot.IsPlayer || offer.Key.IsEmpty || offer.PinnedTo != 0) { return; }
            if (!(Fixes.Lives.On || Fixes.Layers.On || Fixes.Risk.On)) { return; }
            double now = Timing.TotalTime;
            var k = (bot.ID, offer.Key);
            if (shadowAt.TryGetValue(k, out double at) && now - at < ShadowGap) { return; }
            shadowAt[k] = now;
            if (Leases.Holder(offer.Key)?.Bot == bot) { return; }
            shadowing = true;
            try { Compare(bot, offer, need); }
            catch (Exception e) { ModLog.Error("工作板：派工比對", e); }
            finally { shadowing = false; }
        }

        /// <summary>The comparison itself: the cells of the owner's pick and of every free bot, the best against the pick.</summary>
        private static void Compare(Character bot, in WorkOffer offer, in FreeNeed need)
        {
            var spec = Executor.Spec(offer.Key.Kind);
            var stake = Stakes.Resolve(offer, HazardMap.Aboard());
            shadowBots.Clear();
            shadowAppraisals.Clear();
            shadowBots.Add(bot);
            foreach (var b in Roster.Bots)
            {
                if (b != bot && Roster.WhyNot(b, need) == null) { shadowBots.Add(b); }
            }
            var neutrals = new float[shadowBots.Count];
            for (int i = 0; i < shadowBots.Count; i++)
            {
                var b = shadowBots[i];
                float seconds;
                try { seconds = spec.Cost != null ? spec.Cost(b, offer) : SiteSeconds(b, offer); }
                catch (Exception) { seconds = float.PositiveInfinity; }
                if (!TryAppraise(b, offer, spec, stake, seconds, out var a, strike: false)) { a = Appraisal.Blocked(Value.NoWay); }
                shadowAppraisals.Add(a);
                neutrals[i] = ClearingHouse.NeutralBid(offer, a.Seconds);
            }
            Layer layer;
            if (Fixes.Lives.On) { layer = ClearingHouse.CellsOf(offer, stake, shadowAppraisals, Lost(offer), Weights.Default, shadowCells); }
            else
            {
                layer = stake.Layer;
                shadowCells.Clear();
                for (int i = 0; i < shadowAppraisals.Count; i++) { shadowCells.Add(BaseCell(offer, stake, shadowAppraisals[i], neutrals[i])); }
            }
            int best = -1;
            for (int i = 0; i < shadowCells.Count; i++)
            {
                var c = shadowCells[i];
                if (c.Block != null || float.IsNegativeInfinity(c.Total)) { continue; }
                if (best < 0 || c.Total > shadowCells[best].Total) { best = i; }
            }
            var mine = shadowCells[0];
            bool same = best <= 0 || (mine.Block == null && shadowCells[best].Total - mine.Total <= ShadowTie * Math.Max(Math.Abs(shadowCells[best].Total), Math.Abs(mine.Total)));
            string source = string.IsNullOrEmpty(offer.Source) ? WorkKinds.Label(offer.Key.Kind) : offer.Source;
            var counts = shadowBySource.TryGetValue(source, out var was) ? was : (Same: 0, Differ: 0);
            if (same)
            {
                ShadowSame++;
                shadowBySource[source] = (counts.Same + 1, counts.Differ);
                return;
            }
            ShadowDiffer++;
            shadowBySource[source] = (counts.Same, counts.Differ + 1);
            string unit = layer == Layer.Rest || !Fixes.Lives.On ? "分" : "條命";
            var other = shadowBots[best];
            var top = shadowCells[best];
            string label = offer.Label;
            string why = ShadowWhy(bot, mine, shadowAppraisals[0], shadowAppraisals[best]);
            Log.Detail(LogArea.Board, () =>
                $"[CWP {Journal.Board}] 派工比對：{source} 派 {bot.Name} 去 {label}；工作板會派 {other.Name}（{Amount(top.Total)} 對 {(mine.Block != null ? "不行" : Amount(mine.Total))} {unit}：{why}）");
        }

        /// <summary>Why the owner's pick is worse, in words: its block, its own risk, or its later arrival.</summary>
        private static string ShadowWhy(Character bot, in CellTerms mine, in Appraisal a, in Appraisal best)
        {
            if (mine.Block != null) { return $"{bot.Name} {mine.Block}"; }
            if (mine.Risk > 0f) { return $"{bot.Name} 自身風險 {mine.Risk:0.00} {mine.Parts.Worst()}"; }
            if (mine.Opp > 0f) { return $"{bot.Name} 離崗 {mine.Opp:0.00}"; }
            return $"{bot.Name} 晚 {Math.Max(0f, a.Seconds - best.Seconds):0} 秒到";
        }

        /// <summary>A cell's total in words (two decimals below one: lives).</summary>
        private static string Amount(float v) => Math.Abs(v) >= 1f ? v.ToString("0") : v.ToString("0.00");

        /// <summary>The round line's text: "派工比對（舊路徑對工作板）：一致 N、不一致 M（最常見：source K 次）" ("" when nothing was compared).</summary>
        internal static string ShadowSummary()
        {
            if (ShadowSame + ShadowDiffer == 0) { return ""; }
            string top = "";
            int most = 0;
            foreach (var pair in shadowBySource) { if (pair.Value.Differ > most) { most = pair.Value.Differ; top = pair.Key; } }
            return $"派工比對（舊路徑對工作板）：一致 {ShadowSame}、不一致 {ShadowDiffer}{(most > 0 ? $"（最常見：{top} {most} 次）" : "")}";
        }

        /// <summary>Forgets the comparisons (round start).</summary>
        private static void ResetShadow()
        {
            shadowAt.Clear();
            shadowBySource.Clear();
            shadowBots.Clear();
            shadowAppraisals.Clear();
            shadowCells.Clear();
            shadowing = false;
            ShadowSame = ShadowDiffer = 0;
        }
    }
}
