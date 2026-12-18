using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3: changing back (WORN → RESTORE_DUE → RESTORING → IDLE, RETURNING, HANDED_OVER; DISPLACED). Due when it has been
    /// quiet for Q (restoreafter, never before the armory's weapon return; flapquiet after a flap), nothing triggers, and
    /// the bot is able, at home, unordered, in a safe room and not in diving gear. Armour that fits for peace and is worth
    /// about as much as the everyday garment stays on (OUTFIT_KEEPS → the everyday swaps decide). Otherwise, one step a trip:
    /// R-a the everyday garment back on at its cabinet (the armour goes where it was); R-b the armour off into its home
    /// (Storage.HomeFor, else where it came from), then the everyday from the backpack; R-c the everyday back on into an
    /// empty slot; RETURNING the armour carried home from wherever it ended. Three failed steps hand it over (armour the
    /// everyday swaps can't see: put off and tried again, CombatGear.Carry.cs). Never reads the combatgear switch (IB5).
    /// </summary>
    internal static partial class CombatGear
    {
        /// <summary>A step of the change back.</summary>
        private enum RestoreStep { None, Ra, Rb, Rc }

        /// <summary>The step each record's trip does (for its outcome).</summary>
        private static readonly System.Collections.Generic.Dictionary<GearRecord, RestoreStep> steps = new System.Collections.Generic.Dictionary<GearRecord, RestoreStep>();

        /// <summary>WORN / RESTORE_DUE: a trigger keeps it on; the gate makes it due; OUTFIT_KEEPS hands it over; a free trip slot starts the change back.</summary>
        private static void StepWorn(GearRecord r, double now)
        {
            // Boarded counts as a fight here too (an intruder seen, not yet known inside): the quiet starts over (review).
            if (Triggered || WorldState.Boarded)
            {
                if (r.State == GearState.RestoreDue)
                {
                    Enter(r, GearState.Worn, now);
                    r.DueAt = double.NaN;
                    Note(r, "又開戰，護甲留著", now);
                }
                r.Waiting = "還在打";
                return;
            }
            r.Waiting = Gate(r, now);
            if (r.Waiting != null) { return; }
            if (double.IsNaN(r.DueAt)) { r.DueAt = now; }
            if (r.State == GearState.Worn)
            {
                Enter(r, GearState.RestoreDue, now);
                if (Outfit.KeepsInPeace(r.Bot, r.Armour, EverydayAvailable(r) ? r.Everyday : null, out string keep))
                {
                    HandOver(r, $"平時也合適：{keep}", now);
                    return;
                }
            }
            BeginRestore(r, now);
        }

        /// <summary>DISPLACED: gone from the bot (taken, removed) ends it; otherwise the change back once the gate allows (the suit stowed).</summary>
        private static void StepDisplaced(GearRecord r, double now)
        {
            var armour = r.Armour;
            if (armour == null || armour.Removed || armour.GetRootInventoryOwner() is Character other && other != r.Bot)
            {
                Count("移位：被拿走／不見了");
                Note(r, $"護甲{(armour == null || armour.Removed ? "不見了" : $"在 {((Character)armour.GetRootInventoryOwner()).Name} 身上")}：紀錄結束（被拿走／不見了）", now);
                End(r, GearState.Dropped, now);
                return;
            }
            if (Triggered || WorldState.Boarded)
            {
                r.DueAt = double.NaN;
                r.Waiting = "還在打";
                return;
            }
            r.Waiting = Gate(r, now);
            if (r.Waiting != null) { return; }
            if (double.IsNaN(r.DueAt)) { r.DueAt = now; }
            BeginRestore(r, now);
        }

        /// <summary>
        /// Why the change back must wait (null: it may go now): the fight over (review fix 2: not in combat, no hostile craft
        /// docked or near), quiet, no trigger, the bot able, at home, unordered, a safe room, no diving gear on, no everyday trip
        /// of Outfit's under way.
        /// </summary>
        internal static string Gate(GearRecord r, double now)
        {
            var bot = r.Bot;
            if (Lingering != null) { return Lingering; }
            float q = QuietNeeded(bot);
            double quiet = QuietFor(now);
            if (quiet < q) { return $"安靜 {Math.Max(0, quiet):0}/{q:0} 秒"; }
            if (WorldState.Boarded || Triggered) { return "還有敵人"; }
            if (!WorldState.IsAble(bot) || bot.IsIncapacitated) { return "倒下"; }
            if (!Inside(bot)) { return "不在船上"; }
            if (Escort.HasOrdersBesidesFight(ManagerOf(bot))) { return "有玩家命令"; }
            if (RoomDanger(bot, bot.CurrentHull, bot.WorldPosition) is string danger) { return $"房間危險（{danger}）"; }
            if (DivingGear.WornDivingGear(bot, out _) != null || DivingGear.IsDivingGear(bot.Inventory?.GetItemInLimbSlot(r.Slot))) { return "穿著潛水裝"; }
            if (Outfit.HasTrip(bot)) { return "平時換裝進行中"; }
            return null;
        }

        /// <summary>The next step of the change back, by what is on the bot now; or the end when nothing is left to do.</summary>
        private static void BeginRestore(GearRecord r, double now)
        {
            var bot = r.Bot;
            var manager = ManagerOf(bot);
            if (manager == null) { return; }
            if (now < r.RetryAt)
            {
                r.Waiting = r.RetryWhy;
                return;
            }
            if (Executor.Trips.Active(manager, out var busy) != null)
            {
                r.Waiting = $"等手上的差事（{busy.Describe()}）";
                return;
            }
            var inSlot = bot.Inventory.GetItemInLimbSlot(r.Slot);
            AIObjectiveChangeClothes trip = null;
            RestoreStep step = RestoreStep.None;
            string label = null;
            if (inSlot == r.Armour)
            {
                // R-a only the first time: a cabinet that wouldn't take the armour back is avoided by R-b afterwards.
                if (r.Fails == 0 && EverydayAvailable(r) && r.EverydayAt != null && r.Everyday.GetRootInventoryOwner() is not Character && (r.Everyday.ParentInventory as ItemInventory)?.Container == r.EverydayAt)
                {
                    trip = new AIObjectiveChangeClothes(bot, manager, r.Everyday, r.Slot) { Purpose = ClothesPurpose.Restore };
                    step = RestoreStep.Ra;
                    label = $"戰備：換回{r.Everyday.Name}";
                }
                else if (HomeOf(r) is ItemContainer home)
                {
                    var thenWear = EverydayAvailable(r) && r.Everyday.GetRootInventoryOwner() == bot ? r.Everyday : null;
                    trip = new AIObjectiveChangeClothes(bot, manager, r.Armour, r.Slot, home, thenWear) { Purpose = ClothesPurpose.Restore };
                    step = RestoreStep.Rb;
                    r.Home = home;
                    label = $"戰備：{r.Armour.Name}放回{home.Item.Name}";
                }
                else
                {
                    HandOver(r, $"沒有櫃子放 {r.Armour.Name}（{Storage.HomeReason(r.Armour)}）", now);
                    return;
                }
            }
            else if (inSlot == null && EverydayAvailable(r))
            {
                // From its cabinet, or from the backpack in place (Outfit's carried swap, no walk).
                trip = new AIObjectiveChangeClothes(bot, manager, r.Everyday, r.Slot) { Purpose = ClothesPurpose.Restore };
                step = RestoreStep.Rc;
                label = $"戰備：穿回{r.Everyday.Name}";
            }
            else if (!ArmourHome(r))
            {
                StartReturn(r, now);
                return;
            }
            else
            {
                Finish(r, now);
                return;
            }
            trip.Abort = () => Triggered ? "又開戰" : null;
            trip.Done = o => OnRestored(r, o);
            r.Trip = trip;
            steps[r] = step;
            var site = bot.CurrentHull;
            RosterSweep.Claim(bot, Source, r.Armour.ID, label, "戰備換裝", WorkClass.Upkeep, site, trip,
                held: () => records.TryGetValue((bot, r.Slot), out var live) && live == r && r.State == GearState.Restoring && r.Trip == trip,
                lapse: () => { });
            Executor.Trips.Add(manager, trip, new TripInfo(Kind, label, Armory.Settings.ReturnPriority, Cond.NotBoarded));
            Enter(r, GearState.Restoring, now);
            Note(r, $"{label}（{StepWords(step)}）", now);
        }

        /// <summary>
        /// RESTORING: the step under way (a trigger stops it), or its outcome (no progress and not called away: a fail; three
        /// hand it over; nothing left to do: finished at once), then the next step once the gate allows; a trigger meanwhile
        /// keeps the record (WORN if the armour is still on).
        /// </summary>
        private static void StepRestoring(GearRecord r, double now)
        {
            var manager = ManagerOf(r.Bot);
            var trip = r.Trip;
            if (trip != null && manager != null && manager.Objectives.Contains(trip))
            {
                if (Triggered)
                {
                    DropTrip(r, TripEnd.Preempted, "又開戰");
                    r.DueAt = double.NaN;
                    Note(r, "換回途中又開戰：停下", now);
                }
                else if (WorldState.Boarded) { r.DueAt = double.NaN; }
                return;
            }
            if (trip != null)
            {
                steps.TryGetValue(r, out var step);
                var ending = manager != null ? Executor.Trips.EndOf(trip, manager) : null;
                r.Trip = null;
                // A fight or a diving suit stopping the step is no failure of the change back (review).
                bool interrupted = ending?.Interrupted == true || trip.Failure is "又開戰" or AIObjectiveChangeClothes.DiveWorn;
                if (!Progressed(r, step) && !interrupted)
                {
                    r.Fails++;
                    Note(r, $"換回沒成（{trip.Failure ?? ending?.Describe() ?? "不明"}；第 {r.Fails} 次）", now);
                    if (r.Fails >= 3)
                    {
                        Audit.Note("戰備", Mechanism, $"gear-restore-{r.Bot.ID}-{r.Slot}", $"{r.Bot.Name} 換不回來：{r.Armour?.Name}（三次失敗）");
                        HandOver(r, "換不回來", now);
                        return;
                    }
                }
            }
            bool on = r.Bot.Inventory?.GetItemInLimbSlot(r.Slot) == r.Armour;
            // Review fix 2: a step that finished the change back ends it now, before the trigger and the gate (else it sat in
            // RESTORING with nothing left to do, blocked the everyday swaps, raised a false overdue, and a fight in that gap
            // ended it as "換回到一半又開戰" without the flap guard). The gate stands only before a new trip.
            if (!on && Done(r))
            {
                Finish(r, now);
                return;
            }
            if (Triggered)
            {
                r.DueAt = double.NaN;
                r.Waiting = "還在打";
                if (on)
                {
                    Enter(r, GearState.Worn, now);
                    return;
                }
                // The armour is already off: the slot is free for the new fight (its everyday swap decides afterwards).
                Count("換回到一半又開戰");
                Note(r, "換回到一半又開戰：紀錄結束，這格留給下一場", now);
                Outfit.ClearChanged(r.Bot, r.Slot);
                End(r, GearState.Idle, now);
                return;
            }
            if (WorldState.Boarded) { r.DueAt = double.NaN; }
            r.Waiting = Gate(r, now);
            if (r.Waiting != null) { return; }
            if (double.IsNaN(r.DueAt)) { r.DueAt = now; }
            BeginRestore(r, now);
        }

        /// <summary>Nothing is left to change back: the armour is off and in a cabinet, and the slot isn't waiting for the everyday garment.</summary>
        private static bool Done(GearRecord r)
        {
            var inSlot = r.Bot.Inventory?.GetItemInLimbSlot(r.Slot);
            return inSlot != r.Armour && !(inSlot == null && EverydayAvailable(r)) && ArmourHome(r);
        }

        /// <summary>The step did what it was for.</summary>
        private static bool Progressed(GearRecord r, RestoreStep step)
        {
            var inSlot = r.Bot.Inventory?.GetItemInLimbSlot(r.Slot);
            return step switch
            {
                RestoreStep.Ra or RestoreStep.Rb => inSlot != r.Armour,
                RestoreStep.Rc => inSlot != null && inSlot == r.Everyday,
                _ => true
            };
        }

        /// <summary>A step went through (in its frame): logged; the next one comes at the record's next second.</summary>
        private static void OnRestored(GearRecord r, AIObjectiveChangeClothes trip)
        {
            Emit(GearEventKind.Step, r, null, trip.Into != null ? $"{trip.Target?.Name} → {trip.Into.Item?.Name}" : $"{trip.Old?.Name ?? "（空）"} → {trip.Target?.Name}");
        }

        /// <summary>The everyday garment is still there to wear (not removed, not on someone else).</summary>
        private static bool EverydayAvailable(GearRecord r) =>
            r.Everyday != null && !r.Everyday.Removed && !(r.Everyday.GetRootInventoryOwner() is Character holder && holder != r.Bot);

        /// <summary>Where the armour belongs: its home by the storage plan, else the cabinet it came from (if it is ours to store in and has room).</summary>
        private static ItemContainer HomeOf(GearRecord r)
        {
            var home = Storage.HomeFor(r.Armour, r.Bot);
            if (home != null) { return home; }
            var origin = r.Origin;
            return origin?.Item != null && !origin.Item.Removed && HomeScope.MayStore(r.Armour, origin.Item) && origin.Inventory.CanBePut(r.Armour) ? origin : null;
        }

        /// <summary>The armour is in a cabinet (not on anyone, not loose): its home, where it came from, or where the everyday garment was.</summary>
        private static bool ArmourHome(GearRecord r)
        {
            var a = r.Armour;
            if (a == null || a.Removed || a.GetRootInventoryOwner() is Character) { return false; }
            var box = (a.ParentInventory as ItemInventory)?.Container;
            // r.Home: the cabinet R-b or the return chose (HomeFor may answer another one once the armour is in it).
            return box != null && (box == r.Origin || box == r.EverydayAt || box == r.Home || box == Storage.HomeFor(a, r.Bot));
        }

        /// <summary>RETURNING: the armour is carried home from where it ended (the floor, the backpack); nowhere to go: left for tidying.</summary>
        private static void StartReturn(GearRecord r, double now)
        {
            var bot = r.Bot;
            var armour = r.Armour;
            var manager = ManagerOf(bot);
            if (armour == null || armour.Removed || armour.GetRootInventoryOwner() is Character other && other != bot)
            {
                Note(r, "護甲被拿走／不見了：紀錄結束", now);
                End(r, GearState.Dropped, now);
                return;
            }
            var home = HomeOf(r);
            if (home == null || manager == null)
            {
                Note(r, $"{armour.Name} 沒有櫃子可放（{Storage.HomeReason(armour)}）→ 先放著，之後收納再收", now);
                Finish(r, now, returned: false);
                return;
            }
            var objective = new AIObjectiveContainItem(bot, armour, home, manager) { RemoveEmpty = false, AllowToFindDivingGear = false };
            r.Return = objective;
            r.Home = home;
            Executor.Trips.Add(manager, objective, new TripInfo(Kind, $"戰備：{armour.Name}→{home.Item.Name}", Armory.Settings.ReturnPriority, Cond.NotBoarded));
            Func<bool> held = () => records.TryGetValue((bot, r.Slot), out var live) && live == r && r.State == GearState.Returning && r.Return == objective;
            CarryLedger.Claim(bot, armour, "戰備換裝", "換下的護甲送回櫃子", held);
            // Scenario gaps (SPEC 3 Interplay "Board"): the return trip holds an errand lease like the fetch and the change back.
            RosterSweep.Claim(bot, Source, armour.ID, $"戰備：{armour.Name}送回{home.Item.Name}", "戰備換裝", WorkClass.Upkeep, home.Item.CurrentHull, objective, held, lapse: () => { });
            Enter(r, GearState.Returning, now);
            Note(r, $"把 {armour.Name} 送回 {home.Item.Name}", now);
        }

        /// <summary>RETURNING's second: a trigger abandons it (the armour stays at hand), its end finishes the record either way.</summary>
        private static void StepReturning(GearRecord r, double now)
        {
            var manager = ManagerOf(r.Bot);
            if (Triggered)
            {
                // Review fix 1: not a change back (no "fight's over" line as the next fight starts, no count, no flap stamp).
                Count("送回途中又開戰");
                Note(r, "又開戰：護甲先放身邊，紀錄結束（不算換回）", now);
                End(r, GearState.Idle, now);
                return;
            }
            if (r.Return != null && manager != null && manager.Objectives.Contains(r.Return)) { return; }
            r.Return = null;
            bool home = ArmourHome(r);
            if (!home) { Note(r, $"{r.Armour?.Name} 沒送回去 → 先放著，之後收納再收", now); }
            Finish(r, now, returned: home);
        }

        /// <summary>The change back is done: logged, counted, said; the slot holds (Outfit's changed time), the flap guard starts.</summary>
        private static void Finish(GearRecord r, double now, bool returned = true)
        {
            var bot = r.Bot;
            bool lost = r.Everyday != null && !EverydayAvailable(r);
            Outfit.MarkChanged(bot, r.Slot, now);
            restored[bot] = (now, false);
            // Feature C (IC3, D4): a worn-out armour is reported once per item and round; no repair errand.
            Outfit.ReportWornOut(bot, r.Armour);
            if (lost)
            {
                HandOver(r, "平時的衣服不見了", now);
                return;
            }
            Emit(GearEventKind.Restored, r, null, null);
            Count("換回");
            counts.Restored++;
            Note(r, $"換回{(r.Everyday != null ? $" {r.Everyday.Name}" : "")}，{r.Armour?.Name}{(returned ? "放回櫃子" : "先放著")}", now);
            SayOnce(bot, "gear.restore", "打完了，[item]放回去。", r.Armour?.Name);
            End(r, GearState.Idle, now);
        }

        /// <summary>
        /// HANDED_OVER: the everyday swaps decide from now on (the slot's changed time cleared). Never for armour still on
        /// that the everyday swaps can't see (review fix 1: it stayed on for good): the change back is put off instead.
        /// </summary>
        private static void HandOver(GearRecord r, string why, double now)
        {
            if (Unseen(r))
            {
                Postpone(r, why, now);
                return;
            }
            Outfit.ClearChanged(r.Bot, r.Slot);
            Count($"交給平時換裝：{why.Split('：', '（')[0]}");
            counts.HandedOver++;
            Note(r, $"交給平時換裝（{why}）", now);
            End(r, GearState.HandedOver, now);
        }

        /// <summary>The armour left the slot by something else: DISPLACED, with where it is and what is in the slot now (within a second, IB12).</summary>
        private static bool CheckDisplaced(GearRecord r, double now)
        {
            var inSlot = r.Bot.Inventory?.GetItemInLimbSlot(r.Slot);
            if (inSlot == r.Armour) { return false; }
            string where = Where(r.Armour, r.Bot);
            string by = DisplacedBy(r, inSlot, now);
            r.Displaced = $"{where}；格子裡：{inSlot?.Name ?? "空"}；{by}";
            Enter(r, GearState.Displaced, now);
            Count($"移位：{where}");
            counts.Displaced++;
            Emit(GearEventKind.Displaced, r, null, DivingGear.IsDivingGear(inSlot) ? null : $"{inSlot?.Name ?? "空"}；{by}");
            Note(r, $"護甲離開格子（{r.Displaced}）", now);
            return true;
        }
    }
}
