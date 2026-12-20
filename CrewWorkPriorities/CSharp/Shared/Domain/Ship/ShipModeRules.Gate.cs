// contract 2.22.10 C0 (SPEC-2.22.10 §3.6, §4.1, D-10.6). Owner after fan-out: K1. Pure. Each case copies today's private
// predicate's expression with its source in a comment; ShipMode caches the answers once a second (computed from C0 on, read
// only after K2/K3 move their call sites, and live as the owner after K1). Lint R39 counts the private copies until they go.
namespace CrewWorkPriorities
{
    /// <summary>2.22.10 (§3.6): the ship-wide gates, one expression per <see cref="ShipGate"/>.</summary>
    internal static partial class ShipModeRules
    {
        /// <summary>
        /// The answer of gate <paramref name="g"/> in mode <paramref name="m"/> with signals <paramref name="s"/> (false for an
        /// unknown value). Peace, Boarded, DamageActive, FireActive, DamageHigh and EnemyHeld are the old flags as
        /// App/ShipSignalSource.cs reads them; the mode's Quiet and Calm are this class's own rules.
        /// </summary>
        public static bool Gate(ShipGate g, ShipModeState m, in ShipSignals s) => g switch
        {
            // Combat/AmmoStock/AmmoStock.Board.cs:73, Logistics/Storage/Storage.Board.cs:58, Logistics/Storage/FloorSweep.Board.cs:171,
            // Work/Fabrication/Fabrication.Board.cs:225: WorldState.Holds(Cond.Peace) && !WorldState.Boarded && !DamageControl.Active.
            ShipGate.Chores => s.Peace && !s.Boarded && !s.DamageActive,
            // Logistics/Storage/Tidy.Board.cs:119: WorldState.Holds(Cond.Peace) && !DamageControl.Active.
            ShipGate.ChoresNoBoarding => s.Peace && !s.DamageActive,
            // Medical/Supplies/MedicalCrafting.cs:150-160: (Peace || AfterBattle()) && !DamageControl.Active && !FireFighting.Active
            // && !WorldState.Boarded, AfterBattle = an enemy vessel Contained/Recovered/Closed && ShipMode.Quiet (the mode is live here).
            ShipGate.MedicalCraft => (s.Peace || (s.EnemyHeld && Quiet(m, s))) && !s.DamageActive && !s.FireActive && !s.Boarded,
            // Combat/Armory/Sidearm.Trip.cs:34: WorldState.Holds(Cond.Peace) && !DamageControl.Active && !WorldState.Boarded.
            ShipGate.Sidearm => s.Peace && !s.DamageActive && !s.Boarded,
            // Combat/Turrets/Gunnery.Rotation.cs:142-144, the ship part of Quiet: !WorldState.InCombat && DamageControl.Level < 2
            // && !WorldState.Boarded (BossActive and the guns' facing are Gunnery's own and stay there).
            ShipGate.GunRotation => s.Peace && !s.DamageHigh && !s.Boarded,
            // Logistics/Stock/StockLedger.cs:162: ShipMode.Mode is Docked or Cruising.
            ShipGate.Ledger => m == ShipModeState.Docked || m == ShipModeState.Cruising,
            // Board/Ship/ShipMode.cs Calm (Medical/Plan/CarePlan.Deferred.cs:125 reads it while the mode is live).
            ShipGate.Calm => Calm(m, s),
            _ => false,
        };
    }
}
