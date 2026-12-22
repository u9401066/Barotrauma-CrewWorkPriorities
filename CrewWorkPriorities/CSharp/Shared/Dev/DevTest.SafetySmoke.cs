using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Part of the live check's group "紀錄、設定與相容" (2.22.2 §11, K1; called from DevTest.OpsSmoke): the mod snapshot was
    /// written, the skipped-original counters exist and moved with what happened this round, the removed-items list is
    /// bounded, and a save with unknown items was backed up. Read-only.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The mod-safety checks.</summary>
        private static void SafetySmoke()
        {
            if (Fixes.SafetyModList.On && HostFiles.MayWrite)
            {
                string file = Path.Combine(ModList.Folder, "enabled.xml");
                Check("模組安全 模組清單快照寫了", ModList.Taken && File.Exists(file), file);
            }
            if (Fixes.SafetySkippedOriginal.On)
            {
                bool table = Compat.PolicyOf("Item.ApplyTreatment") == SkipPolicy.Expected && Compat.PolicyOf("AIObjectiveRescueAll.IsValidTarget") == SkipPolicy.Guard;
                // A managed bot applied something this round: the treatment postfix saw it (its __runOriginal counter moved).
                bool applied = Efficacy.AppliedLog.Count == 0 || Compat.SeenOf("Item.ApplyTreatment").Calls > 0;
                Check("相容 原版被跳過的計數在", table && applied,
                    $"政策表 {table}｜這一局施用 {Efficacy.AppliedLog.Count} 次、ApplyTreatment 看到 {Compat.SeenOf("Item.ApplyTreatment").Calls} 次");
            }
            if (Fixes.SafetyRemovals.On)
            {
                var (decon, combined, kept) = ItemLedger.Counts;
                Check("物品移除 清單有上限、計數不為負", kept <= 200 && decon >= 0 && combined >= 0, $"拆解 {decon}、合併 {combined}、清單 {kept}");
            }
            if (Fixes.SafetyUnknownItems.On && Fixes.SafetyBackups.On && SaveGuard.Scanned && SaveGuard.Unknown > 0)
            {
                bool backed = Directory.Exists(SaveGuard.Folder) && Directory.EnumerateFileSystemEntries(SaveGuard.Folder).Any();
                Check("模組安全 有沒載入的物品時存檔備份了", backed, SaveGuard.Folder);
            }
        }
    }
}
