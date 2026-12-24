using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The mining side of a haul: what to mine, getting ready aboard, when to set out, cutting.</summary>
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
        private double nextRefill, nextReadyCheck, outSince;
        private int trips;
        private bool goHome, ready;
        /// <summary>Waiting aboard for a hostile out there, and whether the player insisted (<see cref="Mining.Create"/>).</summary>
        private readonly MineWait wait = new MineWait();
        internal MineWait Wait => wait;
        /// <summary>Which mining order this is ("sub", "near"): the same one again while it waits means "go now".</summary>
        internal string SiteKind;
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
        internal bool LeftBehind(CarryEntry entry) => !Resting && leftBehind.Any(entry.Matches);

        internal void Mine(Character orderGiver, Func<Item, bool> where, string label)
        {
            giver = orderGiver;
            site = where;
            siteLabel = label;
            Refill(GameClock.Now);
            if (RestIfNothing()) { return; }
            TellFound();
        }

        /// <summary>What the list holds now, said once (the order, or the end of a rest).</summary>
        private void TellFound()
        {
            string label = siteLabel;
            int plants = queue.Count(Gathering.ByHand);
            Haul.Log(character, $"接到採礦：{label}，找到 {queue.Count(Escort.IsAttachedMineral) - plants} 個礦{(plants > 0 ? $"、{plants} 株植物（徒手採）" : "")}{(queue.Count >= Haul.MaxQueue ? "（先排這些，採完再找）" : "")}");
            if (wait.Insist && queue.Count > 0)
            {
                Haul.Log(character, "同樣的採礦指令又下了一次（還在等敵人離開）→ 不等了，這個指令不再因為敵人留在船上或回船（原版的自衛、逃跑照常）", Color.Orange);
                Speech.Say(character, Talk.Report, Topic.Escort, "好，不等了，我現在就出去。", $"cwpmine{character.ID}", 10f);
                return;
            }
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
                if (!goHome) { LookOutside(now); }
                if (!goHome && DivingGear.WornDivingGear(character, out float level) != null && level < TankLow)
                {
                    var spare = Escort.SpareTank(character, SpareGood);
                    if (spare != null && Escort.SwapTank(character, character, spare) is string done) { Haul.Log(character, $"氧氣剩 {level:0}% → {done}"); }
                    else { HeadHome($"氧氣剩 {level:0}%", now, danger: false); }
                }
                if (!goHome) { return false; }
                // Return drops the other jobs itself: dropped here, the way out of a wreck began anew every frame and never went anywhere.
                Return();
                return true;
            }
            outSince = 0.0;
            // Ore first into the cabinets, then out again. Latched until it is all put away: half out of the hatch it goes on
            // home (2.23.0: it took the next thing on the list and turned around for lack of a cutter, 48 times in 72 s).
            if (carried.Count > 0)
            {
                goHome = true;
                Deliver(deltaTime);
                return true;
            }
            if (goHome)
            {
                goHome = false;
                ready = false;
                nextReadyCheck = 0;
            }
            if (!queue.Any(i => Fetchable(i))) { return false; }
            // One wait at a time: this still runs for a few frames until the priority of 0 takes effect.
            if (BeforeSettingOut(now)) { return true; }
            if (wait.Waiting(now))
            {
                ready = false;
                ClearJobs(null);
                return true;
            }
            if (ready && !CutterMissing(now)) { return false; }
            ready = false;
            return Prepare(now);
        }

        /// <summary>A mineral that needs a cutter (plants and loose things are taken by hand).</summary>
        private static bool NeedsCutter(Item item) => Escort.IsAttachedMineral(item) && !Gathering.ByHand(item);

        /// <summary>Only minerals are left on the list and the bot has nothing to cut them with: it gets ready again before it sets out.</summary>
        private bool CutterMissing(double now)
        {
            bool ore = false;
            foreach (var i in queue)
            {
                if (!Fetchable(i) || (failed.TryGetValue(i, out double until) && now < until)) { continue; }
                if (!NeedsCutter(i)) { return false; }
                ore = true;
            }
            return ore && !Cutters.CanCut(character);
        }
    }
}
