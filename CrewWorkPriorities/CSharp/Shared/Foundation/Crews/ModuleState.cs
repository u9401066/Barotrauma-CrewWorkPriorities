namespace CrewWorkPriorities
{
    /// <summary>
    /// What one class keeps for one crew: a nested CrewState (for a round) or SessionState (from load to unload) with a Slot of its
    /// own in <see cref="Crews.Now"/>. A new field goes there, beside a property of its name in the class: docs/ARCHITECTURE.md,
    /// "Where state lives".
    /// </summary>
    internal abstract class ModuleState
    {
    }
}
