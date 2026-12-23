using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 機器換燃料 (2.20.6; 2.20.5's life support at our own outpost, HomePort, made one rule for all of home). At the crew's
    /// own Home &amp; Harbor station nobody changed the oxygen dispenser's tank or the generator's ethanol (vanilla's
    /// "refuelitems" is off for every CWP profile), and the captain suffocated next to 31 full tanks. Now every refuelable
    /// machine of home's life tier (<see cref="HomeScope.IsLifeHome"/>: the sub, our station while docked or with crew in
    /// it; tag refuelableitem, its fuel slot and what may go in read from its own containable rules: <see cref="Fits"/>)
    /// is kept running under one set of rules: the station's always (&lt;Refuel station&gt;), the sub's by default only
    /// while its air is at stake (&lt;Refuel sub&gt;, <see cref="Wanted"/>). Below its threshold, empty, or running out,
    /// one free bot (<see cref="HomeScope.Available"/>, on the machine's sub or one joined to it, <see cref="HomeScope.BotScore"/>)
    /// brings the fullest fitting spare of the machine's own place (the other place only for a life-critical swap, above
    /// its reserve: <see cref="HomeScope.MayDraw"/>), swaps it in and takes the old one to a tank shelf of its place
    /// (<see cref="AIObjectiveRefuel"/>). A chore while the air is fine (in the station behind the sub's own work, under
    /// &lt;Home stationhands subwatch&gt;: <see cref="HomeScope.MayWorkAt"/>), life-critical (<see cref="CriticalPriority"/>)
    /// when people's air is at stake (<see cref="Awareness.AirFailing(Hull, float)"/>). The machines are tended in the home
    /// order (<see cref="Order"/>). Station rooms going airless are said on the radio (Refuel.AirWarn.cs); on arrival one
    /// console line lists the station's machines; before leaving the readiness list says when its spares won't last.
    /// </summary>
    internal static partial class Refuel
    {
        internal static Module Register() => new Module("機器換燃料")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            // <HomePort> after <Refuel> (and after <Home>, an earlier module): the old values only fill in what the new don't set.
            Sections = new[] { new SettingsSection("Refuel", Settings.Load), new SettingsSection("HomePort", LegacySettings.Load) }
        };

        private const double UpdateInterval = 1.0;
        /// <summary>
        /// Looking for home's machines this often (one pass over the items): Home &amp; Harbor lets players attach a dispenser
        /// or a generator during a visit, and the station joins and leaves.
        /// </summary>
        private const double FindInterval = 10.0;
        /// <summary>The arrival report waits this long after the station began to count, so the first burn rates are measured.</summary>
        private const double ArrivalDelay = 15.0;

        /// <summary>Just below the reactor's refuel: a swap that keeps people breathing outranks every chore and most work, never an order.</summary>
        internal static float CriticalPriority => ReactorFuel.Priority - 0.05f;

        private static List<Machine> machines => Mine.machines;
        /// <summary>Subs whose machines were listed once already: a machine found there later was attached during the visit (logged).</summary>
        private static HashSet<Submarine> scanned => Mine.scanned;
        /// <summary>Every machine listed this round, so one listed again after the station left and came back isn't "new".</summary>
        private static HashSet<Item> known => Mine.known;
        /// <summary>Per sub of home: someone breathes there, and a room with people (or next to them) is below &lt;Refuel critical&gt;.</summary>
        private static Dictionary<Submarine, (bool People, bool Failing)> air => Mine.air;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref double nextFind => ref Mine.nextFind;
        /// <summary>Since when the station counts for life support; NaN while it doesn't. The arrival report and "not burning" count from it.</summary>
        private static ref double stationSince => ref Mine.stationSince;
        private static ref bool arrivalSaid => ref Mine.arrivalSaid;
        private static ref int swapped => ref Mine.swapped;
        private static ref int failedSwaps => ref Mine.failedSwaps;

        public static void Reset()
        {
            machines.Clear();
            scanned.Clear();
            known.Clear();
            air.Clear();
            badSpares.Clear();
            ResetPower();
            spares.Clear();
            fitCache.Clear();
            fitsSome.Clear();
            fitsSomeOf.Clear();
            ResetAirWarn();
            nextUpdate = nextFind = 0;
            stationSince = double.NaN;
            sparesAt = double.NegativeInfinity;
            arrivalSaid = false;
            swapped = failedSwaps = toppedUp = 0;
            leaving = recallSaid = false;
            HomeScope.SubRefuelOpen = false;
            ResetHome();
        }

        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority)
            {
                HomeScope.SubRefuelOpen = false;
                topUpLeft = 0;
                return;
            }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            var station = HomeScope.Station;
            bool stationLife = station != null && HomeScope.StationLife;
            if (!stationLife) { stationSince = double.NaN; }
            else if (double.IsNaN(stationSince))
            {
                // The station began to count: its machines are listed now, so an empty dispenser with people inside waits for nothing.
                stationSince = now;
                nextFind = now;
            }
            if (now >= nextFind)
            {
                nextFind = now + FindInterval;
                ScanMachines();
            }
            RefreshAir();

            // A machine whose place stopped counting (the sub left the station and nobody stayed): its swap is called off.
            foreach (var machine in machines.Where(m => !HomeScope.IsLifeHome(m.Item.Submarine)).ToList())
            {
                if (TripOf(machine) is Job job) { Release(machine, job, "哨站已經不算家（船離開、也沒人留下）"); }
                machines.Remove(machine);
            }
            // Leaving home: whether the station's machines are topped up this second (2.20.7).
            UpdateLeaving();
            // Each machine assessed once (its burn measured), then tended in the home order.
            var assessed = machines.Select(m => (Machine: m, State: Assess(m, now))).ToList();
            HomeScope.SubRefuelOpen = assessed.Any(a => a.Machine.Place == HomePlace.Sub && !a.State.Critical && a.State.Wanted && a.State.Due &&
                (TripOf(a.Machine) != null || (a.Machine.Note == null && now >= a.Machine.CooldownUntil)));
            // 2.22.1: the station's machines still below their leave level (the home backlog's "離家補滿").
            topUpLeft = assessed.Count(a => a.Machine.Place == HomePlace.Station && a.State.Wanted && a.State.TopUp);
            foreach (var (machine, state) in assessed.OrderBy(a => Order(a.State.Critical, a.Machine.Place, a.Machine.Oxygen)))
            {
                Tend(machine, state, now);
            }
            if (stationLife) { WatchAir(station, now); }
            if (stationLife && !arrivalSaid && now - stationSince >= ArrivalDelay)
            {
                arrivalSaid = true;
                Arrival(station);
            }
        }

        /// <summary>
        /// Adds home's refuelable machines not listed yet (one pass over the items every <see cref="FindInterval"/> s): the
        /// life tier's subs only, never an NPC outpost or a wreck. One found on a sub listed before was attached during the
        /// visit, and is logged. A machine already listed keeps its measured burn.
        /// </summary>
        private static void ScanMachines()
        {
            var seen = new HashSet<Submarine>();
            foreach (var item in Item.ItemList)
            {
                var sub = item.Submarine;
                if (item.Removed || sub == null || !item.HasTag(RefuelableTag) || WorldState.IsDecor(item) || !HomeScope.IsLifeHome(sub)) { continue; }
                seen.Add(sub);
                if (machines.Any(m => m.Item == item) || FuelSlot(item) is not ItemContainer slot) { continue; }
                var machine = new Machine { Item = item, Container = slot, Oxygen = OxygenRules(slot) };
                machines.Add(machine);
                if (known.Add(item) && scanned.Contains(sub)) { Log(machine.Place, $"新的機器：{Label(item)}（{(machine.Oxygen ? "供氧" : "燃料")}）", Color.LightBlue); }
            }
            scanned.UnionWith(seen);
        }

        /// <summary>Per sub of home, from the air data (<see cref="Awareness.RefreshAir"/>): people there, and the air failing where they are.</summary>
        private static void RefreshAir()
        {
            air.Clear();
            foreach (var hull in Awareness.AirRooms)
            {
                var sub = hull.Submarine;
                if (sub == null || hull.Removed) { continue; }
                air.TryGetValue(sub, out var facts);
                air[sub] = (facts.People || Awareness.Occupied(hull), facts.Failing || Awareness.AirFailing(hull, Settings.Critical));
            }
        }

        /// <summary>Someone breathes on that sub (crew, and the station's dwellers).</summary>
        private static bool PeopleOn(Submarine sub) => sub != null && air.TryGetValue(sub, out var facts) && facts.People;

        /// <summary>A room with people on that sub, or next to them, is below &lt;Refuel critical&gt;.</summary>
        private static bool AirFailingOn(Submarine sub) => sub != null && air.TryGetValue(sub, out var facts) && facts.Failing;

        /// <summary>The console tag of a place's lines: the station keeps 2.20.5's "[CWP 哨站]".</summary>
        internal static string Tag(Submarine sub) => HomeScope.PlaceOf(sub) == HomePlace.Station ? "[CWP 哨站]" : "[CWP 換燃料]";

        /// <summary>A place's name in a line ("哨站", "船上").</summary>
        private static string PlaceWord(HomePlace place) => place == HomePlace.Station ? "哨站" : "船上";

        private static void Log(HomePlace place, string text, Color color) =>
            CrewWorkPriorities.Log.Line($"{(place == HomePlace.Station ? "[CWP 哨站]" : "[CWP 換燃料]")} {text}", color);

        /// <summary>cwp_status: each machine's fuel and time left by place, the station's worst room, the swaps.</summary>
        public static string Summary()
        {
            if (!Settings.Enabled) { return "機器換燃料：關閉"; }
            string sub = Settings.Sub == SubRefuel.All ? "船上全部" : Settings.Sub == SubRefuel.Critical ? "船上只在缺氧時" : "船上不管";
            string mode = $"（{sub}、{(Settings.Station ? "哨站照顧" : "哨站不管")}）";
            if (machines.Count == 0) { return $"機器換燃料{mode}：家裡沒有要補燃料的機器｜換了 {swapped} 次、沒換成 {failedSwaps} 次"; }
            var parts = new List<string>();
            foreach (var place in new[] { HomePlace.Sub, HomePlace.Station })
            {
                var list = machines.Where(m => m.Place == place).ToList();
                if (list.Count > 0) { parts.Add($"{(place == HomePlace.Station ? $"哨站 {HomeScope.StationName(HomeScope.Station)}" : "船")}：{string.Join("、", list.Select(MachineText))}"); }
            }
            var trips = machines.Where(m => TripOf(m) != null).Select(m => $"{TripOf(m).Bot.Name} → {m.Item.Name}{(TripOf(m).Objective.Critical ? "（維生）" : "")}").ToList();
            string running = trips.Count == 0 ? "" : $"｜進行中：{string.Join("、", trips)}";
            return $"機器換燃料{mode}：{string.Join("；", parts)}{LowestText()}｜換了 {swapped} 次（其中離家補滿 {toppedUp} 次）、沒換成 {failedSwaps} 次{running}";
        }
    }
}
