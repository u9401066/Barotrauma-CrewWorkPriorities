using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One feature of CWP: the vanilla methods it patches, what it forgets between rounds and what it does every time
    /// a bot re-ranks its work. Each feature's class makes its own in Register(), App/ModuleList.cs puts them in order,
    /// and the plugin, the round start and the per-bot hook go through <see cref="Modules"/>.
    /// </summary>
    internal sealed class Module
    {
        public readonly string Name;
        public Action<Patcher> Patches;
        public Action Reset;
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
