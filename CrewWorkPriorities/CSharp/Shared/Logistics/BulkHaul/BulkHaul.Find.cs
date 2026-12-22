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
        private static readonly Dictionary<(Pile, HomePlace), double> rest = new Dictionary<(Pile, HomePlace), double>();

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
            var groups = survey.Where(x => x.From is Empties.Source.Floor or Empties.Source.Cabinet && !taken.Contains(x.Item) && MayTake(x.Item, Pile.Empties))
                .Select(x => (x.Item, x.From, Kind: Empties.Classify(x.Item)))
                .Where(x => x.Kind != EmptyKind.Keep)
                .GroupBy(x => (x.Kind, Cell: Storage.IsRefillable(x.Item, out bool cell) && cell, x.From, Lies: HomeScope.PlaceOf(x.Item.Submarine), Side: HomeScope.Origin(x.Item, quiet: true)));
            foreach (var g in groups)
            {
                if (hauls.Count >= MaxHauls) { return; }
                var side = g.Key.Side == HomePlace.Away ? g.Key.Lies : g.Key.Side;
                if (g.Key.Lies == HomePlace.Away || Resting(Pile.Empties, side, now) || g.Count() < Fixes.BulkMin.Value) { continue; }
                var pieces = g.Select(x => x.Item).ToList();
                var bot = Empties.AnyHand(pieces[0]);
                if (bot != null && AccessTo(pieces, bot) >= Fixes.BulkMin.Value) { pieces.RemoveAll(i => !i.HasAccess(bot)); }
                else
                {
                    bot = HandFor(pieces, out pieces);
                    if (bot == null || !Config.IsManagedBot(bot)) { continue; }
                }
                var found = ByPlan(Empties.PlanFor(pieces[0], bot, g.Key.From, g.Key.Kind), pieces, bot, g.Key.Kind);
                if (found == null) { continue; }
                found.Side = side;
                found.Who = bot;
                Start(found, now);
            }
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
                    return new Found { To = plan.To, Cross = cross, Pieces = Fitting(plan.To, pieces.Where(i => HomeScope.MayRefillAt(i, plan.To.Item, ownSideRefills: !cross))) };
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
            List<Item> second = null;
            if (hauls.Count + 1 < MaxHauls && BulkRules.SecondHand(f.Pieces.Count, capacity, walk, fetch, machine))
            {
                int half = (f.Pieces.Count + 1) / 2;
                var route = f.Pieces.OrderBy(i => i.WorldPosition.X).ToList();
                first = route.Take(half).ToList();
                second = route.Skip(half).ToList();
            }
            Add(f, first, crate, single / f.Pieces.Count, walk, fetch, capacity, now);
            if (second != null && PickCrate(second, exit, f.Who, out capacity) is Item another) { Add(f, second, another, single / f.Pieces.Count, walk, fetch, capacity, now); }
        }

        /// <summary>One haul on the list: its pieces and its crate claimed, its board job made, one journal line with the estimates.</summary>
        private static void Add(Found f, List<Item> items, Item crate, float each, float walk, float fetch, int capacity, double now)
        {
            var exit = f.To.Item;
            var places = items.Select(i => HomeScope.PlaceOf(i.Submarine)).Append(HomeScope.PlaceOf(exit.Submarine)).Append(HomeScope.PlaceOf(crate.Submarine)).Distinct().ToList();
            var h = new Haul
            {
                From = f.From, Machine = f.Machine, To = f.To, Cross = f.Cross, Side = f.Side, Crate = crate, Box = crate.GetComponent<ItemContainer>(),
                Source = items[0].Container is Item one && items.All(i => i.Container == one) ? one : null,
                CrateHome = crate.Container, CrateRoom = crate.CurrentHull ?? crate.Container?.CurrentHull, CrateAt = crate.WorldPosition,
                Station = places.Contains(HomePlace.Station), StationOnly = places.Count == 1 && places[0] == HomePlace.Station,
                Pieces = items.Count, IdleSince = now, OneByOne = each * items.Count, Expected = BulkRules.WithCrate(items.Count, capacity, walk, fetch),
                What = $"{items[0].Name}{(items.Any(i => i.Prefab != items[0].Prefab) ? "等" : "")} ×{items.Count}",
            };
            h.Left.AddRange(items);
            claims.UnionWith(items);
            claims.Add(crate);
            h.Job = JobOf(h);
            hauls.Add(h);
            string why = f.From switch { Pile.DeconBin => "拆解箱", Pile.Marked => "玩家標記要拆的", _ => f.Cross ? "另一處充" : f.Machine != null ? "用完的" : "空罐" };
            Journal.Note(Tag, $"大批搬運：{h.What}（{why}）→ {Where(h)}，用 {crate.Name} @ {Storage.HullName(h.CrateRoom)}（一趟 {capacity} 件）；" +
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
