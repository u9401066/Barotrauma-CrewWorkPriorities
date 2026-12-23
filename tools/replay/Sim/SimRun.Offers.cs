// The crew simulator: the tasks as the board's offers. The stakes are the mod's rules where Domain has them (patients: CareStakes;
// fires: FireStake and FireClock); a hole's, a device's and a post's stake is written after its publisher above Domain (named
// beside each), with the same weights.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What is offered this second, and what a hand needs for it.</summary>
    internal sealed partial class SimRun
    {
        private readonly List<WorkOffer> offers = new List<WorkOffer>();
        private readonly Dictionary<WorkKey, SimTask> taskOf = new Dictionary<WorkKey, SimTask>();
        /// <summary>Seconds until the crew knows of something and somebody is asked (a breach: 4 s from seen to sent, 12-22; the solve takes the fourth).</summary>
        private const double KnownAfter = 3.0;

        /// <summary>Something is wrong with the ship or outside it: no new chores meanwhile (the chores' gate, ShipGate.Chores).</summary>
        private bool Alarm => fight != null || tasks.Any(t => !t.Over && (t.Kind == SimKind.Seal || t.Kind == SimKind.Fire));

        /// <summary>This second's offers of the kinds the board solves.</summary>
        private void Publish()
        {
            offers.Clear();
            taskOf.Clear();
            bool alarm = Alarm;
            var w = tune.W;
            foreach (var t in tasks)
            {
                if (t.Over || now - t.Born < KnownAfter || PlayerDoes(t)) { continue; }
                switch (t.Kind)
                {
                    case SimKind.Seal: OfferHole(t, w); break;
                    case SimKind.Fire: OfferFire(t, w); break;
                    case SimKind.Care: OfferCare(t, w); break;
                    // Dispatch.PublishItem: DeviceLives by what is broken, everyone aboard.
                    case SimKind.Device:
                    case SimKind.Rods:
                        bool power = t.Kind == SimKind.Rods || t.Device.Kind == "reactor" || t.Device.Kind == "junction";
                        float lives = Aboard * (power ? w.DeviceLivesPower : t.Device.Kind == "pump" ? w.DeviceLivesPumps : w.DeviceLives);
                        float d = t.Kind == SimKind.Rods ? t.Left : (1f - cond[t.Device.Id]) / RepairPace;
                        Offer(t, 0, 300f, Clock(t), WorkClass.Ship, new Stake(Layer.Ship, lives, w.LifeQ, d), floor: true);
                        break;
                    case SimKind.Helm: Offer(t, 0, 40f, float.PositiveInfinity, WorkClass.Station, null); break;
                    case SimKind.Reserve: Offer(t, 0, tune.ReserveValue, float.PositiveInfinity, WorkClass.Station, null); break;
                    case SimKind.Stock:
                        // StockLedger.Jobs: a missing unit is worth its reserve lives, beside the job's points.
                        float missing = t.Store < 0 ? 0f : Math.Max(0f, StoreLow[t.Store] - store[t.Store]);
                        float saves = t.Store == (int)SimStore.WeldFuel ? w.ReserveLivesWeldFuel : w.ReserveLivesOther;
                        // Rounds are carried in a fight too (TurretAmmo's runner); everything else waits for quiet.
                        bool rounds = t.Store == (int)SimStore.Ammunition;
                        if (!alarm || rounds) { Offer(t, 0, 10f, float.PositiveInfinity, rounds && alarm ? WorkClass.Station : WorkClass.Upkeep, new Stake(Layer.Rest, 0f, 0f, t.Left, missing * saves, t.Points)); }
                        break;
                    case SimKind.Look: Offer(t, 0, 10f, float.PositiveInfinity, WorkClass.Upkeep, new Stake(Layer.Rest, 0f, 0f, w.DefaultWork, points: t.Points)); break;
                    case SimKind.Asked: Offer(t, 0, t.Points, float.PositiveInfinity, WorkClass.Support, null, needs: WorkNeeds.ForPlayer); break;
                    case SimKind.Chore: if (!alarm) { Offer(t, 0, t.Points, float.PositiveInfinity, WorkClass.Chore, null); } break;
                }
            }
        }

        private float Clock(SimTask t) => double.IsInfinity(t.Deadline) ? float.PositiveInfinity : (float)(t.Deadline - now);

        private void Offer(SimTask t, int slot, float value, float clock, WorkClass cls, Stake? stake, bool floor = false, WorkNeeds needs = WorkNeeds.None)
        {
            var key = t.Key(slot);
            offers.Add(new WorkOffer(key, "", "", value, clock, t.Room + 1, cls, needs, t.Standing ? Continuity.Continuous : Continuity.Discrete, floor: floor, stake: stake));
            taskOf[key] = t;
        }

        /// <summary>A hole (Dispatch.PublishSeal): the people of its compartment, or everyone when the boat goes down first; its share of the inflow; the time to weld it.</summary>
        private void OfferHole(SimTask t, Weights w)
        {
            int p = boat.Rooms[t.Room].Pool;
            float comes = Inflow(p), net = comes - Pumps(p), all = 0f, weight = 0f;
            for (int q = 0; q < boat.Pools; q++) { all += Math.Max(0f, Inflow(q) - Pumps(q)); weight += water[q]; }
            float fills = net > 0f ? (boat.PoolVolume[p] - water[p]) / net : float.PositiveInfinity;
            float sinks = all > 0f || heavy > 0 ? Math.Max(0f, boat.DryVolume * HeavyShare - weight) / Math.Max(1f, all) + SinkSeconds - heavy : float.PositiveInfinity;
            bool everyone = sinks <= fills || boat.PoolTank[p];
            float lives = (everyone ? Aboard * w.ShipLossShareSink : hands.Count(h => !h.Dead && boat.Rooms[h.Room].Pool == p)) * (comes > 0f ? Math.Min(1f, t.Flow * t.Open / comes) : 0f);
            float d = t.Open * t.Size * WeldSeconds;
            var stake = new Stake(Layer.Ship, lives, w.LifeQ, d, uses: new StockUse(new StockId(StockKind.WeldFuel), d));
            Offer(t, 0, 300f, Math.Min(fills, sinks), WorkClass.Ship, stake, floor: true, needs: WorkNeeds.BothHands | WorkNeeds.Welder);
        }

        /// <summary>A fire: one offer per hand it needs (FireSafety.HandsNeeded, at most three), the stake split by HandShare (FireFighting.Board).</summary>
        private void OfferFire(SimTask t, Weights w)
        {
            const float within = 8f;
            int r = t.Room;
            t.Hands = Math.Clamp((int)Math.Ceiling((fire[r] / within + Growth) / Extinguisher), 1, 3);
            float clock = Math.Max(FireClock.Least, Math.Min(60f, FireSecondsLeft(r))), fight = fire[r] / Math.Max(1f, t.Hands * Extinguisher - Growth);
            int here = hands.Count(h => !h.Dead && h.Room == r && h.Doing?.Task != t);
            bool trapped = hands.Any(h => !h.Dead && h.Room == r && !Able(h));
            int open = boat.Ways.Count(x => !x.Door && (x.A == r || x.B == r));
            float spread = open == 0 ? 0f : FireStake.SpreadShare(FireStake.SpreadChance(fight + 15f, 0f), open, boat.Rooms.Length);
            float devices = boat.Devices.Any(d => d.Room == r && (d.Kind == "reactor" || d.Kind == "oxygen")) ? w.DeviceLives * Aboard : 0f;
            float lives = FireStake.Lives(new FireReading(here, 0f, FireStake.HarmChance(fight, clock), devices, spread, trapped), w, Aboard);
            var cls = trapped ? WorkClass.Life : WorkClass.Ship;
            for (int slot = 0; slot < t.Hands; slot++)
            {
                var stake = new Stake(trapped ? Layer.Life : Layer.Ship, lives * w.HandShare(slot), w.LifeQ, w.WorkFireTeam);
                Offer(t, slot, LeaseRules.ClassValue(cls), clock, cls, stake, floor: true, needs: WorkNeeds.BothHands);
            }
        }

        /// <summary>A patient, by the mod's own table (CareStakes.Of): a clock is a life, without one he waits with his points.</summary>
        private void OfferCare(SimTask t, Weights w)
        {
            double left = t.Deadline - now;
            bool life = !double.IsInfinity(left);
            var stake = CareStakes.Of(new CareOutlook(life, left, double.PositiveInfinity, false, false, t.Points), w, out float clock);
            var cls = life ? WorkClass.Life : WorkClass.Support;
            Offer(t, 0, LeaseRules.ClassValue(cls), clock, cls, stake, needs: t.Patient.Player ? WorkNeeds.BothHands | WorkNeeds.ForPlayer : WorkNeeds.BothHands);
        }

        /// <summary>
        /// One hand's appraisal of one offer: the chart's walk, the risk of a burning room, the absence of the only medic and the
        /// welding fuel below its reserve (after HazardMap), and who can't do it at all (after each kind's own test).
        /// </summary>
        private Appraisal Appraise(SimHand h, in WorkOffer offer, SimTask t)
        {
            var w = tune.W;
            if (t.Patient == h) { return Appraisal.Blocked("the patient"); }
            if ((t.Kind == SimKind.Device || t.Kind == SimKind.Rods) && h.Engineering < 40f && repairers > 0) { return Appraisal.Blocked("not skilled enough"); }
            if (t.Kind == SimKind.Care && h.Medical < 30f && t.Deadline - now > 90.0 && caregivers > (t.Patient.Medical >= 30f && !t.Patient.Player && Able(t.Patient) ? 1 : 0)) { return Appraisal.Blocked("no caregiver"); }
            if (t.Kind == SimKind.Reserve)
            {
                // Gunnery.StandbyCost: the best repair hands first, by skill as if it were seconds; the medic, whom no gun gets, before the others.
                float cost = (100f - h.Engineering) * tune.ReserveSkill + (h == soleMedic ? 0f : 100f);
                return IsGunner(h) ? Appraisal.Blocked("at a gun") : new Appraisal(cost, false, 0f, default, 0f, 0f);
            }
            float walk = Way(h, t.Room, t.X, t.Y);
            if (float.IsInfinity(walk)) { return Appraisal.Blocked(Value.NoWay); }
            float work = offer.Stake.Explicit ? offer.Stake.WorkSeconds : w.DefaultWork, tau = walk;
            if (t.Kind == SimKind.Care) { tau = CareStakes.TreatSeconds(walk, CareStakes.SkillChance(h.Medical, 40f, false, w), w); }
            float burn = t.Kind == SimKind.Fire || fire[t.Room] <= 0f ? 0f : Risk.Dose(w.BurnPerSize * fire[t.Room] * work, 100f);
            var parts = new RiskParts(0f, 0f, 0f, burn, 0f, 0f, 0f);
            bool medic = h == soleMedic;
            float away = t.Kind == SimKind.Care || !medic ? 0f : (fight != null ? w.CasualtyRateCombat : w.CasualtyRateCalm) * (2f * tau + work) / 60f * w.UntreatedDeath;
            float stock = 0f;
            if (t.Kind == SimKind.Seal)
            {
                float used = work / WeldPerTank, after = store[(int)SimStore.WeldFuel] - used;
                stock = after >= w.ReserveWeldFuelTanks ? 0f : w.ReserveLivesWeldFuel * used / (1f + Math.Max(0f, after));
            }
            float alone = (medic ? w.SoleSkillMedical : 0f) + (h == soleMechanic ? w.SoleSkillMechanical : 0f) + (h == soleElectrician ? w.SoleSkillElectrical : 0f);
            return new Appraisal(tau, false, Risk.Total(parts, alone), parts, away, stock);
        }

        /// <summary>The only ones awake with a skill (null: none or several; HazardMap.Crew), bots who can repair and treat; read once a second.</summary>
        private SimHand soleMedic, soleMechanic, soleElectrician;
        private int repairers, caregivers;

        private void Skills()
        {
            SimHand Only(Func<SimHand, float> skill)
            {
                SimHand found = null;
                foreach (var h in hands)
                {
                    if (!Able(h) || skill(h) < tune.W.SkillHolder) { continue; }
                    if (found != null) { return null; }
                    found = h;
                }
                return found;
            }
            (soleMedic, soleMechanic, soleElectrician) = (Only(h => h.Medical), Only(h => h.Mechanical), Only(h => h.Electrical));
            (repairers, caregivers) = (0, 0);
            foreach (var h in hands)
            {
                if (h.Player || !Able(h)) { continue; }
                if (h.Engineering >= 40f) { repairers++; }
                if (h.Medical >= 30f) { caregivers++; }
            }
        }
    }
}
