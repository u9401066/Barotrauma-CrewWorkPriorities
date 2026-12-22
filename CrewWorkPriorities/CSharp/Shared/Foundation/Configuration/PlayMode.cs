using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Which way of playing this is (2.25.1), for CWP's few rules that depend on it. Read from the running session's preset
    /// (vanilla's PvPMode, TutorialMode and TestGameMode are internal classes). Every other mode (both campaigns, missions,
    /// sandbox) is one to CWP. Vanilla's enemy-sub missions also fill the second main sub, so a second sub never means PvP.
    /// </summary>
    internal static class PlayMode
    {
        private static GameModePreset Preset => GameMain.GameSession?.GameMode?.Preset;

        /// <summary>Two player teams against each other: CWP has one crew, and would hold one side's fire on the other.</summary>
        internal static bool IsPvP => Preset is GameModePreset p && (p == GameModePreset.PvP || p.Identifier == "pvp");

        /// <summary>One of the game's tutorials: its crew does what the lesson says.</summary>
        internal static bool IsTutorial => Preset is GameModePreset p && (p == GameModePreset.Tutorial || p.Identifier == "tutorial");

        /// <summary>The submarine editor's (or event editor's) test: CWP works there as in a round, and keeps nothing of it.</summary>
        internal static bool IsTest => Preset is GameModePreset p && (p == GameModePreset.TestMode || p.Identifier == "testmode");

        /// <summary>A mode CWP leaves alone: the round is the game's without CWP (App/RoundGate takes every patch off).</summary>
        internal static bool LeftAlone => IsPvP || IsTutorial;
    }
}
