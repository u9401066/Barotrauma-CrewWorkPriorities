using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Player choices and the weakest member of a required kit, including changes during a walk.</summary>
    internal static partial class DevTest
    {
        private static void PersonalGearChecks()
        {
            Check("換裝：玩家指定和有暫存任務的裝備不讓位，空閒的一般穿戴可以換",
                !Outfit.MayChange(true, true, false, false) && !Outfit.MayChange(false, false, false, true) &&
                Outfit.MayChange(false, false, true, false));
            Check("換裝：保留贈物會鎖住第一次贈送，否則只在超過雙倍門檻時才換",
                !Outfit.MayChange(true, false, true, false) && Outfit.MayChange(true, false, false, false) &&
                Outfit.WorthChanging(4, 3, false) && !Outfit.WorthChanging(6, 3, true) && Outfit.WorthChanging(7, 3, true));

            Check("配裝：珍貴工具須明列物品代號，危機借出待還的那一件仍不能拿來升級",
                !Pockets.UpgradeAllowed(true, false, false) && Pockets.UpgradeAllowed(true, true, false) &&
                !Pockets.UpgradeAllowed(true, true, true) && Pockets.UpgradeAllowed(false, false, false));

            var scores = new Dictionary<string, float> { ["使用中"] = 9, ["工具"] = 7, ["備品"] = 2, ["指派"] = 7 };
            var kit = new List<string> { "指派", "備品", "工具", "使用中" };
            string Pick(int count) => Loadout.UpgradeSlot(kit, count, i => scores[i], i => i == "工具" || i == "備品");
            Check("配裝：兩件工具的升級要比較第二好的，分數相同先留指定那件", Pick(2) == "工具");
            kit.Remove("工具");
            Check("配裝：途中改派後，不能拿更差的備用品冒充原本要升級的工具", Pick(2) == null);
            kit.Remove("指派");
            Check("配裝：缺件先補足，空需求不啟動升級", Pick(3) == null && Pick(0) == null && Pick(2) == "備品");
            kit.Add("工具");
            scores["工具"] = 10;
            Check("配裝：途中取得更好的工具，重算下限且不碰正在使用的那一件", Pick(2) == null && Pick(1) == "工具");
        }
    }
}
