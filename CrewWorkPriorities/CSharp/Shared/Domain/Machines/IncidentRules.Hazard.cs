// contract 2.22.4 C0 (SPEC-2.22.4 §3.4, §4.2). Owner after fan-out: K3 (NextHazard's rules; the struct fields are frozen,
// append only; 2.22.4 K3: NextHazard written). Pure: BCL and this mod's Domain types only, no game type, no clock (the
// time is a parameter).
namespace CrewWorkPriorities
{
    /// <summary>
    /// One second's signals of one breach or fire incident (§3.4), read by its feed on the game's side (K3:
    /// App/Incidents/Breach.Feed.cs, Fire.Feed.cs) from what the crew knows (Awareness), the leases and the hull.
    /// </summary>
    internal readonly struct HazardSignals
    {
        /// <summary>The hazard is there and known (a known open outer gap of the hull; a known fire in it); false raises Vanished or the recovery chain.</summary>
        public readonly bool Present;
        /// <summary>A lease targets it (a DamageDuty or seal lease at a gap of the hull; a FireTeam lease whose site is the hull).</summary>
        public readonly bool Assigned;
        /// <summary>A leased hand is on site (in the hull, or next to it for outer welding; with an extinguisher for a fire).</summary>
        public readonly bool OnSite;
        /// <summary>Contained: every outer gap of the hull closed; no fire source in it.</summary>
        public readonly bool Contained;
        /// <summary>Recovered: water under 5 % (known); air and heat back (oxygen ≥ 0.5, no fire for 30 s).</summary>
        public readonly bool Recovered;
        /// <summary>The declared reason nobody is sent ("留給玩家", "抽水優先", "沒有焊槍燃料"…); null: none declared (I1 reads it).</summary>
        public readonly string Deferred;

        /// <summary>The signals.</summary>
        public HazardSignals(bool present, bool assigned, bool onSite, bool contained, bool recovered, string deferred)
        {
            Present = present;
            Assigned = assigned;
            OnSite = onSite;
            Contained = contained;
            Recovered = recovered;
            Deferred = deferred;
        }
    }

    /// <summary>What a hazard run of the incident rules remembers between seconds (since when a held condition holds; NaN: not now).</summary>
    internal struct HazardMemory
    {
        /// <summary>Since when the hazard is contained.</summary>
        public double ContainedSince;
        /// <summary>Since when the room is recovered.</summary>
        public double RecoveredSince;

        /// <summary>A memory with nothing held yet.</summary>
        public static HazardMemory Fresh => new HazardMemory { ContainedSince = double.NaN, RecoveredSince = double.NaN };
    }

    /// <summary>The breach and fire incidents' event from their signals (2.22.4 §3.4), pure.</summary>
    internal static partial class IncidentRules
    {
        /// <summary>Seconds the room must stay recovered before a recovered hazard is closed (Done; §5 K3 task 2).</summary>
        public const float RecoveredFor = 10f;

        /// <summary>
        /// The event of this second for a breach or fire run in <paramref name="now"/> with <paramref name="s"/> (null: none),
        /// keeping the held conditions in <paramref name="m"/> (§5 K3 task 2). Only events the §3.4 table has an edge for in
        /// that state are returned:
        /// Detected/Unstaffed: gone (no longer known) → Vanished; a lease → Assign.
        /// Assigned: gone → Vanished; the lease lost → Drop; the hand on site → Arrive.
        /// Working: contained → Contain; gone otherwise (the crew lost track) → Vanished; the lease lost → Drop.
        /// Contained: present again → Relapse; the room back → Recover.
        /// Recovered: present again → Relapse; the room back for <see cref="RecoveredFor"/> → Done.
        /// Closed: present again → Vanished (this run retires; the next second a new one begins).
        /// The book chains up to three of these in one second (a fire found and put out within it).
        /// </summary>
        public static IncidentEvent? NextHazard(in HazardSignals s, IncidentState now, ref HazardMemory m, double t)
        {
            m.ContainedSince = s.Contained ? (double.IsNaN(m.ContainedSince) ? t : m.ContainedSince) : double.NaN;
            m.RecoveredSince = s.Recovered && !s.Present ? (double.IsNaN(m.RecoveredSince) ? t : m.RecoveredSince) : double.NaN;
            switch (now)
            {
                case IncidentState.Detected:
                case IncidentState.Unstaffed:
                    if (!s.Present) { return IncidentEvent.Vanished; }
                    return s.Assigned ? IncidentEvent.Assign : null;
                case IncidentState.Assigned:
                    if (!s.Present) { return IncidentEvent.Vanished; }
                    if (!s.Assigned) { return IncidentEvent.Drop; }
                    return s.OnSite ? IncidentEvent.Arrive : null;
                case IncidentState.Working:
                    if (s.Contained && !s.Present) { return IncidentEvent.Contain; }
                    if (!s.Present) { return IncidentEvent.Vanished; }
                    return s.Assigned ? null : IncidentEvent.Drop;
                case IncidentState.Contained:
                    if (s.Present) { return IncidentEvent.Relapse; }
                    return s.Recovered ? IncidentEvent.Recover : null;
                case IncidentState.Recovered:
                    if (s.Present) { return IncidentEvent.Relapse; }
                    return !double.IsNaN(m.RecoveredSince) && t - m.RecoveredSince >= RecoveredFor ? IncidentEvent.Done : null;
                case IncidentState.Closed:
                    return s.Present ? IncidentEvent.Vanished : null;
                default:
                    return null;
            }
        }
    }
}
