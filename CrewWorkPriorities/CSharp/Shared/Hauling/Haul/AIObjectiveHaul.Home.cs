using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The way home, and putting things away.</summary>
    internal sealed partial class AIObjectiveHaul
    {
        private void Deliver(float deltaTime)
        {
            // Put away on the crew sub only: through our joined station it is home but not where the loot goes (stowed
            // there it would become the station's, and the sub never draws on it).
            if (!OnSub)
            {
                Return();
                return;
            }
            Stow();
        }

        /// <summary>In a room of a crew sub (where the haul is put away).</summary>
        private bool OnSub => character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine);

        private const double StowRetry = 1.0;
        private const int MaxStowFailures = 3;
        /// <summary>No cabinet: this long to get to a dry room, then down where it is (never standing there for good).</summary>
        private const double DryTime = 40.0;
        private Item dryItem;
        private double dryUntil;
        private double nextStow;
        private readonly Dictionary<Item, int> stowFailures = new Dictionary<Item, int>();
        /// <summary>Doesn't go into a cabinet: down in a dry room.</summary>
        private readonly HashSet<Item> noCabinet = new HashSet<Item>();

        /// <summary>No way out of the wreck found: looked for again after this (s).</summary>
        private const double LeaveRetry = 6.0;
        private double nextLeave;

        private void Return()
        {
            if (ClearingOut()) { return; }
            // Out of a wreck first; out in the water, home (rock in the way: the route module steers).
            if (character.CurrentHull != null && !HomeScope.IsHome(character.Submarine) &&
                !(character.Submarine != null && Submarine.MainSub != null && character.Submarine.IsConnectedTo(Submarine.MainSub)))
            {
                ClearJobs(leave);
                // R20 instance: this haul's next look for a way out of a wreck (none found: it looked, and said so, every frame)
                if (GameClock.Now < nextLeave) { return; }
                TryAddSubObjective(ref leave,
                    () => new AIObjectiveLeaveSub(character, objectiveManager, () => Submarine.MainSub?.WorldPosition ?? character.WorldPosition, null, $"帶著 {carried.Count} 件回船"),
                    onCompleted: () => RemoveSubObjective(ref leave),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref leave);
                        nextLeave = GameClock.Now + LeaveRetry;
                    });
                return;
            }
            var hull = HomeHull();
            ClearJobs(home);
            if (hull == null) { return; }
            if (home != null && home.Target != hull) { RemoveSubObjective(ref home); }
            TryAddSubObjective(ref home,
                () => new AIObjectiveGoTo(hull, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 200f)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                    // From just outside a small hatch room it's close enough to the centre: that isn't in yet.
                    requiredCondition = () => character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine)
                },
                onCompleted: () => RemoveSubObjective(ref home),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref home);
                    badEntries[hull] = GameClock.Now + EntryRest;
                    entry = null;
                });
        }

        private void Stow()
        {
            // Aboard: one item at a time into its cabinet (the big one first: the hands are needed for the rest).
            var item = stowTarget != null && carried.Contains(stowTarget) ? stowTarget : carried.OrderBy(i => Haul.HandsOnly(i) ? 0 : 1).First();
            if (stow != null && (stow.item != item || !subObjectives.Contains(stow))) { RemoveSubObjective(ref stow); }
            if (stow != null)
            {
                ClearJobs(stow);
                // Interrupted (half out of a hatch it always is), vanilla drops what it holds right there: kept on the bot.
                if (stow.moveItemObjective != null) { stow.moveItemObjective.DropIfFails = false; }
                return;
            }
            // R20 instance: this haul's stow retry
            if (GameClock.Now < nextStow) { return; }
            stowTarget = item;
            var container = noCabinet.Contains(item) ? null : IsSalvage ? SalvageContainer(item) : Storage.ContainerFor(character, item);
            if (container == null)
            {
                // No cabinet has room (the suit lockers full, say): aboard and out of the way beats out there.
                var room = DryRoom();
                if (dryItem != item)
                {
                    dryItem = item;
                    dryUntil = GameClock.Now + DryTime;
                }
                if (room == null || GameClock.Now > dryUntil || (character.CurrentHull is Hull here && !Escort.IsExit(here) && OutsideRescue.Settled(here)))
                {
                    item.Drop(character);
                    carried.Remove(item);
                    stowTarget = null;
                    dropped++;
                    Haul.Log(character, $"沒有櫃子放得下 {item.Name} → 放在 {Storage.HullName(character.CurrentHull)} 的地上｜{Status}", Color.Orange);
                    return;
                }
                ClearJobs(home);
                TryAddSubObjective(ref home,
                    () => new AIObjectiveGoTo(Spot(room), character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                    {
                        SpeakIfFails = false,
                        // Its centre can be close by from the room next to it (a hatch room, say): really in it.
                        requiredCondition = () => character.CurrentHull == room
                    },
                    onCompleted: () => RemoveSubObjective(ref home),
                    onAbandon: () => RemoveSubObjective(ref home));
                return;
            }
            ClearJobs(null);
            var target = container.GetComponent<ItemContainer>();
            var stowing = item;
            TryAddSubObjective(ref stow, () => new AIObjectiveCleanupItem(stowing, character, objectiveManager) { PreferredContainer = target },
                onCompleted: () => Stowed(stowing),
                onAbandon: () => Stowed(stowing));
        }

        private void Stowed(Item item)
        {
            RemoveSubObjective(ref stow);
            stowTarget = null;
            if (item.Removed || item.GetRootInventoryOwner() != character)
            {
                int put = Settle();
                Haul.Log(character, $"{item.Name}{(put > 1 ? $"×{put}" : "")} 收進 {item.Container?.Name ?? "?"}｜{Status}");
                return;
            }
            // Cleaning up isn't allowed outside: half out of the hatch it's dropped at once, that says nothing about the
            // cabinet. Not down there either (the hatch opens and it's gone): tried again, then in a dry room further in.
            nextStow = GameClock.Now + StowRetry;
            if (!OnSub) { return; }
            stowFailures.TryGetValue(item, out int failures);
            stowFailures[item] = ++failures;
            if (failures < MaxStowFailures) { return; }
            if (noCabinet.Add(item)) { Haul.Log(character, $"{item.Name} 試了 {failures} 次都收不進櫃子 → 帶到乾燥的房間放下", Color.Orange); }
        }

        /// <summary>The way in it is heading for is looked at again after this (s).</summary>
        private const double EntryAge = 5.0;
        /// <summary>A way in it couldn't get to: another one for this long (s).</summary>
        private const double EntryRest = 60.0;
        private Hull entry;
        private double entryAt = double.NegativeInfinity;
        private readonly Dictionary<Hull, double> badEntries = new Dictionary<Hull, double>();

        /// <summary>
        /// A way into our main sub nearest to the bot (it swims through the gap; vanilla manages the last few metres). It keeps to the one it is
        /// on the way to while that is one. All of them resting: the nearest is tried again, never a room without a way in (the path ends in the
        /// water under it, and the bot hangs there). Such a room only when the sub has no way in at all.
        /// </summary>
        private Hull HomeHull()
        {
            double now = GameClock.Now;
            if (entry != null && !entry.Removed && now - entryAt < EntryAge) { return entry; }
            entryAt = now;
            if (entry != null && !entry.Removed && home != null && AIObjectiveLeaveSub.WayThrough(entry, character)) { return entry; }
            entry = Haul.EntryHull(character, h => !(badEntries.TryGetValue(h, out double until) && now < until) && AIObjectiveLeaveSub.WayThrough(h, character));
            if (entry == null && badEntries.Count > 0)
            {
                badEntries.Clear();
                entry = Haul.EntryHull(character, h => AIObjectiveLeaveSub.WayThrough(h, character));
            }
            entry ??= Haul.EntryHull(character);
            return entry;
        }

        /// <summary>A waypoint on the floor of the room, near its middle (not at a door or ladder); else the room.</summary>
        private static ISpatialEntity Spot(Hull room)
        {
            WayPoint best = null;
            float bestDistance = float.MaxValue;
            foreach (var w in WayPoint.WayPointList)
            {
                if (w.CurrentHull != room || w.Ladders != null || w.ConnectedGap != null || w.ConnectedDoor != null) { continue; }
                float d = Math.Abs(w.WorldPosition.X - room.WorldPosition.X);
                if (d >= bestDistance) { continue; }
                best = w;
                bestDistance = d;
            }
            return (ISpatialEntity)best ?? room;
        }

        private Hull DryRoom()
        {
            Hull best = null;
            float bestDistance = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !WorldState.IsCrewSub(hull.Submarine) || Escort.IsExit(hull) || !OutsideRescue.Settled(hull)) { continue; }
                float d = Vector2.DistanceSquared(hull.WorldPosition, character.WorldPosition);
                if (d < bestDistance)
                {
                    best = hull;
                    bestDistance = d;
                }
            }
            return best;
        }

        private void Finish(string why = null)
        {
            if (finished) { return; }
            finished = true;
            int mined = cutLoose.Count;
            bool mining = IsMining || mined > 0 || trips > 0;
            ClearJobs(null);
            IsCompleted = true;
            // 2.22.7 (K3): a salvage haul has no order to dismiss and no one to report to (the board job speaks).
            if (IsSalvage)
            {
                FinishSalvage(why);
                return;
            }
            var (taken, left) = CutElsewhere();
            // One it failed at first and got later isn't missing, nor one somebody else has; what it cut loose and left is counted in left.
            int missed = failed.Keys.Count(i => !handled.Contains(i) && !cutLoose.Contains(i) && !i.Removed && Fetchable(i));
            string what = mining ? $"採礦{(why == null ? "完成" : "結束")}（{siteLabel ?? "指定的礦"}）：採下 {mined} 個" : "搬運完成：";
            string summary = $"{what}{(mining ? "，" : "")}收好 {stowed} 件{(dropped > 0 ? $"、{dropped} 件沒櫃子放得下放在地上" : "")}{(taken > 0 ? $"、{taken} 個被別人拿走" : "")}{(left > 0 ? $"、{left} 個還在外面" : "")}{(missed > 0 ? $"、{missed} 件拿不到或採不到" : "")}{(why == null ? "" : $"｜{why}")}";
            Haul.Log(character, summary, why == null ? null : Color.Orange);
            string name = giver != null ? giver.DisplayName + "，" : "";
            // "Mined out" only when it is: with pieces left there the player would take it for done and move on.
            string still = missed + left > 0 ? Lines.Get("mine.missed", "還有 [n] 個我拿不到，還留在那裡。", ("n", $"{missed + left}")) : null;
            string others = taken > 0 ? Lines.Get("mine.taken", "其中 [n] 個別人拿走了。", ("n", $"{taken}")) : "";
            Speech.Say(character, Talk.Report, Topic.Escort,
                why != null ? $"{name}{why}，我先不採了。"
                : still != null ? (mining ? $"{name}採下 {mined} 個，收好 {stowed} 件。{others}{still}" : $"{name}收好 {stowed} 件。{still}")
                : mining ? $"{name}礦採完了，採下 {mined} 個，收好 {stowed} 件。{others}" : $"{name}東西搬完了，收好 {stowed} 件。",
                $"cwphauldone{character.ID}", 10f);
            // The order is done: back to the one it had before (an escort carries on escorting).
            var order = objectiveManager.CurrentOrders.FirstOrDefault(o => o?.Objective == this);
            if (order != null) { Haul.OrderDone(character, objectiveManager, order); }
        }

        public override void Reset()
        {
            base.Reset();
            fetch = null;
            leave = null;
            home = null;
            stow = null;
            suitUp = null;
            cut = null;
            prepare = null;
            ready = false;
        }
    }
}
