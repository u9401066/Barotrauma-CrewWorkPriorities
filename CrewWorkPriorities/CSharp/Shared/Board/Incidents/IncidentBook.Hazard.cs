// 2.22.4 K3 (SPEC-2.22.4 §3.4, §3.8; §5 K3 tasks 3 and 9). The book's hazard half: a breach or fire feed's signals step
// its run (up to three chained events a second), the declared reason nobody is sent, the round's counts, the lease that
// staffs a hazard (one rule for the feeds, the invariants and the live check) and the transition-time invariants.
// Board layer: names no feature (a seal lease is a DamageDuty lease whose offer needs a welder).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The incident book's breach and fire incidents (2.22.4 §3.4).</summary>
    internal static partial class IncidentBook
    {
        /// <summary>Events chained in one second for one hazard run at most (§3.4: a fire found and put out within it).</summary>
        private const int MaxChain = 3;
        /// <summary>The kinds counted (2.22.6 C0: the casualty incident is kind 3, so four).</summary>
        private const int KindCount = 4;
        /// <summary>Runs begun this round, by kind.</summary>
        private static int[] begun => Mine.begun;
        /// <summary>Runs contained this round (once per run), by kind.</summary>
        private static int[] contained => Mine.contained;
        /// <summary>Runs ever unstaffed this round without a declared reason (once per run), by kind.</summary>
        private static int[] unstaffed => Mine.unstaffed;
        /// <summary>2.26.0: runs unstaffed this round for a declared reason only (once per run), by kind.</summary>
        private static int[] waited => Mine.waited;

        /// <summary>
        /// 2.22.4 (§3.4): a breach or fire feed reports one hull's signals this tick: a run begins when it is present and none
        /// is live; the hazard rules give the events, up to three chained (each a key line "[CWP 事故] 破洞 機艙：察覺 → 已派
        /// （DamageDuty Liza）" and an IncidentChanged event); a second with no event lets the state's timeout run. Ignored
        /// for the enemy vessel (<see cref="Observe"/>) and while the kind's switch is off (&lt;IncidentFixes breach fire&gt;).
        /// <paramref name="why"/> and <paramref name="begins"/> as in <see cref="Observe"/>.
        /// </summary>
        public static void ObserveHazard(IncidentKind kind, int key, string who, in HazardSignals signals, double now,
            Func<IncidentState, string> why = null, Func<string> begins = null)
        {
            if (kind == IncidentKind.EnemyVessel || !Enabled(kind)) { return; }
            var machine = MachineOf(kind);
            if (!runs.TryGetValue((kind, key), out var run))
            {
                if (!signals.Present) { return; }
                run = new Run { Kind = kind, Key = key, Who = who ?? "" };
                runs[(kind, key)] = run;
                machine.Begin(key, who, now, begins?.Invoke());
                begun[(int)kind]++;
                ShipEvents.Publish(ShipEventKind.IncidentChanged, key, key);
            }
            run.SeenTick = tick;
            run.Deferred = signals.Deferred;
            for (int i = 0; i < MaxChain; i++)
            {
                if (!machine.TryGet(key, out var current)) { break; }
                var ev = IncidentRules.NextHazard(signals, current.State, ref run.Hazard, now);
                var (to, changed, _) = machine.Step(key, ev, now, why);
                if (!changed) { break; }
                Counted(run, ev, to, signals.Contained);
                ShipEvents.Publish(ShipEventKind.IncidentChanged, key, key);
                if (to == IncidentState.Retired) { break; }
            }
            // 2.22.4 recheck (r3a-2): someone is on it (or it is out): the next spell with nobody on it gets its own line.
            if (!Unmanned(State(kind, key))) { run.Line = SpellLine.None; }
        }

        /// <summary>2.22.4 recheck (r3a-1, r3a-2): a state with nobody on the hazard (Detected or Unstaffed: its "nobody" line may speak).</summary>
        private static bool Unmanned(IncidentState? state) => state == IncidentState.Detected || state == IncidentState.Unstaffed;

        /// <summary>
        /// The round's counts of one change: contained (it reached Contained, or it went with the hull's outer gaps closed or
        /// its fire out by someone else's hand) and unstaffed, each once per run. 2.26.0: one the crew left alone for a declared
        /// reason ("只影響浮力，先處理別的") waited, until nobody is on it without one.
        /// </summary>
        private static void Counted(Run run, IncidentEvent? ev, IncidentState to, bool truthContained)
        {
            if (!run.Contained && (to == IncidentState.Contained || (ev == IncidentEvent.Vanished && truthContained)))
            {
                run.Contained = true;
                contained[(int)run.Kind]++;
            }
            if (to != IncidentState.Unstaffed || run.Unstaffed) { return; }
            if (run.Deferred != null)
            {
                if (!run.Waited) { waited[(int)run.Kind]++; }
                run.Waited = true;
                return;
            }
            if (run.Waited) { waited[(int)run.Kind]--; }
            run.Waited = false;
            run.Unstaffed = true;
            unstaffed[(int)run.Kind]++;
        }

        /// <summary>2.22.4: the declared reason nobody is sent to this incident as its feed last reported it (null: none, or no such incident).</summary>
        public static string Deferred(IncidentKind kind, int key) => runs.TryGetValue((kind, key), out var run) ? run.Deferred : null;

        /// <summary>2.22.4: game seconds the incident entered its state (NaN: no such incident).</summary>
        public static double Entered(IncidentKind kind, int key) =>
            runs.ContainsKey((kind, key)) && MachineOf(kind).TryGet(key, out var run) ? run.Since : double.NaN;

        /// <summary>2.22.4: the incident's room in words as its feed named it ("": no such incident).</summary>
        public static string Who(IncidentKind kind, int key) => runs.TryGetValue((kind, key), out var run) ? run.Who : "";

        /// <summary>2.22.4: the incident's "nobody can get to it" line was said this run (true too when there is no such incident).</summary>
        public static bool Said(IncidentKind kind, int key) => !runs.TryGetValue((kind, key), out var run) || run.Said;

        /// <summary>
        /// 2.22.4 recheck (r3a-1, r3a-2): a "nobody" line (the incident's or the board's) was delivered in the current spell
        /// with nobody on it (true too when there is no such incident), so the incident's line waits for the next spell.
        /// </summary>
        public static bool Spoken(IncidentKind kind, int key) => !runs.TryGetValue((kind, key), out var run) || run.Line != SpellLine.None;

        /// <summary>2.22.4: the incident's line was said (once per run; 2.22.4 review: only when the radio delivered it).</summary>
        public static void MarkSaid(IncidentKind kind, int key)
        {
            if (!runs.TryGetValue((kind, key), out var run)) { return; }
            run.Said = true;
            run.Line = SpellLine.Incident;
        }

        /// <summary>2.22.4: how many runs of this kind are in this state now (no allocation).</summary>
        public static int CountIn(IncidentKind kind, IncidentState state)
        {
            int n = 0;
            foreach (var pair in runs)
            {
                if (pair.Key.Item1 == kind && MachineOf(kind).TryGet(pair.Key.Item2, out var run) && run.State == state) { n++; }
            }
            return n;
        }

        /// <summary>2.22.4: this round's runs of a kind: begun, contained, ever unstaffed, and left waiting for a declared reason (the round line).</summary>
        public static (int Begun, int Contained, int Unstaffed, int Waited) Counts(IncidentKind kind) =>
            kind == IncidentKind.EnemyVessel ? (0, 0, 0, 0) : (begun[(int)kind], contained[(int)kind], unstaffed[(int)kind], waited[(int)kind]);

        /// <summary>2.22.4: the hazard counts and their tracked machines' round counts start again.</summary>
        private static void ForgetHazards()
        {
            Array.Clear(begun, 0, begun.Length);
            Array.Clear(contained, 0, contained.Length);
            Array.Clear(unstaffed, 0, unstaffed.Length);
            Array.Clear(waited, 0, waited.Length);
        }

        /// <summary>
        /// 2.22.4 (§9): the incident line spoke for this offer (a seal duty or a fire team on a hull whose breach or fire
        /// incident has nobody on it and whose "nobody can get to it" line the radio delivered in this spell), so the board's
        /// own "nobody can get away" line is not said too (the incident line replaces it). 2.22.4 recheck (r3a-1): the
        /// incident line now speaks first (as soon as nobody is free, Detected too, in the same second before the board's
        /// solve); the board's line speaks only where it could not (a declared reason or a dead letter, someone still free
        /// for it, nobody who knows of it able to speak, a line the crisis caps dropped, or a later spell of the same run).
        /// </summary>
        public static bool VoicesFor(in WorkOffer offer) =>
            HazardOf(offer, out var kind, out int key) && Enabled(kind) && Spoke(kind, key);

        /// <summary>
        /// 2.22.4 recheck (r2a-1, r2a-7; r3a-1, r3a-2: §9 "one line per event, not two"): the board's own "nobody can get
        /// away" line was delivered for this offer, the incident's not. A breach or fire incident on its hull with nobody on
        /// it and no declared reason records it for this spell only (not <see cref="Said"/>): the incident's line is not said
        /// after it until someone is on the hazard, and a later spell gets a line again. Journal line 「工作板那句已說」.
        /// </summary>
        public static void BoardSaid(in WorkOffer offer)
        {
            if (!HazardOf(offer, out var kind, out int key) || !Enabled(kind) || !runs.TryGetValue((kind, key), out var run)) { return; }
            if (run.Line != SpellLine.None || run.Deferred != null || !Unmanned(State(kind, key))) { return; }
            run.Line = SpellLine.Board;
            Journal.Note("事故", $"{(kind == IncidentKind.Fire ? IncidentMachine.FireName : IncidentMachine.BreachName)} {run.Who}：工作板那句已說（沒人走得開），有人去之前事故那句不再說");
        }

        /// <summary>The breach or fire incident an offer is about (a fire team: its target hull; a seal duty: its site hull); false: neither.</summary>
        private static bool HazardOf(in WorkOffer offer, out IncidentKind kind, out int key)
        {
            kind = IncidentKind.Fire;
            key = 0;
            if (offer.Key.Kind == WorkKind.FireTeam) { key = offer.Key.Target; return true; }
            if (offer.Key.Kind != WorkKind.DamageDuty || (offer.Needs & WorkNeeds.Welder) == 0) { return false; }
            kind = IncidentKind.Breach;
            key = offer.SiteHull;
            return true;
        }

        /// <summary>The incident of this kind and key has nobody on it and its own line was delivered in this spell.</summary>
        private static bool Spoke(IncidentKind kind, int key) =>
            runs.TryGetValue((kind, key), out var run) && run.Line == SpellLine.Incident && Unmanned(State(kind, key));

        /// <summary>2.22.4 review (machines-2, incidents-3): a breach run with a declared reason nobody is sent; I2 leaves it alone (I1's rule).</summary>
        private static bool BreachExcused(int key) => Deferred(IncidentKind.Breach, key) != null;

        /// <summary>2.22.4 review: a fire run with a declared reason nobody is sent; I2 leaves it alone (I1's rule).</summary>
        private static bool FireExcused(int key) => Deferred(IncidentKind.Fire, key) != null;

        /// <summary>2.22.6 (C0, SPEC-2.22.6 §3.4): a casualty run whose care plan gives the one reason nobody comes; I2 leaves it alone.</summary>
        private static bool CasualtyExcused(int key) => Deferred(IncidentKind.Casualty, key) != null;

        /// <summary>
        /// 2.22.4 review (experience-5): a breach's or fire's change printed as a key line: into Unstaffed (nobody is on it)
        /// or Contained (it is out or sealed); its begin is always one. The rest (assigned, working, recovered, closed,
        /// retired, timeouts) is Board detail, so a 15-hull attack prints about 45 lines, not 120.
        /// </summary>
        private static bool HazardKeyStep(IncidentState from, IncidentState to) =>
            to == IncidentState.Unstaffed || to == IncidentState.Contained;

        /// <summary>
        /// 2.22.4 (§3.4 Assigned): the live, unparked lease that staffs this hull's hazard (null: none). A breach: a damage
        /// duty that needs a welder (a seal) sited in the hull, keyed on it, or whose objective aims at an outer gap of it; a
        /// fire: a fire team keyed on or sited in the hull. The feeds, the invariants and the live check share this rule.
        /// </summary>
        public static BoardLease LeaseOn(IncidentKind kind, Hull hull)
        {
            if (hull == null) { return null; }
            foreach (var l in Leases.Table)
            {
                if (l == null || !l.Live || l.Bot == null || l.State == LeaseState.Parked) { continue; }
                if (kind == IncidentKind.Fire)
                {
                    if (l.Kind == WorkKind.FireTeam && (l.Key.Target == hull.ID || l.Offer.SiteHull == hull.ID)) { return l; }
                    continue;
                }
                if (l.Kind != WorkKind.DamageDuty || (l.Offer.Needs & WorkNeeds.Welder) == 0) { continue; }
                if (l.Offer.SiteHull == hull.ID || l.Key.Target == hull.ID) { return l; }
                if (Executor.AimOf(l.Objective) is Gap g && !g.IsRoomToRoom && g.linkedTo.Contains(hull)) { return l; }
            }
            return null;
        }

        /// <summary>2.22.4: the hull has an open outer gap now (the truth: a breach whether or not the crew knows of it).</summary>
        public static bool OuterOpen(Hull hull)
        {
            if (hull == null) { return false; }
            foreach (var g in Gap.GapList)
            {
                if (g == null || g.Removed || g.Open <= 0f || g.IsRoomToRoom || g.ConnectedDoor != null || !g.linkedTo.Contains(hull)) { continue; }
                if (ShipFacts.IsBreach(g)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// §3.8, the breach machine's invariant at a transition: → Contained requires no open outer gap in the hull; →
        /// Assigned requires a lease on it (<see cref="LeaseOn"/>). Null: it holds.
        /// </summary>
        private static string BreachCheck(int key, IncidentState from, IncidentState to)
        {
            if (to != IncidentState.Contained && to != IncidentState.Assigned) { return null; }
            var hull = Leases.HullOf(key);
            if (hull == null) { return null; }
            if (to == IncidentState.Contained && OuterOpen(hull)) { return $"{Awareness.RoomName(hull)} → 已控制，但外破口還開著"; }
            if (to == IncidentState.Assigned && LeaseOn(IncidentKind.Breach, hull) == null) { return $"{Awareness.RoomName(hull)} → 已派，但這個艙沒有補洞的租約"; }
            return null;
        }

        /// <summary>§3.8, the fire machine's invariant at a transition: → Contained requires no fire source in the hull. Null: it holds.</summary>
        private static string FireCheck(int key, IncidentState from, IncidentState to)
        {
            if (to != IncidentState.Contained) { return null; }
            var hull = Leases.HullOf(key);
            return hull?.FireSources != null && hull.FireSources.Count > 0 ? $"{Awareness.RoomName(hull)} → 已控制，但還有火源" : null;
        }
    }
}
