using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One feature of CWP: the vanilla methods it patches, what it does when a round starts and what it does every time
    /// a bot re-ranks its work. Each feature's class makes its own in Register(), App/ModuleList.cs puts them in order,
    /// and the plugin, the round start and the per-bot hook go through <see cref="Modules"/>.
    /// </summary>
    internal sealed class Module
    {
        public readonly string Name;
        public Action<Patcher> Patches;
        /// <summary>
        /// A round starts, on the crew's old state: takes back what that state put outside itself (a handler on a character, a
        /// lease, a row in the shared settings) and keeps for the session what the next round needs of the last. Also when CWP is
        /// unloaded. The state itself is set back by nobody: <see cref="Crews.NewRound"/> makes it anew.
        /// </summary>
        public Action Release;
        /// <summary>A round starts: what is there once, whatever crews there are, starts over (the log's and the meter's counts, the engine, what is read from the prefabs). Also when CWP is unloaded.</summary>
        public Action Reset;
        /// <summary>A round starts, on the crew's new state: what its first values can't do (a file read, the machines that live on without their runs).</summary>
        public Action Begin;
        /// <summary>Called from <see cref="AIObjectiveManager.SortObjectives"/> per bot, in list order.</summary>
        public Action<AIObjectiveManager, Character> Tick;
        /// <summary>Its elements in priorities.xml, read by <see cref="Config.Load"/>.</summary>
        public SettingsSection[] Sections = Array.Empty<SettingsSection>();
        public int Errors;
        public string LastError;
        private Perf.Slot perf;
        /// <summary>How long its hook takes (cwp_perf).</summary>
        public Perf.Slot Time => perf ??= Perf.Of(Name);
        public int Failed;
        /// <summary>
        /// 2.22.3 C0 (§3.7): its patches stay when the master gate removes CWP's (enabled="false"): the settings menu's, so the
        /// switch can be turned back on; and the content fixes' (2.22.3 review, settings-6), which repair other mods' definitions.
        /// </summary>
        public bool KeepWhenDisabled;
        /// <summary>
        /// 2.22.6 C0 (SPEC-2.22.6 §3.9 rule 2): the last <see cref="Modules.PatchAll"/> pass that took this module ran its
        /// Patches without a throw (a missing target is counted in <see cref="Failed"/>, not here). Read through <see cref="Modules.Patched"/>.
        /// </summary>
        public bool Installed;

        public Module(string name) { Name = name; }
    }
}
