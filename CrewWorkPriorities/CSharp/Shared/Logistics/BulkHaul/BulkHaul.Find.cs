// 2.23.0 K4 (SPEC-2.23.0 §4). Three sources, one shape: the empties of the routine's survey grouped by the exit Empties.PlanFor
// gives them; what lies in the players' decon bin (DeconBins); what players marked for deconstruction (vanilla's
// Item.DeconstructItems, whose order carries one piece per trip, Ref R240).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K4): the piles worth a crate.</summary>
    internal static partial class BulkHaul
    {
        /// <summary>Nearer than this to its exit (pixels) a piece is no reason for a crate ("a few metres").</summary>
        private const float Near = 500f;
        /// <summary>Pieces taken into one haul at most (the rest is the next one's).</summary>
        private const int MostPieces = 120;
        /// <summary>No empty crate at home: looked for again after this long.</summary>
        private const double NoCrateFor = 60.0;

        /// <summary>After a failed haul, the same kind of pile at the same place waits until then.</summary>
        private static Dictionary<(Pile, HomePlace), double> rest => Mine.rest;

        /// <summary>One pile as found: its pieces and its way out.</summary>
        private sealed class Found
        {
            /// <summary>Why the pieces go.</summary>
            public Pile From;
            /// <summary>The home place they belong to.</summary>
            public HomePlace Side;
            /// <summary>The deconstructor (null: a container).</summary>
            public Deconstructor Machine;
            /// <summary>Where it is unloaded.</summary>
            public ItemContainer To;
            /// <summary>Onto the other home place's shelf.</summary>
            public bool Cross;
            /// <summary>The pieces: all of them open to <see cref="Who"/>.</summary>
            public List<Item> Pieces;
            /// <summary>The one they were chosen for (the board decides who goes; at least this one can).</summary>
            public Character Who;
        }

        /// <summary>Every 5 s in peace: what the players want taken apart (their bin, their marks), while a haul may start.</summary>
        private static void FindPiles(double now)
        {
            if (hauls.Count >= MaxHauls) { return; }
            HashSet<Item> taken = null;
            var bin = DeconBins.Items.ToList();
            if (bin.Count >= Fixes.BulkMin.Value) { taken = Empties.TakenNow(); StartDecon(Pile.DeconBin, bin, taken, now); }
            if (Item.DeconstructItems.Count < Fixes.BulkMin.Value) { return; }
            StartDecon(Pile.Marked, Item.DeconstructItems.Where(i => !i.Removed && i.Container?.HasTag(DeconBins.BinTag) != true).ToList(), taken ?? Empties.TakenNow(), now);
        }

        /// <summary>The bin's or the marked pieces, one home place at a time, to the nearest deconstructor that gives something for them.</summary>
        private static void StartDecon(Pile from, List<Item> items, HashSet<Item> taken, double now)
        {
            foreach (var side in items.GroupBy(i => HomeScope.PlaceOf(i.Submarine)))
            {
                if (side.Key == HomePlace.Away || Resting(from, side.Key, now)) { continue; }
                var free = side.Where(i => !taken.Contains(i) && MayTake(i, from)).ToList();
                if (free.Count < Fixes.BulkMin.Value || HandFor(free, out var his) is not Character who) { continue; }
                var machine = MachineFor(his, side.Key, who);
                if (machine == null) { continue; }
                Start(new Found { From = from, Side = side.Key, Machine = machine, To = machine.InputContainer, Who = who, Pieces = his.Where(i => Empties.MachineYields(i, machine.Item)).ToList() }, now);
            }
        }

        /// <summary>
        /// The empties routine surveyed home (its pass begins): what lies on floors and in cabinets, grouped by kind and place; a
        /// group whose first piece has an exit that takes enough of them becomes a haul, and the pass leaves its pieces alone
        /// (Empties.Busy). Pockets are their owners' (the routine's pinned trips).
        /// </summary>
        internal static void FromSurvey(List<(Item Item, Empties.Source From)> survey, double now)
        {
            if (!MayRun(null) || survey.Count < Fixes.BulkMin.Value) { return; }
            var taken = Empties.TakenNow();
            AdoptCrates(survey, taken, now);
            var groups = survey.Where(x => x.From is Empties.Source.Floor or Empties.Source.Cabinet && !taken.Contains(x.Item) && MayTake(x.Item, Pile.Empties))
                .Select(x => (x.Item, x.From, Kind: Empties.Classify(x.Item)))
                .Where(x => x.Kind != EmptyKind.Keep)
                // 2.26.2: what goes to the deconstructor is one pile whatever it is and wherever it lies; empties to refill go first.
                .GroupBy(x => (x.Kind, Cell: x.Kind == EmptyKind.Refill && Storage.IsRefillable(x.Item, out bool cell) && cell, From: x.Kind == EmptyKind.Scrap ? Empties.Source.Cabinet : x.From,
                    Lies: HomeScope.PlaceOf(x.Item.Submarine), Side: HomeScope.Origin(x.Item, quiet: true)))
                .OrderBy(g => g.Key.Kind == EmptyKind.Refill ? 0 : 1);
            foreach (var g in groups)
            {
                if (hauls.Count >= MaxHauls) { return; }
                var side = g.Key.Side == HomePlace.Away ? g.Key.Lies : g.Key.Side;
                if (g.Key.Lies == HomePlace.Away || Resting(Pile.Empties, side, now) || g.Count() < Fixes.BulkMin.Value) { continue; }
                var pieces = g.Select(x => x.Item).Where(i => !Claims(i)).ToList();
                if (pieces.Count < Fixes.BulkMin.Value) { continue; }
                var bot = Empties.AnyHand(pieces[0]);
                if (bot != null && AccessTo(pieces, bot) >= Fixes.BulkMin.Value) { pieces.RemoveAll(i => !i.HasAccess(bot)); }
                else
                {
                    bot = HandFor(pieces, out pieces);
                    if (bot == null || !Config.IsManagedBot(bot)) { continue; }
                }
                var found = g.Key.Kind == EmptyKind.Scrap ? ToMachine(pieces, g.Key.Lies, bot) : ByPlan(Empties.PlanFor(pieces[0], bot, g.Key.From, g.Key.Kind), pieces, bot, g.Key.Kind);
                if (found == null || (found.Machine != null && Feeds(found.Machine))) { continue; }
                found.Side = side;
                found.Who = bot;
                Start(found, now);
            }
        }

        /// <summary>
        /// 2.26.2 (play 12-24: every crate of the station was full, most of them with the very empties to be moved, so no haul could
        /// start): a standing crate with at least &lt;StockFixes bulkmin&gt; pieces that have the same way out is itself the haul,
        /// loaded already. What else is in it stays in it and comes back with it. The fullest first; no second one for a machine that
        /// is being fed.
        /// </summary>
        private static void AdoptCrates(List<(Item Item, Empties.Source From)> survey, HashSet<Item> taken, double now)
        {
            var crates = survey.Where(x => x.From == Empties.Source.Cabinet && x.Item.Container is Item c && c.HasTag(CrateTag) && !taken.Contains(x.Item))
                .GroupBy(x => x.Item.Container).Where(g => g.Count() >= Fixes.BulkMin.Value).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.ID).ToList();
            foreach (var g in crates)
            {
                if (hauls.Count >= MaxHauls) { return; }
                var crate = g.Key;
                if (taken.Contains(crate) || !Usable(crate, full: true) || HoldsTheirs(crate) || Resting(Pile.Empties, HomeScope.PlaceOf(crate.Submarine), now)) { continue; }
                foreach (var kind in g.Select(x => x.Item).Where(i => MayTake(i, Pile.Empties)).GroupBy(i => Empties.Classify(i)).Where(k => k.Key != EmptyKind.Keep)
                    .OrderBy(k => k.Key == EmptyKind.Refill ? 0 : 1))
                {
                    var pieces = kind.ToList();
                    // Only what he may take of them: a piece a player told the bots to leave alone stays in the crate.
                    if (pieces.Count < Fixes.BulkMin.Value || HandFor(pieces, out pieces) is not Character bot || !Config.IsManagedBot(bot) || !crate.HasAccess(bot)) { continue; }
                    var found = kind.Key == EmptyKind.Scrap ? ToMachine(pieces, HomeScope.PlaceOf(crate.Submarine), bot)
                        : ByPlan(Empties.PlanFor(pieces[0], bot, Empties.Source.Cabinet, kind.Key), pieces, bot, kind.Key);
                    if (found == null || found.Pieces.Count < Fixes.BulkMin.Value || (found.Machine != null && Feeds(found.Machine))) { continue; }
                    found.Side = HomeScope.PlaceOf(crate.Submarine);
                    found.Who = bot;
                    float walk = Walk(crate, found.To.Item);
                    Add(found, found.Pieces, crate, BulkRules.OneByOne(1, walk), walk, 0f, found.Pieces.Count, now, adopted: true);
                    break;
                }
            }
        }

        /// <summary>Something in the crate is a player's (put there, moved this round), valuable or a mission's: the crate stays where it stands.</summary>
        private static bool HoldsTheirs(Item crate)
        {
            foreach (var item in crate.OwnInventory.AllItems)
            {
                if (item.HasTag(PlacedTag) || Ownership.PlayerTouched(item) || Precious.IsPrecious(item) || Precious.HasHome(item) || HomeScope.NotOurs(item)) { return true; }
            }
            return HomeScope.NotOurs(crate);
        }

        /// <summary>2.26.2: what goes to the deconstructor, with its machine (one at work too: the next crate stands ready beside it when it is done; null: none).</summary>
        private static Found ToMachine(List<Item> pieces, HomePlace side, Character bot)
        {
            var may = pieces.Where(Empties.MayScrap).ToList();
            var machine = may.Count == 0 ? null : MachineFor(may, side, bot);
            return machine == null ? null : new Found { Machine = machine, To = machine.InputContainer, Pieces = may.Where(i => Empties.MachineYields(i, machine.Item)).ToList() };
        }

        /// <summary>A haul under way already feeds this machine.</summary>
        private static bool Feeds(Deconstructor machine)
        {
            foreach (var h in hauls) { if (!h.Over && h.Machine == machine) { return true; } }
            return false;
        }

        /// <summary>
        /// The pile a plan for its first piece stands for (null: no crate for this exit): the deconstructor, the shelf or the bin with
        /// the pieces it takes; a recycle batch's kind goes to the bin when that stands beside the fabricator, so the batches are
        /// fetched a few steps away (a fabricator's own input would block other recipes).
        /// </summary>
        private static Found ByPlan(Empties.Plan plan, List<Item> pieces, Character bot, EmptyKind kind)
        {
            switch (plan.Exit)
            {
                case Empties.Exit.Scrap:
                    return new Found { Machine = plan.Machine, To = plan.To, Pieces = pieces.Where(i => Empties.MachineYields(i, plan.Machine.Item)).ToList() };
                case Empties.Exit.Refill:
                case Empties.Exit.Cross:
                    bool cross = plan.Exit == Empties.Exit.Cross;
                    return new Found { To = plan.To, Cross = cross, Pieces = FittingShelves(plan.To, pieces, bot, cross) };
                case Empties.Exit.Bin:
                    return new Found { To = plan.To, Pieces = Fitting(plan.To, pieces.Where(i => i.Container != plan.To.Item && HomeScope.MayStore(i, plan.To.Item))) };
                case Empties.Exit.Recycle:
                    var bin = Empties.BinFor(pieces[0], bot);
                    if (bin == null || Vector2.Distance(bin.WorldPosition, plan.Batch.Fab.Item.WorldPosition) > Near * 1.6f) { return null; }
                    var box = bin.GetComponent<ItemContainer>();
                    return new Found { To = box, Pieces = Fitting(box, pieces.Where(i => i.Container != bin && HomeScope.MayStore(i, bin))) };
                default:
                    return null;
            }
        }

        /// <summary>
        /// 2.26.2: the pieces for every working shelf of the kind beside the first one (vanilla's hold three each, so one alone was
        /// never worth a crate); the crate goes on from one to the next (<see cref="PutOne"/>).
        /// </summary>
        private static List<Item> FittingShelves(ItemContainer first, List<Item> pieces, Character bot, bool cross)
        {
            var left = pieces.Where(i => HomeScope.MayRefillAt(i, first.Item, ownSideRefills: !cross)).ToList();
            var all = new List<Item>();
            if (left.Count == 0) { return all; }
            Storage.IsRefillable(left[0], out bool battery);
            foreach (var shelf in Storage.Refillers(battery).Where(s => s.Submarine == first.Item.Submarine).OrderBy(s => s == first.Item ? 0 : 1).ToList())
            {
                if (left.Count == 0 || all.Count >= MostPieces) { break; }
                if (shelf.GetComponent<ItemContainer>() is not ItemContainer box || box.Inventory == null || !shelf.HasAccess(bot)) { continue; }
                var some = Fitting(box, left);
                all.AddRange(some);
                left.RemoveAll(some.Contains);
            }
            return all;
        }

        /// <summary>The pieces the container's rules take, no more than there is room for now.</summary>
        private static List<Item> Fitting(ItemContainer to, IEnumerable<Item> pieces)
        {
            var list = new List<Item>();
            int free = FreeSlots(to.Inventory), open = free;
            foreach (var kind in pieces.Where(i => to.CanBeContained(i) && to.ShouldBeContained(i, out _)).GroupBy(i => (i.Prefab, Empty: i.Condition <= 0f)))
            {
                // Only empty ones stack with empty ones (Inventory.ItemSlot.CanBePut, Ref R241); a partly used one takes a slot of its own.
                int stack = kind.Key.Empty ? Math.Max(1, Math.Min(kind.Key.Prefab.GetMaxStackSize(to.Inventory), to.GetMaxStackSize(0))) : 1;
                int started = kind.Key.Empty ? Math.Max(0, to.Inventory.HowManyCanBePut(kind.Key.Prefab, 0f) - open * stack) : 0;
                int n = Math.Min(kind.Count(), started + free * stack);
                list.AddRange(kind.Take(n));
                free -= (Math.Max(0, n - started) + stack - 1) / stack;
            }
            return list;
        }

        /// <summary>Slots with nothing in them.</summary>
        private static int FreeSlots(Inventory inventory)
        {
            int n = 0;
            for (int i = 0; i < inventory.Capacity; i++) { if (inventory.GetItemAt(i) == null) { n++; } }
            return n;
        }

        /// <summary>A failed haul of this kind here rests a while.</summary>
        private static bool Resting(Pile from, HomePlace side, double now) => rest.TryGetValue((from, side), out double until) && now < until;

        /// <summary>
        /// A piece anyone may carry off: loose or stored at home, nobody holds it, nothing in it, not fixed or a pen's, no source of
        /// harm, and the players-first rule lets go (the bin's own job may empty the bin).
        /// </summary>
        private static bool MayTake(Item item, Pile from)
        {
            if (item == null || item.Removed || Claims(item) || !HomeScope.IsHome(item.Submarine) || item.GetRootInventoryOwner() is Character) { return false; }
            if (item.NonInteractable || item.HiddenInGame || item.OwnInventory?.IsEmpty() == false || item.GetComponent<Holdable>()?.Attached == true) { return false; }
            if (item.GetComponent<Pickable>() == null || HomeScope.IsPen(item.CurrentHull) || HomeScope.IsHarborMachine(item) || Hazards.CarriesSource(item)) { return false; }
            var room = item.CurrentHull ?? item.RootContainer?.CurrentHull;
            if (room == null || room.FireSources.Count > 0 || room.WaterPercentage > 50f || (item.ParentInventory == null && Unstuck.IsTrap(item.WorldPosition))) { return false; }
            return TakeGate.Judge(item, null, forDeconBin: from == Pile.DeconBin) == PlayerFirstVerdict.Free;
        }

        /// <summary>
        /// The pile becomes a haul (a second one for its second half) when the crate and the walk are worth it: enough pieces away
        /// from the exit, a crate that takes them, and fewer seconds than one trip per piece (<see cref="BulkRules"/>). For the
        /// players' bin and marks the distance doesn't count: one by one a bot stands by the machine for every single piece.
        /// </summary>
        private static void Start(Found f, double now)
        {
            var exit = f.To.Item;
            f.Pieces = f.Pieces.Take(MostPieces).ToList();
            int away = f.Pieces.Count(i => i.CurrentHull != exit.CurrentHull || Vector2.Distance(i.WorldPosition, exit.WorldPosition) > Near);
            if (f.Pieces.Count < Fixes.BulkMin.Value || (f.From == Pile.Empties && away < Fixes.BulkMin.Value)) { return; }
            var crate = PickCrate(f.Pieces, exit, f.Who, out int capacity);
            if (crate == null)
            {
                rest[(f.From, f.Side)] = now + NoCrateFor;
                Log.Detail(LogArea.Logistics, $"[CWP {Tag}] {f.Pieces[0].Name} 等 {f.Pieces.Count} 件可以整箱搬，但家裡沒有空的箱子：照樣一件一件搬");
                return;
            }
            float walk = f.Pieces.Average(i => Walk(i, exit)), fetch = Walk(crate, f.Pieces[0]);
            float machine = f.Machine == null ? 0f : f.Pieces.Sum(i => MachineSeconds(i, f.Machine));
            float single = BulkRules.OneByOne(f.Pieces.Count, walk) + (f.From == Pile.DeconBin ? machine : 0f), bulk = BulkRules.WithCrate(f.Pieces.Count, capacity, walk, fetch);
            if (!BulkRules.Worth(f.Pieces.Count, (int)Fixes.BulkMin.Value, single, bulk)) { return; }
            var first = f.Pieces;
            float each = single / f.Pieces.Count;
            List<Item> second = null;
            // 2.26.2: a pile that leaves the station goes a crate at a time, so the residents can fill it and the crew only takes it over.
            if (f.Side == HomePlace.Station && exit.Submarine != HomeScope.Station && Fixes.StationHands.On && f.Pieces.Count > capacity) { first = f.Pieces = f.Pieces.Take(capacity).ToList(); }
            else if (hauls.Count + 1 < MaxHauls && BulkRules.SecondHand(f.Pieces.Count, capacity, walk, fetch, machine))
            {
                int half = (f.Pieces.Count + 1) / 2;
                var route = f.Pieces.OrderBy(i => i.WorldPosition.X).ToList();
                first = route.Take(half).ToList();
                second = route.Skip(half).ToList();
            }
            Add(f, first, crate, each, walk, fetch, capacity, now);
            if (second != null && PickCrate(second, exit, f.Who, out capacity) is Item another) { Add(f, second, another, each, walk, fetch, capacity, now); }
        }

        /// <summary>One haul on the list: its pieces and its crate claimed, its board job made, one journal line with the estimates (<paramref name="adopted"/>: they are in the crate already).</summary>
        private static void Add(Found f, List<Item> items, Item crate, float each, float walk, float fetch, int capacity, double now, bool adopted = false)
        {
            var exit = f.To.Item;
            var places = items.Select(i => HomeScope.PlaceOf(i.Submarine)).Append(HomeScope.PlaceOf(exit.Submarine)).Append(HomeScope.PlaceOf(crate.Submarine)).Distinct().ToList();
            var h = new Haul
            {
                From = f.From, Machine = f.Machine, To = f.To, Cross = f.Cross, Side = f.Side, Crate = crate, Box = crate.GetComponent<ItemContainer>(),
                Source = !adopted && items[0].Container is Item one && items.All(i => i.Container == one) ? one : null,
                CrateHome = crate.Container, CrateRoom = crate.CurrentHull ?? crate.Container?.CurrentHull, CrateAt = crate.WorldPosition,
                Station = places.Contains(HomePlace.Station), StationOnly = places.Count == 1 && places[0] == HomePlace.Station,
                Pieces = items.Count, IdleSince = now, OneByOne = each * items.Count, Expected = BulkRules.WithCrate(items.Count, capacity, walk, fetch),
                What = $"{items[0].Name}{(items.Any(i => i.Prefab != items[0].Prefab) ? "等" : "")} ×{items.Count}",
            };
            if (adopted)
            {
                h.Load.UnionWith(items);
                h.Delivering = true;
                if (h.Cross) { foreach (var item in items) { HomeScope.TagOrigin(item, HomeScope.Origin(item, quiet: true)); } }
            }
            else { h.Left.AddRange(items); }
            claims.UnionWith(items);
            claims.Add(crate);
            h.Job = JobOf(h);
            hauls.Add(h);
            string why = f.From switch { Pile.DeconBin => "拆解箱", Pile.Marked => "玩家標記要拆的", _ => f.Cross ? "另一處充" : f.Machine != null ? "用完的" : "空罐" };
            Journal.Note(Tag, $"大批搬運：{h.What}（{why}）→ {Where(h)}，{(adopted ? $"整箱端走 {crate.Name} @ {Storage.HullName(h.CrateRoom)}" : $"用 {crate.Name} @ {Storage.HullName(h.CrateRoom)}（一趟 {capacity} 件）")}；" +
                $"估計 {h.Expected:0} 秒，一件一件搬 {h.OneByOne:0} 秒", always: true);
        }

        /// <summary>Walking seconds between two things (the chart's rooms; half a minute when it knows no way).</summary>
        private static float Walk(Item from, Item to)
        {
            Hull a = from.CurrentHull ?? from.RootContainer?.CurrentHull, b = to.CurrentHull ?? to.RootContainer?.CurrentHull;
            float seconds = a == b ? Vector2.Distance(from.WorldPosition, to.WorldPosition) / 150f : HullChart.Seconds(a, b);
            return float.IsNaN(seconds) || float.IsInfinity(seconds) ? 30f : seconds;
        }
    }
}
