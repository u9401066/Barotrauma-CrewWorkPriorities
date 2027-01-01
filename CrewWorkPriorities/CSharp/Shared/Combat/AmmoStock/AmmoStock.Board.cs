// 2.22.2 (K4, ADDENDUM §3.4): the BoardJobs pilot's ammo half. With <BoardFixes jobs> on (and the Job kind on the board), a
// turret loader whose box is spent (or whose slot is empty) is a board job, not the keeper's pick: one offer per loader,
// each bot appraised with its nearest fitting full box (the bundle: walk to the box, then to the loader; the pickup is
// chosen per bot and reserved only at grant, APPROX A9), and the grant runs AIObjectiveStockMove through the actuator.
// Off: AmmoStock.Swap picks the bot and the box as on the base. The keeper's other work (top-ups, merges, making boxes,
// shelving, scrapping) stays its own.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The ammo keeper's swaps as board jobs (ADDENDUM §3.4, the BoardJobs pilot).</summary>
    internal static partial class AmmoStock
    {
        /// <summary>The report group of the pilot's jobs.</summary>
        internal const string LoadGroup = "裝填";
        /// <summary>The box each live swap lease went for (two bots never fetch the same one).</summary>
        private static Dictionary<BoardLease, Item> picked => Mine.picked;

        /// <summary>A live board swap is under way at this loader (the keeper's top-up leaves its boxes alone meanwhile).</summary>
        private static bool Swapping(Item loader)
        {
            if (loader == null) { return false; }
            foreach (var lease in picked.Keys)
            {
                if (lease.Live && lease.Key.Target == loader.ID) { return true; }
            }
            return false;
        }

        /// <summary>The swaps go through the board now (the pilot's switch and the keeper's own top-up setting).</summary>
        private static bool OnBoard => Settings.Enabled && Settings.TopUp && BoardJobs.On;

        /// <summary>Finish an already granted swap before another hand is sent to that loader.</summary>
        internal static bool Servicing(Item loader) => loader != null && (Swapping(loader) || job?.Item == loader ||
            (job?.Objective is AIObjectiveMergeAmmo merge && merge.Target?.Container == loader));

        /// <summary>
        /// Once a second (BoardJobs.Sources, App): every loader with a spent or empty slot and a full spare that fits is a job,
        /// in the keeper's own peace gate (no battle, no boarders, no damage control). After a battle the checklist raises it
        /// (<see cref="PostBattle.Points"/>).
        /// </summary>
        internal static void PublishJobs(double now)
        {
            // 2.22.7 (K4): the keeper's own work as one shared job (AmmoStock.Keeper.cs), before the swaps' gate.
            PublishKeeper(now);
            if (!OnBoard || !ShipMode.Gate(ShipGate.Chores)) { return; }
            PublishPutBack(now); // 2.26.0 (AmmoStock.Precious.cs)
            float bonus = PostBattle.Points();
            foreach (var kind in kinds)
            {
                foreach (var loader in kind.Loaders)
                {
                    if (loader.Item.Removed || loader.Item.Condition <= 0f || Cooling(loader.Item) || NeedySlot(loader) < 0 || Spare(kind, loader, null) == null) { continue; }
                    var key = new WorkKey(WorkKind.Job, loader.Item.ID, (int)ErrandSource.AmmoKeeper);
                    float value = LeaseRules.ClassValue(WorkClass.Support);
                    var offer = new WorkOffer(key, $"彈藥：{kind.Name} 換箱", "AmmoStock", value, siteHull: loader.Item.CurrentHull?.ID ?? 0, cls: WorkClass.Support,
                        needs: WorkNeeds.None, ttl: 3f, stake: bonus > 0f ? new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, points: value + bonus) : null);
                    var k = kind;
                    var l = loader;
                    BoardJobs.Publish(new BoardJob
                    {
                        Offer = offer,
                        Appraise = (bot, o) => AppraiseSwap(bot, k, l),
                        Act = lease => ActSwap(lease, k, l),
                        Wanted = () => OnBoard && ShipMode.Gate(ShipGate.Chores) && !l.Item.Removed && NeedySlot(l) >= 0 &&
                            (Swapping(l.Item) || !TurretAmmo.HeldForRun(l.Item)),
                        Ended = (lease, end, why) => SwapEnded(lease, l, end, why),
                        Group = LoadGroup,
                    });
                }
            }
        }

        /// <summary>The post-battle checklist's "裝填 d": loaders with a spent or empty slot now.</summary>
        internal static int NeedyLoaders()
        {
            int n = 0;
            foreach (var kind in kinds)
            {
                foreach (var loader in kind.Loaders)
                {
                    if (!loader.Item.Removed && loader.Item.Condition > 0f && NeedySlot(loader) >= 0) { n++; }
                }
            }
            return n;
        }

        /// <summary>
        /// 2.22.5 recheck 2 (r2b-1): the needy loaders (<see cref="NeedyLoaders"/>) the keeper can still serve: a full spare
        /// that fits (<see cref="Spare"/>), a swap under way to it (a board lease, or the keeper's own job), or a box of its
        /// kind being made or waiting in a fabricator. Recovery's Reload item waits for these (and for <see cref="Working"/>).
        /// No allocation (2.22.5 recheck 3, r3a-4: Kind.Takes loops instead of LINQ).
        /// </summary>
        internal static int ServableLoaders()
        {
            int n = 0;
            foreach (var kind in kinds)
            {
                bool coming = Coming(kind);
                foreach (var loader in kind.Loaders)
                {
                    if (loader.Item.Removed || loader.Item.Condition <= 0f || NeedySlot(loader) < 0) { continue; }
                    if (coming || Swapping(loader.Item) || job?.Item == loader.Item || Spare(kind, loader, null) != null) { n++; }
                }
            }
            return n;
        }

        /// <summary>
        /// 2.22.5 recheck 3 (r3a-1): the keeper is at something now that may make a needy loader servable a moment later.
        /// 2.22.5 recheck 4 (r4a-1): only a job for a kind with a needy loader (a box of it made, topped up, merged or
        /// collected: <see cref="Job.For"/>, or <see cref="Job.Feeds"/> with a box that kind takes); a batch of such a kind
        /// is <see cref="Coming"/> already. Other work (shelving empties, scrapping, another kind's boxes) does not hold it.
        /// </summary>
        internal static bool Working
        {
            get
            {
                if (job == null || (job.For == null && !job.Feeds)) { return false; }
                foreach (var kind in kinds)
                {
                    if (!HasNeedy(kind)) { continue; }
                    if (job.For == kind || (job.Feeds && job.Item != null && !job.Item.Removed && kind.Takes(job.Item))) { return true; }
                }
                return false;
            }
        }

        /// <summary>One of the kind's loaders has a spent or empty slot (as <see cref="NeedyLoaders"/> counts them).</summary>
        private static bool HasNeedy(Kind kind)
        {
            foreach (var loader in kind.Loaders)
            {
                if (!loader.Item.Removed && loader.Item.Condition > 0f && NeedySlot(loader) >= 0) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 2.22.5 recheck 3 (r3a-1): how long nothing is servable and the keeper idle before recovery's Reload item gives the
        /// shortage up (two of the keeper's make retries: a make attempt in between restarts it). Recovery bounds it by half
        /// its deadline (r4a-3).
        /// </summary>
        internal const double ShortageSettle = 2 * MakeRetry;

        /// <summary>2.22.5 recheck 2: a box of this kind is being made, or one we made waits in a fabricator.</summary>
        private static bool Coming(Kind kind)
        {
            if (running?.Recipe?.TargetItem is ItemPrefab target && kind.Takes(target)) { return true; }
            foreach (var box in made)
            {
                if (!box.Removed && box.ConditionPercentage >= FreshShare && kind.Takes(box)) { return true; }
            }
            return false;
        }

        /// <summary>The loader's first slot that is empty or below the gunners' low-ammo share (-1: none).</summary>
        private static int NeedySlot(ItemContainer loader)
        {
            for (int i = 0; i < loader.Capacity; i++)
            {
                var current = loader.Inventory.GetItemAt(i);
                if (current == null || current.ConditionPercentage < Gunnery.Settings.LowAmmo) { return i; }
            }
            return -1;
        }

        /// <summary>The full spare (as Swap takes it) nearest to <paramref name="bot"/> (any when null), not one another swap went for.</summary>
        private static Item Spare(Kind kind, ItemContainer loader, Character bot)
        {
            if (!Swapping(loader.Item) && TurretAmmo.HeldForRun(loader.Item)) { return null; }
            int slot = NeedySlot(loader);
            if (slot < 0) { return null; }
            var current = loader.Inventory.GetItemAt(slot);
            Item best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (var box in kind.Stored)
            {
                if (box.ConditionPercentage < FreshShare || !Fetchable(box, bot) || picked.ContainsValue(box) || PreciousRounds.Kept(loader, box)) { continue; }
                if (!(current == null ? loader.CanBeContained(box, slot) : loader.CanBeContained(box))) { continue; }
                float distance = bot == null ? 0f : Distance(bot, box);
                if (distance >= bestDistance && best != null) { continue; }
                best = box;
                bestDistance = distance;
            }
            return best;
        }

        /// <summary>One bot's cell: its nearest spare (the pickup), the walk there and on to the loader (the chart; APPROX: room to room).</summary>
        private static Appraisal AppraiseSwap(Character bot, Kind kind, ItemContainer loader)
        {
            if (!WorldState.IsAboard(bot, Submarine.MainSub)) { return Appraisal.Blocked("不在船上"); }
            // 2.22.2 review fix: the bot already on this swap appraises the box its grant reserved (Spare skips reserved boxes).
            var box = Reserved(bot, loader) ?? Spare(kind, loader, bot);
            if (box == null) { return Appraisal.Blocked("沒有可換的滿箱"); }
            if (box.IsOwnedBy(bot))
            {
                float carry = loader.Item.CurrentHull is Hull target ? HullChart.Seconds(bot, target) : float.NaN;
                if (float.IsNaN(carry) || float.IsInfinity(carry)) { return Appraisal.Blocked("走不到"); }
                return Priced(bot, null, loader, carry, box.ID);
            }
            float toBox = box.CurrentHull is Hull boxHull ? HullChart.Seconds(bot, boxHull) : float.NaN;
            float toLoader = box.CurrentHull is Hull from && loader.Item.CurrentHull is Hull to ? HullChart.Seconds(from, to) : float.NaN;
            if (float.IsNaN(toBox) || float.IsNaN(toLoader) || float.IsInfinity(toBox + toLoader)) { return Appraisal.Blocked("走不到"); }
            return Priced(bot, box.CurrentHull, loader, toBox + toLoader, box.ID);
        }

        /// <summary>
        /// 2.22.2 review (spec-3, §4.4): the swap's route risk (to the box, then to the loader; APPROX: both legs from where
        /// the bot is, HazardMap.Route) under the property cap of Upkeep work (risk on), as WreckSalvage prices its trips.
        /// </summary>
        private static Appraisal Priced(Character bot, Hull boxHull, ItemContainer loader, float seconds, int pickup)
        {
            var parts = loader.Item.CurrentHull is Hull target ? HazardMap.Route(bot, target.ID, Weights.Default.DefaultWork) : default;
            if (boxHull != null) { parts = Risk.Join(HazardMap.Route(bot, boxHull.ID, Weights.Default.DefaultWork), parts); }
            float risk = Risk.Combine(parts);
            if (!Risk.WithinCap(WorkClass.Upkeep, risk, 0f, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(seconds, false, risk, parts, 0f, 0f, pickup: pickup);
        }

        /// <summary>The box a live swap lease of <paramref name="bot"/> on this loader reserved (null: none).</summary>
        private static Item Reserved(Character bot, ItemContainer loader)
        {
            foreach (var pair in picked)
            {
                if (pair.Key.Bot == bot && pair.Key.Key.Target == loader.Item.ID && !pair.Value.Removed) { return pair.Value; }
            }
            return null;
        }

        /// <summary>The grant: the bot's spare, reserved now, carried into the loader by StockMove (the spent box taken out first, as Swap did).</summary>
        private static Actuation ActSwap(BoardLease lease, Kind kind, ItemContainer loader)
        {
            var bot = lease.Bot;
            var box = bot == null ? null : Spare(kind, loader, bot);
            int slot = NeedySlot(loader);
            if (box == null || slot < 0 || bot.AIController is not HumanAIController ai) { return null; }
            var spent = loader.Inventory.GetItemAt(slot);
            // 2.22.7 merge (NOTES-K3 §2): registered as a trip so it ranks (an actuated StockMove reports its own Priority field,
            // 0: below Idle, so the 2.22.2 swap never ran); refused by the executor's no-silent-replace rule: the lease is let go.
            var manager = ai.ObjectiveManager;
            var move = new AIObjectiveStockMove(bot, manager, box, loader) { RemoveExisting = spent == null ? null : (Func<Item, bool>)(it => it == spent) };
            if (!Executor.Trips.Add(manager, move, new TripInfo(GearKind.Stock, $"裝填{kind.Name}", Settings.Priority, Cond.Peace)) || !manager.Objectives.Contains(move)) { return null; }
            lease.Pickup = box.ID;
            picked[lease] = box;
            Log($"[CWP 彈藥庫存] {bot.Name}：{(spent == null ? $"把 {box.Name} 裝進{kind.Name}的空格" : $"把{kind.Name}裡剩 {spent.ConditionPercentage:0}% 的 {spent.Name} 換成 {box.ConditionPercentage:0}% 的")}（工作板）", Color.LightBlue);
            return new Actuation
            {
                Label = LoadItems,
                Make = (l, m) => move,
                Measure = l => box.IsOwnedBy(l.Bot) ? Percent - Distance(l.Bot, loader.Item) / Percent : -Distance(l.Bot, box) / Percent,
                Done = l => loader.Inventory.Contains(box),
                Abort = l => box.Removed ? $"{box.Name} 不見了" : box.GetRootInventoryOwner() is Character other && other != l.Bot ? $"{box.Name} 被別人拿走了" : null,
            };
        }

        /// <summary>Measure scale of the swap (distance in hundreds of units; holding the box counts a full step ahead).</summary>
        private const float Percent = 100f;

        /// <summary>A swap's lease ended: the box is free again, and the keeper's log says how it went (a failure's cooldown is the failure memory's).</summary>
        private static void SwapEnded(BoardLease lease, ItemContainer loader, LeaseEnd end, string why)
        {
            picked.TryGetValue(lease, out var box);
            picked.Remove(lease);
            if (box == null || lease.Bot == null) { return; }
            bool done = loader.Inventory.Contains(box);
            Log(done ? $"[CWP 彈藥庫存] {lease.Bot.Name}：{box.Name} 裝好了（工作板）" : $"[CWP 彈藥庫存] {lease.Bot.Name}：{box.Name} 沒裝成（{(string.IsNullOrEmpty(why) ? end.ToString() : why)}）",
                done ? Color.LightGreen : Color.Orange);
        }
    }
}
