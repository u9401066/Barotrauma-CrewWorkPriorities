// contract 2.22.10 C0 (SPEC-2.22.10 §3.3, §4.2, D-10.4). Owner after fan-out: K3. C0 freezes the field and the entry
// points; K3 drives the machine (events from the helm dwell, the step list and the undock), replaces RecallNext /
// UpdateRecall / StartRecall / EndRecall (Departure.Home.cs), publishes the recall as pinned BoardJobs
// (ErrandSource.Recall) and speaks departure.recall / departure.missing. At C0 nothing calls Step: no behaviour change.
namespace CrewWorkPriorities
{
    /// <summary>The departure machine's driver surface (2.22.10 C0 contract; K3 drives it).</summary>
    internal static partial class Departure
    {
        /// <summary>The one key of the departure machine (one crew sub, one departure at a time).</summary>
        private const int DepartureKey = 0;

        /// <summary>The departure machine (Domain/Machines/DepartureMachine), built from &lt;Departure recallwait&gt; at the first use.</summary>
        private static Tracked<DepartureState, DepartureEvent> machine;
        /// <summary>The recall wait the machine was built with (a changed setting rebuilds it, as RecoveryBook does).</summary>
        private static float machineWait = float.NaN;

        /// <summary>The tracked departure machine (registered with MachineWatch, whose round reset forgets its run).</summary>
        internal static Tracked<DepartureState, DepartureEvent> Machine
        {
            get
            {
                if (machine == null || machineWait != Settings.RecallWait)
                {
                    machineWait = Settings.RecallWait;
                    machine = new Tracked<DepartureState, DepartureEvent>(DepartureMachine.Spec(machineWait), "出港");
                }
                return machine;
            }
        }

        /// <summary>The departure's state now (Idle when the machine has no run).</summary>
        internal static DepartureState MachineState =>
            machine != null && machine.TryGet(DepartureKey, out var run) ? run.State : DepartureState.Idle;

        /// <summary>Step the departure machine (K3 fills the callers; C0: no caller).</summary>
        internal static DepartureState StepMachine(DepartureEvent? ev, double now)
        {
            if (!Settings.Recall) { return DepartureState.Idle; }
            var m = Machine;
            if (!m.Has(DepartureKey)) { m.Begin(DepartureKey, "出港", now); }
            return m.Step(DepartureKey, ev, now).State;
        }
    }
}
