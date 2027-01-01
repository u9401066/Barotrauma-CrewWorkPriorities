// 2.26.0 (<PreciousRounds>; the owner, 12-23: "常常小怪拿外星彈藥打....超浪費!"). Vanilla ranks a turret's rounds by ItemPrefab.BotPriority
// whatever is out there (alien shell and physicorium boxes 1.5, plain ones 1; ds_all.cs :84056), so the dearest round aboard went in
// first; its loading order (AIObjectiveLoadItem) doesn't rank them at all and takes the nearest. BotPriority itself is left alone: it is
// one value for every crew in the world (an enemy vessel's commander chooses his first load by it, ShipCommandManager.ChooseInitialAmmo)
// and for diving suits (SuitChoice). The search of one of our bots for one of our loaders is what asks here.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 好彈留著: precious turret rounds (<see cref="PreciousRule"/>: alien material, or dear shot for shot) are kept for a boss or an enemy
    /// vessel. Otherwise the bots load plain rounds first; with none left, the precious ones after all, and for a gun that runs dry in a
    /// fight the nearest: the owner's "還是以殺敵人為主". What the gun needs (<see cref="MomentOf"/>, <see cref="Kept(ItemContainer, Item)"/>) is
    /// asked by vanilla's reloading, vanilla's loading order, the runner (<see cref="TurretAmmo"/>) and the peace stock
    /// (<see cref="AmmoStock"/>). What a player puts into a gun stays there.
    /// </summary>
    internal static partial class PreciousRounds
    {
        internal static Module Register() => new Module("好彈留著")
        {
            Reset = Forget,
            Sections = new[] { new SettingsSection("PreciousRounds", Settings.Load) { Tab = SettingTab.Combat } },
            Patches = p =>
            {
                // After SuitChoice's: that one is about diving gear, a loader's search never is.
                p.Patch(typeof(AIObjectiveGetItem), "FindTargetItem", typeof(PreciousRounds), prefix: nameof(FindTargetPrefix), priority: Patcher.Last);
                p.Patch(typeof(AIObjectiveLoadItem), "IsValidContainable", typeof(PreciousRounds), postfix: nameof(ContainablePostfix));
            }
        };

        /// <summary>&lt;PreciousRounds&gt;: precious rounds are kept for bosses and enemy vessels.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>In calm a precious round a bot loaded is changed for a plain one and goes back to its shelf.</summary>
            public static bool PutBack = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                PutBack = r.Bool("putback", true);
            }
        }

        private static readonly Identifier AmmoSource = "turretammosource".ToIdentifier();
        /// <summary>On a precious round in a loader: a player put it there (kept in the save, like the storage's own mark).</summary>
        private static readonly Identifier OwnTag = "cwpplayerloaded".ToIdentifier();
        /// <summary>What lies aboard for a kind of loader is looked at again after this (s).</summary>
        private const double LookEvery = 3.0;
        /// <summary>A boss that swam off may come back: the good rounds stay in the guns this long (s).</summary>
        private const double PutBackAfter = 60.0;
        /// <summary>A bot on its way with a good round when the boss leaves still loads it: no mistake within this (s).</summary>
        private const double OnTheWay = 45.0;

        /// <summary>The spares aboard for one kind of loader (<see cref="StockOf"/>).</summary>
        private sealed class Stock
        {
            public double At = double.NegativeInfinity;
            public readonly List<Item> Plain = new List<Item>(), Good = new List<Item>();
        }

        private static readonly List<Item> scratch = new List<Item>();
        private static Dictionary<ItemPrefab, Stock> stocks => Mine.stocks;
        /// <summary>When something was last worth the good rounds.</summary>
        private static ref double worthAt => ref Mine.worthAt;
        /// <summary>It was at the last look, and whether this round's line was written.</summary>
        private static ref bool wasWorth => ref Mine.wasWorth;
        private static ref bool told => ref Mine.told;
        /// <summary>For the self-check: good rounds our bots loaded with nothing worth them out there and plain ones at hand, and the last one.</summary>
        internal static int Wasted { get => Mine.Wasted; private set => Mine.Wasted = value; }
        internal static string WastedLast { get => Mine.WastedLast; private set => Mine.WastedLast = value; }

        /// <summary>
        /// The rule is on, and this machine runs the bots. With the boss watch off (&lt;Gunnery bossstrength="0"&gt;, or the whole gunnery)
        /// nobody would say that a boss is there, and the good rounds would lie on their shelf through its fight: vanilla's order then.
        /// </summary>
        internal static bool On => Settings.Enabled && Config.Enabled && Config.IsAuthority && Gunnery.Settings.BossStrength > 0f &&
            !Gunnery.Settings.Off;

        /// <summary>Something out there is worth the good rounds now: a known boss close by, or an enemy vessel that still fights.</summary>
        private static bool Worth => Gunnery.BossActive || IncidentBook.Open(IncidentKind.EnemyVessel);

        /// <summary>
        /// The one question: this round stays on its shelf for now, for this loader. It is precious, nothing out there is worth it, and a
        /// plainer one is aboard to go in instead. With none, the empty slot gets it: a plain shell already in the rack is no reason to go
        /// into the next fight with the other five slots empty.
        /// </summary>
        internal static bool Kept(ItemContainer loader, Item round) => On && round?.Prefab != null && IsPrecious(loader, round.Prefab) && Order(loader) == null && PlainAboard(loader);

        /// <summary><see cref="Kept(ItemContainer, Item)"/> for a round in a loader.</summary>
        internal static bool Kept(Item loaded) => loaded.ParentInventory is ItemInventory inside && Kept(inside.Container, loaded);

        /// <summary>The peace stock's: not counted as a spare and never made without a player asking, whatever is out there.</summary>
        internal static bool Saved(ItemContainer loader, ItemPrefab round) => On && IsPrecious(loader, round);

        /// <summary>A plain spare aboard for this loader.</summary>
        private static bool PlainAboard(ItemContainer loader) => StockOf(loader).Plain.Exists(i => !i.Removed);

        /// <summary>
        /// What the gun of this loader has left in all its loaders (two on one gun fire in turn), <paramref name="besides"/> left out: a
        /// plain round; whether it runs dry: nothing worth a shot in it, or one last shell; and whether it is less than half full.
        /// </summary>
        private static (bool Plain, bool Dry, bool Low) LeftIn(ItemContainer loader, Item besides = null)
        {
            bool plain = false, box = false;
            int usable = 0, slots = 0;
            float load = 0f;
            void Look(ItemContainer l)
            {
                slots += l.Capacity;
                if (l.Item.Condition <= 0f) { return; }
                foreach (var item in l.Inventory.AllItems)
                {
                    if (item == besides || item.ConditionPercentage < Gunnery.Settings.LowAmmo) { continue; }
                    usable++;
                    load += Math.Min(item.ConditionPercentage, 100f) / 100f;
                    box |= !Judge(l, item.Prefab).OneShot;
                    plain |= IsPlain(l, item);
                }
            }
            Look(loader);
            foreach (var e in loader.Item.linkedTo)
            {
                if (e is not Item gun || gun.GetComponent<Turret>() == null) { continue; }
                foreach (var other in TurretAmmo.Loaders(gun))
                {
                    if (other != loader) { Look(other); }
                }
            }
            bool low = load < TurretAmmo.LowShare * slots; // not inside the tuple: LuaCs's compiler reads "load<...* slots" there as a declaration
            return (plain, usable == 0 || (usable == 1 && !box), low);
        }

        /// <summary>What the gun needs now from somebody who looks for a round for it.</summary>
        private static PreciousRule.Moment MomentOf(ItemContainer loader, bool priority)
        {
            var gun = LeftIn(loader);
            if (priority) { return gun.Dry ? PreciousRule.Moment.WorthDry : PreciousRule.Moment.Worth; }
            if (gun.Dry) { return TurretAmmo.Fighting ? PreciousRule.Moment.Dry : PreciousRule.Moment.Quiet; }
            return PlainAboard(loader) ? PreciousRule.Moment.Shooting : PreciousRule.Moment.Quiet;
        }

        /// <summary>Usable, not precious, and not held back by its author (a rope shell is no answer to a hungry crawler).</summary>
        private static bool IsPlain(ItemContainer loader, Item item) =>
            item.ConditionPercentage >= Gunnery.Settings.LowAmmo && Judge(loader, item.Prefab) is { Precious: false, HeldBack: false };

        /// <summary>The spares aboard for this kind of loader, at most <see cref="LookEvery"/> s old.</summary>
        private static Stock StockOf(ItemContainer loader)
        {
            var kind = loader.Item.Prefab;
            if (!stocks.TryGetValue(kind, out var stock)) { stocks[kind] = stock = new Stock(); }
            double now = GameClock.Now;
            // R20 hold: one look at the shelves serves every bot that asks within it
            if (now - stock.At < LookEvery) { return stock; }
            stock.At = now;
            stock.Plain.Clear();
            stock.Good.Clear();
            var ids = loader.ContainableItemIdentifiers;
            if (!rounds.TryGetValue(kind, out var filter)) { rounds[kind] = filter = new ItemScan.PrefabFilter(p => Takes(ids, p), noBanned: false, ids.ToArray()); }
            ItemScan.CandidatesNow(filter, scratch);
            foreach (var item in scratch)
            {
                if (!TurretAmmo.IsSpare(item, ids)) { continue; }
                if (IsPlain(loader, item)) { stock.Plain.Add(item); }
                else if (item.ConditionPercentage >= Gunnery.Settings.LowAmmo && IsPrecious(loader, item.Prefab)) { stock.Good.Add(item); }
            }
            scratch.Clear();
            return stock;
        }

        /// <summary>The plain spares aboard for this loader (the peace stock takes one of them for a good round it puts back).</summary>
        internal static IReadOnlyList<Item> PlainSpares(ItemContainer loader) => StockOf(loader).Plain;

        /// <summary>
        /// Prefix of AIObjectiveGetItem.FindTargetItem: a managed bot's search for a round for a turret's loader (vanilla's gunner who
        /// reloads, our runner) ranks them by <see cref="PreciousRule.Share"/> on top of vanilla's own rank, asked anew for every item, so
        /// a boss counts at once. A relay may reopen the search once before pickup. A box in hand stays with the runner.
        /// </summary>
        public static void FindTargetPrefix(AIObjectiveGetItem __instance)
        {
            var loader = __instance.ContainTarget;
            if (loader?.Item == null || __instance.IdentifiersOrTags == null || !On) { return; }
            try
            {
                if (!FeedsTurret(loader.Item)) { return; }
                if (!Config.IsManagedBot(__instance.character) || Facts.Reserved(__instance.character))
                {
                    if (__instance.GetItemPriority?.Target is Ranking previous) { __instance.GetItemPriority = previous.Vanilla; }
                    return;
                }
                if (__instance.GetItemPriority?.Target is not Ranking ranking)
                {
                    ranking = new Ranking(loader, __instance.character, __instance.GetItemPriority);
                    __instance.GetItemPriority = ranking.Of;
                }
                // Check the order once per search pass, never once per candidate box.
                ranking.Priority = TurretAmmo.Relayed(__instance, loader) ?? (Order(loader, __instance.character) != null);
            }
            catch (Exception e) { ModLog.Error("PreciousRounds.FindTarget", e); }
        }

        /// <summary>Vanilla's rank of a round in one search, times ours (with the switch off or CWP gone: vanilla's alone).</summary>
        private sealed class Ranking
        {
            private readonly ItemContainer loader;
            private readonly Character bot;
            public readonly Func<Item, float> Vanilla;
            public bool Priority;

            public Ranking(ItemContainer loader, Character bot, Func<Item, float> vanilla)
            {
                this.loader = loader;
                this.bot = bot;
                Vanilla = vanilla;
            }

            public float Of(Item item)
            {
                float rank = Vanilla?.Invoke(item) ?? 1f;
                if (rank <= 0f || !On) { return rank; }
                var now = MomentOf(loader, Priority);
                // Vanilla leaves out only loaders of the very same kind: a gun with another one would lose its plain round to this one.
                if (item.Container is Item holder && holder != loader.Item && FeedsTurret(holder)) { return LeftIn(loader).Dry ? rank * PreciousRule.FromOtherGun(now) : 0f; }
                var round = Judge(loader, item.Prefab);
                if (Priority && round.Better && !Available(loader, item, bot)) { return 0f; }
                float share = PreciousRule.Share(round.Precious, round.Better, round.HeldBack, item.Prefab.BotPriority, now);
                // Vanilla halves every kind but the spent one still in the loader: with the gun dry that is no reason to walk farther.
                return now is PreciousRule.Moment.Dry or PreciousRule.Moment.WorthDry ? share : rank * share;
            }
        }

        /// <summary>
        /// Postfix of AIObjectiveLoadItem.IsValidContainable (the "load items" order and the profiles' loading task, which fill a rack with
        /// whatever lies nearest and never ask for a rank; nobody else fills a shell rack in calm): a kept round is no choice while this bot
        /// can take a plain one itself, nor in a fight while the gun is half full with a plain one left (<see cref="Waits"/>); one its author
        /// holds back (a nuclear shell) not beside a plain one at all; with something worth it out there a plain one is none while it can take
        /// a better one.
        /// </summary>
        public static void ContainablePostfix(AIObjectiveLoadItem __instance, Item item, ref bool __result)
        {
            if (!__result || !On) { return; }
            try
            {
                var loader = __instance.ItemContainer;
                var bot = __instance.character;
                if (loader?.Item == null || !Config.IsManagedBot(bot) || !FeedsTurret(loader.Item) || Facts.Reserved(bot)) { return; }
                var round = Judge(loader, item.Prefab);
                bool worth = Order(loader, bot) != null;
                // What it already carries to the gun goes in, whoever came or left meanwhile (vanilla would drop it on the way).
                if (item == __instance.targetItem && item.IsOwnedBy(bot)) { return; }
                if (worth && round.Better) { __result = Available(loader, item, bot); return; }
                if (!worth && !round.Precious) { return; }
                var gun = worth ? default : LeftIn(loader);
                bool fight = TurretAmmo.Fighting;
                bool enough = gun.Plain && !(fight && gun.Dry) && (round.HeldBack || (fight && !gun.Low));
                __result = !enough && !CanTake(__instance, worth ? StockOf(loader).Good : StockOf(loader).Plain, loader, worth);
            }
            catch (Exception e) { ModLog.Error("PreciousRounds.Containable", e); }
        }

        /// <summary>This bot could take one of these spares for its loader now (vanilla's own test: access, hands, nobody else's).</summary>
        private static bool CanTake(AIObjectiveLoadItem objective, List<Item> spares, ItemContainer loader, bool better)
        {
            foreach (var spare in spares)
            {
                if (!spare.Removed && spare.ConditionPercentage >= Gunnery.Settings.LowAmmo &&
                    (!better || Judge(loader, spare.Prefab).Better) && objective.IsValidContainable(spare)) { return true; }
            }
            return false;
        }

        /// <summary>A turret's loader: marked as one, or linked to a turret.</summary>
        private static bool FeedsTurret(Item loader)
        {
            if (loader.HasTag(AmmoSource)) { return true; }
            foreach (var e in loader.linkedTo)
            {
                if (e is Item other && other.GetComponent<Turret>() != null) { return true; }
            }
            return false;
        }
    }
}
