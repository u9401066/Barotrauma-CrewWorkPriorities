// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §9, §10, §14). Frozen after C0 (integrator); K1 reads it. <RuntimeFixes> in
// priorities.xml (written by C0 with its note). cwp_board legacy turns every switch off for the round except usersettings.
namespace CrewWorkPriorities
{
    /// <summary>&lt;RuntimeFixes&gt; (2.22.2): console levels and the log file, speech limits, the host's settings file, the item snapshot.</summary>
    internal static partial class Fixes
    {
        /// <summary>logtiers (K1, §9.1): the console shows problems and key lines; details per area with cwp_log; off: every line printed.</summary>
        public static readonly Switch LogTiers = Add("RuntimeFixes", "logtiers", true, "主控台分級");
        /// <summary>logfile (K1, §9.1): every CWP line of every level goes to ModConfigs/CrewWorkPriorities/logs (last 10 files).</summary>
        public static readonly Switch LogFile = Add("RuntimeFixes", "logfile", true, "紀錄檔");
        /// <summary>speechcaps (K1, §9.2): one event, one line, one speaker; per-bot and ship-wide caps; Life, sinking and replies exempt.</summary>
        public static readonly Switch SpeechCaps = Add("RuntimeFixes", "speechcaps", true, "台詞上限");
        /// <summary>
        /// usersettings (K1, §10): ModConfigs/CrewWorkPriorities/settings.xml overlays the shipped priorities.xml. Left as set
        /// in a legacy round: the host's values are not behaviour (the behaviour switches are off whatever their source).
        /// </summary>
        public static readonly Switch UserSettingsFile = AddKept("RuntimeFixes", "usersettings", true, "使用者設定檔");
        /// <summary>snapshot (K1, SPEC C3): the per-second readers count from the item snapshot (ItemScan by prefab, MedStock); off: their own walks.</summary>
        public static readonly Switch Snapshot = Add("RuntimeFixes", "snapshot", true, "物品快照");
        /// <summary>botlines (K1): non-exempt radio lines per bot per minute.</summary>
        public static readonly Number BotLines = AddNumber("RuntimeFixes", "botlines", 4f, 1f, 60f);
        /// <summary>shiplines (K1): non-exempt radio lines per minute for the whole ship.</summary>
        public static readonly Number ShipLines = AddNumber("RuntimeFixes", "shiplines", 12f, 1f, 120f);
        /// <summary>eventhold (K1): seconds an event's first speaker owns it (other lines of that event are dropped and counted).</summary>
        public static readonly Number EventHold = AddNumber("RuntimeFixes", "eventhold", 30f, 0f, 300f);
        /// <summary>
        /// settingsmenu (2.22.3 C0, SPEC §6; K1): the "CWP 設定" button in the pause menu on this machine (read per machine at
        /// launch, the server too since the 2.22.3 review: it answers reason=disabled when its own was off at launch). Left as set in
        /// a legacy round (not behaviour).
        /// </summary>
        public static readonly Switch SettingsMenu = AddKept("RuntimeFixes", "settingsmenu", true, "暫停選單的設定視窗");
    }
}
