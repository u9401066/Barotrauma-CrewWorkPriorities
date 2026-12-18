// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §19.1). Owner after fan-out: K3 (the journal wording, the round line; the query
// API State/Any/Calm/Observe is frozen: K1 reads Calm for the medical crafting's peace gate, K4 reads State for the
// checklist and salvage). Wiring (integrator) connects Sources to K3's EnemyVessel.Feed and ticks the book once a second
// after the ship's domains. Board layer: names no feature.
// 2.22.4 C0 (SPEC-2.22.4 §3.4, §4.3): ObserveHazard, Deferred and SpeechKey are frozen surface, and Sources is multicast
// (Wiring: += EnemyVessel.Feed, Breach.Feed, Fire.Feed). Owner after fan-out: K3 (ObserveHazard's body, Enabled/MachineOf per
// kind, Tick no longer returning early on the enemy-vessel switch alone, chained events, Calm over every kind).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The incident book (L1, ADDENDUM §19.1): one tracked machine per incident kind, one run per key (the enemy sub's id),
    /// stepped once a second from the signals its source reports (<see cref="Observe"/>), with a journal line ("[CWP 事故]")
    /// on every change and the IncidentChanged event. Without a source (C0) it has no run and acts on nothing.
    /// </summary>
    internal static class IncidentBook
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
        }

        /// <summary>The sources, called once a tick before the timeouts (App connects them with +=; null: no source).</summary>
        public static Action<double> Sources;

        /// <summary>The enemy vessel's tracked machine (built at its first incident, then kept: built once per process).</summary>
        private static Tracked<IncidentState, IncidentEvent> enemy;
        /// <summary>The live incidents by (kind, key).</summary>
        private static readonly Dictionary<(IncidentKind, int), Run> runs = new Dictionary<(IncidentKind, int), Run>();
        /// <summary>Scratch for the runs that retire this tick.</summary>
        private static readonly List<(IncidentKind, int)> retiring = new List<(IncidentKind, int)>();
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
            if (!Enabled(kind)) { return; }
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

        /// <summary>
        /// 2.22.4 (§3.4): a breach or fire feed reports one hull's signals this tick (a run begins when it is present; the hazard
        /// rules give the events, up to 3 chained per tick). <paramref name="why"/> and <paramref name="begins"/> as in
        /// <see cref="Observe"/>. C0: ignored (K3; &lt;IncidentFixes breach fire&gt;).
        /// </summary>
        public static void ObserveHazard(IncidentKind kind, int key, string who, in HazardSignals signals, double now,
            Func<IncidentState, string> why = null, Func<string> begins = null)
        {
        }

        /// <summary>2.22.4: the declared reason nobody is sent to this incident (null: none, or no such incident). C0: null (K3).</summary>
        public static string Deferred(IncidentKind kind, int key) => null;

        /// <summary>2.22.4: the speech event key of an incident ("breach:&lt;hull&gt;", "fire:&lt;hull&gt;", "vessel:&lt;sub&gt;"); adoption is 2.22.8.</summary>
        public static string SpeechKey(IncidentKind kind, int key) => kind switch
        {
            IncidentKind.Breach => "breach:" + key,
            IncidentKind.Fire => "fire:" + key,
            _ => "vessel:" + key,
        };

        /// <summary>Once a second (Wiring, after the ship's domains): the sources, the timeouts of runs not observed, retirements.</summary>
        public static void Tick()
        {
            tick++;
            if (!Fixes.IncidentEnemyVessel.On) { if (runs.Count > 0) { Reset(); } return; }
            double now = Timing.TotalTime;
            Sources?.Invoke(now);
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
        /// a fight, and no Life or Ship dead letter open. True on the base (no incident, no dead letter).
        /// </summary>
        public static bool Calm() =>
            !Any(IncidentKind.EnemyVessel, IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working) && !WorkBoard.DeadLetterOpen();

        /// <summary>Adds every live incident of <paramref name="kind"/> (key, state) to <paramref name="into"/>.</summary>
        public static void Of(IncidentKind kind, List<(int Key, IncidentState State)> into)
        {
            foreach (var pair in runs)
            {
                if (pair.Key.Item1 == kind && MachineOf(kind).TryGet(pair.Key.Item2, out var run)) { into.Add((pair.Key.Item2, run.State)); }
            }
        }

        /// <summary>The kind is decisive this round (its switch; 2.22.2 has only the enemy vessel).</summary>
        private static bool Enabled(IncidentKind kind) => kind == IncidentKind.EnemyVessel && Fixes.IncidentEnemyVessel.On;

        /// <summary>The tracked machine of a kind (built on first use; registering it with the I2 monitor happens then).</summary>
        private static Tracked<IncidentState, IncidentEvent> MachineOf(IncidentKind kind) =>
            enemy ??= new Tracked<IncidentState, IncidentEvent>(IncidentMachine.EnemyVessel(Fixes.SalvageTime.Value), "事故") { KeyLines = true };

        /// <summary>Round start (and the switch off): forgets every incident.</summary>
        private static void Reset()
        {
            enemy?.Reset();
            runs.Clear();
        }
    }
}
