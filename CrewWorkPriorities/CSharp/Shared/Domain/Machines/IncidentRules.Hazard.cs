// contract 2.22.4 C0 (SPEC-2.22.4 §3.4, §4.2). Owner after fan-out: K3 (NextHazard's rules; the struct fields are frozen,
// append only). Pure: BCL and this mod's Domain types only, no game type, no clock (the time is a parameter).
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
        /// <summary>
        /// The event of this second for a breach or fire run in <paramref name="now"/> with <paramref name="s"/> (null: none),
        /// keeping the held conditions in <paramref name="m"/>. C0: no event (K3 writes the rules of §5 K3 task 2: Present
        /// false → Vanished from Detected/Unstaffed or the Recover/Done chain; Assigned → Assign; OnSite → Arrive; Contained →
        /// Contain; Recovered held 10 s → Done; Assigned lost → Drop; Present again after Contained → Relapse).
        /// </summary>
        public static IncidentEvent? NextHazard(in HazardSignals s, IncidentState now, ref HazardMemory m, double t) => null;
    }
}
