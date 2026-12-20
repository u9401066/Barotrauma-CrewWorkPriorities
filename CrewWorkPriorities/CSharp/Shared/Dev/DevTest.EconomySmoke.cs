// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §15.1 item 9). Owner after fan-out: K2. Called by LiveCheck's group "工作板經濟"
// (DevTest.LiveCheck.cs, integrator). Smoke and edge checks on this round's real state, read-only, only failures print; no
// logic mirrored from the code under test. Other smoke files of K2 are called from here.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "工作板經濟" (2.22.2, K2).</summary>
    internal static partial class DevTest
    {
        /// <summary>The path cache may differ from a fresh vanilla search by this share (§15.3) or this many seconds (a short walk).</summary>
        private const float PathTolerance = 0.25f, PathSlack = 2f;
        /// <summary>Bots whose walk is compared with a fresh search (one vanilla search each).</summary>
        private const int PathSamples = 3;

        /// <summary>
        /// The group "工作板經濟" (§15.3 in game): the layer order of the last solve, no grant over its risk cap, the path
        /// cache against vanilla, every dead letter with its reason and a working why, the helm's hand-overs. A part with
        /// nothing to look at this round checks nothing (沒對象).
        /// </summary>
        private static void EconomySmoke()
        {
            LayerOrderSmoke();
            RiskCapSmoke();
            PathCacheSmoke();
            DeadLetterSmoke();
            PostStakesSmoke();
            var (changes, quick) = HelmWatch.Churn;
            if (changes > 0) { Check("掌舵：沒有一分鐘內沒理由的換手", quick == 0, $"換手 {changes} 次、一分鐘內沒理由 {quick} 次"); }
        }

        /// <summary>
        /// Layer order (§5): a Life or Ship task of the last solve left without anyone, while a bot with a feasible, positive
        /// cell for it was newly given work of a later layer (not a tether, not a holder kept on its task), breaks it.
        /// </summary>
        private static void LayerOrderSmoke()
        {
            var layers = WorkBoard.LastLayers;
            var given = WorkBoard.LastGrantLayers;
            if (given.Count == 0 || !layers.Values.Any(l => l != Layer.Rest)) { return; }
            var broken = new List<string>();
            foreach (var pair in WorkBoard.LastCells)
            {
                var key = pair.Key.Item2;
                var cell = pair.Value;
                if (!layers.TryGetValue(key, out var layer) || layer == Layer.Rest || cell.Block != null || cell.Total <= 0f) { continue; }
                if (WorkBoard.LastGrants.ContainsKey(key) || Leases.Holder(key) != null) { continue; }
                foreach (var g in WorkBoard.LastGrants.Values)
                {
                    if (g.MemberId != pair.Key.Item1 || g.Reason == "繼續做" || WorkKinds.HoldOf(g.Key.Kind) == LeaseHold.Tether) { continue; }
                    if (given.TryGetValue(g.Key, out var lower) && lower > layer) { broken.Add($"{Journal.NameOf(g.MemberId)}：{g.Key}（{lower}）而 {key}（{layer}）沒人"); }
                }
            }
            Check("分層：人命和船的工作不會因為下一層的工作沒人做", broken.Count == 0, Few(broken));
        }

        /// <summary>Risk caps (§4.4): every grant of the last solve has a feasible cell whose risk is within its class's cap.</summary>
        private static void RiskCapSmoke()
        {
            if (!Fixes.Lives.On || !Fixes.Risk.On || WorkBoard.LastGrants.Count == 0) { return; }
            var over = new List<string>();
            int seen = 0;
            foreach (var g in WorkBoard.LastGrants.Values)
            {
                if (!WorkBoard.LastCells.TryGetValue((g.MemberId, g.Key), out var cell) || !WorkFeed.TryGet(g.Key, out var entry)) { continue; }
                seen++;
                WorkBoard.LastStakes.TryGetValue(g.Key, out var stake);
                float cap = Risk.Cap(entry.Offer.Class, stake.Lives * stake.Q * cell.PNow, Weights.Default);
                if (cell.Block != null) { over.Add($"{Journal.NameOf(g.MemberId)} {entry.Offer.Label}：格子不可行（{cell.Block}）卻派了"); }
                else if (cell.Risk > cap + 1e-4f) { over.Add($"{Journal.NameOf(g.MemberId)} {entry.Offer.Label}：風險 {cell.Risk:0.000} 超過上限 {cap:0.000}"); }
            }
            if (seen > 0) { Check("風險上限：沒有派超過上限的工作", over.Count == 0, Few(over)); }
        }

        /// <summary>Path cache (§6): for a few bots, the cached walk to their lease's room against one fresh vanilla search.</summary>
        private static void PathCacheSmoke()
        {
            if (!Fixes.Paths.On) { return; }
            var off = new List<string>();
            int compared = 0;
            foreach (var lease in Leases.Table)
            {
                if (compared >= PathSamples) { break; }
                var bot = lease.Bot;
                if (bot == null || bot.IsPlayer || !WorkFeed.TryGet(lease.Key, out var entry)) { continue; }
                var site = Leases.HullOf(entry.Offer.SiteHull);
                if (site == null || site == bot.CurrentHull || !PathCache.Verify(bot, site, out float cached, out float fresh)) { continue; }
                compared++;
                if (Math.Abs(cached - fresh) > Math.Max(PathTolerance * fresh, PathSlack)) { off.Add($"{bot.Name} → {site.DisplayName}：快取 {cached:0.0} 秒、原版 {fresh:0.0} 秒"); }
            }
            if (compared > 0) { Check("路徑快取：和原版路徑相差不到 25%", off.Count == 0, Few(off)); }
        }

        /// <summary>Dead letters (§7.1, §7.3): each has a reason, and cwp_board why on its key names it.</summary>
        private static void DeadLetterSmoke()
        {
            if (!Fixes.DeadLetter.On) { return; }
            var open = WorkBoard.DeadLetters.Values.ToList();
            if (open.Count == 0 && WorkBoard.DeadCount == 0) { return; }
            Check("死信：每一封都有原因", WorkBoard.DeadWithoutReason == 0 && open.All(d => !string.IsNullOrEmpty(d.Reason)),
                $"本回合 {WorkBoard.DeadCount} 封、沒有原因 {WorkBoard.DeadWithoutReason} 封");
            var silent = new List<string>();
            foreach (var d in open)
            {
                string text = BoardConsole.Command($"why {d.Key}");
                if (text == null || !text.Contains(d.Reason)) { silent.Add($"{d.Label}（{d.Key}）"); }
            }
            if (open.Count > 0) { Check("死信：cwp_board why 說得出原因", silent.Count == 0, Few(silent)); }
        }

        /// <summary>
        /// 2.22.9 C0 (moved from the deleted DevTest.OldPathSmoke, 2.22.4 K4): while the post stakes decide (Combat), every live
        /// Gun and Helm offer published since they started states a Ship stake with a clock.
        /// </summary>
        private static void PostStakesSmoke()
        {
            double since = Gunnery.PostStakesSince;
            if (!Gunnery.PostStakesOn || double.IsNaN(since)) { return; }
            foreach (var entry in WorkFeed.Live())
            {
                var o = entry.Offer;
                // Published before the stakes started (a Gun offer lives two updates): not judged.
                // 2.22.4 recheck (r2b-1): the second gunner (Gun sub 1) is a standby hand and stays Rest.
                if ((o.Key.Kind != WorkKind.Gun && o.Key.Kind != WorkKind.Helm) || (o.Key.Kind == WorkKind.Gun && o.Key.Sub != 0) || entry.LastHeard <= since) { continue; }
                Check($"戰鬥崗位份量：{o.Label} 在全船層、有時鐘", o.Stake.Explicit && o.Stake.Layer == Layer.Ship && o.HasClock,
                    $"{o.Stake.Layer}、{(o.HasClock ? $"{o.Clock:0} 秒" : "沒時鐘")}");
            }
        }
    }
}
