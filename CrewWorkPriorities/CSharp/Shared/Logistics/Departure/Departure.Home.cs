// 2.20.6 出航召回 (the departure recall), 2.22.10 K3 (SPEC-2.22.10 §3.3): the recall's shared parts. The state is the departure
// machine's (Departure.Machine.cs); who goes aboard is the board's (Departure.Recall.cs: one pinned job per crew bot outside);
// who is missing and why is Departure.Missing.cs. Here: the walk's priority, the life-critical grace, the station's
// leave-behind and take-along trips (only docked at our own station), and the status line.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 出航召回 (the departure recall, 2.20.6; 2.22.10: the departure machine, any docked outpost): docked, a player at the sub's
    /// helm for &lt;Home recalldwell&gt; seconds means the sub is about to leave. The crew outside the sub walk aboard (board
    /// jobs pinned to each bot); at our own station its ordinary work stops ("要開船了"), the bots put down the station's things
    /// and pick up the sub's lent ones on the way, and one on a life-critical job finishes it first, for at most
    /// <see cref="CriticalGrace"/> seconds. Not in the first <see cref="StartWindow"/> seconds of a round (Home &amp; Harbor
    /// starts the crew in the station, and the helm is where the sonar is).
    /// </summary>
    internal static partial class Departure
    {
        /// <summary>A life-critical job (an oxygen swap, a rescue) may finish this long (s) after the recall before the walk aboard.</summary>
        private const double CriticalGrace = 60.0;
        /// <summary>Putting a station thing away (or picking a lent one up) takes at most this long (s); then the walk aboard starts.</summary>
        private const double PutAwayLimit = 20.0;
        /// <summary>2.21.0 g5: a sub tank or cell lent to a station shelf is picked up on the way aboard within this distance (px) of the walk.</summary>
        private const float AlongReach = 1000f;

        /// <summary>Game seconds the recall started.</summary>
        private static ref double recallAt => ref Mine.recallAt;
        /// <summary>The station things already put away (or tried) in this recall.</summary>
        private static HashSet<Item> leftTried => Mine.leftTried;
        /// <summary>
        /// The bots finishing a life-critical job first in this recall (said once each), with what it is (zh-TW) and whether it
        /// saves someone (a rescue or an oxygen swap; 2.22.10 audit reasons-4: a top-up, a station fire, leak or repair is
        /// station work, named 在忙別的).
        /// </summary>
        private static Dictionary<Character, (string What, bool Rescue)> staying => Mine.staying;
        /// <summary>The sub's things already picked up (or tried) in this recall.</summary>
        private static HashSet<Item> alongTried => Mine.alongTried;
        /// <summary>Review cleanup-4: the station things counted as left behind in this recall (each once, after it really went).</summary>
        private static HashSet<Item> leftCounted => Mine.leftCounted;
        /// <summary>Review cleanup-1: station things a drop could not free (stuck in a hand slot): they go aboard with the bot.</summary>
        private static HashSet<Item> leftStuck => Mine.leftStuck;
        /// <summary>Recalls this round, station things put away, the sub's things taken along.</summary>
        private static ref int recalls => ref Mine.recalls;
        private static ref int leftBehind => ref Mine.leftBehind;
        private static ref int takenAlong => ref Mine.takenAlong;

        /// <summary>The recall is on (the departure machine is Recalling or Missing): the walk aboard runs.</summary>
        internal static bool Recalling => RecallOn;

        /// <summary>
        /// The recall is on and still within its grace for life-critical station work (2.20.7: the station's machines are
        /// topped up to their leave level in it, Refuel.Leaving.cs).
        /// </summary>
        internal static bool RecallGrace => Recalling && GameClock.Now - recallAt < CriticalGrace;

        /// <summary>
        /// The walk aboard: above the profile's work (below the fire team and the downed) while a life-critical job may still
        /// finish; once its time is up, ahead of everything but orders.
        /// </summary>
        internal static float RecallPriority(Character c) =>
            GameClock.Now - recallAt < CriticalGrace ? Math.Min(Config.TopPriority + 0.2f, AIObjectiveManager.LowestOrderPriority - 0.25f) : AIObjectiveManager.LowestOrderPriority - 0.1f;

        /// <summary>Round start: the recall's state, its sets and counts.</summary>
        private static void ResetRecall()
        {
            ResetMachine();
            recallAt = 0;
            leftTried.Clear();
            leftCounted.Clear();
            leftStuck.Clear();
            staying.Clear();
            alongTried.Clear();
            outside.Clear();
            outsideSet.Clear();
            recalled.Clear();
            ClearJobs();
            ResetMissing();
            recalls = leftBehind = takenAlong = 0;
            HomeScope.Recall = false;
        }

        /// <summary>
        /// At our station: one station thing the bot carries goes back into a station container (a trip, at most
        /// <see cref="PutAwayLimit"/> s, then it goes down where the bot is), or down on the floor at once when no container
        /// takes it. Null: nothing (left) to put away. Review cleanup-1: a loop, not a recursion: each pass drops at most one
        /// thing and starts the scan over only when the thing really left the bot (vanilla's Item.Drop does nothing for an item
        /// stuck in its hand slot, Ref R149, derived: v1.15.40.0 Items/Item.cs :1320 IsStuckInHandSlot, :4035-4037 Drop returns at
        /// once); a stuck one goes aboard with the bot.
        /// Review cleanup-4: a thing counts as left behind once, when it went down or its trip started.
        /// </summary>
        private static Actuation LeaveBehind(Character c, AIObjectiveManager manager, double now)
        {
            var inv = c.Inventory;
            if (inv == null) { return null; }
            for (int pass = 0; pass <= inv.Capacity; pass++)
            {
                Item drop = null;
                for (int i = 0; i < inv.Capacity && drop == null; i++)
                {
                    foreach (var item in inv.GetItemsAt(i))
                    {
                        bool worn = inv.SlotTypes[i] is not (InvSlotType.Any or InvSlotType.LeftHand or InvSlotType.RightHand);
                        if (leftStuck.Contains(item) || !HomeScope.Recorded(item, out var origin)) { continue; }
                        if (!HomeScope.MustLeaveBehind(origin, worn, worn && DivingGear.IsDivingGear(item) && DivingGear.NeedsWornGear(c))) { continue; }
                        var container = leftTried.Add(item) ? Storage.ContainerIn(c, item, HomePlace.Station)?.GetComponent<ItemContainer>() : null;
                        if (container == null)
                        {
                            drop = item;
                            break;
                        }
                        var move = new AIObjectiveMoveItem(c, item, manager, null, container) { DropIfFails = true, Equip = false };
                        var put = item;
                        var act = BoardJobs.Carry(c, move, new TripInfo(GearKind.Stow, $"留下{item.Name}", RecallPriority(c), Cond.None),
                            abort: _ => GameClock.Now - now >= PutAwayLimit ? "收東西太久" : null,
                            // Putting it away took too long (busier work, no way to the cabinet): down where the bot is.
                            stopped: (l, o) => { if (put.GetRootInventoryOwner() == c && GameClock.Now - now >= PutAwayLimit) { put.Drop(c); } });
                        if (act == null) { continue; }
                        if (leftCounted.Add(item)) { leftBehind++; }
                        Log.Detail(LogArea.Home, $"[CWP 出港] {c.Name} 先把哨站的 {item.Name} 收進 {container.Item.Name} 再回船", Color.LightBlue);
                        return act;
                    }
                }
                if (drop == null) { return null; }
                drop.Drop(c);
                if (drop.GetRootInventoryOwner() == c)
                {
                    leftStuck.Add(drop);
                    Log.Detail(LogArea.Home, $"[CWP 出港] {c.Name} 放不下哨站的 {drop.Name}（卡在手上），帶著回船", Color.Orange);
                    continue;
                }
                if (leftCounted.Add(drop)) { leftBehind++; }
                Log.Detail(LogArea.Home, $"[CWP 出港] {c.Name} 把哨站的 {drop.Name} 放在{Storage.HullName(c.CurrentHull)}再回船", Color.LightBlue);
            }
            return null;
        }

        /// <summary>
        /// 2.21.0 g5, at our station: a bot on its way aboard first picks up one of the sub's tanks or cells lent to a station
        /// shelf within <see cref="AlongReach"/> of its walk (full or not: left behind it would be the station's next round),
        /// while the recall's first <see cref="CriticalGrace"/> seconds last, each pickup at most <see cref="PutAwayLimit"/>
        /// seconds (what the bot already holds goes aboard with it). Null: nothing to take along (the walk aboard starts).
        /// </summary>
        private static Actuation TakeAlong(Character c, AIObjectiveManager manager, Hull room, double now)
        {
            if (now - recallAt >= CriticalGrace || c.LockHands || c.Inventory is not CharacterInventory inv) { return null; }
            var lent = HomeScope.RecordList().Where(p => p.Value == HomePlace.Sub && !p.Key.Removed && HomeScope.PlaceOf(p.Key.Submarine) == HomePlace.Station &&
                p.Key.GetRootInventoryOwner() is not Character && HomeScope.OuterRecord(p.Key) == null && Storage.IsRefillable(p.Key, out bool battery) &&
                p.Key.Container != null && Storage.IsRefillerKind(p.Key.Container, battery)).Select(p => p.Key);
            Item best = null;
            float bestDistance = AlongReach;
            foreach (var item in lent)
            {
                if (alongTried.Contains(item) || item.Removed || item.GetRootInventoryOwner() is Character) { continue; }
                float d = DistanceToWalk(item.WorldPosition, c.WorldPosition, room.WorldPosition);
                if (d >= bestDistance || !inv.IsAnySlotAvailable(item) || !item.IsInteractable(c) || Storage.Unreachable(c, item.Container)) { continue; }
                best = item;
                bestDistance = d;
            }
            if (best == null) { return null; }
            alongTried.Add(best);
            var get = new AIObjectiveGetItem(c, best, manager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false };
            var act = BoardJobs.Carry(c, get, new TripInfo(GearKind.Stow, $"帶上船{best.Name}", RecallPriority(c), Cond.None),
                abort: _ => GameClock.Now - now >= PutAwayLimit ? "拿東西太久" : null);
            if (act == null) { return null; }
            takenAlong++;
            Audit.Count("出港召回", "順路帶船上的瓶子（件）");
            Log.Detail(LogArea.Logistics, $"[CWP 回收] {c.Name} 回船前順路帶走船上的 {best.Name}（{best.ConditionPercentage:0}%，在哨站的 {best.Container?.Name} @ {Storage.HullName(best.CurrentHull)}；留下就變哨站的了）", Color.LightBlue);
            return act;
        }

        /// <summary><see cref="TakeAlong"/> guarded: a failure in the 2.21.0 pickup costs its log line, never the walk aboard (2.20.7's path).</summary>
        private static Actuation TryTakeAlong(Character c, AIObjectiveManager manager, Hull room, double now)
        {
            try { return TakeAlong(c, manager, room, now); }
            catch (Exception e)
            {
                ModLog.Error("Departure.TakeAlong", e);
                return null;
            }
        }

        /// <summary>How far a point is from the straight walk between two points (px).</summary>
        private static float DistanceToWalk(Vector2 p, Vector2 from, Vector2 to)
        {
            var line = to - from;
            float t = line.LengthSquared() < 1f ? 0f : MathHelper.Clamp(Vector2.Dot(p - from, line) / line.LengthSquared(), 0f, 1f);
            return Vector2.Distance(p, from + line * t);
        }

        /// <summary>
        /// The bot's current work is life-critical (what it is, in zh-TW words), or null. <paramref name="lineId"/>: the
        /// departure.stay.* line saying it in the speech language; <paramref name="item"/>: the machine's or device's name
        /// ("" when the line names none).
        /// </summary>
        private static string LifeJob(Character c, AIObjectiveManager manager, out string lineId, out string item)
        {
            item = "";
            lineId = "departure.stay.rescue";
            if (BuddyAid.IsHelping(c)) { return "救人"; }
            var objective = manager.CurrentObjective;
            for (int depth = 0; objective != null && depth < 8; depth++)
            {
                switch (objective)
                {
                    case AIObjectiveRefuel refuel when refuel.Critical:
                        lineId = "departure.stay.oxygen";
                        return "換氧氣瓶";
                    // 2.20.7: the station's machines topped up before it is left alone until the next visit.
                    case AIObjectiveRefuel refuel when refuel.Leaving && !refuel.Swapped:
                        lineId = "departure.stay.topup";
                        item = refuel.Machine.Name;
                        return $"把{item}補滿";
                    case AIObjectiveRescue:
                        return "救人";
                    case AIObjectiveExtinguishFire fire when HomeScope.PlaceOf(fire.targetHull?.Submarine) == HomePlace.Station:
                        lineId = "departure.stay.fire";
                        return "滅火";
                    case AIObjectiveFixLeak fix when DamageControl.StationCritical(fix.Leak):
                        lineId = "departure.stay.leak";
                        return "補洞";
                    case AIObjectiveRepairItem repair when DamageControl.StationLifeSupport(repair.Item):
                        lineId = "departure.stay.repair";
                        item = repair.Item.Name;
                        return $"修{item}";
                }
                objective = objective.CurrentSubObjective;
            }
            return null;
        }

        /// <summary>cwp_status: the departure (state, how long, who is outside) and the round's recalls.</summary>
        internal static string RecallSummary() =>
            $"出航召回：{(Recalling ? $"{StateWords}（{GameClock.Now - recallAt:0} 秒，在船外 {outside.Count} 人、做完救命工作再上船 {staying.Count} 人）" : StateWords)}" +
            $"｜召回 {recalls} 次、留下哨站的東西 {leftBehind} 件、順路帶回船上的東西 {takenAlong} 件";
    }
}
