using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.27.0: the two lines the console gets when all is well, one for the load and one for the first round. Before, a load said the
    /// same in some 25 entries. What they count up is in the log file, and cwp_compat shows it; what went wrong has its own
    /// lines as before.
    /// </summary>
    internal static class LoadLines
    {
        /// <summary>At the end of the load.</summary>
        internal static void Loaded()
        {
            try
            {
                var sections = Modules.All.SelectMany(m => m.Sections).ToList();
                string settings = !Config.LastLoadOk || Config.Merged == null ? "設定沒讀成（原因見上面）"
                    : $"設定 {sections.Count(s => Config.Children(Config.Merged, s.Tag).Any())}/{sections.Count} 段、你改了 {(UserSettings.Used ? UserSettings.Overrides : 0)} 項";
                Log.Key(LogArea.Other, $"[CWP] {Config.ModVersion} 已載入：{settings}｜綁定 {Bindings.Bound}/{Bindings.All.Count}｜補好其他模組 {ContentFixes.Repairs} 處｜明細：cwp_compat、紀錄檔", Color.LightGreen);
            }
            catch (Exception e) { ModLog.Error("載入行", e); }
        }

        /// <summary>At the first round, once the Lua mods' patches are in (CompatReport): only where CWP decides.</summary>
        internal static void Round()
        {
            if (!Config.IsAuthority) { return; }
            try
            {
                var found = Integrations.All.Where(i => i.Detect().Found).ToList();
                int open = found.Sum(i => i.Fixes()?.Count(f => f.Apply == null) ?? 0);
                Log.Key(LogArea.Safety, $"[CWP 相容] 轉接 {found.Count} 個模組（未修 {open}）、和其他模組共用 {CompatReport.Shared} 個原版方法｜cwp_compat 看明細", Color.LightGreen);
            }
            catch (Exception e) { ModLog.Error("第一回合的相容行", e); }
        }
    }
}
