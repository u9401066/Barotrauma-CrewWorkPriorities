// contract 2.22.5 C0 (ROADMAP §3.9 and §4.2 "Mirrors": the 2.22.4 cut item 1 carried in; SPEC-2.22.5 §7.3). Owner after
// fan-out: K3 (the bodies: one Tracked run per escort and per warden, built from EscortMirror.Spec / WardenMirror.Spec as
// MachineCatalog lists them, CWP103; the hooks in AIObjectiveEscort.Evaluate's SetPhase and AIObjectiveFuelWatch's State
// writes). Board layer: the features call in with the Domain steps (Board names no feature). Read-only by design: a write
// the table does not allow changes nothing in the escort or the warden, it is a problem line and a count (as the lease
// mirror, 2.22.4 §3.5). Only while <MachineFixes mirrors> is on. C0 body: neutral (nothing tracked).
namespace CrewWorkPriorities
{
    /// <summary>
    /// 狀態鏡像 (2.22.5): the escort objective's phases and the reactor warden's states as validated, read-only machines, so
    /// the machine checker, the I2 monitor and cwp_board check see them like every other machine.
    /// </summary>
    internal static class Mirrors
    {
        /// <summary>Writes this round the table did not allow (both mirrors).</summary>
        public static int Illegal { get; private set; }

        /// <summary>The module: its round reset.</summary>
        internal static Module Register() => new Module("狀態鏡像")
        {
            Reset = Reset,
        };

        /// <summary>An escort's phase write (AIObjectiveEscort.SetPhase): its run begins at the first write and steps by the table.</summary>
        public static void Escort(int botId, string who, EscortStep to, double now)
        {
        }

        /// <summary>The escort objective of <paramref name="botId"/> is gone: its run ends.</summary>
        public static void EndEscort(int botId, double now)
        {
        }

        /// <summary>A warden's state write (AIObjectiveFuelWatch.State): its run begins at the first write and steps by the table.</summary>
        public static void Warden(int botId, string who, WardenStep to, double now)
        {
        }

        /// <summary>The warden objective of <paramref name="botId"/> is gone (its lease ended): its run ends.</summary>
        public static void EndWarden(int botId, double now)
        {
        }

        /// <summary>Round start: forgets every run and the count.</summary>
        public static void Reset()
        {
            Illegal = 0;
        }
    }
}
