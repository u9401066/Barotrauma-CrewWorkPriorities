namespace CrewWorkPriorities
{
    /// <summary>Assault observations and reminders, without inspecting or changing any real player's inventory.</summary>
    internal static partial class DevTest
    {
        internal static void AssaultGearChecks()
        {
            object officer = new object(), leader = new object(), client = new object();
            var memory = new Boarding.GearMemory();
            Boarding.GearAdvice Look(double time, Boarding.VisibleGear? view, bool station = false) =>
                memory.Update(officer, leader, client, station, time, view);
            bool Unknown(Boarding.GearAdvice a) => !a.Known && !a.Fresh && a.Key == "" && a.Advice == "";
            var empty = new Boarding.VisibleGear(false);
            var armed = new Boarding.VisibleGear(false, gun: "步槍");
            var armoured = new Boarding.VisibleGear(false, armour: "防彈衣", gun: "步槍");
            var ready = new Boarding.VisibleGear(false, armour: "防彈衣", helmet: "頭盔", gun: "步槍");

            Check("裝備觀察：只在近距離且未隱形時查看",
                Boarding.GearMemory.InRange(300f * 300f, 0f) && !Boarding.GearMemory.InRange(301f * 301f, 0f) &&
                !Boarding.GearMemory.InRange(0f, 1f) && !Boarding.GearMemory.InRange(float.NaN, 0f));
            Check("裝備觀察：尚未看見或沒有安全官時不推測裝備",
                Unknown(Look(0, null)) && Unknown(memory.Observe(null, null, false, 0)));
            var first = Look(1, empty);
            var same = Look(2, empty);
            var past = Look(5, null);
            Check("裝備觀察：沒見到手持武器只提醒確認，不推斷背包，也不因改讀記憶重複催促",
                first.Known && first.Fresh && first.Key == "vessel.gun" && first.Detail.Contains("收起的裝備不明") &&
                first.Advice.Contains("確認") && same.Key == first.Key && past.Known && !past.Fresh &&
                past.Key == same.Key && past.Detail.Contains("上次目視"));
            Check("裝備觀察：站點優先防護，敵船優先確認武器", Look(6, empty, true).Key == "station.armor" &&
                Look(7, empty).Key == "vessel.gun");
            Check("裝備觀察：補齊武器、護甲和頭盔後逐項解除提醒",
                Look(8, armed).Key == "vessel.armor" && Look(9, armoured).Key == "vessel.helmet" &&
                Look(10, ready).Key == "" && Look(11, ready).Advice == "");
            var holstered = new Boarding.VisibleGear(false, armour: "防彈衣", helmet: "頭盔");
            var stored = Look(12, holstered);
            Check("裝備觀察：剛收起槍不立即追問，看到別的裝備不會延長槍械記憶",
                stored.Key == "" && stored.Detail.Contains("先前見過 步槍") && Look(39, holstered).Key == "" &&
                Look(11 + Boarding.GearMemory.Keep, holstered, true).Key == "station.gun");
            Check("裝備觀察：水中先顧潛水服，已穿時只建議確認供氧",
                Look(43, new Boarding.VisibleGear(true), true).Key == "water.suit" &&
                Look(44, new Boarding.VisibleGear(true, suit: "戰鬥潛水服")).Key == "water.air");
            Check("裝備觀察：離開視線的查詢不延長記憶，過期或時鐘倒退就失效",
                Look(45, null).Known && Unknown(Look(44 + Boarding.GearMemory.Keep, null)) &&
                Look(85, ready).Fresh && Unknown(Look(84, null)));
            Check("裝備觀察：換玩家、換安全官或同角色換控制者都不沿用紀錄",
                Look(90, ready).Fresh && Unknown(memory.Update(officer, new object(), client, false, 91, null)) &&
                Look(92, ready).Fresh && Unknown(memory.Update(new object(), leader, client, false, 93, null)) &&
                Look(94, ready).Fresh && Unknown(memory.Update(officer, leader, new object(), false, 95, null)));
            Check("裝備觀察：單人遊戲也能目視，換角色當下不沿用舊槍械記憶",
                memory.Update(officer, leader, null, false, 100, ready).Known &&
                memory.Update(officer, new object(), null, false, 101, holstered).Key == "vessel.gun");
        }
    }
}
