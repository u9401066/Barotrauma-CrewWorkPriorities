using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.0's seal guard and shooters' rule, all on made-up numbers (the session it comes from:
    /// six ballast breaches, a monster in the tank, seven bots sent, five drawing guns): which breaches start damage
    /// control, when ballast waits, the welders per room, the danger rule's verdicts, who gets which room and who queues,
    /// the dispatch giving its sealing job only to those, and how many may fire at one hostile in a room.
    /// </summary>
    internal static partial class DevTest
    {
        private static void SealChecks()
        {
            const SealGuard.Access Open = SealGuard.Access.Open, Deferred = SealGuard.Access.Deferred, Clear = SealGuard.Access.ClearFirst,
                One = SealGuard.Access.ArmedOne, Forced = SealGuard.Access.Forced, Last = SealGuard.Access.LastResort;
            float inf = float.PositiveInfinity;
            // What starts damage control (three breaches that count).
            Check("損管啟動：壓載艙破洞 6、全船 ∞ 後才失去浮力 → 不算（0 個）；85 秒內失去 → 算 6 個", !SealGuard.BuoyancyAtRisk(inf, 300f) && SealGuard.BuoyancyAtRisk(85f, 300f) &&
                SealGuard.CountedBreaches(0, 6, false) == 0 && SealGuard.CountedBreaches(0, 6, true) == 6);
            Check("損管啟動：乾艙破洞 3 → 照算；乾艙 2 加壓載艙 5（浮力沒事）→ 只算 2", SealGuard.CountedBreaches(3, 0, false) == 3 && SealGuard.CountedBreaches(2, 5, false) == 2);
            Check("浮力有危險：770 秒不算、299 秒算（buoyancyrisk 300）", !SealGuard.BuoyancyAtRisk(770f, 300f) && SealGuard.BuoyancyAtRisk(299f, 300f));
            Check("浮力時鐘：只有壓載艙在進水、艙裡剩的空間（30 萬）比浮力餘量（42 萬）小 → 不算進下沉；空間比餘量大、或乾艙也在進水 → 算",
                DamageControl.TankSinkRate(0f, 60000f, 300000f, 420000f) == 0f && DamageControl.TankSinkRate(0f, 60000f, 500000f, 420000f) == 60000f &&
                DamageControl.TankSinkRate(1000f, 60000f, 300000f, 420000f) == 60000f);
            // Ballast waits.
            Check("壓載艙延後：戰鬥或登艦中、浮力沒事 → 延後；浮力有危險 → 不延後", SealGuard.Deferred(true, false, true, inf, inf, 600f) && !SealGuard.Deferred(true, true, true, 200f, inf, 600f));
            Check("壓載艙延後：還有更急的（乾艙 329 秒）→ 延後；別的都超過 horizon 或沒有 → 不延後",
                SealGuard.Deferred(true, false, false, inf, 329f, 600f) && !SealGuard.Deferred(true, false, false, inf, 700f, 600f) && !SealGuard.Deferred(true, false, false, inf, inf, 600f));
            Check("延後只管壓載艙：乾艙破洞戰鬥中照補", !SealGuard.Deferred(false, false, true, 300f, 10f, 600f));
            // Welders per room.
            int Cap(bool ballast, float area, int breaches, float clock, bool atRisk = false) => SealGuard.Cap(ballast, area, breaches, clock, atRisk, 1, 2, 3, 25f, 90f);
            Check("名額：壓載艙 6 個破洞 → 1 人；浮力有危險 → 2 人", Cap(true, 12f, 6, inf) == 1 && Cap(true, 12f, 6, 200f, true) == 2, $"{Cap(true, 12f, 6, inf)}／{Cap(true, 12f, 6, 200f, true)}");
            Check("名額：小乾艙（21 m²）6 個破洞 → 2 人；大房間（30 m²）→ 3 人；只有 1 個破洞 → 1 人", Cap(false, 21f, 6, 300f) == 2 && Cap(false, 30f, 6, 300f) == 3 && Cap(false, 30f, 1, 300f) == 1);
            Check("名額不餓死大進水：60 秒內會失去的房間 6 個破洞 → 5 人（原版上限），壓載艙也一樣", Cap(false, 21f, 6, 60f) == 5 && Cap(true, 12f, 10, 60f, true) == 5 && Cap(false, 21f, 3, 60f) == 3);
            // The danger rule.
            SealGuard.Access D(bool inside, bool outside, float clock, bool armed, double noArmedFor = 0, bool deferred = false, float lastResort = 15f, bool ship = false) =>
                SealGuard.Decide(inside, outside, deferred, clock, 90f, armed, ship, noArmedFor, lastResort);
            Check("危險規則：沒有敵人 → 可補；延後的壓載艙 → 延後", D(false, false, inf, false) == Open && D(false, false, inf, false, deferred: true) == Deferred);
            Check("危險規則：裡面有敵人、不急 → 誰都不補，先清（有沒有武器都一樣）", D(true, false, inf, true) == Clear && D(true, false, 300f, false) == Clear && D(true, false, inf, true, deferred: true) == Clear);
            Check("危險規則：破洞外面有敵人、不急 → 只派一個帶武器的；沒人有武器 → 不派；延後的壓載艙 → 不派",
                D(false, true, 300f, true) == One && D(false, true, 300f, false) == Clear && D(false, true, inf, true, deferred: true) == Deferred);
            Check("危險規則：60 秒內會失去（等不了這場戰鬥）→ 帶武器的照補；沒人有武器 → 只失去一間房時永遠不派沒武器的（求援）",
                D(true, false, 60f, true) == Forced && D(false, true, 60f, true) == Forced && D(true, false, 60f, false, 5) == Clear && D(true, false, 60f, false, 500) == Clear);
            Check("危險規則：整艘船 90 秒內保不住、沒人有武器：5 秒 → 還等，15 秒 → 最後手段照派；lastresort=0 → 永遠不派",
                D(true, false, 60f, false, 5, ship: true) == Clear && D(true, false, 60f, false, 15, ship: true) == Last && D(true, false, 60f, false, 500, lastResort: 0f, ship: true) == Clear &&
                D(true, false, 60f, true, 500, ship: true) == Forced);
            Check("危險規則：乾艙被敵人擋了 120 秒 → 當成等不了（帶武器的照補）；壓載艙不算、maxwait=0 不算；119 秒還等",
                SealGuard.Overdue(false, 120, 120f) && !SealGuard.Overdue(false, 119, 120f) && !SealGuard.Overdue(true, 500, 120f) && !SealGuard.Overdue(false, 500, 0f) &&
                D(true, false, 0f, true) == Forced && D(true, false, 0f, false, 500) == Clear);
            Check("誰能去：先清 → 沒有人、0 個名額；只派一個帶武器的 → 1 個名額、沒武器的不行；等不了 → 帶武器的；最後手段 → 都可以",
                !SealGuard.MayWeld(Clear, true) && SealGuard.Slots(Clear, 3, 3) == 0 && SealGuard.MayWeld(One, true) && !SealGuard.MayWeld(One, false) && SealGuard.Slots(One, 3, 3) == 1 &&
                SealGuard.MayWeld(Forced, true) && !SealGuard.MayWeld(Forced, false) && SealGuard.MayWeld(Last, false) && SealGuard.Slots(Deferred, 3, 3) == 0 &&
                SealGuard.MayWeld(Open, false) && SealGuard.Slots(Open, 2, 2) == 2);
            Check("名額：有敵人時不用「快失去」加大的名額（擠在一起就是危險）：6 個破洞、60 秒 → 沒敵人 5 人，有敵人照房間大小 2 人",
                SealGuard.Slots(Open, 5, 2) == 5 && SealGuard.Slots(Forced, 5, 2) == 2 && SealGuard.Slots(Last, 5, 2) == 2 && SealGuard.Slots(One, 5, 2) == 1);
            AllotChecks();
            ShooterChecks();
        }

        /// <summary>Who gets which room, who queues (SealGuard.Allot), and the dispatch's sealing job for those only.</summary>
        private static void AllotChecks()
        {
            var crew = Enumerable.Range(1, 7).Select(i => (object)$"W{i}").ToList();
            float Far(object w, SealGuard.Ask a) => int.Parse(((string)w).Substring(1));
            var tank = new SealGuard.Ask { Key = "壓載艙A", Slots = 1 };
            var session = SealGuard.Allot(new List<SealGuard.Ask> { tank }, crew, 6, (w, a) => true, Far, (w, a) => 1);
            Check("分房（1403 那場）：壓載艙 6 個破洞、7 個能焊的 → 只有最近的 1 人去，6 人排隊", session.Count == 1 && session.ContainsKey("W1"), string.Join(",", session.Keys));
            tank.Slots = 0;
            Check("分房：裡面有敵人（0 個名額）→ 沒有人去", SealGuard.Allot(new List<SealGuard.Ask> { tank }, crew, 6, (w, a) => true, Far, (w, a) => 1).Count == 0);
            var a = new SealGuard.Ask { Key = "A", Slots = 3 };
            var b = new SealGuard.Ask { Key = "B", Slots = 2 };
            var two = SealGuard.Allot(new List<SealGuard.Ask> { a, b }, crew.Take(4).ToList(), 6, (w, x) => true, Far, (w, x) => 1);
            Check("分房：A 3 人、B 2 人、只有 4 個人 → A 滿、B 1 人，一人只去一間", two.Count == 4 && two.Values.Count(x => x == a) == 3 && two.Values.Count(x => x == b) == 1);
            var sticky = SealGuard.Allot(new List<SealGuard.Ask> { b }, crew, 6, (w, x) => true, Far, (w, x) => (string)w == "W7" || (string)w == "W6" ? 0 : 1);
            Check("分房：上一秒在這間的人留著（不被比較近的換掉）", sticky.Count == 2 && sticky.ContainsKey("W6") && sticky.ContainsKey("W7"), string.Join(",", sticky.Keys));
            var rooms = Enumerable.Range(0, 4).Select(i => new SealGuard.Ask { Key = $"R{i}", Slots = 2 }).ToList();
            var ten = Enumerable.Range(1, 10).Select(i => (object)$"W{i}").ToList();
            var budget = SealGuard.Allot(rooms, ten, 6, (w, x) => true, Far, (w, x) => 1);
            Check("分房：4 間各 2 人、全船最多 6 人 → 前 3 間滿、第 4 間排隊", budget.Count == 6 && budget.Values.All(x => x != rooms[3]), $"{budget.Count} 人");
            rooms[3].Urgent = true;
            var urgent = SealGuard.Allot(rooms, ten, 6, (w, x) => true, Far, (w, x) => 1);
            Check("分房：第 4 間快失去（90 秒內）→ 不受全船人數限制，照樣 2 人", urgent.Values.Count(x => x == rooms[3]) == 2 && urgent.Count == 8, $"{urgent.Count} 人");
            var armedOnly = SealGuard.Allot(new List<SealGuard.Ask> { a }, crew, 6, (w, x) => (string)w == "W5", Far, (w, x) => 1);
            Check("分房：只派帶武器的（W5）→ 比較近的沒武器的人不去", armedOnly.Count == 1 && armedOnly.ContainsKey("W5"));
            var single = new List<SealGuard.Ask> { new SealGuard.Ask { Key = "T", Slots = 1 } };
            var refusedLast = SealGuard.Allot(single, crew.Take(2).ToList(), 6, (w, x) => true, Far, (w, x) => (string)w == "W1" ? 3 : 1);
            Check("分房：12 秒沒去補的人排最後（換別人），沒別人時還是他", refusedLast.ContainsKey("W2") &&
                SealGuard.Allot(single, crew.Take(1).ToList(), 6, (w, x) => true, Far, (w, x) => 3).ContainsKey("W1"));

            // The dispatch gives its sealing job to the guard's welders only, and a device in a room with a hostile not to the unarmed.
            const DamageControl.ThreatKind Pool = DamageControl.ThreatKind.Pool, Device = DamageControl.ThreatKind.Device;
            float h = Dispatch.Settings.Horizon;
            var seal = new Dispatch.Job { Kind = Pool, Clock = 300f, Hands = 1 };
            var hands = new List<Dispatch.Hand>
            {
                new Dispatch.Hand { Who = "近的", Welds = true, Seal = 0.9f, Allotted = j => false, Skill = j => 0.5f },
                new Dispatch.Hand { Who = "分到的", Welds = true, Seal = 0.3f, Allotted = j => true, Skill = j => 0.5f },
            };
            var plan = Dispatch.Plan(new List<Dispatch.Job> { seal }, hands, 0, 1, 1, h);
            Check("損管分派：補洞只給補洞安全分到那間房的人（技能比較好的沒分到 → 不派）", plan.Count == 1 && plan.ContainsKey("分到的"), string.Join(",", plan.Keys));
            var device = new Dispatch.Job { Kind = Device, Clock = 300f };
            var repair = new List<Dispatch.Hand>
            {
                new Dispatch.Hand { Who = "沒武器", Skill = j => 0.9f, Barred = j => true },
                new Dispatch.Hand { Who = "有武器", Skill = j => 0.5f, Barred = j => false },
            };
            var fix = Dispatch.Plan(new List<Dispatch.Job> { device }, repair, 0, 1, 1, h);
            var none = Dispatch.Plan(new List<Dispatch.Job> { device }, repair.Take(1).ToList(), 0, 1, 1, h);
            Check("損管分派：裝置的房間有敵人 → 不派沒武器的人去修（有武器的去；只有沒武器的 → 沒人）", fix.ContainsKey("有武器") && !fix.ContainsKey("沒武器") && none.Count == 0);
        }

        /// <summary>The shooters' rule and the crowd's stricter line of fire (CloseCombat.Shooters.cs).</summary>
        private static void ShooterChecks()
        {
            Check("射手：同一隻在船內最多 2 人開槍：第 1、2 人可以，第 3 人停火", CloseCombat.ShooterMay(0, false, false, 2) && CloseCombat.ShooterMay(1, false, false, 2) && !CloseCombat.ShooterMay(2, false, false, 2));
            Check("射手：已經在打的人繼續、被咬住或被盯上的人一定可以還擊、roomshooters=0 不限",
                CloseCombat.ShooterMay(2, true, false, 2) && CloseCombat.ShooterMay(4, false, true, 2) && CloseCombat.ShooterMay(9, false, false, 0));
            Check("人多的房間：3 人（含射手）算、2 人不算、crowd=0 不算", CloseCombat.IsCrowd(3, 3) && !CloseCombat.IsCrowd(2, 3) && !CloseCombat.IsCrowd(9, 0));
            Check("人多的房間：可接受的誤傷機率 10% → 2%；平時照 10%；risk 設 0 時人多也是 0",
                Near(CloseCombat.AcceptedRisk(true, 0.1f, 0.02f), 0.02f, 0.0001f) && Near(CloseCombat.AcceptedRisk(false, 0.1f, 0.02f), 0.1f, 0.0001f) && CloseCombat.AcceptedRisk(true, 0f, 0.02f) == 0f);
        }
    }
}
