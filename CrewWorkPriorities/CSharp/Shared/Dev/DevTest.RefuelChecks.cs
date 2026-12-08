using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for home's machine upkeep (Refuel; 2.20.5's HomePort folded into it in 2.20.6) and the air
    /// rescue (BuddyAid): which machines, what may go into one, when it is due and when life-critical, the order, which
    /// spare from which place and which bot, too few spares before leaving, the old &lt;HomePort&gt; settings, and where a
    /// suffocating crewmate is taken. All pure, so they run without the DLC and without a round.
    /// </summary>
    internal static partial class DevTest
    {
        private static void RefuelChecks()
        {
            // Which machines: the station's by <Refuel station>, the sub's by <Refuel sub> (default: only while life-critical).
            Check("換燃料：sub=critical 時船上健康的發電機（不是維生）不管；船上缺氧的製氧箱（維生）要換",
                !Refuel.Wanted(HomePlace.Sub, true, SubRefuel.Critical, false) && Refuel.Wanted(HomePlace.Sub, true, SubRefuel.Critical, true));
            Check("換燃料：sub=all 船上的都管；sub=off 船上連維生的也不管",
                Refuel.Wanted(HomePlace.Sub, true, SubRefuel.All, false) && !Refuel.Wanted(HomePlace.Sub, true, SubRefuel.Off, true));
            Check("換燃料：station=true 哨站的機器都管；station=false 不管；外面的機器永遠不管",
                Refuel.Wanted(HomePlace.Station, true, SubRefuel.Off, false) && !Refuel.Wanted(HomePlace.Station, false, SubRefuel.All, true) &&
                !Refuel.Wanted(HomePlace.Away, true, SubRefuel.All, true));

            // What may go into a machine's fuel slot.
            Check("哨站：氧氣瓶可以放進製氧箱（允許 bot 補的規則、是氧氣來源）", Refuel.Fits(true, false, true, true));
            Check("哨站：焊槍燃料、高能燃料不放進製氧箱（只對到 AllowBotRefills=false 的規則）", !Refuel.Fits(false, true, true, false));
            Check("哨站：同時對到禁止的規則也不放", !Refuel.Fits(true, true, true, true));
            Check("哨站：供氧的機器只放氧氣來源（就算有別的規則允許）", !Refuel.Fits(true, false, true, false));
            Check("哨站：乙醇可以放進乙醇發電機", Refuel.Fits(true, false, false, false));

            // How long it lasts, and when it is due (oxygen 35 %, others 25 %, lead 120 s).
            Check("哨站：35% 以每秒 0.25% 燒 → 140 秒", System.Math.Abs(Refuel.SecondsLeft(35f, 0.25f) - 140f) < 0.01f);
            Check("哨站：空了 → 0 秒；沒在燒 → 無限", Refuel.SecondsLeft(0f, 0.25f) == 0f && float.IsPositiveInfinity(Refuel.SecondsLeft(50f, 0f)));
            Check("哨站：製氧箱 36%、還有 144 秒、空氣正常 → 不用換", !Refuel.Due(36f, 35f, true, false, 144f, 120f));
            Check("哨站：製氧箱 34% → 換", Refuel.Due(34f, 35f, true, false, 136f, 120f));
            Check("哨站：空了（或裡面放錯東西，算 0）→ 換", Refuel.Due(0f, 35f, true, false, 0f, 120f) && Refuel.Due(0f, 25f, false, false, 0f, 120f));
            Check("哨站：製氧箱 40% 但 100 秒內會燒完 → 換；發電機 40%、100 秒 → 不換", Refuel.Due(40f, 35f, true, false, 100f, 120f) && !Refuel.Due(40f, 25f, false, false, 100f, 120f));
            Check("哨站：有人的房間空氣不夠、製氧箱 45%（低於 50 出氧變少）→ 提早換；60% → 不換",
                Refuel.Due(45f, 35f, true, true, 180f, 120f) && !Refuel.Due(60f, 35f, true, true, 240f, 120f));
            Check("哨站：發電機 47% → 不換；24% → 換", !Refuel.Due(47f, 25f, false, false, 470f, 120f) && Refuel.Due(24f, 25f, false, false, 240f, 120f));

            // Life-critical: an oxygen machine, people in its place, and the air failing or the source running out.
            Check("哨站維生：製氧箱空了、有人在哨站 → 維生優先", Refuel.Critical(true, true, false, 0f, 35f, 0f, 120f));
            Check("哨站維生：製氧箱空了、哨站沒人 → 一般雜務", !Refuel.Critical(true, false, false, 0f, 35f, 0f, 120f));
            Check("哨站維生：發電機再空也不算維生", !Refuel.Critical(false, true, true, 0f, 25f, 0f, 120f));
            Check("哨站維生：製氧箱 80%、空氣正常 → 不是；有人的房間空氣不夠 → 是",
                !Refuel.Critical(true, true, false, 80f, 35f, 320f, 120f) && Refuel.Critical(true, true, true, 80f, 35f, 320f, 120f));
            Check("哨站維生：30%、耗用還沒量到 → 是；40%、還沒量到 → 不是",
                Refuel.Critical(true, true, false, 30f, 35f, float.PositiveInfinity, 120f) && !Refuel.Critical(true, true, false, 40f, 35f, float.PositiveInfinity, 120f));
            Check("哨站維生：剛好 120 秒內燒完 → 是", Refuel.Critical(true, true, false, 30f, 35f, 120f, 120f));
            Check("哨站空氣：有人或隔壁有人、低於 50% → 算；都沒人 → 不算；55% → 不算",
                Awareness.AirFailing(45f, true, false, 50f) && Awareness.AirFailing(45f, false, true, 50f) && !Awareness.AirFailing(45f, false, false, 50f) && !Awareness.AirFailing(55f, true, false, 50f));

            // The order: the home order, oxygen before the rest within a rank; the ethanol never takes a hand from the air.
            Check("換燃料順序：乙醇不能搶在空氣前面（哨站維生的製氧箱先於船上一般的發電機；一般的換燃料不把人從維生的叫走）",
                Refuel.Order(true, HomePlace.Station, true) < Refuel.Order(false, HomePlace.Sub, false) && !Refuel.Preempts(false, true) && !Refuel.Preempts(false, false));
            Check("換燃料順序：同一級裡製氧箱先於發電機；船上一般的先於哨站一般的",
                Refuel.Order(false, HomePlace.Station, true) < Refuel.Order(false, HomePlace.Station, false) &&
                Refuel.Order(false, HomePlace.Sub, false) < Refuel.Order(false, HomePlace.Station, true));
            Check("換燃料：維生的換氧氣可以把人從一般的換燃料叫走；維生的不搶維生的",
                Refuel.Preempts(true, false) && !Refuel.Preempts(true, true));

            // Which spare: worth it, the fullest and nearest; from which place (the ownership boundary).
            Check("備品：空的製氧箱要 50% 以上的（35+15）", Refuel.SpareWorth(100f, 0f, 35f) && Refuel.SpareWorth(50f, 0f, 35f) && !Refuel.SpareWorth(49f, 0f, 35f));
            Check("備品：40% 的不拿 60% 的去換（要多 25）；發電機空了 40% 的乙醇就可以",
                !Refuel.SpareWorth(60f, 40f, 35f) && Refuel.SpareWorth(40f, 0f, 25f));
            Check("備品：最滿的先（100% 在 90 公尺外勝過旁邊 90% 的）", Refuel.SpareScore(100f, 9000f) > Refuel.SpareScore(90f, 0f));
            Check("備品：幾乎一樣滿時近的先（旁邊 99% 勝過 50 公尺外 100%）", Refuel.SpareScore(99f, 0f) > Refuel.SpareScore(100f, 5000f));
            Check("備品從哪裡拿：哨站的一般換燃料只用哨站自己的（船上有也不拿）",
                Refuel.NeedOf(false) == DrawNeed.Normal && !HomeScope.MayDraw(HomePlace.Sub, HomePlace.Station, Refuel.NeedOf(false), 20, 4, false));
            Check("備品從哪裡拿：哨站維生的換氧氣、哨站沒有能用的 → 可以拿船上的，但船上要留整備清單的數量（5 個留 4 → 可以；4 個留 4 → 不行）",
                HomeScope.MayDraw(HomePlace.Sub, HomePlace.Station, Refuel.NeedOf(true), 5, 4, false) && !HomeScope.MayDraw(HomePlace.Sub, HomePlace.Station, Refuel.NeedOf(true), 4, 4, false));
            Check("備品從哪裡拿：船上維生的換氧氣、船上沒有 → 哨站 31 個留 3 → 可以；哨站自己有能用的 → 不跨處",
                HomeScope.MayDraw(HomePlace.Station, HomePlace.Sub, DrawNeed.Critical, 31, 3, false) && !HomeScope.MayDraw(HomePlace.Station, HomePlace.Sub, DrawNeed.Critical, 31, 3, true));

            // Which bot (lower is better: the home order's BotScore), and who can get there.
            Check("派人：已經在哨站裡 70 公尺的勝過船上 50 公尺的（同一處算近 30 公尺）",
                HomeScope.BotScore(7000f, true, false, true, false) < HomeScope.BotScore(5000f, false, false, true, false));
            Check("派人：船上 20 公尺的勝過哨站裡 70 公尺的", HomeScope.BotScore(2000f, false, false, true, false) < HomeScope.BotScore(7000f, true, false, true, false));
            Check("派人：醫官就在旁邊也排在 200 公尺外的其他人後面", HomeScope.BotScore(20000f, false, false, true, false) < HomeScope.BotScore(100f, true, false, true, true));
            Check("派人：停靠時哨站裡和船上的都可以；船沒停靠時只派機器那一邊的人；不能做事的不派",
                Refuel.MayGo(true, true, false) && Refuel.MayGo(true, false, true) && !Refuel.MayGo(true, false, false) && !Refuel.MayGo(false, true, true));
            Check("哨站出港：氧氣瓶剩 2 個（留 3）→ 報；3 個 → 不報；沒有那種機器 → 不報",
                Refuel.SparesShort(1, 2, 3) && !Refuel.SparesShort(1, 3, 3) && !Refuel.SparesShort(0, 0, 3));
            Check("哨站空氣警告：40% 以下說過的房間，回到 50% 才會再說（49% 不會）", Refuel.Rearmed(50f, 40f) && !Refuel.Rearmed(49f, 40f));

            // 2.20.5's <HomePort>: every attribute read, each to its new place, the new elements win attribute by attribute.
            var legacy = Refuel.LegacySettings.Attributes.ToDictionary(a => a, a => "7");
            var none = Refuel.LegacySettings.Mapping(legacy, (s, a) => false);
            Check("舊設定 <HomePort>：沒有 <Home>/<Refuel> 時九個屬性都搬過去（enabled 兩處，共 10 項）",
                none.Count == 10 && none.Any(m => m.Section == "Home" && m.Attribute == "enabled") && none.Any(m => m.Section == "Refuel" && m.Attribute == "station"));
            Check("舊設定 <HomePort>：air → Refuel airwarn；spareoxygen/sparefuel → Home reserveoxygen/reservefuel",
                none.Any(m => m.Section == "Refuel" && m.Attribute == "airwarn") && none.Any(m => m.Section == "Home" && m.Attribute == "reserveoxygen") &&
                none.Any(m => m.Section == "Home" && m.Attribute == "reservefuel"));
            var some = Refuel.LegacySettings.Mapping(new Dictionary<string, string> { ["oxygen"] = "40", ["fuel"] = "20" }, (s, a) => s == "Refuel" && a == "oxygen");
            Check("舊設定 <HomePort>：<Refuel oxygen> 已經有 → 用新的；fuel 沒寫 → 用舊的",
                some.Count == 1 && some[0].Section == "Refuel" && some[0].Attribute == "fuel" && some[0].Value == "20");
            var element = new XElement("HomePort", Refuel.LegacySettings.Attributes.Select(a => new XAttribute(a, "1")));
            var reader = new SectionReader("HomePort", element, new XElement("Root", element), new List<string>());
            Check("舊設定 <HomePort>：九個屬性每次都讀（不會出現「不認得的屬性」）",
                Refuel.LegacySettings.ReadAll(reader).Count == 9 && !reader.Unread().Any());

            // Where a suffocating crewmate is taken (BuddyAid).
            Check("沒空氣：房間氧氣 25% 或頭泡在水裡 → 沒空氣；30%、35% → 還有",
                BuddyAid.Airless(25f, false) && BuddyAid.Airless(80f, true) && !BuddyAid.Airless(30f, false) && !BuddyAid.Airless(35f, false));
            Check("有空氣的房間：氧氣 65%、水 10% → 是；55%、水 60%、著火、致命水壓 → 不是",
                BuddyAid.Breathable(65f, 10f, false, false, 60f) && !BuddyAid.Breathable(55f, 10f, false, false, 60f) && !BuddyAid.Breathable(80f, 60f, false, false, 60f) &&
                !BuddyAid.Breathable(80f, 10f, true, false, 60f) && !BuddyAid.Breathable(80f, 10f, false, true, 60f));
            Check("沒空氣倒地、15 公尺內有空氣的房間 → 先拖過去", BuddyAid.PlanAir(true, false, true, true, 1500f, 3000f) == BuddyAid.AirPlan.Drag);
            Check("沒空氣倒地、最近的有空氣房間 50 公尺或根本沒有 → 送面罩",
                BuddyAid.PlanAir(true, false, true, false, 5000f, 3000f) == BuddyAid.AirPlan.Mask && BuddyAid.PlanAir(true, false, true, false, float.PositiveInfinity, 3000f) == BuddyAid.AirPlan.Mask);
            Check("倒地但面罩裡有氧氣、或房間有空氣 → 就地急救",
                BuddyAid.PlanAir(true, true, true, false, 1500f, 3000f) == BuddyAid.AirPlan.None && BuddyAid.PlanAir(false, false, true, false, 1500f, 3000f) == BuddyAid.AirPlan.None);
            Check("清醒的玩家在沒空氣的房間 → 用無線電叫他去；清醒的 bot → 自己拿面罩（原版）",
                BuddyAid.PlanAir(true, false, false, true, 1500f, 3000f) == BuddyAid.AirPlan.Tell && BuddyAid.PlanAir(true, false, false, false, 1500f, 3000f) == BuddyAid.AirPlan.None);
        }
    }
}
