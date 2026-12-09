using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 出航召回 (the departure recall, 2.20.6): docked at our own station, a player at the sub's helm for
    /// &lt;Home recalldwell&gt; seconds means the sub is about to leave. Its own state, not tied to the safety check's reports
    /// (which can be used up, or never run on a connection level): the station's ordinary work stops ("要開船了"), the bots in
    /// the station put down the station's things there and walk aboard, and one on a life-critical station job finishes it
    /// first, for at most <see cref="CriticalGrace"/> seconds ("X 在站裡換氧氣瓶，完成後上船"). Not in the first
    /// <see cref="StartWindow"/> seconds of a round (Home &amp; Harbor starts the crew in the station, and the helm is where the
    /// sonar is); released after <see cref="RecallRelease"/> s with nobody at the helm, ended by undocking (vanilla undocks at
    /// once, so it can't warn ahead), reset by docking again, and not again within <see cref="RecallCooldown"/> s.
    /// </summary>
    internal static partial class Departure
    {
        /// <summary>The recall's states: none, on (bots go aboard), the sub has undocked (until it docks again).</summary>
        internal enum RecallState { Idle, Recalled, Undocked }

        private const double RecallRelease = 15.0;
        private const double RecallCooldown = 60.0;
        private const double CriticalGrace = 60.0;
        /// <summary>Putting a station thing away takes at most this long (s); then it goes down where the bot is.</summary>
        private const double PutAwayLimit = 20.0;

        private static RecallState recall;
        private static double helmSince = double.NaN, noHelmSince = double.NaN, recallAt, recallEndedAt = double.NegativeInfinity;
        private static readonly Dictionary<Character, (AIObjective Job, Item Item, double At)> recallJobs = new Dictionary<Character, (AIObjective, Item, double)>();
        private static readonly HashSet<Item> leftTried = new HashSet<Item>();
        private static readonly HashSet<Character> staying = new HashSet<Character>();
        /// <summary>A bot that couldn't get aboard is left alone this long (s) before it is sent again.</summary>
        private const double FailedWait = 30.0;
        private static readonly Dictionary<Character, double> failedUntil = new Dictionary<Character, double>();
        private static int recalls, leftBehind, takenAlong;
        /// <summary>2.21.0 g5: a sub tank or cell lent to a station shelf is picked up on the way aboard within this distance (px) of the walk.</summary>
        private const float AlongReach = 1000f;
        /// <summary>The sub's things already picked up (or tried) in this recall.</summary>
        private static readonly HashSet<Item> alongTried = new HashSet<Item>();
        /// <summary>The recall jobs that pick something up (their item is never dropped when the job takes too long).</summary>
        private static readonly HashSet<AIObjective> pickups = new HashSet<AIObjective>();

        /// <summary>The recall is on: station work stops and the bots in the station come aboard.</summary>
        internal static bool Recalling => recall == RecallState.Recalled;

        /// <summary>
        /// The recall is on and still within its grace for life-critical station work (2.20.7: the station's machines are
        /// topped up to their leave level in it, Refuel.Leaving.cs).
        /// </summary>
        internal static bool RecallGrace => Recalling && Timing.TotalTime - recallAt < CriticalGrace;

        /// <summary>
        /// The walk aboard: above the profile's work (below the fire team and the downed) while a life-critical job may still
        /// finish; once its time is up, ahead of everything but orders.
        /// </summary>
        internal static float RecallPriority(Character c) =>
            Timing.TotalTime - recallAt < CriticalGrace ? Math.Min(Config.TopPriority + 0.2f, AIObjectiveManager.LowestOrderPriority - 0.25f) : AIObjectiveManager.LowestOrderPriority - 0.1f;

        /// <summary>
        /// The recall's next state (checked by cwp:selftest): from none, a player at the helm for <paramref name="dwell"/> s while
        /// joined, after the round's start window and the cooldown; on, released after <see cref="RecallRelease"/> s with
        /// nobody at the helm, or the sub undocked; undocked, back to none when it docks again.
        /// </summary>
        internal static RecallState RecallNext(RecallState state, bool joined, double helmFor, double noHelmFor, double roundTime, double sinceEnd, float dwell) => state switch
        {
            RecallState.Recalled => !joined ? RecallState.Undocked : noHelmFor >= RecallRelease ? RecallState.Idle : RecallState.Recalled,
            RecallState.Undocked => joined ? RecallState.Idle : RecallState.Undocked,
            _ => joined && helmFor >= dwell && roundTime > StartWindow && sinceEnd >= RecallCooldown ? RecallState.Recalled : RecallState.Idle
        };

        private static void ResetRecall()
        {
            recall = RecallState.Idle;
            helmSince = noHelmSince = double.NaN;
            recallAt = 0;
            recallEndedAt = double.NegativeInfinity;
            recallJobs.Clear();
            leftTried.Clear();
            staying.Clear();
            failedUntil.Clear();
            alongTried.Clear();
            pickups.Clear();
            recalls = leftBehind = takenAlong = 0;
            HomeScope.Recall = false;
        }

        /// <summary>A player of the crew holding a crew sub's helm.</summary>
        private static Character PlayerAtHelm() => Character.CharacterList.FirstOrDefault(c => c.IsPlayer && c.IsHuman && !c.IsDead && !c.Removed && c.IsOnPlayerTeam &&
            c.SelectedItem?.GetComponent<Steering>() != null && WorldState.IsCrewSub(c.SelectedItem.Submarine));

        /// <summary>Once a second from <see cref="Update"/>, whatever &lt;Departure&gt; says (it is &lt;Home&gt;'s): the state, then the bots.</summary>
        private static void UpdateRecall(double now)
        {
            if (!Config.Enabled || !HomeScope.Settings.Enabled || HomeScope.Station == null)
            {
                if (recall == RecallState.Recalled) { EndRecall(now, "家園範圍關了"); }
                recall = RecallState.Idle;
                HomeScope.Recall = false;
                return;
            }
            var player = PlayerAtHelm();
            if (player != null)
            {
                if (double.IsNaN(helmSince)) { helmSince = now; }
                noHelmSince = double.NaN;
            }
            else
            {
                helmSince = double.NaN;
                if (double.IsNaN(noHelmSince)) { noHelmSince = now; }
            }
            var next = RecallNext(recall, HomeScope.Joined, double.IsNaN(helmSince) ? 0 : now - helmSince, double.IsNaN(noHelmSince) ? 0 : now - noHelmSince,
                now - WorldState.RoundStart, now - recallEndedAt, HomeScope.Settings.RecallDwell);
            if (next != recall)
            {
                if (next == RecallState.Recalled) { StartRecall(player, now); }
                else if (recall == RecallState.Recalled) { EndRecall(now, next == RecallState.Undocked ? "離港了" : $"導航台 {RecallRelease:0} 秒沒人"); }
                // Docked again: a new departure (no cooldown from the last one).
                if (recall == RecallState.Undocked && next == RecallState.Idle) { recallEndedAt = double.NegativeInfinity; }
            }
            recall = next;
            HomeScope.Recall = Recalling;
            if (Recalling) { SendAboard(now); }
        }

        private static void StartRecall(Character player, double now)
        {
            recallAt = now;
            recalls++;
            recallJobs.Clear();
            leftTried.Clear();
            staying.Clear();
            failedUntil.Clear();
            alongTried.Clear();
            pickups.Clear();
            var inStation = Character.CharacterList.Where(c => c.IsHuman && c.IsOnPlayerTeam && !c.IsDead && !c.Removed && HomeScope.InStation(c)).ToList();
            DebugConsole.NewMessage($"[CWP 哨站] {player?.Name} 在導航台待了 {HomeScope.Settings.RecallDwell:0} 秒 → 要開船了：哨站的一般工作停下，" +
                $"在哨站的人回船（{(inStation.Count > 0 ? Names(inStation) : "沒有人")}；救命的工作最多再做 {CriticalGrace:0} 秒）", Color.Orange);
            if (inStation.Count > 0)
            {
                Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "captain")), Talk.Report, Topic.Readiness, "要開船了，在哨站的人回船！", "cwprecall", 60f, crew: true);
            }
            // 2.21.0 g5: what of one place still lies in the other (a station tank on the sub's shelf, a sub cell in the station).
            // 2.21.1 (E-01): behind <StationFixes recall> (off and in a legacy round: 2.20.7 says nothing here).
            if (Fixes.Recall.On) { HomeScope.ReportLent(undocked: false); }
        }

        private static void EndRecall(double now, string why)
        {
            recallEndedAt = now;
            foreach (var pair in recallJobs)
            {
                if (pair.Value.Job is AIObjectiveGoAboard && !pair.Value.Job.IsCompleted) { pair.Value.Job.Abandon = true; }
            }
            recallJobs.Clear();
            var left = Character.CharacterList.Where(c => c.IsHuman && c.IsOnPlayerTeam && !c.IsDead && !c.Removed && HomeScope.InStation(c)).ToList();
            DebugConsole.NewMessage($"[CWP 哨站] 出航召回結束：{why}{(left.Count > 0 ? $"｜還在哨站：{Names(left)}" : "")}" +
                (why.StartsWith("離港", StringComparison.Ordinal) ? (left.Count > 0 ? "（只顧維生）" : "") : "｜哨站的工作照常"), Color.LightGreen);
            staying.Clear();
        }

        /// <summary>
        /// Each managed bot in the station without an order: a life-critical station job finishes first (for a while); else it
        /// puts down what is the station's (<see cref="HomeScope.MustLeaveBehind"/>) and walks aboard.
        /// </summary>
        private static void SendAboard(double now)
        {
            List<Item> lent = null;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || c.Removed || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai || !HomeScope.InStation(c)) { continue; }
                var manager = ai.ObjectiveManager;
                if (manager.CurrentOrder != null || Escort.HasActiveOrders(manager) || c.IsIncapacitated) { continue; }
                if (recallJobs.TryGetValue(c, out var job))
                {
                    bool running = manager.Objectives.Contains(job.Job) && !job.Job.IsCompleted && !job.Job.Abandon;
                    // Putting it away takes too long (busier work, no way to the cabinet): down where the bot is. A pickup that
                    // takes too long is just given up (what the bot already holds goes aboard with it).
                    if (running && job.Item != null && now - job.At >= PutAwayLimit)
                    {
                        job.Job.Abandon = true;
                        if (!pickups.Contains(job.Job) && job.Item.GetRootInventoryOwner() == c) { job.Item.Drop(c); }
                        running = false;
                    }
                    if (running) { continue; }
                    recallJobs.Remove(c);
                    pickups.Remove(job.Job);
                    if (job.Job is AIObjectiveGoAboard failed && failed.Failure != null)
                    {
                        failedUntil[c] = now + FailedWait;
                        DebugConsole.NewMessage($"[CWP 哨站] {c.Name} 回船：{failed.Failure}（{FailedWait:0} 秒後再叫）", Color.Orange);
                        continue;
                    }
                }
                if (failedUntil.TryGetValue(c, out double until) && now < until) { continue; }
                if (now - recallAt < CriticalGrace && LifeJob(c, manager) is string what)
                {
                    if (staying.Add(c))
                    {
                        DebugConsole.NewMessage($"[CWP 哨站] {c.Name} 在站裡{what}，完成後上船", Color.LightBlue);
                        Speech.Say(c, Talk.Report, Topic.Readiness, $"我在站裡{what}，做完就上船。", $"cwprecallstay{c.ID}", 60f);
                    }
                    continue;
                }
                if (LeaveBehind(c, manager, now)) { continue; }
                var room = Haul.EntryHull(c.WorldPosition, h => !h.IsWetRoom && h.WaterPercentage < 30f) ?? Haul.EntryHull(c.WorldPosition);
                if (room == null) { continue; }
                if (TryTakeAlong(c, manager, room, now, ref lent)) { continue; }
                var go = new AIObjectiveGoAboard(c, manager, room);
                manager.AddObjective(go);
                recallJobs[c] = (go, null, now);
            }
        }

        /// <summary>One station thing the bot carries goes back into a station container (or down on the station's floor); false: nothing to leave.</summary>
        private static bool LeaveBehind(Character c, AIObjectiveManager manager, double now)
        {
            var inv = c.Inventory;
            if (inv == null) { return false; }
            for (int i = 0; i < inv.Capacity; i++)
            {
                foreach (var item in inv.GetItemsAt(i))
                {
                    bool worn = inv.SlotTypes[i] is not (InvSlotType.Any or InvSlotType.LeftHand or InvSlotType.RightHand);
                    if (!HomeScope.Recorded(item, out var origin)) { continue; }
                    if (!HomeScope.MustLeaveBehind(origin, worn, worn && DivingGear.IsDivingGear(item) && DivingGear.NeedsWornGear(c))) { continue; }
                    leftBehind++;
                    var container = leftTried.Add(item) ? Storage.ContainerIn(c, item, HomePlace.Station)?.GetComponent<ItemContainer>() : null;
                    if (container == null)
                    {
                        item.Drop(c);
                        DebugConsole.NewMessage($"[CWP 哨站] {c.Name} 把哨站的 {item.Name} 放在{Storage.HullName(c.CurrentHull)}再回船", Color.LightBlue);
                        return true;
                    }
                    var move = new AIObjectiveMoveItem(c, item, manager, null, container) { DropIfFails = true, Equip = false };
                    Managed.Add(manager, move, new ManagedInfo(GearKind.Stow, $"留下{item.Name}", RecallPriority(c), Cond.None));
                    recallJobs[c] = (move, item, now);
                    DebugConsole.NewMessage($"[CWP 哨站] {c.Name} 先把哨站的 {item.Name} 收進 {container.Item.Name} 再回船", Color.LightBlue);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 2.21.0 g5: a bot in the station on its way aboard first picks up one of the sub's tanks or cells lent to a station
        /// shelf within <see cref="AlongReach"/> of its walk (full or not: left behind it would be the station's next round),
        /// while the recall's first <see cref="CriticalGrace"/> seconds last, each pickup at most <see cref="PutAwayLimit"/>
        /// seconds. False: nothing to take along (the walk aboard starts).
        /// </summary>
        private static bool TakeAlong(Character c, AIObjectiveManager manager, Hull room, double now, ref List<Item> lent)
        {
            if (now - recallAt >= CriticalGrace || c.LockHands || c.Inventory is not CharacterInventory inv) { return false; }
            lent ??= HomeScope.RecordList().Where(p => p.Value == HomePlace.Sub && !p.Key.Removed && HomeScope.PlaceOf(p.Key.Submarine) == HomePlace.Station &&
                p.Key.GetRootInventoryOwner() is not Character && HomeScope.OuterRecord(p.Key) == null && Storage.IsRefillable(p.Key, out bool battery) &&
                p.Key.Container != null && Storage.IsRefillerKind(p.Key.Container, battery)).Select(p => p.Key).ToList();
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
            if (best == null) { return false; }
            alongTried.Add(best);
            var get = new AIObjectiveGetItem(c, best, manager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false };
            Managed.Add(manager, get, new ManagedInfo(GearKind.Stow, $"帶上船{best.Name}", RecallPriority(c), Cond.None));
            recallJobs[c] = (get, best, now);
            pickups.Add(get);
            takenAlong++;
            DebugConsole.NewMessage($"[CWP 回收] {c.Name} 回船前順路帶走船上的 {best.Name}（{best.ConditionPercentage:0}%，在哨站的 {best.Container?.Name} @ {Storage.HullName(best.CurrentHull)}；留下就變哨站的了）", Color.LightBlue);
            return true;
        }

        /// <summary><see cref="TakeAlong"/> guarded: a failure in the 2.21.0 pickup costs its log line, never the walk aboard (2.20.7's path).</summary>
        private static bool TryTakeAlong(Character c, AIObjectiveManager manager, Hull room, double now, ref List<Item> lent)
        {
            // 2.21.1 (E-01, <StationFixes recall>): off and in a legacy round nothing is taken along (2.20.7).
            if (!Fixes.Recall.On) { return false; }
            try
            {
                bool took = TakeAlong(c, manager, room, now, ref lent);
                if (took) { Audit.Count("出港召回", "順路帶船上的瓶子（件）"); }
                return took;
            }
            catch (Exception e)
            {
                ModLog.Error("Departure.TakeAlong", e);
                lent = new List<Item>();
                return false;
            }
        }

        /// <summary>How far a point is from the straight walk between two points (px).</summary>
        private static float DistanceToWalk(Vector2 p, Vector2 from, Vector2 to)
        {
            var line = to - from;
            float t = line.LengthSquared() < 1f ? 0f : MathHelper.Clamp(Vector2.Dot(p - from, line) / line.LengthSquared(), 0f, 1f);
            return Vector2.Distance(p, from + line * t);
        }

        /// <summary>The bot's current work is life-critical in the station (what it is, in words), or null.</summary>
        private static string LifeJob(Character c, AIObjectiveManager manager)
        {
            if (BuddyAid.IsHelping(c)) { return "救人"; }
            var objective = manager.CurrentObjective;
            for (int depth = 0; objective != null && depth < 8; depth++)
            {
                switch (objective)
                {
                    case AIObjectiveRefuel refuel when refuel.Critical: return "換氧氣瓶";
                    // 2.20.7: the station's machines topped up before it is left alone until the next visit.
                    case AIObjectiveRefuel refuel when refuel.Leaving && !refuel.Swapped: return $"把{refuel.Machine.Name}補滿";
                    case AIObjectiveRescue: return "救人";
                    case AIObjectiveExtinguishFire fire when HomeScope.PlaceOf(fire.targetHull?.Submarine) == HomePlace.Station: return "滅火";
                    case AIObjectiveFixLeak fix when DamageControl.StationCritical(fix.Leak): return "補洞";
                    case AIObjectiveRepairItem repair when DamageControl.StationLifeSupport(repair.Item): return $"修{repair.Item.Name}";
                }
                objective = objective.CurrentSubObjective;
            }
            return null;
        }

        /// <summary>cwp_status: the recall (only with an own station).</summary>
        internal static string RecallSummary() =>
            HomeScope.Station == null ? "" :
            $"出航召回：{(Recalling ? $"進行中（{Timing.TotalTime - recallAt:0} 秒，回船中 {recallJobs.Count} 人、做完救命工作再上船 {staying.Count} 人）" : recall == RecallState.Undocked ? "已離港" : "沒有")}" +
            $"｜召回 {recalls} 次、留下哨站的東西 {leftBehind} 件、順路帶回船上的東西 {takenAlong} 件";
    }
}
