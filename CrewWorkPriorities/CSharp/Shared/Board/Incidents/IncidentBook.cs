// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §19.1). Owner after fan-out: K3 (the journal wording, the round line; the query
// API State/Any/Calm/Observe is frozen: K1 reads Calm for the medical crafting's peace gate, K4 reads State for the
// checklist and salvage). Wiring (integrator) connects Sources to K3's EnemyVessel.Feed and ticks the book once a second
// after the ship's domains. Board layer: names no feature.
// 2.22.4 C0 (SPEC-2.22.4 §3.4, §4.3): ObserveHazard, Deferred and SpeechKey are frozen surface, and Sources is multicast
// (Wiring: += EnemyVessel.Feed, Breach.Feed, Fire.Feed). Owner after fan-out: K3 (ObserveHazard's body, Enabled/MachineOf per
// kind, Tick no longer returning early on the enemy-vessel switch alone, chained events, Calm over every kind).
// 2.22.4 K3: done; the hazard half (ObserveHazard, Deferred, the counts, the invariants) is IncidentBook.Hazard.cs.
// 2.22.6 C0 (SPEC-2.22.6 §3.4, §4.2): IncidentKind.Casualty on the hazard half (ObserveHazard, its own tracked machine excused
// while the plan's Deferred reason is set, SpeechKey "casualty:<id>", Enabled = <CareFixes careplan>). VoicesFor stays false for
// it (HazardOf names only a fire team or a seal duty: the medical lines speak), Calm() and the ship mode do not read it (F32),
// and RecoveryBook observes only the enemy vessel, breaches and fires (its Kinds), so it never opens a casualty checklist.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The incident book (L1, ADDENDUM §19.1): one tracked machine per incident kind, one run per key (the enemy sub's id;
    /// 2.22.4: a breach's or a fire's hull id), stepped once a second from the signals its source reports
    /// (<see cref="Observe"/>, <see cref="ObserveHazard"/>), with a journal line ("[CWP 事故]") on every change and the
    /// IncidentChanged event. Each kind runs only while its switch is on (&lt;IncidentFixes enemyvessel breach fire&gt;).
    /// </summary>
    internal static partial class IncidentBook
    {
        /// <summary>One live incident.</summary>
        private sealed class Run
        {
            /// <summary>Its kind.</summary>
            public IncidentKind Kind;
            /// <summary>Its key (the enemy sub's id).</summary>
            public int Key;
            /// <summary>What the rules remember.</summary>
            public IncidentMemory Memory = IncidentMemory.Fresh;
            /// <summary>The tick it was last observed in.</summary>
            public long SeenTick;
            /// <summary>2.22.4: what the hazard rules remember (breach, fire).</summary>
            public HazardMemory Hazard = HazardMemory.Fresh;
            /// <summary>2.22.4: the declared reason nobody is sent, as last reported (null: none).</summary>
            public string Deferred;
            /// <summary>2.22.4: the room's words (the journal's who).</summary>
            public string Who = "";
            /// <summary>2.22.4: it was contained (reached Contained, or the hazard went with nobody's run on it).</summary>
            public bool Contained;
            /// <summary>2.22.4: it was ever unstaffed.</summary>
            public bool Unstaffed;
            /// <summary>2.22.4: its "nobody can get to it" line was said (once per run).</summary>
            public bool Said;
            /// <summary>
            /// 2.22.4 recheck (r3a-1, r3a-2): which "nobody" line the radio delivered in this spell with nobody on it (Detected or
            /// Unstaffed); back to none once someone is on it, so the next spell gets its own line.
            /// </summary>
            public SpellLine Line;
        }

        /// <summary>2.22.4 recheck (r3a-1, r3a-2): the "nobody" line delivered in a hazard's current spell with nobody on it.</summary>
        private enum SpellLine
        {
            /// <summary>None yet.</summary>
            None,
            /// <summary>The incident's own line (「…現在沒人能去補／滅（why）」).</summary>
            Incident,
            /// <summary>The board's line (「…沒人走得開，誰能去？」), said because the incident's could not be.</summary>
            Board,
        }

        /// <summary>The sources, called once a tick before the timeouts (App connects them with +=; null: no source).</summary>
        public static Action<double> Sources;
        /// <summary>2.22.4 recheck (r3b-1): the <see cref="Sources"/> value <see cref="feeds"/> was split from.</summary>
        private static Action<double> feedsOf;
        /// <summary>2.22.4 recheck (r3b-1): the sources one by one (split again only when Sources changes: no allocation per second).</summary>
        private static Delegate[] feeds = Array.Empty<Delegate>();

        /// <summary>The enemy vessel's tracked machine (built at its first incident, then kept: built once per process).</summary>
        private static Tracked<IncidentState, IncidentEvent> enemy;
        /// <summary>2.22.4: the breach incidents' tracked machine (built at first use, with its invariant).</summary>
        private static Tracked<IncidentState, IncidentEvent> breach;
        /// <summary>2.22.4: the fire incidents' tracked machine (built at first use, with its invariant).</summary>
        private static Tracked<IncidentState, IncidentEvent> fire;
        /// <summary>2.22.6 (C0): the casualty incidents' tracked machine (built at first use; excused while the plan gives a reason).</summary>
        private static Tracked<IncidentState, IncidentEvent> casualty;
        /// <summary>The live incidents by (kind, key).</summary>
        private static readonly Dictionary<(IncidentKind, int), Run> runs = new Dictionary<(IncidentKind, int), Run>();
        /// <summary>Scratch for the runs that retire this tick.</summary>
        private static readonly List<(IncidentKind, int)> retiring = new List<(IncidentKind, int)>();
        /// <summary>The states an incident is open in (Detected..Working): <see cref="Calm"/> and <see cref="Open"/> read them.</summary>
        private static readonly IncidentState[] OpenStates = { IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working };
        /// <summary>The tick counter.</summary>
        private static long tick;

        /// <summary>The module: its round reset only.</summary>
        internal static Module Register() => new Module("事故")
        {
            Reset = Reset,
        };

        /// <summary>
        /// A source reports one incident's signals this tick: a run begins when it is present and none is live; the rules give
        /// the event; the machine steps (an event or its timeout). Ignored while &lt;IncidentFixes enemyvessel&gt; is off.
        /// <paramref name="begins"/> is why a run begins and <paramref name="why"/> why it changed into a state (the source's
        /// words, asked only on a change; null: the event's name), so a change is one key line "[CWP 事故] 敵船 X：A → B（why）".
        /// </summary>
        public static void Observe(IncidentKind kind, int key, string who, in IncidentSignals signals, double now,
            Func<IncidentState, string> why = null, Func<string> begins = null)
        {
            // 2.22.4: the enemy vessel's rules only (a breach or fire goes through ObserveHazard).
            if (kind != IncidentKind.EnemyVessel || !Enabled(kind)) { return; }
            var machine = MachineOf(kind);
            if (!runs.TryGetValue((kind, key), out var run))
            {
                if (!signals.Present) { return; }
                run = new Run { Kind = kind, Key = key };
                runs[(kind, key)] = run;
                machine.Begin(key, who, now, begins?.Invoke());
                ShipEvents.Publish(ShipEventKind.IncidentChanged, key);
            }
            run.SeenTick = tick;
            machine.TryGet(key, out var current);
            var ev = IncidentRules.Next(signals, current.State, ref run.Memory, now);
            var (_, changed, _) = machine.Step(key, ev, now, why);
            if (changed) { ShipEvents.Publish(ShipEventKind.IncidentChanged, key); }
        }

        /// <summary>2.22.4: the speech event key of an incident ("breach:&lt;hull&gt;", "fire:&lt;hull&gt;", "vessel:&lt;sub&gt;"); adoption is 2.22.8.</summary>
        public static string SpeechKey(IncidentKind kind, int key) => kind switch
        {
            IncidentKind.Breach => "breach:" + key,
            IncidentKind.Fire => "fire:" + key,
            IncidentKind.Casualty => "casualty:" + key,
            _ => "vessel:" + key,
        };

        /// <summary>
        /// Once a second (Wiring, after the ship's domains): the runs of a kind switched off end, then the sources (each feed
        /// checks its own switch), the timeouts of runs not observed, retirements. Every kind off: nothing (as 2.22.3 with
        /// &lt;IncidentFixes enemyvessel&gt; off).
        /// </summary>
        public static void Tick()
        {
            tick++;
            if (!Enabled(IncidentKind.EnemyVessel) && !Enabled(IncidentKind.Breach) && !Enabled(IncidentKind.Fire) && !Enabled(IncidentKind.Casualty))
            {
                if (runs.Count > 0) { Reset(); }
                return;
            }
            EndDisabled();
            double now = Timing.TotalTime;
            RunSources(now);
            retiring.Clear();
            foreach (var pair in runs)
            {
                var machine = MachineOf(pair.Key.Item1);
                if (pair.Value.SeenTick != tick && machine.Step(pair.Key.Item2, null, now).Changed) { ShipEvents.Publish(ShipEventKind.IncidentChanged, pair.Key.Item2); }
                if (machine.TryGet(pair.Key.Item2, out var r) && r.State == IncidentState.Retired) { retiring.Add(pair.Key); }
            }
            foreach (var k in retiring)
            {
                MachineOf(k.Item1).End(k.Item2);
                runs.Remove(k);
            }
        }

        /// <summary>
        /// 2.22.4 recheck (r3b-1): each source in its own try, so one that throws (a hull or gap half removed while docking,
        /// a modded sub's odd gap) costs only its own kind this second: the other feeds, the timeouts and the retirements
        /// still run. The failing feed is named ("[CWP 例外] 事故來源 Breach.Feed"; ModLog prints the first three, then every 100th).
        /// </summary>
        private static void RunSources(double now)
        {
            if (!ReferenceEquals(Sources, feedsOf))
            {
                feedsOf = Sources;
                feeds = Sources?.GetInvocationList() ?? Array.Empty<Delegate>();
            }
            foreach (var feed in feeds)
            {
                try { ((Action<double>)feed)(now); }
                catch (Exception e) { ModLog.Error($"事故來源 {feed.Method.DeclaringType?.Name}.{feed.Method.Name}", e); }
            }
        }

        /// <summary>The state of the incident of this kind and key (null: none live).</summary>
        public static IncidentState? State(IncidentKind kind, int key)
        {
            if (!runs.ContainsKey((kind, key)) || !MachineOf(kind).TryGet(key, out var run)) { return null; }
            return run.State;
        }

        /// <summary>Some incident of this kind is in one of <paramref name="states"/> (any state when none is given).</summary>
        public static bool Any(IncidentKind kind, params IncidentState[] states)
        {
            foreach (var pair in runs)
            {
                if (pair.Key.Item1 != kind || !MachineOf(kind).TryGet(pair.Key.Item2, out var run)) { continue; }
                if (states == null || states.Length == 0 || Array.IndexOf(states, run.State) >= 0) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Calm (§19.1): no enemy vessel detected (Unstaffed is "detected, nobody assigned": 2.22.2 review fix), assigned or in
        /// a fight, and no Life or Ship dead letter open. True on the base (no incident, no dead letter). 2.22.4 review
        /// (paths-1, machines-5): kept the 2.22.3 answer on purpose (the breach and fire incidents are not read here): it is
        /// what &lt;MachineFixes shipmode="false"&gt; restores (the radio's crisis, the after-battle gates) and the "old" side of
        /// the ship mode's shadow comparison. The ship mode reads the breach and fire incidents itself (ShipModeRules.Quiet).
        /// </summary>
        public static bool Calm() => !Open(IncidentKind.EnemyVessel) && !WorkBoard.DeadLetterOpen();

        /// <summary>2.22.4: some incident of this kind is open (Detected, Unstaffed, Assigned or Working); no allocation.</summary>
        public static bool Open(IncidentKind kind) => Any(kind, OpenStates);

        /// <summary>Adds every live incident of <paramref name="kind"/> (key, state) to <paramref name="into"/>.</summary>
        public static void Of(IncidentKind kind, List<(int Key, IncidentState State)> into)
        {
            foreach (var pair in runs)
            {
                if (pair.Key.Item1 == kind && MachineOf(kind).TryGet(pair.Key.Item2, out var run)) { into.Add((pair.Key.Item2, run.State)); }
            }
        }

        /// <summary>
        /// The kind is decisive: the enemy vessel by its feature switch (&lt;IncidentFixes enemyvessel&gt;); 2.22.9 (D1): breach,
        /// fire and the casualty incident always (their restore switches breach, fire and careplan are retired).
        /// </summary>
        internal static bool Enabled(IncidentKind kind) => kind switch
        {
            IncidentKind.EnemyVessel => Fixes.IncidentEnemyVessel.On,
            IncidentKind.Breach => true,
            IncidentKind.Fire => true,
            // 2.22.6 (C0, SPEC-2.22.6 §3.4): the casualty incident runs with the care plan (its feed is K1's Casualty.Feed).
            IncidentKind.Casualty => true,
            _ => false,
        };

        /// <summary>
        /// The tracked machine of a kind (built on first use; registering it with the I2 monitor happens then). 2.22.4: the
        /// breach and fire machines carry their transition-time invariants (§3.8, <see cref="BreachCheck"/>, <see cref="FireCheck"/>).
        /// </summary>
        private static Tracked<IncidentState, IncidentEvent> MachineOf(IncidentKind kind) => kind switch
        {
            IncidentKind.Breach => breach ??= new Tracked<IncidentState, IncidentEvent>(IncidentMachine.Breach(), "事故") { KeyLines = true, KeyStep = HazardKeyStep, Check = BreachCheck, Excused = BreachExcused },
            IncidentKind.Fire => fire ??= new Tracked<IncidentState, IncidentEvent>(IncidentMachine.Fire(), "事故") { KeyLines = true, KeyStep = HazardKeyStep, Check = FireCheck, Excused = FireExcused },
            IncidentKind.Casualty => casualty ??= new Tracked<IncidentState, IncidentEvent>(IncidentMachine.Casualty(), "事故") { KeyLines = true, KeyStep = HazardKeyStep, Excused = CasualtyExcused },
            _ => enemy ??= new Tracked<IncidentState, IncidentEvent>(IncidentMachine.EnemyVessel(Fixes.SalvageTime.Value), "事故") { KeyLines = true },
        };

        /// <summary>2.22.4: the runs of a kind whose switch went off end now (the others go on).</summary>
        private static void EndDisabled()
        {
            retiring.Clear();
            foreach (var pair in runs)
            {
                if (!Enabled(pair.Key.Item1)) { retiring.Add(pair.Key); }
            }
            foreach (var k in retiring)
            {
                MachineOf(k.Item1).End(k.Item2);
                runs.Remove(k);
            }
        }

        /// <summary>Round start (and every switch off): forgets every incident and the round's hazard counts.</summary>
        private static void Reset()
        {
            enemy?.Reset();
            breach?.Reset();
            fire?.Reset();
            casualty?.Reset();
            runs.Clear();
            ResetHazards();
        }
    }
}
