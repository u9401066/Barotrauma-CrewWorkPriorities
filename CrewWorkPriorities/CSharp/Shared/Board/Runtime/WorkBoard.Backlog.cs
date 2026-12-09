using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Step 7 of the tick on a small crew (≤ &lt;Board smallcrew&gt; bots): the advisory agendas (cwp_board who "下一件") and the
    /// backlog forecast; the [CWP 人手] line when what isn't getting done changes, and the radio line "人手不足！…" by the bot
    /// nearest the first late or unstaffed critical task, at most every &lt;Board backloggap&gt; and only when that set changed.
    /// </summary>
    internal static partial class WorkBoard
    {
        /// <summary>Advisory seconds of work for a discrete task (the sequencer's estimate; nothing is timed by it).</summary>
        public const float DiscreteWork = 15f;
        /// <summary>Advisory seconds of work for a continuous task (a station is held, not finished).</summary>
        public const float ContinuousWork = 60f;

        /// <summary>The critical keys late or unstaffed at the last radio line.</summary>
        private static string saidCritical = "";
        /// <summary>When the last radio line was said.</summary>
        private static double saidAt = double.NegativeInfinity;
        /// <summary>The last [CWP 人手] line's set of keys (said when it changes).</summary>
        private static string notedSet = "";

        /// <summary>
        /// Step 7: agendas and forecast for a small crew, then the journal and radio lines. A larger crew (2.21.1 4e,
        /// &lt;HandoverFixes backlogall&gt;) gets the report too, from the feed without the sequencer; off: nothing (2.21.0).
        /// Open, read-only offers (S1) are counted as unstaffed while nobody holds their target.
        /// </summary>
        private static void Backlog(double now)
        {
            var bots = Roster.Bots;
            LastAgenda.Clear();
            LastBacklog.Clear();
            bool planned = bots.Count > 0 && bots.Count <= Settings.SmallCrew && allOffers.Count > 0;
            bool wide = bots.Count > Settings.SmallCrew && Fixes.BacklogAll.On;
            if (planned)
            {
                leaseRows.Clear();
                foreach (var l in Leases.Table) { leaseRows.Add(l.ToRow()); }
                LastAgenda.AddRange(Sequencer.Plan(allOffers, Roster.Rows, lastBids, leaseRows, Travel, Work));
                LastBacklog.AddRange(Sequencer.Forecast(allOffers, LastAgenda, leaseRows, Roster.Rows));
            }
            else if (wide) { Unplanned(); }
            else if (allOffers.Count > 0) { return; }
            // The publisher's reason for what can't be done now (the sequencer sees only the offers).
            foreach (var e in WorkFeed.Live())
            {
                if (e.State == FeedState.Blocked && (planned || wide)) { LastBacklog.Add(new BacklogRow(e.Offer.Key, BacklogStatus.Blocked, 0f, 0, e.Why)); }
            }
            // Only for a crew the backlog reports on (a small one, or any with backlogall): a large crew with it off stays 2.21.0's.
            if (bots.Count > 0 && (bots.Count <= Settings.SmallCrew || wide)) { OpenOffers(); }
            Report(now, bots.Count);
        }

        /// <summary>
        /// 4e: a crew larger than &lt;Board smallcrew&gt; has no forecast; the unstaffed rows come from the feed: live, unblocked
        /// offers that are critical, a floor (5a) or on a clock, held by nobody and not one member's own need.
        /// </summary>
        private static void Unplanned()
        {
            foreach (var e in WorkFeed.Live())
            {
                var o = e.Offer;
                if (e.State == FeedState.Blocked || o.Advisory || o.PinnedTo != 0) { continue; }
                if (!(o.Critical || o.Floor || o.HasClock) || Leases.Holder(o.Key) != null) { continue; }
                LastBacklog.Add(new BacklogRow(o.Key, BacklogStatus.Unstaffed, 0f, 0, "沒有人拿"));
            }
        }

        /// <summary>
        /// S1: an open, read-only offer (an unassigned damage-control threat) is unstaffed while no lease of its kind holds the
        /// same target (any slot): the dispatch decides, the backlog only says nobody is on it.
        /// </summary>
        private static void OpenOffers()
        {
            foreach (var e in WorkFeed.Live())
            {
                var o = e.Offer;
                if (!o.Advisory || e.State == FeedState.Blocked) { continue; }
                bool held = false;
                foreach (var l in Leases.Table)
                {
                    if (l.Kind == o.Key.Kind && l.Key.Target == o.Key.Target) { held = true; break; }
                }
                if (!held) { LastBacklog.Add(new BacklogRow(o.Key, BacklogStatus.Unstaffed, 0f, 0, "沒派人（只供檢視）")); }
            }
        }

        /// <summary>Walking seconds between two rooms by entity id for the sequencer (0 when either is no fixed room).</summary>
        private static float Travel(int from, int to)
        {
            if (from == to) { return 0f; }
            var a = Leases.HullOf(from);
            var b = Leases.HullOf(to);
            return a == null || b == null ? 0f : HullChart.Seconds(a, b);
        }

        /// <summary>The advisory seconds of work of a task.</summary>
        private static float Work(int member, WorkKey key) =>
            WorkFeed.TryGet(key, out var e) && e.Offer.Continuity == Continuity.Continuous ? ContinuousWork : DiscreteWork;

        /// <summary>The [CWP 人手] line when the set of unstaffed, late and blocked tasks changes; the radio line for the critical ones.</summary>
        private static void Report(double now, int botCount)
        {
            var unstaffed = new List<WorkOffer>();
            var late = new List<(WorkOffer Offer, float By)>();
            var blocked = new List<(WorkOffer Offer, string Why)>();
            var waiting = new Dictionary<string, int>();
            var waitingBy = new Dictionary<WorkClass, int>();
            foreach (var row in LastBacklog)
            {
                if (!WorkFeed.TryGet(row.Key, out var e)) { continue; }
                switch (row.Status)
                {
                    case BacklogStatus.Unstaffed: unstaffed.Add(e.Offer); break;
                    case BacklogStatus.Late: late.Add((e.Offer, row.LateBy)); break;
                    case BacklogStatus.Blocked: blocked.Add((e.Offer, row.Reason)); break;
                    case BacklogStatus.Waiting:
                        string group = Journal.ClassWords(e.Offer.Class);
                        waiting[group] = waiting.TryGetValue(group, out int n) ? n + 1 : 1;
                        waitingBy[e.Offer.Class] = waitingBy.TryGetValue(e.Offer.Class, out int m) ? m + 1 : 1;
                        break;
                }
            }
            string set = string.Join(",", unstaffed.Select(o => o.Key.ToString()).Concat(late.Select(l => l.Offer.Key.ToString()))
                .Concat(blocked.Select(b => b.Offer.Key.ToString())).OrderBy(k => k, StringComparer.Ordinal));
            string left = waiting.Count == 0 ? "" : string.Join("、", waiting.Select(w => $"{w.Key} {w.Value} 件"));
            if (set != notedSet)
            {
                notedSet = set;
                if (set.Length > 0 || LastBacklog.Count > 0)
                {
                    Journal.Note(Journal.Hands, $"{botCount} 人、待辦 {WorkFeed.Count} 件｜沒人做：{Labels(unstaffed)}｜會來不及：" +
                        $"{(late.Count == 0 ? "無" : string.Join("、", late.Select(l => $"{l.Offer.Label}（晚 {l.By:0} 秒）")))}" +
                        $"{(blocked.Count > 0 ? $"｜做不了：{string.Join("、", blocked.Select(b => $"{b.Offer.Label}（{b.Why}）"))}" : "")}" +
                        $"｜先放著：{(left.Length > 0 ? left : "無")}｜玩家：{PlayersDoing()}");
                }
            }
            var critical = unstaffed.Where(o => o.Critical).Concat(late.Where(l => l.Offer.Critical).Select(l => l.Offer)).ToList();
            string criticalSet = string.Join(",", critical.Select(o => o.Key.ToString()).OrderBy(k => k, StringComparer.Ordinal));
            if (criticalSet.Length == 0) { saidCritical = ""; return; }
            // The radio line is behaviour: in shadow mode the board only writes the journal (2.20.7 says nothing on the radio).
            if (!Settings.Backlog || Mode != BoardMode.On || criticalSet == saidCritical || now - saidAt < Settings.BacklogGap) { return; }
            var first = critical[0];
            // Said in the speech language: the tasks by kind and whom (the offers' labels are the journal's Chinese).
            string others = Listed(critical.Skip(1).Select(Spoken));
            string waited = Listed(waitingBy.OrderBy(w => w.Key).Select(w =>
                Lines.Get("board.waiting", "[what] [n] 件", ("what", Lines.Get("board.class." + ClassId(w.Key), Journal.ClassWords(w.Key))), ("n", w.Value.ToString()))));
            string waitWords = others.Length > 0 ? others : waited.Length > 0 ? waited : Lines.Get("board.others", "其他的");
            // 2.21.1 (2a'): the line is said by someone it is true of; off: the nearest bot that can speak, as in 2.21.0.
            if (Fixes.BacklogSpeaker.On)
            {
                SayTruly(now, critical, unstaffed.Any(o => o.Key.Equals(first.Key)), criticalSet, waitWords);
                return;
            }
            var speaker = Nearest(first);
            if (speaker == null) { return; }
            saidCritical = criticalSet;
            saidAt = now;
            string text = Lines.Get("board.backlog", "人手不足！[left]我先放著，[first]我先去。", ("left", waitWords), ("first", Spoken(first)));
            Journal.Note(Journal.Hands, $"無線電：{speaker.Name}（2.21.0：最近能說話的人）");
            float gap = Settings.BacklogGap;
            Defer(speaker, () => Speech.Say(speaker, Talk.Help, Topic.Board, text, "cwpbacklog", gap, crew: true));
        }

        /// <summary>A task in the speech language: its kind ("first aid"), with whom it is for when that is a person.</summary>
        private static string Spoken(WorkOffer offer)
        {
            var kind = offer.Key.Kind;
            string task = Lines.Get("board.kind." + WorkKinds.Id(kind), WorkKinds.Label(kind));
            int target = offer.Key.Target;
            var who = target > 0 && target <= ushort.MaxValue ? Entity.FindEntityByID((ushort)target) as Character : null;
            return who == null ? task : Lines.Get("board.task.who", "[task] [who]", ("task", task), ("who", who.DisplayName));
        }

        /// <summary>Words joined as a list in the speech language ("A、B" / "A, B"); empty: none.</summary>
        private static string Listed(IEnumerable<string> words)
        {
            string list = "";
            foreach (string w in words) { list = list.Length == 0 ? w : Lines.Get("board.list", "[a]、[b]", ("a", list), ("b", w)); }
            return list;
        }

        /// <summary>A class's word id in the lines ("life", "ship", …).</summary>
        private static string ClassId(WorkClass cls) => cls.ToString().ToLowerInvariant();

        /// <summary>The bot nearest a task's room that can speak now.</summary>
        private static Character Nearest(in WorkOffer offer)
        {
            var site = Leases.HullOf(offer.SiteHull);
            Character best = null;
            float bestSeconds = float.PositiveInfinity;
            foreach (var bot in Roster.Bots)
            {
                if (!Speech.CanSpeak(bot)) { continue; }
                float s = site == null ? 0f : HullChart.Seconds(bot, site);
                if (best == null || s < bestSeconds) { best = bot; bestSeconds = s; }
            }
            return best;
        }

        /// <summary>Labels joined, or 無.</summary>
        private static string Labels(List<WorkOffer> offers) => offers.Count == 0 ? "無" : string.Join("、", offers.Select(o => o.Label));

        /// <summary>What the players are seen doing ("Eric 在駕駛台"), or 無.</summary>
        private static string PlayersDoing()
        {
            var words = new List<string>();
            foreach (var p in Roster.Players)
            {
                var doing = PlayerWatch.Doing(p);
                if (doing != PlayerDoing.Nothing) { words.Add($"{p.Name} {Journal.PlayerWords(doing)}"); }
            }
            return words.Count == 0 ? "無" : string.Join("、", words);
        }

        /// <summary>Forgets the backlog's memory (round start).</summary>
        private static void ResetBacklog()
        {
            saidCritical = "";
            saidAt = double.NegativeInfinity;
            notedSet = "";
            ResetVoice();
        }
    }
}
