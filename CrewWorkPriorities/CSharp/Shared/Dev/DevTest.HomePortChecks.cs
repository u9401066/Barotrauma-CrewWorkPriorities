namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.5's life support at our own outpost (HomePort) and the air rescue (BuddyAid): what may
    /// go into a machine, when it is due and when life-critical, which spare and which bot, too few spares before leaving,
    /// and where a suffocating crewmate is taken. All pure, so they run without the DLC and without a round.
    /// </summary>
    internal static partial class DevTest
    {
        private static void HomePortChecks()
        {
            // What may go into a machine's fuel slot.
            Check("哨站：氧氣瓶可以放進製氧箱（允許 bot 補的規則、是氧氣來源）", HomePort.Fits(true, false, true, true));
            Check("哨站：焊槍燃料、高能燃料不放進製氧箱（只對到 AllowBotRefills=false 的規則）", !HomePort.Fits(false, true, true, false));
            Check("哨站：同時對到禁止的規則也不放", !HomePort.Fits(true, true, true, true));
            Check("哨站：供氧的機器只放氧氣來源（就算有別的規則允許）", !HomePort.Fits(true, false, true, false));
            Check("哨站：乙醇可以放進乙醇發電機", HomePort.Fits(true, false, false, false));

            // How long it lasts, and when it is due (oxygen 35 %, others 25 %, lead 120 s).
            Check("哨站：35% 以每秒 0.25% 燒 → 140 秒", System.Math.Abs(HomePort.SecondsLeft(35f, 0.25f) - 140f) < 0.01f);
            Check("哨站：空了 → 0 秒；沒在燒 → 無限", HomePort.SecondsLeft(0f, 0.25f) == 0f && float.IsPositiveInfinity(HomePort.SecondsLeft(50f, 0f)));
            Check("哨站：製氧箱 36%、還有 144 秒、空氣正常 → 不用換", !HomePort.Due(36f, 35f, true, false, 144f, 120f));
            Check("哨站：製氧箱 34% → 換", HomePort.Due(34f, 35f, true, false, 136f, 120f));
            Check("哨站：空了（或裡面放錯東西，算 0）→ 換", HomePort.Due(0f, 35f, true, false, 0f, 120f) && HomePort.Due(0f, 25f, false, false, 0f, 120f));
            Check("哨站：製氧箱 40% 但 100 秒內會燒完 → 換；發電機 40%、100 秒 → 不換", HomePort.Due(40f, 35f, true, false, 100f, 120f) && !HomePort.Due(40f, 25f, false, false, 100f, 120f));
            Check("哨站：有人的房間空氣不夠、製氧箱 45%（低於 50 出氧變少）→ 提早換；60% → 不換",
                HomePort.Due(45f, 35f, true, true, 180f, 120f) && !HomePort.Due(60f, 35f, true, true, 240f, 120f));
            Check("哨站：發電機 47% → 不換；24% → 換", !HomePort.Due(47f, 25f, false, false, 470f, 120f) && HomePort.Due(24f, 25f, false, false, 240f, 120f));

            // Life-critical: an oxygen machine, people inside, and the air failing or the source running out.
            Check("哨站維生：製氧箱空了、有人在哨站 → 維生優先", HomePort.Critical(true, true, false, 0f, 35f, 0f, 120f));
            Check("哨站維生：製氧箱空了、哨站沒人 → 一般雜務", !HomePort.Critical(true, false, false, 0f, 35f, 0f, 120f));
            Check("哨站維生：發電機再空也不算維生", !HomePort.Critical(false, true, true, 0f, 25f, 0f, 120f));
            Check("哨站維生：製氧箱 80%、空氣正常 → 不是；有人的房間空氣不夠 → 是",
                !HomePort.Critical(true, true, false, 80f, 35f, 320f, 120f) && HomePort.Critical(true, true, true, 80f, 35f, 320f, 120f));
            Check("哨站維生：30%、耗用還沒量到 → 是；40%、還沒量到 → 不是",
                HomePort.Critical(true, true, false, 30f, 35f, float.PositiveInfinity, 120f) && !HomePort.Critical(true, true, false, 40f, 35f, float.PositiveInfinity, 120f));
            Check("哨站維生：剛好 120 秒內燒完 → 是", HomePort.Critical(true, true, false, 30f, 35f, 120f, 120f));
            Check("哨站空氣：有人或隔壁有人、低於 50% → 算；都沒人 → 不算；55% → 不算",
                HomePort.AirFailing(45f, true, false, 50f) && HomePort.AirFailing(45f, false, true, 50f) && !HomePort.AirFailing(45f, false, false, 50f) && !HomePort.AirFailing(55f, true, false, 50f));

            // Which spare, and which bot.
            Check("哨站備品：空的製氧箱要 50% 以上的（35+15）", HomePort.SpareWorth(100f, 0f, 35f) && HomePort.SpareWorth(50f, 0f, 35f) && !HomePort.SpareWorth(49f, 0f, 35f));
            Check("哨站備品：40% 的不拿 60% 的去換（要多 25）；發電機空了 40% 的乙醇就可以",
                !HomePort.SpareWorth(60f, 40f, 35f) && HomePort.SpareWorth(40f, 0f, 25f));
            Check("哨站備品：哨站自己的先用（60% 的勝過船上 100% 的）", HomePort.SpareScore(true, 60f, 5000f) > HomePort.SpareScore(false, 100f, 0f));
            Check("哨站備品：最滿的先（100% 在 90 公尺外勝過旁邊 90% 的）", HomePort.SpareScore(true, 100f, 9000f) > HomePort.SpareScore(true, 90f, 0f));
            Check("哨站備品：幾乎一樣滿時近的先（旁邊 99% 勝過 50 公尺外 100%）", HomePort.SpareScore(true, 99f, 0f) > HomePort.SpareScore(true, 100f, 5000f));
            Check("哨站派人：已經在哨站裡 70 公尺的勝過船上 50 公尺的", HomePort.BotScore(7000f, true, false) > HomePort.BotScore(5000f, false, false));
            Check("哨站派人：船上 20 公尺的勝過哨站裡 70 公尺的", HomePort.BotScore(2000f, false, false) > HomePort.BotScore(7000f, true, false));
            Check("哨站派人：醫官就在旁邊也排在 200 公尺外的其他人後面", HomePort.BotScore(20000f, false, false) > HomePort.BotScore(100f, true, true));
            Check("哨站派人：停靠時哨站裡和船上的都可以；船沒停靠時只派哨站裡的（船上的人要走出去，原版會放棄）",
                HomePort.MayGo(true, false, true) && HomePort.MayGo(false, true, true) && HomePort.MayGo(true, false, false) &&
                !HomePort.MayGo(false, true, false) && !HomePort.MayGo(false, false, true));
            Check("哨站備品：停靠時哨站和船上的都能拿；沒停靠時只拿哨站的",
                HomePort.SpareInReach(true, false) && HomePort.SpareInReach(false, true) && !HomePort.SpareInReach(false, false));
            Check("哨站派人：維生的換氧氣可以把人從一般的換燃料叫走；一般的不搶，維生的也不搶維生的",
                HomePort.Preempts(true, false) && !HomePort.Preempts(false, false) && !HomePort.Preempts(true, true) && !HomePort.Preempts(false, true));
            Check("哨站出港：氧氣瓶剩 2 個（要 3）→ 報；3 個 → 不報；沒有那種機器 → 不報",
                HomePort.SparesShort(1, 2, 3) && !HomePort.SparesShort(1, 3, 3) && !HomePort.SparesShort(0, 0, 3));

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
