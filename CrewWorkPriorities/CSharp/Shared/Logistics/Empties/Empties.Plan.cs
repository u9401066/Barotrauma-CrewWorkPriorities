using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Where one empty goes, the single decision for every path (a swap's spent tank, the routine, tidying): a working
    /// shelf or dock of its own place; the other place's while its own has none (<see cref="HomeScope.MayRefillAt"/>); a
    /// recycle batch now; the deconstructor; the place's empties bin; else (from a pocket or the floor) its own cabinet.
    /// Never nothing silently: <see cref="Plan.Why"/> says why it stays.
    /// </summary>
    internal static partial class Empties
    {
        /// <summary>Where the empty is found.</summary>
        internal enum Source { Pocket, Floor, Cabinet, Away }

        /// <summary>The way out chosen for one empty.</summary>
        internal enum Exit { None, Refill, Cross, Back, Recycle, Scrap, Bin, Home, Storage }

        /// <summary>One empty's way out and what it needs (a container, a batch, a machine), or why it stays.</summary>
        internal sealed class Plan
        {
            public Exit Exit;
            public ItemContainer To;
            public Batch Batch;
            public Deconstructor Machine;
            public string Why;
            /// <summary>2.21.0 g5: no crossing because the sub is about to leave (the line says so).</summary>
            public bool Leaving;
            /// <summary>2.21.0 g4: a scrap verdict that found no machine to take it now, and why ("拆了也拿不到東西").</summary>
            public string NoScrap;
        }

        private static Plan Stay(string why) => new Plan { Exit = Exit.None, Why = why };

        /// <summary>The place an empty belongs to: its origin, and what came from away belongs where the bot is (else the sub).</summary>
        private static HomePlace PlaceFor(Item item, Character bot)
        {
            var origin = HomeScope.Origin(item, quiet: true);
            if (origin != HomePlace.Away) { return origin; }
            var here = HomeScope.PlaceOf(bot?.Submarine ?? item.Submarine);
            return here == HomePlace.Away ? HomePlace.Sub : here;
        }

        /// <summary>
        /// The way out for <paramref name="item"/> of <paramref name="kind"/> found at <paramref name="from"/>, for
        /// <paramref name="bot"/> to take now. Decides only; nothing is started (the smoke check asks it for every empty).
        /// </summary>
        internal static Plan PlanFor(Item item, Character bot, Source from, EmptyKind kind)
        {
            if (item == null || bot == null || kind == EmptyKind.Keep) { return Stay("不是空罐"); }
            var place = PlaceFor(item, bot);
            string why = null, noScrap = null;
            bool leaving = false;
            switch (kind)
            {
                case EmptyKind.Refill:
                {
                    Storage.IsRefillable(item, out bool battery);
                    if (Refilling(item)) { return Stay("正在架子上充"); }
                    if (from == Source.Cabinet && item.ConditionPercentage >= Storage.RefillTripBelow) { return Stay($"還夠（{Storage.RefillTripBelow:0}% 以下才專程去充）"); }
                    bool ownWorks = OwnRefills(place, battery);
                    if (ownWorks)
                    {
                        // Within one place a spent one in a cabinet is storage's reshelving's (its refill moves); in hand or on the floor, ours.
                        if (from == Source.Cabinet && Storage.IsStorageLike(item.Container) && !Storage.IsRefillerKind(item.Container, battery))
                        {
                            return new Plan { Exit = Exit.Storage, Why = $"{HomeScope.PlaceName(place)}有會充的架子，收納的歸位會送過去" };
                        }
                        var home = Storage.HomeFor(item, bot);
                        if (home != null && Storage.IsRefiller(home.Item, battery) && home.Item != item.Container) { return new Plan { Exit = Exit.Refill, To = home, Why = Storage.HomeReason(item) }; }
                        why = $"{HomeScope.PlaceName(place)}會充的架子都滿了或走不到";
                    }
                    else
                    {
                        var shelf = CrossShelf(item, battery, bot, place, out why);
                        if (shelf != null) { return new Plan { Exit = Exit.Cross, To = shelf, Why = $"{HomeScope.PlaceName(place)}沒有會充的架子" }; }
                        leaving = why == LeavingWhy;
                    }
                    break;
                }
                case EmptyKind.Recycle:
                {
                    var batch = PlanRecycle(item, bot, out why);
                    if (batch != null) { return new Plan { Exit = Exit.Recycle, Batch = batch, Why = "合成機回收" }; }
                    break;
                }
                case EmptyKind.Scrap:
                {
                    var machine = ScrapMachine(item, bot, out why);
                    if (machine != null) { return new Plan { Exit = Exit.Scrap, Machine = machine, To = machine.InputContainer, Why = "拆解機" }; }
                    noScrap = why;
                    break;
                }
            }
            Plan With(Plan p)
            {
                p.Leaving = leaving;
                p.NoScrap = noScrap;
                return p;
            }
            // A tank or cell in a cabinet waits there for a shelf (carried into the bin it would only wait there).
            if (from == Source.Cabinet && kind == EmptyKind.Refill) { return With(Stay($"{why}，原地等")); }
            // Waiting: the bin of its place (a spent thing doesn't fill the cabinets of its kind). Storage's gathering and
            // reshelving leave the bin's empties alone (Empties.InBin, Storage.GatherTarget), so it stays there.
            var bin = BinTakes(item, bot, place, out string binWhy);
            if (bin != null) { return With(new Plan { Exit = Exit.Bin, To = bin, Why = why }); }
            if (from == Source.Pocket || from == Source.Floor)
            {
                // Never left in a pocket: its own cabinet, as tidying would.
                var home = Storage.HomeFor(item, bot);
                if (home != null && home.Item != item.Container) { return With(new Plan { Exit = Exit.Home, To = home, Why = $"{why ?? binWhy}；{Storage.HomeReason(item)}" }); }
                return With(Stay($"{why ?? binWhy}；{Storage.HomeReason(item)}"));
            }
            return With(Stay(string.Join("；", new[] { why, binWhy }.Where(s => !string.IsNullOrEmpty(s)))));
        }

        /// <summary>When a working shelf or dock was last seen at each place (oxygen, battery).</summary>
        private static readonly Dictionary<(HomePlace, bool), double> refillerSeen = new Dictionary<(HomePlace, bool), double>();
        /// <summary>A place counts as refilling for this long after its last working shelf was seen (a short power dip sends nothing across the dock).</summary>
        private const double RefillerMemory = 90.0;

        /// <summary>
        /// The place has a working shelf (or dock) of this kind now, or had one less than <see cref="RefillerMemory"/> s ago:
        /// the crossing is for a place that really has none, not for a moment's power dip.
        /// </summary>
        private static bool OwnRefills(HomePlace place, bool battery)
        {
            double now = Timing.TotalTime;
            if (Storage.Refillers(battery).Any(r => HomeScope.PlaceOf(r.Submarine) == place))
            {
                refillerSeen[(place, battery)] = now;
                return true;
            }
            return refillerSeen.TryGetValue((place, battery), out double seen) && now - seen < RefillerMemory;
        }

        /// <summary>
        /// The other home place's working shelf or dock nearest the item that takes it now, while its own place has none
        /// (&lt;Empties cross&gt;, <see cref="HomeScope.MayRefillAt(Item, Item, bool)"/>), that the bot may open and go to.
        /// 2.21.0 g5: none while the sub is about to leave (<see cref="HomeScope.LeavingSoon"/>): it would sail away.
        /// </summary>
        private static ItemContainer CrossShelf(Item item, bool battery, Character bot, HomePlace own, out string why)
        {
            why = $"{HomeScope.PlaceName(own)}沒有會{(battery ? "充電" : "充氣")}的架子";
            if (!Settings.Cross) { why += "（cross=\"false\"，不到另一處充）"; return null; }
            if (HomeScope.Station == null || !HomeScope.IsHome(HomeScope.Station)) { return null; }
            // 2.21.1 (E-01, <StationFixes recall>): the 2.21.0 recall rule has a switch; off and in a legacy round, 2.20.7 crosses.
            if (HomeScope.LeavingSoon && Fixes.Recall.On)
            {
                why = LeavingWhy;
                Audit.Count("空罐回收", "召回時不跨過去充（次）");
                return null;
            }
            ItemContainer best = null;
            float bestDistance = float.MaxValue;
            foreach (var shelf in Storage.Refillers(battery))
            {
                var place = HomeScope.PlaceOf(shelf.Submarine);
                if (place == own || !HomeScope.MayRefillAt(item, shelf, ownSideRefills: false)) { continue; }
                var c = shelf.GetComponent<ItemContainer>();
                if (c?.Inventory == null || !c.Inventory.CanBePut(item) || !c.ShouldBeContained(item, out _)) { continue; }
                if (!shelf.HasAccess(bot) || !shelf.IsInteractable(bot) || Storage.Unreachable(bot, shelf)) { continue; }
                if (HomeScope.WhyNotAt(bot, shelf.Submarine, HomeWork.Upkeep, false, quiet: true) != null) { continue; }
                float d = Vector2.DistanceSquared(shelf.WorldPosition, item.WorldPosition);
                if (d >= bestDistance) { continue; }
                bestDistance = d;
                best = c;
            }
            if (best == null) { why += "，另一處會充的架子也滿了（或現在不能去）"; }
            return best;
        }

        /// <summary>
        /// Where a tank or cell that was refilled on the other place's shelf goes back to: a cabinet of its own place
        /// (storage's choice for that place); null with the reason when there is none or the bot may not go.
        /// </summary>
        private static ItemContainer BackHome(Item item, Character bot, out string why)
        {
            why = null;
            var origin = HomeScope.Origin(item, quiet: true);
            if (origin == HomePlace.Away) { why = "沒有原處"; return null; }
            if (origin == HomePlace.Station && HomeScope.WhyNotAt(bot, HomeScope.Station, HomeWork.Upkeep, false, quiet: true) is string gate) { why = gate; return null; }
            var target = Storage.ContainerIn(bot, item, origin);
            if (target == null || !HomeScope.MayStore(item, target)) { why = $"{HomeScope.PlaceName(origin)}沒有櫃子放得下"; return null; }
            return target.GetComponent<ItemContainer>();
        }

        /// <summary>
        /// An idle deconstructor of the sub that takes the scrap now (on, powered, nothing in its input) and the bot may
        /// use; never the station's property (<see cref="HomeScope.MaySalvage(HomePlace)"/>). Under scrap="safe" also one that
        /// makes something of this item at its condition (<see cref="MachineYields"/>) and that nobody has selected.
        /// </summary>
        private static Deconstructor ScrapMachine(Item item, Character bot, out string why)
        {
            why = null;
            if (!HomeScope.MaySalvage(HomeScope.SalvageOrigin(item))) { why = StationScrapWhy; return null; }
            IEnumerable<Deconstructor> machines = Fabrication.Machines().Decons;
            // 2.21.0 g4 (S3): only a machine that makes something of it at its condition, nobody standing at it; a refusal at the machine waits.
            bool safe = Settings.Scrap == "safe";
            if (safe)
            {
                if (scrapHeld.TryGetValue(item, out var held) && Timing.TotalTime < held.Until) { why = held.Why; return null; }
                var yielding = machines.Where(d => MachineYields(item, d.Item)).ToList();
                if (yielding.Count == 0 && machines.Any()) { why = "拆了也拿不到東西"; return null; }
                machines = yielding;
            }
            var machine = machines
                .Where(d => !d.IsActive && d.HasPower && d.InputContainer?.Inventory.IsEmpty() == true && d.InputContainer.Inventory.CanBePut(item) &&
                    d.Item.IsInteractable(bot) && !Armory.IsLocked(d.Item, bot) && !Storage.Unreachable(bot, d.Item) && (!safe || UsingMachine(d.Item, bot) == null))
                .OrderBy(d => Vector2.DistanceSquared(d.Item.WorldPosition, item.WorldPosition)).FirstOrDefault();
            if (machine == null) { why = safe && machines.Any(d => UsingMachine(d.Item, bot) != null) ? "有人在用拆解機" : NoMachineWhy; }
            return machine;
        }

        /// <summary>No deconstructor takes it now (2.20.7's wait, not a safe-rule refusal).</summary>
        private const string NoMachineWhy = "拆解機在忙、沒電或沒有";
        /// <summary>The station's property is never scrapped (2.20.7).</summary>
        private const string StationScrapWhy = "是哨站的，不拆";

        /// <summary>The reason a tank or cell stays on its own side while the departure recall is on.</summary>
        private const string LeavingWhy = "要開船了，不拿到另一處充";
    }
}
