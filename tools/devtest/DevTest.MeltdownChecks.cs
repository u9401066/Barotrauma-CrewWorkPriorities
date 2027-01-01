using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test of the meltdown and of own wounds that can wait (live run 127): how long cooling a reactor takes,
    /// who still goes to it, when to leave its blast, and when a bot's light wounds wait for the suit or its duty.
    /// </summary>
    internal static partial class DevTest
    {
        private static void MeltdownChecks()
        {
            const FireSafety.TouchVerdict Touch = FireSafety.TouchVerdict.Touch, Stay = FireSafety.TouchVerdict.Stay, Wait = FireSafety.TouchVerdict.Wait;
            float never = float.PositiveInfinity;
            Check("碰一下：撐 14 秒、進 0.5、出 0.9、沒有熔毀 → 碰一下", FireSafety.TouchAndGo(14f, 0.5f, 0.9f, 5f, never, 2f, 34f, 17f) == Touch);
            Check("碰一下：撐 6 秒 → 等火滅", FireSafety.TouchAndGo(6f, 0.5f, 0.9f, 5f, never, 2f, 34f, 17f) == Wait);

            // Cooling (Reactor.Update: heat = fission × fuel / 100 × 2, the temperature 10/s; by hand ~4.5/s, automatic 5/s then 2/s).
            float hand = Meltdown.CoolSeconds(100f, 90f, 60f, 160f, 0f, manual: true);
            float automatic = Meltdown.CoolSeconds(100f, 90f, 60f, 160f, 0f, manual: false);
            float full = Meltdown.CoolSeconds(100f, 90f, 100f, 160f, 0f, manual: false);
            Check("降溫：100 度、容許上限 90、分裂 60、燃料 160 → 手動約 10.5 秒", Near(hand, 10.46f, 0.05f), $"{hand:0.00}");
            Check("降溫：同上自動控溫約 18.8 秒（最佳分裂中線 85 以下每秒 2）", Near(automatic, 18.82f, 0.05f), $"{automatic:0.00}");
            Check("降溫：分裂 100 自動控溫約 34.3 秒（85 以上每秒 5）", Near(full, 34.32f, 0.05f), $"{full:0.00}");
            Check("降溫：沒有燃料只等溫度降（約 2.1 秒）", Near(Meltdown.CoolSeconds(100f, 90f, 60f, 0f, 0f, manual: true), 2.1f, 0.01f));
            Check("來得及：17 秒的降溫擋得住 40 秒後的熔毀、擋不住 20 秒", Meltdown.Prevents(40f, 17f) && !Meltdown.Prevents(20f, 17f));
            Check("關機：分裂 60、燃料 160（熱 192）、容許上限 90 → 約 2.9 秒降回範圍（關機時熔毀計時照跑）",
                Near(Meltdown.ShutdownSeconds(100f, 90f, 192f), 2.91f, 0.02f), $"{Meltdown.ShutdownSeconds(100f, 90f, 192f):0.00}");

            // 2.18.0 review: vanilla's own reactor job (Override false) leaves the automatic control on; the hand then only
            // speeds it up by its skill and sets the allowed range to its own (ReactorBase.CrewAIOperate, UpdateAutoTemp).
            Check("接手人：技能 0.75、自動控溫開著、不是玩家的命令 → 不會改手動；關著或玩家命令 → 手動；技能 0.4 → 不手動",
                !Meltdown.ByHand(0.75f, autoTemp: true, overrides: false) && Meltdown.ByHand(0.75f, false, false) && Meltdown.ByHand(0.75f, true, true) && !Meltdown.ByHand(0.4f, false, true));
            Check("接手人：技能 0.5 → 容許上限 80、自動控溫每秒 2.5", Near(Meltdown.AllowedMax(0.5f), 80f, 0.01f) && Near(Meltdown.AutoSpeedWith(0.5f), 2.5f, 0.01f));
            float byHand = Meltdown.CoolSeconds(100f, 80f, 60f, 160f, 0f, manual: true);
            float withHand = Meltdown.CoolSeconds(100f, 80f, 60f, 160f, 0f, manual: false, autoSpeed: Meltdown.AutoSpeedWith(0.5f));
            Check("接手人（技能 0.5、上限 80）：手動約 12.2 秒、自動控溫加它約 17.7 秒", Near(byHand, 12.24f, 0.05f) && Near(withHand, 17.73f, 0.05f), $"{byHand:0.00}／{withHand:0.00}");
            Check("熔毀 25 秒、走 3 秒：照手動算會去，自動控溫開著時（原版接手人不改手動）不去",
                Meltdown.Prevents(25f, 3f + byHand) && !Meltdown.Prevents(25f, 3f + withHand));

            // Live run 127: "a meltdown within 20 s: stay at the controls" killed both hands.
            Check("live 127 hot：約 4 秒熔毀、接手人還要走 3 秒、手動 17 秒 → 不去", FireSafety.TouchAndGo(55f, 0.5f, 0.9f, 5f, 4f, 3f, 34f, 17f) == Wait);
            Check("live 127 smallfire：約 20 秒熔毀、火 288px 撐 17 秒、手動 17 秒 → 不去", FireSafety.TouchAndGo(17f, 1.3f, 1.7f, 5f, 20f, 0f, 34f, 17f) == Wait);
            Check("熔毀 60 秒、自動控溫 34 秒、撐 55 秒 → 碰一下交給自動控溫", FireSafety.TouchAndGo(55f, 0.5f, 0.9f, 5f, 60f, 2f, 34f, 17f) == Touch);
            Check("熔毀 40 秒、自動控溫來不及、手動 17 秒、撐 30 秒 → 留下手動", FireSafety.TouchAndGo(30f, 0.5f, 0.9f, 5f, 40f, 2f, 34f, 17f) == Stay);

            // Leaving the blast: at once when it can't be saved, else by the walk out (× 1.5) plus the lead; only the one
            // saving it stays (2.18.0 review: the others no longer wait on a plan that may not work out).
            Check("撤離：救不回來 → 馬上走（救的人也走）", Meltdown.MustLeave(30f, 2f, 10f, doomed: true, saver: false) && Meltdown.MustLeave(30f, 2f, 10f, doomed: true, saver: true));
            Check("撤離：救的人自己 5 秒時還留著；旁人有人在救也照走", !Meltdown.MustLeave(5f, 2f, 10f, doomed: false, saver: true) && Meltdown.MustLeave(5f, 2f, 10f, doomed: false, saver: false));
            Check("撤離：走出去 2 秒：60 秒時還不用走、12 秒時走", !Meltdown.MustLeave(60f, 2f, 10f, false, false) && Meltdown.MustLeave(12f, 2f, 10f, false, false));
            Check("撤離（2.18.0 審查）：沒有房間在範圍外時，最遠的是自己這間、或比自己現在還近 → 不去（往遠離反應爐走）",
                !AIObjectiveLeaveBlast.Farther(own: true, 900f, 600f) && AIObjectiveLeaveBlast.Farther(false, 700f, 300f) && !AIObjectiveLeaveBlast.Farther(false, 700f, 720f));

            // The controls doing nothing: a player at them isn't judged (2.18.0 review: reading the panel for 3 s doomed a
            // reactor that could be saved); someone else taking over keeps it until the fission or the temperature falls.
            var stall = new Meltdown.StallWatch();
            stall.Observe(null, 60f, 100f, 0.0);
            stall.Observe(null, 60f, 100f, 3.5);
            bool player = !stall.Stalled;
            stall.Observe("A", 60f, 100f, 4.0);
            stall.Observe("A", 60f, 100f, 7.5);
            bool bot = stall.Stalled;
            stall.Observe("B", 60f, 100f, 8.0);
            bool kept = stall.Stalled;
            stall.Observe("B", 50f, 100f, 11.5);
            Check("停滯：玩家在控制台 3.5 秒沒變化 → 不算；bot 3.5 秒沒變化 → 降不下來；換人後照算，分裂率又降 → 取消", player && bot && kept && !stall.Stalled);
            var auto = new Meltdown.StallWatch();
            auto.Observe("auto", 60f, 100f, 0.0);
            auto.Observe("auto", 53f, 100f, 3.5);
            Check("停滯：自動控溫 3.5 秒分裂率降 7（慢段每秒 2）→ 不算", !auto.Stalled);
            if (ItemPrefab.Prefabs.TryGet("reactor1".ToIdentifier(), out ItemPrefab reactor))
            {
                Check("爆炸範圍：reactor1 750（範圍 2000 的 EMP 不算）", Near(Meltdown.BlastRange(reactor), 750f, 0.5f), $"{Meltdown.BlastRange(reactor):0}");
            }

            // Own wounds that can wait (SelfCare).
            Check("自我治療（live 127 潛水衣）：輕傷不急、出血 2、房間在淹、正要去拿潛水衣 → 先拿潛水衣", SelfCare.SuitFirst(urgent: false, bleeding: 2f, flooding: true, fetching: true));
            Check("自我治療：快昏迷了、出血 12（原版排 90）→ 先治療；沒在淹或沒去拿 → 照原版",
                !SelfCare.SuitFirst(true, 2f, true, true) && !SelfCare.SuitFirst(false, 12f, true, true) && !SelfCare.SuitFirst(false, 2f, false, true) && !SelfCare.SuitFirst(false, 2f, true, false));
            // A duty counts only when its objective ranks above the cap (the duty's 59.15 against 59.05; live run 128).
            const float duty = Bands.DamageDuty, cap = duty - 0.1f;
            Check("自我治療（live 127 損管）：有損管工作、生命 72、selfcare 60、出血 2 → 先做工作", SelfCare.DutyFirst(false, false, 72f, 60f, 2f, duty, cap));
            Check("自我治療：生命 55 低於 selfcare 60、出血 12、傷兵、快昏迷、沒工作 → 先治療",
                !SelfCare.DutyFirst(false, false, 55f, 60f, 2f, duty, cap) && !SelfCare.DutyFirst(false, false, 72f, 60f, 12f, duty, cap) &&
                !SelfCare.DutyFirst(false, true, 72f, 60f, 2f, duty, cap) && !SelfCare.DutyFirst(true, false, 72f, 60f, 2f, duty, cap) && !SelfCare.DutyFirst(false, false, 72f, 60f, 2f, 0f, cap));
            Check("自我治療（live 128 艦長）：分派了修接線盒，但它的維修任務是 0（成功率不到 0.4）→ 不壓治療", !SelfCare.DutyFirst(false, false, 84f, 60f, 0f, 0f, cap));
            Check("自我治療：分派的工作沒被拉高（53：裝置不在它的目標裡）→ 不壓", !SelfCare.DutyFirst(false, false, 84f, 60f, 0f, 53f, cap));
            // Its own room before the crew-wide alarm (live run 128: two 62 % holes in 槍炮庫, the water ran down to 醫療艙).
            float own = DamageControl.FillSeconds(154112f, 0f, 2f * DamageControl.BreachInflow(32f, 0.62f));
            Check("自己房間淹水（live 128 槍炮庫：兩個 62% 的破洞，水流到樓下醫療艙、房間自己不到 5%）→ 算淹水", DamageControl.FloodsSoon(own, float.PositiveInfinity, 60f), $"{own:0} 秒淹滿");
            Check("小破洞（開口 0.1，約 960 秒）、整組乾艙 200 秒 → 不算；整組乾艙 40 秒 → 算",
                !DamageControl.FloodsSoon(DamageControl.FillSeconds(154112f, 0f, DamageControl.BreachInflow(32f, 0.1f)), 200f, 60f) && DamageControl.FloodsSoon(float.PositiveInfinity, 40f, 60f));
            Check("全船警報前自己房間破洞 10 秒前 → 要穿；31 秒前 → 不用；全船警報 → 要穿",
                DivingGear.SuitsUp(false, 10, 30) && !DivingGear.SuitsUp(false, 31, 30) && DivingGear.SuitsUp(true, double.PositiveInfinity, 30));
            Check("送彈途中只有預警且艙內安全時可先交彈，不能延長或壓過自救",
                DivingGear.HoldForAmmo(true, false, true, true, float.PositiveInfinity, 15) &&
                !DivingGear.HoldForAmmo(false, false, true, true, float.PositiveInfinity, 10) &&
                !DivingGear.HoldForAmmo(true, true, true, true, float.PositiveInfinity, 10) &&
                !DivingGear.HoldForAmmo(true, false, false, true, float.PositiveInfinity, 10) &&
                !DivingGear.HoldForAmmo(true, false, true, false, float.PositiveInfinity, 10) &&
                !DivingGear.HoldForAmmo(true, false, true, true, 5f, 10) &&
                !DivingGear.HoldForAmmo(true, false, true, true, float.PositiveInfinity, 0));
            // The meltdown plan's line names who saves it (live run 128, hot save: the one at the controls was named while the automatic control saved it).
            string autoLine = Meltdown.PlanLine("核反應爐", 82f, "自動控溫", false, 34f, "A"), personLine = Meltdown.PlanLine("核反應爐", 89f, "B", true, 24f, null);
            Check("熔毀計畫：自動控溫救 → 寫自動控溫、控制台前的人只是在旁邊", autoLine.Contains("自動控溫來得及") && autoLine.Contains("A 在控制台前") && !autoLine.Contains("除了 A"), autoLine);
            Check("熔毀計畫：接手人救 → 除了它、照手動的時間", personLine.Contains("除了 B") && personLine.Contains("手動約 24 秒"), personLine);
            string walking = Meltdown.PlanLine("核反應爐", 82f, "自動控溫", false, 34f, "A", atControls: false);
            Check("熔毀計畫：自動控溫救、接手人還在路上 → 寫「正在去控制台」，不是「在控制台前」", walking.Contains("A 正在去控制台") && !walking.Contains("在控制台前"), walking);
            // The own-room trigger while the bot is away for its suit (2.18.0 review: a suit over 30 s away dropped the trip half-way).
            Check("潛水衣：在進水的房間 → 觸發；出去拿潛水衣、那間還在淹 → 繼續；沒在拿或那間不淹了 → 不",
                DivingGear.OwnHolds(true, false, false) && DivingGear.OwnHolds(false, true, true) && !DivingGear.OwnHolds(false, false, true) && !DivingGear.OwnHolds(false, true, false));
        }
    }
}
