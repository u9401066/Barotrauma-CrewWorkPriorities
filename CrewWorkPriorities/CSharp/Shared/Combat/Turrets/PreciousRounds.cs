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
    /// vessel. Otherwise the bots load plain rounds first; with none left, the precious ones after all. The one question, <see cref="Kept"/>,
    /// is asked by vanilla's reloading, vanilla's loading order, the runner (<see cref="TurretAmmo"/>) and the peace stock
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
            (Gunnery.Settings.Watch || Gunnery.Settings.Swap || Gunnery.Settings.CombatGunners > 0);

        /// <summary>Something out there is worth the good rounds now: a known boss close by, or an enemy vessel that still fights.</summary>
        private static bool Worth => Gunnery.BossActive || IncidentBook.Open(IncidentKind.EnemyVessel);

        /// <summary>
        /// The one question: this round stays on its shelf for now, for this loader. It is precious, nothing out there is worth it, and the
        /// gun has something plainer left, in the loader or aboard.
        /// </summary>
        internal static bool Kept(ItemContainer loader, Item round) => On && round?.Prefab != null && IsPrecious(loader, round.Prefab) && !Worth && HasPlain(loader);

        /// <summary><see cref="Kept(ItemContainer, Item)"/> for a round in a loader.</summary>
        internal static bool Kept(Item loaded) => loaded.ParentInventory is ItemInventory inside && Kept(inside.Container, loaded);

        /// <summary>The peace stock's: not counted as a spare and never made without a player asking, whatever is out there.</summary>
        internal static bool Saved(ItemContainer loader, ItemPrefab round) => On && IsPrecious(loader, round);

        /// <summary>A plain round to shoot: in the loader, or a spare aboard.</summary>
        private static bool HasPlain(ItemContainer loader) => PlainLoaded(loader) || StockOf(loader).Plain.Exists(i => !i.Removed);

        private static bool PlainLoaded(ItemContainer loader)
        {
            foreach (var item in loader.Inventory.AllItems)
            {
                if (IsPlain(loader, item)) { return true; }
            }
            return false;
        }

        /// <summary>Usable, not precious, and not held back by its author (a rope shell is no answer to a hungry crawler).</summary>
        private static bool IsPlain(ItemContainer loader, Item item) =>
            item.ConditionPercentage >= Gunnery.Settings.LowAmmo && item.Prefab.BotPriority > PreciousRule.HeldBack && !IsPrecious(loader, item.Prefab);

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
                else if (IsPrecious(loader, item.Prefab)) { stock.Good.Add(item); }
            }
            scratch.Clear();
            return stock;
        }

        /// <summary>The plain spares aboard for this loader (the peace stock takes one of them for a good round it puts back).</summary>
        internal static IReadOnlyList<Item> PlainSpares(ItemContainer loader) => StockOf(loader).Plain;

        /// <summary>
        /// Prefix of AIObjectiveGetItem.FindTargetItem: a managed bot's search for a round for a turret's loader (vanilla's gunner who
        /// reloads, our runner) ranks them by <see cref="PreciousRule.Share"/> on top of vanilla's own rank, asked anew for every item, so
        /// a boss counts at once. A round already chosen or in the bot's hands is loaded: vanilla doesn't look twice.
        /// </summary>
        public static void FindTargetPrefix(AIObjectiveGetItem __instance)
        {
            var loader = __instance.ContainTarget;
            if (loader?.Item == null || __instance.IdentifiersOrTags == null || !On || __instance.GetItemPriority?.Target is Ranking) { return; }
            try
            {
                if (Config.IsManagedBot(__instance.character) && FeedsTurret(loader.Item)) { __instance.GetItemPriority = new Ranking(loader, __instance.GetItemPriority).Of; }
            }
            catch (Exception e) { ModLog.Error("PreciousRounds.FindTarget", e); }
        }

        /// <summary>Vanilla's rank of a round in one search, times ours (with the switch off or CWP gone: vanilla's alone).</summary>
        private sealed class Ranking
        {
            private readonly ItemContainer loader;
            private readonly Func<Item, float> vanilla;

            public Ranking(ItemContainer loader, Func<Item, float> vanilla)
            {
                this.loader = loader;
                this.vanilla = vanilla;
            }

            public float Of(Item item)
            {
                float rank = vanilla?.Invoke(item) ?? 1f;
                return rank <= 0f || !On ? rank : rank * PreciousRule.Share(IsPrecious(loader, item.Prefab), item.Prefab.BotPriority, Worth);
            }
        }

        /// <summary>
        /// Postfix of AIObjectiveLoadItem.IsValidContainable (the "load items" order and the profiles' loading task, which fill a rack with
        /// whatever lies nearest): a kept round isn't one of its choices.
        /// </summary>
        public static void ContainablePostfix(AIObjectiveLoadItem __instance, Item item, ref bool __result)
        {
            if (!__result || !On) { return; }
            try
            {
                var loader = __instance.ItemContainer;
                if (loader?.Item != null && Config.IsManagedBot(__instance.character) && FeedsTurret(loader.Item) && Kept(loader, item)) { __result = false; }
            }
            catch (Exception e) { ModLog.Error("PreciousRounds.Containable", e); }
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
