// contract 2.22.0 (base commit). Owner after fan-out: P1 matrix (the 14 adapters derive from it in App/Domains).
using System;

namespace CrewWorkPriorities
{
    /// <summary>The decisions a domain declares itself the only writer of (invariant I7; CWP120 checks it from 2.22.8).</summary>
    [Flags]
    internal enum ShipWrites
    {
        /// <summary>None declared (every 2.22.0 adapter: they only wrap).</summary>
        None = 0,
        /// <summary>The helm's autopilot and steering.</summary>
        Helm = 1,
        /// <summary>Doors and hatches.</summary>
        Doors = 2,
        /// <summary>The reactor's controls and fuel.</summary>
        Reactor = 4,
        /// <summary>Pumps.</summary>
        Pumps = 8,
        /// <summary>Where items are stored.</summary>
        Storage = 16,
        /// <summary>2.22.8 (C0, SPEC-2.22.8 §3.10): batteries' charge settings (vanilla writes them through its operate objective).</summary>
        Batteries = 32,
    }

    /// <summary>
    /// 全船領域 (2.22 design §3.2): one domain of the ship (維生, 損管, 電力…). All five stages are abstract: leaving one out
    /// doesn't compile, and a cell that isn't covered returns <see cref="Stage.NotCovered"/> with its reason. The host
    /// (<see cref="DomainHost"/>) calls them once a second, each stage in its own try, and keeps every answer for
    /// cwp_matrix. A stage only gets the context it should use: Detect writes the ledger and gives no work; Respond sees
    /// only what the crew knows (I3).
    /// </summary>
    internal abstract class ShipDomain
    {
        /// <summary>The domain's name in Traditional Chinese, as in the matrix ("維生").</summary>
        public abstract string Name { get; }

        /// <summary>What this domain is the only writer of (I7); none for the 2.22.0 adapters.</summary>
        public virtual ShipWrites Writes => ShipWrites.None;

        /// <summary>準備: targets and reorder points; needs that are still in time (before departure, in quiet times).</summary>
        public abstract Stage Prepare(PrepareContext c);

        /// <summary>察覺: stocks and countdowns into the ledger, with their basis. Writes only, gives no work.</summary>
        public abstract Stage Detect(DetectContext c);

        /// <summary>應對: needs from the countdowns the crew knows, or "nobody can" with the reason (I1).</summary>
        public abstract Stage Respond(RespondContext c);

        /// <summary>善後: brings the domain back to readiness after an event, until that is confirmed.</summary>
        public abstract Stage Recover(RecoverContext c);

        /// <summary>回報: what a player should hear (radio, the sub alert) and what the console prints, within Speech's budget.</summary>
        public abstract Stage Report(ReportContext c);
    }
}
