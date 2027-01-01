namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.6's home scope (HomeScope): when our own station counts (the general tier while
    /// joined, the life tier also while crew are inside and a few seconds after), which place a sub is, the order between
    /// places, who may go to the station, what may raise a crisis where, the item origin rule, and the turret fix. All
    /// pure, so they run without the DLC and without a round.
    /// </summary>
    internal static partial class DevTest
    {
        private static void HomeScopeChecks()
        {
            Check("哨站後送：居民留在原站，船員可走連通艙，解纜後不能沿用跨船位置",
                Patients.TransferAllowed(true, true, false) && !Patients.TransferAllowed(true, false, true) &&
                Patients.TransferAllowed(false, false, true) && !Patients.TransferAllowed(false, false, false));
            Check("哨站警報：連通時暫停兩側雜務，解纜後只暫停站內，解除後都能繼續",
                StationAlarm.Applies(true, true, false) && StationAlarm.Applies(true, true, true) &&
                !StationAlarm.Applies(true, false, false) && StationAlarm.Applies(true, false, true) &&
                !StationAlarm.Applies(false, false, true) && !StationAlarm.Applies(false, true, false));

            // When the station counts: (life tier, own team, outpost, connected, crew inside, seconds since crew left, linger).
            Check("家園：自家哨站停靠中 → 一般和維生都算", HomeScope.Counts(false, true, true, true, false, double.PositiveInfinity, 10) &&
                HomeScope.Counts(true, true, true, true, false, double.PositiveInfinity, 10));
            Check("家園：沒停靠、有船員在哨站 → 一般不算，維生算",
                !HomeScope.Counts(false, true, true, false, true, 0, 10) && HomeScope.Counts(true, true, true, false, true, 0, 10));
            Check("家園：沒停靠、船員離開 9 秒（linger 10）→ 維生還算；11 秒 → 不算",
                HomeScope.Counts(true, true, true, false, false, 9, 10) && !HomeScope.Counts(true, true, true, false, false, 11, 10));
            Check("家園：沒停靠、這回合沒人進去過 → 兩層都不算",
                !HomeScope.Counts(true, true, true, false, false, double.PositiveInfinity, 10) && !HomeScope.Counts(false, true, true, false, false, double.PositiveInfinity, 10));
            Check("家園：NPC 前哨站（別的隊伍）停靠、有船員在裡面 → 兩層都不算",
                !HomeScope.Counts(false, false, true, true, true, 0, 10) && !HomeScope.Counts(true, false, true, true, true, 0, 10));
            Check("家園：同隊但不是前哨站（接駁艇，算船）→ 不算哨站",
                !HomeScope.Counts(false, true, false, true, true, 0, 10) && !HomeScope.Counts(true, true, false, true, true, 0, 10));

            // 2.26.2: who outside counts for the station's alarm (human, broke a wall, at a breach, attacks, comes closer, set aside).
            Check("哨站警報：外面的生物靠近、咬船殼、打外面的人都不算；打破牆或在破洞旁才算",
                !StationDefenceRules.OutsideCounts(false, false, false, true, true, false) && StationDefenceRules.OutsideCounts(false, true, false, false, false, false) &&
                StationDefenceRules.OutsideCounts(false, false, true, false, false, false));
            Check("哨站警報：警戒結束後擱著，只有新的一擊（或敵對的人攻擊）才再算",
                !StationDefenceRules.OutsideCounts(false, false, true, false, false, true) && StationDefenceRules.OutsideCounts(false, true, false, false, false, true) &&
                !StationDefenceRules.OutsideCounts(true, false, false, false, true, true) && StationDefenceRules.OutsideCounts(true, false, false, true, false, true));
            // 2.26.2: the station's used-up things (need, ready, used up) → to take apart.
            Check("哨站用完的：留到需要的 3 倍，至少留一整份需要",
                BulkRules.ToScrap(15, 64, 295) == 280 && BulkRules.ToScrap(15, 20, 40) == 15 && BulkRules.ToScrap(15, 0, 30) == 0 && BulkRules.ToScrap(0, 0, 5) == 2);

            // The two tiers on plain values, and the <Home enabled> switch.
            Check("家園：一般層 = 船，或接上的哨站；enabled=false → 只有船",
                HomeScope.Home(true, false, false, false) && HomeScope.Home(false, true, true, true) &&
                !HomeScope.Home(false, false, true, true) && !HomeScope.Home(false, true, true, false) && !HomeScope.Home(false, true, false, true));
            Check("家園：維生層不看 enabled：哨站算維生時就是家；不算時不是",
                HomeScope.LifeHome(false, true, true) && !HomeScope.LifeHome(false, true, false) &&
                HomeScope.LifeHome(true, false, false) && !HomeScope.LifeHome(false, false, true));

            // Which place.
            Check("家園：船 → 船；自家哨站 → 哨站；其他 → 外面；沒有船（null）→ 外面",
                HomeScope.Place(true, false) == HomePlace.Sub && HomeScope.Place(false, true) == HomePlace.Station &&
                HomeScope.Place(false, false) == HomePlace.Away && HomeScope.PlaceOf(null) == HomePlace.Away);
            Check("家園：自家哨站永遠不算「我們的船」（2.20.3 的規則不變）", !WorldState.OwnDocked(true, true, true) && WorldState.OwnDocked(true, false, true));

            // The order between places.
            Check("家園順序：維生的事在哪裡都是 0；船上一般的事 1；哨站一般的事 2",
                HomeScope.Rank(true, HomePlace.Station) == 0 && HomeScope.Rank(true, HomePlace.Sub) == 0 &&
                HomeScope.Rank(false, HomePlace.Sub) == 1 && HomeScope.Rank(false, HomePlace.Station) == 2);
            Check("家園順序：哨站的維生排在船上一般的事前面",
                HomeScope.Rank(true, HomePlace.Station) < HomeScope.Rank(false, HomePlace.Sub));
            Check("家園人手上限：船上有一般的事 → stationhands；沒有 → 不限",
                HomeScope.StationCap(true, 2) == 2 && HomeScope.StationCap(false, 2) == int.MaxValue);

            // Who may go: (life-critical, on station jobs, cap, aboard, sub watch, sub needs hands, recall, bot in station).
            Check("家園派人：一般的事、哨站 1/2 人、船上 4 人（留守 2）→ 可以去",
                HomeScope.MayStaff(false, 1, 2, 4, 2, false, false, false));
            Check("家園派人：一般的事、哨站已經 2/2 人 → 不去", !HomeScope.MayStaff(false, 2, 2, 4, 2, false, false, false));
            Check("家園派人：船上 3 人、留守 2 → 船上的可以去一個；船上 2 人 → 不去",
                HomeScope.MayStaff(false, 0, 2, 3, 2, false, false, false) && !HomeScope.MayStaff(false, 0, 2, 2, 2, false, false, false));
            Check("家園派人：已經在哨站裡的人接哨站的事不減少船上的留守（船上 2 人、留守 2 → 可以）",
                HomeScope.MayStaff(false, 0, 2, 2, 2, false, false, true));
            Check("家園派人：船上需要人手 → 一般的事不去；維生的事照去",
                !HomeScope.MayStaff(false, 0, 2, 6, 2, true, false, false) && HomeScope.MayStaff(true, 0, 2, 6, 2, true, false, false));
            Check("家園派人：維生的事不看上限和留守（哨站 5/2 人、船上 1 人）",
                HomeScope.MayStaff(true, 5, 2, 1, 2, false, false, false));
            Check("家園派人：叫回上船時一般的事都不去；維生的事只有已經在哨站裡的人做",
                !HomeScope.MayStaff(false, 0, 2, 6, 2, false, true, true) && !HomeScope.MayStaff(true, 0, 2, 6, 2, false, true, false) &&
                HomeScope.MayStaff(true, 0, 2, 6, 2, false, true, true));
            Check("家園：船上需要人手 = 危急（損管 2 級）、有敵人在船上、船上失火或叫回上船；損管 1 級、登艦警報還沒解除但敵人已不在 → 不算",
                HomeScope.NeedsHands(2, false, 0, false, false) && HomeScope.NeedsHands(0, true, 1, false, false) &&
                HomeScope.NeedsHands(0, false, 0, true, false) && HomeScope.NeedsHands(0, false, 0, false, true) &&
                !HomeScope.NeedsHands(1, false, 0, false, false) && !HomeScope.NeedsHands(0, true, 0, false, false));

            // What may raise a crisis where: (room's place, occupied, whose crisis).
            Check("家園損管：哨站的房間（有人沒人都一樣）永遠不會讓船進入損管或危急",
                !HomeScope.CountsForCrisis(HomePlace.Station, false, HomePlace.Sub) && !HomeScope.CountsForCrisis(HomePlace.Station, true, HomePlace.Sub));
            Check("家園損管：船上的房間照舊算（有沒有人都算）",
                HomeScope.CountsForCrisis(HomePlace.Sub, false, HomePlace.Sub) && HomeScope.CountsForCrisis(HomePlace.Sub, true, HomePlace.Sub));
            Check("家園損管：哨站有人的房間算哨站的維生；沒人的房間只是一般的事；船上的房間不算哨站的",
                HomeScope.CountsForCrisis(HomePlace.Station, true, HomePlace.Station) && !HomeScope.CountsForCrisis(HomePlace.Station, false, HomePlace.Station) &&
                !HomeScope.CountsForCrisis(HomePlace.Sub, true, HomePlace.Station));

            // The origin rule: (outermost record, carried, where it lies).
            Check("物品原處：有紀錄就照紀錄（掉在哪裡都一樣）",
                HomeScope.ResolveOrigin(HomePlace.Sub, false, HomePlace.Station) == HomePlace.Sub &&
                HomeScope.ResolveOrigin(HomePlace.Station, true, HomePlace.Sub) == HomePlace.Station);
            Check("物品原處：沒紀錄、放在哨站 → 哨站；沒紀錄、帶在身上 → 船",
                HomeScope.ResolveOrigin(null, false, HomePlace.Station) == HomePlace.Station &&
                HomeScope.ResolveOrigin(null, true, HomePlace.Station) == HomePlace.Sub);

            // The turret fix (independent of <Home>): (in one of our subs or docked to them, human, in a room).
            Check("砲塔：停靠的哨站裡的敵人（人類）不是砲塔目標；外面的人類和水裡的怪物是；別艘船艙裡的怪物不是",
                !Gunnery.TurretTarget(true, true, true) && Gunnery.TurretTarget(false, true, true) && Gunnery.TurretTarget(false, false, false) && !Gunnery.TurretTarget(false, false, true));
        }
    }
}
