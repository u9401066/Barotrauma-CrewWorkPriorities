using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What comes first: rooms from the most important outward, devices by what their loss costs.</summary>
    internal static partial class DamageControl
    {
        /// <summary>
        /// The base is every livable room (dry, breathable, no fire); if none is left, the least flooded ones.
        /// Every other room gets its distance in rooms from the base. Returns false when no dry room is left.
        /// </summary>
        private static bool MapRings(List<Hull> hulls)
        {
            if (hulls.Count == 0) { return true; }
            var members = new HashSet<Hull>(hulls);
            bool Livable(Hull h) => Awareness.Water(h) < DryWater && Awareness.Oxygen(h) >= LowOxygen && !Awareness.Known(Awareness.Kind.Fire, h);
            // 2.21.1 (WP10, stale): not from a room nobody has seen lately (unknown is not dry), unless no room seen lately is
            // livable: then as 2.21.0 (an unseen room counts), so damage control never declares the sub flooded for it.
            var seeds = hulls.Where(h => Livable(h) && !Awareness.Unknown(h)).ToList();
            if (seeds.Count == 0) { seeds = hulls.Where(Livable).ToList(); }
            bool dry = seeds.Count > 0;
            if (!dry)
            {
                float least = hulls.Min(h => Awareness.Water(h));
                seeds = hulls.Where(h => Awareness.Water(h) <= least + 10f).ToList();
            }
            var queue = new Queue<Hull>();
            foreach (var hull in seeds)
            {
                rings[hull] = 0;
                queue.Enqueue(hull);
            }
            while (queue.Count > 0)
            {
                var hull = queue.Dequeue();
                int next = rings[hull] + 1;
                foreach (var gap in hull.ConnectedGaps)
                {
                    foreach (var entity in gap.linkedTo)
                    {
                        if (entity is Hull other && members.Contains(other) && !rings.ContainsKey(other))
                        {
                            rings[other] = next;
                            queue.Enqueue(other);
                        }
                    }
                }
            }
            return dry;
        }

        /// <summary>Critical devices that no available bot is skilled enough to repair on its own.</summary>
        private static void FindEmergencies()
        {
            var crew = new List<(Character Bot, AIObjectiveRepairItems Repair)>();
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                var repair = manager.CurrentOrder as AIObjectiveRepairItems ?? manager.GetObjective<AIObjectiveRepairItems>();
                if (repair != null) { crew.Add((c, repair)); }
            }
            foreach (var item in Item.RepairableItems)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || !IsCritical(item)) { continue; }
                if (!item.Repairables.Any(r => r.IsBelowRepairThreshold) || !Awareness.Known(Awareness.Kind.Device, item)) { continue; }
                if (item.Condition <= 0f && Loss(item) >= FailingLoss && !WaitsForPumps(item)) { outages.Add(item); }
                if (crew.Any(f => Covers(f.Repair, item) && Success(f.Bot, item) >= AIObjectiveRepairItems.RequiredSuccessFactor)) { continue; }
                emergency.Add(item);
            }
        }

        public static bool IsEmergency(Item item) => item != null && emergency.Contains(item);

        /// <summary>Power, propulsion, navigation and life support (the job file's repair weights ≥ 2, plus batteries).</summary>
        public static bool IsCritical(Item item) => Describe(item).Critical;

        public static bool IsReactor(Item item) => Describe(item).Part == Part.Reactor;

        /// <summary>
        /// Option A: share of the device's function lost at its current condition (0 = works fully, 1 = out), not just
        /// its damage. Oxygen output falls with condition squared, pump flow only halves, engine force follows condition;
        /// junction boxes and batteries conduct until they break, and the reactor's output doesn't depend on condition
        /// (a worn one is only a risk). A dead junction box/battery off the reactor → pump/oxygen path counts half.
        /// </summary>
        public static float Loss(Item item)
        {
            var info = Describe(item);
            if (item.Condition <= 0f) { return info.Part == Part.Link && !supplyPath.Contains(item) ? OffPathLoss : 1f; }
            float c = item.MaxCondition > 0f ? MathHelper.Clamp(item.Condition / item.MaxCondition, 0f, 1f) : 1f;
            switch (info.Part)
            {
                case Part.Link: return 0f;
                case Part.Oxygen: return 1f - c * c;
                case Part.Pump:
                case Part.Reactor: return 0.5f * (1f - c);
                default: return 1f - c;
            }
        }

        /// <summary>
        /// Outside damage control: how much of vanilla's damage-based priority the device keeps (0.5-1). One that
        /// still works fully (a worn junction box) waits behind one that is losing output at the same damage.
        /// </summary>
        public static float Urgency(Item item)
        {
            if (item == null || item.MaxCondition <= 0f) { return 1f; }
            float damage = 1f - MathHelper.Clamp(item.Condition / item.MaxCondition, 0f, 1f);
            if (damage <= 0.001f) { return 1f; }
            return MathHelper.Clamp(0.5f + 0.5f * Loss(item) / damage, 0.5f, 1f);
        }

        /// <summary>A critical device that is out (on the supply path, for junction boxes and batteries) is waiting.</summary>
        public static bool HasOutage => outages.Count > 0;

        /// <summary>
        /// Option B (triage): the device in hand works again (≥ 30% and most of its function back: an oxygen generator
        /// only at 50%, its output falls with condition squared) while another critical device this bot can fix is still
        /// out, nobody is on it and it ranks higher now: claims and returns it (null = finish this one). The device in
        /// hand is set aside for this bot until nothing is out any more.
        /// </summary>
        public static Item NextOutage(Item current, Character bot, AIObjectiveRepairItems repairs)
        {
            if (outages.Count == 0 || current.ConditionPercentage < TriageCondition || !IsCritical(current) || Loss(current) >= FailingLoss) { return null; }
            double now = Timing.TotalTime;
            float currentWeight = -1f;
            Item best = null;
            float bestWeight = 0f;
            foreach (var item in outages)
            {
                if (item == current || item.Removed || item.Condition > 0f || !repairs.Targets.Contains(item)) { continue; }
                if (item.Repairables.Any(r => r.CurrentFixer != null && r.CurrentFixer != bot)) { continue; }
                if (claims.TryGetValue(item, out var claim) && claim.Bot != bot && !claim.Bot.IsDead && now - claim.Time < ClaimTime) { continue; }
                if (currentWeight < 0f) { currentWeight = ItemWeight(current); }
                float weight = ItemWeight(item);
                if (weight > currentWeight && weight > bestWeight)
                {
                    best = item;
                    bestWeight = weight;
                }
            }
            if (best != null)
            {
                claims[best] = (bot, now);
                deferred[(bot, current)] = now + DeferTime;
            }
            return best;
        }

        /// <summary>Set aside by this bot to get a device that was out running first; it comes back once none is out.</summary>
        public static bool IsDeferred(Item item, Character bot) =>
            outages.Count > 0 && deferred.TryGetValue((bot, item), out double until) && Timing.TotalTime < until;

        public static bool Covers(AIObjectiveRepairItems repair, Item item) =>
            repair.RelevantSkill.IsEmpty || item.Repairables.Any(r => r.RequiredSkills.Any(s => s.Identifier == repair.RelevantSkill));

        public static float Success(Character bot, Item item) => item.Repairables.Average(r => r.DegreeOfSuccess(bot));

        public static int Ring(Hull hull) => hull != null && rings.TryGetValue(hull, out int ring) ? ring : -1;

        private static float RingWeight(Hull hull)
        {
            int ring = Ring(hull);
            return ring < 0 ? MinWeight : Math.Max(MinWeight, (float)Math.Pow(RingFalloff, ring));
        }

        /// <summary>
        /// Power flows reactor → junction boxes/batteries → pumps → oxygen; the rest of the critical devices after.
        /// A dead junction box/battery that feeds no cut-off pump or oxygen generator isn't part of that chain.
        /// </summary>
        private static float ChainWeight(Item item)
        {
            switch (Describe(item).Part)
            {
                case Part.Reactor: return 1f;
                case Part.Link: return item.Condition <= 0f && !supplyPath.Contains(item) ? 0f : 0.75f;
                case Part.Pump: return 0.5f;
                case Part.Oxygen: return 0.25f;
                default: return 0f;
            }
        }

        /// <summary>Under water and losing condition there (junction boxes, batteries, engines…); the reactor works at any condition.</summary>
        private static bool Submerged(Item item)
        {
            if (!item.InWater || IsReactor(item)) { return false; }
            if (!waterDecay.TryGetValue(item.Prefab, out bool decays))
            {
                decays = item.GetStatusEffectsOfType(ActionType.InWater).Any(e => e.ReducesItemCondition()) ||
                    item.Components.Any(c => c.statusEffectLists != null && c.statusEffectLists.TryGetValue(ActionType.InWater, out var effects) && effects.Any(e => e.ReducesItemCondition()));
                waterDecay[item.Prefab] = decays;
            }
            return decays;
        }

        /// <summary>
        /// Corroding under water in a room that gets pumped out (not a ballast/wet room): a repair now only lasts until
        /// the water eats it again, an endless loop while the leaks stay open. It waits for the pumps, except a broken
        /// critical device once every breach is sealed (it may be what powers the pumps); with <see cref="Dispatch"/>,
        /// once its own pool is sealed (the rest of the sub needn't be).
        /// </summary>
        public static bool WaitsForPumps(Item item) =>
            Submerged(item) && item.CurrentHull is Hull hull && !hull.IsWetRoom &&
            !((Dispatch.Settings.Enabled ? PoolSealed(hull) : Breaches == 0) && item.Condition <= 0f && IsCritical(item));

        /// <summary>
        /// Restoring it goes ahead of the leaks once the base is sealed: a critical device that isn't waiting for the
        /// pumps; while breaches elsewhere still let water in, only one that lost most of its function (a dead junction
        /// box on the supply path, a pump that is out, an oxygen generator at half condition; a worn but working battery
        /// can wait until the hull is sealed).
        /// </summary>
        public static bool NeedsRestoring(Item item) =>
            IsCritical(item) && !WaitsForPumps(item) && (Breaches == 0 || Loss(item) >= FailingLoss);

        /// <summary>
        /// Ordering weight (0-1] for a leak or device: the base first, then outward. Devices: every critical system
        /// (0.55-1) before any minor device (≤ 0.3); within the critical tier half comes from the function the device
        /// lost (<see cref="Loss"/>), half from the power chain (reactor, distribution, pumps, oxygen) and ring distance.
        /// Submerged electronics wait until the room is pumped out.
        /// </summary>
        public static float Weight(AIObjective objective)
        {
            switch (objective)
            {
                // Dispatch: the most urgent pool and the biggest hole first (by rank; time shares are all 1 under 30 s).
                case AIObjectiveFixLeak fix when fix.Leak != null:
                    return Dispatch.Settings.Enabled ? LeakWeight(fix.Leak) : fix.Leak.linkedTo.OfType<Hull>().Select(RingWeight).DefaultIfEmpty(MinWeight).Max();
                case AIObjectiveRepairItem repair when repair.Item != null:
                    return Dispatch.DutyItem(repair.character) == repair.Item ? 1f : ItemWeight(repair.Item);
                default:
                    return 1f;
            }
        }

        private static float ItemWeight(Item item)
        {
            // Without reactor power or battery reserve nothing else keeps running.
            if (ReactorUrgent && IsReactor(item)) { return 1f; }
            float ring = RingWeight(item.CurrentHull);
            float weight = IsCritical(item)
                ? CriticalFloor + (1f - CriticalFloor) * (LossShare * Loss(item) + (1f - LossShare) * (ChainShare * ChainWeight(item) + (1f - ChainShare) * ring))
                : MinorWeight * ring;
            if (Submerged(item)) { weight *= SubmergedFactor; }
            return ReactorUrgent ? weight * 0.7f : weight;
        }
        /// <summary>A pool counts as wet for its idle pumps above this share of its volume (as the pump threat, DamageControl.Threats).</summary>
        private const float PumpWetShare = 0.05f;

        /// <summary>
        /// 2.22.2 (K4, ADDENDUM §3.3): the pumps someone still has to switch on (Idle: not run by signals, not ballast, working,
        /// no fire, in water and not pumping out at full) in a pool with water in it, as the pump threat counts them; with power.
        /// </summary>
        internal static void IdlePumps(List<Pump> into)
        {
            into.Clear();
            if (!HasPower) { return; }
            foreach (var item in loads)
            {
                if (item.Removed || item.GetComponent<Pump>() is not Pump pump || pump.Item.CurrentHull is not Hull hull) { continue; }
                if (!poolOf.TryGetValue(hull, out var pool) || pool.Water <= pool.Volume * PumpWetShare || !Idle(pump)) { continue; }
                into.Add(pump);
            }
        }

        /// <summary>The pump is one the pump threat still counts (switching it on is still to be done).</summary>
        internal static bool PumpIdle(Pump pump) => pump != null && !pump.Item.Removed && Idle(pump);

        /// <summary>2.22.2 (K4, §4.2): this breach's share of its pool's inflow (0..1; 1 when the pool's inflow isn't known).</summary>
        internal static float GapShare(Gap gap)
        {
            var hull = gap?.linkedTo.OfType<Hull>().FirstOrDefault();
            if (hull == null || !poolOf.TryGetValue(hull, out var pool) || pool.Inflow <= 0f) { return 1f; }
            return MathHelper.Clamp(Inflow(gap) / pool.Inflow, 0f, 1f);
        }

        /// <summary>2.22.2 (K4, §4.2): the living crew humans in the pool of <paramref name="hull"/> (the people a room-only flood threatens; boarders aren't lives to save).</summary>
        internal static int PeopleInPool(Hull hull)
        {
            if (hull == null) { return 0; }
            poolOf.TryGetValue(hull, out var pool);
            int n = 0;
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead || !c.IsHuman || c.CurrentHull == null || !Sides.IsCrew(c)) { continue; }
                if (pool != null ? pool.Hulls.Contains(c.CurrentHull) : c.CurrentHull == hull) { n++; }
            }
            return n;
        }

        /// <summary>2.22.2 (K4, §4.2): the living crew humans in rooms whose air runs out at a known time (the oxygen job's stake).</summary>
        internal static int PeopleOnAirClock()
        {
            int n = 0;
            foreach (var (hull, seconds) in airSeconds)
            {
                if (float.IsInfinity(seconds)) { continue; }
                foreach (var c in Character.CharacterList)
                {
                    if (c.CurrentHull == hull && !c.IsDead && c.IsHuman && Sides.IsCrew(c)) { n++; }
                }
            }
            return n;
        }
    }
}
