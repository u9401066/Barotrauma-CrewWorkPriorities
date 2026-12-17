// contract 2.22.0 (base commit). Owner after fan-out: P2 ledger (new kinds are appended at the end, never renumbered).
// Pure: BCL only, no game type, no clock.
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Where a number in the ship's ledger comes from (2.22, invariant I3: what is said = what is known = what is done).
    /// Work is given only on <see cref="Known"/> and <see cref="Estimated"/> values; a <see cref="Truth"/> value (the game's
    /// real state, which no crewmate has seen) may feed a forecast or a monitor, never a job or a line a player hears.
    /// </summary>
    internal enum Basis
    {
        /// <summary>From what the crew knows (Awareness: seen, heard, told, read from a gauge).</summary>
        Known = 0,
        /// <summary>Worked out from known values with the game's own rules (a pool's fill time from its known breaches).</summary>
        Estimated = 1,
        /// <summary>The game's real state, known or not (for forecasts and monitors only).</summary>
        Truth = 2,
    }

    /// <summary>
    /// What a stock in the ship's ledger is (2.22 design §1.1): every response adds an inflow to or takes an outflow from
    /// one of these. Units are fixed per kind and written on each value.
    /// </summary>
    internal enum StockKind
    {
        /// <summary>No kind (an empty id).</summary>
        None = 0,
        /// <summary>The oxygen of one air pool (scope: the pool's main room), in the game's oxygen units above the low line.</summary>
        Air,
        /// <summary>The room a pool of dry rooms has left before it is full (scope: the pool's main room), in water volume units.</summary>
        DryVolume,
        /// <summary>How much more water the dry rooms may take before the sub is too heavy (scope 0), in water volume units.</summary>
        Buoyancy,
        /// <summary>Metres left above the crush depth (scope 0).</summary>
        DepthMargin,
        /// <summary>A room's margin before lethal pressure (scope: the room), in water volume units.</summary>
        Pressure,
        /// <summary>The batteries' charge (scope 0), in the game's charge units.</summary>
        Battery,
        /// <summary>A reactor's fuel (scope: the reactor item), in condition points.</summary>
        ReactorFuel,
        /// <summary>Diving suits ready to wear aboard (scope 0), a count.</summary>
        Suits,
        /// <summary>Oxygen tanks (scope 0), a count.</summary>
        O2Tanks,
        /// <summary>Welding fuel (scope 0), in tank condition points.</summary>
        WeldFuel,
        /// <summary>Extinguishers and foam (scope 0), a count.</summary>
        Extinguish,
        /// <summary>One turret's ammunition (scope: the turret item), in rounds.</summary>
        TurretAmmo,
        /// <summary>A medicine (variant: its identifier), a count.</summary>
        Medicine,
        /// <summary>Blood packs (variant: the blood type), a count.</summary>
        Blood,
        /// <summary>Free storage slots (scope 0), a count.</summary>
        Storage,
        /// <summary>The campaign's money, in marks.</summary>
        Money,
        /// <summary>One person's life (scope: the character), in vitality points.</summary>
        Life,
        /// <summary>2.22.1: spare reactor fuel rods (scope: 0 the sub, or the station's entity id), a count.</summary>
        FuelRods,
        /// <summary>2.22.1: charged battery cells for tools and scooters (scope as <see cref="FuelRods"/>), a count.</summary>
        Cells,
        /// <summary>2.22.1: a crafting material (variant: its identifier; scope as <see cref="FuelRods"/>), a count.</summary>
        Material,
    }

    /// <summary>A stock's identity in the ledger: its kind, the entity it is about (0: the whole ship) and an optional variant.</summary>
    internal readonly struct StockId : IEquatable<StockId>
    {
        /// <summary>What the stock is.</summary>
        public readonly StockKind Kind;
        /// <summary>The game entity id of its scope (a pool's main room, a room, a person, a turret); 0 for the whole ship.</summary>
        public readonly int Scope;
        /// <summary>A variant (a medicine's identifier, an ammunition kind); null when the kind has none.</summary>
        public readonly string Variant;

        /// <summary>Builds an id; publishers derive the scope from stable entity ids, never from list positions.</summary>
        public StockId(StockKind kind, int scope = 0, string variant = null)
        {
            Kind = kind;
            Scope = scope;
            Variant = variant;
        }

        /// <summary>The empty id.</summary>
        public bool IsEmpty => Kind == StockKind.None;

        /// <summary>Same kind, scope and variant (ordinal).</summary>
        public bool Equals(StockId other) => Kind == other.Kind && Scope == other.Scope && string.Equals(Variant, other.Variant, StringComparison.Ordinal);

        /// <summary>Same as <see cref="Equals(StockId)"/> for a boxed id.</summary>
        public override bool Equals(object obj) => obj is StockId other && Equals(other);

        /// <summary>A hash of the three parts.</summary>
        public override int GetHashCode() => ((int)Kind * 397 ^ Scope) * 31 + (Variant == null ? 0 : StringComparer.Ordinal.GetHashCode(Variant));

        /// <summary>"air:1234" or "medicine:0/antibleeding1", for the console and the journal.</summary>
        public override string ToString() => $"{Kind.ToString().ToLowerInvariant()}:{Scope}{(Variant == null ? "" : "/" + Variant)}";
    }
}
