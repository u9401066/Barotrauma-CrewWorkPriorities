using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 帶回原處 (the carry-back): what still ended up in the other home place (a sub suit vanilla dropped in the station, a
    /// station tank a bot carried aboard) goes back into a container of the place it came from, and a bot in the station
    /// puts away the station's things it still carries (a spent tank from a swap: the station may have no refill shelf).
    /// Ordinary station-side work (the order between places puts it after the sub's own tidying): only while the station is
    /// joined and part of home, in peace, one trip for the whole crew at a time, at &lt;Tidy priority&gt;; a walk into the
    /// station only by a bot the sub can spare (<see cref="HomeScope.MayStaff"/>, <see cref="CarryBackNeedsSpare"/>). A bot
    /// first takes back what it carries itself (2.20.7: what nobody keeps by the carry ledger, its bags included). 2.20.7: the
    /// container is the item's home by the storage plan (<see cref="Storage.HomeFor"/>), and a thing on a working refiller
    /// that isn't full yet (<see cref="Empties.Refilling"/>, a tank lent to the other side's shelf) is left there.
    /// </summary>
    internal static partial class Ownership
    {
        private const double ScanInterval = 5.0;
        private const double TripTimeout = 180.0;
        private const double SkipTime = 600.0;
        private const double StampInterval = 10.0;

        private sealed class Trip
        {
            public Character Bot;
            public Item Item;
            public HomePlace To;
            public AIObjective Objective;
            public double Started;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): settled like a timed-out trip.</summary>
            public bool Lapsed;
        }

        private static Trip trip;
        private static readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
        private static double nextScan, nextSettle, nextStamp;
        private static int returned, failedTrips;

        private static void ResetCarryBack()
        {
            trip = null;
            skip.Clear();
            nextScan = nextSettle = nextStamp = 0;
            returned = failedTrips = 0;
        }

        /// <summary>
        /// From the per-bot hook: what the crew's bots carry with no record is stamped as the sub's (the rule for an
        /// unrecorded carried thing, made explicit so a vanilla drop in the station keeps it), and the trip under way is
        /// settled: finished, failed or timed out (once a second).
        /// </summary>
        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority || HomeScope.Station == null) { return; }
            double now = Timing.TotalTime;
            if (now >= nextStamp)
            {
                nextStamp = now + StampInterval;
                StampCarried();
            }
            if (trip == null || now < nextSettle) { return; }
            nextSettle = now + 1.0;
            var t = trip;
            var manager = (t.Bot?.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && manager.Objectives.Contains(t.Objective) && !t.Objective.Abandon && t.Bot.IsBot && WorldState.IsAvailable(t.Bot);
            if (running && now - t.Started < TripTimeout && !t.Lapsed) { return; }
            if (running) { Managed.Drop(manager, t.Objective, ManagedEnd.TimedOut, t.Lapsed && now - t.Started < TripTimeout ? "帶回原處：一直在做別的，租約逾時" : $"帶回原處超過 {TripTimeout:0} 秒"); }
            trip = null;
            if (t.Item.Removed) { return; }
            if (t.Item.GetRootInventoryOwner() is not Character && HomeScope.PlaceOf(t.Item.Submarine) == t.To)
            {
                returned++;
                DebugConsole.NewMessage($"[CWP 收納] 帶回原處完成：{t.Item.Name} → {t.Item.Container?.Name ?? "地上"} @ {Storage.HullName(t.Item.CurrentHull)}（{HomeScope.PlaceName(t.To)}）", Color.LightGreen);
                return;
            }
            failedTrips++;
            skip[t.Item] = now + SkipTime;
            string where = t.Item.GetRootInventoryOwner() == t.Bot ? "還在身上" : t.Item.ParentInventory == null ? "在地上" : $"在 {t.Item.Container?.Name}";
            DebugConsole.NewMessage($"[CWP 收納] 帶回原處沒完成：{t.Bot?.Name} / {t.Item.Name}（{where}）→ {SkipTime / 60:0} 分鐘後再試", Color.Orange);
        }

        /// <summary>
        /// From the bot's restock pass, after reshelving: one thing of the other home place back where it came from, what this
        /// bot carries first, else the nearest one lying in the wrong place.
        /// </summary>
        internal static bool TryCarryBack(AIObjectiveManager manager, Character character, float above, double now)
        {
            float priority = Tidy.Settings.Priority;
            if (!Config.Enabled || !Config.IsAuthority || trip != null || priority <= above || now < nextScan) { return false; }
            var station = HomeScope.Station;
            if (station == null || !HomeScope.IsHome(station)) { return false; }
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded) { return false; }
            var current = manager.CurrentObjective;
            // 2.21: the common part through the roster. The carry-back crosses the dock: far work for a tethered bot.
            bool legacy = WorldState.IsAvailable(character) && !character.IsIncapacitated && !Escort.HasActiveOrders(manager) &&
                !(current != null && current is not AIObjectiveIdle && current.Priority >= priority);
            if (!RosterSweep.Free(character, FreeNeed.Legacy(priority, FreeClaims.None, FreeFlags.Far | FreeFlags.MainSub), "Ownership.TryCarryBack", legacy)) { return false; }
            if (character.CurrentHull == null || character.LockHands) { return false; }
            if (character.Inventory is not CharacterInventory || DivingGear.OrderKeepsGear(manager)) { return false; }
            nextScan = now + ScanInterval;
            // A trip into the station takes a hand off the sub: only by a bot the sub can spare.
            bool inStation = HomeScope.InStation(character);
            bool spare = MaySpare(character);
            if (!spare && !inStation) { return false; }
            bool Allowed(HomePlace to, bool carried) => spare || !CarryBackNeedsSpare(inStation, to, carried);

            var (item, to) = CarriedForeign(character, now, Allowed);
            if (item == null) { (item, to) = NearestForeign(character, now, Allowed); }
            if (item == null) { return false; }
            var target = ReturnContainer(character, item, to);
            if (target?.GetComponent<ItemContainer>() is not ItemContainer container)
            {
                skip[item] = now + SkipTime;
                DebugConsole.NewMessage($"[CWP 收納] {item.Name} 是{HomeScope.PlaceName(to)}的，但{HomeScope.PlaceName(to)}沒有櫃子放得下 → {SkipTime / 60:0} 分鐘後再看", Color.Orange);
                return false;
            }
            var objective = new AIObjectiveMoveItem(character, item, manager, null, container)
            {
                // Can't put it in: the bot keeps it (never left on the floor of the wrong place again).
                DropIfFails = false,
                Equip = false
            };
            var t = new Trip { Bot = character, Item = item, To = to, Objective = objective, Started = now };
            trip = t;
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Stow, $"帶回{item.Name}", priority, Cond.Peace));
            RosterSweep.Claim(character, ErrandSource.CarryBack, item.ID, $"帶回{HomeScope.PlaceName(to)}@{item.Name}", "Ownership", WorkClass.Upkeep, target.CurrentHull, objective,
                held: () => trip == t, lapse: () => { t.Lapsed = true; nextSettle = 0; });
            string from = item.GetRootInventoryOwner() == character ? "身上" : $"{Storage.HullName(item.CurrentHull)}（{HomeScope.PlaceName(HomeScope.PlaceOf(item.Submarine))}）";
            DebugConsole.NewMessage($"[CWP 收納] 帶回原處：{character.Name} 把{HomeScope.PlaceName(to)}的 {item.Name} 從{from}帶回 {target.Name} @ {Storage.HullName(target.CurrentHull)}", Color.LightBlue);
            Speech.Say(character, Talk.Chatter, Topic.Tidy, $"{item.Name}是{HomeScope.PlaceName(to)}的，我拿回去。", "cwpcarryback", 300f);
            return true;
        }

        /// <summary>
        /// A container of <paramref name="to"/> for an item to go back to, while the station is joined and part of home and the
        /// sub can spare this bot; null if there's none (or not now). Also the suit stowing's locker for another place's suit.
        /// </summary>
        internal static Item ReturnContainer(Character character, Item item, HomePlace to)
        {
            if (to == HomePlace.Away || HomeScope.Station == null || !HomeScope.IsHome(HomeScope.Station)) { return null; }
            if (CarryBackNeedsSpare(HomeScope.InStation(character), to, item.GetRootInventoryOwner() == character) && !MaySpare(character)) { return null; }
            // Its home by the storage plan (the place it came from is its origin); the forced place only if that answers elsewhere.
            var target = Storage.HomeFor(item, character)?.Item;
            if (target == null || HomeScope.PlaceOf(target.Submarine) != to) { target = Storage.ContainerIn(character, item, to); }
            return target != null && HomeScope.MayStore(item, target) ? target : null;
        }

        /// <summary>
        /// The sub can spare this bot for a walk into the station (ordinary work: the cap with the bots already on station
        /// targets, the sub watch, no recall; the counts are the station gate's, <see cref="HomeScope.StationWorkers"/>).
        /// 2.22.1: a held watch (HomeLoop's SubWatch) stands for &lt;Home subwatch&gt; (HomeScope.SubWatchFor), and a bot minding
        /// something (the watch itself, the reactor warden: HomeScope.Tethered) is never the one spared, as in HomeScope.WhyNotAt.
        /// </summary>
        private static bool MaySpare(Character character) =>
            HomeScope.Tethered(character) == null &&
            HomeScope.MayStaff(false, HomeScope.StationWorkers(character), HomeScope.StationCap(HomeScope.SubHasOrdinaryWork, HomeScope.Settings.StationHands),
                HomeScope.AboardHands, HomeScope.SubWatchFor(HomeScope.WatchHeld(), HomeScope.Settings.SubWatch), HomeScope.SubNeedsHands(), HomeScope.Recall,
                HomeScope.PlaceOf(character.Submarine) == HomePlace.Station);

        /// <summary>
        /// A carry-back trip needs a bot the sub can spare (checked by cwp:selftest): every one but those of a bot already in
        /// the station that walks a sub thing home or puts away what it carries there (neither takes anyone off the sub).
        /// </summary>
        internal static bool CarryBackNeedsSpare(bool botInStation, HomePlace to, bool carried) => !(botInStation && (to == HomePlace.Sub || carried));

        /// <summary>This bot is on the carry-back trip now (one of the station's workers when it goes there).</summary>
        internal static bool OnTrip(Character c) => c != null && trip?.Bot == c;

        /// <summary>
        /// Something the bot carries in its backpack that it doesn't need and that belongs to the other home place, or, in
        /// the station, to the station (to be put away there), and that <paramref name="allowed"/> lets it take.
        /// </summary>
        private static (Item, HomePlace) CarriedForeign(Character character, double now, Func<HomePlace, bool, bool> allowed)
        {
            var here = HomeScope.PlaceOf(character.Submarine);
            Dictionary<Item, string> kept = null;
            // The backpack slots, and (by the carry ledger) the bags too.
            var inv = character.Inventory;
            var carried = CarryLedger.Settings.On ? CarryLedger.Units(character).SelectMany(u => u.In.GetItemsAt(u.Slot))
                : Enumerable.Range(0, inv.Capacity).Where(i => inv.SlotTypes[i] == InvSlotType.Any).SelectMany(inv.GetItemsAt);
            foreach (var item in carried.ToList())
            {
                if (!HomeScope.Recorded(item, out var origin) || origin == HomePlace.Away || (origin == here && here != HomePlace.Station) || Skipped(item, now)) { continue; }
                if (!allowed(origin, true)) { continue; }
                kept ??= Tidy.KeptWhy(character);
                if (CarryLedger.Keeps(character, item, kept, now)) { continue; }
                return (item, origin);
            }
            return (null, HomePlace.Away);
        }

        /// <summary>The nearest item lying (on a floor or in a cabinet, not in a machine) in the other home place than its record.</summary>
        private static (Item, HomePlace) NearestForeign(Character character, double now, Func<HomePlace, bool, bool> allowed)
        {
            Item best = null;
            HomePlace bestTo = HomePlace.Away;
            float bestDistance = float.MaxValue;
            foreach (var pair in HomeScope.RecordList())
            {
                var item = pair.Key;
                var origin = pair.Value;
                if (origin == HomePlace.Away || item.Removed || Skipped(item, now) || !allowed(origin, false) || !Lying(item, character)) { continue; }
                // What it sits in has a record of its own: that goes back, with this inside.
                if (HomeScope.OuterRecord(item) != null) { continue; }
                var lying = HomeScope.PlaceOf(item.Submarine);
                if (lying == HomePlace.Away || lying == origin) { continue; }
                float distance = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (distance >= bestDistance) { continue; }
                best = item;
                bestTo = origin;
                bestDistance = distance;
            }
            return (best, bestTo);
        }

        /// <summary>
        /// Lying where a bot may pick it up: on a floor (not in a trap), or in a plain container (not a machine, nothing
        /// powered, not Home &amp; Harbor's, not a machine it feeds like the station's oxygen dispenser, not someone's gear:
        /// <see cref="Storage.HoldsSpares"/>; a sub tank lent to a station machine stays there), and not on anyone.
        /// </summary>
        private static bool Lying(Item item, Character character)
        {
            if (item.Illegitimate || item.IgnoreByAI(character) || !item.IsInteractable(character) || item.GetRootInventoryOwner() is Character) { return false; }
            // Filling up on a working refiller (perhaps lent to the other side's shelf): it stays until it is full.
            if (Empties.Refilling(item)) { return false; }
            if (item.ParentInventory == null) { return item.CurrentHull != null && !Unstuck.IsTrap(item.WorldPosition); }
            var container = item.Container;
            return container != null && container.GetComponent<Powered>() == null && !HomeScope.IsHarborMachine(container) && Storage.HoldsSpares(container) &&
                !Armory.IsLocked(item, character);
        }

        private static bool Skipped(Item item, double now) => skip.TryGetValue(item, out double until) && now < until;

        /// <summary>Every unrecorded thing a bot of the crew carries (its kit from the round start, a hand-off) becomes the sub's.</summary>
        private static void StampCarried()
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsBot || !c.OnOurTeam() || c.Inventory == null) { continue; }
                foreach (var item in c.Inventory.AllItems)
                {
                    if (!item.Removed && !HomeScope.Recorded(item, out _) && HomeScope.OuterRecord(item) == null) { HomeScope.Record(item, HomePlace.Sub); }
                }
            }
        }

        /// <summary>The carry-back's part of cwp_status.</summary>
        private static string CarryBackSummary() =>
            $"帶回原處 {returned} 件、沒完成 {failedTrips} 次{(trip != null ? $"｜進行中：{trip.Bot.Name} 帶 {trip.Item.Name} 回{HomeScope.PlaceName(trip.To)}" : "")}";
    }
}
