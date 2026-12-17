// contract 2.22.3 C0 (SPEC-2.22.3 §3.8), frozen; owner after C0: K3 (stub here). Pressure evacuation: an unprotected bot
// leaves a room before the crew-known ETA to lethal pressure (ETA < walk-out + evacmargin), as a Life stake on the pinned
// SuitUp offer; a player's order holds it (one question to the player). <ShipFixes evacuate>, <ShipFixes evacmargin>.
namespace CrewWorkPriorities
{
    /// <summary>The suit run's pressure evacuation (2.22.3 §3.8): when a bot must leave, and the round's counts.</summary>
    internal static partial class SuitRun
    {
        /// <summary>The round's line ("撤離 N 人（及時、來不及、照命令留下）…"); null when all are 0 (C0 stub: null).</summary>
        internal static string EvacRoundLine() => null;
    }
}
