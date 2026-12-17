// contract 2.22.0 (base commit). Owner after fan-out: P2 ledger. Called by P1's adapters' Detect stages (損管: LedgerFlood and
// LedgerHull; 電力: LedgerPower; 維生: LedgerAir). Each returns how many stocks and countdowns it wrote.
// TODO(P2): copy this second's clocks into the ledger with their basis (FloodClock and each pool, BuoyancyClock, CrushClock,
// PowerClock, AirClock and each occupied room), without computing anything new; "帳本 = 舊時鐘" in DevTest.LedgerSmoke.
namespace CrewWorkPriorities
{
    /// <summary>Damage control's clocks into the ship's ledger (2.22.0 M1): the bridge the domains' Detect stages call (stub until P2).</summary>
    internal static partial class DamageControl
    {
        /// <summary>Each pool of dry rooms and the whole ship's flood clock (stub: writes nothing until P2).</summary>
        internal static int LedgerFlood(DetectContext c) => 0;

        /// <summary>The buoyancy and crush clocks, the depth margin (stub: writes nothing until P2).</summary>
        internal static int LedgerHull(DetectContext c) => 0;

        /// <summary>The batteries and what power keeps going (stub: writes nothing until P2).</summary>
        internal static int LedgerPower(DetectContext c) => 0;

        /// <summary>Each occupied room's air (stub: writes nothing until P2).</summary>
        internal static int LedgerAir(DetectContext c) => 0;
    }
}