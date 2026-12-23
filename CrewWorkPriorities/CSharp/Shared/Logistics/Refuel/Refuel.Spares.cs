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
            if (!fitsSomeOf.SetEquals(machines.Select(m => m.Item.Prefab)))
            {
                fitsSome.Clear();
                fitsSomeOf.Clear();
                fitsSomeOf.UnionWith(machines.Select(m => m.Item.Prefab));
            }
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !FitsSome(item.Prefab)) { continue; }
                if (item.Illegitimate || item.GetRootInventoryOwner() is Character || !HomeScope.IsLifeHome(item.Submarine)) { continue; }
                if (!Storage.HoldsSpares(item.Container)) { continue; }
                var origin = HomeScope.Origin(item, quiet: true);
                spares.Add(new Spare { Item = item, Place = origin == HomePlace.Away ? HomeScope.PlaceOf(item.Submarine) : origin });
            }
        }

        /// <summary>
        /// Per item kind: does it fit one of the listed machines, whose kinds are in <see cref="fitsSomeOf"/> (2.26.0: every item in
        /// the world was asked for every machine, in a benchmark 2.9 ms a call; the answer changes only with the machines' kinds).
        /// </summary>
        private static readonly Dictionary<ItemPrefab, bool> fitsSome = new Dictionary<ItemPrefab, bool>();
        private static readonly HashSet<ItemPrefab> fitsSomeOf = new HashSet<ItemPrefab>();

        /// <summary>This kind of item fits one of the listed machines.</summary>
        private static bool FitsSome(ItemPrefab prefab) =>
            fitsSome.TryGetValue(prefab, out bool fits) ? fits : fitsSome[prefab] = machines.Any(m => Fits(m, prefab));

        /// <summary>
        /// The best spare for this machine (<paramref name="bot"/>: one it may take; null: any, to know whether there is one):
        /// its own place's first; otherwise the other place's, if <see cref="HomeScope.MayDraw"/> allows it for this
        /// <paramref name="need"/>. Only spares the machine's sub can be walked to from (the same sub or a joined one).
        /// A top-up (<paramref name="topUp"/>) is measured against the leave level, and never crosses (it is Normal).
        /// </summary>
        private static Item PickSpare(Machine machine, Character bot, float level, DrawNeed need, double now, bool topUp = false)
        {
            RefreshSpares(now);
            var own = Best(machine, bot, level, now, s => s.Place == machine.Place, topUp, need != DrawNeed.Normal);
            if (own != null) { return own; }
            if (need == DrawNeed.Normal)
            {
                // 2.22.7 (12-18, S7-10, <HomeFixes stationfuel>): an empty station fuel machine with no station spare draws what
                // the sub holds above its keep (12-18: both ethanol generators of the station at 0 % for two rounds).
                // 2.22.8 (K3, power-2, G16, <ShipFixes powerfeed>): a fuel generator whose stop starves an important load draws the same way.
                if (!FuelDrawDue(machine, level, topUp) && !PowerDrawDue(machine, topUp, now)) { return own; }
                need = DrawNeed.Restock;
            }
            foreach (var source in new[] { HomePlace.Sub, HomePlace.Station }.Where(p => p != machine.Place))
            {
                var fromThere = spares.Where(s => s.Place == source && Reachable(machine, s.Item) && Usable(machine, bot, s.Item, level, now, topUp)).ToList();
                if (fromThere.Count == 0) { continue; }
                int reserve = Reserve(source, machine, fromThere[0].Item);
                // 2.22.7 review (canisters-3): the same keep as the harbor's spares carry (the sub's stock-ledger top-up too).
                if (need == DrawNeed.Restock && source == HomePlace.Sub)
                {
                    reserve = System.Math.Max(reserve, System.Math.Max(Upkeep.SubKeepOf(fromThere[0].Item), Harbor.SubStockWant(fromThere[0].Item)));
                }
                if (!HomeScope.MayDraw(source, machine.Place, need, fromThere.Count, reserve, consumerHasUsable: false)) { continue; }
                if (Best(machine, bot, level, now, s => s.Place == source, topUp) is Item other) { return other; }
            }
            return null;
        }

        /// <summary>Some spare could be taken for this machine (no bot asked).</summary>
        private static bool AnySpare(Machine machine, float level, DrawNeed need, double now, bool topUp = false) => PickSpare(machine, null, level, need, now, topUp) != null;

        /// <summary>
        /// The best among the spares <paramref name="among"/> picks that the bot (if any) may take: for oxygen the fullest
        /// (<see cref="SpareScore"/>); for fuel nothing refills the emptiest worth it (<see cref="FuelSpareScore"/>, 2.20.7:
        /// the quarter bottles left by earlier swaps are used up first).
        /// </summary>
        private static Item Best(Machine machine, Character bot, float level, double now, System.Func<Spare, bool> among, bool topUp = false, bool critical = false)
        {
            Item best = null;
            float bestScore = float.MinValue;
            // 2.22.7 (12-18, S7-9, <HomeFixes stationspares>): at a station that can't refill, the partly used tanks first
            // (never for a life-critical swap: that one takes the fullest).
            bool useUp = (!machine.Oxygen && Settings.FuelLead > 0f) || (!critical && PartialsFirst(machine));
            foreach (var spare in spares)
            {
                var item = spare.Item;
                if (!among(spare) || !Reachable(machine, item) || !Usable(machine, bot, item, level, now, topUp)) { continue; }
                if (bot != null && !MayTake(item, bot)) { continue; }
                float distance = Vector2.Distance(item.WorldPosition, machine.Item.WorldPosition);
                float score = useUp ? FuelSpareScore(item.ConditionPercentage, distance) : SpareScore(item.ConditionPercentage, distance);
                if (score <= bestScore) { continue; }
                bestScore = score;
                best = item;
            }
            return best;
        }

        /// <summary>The bot can get at the spare: allowed to touch it, its cabinet opens for it (the grant's pick and the appraisal ask the same).</summary>
        private static bool MayTake(Item item, Character bot) =>
            item.IsInteractable(bot) && !Armory.IsLocked(item, bot) && (item.Container == null || item.Container.HasAccess(bot));

        /// <summary>The spare lies on the machine's sub or one joined to it (undocked, the other side is out of reach).</summary>
        private static bool Reachable(Machine machine, Item item)
        {
            var sub = item.Submarine;
            return sub != null && machine.Sub != null && (sub == machine.Sub || sub.IsConnectedTo(machine.Sub));
        }

        /// <summary>
        /// Still where it was listed, fits, worth it, and nobody is on the way with it. 2.22.8 (K3, W5): with the wave-2 jobs a
        /// spare <paramref name="bot"/> couldn't get is passed over by that bot (FailMemory, EndCause.BadSpare); without them, by
        /// everyone (2.22.7's badSpares). <paramref name="bot"/> null: any bot (the offer's pickup; the appraisal checks the bot).
        /// </summary>
        private static bool Usable(Machine machine, Character bot, Item item, float level, double now, bool topUp = false)
        {
            if (item.Removed || item.GetRootInventoryOwner() is Character || !Fits(machine, item.Prefab)) { return false; }
            if (BoardOn ? bot != null && FailMemory.IsHeld(bot, SpareKey(item), now) : badSpares.TryGetValue(item, out double until) && now < until) { return false; }
            if (SpareTaken(item)) { return false; }
            return Worth(machine, item.ConditionPercentage, level, topUp);
        }

        /// <summary>2.22.8 (K3, W5): the failure memory's key of a spare (kind Job, the spare, source Refuel).</summary>
        private static WorkKey SpareKey(Item spare) => new WorkKey(WorkKind.Job, spare.ID, (int)ErrandSource.Refuel);

        /// <summary>
        /// A spare of this condition counts as one for an empty machine of the kind (the reports, the restock): the swap rules'
        /// own measure, for a full spare. 2.22.7 review (canisters-1): a kept partial tank (S7-9) never counts, so the
        /// station's reserve, the sub's keep and the arrival report aren't met by 40-64 % tanks.
        /// </summary>
        private static bool Counts(Machine machine, float condition) => Worth(machine, condition, 0f, false, partials: false);

        /// <summary>
        /// What the other place keeps for itself: the station its &lt;Home reserveoxygen reservefuel&gt;; the sub what its
        /// readiness list wants aboard of that kind (one oxygen tank per crew member by default).
        /// </summary>
        private static int Reserve(HomePlace source, Machine machine, Item sample) =>
            source == HomePlace.Station ? (machine.Oxygen ? HomeScope.Settings.ReserveOxygen : HomeScope.Settings.ReserveFuel) : Readiness.SubKeeps(sample);

        /// <summary>Usable spares of the station for its oxygen machines and for the others (the arrival report and the readiness line).</summary>
        private static (int Oxygen, int Fuel, string OxygenName, string FuelName) CountStationSpares(double now)
        {
            var oxygen = SparesFor(HomePlace.Station, true, now);
            var fuel = SparesFor(HomePlace.Station, false, now);
            return (oxygen.Count, fuel.Count, MostName(oxygen, "氧氣瓶"), MostName(fuel, "燃料"));
        }

        /// <summary>
        /// The loose spares of <paramref name="place"/> that count for one of the station's oxygen machines (or, with
        /// <paramref name="oxygen"/> false, one of its other machines): fitting, and worth putting into an empty one by the
        /// swap rules themselves (<see cref="Counts"/>: a quarter bottle counts for a generator, a quarter tank doesn't).
        /// </summary>
        private static List<Item> SparesFor(HomePlace place, bool oxygen, double now)
        {
            RefreshSpares(now);
            var kind = machines.Where(m => m.Place == HomePlace.Station && m.Oxygen == oxygen && !m.Item.Removed).ToList();
            if (kind.Count == 0) { return new List<Item>(); }
            return spares.Where(s => s.Place == place && !s.Item.Removed && s.Item.GetRootInventoryOwner() is not Character &&
                kind.Any(m => Fits(m, s.Item.Prefab) && Counts(m, s.Item.ConditionPercentage))).Select(s => s.Item).ToList();
        }

        /// <summary>Partly used tanks kept at a station without a shelf are spares from this condition (%) on (S7-9).</summary>
        internal const float PartialKeep = 40f;

        /// <summary>When the station's working tank shelves were last looked for, and whether there was one.</summary>
        private static double stationRefillAt = double.NegativeInfinity;
        private static bool stationRefills;

        /// <summary>Our station has a working tank shelf (Storage.Refillers; looked for at most every 5 s).</summary>
        internal static bool StationRefills()
        {
            double now = GameClock.Now;
            if (now >= stationRefillAt && now - stationRefillAt < SparesInterval) { return stationRefills; }
            stationRefillAt = now;
            stationRefills = HomeScope.Station != null && Storage.Refillers(false).Any(r => HomeScope.PlaceOf(r.Submarine) == HomePlace.Station);
            return stationRefills;
        }

        /// <summary>
        /// 2.22.7 (12-18, S7-9, &lt;HomeFixes stationspares&gt;): a station oxygen machine where nothing refills a tank: the
        /// partly used ones (≥ <see cref="PartialKeep"/>) count as spares and are used first.
        /// </summary>
        private static bool PartialsFirst(Machine machine) =>
            Fixes.StationSpares.On && machine.Oxygen && machine.Place == HomePlace.Station && !StationRefills();

        /// <summary>
        /// 2.22.7 (12-18, S7-10, &lt;HomeFixes stationfuel&gt;): a station fuel machine (not oxygen) that is empty and due (not a
        /// top-up) may draw from the sub's spares above its keep (DrawNeed.Restock; the bottle becomes the station's at the swap).
        /// </summary>
        private static bool FuelDrawDue(Machine machine, float level, bool topUp) =>
            Fixes.StationFuel.On && !topUp && !machine.Oxygen && machine.Place == HomePlace.Station && level <= 0f;

        /// <summary>The swap of <paramref name="spare"/> into this machine is such a draw (the spare is the sub's, the machine the station's fuel machine).</summary>
        private static bool FuelDrawn(Machine machine, Item spare) =>
            Fixes.StationFuel.On && spare != null && !machine.Oxygen && machine.Place == HomePlace.Station && HomeScope.Origin(spare, quiet: true) == HomePlace.Sub;

        /// <summary>
        /// Where a unit taken out of <paramref name="machineItem"/> is kept instead of the empties (null: as before), and the
        /// partly used one it is combined with there. 2.22.7 (12-18, canisters-3, &lt;StockFixes cellsuse&gt;): a single-use
        /// oxygen source still partly full goes to the nearest same-kind partly full one of its place the bot may reach, and
        /// is combined into it (ItemLedger.Combine). 2.22.7 (12-18, S7-9, &lt;HomeFixes stationspares&gt;): a refillable tank at
        /// <see cref="PartialKeep"/> % or more from a station machine where nothing refills goes into the station's storage as a
        /// spare (Storage.ContainerIn), not to the empties (12-18: 「換下的 氧氣罐（4x–5x%）沒放上架子 → 交給回收」).
        /// </summary>
        internal static Item KeepFor(Item old, Item machineItem, Character bot, out Item partner)
        {
            partner = null;
            var machine = machines.FirstOrDefault(m => m.Item == machineItem);
            if (machine == null || old == null || old.Removed || bot == null || !machine.Oxygen) { return null; }
            bool refillable = Storage.IsRefillable(old, out bool battery);
            if (battery) { return null; }
            if (!refillable)
            {
                if (!Fixes.CellsUse.On || old.Condition <= 0f || old.IsFullCondition) { return null; }
                RefreshSpares(GameClock.Now);
                // 2.22.7 review (canisters-4): never a partner in a crate vanilla's cleanup empties, nor across the ownership line.
                partner = spares.Where(s => s.Place == machine.Place && s.Item != old && !s.Item.Removed && s.Item.Prefab == old.Prefab && s.Item.Condition > 0f &&
                        !s.Item.IsFullCondition && s.Item.Container is Item c && Storage.HoldsSpares(c) && c.HasAccess(bot) && c.IsInteractable(bot) &&
                        !(Fixes.CleanupCrates.On && c.HasTag(Tags.AllowCleanup)) && HomeScope.MayStore(old, c) &&
                        !Storage.Unreachable(bot, c) && Reachable(machine, s.Item) && s.Item.GetRootInventoryOwner() is not Character)
                    .OrderBy(s => Vector2.DistanceSquared(s.Item.WorldPosition, bot.WorldPosition)).Select(s => s.Item).FirstOrDefault();
                return partner?.Container;
            }
            if (!PartialsFirst(machine) || old.ConditionPercentage < PartialKeep) { return null; }
            // 2.22.7 review 2 (r2a-1): kept partials don't count as the station's reserve (Counts), so full tanks keep coming
            // and a partial is used only once a machine is low: keep at most <Home reserveoxygen> of them, the rest go to the
            // empties as before (they piled up in the outpost cabinets).
            RefreshSpares(GameClock.Now);
            int kept = spares.Count(s => s.Place == HomePlace.Station && s.Item != old && !s.Item.Removed && s.Item.GetRootInventoryOwner() is not Character &&
                Fits(machine, s.Item.Prefab) && s.Item.ConditionPercentage >= PartialKeep && !Counts(machine, s.Item.ConditionPercentage));
            if (kept >= HomeScope.Settings.ReserveOxygen) { return null; }
            return Storage.ContainerIn(bot, old, HomePlace.Station);
        }

        /// <summary>The name most of these items have (the fallback with none).</summary>
        private static string MostName(List<Item> items, string fallback) =>
            items.Count == 0 ? fallback : items.GroupBy(i => i.Name).OrderByDescending(g => g.Count()).First().Key;
    }
}
