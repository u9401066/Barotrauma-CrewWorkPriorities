// The crew simulator: the board. When it solves (WorkBoard.SolveDue), who bids, the grace of a holder, how a lease is parked, taken
// up again and dropped (Leases.Sweep) are written after the board's own code above Domain; the cells, the layers, the assignment,
// the admission and the worth of what is held are Domain itself (ClearingHouse, ClearingMatrix, LeaseRules, IdleWalk).
// Without: the minds (nobody declines, nobody has a preference), tethers, player orders, the grant budget.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Leases and the solve.</summary>
    internal sealed partial class SimRun
    {
        private readonly List<SimLease> leases = new List<SimLease>();
        private readonly Dictionary<WorkKey, double> declinedSince = new Dictionary<WorkKey, double>();
        private readonly Dictionary<WorkKey, (int Hand, double Since)> blockedSince = new Dictionary<WorkKey, (int, double)>();
        private readonly Dictionary<(int Hand, int Task), double> keptOff = new Dictionary<(int, int), double>();
        private readonly HashSet<WorkKey> offeredBefore = new HashSet<WorkKey>();
        private bool dirty = true, fightBefore;
        private double nextSolve, knee = double.PositiveInfinity;

        /// <summary>The live lease a hand works on (exclusive or a reserve, not parked).</summary>
        private SimLease Current(SimHand h)
        {
            foreach (var l in leases) { if (l.Live && l.Hand == h && l.State != LeaseState.Parked) { return l; } }
            return null;
        }

        private SimLease HolderOf(WorkKey key)
        {
            foreach (var l in leases) { if (l.Live && l.Key.Equals(key)) { return l; } }
            return null;
        }

        /// <summary>A lease ends; what was walked and worked for nothing is counted.</summary>
        private void End(SimLease l, bool done)
        {
            if (!l.Live) { return; }
            l.Live = false;
            dirty = true;
            if (l.Hand.Doing == l) { l.Hand.Doing = null; l.Hand.IdleSince = now; }
            if (!done && !l.Task.Standing) { Leave(l); }
        }

        /// <summary>A hand leaves a task undone for good (not to come back, as from a parked lease): what doesn't keep starts over for the next one.</summary>
        private void Leave(SimLease l)
        {
            Meter.ForNothing(l);
            if (!l.Task.Keeps) { l.Task.Left = l.Task.Whole; }
        }

        /// <summary>The lease stands back for a more urgent one.</summary>
        private void Park(SimLease l, SimLease by)
        {
            (l.State, l.ParkedAt, l.ParkedBy) = (LeaseState.Parked, now, by);
            if (l.Hand.Doing == l) { l.Hand.Doing = null; }
            Meter.Parks++;
        }

        /// <summary>On its way: the chart's estimate, and the time it really takes (the played median against the estimate, spread by a third).</summary>
        private void SetOut(SimLease l)
        {
            float estimate = l.Task.Kind == SimKind.Reserve ? 0f : Way(l.Hand, l.Task.Room, l.Task.X, l.Task.Y);
            l.Way = float.IsInfinity(estimate) ? 60f : estimate;
            l.WayLeft = l.Way * facts.Arrive * (0.67f + 0.66f * dice.Next(SimStream.Walk, l.Task.Luck, l.Hand.Id));
            l.State = LeaseState.Travelling;
        }

        /// <summary>The second's look at every lease: its holder fit, its task still there, a parked one taken up again or dropped.</summary>
        private void Sweep()
        {
            foreach (var l in leases.ToList())
            {
                if (!l.Live) { continue; }
                if (l.Task.Over || !Able(l.Hand)) { End(l, false); continue; }
                l.LastBeat = now;
                if (PlayerDoes(l.Task)) { Meter.PlayerTook++; End(l, false); continue; }
                if (l.State != LeaseState.Parked) { continue; }
                if (now - l.ParkedAt > 600.0) { End(l, false); continue; }
                if (l.ParkedBy is { Live: true } || Current(l.Hand) != null) { continue; }
                SetOut(l);
                Meter.Resumed++;
            }
            leases.RemoveAll(l => !l.Live);
        }

        /// <summary>WorkBoard.SolveDue: something the solve reads moved, the earliest chance starts to fall, or solvemax passed.</summary>
        private bool Due()
        {
            bool moved = dirty || fightBefore != (fight != null) || offers.Count != offeredBefore.Count || offers.Any(x => !offeredBefore.Contains(x.Key));
            if (!moved && now < knee && now < nextSolve) { return false; }
            (dirty, fightBefore, nextSolve, knee) = (false, fight != null, now + tune.SolveMax, double.PositiveInfinity);
            offeredBefore.Clear();
            foreach (var x in offers) { offeredBefore.Add(x.Key); }
            return true;
        }

        /// <summary>One clearing: every hand's cell for every offer, the layered solve, the grants.</summary>
        private void Solve()
        {
            Publish();
            if (!Due() || offers.Count == 0) { return; }
            Meter.Solves++;
            var w = tune.W;
            var layers = new Dictionary<WorkKey, Layer>();
            var bids = new List<BidRow>();
            var appraisals = new List<Appraisal>();
            var asked = new List<SimHand>();
            var cells = new List<CellTerms>();
            var graced = new HashSet<WorkKey>();
            foreach (var offer in offers)
            {
                var t = taskOf[offer.Key];
                var holder = HolderOf(offer.Key);
                appraisals.Clear();
                asked.Clear();
                foreach (var h in hands)
                {
                    if (h.Player || !Able(h) || KeptAtGun(h, offer) || (keptOff.TryGetValue((h.Id, t.Id), out double until) && now < until)) { continue; }
                    // One pair of hands per fire: who holds another slot of it isn't asked for this one.
                    if (t.Kind == SimKind.Fire && Current(h) is SimLease f && f.Task == t && !f.Key.Equals(offer.Key)) { continue; }
                    asked.Add(h);
                    appraisals.Add(Appraise(h, offer, t));
                }
                var stake = Stakes.Resolve(offer, Aboard);
                layers[offer.Key] = ClearingHouse.CellsOf(offer, stake, appraisals, false, w, cells);
                float best = float.PositiveInfinity;
                bool open = false;
                for (int i = 0; i < asked.Count; i++)
                {
                    var cell = cells[i];
                    var held = Current(asked[i]);
                    bool holds = held != null && held.Key.Equals(offer.Key);
                    if (offer.Class >= WorkClass.Upkeep && (held == null || holds)) { cell = IdleWalk.Of(cell, appraisals[i].Seconds, w); }
                    if (cell.Block != null || float.IsNegativeInfinity(cell.Total)) { continue; }
                    best = Math.Min(best, appraisals[i].Seconds);
                    var bid = ClearingHouse.BidOf(asked[i].Id, offer.Key, cell, false, false, "");
                    open |= holds;
                    bids.Add(holds ? tune.Told(bid, held.State) : bid);
                }
                if (holder != null && holder.State != LeaseState.Parked && !open) { Grace(offer, holder, graced, w); }
                else { blockedSince.Remove(offer.Key); }
                if (stake.Layer != Layer.Rest && !float.IsInfinity(best))
                {
                    float k = Value.Knee(offer, best, stake.WorkSeconds, w.LaterBy(stake.Layer), w);
                    if (k > 0f && !float.IsInfinity(k)) { knee = Math.Min(knee, now + k); }
                }
            }
            var members = hands.Select(h => new MemberRow(h.Id, h.Player, h.Room + 1, h.X, h.Y, Able(h) ? MemberFitness.Fit : MemberFitness.Down, MemberAvail.Free,
                h.Medical, h.Weapons, h.Engineering, h.Helm, true, true, true)).ToList();
            var rows = leases.Where(l => l.Live).Select(l => tune.Told(l.Row())).ToList();
            var plan = ClearingHouse.SolveLayered(offers, layers, members, bids, rows, now, declinedSince, w, graced, true);
            foreach (var g in plan.Grants) { Grant(g); }
        }

        /// <summary>WorkBoard.Graced: a holder without an open cell keeps its task for HolderGrace seconds, and while it is at work on one that is neither a life's nor the ship's.</summary>
        private void Grace(in WorkOffer offer, SimLease holder, HashSet<WorkKey> graced, Weights w)
        {
            if (offer.Class > WorkClass.Ship && holder.State == LeaseState.Working) { graced.Add(offer.Key); return; }
            if (!blockedSince.TryGetValue(offer.Key, out var b) || b.Hand != holder.Hand.Id) { blockedSince[offer.Key] = b = (holder.Hand.Id, now); }
            if (now - b.Since < w.HolderGrace) { graced.Add(offer.Key); knee = Math.Min(knee, b.Since + w.HolderGrace); }
        }

        /// <summary>One grant of the plan (Leases.Award): asked once more, the current lease parked, another holder relieved.</summary>
        private void Grant(PlanGrant g)
        {
            var offer = offers.First(x => x.Key.Equals(g.Key));
            var hand = hands.First(h => h.Id == g.MemberId);
            var held = HolderOf(g.Key);
            if (held != null && held.Hand == hand)
            {
                (held.Offer, held.Class, held.Worth) = (offer, offer.Class, LeaseRules.WorthOf(offer, ClearingHouse.Horizon));
                if (held.State == LeaseState.Parked && Current(hand) == null) { SetOut(held); Meter.Resumed++; }
                return;
            }
            Take(hand, taskOf[g.Key], offer, held);
        }

        /// <summary>A lease for a hand, if the rules admit it; the lease, or null.</summary>
        private SimLease Take(SimHand hand, SimTask task, in WorkOffer offer, SimLease held)
        {
            var current = Current(hand);
            var admit = LeaseRules.Admit(offer, current != null, current != null ? tune.Told(current.Row()) : default, now, ClearingHouse.Horizon, false, default, 0f, 0, LeaseRules.DefaultLeash);
            if (!admit.Granted) { return null; }
            Meter.Grants++;
            // As played: a share of the jobs fails the moment it is given (SimOptions.Fails).
            if (o.Fails > 0f && FailsNow(hand, task)) { return null; }
            var l = new SimLease
            {
                Key = offer.Key, Task = task, Hand = hand, Offer = offer, Class = offer.Class, Hold = WorkKinds.HoldOf(offer.Key.Kind), GrantedAt = now, LastBeat = now,
                Worth = LeaseRules.WorthOf(offer, ClearingHouse.Horizon),
            };
            if (held != null)
            {
                Meter.Handovers++;
                Say($"{Label(task)}: {held.Hand.Name} -> {hand.Name}");
                End(held, false);
            }
            if (current != null) { Park(current, l); }
            SetOut(l);
            leases.Add(l);
            hand.Doing = l;
            if (double.IsNaN(task.Sent)) { task.Sent = now; Meter.ToSent[(int)task.Kind].Add(now - task.Born); }
            if (task.Kind == SimKind.Seal && breached[task.Room] is { Sent: false } room) { breached[task.Room] = (room.Since, true); Meter.RoomSent.Add(now - room.Since); }
            if (task.Kind == SimKind.Repair) { Meter.Passing++; }
            bool small = task.Kind is SimKind.Chore or SimKind.Stock or SimKind.Look or SimKind.Repair or SimKind.Reserve;
            if (!small) { Say($"{hand.Name} takes {Label(task)}, {l.WayLeft:0} s away{(current != null ? $" (leaves {Label(current.Task)})" : "")}"); }
            return l;
        }

        /// <summary>The played version's jobs that failed at once: the hand kept off it for a minute (Cooldowns.Failed), withdrawn after eight times.</summary>
        private bool FailsNow(SimHand hand, SimTask t)
        {
            string family = t.Kind == SimKind.Chore ? "chore" : t.Kind == SimKind.Stock && t.Store < 0 ? "stock" : null;
            var f = family == null ? null : facts.Of(docked ? "dock" : "sea", family);
            if (f == null || dice.Next(SimStream.Fail, t.Luck, t.Failed) >= f.AtOnce * o.Fails) { return false; }
            keptOff[(hand.Id, t.Id)] = now + Cooldowns.Failed;
            if (++t.Failed >= 8) { Finish(t, done: false); }
            return true;
        }
    }
}
