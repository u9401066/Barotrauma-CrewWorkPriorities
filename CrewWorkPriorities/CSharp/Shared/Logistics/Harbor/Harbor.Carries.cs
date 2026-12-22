using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The station's carries on the work board (SPEC §3.3): every spare load, surplus stack and loose station item is one
    /// Restock job (key: the lead item's entity id, the HomeTask as sub-key), offered through <see cref="HomeJobs.Publish"/>
    /// only, station-side (<see cref="HomePlace.Station"/>: the station gate counts it, the watch never takes it, the
    /// departure withdraws it). The board picks the bot; the grant picks the container for that bot and starts one
    /// <see cref="AIObjectiveHarborCarry"/>; the end counts what went in for the docked summary and puts back what didn't.
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>A failed or released carry's items wait this long before they are offered again (no loop on the same tank).</summary>
        private const double CarrySkip = 300.0;
        /// <summary>A load is at most this many items (a bot's pockets; the grant trims it to the bot's free slots).</summary>
        private const int LoadMax = 6;

        /// <summary>One carry the station offers: what, where to, and how it went.</summary>
        private sealed class Carry
        {
            /// <summary>Spares, Surplus or Tidy.</summary>
            public HomeTask Task;
            /// <summary>The board key (Restock, the lead item's id, the task).</summary>
            public WorkKey Key;
            /// <summary>The load (trimmed to the bot's free slots at the grant).</summary>
            public List<Item> Items;
            /// <summary>The container chosen for the bot at the grant (null before).</summary>
            public Item To;
            /// <summary>Picks the container for a bot and the lead item (null: none takes it).</summary>
            public Func<Character, Item, Item> Destination;
            /// <summary>The items become the station's in hand (the sub's spares and surplus moving over).</summary>
            public bool Reown;
            /// <summary>The board's and the console's words.</summary>
            public string Label;
            /// <summary>The reason still holds before the grant (the switch, the shortage).</summary>
            public Func<bool> Still;
            /// <summary>A bot's seconds to it (null: the walk to where it lies; +infinity: it can't).</summary>
            public Func<Character, float> Cost;
            /// <summary>Spares: true for the oxygen line, false for fuel (unused by the other tasks).</summary>
            public bool Oxygen;
            /// <summary>Surplus: the stock target's key it comes from ("" for the others).</summary>
            public string Target = "";
            /// <summary>Who carries it (null: not granted).</summary>
            public Character Bot;
            /// <summary>The carry under way.</summary>
            public AIObjectiveHarborCarry Objective;
            /// <summary>2.22.6.1 (H4): the last Start returned null because another character still had the load in its pockets.</summary>
            public bool StartHeld;
            /// <summary>2.22.6.1 (H4): the holder was relieved before the next one started; the load is not set aside if that one can't start.</summary>
            public bool HandedOff;
        }

        /// <summary>The carries offered or under way, by key.</summary>
        private static readonly Dictionary<WorkKey, Carry> carries = new Dictionary<WorkKey, Carry>();
        /// <summary>Items set aside after a carry failed, until when.</summary>
        private static readonly Dictionary<Item, double> carrySkip = new Dictionary<Item, double>();

        /// <summary>Round start: no carries.</summary>
        private static void ResetCarries()
        {
            carries.Clear();
            carrySkip.Clear();
        }

        /// <summary>Some carry already has this item (no two loads take the same thing).</summary>
        private static bool Claimed(Item item) => carries.Values.Any(c => c.Items.Contains(item));

        /// <summary>The item is set aside after a failed carry.</summary>
        private static bool SetAside(Item item, double now) => carrySkip.TryGetValue(item, out double until) && now < until;

        /// <summary>How many items carries of this task (and, for spares, this line) hold now.</summary>
        private static int InFlight(HomeTask task, bool? oxygen = null) =>
            carries.Values.Where(c => c.Task == task && (oxygen == null || c.Oxygen == oxygen)).Sum(c => c.Items.Count);

        /// <summary>
        /// May a bot take this item for the station's work: there, loose or in a cabinet (never on someone), not a player's
        /// (TakeGate), not set aside. <paramref name="bot"/> null: no bot asked yet (the offer; 2.22.6.1 H4, &lt;HomeFixes
        /// handover&gt;: TakeGate's verdict is asked there too, without its journal line, so what a player just put down is
        /// never offered and then refused at the grant).
        /// </summary>
        private static bool Takeable(Item item, Character bot, double now)
        {
            if (item == null || item.Removed || item.Illegitimate || SetAside(item, now)) { return false; }
            if (item.GetRootInventoryOwner() is Character holder && holder != bot) { return false; }
            if (bot == null) { return !Fixes.HarborHandover.On || TakeGate.Judge(item) == PlayerFirstVerdict.Free; }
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
            var needs = Fixes.HarborHandover.On ? WorkNeeds.Far : WorkNeeds.None;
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
            double now = Timing.TotalTime;
            return carry.Still() && carry.Items.Any(i => Takeable(i, null, now));
        }

        /// <summary>
        /// The grant: the load trimmed to the bot's free pockets, the container for this bot, the carry added at
        /// &lt;HomeFixes jobpriority&gt; (Managed ranks it; the board binds it). Null: it couldn't start (the lease is released).
        /// </summary>
        private static AIObjective Start(Carry carry, Character bot)
        {
            if (bot?.AIController is not HumanAIController ai || bot.Inventory is not CharacterInventory inv) { return null; }
            double now = Timing.TotalTime;
            int free = Pockets.FreeAnySlots(inv);
            var items = carry.Items.Where(i => Takeable(i, bot, now)).Take(Math.Min(free, LoadMax)).ToList();
            carry.StartHeld = false;
            if (items.Count == 0)
            {
                carry.StartHeld = carry.Items.Any(i => !i.Removed && i.GetRootInventoryOwner() is Character holder && holder != bot);
                return null;
            }
            var to = carry.Destination(bot, items[0]);
            if (to?.GetComponent<ItemContainer>() is not ItemContainer box) { return null; }
            carry.Items = items;
            carry.To = to;
            carry.Bot = bot;
            carry.HandedOff = false;
            var manager = ai.ObjectiveManager;
            var objective = new AIObjectiveHarborCarry(bot, manager, items, box, carry.Reown ? HomePlace.Station : (HomePlace?)null);
            carry.Objective = objective;
            // 2.22.7 S7-11: shown as 母港搬運(…), not 整理彈藥(…); still Stock (damage control defers it).
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Stock, carry.Label, Fixes.HomeJobPriority.Value, Cond.None) { Word = TripInfo.HarborWord });
            Log($"{bot.Name}：{HomeTasks.Label(carry.Task)} {Names(items)} → {to.Name} @ {Storage.HullName(to.CurrentHull)}", Color.LightBlue);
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
            int stored = objective?.Stored ?? 0;
            if (stored > 0) { CountDone(carry, stored); }
            double now = Timing.TotalTime;
            if (bot?.AIController is HumanAIController ai)
            {
                if (objective != null && ai.ObjectiveManager.Objectives.Contains(objective)) { ai.ObjectiveManager.Objectives.Remove(objective); }
                foreach (var item in carry.Items.Where(i => !i.Removed && i.GetRootInventoryOwner() == bot))
                {
                    // Not over yet: it is the sub's again aboard (the restock's rule); in the station it stays the station's.
                    if (carry.Reown && HomeScope.PlaceOf(bot.Submarine) == HomePlace.Sub) { HomeScope.Record(item, HomePlace.Sub); }
                    // 2.23.0: under attack it stays in the pocket (the tidying puts it away after); no walk to a cabinet now.
                    if (!StationAlarm.On) { ai.StoreItem(item); }
                }
            }
            if (stored >= carry.Items.Count && carry.Items.Count > 0) { return; }
            // Taken off it for something more urgent, an order or a player: no failure, offered again at the next scan.
            if (end is LeaseEnd.Preempted or LeaseEnd.Ordered or LeaseEnd.Player or LeaseEnd.Unfit) { return; }
            // 2.22.6.1 (H4): a carry handed on that the next bot never started, or one that couldn't start because the old
            // holder still had the load in its pockets, is no failure of the load: offered again once it is put away.
            if (Fixes.HarborHandover.On && bot == null && (carry.HandedOff || (end == LeaseEnd.Released && carry.StartHeld))) { return; }
            foreach (var item in carry.Items.Where(i => !i.Removed && (carry.To == null || i.Container != carry.To))) { carrySkip[item] = now + CarrySkip; }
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
            int stored = own?.Stored ?? 0;
            if (stored > 0) { CountDone(carry, stored); }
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
            int stored = objective?.Stored ?? 0;
            if (stored > 0) { CountDone(carry, stored); }
            int kept = PutAway(carry, bot, carry.Items);
            var left = carry.Items.Where(i => !i.Removed && (carry.To == null || i.Container != carry.To)).ToList();
            carry.Bot = null;
            carry.Objective = null;
            carry.To = null;
            carry.HandedOff = true;
            carry.Items = left.Count > 0 ? left : carry.Items;
            Log($"{bot.Name}：{HomeTasks.Label(carry.Task)} 放進 {stored}/{(objective?.Items.Count ?? 0)}（{end}{(string.IsNullOrEmpty(why) ? "" : $"：{why}")}），" +
                $"沒放進的留給下一個人{(kept > 0 ? $"（身上的 {kept} 件先收好）" : "")}", Color.LightGray);
        }

        /// <summary>What of these items the bot still has is put away on the side it is on (the sub's again aboard when reowned); returns how many.</summary>
        private static int PutAway(Carry carry, Character bot, IEnumerable<Item> items)
        {
            if (bot?.AIController is not HumanAIController ai) { return 0; }
            int n = 0;
            foreach (var item in items.Where(i => !i.Removed && i.GetRootInventoryOwner() == bot).ToList())
            {
                if (carry.Reown && HomeScope.PlaceOf(bot.Submarine) == HomePlace.Sub) { HomeScope.Record(item, HomePlace.Sub); }
                ai.StoreItem(item);
                n++;
            }
            return n;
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

        /// <summary>Groups items into loads: the same prefab from the same container together, at most <see cref="LoadMax"/> each.</summary>
        private static List<List<Item>> Loads(IEnumerable<Item> items)
        {
            var loads = new List<List<Item>>();
            foreach (var group in items.GroupBy(i => (i.Prefab, Holder: i.Container)))
            {
                var list = group.ToList();
                for (int at = 0; at < list.Count; at += LoadMax) { loads.Add(list.Skip(at).Take(LoadMax).ToList()); }
            }
            return loads;
        }

        /// <summary>"氧氣瓶 ×3" for a load (the names that occur, with counts).</summary>
        private static string Names(IEnumerable<Item> items) =>
            string.Join("、", items.GroupBy(i => i.Name).Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key));

        /// <summary>One "[CWP 哨站]" line (once per change, never per second).</summary>
        private static void Log(string text, Color color) => CrewWorkPriorities.Log.Line($"[CWP 哨站] {text}", color);
    }
}
