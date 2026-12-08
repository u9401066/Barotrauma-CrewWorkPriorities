using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The spares: every loose item of home that fits some machine, listed by one pass over the items at most every few
    /// seconds, each with the home place it belongs to; and which one a swap takes. The machine's own place first; the
    /// other place only as the ownership boundary allows (<see cref="HomeScope.MayDraw"/>: a life-critical swap, with
    /// nothing usable in its own place, above the other place's reserve).
    /// </summary>
    internal static partial class Refuel
    {
        /// <summary>The spare list is rebuilt at most this often.</summary>
        private const double SparesInterval = 5.0;

        /// <summary>A loose spare that fits some machine, and whose it is.</summary>
        private sealed class Spare
        {
            public Item Item;
            /// <summary>The home place it belongs to: its origin, or where it lies when it came from away.</summary>
            public HomePlace Place;
        }

        private static readonly List<Spare> spares = new List<Spare>();
        private static double sparesAt = double.NegativeInfinity;

        /// <summary>
        /// Every loose item that fits one of the machines, on a sub of home's life tier: not in anyone's hands, not in a
        /// machine or in gear (a suit's tank, a cutter's), not in a container bots mustn't take from. One pass at most every
        /// <see cref="SparesInterval"/> seconds, an item kind checked once.
        /// </summary>
        private static void RefreshSpares(double now)
        {
            if (now - sparesAt < SparesInterval && now >= sparesAt) { return; }
            sparesAt = now;
            spares.Clear();
            if (machines.Count == 0) { return; }
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !machines.Any(m => Fits(m, item.Prefab))) { continue; }
                if (item.Illegitimate || item.GetRootInventoryOwner() is Character || !HomeScope.IsLifeHome(item.Submarine)) { continue; }
                if (!Storage.HoldsSpares(item.Container)) { continue; }
                var origin = HomeScope.Origin(item, quiet: true);
                spares.Add(new Spare { Item = item, Place = origin == HomePlace.Away ? HomeScope.PlaceOf(item.Submarine) : origin });
            }
        }

        /// <summary>
        /// The best spare for this machine (<paramref name="bot"/>: one it may take; null: any, to know whether there is one):
        /// its own place's first; otherwise the other place's, if <see cref="HomeScope.MayDraw"/> allows it for this
        /// <paramref name="need"/>. Only spares the machine's sub can be walked to from (the same sub or a joined one).
        /// </summary>
        private static Item PickSpare(Machine machine, Character bot, float level, DrawNeed need, double now)
        {
            RefreshSpares(now);
            var own = Best(machine, bot, level, now, s => s.Place == machine.Place);
            if (own != null || need == DrawNeed.Normal) { return own; }
            foreach (var source in new[] { HomePlace.Sub, HomePlace.Station }.Where(p => p != machine.Place))
            {
                var fromThere = spares.Where(s => s.Place == source && Reachable(machine, s.Item) && Usable(machine, s.Item, level, now)).ToList();
                if (fromThere.Count == 0) { continue; }
                int reserve = Reserve(source, machine, fromThere[0].Item);
                if (!HomeScope.MayDraw(source, machine.Place, need, fromThere.Count, reserve, consumerHasUsable: false)) { continue; }
                if (Best(machine, bot, level, now, s => s.Place == source) is Item other) { return other; }
            }
            return null;
        }

        /// <summary>Some spare could be taken for this machine (no bot asked).</summary>
        private static bool AnySpare(Machine machine, float level, DrawNeed need, double now) => PickSpare(machine, null, level, need, now) != null;

        /// <summary>The best by <see cref="SpareScore"/> among the spares <paramref name="among"/> picks that the bot (if any) may take.</summary>
        private static Item Best(Machine machine, Character bot, float level, double now, System.Func<Spare, bool> among)
        {
            Item best = null;
            float bestScore = float.MinValue;
            foreach (var spare in spares)
            {
                var item = spare.Item;
                if (!among(spare) || !Reachable(machine, item) || !Usable(machine, item, level, now)) { continue; }
                if (bot != null && (!item.IsInteractable(bot) || Armory.IsLocked(item, bot) || (item.Container != null && !item.Container.HasAccess(bot)))) { continue; }
                float score = SpareScore(item.ConditionPercentage, Vector2.Distance(item.WorldPosition, machine.Item.WorldPosition));
                if (score <= bestScore) { continue; }
                bestScore = score;
                best = item;
            }
            return best;
        }

        /// <summary>The spare lies on the machine's sub or one joined to it (undocked, the other side is out of reach).</summary>
        private static bool Reachable(Machine machine, Item item)
        {
            var sub = item.Submarine;
            return sub != null && machine.Sub != null && (sub == machine.Sub || sub.IsConnectedTo(machine.Sub));
        }

        /// <summary>Still where it was listed, fits, worth it, and nobody is on the way with it.</summary>
        private static bool Usable(Machine machine, Item item, float level, double now)
        {
            if (item.Removed || item.GetRootInventoryOwner() is Character || !Fits(machine, item.Prefab)) { return false; }
            if (badSpares.TryGetValue(item, out double until) && now < until) { return false; }
            if (jobs.Values.Any(j => j.Objective.Spare == item)) { return false; }
            return SpareWorth(item.ConditionPercentage, level, Threshold(machine));
        }

        /// <summary>
        /// What the other place keeps for itself: the station its &lt;Home reserveoxygen reservefuel&gt;; the sub what its
        /// readiness list wants aboard of that kind (one oxygen tank per crew member by default).
        /// </summary>
        private static int Reserve(HomePlace source, Machine machine, Item sample) =>
            source == HomePlace.Station ? (machine.Oxygen ? HomeScope.Settings.ReserveOxygen : HomeScope.Settings.ReserveFuel) : Readiness.SubKeeps(sample);

        /// <summary>Usable spares of the station for its oxygen machines and for the others (the arrival report and the readiness line).</summary>
        private static (int Oxygen, int Fuel, string OxygenName, string FuelName) CountStationSpares(double now)
        {
            RefreshSpares(now);
            int oxygen = 0, fuel = 0;
            var oxygenNames = new Dictionary<string, int>();
            var fuelNames = new Dictionary<string, int>();
            var stationMachines = machines.Where(m => m.Place == HomePlace.Station).ToList();
            foreach (var spare in spares)
            {
                if (spare.Place != HomePlace.Station || spare.Item.Removed) { continue; }
                float condition = spare.Item.ConditionPercentage;
                if (stationMachines.Any(m => m.Oxygen && Fits(m, spare.Item.Prefab)) && SpareWorth(condition, 0f, Settings.Oxygen))
                {
                    oxygen++;
                    oxygenNames[spare.Item.Name] = oxygenNames.TryGetValue(spare.Item.Name, out int n) ? n + 1 : 1;
                }
                else if (stationMachines.Any(m => !m.Oxygen && Fits(m, spare.Item.Prefab)) && SpareWorth(condition, 0f, Settings.Fuel))
                {
                    fuel++;
                    fuelNames[spare.Item.Name] = fuelNames.TryGetValue(spare.Item.Name, out int n) ? n + 1 : 1;
                }
            }
            string Most(Dictionary<string, int> names, string fallback) => names.Count == 0 ? fallback : names.OrderByDescending(p => p.Value).First().Key;
            return (oxygen, fuel, Most(oxygenNames, "氧氣瓶"), Most(fuelNames, "燃料"));
        }
    }
}
