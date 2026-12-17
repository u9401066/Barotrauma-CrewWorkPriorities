// contract 2.22.0 (base commit). Owner after fan-out: P4 behaviour. Pure: BCL only, no game type, the time is a parameter.
using System;

namespace CrewWorkPriorities
{
    /// <summary>One run of a state machine: the state it is in and since when (game seconds, given by the caller).</summary>
    internal struct MachineRun<S> where S : struct, Enum
    {
        /// <summary>The current state.</summary>
        public S State;
        /// <summary>Game seconds when it entered <see cref="State"/>.</summary>
        public double Since;

        /// <summary>Builds a run in <paramref name="state"/> since <paramref name="since"/>.</summary>
        public MachineRun(S state, double since)
        {
            State = state;
            Since = since;
        }
    }

    /// <summary>
    /// Steps a run of a <see cref="MachineSpec{S, E}"/> (2.22 design §3.3), purely: given the time now and an event (or
    /// none), where the run goes and whether it went because its time was up. An event that applies wins over a timeout.
    /// </summary>
    internal static class Machine
    {
        /// <summary>A new run in the spec's start state at <paramref name="now"/>.</summary>
        public static MachineRun<S> Begin<S, E>(MachineSpec<S, E> spec, double now) where S : struct, Enum where E : struct, Enum =>
            new MachineRun<S>(spec.Start, now);

        /// <summary>
        /// The next state: the transition of <paramref name="ev"/> when it applies in the current state; else the timeout's
        /// target when the state is timed and its time is up (TimedOut true); else the same state.
        /// </summary>
        public static (S Next, bool TimedOut) Step<S, E>(MachineSpec<S, E> spec, in MachineRun<S> run, E? ev, double now)
            where S : struct, Enum where E : struct, Enum
        {
            if (ev.HasValue && spec.TryNext(run.State, ev.Value, out var to)) { return (to, false); }
            if (spec.TryRow(run.State, out var row) && row.Timed && now - run.Since >= row.Timeout) { return (row.OnTimeout, true); }
            return (run.State, false);
        }

        /// <summary>Seconds the run is past its state's timeout (0 or less: not overdue; −infinity: the state has no timeout).</summary>
        public static double Overdue<S, E>(MachineSpec<S, E> spec, in MachineRun<S> run, double now) where S : struct, Enum where E : struct, Enum =>
            spec.TryRow(run.State, out var row) && row.Timed ? now - run.Since - row.Timeout : double.NegativeInfinity;
    }
}
