// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.StationsSmoke.cs
// contract 2.21.0 (base commit; called from DevTest.Checks.cs and DevTest.LiveCheck). Owner after fan-out: WP6 stations.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The smoke check of 2.21's station kinds on this sub and crew: one station lease per bot, posts and helm with presence, the seat plan with the board's costs at strength 0 against Gunnery's own planner (Gun/Watch stay on it until 2.22.10), suits deferred only without a flood clock.</summary>
    internal static partial class DevTest
    {
        /// <summary>A post or helm lease whose holder has done something else this long and isn't parked was never taken back.</summary>
        private const double StationAwayLimit = 15.0;
        /// <summary>PlayerWatch's grace plus one gunnery update and one board tick: a seat a player sits at has no bot lease after this.</summary>
        private const double PlayerSeatLimit = PlayerWatch.StationGrace + 3.0;
        /// <summary>A deferred suit trip is weighed again at the bot's next sort (about a second): past this it was left parked.</summary>
        private const double SuitRecheck = 3.0;

        /// <summary>Runs the station checks on the loaded sub's turrets, helm and crew (read-only: it changes nothing in the round).</summary>
        private static void StationsSmoke(Submarine sub)
        {
            var leases = Leases.All().Where(l => l?.Bot != null).ToList();
            var seats = leases.Where(l => l.Kind == WorkKind.Gun || l.Kind == WorkKind.Watch || l.Kind == WorkKind.Helm).ToList();
            OneStationEach(seats);
            StationsPlayers(seats);
            StationsAway();
            SeatPlanSmoke();
            DraftTermSmoke();
            var standIn = Gunnery.StandIns.Where(s => s.Combat || s.Level >= 2).Select(s => $"{s.Who}（{(s.Combat ? "戰鬥中" : $"損管等級 {s.Level}")}）").ToList();
            Check($"值班：戰鬥或危急損管時沒有代班或換班交接（本回合 {Gunnery.StandIns.Count} 次）", standIn.Count == 0, string.Join("；", standIn.Take(4)));
            var posts = Gunnery.Duty.Posts;
            var posted = leases.Where(l => l.Kind == WorkKind.Standby && l.Key.Sub == 1 && l.State != LeaseState.Parked && posts.Any(p => p.Bot == l.Bot))
                .Select(l => $"{l.Bot.Name}@{posts.First(p => p.Bot == l.Bot).Gun?.Name}").ToList();
            Check($"待命（損管）：拿待命的人沒有被派上砲（{leases.Count(l => l.Kind == WorkKind.Standby && l.Key.Sub == 1)} 人待命）", posted.Count == 0, string.Join("；", posted));
            var suits = DivingGear.DeferredSuits();
            // A change not acted on yet (the bot's next tick resumes it) is no failure; one left parked past SuitRecheck is.
            // 2.21.1 (G-03): each bot's own lead (its route to its suit plus a margin; 90 s with suitlead off or no plan).
            // ... and the suit's room or the way to it with less than the margin to spare (the deferral must end then too).
            var wrongSuits = suits.Where(s => (!s.Seated || s.Clock < DivingGear.LeadOf(s.Bot) || DivingGear.SlackShort(s.Bot)) && s.Since > SuitRecheck)
                .Select(s => $"{s.Bot.Name}（{(s.Seated ? "" : "沒在砲位，")}{(float.IsPositiveInfinity(s.Clock) ? "房間沒有進水時鐘" : $"房間 {s.Clock:0} 秒後危險，提前量 {DivingGear.LeadOf(s.Bot):0} 秒")}{(DivingGear.SlackShort(s.Bot) ? "，潛水衣那邊的時鐘不夠" : "")}，{s.Since:0} 秒沒重新判斷）").ToList();
            Check($"穿潛水衣：先不穿的只有坐在砲位、房間沒有進水時鐘的人（{suits.Count} 人暫緩）", wrongSuits.Count == 0, string.Join("；", wrongSuits));
            RestockIndexSmoke();
        }

        /// <summary>The loadout entries the automatic live check compares (each one walks the whole item list once).</summary>
        private const int RestockAutoSample = 4;
        /// <summary>How many automatic restock checks ran (each compares the next few entries).</summary>
        private static int restockSampleRun;

        /// <summary>
        /// 2.21.1 (P2): on this round's real items and every managed bot's loadout, the restock index's candidates hold every
        /// item the whole item list matches (worn, carried and fill entries), and how much smaller the walk is (the offline
        /// evidence for &lt;StationFixes perf&gt;). 2.22.7 (W6): ItemIndex is deleted; the candidates are the item scan's
        /// (ItemScan.For), which the restock pass reads now. Read-only. Each entry walks the whole item
        /// list, so the automatic check (60 s in, round end) compares only <see cref="RestockAutoSample"/> of them, a
        /// different few each run; cwp_board check and cwp:selftest compare all.
        /// </summary>
        private static void RestockIndexSmoke()
        {
            var entries = new HashSet<(GearEntry Entry, bool Fill)>();
            foreach (var c in Character.CharacterList.Where(c => c.IsBot && !c.IsDead && Config.IsManagedBot(c)))
            {
                if (Config.GetProfile(c) is not Profile profile) { continue; }
                foreach (var e in Loadout.CarryFor(c, profile).Cast<GearEntry>().Concat(profile.Wear))
                {
                    entries.Add((e, false));
                    if (e.Fill.Length > 0) { entries.Add((e, true)); }
                }
            }
            int all = entries.Count;
            if (BoardConsole.Automatic && entries.Count > RestockAutoSample)
            {
                var list = entries.OrderBy(e => e.Entry.Key).ThenBy(e => e.Fill).ToList();
                int from = restockSampleRun++ * RestockAutoSample % list.Count;
                entries = new HashSet<(GearEntry, bool)>(Enumerable.Range(0, RestockAutoSample).Select(i => list[(from + i) % list.Count]));
            }
            var missed = new List<string>();
            long walked = 0;
            var raw = new List<Item>();
            foreach (var (entry, fill) in entries)
            {
                ItemScan.For(entry, fill, raw);
                var pool = new HashSet<Item>(raw);
                walked += raw.Count;
                string name = fill ? $"{entry.Key} 的填充" : entry.Key;
                int lost = Item.ItemList.Count(i => (fill ? entry.IsFill(i) : entry.Matches(i)) && !pool.Contains(i));
                if (lost > 0) { missed.Add($"{name} 少 {lost} 件"); }
                // Each candidate once: the stock count adds one per candidate, a duplicate would make supplies look plentiful.
                if (raw.Count > pool.Count) { missed.Add($"{name} 重複 {raw.Count - pool.Count} 件"); }
            }
            string size = entries.Count == 0 ? "沒有配裝項目" : $"每項平均看 {walked / (double)entries.Count:0} 件，整個清單 {Item.ItemList.Count} 件";
            string scope = entries.Count < all ? $"自動自檢抽 {entries.Count}／{all} 個" : $"{entries.Count} 個";
            Check($"補貨索引：{scope}配裝項目的候選包含所有符合的物品、每件只算一次（{size}）", missed.Count == 0, string.Join("；", missed.Take(4)));
        }

        /// <summary>No bot holds two of Gun / Watch / Helm at once (a parked one beside the lease that parked it is allowed).</summary>
        private static void OneStationEach(List<BoardLease> seats)
        {
            var twice = seats.Where(l => l.State != LeaseState.Parked).GroupBy(l => l.Bot).Where(g => g.Count() > 1)
                .Select(g => $"{g.Key.Name}：{string.Join("、", g.Select(l => $"{WorkKinds.Label(l.Kind)} {l.Key}"))}").ToList();
            Check($"砲位／值班／駕駛：沒有 bot 同時拿兩個（{seats.Count} 個租約）", twice.Count == 0, string.Join("；", twice.Take(4)));
        }

        /// <summary>
        /// Players are never assigned a station, and a seat a player has sat at past the grace has no bot's lease: a turret
        /// (its post, the second gunner, the watch there) and the helm.
        /// </summary>
        private static void StationsPlayers(List<BoardLease> seats)
        {
            var onPlayer = seats.Where(l => PlayerWatch.IsHuman(l.Bot) || !l.Bot.IsBot).Select(l => $"{l.Bot.Name}：{WorkKinds.Label(l.Kind)} {l.Key}").ToList();
            Check("砲位／值班／駕駛：沒有租約給玩家", onPlayer.Count == 0, string.Join("；", onPlayer.Take(4)));
            var taken = new List<string>();
            var duty = Gunnery.Duty;
            foreach (var g in Gunnery.Guns)
            {
                double player = Gunnery.PlayerFor(g);
                if (player < PlayerSeatLimit) { continue; }
                foreach (var l in seats.Where(l => l.Kind == WorkKind.Gun && l.Key.Target == g.Item.ID && l.State != LeaseState.Parked))
                {
                    taken.Add($"{g.Name}：玩家坐了 {player:0} 秒，{l.Bot.Name} 還拿著{(l.Key.Sub == 1 ? "第二砲手" : "砲位")}");
                }
                bool watching = duty.WatchGun == g && duty.Watcher != null && seats.Any(l => l.Kind == WorkKind.Watch && l.Bot == duty.Watcher && l.State != LeaseState.Parked);
                if (watching) { taken.Add($"{g.Name}：玩家坐了 {player:0} 秒，{duty.Watcher.Name} 還在那裡值班"); }
            }
            var helm = HelmWatch.Duty;
            if (helm.Lease != null && helm.Lease.State != LeaseState.Parked && helm.PlayerFor >= PlayerSeatLimit)
            {
                taken.Add($"駕駛台：玩家開了 {helm.PlayerFor:0} 秒，{helm.Lease.Bot?.Name} 還拿著駕駛");
            }
            Check($"砲位／駕駛：玩家坐下 {PlayerSeatLimit:0} 秒後，那個位子沒有 bot 的租約", taken.Count == 0, string.Join("；", taken.Take(4)));
        }

        /// <summary>A post's or the helm's lease whose holder has been doing something else for over 15 s is parked (presence works).</summary>
        private static void StationsAway()
        {
            var stale = new List<string>();
            foreach (var (lease, away) in Gunnery.SeatLeases().Where(x => x.Lease.Kind == WorkKind.Gun))
            {
                if (lease.State == LeaseState.Parked || away <= StationAwayLimit) { continue; }
                stale.Add($"{lease.Bot?.Name} 的{(lease.Key.Sub == 1 ? "第二砲手" : "砲位")}（{lease.Key}）：在做 {Executor.Trips.Describe(StationManager(lease.Bot)?.CurrentObjective)} 已 {away:0} 秒");
            }
            var helm = HelmWatch.Duty;
            if (helm.Lease != null && helm.Lease.State != LeaseState.Parked && helm.Away > StationAwayLimit)
            {
                stale.Add($"{helm.Lease.Bot?.Name} 的駕駛：在做 {Executor.Trips.Describe(StationManager(helm.Lease.Bot)?.CurrentObjective)} 已 {helm.Away:0} 秒");
            }
            if (stale.Count > 0) { Journal.Problem($"租約逾時沒收回：{string.Join("；", stale.Take(3))}"); }
            Check("砲位／駕駛：去做別的超過 15 秒的租約都已暫停或收回", stale.Count == 0, string.Join("；", stale.Take(4)));
        }

        /// <summary>
        /// The last battle-station plan made in play, planned again with the board's costs at minds strength 0 and with
        /// Gunnery's own planner's (2.20.7's rule; Gun/Watch move onto the board in 2.22.10): the same seats, except where the bot (or the one it traded the seat with) holds a lease or a tether.
        /// </summary>
        private static void SeatPlanSmoke()
        {
            var last = Gunnery.LastPlan;
            if (last.Result.Length == 0 || last.Bots.Count == 0)
            {
                if (!liveRun) { Log("砲位：這回合還沒有做過戰鬥崗位的規劃，略過「工作板的花費 = 砲位自己的規劃」的比較"); }
                return;
            }
            var (legacy, board) = Gunnery.LastPlanHands(Timing.TotalTime);
            float sw = Gunnery.Settings.SwitchCost;
            var oldSeats = Gunnery.AssignSeats(last.GunViews, legacy, last.Seats, sw);
            var newSeats = Gunnery.AssignSeats(last.GunViews, board, last.Seats, sw);
            var wrong = new List<string>();
            for (int i = 0; i < oldSeats.Length && i < newSeats.Length && i < last.Bots.Count; i++)
            {
                if (oldSeats[i] == newSeats[i]) { continue; }
                var bot = last.Bots[i];
                // The bot that has this bot's seat in the other plan (or took the one it lost).
                int other = newSeats[i] >= 0 ? Array.IndexOf(oldSeats, newSeats[i]) : Array.IndexOf(newSeats, oldSeats[i]);
                if (StationExplained(bot) || (other >= 0 && other < last.Bots.Count && StationExplained(last.Bots[other]))) { continue; }
                wrong.Add($"{bot?.Name}：砲位自己的規劃會坐 {StationSeatName(last.Guns, oldSeats[i])}，工作板坐 {StationSeatName(last.Guns, newSeats[i])}（沒有租約或栓繩可以解釋）");
            }
            Check($"砲位：上次的崗位規劃用工作板的花費（心智強度 0）和砲位自己的規劃坐法一樣（{last.Bots.Count} 人、{last.Guns.Count} 座）", wrong.Count == 0, string.Join("；", wrong.Take(4)));
        }

        /// <summary>A difference in the seats is the board's on purpose: the bot holds a lease, a tether, the damage reserve, or a parked lease.</summary>
        private static bool StationExplained(Character c) =>
            c != null && (Leases.Of(c) != null || Leases.TetherOf(c) != null || Gunnery.HoldsReserve(c) || Leases.All(c).Any(l => l.State == LeaseState.Parked));

        /// <summary>A turret's name in the plan's list, or "not posted".</summary>
        private static string StationSeatName(IReadOnlyList<Gunnery.Gun> guns, int i) => i >= 0 && i < guns.Count ? guns[i].Name : "（不上砲）";

        /// <summary>
        /// At minds strength 0 the draft of every hand on this crew is bit-for-bit the same with the mind's term and without
        /// it (the planner's real path through Minds.Term). At another strength the differences are only listed.
        /// </summary>
        private static void DraftTermSmoke()
        {
            var cand = Gunnery.Guns.Where(g => g?.Item != null && !g.Item.Removed && g.Controller != null).Take(Gunnery.MaxPlanGuns).ToList();
            var crew = Gunnery.PostCrew();
            if (cand.Count == 0 || crew.Count == 0) { return; }
            double now = Timing.TotalTime;
            var with = Gunnery.HandsFor(crew, cand, now, board: true, minds: true);
            var without = Gunnery.HandsFor(crew, cand, now, board: true, minds: false);
            if (Minds.Strength != 0f)
            {
                if (!liveRun)
                {
                    var moved = crew.Select((c, i) => (c, d: with[i].Draft - without[i].Draft)).Where(x => x.d != 0f).Select(x => $"{x.c.Name} {x.d:+0.#;-0.#} 秒");
                    Log($"砲位：心智強度 {Minds.Strength:0.##}，心智讓徵召花費變動：{string.Join("、", moved.DefaultIfEmpty("沒有"))}");
                }
                return;
            }
            var differ = crew.Select((c, i) => (c, a: with[i].Draft, b: without[i].Draft))
                .Where(x => BitConverter.SingleToInt32Bits(x.a) != BitConverter.SingleToInt32Bits(x.b)).Select(x => $"{x.c.Name}：{x.a} ≠ {x.b}").ToList();
            Check($"砲位：心智強度 0 時徵召花費和不算心智時完全一樣（{crew.Count} 人、{cand.Count} 座）", differ.Count == 0, string.Join("；", differ.Take(4)));
        }

        /// <summary>The bot's objective manager (null: no AI).</summary>
        private static AIObjectiveManager StationManager(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;
    }
}
