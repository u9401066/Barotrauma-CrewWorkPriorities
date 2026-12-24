using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The station's carries on the work board (SPEC §3.3): every load that crosses the dock (Harbor.Balance.cs) and loose station item is one
    /// Restock job (key: the lead item's entity id, the HomeTask as sub-key), offered through <see cref="HomeJobs.Publish"/>
    /// only, station-side (<see cref="HomePlace.Station"/>: the station gate counts it, the watch never takes it, the
    /// departure withdraws it). The board picks the bot; the grant picks the container for that bot and starts one
    /// <see cref="AIObjectiveHarborCarry"/>; the end counts what went in for the docked summary and puts back what didn't.
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>A failed or released carry's items wait this long before they are offered again (no loop on the same tank).</summary>
        private const double CarrySkip = 300.0;
        /// <summary>A load is at most this many pocket slots (the grant trims it to the bot's free ones; a slot takes a small stack of most things).</summary>
        private const int LoadSlots = 6;

        /// <summary>One carry the station offers: what, where to, and how it went.</summary>
        private sealed class Carry
        {
            /// <summary>Spares, Surplus, Aboard or Tidy.</summary>
            public HomeTask Task;
            /// <summary>The board key (Restock, the lead item's id, the task).</summary>
            public WorkKey Key;
            /// <summary>The load (trimmed to the bot's free slots at the grant).</summary>
            public List<Item> Items;
            /// <summary>The container chosen for the bot at the grant (null before, and for a crate that goes on the floor).</summary>
            public Item Into;
            /// <summary>Picks the container for a bot and the lead item (null: none takes it).</summary>
            public Func<Character, Item, Item> Destination;
            /// <summary>The side they go to: in hand they are that side's (null: they stay the station's, tidying).</summary>
            public HomePlace? To;
            /// <summary>The board's and the console's words.</summary>
            public string Label;
            /// <summary>The reason still holds before the grant (the switch, the shortage).</summary>
            public Func<bool> Still;
            /// <summary>A bot's seconds to it (null: the walk to where it lies; +infinity: it can't).</summary>
            public Func<Character, float> Cost;
            /// <summary>The balance's row it is of ("": tidying), and that row's tier.</summary>
            public string Row = "";
            public BalanceTier Tier;
            /// <summary>One crate in both hands, on the floor where no shelf takes it.</summary>
            public bool Floor;
            /// <summary>Who carries it (null: not granted).</summary>
            public Character Bot;
            /// <summary>The carry under way.</summary>
            public AIObjectiveHarborCarry Objective;
            /// <summary>2.22.6.1 (H4): the last Start returned null because another character still had the load in its pockets.</summary>
            public bool StartHeld;
            /// <summary>2.26.2: the last Start returned null for the bot's own sake (no free pocket, no cabinet it may use): the load is somebody else's to take.</summary>
            public bool NotHis;
            /// <summary>2.22.6.1 (H4): the holder was relieved before the next one started; the load is not set aside if that one can't start.</summary>
            public bool HandedOff;
        }

        /// <summary>The carries offered or under way, by key.</summary>
        private static Dictionary<WorkKey, Carry> carries => Mine.carries;
        /// <summary>Items set aside after a carry failed, until when.</summary>
        private static Dictionary<Item, double> carrySkip => Mine.carrySkip;

        /// <summary>Some carry already has this item (no two loads take the same thing).</summary>
        private static bool Claimed(Item item) => carries.Values.Any(c => c.Items.Contains(item));

        /// <summary>
        /// 2.26.2: somebody is on his way with it or for it (a load only offered is still anybody's): no gathering, craft, haul, fetch or
        /// put-away takes it from under his hands (<see cref="TakeGate.Hauled"/>).
        /// </summary>
        internal static bool Carries(Item item)
        {
            foreach (var c in carries.Values) { if (c.Bot != null && c.Items.Contains(item)) { return true; } }
            return false;
        }

        /// <summary>The same as a list (Fabrication.ClaimedItems).</summary>
        internal static void AddCarried(HashSet<Item> into)
        {
            foreach (var c in carries.Values) { if (c.Bot != null) { into.UnionWith(c.Items); } }
        }

        /// <summary>The item is set aside after a failed carry.</summary>
        private static bool SetAside(Item item, double now) => carrySkip.TryGetValue(item, out double until) && now < until;

        /// <summary>
        /// May a bot take this item for the station's work: there, loose or in a cabinet (never on someone), not a player's
        /// (TakeGate), promised to nobody else (a gun or a piece of gear he is on his way to), not set aside. <paramref name="bot"/> null: no bot asked yet (the offer; 2.22.6.1 H4, &lt;HomeFixes
        /// handover&gt;: TakeGate's verdict is asked there too, without its journal line, so what a player just put down is
        /// never offered and then refused at the grant).
        /// </summary>
        private static bool Takeable(Item item, Character bot, double now)
        {
            if (item == null || item.Removed || item.Illegitimate || SetAside(item, now)) { return false; }
            if (item.GetRootInventoryOwner() is Character holder && holder != bot) { return false; }
            // Asked at the grant too: a load only offered is still anybody's, and somebody may have set out for a piece of it meanwhile.
            if (Armory.Promised(item, bot) || Sidearm.Reserved(item, bot) || (Outfit.ReservedBy(item) is Character by && by != bot)) { return false; }
            if (bot == null) { return !Fixes.HarborHandover.On || TakeGate.Judge(item) == PlayerFirstVerdict.Free; }
            // Its own load is no other's (one bot takes it over from another while that one still has the job).
            if (Carries(item) && !BulkHaul.Claims(item) && TakeGate.Judge(item) == PlayerFirstVerdict.Hauled) { return true; }
            return TakeGate.May(item, bot, Audit.Mechanism.Harbor);
        }

        /// <summary>
        /// Offers one carry (one Restock job). False: it is offered already, or the loop takes no job now (away, busy,
        /// leaving, &lt;HomeFixes loop&gt; off): then nothing more is done for it this scan.
        /// </summary>
        private static bool Offer(Carry carry, float value)
        {
            if (carry.Items.Count == 0 || value <= 0f || carries.ContainsKey(carry.Key) || HomeJobs.Of(carry.Key) != null) { return false; }
            var lead = carry.Items[0];
            // 2.22.6.1 (H4): a station carry is far work, so a tethered bot (the sub watch, the reactor warden) is never given
            // one, also not in the solve that grants its watch (the matrix's Tether block sees the new watch lease's row).
            var needs = (Fixes.HarborHandover.On ? WorkNeeds.Far : WorkNeeds.None) | (carry.Floor ? WorkNeeds.BothHands : WorkNeeds.None);
            var offer = new WorkOffer(carry.Key, carry.Label, Audit.Mechanism.Harbor, value, siteHull: lead.CurrentHull?.ID ?? 0, cls: HomeTasks.ClassOf(carry.Task), needs: needs);
            var job = new HomeJob
            {
                Offer = offer,
                Owner = Audit.Mechanism.Harbor,
                Place = HomePlace.Station,
                Cost = carry.Cost,
                Start = bot => Start(carry, bot),
                Wanted = () => Wanted(carry),
                Ended = (lease, end, why) => Ended(carry, lease, end, why),
            };
            if (!HomeJobs.Publish(job)) { return false; }
            carries[carry.Key] = carry;
            return true;
        }

        /// <summary>
        /// The job is still wanted: the station joined and no recall; granted, while its carry runs; not yet, while its
        /// reason holds and some item of it may still be taken.
        /// </summary>
        private static bool Wanted(Carry carry)
        {
            if (!carries.ContainsKey(carry.Key) || HomeScope.Recall || !HomeScope.Joined) { return false; }
            var o = carry.Objective;
            if (carry.Bot != null) { return o != null && !o.IsCompleted && !o.Abandon; }
            double now = GameClock.Now;
            return carry.Still() && carry.Items.Any(i => Takeable(i, null, now));
        }

        /// <summary>
        /// The grant: the load trimmed to the bot's free pockets, the container for this bot, the carry added at
        /// &lt;HomeFixes jobpriority&gt; (Managed ranks it; the board binds it). Null: it couldn't start (the lease is released).
        /// </summary>
        private static AIObjective Start(Carry carry, Character bot)
        {
            if (bot?.AIController is not HumanAIController ai || bot.Inventory is not CharacterInventory inv) { return null; }
            double now = GameClock.Now;
            carry.NotHis = carry.Row.Length > 0 && !FreeFor(bot, carry.Items[0]);
            if (carry.NotHis) { return null; }
            int free = Haul.HandsOnly(carry.Items[0]) ? 1 : Math.Min(Pockets.FreeAnySlots(inv), LoadSlots) * Math.Max(1, carry.Items[0].Prefab.GetMaxStackSize(inv));
            var items = carry.Items.Where(i => Takeable(i, bot, now)).Take(free).ToList();
            carry.StartHeld = false;
            if (items.Count == 0)
            {
                carry.StartHeld = carry.Items.Any(i => !i.Removed && i.GetRootInventoryOwner() is Character holder && holder != bot);
                return null;
            }
            var to = carry.Destination(bot, items[0]);
            var box = to?.GetComponent<ItemContainer>();
            var floor = box == null && carry.Floor ? CrateSpot(bot) : null;
            if (box == null && floor == null)
            {
                carry.NotHis = carry.Row.Length > 0 && !carry.Floor;
                if (carry.NotHis) { puts[(bot, items[0].Prefab, carry.To ?? HomePlace.Sub)] = false; }
                return null;
            }
            // No more than fits: what doesn't go in would lie on the floor (vanilla drops it).
            if (box != null) { items = items.Take(Math.Max(1, box.Inventory.HowManyCanBePut(items[0].Prefab))).ToList(); }
            carry.Items = items;
            carry.Into = to;
            carry.Bot = bot;
            carry.HandedOff = false;
            var manager = ai.ObjectiveManager;
            var objective = new AIObjectiveHarborCarry(bot, manager, items, box, carry.To, floor);
            carry.Objective = objective;
            // 2.22.7 S7-11: shown as 母港搬運(…), not 整理彈藥(…); still Stock (damage control defers it).
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Stock, carry.Label, Fixes.HomeJobPriority.Value, Cond.None) { Word = TripInfo.HarborWord });
            Log($"{bot.Name}：{HomeTasks.Label(carry.Task)} {Names(items)} → {(to != null ? to.Name : "地上")} @ {Storage.HullName(to != null ? to.CurrentHull : floor as Hull ?? (floor as WayPoint)?.CurrentHull)}", Color.LightBlue);
            return objective;
        }

        /// <summary>
        /// The lease ended: what went in is counted for the docked summary, what is still on the bot is put away on the side
        /// it is on (a sub item back into the sub's storage, a station item into the station's), and a load that didn't
        /// finish is set aside for a while. 2.22.6.1 (H4, &lt;HomeFixes handover&gt;): the end of a lease that is not the carry's
        /// running one (a relieved holder after the next one started, or a next one that couldn't start while the carry runs)
        /// only puts away what that bot has (<see cref="EndedAside"/>); a holder relieved before the next one started hands
        /// the carry on (<see cref="HandedOn"/>); neither sets anything aside, nor does a next one that couldn't start
        /// because the old holder still had the load.
        /// </summary>
        private static void Ended(Carry carry, BoardLease lease, LeaseEnd end, string why)
        {
            if (Fixes.HarborHandover.On && lease?.Bot != null)
            {
                if (carry.Bot != null && lease.Bot != carry.Bot)
                {
                    EndedAside(carry, lease, end, why);
                    return;
                }
                if (carry.Bot == lease.Bot && end == LeaseEnd.Relieved)
                {
                    HandedOn(carry, lease, end, why);
                    return;
                }
            }
            carries.Remove(carry.Key);
            var bot = carry.Bot;
            var objective = carry.Objective;
            int stored = objective?.Stored.Count ?? 0;
            if (stored > 0) { CountDone(carry, objective.Stored); }
            double now = GameClock.Now;
            if (bot?.AIController is HumanAIController ai)
            {
                if (objective != null && ai.ObjectiveManager.Objectives.Contains(objective)) { ai.ObjectiveManager.Objectives.Remove(objective); }
                foreach (var item in carry.Items.Where(i => !i.Removed && i.GetRootInventoryOwner() == bot))
                {
                    if (carry.To != null) { Belongs(item, bot); }
                    // 2.23.0: under attack it stays in the pocket (the tidying puts it away after); no walk to a cabinet now.
                    if (!StationAlarm.On) { ai.StoreItem(item); }
                }
            }
            if (stored >= carry.Items.Count && carry.Items.Count > 0) { return; }
            // Taken off it for something more urgent, an order or a player: no failure, offered again at the next scan.
            if (end is LeaseEnd.Preempted or LeaseEnd.Ordered or LeaseEnd.Player or LeaseEnd.Unfit) { return; }
            // 2.22.6.1 (H4): a carry handed on that the next bot never started, or one that couldn't start because the old
            // holder still had the load in its pockets, is no failure of the load: offered again once it is put away.
            // 2.26.2: nor is one that this bot has no pocket or no cabinet for.
            if (bot == null && carry.NotHis) { return; }
            if (Fixes.HarborHandover.On && bot == null && (carry.HandedOff || (end == LeaseEnd.Released && carry.StartHeld))) { return; }
            foreach (var item in carry.Items.Where(i => !i.Removed && (carry.Into == null || i.Container != carry.Into))) { carrySkip[item] = now + CarrySkip; }
            if (bot != null) { Log($"{bot.Name}：{HomeTasks.Label(carry.Task)} 放進 {stored}/{carry.Items.Count}（{end}{(string.IsNullOrEmpty(why) ? "" : $"：{why}")}），沒放進的 {CarrySkip / 60:0} 分鐘內不再搬", Color.LightGray); }
        }

        /// <summary>
        /// 2.22.6.1 (H4): the end of a lease that isn't the carry's running one (a relieved holder whose successor already
        /// started, or a successor that couldn't start while the carry runs): HomeJobs.Ended already took that lease's own
        /// objective off its bot; what went in is counted, what that bot has in its pockets is put away on its side. The
        /// carry, its running objective and the set-asides are not touched.
        /// </summary>
        private static void EndedAside(Carry carry, BoardLease lease, LeaseEnd end, string why)
        {
            var bot = lease.Bot;
            var own = lease.Objective as AIObjectiveHarborCarry;
            int stored = own?.Stored.Count ?? 0;
            if (stored > 0) { CountDone(carry, own.Stored); }
            int kept = PutAway(carry, bot, own?.Items ?? carry.Items);
            if (own == null && kept == 0) { return; }
            Log($"{bot.Name}：{HomeTasks.Label(carry.Task)} 放進 {stored}/{own?.Items.Count ?? 0}（{end}{(string.IsNullOrEmpty(why) ? "" : $"：{why}")}），{carry.Bot.Name} 接著搬" +
                (kept > 0 ? $"，身上的 {kept} 件先收好" : ""), Color.LightGray);
        }

        /// <summary>
        /// 2.22.6.1 (H4): the running holder was relieved before its successor started: what went in is counted, its pockets
        /// are put away, and the carry stays offered for the successor (no holder, no set-aside). If the successor can't
        /// start either, the load is not set aside (<see cref="Carry.HandedOff"/>).
        /// </summary>
        private static void HandedOn(Carry carry, BoardLease lease, LeaseEnd end, string why)
        {
            var bot = lease.Bot;
            var objective = carry.Objective;
            int stored = objective?.Stored.Count ?? 0;
            if (stored > 0) { CountDone(carry, objective.Stored); }
            int kept = PutAway(carry, bot, carry.Items);
            var left = carry.Items.Where(i => !i.Removed && (carry.Into == null || i.Container != carry.Into)).ToList();
            carry.Bot = null;
            carry.Objective = null;
            carry.Into = null;
            carry.HandedOff = true;
            carry.Items = left.Count > 0 ? left : carry.Items;
            Log($"{bot.Name}：{HomeTasks.Label(carry.Task)} 放進 {stored}/{(objective?.Items.Count ?? 0)}（{end}{(string.IsNullOrEmpty(why) ? "" : $"：{why}")}），" +
                $"沒放進的留給下一個人{(kept > 0 ? $"（身上的 {kept} 件先收好）" : "")}", Color.LightGray);
        }

        /// <summary>What of these items the bot still has is put away on the side it is on (that side's again); returns how many.</summary>
        private static int PutAway(Carry carry, Character bot, IEnumerable<Item> items) => PutAway(bot, items, crossing: carry.To != null);

        /// <summary>The same for anybody's load over the dock (the empties' products, Empties.Recycle.cs); <paramref name="crossing"/> false: tidying, whose it is stays.</summary>
        internal static int PutAway(Character bot, IEnumerable<Item> items, bool crossing = true)
        {
            if (bot?.AIController is not HumanAIController ai) { return 0; }
            int n = 0;
            foreach (var item in items.Where(i => !i.Removed && i.GetRootInventoryOwner() == bot).ToList())
            {
                if (crossing) { Belongs(item, bot); }
                if (!StationAlarm.On) { ai.StoreItem(item); }
                n++;
            }
            return n;
        }

        /// <summary>A thing that didn't arrive belongs to the side its carrier stands on (the restock's rule): there it is put away.</summary>
        private static void Belongs(Item item, Character bot)
        {
            var place = HomeScope.PlaceOf(bot.Submarine);
            if (place != HomePlace.Away) { HomeScope.Record(item, place); }
        }

        /// <summary>Where a crate no shelf takes is put down: the station's widest dry room that is no pen, clear of doors and ladders (null: none).</summary>
        private static ISpatialEntity CrateSpot(Character bot)
        {
            Hull best = null;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Submarine != HomeScope.Station || hull.IsWetRoom || hull.WaterPercentage > 5f || hull.FireSources.Count > 0 || HomeScope.IsPen(hull)) { continue; }
                if (best == null || hull.Rect.Width > best.Rect.Width) { best = hull; }
            }
            return best == null ? null : BulkHaul.SpotNear(best, bot.WorldPosition);
        }

        /// <summary>
        /// Once a second: forgets set-asides that are over and items that are gone. 2.22.6.1 (H4): a carry nobody holds whose
        /// job is gone (withdrawn or no longer wanted before a grant: HomeJobs then tells nobody) is dropped, so its items may
        /// be offered again (2.22.6 kept it, and its items claimed, until the round's end).
        /// </summary>
        private static void StepCarries(double now)
        {
            if (carrySkip.Count > 0) { foreach (var item in carrySkip.Where(p => p.Key.Removed || now >= p.Value).Select(p => p.Key).ToList()) { carrySkip.Remove(item); } }
            if (!Fixes.HarborHandover.On || carries.Count == 0) { return; }
            foreach (var key in carries.Where(p => p.Value.Bot == null && HomeJobs.Of(p.Key) == null && Leases.Holder(p.Key) == null).Select(p => p.Key).ToList()) { carries.Remove(key); }
        }

        /// <summary>
        /// The items as loads: one kind of item each, what lies together kept together, at most
        /// <see cref="LoadSlots"/> pocket slots (<paramref name="single"/>: a crate by itself; so is anything no pocket takes: a suit,
        /// an extinguisher, a box of turret ammunition).
        /// </summary>
        private static List<List<Item>> Loads(List<Item> items, bool single)
        {
            var loads = new List<List<Item>>();
            foreach (var group in items.GroupBy(i => i.Prefab))
            {
                int most = single || Haul.HandsOnly(group.First()) ? 1 : LoadSlots * Math.Max(1, PocketStack(group.Key));
                var list = group.OrderBy(i => i.Container?.ID ?? 0).ToList();
                for (int at = 0; at < list.Count; at += most) { loads.Add(list.Skip(at).Take(most).ToList()); }
            }
            return loads;
        }

        /// <summary>
        /// The bot can take a thing no pocket holds without dropping what it carries or wears there: vanilla puts down whatever is in the
        /// way and fits no pocket (another suit on it, a crate in its hands). What fits a pocket: with one of them free.
        /// </summary>
        private static bool FreeFor(Character bot, Item item)
        {
            if (bot?.Inventory is not CharacterInventory inv) { return false; }
            if (!Haul.HandsOnly(item)) { return Pockets.FreeAnySlots(inv) > 0; }
            foreach (var slots in item.AllowedSlots)
            {
                bool free = true;
                for (int i = 0; i < inv.Capacity && free; i++)
                {
                    free = !slots.HasFlag(inv.SlotTypes[i]) || inv.GetItemAt(i) is not Item there || there == item || !Haul.HandsOnly(there);
                }
                if (free) { return true; }
            }
            return false;
        }

        /// <summary>How many of a kind one pocket slot takes.</summary>
        private static int PocketStack(ItemPrefab prefab) =>
            Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && c.Inventory != null) is Character bot ? prefab.GetMaxStackSize(bot.Inventory) : 1;

        /// <summary>"氧氣瓶 ×3" for a load (the names that occur, with counts).</summary>
        private static string Names(IEnumerable<Item> items) =>
            string.Join("、", items.GroupBy(i => i.Name).Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key));

        /// <summary>One "[CWP 哨站]" line (once per change, never per second).</summary>
        private static void Log(string text, Color color) => CrewWorkPriorities.Log.Line($"[CWP 哨站] {text}", color);
    }
}
