using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 保養巡檢 (the upkeep round, 2.20.7, modelled on the medic's ward round). Every &lt;Upkeep interval&gt; seconds in quiet
    /// times one engineer, mechanic or assistant (taking turns, the one whose last round is longest ago) walks home's
    /// rooms: the sub's, then our station's while it is joined and its gate lets the bot go (HomeScope.WhyNotAt). Being
    /// there is what makes the crew know (awareness: a worn device is only noticed by looking), so what is broken or
    /// leaking on the way is reported the usual way and the overhaul may take the worn ones; what the round found (devices,
    /// leaks, machines running low, empty tanks) is one console line at the end, and the station's restock is looked at
    /// right after. Anything more important interrupts (<see cref="AIObjectiveUpkeepRound"/> ranks at &lt;Upkeep
    /// roundpriority&gt;, below the ward round and the watch); the round goes on afterwards with the rooms left.
    /// </summary>
    internal static partial class Upkeep
    {
        /// <summary>Seconds spent on getting to one room before the round moves on.</summary>
        private const double RoomLimit = 60.0;
        /// <summary>Seconds the walker stands in a room it walked to (rooms it passes through count at once).</summary>
        internal const float LookTime = 1.5f;
        /// <summary>A round nobody worked on for this long, or that began this long ago, is closed with what was seen.</summary>
        private const double RoundStall = 300.0, RoundMax = 1500.0;

        /// <summary>One round: the walker, the rooms left, what came of the others.</summary>
        private sealed class Walk
        {
            public Character Walker;
            public readonly List<Hull> Due = new List<Hull>();
            public Hull Target;
            public double Spent;
            public float Looked;
            public double Started, LastWorked;
            /// <summary>
            /// 2.21 (back in 2.22.7 recheck 2, r2a-5; jobswave2 off): its Errand lease expired (the walker hasn't been at it for the
            /// class's limit): closed like a stalled round.
            /// </summary>
            public bool Lapsed;
            public int SubRooms, StationRooms, Worn, Leaks, Empties;
            public readonly List<string> Broken = new List<string>();
            public readonly List<string> LowMachines = new List<string>();
            public readonly List<string> Missed = new List<string>();
            /// <summary>2.22.5 (K4, survey): the rooms recovery asked to see first (<see cref="InsertFirst"/>), still due.</summary>
            public readonly HashSet<Hull> First = new HashSet<Hull>();
        }

        /// <summary>2.22.5 (K4): a request to see rooms first is dropped this long after it was last asked (recovery asks every second).</summary>
        private const double AskKeep = 60.0;
        /// <summary>2.22.5 (K4): a room the round saw this recently isn't put back on it by a request.</summary>
        private const double SeenRecently = 10.0;
        /// <summary>2.22.5 (K4): rooms recovery asked to see first before a round could start (moved into the next round).</summary>
        private static List<Hull> askedFirst => Mine.askedFirst;
        /// <summary>2.22.5 (K4): when <see cref="askedFirst"/> was last asked for, and why (the round's first line says it).</summary>
        private static ref double askedAt => ref Mine.askedAt;
        /// <summary>2.22.5 (K4): what asked for the rooms first ("破洞 機艙").</summary>
        private static ref string askedWhy => ref Mine.askedWhy;
        /// <summary>2.22.5 (K4): when the round last saw each room (<see cref="Visited"/>).</summary>
        private static Dictionary<Hull, double> visitedAt => Mine.visitedAt;
        /// <summary>2.22.5 (K4): the due rooms asked first (reused by <see cref="NextRoom"/>).</summary>
        private static readonly List<Hull> firstDue = new List<Hull>();

        /// <summary>2.22.5 (K4): rooms asked first that the round saw this round (the round line's 事故後先巡).</summary>
        internal static int FirstVisited { get => Mine.FirstVisited; private set => Mine.FirstVisited = value; }

        private static ref Walk walk => ref Mine.walk;
        private static Dictionary<Character, double> lastWalked => Mine.lastWalked;
        /// <summary>Hulls with a waypoint in them (rooms a bot can be sent to), per sub, built once per round of the game.</summary>
        private static HashSet<Hull> walkable => Mine.walkable;
        private static ref double lastRoundStart => ref Mine.lastRoundStart;
        private static ref int rounds => ref Mine.rounds;
        private static ref int roomsSeen => ref Mine.roomsSeen;
        private static ref int roundFinds => ref Mine.roundFinds;
        private static ref string roundBusy => ref Mine.roundBusy;
        private static ref string lastRoundLine => ref Mine.lastRoundLine;

        private static void ResetRound()
        {
            walk = null;
            roundJob = null;
            roundDue = false;
            lastWalked.Clear();
            walkable.Clear();
            // The first round comes an interval into the game round.
            lastRoundStart = GameClock.Now;
            rounds = roomsSeen = roundFinds = 0;
            roundBusy = lastRoundLine = null;
            askedFirst.Clear();
            askedAt = double.NegativeInfinity;
            askedWhy = null;
            visitedAt.Clear();
            firstDue.Clear();
            FirstVisited = 0;
        }

        /// <summary>This bot has a round under way (its objective lives).</summary>
        internal static bool RoundHolds(Character c) => walk != null && walk.Walker == c;

        /// <summary>The room this walker goes to now (null: none, the round is held up or over).</summary>
        internal static Hull RoundTarget(Character c) => RoundHolds(c) && roundBusy == null && Settings.Enabled && Settings.Round ? walk.Target : null;

        /// <summary>From the objective, every frame it stands in its room: the look goes on, and the room is done after <see cref="LookTime"/>.</summary>
        internal static void RoundLook(Character c, Hull room, float deltaTime)
        {
            if (!RoundHolds(c) || walk.Target != room) { return; }
            walk.Looked += deltaTime;
            if (walk.Looked >= LookTime) { Visit(walk, room, GameClock.Now); }
        }

        /// <summary>From the objective: vanilla's walk gave up on the way (no path, a room it won't enter).</summary>
        internal static void RoundUnreachable(Character c, Hull room)
        {
            if (!RoundHolds(c) || walk.Target != room) { return; }
            walk.Missed.Add($"{Storage.HullName(room)}（走不到）");
            walk.Due.Remove(room);
            NextRoom(walk);
        }

        /// <summary>Once a second: start a round when one is due, or carry the one under way on.</summary>
        private static void StepRound(double now, double elapsed)
        {
            if (!Settings.Round)
            {
                CloseRound("巡檢關閉");
                return;
            }
            roundBusy = Busy();
            if (walk == null)
            {
                bool due = roundBusy == null && (now - lastRoundStart >= Settings.Interval || EarlyRound(now));
                // 2.22.7: with <BoardFixes jobswave2> on the round is a board job (the board picks the walker, Upkeep.RoundJobs.cs).
                roundDue = due && BoardJobs.Wave2;
                // 2.22.9 review (removal-1): the old pick only with jobswave2 off; on, with the board's jobs off, vanilla.
                if (due && BoardJobs.OldPicks) { TryStartRound(now); }
                return;
            }
            roundDue = false;
            var c = walk.Walker;
            var manager = (c?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || c.Removed || c.IsDead || !WorldState.IsAble(c) || !HomeScope.IsAtHome(c))
            {
                CloseRound($"{c?.Name} 不能繼續");
                return;
            }
            if (roundBusy == null && (manager.CurrentOrder != null || manager.ForcedOrder != null)) { roundBusy = $"{c.Name} 接到命令"; }
            // A departure recall, or the station left: its rooms are off the round (the sub's go on).
            if ((HomeScope.Recall || !HomeScope.Joined) && walk.Due.RemoveAll(h => HomeScope.PlaceOf(h.Submarine) == HomePlace.Station) > 0)
            {
                walk.Missed.Add(HomeScope.Recall ? "哨站的房間（要開船了）" : "哨站的房間（離開哨站了）");
            }
            if (roundBusy == null)
            {
                // A room walked through counts: the walker has seen it.
                if (c.CurrentHull is Hull here && walk.Due.Contains(here)) { Visit(walk, here, now); }
                if (walk == null) { return; }
                if (walk.Target == null || !walk.Due.Contains(walk.Target)) { NextRoom(walk); }
                if (walk == null) { return; }
                // 2.22.6 (jobswave2 off): vanilla throws a bot's objectives away when its orders change; the round gives it a new one.
                // On the board the walker's pinned job is granted again instead (Upkeep.RoundJobs.cs).
                if (BoardJobs.OldPicks && !manager.Objectives.Any(o => o is AIObjectiveUpkeepRound)) { manager.AddObjective(new AIObjectiveUpkeepRound(c, manager)); }
                if (manager.CurrentObjective is AIObjectiveUpkeepRound)
                {
                    walk.LastWorked = now;
                    walk.Spent += elapsed;
                    if (walk.Spent > RoomLimit && walk.Target != null) { RoundUnreachable(c, walk.Target); }
                }
            }
            if (walk != null && (now - walk.LastWorked > RoundStall || now - walk.Started > RoundMax || walk.Lapsed))
            {
                CloseRound(roundBusy ?? $"{c.Name} 一直在做別的：{Executor.Trips.Describe(manager.CurrentObjective)}");
            }
        }

        /// <summary>
        /// Who walks (the old pick, &lt;BoardFixes jobswave2&gt; off): a managed engineer, mechanic or assistant at home, free
        /// (nothing at the round's rank or above, no order), not the medic; the one whose last round is longest ago. The round
        /// job is started for it through BoardJobs.Legacy (<see cref="StartRoundFor"/>).
        /// </summary>
        private static void TryStartRound(double now)
        {
            var walker = PickWalker(now);
            if (walker == null) { return; }
            BoardJobs.Legacy(RoundJob(), () => walker); // R36 kept jobswave2 2.22.10
        }

        /// <summary>
        /// A round for <paramref name="walker"/>: the rooms, the sub's, and the station's when the gate lets this bot go there;
        /// false: no room to walk (the interval starts again).
        /// </summary>
        private static bool StartRoundFor(Character walker, double now)
        {
            var rooms = Hull.HullList.Where(h => WorldState.IsCrewSub(h.Submarine) && Walkable(walker, h)).ToList();
            int subRooms = rooms.Count;
            var station = HomeScope.Station;
            string stationNote = "";
            if (station != null && HomeScope.Joined)
            {
                string why = HomeScope.WhyNotAt(walker, station, HomeWork.Upkeep, false, quiet: true);
                if (why == null) { rooms.AddRange(Hull.HullList.Where(h => h.Submarine == station && Walkable(walker, h))); }
                else { stationNote = $"（哨站這次不去：{why}）"; }
            }
            lastRoundStart = now;
            if (rooms.Count == 0) { return false; }
            rounds++;
            walk = new Walk { Walker = walker, Started = now, LastWorked = now };
            walk.Due.AddRange(rooms);
            int first = TakeAsked(walk, now);
            Log($"{walker.Name} 開始保養巡檢（第 {rounds} 輪）：船上 {subRooms} 間{(rooms.Count > subRooms ? $"、哨站 {rooms.Count - subRooms} 間" : "")}{stationNote}" +
                $"{(first > 0 ? $"｜事故後先巡 {first} 間（{askedWhy}）" : "")}", Color.LightBlue);
            NextRoom(walk);
            return walk != null;
        }

        /// <summary>A bot that may walk a round now (<see cref="RoundJob"/>, free, at home, no order, not the medic).</summary>
        private static bool MayWalk(Character c)
        {
            if (!c.IsBot || c.IsDead || c.Removed || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { return false; }
            if (!RoundJob(c.Info?.Job?.Prefab?.Identifier.Value)) { return false; }
            var manager = ai.ObjectiveManager;
            // 2.21: the common part through the roster. A round walks every room of home: far work for a tethered bot.
            if (!RosterSweep.Free(c, new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, Settings.RoundPriority, null, FreeFlags.Far | FreeFlags.MainSub, FreeClaims.Caregiver), "Upkeep.MayWalk")) { return false; }
            if (!HomeScope.IsAtHome(c) || manager.CurrentOrder != null || manager.ForcedOrder != null || overhauls.ContainsKey(c)) { return false; }
            return Executor.Trips.Active(manager, out var info) == null || Executor.Trips.PriorityFor(info) < Settings.RoundPriority;
        }

        /// <summary>A room the round goes to: a bot can be sent there (a waypoint inside), dry enough, no crushing pressure, nothing that keeps the crew out.</summary>
        private static bool Walkable(Character walker, Hull h) =>
            !h.Removed && walkable.Contains(h) && !h.IsWetRoom && h.WaterPercentage < 50f && h.LethalPressure <= 0f && h.FireSources.Count == 0 &&
            !Hazards.KeepsOut(walker, h.WorldPosition, h);

        /// <summary>The nearest room left becomes the target (the sub's first); with none left the round is over.</summary>
        private static void NextRoom(Walk w)
        {
            var c = w.Walker;
            w.Due.RemoveAll(h => h.Removed);
            // 2.22.5 (K4, survey): the rooms recovery asked first go before the rest.
            firstDue.Clear();
            if (w.First.Count > 0)
            {
                foreach (var h in w.Due)
                {
                    if (w.First.Contains(h)) { firstDue.Add(h); }
                }
            }
            var pool = HomeScope.SubFirst(firstDue.Count > 0 ? firstDue : w.Due, h => HomeScope.PlaceOf(h.Submarine));
            firstDue.Clear();
            int next = Rounds.Next(pool.Select(h => ((int)h.ID, h.WorldPosition.X - c.WorldPosition.X, h.WorldPosition.Y - c.WorldPosition.Y)).ToList());
            w.Target = next < 0 ? null : pool[next];
            w.Spent = 0;
            w.Looked = 0f;
            if (w.Target == null) { CloseRound(null); }
        }

        /// <summary>
        /// The round ends (done, or <paramref name="interrupted"/>): one console line with the rooms seen and what was
        /// found; the walker's turn is over, and the station's restock is looked at now.
        /// </summary>
        private static void CloseRound(string interrupted)
        {
            var w = walk;
            walk = null;
            if (w == null) { return; }
            if (w.Walker != null) { lastWalked[w.Walker] = GameClock.Now; }
            // Recheck 2 (r2b-2): due now, not 0 (Cadence.Due reads 0 as a round start and would wait its offset first).
            nextRestock = GameClock.Now;
            lastRoundLine = RoundLine(w, interrupted);
            int finds = w.Broken.Count + w.Worn + w.Leaks + w.LowMachines.Count + w.Empties;
            roundFinds += finds;
            Log(lastRoundLine, finds > 0 ? Color.Orange : interrupted != null ? Color.LightBlue : Color.LightGreen);
        }

        /// <summary>The round's console line.</summary>
        private static string RoundLine(Walk w, string interrupted)
        {
            var finds = new List<string>();
            if (w.Broken.Count > 0) { finds.Add($"待修 {w.Broken.Count}（{string.Join("、", w.Broken.GroupBy(n => n).Take(4).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key))}）"); }
            if (w.Worn > 0) { finds.Add($"磨損可整修 {w.Worn}"); }
            if (w.Leaks > 0) { finds.Add($"破洞 {w.Leaks}"); }
            if (w.LowMachines.Count > 0) { finds.Add($"機器要補 {w.LowMachines.Count}（{string.Join("、", w.LowMachines.Take(3))}）"); }
            if (w.Empties > 0) { finds.Add($"空罐 {w.Empties}"); }
            int seen = w.SubRooms + w.StationRooms;
            return $"保養巡檢第 {rounds} 輪{(interrupted != null ? $"中斷（{interrupted}）" : "完畢")}：{w.Walker?.Name} 看了 {seen} 間" +
                $"（船上 {w.SubRooms}{(w.StationRooms > 0 ? $"、哨站 {w.StationRooms}" : "")}）｜{(finds.Count == 0 ? "沒有發現" : $"發現：{string.Join("、", finds)}")}" +
                $"{(w.Missed.Count > 0 ? $"｜沒去成：{string.Join("、", w.Missed.Take(4))}{(w.Missed.Count > 4 ? $" 等 {w.Missed.Count} 間" : "")}" : "")}" +
                $"{(w.Due.Count > 0 ? $"｜還有 {w.Due.Count} 間沒看" : "")}";
        }

        /// <summary>cwp_status: the upkeep round.</summary>
        private static string RoundSummary()
        {
            if (!Settings.Round) { return "保養巡檢：關閉"; }
            double now = GameClock.Now;
            string state = walk != null
                ? (roundBusy != null ? $"暫停（{roundBusy}）" : $"{walk.Walker?.Name} 巡檢中{(walk.Target != null ? $" → {Storage.HullName(walk.Target)}" : "")}") + $"，還有 {walk.Due.Count} 間"
                : roundBusy != null ? $"現在不巡（{roundBusy}）"
                : now - lastRoundStart < Settings.Interval ? $"下一輪最快 {Settings.Interval - (now - lastRoundStart):0} 秒後" : "等有空的工程師、機械師或助手";
            return $"保養巡檢：第 {rounds} 輪、看了 {roomsSeen} 間、找到 {roundFinds} 項（每 {Settings.Interval:0} 秒一輪）｜{state}" +
                $"{(lastRoundLine != null ? $"｜上一輪：{lastRoundLine}" : "")}";
        }
    }
}
