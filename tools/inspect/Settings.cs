using System;

namespace CwpInspect
{
    /// <summary>
    /// settings &lt;src&gt; &lt;out.tsv&gt; (2.22.3 §3.1 item 4; owner K4): a static list of every setting key read from the source:
    /// the Fixes Add/AddKept/AddNumber literal calls, Config.RootAttributes, and each new SettingsSection("&lt;Section&gt;", X.Load)
    /// with the SectionReader calls inside X.Load (r.Bool/Float/Int/Choice/Ids/Text/Priority("name", default…)); a default that
    /// is not a literal is written as "?". The label checker (tools/settings_labels.py) reads the list.
    /// C0 stub: prints nothing and writes nothing.
    /// </summary>
    internal static class Settings
    {
        /// <summary>Runs the subcommand (C0 stub: nothing).</summary>
        public static int Run(string[] args) => 0;
    }
}
