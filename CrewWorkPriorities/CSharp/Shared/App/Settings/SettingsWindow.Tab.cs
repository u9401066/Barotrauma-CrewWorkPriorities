#if CLIENT
// 2.25.0 S1: the window as a page of the game's own Settings menu, tab Mod Settings (ModSettingsTab puts it there): the same
// content in another parent, with no border, two rows of tabs and two of buttons (the page is about half as wide). The page's
// frame is thrown away whenever another mod is picked in that tab or vanilla or LuaCs builds the tab anew; the window then
// waits, detached, with its edits, and is built again with them when CWP is picked again (built again, not moved: Ref R24, a
// GUIDropDown remembers its parents and stops opening after a move). The Settings menu's own buttons reach it through
// ModSettingsTab: Apply is 套用, its reset button 全部重設, and closing the menu drops the edits. Whole file client only (R28).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The settings window inside the vanilla Settings menu's Mod Settings tab (2.25.0 S1).</summary>
    internal static partial class SettingsWindow
    {
        /// <summary>The window is (or was last) in the Mod Settings tab, not on the pause menu.</summary>
        private static bool inTab;

        /// <summary>The tab's page has edits that wait for 套用 (the Settings menu's Apply button is on and its Close says Cancel).</summary>
        internal static bool TabHasEdits => inTab && frame != null && inFlight == null && pending.Count > 0;

        /// <summary>The tab's page may write now.</summary>
        internal static bool TabMayEdit => inTab && frame != null && inFlight == null && MayEdit;

        /// <summary>
        /// Opens the window in <paramref name="page"/>, a frame of the Mod Settings tab. The edits of the page it replaces are
        /// kept; a window on the pause menu is closed.
        /// </summary>
        internal static void OpenIn(GUIFrame page)
        {
            var kept = inTab ? new Dictionary<string, string>(pending, StringComparer.Ordinal) : new Dictionary<string, string>();
            string line = inTab ? lastLine : null;
            bool ok = lastOk;
            Closed();
            inTab = true;
            foreach (var edit in kept) { pending[edit.Key] = edit.Value; }
            lastLine = line;
            lastOk = ok;
            Begin(page);
        }

        /// <summary>The Settings menu's Apply: 套用.</summary>
        internal static void TabApply()
        {
            if (TabHasEdits) { Apply(); }
        }

        /// <summary>The Mod Settings tab's own reset button: 全部重設, with its question.</summary>
        internal static void TabReset()
        {
            if (inTab) { ResetAll(); }
        }

        /// <summary>The Settings menu closed: the page and its edits go (a window on the pause menu stays).</summary>
        internal static void TabClosed()
        {
            if (inTab) { Closed(); }
        }

        /// <summary>How many tab buttons go in one row.</summary>
        private static int TabsPerRow(int tabs) => inTab ? (tabs + 1) / 2 : tabs;

        /// <summary>
        /// A new snapshot: an edit that is already the value in force is no edit any more (kept over a rebuild while its write
        /// was on the way, or the same change made by someone else).
        /// </summary>
        private static void DropDone(SettingsSnapshot s)
        {
            if (pending.Count == 0) { return; }
            foreach (var row in s.Rows ?? Array.Empty<SettingRow>())
            {
                if (!pending.TryGetValue(row.Key, out string v)) { continue; }
                if (v == null ? !row.FromUser && Same(row, row.Value, row.Shipped) : Same(row, v, row.Value)) { pending.Remove(row.Key); }
            }
        }
    }
}
#endif
