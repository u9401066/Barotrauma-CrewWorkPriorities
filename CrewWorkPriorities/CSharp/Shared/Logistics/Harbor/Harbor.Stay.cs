using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 停靠摘要 (summary, SPEC §8.4). One stay is the time the sub is joined to our station. Its console line: "[CWP 母港]
    /// 停靠 12 分｜值班 Brady｜做完：修理 7、哨站氧氣瓶 +4、多的搬去哨站 12｜還缺：…｜要你決定：…｜玩家要求 3 件處理中". It
    /// prints once when the home loop first counts as docked in a stay (then only "還缺" and "要你決定", and only when either
    /// says something); the home loop prints it when the crew rests and on cwp_home, the players' requests on "!狀態".
    /// Once per stay the watch (else a crew member at home) says the "還缺" part on the radio. "還缺" is what nobody can
    /// fill from home: the stock targets' stuck gaps and the station spares the sub can't give; "要你決定" what only a
    /// player can: spent fuel rods with no recycle path, spent tanks waiting in the station for a shelf it doesn't have.
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>One stay at our station.</summary>
        private sealed class Stay
        {
            /// <summary>Joined now.</summary>
            public bool On;
            /// <summary>Game seconds at the docking.</summary>
            public double Since;
            /// <summary>Overhauls finished before this stay.</summary>
            public int OverhaulMark;
            /// <summary>Home jobs done before this stay: the stock targets' (moves, draws, crafts) and the players' requests' loads.</summary>
            public int StockMark, RequestMark;
            /// <summary>What was carried over to the station and what came aboard this stay, by name.</summary>
            public readonly Dictionary<string, int> Over = new Dictionary<string, int>(), Aboard = new Dictionary<string, int>();
            /// <summary>Loose station items put away.</summary>
            public int Tidied;
            /// <summary>The docked line was printed; the radio sentence was said; 2.26.2: the balance's table was made once (what is short is known).</summary>
            public bool Printed, Said, Counted;
            /// <summary>2.27.0: a load takes something over that a player once put into its cabinet.</summary>
            public bool TookPlaced;
            /// <summary>What both sides lack, as it was told (row and state), and rows whose shortage had no answer.</summary>
            public readonly HashSet<(string, RowState)> Told = new HashSet<(string, RowState)>();
            public readonly HashSet<string> Unsaid = new HashSet<string>();
        }

        /// <summary>The stay now (On false: not docked at home).</summary>
        private static ref Stay stay => ref Mine.stay;
        /// <summary>The gaps read for the summary (the sub's and the station's).</summary>
        private static readonly List<StockGap> summaryGaps = new List<StockGap>();

        /// <summary>2.26.2: what the station lacks is known for this stay: the docking report waits for it (it was given up to 15 s before the first table).</summary>
        internal static bool Counted => !stay.On || stay.Counted;

        /// <summary>Once a second: a stay starts at the docking and ends at the undocking.</summary>
        private static void StepStay(double now)
        {
            bool joined = HomeScope.Joined && HomeScope.Station != null;
            if (joined && !stay.On)
            {
                stay = new Stay
                {
                    On = true, Since = now, OverhaulMark = Upkeep.Overhauled,
                    StockMark = HomeJobs.DoneBy(Audit.Mechanism.Stock), RequestMark = HomeJobs.DoneBy(Audit.Mechanism.Request),
                };
                NewTable(now);
            }
            else if (!joined && stay.On)
            {
                stay = new Stay();
                NewTable(now);
            }
        }

        /// <summary>Once per stay, when the loop is docked and the table is made: the docked line.</summary>
        private static void SayStay(bool docked)
        {
            if (!docked || !stay.On || stay.Printed || !Fixes.DockSummary.On) { return; }
            stay.Printed = true;
            string line = SummaryLine(full: false);
            if (line.Length > 0) { CrewWorkPriorities.Log.Line(line, Color.LightBlue); }
            SayMissing();
        }

        /// <summary>A stay begins or ends: both sides are looked at anew, at once when the loop is docked, and what crossed before may cross again.</summary>
        private static void NewTable(double now)
        {
            table.Clear();
            crossed.Clear();
            flowSaid = "";
            // Due from now on, with no first wait (Cadence: a timer at 0 first waits a part of its step): with the machines and people not looked
            // at yet, the station's only spare suits went aboard. A hair before now: a stay may begin at second 0.
            look = new HomeLook();
            nextLook = nextBalance = now - 0.001;
        }

        /// <summary>What a carry put in: counted for this stay's summary; what crossed the dock stays there for the stay.</summary>
        private static void CountDone(Carry carry, IReadOnlyCollection<Item> stored)
        {
            if (carry.Task == HomeTask.Tidy)
            {
                stay.Tidied += stored.Count;
                return;
            }
            var into = carry.To == HomePlace.Station ? stay.Over : stay.Aboard;
            foreach (var item in stored)
            {
                crossed.Add(item);
                into[item.Name] = into.GetValueOrDefault(item.Name) + 1;
            }
        }

        /// <summary>
        /// The summary line; "" when not docked at home. <paramref name="full"/> false: only "還缺" and "要你決定" ("" when
        /// both are empty: nothing to say at the docking).
        /// </summary>
        private static string SummaryLine(bool full)
        {
            if (!stay.On || HomeScope.Station == null) { return ""; }
            // At the docking the household's rows (要你決定) name the station's own spares.
            string missing = Missing(spares: full || !Household.Shown);
            string decide = Decide(full);
            string buy = BuyWords();
            var parts = new List<string> { $"[CWP 母港] 停靠 {Math.Max(0, (GameClock.Now - stay.Since) / 60):0} 分" };
            if (full)
            {
                parts.Add($"值班 {ShipWatch.Watcher?.Name ?? "沒有"}");
                string done = Done();
                parts.Add($"做完：{(done.Length > 0 ? done : "還沒有")}");
            }
            else if (missing.Length == 0 && decide.Length == 0 && buy.Length == 0) { return ""; }
            if (missing.Length > 0 || full) { parts.Add($"還缺：{(missing.Length > 0 ? missing : "沒有")}"); }
            if (decide.Length > 0) { parts.Add($"要你決定：{decide}"); }
            if (buy.Length > 0) { parts.Add($"建議購買：{buy}"); }
            if (full && BalanceWords() is string flow && flow.Length > 0) { parts.Add(flow); }
            if (full && PlayerRequests.Open > 0) { parts.Add($"玩家要求 {PlayerRequests.Open} 件處理中"); }
            if (full) { parts.Add($"待辦：{HomeBacklog.Words()}"); }
            return string.Join("｜", parts);
        }

        /// <summary>
        /// "修理 7、搬去哨站 氧氣罐 4 醫用酒精 6、搬上船 鐵 19、哨站收納 3、補庫存 5 趟、送給玩家 2 趟" (only what happened this
        /// stay; the last two are the home jobs that ended Done, HomeJobs.DoneBy).
        /// </summary>
        private static string Done()
        {
            var words = new List<string>();
            int repaired = Upkeep.Overhauled - stay.OverhaulMark;
            if (repaired > 0) { words.Add($"修理 {repaired}"); }
            if (stay.Over.Count > 0) { words.Add($"搬去哨站 {MostOf(stay.Over)}"); }
            if (stay.Aboard.Count > 0) { words.Add($"搬上船 {MostOf(stay.Aboard)}"); }
            if (stay.Tidied > 0) { words.Add($"哨站收納 {stay.Tidied}"); }
            int stocked = HomeJobs.DoneBy(Audit.Mechanism.Stock) - stay.StockMark;
            if (stocked > 0) { words.Add($"補庫存 {stocked} 趟"); }
            int delivered = HomeJobs.DoneBy(Audit.Mechanism.Request) - stay.RequestMark;
            if (delivered > 0) { words.Add($"送給玩家 {delivered} 趟"); }
            return string.Join("、", words);
        }

        /// <summary>The most carried kinds: "氧氣罐 4 醫用酒精 6 等 7 種".</summary>
        private static string MostOf(Dictionary<string, int> what) =>
            string.Join(" ", what.OrderByDescending(p => p.Value).Take(NamedAtMost).Select(p => $"{p.Key} {p.Value}")) + (what.Count > NamedAtMost ? $" 等 {what.Count} 種" : "");

        /// <summary>What home can't fill: the stuck stock gaps (both sides) and, with <paramref name="spares"/>, the station's own that the sub can't give.</summary>
        private static string Missing(bool spares = true)
        {
            var words = new List<string>();
            StuckGaps(words);
            foreach (var line in SpareLines.Where(l => spares && l.Stuck.Length > 0)) { words.Add($"哨站{line.Name} {line.Have}/{line.Target}（{line.Stuck}）"); }
            return string.Join("、", words.Distinct().Take(6));
        }

        /// <summary>
        /// The station's stock gaps without those of its machines' air and fuel, while the balance has a line for these
        /// (<see cref="SpareLines"/>): the reports named the same shortage twice.
        /// </summary>
        internal static void StationGaps(List<StockGap> into)
        {
            StockTargets.Gaps(HomeSide.Station, into);
            foreach (var line in SpareLines)
            {
                var kind = line.Oxygen ? StockKind.O2Tanks : StockKind.ReactorFuel;
                into.RemoveAll(g => g.Target.Side == HomeSide.Station && g.Target.Kind == kind && g.Target.Variant.Length == 0);
            }
        }

        /// <summary>The stock targets home can't fill, both sides ("潛水衣 6/9", or with what is lacking).</summary>
        private static void StuckGaps(List<string> words)
        {
            summaryGaps.Clear();
            StockTargets.Gaps(HomeSide.Sub, summaryGaps);
            StationGaps(summaryGaps);
            foreach (var g in summaryGaps.Where(g => g.Stuck))
            {
                string label = g.Target.Label.Length > 0 ? g.Target.Label : g.Target.Kind.ToString();
                words.Add(g.Lack.Length > 0 ? $"{label}（{g.Lack}）" : $"{label} {g.Have}/{g.Want}");
            }
        }

        /// <summary>Scratch: the purchase list's lines for the summary.</summary>
        private static List<string> buyLines => Mine.buyLines;

        /// <summary>
        /// 2.22.7 K1 (SPEC-2.22.7 §3.4): the purchase list in the docked summary ("潛水衣 ×1、焊槍燃料 ×2", at most 4, no prices: our
        /// station has no store); "" with &lt;StockFixes advisebuy&gt; off or nothing to buy.
        /// </summary>
        private static string BuyWords()
        {
            int n = PurchaseList.Lines(buyLines);
            if (n == 0) { return ""; }
            string words = string.Join("、", buyLines.Take(4)) + (n > 4 ? $" 等 {n} 項" : "");
            buyLines.Clear();
            return words;
        }

        /// <summary>
        /// What only a player can decide: spent rods with no recycle path, spent tanks waiting for a shelf; 2.23.0 K1
        /// (&lt;HomeFixes household&gt;): in the docking line also the household list's rows (cwp_home and "!狀態" show the list).
        /// </summary>
        private static string Decide(bool full)
        {
            var words = new List<string>();
            // The stock targets count the spent rods every 5 s (<HomeFixes stock>); else the empties pass's last count.
            string rods = StockTargets.SpentRodsWords();
            if (rods.Length > 0) { words.Add($"{rods}：cwp_storage decon"); }
            else if (Empties.SpentRodsLeft > 0) { words.Add($"用完的燃料棒 {Empties.SpentRodsLeft}（放進拆解箱就會拆：cwp_storage decon）"); }
            if (Empties.WaitingInPlace > 0) { words.Add($"空罐 {Empties.WaitingInPlace} 個在等充氣/充電架（哨站沒有會充的架子{LinkAdvice()}）"); }
            // 2.22.7 (12-18): the station's canisters (<HomeFixes stationadvice>) and the storage line (<StockFixes storage>), Harbor.Advice.cs.
            Advice(words);
            if (!full) { Household.AddDecisions(words); }
            return string.Join("、", words);
        }

        /// <summary>
        /// Once per stay: the watch (else a crew member at home) says the "還缺" part on the radio, if there is one. 2.23.0 K1:
        /// not while the household list is on: its docking line says the one item that matters most, this one among them.
        /// </summary>
        private static void SayMissing()
        {
            if (stay.Said || Fixes.HouseholdList.On) { return; }
            string missing = Missing();
            if (missing.Length == 0) { return; }
            stay.Said = true;
            var speaker = ShipWatch.Watcher ?? Speech.Anyone(c => HomeScope.IsAtHome(c));
            if (speaker == null) { return; }
            string text = Lines.Get("harbor.summary", "停靠 [min] 分鐘了，家裡補不到的：[missing]。",
                ("min", $"{Math.Max(0, (GameClock.Now - stay.Since) / 60):0}"), ("missing", missing));
            Speech.Say(speaker, Talk.Report, Topic.Readiness, text, "cwpharborsummary", 600f, crew: true);
        }
    }
}
