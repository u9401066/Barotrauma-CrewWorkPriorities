// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §7.1). Owner after fan-out: K2 (writes the dead letters; DeadLetterOpen's
// signature is frozen: IncidentBook.Calm and K3's enemy-vessel signals read it).
namespace CrewWorkPriorities
{
    /// <summary>The board's dead letters (2.22.2 §7.1): a Life or Ship task with a clock that nobody can reach in time, named with its reason.</summary>
    internal static partial class WorkBoard
    {
        /// <summary>A Life or Ship dead letter is open now. C0 stub: none (the base has no dead letters).</summary>
        internal static bool DeadLetterOpen() => false;
    }
}
