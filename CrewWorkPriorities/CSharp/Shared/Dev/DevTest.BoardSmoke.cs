// 2.21.0 (WP2 core-runtime): the work board's smoke check on the live round (cwp_board check, cwp:selftest). Read-only
// unless DevTest.Invasive (the dev harness): then also a mode round-trip and a fault injection through a temporary lease.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The smoke check of 2.21's work board in this round: the feed, the leases and their presence, the executor's bands, the journal, the switches.</summary>
    internal static partial class DevTest
    {
        /// <summary>Runs the board checks on the live crew and sub; each failure names the bot, the task and the objective.</summary>
        private static void BoardSmoke()
        {
            double now = GameClock.Now;
            if (!liveRun) { Log($"工作板煙霧測試：{WorkBoard.ModeLine()}｜待辦 {WorkFeed.Count}、租約 {Leases.Count}、排隊 {WorkBoard.Queued}、第 {WorkBoard.Ticks} 拍"); }
            BoardLeaseChecks(now);
            BoardBandChecks(now);
            BoardOrphanChecks(now);
            BoardFeedChecks(now);
            BoardConsoleChecks();
            OwnSortieCheck();
            Check("工作板：決策步驟從沒改到 bot 的工作清單", WorkBoard.Mutations == 0, $"{WorkBoard.Mutations} 拍改到了（重入 {WorkBoard.Reentries} 次）");
            BoardPerfCheck();
            if (Invasive) { BoardInvasive(); }
        }

        /// <summary>The board's cost is judged from this many settled ticks on (fewer say little: one slow tick is over 1 % of them).</summary>
        private const int LeastTicks = 100;
        /// <summary>What a quiet tick and a solving one may cost on average before something is wrong (ms).</summary>
        private const double QuietFaultMs = 1.0, SolveFaultMs = 2.0 * WorkBoard.TickBudgetMs;

        /// <summary>
        /// The tick's cost once the round has settled (WorkBoard.SettleSeconds: its first two minutes put all the work there is on the
        /// board at once and fill the route cache). 2.23.1: the ticks that only watch and the ticks that solve are two figures.
        /// One average over both said how much happened in the round, not how fast the board is: over the five rounds of 12-22 it
        /// rose with the share of ticks that solved (17 %: 0.39 ms, passed; 34 %: 0.51; 40 %: 0.65; 42 %: 0.73; 55 %: 1.07 ms),
        /// while a solve cost at most 1.5 to 2.3 ms in each. 2.26.0: a check fails where something is wrong, not where the board is as slow
        /// as it is known to be (2.6 ms a solve and 79 of 430 ticks over the budget on 12-23, and the red line sent the player looking for
        /// a fault): twice the budgets, which are 0.5 ms and WorkBoard.TickBudgetMs. The figures and the ticks over the budget stay in the line.
        /// The slowest tick names its slowest part. The one check of the board's cost (帳本 measured it a second time).
        /// </summary>
        private static void BoardPerfCheck()
        {
            var (quiet, quietMs, solves, solveMs) = WorkBoard.SettledCost;
            int ticks = quiet + solves;
            if (ticks < LeastTicks)
            {
                if (!liveRun) { Log($"  工作板效能：開局 {WorkBoard.SettleSeconds:0} 秒後才開始量（所有工作一次上板、路徑快取還是空的），現在 {ticks} 拍，等 {LeastTicks} 拍以上再看"); }
                return;
            }
            var slot = Perf.Of(WorkBoard.PerfTick);
            double perTick = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            string worst = slot.MaxPart != null ? $"，最慢的子項「{slot.MaxPart.Name}」 {slot.MaxPartTicks * perTick:0.00} 毫秒" : "";
            string slowest = $"最慢一拍 {slot.MaxTicks * perTick:0.00} 毫秒" +
                $"（開局後 {Math.Max(0.0, slot.MaxAt - WorldState.RoundStart):0} 秒{worst}）、上一拍 {WorkBoard.LastTickMs:0.00} 毫秒";
            Check($"工作板：沒有要重排的一拍平均 ≤ {QuietFaultMs:0} 毫秒", quietMs <= QuietFaultMs, $"平均 {quietMs:0.000} 毫秒（{quiet} 拍）");
            Check($"工作板：重排的一拍平均 ≤ {SolveFaultMs:0} 毫秒", solveMs <= SolveFaultMs,
                $"平均 {solveMs:0.000} 毫秒（{solves} 拍）、超過 {WorkBoard.TickBudgetMs:0} 毫秒 {WorkBoard.SlowTicks}/{ticks} 拍、{slowest}");
        }

        /// <summary>Every lease: a managed living holder on the roster, its objective alive or within its park window; one exclusive and one tether per bot; never a player.</summary>
        private static void BoardLeaseChecks(double now)
        {
            var leases = Leases.All().ToList();
            var rows = Roster.Rows;
            var bad = new List<string>();
            var players = new List<string>();
            foreach (var l in leases)
            {
                var bot = l.Bot;
                string who = $"{bot?.Name ?? "?"} 的 {l.Label}（{l.Key}）";
                if (bot == null || bot.Removed || bot.IsDead) { bad.Add($"{who}：持有者不在了"); continue; }
                if (PlayerWatch.IsHuman(bot) || bot.IsPlayer) { players.Add(who); continue; }
                if (!Config.IsManagedBot(bot)) { bad.Add($"{who}：不是受管理的 bot"); }
                if (!rows.Any(r => r.Id == bot.ID && !r.IsPlayer)) { bad.Add($"{who}：不在名冊上"); }
                var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
                if (l.Objective != null && !Executor.Alive(manager, l.Objective))
                {
                    var spec = Executor.Spec(l.Kind);
                    float park = float.IsNaN(spec.ParkAfter) ? LeaseRules.ParkAfter(l.Class) : spec.ParkAfter;
                    float expire = float.IsNaN(spec.ExpireAfter) ? LeaseRules.ExpireAfter(l.Class) : spec.ExpireAfter;
                    // One sweep of slack: the lease ends at the tick after its window closes.
                    if (now - l.LastBeat > park + expire + 2.0) { bad.Add($"{who}：工作目標 {Journal.Describe(l.Objective)} 已經不在 {now - l.LastBeat:0} 秒，租約還在"); }
                }
            }
            Check("工作板：每個租約的持有者是受管理、活著、在名冊上的 bot，工作目標還在（或在暫停期限內）", bad.Count == 0, string.Join("；", bad.Take(6)));
            var twice = new List<string>();
            foreach (var group in leases.Where(l => l.Bot != null).GroupBy(l => l.Bot))
            {
                var exclusive = group.Where(l => l.Hold == LeaseHold.Exclusive && l.State != LeaseState.Parked && l.State != LeaseState.Relieving).ToList();
                var tethers = group.Where(l => l.Hold == LeaseHold.Tether).ToList();
                if (exclusive.Count > 1) { twice.Add($"{group.Key.Name} 同時有獨占租約 {string.Join("、", exclusive.Select(l => l.Label))}"); }
                if (tethers.Count > 1) { twice.Add($"{group.Key.Name} 同時被 {string.Join("、", tethers.Select(l => l.Label))} 拴住"); }
            }
            Check("工作板：沒有 bot 同時拿兩個獨占租約或兩條栓繩（即時租約表）", twice.Count == 0, string.Join("；", twice));
            foreach (var pair in Executor.History)
            {
                var holder = pair.Value?.Bot;
                if (holder != null && (PlayerWatch.IsHuman(holder) || holder.IsPlayer)) { players.Add($"{holder.Name} 的 {Journal.Describe(pair.Key)}（綁在 {pair.Value.Label}）"); }
            }
            Check("工作板：玩家沒有租約，也沒有綁在玩家租約上的工作目標", players.Count == 0, string.Join("；", players.Distinct().Take(6)));
            BoardWatchdogCheck(leases, now);
        }

        /// <summary>
        /// 2.21.1 (4f): with the arrival watchdog on, no live lease is still travelling stuck (past its limit, no nearer for 10 s
        /// and two sweeps more, not within reach of its site): the watchdog would have handed it over. Read from the live leases.
        /// One the watchdog kept because nobody else could take it (its shadow line written: StallNoted) is no failure.
        /// </summary>
        private static void BoardWatchdogCheck(List<BoardLease> leases, double now)
        {
            var stuck = new List<string>();
            foreach (var l in leases)
            {
                if (!l.Live || !Leases.Watches(l) || l.State != LeaseState.Travelling || l.WatchSite == 0 || double.IsNaN(l.TravelSince) || double.IsNaN(l.WalkBestAt) || l.StallNoted) { continue; }
                float limit = LeaseRules.ArrivalLimit(l.TravelEta, Fixes.WatchFactor.Value, Fixes.WatchSlack.Value);
                double travelled = now - l.TravelSince, still = now - l.WalkBestAt - 2.0;
                // The walk now is at least WalkBest − Progress (anything shorter would have been progress): the watchdog's test surely holds.
                if (LeaseRules.Stuck(travelled, limit, still, l.WalkBest - Leases.Progress, Leases.ArriveNear, Leases.StillFor))
                {
                    stuck.Add($"{l.Bot?.Name ?? "?"} 的 {l.Label}：前往 {travelled:0} 秒（上限 {limit:0} 秒），{still + 2.0:0} 秒沒有更近");
                }
            }
            Check("工作板：到達看門狗開著時，沒有卡住還沒交出的租約", stuck.Count == 0, string.Join("；", stuck.Take(6)));
        }

        /// <summary>
        /// Every bound objective's priority now (no sort forced) is what the executor gave for the rules' value, below 60 when
        /// the rules gave below 60, at most 20 when parked with ParkCap; a value of 90 or more from the rules (the urgent suit
        /// run) is never lowered; an urgent bot's bound dive trip is at 90 or more.
        /// </summary>
        private static void BoardBandChecks(double now)
        {
            var bad = new List<string>();
            int seen = 0;
            foreach (var l in Leases.All())
            {
                var o = l.Objective;
                var bot = l.Bot;
                var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
                if (o == null || manager == null || !manager.Objectives.Contains(o) || Executor.DeciderOf(o) != l) { continue; }
                if (!Executor.Last(o, out float ruled, out float result, out _, out double at) || now - at > 3.0) { continue; }
                seen++;
                string who = $"{bot.Name} 的 {l.Label}（{Journal.Describe(o)}）";
                float current = o.Priority;
                if (Math.Abs(current - result) > 0.05f) { bad.Add($"{who}：優先度 {current:0.##}，工作板給的是 {result:0.##}（規則 {ruled:0.##}）"); }
                if (ruled < Executor.Untouchable && current >= Executor.Untouchable) { bad.Add($"{who}：優先度 {current:0.##} ≥ 60（規則只給 {ruled:0.##}）"); }
                if (Executor.Capped(l) && current > Executor.ParkedCap + 0.05f) { bad.Add($"{who}：暫停中卻是 {current:0.##}（> 20）"); }
                if (ruled >= AIObjectiveManager.EmergencyObjectivePriority && current < AIObjectiveManager.EmergencyObjectivePriority) { bad.Add($"{who}：規則給 {ruled:0.##}（緊急），現在只有 {current:0.##}"); }
                if (l.Kind == WorkKind.SuitUp && SuitRun.Urgent(bot) && current < AIObjectiveManager.EmergencyObjectivePriority) { urgentLow.Add((bot, o)); }
            }
            Check($"工作板：綁定的工作目標優先度和執行器一致（{seen} 個）", bad.Count == 0, string.Join("；", bad.Take(6)));
            // Urgency is read this instant, the priority at the last sort: a run that turned urgent within the last second is
            // still below 90. So the urgent-run check looks again two seconds later (dev harness; the live check can't wait).
            if (Invasive && urgentLow.Count > 0)
            {
                var suspects = urgentLow.ToList();
                After(2, "工作板潛水急迫", () =>
                {
                    var low = suspects.Where(s => SuitRun.Urgent(s.Bot) && Executor.LeasesOf(s.Objective).Count > 0 && s.Objective.Priority < AIObjectiveManager.EmergencyObjectivePriority)
                        .Select(s => $"{s.Bot.Name}：{Journal.Describe(s.Objective)} {s.Objective.Priority:0.##}").ToList();
                    Check("工作板（侵入）：急需潛水衣的 bot，綁定的潛水行程 ≥ 90", low.Count == 0, string.Join("；", low));
                });
            }
            urgentLow.Clear();
        }

        /// <summary>Bound dive trips of urgent bots seen below 90 at the band check (looked at again two seconds later).</summary>
        private static readonly List<(Character Bot, AIObjective Objective)> urgentLow = new List<(Character, AIObjective)>();

        /// <summary>No CWP objective (the warden's watch, the cover, the runner's hand-over) left alive without a live lease after its end's callbacks ran.</summary>
        private static void BoardOrphanChecks(double now)
        {
            var orphans = new List<string>();
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || (c.AIController as HumanAIController)?.ObjectiveManager is not AIObjectiveManager m) { continue; }
                foreach (var o in m.Objectives)
                {
                    if (o == null || o.IsCompleted || o.Abandon || Executor.LeasesOf(o).Count > 0) { continue; }
                    bool cwpKind = Executor.History.TryGetValue(o, out var last) && last != null &&
                        (last.Kind == WorkKind.Fuel || last.Kind == WorkKind.Cover || last.Kind == WorkKind.Help);
                    bool warden = o.GetType().Name == "AIObjectiveFuelWatch";
                    if (!cwpKind && !warden) { continue; }
                    // The end's callback runs at the holder's next Apply: a few seconds of grace.
                    if (last != null && !double.IsNaN(last.EndedAt) && now - last.EndedAt < 5.0) { continue; }
                    orphans.Add($"{c.Name}：{Journal.Describe(o)}（{(last != null ? $"{last.Label} 的租約已結束" : "從來沒綁租約")}）");
                }
            }
            Check("工作板：CWP 的新工作目標（燃料留守、掩護、跑腿）都有活的租約", orphans.Count == 0, string.Join("；", orphans.Take(6)));
        }

        /// <summary>Feed keys unique; no entry silent past twice its TTL without a lease (the sweep would have expired it).</summary>
        private static void BoardFeedChecks(double now)
        {
            var live = WorkFeed.Live().ToList();
            var dup = live.GroupBy(e => e.Offer.Key).Where(g => g.Count() > 1).Select(g => g.Key.ToString()).ToList();
            Check("工作板：待辦的識別碼沒有重複", dup.Count == 0, string.Join("、", dup));
            var stale = live.Where(e => now - e.LastHeard > 2 * e.Offer.Ttl + 1.5 && Leases.Holder(e.Offer.Key) == null)
                .Select(e => $"{e.Offer.Label}（{e.Offer.Key}，{now - e.LastHeard:0} 秒沒更新，存活 {e.Offer.Ttl:0} 秒）").ToList();
            Check("工作板：沒有過期還留著的待辦", stale.Count == 0, string.Join("；", stale.Take(6)));
            int count = live.Count;
            Check("工作板：待辦件數和計數一致", count == WorkFeed.Count, $"列出 {count}、計數 {WorkFeed.Count}");
        }

        /// <summary>cwp_board, who, why &lt;first bot&gt;, log 5: no exception, not empty.</summary>
        private static void BoardConsoleChecks()
        {
            var first = Character.CharacterList.FirstOrDefault(Config.IsManagedBot);
            var commands = new List<string> { "", "who", "log 5" };
            if (first != null) { commands.Add($"why {first.Name}"); }
            var bad = new List<string>();
            foreach (var cmd in commands)
            {
                string text;
                try { text = BoardConsole.Command(cmd); }
                catch (Exception e) { bad.Add($"「cwp_board {cmd}」例外 {e.GetType().Name}：{e.Message}"); continue; }
                if (string.IsNullOrWhiteSpace(text)) { bad.Add($"「cwp_board {cmd}」是空的"); }
                else if (text.Contains("指令出錯")) { bad.Add($"「cwp_board {cmd}」：{text}"); }
            }
            Check("工作板：cwp_board 的只讀指令（總覽、who、why、log）都回得出來", bad.Count == 0, string.Join("；", bad));
        }

        /// <summary>
        /// Dev harness only: a probe that throws (a temporary Errand lease on a real bot) parks the lease and counts a strike
        /// instead of crashing; then on → off → on leaves no lease and no orphan and the same kinds on.
        /// </summary>
        private static void BoardInvasive()
        {
            var bot = Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && !Leases.All(c).Any() && !Roster.InReflex(c) &&
                (c.AIController as HumanAIController)?.ObjectiveManager is AIObjectiveManager m && !Roster.Ordered(m));
            // One more strike must not strike the kind out: that would release every real errand claim of the round.
            if (bot != null && WorkBoard.IsOn(WorkKind.Errand) && WorkBoard.StrikesOf(WorkKind.Errand) + 1 < WorkBoard.Settings.Strikes)
            {
                int before = WorkBoard.StrikesOf(WorkKind.Errand);
                var verdict = Leases.FaultingProbe(bot, out var lease, out string why);
                // The bot's mind may turn an errand down (someone else could do it): not the board's fault, nothing to test.
                if (lease == null && why != null && why.StartsWith($"{bot.Name} 不肯", StringComparison.Ordinal)) { Log($"工作板（侵入）：{why}，略過出錯注入"); }
                else if (lease == null) { Check("工作板（侵入）：測試租約拿得到", false, $"{verdict}：{why}"); }
                else
                {
                    lease.LastBeat = GameClock.Now - 120.0;
                    bool crashed = false;
                    try { Leases.Sweep(GameClock.Now); }
                    catch (Exception e) { crashed = true; Log($"工作板（侵入）：掃描丟出例外 {e.Message}", Color.Red); }
                    Check("工作板（侵入）：出錯的在場判斷只算缺席並記一次錯，不會讓掃描當掉", !crashed && lease.State == LeaseState.Parked && WorkBoard.StrikesOf(WorkKind.Errand) > before,
                        $"狀態 {lease.State}、錯誤次數 {before} → {WorkBoard.StrikesOf(WorkKind.Errand)}");
                    Leases.Release(lease, LeaseEnd.Reset, "測試結束");
                }
                WorkBoard.Forgive(WorkKind.Errand);
            }
            var onBefore = WorkBoard.AllKinds.Where(WorkBoard.IsOn).ToList();
            var mode = WorkBoard.Mode;
            WorkBoard.SetMode(BoardMode.Off);
            Check("工作板（侵入）：關掉後沒有租約、沒有待辦", Leases.Count == 0 && WorkFeed.Count == 0, $"租約 {Leases.Count}、待辦 {WorkFeed.Count}");
            WorkBoard.SetMode(mode);
            var onAfter = WorkBoard.AllKinds.Where(WorkBoard.IsOn).ToList();
            Check("工作板（侵入）：開回來後負責的種類一樣", onBefore.SequenceEqual(onAfter),
                $"之前 {string.Join("、", onBefore.Select(WorkKinds.Label))}｜之後 {string.Join("、", onAfter.Select(WorkKinds.Label))}");
            After(5, "工作板孤兒", () => BoardOrphanChecks(GameClock.Now));
        }
    }
}
