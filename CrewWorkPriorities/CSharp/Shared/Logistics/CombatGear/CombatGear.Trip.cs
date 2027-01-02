using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3: the fetch (CLAIMED → FETCHING → WORN). The trip cancels Outfit's own first (one clothes trip per bot, vanilla
    /// replaces it silently), reserves the armour, holds an errand lease and is a managed trip at the gear priority. Every
    /// second it is rechecked (engaged, busy, contact still later than the walk left plus half the margin, the trigger
    /// still on, the item still there, the bot able, at home, unordered, no suit run, wounded, the time limit, the switch);
    /// a failed check stops it with its reason and the item waits 60 s for that bot. The record is written in the frame the
    /// armour goes on (IB4); the walk's and the contact's estimates are sampled against what happened.
    /// </summary>
    internal static partial class CombatGear
    {
        /// <summary>Starts a fetch: CLAIMED (reservation, lease), then FETCHING (the managed trip).</summary>
        private static void Start(Character f, InvSlotType slot, Item item, float gain, float eta, float contact, double now)
        {
            var manager = ManagerOf(f);
            if (manager == null) { return; }
            if (!FreeSlot(f, manager, out string busy))
            {
                Note(f, $"沒排上：{busy}", now);
                return;
            }
            Outfit.Reserve(item, f, 2 * eta + 10);
            var r = new GearRecord
            {
                Bot = f,
                Slot = slot,
                Armour = item,
                Origin = (item.ParentInventory as ItemInventory)?.Container,
                Fight = fightId,
                Purpose = Purpose(),
                TripStart = now,
                Eta = eta,
                Contact = contact,
            };
            Enter(r, GearState.Claimed, now);
            records[(f, slot)] = r;
            r.Trip = new AIObjectiveChangeClothes(f, manager, item, slot)
            {
                Purpose = ClothesPurpose.Combat,
                Abort = () => r.AbortWhy,
                Done = o => OnWorn(r, o),
            };
            var site = (item.RootContainer ?? item).CurrentHull;
            var info = new TripInfo(Kind, $"戰備：穿{item.Name}", Fixes.GearPriority.Value, Cond.None);
            void Fetching(double at)
            {
                Enter(r, GearState.Fetching, at);
                Note(r, $"去穿 {item.Name}（{SlotWords(slot)}，多 {gain:0} 分；走 {eta:0} 秒、接敵約 {Contact(contact)}；{(r.Origin?.Item?.Name ?? "地上")} @{Storage.HullName(site)}）", at);
                SayOnce(f, "gear.suitup", "敵人還要一陣子才到，我先去穿[item]。", item.Name);
            }
            // 2.22.7 (K3, §3.7): the board decides when (a pinned job; CombatGear.Board.cs); the record waits CLAIMED meanwhile.
            var pending = new PendingTrip { Objective = r.Trip, Info = info, Label = info.Label, Class = WorkClass.Support, Site = site, Fetch = true, Then = Fetching };
            if (Await(r, pending, now))
            {
                if (r.Pending != null) { Note(r, $"等工作板排上：{item.Name}（{SlotWords(slot)}）", now); }
                return;
            }
            // the 2.22.6 errand claim (jobswave2 off and K2's adapter not run). // R36 kept jobswave2 2.22.10
            RosterSweep.Claim(f, Source, item.ID, $"戰備：穿{item.Name}", "戰備換裝", WorkClass.Support, site, r.Trip,
                held: () => records.TryGetValue((f, slot), out var live) && live == r && r.State is GearState.Claimed or GearState.Fetching,
                lapse: () => r.AbortWhy ??= "沒排上（租約過期）");
            if (RosterSweep.Errands().FirstOrDefault(e => e.Bot == f && e.Key.Sub == (int)Source && e.Key.Target == item.ID) is var row && row.Refused != null)
            {
                Count("放棄：沒排上");
                Note(r, $"沒排上（工作板：{row.Refused}）", now);
                End(r, GearState.Idle, now);
                return;
            }
            Executor.Trips.Add(manager, r.Trip, info);
            Fetching(now);
        }

        /// <summary>The contact estimate in words.</summary>
        private static string Contact(float contact) => float.IsPositiveInfinity(contact) ? "不明" : $"{contact:0} 秒";

        /// <summary>
        /// The bot's one managed trip slot is free for the fetch: nothing, Outfit's own trip (cancelled, V17), or a lesser
        /// trip that isn't diving gear, arming or medicine (dropped, "戰備優先"). <paramref name="why"/>: what holds it.
        /// </summary>
        private static bool FreeSlot(Character f, AIObjectiveManager manager, out string why)
        {
            why = null;
            Outfit.CancelTrip(f, "戰備優先");
            var active = Executor.Trips.Active(manager, out var info);
            if (active == null) { return true; }
            if (info.Kind is GearKind.Dive or GearKind.Arm or GearKind.Ammo || info.Medical || info.Kind == Kind || Executor.Trips.PriorityFor(info) >= Fixes.GearPriority.Value)
            {
                why = info.Describe();
                return false;
            }
            Executor.Trips.Drop(manager, active, TripEnd.Preempted, "戰備優先");
            TaskSpawner.Forget(f, active);
            return true;
        }

        /// <summary>A fetch's second: the trip ended (worn, or why not), or the recheck (StillSafe) stops it.</summary>
        private static void StepTrip(GearRecord r, double now)
        {
            var manager = ManagerOf(r.Bot);
            if (r.State == GearState.Worn) { return; }
            // 2.22.7 (K3): waiting for the board's grant: the same rechecks (their limits end a wait the board never grants).
            if (r.Pending != null)
            {
                r.AbortWhy ??= StillSafe(r, now);
                if (r.AbortWhy == null) { return; }
                r.Pending = null;
                Abort(r, r.AbortWhy, now);
                return;
            }
            if (r.Trip == null || manager == null || !manager.Objectives.Contains(r.Trip))
            {
                var trip = r.Trip;
                string why = r.AbortWhy ?? trip?.Failure;
                if (why == null && trip != null && manager != null) { why = Executor.Trips.EndOf(trip, manager)?.Describe(); }
                // Scenario gaps (row 34, V17): another clothes trip took the bot's one slot (vanilla replaces it silently).
                if (why == null && manager?.Objectives.OfType<AIObjectiveChangeClothes>().FirstOrDefault(o => o != trip) is AIObjectiveChangeClothes other)
                {
                    why = "被別的換裝蓋掉";
                    Audit.Note("戰備", Mechanism, $"gear-replaced:{r.Bot.ID}:{(int)r.TripStart}", $"{r.Bot.Name} 去拿 {r.Armour?.Name} 的路程被另一趟換裝蓋掉（{(Outfit.HasTrip(r.Bot) ? "平時換裝" : "其他")}：{other.Target?.Name}）");
                }
                Abort(r, why ?? "不明", now);
                return;
            }
            r.AbortWhy ??= StillSafe(r, now);
            if (r.AbortWhy != null)
            {
                DropTrip(r, TripEnd.Removed, r.AbortWhy);
                Abort(r, r.AbortWhy, now);
            }
        }

        /// <summary>The fetch may go on (null) or why not (SPEC section 3, FETCHING).</summary>
        private static string StillSafe(GearRecord r, double now)
        {
            var f = r.Bot;
            var item = r.Armour;
            if (!WorldState.IsAble(f) || f.IsIncapacitated) { return "倒下"; }
            if (Casualty.IsWounded(f)) { return "受傷"; }
            if (Engaged(f, out _)) { return "交戰中"; }
            if (CombatRoles.OrderOutranks(f, Fixes.GearPriority.Value)) { return OrderedNow; }
            if (CombatBusy(f, Fixes.GearPriority.Value)) { return "被叫走"; }
            if (!Inside(f) || Escort.HasOrdersBesidesFight(ManagerOf(f)) || SuitRun.Owns(f)) { return "被叫走"; }
            // The planner's own diving rules, rechecked (a suit put on meanwhile is never swapped off; a room flooding).
            if (DivingGear.IsDivingGear(f.Inventory?.GetItemInLimbSlot(InvSlotType.OuterClothes)) || DivingGear.IsDivingGear(f.Inventory?.GetItemInLimbSlot(r.Slot))) { return "穿潛水裝中"; }
            if (RoomDanger(f, f.CurrentHull, f.WorldPosition) is string here) { return $"房間危險（{here}）"; }
            if (item == null || item.Removed || item.GetRootInventoryOwner() is Character holder && holder != f || Outfit.IsReserved(item, f)) { return "東西沒了"; }
            // Scenario gaps (row 17): the armour's own room flooded, caught fire or turned deadly meanwhile.
            if (ItemDanger(f, item) is string there) { return $"{DangerRoom}（{there}）"; }
            if (!Triggered && now - lastAny > TriggerGrace) { return "警報解除"; }
            if (now - r.TripStart > 2 * r.Eta + 10) { return "逾時"; }
            float remaining = Eta(f, item);
            float contact = ContactFor(f, item);
            if (!ContactClock.StillInTime(remaining, Fixes.GearMargin.Value, contact)) { return "來不及"; }
            return null;
        }

        /// <summary>
        /// Why a room is no place to go for armour or to change back (null: it is safe): water at <see cref="WetRoom"/> % or
        /// more, a fire, lethal pressure, or a hazard source that keeps the bot out (the change back's gate, the fetch).
        /// </summary>
        internal static string RoomDanger(Character bot, Hull hull, Microsoft.Xna.Framework.Vector2 at)
        {
            if (hull == null) { return "不在房間裡"; }
            if (hull.WaterPercentage >= WetRoom) { return "進水"; }
            if (hull.FireSources.Count > 0) { return "著火"; }
            if (hull.LethalPressure > 0f) { return "水壓"; }
            return Hazards.KeepsOut(bot, at, hull) ? "危險源" : null;
        }

        /// <summary>Why the armour's room (its cabinet's) is no place to fetch it from (null: safe; scenario gaps, row 17).</summary>
        internal static string ItemDanger(Character bot, Item item)
        {
            var at = item.RootContainer ?? item;
            return RoomDanger(bot, at.CurrentHull, at.WorldPosition);
        }

        /// <summary>A fetch stopped before the armour went on: IDLE (nothing changed), the item skipped 60 s for this bot.</summary>
        private static void Abort(GearRecord r, string why, double now)
        {
            if (r.Armour != null) { skipped[(r.Bot, r.Armour)] = now + SkipTime; }
            // The counter keeps the reason's head only (an ending's details, priorities and names, would make a counter each).
            Count($"放棄：{why.Split('（')[0]}");
            if (why == "來不及") { Count("來不及"); counts.Late++; }
            else if (why == "交戰中") { counts.Engaged++; }
            else { counts.Unreached++; }
            counts.Aborted++;
            Note(r, $"不穿了（{why}）", now);
            if (why is "來不及" or "交戰中") { SayOnce(r.Bot, "gear.abort", "來不及了，不穿了。", r.Armour?.Name); }
            End(r, GearState.Idle, now);
        }

        /// <summary>
        /// The armour went on (called by the trip in the frame of the swap, IB4): the record gets the everyday garment, where
        /// it went (the armour's cabinet, else the backpack), the pockets moved, and WORN; the walk is sampled.
        /// </summary>
        private static void OnWorn(GearRecord r, AIObjectiveChangeClothes trip)
        {
            double now = GameClock.Now;
            var f = r.Bot;
            r.Everyday = trip.Old;
            r.EverydayAt = trip.Old != null && trip.Old.GetRootInventoryOwner() != f ? (trip.Old.ParentInventory as ItemInventory)?.Container : null;
            r.Pockets.Clear();
            r.Pockets.AddRange(Outfit.LastPockets);
            // The combat record now holds this exact piece through the fight and its return.
            CarryLedger.EntryOf(r.Armour, f)?.CompletePickup(trip);
            r.WornAt = now;
            r.Trip = null;
            // The everyday garment waits for this bot in the armour's cabinet (nobody else's swap takes it meanwhile).
            if (r.Everyday != null) { Outfit.Reserve(r.Everyday, f, 3600.0); }
            Outfit.Unreserve(r.Armour, f);
            Mark(r.Armour);
            Enter(r, GearState.Worn, now);
            Count("穿上");
            counts.Worn++;
            // One swap per slot per fight (IB6); a swap within the flap window after a change back is counted as "再穿".
            swapped.Add((f, r.Slot, r.Fight));
            if (restored.TryGetValue(f, out var last) && last.Flap)
            {
                Count("再穿");
                counts.Again++;
            }
            if (r.Purpose == "怪物警報") { Count("警報換裝"); }
            if (r.Eta > 0.5f) { Audit.Sample(Mechanism, "路程比", (now - r.TripStart) / r.Eta); }
            Emit(GearEventKind.Worn, r, null, r.Origin?.Item?.GetRootInventoryOwner() is Character owner ? $"從 {owner.Name} 身上" : null);
            string where = r.Everyday == null ? "原本沒穿" : r.EverydayAt != null ? $"{r.Everyday.Name} 放進 {r.EverydayAt.Item.Name}" : $"{r.Everyday.Name} 收進背包";
            Note(r, $"穿上 {r.Armour.Name}（{SlotWords(r.Slot)}；{where}；口袋搬 {r.Pockets.Count} 件；走了 {now - r.TripStart:0}/{r.Eta:0} 秒；{r.Purpose}）", now);
        }

        /// <summary>
        /// The contact estimate against what happened: the first time an intruder comes within 300 px of the bot after its
        /// trip started, the ratio actual / predicted is sampled ("接敵比").
        /// </summary>
        private static void WatchContact(GearRecord r, double now)
        {
            if (!double.IsNaN(r.Met) || r.TripStart <= 0 || now - r.TripStart > 600 || float.IsPositiveInfinity(r.Contact) || r.Contact <= 0.5f) { return; }
            if (r.State is not (GearState.Fetching or GearState.Worn or GearState.RestoreDue)) { return; }
            foreach (var i in WorldState.Intruders)
            {
                if (i == null || i.IsDead || Microsoft.Xna.Framework.Vector2.Distance(i.WorldPosition, r.Bot.WorldPosition) > ContactRange) { continue; }
                r.Met = now;
                Audit.Sample(Mechanism, "接敵比", (now - r.TripStart) / r.Contact);
                Emit(GearEventKind.Met, r, i, r.State == GearState.Fetching ? $"估 {r.Contact:0} 秒，實際 {now - r.TripStart:0} 秒" : null);
                return;
            }
        }
    }
}
