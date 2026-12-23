// The crew simulator: the guns, the watch, the helm, the repairs in passing, and the players. The seats' number under fire is the
// mod's own forecast (Domain/Ship/FightSeats and FightRepair); who sits where, the quiet alarm's rule and the reserve are written
// after Gunnery.Posts, .Balance and .Standby. Repairs in passing stand in for vanilla's repair loop, the players for people.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What the board doesn't decide.</summary>
    internal sealed partial class SimRun
    {
        /// <summary>Gunnery's numbers: under fire this long after a blow; a gunner too many stays this long; a shift of the watch (GUESS).</summary>
        private const double FireHold = 20.0, ExcessHold = 20.0, Shift = 300.0;
        /// <summary>Gun-seconds of trust, seconds per hole, the shares kept for repairs (Gunnery.Balance, .Settings).</summary>
        private const float GunTrust = 90f, MendSeconds = 12f, RepairShare = 0.4f, CrisisShare = 0.6f;
        private const int CombatGunners = 6;
        private FightSeats seats;
        private float shown, spent;
        private bool underFire;
        private double excessSince = double.NaN;

        private bool IsGunner(SimHand h) => leases.Any(l => l.Live && l.Hand == h && l.Task.Kind == SimKind.Gun && l.State != LeaseState.Parked);

        /// <summary>Gunnery.KeptAtPost: under fire only a life or a fire calls a gunner off.</summary>
        private bool KeptAtGun(SimHand h, in WorkOffer offer) => underFire && offer.Class != WorkClass.Life && offer.Key.Kind != WorkKind.FireTeam && IsGunner(h);

        /// <summary>The second's seats: the guns in an alarm, else the watch; the helm nobody holds; the repairs in passing.</summary>
        private void Seats()
        {
            underFire = fight is { Silent: false } && now - lastBlow < FireHold;
            if (fight == null) { Quiet(); }
            else if (!fight.Silent) { Guns(); }
            Helm();
            Passing();
        }

        /// <summary>The posts in an alarm: how many, who comes off, who goes.</summary>
        private void Guns()
        {
            foreach (var t in tasks.Where(t => !t.Over && t.Kind == SimKind.Watch).ToList())
            {
                // The watcher at a gun that reaches it stays where he sits (Gunnery: the watch becomes a post).
                var l = leases.FirstOrDefault(l => l.Live && l.Task == t && l.State != LeaseState.Parked);
                Finish(t, done: true);
                if (l != null && reach.Contains(t.Device)) { Seat(l.Hand, t.Device); }
            }
            var crew = hands.Where(h => !h.Player && Able(h)).ToList();
            var open = reach.Where(g => !Dark(g)).ToList();
            var posts = leases.Where(l => l.Live && l.Task.Kind == SimKind.Gun && l.State != LeaseState.Parked).ToList();
            bool leaks = tasks.Any(t => !t.Over && t.Kind == SimKind.Seal), crisis = heavy > 0;
            int reserve = tune.Reserve >= 0f ? (int)Math.Round(tune.Reserve) : crisis ? (int)Math.Round(crew.Count * CrisisShare) : leaks ? (int)Math.Round(crew.Count * RepairShare) : crew.Count >= 3 ? 1 : 0;
            int target = Math.Min(Math.Min(open.Count, Math.Max(1, crew.Count - reserve)), CombatGunners);
            bool callOff = false;
            if (underFire && tune.Reserve < 0f && open.Count > 0)
            {
                var f = Facts(crew, open, posts);
                int want = seats.Step(ref f, now), spare = FightRepair.Spare(f, target);
                callOff = seats.CallOff;
                target = Math.Min(Math.Max(want, Math.Max(Math.Min(spare, posts.Count), spare - 2)), CombatGunners);
                reserve = Math.Max(0, crew.Count - target);
            }
            Keep(reserve);
            foreach (var l in posts.Where(l => !open.Contains(l.Task.Device)).ToList()) { Finish(l.Task, done: false); posts.Remove(l); }
            if (posts.Count <= target) { excessSince = double.NaN; }
            else if (double.IsNaN(excessSince)) { excessSince = now; }
            while (posts.Count > target && (callOff || now - excessSince >= ExcessHold))
            {
                var worst = posts.OrderBy(l => l.Hand.Weapons).First();
                posts.Remove(worst);
                Finish(worst.Task, done: false);
            }
            foreach (var g in open)
            {
                if (posts.Count >= target) { break; }
                if (posts.Any(l => l.Task.Device == g)) { continue; }
                foreach (var (h, cost) in crew.Where(h => !IsGunner(h)).Select(h => (h, DraftCost(h, g))).OrderBy(x => x.Item2).ThenBy(x => x.h.Id))
                {
                    if (float.IsInfinity(cost)) { break; }
                    if (Seat(h, g) is SimLease l) { posts.Add(l); break; }
                }
            }
        }

        /// <summary>What it costs to seat a hand (Gunnery.Draft): its way, its aim, what it would leave; never from a life, the only medic last.</summary>
        private float DraftCost(SimHand h, SimDevice g)
        {
            var held = Current(h);
            float leaves = held == null ? 0f : held.Class == WorkClass.Life || held.Task.Kind == SimKind.Fire ? float.PositiveInfinity
                : held.Class == WorkClass.Ship ? (underFire ? 60f : float.PositiveInfinity) : held.Task.Kind == SimKind.Reserve ? 30f : held.Class == WorkClass.Station ? 15f : 0f;
            return Way(h, g.Room, g.X, g.Y) + (100f - h.Weapons) * 0.2f + leaves + (h == soleMedic ? 200f : 0f);
        }

        /// <summary>A hand at a gun: the post's offer (Gunnery.PostOffer and .Stakes), asked for through the lease rules.</summary>
        private SimLease Seat(SimHand h, SimDevice g)
        {
            var t = tasks.FirstOrDefault(t => !t.Over && t.Kind == SimKind.Gun && t.Device == g) ?? Add(SimKind.Gun, g.Room, g.X, g.Y, 0f, what: g.Id, when: fight.Seen);
            t.Device = g;
            var w = tune.W;
            // The planner takes a hand off its reserve before it sends it (Gunnery.DropReserve).
            if (Current(h) is SimLease r && r.Task.Kind == SimKind.Reserve) { Finish(r.Task, done: false); }
            var offer = new WorkOffer(t.Key(), "", "", underFire ? 630f : 30f, 60f, g.Room + 1, underFire ? WorkClass.Ship : WorkClass.Station, continuity: Continuity.Continuous,
                stake: new Stake(Layer.Ship, Aboard * w.PostShareGun, w.LifeQ, w.DefaultWork));
            return Take(h, t, offer, HolderOf(t.Key()));
        }

        /// <summary>The reserve's tasks: as many as hands are kept off the guns (Gunnery.PublishReserve).</summary>
        private void Keep(int reserve)
        {
            var kept = tasks.Where(t => !t.Over && t.Kind == SimKind.Reserve).ToList();
            for (int i = reserve; i < kept.Count; i++) { Finish(kept[i], done: false); }
            for (int i = kept.Count; i < reserve; i++) { Add(SimKind.Reserve, hands[0].Room, hands[0].X, hands[0].Y, 0f); }
        }

        /// <summary>What the forecast is told (Gunnery.Balance, DamageControl.FightFacts).</summary>
        private FightRepairFacts Facts(List<SimHand> crew, List<SimDevice> open, List<SimLease> posts)
        {
            float weight = water.Sum();
            var rooms = Enumerable.Range(0, boat.Pools).Where(p => !boat.PoolTank[p] || Inflow(p) > 0f || water[p] > 0f).Select(p => new FightRoom
            {
                Water = water[p], Space = boat.PoolVolume[p] - water[p], Holes = tasks.Count(t => !t.Over && t.Kind == SimKind.Seal && boat.Rooms[t.Room].Pool == p), Flow = Inflow(p), Pump = Pumps(p),
                Hit = boat.Rooms[fight.Room].Pool == p ? 1f : 0f, Tank = boat.PoolTank[p],
            }).ToArray();
            // Whole turrets as the game counts them, monsters by their vitality.
            float left = fight.Vessel ? MathF.Ceiling(fight.Work / 60f) * 60f : fight.Work;
            return new FightRepairFacts
            {
                Hands = crew.Count(h => Current(h) is not SimLease l || (l.Class != WorkClass.Life && l.Task.Kind != SimKind.Fire)), GunsReach = open.Count, GunsHeld = posts.Count(l => open.Contains(l.Task.Device)),
                GunWalk = 8f, Attacker = FightAttacker.Known, Attack = left, GunRate = FightRepair.GunRateFrom(shown, spent, GunTrust), GunProven = FightRepair.ProvenFrom(shown, spent, GunTrust),
                DamageRate = opened / 30f, NewHole = Math.Max(1f, facts.Flow[4]), MendSeconds = MendSeconds, Rooms = rooms, ToHeavy = boat.DryVolume * HeavyShare - weight, SinkSeconds = SinkSeconds - heavy,
            };
        }

        /// <summary>No alarm: the posts go; one stands watch at sea, the one who stood least first (Gunnery.Rotation).</summary>
        private void Quiet()
        {
            foreach (var t in tasks.Where(t => !t.Over && (t.Kind == SimKind.Gun || t.Kind == SimKind.Reserve)).ToList()) { Finish(t, done: true); }
            var watch = tasks.FirstOrDefault(t => !t.Over && t.Kind == SimKind.Watch);
            if (docked || o.Crew < 3) { if (watch != null) { Finish(watch, done: true); } return; }
            bool stands = watch != null && leases.Any(l => l.Live && l.Task == watch && (l.State != LeaseState.Parked || now - l.ParkedAt < 20.0));
            if (stands && now - watch.Born < Shift) { return; }
            var g = boat.Devices.Where(d => d.Kind == "gun" && !Dark(d)).OrderBy(d => dice.Next(SimStream.Pick, (long)(now / Shift), 7000 + d.Id)).FirstOrDefault();
            var next = hands.Where(h => !h.Player && Able(h) && Current(h) == null && h != soleMedic).OrderBy(h => h.Stood).ThenByDescending(h => h.Weapons).FirstOrDefault();
            if (g == null || next == null) { return; }
            if (watch != null) { Finish(watch, done: true); }
            var t2 = Add(SimKind.Watch, g.Room, g.X, g.Y, 0f, what: g.Id, when: Math.Floor(now / Shift) * Shift);
            t2.Device = g;
            Take(next, t2, new WorkOffer(t2.Key(), "", "", 5f, siteHull: g.Room + 1, cls: WorkClass.Station, continuity: Continuity.Continuous), null);
        }

        /// <summary>The helm is offered while no player holds it at sea; a player who isn't busy holds it half of the time (a bot steered 42 to 62 % of the time on 12-22).</summary>
        private void Helm()
        {
            var helm = Array.Find(boat.Devices, d => d.Kind == "helm");
            double spell = Math.Floor(now / 300.0);
            bool wanted = helm != null && !docked && !(hands.Any(h => h.Player && Able(h) && h.Doing == null) && dice.Next(SimStream.Player, (long)spell, 9000) < 0.5f);
            var t = tasks.FirstOrDefault(t => !t.Over && t.Kind == SimKind.Helm);
            if (wanted && t == null) { Add(SimKind.Helm, helm.Room, helm.X, helm.Y, 0f, what: helm.Id, when: spell * 300.0).Device = helm; }
            else if (!wanted && t != null) { Finish(t, done: true); }
        }

        /// <summary>A worn device is mended by the nearest skilled hand with nothing better to do, the reserve's too (vanilla's repair loop: above chores, below posts).</summary>
        private void Passing()
        {
            foreach (var t in tasks.Where(t => !t.Over && t.Kind == SimKind.Repair && now - t.Born >= KnownAfter && HolderOf(t.Key()) == null && !PlayerDoes(t)).ToList())
            {
                foreach (var h in hands.Where(h => !h.Player && Able(h) && h.Engineering >= 40f && (Current(h) is not SimLease l || l.Class >= WorkClass.Support || l.Task.Kind == SimKind.Reserve)).OrderBy(h => Way(h, t.Room, t.X, t.Y)).ToList())
                {
                    if (Take(h, t, new WorkOffer(t.Key(), "", "", 53f, siteHull: t.Room + 1, cls: Current(h)?.Task.Kind == SimKind.Reserve ? WorkClass.Ship : WorkClass.Support), null) != null) { break; }
                }
            }
        }

        /// <summary>The players choose for themselves: now and then the most urgent thing or anything at all, whoever already has it (GUESS: about once in two minutes).</summary>
        private void Players()
        {
            foreach (var h in hands)
            {
                if (!h.Player || !Able(h) || h.Doing != null || dice.Next(SimStream.Player, (long)now, h.Id) >= 1f / 120f) { continue; }
                var all = tasks.Where(t => !t.Over && !t.Standing && t.Patient != h && now - t.Born >= KnownAfter).ToList();
                if (all.Count == 0) { continue; }
                var urgent = all.Where(t => t.Kind is SimKind.Seal or SimKind.Fire or SimKind.Device or SimKind.Rods || !double.IsInfinity(t.Deadline)).OrderBy(t => t.Deadline).ToList();
                bool sees = urgent.Count > 0 && dice.Next(SimStream.Player, (long)now, 100 + h.Id) < 0.7f;
                // Each task draws its own lot, so one task more on the list doesn't change which of the others he picks.
                var pick = sees ? urgent[0] : all.OrderBy(t => dice.Next(SimStream.Player, t.Luck, (int)now * 1000 + 200 + h.Id)).First();
                var l = new SimLease { Key = pick.Key(), Task = pick, Hand = h, GrantedAt = now };
                SetOut(l);
                h.Doing = l;
                Say($"{h.Name} goes for {Label(pick)}");
            }
        }

        /// <summary>
        /// A player is at work on it, and that is enough: nobody is asked, and whoever held it is free (Patients.PlayerHolds; Dispatch.HandsFor takes a
        /// welding player off the hands a hole gets; vanilla's repair gives a device up to a player). A fire and a patient whose clock runs take both.
        /// </summary>
        private bool PlayerDoes(SimTask t)
        {
            if (t.Kind == SimKind.Fire || (t.Kind == SimKind.Care && !double.IsInfinity(t.Deadline))) { return false; }
            foreach (var h in hands) { if (h.Player && h.Doing is { State: LeaseState.Working } l && l.Task == t && Able(h)) { return true; } }
            return false;
        }
    }
}
