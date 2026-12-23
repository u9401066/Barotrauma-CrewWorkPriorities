// 2.22.4 K1 (SPEC-2.22.4 §3.6 task 6, §11 T4; <RuntimeFixes slicer>): the departure check in steps. The 2.22.0 rounds
// measured 80.8-102.3 ms in one 「出航安全檢查」 call (mostly the readiness list, stepped since 2.22.2). With the frame driver
// running, the check's own reads (doors, crew, fire and water, reactors, batteries, the station, the readiness problems) are
// a spread job of a few steps; only reading happens there. What it found is reported, and the doors sent for, at the
// module's next beat (Departure.Update, a safe point in Heartbeat), within a few seconds or not at all (then a new check).
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The departure check's reads as steps (2.22.4): the synchronous check runs them all, the spread job one at a time.</summary>
    internal static partial class Departure
    {
        /// <summary>The spread job's name: its time counts where the module's did (「出航安全檢查」, RESULT depart_max).</summary>
        private const string CheckJob = "出航安全檢查";
        /// <summary>A check older than this (game seconds) when its beat comes is not reported (a new one is started).</summary>
        private const double CheckedFor = 5.0;

        /// <summary>The sliced check's findings (null: none ready), for which kind of departure, and when it was done.</summary>
        private static ref List<string> checkedStop => ref Mine.checkedStop;
        private static ref List<string> checkedNotice => ref Mine.checkedNotice;
        /// <summary>The sliced check was for leaving port (true) or the round's start (false).</summary>
        private static ref bool checkedPort => ref Mine.checkedPort;
        /// <summary>Game seconds the sliced check finished.</summary>
        private static ref double checkedAt => ref Mine.checkedAt;

        /// <summary>Starts the sliced check (when none runs): its findings wait for <see cref="TakeChecked"/>.</summary>
        private static void StartCheck(bool port, double now)
        {
            if (Spread.Running(CheckJob)) { return; }
            checkedStop = checkedNotice = null;
            Spread.Add(CheckJob, () => CheckJobPass(port), 0f, CheckedFor);
        }

        /// <summary>The spread job: every step of the check, then its findings kept for the next beat.</summary>
        private static IEnumerator CheckJobPass(bool port)
        {
            var stop = new List<string>();
            var notice = new List<string>();
            foreach (var _ in CheckSteps(port, stop, notice)) { yield return null; }
            checkedStop = stop;
            checkedNotice = notice;
            checkedPort = port;
            checkedAt = GameClock.Now;
        }

        /// <summary>The sliced check's findings, when they are for this kind of departure and recent; taken once.</summary>
        private static bool TakeChecked(bool port, double now, out (List<string> Stop, List<string> Notice) found)
        {
            found = default;
            if (checkedStop == null) { return false; }
            bool usable = checkedPort == port && now >= checkedAt && now - checkedAt <= CheckedFor;
            found = (checkedStop, checkedNotice);
            checkedStop = checkedNotice = null;
            return usable;
        }

        /// <summary>Round start: no check carried over.</summary>
        private static void ResetChecked()
        {
            checkedStop = checkedNotice = null;
            checkedAt = double.NegativeInfinity;
        }

        /// <summary>
        /// The check's reads, a step at a time: the doors to the sea; who is not aboard or out cold; fire, breaches and water;
        /// the reactors; the wounded and the batteries; the extinguishers and the station; the readiness problems away from port.
        /// </summary>
        private static IEnumerable<int> CheckSteps(bool port, List<string> stop, List<string> notice)
        {
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { yield break; }

            var open = Doorways.OpenWaysOut();
            if (open.Count > 0) { stop.Add($"通海的門開著（{string.Join("、", open.Take(4).Select(Doorways.Label))}），已派人去關"); }
            var brokenDoors = Doorways.BrokenWaysOut();
            if (brokenDoors.Count > 0) { stop.Add($"通海的門壞了（{string.Join("、", brokenDoors.Take(4).Select(Doorways.Label))}）"); }
            yield return 0;

            var crew = Character.CharacterList.Where(c => c.OnOurTeam() && c.IsHuman && !c.IsDead && !c.Removed && !WorldState.Unplaced(c)).ToList();
            var away = crew.Where(c => !WorldState.IsAboard(c, mainSub)).ToList();
            if (away.Count > 0)
            {
                // In our station during the recall: they are on their way (2.20.6).
                var called = Recalling ? away.Where(HomeScope.InStation).ToList() : new List<Character>();
                var rest = away.Except(called).ToList();
                stop.Add($"還沒上船：{(rest.Count > 0 ? Names(rest) : "")}{(rest.Count > 0 && called.Count > 0 ? "；" : "")}{(called.Count > 0 ? $"{Names(called)}（在站裡，已叫回）" : "")}");
            }
            var down = crew.Where(c => c.IsIncapacitated && !away.Contains(c)).ToList();
            if (down.Count > 0) { stop.Add($"昏迷：{Names(down)}"); }
            yield return 0;

            if (FireFighting.Active) { stop.Add("船上有火"); }
            if (DamageControl.Breaches > 0) { stop.Add($"船殼破洞 {DamageControl.Breaches} 個"); }
            var flooded = Hull.HullList.Where(h => !h.Removed && WorldState.IsCrewSub(h.Submarine) && !h.IsWetRoom && !Escort.IsExit(h) && h.WaterPercentage > FloodedPercent)
                .Select(Storage.HullName).Distinct().ToList();
            if (flooded.Count > 0) { stop.Add($"淹水：{string.Join("、", flooded.Take(4))}"); }
            yield return 0;

            // 2.22.2 (snapshot): the reactors and batteries from the per-second buckets, in the same order, instead of every item.
            foreach (var item in Items(ScanBucket.Reactor).Where(i => !i.Removed && i.Submarine == mainSub && !WorldState.IsDecor(i)))
            {
                if (item.GetComponent<Reactor>() is not Reactor reactor) { continue; }
                if (ShipFacts.IsOverheating(reactor)) { stop.Add($"{item.Name}過熱"); }
                else if (!reactor.PowerOn) { notice.Add($"{item.Name}關著"); }
            }
            yield return 0;

            var wounded = crew.Where(c => !c.IsIncapacitated && c.HealthPercentage < Wounded).ToList();
            if (wounded.Count > 0) { notice.Add($"受傷：{Names(wounded)}"); }
            var batteries = Items(ScanBucket.PowerContainer).Where(i => !i.Removed && WorldState.IsCrewSub(i.Submarine) && !WorldState.IsDecor(i) && !i.HasTag("supercapacitor".ToIdentifier()) && i.GetComponent<Pickable>() == null)
                .Select(i => i.GetComponent<PowerContainer>()).Where(p => p != null && p.GetCapacity() > 0f).ToList();
            if (batteries.Count > 0)
            {
                float charge = batteries.Sum(p => p.Charge) / batteries.Sum(p => p.GetCapacity()) * 100f;
                if (charge < LowBattery) { notice.Add($"電池只剩 {charge:0}%（{batteries.Count} 顆）"); }
            }
            yield return 0;

            if (Extinguishers.Shortage() is string shortage) { notice.Add(shortage); }
            // Our station's trouble stays behind with the sub: a notice, never a stop (2.20.6).
            if (HomeScope.Joined && FireFighting.ActiveAt(HomePlace.Station)) { notice.Add("站裡有火：留守的居民會受影響"); }
            if (HomeScope.Joined && (DamageControl.StationBreaches.Count > 0 || DamageControl.StationFlooded > 0)) { notice.Add("站裡有破洞或淹水：留守的居民會受影響"); }
            yield return 0;
            // At an outpost the checklist has been radioed already.
            if (!port) { notice.AddRange(Readiness.Problems().Where(p => !p.StartsWith("船殼破洞") && !p.StartsWith(Readiness.FuelPrefix))); }
        }

        /// <summary>The bucket's items with the snapshot on, else every item (the caller's test still decides).</summary>
        private static IEnumerable<Item> Items(ScanBucket bucket) => ItemScan.Snapshot ? ItemScan.Of(bucket) : ItemScan.World;
    }
}
