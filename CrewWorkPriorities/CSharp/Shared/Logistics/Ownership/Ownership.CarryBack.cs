using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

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

        /// <summary>The run under way (one for the whole crew at a time; null: none). 2.22.7: the board job's state, no trip table.</summary>
        private static ref Back trip => ref Mine.trip;
        private static Dictionary<Item, double> skip => Mine.skip;
        private static ref double nextScan => ref Mine.nextScan;
        private static ref double nextStamp => ref Mine.nextStamp;
        private static ref int returned => ref Mine.returned;
        private static ref int failedTrips => ref Mine.failedTrips;

        private static void ResetCarryBack()
        {
            trip = null;
            skip.Clear();
            backs.Clear();
            offered.Clear();
            nextScan = nextStamp = 0;
            returned = failedTrips = 0;
        }

        /// <summary>
        /// From the per-bot hook: what the crew's bots carry with no record is stamped as the sub's (the rule for an
        /// unrecorded carried thing, made explicit so a vanilla drop in the station keeps it). 2.22.7: the run under way ends
        /// through its board job (Closed, Ownership.Board.cs), timed out by its abort rule.
        /// </summary>
        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority || HomeScope.Station == null) { return; }
            double now = GameClock.Now;
            if (Cadence.Due(ref nextStamp, now, StampInterval)) { StampCarried(); }
        }

        /// <summary>
        /// From the bot's restock pass, after reshelving: one thing of the other home place back where it came from, what this
        /// bot carries first, else the nearest one lying in the wrong place. 2.22.7: with &lt;BoardFixes jobswave2&gt; on the
        /// board picks (Ownership.Publish) and this does nothing; off, the old pick starts the job through BoardJobs.Legacy.
        /// </summary>
        internal static bool TryCarryBack(AIObjectiveManager manager, Character character, float above, double now)
        {
            float priority = Tidy.Settings.Priority;
            if (!Config.Enabled || !Config.IsAuthority || BoardJobs.Wave2 || trip != null || priority <= above || now < nextScan) { return false; }
            if (!Open()) { return false; }
            // 2.21: the common part through the roster. The carry-back crosses the dock: far work for a tethered bot.
            if (!RosterSweep.Free(character, new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, priority, null, FreeFlags.Far | FreeFlags.MainSub, FreeClaims.None), "Ownership.TryCarryBack")) { return false; }
            if (!BotFits(character, manager)) { return false; }
            nextScan = now + ScanInterval;
            // A trip into the station takes a hand off the sub: only by a bot the sub can spare.
            bool inStation = HomeScope.InStation(character);
            bool spare = MaySpare(character);
            if (!spare && !inStation) { return false; }

            var (item, to) = CarriedForeign(character, now, spare, inStation);
            bool carried = item != null;
            if (item == null) { (item, to) = NearestForeign(character, now, spare, inStation); }
            if (item == null) { return false; }
            if (ReturnContainer(character, item, to)?.GetComponent<ItemContainer>() == null)
            {
                NoContainer(item, to, now);
                return false;
            }
            return BoardJobs.Legacy(StateOf(item, to, carried ? character.ID : 0).Job, () => character); // R36 kept jobswave2 2.22.10
        }

        /// <summary>The carry-back may go on: the station joined and part of home, in peace, no damage control, not boarded.</summary>
        private static bool Open()
        {
            var station = HomeScope.Station;
            return station != null && HomeScope.IsHome(station) && WorldState.Holds(Cond.Peace) && !DamageControl.Active && !WorldState.Boarded;
        }

        /// <summary>The bot can carry a thing back: aboard a hull, free hands, an inventory, no order that keeps its gear on.</summary>
        private static bool BotFits(Character character, AIObjectiveManager manager) =>
            character.CurrentHull != null && !character.LockHands && character.Inventory is CharacterInventory && manager != null &&
            !DivingGear.OrderKeepsGear(manager);

        /// <summary>The place has no cabinet for the item: it waits <see cref="SkipTime"/> (a fact about the item, as before).</summary>
        private static void NoContainer(Item item, HomePlace to, double now)
        {
            skip[item] = now + SkipTime;
            Log.Key(LogArea.Logistics, $"[CWP 收納] {item.Name} 是{HomeScope.PlaceName(to)}的，但{HomeScope.PlaceName(to)}沒有櫃子放得下 → {SkipTime / 60:0} 分鐘後再看", Color.Orange);
        }

        /// <summary>The bot may take a thing of <paramref name="to"/> back (spared by the sub, or the walk takes nobody off the sub).</summary>
        private static bool Allowed(bool spare, bool inStation, HomePlace to, bool carried) => spare || !CarryBackNeedsSpare(inStation, to, carried);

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
        private static (Item, HomePlace) CarriedForeign(Character character, double now, bool spare, bool inStation)
        {
            var here = HomeScope.PlaceOf(character.Submarine);
            Dictionary<Item, string> kept = null;
            // The backpack slots, and (by the carry ledger) the bags too. 2.22.7: no LINQ (the board's scan runs it for every bot).
            var inv = character.Inventory;
            carriedScratch.Clear();
            if (CarryLedger.Settings.On)
            {
                foreach (var u in CarryLedger.Units(character)) { carriedScratch.AddRange(u.In.GetItemsAt(u.Slot)); }
            }
            else
            {
                for (int i = 0; i < inv.Capacity; i++)
                {
                    if (inv.SlotTypes[i] == InvSlotType.Any) { carriedScratch.AddRange(inv.GetItemsAt(i)); }
                }
            }
            foreach (var item in carriedScratch)
            {
                if (!HomeScope.Recorded(item, out var origin) || origin == HomePlace.Away || (origin == here && here != HomePlace.Station) || Skipped(item, now)) { continue; }
                if (!Allowed(spare, inStation, origin, true)) { continue; }
                kept ??= Tidy.KeptWhy(character);
                if (CarryLedger.Keeps(character, item, kept, now)) { continue; }
                return (item, origin);
            }
            return (null, HomePlace.Away);
        }

        /// <summary>The carried things of one bot (reused by <see cref="CarriedForeign"/>).</summary>
        private static readonly List<Item> carriedScratch = new List<Item>();

        /// <summary>The nearest item lying (on a floor or in a cabinet, not in a machine) in the other home place than its record.</summary>
        private static (Item, HomePlace) NearestForeign(Character character, double now, bool spare, bool inStation)
        {
            Item best = null;
            HomePlace bestTo = HomePlace.Away;
            float bestDistance = float.MaxValue;
            foreach (var pair in HomeScope.RecordList())
            {
                var item = pair.Key;
                var origin = pair.Value;
                if (origin == HomePlace.Away || item.Removed || Skipped(item, now) || !Allowed(spare, inStation, origin, false) || !Lying(item, character)) { continue; }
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
            // 2.23.0: a haul's crate or piece waits there on purpose (beside the station's deconstructor, on its way to a shelf).
            if (BulkHaul.Claims(item)) { return false; }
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
            $"帶回原處 {returned} 件、沒完成 {failedTrips} 次{(trip?.Bot != null ? $"｜進行中：{trip.Bot.Name} 帶 {trip.Item.Name} 回{HomeScope.PlaceName(trip.To)}" : "")}";
    }
}
