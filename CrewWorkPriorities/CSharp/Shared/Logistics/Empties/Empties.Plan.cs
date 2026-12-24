using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections;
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
        internal enum Exit { None, Refill, Cross, Back, Recycle, Scrap, Bin, Home, Storage, Swap }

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
            /// <summary>2.22.7 (12-18, S7-3) <see cref="Exit.Swap"/>: the topped-up one taken off the full shelf.</summary>
            public Item Full;
            /// <summary>2.22.7 (12-18, S7-3) <see cref="Exit.Swap"/>: the topped-up one's cabinet.</summary>
            public ItemContainer Then;
            /// <summary>2.26.2: a pocketful for the station's cabinets, carried like any load over the dock (null: the one thing).</summary>
            public List<Item> Load;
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
                        // 2.22.7 (12-18, S7-3, <StockFixes shelfswap>): in hand or on the floor with every shelf full of full
                        // ones: swapped on the nearest one in one trip, the full one to its cabinet.
                        if (from is Source.Pocket or Source.Floor && Storage.ShelfSwapFor(item, battery, bot, place, out var shelf, out var full, out var then))
                        {
                            return new Plan { Exit = Exit.Swap, To = shelf.GetComponent<ItemContainer>(), Full = full, Then = then, Why = $"{HomeScope.PlaceName(place)}的架子都滿了，換一個充好的下來" };
                        }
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
            // 2.26.2: so do the station's used-up things for the deconstructor (hundreds, one by one).
            if (from == Source.Cabinet && kind == EmptyKind.Scrap && surplus.Contains(item)) { return With(Stay(why)); }
            // Waiting: the bin of its place (a spent thing doesn't fill the cabinets of its kind). Storage's gathering and
            // reshelving leave the bin's empties alone (Empties.InBin), so it stays there.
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
        private static Dictionary<(HomePlace, bool), double> refillerSeen => Mine.refillerSeen;
        /// <summary>A place counts as refilling for this long after its last working shelf was seen (a short power dip sends nothing across the dock).</summary>
        private const double RefillerMemory = 90.0;

        /// <summary>
        /// The place has a working shelf (or dock) of this kind now, or had one less than <see cref="RefillerMemory"/> s ago:
        /// the crossing is for a place that really has none, not for a moment's power dip.
        /// </summary>
        private static bool OwnRefills(HomePlace place, bool battery)
        {
            double now = GameClock.Now;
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
            // 2.21.1 (E-01): the 2.21.0 recall rule (<StationFixes recall> retired 2.22.9, always on).
            if (HomeScope.LeavingSoon)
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
        /// use; the station's property only when it is used up (2.26.2, <see cref="StationSpent"/>; before: never). Under scrap="safe" also one that
        /// makes something of this item at its condition (<see cref="MachineYields"/>) and that nobody has selected.
        /// </summary>
        private static Deconstructor ScrapMachine(Item item, Character bot, out string why)
        {
            why = null;
            if (!HomeScope.MaySalvage(HomeScope.SalvageOrigin(item)) && !StationSpent(item)) { why = StationScrapWhy; return null; }
            IEnumerable<Deconstructor> machines = Fabrication.Machines().Decons;
            // 2.21.0 g4 (S3): only a machine that makes something of it at its condition, nobody standing at it; a refusal at the machine waits.
            bool safe = Settings.Scrap == "safe";
            if (safe)
            {
                if (scrapHeld.TryGetValue(item, out var held) && GameClock.Now < held.Until) { why = held.Why; return null; }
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

        // ---------- 2.22.4 (K1, §3.6 task 6; <RuntimeFixes slicer>): the routine's survey as a spread job ----------
        // The 2.22.0.1 round measured 29.7 ms in one 「空罐回收」 call: the survey walks every item, every shelf and every
        // cabinet at once. With the frame driver running it is a spread job (a slice of items per step, only reading); the
        // routine's pass starts at the module's next beat once it is done (Empties.Update), from a survey at most
        // SurveyFresh seconds old, else from a survey made then.

        /// <summary>The spread job's name: its time counts where the module's did (「空罐回收」).</summary>
        private const string SurveyJob = "空罐回收";
        /// <summary>A finished survey is used for a pass this long (game seconds); a pass started later surveys again.</summary>
        private const double SurveyFresh = 10.0;
        /// <summary>Floor items looked at per step.</summary>
        private const int SurveySlice = 256;
        /// <summary>
        /// Shelves looked at per step (2.22.4 review runtime-2: the whole shelf walk was one step, several ms with Home &amp;
        /// Harbor's station, past the frame cap; a step now looks at this many shelves and their contents).
        /// </summary>
        private const int ShelfSlice = 16;

        /// <summary>The finished sliced survey (null: none) and when it finished.</summary>
        private static ref List<(Item Item, Source From)> surveyed => ref Mine.surveyed;
        /// <summary>Game seconds the sliced survey finished.</summary>
        private static ref double surveyedAt => ref Mine.surveyedAt;

        /// <summary>
        /// A pass may start now: without the frame driver always (it surveys at once); with it, once a sliced survey is done
        /// (one is started here when none runs).
        /// </summary>
        internal static bool SurveyReady(double now)
        {
            if (!Spread.Active || (surveyed != null && now >= surveyedAt && now - surveyedAt <= SurveyFresh)) { return true; }
            if (!Spread.Running(SurveyJob)) { Spread.Add(SurveyJob, () => SurveyPass(now), 0f, SurveyFresh); }
            return false;
        }

        /// <summary>The pass's list: the finished sliced survey when recent (taken once), else a survey now.</summary>
        private static List<(Item Item, Source From)> TakeSurvey(double now)
        {
            var list = surveyed;
            bool fresh = list != null && now >= surveyedAt && now - surveyedAt <= SurveyFresh;
            surveyed = null;
            if (!fresh) { return Survey(now); }
            // What went away or became one to skip since the survey is left out, as a survey now would.
            list.RemoveAll(x => x.Item == null || x.Item.Removed || Skipped(x.Item, now));
            return list;
        }

        /// <summary>The spread job: every step of the survey, then the list kept for the pass.</summary>
        private static IEnumerator SurveyPass(double now)
        {
            var list = new List<(Item, Source)>();
            foreach (var _ in SurveySteps(now, list)) { yield return null; }
            surveyed = list;
            surveyedAt = GameClock.Now;
        }

        /// <summary>
        /// The survey (Empties.Survey) in steps: every empty at home that might go somewhere, with where it is found: a tank or
        /// cell refilled (or stuck on a dead shelf) at the other place, what the crew's bots carry and don't need, what lies on
        /// a floor, what sits in a cabinet (the bin included). Waiting ones are left out. The lists walked are copies, so an
        /// item removed between steps shifts nothing.
        /// </summary>
        internal static IEnumerable<int> SurveySteps(double now, List<(Item Item, Source From)> list)
        {
            CountSurplus();
            yield return 0;
            var seen = new HashSet<Item>();
            void Add(Item item, Source from)
            {
                if (item != null && !item.Removed && seen.Add(item) && !Skipped(item, now)) { list.Add((item, from)); }
            }
            // Refilled at the other place, or stuck there on a shelf that stopped.
            foreach (var item in DueBack()) { Add(item, Source.Away); }
            yield return 0;
            foreach (var c in new List<Character>(Character.CharacterList))
            {
                if (c == null || !PocketsListed(c)) { continue; }
                foreach (var item in PocketEmpties(c)) { Add(item, Source.Pocket); }
            }
            yield return 0;
            var world = ItemScan.World.ToArray();
            for (int i = 0; i < world.Length; i++)
            {
                var item = world[i];
                if ((i + 1) % SurveySlice == 0) { yield return 0; }
                if (item == null || item.Removed || item.ParentInventory != null || item.CurrentHull == null || HomeScope.Foreign(item) || !HomeScope.IsHome(item.Submarine)) { continue; }
                // Only what one picks up and carries (not a device, nothing fixed to a wall).
                if (item.GetComponent<Pickable>() == null || item.GetComponent<Holdable>()?.Attached == true) { continue; }
                if (Classify(item) != EmptyKind.Keep) { Add(item, Source.Floor); }
            }
            yield return 0;
            // Spent ones on a shelf or dock that doesn't refill (Home & Harbor's small shelf with no oxygen generator linked),
            // whether or not storage's map lists it as a cabinet.
            var shelves = Item.ContainerItems.ToArray();
            for (int s = 0; s < shelves.Length; s++)
            {
                var shelf = shelves[s];
                if ((s + 1) % ShelfSlice == 0) { yield return 0; }
                if (shelf.Removed || shelf.OwnInventory == null || !HomeScope.IsHome(shelf.Submarine) || TakeGate.Keeps(shelf) || Storage.RefillerWorks(shelf)) { continue; }
                foreach (var item in shelf.OwnInventory.AllItems)
                {
                    if (Storage.IsRefillable(item, out bool battery) && Storage.IsRefillerKind(shelf, battery) && item.ConditionPercentage < Storage.RefillTripBelow && !HomeScope.Foreign(item)) { Add(item, Source.Cabinet); }
                }
            }
            yield return 0;
            foreach (var cabinet in Storage.MapCabinets().OrderByDescending(c => c.HasTag(BinTag)).ToList())
            {
                var inv = cabinet.OwnInventory;
                // Never a machine it feeds (an oxygen dispenser some mod tags as a container).
                if (cabinet.Removed || inv == null || !Storage.HoldsSpares(cabinet)) { continue; }
                foreach (var item in inv.AllItems)
                {
                    // A tank or cell still well filled isn't worth a trip of its own (storage's refill line).
                    if (HomeScope.Foreign(item) || (Storage.IsRefillable(item, out _) && item.ConditionPercentage >= Storage.RefillTripBelow)) { continue; }
                    if (Classify(item) != EmptyKind.Keep) { Add(item, Source.Cabinet); }
                }
                yield return 0;
            }
        }
    }
}
