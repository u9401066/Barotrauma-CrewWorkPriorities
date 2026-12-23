namespace CrewWorkPriorities
{
    /// <summary>
    /// What one class keeps for one crew: a nested CrewState (new each round) or SessionState (from load to unload) with a Slot
    /// of its own in <see cref="Crews.Now"/>. Written by tools/crews (inspect.ps1 crews convert), which adds new fields too.
    /// </summary>
    internal abstract class ModuleState
    {
    }
}
