using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Dispatch and follow one consented batch through the real machine and the recipient's inventory.</summary>
    internal static partial class StockTargets
    {
        /// <summary>Machines continue after a worker leaves. Report the wait without claiming a second worker.</summary>
        internal static void ProductionGoal(GoalView view)
        {
            var p = Mine.production;
            if (p.Pending is Batch waiting && InScope(waiting))
            {
                view.Add(GoalKind.Supply, waiting.Owner.ID, $"{waiting.Owner.Name} 的 {waiting.Product.Name}", "等待玩家核准", null, false);
            }
            ShowWishes(view, p);
            foreach (var batch in p.Active) { ShowBatch(view, batch); }
        }

        private static void ShowBatch(GoalView view, Batch q)
        {
            if (q.Owner.Removed || q.Fab.Item.Removed) { return; }
            string stage = q.Output != null && !q.Medical && !WorldState.IsAvailable(q.Owner) ? "已出料，等本人恢復行動" :
                q.Courier != null ? $"{q.Courier.Name} 代送中" : q.Output != null ? "已出料，待領取" : q.Run?.Started == true ? "製造中，待出料" :
                q.Maker == null ? "已核准，待接單" : $"{q.Maker.Name} 備料中";
            view.Add(GoalKind.Supply, q.Owner.ID, $"{q.Owner.Name} 的 {q.Product.Name}", stage, null, false);
        }

        private static bool CanCollect(Batch q)
        {
            var item = q.Output;
            if (item == null || item.Removed || item.GetRootInventoryOwner() is Character || item.ParentInventory?.Locked == true ||
                !WorldState.IsCrewSub(item.Submarine) || Fabrication.PlayerMade(item) || TakeGate.Judge(item) != PlayerFirstVerdict.Free ||
                q.Fab.Item.Removed || PlayerAt(q.Fab.Item) || item.IgnoreByAI(q.Owner)) { return false; }
            return q.Owner.Inventory.CanBePut(item, InvSlotType.Any) && !q.Owner.IsItemTakenBySomeoneElse(item) &&
                (!q.Ammunition || Weapons.IsUsableAmmoFor(item, q.Armament));
        }

        private static bool StillWanted(Batch q, bool collect) =>
            Mine.production.Active.Contains(q) && (collect == (q.Output != null)) &&
            (!collect && q.Run?.Started == true ? q.Work != null : GameClock.Now < q.Until && Current(q) && !q.Fab.Item.Removed);

        internal static bool RelayDue(bool equipment, bool posted, bool leased, double waited) =>
            equipment && posted && !leased && waited >= 15;

        private static bool AtPost(Character owner) => Leases.TetherOf(owner) != null ||
            (owner.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is AIObjectiveOperateItem;

        /// <summary>Keep the original reservation. A helper may take only that output from its actual machine.</summary>
        private static bool MayRelay(Batch q, Character helper, Item target)
        {
            if (!q.CanRelay || q.Output != target || target == null || target.Removed || !StillWanted(q, true) ||
                helper == q.Owner || !Aboard(helper) || AtPost(helper) || helper.Submarine != q.Owner.Submarine || q.Owner.CurrentHull == null ||
                (q.Courier == null && !AtPost(q.Owner)) ||
                (q.Courier != null && helper != q.Courier) || Outfit.ReservedBy(target) != q.Owner || Fabrication.PlayerMade(target) ||
                !q.Owner.Inventory.CanBePut(target, InvSlotType.Any) || TakeGate.Judge(target) != PlayerFirstVerdict.Free) { return false; }
            if (target.GetRootInventoryOwner() is Character holder) { return holder == helper && q.Courier == helper; }
            return target.ParentInventory == q.Fab.OutputContainer.Inventory && !target.ParentInventory.Locked && !PlayerAt(q.Fab.Item) &&
                !target.IgnoreByAI(helper) && !helper.IsItemTakenBySomeoneElse(target) && helper.Inventory.CanBePut(target, InvSlotType.Any);
        }

        private static Actuation RelayBatch(Batch q, Character helper)
        {
            var target = q.Output;
            if (!MayRelay(q, helper, target) || helper.AIController is not HumanAIController ai ||
                !TakeGate.May(target, helper, Audit.Mechanism.Stock)) { return null; }
            bool Wanted() => q.Courier == helper && MayRelay(q, helper, target);
            var run = new AIObjectiveHandOver(helper, ai.ObjectiveManager, target, q.Owner, Fixes.HomeJobPriority.Value, stillWanted: Wanted);
            var trip = new TripInfo(GearKind.Carry, $"代送{target.Name}給{q.Owner.Name}", Fixes.HomeJobPriority.Value, Cond.Peace);
            var act = BoardJobs.Carry(helper, run, trip, _ => target.GetRootInventoryOwner() != q.Owner && !Wanted() ? "代送條件改變" : null);
            if (act != null)
            {
                q.Courier = helper;
                Journal.Note(Tag, $"{helper.Name} 代送 {target.Name} #{target.ID} 給在崗的 {q.Owner.Name}");
            }
            return act;
        }

        private static Appraisal ProductionTrip(Batch q, Character bot, bool collect)
        {
            if (!StillWanted(q, collect)) { return Appraisal.Blocked("請製已失效"); }
            if (collect)
            {
                if (bot != q.Owner && MayRelay(q, bot, q.Output))
                {
                    if (q.Output.GetRootInventoryOwner() != bot)
                    {
                        var pickup = BoardJobs.ChoreAppraisal(bot, q.Fab.Item.CurrentHull, 2f, WorkClass.Support);
                        if (!pickup.Feasible) { return pickup; }
                    }
                    return BoardJobs.ChoreAppraisal(bot, q.Owner.CurrentHull, 4f, WorkClass.Support, q.Output.ID);
                }
                if (bot != q.Owner || (q.CanRelay && AtPost(bot)) || !CanCollect(q)) { return Appraisal.Blocked("等本人領取"); }
                return BoardJobs.ChoreAppraisal(bot, q.Output.CurrentHull ?? q.Fab.Item.CurrentHull, 2f, WorkClass.Support, q.Output.ID);
            }
            if (bot == q.Previous && GameClock.Now < q.RetryAt + 8) { return Appraisal.Blocked("優先交接"); }
            if (q.Maker != null && q.Maker != bot) { return Appraisal.Blocked("已有製作者"); }
            if (!Eligible(q, bot)) { return Appraisal.Blocked("技能、品質或配方限制"); }
            return BoardJobs.ChoreAppraisal(bot, q.Fab.Item.CurrentHull, q.Fab.GetRequiredTime(q.Recipe, bot), WorkClass.Support);
        }

        internal static void PublishProduction(double now)
        {
            var active = Mine.production.Active;
            if (active.Count == 0 || !BoardJobs.Wave2) { return; }
            foreach (var batch in active.ToArray()) { PublishBatch(batch, now); }
        }

        private static void PublishBatch(Batch q, double now)
        {
            bool collect = q.Output != null;
            if (now < q.RetryAt || (collect && q.Medical)) { return; }
            if (!StillWanted(q, collect)) { return; }
            if (collect && !q.CanRelay && !q.Medical && !q.Ammunition && q.Recipe.Amount == 1 &&
                RelayDue(ItemCatalog.Of(q.Product) is ItemFacts f && !f.IsMedicine && !f.TurretAmmo && f.AmmoFor.Count == 0,
                    AtPost(q.Owner), q.Work != null && Leases.Holder(q.Work.Offer.Key) != null, now - q.ReadyAt))
            {
                q.CanRelay = true;
                q.Work = null;
            }
            if (q.Work == null)
            {
                var source = collect ? ErrandSource.CrewCollect : ErrandSource.CrewMake;
                string role = collect ? "領取" : "請製";
                q.Work = new BoardJob
                {
                    Group = Tag,
                    Offer = BoardJobs.ChoreOffer(q.Owner.ID, (int)source, $"{q.Owner.Name} {role} {q.Product.Name}", Audit.Mechanism.Stock,
                        q.Medical ? 40f : 30f, WorkClass.Support, q.Fab.Item.CurrentHull, pinnedTo: collect && !q.CanRelay ? q.Owner.ID : 0),
                    Wanted = () => StillWanted(q, collect),
                    Appraise = (bot, offer) => ProductionTrip(q, bot, collect),
                    ActFor = bot => !collect ? BeginBatch(q, bot) : bot == q.Owner ? CollectBatch(q, bot) : RelayBatch(q, bot),
                    Closed = (bot, end, why) => CloseBatch(q, bot, collect, end, why)
                };
            }
            BoardJobs.Publish(q.Work);
        }

        private static Actuation BeginBatch(Batch q, Character bot)
        {
            if (q.Run != null || !StillWanted(q, false) || bot.AIController is not HumanAIController ai || !Eligible(q, bot)) { return null; }
            if (!Unchanged(q, out var limits, bot)) { return null; }
            var items = PartsFor(q, bot, limits);
            if (items == null) { return null; }
            if (items.Any(i => i.GetRootInventoryOwner() != bot && !TakeGate.May(i, bot, Audit.Mechanism.Stock))) { return null; }
            AIObjectiveFabricate run = null;
            run = new AIObjectiveFabricate(bot, ai.ObjectiveManager, q.Fab, q.Recipe, items)
            {
                AuthorizeStart = () => q.Run == run && StillWanted(q, false) && Eligible(q, bot) && AtMachine(q, bot, items)
            };
            var trip = new TripInfo(GearKind.Craft, $"替{q.Owner.Name}做{q.Product.Name}", Fixes.HomeJobPriority.Value, Cond.Peace);
            var act = BoardJobs.Carry(bot, run, trip, abort: lease => !run.Started &&
                (q.Run != run || !StillWanted(q, false) || !Eligible(q, bot) || PlayerAt(q.Fab.Item)) ? "製作條件改變" : null);
            if (act == null) { return null; }
            q.Run = run;
            q.Pledged = items;
            q.Maker = bot;
            Journal.Note(Tag, $"{bot.Name} 接下 {q.Owner.Name} 的 {q.Product.Name}，去 {q.Fab.Item.Name} 製作");
            Speech.Say(bot, Talk.Report, Topic.Work, Lines.Get("order.start", "[who] 申請的 [item] 我來做。",
                ("who", q.Owner.Name), ("item", q.Product.Name.Value)), "cwporderstart", 10f);
            return act;
        }

        private static Actuation CollectBatch(Batch q, Character bot)
        {
            if (bot != q.Owner || (q.CanRelay && AtPost(bot)) || !StillWanted(q, true) || !CanCollect(q) || bot.AIController is not HumanAIController ai ||
                !TakeGate.May(q.Output, bot, Audit.Mechanism.Stock)) { return null; }
            var target = q.Output;
            var get = new AIObjectiveGetItem(bot, target, ai.ObjectiveManager, equip: false)
            {
                MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false, AllowToFindDivingGear = false
            };
            return BoardJobs.Carry(bot, get, new TripInfo(GearKind.Carry, $"領取{q.Product.Name}", Fixes.HomeJobPriority.Value, Cond.Peace),
                abort: lease => target.GetRootInventoryOwner() != bot && (q.Output != target || !StillWanted(q, true) || !CanCollect(q)) ? "暫停領取" : null);
        }

        private static void CloseBatch(Batch q, Character bot, bool collect, EndCause end, string why)
        {
            if (collect && bot == q.Courier && q.Output?.GetRootInventoryOwner() != bot) { q.Courier = null; }
            if (!Mine.production.Active.Contains(q) || collect || q.Output != null || q.Maker != bot) { return; }
            if (q.Run?.Started == true)
            {
                q.Work = null;
                TrackStart(q);
                return;
            }
            if (q.Maker != null)
            {
                Journal.Note(Tag, $"{q.Maker.Name} 沒有開工，{q.Run?.Failure ?? why}");
                bool retry = RetryPickup(q.Run?.FailedPickup != null, q.Unreachable.Count, end);
                if (!retry && !Reassign(q.Run?.Failure, end)) { q.Until = 0; return; }
                if (retry) { q.Unreachable.Add(q.Run.FailedPickup); }
                q.Previous = q.Maker;
                q.Run = null;
                q.Work = null;
                q.Maker = null;
                q.RetryAt = GameClock.Now + 2;
            }
        }

        internal static bool RetryPickup(bool failedPickup, int denied, EndCause end) =>
            failedPickup && denied < 2 && end != EndCause.Refused && end != EndCause.Ordered;

        internal static bool Reassign(string failure, EndCause end) =>
            failure == null && end != EndCause.Refused && end != EndCause.Failed;

        private static void TrackStart(Batch q)
        {
            if (q.Launched) { return; }
            q.Launched = true;
            StockLedger.NoteMaterials(q.Run);
            q.Until = GameClock.Now + 120 + 1.5 * q.Fab.GetRequiredTime(q.Recipe, q.Maker);
        }

        internal static bool MatchesOutput(bool started, bool consumed, bool sameMachine, bool sameMaker, bool sameProduct, bool live) =>
            started && !consumed && sameMachine && sameMaker && sameProduct && live;

        /// <summary>Vanilla calls this for each real output. Count each distinct dose once.</summary>
        internal static bool CrewMade(Fabricator fab, Item item, Character user)
        {
            var active = Mine.production.Active;
            if (active.Count == 0) { return false; }
            var q = active.FirstOrDefault(b => b.Fab == fab);
            if (q == null) { return false; }
            bool consumed = q.Medical || q.Ammunition ? ReceiptComplete(q.Recipe.Amount, q.Outputs.Count) : q.Output != null;
            if (!MatchesOutput(q.Run?.Started == true, consumed, q.Fab == fab, q.Maker == user,
                q.Product == item.Prefab, GameClock.Now < q.Until && q.Version == Config.Version && OnShip(q.Owner))) { return false; }
            if (active.Any(a => a.Output == item || a.Outputs.Contains(item))) { return false; }
            TrackStart(q);
            q.Outputs.Add(item);
            q.Output ??= item;
            q.ReadyAt = GameClock.Now;
            q.Until = GameClock.Now + 150;
            q.Work = null;
            Journal.Note(Tag, $"{user.Name} 做好 {item.Name} #{item.ID}，品質 {item.Quality}");
            if (q.Medical)
            {
                MedicalCrafting.PortMade(fab, item);
                return true;
            }
            Outfit.Reserve(item, q.Owner, 150);
            if (q.Output != item) { return true; }
            Speech.Say(user, Talk.Report, Topic.Work, Lines.Get("order.ready", "[who]，你的 [item] 做好了，在 [machine]。",
                ("who", q.Owner.Name), ("item", item.Name), ("machine", fab.Item.Name)), "cwporderready", 5f);
            return true;
        }

        private static void FollowProduction(Production p, double now)
        {
            if (p.Active.Count == 0) { return; }
            foreach (var batch in p.Active.ToArray()) { FollowBatch(p, batch, now); }
        }

        internal static bool ReceiptComplete(int amount, int received) => received >= Math.Max(1, amount);

        /// <summary>Observe only actual outputs in a crew medic's inventory. A later use does not undo a receipt.</summary>
        internal static void ObserveMedicine()
        {
            foreach (var q in Mine.production.Active)
            {
                if (!q.Medical) { continue; }
                foreach (var dose in q.Outputs)
                {
                    if (!dose.Removed && !q.Received.Contains(dose) && dose.GetRootInventoryOwner() is Character medic &&
                        medic.IsMedic && Config.IsManagedBot(medic) && MedicalKnowledge.InStock(dose)) { q.Received.Add(dose); }
                }
            }
        }

        /// <summary>Finished doses still waiting for a medic. Never ask for a second manufacturing trip.</summary>
        internal static bool AwaitingMedicine => Mine.production.Active.Any(q => q.Medical && q.Output != null);

        internal static bool SameDelivery(Item first, Item next) =>
            Mine.production.Active.All(q => !q.Medical || q.Outputs.Contains(first) == q.Outputs.Contains(next));

        /// <summary>Only work already in the machine survives the owner's temporary inability to act. Collection still needs a fit owner.</summary>
        internal static bool KeepOrder(bool onShip, bool available, bool started) => onShip && (available || started);

        /// <summary>Receipt still counts when the player or another duty has claimed the same garment since fabrication started.</summary>
        internal static bool MayWearReceipt(bool applicable, bool sameItem, bool given, bool reserved) =>
            applicable && sameItem && !given && !reserved;

        private static bool WearStillWanted(Batch q, WearEntry wear)
        {
            var owner = q.Owner;
            if (!Current(q) || Ownership.Dressed(owner) || CombatGear.Holds(owner, wear.Slot) || !Pockets.Accessible(owner, q.Output)) { return false; }
            var worn = Loadout.WornItem(owner, wear);
            return MayWearReceipt(WorldState.Holds(wear.When), worn == q.Old, Tidy.IsGiven(worn, owner),
                worn != null && Pockets.ReservedForDuty(owner, worn)) && Improves(wear, worn, q.Output.Prefab, q.Output.Quality, owner);
        }

        private static void FollowBatch(Production p, Batch q, double now)
        {
            bool available = WorldState.IsAvailable(q.Owner);
            bool stop = now >= q.Until || !KeepOrder(OnShip(q.Owner), available, q.Run?.Started == true) ||
                q.Fab.Item.Removed || q.Version != Config.Version || !BoardJobs.Wave2;
            if (q.Medical && q.Output != null)
            {
                ObserveMedicine();
                if (ReceiptComplete(q.Recipe.Amount, q.Received.Count))
                {
                    p.Active.Remove(q);
                    Journal.Note(Tag, $"{q.Product.Name} 備藥已領取 {q.Received.Count}/{q.Recipe.Amount}");
                    Report(q.Maker, Lines.Get("order.prepared", "[item] 做好了，已補進出航備藥。", ("item", q.Product.Name.Value)));
                    return;
                }
                stop |= q.Outputs.Any(i => i.Removed && !q.Received.Contains(i));
            }
            else if (q.Ammunition && q.Output != null)
            {
                foreach (var item in q.Outputs)
                {
                    if (q.Received.Contains(item)) { continue; }
                    if (item.Removed) { stop = true; continue; }
                    if (item.GetRootInventoryOwner() is not Character holder) { continue; }
                    if (holder != q.Owner) { stop = true; continue; }
                    if (Weapons.IsUsableAmmoFor(item, q.Armament))
                    {
                        q.Received.Add(item);
                        Outfit.Unreserve(item, q.Owner);
                    }
                }
                if (ReceiptComplete(q.Recipe.Amount, q.Received.Count))
                {
                    p.Active.Remove(q);
                    Journal.Note(Tag, $"{q.Owner.Name} 已領取 {q.Product.Name} {q.Received.Count}/{q.Recipe.Amount}");
                    Report(q.Owner, Lines.Get("order.got", "我領到 [item] 了，謝謝。", ("item", q.Product.Name.Value)));
                    if (q.Gun == null) { PrepareLongGun(p, q, now); }
                    p.NextArmory = now + 5;
                    return;
                }
                if (q.Received.Contains(q.Output) && q.Outputs.FirstOrDefault(i => !q.Received.Contains(i)) is Item next)
                {
                    q.Output = next;
                }
                stop |= !GearOn || !Armory.Settings.Enabled;
            }
            else if (q.Output != null)
            {
                if (!q.Output.Removed && q.Output.GetRootInventoryOwner() == q.Owner)
                {
                    Outfit.Unreserve(q.Output, q.Owner);
                    p.Active.Remove(q);
                    if (!stop && available && q.Entry is WearEntry wear && q.Owner.AIController is HumanAIController ai && wear.FitsSlot(q.Output) &&
                        WearStillWanted(q, wear))
                    {
                        ai.TakeItem(q.Output, q.Owner.Inventory, equip: true, wear: true, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: false);
                    }
                    Journal.Note(Tag, $"{q.Owner.Name} 領到 {q.Output.Name} #{q.Output.ID}");
                    Report(q.Owner, Lines.Get("order.got", "我領到 [item] 了，謝謝。", ("item", q.Product.Name.Value)));
                    return;
                }
                stop |= q.Output.Removed || (q.Output.GetRootInventoryOwner() is Character holder &&
                    (holder != q.Courier || !Config.IsManagedBot(holder))) || !GearOn || (q.Armament != null && !Armory.Settings.Enabled);
            }
            else if (q.Run?.Started == true)
            {
                TrackStart(q);
                if (q.Fab.fabricatedItem != q.Recipe)
                {
                    if (q.IdleSince == 0) { q.IdleSince = now; }
                    stop |= now - q.IdleSince > 2 || q.Fab.fabricatedItem != null;
                }
            }
            else if (!stop) { stop = !InScope(q) || (q.Entry != null && !ReviewWish(q, now)); }
            if (!stop) { return; }
            p.Active.Remove(q);
            if (!q.Medical) { foreach (var output in q.Outputs) { Outfit.Unreserve(output, q.Owner); } }
            if (q.Work != null) { BoardJobs.Withdraw(q.Work.Offer.Key, "請製取消或逾時"); }
            Journal.Note(Tag, $"{q.Owner.Name} 的 {q.Product.Name} 請製結束，未確認交付");
            if (q.Run?.Started != true) { Report(q.Owner, Lines.Get("order.changed", "[item] 的需求或製作條件有變，這次先不做。", ("item", q.Product.Name.Value))); }
        }
    }
}
