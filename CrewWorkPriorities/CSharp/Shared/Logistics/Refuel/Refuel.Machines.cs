using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Home's machines: which container is the fuel slot, what may go in (read from the machine's own containable rules,
    /// never from item names), how full it is, how fast it burns (measured, so another mod's machine works the same), and
    /// how it stands this second (<see cref="Assess"/>).
    /// </summary>
    internal static partial class Refuel
    {
        private static readonly Identifier RefuelableTag = "refuelableitem".ToIdentifier();
        /// <summary>The burn is measured over at least this long (the dispenser burns 2.5 % in it, the generator 1 %).</summary>
        private const double SampleTime = 10.0;
        /// <summary>Faster than this (% a second) isn't a burn: someone changed the item by hand.</summary>
        private const float MaxRate = 5f;

        /// <summary>One refuelable machine of home and what is known about its burn.</summary>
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
            /// <summary>The sub it is on (the station is one too).</summary>
            public Submarine Sub => Item.Submarine;
            /// <summary>Which home place it is: the sub or the station.</summary>
            public HomePlace Place => HomeScope.PlaceOf(Item.Submarine);
            /// <summary>2.22.7 (K4, jobswave2): how it was due when last offered on the board (reused, no allocation a second).</summary>
            public readonly Offered Due = new Offered();
            /// <summary>2.22.7: due this second and offered on the board (set by Tend, read by Publish and the job's Wanted).</summary>
            public bool Offering;
            /// <summary>2.22.7: its board job, made once and republished (no allocation a second).</summary>
            public BoardJob Job;
            /// <summary>2.22.7: the swap a board grant started (its lease lasts until the old one is stowed).</summary>
            public AIObjectiveRefuel Bound;
            /// <summary>2.22.7: the bot doing the bound swap.</summary>
            public Character BoundBot;
            /// <summary>2.26.2: the station spare the residents were last asked about (Refuel.Hands.cs).</summary>
            public Item HandSpare;
        }

        /// <summary>How a machine stands this second (worked out once per tick, the burn measured with it).</summary>
        private readonly struct State
        {
            public readonly float Level;
            public readonly Item Worst;
            public readonly float Left;
            public readonly bool Critical;
            public readonly bool Due;
            /// <summary>The upkeep looks after it now (<see cref="Wanted"/>).</summary>
            public readonly bool Wanted;
            /// <summary>2.20.7, leaving home: not due, but below its leave level while the station is about to be left alone (<see cref="TopUpDue"/>).</summary>
            public readonly bool TopUp;

            public State(float level, Item worst, float left, bool critical, bool due, bool wanted, bool topUp = false)
            {
                Level = level;
                Worst = worst;
                Left = left;
                Critical = critical;
                Due = due;
                Wanted = wanted;
                TopUp = topUp;
            }
        }

        /// <summary>Per machine kind and item kind: does it fit (the containable rules only depend on the prefabs).</summary>
        private static Dictionary<(ItemPrefab, ItemPrefab), bool> fitCache => Mine.fitCache;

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
        /// The machine this second: its level and burn, whether it is due, life-critical (people on its sub and their air
        /// failing or the source running out) and wanted (<see cref="Wanted"/>). A broken or gone machine is never due.
        /// </summary>
        private static State Assess(Machine machine, double now)
        {
            if (machine.Item.Removed || machine.Container.Inventory == null) { return default; }
            float level = FuelLevel(machine, out var worst);
            Measure(machine, Burning(machine), now);
            float left = SecondsLeft(level, machine.Rate);
            float threshold = Threshold(machine);
            bool failing = AirFailingOn(machine.Sub);
            bool critical = Critical(machine.Oxygen, PeopleOn(machine.Sub), failing, level, threshold, left, Settings.Lead);
            bool alive = machine.Item.Condition > 0f;
            bool due = alive && DueNow(machine, level, left, failing);
            bool topUp = alive && !due && machine.Place == HomePlace.Station && leaving && TopUpDue(level, Leave(machine)) && !SingleUseIn(machine, worst);
            return new State(level, worst, left, critical, due, Wanted(machine.Place, Settings.Station, Settings.Sub, critical), topUp);
        }

        /// <summary>
        /// Due by its level: oxygen below its threshold or running out (<see cref="Due"/>); fuel nothing refills only near
        /// its end (<see cref="FuelDue"/>), or by the old threshold rule with &lt;Refuel fuellead="0"&gt;.
        /// </summary>
        private static bool DueNow(Machine machine, float level, float left, bool failing) =>
            machine.Oxygen || Settings.FuelLead <= 0f ? Due(level, Threshold(machine), machine.Oxygen, failing, left, Settings.Lead)
                : FuelDue(level, Threshold(machine), left, Settings.FuelLead);

        /// <summary>
        /// The machine's leave level (&lt;Refuel leaveoxygen leavefuel&gt;). 2.22.7 (12-18, S7-9, &lt;HomeFixes stationspares&gt;):
        /// a station oxygen machine where nothing refills a tank, with its burn measured, only to what lasts until the first swap
        /// after the arrival (the burn × &lt;Refuel lead&gt; + <see cref="SpareMargin"/>; never above the setting): each top-up
        /// there took out a tank at 50-60 % that nothing could refill.
        /// </summary>
        private static float Leave(Machine machine)
        {
            float leave = machine.Oxygen ? Settings.LeaveOxygen : Settings.LeaveFuel;
            if (leave <= 0f || !PartialsFirst(machine) || machine.Rate <= MinRate) { return leave; }
            return Math.Min(leave, machine.Rate * Settings.Lead + SpareMargin);
        }

        /// <summary>
        /// 2.22.7 (12-18, canisters-3, &lt;StockFixes cellsuse&gt;): the unit that would come out of an oxygen machine is a
        /// single-use one (no refillableoxygensource): no departure top-up, it is used until due (12-18: Oxygen Cells taken out at
        /// 52-60 %, never used again).
        /// </summary>
        private static bool SingleUseIn(Machine machine, Item worst) =>
            Fixes.CellsUse.On && machine.Oxygen && worst != null && Fits(machine, worst.Prefab) && !Storage.IsRefillable(worst, out _);

        /// <summary>
        /// A spare of this condition is worth putting in instead of what is at <paramref name="current"/>: oxygen by the
        /// old rule (<see cref="SpareWorth"/>); fuel nothing refills when it lasts past the next due point
        /// (<see cref="FuelSpareWorth"/>), so partly used bottles count; a top-up against the leave level.
        /// <paramref name="partials"/> false: the rule for a full spare only (<see cref="Counts"/>).
        /// </summary>
        private static bool Worth(Machine machine, float spare, float current, bool topUp, bool partials = true)
        {
            // 2.22.7 (12-18, S7-9, <HomeFixes stationspares>): at a station that can't refill, a partly used tank (≥ 40 %) is a
            // spare for a due swap when it is clearly fuller than what is in. 2.22.7 review 2 (r2a-1): measured against what is
            // in only (+ SpareMargin, not SpareGain): a kept one comes out of a due swap at 40-50 %, so a rule measured against
            // the due line (threshold + 15 = 65 %) never took one; a 45 % one now replaces a machine at 30 %.
            if (partials && !topUp && PartialsFirst(machine) && spare >= PartialKeep && spare >= current + SpareMargin) { return true; }
            if (machine.Oxygen || Settings.FuelLead <= 0f) { return SpareWorth(spare, current, topUp ? Leave(machine) : Threshold(machine)); }
            return FuelSpareWorth(spare, current, topUp ? Leave(machine) : FuelDueLevel(Settings.Fuel, machine.Rate, Settings.FuelLead));
        }

        /// <summary>
        /// Right before the swap (2.20.7: a player's tank put in a second earlier was swapped, "換上 100%，拿出 100%"): why the
        /// machine doesn't want <paramref name="spare"/> any more, or null while it still does (empty, holding what doesn't
        /// belong, due, or below its leave level for a top-up, and the spare clearly better).
        /// </summary>
        private static string NotNeeded(Machine machine, Item spare, bool topUp)
        {
            if (machine.Item.Removed || machine.Container.Inventory == null || spare == null) { return null; }
            float level = FuelLevel(machine, out var worst);
            if (level <= 0f || (worst != null && !Fits(machine, worst.Prefab))) { return null; }
            float left = SecondsLeft(level, machine.Rate);
            bool wanted = DueNow(machine, level, left, AirFailingOn(machine.Sub)) || (topUp && TopUpDue(level, Leave(machine)));
            if (wanted && Worth(machine, spare.ConditionPercentage, level, topUp)) { return null; }
            return $"裡面已經是 {Burning(machine)?.Name ?? "燃料"}（{level:0}%），不用換";
        }

        /// <summary>"製氧箱 氧氣罐 12%（約 0.8 分鐘）" for the reports.</summary>
        private static string MachineText(Machine machine)
        {
            float level = FuelLevel(machine, out _);
            var item = Burning(machine);
            float left = SecondsLeft(level, machine.Rate);
            bool measuredLongEnough = machine.Place != HomePlace.Station || GameClock.Now - stationSince > SampleTime * 2;
            string time = level <= 0f ? "空了" : float.IsPositiveInfinity(left) ? (machine.Rate <= 0f && machine.Sampled != null && measuredLongEnough ? "沒在燒" : "耗用還沒量到")
                : $"約 {left / 60f:0.#} 分鐘";
            return $"{machine.Item.Name} {(item != null ? $"{item.Name} " : "")}{level:0}%（{time}）";
        }

        /// <summary>The machine's threshold: oxygen machines and the others have their own.</summary>
        private static float Threshold(Machine machine) => machine.Oxygen ? Settings.Oxygen : Settings.Fuel;
    }
}
