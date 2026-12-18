// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §19.3). Owner after fan-out: K3 (fills the signals from the game in
// App/Incidents/EnemyVessel.Signals.cs and may refine Next; the struct fields are frozen, append only). Pure.
namespace CrewWorkPriorities
{
    /// <summary>
    /// One second's signals of one incident (ADDENDUM §19.3), read by its source on the game's side (K3). "Able" counts are
    /// the server's truth (APPROX A11, A12).
    /// </summary>
    internal readonly struct IncidentSignals
    {
        /// <summary>It is still there (within range, not destroyed); false raises Vanished.</summary>
        public readonly bool Present;
        /// <summary>Someone of ours is assigned to it (a Gun lease aims at it, a Boarding or Extract lease exists).</summary>
        public readonly bool Assigned;
        /// <summary>
        /// The fight is on: a turret on it launched within silentafter, our turret fired at it, or one of its people hit ours
        /// from it (2.22.2 review, combat-4: the boarding party's own fight aboard is not counted; it is Contained's business).
        /// </summary>
        public readonly bool Fighting;
        /// <summary>Turrets on it able to fire (APPROX A11).</summary>
        public readonly int TurretsAble;
        /// <summary>Able hostiles aboard it or within range (APPROX A12).</summary>
        public readonly int HostilesAble;
        /// <summary>One of ours is down on it with no Extract lease holding them.</summary>
        public readonly bool CrewDown;
        /// <summary>A Life or Ship dead letter is open aboard our sub.</summary>
        public readonly bool DeadLetter;
        /// <summary>The owner says the post-battle phase is done.</summary>
        public readonly bool Done;

        /// <summary>The signals.</summary>
        public IncidentSignals(bool present, bool assigned, bool fighting, int turretsAble, int hostilesAble, bool crewDown, bool deadLetter, bool done)
        {
            Present = present;
            Assigned = assigned;
            Fighting = fighting;
            TurretsAble = turretsAble;
            HostilesAble = hostilesAble;
            CrewDown = crewDown;
            DeadLetter = deadLetter;
            Done = done;
        }
    }

    /// <summary>What a run of the incident rules remembers between seconds (since when each sustained condition holds; NaN: not now).</summary>
    internal struct IncidentMemory
    {
        /// <summary>Since when nothing able to fire and no able hostile.</summary>
        public double ClearSince;
        /// <summary>Since when nobody of ours down on it and no dead letter.</summary>
        public double SteadySince;
        /// <summary>2.22.2 review fix: since when no turret on it is able to fire (Detected and Unstaffed read it).</summary>
        public double SilentSince;
        /// <summary>2.22.2 review (combat-10): since when nobody of ours is assigned to it (Assigned reads it).</summary>
        public double UnassignedSince;

        /// <summary>A memory with nothing held yet.</summary>
        public static IncidentMemory Fresh => new IncidentMemory { ClearSince = double.NaN, SteadySince = double.NaN, SilentSince = double.NaN, UnassignedSince = double.NaN };
    }

    /// <summary>The incident's event from its signals (ADDENDUM §19.3): the rules the book applies every second, pure.</summary>
    internal static partial class IncidentRules
    {
        /// <summary>Seconds of no able hostile and no able turret before it is cleared.</summary>
        public const float ClearFor = 30f;
        /// <summary>Seconds of ours steady before contained becomes recovered.</summary>
        public const float SteadyFor = 20f;
        /// <summary>
        /// 2.22.2 review fix: seconds a detected vessel has no turret able to fire before it counts as contained (its turrets
        /// silent or unmanned: a player may board it, and the boarding party is offered from Contained on). APPROX A11.
        /// </summary>
        public const float SilentFor = 20f;

        /// <summary>
        /// The event of this second for a run in <paramref name="state"/> with <paramref name="s"/> (null: none), keeping the
        /// sustained conditions in <paramref name="memory"/>. Vanished first, then Relapse (preempting), then the state's own.
        /// </summary>
        public static IncidentEvent? Next(in IncidentSignals s, IncidentState state, ref IncidentMemory memory, double now)
        {
            bool clear = s.TurretsAble == 0 && s.HostilesAble == 0;
            bool steady = !s.CrewDown && !s.DeadLetter;
            memory.ClearSince = clear ? (double.IsNaN(memory.ClearSince) ? now : memory.ClearSince) : double.NaN;
            memory.SteadySince = steady ? (double.IsNaN(memory.SteadySince) ? now : memory.SteadySince) : double.NaN;
            bool silent = s.TurretsAble == 0;
            memory.SilentSince = silent ? (double.IsNaN(memory.SilentSince) ? now : memory.SilentSince) : double.NaN;
            memory.UnassignedSince = !s.Assigned ? (double.IsNaN(memory.UnassignedSince) ? now : memory.UnassignedSince) : double.NaN;
            if (state == IncidentState.Retired) { return null; }
            if (!s.Present) { return IncidentEvent.Vanished; }
            bool relapse = s.TurretsAble > 0 && s.Fighting;
            switch (state)
            {
                case IncidentState.Detected:
                case IncidentState.Unstaffed:
                    if (relapse) { return IncidentEvent.Relapse; }
                    if (s.Assigned) { return IncidentEvent.Assign; }
                    // 2.22.2 review fix: nobody assigned, but its turrets silent or unmanned for SilentFor → Contained.
                    return Held(memory.SilentSince, now, SilentFor) ? IncidentEvent.Silence : null;
                case IncidentState.Assigned:
                    // 2.22.2 review (combat-3): no Working without a turret on it able to fire (our own shot at an unmanned
                    // vessel is not a fight that should pull the boarding party home).
                    if (relapse) { return IncidentEvent.Engage; }
                    if (s.TurretsAble == 0) { return IncidentEvent.Silence; }
                    // 2.22.2 review (combat-10): back to detected only after nobody of ours was assigned for the timeout
                    // (it was: 60 s after entering, then reassigned the next second, every minute).
                    return Held(memory.UnassignedSince, now, IncidentMachine.AssignedTimeout) ? IncidentEvent.Lapse : null;
                case IncidentState.Working:
                    return s.TurretsAble == 0 ? IncidentEvent.Silence : null;
                case IncidentState.Contained:
                    if (relapse) { return IncidentEvent.Relapse; }
                    if (Held(memory.ClearSince, now, ClearFor)) { return IncidentEvent.Clear; }
                    return Held(memory.SteadySince, now, SteadyFor) ? IncidentEvent.Steady : null;
                case IncidentState.Recovered:
                    if (relapse) { return IncidentEvent.Relapse; }
                    if (Held(memory.ClearSince, now, ClearFor)) { return IncidentEvent.Clear; }
                    return s.CrewDown ? IncidentEvent.Hurt : null;
                case IncidentState.Closed:
                    if (relapse) { return IncidentEvent.Relapse; }
                    // 2.22.2 review (combat-3): an able hostile seen again with no turret able to fire is contained, not a fight.
                    // 2.22.2 deep review 3: a hostile seated at a powered turret that has not fired is contained too, as in every
                    // earlier state (only Fighting relapses): Working would block extraction aboard with no end while he sits.
                    if (s.HostilesAble > 0) { return IncidentEvent.Reappear; }
                    return s.Done ? IncidentEvent.Done : null;
            }
            return null;
        }

        /// <summary>A condition held since <paramref name="since"/> has lasted <paramref name="need"/> seconds at <paramref name="now"/>.</summary>
        private static bool Held(double since, double now, float need) => !double.IsNaN(since) && now - since >= need;
    }
}
