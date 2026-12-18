// contract 2.22.5 C0 (ROADMAP §3.9 / §4.2 "Mirrors", SPEC-2.22.4 cut item 1 carried into 2.22.5). Owner after fan-out: K3
// (the real table: read AIObjectiveEscort.Evaluate's SetPhase calls and keep only the moves it makes, the rest an explicit
// ignore; reported in NOTES-K3). The enums are frozen (append only). Pure: BCL and this mod's Domain types only.
// C0 table: permissive (every phase may follow every other), so the checker passes and MachineCatalog is final at C0.
// The escort is a player's order, so its working phases are Held (D10: a player's order is exempt from the timeout rule).
namespace CrewWorkPriorities
{
    /// <summary>The escort objective's phase as the read-only mirror sees it (AIObjectiveEscort.Phase, plus the end). Start: Idle.</summary>
    internal enum EscortStep : byte
    {
        /// <summary>No charge (the Ground state).</summary>
        Idle,
        /// <summary>Fetching the kit right after the order.</summary>
        Prepare,
        /// <summary>Aboard, normal work.</summary>
        Standby,
        /// <summary>The charge is suited up or in the airlock: suiting up and joining.</summary>
        Gather,
        /// <summary>The charge is away: role work in the field.</summary>
        Follow,
        /// <summary>The charge is home, the escort isn't.</summary>
        Return,
        /// <summary>The objective is gone (terminal).</summary>
        Ended,
    }

    /// <summary>A phase write of the escort objective, as the mirror's event (To&lt;phase&gt;, or End).</summary>
    internal enum EscortStepEvent : byte
    {
        /// <summary>SetPhase(Idle).</summary>
        ToIdle,
        /// <summary>SetPhase(Prepare).</summary>
        ToPrepare,
        /// <summary>SetPhase(Standby).</summary>
        ToStandby,
        /// <summary>SetPhase(Gather).</summary>
        ToGather,
        /// <summary>SetPhase(Follow).</summary>
        ToFollow,
        /// <summary>SetPhase(Return).</summary>
        ToReturn,
        /// <summary>The objective ended.</summary>
        End,
    }

    /// <summary>
    /// 陪同鏡像 (2.22.5, the 2.22.4 cut item 1): the escort objective's phases as a validated, read-only machine. Stability
    /// over purity: an illegal write changes nothing in the escort, it is a problem line and a count (Board/Machines/Mirrors).
    /// </summary>
    internal static class EscortMirror
    {
        /// <summary>The machine's name in the journal.</summary>
        public const string Name = "陪同";

        /// <summary>The words of each phase, in <see cref="EscortStep"/> order (Ended last).</summary>
        private static readonly string[] Words = { "待命中", "準備", "船上待命", "集合", "跟隨", "返回", "結束" };

        /// <summary>The spec (C0: permissive; K3 narrows it to the moves SetPhase makes).</summary>
        public static MachineSpec<EscortStep, EscortStepEvent> Spec()
        {
            var b = MachineSpec<EscortStep, EscortStepEvent>.Define(Name, EscortStep.Idle)
                .Ground(EscortStep.Idle, Words[0])
                .Terminal(EscortStep.Ended, Words[6]);
            for (int s = 1; s <= 5; s++) { b.Held((EscortStep)s, Words[s], "陪同命令"); }
            for (int s = 0; s <= 5; s++)
            {
                for (int t = 0; t <= 5; t++)
                {
                    if (s == t) { b.Ignore((EscortStep)s, (EscortStepEvent)t, "已在這個階段"); }
                    else { b.On((EscortStep)s, (EscortStepEvent)t, (EscortStep)t); }
                }
                b.On((EscortStep)s, EscortStepEvent.End, EscortStep.Ended);
            }
            return b.Build();
        }
    }
}
