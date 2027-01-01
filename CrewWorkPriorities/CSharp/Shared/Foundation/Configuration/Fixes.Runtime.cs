// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §9, §10, §14). Frozen after C0 (integrator); K1 reads it. <RuntimeFixes> in
// priorities.xml (written by C0 with its note). 2.22.9: cwp_board legacy is retired.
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
        /// usersettings (K1, §10): ModConfigs/CrewWorkPriorities/settings.xml overlays the shipped priorities.xml.
        /// </summary>
        public static readonly Switch UserSettingsFile = Add("RuntimeFixes", "usersettings", true, "使用者設定檔");
        /// <summary>snapshot (K1, SPEC C3): the per-second readers count from the item snapshot (ItemScan by prefab, MedStock); off: their own walks.</summary>
        public static readonly Switch Snapshot = Add("RuntimeFixes", "snapshot", true, "物品快照");
        /// <summary>patchclock (2.22.4 K1, §11, default off, Ops): every CWP Harmony patch body timed unsampled for the round (diagnostic only).</summary>
        public static readonly Switch RuntimePatchClock = Add("RuntimeFixes", "patchclock", false, "補丁完整計時");
        /// <summary>botlines (K1): non-exempt radio lines per bot per minute.</summary>
        public static readonly Number BotLines = AddNumber("RuntimeFixes", "botlines", 4f, 1f, 60f);
        /// <summary>shiplines (K1): non-exempt radio lines per minute for the whole ship.</summary>
        public static readonly Number ShipLines = AddNumber("RuntimeFixes", "shiplines", 12f, 1f, 120f);
        /// <summary>eventhold (K1): seconds an event's first speaker owns it (other lines of that event are dropped and counted).</summary>
        public static readonly Number EventHold = AddNumber("RuntimeFixes", "eventhold", 30f, 0f, 300f);
        /// <summary>phasebudget (2.22.4 K1): a phase's ms budget (phases 0 and 5 use 0.75 of it, phase 7 half).</summary>
        public static readonly Number PhaseBudget = AddNumber("RuntimeFixes", "phasebudget", 2f, 0.5f, 8f);
        /// <summary>framecap (2.22.4 K1): CWP ms in one frame after which the spread jobs wait for the next frame.</summary>
        public static readonly Number FrameCap = AddNumber("RuntimeFixes", "framecap", 6f, 2f, 16f);
        /// <summary>slicedms (2.22.4 K1): ms per frame for each spread job.</summary>
        public static readonly Number SlicedMs = AddNumber("RuntimeFixes", "slicedms", 1f, 0.25f, 4f);
        /// <summary>
        /// warmup (2.26.0 H3): CWP's methods are compiled in the background from the first frame after the load on (WarmUp), where CWP
        /// decides: the server, or single player. Read then. Off: each compiles when it first runs, on the game's thread, in the round
        /// (the way back when another mod patches a small game method later than that, <see cref="CompatReport"/>).
        /// </summary>
        public static readonly Switch Precompile = Add("RuntimeFixes", "warmup", true, "預先編譯");
        /// <summary>
        /// quietf3 (2.27.0 Q, default off): F3 on this machine shows each kind of line from the game and other mods once and counts the rest
        /// (QuietConsole; everything goes to a console_ file, ConsoleLog), and two harmless kinds of warnings of other mods' definitions
        /// are taken away at their source (ContentFixes.AtSource). Read when CWP is loaded. Off: the game's console, no file.
        /// </summary>
        public static readonly Switch QuietF3 = Add("RuntimeFixes", "quietf3", false, "F3 收起雜訊");
        /// <summary>gearcompare: local client tooltip for equipment at stores and fabricators. No changes to purchases, recipes or crew decisions.</summary>
        public static readonly Switch GearCompare = Add("RuntimeFixes", "gearcompare", true, "商店與製造裝備比較");
        /// <summary>
        /// settingsmenu (2.22.3 C0, SPEC §6; K1): the "CWP 設定" button in the pause menu on this machine (read per machine at
        /// launch, the server too since the 2.22.3 review: it answers reason=disabled when its own was off at launch).
        /// </summary>
        public static readonly Switch SettingsMenu = Add("RuntimeFixes", "settingsmenu", true, "暫停選單的設定視窗");
        /// <summary>
        /// modsettings (2.25.0 S1): the same window as a page of the game's own Settings menu, tab Mod Settings, on this machine
        /// (read when LuaCs loads CWP: entering a lobby or starting a game). Off: CWP isn't in that tab's list.
        /// </summary>
        public static readonly Switch ModSettings = Add("RuntimeFixes", "modsettings", true, "模組設定分頁的設定視窗");
    }
}
