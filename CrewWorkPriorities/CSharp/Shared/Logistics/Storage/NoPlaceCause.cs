namespace CrewWorkPriorities
{
    /// <summary>
    /// FIXPLAN-1218 S7-1 (2.22.7 F1): why no cabinet of a home place takes an item (<see cref="Storage.LastCause"/>). NoCabinet,
    /// NoFit, Full and Fire are facts about the place, the same for every bot, and go into the crew-wide memory; Locked,
    /// Unreachable and Other are the asking bot's and never do.
    /// </summary>
    internal enum NoPlaceCause { None, NoCabinet, NoFit, Full, Locked, Unreachable, Fire, Other }
}
