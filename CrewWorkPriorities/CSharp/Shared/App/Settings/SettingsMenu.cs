#if CLIENT
// contract 2.22.3 C0 (SPEC-2.22.3 §3.1, §3.2), frozen; owner after C0: K1 (stub here). CWP's first client-side code: the whole
// file is client-only (lint R28), so the DedicatedServer build and a client without CWP never see it. Module "設定選單": the
// pause menu's postfix, kept when the master gate takes CWP's other patches off (KeepWhenDisabled). Ref R22: GUI.cs
// TogglePauseMenu (the public overload has no arguments; a private one takes (GUIButton, object): Type.EmptyTypes).
// Ref R32: Neurotrauma's ConfigurationMenu (a pause-menu button through a TogglePauseMenu postfix; idea only, no code copied).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The "CWP 設定" button in the pause menu (2.22.3 §3.2), which opens the settings window; client only.</summary>
    internal static class SettingsMenu
    {
        /// <summary>The module: the pause menu's postfix, kept when CWP is disabled so the switch can be turned back on.</summary>
        internal static Module Register() => new Module("設定選單")
        {
            KeepWhenDisabled = true,
            Patches = p => p.Patch(typeof(GUI), nameof(GUI.TogglePauseMenu), typeof(SettingsMenu), postfix: nameof(PauseMenuPostfix), args: Type.EmptyTypes),
        };

        /// <summary>After the pause menu opens or closes: adds the button when it is open (C0 stub: nothing yet; K1).</summary>
        public static void PauseMenuPostfix()
        {
        }
    }
}
#endif
