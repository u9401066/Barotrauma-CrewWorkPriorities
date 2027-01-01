// 2.26.0 (<PreciousRounds putback>): after the boss fight the good rounds sit in the guns, and the next crawler gets them. In calm (the
// swaps' own gate: no fight, no boarders, no damage control) a plain round changes places with a good one, slot for slot, so the gun is
// never emptier than before; the bot that did it puts the good one away. Railgun racks too, which the keeper leaves to vanilla otherwise.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Good rounds out of the guns and back onto their shelf (2.26.0).</summary>
    internal static partial class AmmoStock
    {
        /// <summary>With no place for a good round, it is looked for again after this (s).</summary>
        private const double PlaceLookEvery = 15.0;
        /// <summary>The place the plain round leaves on its shelf stays the good one's this long (s).</summary>
        private const double PlaceKept = 120.0;
        /// <summary>No place for a good round was found: until then nobody looks again.</summary>
        private static ref double placeLook => ref Mine.placeLook;

        /// <summary>Once a second, beside the swaps: one job per loader with a precious round in it, a plain one aboard to take its place, and a place for the good one.</summary>
        private static void PublishPutBack(double now)
        {
            // With <Storage> off vanilla tidies, and to it a loader with a free slot is the round's shelf: it would go straight back.
            if (!Storage.Settings.Enabled) { return; }
            foreach (var g in Gunnery.Guns)
            {
                foreach (var loader in TurretAmmo.Loaders(g.Item))
                {
                    if (loader.Item.Condition <= 0f || Cooling(loader.Item) || TurretAmmo.HeldForRun(loader.Item) ||
                        PreciousRounds.Stray(loader) is not Item stray || PlainFor(loader, null, stray) is not Item spare) { continue; }
                    // A box loader with an empty or spent slot is the swap's, under the same key. What lies in a depth charge tube was meant.
                    if ((KindOf(loader) != null && NeedySlot(loader) >= 0) || FieldsOfFire.Classify(g.Item.Prefab, g.Turret.RotationLimits) == GunKind.DepthCharge) { continue; }
                    if (!Swapping(loader.Item) && ShelfOf(spare, stray) == null && !PlaceAboard(stray, loader, now)) { continue; }
                    var l = loader;
                    string gun = g.Name;
                    BoardJobs.Publish(new BoardJob
                    {
                        Offer = new WorkOffer(new WorkKey(WorkKind.Job, loader.Item.ID, (int)ErrandSource.AmmoKeeper), $"彈藥：{gun} 換回普通彈", "AmmoStock",
                            LeaseRules.ClassValue(WorkClass.Support), siteHull: loader.Item.CurrentHull?.ID ?? 0, cls: WorkClass.Support, needs: WorkNeeds.None, ttl: 3f),
                        Appraise = (bot, o) => AppraisePutBack(bot, l),
                        Act = lease => ActPutBack(lease, l, gun),
                        Wanted = () => OnBoard && ShipMode.Gate(ShipGate.Chores) && !l.Item.Removed && PreciousRounds.Stray(l) != null,
                        Ended = (lease, end, why) => SwapEnded(lease, l, end, why),
                        Group = LoadGroup,
                    });
                }
            }
        }

        /// <summary>
        /// The plain spare for this loader: full, free (or waiting in the machine that made it), reserved by nobody; one whose shelf then takes
        /// the good round first, then of the kind there is most of, the nearest to the bot (any when null).
        /// </summary>
        private static Item PlainFor(ItemContainer loader, Character bot, Item good)
        {
            var spares = PreciousRounds.PlainSpares(loader);
            Item best = null;
            bool bestShelf = false;
            int most = 0;
            float bestDistance = float.PositiveInfinity;
            foreach (var item in spares)
            {
                if (item.Removed || item.ConditionPercentage < FreshShare || !Fetchable(item, bot) || !loader.CanBeContained(item)) { continue; }
                bool shelf = ShelfOf(item, good) != null;
                int many = spares.Count(i => i.Prefab == item.Prefab);
                float distance = bot == null ? 0f : Distance(bot, item);
                if (best != null && (shelf != bestShelf ? bestShelf : many < most || (many == most && distance >= bestDistance))) { continue; }
                best = item;
                bestShelf = shelf;
                most = many;
                bestDistance = distance;
            }
            return best;
        }

        /// <summary>The shelf the plain round comes off, when it takes the good one in its place (null: it lies elsewhere, or in a machine).</summary>
        private static ItemContainer ShelfOf(Item plain, Item good) =>
            good != null && plain.Container?.GetComponent<ItemContainer>() is ItemContainer shelf && plain.ParentInventory == shelf.Inventory && !Fabrication.InFabricator(plain) &&
            shelf.CanBeContained(good) && HomeScope.MayStore(good, shelf.Item) ? shelf : null;

        /// <summary>Storage has a place for the good round. With every shelf full it would lie beside the gun: it stays in there until there is one.</summary>
        private static bool PlaceAboard(Item good, ItemContainer loader, double now)
        {
            // R20 hold: with full shelves one look serves all loaders for a while
            if (now < placeLook) { return false; }
            var bot = Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && c.CurrentHull != null && WorldState.IsAboard(c, loader.Item.Submarine));
            if (bot != null && Storage.HomeFor(good, bot) != null) { return true; }
            placeLook = now + PlaceLookEvery;
            return false;
        }

        private static Appraisal AppraisePutBack(Character bot, ItemContainer loader)
        {
            if (!WorldState.IsAboard(bot, loader.Item.Submarine)) { return Appraisal.Blocked("不在船上"); }
            var plain = Reserved(bot, loader) ?? PlainFor(loader, bot, PreciousRounds.Stray(loader));
            if (plain == null) { return Appraisal.Blocked("沒有可換的普通彈"); }
            return ChoreBoard.Trip(bot, plain.IsOwnedBy(bot) ? null : plain.CurrentHull, loader.Item.CurrentHull, WorkClass.Upkeep, plain.ID);
        }

        /// <summary>The grant: the plain round in, the good one out of its slot, then to its shelf.</summary>
        private static Actuation ActPutBack(BoardLease lease, ItemContainer loader, string gun)
        {
            if (TurretAmmo.HeldForRun(loader.Item)) { return null; }
            var bot = lease.Bot;
            var good = PreciousRounds.Stray(loader);
            var plain = bot == null || good == null ? null : PlainFor(loader, bot, good);
            if (plain == null || bot.AIController is not HumanAIController ai) { return null; }
            var shelf = ShelfOf(plain, good);
            if (shelf == null && Storage.HomeFor(good, bot) == null) { return null; }
            var manager = ai.ObjectiveManager;
            var move = new AIObjectiveStockMove(bot, manager, plain, loader)
            {
                RemoveExisting = it => it == good,
                MakeRoom = true,
                Then = () =>
                {
                    if (!good.Removed && good.ParentInventory == null) { ai.StoreItem(good); }
                    return true;
                }
            };
            if (!Executor.Trips.Add(manager, move, new TripInfo(GearKind.Stock, $"裝填{gun}", Settings.Priority, Cond.Peace)) || !manager.Objectives.Contains(move)) { return null; }
            // Nobody puts anything into that slot meanwhile (the keeper has a box waiting in the machine for exactly such a one).
            if (shelf != null) { Storage.KeepSlot(shelf.Item, good, GameClock.Now + PlaceKept); }
            lease.Pickup = plain.ID;
            picked[lease] = plain;
            Log($"[CWP 彈藥庫存] {bot.Name}：{gun} 裡的 {good.Name} 換成 {plain.Name}，好彈收回去留給 BOSS 和敵船（工作板）", Color.LightBlue);
            return new Actuation
            {
                Label = LoadItems,
                Make = (l, m) => move,
                Measure = l => plain.IsOwnedBy(l.Bot) ? Percent - Distance(l.Bot, loader.Item) / Percent : -Distance(l.Bot, plain) / Percent,
                Done = l => move.IsCompleted,
                Abort = l => plain.Removed ? $"{plain.Name} 不見了" : plain.GetRootInventoryOwner() is Character other && other != l.Bot ? $"{plain.Name} 被別人拿走了" : null,
            };
        }
    }
}
