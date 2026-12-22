// contract 2.22.10 C0 (SPEC-2.22.10 §3.2 V9, §4.2). Owner after fan-out: K1 (CWP123 checks that every file writer builds its
// path here; K1 converts its own writers, the other packages theirs, the integrator App's). Behaviour-equal: the same folder
// every writer builds by hand today (SaveUtil.DefaultSaveFolder/ModConfigs/CrewWorkPriorities/...).
using Barotrauma;
using System.IO;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Invariant V9 (2.22.10 §3.2): CWP writes nothing into the save, and every host-side file lives under
    /// ModConfigs/CrewWorkPriorities/ (settings, logs, board records, mods, backups, campaigns). The one builder of those paths.
    /// </summary>
    internal static class HostFiles
    {
        /// <summary>The folder name under ModConfigs.</summary>
        private const string Mod = "CrewWorkPriorities";

        /// <summary>The host's CWP folder (SaveUtil.DefaultSaveFolder/ModConfigs/CrewWorkPriorities).</summary>
        public static string Root => System.IO.Path.Combine(SaveUtil.DefaultSaveFolder, "ModConfigs", Mod);

        /// <summary>
        /// 2.25.1: what CWP learns by itself (the routes, the enabled-mod snapshot) may be written: not from a test in an
        /// editor, a tutorial, or an editor (CWP runs there without a session). What the player saves himself is always written.
        /// </summary>
        public static bool MayWrite
        {
            get
            {
                if (PlayMode.IsTest || PlayMode.IsTutorial) { return false; }
#if SERVER
                return true;
#else
                return GameMain.NetworkMember != null || GameMain.GameSession != null;
#endif
            }
        }

        /// <summary>A path under the host's CWP folder ("logs", "cwp.log" → …/ModConfigs/CrewWorkPriorities/logs/cwp.log).</summary>
        public static string Path(params string[] parts)
        {
            string path = Root;
            if (parts == null) { return path; }
            foreach (var part in parts)
            {
                if (!string.IsNullOrEmpty(part)) { path = System.IO.Path.Combine(path, part); }
            }
            return path;
        }
    }
}
