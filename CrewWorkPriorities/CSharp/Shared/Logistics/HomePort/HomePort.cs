using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 自家哨站維生 (life support at our own outpost, 2.20.5). At the crew's own Home &amp; Harbor outpost nobody changed
    /// the oxygen dispenser's tank or the generator's ethanol: vanilla's "refuelitems" is off for every CWP profile
    /// (disableunlisted), and since 2.20.3 the outpost isn't a crew sub, so no upkeep, restock or damage control looks
    /// there. In play the dispenser ran dry with 31 full tanks in the outpost's cabinets and the captain suffocated in its
    /// corridor. Now, while the crew is at a loaded outpost of its own team (<see cref="WorldState.IsOwnOutpost"/>, never
    /// an NPC outpost), every refuelable machine there (tag refuelableitem, its fuel slot and what may go in read from its
    /// own containable rules: <see cref="Fits"/>) is kept running: below its threshold, empty, or running out, one free bot
    /// brings the fullest fitting spare (the outpost's own first, then the sub's, never from anyone's hands), swaps it in
    /// and takes the old one to a tank shelf (<see cref="AIObjectiveRefuel"/>). A chore while the air is fine, life-critical
    /// (<see cref="CriticalPriority"/>) when people's air is at stake. Every 2 s the outpost's rooms are watched: a room with
    /// people going airless is said on the radio once, with what is being done about it. On arrival one console line (and a
    /// radio line if something is low) lists the machines, their fuel and minutes left and the spares; before leaving the
    /// readiness list says when the spares won't last. Without the DLC there is no such outpost and nothing here runs.
    /// </summary>
    internal static partial class HomePort
    {
        internal static Module Register() => new Module("自家哨站維生")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("HomePort", Settings.Load) }
        };

        private const double UpdateInterval = 1.0;
        /// <summary>The air of the outpost's rooms is worked out this often.</summary>
        private const double AirInterval = 2.0;
        /// <summary>
        /// Looking for our outpost this often while none is loaded (a pass over the loaded subs only), and for its machines
        /// while it is (Home &amp; Harbor lets players attach a dispenser or a generator during the visit).
        /// </summary>
        private const double FindInterval = 10.0;
        /// <summary>The arrival report waits this long after the crew got there, so the first burn rates are measured.</summary>
        private const double ArrivalDelay = 15.0;

        /// <summary>Just below the reactor's refuel: a swap that keeps people breathing outranks every chore and most work, never an order.</summary>
        internal static float CriticalPriority => ReactorFuel.Priority - 0.05f;

        /// <summary>Our outpost this round (null: not at one), with its rooms (found once) and machines (looked for every <see cref="FindInterval"/> s).</summary>
        private static Submarine outpost;
        private static readonly List<Hull> hulls = new List<Hull>();
        private static readonly List<Machine> machines = new List<Machine>();
        private static double nextUpdate, nextAir, nextFind;
        /// <summary>Since when the crew is there (<see cref="Here"/>); NaN while it isn't. The arrival report and "not burning" count from it.</summary>
        private static double hereSince = double.NaN;
        private static bool arrivalSaid;
        private static int swapped, failedSwaps;

        public static void Reset()
        {
            outpost = null;
            hulls.Clear();
            machines.Clear();
            jobs.Clear();
            badSpares.Clear();
            spares.Clear();
            fitCache.Clear();
            ResetAir();
            nextUpdate = nextAir = nextFind = 0;
            hereSince = double.NaN;
            sparesAt = double.NegativeInfinity;
            arrivalSaid = false;
            swapped = failedSwaps = 0;
        }

        /// <summary>Our own outpost is loaded this round.</summary>
        internal static bool AtHome => outpost != null && !outpost.Removed;

        /// <summary>The crew is there: the sub is docked to it, or someone of the crew is inside (worked out by the air watch).</summary>
        private static bool Here() => AtHome && Submarine.MainSub is Submarine main && (outpost.IsConnectedTo(main) || peopleInside);

        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            if (!AtHome)
            {
                if (now < nextFind) { return; }
                nextFind = now + FindInterval;
                if (!Find(now)) { return; }
            }
            else if (now >= nextFind)
            {
                nextFind = now + FindInterval;
                ScanMachines(announce: true);
            }
            if (!Here())
            {
                // Undocked (the outpost stays loaded while the sub leaves the level): nothing more is started there; the air
                // is still watched, so someone who swims over counts again.
                CancelJobs("船已經離開哨站");
                hereSince = double.NaN;
                if (now >= nextAir)
                {
                    nextAir = now + AirInterval;
                    WatchAir(now);
                }
                return;
            }
            if (double.IsNaN(hereSince)) { hereSince = now; }
            // The machines first (on the air worked out up to 2 s ago), so the air's radio line knows who is on the way;
            // the oxygen ones (the only ones that can be life-critical) before the others pick the free hands.
            foreach (var machine in machines.OrderByDescending(m => m.Oxygen).ToList()) { Tend(machine, now); }
            if (now >= nextAir)
            {
                nextAir = now + AirInterval;
                WatchAir(now);
            }
            if (!arrivalSaid && now - hereSince >= ArrivalDelay)
            {
                arrivalSaid = true;
                Arrival();
            }
        }

        /// <summary>Our outpost if one is loaded: its rooms are listed once, its machines now and every <see cref="FindInterval"/> s.</summary>
        private static bool Find(double now)
        {
            var start = Level.Loaded?.StartOutpost;
            var sub = WorldState.IsOwnOutpost(start) ? start : Submarine.Loaded.FirstOrDefault(WorldState.IsOwnOutpost);
            if (sub == null) { return false; }
            outpost = sub;
            hulls.Clear();
            hulls.AddRange(Hull.HullList.Where(h => h.Submarine == sub));
            machines.Clear();
            ScanMachines(announce: false);
            // Who is where before the first machine is tended: an empty dispenser with people inside is critical at once.
            WatchAir(now);
            nextAir = now + AirInterval;
            return true;
        }

        /// <summary>
        /// Adds the outpost's refuelable machines not listed yet (one pass over the items every <see cref="FindInterval"/>
        /// s while at home): one attached during the visit is tended too, and logged (<paramref name="announce"/>). A machine
        /// already listed keeps its measured burn.
        /// </summary>
        private static void ScanMachines(bool announce)
        {
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Submarine != outpost || !item.HasTag(RefuelableTag) || WorldState.IsDecor(item)) { continue; }
                if (machines.Any(m => m.Item == item) || FuelSlot(item) is not ItemContainer slot) { continue; }
                machines.Add(new Machine { Item = item, Container = slot, Oxygen = OxygenRules(slot) });
                if (announce) { Log($"新的機器：{Label(item)}（{(machines[^1].Oxygen ? "供氧" : "燃料")}）", Color.LightBlue); }
            }
        }

        /// <summary>The outpost's name as the map shows it.</summary>
        private static string OutpostName(Submarine sub) =>
            sub?.Info?.DisplayName?.Value is string name && name.Length > 0 ? name : sub?.Info?.Name ?? "哨站";

        private static void Log(string text, Color color) => DebugConsole.NewMessage($"[CWP 哨站] {text}", color);

        /// <summary>cwp_status: where we are, each machine's fuel and time left, the worst room, the swaps.</summary>
        public static string Summary()
        {
            if (!Settings.Enabled) { return "自家哨站維生：關閉"; }
            if (!Here()) { return "自家哨站維生：不在自家哨站"; }
            string list = machines.Count == 0 ? "沒有要補燃料的機器" : string.Join("；", machines.Select(MachineText));
            string room = lowest == null ? "" : $"｜房間氧氣最低 {Storage.HullName(lowest)} {lowest.OxygenPercentage:0}%{(lowestPeople > 0 ? $"（{lowestPeople} 人）" : "")}";
            string running = jobs.Count == 0 ? "" : $"｜進行中：{string.Join("、", jobs.Select(j => $"{j.Value.Bot.Name} → {j.Key.Name}{(j.Value.Objective.Critical ? "（維生）" : "")}"))}";
            return $"自家哨站維生：{OutpostName(outpost)}｜{list}{room}｜換了 {swapped} 次、沒換成 {failedSwaps} 次{running}";
        }
    }
}
