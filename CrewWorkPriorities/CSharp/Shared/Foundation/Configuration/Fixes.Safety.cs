// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §11, §14). Frozen after C0 (integrator); K1 reads it. <SafetyFixes> in priorities.xml
// (written by C0 with its note). Not turned off by cwp_board legacy: they protect the save and change nothing the crew does.
namespace CrewWorkPriorities
{
    /// <summary>&lt;SafetyFixes&gt; (2.22.2): the enabled-mod snapshot, unknown items in the save and the backup, the removal ledger, skipped originals.</summary>
    internal static partial class Fixes
    {
        /// <summary>modlist (K1, §11.1): the enabled mods are recorded at start; one that was enabled last time and is missing now is said in red.</summary>
        public static readonly Switch SafetyModList = AddKept("SafetyFixes", "modlist", true, "模組清單比對");
        /// <summary>unknownitems (K1, §11.2): items in the save whose mod isn't loaded are counted by mod at the first round start.</summary>
        public static readonly Switch SafetyUnknownItems = AddKept("SafetyFixes", "unknownitems", true, "存檔裡沒載入的物品");
        /// <summary>backups (K1, §11.2): when there are such items the save is copied to ModConfigs/CrewWorkPriorities/backups first (never restored or deleted by CWP).</summary>
        public static readonly Switch SafetyBackups = AddKept("SafetyFixes", "backups", true, "存檔備份");
        /// <summary>removals (K1, §11.3): every item CWP deconstructs or combines away is recorded (cwp_items removed); recording only.</summary>
        public static readonly Switch SafetyRemovals = AddKept("SafetyFixes", "removals", true, "物品移除記帳");
        /// <summary>skippedoriginal (K1, §11.4): CWP's postfixes on shared methods read whether another mod skipped the original, by a policy table.</summary>
        public static readonly Switch SafetySkippedOriginal = AddKept("SafetyFixes", "skippedoriginal", true, "原版被跳過的偵測");
    }
}
