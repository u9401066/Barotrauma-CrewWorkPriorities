using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 物歸原處 (2.20.6, the ownership boundary between the sub and our own station). Nothing is stored across the two:
    /// the sub's tanks don't end up on the station's shelves and the station's cabinets aren't tidied into the sub
    /// (2.20.3's bug, and the vanilla fallbacks it left open). Where an item came from is recorded when someone takes it
    /// (the shared exit of every put into an inventory) and sticks through drops and hand-offs (<see cref="HomeScope.Origin"/>);
    /// a guard ahead of zoned storage's and vanilla's container search refuses the other place's containers whatever
    /// &lt;Storage&gt; says; every chooser asks <see cref="HomeScope.MayStore(Item, Item)"/>; and what still ended up in the
    /// wrong place goes back by the carry-back (Ownership.CarryBack.cs). Always on (with CWP); without an own station
    /// nothing here does anything.
    /// </summary>
    internal static partial class Ownership
    {
        internal static Module Register() => new Module("物歸原處")
        {
            Tick = (m, c) => Update(),
            Patches = p =>
            {
                // Where an item came from: every put into an inventory (a character's or a container's) ends here.
                // 2.22.2 M4: the postfix is the one put observer (a player's shelf, an item given to a bot, ShipEvents.ItemPut).
                p.Patch(typeof(Inventory), nameof(Inventory.PutItem), typeof(Ownership), prefix: nameof(PutPrefix), postfix: nameof(PutPostfix),
                    args: new[] { typeof(Item), typeof(int), typeof(Character), typeof(bool), typeof(bool), typeof(bool) });
                // 2.22.2 M4: never into the other place's containers is asked first thing by Storage.FindContainerPrefix (the
                // one FindSuitableContainer prefix, lint R7), also with <Storage enabled="false">; this module no longer patches it.
            }
        };

        /// <summary>A refusal is logged once per item this often.</summary>
        private const double RefusalLogHold = 120.0;
        /// <summary>A thing taken this soon after it was made has no place it came from (spawned into a hand, a machine's output).</summary>
        private const double FreshAge = 1.0;
        private static Dictionary<Item, double> refusalLogged => Mine.refusalLogged;
        private static ref int refused => ref Mine.refused;
        /// <summary>2.21.0 g4 (S5): what a player took or put somewhere this round (the safe scrap never takes it), and (2.21.1) when last.</summary>
        private static Dictionary<Item, double> playerTouched => Mine.playerTouched;
        /// <summary>2.22.1: which player last took or put the item somewhere (a player's request lifts only their own hold).</summary>
        private static Dictionary<Item, Character> playerToucher => Mine.playerToucher;

        /// <summary>A player took or put this item somewhere this round (into an inventory, a container, a hand), or carries it now.</summary>
        internal static bool PlayerTouched(Item item) =>
            item != null && (playerTouched.ContainsKey(item) || (item.GetRootInventoryOwner() is Character c && c.IsPlayer));

        /// <summary>2.21.1: a player took or put this item somewhere within the last <paramref name="seconds"/>, or carries it now.</summary>
        internal static bool PlayerTouchedWithin(Item item, double seconds) =>
            item != null && ((playerTouched.TryGetValue(item, out double at) && GameClock.Now - at < seconds) || (item.GetRootInventoryOwner() is Character c && c.IsPlayer));

        /// <summary>2.22.1: the player who last took or put the item somewhere this round, or carries it now (null: none known).</summary>
        internal static Character PlayerToucher(Item item)
        {
            if (item == null) { return null; }
            if (item.GetRootInventoryOwner() is Character c && c.IsPlayer) { return c; }
            return playerToucher.TryGetValue(item, out var who) ? who : null;
        }

        /// <summary>2.26.2: when a player last put a gun, rounds or something to wear on each bot, or took it off.</summary>
        private static Dictionary<Character, double> dressed => Mine.dressed;

        /// <summary>
        /// 2.26.2: a player changed what this bot wears or fights with within &lt;HomeFixes playerhold&gt;. It is left as he made it: what
        /// he takes off counts as wanted off, not as lost (on 12-24 the bot was off for another gun in the same second, a crewmate for
        /// the one he had laid down, and three others took their clothes off for it). <paramref name="since"/>: only what he did from then on counts.
        /// </summary>
        internal static bool Dressed(Character bot, double since = double.NegativeInfinity) =>
            bot != null && dressed.TryGetValue(bot, out double at) && at >= since && GameClock.Now - at < Fixes.PlayerHold.Value;

        /// <summary>A player puts the item on a bot, or takes it off one (into his hands, a cabinet, onto the floor: Escort's Item.Drop prefix).</summary>
        internal static void NoteDressing(Item item, Character bot, Character player)
        {
            if (item == null || bot == null || player?.IsPlayer != true) { return; }
            // Item.Drop reaches this hook before the original clears its holder. A long-carried kit needs
            // a fresh timestamp on landing at the joined station. Never stamp every item inside the bag.
            if (bot == player)
            {
                if (TakeGate.AtHome && TakeGate.PortableKit(item)) { NoteTouched(item, player); }
                return;
            }
            if (!Config.IsManagedBot(bot)) { return; }
            NoteTouched(item, player);
            if (item.GetComponent<Barotrauma.Items.Components.Wearable>() != null || Weapons.IsWeapon(item) ||
                // Not a syringe: a syringe gun takes those, and is no weapon.
                ItemCatalog.Of(item)?.AmmoFor.Any(p => Weapons.Get(p)?.IsWeapon == true) == true) { dressed[bot] = GameClock.Now; }
        }

        /// <summary>2.22.1: a bot delivered the item to that player (into a machine's input, at their feet): counted as the player's move.</summary>
        internal static void NoteGiven(Item item, Character player)
        {
            if (item == null || item.Removed || player == null || !player.IsPlayer) { return; }
            NoteTouched(item, player);
        }

        /// <summary>Notes a player's move (with or without an own station); the set is kept small by dropping removed items.</summary>
        private static void NoteTouched(Item item, Character who)
        {
            if (playerTouched.Count > 2048)
            {
                foreach (var gone in playerTouched.Keys.Where(i => i.Removed).ToList())
                {
                    playerTouched.Remove(gone);
                    playerToucher.Remove(gone);
                }
            }
            playerTouched[item] = GameClock.Now;
            if (who != null) { playerToucher[item] = who; }
        }

        /// <summary>
        /// Prefix of <see cref="Inventory.PutItem"/> (the base method; CharacterInventory's override calls it, so both
        /// TryPutItem overloads, the auto-equip path and a client's drag-and-drop on the server all pass here). Taken by a
        /// bot (or by nobody in particular): the item keeps its record or gets the place it came from. Stored by a bot into
        /// a container of its own place (or from away): the record goes, that place now says it. Moved by a player: the
        /// record goes too (players decide what belongs where). Authority only; nothing while there's no own station. First of
        /// all (with or without a station) the carry ledger writes down what comes onto a managed bot (<see cref="CarryLedger.Put"/>),
        /// and (2.21.0) a player's move is noted for the round (<see cref="PlayerTouched"/>: never scrapped) and drops the
        /// thing's saved origin tag.
        /// </summary>
        public static void PutPrefix(Inventory __instance, Item item, int i, Character user)
        {
            CarryLedger.Put(__instance, item, i, user);
            try
            {
                if (!Config.Enabled || !Config.IsAuthority || item == null || item.Removed || __instance == null) { return; }
                var owner = __instance.Owner;
                // 2.21.0 g4 (S5): a player's move, or a thing put on a player, is never scrapped this round; a player's move
                // also drops a saved origin tag (players decide where things belong), with or without an own station.
                bool byPlayer = user != null && user.IsPlayer;
                var holder = owner as Character ?? (owner as Item)?.GetRootInventoryOwner() as Character;
                if (byPlayer || holder?.IsPlayer == true) { NoteTouched(item, byPlayer ? user : holder); }
                if (byPlayer)
                {
                    HomeScope.ClearOriginTags(item);
                    // This put was just recorded. Only a different character's equipment needs checking here.
                    if (holder != user) { NoteDressing(item, holder, user); }
                    if (item.GetRootInventoryOwner() is Character previous && previous != user && previous != holder)
                    {
                        NoteDressing(item, previous, user);
                    }
                }
                if (HomeScope.Station == null) { return; }
                if (byPlayer)
                {
                    HomeScope.Forget(item);
                    return;
                }
                // Into someone's inventory, or into a bag or mask someone carries.
                var taker = owner as Character ?? (owner as Item)?.GetRootInventoryOwner() as Character;
                if (taker != null)
                {
                    Taken(item, taker);
                    return;
                }
                if (owner is not Item container) { return; }
                var origin = HomeScope.Origin(item, quiet: true);
                // 2.26.2: what a bot changes at the station's cabinet stays there (Executor.TripInfo.FromStation).
                if (HomeScope.PlaceOf(container.Submarine) == HomePlace.Station && Executor.Trips.FromStation(user)) { HomeScope.StaysHere(item); }
                else if (HomeScope.MayStore(origin, HomeScope.PlaceOf(container.Submarine))) { HomeScope.Forget(item); }
                // Into the other place's container by a path the guard doesn't see (a move job, a hand-over): the place it
                // came from is kept, or it would belong where it now lies.
                else if (!HomeScope.Recorded(item, out _) && HomeScope.OuterRecord(item) == null) { HomeScope.Record(item, origin); }
            }
            catch (Exception e) { ModLog.Error("Ownership.Put", e); }
        }

        /// <summary>Someone (not a player) takes the item: its record, by <see cref="HomeScope.TakenRecord"/>.</summary>
        private static void Taken(Item item, Character taker)
        {
            HomePlace? own = HomeScope.Recorded(item, out var recorded) ? recorded : (HomePlace?)null;
            var before = item.GetRootInventoryOwner();
            bool fresh = item.ParentInventory == null && GameClock.Since(item.SpawnTime) < FreshAge;
            var lying = HomeScope.PlaceOf((before as Item)?.Submarine ?? item.Submarine);
            // From someone's hands: the crew's carried things are the sub's; a dweller's belong where the dweller is.
            var record = HomeScope.TakenRecord(own, HomeScope.OuterRecord(item), before == taker, before is Character carrier && Sides.IsCrew(carrier), fresh, lying);
            // 2.26.2: its own gear out of our station's stock is the crew's for good, else the carry-back would take it off him again.
            if (record == HomePlace.Station && before != taker && Executor.Trips.FromStation(taker)) { record = HomePlace.Sub; }
            if (record is HomePlace place && own != place) { HomeScope.Record(item, place); }
        }

        /// <summary>
        /// The guard's question (zoned storage asks it too, first thing): a bot would store <paramref name="item"/> into the
        /// other home place's containers. Logs the refusal once in a while per item.
        /// </summary>
        internal static bool Refuses(Character character, Item item)
        {
            if (!Config.Enabled || !Config.IsAuthority || HomeScope.Station == null || character == null || item == null) { return false; }
            var origin = HomeScope.Origin(item);
            var place = HomeScope.PlaceOf(item.Submarine ?? character.Submarine);
            if (!HomeScope.GuardRefuses(character.IsPlayer, Sides.IsCrew(character), origin, place)) { return false; }
            // Vanilla may drop it now (nowhere to store it): the record keeps where it goes back to.
            if (!HomeScope.Recorded(item, out _) && HomeScope.OuterRecord(item) == null) { HomeScope.Record(item, origin); }
            double now = GameClock.Now;
            if (!refusalLogged.TryGetValue(item, out double last) || now - last >= RefusalLogHold)
            {
                if (refusalLogged.Count > 256) { refusalLogged.Clear(); }
                refusalLogged[item] = now;
                refused++;
                Log.Line($"[CWP 收納] {character.Name} 不把 {item.Name} 收進{HomeScope.PlaceName(place)}的櫃子：它是{HomeScope.PlaceName(origin)}的（會帶回原處）", Color.LightBlue);
            }
            return true;
        }

        /// <summary>cwp_status: refusals and the carry-back.</summary>
        public static string Summary()
        {
            if (HomeScope.Station == null) { return "物歸原處：沒有自家哨站"; }
            return $"物歸原處：擋下跨處收納 {refused} 次｜{CarryBackSummary()}";
        }
    }
}
