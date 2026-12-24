// 2.23.0 K4 (SPEC-2.23.0 §4). The module, a haul's record, the claims the other features ask, and what the player reads. The
// piles are found in BulkHaul.Find.cs, the crate in BulkHaul.Crates.cs, the board and the residents in BulkHaul.Board.cs, the
// deconstructor in BulkHaul.Machine.cs, a crate put down in BulkHaul.SetDown.cs; the walking is AIObjectiveBulkHaul.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 大批搬運 (2.23.0, &lt;StockFixes bulkhaul&gt;): when at least &lt;StockFixes bulkmin&gt; pieces with the same way out (the
    /// deconstructor, a refill shelf, the empties bin) lie away from it, one bot takes an empty crate, gathers them on one round,
    /// carries it there, unloads it piece by piece and takes the crate back. Refilling and recycling still come first
    /// (<see cref="Empties"/> decides where a piece goes); this is only the carrying. A crate itself never goes into the
    /// deconstructor: the machine would spill its contents into the output and destroy the crate. Interrupted, the crate is put
    /// down in a dry room, remembered, and taken up again by whoever is free.
    /// </summary>
    internal static partial class BulkHaul
    {
        /// <summary>The module, after the empties (whose survey names the piles).</summary>
        internal static Module Register()
        {
            HomeBacklog.Register("大批搬運", () => hauls.Count(h => !h.AwaitsMachine));
            Household.Register(Household.EmptiesName, 80, Row);
            return new Module("大批搬運")
            {
                Tick = (m, c) => Update(),
            };
        }

        /// <summary>The console tag.</summary>
        private const string Tag = "回收";
        /// <summary>The step runs this often (game seconds).</summary>
        private const double StepEvery = 1.0;
        /// <summary>Piles are looked for this often.</summary>
        private const double FindEvery = 5.0;
        /// <summary>Hauls at once at most (one pile, a second pair of hands).</summary>
        private const int MaxHauls = 2;
        /// <summary>A haul nobody takes up for this long is given up (its pieces go one by one again).</summary>
        private const double GiveUpAfter = 600.0;
        /// <summary>A haul whose runs failed this often is given up.</summary>
        private const int MaxFailures = 2;

        /// <summary>Why the pieces go where they go.</summary>
        internal enum Pile
        {
            /// <summary>The empties' own exit (Empties.PlanFor).</summary>
            Empties,
            /// <summary>The players' decon bin.</summary>
            DeconBin,
            /// <summary>Marked for deconstruction by a player.</summary>
            Marked,
        }

        /// <summary>One pile on its way: what is left to gather, what is in the crate, whose run it is.</summary>
        internal sealed class Haul
        {
            /// <summary>Why the pieces go.</summary>
            public Pile From;
            /// <summary>The way out: the deconstructor (null: a container).</summary>
            public Deconstructor Machine;
            /// <summary>The container it is unloaded into (the machine's input, a shelf, the bin).</summary>
            public ItemContainer To;
            /// <summary>The pieces go onto the other home place's shelf (their origin is written on them).</summary>
            public bool Cross;
            /// <summary>Pieces still to gather.</summary>
            public readonly List<Item> Left = new List<Item>();
            /// <summary>Pieces put into the crate and not delivered yet.</summary>
            public readonly HashSet<Item> Load = new HashSet<Item>();
            /// <summary>The crate, its container component, and where it came from.</summary>
            public Item Crate;
            /// <summary>The crate's own container.</summary>
            public ItemContainer Box;
            /// <summary>What the crate stood in (null: on the floor).</summary>
            public Item CrateHome;
            /// <summary>The room the crate came from.</summary>
            public Hull CrateRoom;
            /// <summary>Where the crate stood (world).</summary>
            public Vector2 CrateAt;
            /// <summary>The home place the pieces belong to (what a machine makes of them is recorded to it).</summary>
            public HomePlace Side;
            /// <summary>Some of it is in our station (the station gate, a recall ends it).</summary>
            public bool Station;
            /// <summary>All of it is in our station: a resident may do it.</summary>
            public bool StationOnly;
            /// <summary>The one container every piece came from (null: several, or the floor): a given-up haul's load goes back there.</summary>
            public Item Source;
            /// <summary>Given up, and why: only the load and the crate are brought back, once (BulkHaul.Return.cs).</summary>
            public bool Returning;
            /// <summary>Why it was given up (null: it wasn't).</summary>
            public string GaveUp;
            /// <summary>The crate is on its way to the exit (else it is being filled).</summary>
            public bool Delivering;
            /// <summary>Who is on it (null: nobody).</summary>
            public Character Bot;
            /// <summary>Whose run ended while the crate was in hand (null: nobody): it is put down (BulkHaul.SetDown.cs), and since when.</summary>
            public Character Leaving;
            /// <summary>Since when <see cref="Leaving"/> should put it down.</summary>
            public double LeavingSince;
            /// <summary><see cref="Bot"/> is a resident of the station (no lease; StationHands has the job).</summary>
            public bool Resident;
            /// <summary>The run under way.</summary>
            public AIObjectiveBulkHaul Run;
            /// <summary>The current run's start.</summary>
            public double RunSince;
            /// <summary>Nobody has been on it since (game seconds).</summary>
            public double IdleSince;
            /// <summary>Something was last done (a piece moved, a place reached).</summary>
            public double ProgressAt;
            /// <summary>The run ended by its own time limit.</summary>
            public bool TimedOut;
            /// <summary>Waiting for the machine: nobody is wanted until it can take pieces.</summary>
            public bool AwaitsMachine;
            /// <summary>Seconds somebody worked on it.</summary>
            public double Worked;
            /// <summary>Pieces at the start, delivered, left out.</summary>
            public int Pieces, Done, Out;
            /// <summary>The estimate for one piece per trip and with the crate (seconds).</summary>
            public float OneByOne, Expected;
            /// <summary>Failed runs.</summary>
            public int Failures;
            /// <summary>2.26.2: how often a resident brought it to the dock (a crate that doesn't get there is the crew's).</summary>
            public int DockRuns;
            /// <summary>2.26.2: the residents' part at the last look (<see cref="HandPartOf"/>: null none, true only as far as the dock).</summary>
            public bool? HandPart;
            /// <summary>Over: forgotten at the next step.</summary>
            public bool Over;
            /// <summary>Its board job (built once).</summary>
            public BoardJob Job;

            /// <summary>"氧氣罐 ×20" (the first kind, and how many in all).</summary>
            public string What;
        }

        /// <summary>The hauls under way or waiting.</summary>
        private static List<Haul> hauls => Mine.hauls;
        /// <summary>Everything a haul counts on: its pieces and its crate.</summary>
        private static HashSet<Item> claims => Mine.claims;
        /// <summary>When the step and the look for piles are due.</summary>
        private static ref double nextStep => ref Mine.nextStep;
        private static ref double nextFind => ref Mine.nextFind;
        /// <summary>This round: hauls finished, pieces delivered, seconds worked, the one-by-one estimate for those pieces.</summary>
        private static ref int finished => ref Mine.finished;
        private static ref int pieces => ref Mine.pieces;
        /// <summary>This round's seconds.</summary>
        private static ref double worked => ref Mine.worked;
        private static ref double estimated => ref Mine.estimated;

        /// <summary>The switch and CWP are on, on the server.</summary>
        internal static bool On => Fixes.BulkHaul.On && Config.Enabled && Config.IsAuthority;

        /// <summary>
        /// The item belongs to a haul (a piece waiting or in the crate, or the crate): nobody else tidies, sorts, moves or marks it
        /// off, vanilla's cleanup and deconstruct order included (FloorSweep's filter). No allocation.
        /// </summary>
        internal static bool Claims(Item item) => claims.Count > 0 && item != null && claims.Contains(item);

        /// <summary>Adds everything a haul counts on to a planner's claimed set (Fabrication.ClaimedItems).</summary>
        internal static void AddClaims(HashSet<Item> into) => into.UnionWith(claims);

        /// <summary>The bot hauls something in our station (one of the station's workers for the gate, like an empties trip).</summary>
        internal static bool OnStationJob(Character c)
        {
            foreach (var h in hauls) { if (h.Bot == c && h.Station) { return true; } }
            return false;
        }

        /// <summary>2.26.2: a pile is on its way to a deconstructor: single pieces for it wait for their crate.</summary>
        internal static bool OnMachine
        {
            get
            {
                foreach (var h in hauls) { if (!h.Over && h.Machine != null) { return true; } }
                return false;
            }
        }

        /// <summary>The players' decon bin is being carried off by crate: no single trips for its pieces meanwhile (DeconBins.Publish).</summary>
        internal static bool OnDeconBin
        {
            get
            {
                foreach (var h in hauls) { if (h.From == Pile.DeconBin && !h.Over) { return true; } }
                return false;
            }
        }

        /// <summary>Once a second from the per-bot hook: the machines watched, the runs followed, new piles looked for.</summary>
        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextStep, now, StepEvery)) { return; }
            try
            {
                WatchMachines(now);
                for (int i = hauls.Count - 1; i >= 0; i--) { Follow(hauls[i], now); }
                for (int i = hauls.Count - 1; i >= 0; i--) { if (hauls[i].Over && hauls[i].Leaving == null) { Forget(hauls[i]); } }
                if (!MayRun(null) || !Cadence.Due(ref nextFind, now, FindEvery)) { return; }
                FindPiles(now);
            }
            catch (Exception e) { ModLog.Error("BulkHaul.Update", e); }
        }

        /// <summary>
        /// Hauling goes on: the switch on, peace, no station alarm, and for one that reaches into the station no departure recall
        /// (<paramref name="h"/> null: may a new one start). Why not in <see cref="WhyStop"/>.
        /// </summary>
        private static bool MayRun(Haul h) => WhyStop(h) == null;

        /// <summary>Why a haul has to stop now (null: it may go on).</summary>
        private static string WhyStop(Haul h)
        {
            if (!On) { return "bulkhaul 關了"; }
            if (StationAlarm.On) { return "哨站警報"; }
            if (!Empties.Peaceful) { return "不是平時了"; }
            return h != null && h.Station && (HomeScope.Recall || !HomeScope.Joined) ? "要出港了" : null;
        }

        /// <summary>
        /// One haul's second: a run that left its bot's list without the board or the residents saying so is closed, a crate still in
        /// the hands of a bot that turned to something else is put down, and a haul that lost its takers is given up (its crate still
        /// goes home, once); one that lost its crate, or reaches into the station we are leaving, ends.
        /// </summary>
        private static void Follow(Haul h, double now)
        {
            FollowResident(h);
            SetDownIfLeft(h, now);
            if (h.Over || h.Bot != null) { return; }
            string why = !On ? "bulkhaul 關了" : LostCrate(h);
            // The recall has its own rules for what lies on which side, and undocked the station is out of reach: nothing stays claimed.
            if (why == null && h.Station && (HomeScope.Recall || !HomeScope.Joined)) { why = HomeScope.Recall ? "要出港了" : "已經離開哨站"; }
            if (why != null) { End(h, why, now); return; }
            // An alarm or a fight is no lack of takers.
            if (WhyStop(h) != null) { h.IdleSince = now; return; }
            if (h.AwaitsMachine) { AwaitMachine(h, now); }
            if (!h.AwaitsMachine && now - h.IdleSince > GiveUpAfter) { why = h.Machine != null && WhyBusy(h.Machine) is string busy ? $"等了 {GiveUpAfter / 60:0} 分鐘，{busy}" : $"{GiveUpAfter / 60:0} 分鐘沒有人接手"; }
            if (why == null && h.Failures >= (h.Returning ? 1 : MaxFailures)) { why = $"試了 {h.Failures} 次都沒做成"; }
            if (why != null) { GiveUp(h, why, now); }
        }

        /// <summary>The crate is gone or someone else has it (null: it is still ours to use).</summary>
        private static string LostCrate(Haul h)
        {
            if (h.Crate == null || h.Crate.Removed) { return "箱子不見了"; }
            if (h.Crate.GetRootInventoryOwner() is Character holder && holder != h.Bot && holder != h.Leaving) { return $"{holder.Name} 拿走了箱子"; }
            return HomeScope.IsHome(h.Crate.Submarine) ? null : "箱子不在家裡";
        }

        /// <summary>A haul ends: said with its numbers, its pieces everyone's again; one that failed rests before the next pile like it.</summary>
        internal static void End(Haul h, string failed, double now)
        {
            if (h.Over) { return; }
            h.Over = true;
            // Everything delivered, only the crate didn't get home: the haul is done, the crate is named.
            string crate = "";
            if (failed != null && h.GaveUp == null && h.Done > 0 && h.Left.Count + h.Load.Count == 0)
            {
                if (h.Crate == null || h.Crate.Removed || !CrateBack(h)) { crate = $"；{h.Crate?.Name}沒放回原處（{failed}）"; }
                failed = null;
            }
            if (h.Done > 0)
            {
                finished++;
                pieces += h.Done;
                worked += h.Worked;
                estimated += h.OneByOne * h.Done / Math.Max(1, h.Pieces);
            }
            string per = h.Done > 0 ? $"{h.Done}/{h.Pieces} 件，{h.Worked:0} 秒，每件 {h.Worked / h.Done:0.#} 秒（估計一件一件搬每件 {h.OneByOne / Math.Max(1, h.Pieces):0.#} 秒）" : $"一件都沒搬到（{h.Pieces} 件）";
            if (failed != null && !HomeScope.Recall) { rest[(h.From, h.Side)] = now + GiveUpAfter; }
            else if (failed == null && h.From == Pile.Empties) { Empties.LookAgain(now); }
            Journal.Note(Tag, $"大批搬運{(failed == null ? "做完了" : $"停下：{failed}")}：{h.What} → {Where(h)}，{per}{(h.Out > 0 ? $"；{h.Out} 件拿不到或不能處理" : "")}" +
                $"{(h.Load.Count > 0 ? $"；{h.Load.Count} 件還在箱子裡，照平常收" : "")}{crate}", always: true);
        }

        /// <summary>Takes an ended haul off the list and rebuilds the claims.</summary>
        private static void Forget(Haul h)
        {
            hauls.Remove(h);
            claims.Clear();
            foreach (var other in hauls)
            {
                claims.UnionWith(other.Left);
                claims.UnionWith(other.Load);
                claims.Add(other.Crate);
            }
        }

        /// <summary>"解構儀 @ 工作間".</summary>
        private static string Where(Haul h) => h.To?.Item is Item to ? $"{to.Name} @ {Storage.HullName(to.CurrentHull)}" : "?";

        /// <summary>
        /// The household list's row (null: nothing to say): who carries what (2.26.2: every haul), how much is left to take apart, what
        /// waits, or what only a player can decide.
        /// </summary>
        private static HouseRow? Row()
        {
            var live = hauls.Where(x => !x.Over).ToList();
            int scrap = Empties.ScrapLeft;
            var left = scrap > 0 ? Worded.Line("house.row.scrapleft", "哨站用完的還有 [n] 件要拆", ("n", $"{scrap}")) : default;
            // The manager's words (2.26.2): what is left, one haul of it, and what would help.
            var pile = scrap > 0 ? Worded.Line("house.brief.pile", "哨站堆了 [n] 件用完的東西要拆", ("n", $"{scrap}")) : default;
            string ask = null;
            bool aboard = false, ashore = false;
            if (scrap > 0) { MachinesNow(out aboard, out ashore); }
            // Nothing is bought unasked: what would help is said.
            if (scrap >= ManyLeft && aboard && !ashore)
            {
                var own = Worded.Line("house.row.ownmachine", "哨站裝一台拆解機，居民就能自己拆");
                left = Worded.Join("；", "; ", new[] { left, own });
                ask = own.Said;
            }
            if (live.Count > 0)
            {
                var words = Worded.Join("；", "; ", live.Select(Carrying).Append(left));
                bool busy = live.Any(h => h.Bot != null);
                words = Worded.Line("house.row.empties", "空罐：[what]", ("what", words));
                return new HouseRow(words.Zh, busy ? HouseBy.Crew : HouseBy.Queued, HouseWeight.Empties, words.Said,
                    Worded.Join("，", ", ", new[] { pile, Carrying(live.Find(h => h.Bot != null) ?? live[0]) }).Said, ask);
            }
            if (scrap > 0)
            {
                bool any = aboard || ashore;
                if (!any)
                {
                    left = Worded.Join("，", ", ", new[] { left, Worded.Line("house.row.nomachine", "家裡沒有能用、有電的拆解機") });
                    ask = left.Said;
                }
                var words = Worded.Line("house.row.empties", "空罐：[what]", ("what", left));
                return new HouseRow(words.Zh, any ? HouseBy.Queued : HouseBy.Player, HouseWeight.Empties, words.Said, any ? Worded.Join("，", ", ", new[] { pile, Household.Soon() }).Said : null, ask);
            }
            int due = Empties.DueCount, rods = Empties.SpentRodsLeft, waiting = Empties.WaitingInPlace;
            if (due > 0) { return new HouseRow($"空罐：{due} 件要回收{(waiting > 0 ? $"，{waiting} 件等充" : "")}", HouseBy.Queued, HouseWeight.Empties, brief: Lines.Get("house.brief.empties", "有 [n] 件空罐等著回收", ("n", $"{due}"))); }
            if (rods + waiting == 0) { return null; }
            return new HouseRow($"空罐：{waiting} 件等充（這裡沒有會充的架子：裝一個，或帶回船上充）、用完的燃料棒 {rods}；不留的放進拆解箱，船員會整箱拿去拆", HouseBy.Player, HouseWeight.Empties, ask: waiting > 0
                ? Lines.Get("house.brief.shelf", "有 [n] 件空罐等著充，這裡沒有會充的架子，裝一個或帶回船上", ("n", $"{waiting}"))
                : Lines.Get("house.brief.rods", "用完的燃料棒不留的話，放進拆解箱就會有人拿去拆"));
        }

        /// <summary>From this many used-up things on, a deconstructor of the station's own is worth a word.</summary>
        private const int ManyLeft = 60;

        /// <summary>Is there a working deconstructor with power on the sub, and in the station (never a resident's)?</summary>
        private static void MachinesNow(out bool aboard, out bool ashore)
        {
            aboard = ashore = false;
            foreach (var item in ItemScan.Of(ScanBucket.Deconstructor))
            {
                if (item.Removed || item.Condition <= 0f || HomeScope.IsHarborMachine(item) || item.GetComponent<Deconstructor>()?.HasPower != true) { continue; }
                var place = HomeScope.PlaceOf(item.Submarine);
                aboard |= place == HomePlace.Sub;
                ashore |= place == HomePlace.Station;
            }
        }

        /// <summary>One haul in words: who carries it, how many pieces, where to; or what it waits for.</summary>
        private static Worded Carrying(Haul h)
        {
            var n = $"{h.Left.Count + h.Load.Count}";
            var to = h.To?.Item?.Name ?? "?";
            if (h.Bot != null) { return Worded.Line("house.row.haul", "[name] 整箱搬 [n] 件去 [to]", ("name", h.Bot.Name), ("n", n), ("to", to)); }
            return h.AwaitsMachine ? Worded.Line("house.row.haulmachine", "[n] 件在等 [to]空出來", ("n", n), ("to", to)) : Worded.Line("house.row.haulhands", "[n] 件等人搬去 [to]", ("n", n), ("to", to));
        }

        /// <summary>cwp_status.</summary>
        internal static string Summary() => !Fixes.BulkHaul.On ? "大批搬運：關閉"
            : $"大批搬運：做完 {finished} 趟、{pieces} 件{(pieces > 0 ? $"、每件 {worked / pieces:0.#} 秒（一件一件搬估計 {estimated / pieces:0.#}）" : "")}" +
                string.Concat(hauls.Select(h => $"｜{h.What} → {Where(h)}：{h.Bot?.Name ?? (h.AwaitsMachine ? "等機器" : "等人")}，剩 {h.Left.Count}＋箱裡 {h.Load.Count}"));

        /// <summary>The round line "[CWP 回合] …" (null: no haul this round).</summary>
        internal static string RoundLine() => finished == 0 ? null
            : $"大批搬運：{finished} 趟、{pieces} 件，每件 {worked / Math.Max(1, pieces):0.#} 秒（一件一件搬估計 {estimated / Math.Max(1, pieces):0.#} 秒）";

        /// <summary>The round's numbers for the RESULT line: hauls, pieces, seconds worked, the one-by-one estimate (seconds).</summary>
        internal static (int Hauls, int Pieces, int Seconds, int Estimate) Result() => (finished, pieces, (int)worked, (int)estimated);
    }
}
