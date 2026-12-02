using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The mining side of a haul: what to mine, getting ready aboard, staying safe, cutting.</summary>
    internal sealed partial class AIObjectiveHaul
    {
        private const double RefillInterval = 5.0;
        private const double ReadyInterval = 2.0;
        private const float SuitTankGood = 60f;
        private const float TankLow = 30f;
        private const float SpareGood = 50f;
        private const float CutRange = 600f;
        private const float TravelTimeout = 120f;
        /// <summary>With a hostile about: aboard this long before looking again, at most this often without getting anything.</summary>
        private const double ThreatWait = 30.0;
        private const int MaxThreatWaits = 8;
        /// <summary>Out this long is a trip (in a hatch it bobs in and out).</summary>
        private const double TripTime = 5.0;

        /// <summary>Fills the list by itself (the mining order); null: only what was ordered.</summary>
        private Func<Item, bool> site;
        private string siteLabel;
        private double nextRefill, nextReadyCheck, waitUntil, outSince;
        private int threatWaits, mined, trips;
        private bool goHome, ready;
        private string homeReason;
        private readonly HashSet<string> skipped = new HashSet<string>();
        private readonly List<Item> clutter = new List<Item>();
        private AIObjective prepare;
        private string preparing;
        private AIObjectiveGather cut;
        private Item cutTarget;
        /// <summary>Cutting tools aboard are no use (no fuel for them, all gone): only plants this time.</summary>
        private bool plantsOnly;

        internal bool IsMining => site != null || queue.Any(Escort.IsAttachedMineral);

        /// <summary>Put away to make room for the ore: not restocked until the order is over.</summary>
        private readonly HashSet<Item> leftBehind = new HashSet<Item>();
        internal bool LeftBehind(CarryEntry entry) => leftBehind.Any(entry.Matches);

        internal void Mine(Character orderGiver, Func<Item, bool> where, string label)
        {
            giver = orderGiver;
            site = where;
            siteLabel = label;
            Refill(Timing.TotalTime);
            int plants = queue.Count(Gathering.ByHand);
            Haul.Log(character, $"接到採礦：{label}，找到 {queue.Count(Escort.IsAttachedMineral) - plants} 個礦{(plants > 0 ? $"、{plants} 株植物（徒手採）" : "")}{(queue.Count >= Haul.MaxQueue ? "（先排這些，採完再找）" : "")}");
            Speech.Say(character, Talk.Report, Topic.Escort, queue.Count > 0 ? $"好，我去採{label}的{(plants == queue.Count ? "植物" : plants > 0 ? "礦和植物" : "礦")}。" : $"{label}沒有看到礦。", $"cwpmine{character.ID}", 10f);
        }

        /// <summary>The nearest minerals of the site nobody else is after.</summary>
        private void Refill(double now)
        {
            if (site == null || now < nextRefill || queue.Count >= Haul.MaxQueue / 2) { return; }
            nextRefill = now + RefillInterval;
            var found = Mining.Minerals()
                .Where(i => site(i) && (Mining.Settings.Plants || !Gathering.ByHand(i)) && (!plantsOnly || Gathering.ByHand(i) || Haul.Loose(i)) && !queue.Contains(i) && !(failed.TryGetValue(i, out double until) && now < until) && !Haul.TargetedByOther(i, character))
                .OrderBy(i => Vector2.DistanceSquared(i.WorldPosition, character.WorldPosition))
                .Take(Haul.MaxQueue - queue.Count).ToList();
            queue.AddRange(found);
        }

        /// <summary>
        /// Before anything else on a mining trip: home when it isn't safe or the air runs low, ready before it sets out.
        /// True: handled this frame.
        /// </summary>
        private bool MiningStep(double now, float deltaTime)
        {
            Refill(now);
            if (!Aboard)
            {
                if (outSince <= 0.0) { outSince = now; }
                if (now - outSince > TripTime) { ready = false; }
                if (!goHome && Mining.Threat(character) is Character enemy) { HeadHome($"{enemy.DisplayName} 離 {Vector2.Distance(enemy.WorldPosition, character.WorldPosition) / 100f:0} 公尺", now, danger: true); }
                if (!goHome && DivingGear.WornDivingGear(character, out float level) != null && level < TankLow)
                {
                    var spare = Escort.SpareTank(character, SpareGood);
                    if (spare != null && Escort.SwapTank(character, character, spare) is string done) { Haul.Log(character, $"氧氣剩 {level:0}% → {done}"); }
                    else { HeadHome($"氧氣剩 {level:0}%", now, danger: false); }
                }
                if (!goHome) { return false; }
                ClearJobs(home);
                Return();
                return true;
            }
            outSince = 0.0;
            if (goHome)
            {
                goHome = false;
                ready = false;
                nextReadyCheck = 0;
            }
            // Ore first into the cabinets, then out again.
            if (carried.Count > 0) { return false; }
            if (!queue.Any(i => Fetchable(i))) { return false; }
            // One wait at a time: this still runs for a few frames until the priority of 0 takes effect.
            if (now >= waitUntil && (Mining.Threat(character) is Character threat ? threat.DisplayName : WorldState.InCombat || WorldState.Boarded ? "戰鬥中" : null) is string danger)
            {
                homeReason = danger;
                if (++threatWaits > MaxThreatWaits)
                {
                    Finish($"外面一直不安全（{homeReason}）");
                    return true;
                }
                waitUntil = now + ThreatWait;
                Haul.Log(character, $"外面還不安全（{danger}）→ {ThreatWait:0} 秒後再看（第 {threatWaits}/{MaxThreatWaits} 次）");
            }
            if (now < waitUntil)
            {
                ready = false;
                ClearJobs(null);
                return true;
            }
            if (ready) { return false; }
            return Prepare(now);
        }

        /// <param name="danger">Something out there to wait for; otherwise it goes again as soon as it's ready.</param>
        private void HeadHome(string reason, double now, bool danger)
        {
            goHome = true;
            if (danger)
            {
                homeReason = reason;
                waitUntil = now + ThreatWait;
            }
            Haul.Log(character, $"{reason} → 先回船（帶著 {carried.Count} 件），之後再繼續", Color.Orange);
            Speech.Say(character, Talk.Report, Topic.Escort, $"{reason}，我先回船上。", $"cwpminehome{character.ID}", 60f);
        }
    }
}
