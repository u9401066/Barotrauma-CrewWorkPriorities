// contract 2.22.10 C0 (SPEC-2.22.10 §3.6, §4.1, D-10.6). Owner after fan-out: K1. Append only (the index of ShipMode's cached
// gates). Pure: an enum. Each value names one private crisis predicate that ShipModeRules.Gate reproduces exactly.
namespace CrewWorkPriorities
{
    /// <summary>
    /// One ship-wide "may this work go on now?" question (2.22.10 §3.6): the private Calm/Quiet copies of eight versions merged
    /// into one owner. ShipMode computes every gate once a second from the same signals (A-10.2: an answer can be up to 1 s old).
    /// </summary>
    internal enum ShipGate : byte
    {
        /// <summary>Chores: no combat flag, not boarded, no damage control (AmmoStock, Storage, FloorSweep, Fabrication Quiet).</summary>
        Chores = 0,
        /// <summary>Chores while boarded too: no combat flag, no damage control (Tidy.Quiet).</summary>
        ChoresNoBoarding,
        /// <summary>
        /// Medicine crafting: (no combat flag, or after a won or held battle with the ship quiet), no damage control, no fire
        /// team, not boarded (MedicalCrafting.Calm; its own arrest term stays there).
        /// </summary>
        MedicalCraft,
        /// <summary>The sidearm trips: no combat flag, no damage control, not boarded (Sidearm.Calm).</summary>
        Sidearm,
        /// <summary>
        /// The gun watch's rotation, its ship part: no combat flag, damage control below level 2, not boarded
        /// (Gunnery.Rotation.Quiet; the boss and the guns' facing stay Gunnery's own terms).
        /// </summary>
        GunRotation,
        /// <summary>The stock ledger's needs become work: the ship mode is Cruising or Docked (StockLedger.Calm).</summary>
        Ledger,
        /// <summary>Calm: docked or cruising with no incident open and no dead letter (ShipMode.Calm; CarePlan.Deferred.Calm).</summary>
        Calm,
    }
}
