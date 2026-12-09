using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Which rods still burn (2.20.7, &lt;ReactorFuel leftovers&gt;). A rod's heat doesn't depend on its wear, only how long
    /// it lasts, so any rod with fuel left is as good as a new one for a while. Played 12-08: rods were swapped at 9-13 %
    /// and spares had to be 20 %, so every swap used a new rod and left a dead one; 41 piled up. Now a rod still burns
    /// while some reactor here would load it: one with a free slot on automatic control takes any rod with fuel left as an
    /// extra (the burn-up), any reactor one worth a refuel trip (<see cref="Useful"/>) as a replacement, or as the last
    /// resort any rod above its recycle line (recycling won't take it, so it stays aboard). The empties (recycling) ask
    /// <see cref="WantsToBurn"/> and leave those alone; the rest is spent.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>The rod still has fuel a reactor here will use up: don't recycle or scrap it.</summary>
        internal static bool WantsToBurn(Item rod) => BurnWhyNot(rod) == null;

        /// <summary>Why no reactor here would burn this rod any more (null: one would, or it is burning now). For the logs and the smoke check.</summary>
        internal static string BurnWhyNot(Item rod)
        {
            if (rod == null || rod.Removed || !rod.HasTag(FuelTag)) { return "不是燃料棒"; }
            float left = rod.ConditionPercentage;
            if (rod.Container?.GetComponent<Reactor>() != null) { return rod.Condition > 0f ? null : "在反應爐裡燒完了（0%）"; }
            // 2.21.0: a warden's staged next rod is fuel whatever it is (recycling and the chores leave it alone).
            if (IsStaged(rod)) { return null; }
            // 2.20.6's rule (or the feature off): what the recycle recipe doesn't take still counts as fuel.
            if (!Settings.Enabled || !Settings.Leftovers) { return left > SpentAt(rod.Prefab) ? null : $"剩 {left:0.#}%，在回收線 {SpentAt(rod.Prefab):0}% 以下"; }
            if (left <= Settings.MinLeft) { return $"剩 {left:0.#}%（{Settings.MinLeft:0.#}% 以下算燒完）"; }
            var place = RodPlace(rod);
            if (place == HomePlace.Station)
            {
                // Our station's own rods are for its reactors (we don't run them; a player might): kept while one takes them.
                return stationReactors.Any(r => !r.Removed && r.GetComponent<ItemContainer>()?.CanBeContained(rod) == true) ? null : "哨站沒有放得進它的反應爐";
            }
            string why = "船上沒有放得進它的反應爐";
            float spentAt = SpentAt(rod.Prefab);
            foreach (var watch in watches.Values)
            {
                if (watch.Item.Removed || !watch.Container.CanBeContained(rod)) { continue; }
                if (CouldBurnUp(watch)) { return null; }
                // 2.21.0: a warden feeds this swap-only reactor, so a leftover that lasts the staging round trip is loaded too.
                if (WardenFeeds(watch, rod)) { return null; }
                // Where it can only replace a rod, the refuel prefers one worth the trip (Best). One that isn't is spent only if
                // recycling takes it (at or below the recycle line): above it, it stays aboard anyway and is the refuel's last
                // resort, so it is fuel (12-09 re-check: counted spent, it fell out of the spares and raised false low-fuel
                // warnings; with a long lead even a new rod failed the trip test).
                var burn = BurnOf(watch, Math.Max(LiveRods(watch.Container).Count(), 1));
                float rate = burn.Rate;
                if (Useful(rod, burn) || left > spentAt) { return null; }
                why = burn.Points > 0f
                    ? $"剩 {left:0.#}% 撐不到 {UsefulSeconds:0} 秒（每秒 {burn.Points:0.###} 點）又在回收線 {spentAt:0}% 以下，{watch.Item.Name} 又不能多放一根來燒完"
                    : $"剩 {left:0.#}% 撐不到 {UsefulSeconds:0} 秒（每秒 {rate:0.###}%）又在回收線 {spentAt:0}% 以下，{watch.Item.Name} 又不能多放一根來燒完";
            }
            return why;
        }

        /// <summary>
        /// The home place a loose rod is for: its origin; loot from away where it lies (the sub when it is carried or lies
        /// away: it is brought home).
        /// </summary>
        internal static HomePlace RodPlace(Item rod)
        {
            var origin = HomeScope.Origin(rod, quiet: true);
            if (origin != HomePlace.Away) { return origin; }
            if (rod.GetRootInventoryOwner() is Character) { return HomePlace.Sub; }
            var lying = HomeScope.PlaceOf(rod.Submarine);
            return lying == HomePlace.Away ? HomePlace.Sub : lying;
        }

        /// <summary>
        /// This reactor could take a rod with any fuel left as an extra and burn it up (<see cref="TryBurnUp"/>): the burn-up
        /// and the balance on, automatic control, more than one slot. A structural answer (a slot taken now frees up later).
        /// </summary>
        private static bool CouldBurnUp(Watch watch) =>
            Settings.BurnUp && Settings.Balance && watch.Reactor.AutoTemp && watch.Container.Capacity >= 2;

        /// <summary>For the smoke check: this watched reactor could burn up any leftover (<see cref="CouldBurnUp"/>).</summary>
        internal static bool BurnsUpIn(Item reactorItem) => reactorItem != null && watches.TryGetValue(reactorItem, out var watch) && CouldBurnUp(watch);

        /// <summary>
        /// A rod with <paramref name="percent"/> left keeps burning at least &lt;ReactorFuel lead&gt; seconds at
        /// <paramref name="rate"/> (% a second); with no burn known, while it is above &lt;ReactorFuel low&gt;.
        /// </summary>
        internal static bool Lasts(float percent, float rate) => rate > 0f ? percent / rate > Settings.Lead : percent > Settings.Low;

        /// <summary>A refuel rod is worth the trip when it lasts this many lead times (so the next trip is that far away).</summary>
        private const float UsefulLeads = 4f;
        /// <summary>...and at least this many seconds, whatever the lead.</summary>
        private const float UsefulAtLeast = 300f;

        /// <summary>How long (s) a rod loaded by a refuel must burn for the trip to be worth it.</summary>
        internal static float UsefulSeconds => Math.Max(Settings.Lead * UsefulLeads, UsefulAtLeast);

        /// <summary>
        /// A rod with <paramref name="percent"/> left is worth a refuel trip at <paramref name="rate"/>: it burns
        /// <see cref="UsefulSeconds"/> before it runs out (one that barely outlasts the lead is due again within seconds, or
        /// a couple of minutes beside another; 12-09 review). With no burn known, <see cref="Lasts"/>.
        /// </summary>
        internal static bool Useful(float percent, float rate) => rate > 0f ? percent / rate > UsefulSeconds : Lasts(percent, rate);

        /// <summary><see cref="Lasts(float, float)"/> for one rod at a burn (2.21.0 fixes: in condition points, so thorium and quality rods count right).</summary>
        private static bool Lasts(Item rod, in RodBurn burn) => burn.Outlasts(rod, Settings.Lead);

        /// <summary><see cref="Useful(float, float)"/> for one rod at a burn.</summary>
        private static bool Useful(Item rod, in RodBurn burn) => burn.Outlasts(rod, UsefulSeconds);

        /// <summary>
        /// One rod's burn (% a second) in this reactor with <paramref name="rods"/> live rods: the measured burn scaled by how
        /// many shared it (automatic control keeps the heat, so each of two rods burns half as fast); with none measured, the
        /// last voyage's; 0 when nothing is known.
        /// </summary>
        private static float RateFor(Watch watch, int rods)
        {
            if (watch.Rate > 0f) { return watch.Rate * Math.Max(watch.RateRods, 1) / Math.Max(rods, 1); }
            return voyageRate > 0f ? voyageRate : 0f;
        }

        /// <summary>The fuel of the rods among <paramref name="rods"/> that last &lt;ReactorFuel lead&gt; seconds at <paramref name="burn"/>.</summary>
        private static float LastingHeat(ItemContainer container, IEnumerable<Item> rods, RodBurn burn) =>
            rods.Where(r => r.Condition > 0f && Lasts(r, burn)).Sum(r => Heat(container, r));

        /// <summary>A free slot now: an empty one, or one a burnt-out rod holds (it comes out on the same visit).</summary>
        internal static bool Room(ItemContainer container) =>
            container.Inventory.AllItems.Count() < container.Inventory.Capacity || Rods(container).Any(i => i.Condition <= 0f);

        /// <summary>
        /// The next rod may go in next to the weakest (no swap): automatic control with the balance on and no signal
        /// control (so the heat stays when the fuel doubles), powered, and a free slot.
        /// </summary>
        private static bool MayAdd(Watch watch) => AddWhyNot(watch) == null;

        /// <summary>
        /// Two rods at once are safe here: automatic control (no signals) with the balance on keeps the heat when the fuel
        /// changes, and no bot operates it (vanilla's operator takes a rod out again when the fuel exceeds what the load
        /// needs: ReactorBase.CrewAIOperate, TooMuchFuel → DropFuel).
        /// </summary>
        internal static bool AddSafe(Reactor reactor) => Settings.Balance && reactor.AutoTemp && !reactor.CurrentlyControlledBySignals && !OperatedByBot(reactor.Item);

        /// <summary>A bot sits at the reactor's controls (vanilla's operate job).</summary>
        private static bool OperatedByBot(Item reactor) => Character.CharacterList.Any(c => !c.IsPlayer && !c.IsDead && c.SelectedItem == reactor);

        /// <summary>Why the next rod in this reactor can't go in beside the weakest (null: it can), for the logs and the smoke check.</summary>
        private static string AddWhyNot(Watch watch) =>
            !Settings.BurnDown ? "burndown 關閉" : !Settings.Balance ? "balance 關閉" : !watch.Reactor.PowerOn ? "反應爐沒開"
            : !watch.Reactor.AutoTemp ? "手動控制（只一換一）" : watch.Reactor.CurrentlyControlledBySignals ? "訊號控制中"
            : OperatedByBot(watch.Item) ? "有人在操作反應爐（原版會把多的拿掉）" : !Room(watch.Container) ? "沒有空槽" : null;

        /// <summary>A place a spare may lie: a crew sub, or our station while it is joined.</summary>
        private static bool AtHome(Submarine sub) =>
            sub != null && (WorldState.IsCrewSub(sub) || (HomeScope.Station != null && sub == HomeScope.Station && HomeScope.Joined));
    }
}
