// 2.23.1 N2 (play 12-22: 390 of 401 "沒有地方收" answers of the floor sweep were "船上有空位的櫃子 X 打不開（上鎖或不能碰）", each
// job offered to one bot after another): who of the crew can put a kind of thing away, known before the job is offered.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Cabinet access per kind and bot: for a thing to put away, the cabinets of its places that take it and have room, and
    /// which bots may open one of them. Asked before a tidying job is offered (<see cref="AnyoneMayPut"/>) and by each bot's
    /// appraisal (<see cref="MayPut"/>). When there is room but nobody of the crew may open it, that is a fact about the place
    /// (<see cref="NoPlaceCause.LockedAll"/>): one line names the cabinet, and the shared memory rests the kind for everyone.
    /// </summary>
    internal static partial class Storage
    {
        /// <summary>Who may put one kind away at its places, as of the last look.</summary>
        private sealed class Openers
        {
            /// <summary>Looked at again after this.</summary>
            public double Until;
            /// <summary>The bots that may open a cabinet with room for it (entity ids).</summary>
            public readonly HashSet<int> Bots = new HashSet<int>();
            /// <summary>2.25.0: of them, those that may open one where the kind belongs (<see cref="KeyFirst"/>).</summary>
            public readonly HashSet<int> Keyed = new HashSet<int>();
            /// <summary>2.25.0: since when only those are asked (NaN: everybody is).</summary>
            public double KeyedSince = double.NaN;
            /// <summary>Not a cabinet question (a refill shelf, cold storage, a crate that holds the kind): any bot is asked.</summary>
            public bool Anyone;
        }

        /// <summary>
        /// How long a look holds (s): 10 to 14 by the kind and the place (2.25.2: all kinds were first asked in the same second, so
        /// they ran out together and one tick in ten seconds looked at every cabinet for every kind).
        /// </summary>
        private const double OpenersFor = 10.0, OpenersSpread = 4.0;
        private static Dictionary<(ItemPrefab, HomePlace), Openers> openers => Mine.openers;
        /// <summary>The kinds whose locked cabinets were named this round.</summary>
        private static HashSet<(ItemPrefab, HomePlace)> lockedSaid => Mine.lockedSaid;

        /// <summary>The bot may open a cabinet with room for this thing (or it isn't a question of a cabinet). A set lookup until the look runs out (<see cref="OpenersFor"/>).</summary>
        internal static bool MayPut(Character bot, Item item, double now) =>
            bot != null && (OpenersOf(item, now) is not Openers o || o.Anyone || o.Bots.Contains(bot.ID));

        /// <summary>Some bot of ours may put this thing away now. Nobody: the shared memory has the reason (and says it once).</summary>
        internal static bool AnyoneMayPut(Item item, double now) => OpenersOf(item, now) is not Openers o || o.Anyone || o.Bots.Count > 0;

        /// <summary>
        /// 2.27.0: whether a thing may be offered to anybody to carry at all, and if not, why, in words. One list for the floor sweep, the
        /// storage moves, the ledger's and the stock targets' moves, the loads over the dock and the carry-back; each of them had left
        /// something out (a scooter was tidied away 20 s after its player put it down). It is there; no operation, hand-over or haul
        /// keeps it; no player has it, has it open, or put it down or made it within &lt;HomeFixes playerhold&gt;, at sea too; no crewmate
        /// is on his way to put it on; and (<paramref name="put"/>) one of us can put it away.
        /// </summary>
        internal static bool MayOffer(Item item, double now, out string why, bool put = true)
        {
            why = null;
            if (item == null || item.Removed) { why = "不見了"; }
            else if (InMovingCrate(item)) { why = "整箱搬運中"; }
            else if (SupplySource.Claimed(item, out _)) { why = "已有人去拿來補給"; }
            else if (FloorSweep.Kept(item)) { why = FloorSweep.KeptWords(item); }
            else if (TakeGate.Judge(item) is var verdict && verdict != PlayerFirstVerdict.Free) { why = PlayerFirstRule.Words(verdict); }
            else if (TakeGate.PlayerMovedWithin(item, Fixes.PlayerHold.Value)) { why = PlayerFirstRule.Words(PlayerFirstVerdict.Recent); }
            else if (TakeGate.PlayerMade(item)) { why = PlayerFirstRule.Words(PlayerFirstVerdict.PlayerMade); }
            else if (Outfit.ReservedBy(item) is Character by) { why = $"{by.Name} 要穿"; }
            else if (put && (KnownNoPlace(item) || !AnyoneMayPut(item, now))) { why = "能放它的櫃子都滿了或打不開：先空出位置或打開櫃子才收得進去"; }
            return why == null;
        }

        private static Openers OpenersOf(Item item, double now)
        {
            if (item?.Prefab == null || !Settings.Enabled) { return null; }
            var key = (item.Prefab, HomeScope.PlaceOf(item.Submarine));
            if (openers.TryGetValue(key, out var o) && now < o.Until) { return o; }
            if (o == null)
            {
                if (openers.Count > 256) { openers.Clear(); }
                openers[key] = o = new Openers();
            }
            o.Until = now + OpenersFor + OpenersSpread * ((item.Prefab.UintIdentifier + (uint)key.Item2 * 7u) % 64u) / 64.0;
            o.Bots.Clear();
            o.Keyed.Clear();
            EnsureMap(now);
            foreach (var place in PlacesOf(item, null, HomeScope.Origin(item, quiet: true)))
            {
                foreach (var cabinet in WithRoom(item, place))
                {
                    AddOpeners(cabinet, o.Bots);
                    if (Belongs(cabinet, item)) { AddOpeners(cabinet, o.Keyed); }
                }
            }
            KeyFirst(item, o, now);
            WarnFew(item, HomeScope.PlaceOf(item.Submarine));
            // Nobody by the cabinets: one full search says why (and may know another way: a shelf that refills it, a crate).
            o.Anyone = o.Bots.Count == 0 && SampleBot() is Character sample && ContainerFor(sample, item) != null;
            return o;
        }

        /// <summary>How long only the key holders are asked, and how long everybody is after that (game seconds).</summary>
        private const double KeyedFor = 180.0, EverybodyFor = 600.0;

        /// <summary>
        /// 2.25.0 (&lt;StockFixes armorykey&gt;; play 12-22: guns lay on the floor or went into any open cabinet, the armory's being
        /// locked for who found them): weapons, ammunition and explosives go to the bots that can open a cabinet where they
        /// belong. None of them came for three minutes: whoever can open another cabinet that takes them (the weapon zone's
        /// first, <see cref="HomeFor"/>'s order), for ten; then the key holders again.
        /// </summary>
        private static void KeyFirst(Item item, Openers o, double now)
        {
            if (!Fixes.ArmoryKey.On || KindZone(KindOf(item.Prefab)) != Zone.Armory || o.Keyed.Count == 0 || o.Keyed.Count == o.Bots.Count)
            {
                o.KeyedSince = double.NaN;
                return;
            }
            if (double.IsNaN(o.KeyedSince) || now - o.KeyedSince > KeyedFor + EverybodyFor) { o.KeyedSince = now; }
            if (now - o.KeyedSince > KeyedFor) { return; }
            o.Bots.IntersectWith(o.Keyed);
        }

        /// <summary>The thing belongs in this cabinet: set for it by a player, its kind's main one, or in its kind's zone.</summary>
        private static bool Belongs(Item cabinet, Item item)
        {
            if (!boxes.TryGetValue(cabinet, out var box)) { return false; }
            var kind = KindOf(item.Prefab);
            var set = AssignedFor(box, kind);
            return set == Assigned.ForThis || (set == Assigned.No && (box.Zone == KindZone(kind) || cabinet.HasTag(HomeTag(kind))));
        }

        /// <summary>The cabinets of a place (2.26.2: and what else <see cref="Offers"/>) that take the thing by their rules and have room for it (as <see cref="CauseOf"/> counts them).</summary>
        private static IEnumerable<Item> WithRoom(Item item, HomePlace place)
        {
            var zone = KindZone(KindOf(item.Prefab));
            foreach (var box in boxes.Values)
            {
                if (box.Place != place || !Offers(box, item) || !Stationary(box) || box.Container?.Inventory == null || box.Item == item.Container) { continue; }
                if (IsSalePile(box.Item) || DeconBins.IsBin(box.Item) || !HasRoom(box.Container, item) || !Takes(box, item, zone)) { continue; }
                yield return box.Item;
            }
        }

        /// <summary>2.26.2: a cabinet of the place takes the thing and has room for it, whoever may open it.</summary>
        internal static bool RoomAt(Item item, HomePlace place)
        {
            EnsureMap(GameClock.Now);
            return WithRoom(item, place).Any();
        }

        /// <summary>Adds our bots that may open the cabinet and haven't found it out of reach.</summary>
        private static void AddOpeners(Item cabinet, HashSet<int> into)
        {
            foreach (var c in Character.CharacterList)
            {
                if (into.Contains(c.ID) || !Opens(c, cabinet) || Unreachable(c, cabinet)) { continue; }
                into.Add(c.ID);
            }
        }

        /// <summary>One of our bots at home (2.25.0: or ashore at the outpost we are docked to) that may open the cabinet.</summary>
        private static bool Opens(Character c, Item cabinet) =>
            !c.Removed && !c.IsDead && Config.IsManagedBot(c) && (HomeScope.IsHome(c.Submarine) || (Fixes.OutpostHands.On && c.Submarine != null && WorldState.IsAvailable(c))) &&
            cabinet.HasAccess(c);

        /// <summary>Some bot of ours may open the cabinet.</summary>
        private static bool AnyoneOpens(Item cabinet)
        {
            foreach (var c in Character.CharacterList)
            {
                if (Opens(c, cabinet)) { return true; }
            }
            return false;
        }

        /// <summary>The asking bot's "locked" is everybody's: no cabinet of the place with room for the thing opens for any bot of ours.</summary>
        private static NoPlaceCause LockedForAll(Item item, HomePlace place)
        {
            foreach (var cabinet in WithRoom(item, place))
            {
                if (AnyoneOpens(cabinet)) { return NoPlaceCause.Locked; }
            }
            return NoPlaceCause.LockedAll;
        }

        /// <summary>Once per kind, place and round: nobody can put it away, and which cabinets would do if they were open to the crew.</summary>
        private static void SayLocked(Item sample, HomePlace place, double hold)
        {
            if (!lockedSaid.Add((sample.Prefab, place))) { return; }
            var cabinets = WithRoom(sample, place).ToList();
            TellLocked(sample, cabinets.OrderByDescending(c => Belongs(c, sample)).FirstOrDefault());
            var names = cabinets.Select(c => $"{c.Name} @ {HullName(c.CurrentHull)}（{WhyLocked(c)}）").Distinct().ToList();
            Log.Key(LogArea.Logistics, $"[CWP 收納] {HomeScope.PlaceName(place)}有空位放 {sample.Name} 的櫃子，沒有一個 bot 打得開：{string.Join("、", names.Take(3))}{(names.Count > 3 ? $" 等 {names.Count} 個" : "")}" +
                $" → 讓船員能開它，或騰出別的櫃子；先不派人收（{hold / 60:0} 分鐘後或打得開時再看）", Color.Orange);
        }

        /// <summary>
        /// 2.25.0: the crew says it too (F3 is not everybody's), once per cabinet and round: which one a player would have to open or
        /// free up, and what waits for it.
        /// </summary>
        private static void TellLocked(Item sample, Item cabinet)
        {
            if (cabinet == null || !lockedTold.Add(cabinet)) { return; }
            Speech.Say(Speech.Anyone(c => HomeScope.SpeaksFor(c, cabinet.Submarine)), Talk.Report, Topic.Tidy,
                Lines.Get("storage.locked", "[cabinet]（[room]）我們沒有人打得開，[item]沒地方放。", ("cabinet", cabinet.Name), ("room", HullName(cabinet.CurrentHull)), ("item", sample.Name)),
                $"cwpstoragelocked{cabinet.ID}", 600f, crew: true);
        }

        /// <summary>The locked cabinets the crew has named this round.</summary>
        private static HashSet<Item> lockedTold => Mine.lockedTold;

        /// <summary>Why a bot may not open it: told to leave it alone, or it asks for a card or can't be used.</summary>
        private static string WhyLocked(Item cabinet) =>
            cabinet.OrderedToBeIgnored || cabinet.HasTag(Tags.IgnoredByAI) ? "被設成忽略" : "上鎖或要特定的識別卡";

        /// <summary>
        /// A locked entry of the memory is over: somebody may open one of its cabinets, and there is room in it (2.25.0: an open
        /// but full one was there all along, so the entry was dropped and written again every 30 s).
        /// </summary>
        private static bool OpenedAgain(in NoPlaceEntry e, ItemPrefab prefab)
        {
            if (e.Fits == null) { return false; }
            foreach (var cabinet in e.Fits)
            {
                if (HasRoomFor(e, prefab, cabinet) && AnyoneOpens(cabinet)) { return true; }
            }
            return false;
        }
    }
}
