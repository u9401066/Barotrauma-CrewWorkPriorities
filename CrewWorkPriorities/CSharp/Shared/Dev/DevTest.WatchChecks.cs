using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.5's watchful waiting (Watch): the rate from samples (also unknown), the time to a
    /// level both ways, the verdict table (fresh wounds included), the hold that keeps a turned verdict, a watch that
    /// stalls, a new hit, the fold over what an item treats, the reserve of last doses, the time text; and with
    /// Neurotrauma, medical.xml's &lt;Watch&gt; rows (nothing that grows is on the list). All pure but the rows.
    /// </summary>
    internal static partial class DevTest
    {
        private static void WatchChecks()
        {
            bool Near(float a, float b, float tolerance) => !float.IsNaN(a) && Math.Abs(a - b) <= tolerance;

            // The rate (per second) from samples a second apart, oldest first.
            var healing = new (double, float)[] { (0.0, 20f), (10.0, 19.67f), (20.0, 19.33f), (30.0, 19f) };
            Check("觀察：撕裂傷 30 秒內 20 → 19 → 每秒 -0.033", Near(Watch.Rate(healing, 30.0, 30.0), -1f / 30f, 0.0005f), $"{Watch.Rate(healing, 30.0, 30.0):0.0000}");
            Check("觀察：不到 30 秒的紀錄、只有一筆、沒有紀錄 → 不知道（NaN）",
                float.IsNaN(Watch.Rate(new (double, float)[] { (0.0, 20f), (10.0, 19f) }, 10.0, 30.0)) &&
                float.IsNaN(Watch.Rate(new (double, float)[] { (0.0, 20f) }, 0.0, 30.0)) && float.IsNaN(Watch.Rate(new (double, float)[0], 0.0, 30.0)));
            var later = new (double, float)[] { (0.0, 10f), (30.0, 13f), (40.0, 20f) };
            Check("觀察：比現在新的紀錄不算（30 秒時：10 → 13 → 每秒 +0.1）", Near(Watch.Rate(later, 30.0, 30.0), 0.1f, 0.0001f), $"{Watch.Rate(later, 30.0, 30.0):0.0000}");
            var newest = new (double, float)[] { (0.0, 10f), (5.0, 12f), (35.0, 14f) };
            Check("觀察：拿至少 30 秒前最新的那筆比（12 → 14 → 每秒 +0.067，不是 10 → 14）", Near(Watch.Rate(newest, 35.0, 30.0), 2f / 30f, 0.0001f));

            // Seconds to a level, up or down.
            Check("觀察：18 以每秒 -1/30 降到 0 → 540 秒（約 9 分鐘）", Near(Watch.SecondsTo(18f, -1f / 30f, 0f), 540f, 0.5f) && Watch.Eta(540.0) == "約 9 分鐘",
                $"{Watch.SecondsTo(18f, -1f / 30f, 0f):0.0} 秒，{Watch.Eta(540.0)}");
            Check("觀察：20 以每秒 +0.5 到 50 → 60 秒；已經到了 → 0", Near(Watch.SecondsTo(20f, 0.5f, 50f), 60f, 0.001f) && Watch.SecondsTo(50f, 1f, 50f) == 0f);
            Check("觀察：往反方向、不動、不知道 → 永遠到不了",
                float.IsPositiveInfinity(Watch.SecondsTo(20f, -0.1f, 50f)) && float.IsPositiveInfinity(Watch.SecondsTo(20f, 0f, 50f)) && float.IsPositiveInfinity(Watch.SecondsTo(20f, float.NaN, 50f)));
            Check("觀察：時間的說法（45 秒、2 秒算 5 秒、93 秒算 2 分鐘）", Watch.Eta(45.0) == "約 45 秒" && Watch.Eta(2.0) == "約 5 秒" && Watch.Eta(93.0) == "約 2 分鐘",
                $"{Watch.Eta(45.0)}、{Watch.Eta(2.0)}、{Watch.Eta(93.0)}");

            // The verdict: limit 25, rising faster than 1 a minute, treat within 60 s of the harmful level.
            float rise = 1f / 60f;
            Watch.Reason V(float strength, float rate, double left = double.PositiveInfinity, bool urgent = false) => Watch.Why(strength, 25f, rate, rise, left, 60.0, urgent);
            Check("觀察：撕裂傷 18、每分鐘 -2 → 先觀察", V(18f, -1f / 30f) == Watch.Reason.Watch && Watch.WatchFirst(18f, 25f, -1f / 30f, rise, double.PositiveInfinity, 60.0, false));
            Check("觀察：26（超過 25）→ 治療", V(26f, -1f / 30f) == Watch.Reason.Above);
            Check("觀察：24、每分鐘 +3 → 治療（上升）；每分鐘 +0.6 → 還在範圍內，先觀察", V(24f, 0.05f) == Watch.Reason.Rising && V(24f, 0.01f) == Watch.Reason.Watch);
            Check("觀察：45 秒內會到惡化的程度（或病人撐不久）→ 治療", V(18f, -1f / 30f, 45.0) == Watch.Reason.Soon);
            Check("觀察：病人危急、倒地、生命徵象惡化 → 不觀察", V(10f, -0.1f, urgent: true) == Watch.Reason.Exempt);
            Check("觀察：剛受傷（沒有趨勢）18 ≤ 25 的四分之三 → 先觀察；20 → 治療", V(18f, float.NaN) == Watch.Reason.Watch && V(20f, float.NaN) == Watch.Reason.Fresh);
            Check("觀察：剛受傷但病人撐不久 → 治療", V(10f, float.NaN, 30.0) == Watch.Reason.Soon);

            // The hold after "treat", a stalled watch, a new hit.
            Check("觀察：改成治療後 60 秒內不再改回觀察（30 秒 → 還在治療；60 秒、從沒治療過 → 可以觀察）",
                Watch.StaysTreating(30.0, 60.0) && !Watch.StaysTreating(60.0, 60.0) && !Watch.StaysTreating(double.PositiveInfinity, 60.0));
            double treatAt = 10.0;
            bool At(double t, float rate) { if (V(20f, rate) != Watch.Reason.Watch) { treatAt = t; } return V(20f, rate) == Watch.Reason.Watch && !Watch.StaysTreating(t - treatAt, 60.0); }
            bool flip1 = At(40.0, -0.02f), flip2 = At(50.0, 0.02f), flip3 = At(100.0, -0.02f), flip4 = At(111.0, -0.02f);
            Check("觀察：10 秒上升 → 40 秒在降也還在治療、50 秒又升 → 100 秒還在治療、111 秒才改回觀察", !flip1 && !flip2 && !flip3 && flip4);
            Check("觀察：觀察 120 秒只少了 0.4 → 沒在好，治療；少了 1 → 繼續；才 100 秒 → 還沒到檢查的時候",
                Watch.Stalled(18f, 17.6f, 120.0, 120.0) && !Watch.Stalled(18f, 17f, 120.0, 120.0) && !Watch.Stalled(18f, 18f, 100.0, 120.0));
            Check("觀察：一秒內多 2 以上算又受傷（趨勢重來）；多 1、變少都不算", Watch.Jumped(10f, 12f) && !Watch.Jumped(10f, 11f) && !Watch.Jumped(10f, 9f));

            // The fold over what an item would treat there.
            Check("觀察：物品能治的都在觀察 → 不拿；有一個沒在觀察 → 照用；它什麼都不治（前置步驟）→ 不擋",
                Watch.EveryTargetWatched(new[] { true, true }) && !Watch.EveryTargetWatched(new[] { true, false }) && !Watch.EveryTargetWatched(new bool[0]));

            // The reserve of last doses.
            Check("最後的藥：不危急、只為會自己好的傷 → 不需要；危急、倒地、嚴重、玩家下令、為會惡化的 → 需要",
                !Watch.Needed(false, false, false, false, true) && Watch.Needed(true, false, false, false, true) && Watch.Needed(false, true, false, false, true) &&
                Watch.Needed(false, false, true, false, true) && Watch.Needed(false, false, false, true, true) && Watch.Needed(false, false, false, false, false));
            // Minor for the reserve: turns 50, within 60 s.
            bool M(float strength, float rate, bool unless = false, bool gaveUp = false) =>
                Watch.Minor(strength, 50f, rate, rise, Watch.SecondsTo(strength, rate, 50f), 60.0, unless, gaveUp);
            Check("最後的藥：感染 30 在退、剛受傷不知道趨勢 → 小傷（留著）；30 每分鐘 +3 在上升 → 不算小傷（給）",
                M(30f, -0.05f) && M(30f, float.NaN) && !M(30f, 0.05f));
            Check("最後的藥：45 每秒 +0.01（500 秒到 50）→ 小傷；49.5 每秒 +0.015（還不算上升，但 33 秒到 50）→ 給；到了 50 → 給",
                M(45f, 0.01f) && !M(49.5f, 0.015f) && !M(50f, -0.1f));
            Check("最後的藥：出血 9 但失血超過 20（unless）→ 給；觀察停滯（沒在好）→ 給", !M(9f, -0.1f, unless: true) && !M(9f, -0.1f, gaveUp: true));
            Check("最後的藥：船上剩 1（保留 1）、不需要 → 留著；剩 2 → 用；需要 → 用",
                Watch.Kept(1, 1, false, false) && !Watch.Kept(2, 1, false, false) && !Watch.Kept(1, 1, false, true));
            Check("最後的藥：可重複用的裝置（AED）、保留 0、船上一個都沒有 → 不留", !Watch.Kept(1, 1, true, false) && !Watch.Kept(1, 0, false, false) && !Watch.Kept(0, 1, false, false));

            if (!NtBridge.Present) { Log("略過 medical.xml 的 <Watch>（沒有 Neurotrauma：不觀察任何病症）"); return; }
            var cuts = MedicalKnowledge.WatchRow("lacerations".ToIdentifier());
            Check("medical.xml：撕裂傷 25 以下先觀察、50 會惡化", cuts != null && cuts.Below == 25f && cuts.Turns == 50f, cuts == null ? "沒有" : $"below {cuts.Below} turns {cuts.Turns}");
            var bleed = MedicalKnowledge.WatchRow("bleeding".ToIdentifier());
            Check("medical.xml：出血 8 以下才觀察，失血超過 20 不觀察", bleed != null && bleed.Below <= Triage.HeavyBleeding && bleed.Unless.Contains("bloodloss"), bleed == null ? "沒有" : $"below {bleed.Below} unless {bleed.Unless}");
            var growing = Triage.Signs.Where(s => s.Grows).Select(s => s.Id)
                .Concat(new[] { "radiationsickness", "internalbleeding", "bloodloss", "morbusinepoisoning", "cyanidepoisoning", "sufforinpoisoning", "fracturedextremity" })
                .Where(id => MedicalKnowledge.WatchRow(id.ToIdentifier()) != null).ToList();
            Check("medical.xml：會惡化的（敗血症、腹腔感染、氣胸、心包填塞、內出血、動脈出血、中毒、輻射病…）都不在觀察名單", growing.Count == 0, string.Join("、", growing));
            var rows = new[] { "lacerations", "gunshotwound", "explosiondamage", "bitewounds", "burn", "infectedwound", "blunttrauma", "foreignbody", "internaldamage", "bleeding" }
                .Select(id => MedicalKnowledge.WatchRow(id.ToIdentifier())).ToList();
            Check("medical.xml：10 種會自己好的都有、上限都低於會惡化的程度", rows.All(r => r != null && r.Below > 0f && r.Below < r.Turns),
                string.Join("、", rows.Where(r => r != null).Select(r => $"{r.Affliction} {r.Below:0}/{r.Turns:0}")));
        }
    }
}
