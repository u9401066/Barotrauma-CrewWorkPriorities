using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The outpost's machines: which container is the fuel slot, what may go in (read from the machine's own containable
    /// rules, never from item names), how full it is, how fast it burns (measured, so another mod's machine works the
    /// same), and the spares that fit, listed by one pass over the items at most every few seconds.
    /// </summary>
    internal static partial class HomePort
    {
        private static readonly Identifier RefuelableTag = "refuelableitem".ToIdentifier();
        /// <summary>The burn is measured over at least this long (the dispenser burns 2.5 % in it, the generator 1 %).</summary>
        private const double SampleTime = 10.0;
        /// <summary>Faster than this (% a second) isn't a burn: someone changed the item by hand.</summary>
        private const float MaxRate = 5f;
        /// <summary>The spare list is rebuilt at most this often.</summary>
        private const double SparesInterval = 5.0;

        /// <summary>One refuelable machine of the outpost and what is known about its burn.</summary>
        private sealed class Machine
        {
            public Item Item;
            public ItemContainer Container;
            /// <summary>Its rules take oxygen sources: what is in it is the room's air.</summary>
            public bool Oxygen;
            public Item Sampled;
            public double SampleAt = double.NaN;
            public float SampleLevel;
            /// <summary>% a second (0: not burning, or not measured yet).</summary>
            public float Rate;
            public double CooldownUntil;
            /// <summary>Swaps that failed in a row (each waits longer).</summary>
            public int Fails;
            /// <summary>The last "can't" line, so it is logged once until something changes.</summary>
            public string Note;
        }

        /// <summary>A loose spare that fits some machine, and where it is.</summary>
        private sealed class Spare
        {
            public Item Item;
            public bool AtOutpost;
        }

        private static readonly List<Spare> spares = new List<Spare>();
        private static double sparesAt = double.NegativeInfinity;
        /// <summary>Per machine kind and item kind: does it fit (the containable rules only depend on the prefabs).</summary>
        private static readonly Dictionary<(ItemPrefab, ItemPrefab), bool> fitCache = new Dictionary<(ItemPrefab, ItemPrefab), bool>();

        /// <summary>The container whose rules let bots refill it: the machine's fuel slot (null: none, it isn't ours to fill).</summary>
        private static ItemContainer FuelSlot(Item item) =>
            item.GetComponents<ItemContainer>().FirstOrDefault(c => c.Inventory != null && c.ContainableItems != null && c.ContainableItems.Any(r => r.AllowBotRefills));

        /// <summary>Its bot-refill rules take oxygen sources.</summary>
        private static bool OxygenRules(ItemContainer slot) =>
            slot.ContainableItems.Any(r => r.AllowBotRefills && r.Identifiers.Contains(Tags.OxygenSource));

        /// <summary>This kind of item may go into this machine's fuel slot (<see cref="Fits(bool, bool, bool, bool)"/>).</summary>
        private static bool Fits(Machine machine, ItemPrefab prefab)
        {
            var key = (machine.Item.Prefab, prefab);
            if (fitCache.TryGetValue(key, out bool fits)) { return fits; }
            var rules = machine.Container.ContainableItems;
            fits = Fits(rules.Any(r => r.AllowBotRefills && r.MatchesItem(prefab)), rules.Any(r => !r.AllowBotRefills && r.MatchesItem(prefab)),
                machine.Oxygen, prefab.Tags.Contains(Tags.OxygenSource));
            fitCache[key] = fits;
            return fits;
        }

        /// <summary>
        /// How full the machine is (%): the fullest fitting item in its slot; 0 when it is empty or only holds what doesn't
        /// belong there. <paramref name="worst"/>: what a swap takes out (whatever doesn't belong first, else the emptiest).
        /// </summary>
        private static float FuelLevel(Machine machine, out Item worst)
        {
            worst = null;
            float level = 0f;
            float worstLevel = float.MaxValue;
            foreach (var item in machine.Container.Inventory.AllItems)
            {
                bool fits = Fits(machine, item.Prefab);
                float score = fits ? item.ConditionPercentage : -1f;
                if (score < worstLevel)
                {
                    worstLevel = score;
                    worst = item;
                }
                if (fits && item.ConditionPercentage > level) { level = item.ConditionPercentage; }
            }
            return level;
        }

        /// <summary>The fuel item's % a second, from samples at least <see cref="SampleTime"/> apart (a new item starts over).</summary>
        private static void Measure(Machine machine, Item item, double now)
        {
            float level = item?.ConditionPercentage ?? 0f;
            if (item == null || item != machine.Sampled || level > machine.SampleLevel + 0.5f)
            {
                machine.Sampled = item;
                machine.SampleAt = now;
                machine.SampleLevel = level;
                if (item == null) { machine.Rate = 0f; }
                return;
            }
            double dt = now - machine.SampleAt;
            if (dt < SampleTime) { return; }
            float rate = (float)((machine.SampleLevel - level) / dt);
            if (rate >= 0f && rate <= MaxRate) { machine.Rate = machine.Rate <= 0f ? rate : 0.5f * machine.Rate + 0.5f * rate; }
            machine.SampleAt = now;
            machine.SampleLevel = level;
        }

        /// <summary>The fitting item in the slot the machine burns from now (the fullest).</summary>
        private static Item Burning(Machine machine) =>
            machine.Container.Inventory.AllItems.Where(i => Fits(machine, i.Prefab)).OrderByDescending(i => i.ConditionPercentage).FirstOrDefault();

        /// <summary>
        /// Every loose item that fits one of the machines, at the outpost or aboard our subs: not in anyone's hands, not in a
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
                if (item.Illegitimate || item.GetRootInventoryOwner() is Character) { continue; }
                var sub = item.Submarine;
                bool atOutpost = sub != null && sub == outpost;
                if (!atOutpost && !WorldState.IsCrewSub(sub)) { continue; }
                var holder = item.Container;
                if (holder != null && (holder.HasTag(RefuelableTag) || holder.HasTag(Tags.DontTakeItems) || holder.HasTag(Tags.DontTakeItemsUnlessEmergency) ||
                    !(Storage.IsStorageLike(holder) || Storage.IsRefiller(holder, false) || holder.GetComponent<Pickable>() == null)))
                {
                    continue;
                }
                spares.Add(new Spare { Item = item, AtOutpost = atOutpost });
            }
        }

        /// <summary>Usable spares at the outpost for oxygen machines and for the others (the arrival report and the readiness line).</summary>
        private static (int Oxygen, int Fuel, string OxygenName, string FuelName) CountSpares(double now)
        {
            RefreshSpares(now);
            int oxygen = 0, fuel = 0;
            var oxygenNames = new Dictionary<string, int>();
            var fuelNames = new Dictionary<string, int>();
            foreach (var spare in spares)
            {
                if (!spare.AtOutpost || spare.Item.Removed) { continue; }
                float condition = spare.Item.ConditionPercentage;
                if (machines.Any(m => m.Oxygen && Fits(m, spare.Item.Prefab)) && SpareWorth(condition, 0f, Settings.Oxygen))
                {
                    oxygen++;
                    oxygenNames[spare.Item.Name] = oxygenNames.TryGetValue(spare.Item.Name, out int n) ? n + 1 : 1;
                }
                else if (machines.Any(m => !m.Oxygen && Fits(m, spare.Item.Prefab)) && SpareWorth(condition, 0f, Settings.Fuel))
                {
                    fuel++;
                    fuelNames[spare.Item.Name] = fuelNames.TryGetValue(spare.Item.Name, out int n) ? n + 1 : 1;
                }
            }
            string Most(Dictionary<string, int> names, string fallback) => names.Count == 0 ? fallback : names.OrderByDescending(p => p.Value).First().Key;
            return (oxygen, fuel, Most(oxygenNames, "氧氣瓶"), Most(fuelNames, "燃料"));
        }

        /// <summary>"製氧箱 氧氣罐 12%（約 0.8 分鐘）" for the reports.</summary>
        private static string MachineText(Machine machine)
        {
            float level = FuelLevel(machine, out _);
            var item = Burning(machine);
            float left = SecondsLeft(level, machine.Rate);
            string time = level <= 0f ? "空了" : float.IsPositiveInfinity(left) ? (machine.Rate <= 0f && machine.Sampled != null && Timing.TotalTime - hereSince > SampleTime * 2 ? "沒在燒" : "耗用還沒量到")
                : $"約 {left / 60f:0.#} 分鐘";
            return $"{machine.Item.Name} {(item != null ? $"{item.Name} " : "")}{level:0}%（{time}）";
        }

        /// <summary>The machine's threshold: oxygen machines and the others have their own.</summary>
        private static float Threshold(Machine machine) => machine.Oxygen ? Settings.Oxygen : Settings.Fuel;
    }
}
