using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One mod on the settings window's page "Your mods" (2.27.0, M20): what the machine that decides found of it.</summary>
    internal sealed class ModLine
    {
        /// <summary>The table's key (the switch is integrations.&lt;key&gt;), the name and the version enabled.</summary>
        public string Key = "", Name = "", Version = "";
        /// <summary>The version CWP's data was written for, when the enabled one is newer; else "".</summary>
        public string Tested = "";
        /// <summary>The ids of the lines that say what is known to go wrong.</summary>
        public string[] Problems = Array.Empty<string>();
    }

    /// <summary>
    /// The page "Your mods": the mods found where CWP decides (the server, or single player), what they make possible, and how many
    /// others are covered by what their content is. A joined player sees the server's: his crew is run there.
    /// </summary>
    internal sealed class ModsPage
    {
        /// <summary>What the found mods make possible (the table's gives words): a setting that needs another is greyed.</summary>
        public string[] Can = Array.Empty<string>();
        /// <summary>The mods CWP knows that are enabled.</summary>
        public readonly List<ModLine> Found = new List<ModLine>();
        /// <summary>The others: recognised by their content, boats and places, only a program CWP can't read, nothing for a bot.</summary>
        public int Content, Places, Programs, Looks;
    }
}
