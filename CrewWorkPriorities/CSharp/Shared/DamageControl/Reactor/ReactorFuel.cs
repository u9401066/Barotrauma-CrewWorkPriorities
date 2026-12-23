using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 燃料管理 (reactor fuel). Vanilla only loads a fuel rod while a bot sits at the reactor, and then only when the rods
    /// are about to run dry; under automatic control nobody sits there, so the rod burns to zero, the sub goes dark and
    /// drifts into the rocks.
    ///
    /// How a reactor works (Reactor.cs): every rod with anything left adds a fixed amount of fuel F (uranium 80, thorium
    /// 100, fulgurium 150; how worn it is doesn't matter), heat = fission x F / 100 x 2, and fission can't exceed F. So a
    /// fresh rod NEXT TO the worn one doubles the heat at once: 2.11.0 did that, and four of six refuels set the reactor
    /// room on fire. Therefore:
    /// - 2.20.7: leftovers first (<see cref="ChooseRod"/>): a rod's heat doesn't depend on its wear, so the most used rod with
    ///   fuel left goes in; with a free slot on automatic control it goes in beside the weakest, which burns to 0
    ///   (<see cref="FuelPlan"/>); what comes out is put away (<see cref="QueueStow"/>), spent rods to the empties;
    /// - one out, one in, in the same frame: a worn rod is swapped for one that gives the same heat if there is one;
    /// - if the total changes anyway, whoever changed it (a player adding a rod too), automatic control scales the fission
    ///   rate by old/new in that very frame (<see cref="BalancePrefix"/>), so the heat doesn't jump; on its own it moves
    ///   by 2 a second while the temperature rises by 10;
    /// - a worn rod isn't replaced at all when the others cover the load (<see cref="NeededFuel"/>);
    /// - still overheating on automatic control with more rods than the load needs: a bot takes the surplus out;
    /// - hands off while a player is at the controls; on manual control only like for like.
    /// </summary>
    internal static partial class ReactorFuel
    {
        internal static Module Register() => new Module("燃料管理")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("ReactorFuel", Settings.Load) },
            Patches = p => p.Patch(typeof(Reactor), nameof(Reactor.Update), typeof(ReactorFuel), prefix: nameof(BalancePrefix), args: new[] { typeof(float), typeof(Camera) })
        };

        internal static readonly Identifier FuelTag = "reactorfuel".ToIdentifier();
        private static readonly Identifier AvailableFuelProperty = "availablefuel".ToIdentifier();
        private const double UpdateInterval = 1.0;
        private const double ScanInterval = 10.0;
        /// <summary>The burn rate is measured over at least this long.</summary>
        private const double SampleTime = 20.0;
        private const double JobTimeout = 120.0;
        private const double FailCooldown = 5.0;
        /// <summary>A spare a bot couldn't get hold of (someone else took it) is passed over this long.</summary>
        private const double BadSpareTime = 30.0;
        /// <summary>Share of a rod per second no reactor burns (a rod lasts minutes): it was changed by hand.</summary>
        private const float MaxRate = 1f;
        /// <summary>Fuel a rod adds when the reactor's own data doesn't say (a custom rod).</summary>
        private const float DefaultHeat = 100f;
        /// <summary>Load (% of the reactor's output) kept in hand when working out how much fuel is enough.</summary>
        private const float LoadMargin = 10f;
        /// <summary>The highest load seen lately counts, not just this second's.</summary>
        private const double PeakMemory = 180.0;
        /// <summary>Overheating this long before a rod is taken out (automatic control gets a moment to settle).</summary>
        private const double HotTime = 1.0;
        /// <summary>Fuel changes smaller than this aren't a rod.</summary>
        private const float RodStep = 5f;
        /// <summary>Above this temperature less fuel may cool the reactor: the fission rate isn't raised to make up for it.</summary>
        private const float CoolAbove = 60f;
        /// <summary>On manual control only rods this close in heat are swapped (share).</summary>
        private const float LikeForLike = 0.05f;

        private sealed class Watch
        {
            public Item Item;
            public Reactor Reactor;
            public ItemContainer Container;
            /// <summary>The weakest live rod being timed.</summary>
            public Item Rod;
            public double SampleAt = double.NaN;
            public float SampleLevel;
            /// <summary>Percent of the rod per second (0 = not measured yet).</summary>
            public float Rate;
            /// <summary>How many live rods shared the burn when <see cref="Rate"/> was measured (each burns slower beside others).</summary>
            public int RateRods = 1;
            public float Peak;
            public double PeakAt;
            public double HotSince = double.NaN;
            public double CooldownUntil;
            public string Note;
            /// <summary>2.21.0: what the warden's plan made of this reactor this second (<see cref="Assess"/>).</summary>
            public readonly WardenView View = new WardenView();
            /// <summary>2.21.0: the reactor takes the next rod only one for one (debounced: a change counts after <see cref="ModeHold"/> s).</summary>
            public bool SwapOnly;
            public bool SwapOnlyRaw;
            public double SwapOnlySince = double.NaN;
            /// <summary>2.21.0 smoke S1: the predicted burn (points a second, vanilla's formula) summed over the running sample, and the fission range in it.</summary>
            public float PredictedSum;
            public int PredictedCount;
            public float FissionLow = float.MaxValue, FissionHigh = float.MinValue;
            /// <summary>The last completed sample: measured and predicted points a second, and whether the load was steady.</summary>
            public float MeasuredPoints, PredictedPoints;
            public bool SteadySample;
            /// <summary>2.21.0: the rods in it last second (a player handling the inventory changes them) and when they last changed not by the warden.</summary>
            public int Contents;
            public double ContentsChangedAt = double.NegativeInfinity;
            /// <summary>2.22.8 (K3): the reactor's single owner (&lt;BoardFixes reactorowner&gt;).</summary>
            public readonly Seat Seat = new Seat();
        }

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveSwapRod Objective;
            public double Started;
            /// <summary>The wait for the recycle line was logged (once per swap).</summary>
            public bool HoldSaid;
            /// <summary>2.21.0: why its Errand lease on the work board expired (the job then ends as on its timeout).</summary>
            public string LeaseWhy;
            /// <summary>2.22.8 (K3): run by the reactor's owner on its own lease (the owner's Swap mode; no errand claim).</summary>
            public bool Owned;
            /// <summary>2.22.8 (K3): the legacy errand claim's latch is cleared (the job ended).</summary>
            public bool ErrandDone;
        }

        private static Dictionary<Item, Watch> watches => Mine.watches;
        private static Dictionary<Item, Job> jobs => Mine.jobs;
        private static Dictionary<Item, double> badSpares => Mine.badSpares;
        private static Dictionary<(ItemPrefab, ItemPrefab), float> heats => Mine.heats;
        /// <summary>Our station's reactors (not run by us; only asked whether the station's own rods still burn somewhere).</summary>
        private static List<Item> stationReactors => Mine.stationReactors;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref double nextScan => ref Mine.nextScan;
        private static ref int swapped => ref Mine.swapped;
        private static ref int relieved => ref Mine.relieved;
        private static ref int failedSwaps => ref Mine.failedSwaps;
        private static ref int balanced => ref Mine.balanced;
        private static ref int burnedUp => ref Mine.burnedUp;
        private static ref int besides => ref Mine.besides;
        private static ref int cleared => ref Mine.cleared;
        private static ref double balanceNote => ref Mine.balanceNote;

        /// <summary>Above the battle stations and the ammo runs (a blackout stops the turrets too), below suiting up in a flood.</summary>
        internal static float Priority => Math.Min(Config.TopPriority + 0.4f, AIObjectiveManager.LowestOrderPriority - 0.2f);

        public static void Reset()
        {
            watches.Clear();
            ResetWarning();
            jobs.Clear();
            badSpares.Clear();
            heats.Clear();
            stationReactors.Clear();
            nextUpdate = nextScan = 0;
            swapped = relieved = failedSwaps = balanced = burnedUp = besides = cleared = 0;
            balanceNote = 0;
            ResetBurnUp();
            ResetStow();
            ResetWarden();
            ResetContent();
            ResetShadow();
            ResetOwner();
        }

        /// <summary>The bot is on its way with a fuel rod (or to take one out).</summary>
        internal static bool IsRefueling(Character c) => c != null && jobs.Values.Any(j => j.Bot == c);

        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return; }
            if (now >= nextScan)
            {
                nextScan = now + ScanInterval;
                Scan();
            }
            foreach (var watch in watches.Values.ToList())
            {
                if (watch.Item.Removed || !WorldState.IsCrewSub(watch.Item.Submarine))
                {
                    EndWardenOf(watch.Item, "反應爐不在船上了");
                    if (jobs.TryGetValue(watch.Item, out var gone)) { EndErrand(gone, "反應爐不在船上了"); }
                    watches.Remove(watch.Item);
                    jobs.Remove(watch.Item);
                    continue;
                }
                Check(mainSub, watch, now);
            }
            UpdateStow(now);
            WarnIfLow(now);
        }

        private static void Scan()
        {
            stationReactors.Clear();
            var station = HomeScope.Station;
            foreach (var item in Item.ItemList)
            {
                if (station != null && item.Submarine == station && !item.Removed && item.GetComponent<Reactor>() != null && item.GetComponent<ItemContainer>() != null) { stationReactors.Add(item); }
                if (item.Removed || watches.ContainsKey(item) || !WorldState.IsCrewSub(item.Submarine) || WorldState.IsDecor(item)) { continue; }
                if (item.GetComponent<Reactor>() is not Reactor reactor || item.GetComponent<ItemContainer>() is not ItemContainer container) { continue; }
                watches[item] = new Watch { Item = item, Reactor = reactor, Container = container };
            }
        }

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        private static string Label(Item item) => $"{item.Name}（{item.CurrentHull?.DisplayName.Value ?? "?"}）";

        private static void Log(string text, Color color) => CrewWorkPriorities.Log.Line(text, color);

        public static string Summary()
        {
            if (!Settings.Enabled) { return "燃料管理：關閉"; }
            var parts = new List<string>();
            foreach (var watch in watches.Values)
            {
                if (watch.Item.Removed) { continue; }
                var rods = Rods(watch.Container).ToList();
                if (rods.Count == 0 && !watch.Reactor.PowerOn) { continue; }
                var weakest = LiveRods(watch.Container).OrderBy(i => i.ConditionPercentage).FirstOrDefault();
                string eta = weakest != null && watch.Rate > 0f ? $"，最少的一根約 {weakest.ConditionPercentage / watch.Rate / 60f:0.#} 分鐘燒完" : "";
                string job = jobs.TryGetValue(watch.Item, out var j) ? $"，{j.Bot.Name} 正在{j.Objective.What}" : "";
                parts.Add($"{watch.Item.Name} 燃料量 {Total(watch.Container):0}（負載 {watch.Reactor.CorrectTurbineOutput:0}%，需要 {Needed(watch):0}）" +
                    $"，燃料棒 {string.Join("、", rods.Select(i => $"{i.Name} {i.ConditionPercentage:0}%"))}{eta}，溫度 {watch.Reactor.Temperature:0}{job}");
            }
            string totals = swapped + relieved + failedSwaps + balanced + burnedUp + besides + cleared > 0
                ? $"｜換棒 {swapped} 次、加一根讓舊的燒完 {besides} 次、拿掉多的 {relieved} 次、燒完剩棒 {burnedUp} 次、清掉燒完的 {cleared} 次、沒換成 {failedSwaps} 次、調整分裂率 {balanced} 次" : "";
            var (left, fresh) = CountPool();
            string spares = Settings.Leftovers ? $"備用 {left + fresh} 根（{left} 根剩的待用完、新的 {fresh} 根）" : $"備用 {Item.ItemList.Count(IsSpare)} 根";
            return parts.Count == 0 ? "燃料管理：沒有在用的反應爐" : $"燃料管理：{string.Join("；", parts)}｜{spares}{totals}{StowSummary()}{WardenSummary()}";
        }
    }
}
