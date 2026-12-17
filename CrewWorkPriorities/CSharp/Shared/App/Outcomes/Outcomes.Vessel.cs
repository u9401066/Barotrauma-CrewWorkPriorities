// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §15.1 item 9). Owner after fan-out: K3. Registered in Outcomes.Register (C0).
namespace CrewWorkPriorities
{
    /// <summary>The round report's lines of the enemy-vessel incident, boarding and extraction (ADDENDUM §19, §20).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// The round line of the enemy-vessel incident, boarding and extraction ("": none this round): the runs, the median
        /// seconds from 察覺 to 壓制 and to 肅清, and the Boarding and Extract grants and rescues (EnemyVessel.RoundLine).
        /// </summary>
        internal static string VesselReport() => EnemyVessel.RoundLine();
    }
}
