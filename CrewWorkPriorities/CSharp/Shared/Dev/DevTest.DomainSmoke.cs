// 2.21.0 (WP1): the smoke check of the board's pure rules on this round's real board and sub (called from DevTest.Checks.cs
// and DevTest.LiveCheck). Read-only: it solves copies, never grants, never changes a lease or a mode.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The smoke check of 2.21's pure rules on this round's real board: the invariants, determinism, strength 0, the chart against real walks.</summary>
    internal static partial class DevTest
    {
        /// <summary>Runs the domain checks on WorkBoard.Snapshot() and the live chart; each failure names the member and the task.</summary>
        private static void DomainSmoke()
        {
            Check("全隊配對：別人的單項分數更高時不宣稱本次得分最高",
                ClearingHouse.MatchReason(298f, 2, 299f).StartsWith("全隊配對") &&
                ClearingHouse.MatchReason(299f, 2, 298f).StartsWith("出價最高"));
            Check("站點：受阻剛解除，先前的空閒不算可做卻沒做",
                Outcomes.AvailableSince(0, 191, false, 0) == 191 && Outcomes.AvailableSince(0, 251, true, 191) == 191 &&
                Outcomes.AvailableSince(240, 251, true, 191) == 251);
            var s = WorkBoard.Snapshot();
            var graph = HullChart.Graph.Rooms.Length > 0 ? HullChart.Graph : DomainLocalChart(Submarine.MainSub);
            DomainBoardChecks(s, graph);
            DomainChartChecks(graph);
        }

        /// <summary>
        /// On the live snapshot: the invariants; two solves of the same snapshot give the same grants; the bids with their
        /// personal term and verdict recomputed by the minds' rules at strength 0 give the grants of the neutral bids, and
        /// (at live strength 0) the grants the board made this tick; the assignment against exhaustive search on the live
        /// matrix (six bots or fewer); every leased task Staffed in the forecast; no task planned for more hands than it has.
        /// </summary>
        private static void DomainBoardChecks(BoardSnapshot s, HullGraph graph)
        {
            Sweep("工作板不變量", BoardInvariants.Check(s), s.Leases.Count, "個租約");
            var offerOf = new Dictionary<WorkKey, WorkOffer>();
            foreach (var o in s.Offers) { if (!offerOf.ContainsKey(o.Key)) { offerOf[o.Key] = o; } }
            string TaskName(WorkKey k) => offerOf.TryGetValue(k, out var o) && o.Label.Length > 0 ? $"{o.Label}[{k}]" : k.ToString();

            // Determinism (I9): the same snapshot twice.
            var a = ClearingHouse.Solve(s.Offers, s.Members, s.Bids, s.Leases, s.Now, new Dictionary<WorkKey, double>());
            var b = ClearingHouse.Solve(s.Offers, s.Members, s.Bids, s.Leases, s.Now, new Dictionary<WorkKey, double>());
            var differ = new List<string>();
            for (int i = 0; i < Math.Max(a.Grants.Count, b.Grants.Count); i++)
            {
                string x = i < a.Grants.Count ? DomainGrant(a.Grants[i], TaskName) : "（沒有）", y = i < b.Grants.Count ? DomainGrant(b.Grants[i], TaskName) : "（沒有）";
                if (x != y) { differ.Add($"第 {i + 1} 個：{x} 對 {y}"); }
            }
            Sweep("同一個快照求解兩次結果相同", differ, a.Grants.Count, "個指派");

            // Strength 0 == neutral, two paths: the minds' rules at s = 0 against bids without any personal term.
            var zero = new List<BidRow>();
            var neutral = new List<BidRow>();
            var bad = new List<string>();
            foreach (var bid in s.Bids)
            {
                neutral.Add(new BidRow(bid.MemberId, bid.Key, bid.Neutral, 0f, bid.Slot));
                if (!offerOf.TryGetValue(bid.Key, out var offer)) { continue; }
                var row = s.Members.FirstOrDefault(m => m.Id == bid.MemberId);
                var v = TraitTable.Of(row.Trait, null, out _);
                var state = new MindState();
                float personal = MindRules.Term(offer.Key.Kind, offer.Class, offer.HasClock, v, state, 0f, bid.Neutral);
                int others = s.Bids.Count(o => o.Key.Equals(bid.Key) && o.MemberId != bid.MemberId);
                var verdict = MindRules.Consider(offer, v, state, 0f, others, false, s.Now);
                if (float.IsNaN(personal) || float.IsInfinity(personal)) { bad.Add($"{DomainWho(bid.MemberId)} 對 {TaskName(bid.Key)} 的個人項不是有限數（{personal}）"); }
                zero.Add(new BidRow(bid.MemberId, bid.Key, bid.Neutral, personal, bid.Slot, verdict.Declines, verdict.Act == MindAct.Volunteer, verdict.Line));
            }
            var atZero = ClearingHouse.Solve(s.Offers, s.Members, zero, s.Leases, s.Now, new Dictionary<WorkKey, double>());
            var plain = ClearingHouse.Solve(s.Offers, s.Members, neutral, s.Leases, s.Now, new Dictionary<WorkKey, double>());
            bad.AddRange(DomainSameGrants(atZero, plain, "強度 0", "中性", TaskName));
            Sweep($"強度 0 等於中性（{s.Bids.Count} 個出價）", bad, s.Bids.Count, "個出價");

            // At live strength 0, this tick's grants of bid-on keys are what the neutral solve gives from the leases before them.
            if (s.Strength <= 0f && s.Bids.Count > 0)
            {
                var bidKeys = new HashSet<WorkKey>(s.Bids.Select(x => x.Key));
                var fresh = s.Leases.Where(l => bidKeys.Contains(l.Key) && l.State != LeaseState.Relieving && l.GrantedAt >= s.Now - 1.05).ToList();
                if (fresh.Count > 0)
                {
                    double at = fresh.Max(l => l.GrantedAt);
                    var before = s.Leases.Where(l => !fresh.Contains(l)).ToList();
                    var replay = ClearingHouse.Solve(s.Offers, s.Members, neutral, before, at, new Dictionary<WorkKey, double>());
                    var wrong = new List<string>();
                    foreach (var l in fresh)
                    {
                        int got = replay.Grants.Where(g => g.Key.Equals(l.Key)).Select(g => g.MemberId).FirstOrDefault();
                        if (got != l.MemberId) { wrong.Add($"{TaskName(l.Key)}：工作板給了 {DomainWho(l.MemberId)}，中性重算給 {(got == 0 ? "沒人" : DomainWho(got))}"); }
                    }
                    Sweep("強度 0 時這一秒的指派等於中性求解", wrong, fresh.Count, "個新租約");
                }
            }

            // The live matrix: the assignment equals exhaustive search when it is small.
            var matrix = ClearingMatrix.Build(s.Offers, s.Members, s.Bids, s.Leases, s.Now, null);
            if (matrix.Members.Length > 0 && matrix.Members.Length <= 6)
            {
                int[] pick = ClearingHouse.Assign(matrix.Value);
                float total = 0f;
                var issues = new List<string>();
                var usedCols = new HashSet<int>();
                for (int r = 0; r < pick.Length; r++)
                {
                    if (pick[r] < 0) { issues.Add($"{DomainWho(matrix.Members[r])} 沒分到欄（連閒著那欄都沒有）"); continue; }
                    if (!usedCols.Add(pick[r])) { issues.Add($"{DomainWho(matrix.Members[r])} 和別人拿到同一欄"); }
                    float cell = matrix.Value[r, pick[r]];
                    if (float.IsNegativeInfinity(cell)) { issues.Add($"{DomainWho(matrix.Members[r])} 拿到不可行的格子"); }
                    total += cell;
                }
                float best = DomainBrute(matrix.Value);
                if (Math.Abs(total - best) > 1e-3f * Math.Max(1f, Math.Abs(best))) { issues.Add($"匈牙利法總和 {total:0.###}，窮舉 {best:0.###}（{matrix.Members.Length} 人 × {matrix.ColumnOffer.Length} 欄）"); }
                Sweep("指派等於窮舉最佳解", issues, matrix.Members.Length, "人");
            }

            // The sequencer and the forecast on the live board, walks from the chart.
            var centre = new Dictionary<int, Vector2>();
            foreach (var room in graph.Rooms) { centre[room.Id] = new Vector2(room.X, room.Y); }
            float Travel(int from, int to) => from == to ? 0f : centre.TryGetValue(from, out var p) && centre.TryGetValue(to, out var q)
                ? graph.Seconds(from, p.X, p.Y, to, q.X, q.Y, false) : 0f;
            var agenda = Sequencer.Plan(s.Offers, s.Members, s.Bids, s.Leases, Travel, (m, k) => 0f);
            var forecast = Sequencer.Forecast(s.Offers, agenda, s.Leases, s.Members);
            var late = new List<string>();
            foreach (var l in s.Leases)
            {
                if (l.State == LeaseState.Parked || !offerOf.ContainsKey(l.Key)) { continue; }
                int at = forecast.FindIndex(x => x.Key.Equals(l.Key));
                if (at < 0) { late.Add($"{DomainWho(l.MemberId)} 拿著 {TaskName(l.Key)}，預報裡卻沒有這件"); }
                else if (forecast[at].Status != BacklogStatus.Staffed) { late.Add($"{DomainWho(l.MemberId)} 拿著 {TaskName(l.Key)}，預報卻是 {forecast[at].Status}"); }
            }
            // Across bots (two planning rounds over each other's reservations): no task planned or held by more hands than
            // it has (an incoming relief, Relieving, is make-before-break and not counted).
            foreach (var g in agenda.GroupBy(x => x.Key))
            {
                var who = new HashSet<int>(g.Select(x => x.MemberId));
                foreach (var l in s.Leases) { if (l.Key.Equals(g.Key) && l.State != LeaseState.Parked && l.State != LeaseState.Relieving) { who.Add(l.MemberId); } }
                if (offerOf.TryGetValue(g.Key, out var o) && who.Count > o.MaxHands) { late.Add($"{TaskName(g.Key)} 排了 {who.Count} 人（最多 {o.MaxHands}）：{string.Join("、", who.Select(DomainWho))}"); }
            }
            Sweep("排程：租約都算有人做、人數不超過", late, agenda.Count, "步");
            // A live check (cwp_board check) prints only failures; the dev harness also prints what was looked at.
            if (!liveRun) { Log($"工作板純邏輯：不變量 {BoardInvariants.Check(s).Count}、重算一致、強度 0 等於中性（{s.Bids.Count} 個出價、{s.Offers.Count} 件工作、{agenda.Count} 步排程）"); }
        }

        /// <summary>
        /// The chart on this sub: the rooms a plain traveller can't reach from the first room, by name (the chart's Dijkstra
        /// against a plain search over the same portals, two paths); 20 room pairs: no walk shorter than the straight
        /// line, finite exactly when the search reaches it, the same both ways when neither room is deadly (2.26.0: asked only of a
        /// chart without a one-way door; with one, the way back may rightly be another or none).
        /// </summary>
        private static void DomainChartChecks(HullGraph graph)
        {
            if (graph.Rooms.Length == 0) { if (!liveRun) { Log("略過海圖檢查：沒有船", Color.Orange); } return; }
            var rooms = graph.Rooms.OrderBy(r => r.Id).ToArray();
            var reach = DomainReach(graph, rooms[0].Id);
            var unreachable = graph.Unreachable(rooms[0].Id);
            var issues = new List<string>();
            foreach (var r in rooms.Skip(1))
            {
                bool chart = !unreachable.Contains(r.Id), search = reach.Contains(r.Id);
                if (chart != search) { issues.Add($"{DomainRoom(r.Id)}：海圖說{(chart ? "走得到" : "走不到")}，逐間搜尋說{(search ? "走得到" : "走不到")}"); }
            }
            int pairs = 0;
            bool oneWay = graph.Portals.Any(g => g.Passable && g.OpenAB != g.OpenBA);
            for (int k = 0; pairs < 20 && k < rooms.Length * 4; k++)
            {
                var p = rooms[k % rooms.Length];
                var q = rooms[(k * 7 + 3) % rooms.Length];
                if (p.Id == q.Id) { continue; }
                pairs++;
                float there = graph.Seconds(p.Id, p.X, p.Y, q.Id, q.X, q.Y, false);
                float straight = HullGraph.Inside(q.X - p.X, q.Y - p.Y) / HullGraph.DefaultSpeed;
                bool reached = DomainReach(graph, p.Id).Contains(q.Id);
                if (there < straight - 1e-3f) { issues.Add($"{DomainRoom(p.Id)} → {DomainRoom(q.Id)}：{there:0.0} 秒，比直線 {straight:0.0} 秒還短"); }
                if (float.IsPositiveInfinity(there) == reached) { issues.Add($"{DomainRoom(p.Id)} → {DomainRoom(q.Id)}：海圖 {there:0.0} 秒，搜尋說{(reached ? "走得到" : "走不到")}"); }
                if (!oneWay && !p.DeadlyPlain && !q.DeadlyPlain && !float.IsPositiveInfinity(there))
                {
                    float back = graph.Seconds(q.Id, q.X, q.Y, p.Id, p.X, p.Y, false);
                    if (Math.Abs(back - there) > 0.01f + 0.01f * there) { issues.Add($"{DomainRoom(p.Id)} ↔ {DomainRoom(q.Id)}：去 {there:0.0} 秒、回 {back:0.0} 秒"); }
                }
            }
            Sweep($"海圖（{pairs} 對房間）", issues, rooms.Length, "間");
            string names = unreachable.Count == 0 ? "沒有" : string.Join("、", unreachable.Select(DomainRoom));
            if (!liveRun) { Log($"海圖：房間 {rooms.Length}、通道 {graph.PortalCount}，走不到：{names}"); }
        }

        /// <summary>
        /// Rooms a plain traveller reaches from a room: a breadth-first search over the passable portals, never through or into a deadly
        /// room, and (2.26.0) through a door only from the side it opens, but for the first room's own, which anyone may leave (the
        /// chart's rule, HullGraph.Seconds). On 12-23 a station's armoury, locked from outside, was three red lines a check.
        /// </summary>
        private static HashSet<int> DomainReach(HullGraph graph, int from)
        {
            var known = new Dictionary<int, RoomRow>();
            foreach (var r in graph.Rooms) { if (!known.ContainsKey(r.Id)) { known[r.Id] = r; } }
            var seen = new HashSet<int> { from };
            if (!known.ContainsKey(from)) { return seen; }
            var queue = new Queue<int>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                if (at != from && known[at].DeadlyPlain) { continue; }
                foreach (var g in graph.Portals)
                {
                    if (!g.Passable || !known.ContainsKey(g.A) || !known.ContainsKey(g.B) || g.A == g.B) { continue; }
                    int next = g.A == at ? g.B : g.B == at ? g.A : 0;
                    bool opens = at == from || (at == g.A ? g.OpenAB : g.OpenBA);
                    if (next == 0 || !opens || known[next].DeadlyPlain || !seen.Add(next)) { continue; }
                    queue.Enqueue(next);
                }
            }
            return seen;
        }

        /// <summary>The main sub's rooms and room-to-room gaps as a chart (when the board has none yet): fire makes a room deadly, a stuck door closes its gap.</summary>
        private static HullGraph DomainLocalChart(Submarine sub)
        {
            if (sub == null) { return HullGraph.Empty; }
            var rooms = Hull.HullList.Where(h => h.Submarine == sub && !h.Removed)
                .Select(h => new RoomRow(HullChart.KeyOf(h), h.WorldPosition.X, h.WorldPosition.Y, h.WaterPercentage / 100f, h.FireSources?.Count > 0, h.FireSources?.Count > 0)).ToArray();
            var ids = new HashSet<int>(rooms.Select(r => r.Id));
            var portals = new List<PortalRow>();
            foreach (var gap in Barotrauma.Gap.GapList)
            {
                if (!gap.IsRoomToRoom || !(gap.linkedTo[0] is Hull h1) || !(gap.linkedTo[1] is Hull h2) || !ids.Contains(HullChart.KeyOf(h1)) || !ids.Contains(HullChart.KeyOf(h2))) { continue; }
                Door door = gap.ConnectedDoor;
                portals.Add(new PortalRow(HullChart.KeyOf(h1), HullChart.KeyOf(h2), gap.WorldPosition.X, gap.WorldPosition.Y, door != null, door == null || !door.IsStuck));
            }
            return HullGraph.Build(rooms, portals.ToArray(), 1);
        }

        /// <summary>The best total of a small matrix by exhaustive search (dynamic programming over the columns and the subsets of rows), every row placed.</summary>
        private static float DomainBrute(float[,] value)
        {
            int rows = value.GetLength(0), cols = value.GetLength(1), full = (1 << rows) - 1;
            var best = new float[full + 1];
            for (int m = 1; m <= full; m++) { best[m] = float.NegativeInfinity; }
            for (int c = 0; c < cols; c++)
            {
                var next = (float[])best.Clone();
                for (int m = 0; m <= full; m++)
                {
                    if (float.IsNegativeInfinity(best[m])) { continue; }
                    for (int r = 0; r < rows; r++)
                    {
                        if ((m & (1 << r)) != 0 || float.IsNegativeInfinity(value[r, c]) || float.IsNaN(value[r, c])) { continue; }
                        float v = best[m] + value[r, c];
                        if (v > next[m | (1 << r)]) { next[m | (1 << r)] = v; }
                    }
                }
                best = next;
            }
            return best[full];
        }

        /// <summary>The grants two plans disagree on, by task.</summary>
        private static List<string> DomainSameGrants(ClearingPlan a, ClearingPlan b, string nameA, string nameB, Func<WorkKey, string> task)
        {
            var issues = new List<string>();
            foreach (var key in a.Grants.Select(g => g.Key).Concat(b.Grants.Select(g => g.Key)).Distinct())
            {
                string x = string.Join("、", a.Grants.Where(g => g.Key.Equals(key)).OrderBy(g => g.Slot).Select(g => DomainWho(g.MemberId)));
                string y = string.Join("、", b.Grants.Where(g => g.Key.Equals(key)).OrderBy(g => g.Slot).Select(g => DomainWho(g.MemberId)));
                if (x != y) { issues.Add($"{task(key)}：{nameA} 給 {(x.Length > 0 ? x : "沒人")}，{nameB} 給 {(y.Length > 0 ? y : "沒人")}"); }
            }
            return issues;
        }

        /// <summary>A grant in words (who, what, slot, drafted).</summary>
        private static string DomainGrant(PlanGrant g, Func<WorkKey, string> task) => $"{DomainWho(g.MemberId)} → {task(g.Key)}#{g.Slot}{(g.Drafted ? "（指派）" : "")}";

        /// <summary>A crew member's name with its id.</summary>
        private static string DomainWho(int id) => Entity.FindEntityByID((ushort)id) is Character c ? $"{c.Name}（{id}）" : $"#{id}";

        /// <summary>A room's name with its id.</summary>
        private static string DomainRoom(int id) => HullChart.HullOfKey(id) is Hull h ? $"{h.DisplayName?.Value ?? "?"}（{id}）" : $"#{id}";
    }
}
