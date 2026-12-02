using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Errors that are caught so that the rest keeps working: one line in the console.</summary>
    internal static class ModLog
    {
        internal static void Error(string where, Exception e) =>
            DebugConsole.NewMessage($"[CWP] {where}: {e.Message}", Color.Orange);
    }
}
