using Barotrauma;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_weapons (2.25.0): every weapon's tier and the reason, and who wears what.</summary>
    internal static partial class Reports
    {
        /// <summary>Lines the console shows at most.</summary>
        private const int WeaponLines = 60;

        /// <summary>
        /// The whole table goes to reports/weapons.txt; the console shows the counts, the crew's sidearms and the doubtful
        /// ones, or with words the weapons whose package, name, identifier or tier contains them.
        /// </summary>
        internal static string WeaponTable(string filter)
        {
            try
            {
                filter = (filter ?? "").Trim();
                var all = Weapons.All().OrderBy(w => w.Prefab.ContentPackage?.Name).ThenBy(w => w.Tier).ThenByDescending(w => w.Score).ToList();
                string counts = $"武器分級：{Weapons.TierCounts(all)}";
                bool Has(string text) => text != null && text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
                List<WeaponInfo> shown;
                string where = "";
                if (filter.Length > 0) { shown = all.Where(w => Has(w.Prefab.ContentPackage?.Name) || Has(w.Prefab.Name.Value) || Has(w.Prefab.Identifier.Value) || Has(Weapons.TierWord(w.Tier))).ToList(); }
                else
                {
                    string path = HostFiles.Path("reports", "weapons.txt");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, counts + "\n" + string.Join("\n", all.Select(Weapons.TierLine)) + "\n", Encoding.UTF8);
                    where = $"\n全部寫到 {path}；可以加關鍵字過濾，例如 cwp_weapons Halo。分錯的在 <Armory> 裡加 <Weapon items=\"id\" tier=\"sidearm|heavy|special|melee\" />";
                    shown = all.Where(w => w.IsWeapon && w.TierDoubt >= 0.5f).OrderByDescending(w => w.TierDoubt).ToList();
                }
                string title = filter.Length > 0 ? $"符合「{filter}」的 {shown.Count} 種：" : $"{Sidearm.Summary()}\n{Armory.Summary()}\n分類沒把握的 {shown.Count} 種：";
                return $"{counts}\n{title}\n{string.Join("\n", shown.Take(WeaponLines).Select(Weapons.TierLine))}{(shown.Count > WeaponLines ? $"\n…另外 {shown.Count - WeaponLines} 種" : "")}{where}";
            }
            catch (Exception e)
            {
                ModLog.Error("Reports.WeaponTable", e);
                return $"[CWP] cwp_weapons 失敗：{e.Message}";
            }
        }
    }
}
