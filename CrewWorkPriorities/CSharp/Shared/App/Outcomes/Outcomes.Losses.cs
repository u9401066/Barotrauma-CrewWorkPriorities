// 2.21.1 (Q1, 1f/1g): losses and casualties, once a second and read-only.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 【失手】 a crew member died, a reactor with a load ran out of fuel, or a dry room of the main sub went over half full:
    /// who was idle at that moment. 【傷亡】 a crew member died (recorded through Audit.Lost, which the first-aid owner's
    /// evidence joins) or went down: the cause, the room, the suit, the objective, the leases and the order. Each names the
    /// mechanism that had the work: a lease's owner, the dispatch or warden while they run, else vanilla.
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>A room counts as flooded above this percentage of water.</summary>
        private const float FloodedPercent = 50f;
        /// <summary>Seconds a reactor with a load stays out of fuel before it is a loss (the time to put a new rod in).</summary>
        private const double FuelOutAfter = 15.0;

        /// <summary>Crew members seen alive (a death is the change to dead).</summary>
        private static readonly HashSet<Character> alive = new HashSet<Character>();
        /// <summary>Crew members seen down (unconscious or incapacitated) and alive.</summary>
        private static readonly HashSet<Character> down = new HashSet<Character>();
        /// <summary>Rooms seen over <see cref="FloodedPercent"/>.</summary>
        private static readonly HashSet<Hull> flooded = new HashSet<Hull>();
        /// <summary>Reactors seen with fuel this round.</summary>
        private static readonly HashSet<Item> fueled = new HashSet<Item>();
        /// <summary>Since when each reactor that had fuel has been out of it with a load (game seconds).</summary>
        private static readonly Dictionary<Item, double> fuelOutSince = new Dictionary<Item, double>();
        /// <summary>Deaths this round (name and mechanism) and how many times someone went down.</summary>
        private static readonly List<(string Name, string Mechanism)> deaths = new List<(string, string)>();
        /// <summary>Times a crew member went down this round.</summary>
        private static int downs;
        /// <summary>
        /// The next look is the round's first: rooms already flooded and crew already down (saved that way in a campaign) are
        /// its baseline, not losses of this round, as a reactor counts only once seen with fuel.
        /// </summary>
        private static bool baseline = true;

        /// <summary>Deaths and downs, flooded rooms, reactors out of fuel; the round's first look only takes the baseline.</summary>
        private static void WatchLosses(double now)
        {
            int looked = 0;
            bool first = baseline;
            baseline = false;
            foreach (var c in crew)
            {
                looked++;
                if (c.IsDead)
                {
                    if (alive.Remove(c)) { Died(c); }
                    down.Remove(c);
                    continue;
                }
                alive.Add(c);
                bool isDown = c.IsUnconscious || c.IsIncapacitated;
                if (!isDown) { down.Remove(c); continue; }
                if (!down.Add(c)) { continue; }
                if (first) { Audit.Count(Monitor, "開局已倒下（不算本回合）"); continue; }
                downs++;
                Audit.Note(Audit.Category.Casualty, PlayerWatch.IsHuman(c) ? Audit.Mechanism.Player : MechanismOf(c), $"倒下:{c.ID}", $"{c.Name} 倒下：{Describe(c)}");
            }
            looked += WatchRooms(first);
            looked += WatchFuel(now);
            // The input before any filter: the humans alive on the main sub (whatever their team), the rooms and reactors.
            Audit.Watched(Monitor, "傷亡監看", looked, rawHumans + (looked - crew.Count));
        }

        /// <summary>
        /// A crew member died: 【失手】 who was idle, and the 【傷亡】 record through Audit.Lost (first aid's own call adds its
        /// evidence). The mechanism: a first-aid lease or open task on the patient, else the bot's own lease, else vanilla.
        /// </summary>
        private static void Died(Character c)
        {
            string mechanism = TreatMechanism(c);
            deaths.Add((c.Name, mechanism));
            Audit.Note(Audit.Category.Lost, mechanism, $"死亡:{c.ID}", $"{c.Name} 死亡（{PlayerWatch.RoomName(c.CurrentHull)}）；當時閒著：{IdleWords()}");
            Audit.Lost(c, mechanism, "");
        }

        /// <summary>First aid had the patient (a Treat lease or a live Treat task on it), else the dead bot's own work's mechanism.</summary>
        private static string TreatMechanism(Character c)
        {
            foreach (var l in Leases.Table)
            {
                if (l.Kind is WorkKind.Treat or WorkKind.Help or WorkKind.Carry && l.Key.Target == c.ID) { return Audit.Mechanism.Treat; }
            }
            foreach (var e in WorkFeed.OfKind(WorkKind.Treat))
            {
                if (e.Offer.Key.Target == c.ID) { return Audit.Mechanism.Treat; }
            }
            if (PlayerWatch.IsHuman(c)) { return Audit.Mechanism.Vanilla; }
            return Config.IsManagedBot(c) ? MechanismOf(c) : Audit.Mechanism.Vanilla;
        }

        /// <summary>
        /// Dry rooms of the main sub newly over half full: 【失手】 with who was idle; returns the rooms looked at. On the round's
        /// first look (<paramref name="first"/>) a room already over half full is only remembered.
        /// </summary>
        private static int WatchRooms(bool first)
        {
            var main = Submarine.MainSub;
            if (main == null) { return 0; }
            int looked = 0;
            foreach (var h in Hull.HullList)
            {
                if (h == null || h.Submarine != main || !DamageControl.MeantDry(h)) { continue; }
                looked++;
                if (h.WaterPercentage <= FloodedPercent) { continue; }
                if (!flooded.Add(h)) { continue; }
                if (first) { Audit.Count(Monitor, "開局已淹水（不算本回合）"); continue; }
                string mechanism = Dispatch.On ? Audit.Mechanism.Dispatch : Audit.Mechanism.Vanilla;
                Audit.Note(Audit.Category.Lost, mechanism, $"淹水:{h.ID}", $"{PlayerWatch.RoomName(h)} 淹過一半（{h.WaterPercentage:0}%）；當時閒著：{IdleWords()}");
            }
            return looked;
        }

        /// <summary>
        /// A reactor that had fuel this round, out of fuel with a load for <see cref="FuelOutAfter"/> s (a rod swapped at 0 by
        /// whoever is at the controls isn't a loss): 【失手】 with who was idle; returns the reactors looked at. The fuel is
        /// read from the rods too: vanilla's AvailableFuel is zeroed at the end of each reactor update and can read 0 between frames.
        /// </summary>
        private static int WatchFuel(double now)
        {
            int looked = 0;
            foreach (Reactor r in ShipFacts.Reactors)
            {
                var item = r?.Item;
                if (item == null || item.Removed || item.Submarine != Submarine.MainSub) { continue; }
                looked++;
                float fuel = r.AvailableFuel;
                if (item.GetComponent<ItemContainer>() is ItemContainer container) { fuel = System.Math.Max(fuel, ReactorFuel.Total(container)); }
                if (fuel > 0f) { fueled.Add(item); fuelOutSince.Remove(item); continue; }
                if (!fueled.Contains(item) || item.Condition <= 0f || r.CorrectTurbineOutput <= 0f) { fuelOutSince.Remove(item); continue; }
                if (!fuelOutSince.TryGetValue(item, out double since)) { fuelOutSince[item] = since = now; }
                if (now - since < FuelOutAfter) { continue; }
                bool warden = Leases.Holder(new WorkKey(WorkKind.Fuel, item.ID, 0)) != null || ReactorFuel.Fixes;
                // Once per reactor and round (the key): a second burn-out the same round is the same failure.
                Audit.Note(Audit.Category.Lost, warden ? Audit.Mechanism.Warden : Audit.Mechanism.Vanilla, $"燃料:{item.ID}",
                    $"{item.Name} 燃料燒完 {now - since:0} 秒（負載 {r.CorrectTurbineOutput:0}%）；當時閒著：{IdleWords()}");
            }
            return looked;
        }

        /// <summary>Deaths this round in words for the round report ("Bot1（救治）、…"; "沒有").</summary>
        private static string DeathWords() =>
            deaths.Count == 0 ? "沒有" : string.Join("、", deaths.Take(6).Select(d => $"{d.Name}（{d.Mechanism}）")) + (deaths.Count > 6 ? $" 等 {deaths.Count} 人" : "");

        /// <summary>Forgets the round's losses.</summary>
        private static void ResetLosses()
        {
            alive.Clear();
            down.Clear();
            flooded.Clear();
            fueled.Clear();
            fuelOutSince.Clear();
            deaths.Clear();
            downs = 0;
            baseline = true;
        }
    }
}
