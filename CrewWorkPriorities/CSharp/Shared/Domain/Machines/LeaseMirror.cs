// contract 2.22.4 C0 (SPEC-2.22.4 §3.5, §4.2). Owner after fan-out: K2 (the explicit ignores for rule 6, review of the table;
// Board/Leases/Leases.Mirror.cs validates every lease state write against it). Pure: BCL and this mod's Domain types only.
// 2.22.4 K2: the ignores of rule 6 (the writes the lease code never makes).
namespace CrewWorkPriorities
{
    /// <summary>A lease's phase as the mirror sees it (L2, §3.5): the four LeaseState values and the end. Start: Travelling.</summary>
    internal enum LeasePhase : byte
    {
        /// <summary>Granted, on its way (Watched).</summary>
        Travelling,
        /// <summary>At it (the Ground state).</summary>
        Working,
        /// <summary>Suspended (Watched).</summary>
        Parked,
        /// <summary>An incoming relief, not yet taken over (Watched).</summary>
        Relieving,
        /// <summary>Ended (Terminal).</summary>
        Ended,
    }

    /// <summary>A lease state write, as the mirror's event.</summary>
    internal enum LeaseMove : byte
    {
        /// <summary>The holder is on site (→ Working).</summary>
        Arrive,
        /// <summary>Parked (→ Parked).</summary>
        Park,
        /// <summary>Resumed or set out again (→ Travelling).</summary>
        Resume,
        /// <summary>Became an incoming relief (→ Relieving).</summary>
        Relieve,
        /// <summary>Ended (→ Ended).</summary>
        End,
    }

    /// <summary>
    /// 租約鏡像 (L2, §3.5): the lease state writes as a validated machine. Stability over purity: an illegal write is still
    /// applied by Leases.SetState, with a problem line and a count (K2).
    /// </summary>
    internal static class LeaseMirror
    {
        /// <summary>The machine's name in the journal ("[CWP 租約] …").</summary>
        public const string Name = "租約";

        /// <summary>The spec (built per call; Leases.Mirror keeps one).</summary>
        public static MachineSpec<LeasePhase, LeaseMove> Spec() =>
            MachineSpec<LeasePhase, LeaseMove>.Define(Name, LeasePhase.Travelling)
                .Watched(LeasePhase.Travelling, "在路上", Hysteresis.LeaseTravelHorizon)
                .Ground(LeasePhase.Working, "照做")
                .Watched(LeasePhase.Parked, "停放", Hysteresis.LeaseParkedHorizon)
                .Watched(LeasePhase.Relieving, "接班中", Hysteresis.LeaseRelievingHorizon)
                .Terminal(LeasePhase.Ended, "結束")
                .On(LeasePhase.Travelling, LeaseMove.Arrive, LeasePhase.Working)
                .On(LeasePhase.Travelling, LeaseMove.Park, LeasePhase.Parked)
                .On(LeasePhase.Travelling, LeaseMove.Relieve, LeasePhase.Relieving)
                .On(LeasePhase.Travelling, LeaseMove.End, LeasePhase.Ended)
                .On(LeasePhase.Working, LeaseMove.Park, LeasePhase.Parked)
                .On(LeasePhase.Working, LeaseMove.Relieve, LeasePhase.Relieving)
                .On(LeasePhase.Working, LeaseMove.End, LeasePhase.Ended)
                .On(LeasePhase.Parked, LeaseMove.Resume, LeasePhase.Travelling)
                .On(LeasePhase.Parked, LeaseMove.End, LeasePhase.Ended)
                .On(LeasePhase.Relieving, LeaseMove.Resume, LeasePhase.Travelling)
                .On(LeasePhase.Relieving, LeaseMove.Arrive, LeasePhase.Working)
                .On(LeasePhase.Relieving, LeaseMove.End, LeasePhase.Ended)
                // 2.22.4 K2 (rule 6): every other write is not in the lease code's own rules (Leases.Sweep sets Working only from
                // Travelling, ResumeNow only from Parked, ParkNow never on a parked lease): applied, and reported as illegal.
                .Ignore(LeasePhase.Travelling, LeaseMove.Resume, IllegalWrite)
                .Ignore(LeasePhase.Working, LeaseMove.Arrive, IllegalWrite)
                .Ignore(LeasePhase.Working, LeaseMove.Resume, IllegalWrite)
                .Ignore(LeasePhase.Parked, LeaseMove.Arrive, IllegalWrite)
                .Ignore(LeasePhase.Parked, LeaseMove.Park, IllegalWrite)
                .Ignore(LeasePhase.Parked, LeaseMove.Relieve, IllegalWrite)
                .Ignore(LeasePhase.Relieving, LeaseMove.Park, IllegalWrite)
                .Ignore(LeasePhase.Relieving, LeaseMove.Relieve, IllegalWrite)
                .Build();

        /// <summary>The reason of every ignored lease write: the mirror doesn't move, Leases.SetState applies it and reports it.</summary>
        private const string IllegalWrite = "租約程式不該這樣寫：照寫，並記一筆不合法的轉移";

        /// <summary>The phase of a lease state.</summary>
        public static LeasePhase Of(LeaseState s) => s switch
        {
            LeaseState.Working => LeasePhase.Working,
            LeaseState.Parked => LeasePhase.Parked,
            LeaseState.Relieving => LeasePhase.Relieving,
            _ => LeasePhase.Travelling,
        };

        /// <summary>
        /// The move a write from <paramref name="from"/> to <paramref name="to"/> is (null: no move, or out of Ended); whether
        /// the move is legal there is the spec's table (<c>Spec().TryNext(from, move, out _)</c>; K2's mirror asks it).
        /// </summary>
        public static LeaseMove? Move(LeasePhase from, LeasePhase to)
        {
            LeaseMove? move = to switch
            {
                LeasePhase.Working => LeaseMove.Arrive,
                LeasePhase.Parked => LeaseMove.Park,
                LeasePhase.Travelling => LeaseMove.Resume,
                LeasePhase.Relieving => LeaseMove.Relieve,
                LeasePhase.Ended => LeaseMove.End,
                _ => null,
            };
            return from == to || from == LeasePhase.Ended ? null : move;
        }
    }
}
