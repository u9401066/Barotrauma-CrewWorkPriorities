using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// <see cref="HomeFor"/>: the one answer to "where does this item go", for every path that puts things away, so that
    /// putting away and reshelving never undo each other.
    /// </summary>
    internal static partial class Storage
    {
        /// <summary>One cabinet that would take the item, and how good a home it is for it (lower tier first).</summary>
        private struct Candidate
        {
            public Box Box;
            /// <summary>
            /// -2 a small craft's own set (<see cref="CraftSet"/>); -1 a working refiller (spent tank or cell); 0 the main cabinet; 1 a cabinet labelled for this very item when the
            /// main one isn't; 2 the kind's zone, already holding this item; 3 the kind's zone; 4 a fallback zone or unzoned;
            /// 5 another zone; 6 a crate already holding this item; 7 a crate on a shelf or a box in a cabinet (<see cref="TakesOverflow"/>); 8 a cabinet the players set for other things (<see cref="SetForOthers"/>).
            /// </summary>
            public int Tier;
            /// <summary>The tier by zone and stack alone (2 to 5), what the main cabinet falls back to when the item's own label wins.</summary>
            public int Natural;
            /// <summary>3 restricted to it, 2 its primary label, 1 a secondary label, no preference or a fallback locker, 0 takes it although its labels don't list it.</summary>
            public int Label;
            /// <summary>How many of this item the cabinet holds (the item itself included when it is in there).</summary>
            public int Same;
            /// <summary>
            /// 2.25.0: weapons and ammunition: how many of the armed crew can open it (<see cref="Reach"/>). 2.26.0: anything else, in a
            /// cabinet outside its zone: 1 when most of its users can (<see cref="MostOpen"/>).
            /// </summary>
            public int Reach;
            /// <summary>Distance from the main cabinet (or the zone's device), stretched by at most 10% by the bot's own distance.</summary>
            public float Distance;
            /// <summary>2.20.6's score (&lt;Storage homes="false"&gt;): label × zone × kind × crate × refill × distance from the bot.</summary>
            public float Legacy;
        }

        /// <summary>2.25.0: the tier of a cabinet the players set for other kinds: when nothing else has room.</summary>
        private const int SetForOthers = 8;

        /// <summary>Why the last answer for an item was what it was (or nothing), for the logs.</summary>
        private static Dictionary<Item, string> reasons => Mine.reasons;
        /// <summary>A cabinet a bot found no way to, left out for that bot for a while.</summary>
        private static Dictionary<(Character, Item), double> unreachable => Mine.unreachable;
        private const double UnreachableTime = 600.0;
        /// <summary>2.26.0: ... or for this long, when vanilla gave up at once: no way it looked for, more likely a moment's trouble.</summary>
        private const double UnreachableBrief = 45.0;
        /// <summary>The bot was on its way with the thing for at least this long (s) before it gave up.</summary>
        private const double WalkedFor = 2.0;

        /// <summary>
        /// The container <paramref name="item"/> belongs in, for <paramref name="bot"/> to put it into now; null: nowhere
        /// (<see cref="HomeReason"/> says why). Every put-away path asks this: vanilla's cleanup and unequipping (through
        /// FindContainerPrefix), tidying, the floor sweep, reshelving and gathering, the tank rotation, ContainerFor and
        /// ContainerIn. Ownership.CarryBack, AmmoStock, Precious and DivingGear are to switch to it in a later step: keep
        /// this signature. In order: a spent tank or cell goes to a working shelf or dock of its place; otherwise the plan of
        /// its kind at its home place (its origin; loot from away to the sub first, then our station): the main cabinet,
        /// a cabinet labelled for this very item when the main one isn't, the biggest stack of the same item in the kind's
        /// zone, the rest of that zone (labels first), fallback zones and unzoned cabinets, other zones, and last a crate
        /// already holding it, then any crate on a shelf that takes it. Within a step the one nearest the main cabinet comes first; the bot's distance only breaks
        /// near ties (±10%). Before any of it: the ownership boundary (HomeScope.MayStore), fire, radiation, access, and
        /// cabinets this bot found no way to.
        /// </summary>
        internal static ItemContainer HomeFor(Item item, Character bot) => Home(item, bot, null, null)?.Container;

        /// <summary>Why <see cref="HomeFor"/> last answered what it did for this item (empty if it wasn't asked).</summary>
        internal static string HomeReason(Item item) => item != null && reasons.TryGetValue(item, out var why) ? why : "";

        /// <summary>A bot found no way to this cabinet: it is left out of that bot's answers for 10 minutes.</summary>
        internal static void MarkUnreachable(Character bot, Item cabinet, double seconds = UnreachableTime)
        {
            if (bot == null || cabinet == null) { return; }
            if (unreachable.Count > 256) { unreachable.Clear(); }
            unreachable[(bot, cabinet)] = GameClock.Now + seconds;
        }

        /// <summary>
        /// A trip with something in hand didn't get it into this cabinet: left out for that bot, for 10 minutes only when there was no
        /// way (<paramref name="cause"/>) or the bot really walked (<paramref name="heldSince"/>: since when it had the thing; NaN: not
        /// seen with it), else for 45 s. 2.26.0 (play 12-23: given up after a second and then avoided for ten minutes, while another
        /// bot used the cabinet a minute later).
        /// </summary>
        internal static void LeaveOut(Character bot, Item cabinet, EndCause cause, double heldSince) =>
            MarkUnreachable(bot, cabinet, cause == EndCause.Unreachable || GameClock.Now - heldSince > WalkedFor ? UnreachableTime : UnreachableBrief);

        /// <summary>This bot found no way to this cabinet (or machine) a while ago (<see cref="MarkUnreachable"/>).</summary>
        internal static bool Unreachable(Character bot, Item cabinet) => unreachable.TryGetValue((bot, cabinet), out double until) && GameClock.Now < until;

        private static void Reason(Item item, string why)
        {
            if (reasons.Count > 512) { reasons.Clear(); }
            reasons[item] = why;
        }

        /// <summary>
        /// <see cref="HomeFor"/>'s answer as the cabinet's box. <paramref name="forced"/>: that home place (the carry-back);
        /// <paramref name="ignored"/>: containers to leave out (vanilla's list, the shelf a tank comes off).
        /// </summary>
        private static Box Home(Item item, Character bot, HomePlace? forced, List<Item> ignored)
        {
            if (item == null || bot == null) { return null; }
            if (bot.CurrentHull == null || bot.Submarine == null)
            {
                Reason(item, $"{bot.Name} 在外面");
                return null;
            }
            EnsureMap(GameClock.Now);
            var origin = HomeScope.Origin(item, quiet: true);
            var places = PlacesOf(item, forced, origin);
            string why = null;
            // FIXPLAN-1218 S7-1: the cause of each place's "none" (the first for the reason, all for the shared memory).
            var first = NoPlaceCause.None;
            var second = NoPlaceCause.None;
            for (int p = 0; p < places.Length; p++)
            {
                var place = places[p];
                var list = Candidates(item, bot, place, origin, ignored, null);
                if (list.Count == 0)
                {
                    // 2.26.0: there is room, others are bringing something for all of it: said so, and never a fact for the shared memory.
                    if (spokenFor > 0) { why = PromisedWhy; }
                    // 2.22.7 review (experience-6): the cause only with <StockFixes noplace> (off: no search, no counts).
                    var cause = !Fixes.StockNoPlace.On ? NoPlaceCause.None : spokenFor > 0 ? NoPlaceCause.Other : CauseOf(item, bot, place);
                    if (p == 0) { first = cause; } else { second = cause; }
                    why ??= NoPlace(item, place, cause, bot);
                    continue;
                }
                var best = Best(list);
                WarnFew(item, place);
                Reason(item, Explain(best, item));
                NotePromised(item, false);
                NoteCause(item, NoPlaceCause.None);
                return best.Box;
            }
            Reason(item, why ?? "家裡沒有櫃子");
            NotePromised(item, why == PromisedWhy);
            NoteCause(item, first);
            RememberNoPlace(item, places, first, second);
            return null;
        }

        /// <summary>The places of <see cref="Home"/>, in order (no allocation: shared arrays, never written).</summary>
        private static HomePlace[] PlacesOf(Item item, HomePlace? forced, HomePlace origin)
        {
            if (forced is HomePlace only) { return only == HomePlace.Station ? StationOnly : only == HomePlace.Sub ? SubOnly : AwayOnly; }
            if (origin != HomePlace.Away) { return origin == HomePlace.Station ? StationOnly : SubOnly; }
            // Loot from away may go to either place: the sub first, unless it is already stored at our station (then it
            // stays there, as gathering, which works within one place, would leave it).
            bool storedAtStation = item.Container != null && boxes.TryGetValue(item.Container, out var lying) && lying.Place == HomePlace.Station;
            return storedAtStation ? StationFirst : SubFirst;
        }

        private static readonly HomePlace[] SubOnly = { HomePlace.Sub };
        private static readonly HomePlace[] StationOnly = { HomePlace.Station };
        private static readonly HomePlace[] AwayOnly = { HomePlace.Away };
        private static readonly HomePlace[] SubFirst = { HomePlace.Sub, HomePlace.Station };
        private static readonly HomePlace[] StationFirst = { HomePlace.Station, HomePlace.Sub };

        /// <summary>The best of the candidates: by tier, label or stack, distance (homes), or by 2.20.6's score.</summary>
        private static Candidate Best(List<Candidate> list)
        {
            if (!Settings.Homes) { return list.OrderByDescending(c => c.Legacy).ThenBy(c => c.Box.Item.ID).First(); }
            return list.OrderBy(c => c.Tier).ThenByDescending(c => c.Tier is 2 or 6 ? c.Same : c.Label).ThenByDescending(c => c.Reach).ThenBy(c => c.Distance).ThenBy(c => c.Box.Item.ID).First();
        }

        /// <summary>
        /// Every cabinet of <paramref name="place"/> that would take <paramref name="item"/> now, ranked. <paramref name="at"/>:
        /// pretend the item lies there (no room needed in it; the smoke check); otherwise the cabinet it lies in counts so. 2.26.0: a
        /// cabinet whose places others are already bringing something for is left out (<see cref="Leaves"/>, <see cref="spokenFor"/>).
        /// </summary>
        private static List<Candidate> Candidates(Item item, Character bot, HomePlace place, HomePlace origin, List<Item> ignored, Box at)
        {
            var result = new List<Candidate>();
            spokenFor = 0;
            SeeArrivals(GameClock.Now);
            var kind = KindOf(item.Prefab);
            var plan = PlanFor(place, kind, item);
            var zone = plan.Zone;
            var from = plan.Main?.Item.WorldPosition ?? plan.Anchor ?? bot.WorldPosition;
            var here = at ?? (item.Container != null && boxes.TryGetValue(item.Container, out var lying) ? lying : null);
            bool spent = NeedsRefill(item, out bool battery);
            // 2.25.0 (<StockFixes assign>): what the players set comes before the item's own label.
            int mainLabel = plan.Main == null ? -1 : AssignedFor(plan.Main, kind) == Assigned.ForThis ? 3 : LabelClass(plan.Main, item, bot, zone, inside: true);
            float Stretch(Box b) => Distance(b.Item.WorldPosition, from) * (1f + 0.1f * BotShare(bot, b.Item));
            // Hotfix 2.22.6.1 (H9, <CareFixes coldstore>): what needs cold goes only into a refrigerated container (Storage.Cold.cs);
            // none: no candidate, the bot keeps it (a plain cabinet is where it decays; a pocket or the floor isn't).
            if (Fixes.ColdStore.On && NeedsCold(item.Prefab))
            {
                ColdCandidates(item, bot, place, origin, ignored, result, Stretch);
                return result;
            }

            if (spent)
            {
                // A spent tank or cell: a shelf or dock that really tops it up comes before any cabinet.
                foreach (var refiller in Refillers(battery))
                {
                    if (HomeScope.PlaceOf(refiller.Submarine) != place || !Searchable(refiller, bot, item, ignored, origin, place) || Unreachable(bot, refiller)) { continue; }
                    var c = refiller.GetComponent<ItemContainer>();
                    bool inside = item.Container == refiller;
                    if (c?.Inventory == null || !c.ShouldBeContained(item, out _) || (!inside && !c.Inventory.CanBePut(item))) { continue; }
                    var box = boxes.TryGetValue(refiller, out var b) ? b : new Box { Item = refiller, Container = c, Zone = Zone.None, Place = place, Why = battery ? "充電" : "充氣" };
                    if (!inside && !Leaves(box, item, bot)) { spokenFor++; continue; }
                    result.Add(new Candidate { Box = box, Tier = -1, Label = 2, Distance = Stretch(box), Legacy = 80f * LegacyDistance(bot, refiller) });
                }
            }
            foreach (var box in boxes.Values)
            {
                if (box.Place != place || box.Item.Removed || box.Container?.Inventory == null) { continue; }
                // A dead shelf never takes a spent one (it would wait there for good); a working one was offered above.
                if (spent && IsRefillerKind(box.Item, battery)) { continue; }
                bool inside = box == here;
                // How many of this item the cabinet holds with the item's stack counted where it is (or pretended to be).
                bool reallyIn = item.Container == box.Item;
                int count = CountIn(box.Container.Inventory, item.Prefab, out int empty);
                // 2.26.0: full, and nothing of the kind in it: nothing can go in (two kinds never share a slot), whatever its rules.
                if (!inside && count == 0 && empty < 0) { continue; }
                if (!TakesKind(box.Container, item)) { continue; }
                int same = inside == reallyIn ? count : inside ? count + StackOf(item) : Math.Max(0, count - StackOf(item));
                // The cabinet's own rules first (cheap), then where it is (fire, radiation, the ownership boundary, access).
                int label = box.Mobile ? -1 : LabelClass(box, item, bot, zone, inside, empty);
                // The last overflow: a crate that holds it already, or one on a shelf; never one vanilla's cleanup empties.
                bool crate = box.Mobile && ((same > 0 && !box.Kit && !BulkHaul.Claims(box.Item)) || TakesOverflow(box, item)) && (inside || (Fits(box.Container.Inventory, item, empty) && !EmptiedByCleanup(box.Item))) &&
                    box.Container.ShouldBeContained(item, out _);
                if (label < 0 && !crate) { continue; }
                if (!Searchable(box.Item, bot, item, ignored, origin, place) || Unreachable(bot, box.Item) || (crate && !Look.Access(box.Item, bot))) { continue; }
                if (!inside && !Leaves(box, item, bot)) { spokenFor++; continue; }
                if (OfSet(box, item) && (inside || Spare(item, place)))
                {
                    result.Add(new Candidate { Box = box, Tier = CraftSet, Label = 2, Same = same, Distance = Stretch(box), Legacy = 80f * LegacyDistance(bot, box.Item) });
                    continue;
                }
                if (crate)
                {
                    result.Add(new Candidate { Box = box, Tier = same > 0 ? 6 : 7, Same = same, Label = HoldsKind(box, kind) ? 1 : 0, Distance = Stretch(box), Legacy = (same > 0 ? 0.05f : 0.02f) * LegacyDistance(bot, box.Item) });
                    continue;
                }
                var set = AssignedFor(box, kind);
                int natural = set == Assigned.ForOthers ? SetForOthers
                    : box.Craft ? 5
                    : box.Zone == zone && same > 0 ? 2
                    : box.Zone == zone ? 3
                    : box.Zone == Zone.None || Fallback(zone, box.Zone) ? 4
                    : 5;
                int tier = set == Assigned.ForOthers ? SetForOthers : box == plan.Main || set == Assigned.ForThis ? 0 : label >= 2 && mainLabel < 2 && !box.Craft ? 1 : natural;
                int reach = kind is StoreKind.Weapon or StoreKind.Ammo ? Reach(box.Item, kind) : natural >= 4 && MostOpen(box.Item, kind) ? 1 : 0;
                result.Add(new Candidate { Box = box, Tier = tier, Natural = natural, Label = label, Same = same, Reach = reach, Distance = Stretch(box), Legacy = Settings.Homes ? 0f : LegacyScore(box, item, bot, inside, label) });
            }
            // The item's own label beats a main cabinet not labelled for it (a poison among the medicine goes to the toxin
            // cabinet, a suit to a suit locker): while such a cabinet takes it, the main one is just a cabinet of its zone.
            if (mainLabel < 2 && result.Any(c => c.Tier == 1))
            {
                int i = result.FindIndex(c => c.Tier == 0);
                if (i >= 0)
                {
                    var main = result[i];
                    main.Tier = main.Natural;
                    result[i] = main;
                }
            }
            return result;
        }

        /// <summary>
        /// 2.26.2: a movable box takes this thing though none of the kind is in it, once no cabinet does: a crate on a shelf or pallet
        /// (full cabinets spilled over into them until 2.20.6), but not the empty one a haul needs (BulkHaul); a box in a cabinet
        /// (<see cref="IsKit"/>) takes what it is made for, a general one (a toolbox) the workshop's, the engineers' and the hold's small
        /// things, unless somebody is about to use it or a player put it there this round, and no spent cell (nobody looks for one in there);
        /// a sled takes its set (Storage.Craft.cs), a crate or box aboard a shuttle nothing. Never one that a haul fills, that somebody
        /// carries, or that lies in the players' bin or pile. Whether there is room and its rules allow it is the caller's to ask. Gathering brings the thing home when a cabinet has room again, but out of no box and no sled.
        /// </summary>
        private static bool TakesOverflow(Box box, Item item)
        {
            if (box.Craft) { return OfSet(box, item); }
            if (box.Item.Container is not Item holder || IsSalePile(holder) || DeconBins.IsBin(holder) || BulkHaul.Claims(box.Item) || box.Item.GetRootInventoryOwner() is Character) { return false; }
            if (!box.Kit) { return !(box.Container.Inventory.IsEmpty() && BulkHaul.KeepsCrate(box.Item)); }
            return (!Ordinary(box.Container, 0) || HomeZone(item.Prefab) is Zone.Workshop or Zone.Engineering or Zone.Cargo) && !NeedsRefill(item, out _) &&
                !placedByPlayer.ContainsKey(box.Item) && !Outfit.Claimed(box.Item, null) && TakeGate.Judge(box.Item) == PlayerFirstVerdict.Free;
        }

        /// <summary>Stock of the kind lies in the box.</summary>
        private static bool HoldsKind(Box box, StoreKind kind)
        {
            foreach (var it in box.Container.Inventory.AllItems) { if (KindOf(it.Prefab) == kind) { return true; } }
            return false;
        }

        /// <summary>
        /// How the cabinet's labels take the item: 3 restricted to it, 2 its primary label, 1 secondary, no preference or a
        /// fallback locker, 0 it takes it although the labels don't list it (a general cabinet of no other zone's device),
        /// -1 it doesn't (no access, no room unless the item is already <paramref name="inside"/>, its rules refuse it).
        /// <paramref name="empty"/>: a slot known to be empty (-1: none known).
        /// </summary>
        private static int LabelClass(Box box, Item item, Character bot, Zone zone, bool inside, int empty = -1)
        {
            var c = box.Container;
            if (c?.Inventory == null || (!inside && !Fits(c.Inventory, item, empty))) { return -1; }
            if (!c.ShouldBeContained(item, out bool restricted) || !Look.Access(box.Item, bot)) { return -1; }
            if (restricted) { return 3; }
            if (item.IsContainerPreferred(c, out bool defined, out bool secondary)) { return defined && !secondary ? 2 : 1; }
            if (box.Item.HasTag(Tags.FallbackLocker)) { return 1; }
            if (AssignedFor(box, KindOf(item.Prefab)) == Assigned.ForThis) { return 0; }
            var (deviceZone, _) = DeviceZone(box.Item);
            return deviceZone == Zone.None || deviceZone == zone ? 0 : -1;
        }

        /// <summary>The bot's distance to the cabinet as a share in [0, 1): what stretches the distance from the main cabinet by up to 10%.</summary>
        private static float BotShare(Character bot, Item cabinet)
        {
            float d = Distance(bot.WorldPosition, cabinet.WorldPosition);
            return d / (d + 1500f);
        }

        /// <summary>2.20.6's distance factor (vertical ×5, gone at 100 m), never below 0.05: two decks away still counts.</summary>
        private static float LegacyDistance(Character bot, Item cabinet) =>
            Math.Max(0.05f, AIObjective.GetDistanceFactor(bot.WorldPosition, (cabinet.GetRootInventoryOwner() ?? cabinet).WorldPosition, 0f, 5f, 10000f));

        private static float LegacyScore(Box box, Item item, Character bot, bool inside, int label)
        {
            var want = ZoneOf(item.Prefab);
            float labelScore = label == 0 ? 0.1f : inside ? LabelHere(box.Container, item) : Label(box.Container, item, bot);
            if (labelScore <= 0f) { labelScore = 0.1f; }
            return labelScore * ZoneFactor(box, want) * KindFactor(box.Container, item, want) * RefillFactor(box.Item, item) * LegacyDistance(bot, box.Item);
        }

        /// <summary>The stack the item is part of in its slot (what a whole-stack move carries).</summary>
        private static int StackOf(Item item)
        {
            var inv = item.ParentInventory;
            if (inv == null) { return 1; }
            int slot = inv.FindIndex(item);
            return slot < 0 ? 1 : Math.Max(1, inv.GetItemsAt(slot).Count());
        }

        private static string Explain(Candidate c, Item item)
        {
            string where = c.Box.Place == HomePlace.Station ? "哨站的" : "";
            return c.Tier switch
            {
                CraftSet => $"{where}小艇自己的那一份",
                -1 when IsColdBox(c.Box.Item) => $"{where}冷藏容器（要冷藏）",
                -1 => $"{where}{(IsRefillerKind(c.Box.Item, true) ? "充電座" : "充氣架")}",
                0 when IsAssigned(c.Box.Item) => $"{where}玩家指定放{KindLabel(item.Prefab)}的櫃子",
                0 => $"{where}{KindLabel(item.Prefab)}的主櫃",
                SetForOthers => $"{where}玩家指定放別的東西的櫃子（別處都放不下）",
                1 => $"{where}它專用的櫃子",
                2 => $"{where}同種的那一疊（{c.Same} 個）",
                3 => $"{where}{Name(c.Box.Zone)}的櫃子",
                4 => $"{where}{(c.Box.Zone == Zone.None ? "未分區" : Name(c.Box.Zone))}的櫃子（{Name(HomeZone(item.Prefab))}放不下）",
                5 => $"{where}別區（{Name(c.Box.Zone)}）的櫃子：{Name(HomeZone(item.Prefab))}和一般櫃子都放不下",
                6 when !c.Box.Kit && !c.Box.Sled => $"{where}已經裝著同種東西的貨箱（最後的選擇）",
                _ => $"{where}{(c.Box.Kit ? "櫃子裡的箱子" : c.Box.Sled ? "小艇" : "貨架上的貨箱")}（櫃子都放不下）"
            };
        }

        /// <summary>
        /// Why no cabinet of the place takes the item, in words. FIXPLAN-1218 S7-1 (&lt;StockFixes noplace&gt;): one cause named
        /// (<see cref="CauseOf"/>); off: 2.22.7's words.
        /// </summary>
        private static string NoPlace(Item item, HomePlace place, NoPlaceCause cause, Character bot)
        {
            if (Fixes.ColdStore.On && NeedsCold(item.Prefab)) { return NoColdPlace(place); }
            string name = HomeScope.PlaceName(place);
            if (Fixes.StockNoPlace.On && cause != NoPlaceCause.None) { return CauseWords(cause, name, bot); }
            if (!boxes.Values.Any(b => b.Place == place)) { return $"{name}沒有櫃子（或現在不算家）"; }
            bool fits = boxes.Values.Any(b => b.Place == place && !b.Mobile && b.Container != null && b.Container.CanBeContained(item) && b.Container.ShouldBeContained(item, out _));
            return fits ? $"{name}能放它的櫃子都滿了、打不開、在火場或走不到" : $"{name}沒有櫃子放得下這種東西";
        }
    }
}
