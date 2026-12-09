// 2.21.1 (WP9, Q2 lease core): a lease listens to its objective's vanilla events (Selected, Deselected, Completed, Abandoned).
// Vanilla raises them inside its own loops (AIObjectiveManager.GetCurrentObjective, AIObjective.SortSubObjectives, the
// IsCompleted and Abandon setters), so the handlers only write fields; the 1 Hz lease sweep reads them. The events are single
// shot (vanilla clears each after raising it), so the sweep arms them again (Rearm).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One lease's subscription to its bound objective's vanilla events (&lt;HandoverFixes selected&gt;): Selected and Deselected
    /// record when the holder's AI took it up or left it (and for what), Completed and Abandoned when it ended by itself. Only
    /// fields are written; nothing is decided here.
    /// </summary>
    internal sealed class ObjectiveWatch
    {
        /// <summary>The objective listened to.</summary>
        public readonly AIObjective Objective;
        /// <summary>The lease the fields go to.</summary>
        private readonly BoardLease lease;
        /// <summary>Game seconds vanilla raised Completed (NaN: not yet).</summary>
        public double CompletedAt = double.NaN;
        /// <summary>Game seconds vanilla raised Abandoned (NaN: not yet).</summary>
        public double AbandonedAt = double.NaN;
        /// <summary>The handlers (kept to unsubscribe the same delegates).</summary>
        private readonly System.Action onSelected, onDeselected, onCompleted, onAbandoned;
        /// <summary>Which handlers are attached now (vanilla drops them after raising the event).</summary>
        private bool selArmed, deselArmed, doneArmed, abandonArmed;

        /// <summary>Builds the watch (not attached yet: <see cref="Rearm"/>).</summary>
        public ObjectiveWatch(BoardLease lease, AIObjective objective)
        {
            this.lease = lease;
            Objective = objective;
            onSelected = Selected;
            onDeselected = Deselected;
            onCompleted = Completed;
            onAbandoned = Abandoned;
        }

        /// <summary>Attaches every handler vanilla dropped after raising its event (the sweep, once a second; never inside vanilla's loops).</summary>
        public void Rearm()
        {
            if (Objective == null) { return; }
            if (!selArmed) { Objective.Selected += onSelected; selArmed = true; }
            if (!deselArmed) { Objective.Deselected += onDeselected; deselArmed = true; }
            if (!doneArmed && double.IsNaN(CompletedAt)) { Objective.Completed += onCompleted; doneArmed = true; }
            if (!abandonArmed && double.IsNaN(AbandonedAt)) { Objective.Abandoned += onAbandoned; abandonArmed = true; }
        }

        /// <summary>Detaches every handler (the lease's binding ends or the switch went off).</summary>
        public void Disarm()
        {
            if (Objective == null) { return; }
            if (selArmed) { Objective.Selected -= onSelected; selArmed = false; }
            if (deselArmed) { Objective.Deselected -= onDeselected; deselArmed = false; }
            if (doneArmed) { Objective.Completed -= onCompleted; doneArmed = false; }
            if (abandonArmed) { Objective.Abandoned -= onAbandoned; abandonArmed = false; }
        }

        /// <summary>Vanilla selected the objective: the holder set out (only a field).</summary>
        private void Selected()
        {
            selArmed = false;
            lease.SelectedAt = Timing.TotalTime;
        }

        /// <summary>Vanilla deselected it: when, and what the holder's AI had current instead (only fields; a read of the manager).</summary>
        private void Deselected()
        {
            deselArmed = false;
            lease.DeselectedAt = Timing.TotalTime;
            lease.DeselectedFor = (lease.Bot?.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
        }

        /// <summary>Vanilla completed it (only a field).</summary>
        private void Completed()
        {
            doneArmed = false;
            CompletedAt = Timing.TotalTime;
        }

        /// <summary>Vanilla abandoned it (only a field).</summary>
        private void Abandoned()
        {
            abandonArmed = false;
            AbandonedAt = Timing.TotalTime;
        }
    }
}
