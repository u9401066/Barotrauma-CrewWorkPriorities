// contract 2.22.5 C0 (ROADMAP §3.9 / §4.2 "Mirrors", SPEC-2.22.4 cut item 1 carried into 2.22.5). The enums are frozen
// (append only). Pure: BCL and this mod's Domain types only.
// 2.22.5 K3: the table, read from AIObjectiveEscort.Evaluate. The objective starts in Prepare (its field's initial value,
// AIObjectiveEscort.cs), and Evaluate picks the phase afresh every evaluation from the charge and the kit: Idle whenever the
// charge is gone (from any phase; a charge found again by the retry leaves Idle for any phase), Prepare while the kit is
// missing right after the order or again on the way out (topping up), Standby or Return at home (aboard our sub or not),
// Gather or Follow while the charge leaves or is away. Every one of those conditions can follow every other between two
// evaluations (the charge can come home, die, or go out at any time), so every move between two different phases is one
// SetPhase makes: the table allows them all, and only the same phase again (SetPhase returns on it) is ignored. Idle is the
// Ground state; the working phases are Held (D10: by the player's order, or by the board's sortie lease for an auto escort).
namespace CrewWorkPriorities
{
    /// <summary>The escort objective's phase as the read-only mirror sees it (AIObjectiveEscort.Phase, plus the end). Start: Prepare.</summary>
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

        /// <summary>The words of each phase, in <see cref="EscortStep"/> order (Ended last): the escort's own status words (AIObjectiveEscort.Status).</summary>
        private static readonly string[] Words = { "沒有陪同對象", "準備裝備", "船上待命", "集合（準備出艙）", "隨行中", "返回船上", "結束" };

        /// <summary>
        /// The spec (2.22.5 K3; see the file's head): starts in Prepare; every move between two different phases is one
        /// SetPhase makes; the same phase again is ignored; any phase ends.
        /// </summary>
        public static MachineSpec<EscortStep, EscortStepEvent> Spec()
        {
            var b = MachineSpec<EscortStep, EscortStepEvent>.Define(Name, EscortStep.Prepare)
                .Ground(EscortStep.Idle, Words[0])
                .Terminal(EscortStep.Ended, Words[6]);
            for (int s = 1; s <= 5; s++) { b.Held((EscortStep)s, Words[s], "陪同命令或出艙增援的租約"); }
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
