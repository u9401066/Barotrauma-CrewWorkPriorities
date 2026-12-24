using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.5's watch rotation (Gunnery.Rotation): who is next (least time for the share, ties
    /// by time off and distance), busy bots and zero shares, nobody to take over, when a shift may change (quiet, retry,
    /// the minimum), the better gunner on a contact, and whole voyages of one, two, three and eight bots. All pure.
    /// </summary>
    internal static partial class DevTest
    {
        private static void RotationChecks()
        {
            const double Inf = double.PositiveInfinity;
            Gunnery.WatchHand H(float share, double stood, double off = Inf, float dist = 100f, bool busy = false) => new Gunnery.WatchHand(share, stood, off, dist, busy);
            int Next(params Gunnery.WatchHand[] hands) => Gunnery.NextOnWatch(hands);

            // Who is next.
            Check("輪值：本回合值班最少的先（600 秒、120 秒、300 秒 → 第 2 個）", Next(H(1f, 600), H(1f, 120), H(1f, 300)) == 1);
            Check("輪值：份額 2 的值 600 秒算 300 秒 → 比值 400 秒的先", Next(H(2f, 600), H(1f, 400)) == 0 && Next(H(2f, 1000), H(1f, 400)) == 1);
            Check("輪值：時間一樣 → 下班最久的先（沒值過班算最久），再一樣 → 離砲塔最近的",
                Next(H(1f, 480, 100), H(1f, 480, 900)) == 1 && Next(H(1f, 0, 300), H(1f, 0)) == 1 && Next(H(1f, 0, dist: 800f), H(1f, 0, dist: 200f)) == 1);
            Check("輪值：差不到 1 秒算一樣（480.5 和 480 → 看下班多久）", Next(H(1f, 480.5, 900), H(1f, 480, 100)) == 0);
            Check("輪值：在忙的人（工作優先度不低於值班）這次跳過", Next(H(1f, 0, busy: true), H(1f, 900)) == 1);
            Check("輪值：份額 0 的人有別人能接時不排；只剩他（或別人都在忙）才排",
                Next(H(0f, 0), H(1f, 5000)) == 1 && Next(H(0f, 0)) == 0 && Next(H(0f, 0), H(1f, 0, busy: true)) == 0);
            Check("輪值：值了 180 秒被叫走、由代班接手 → 這班算滿 480 秒；值了 500 秒 → 算 500；不輪班（0）→ 照實際",
                Gunnery.ChargedShift(180.0, 480.0) == 480.0 && Gunnery.ChargedShift(500.0, 480.0) == 500.0 && Gunnery.ChargedShift(180.0, 0.0) == 180.0);
            Check("不輪班（shift=0）照以前挑人：武器 30 有操砲工作在 5 公尺（30+15−5=40）勝過武器 40 在 10 公尺（40−10=30）；在忙扣 30；距離最多扣 25",
                Gunnery.SkillScore(30f, true, 500f, false) > Gunnery.SkillScore(40f, false, 1000f, false) &&
                Gunnery.SkillScore(60f, false, 0f, true) < Gunnery.SkillScore(40f, false, 0f, false) && Gunnery.SkillScore(50f, false, 100000f, false) == 25f);
            Check("輪值：沒有人能接（沒有別人、全都在忙）→ -1，值班的人繼續",
                Next() == -1 && Next(H(1f, 0, busy: true), H(0f, 0, busy: true)) == -1);

            // May the watch change now (shift 480 s, quiet 60 s, retry 30 s, at least 60 s on watch).
            Check("換班：值滿 480 秒、平靜 60 秒、上次嘗試 30 秒前 → 換", Gunnery.ShiftDue(480, 480, 60, Inf) && Gunnery.ShiftDue(500, 480, 600, 30));
            Check("換班：還沒值滿（479 秒）→ 不換", !Gunnery.ShiftDue(479, 480, 600, Inf));
            Check("換班：有敵蹤、戰鬥、危急損管、入侵（平靜 0 秒）或剛平靜 59 秒 → 不換", !Gunnery.ShiftDue(900, 480, 0, Inf) && !Gunnery.ShiftDue(900, 480, 59, Inf));
            Check("換班：上次沒人能接、才過 29 秒 → 先不試", !Gunnery.ShiftDue(900, 480, 600, 29));
            Check("換班：shift=0 不輪班；shift=30 也至少值 60 秒", !Gunnery.ShiftDue(9000, 0, 600, Inf) && !Gunnery.ShiftDue(59, 30, 600, Inf) && Gunnery.ShiftDue(60, 30, 600, Inf));

            // A contact or a fight: the better gunner by swapskill (10) or more.
            Check("敵蹤換人：值班武器 10、最好的 50 → 換；差 10 剛好 → 換；差 5 → 不換",
                Gunnery.BetterGunnerTakes(true, 10f, 50f, 10f) && Gunnery.BetterGunnerTakes(true, 40f, 50f, 10f) && !Gunnery.BetterGunnerTakes(true, 45f, 50f, 10f));
            Check("敵蹤換人：沒有敵蹤也沒戰鬥 → 不換；swapskill=0 時要真的比較好", !Gunnery.BetterGunnerTakes(false, 10f, 50f, 10f) &&
                !Gunnery.BetterGunnerTakes(true, 50f, 50f, 0f) && Gunnery.BetterGunnerTakes(true, 49f, 50f, 0f));
            Check("敵蹤換人：換上去的人不會被換回來（反過來差 -40）", !Gunnery.BetterGunnerTakes(true, 50f, 10f, 10f));

            // Whole voyages: each change asks the rule without the one on watch.
            Check("一個 bot：不輪班，一直是他", Rota(new[] { 1f }, 4) == "0000");
            Check("兩個 bot：輪流", Rota(new[] { 1f, 1f }, 4) == "0101");
            Check("三個 bot：依序輪（第一班給最近的）", Rota(new[] { 1f, 1f, 1f }, 6) == "012012");
            Check("三個 bot，第 2 班時 1 號在忙：2 號先上，1 號下一班就輪到", Rota(new[] { 1f, 1f, 1f }, 6, (k, i) => k == 1 && i == 1) == "021021");
            Check("份額 0 的人有別人時不值班（1、1、0）；只剩他時一直是他", Rota(new[] { 1f, 1f, 0f }, 6) == "010101" && Rota(new[] { 0f }, 3) == "000");
            Check("八個 bot：16 班每人 2 班，照順序", Rota(Enumerable.Repeat(1f, 8).ToArray(), 16) == "0123456701234567");
            string doubled = Rota(new[] { 2f, 1f, 1f }, 40);
            int c0 = doubled.Count(ch => ch == '0'), c1 = doubled.Count(ch => ch == '1'), c2 = doubled.Count(ch => ch == '2');
            Check("份額 2、1、1 輪 40 班：份額 2 的約一半（18 班以上），另兩人各 9-11 班", c0 >= 18 && c1 >= 9 && c1 <= 11 && c2 >= 9 && c2 <= 11, $"{c0}/{c1}/{c2}");
        }

        /// <summary>
        /// A voyage of <paramref name="shifts"/> 480-second shifts: at each change the rule picks from everyone but the one
        /// on watch (distance = index + 1, <paramref name="busy"/>(shift, bot) marks who is busy). The watchers in order.
        /// </summary>
        private static string Rota(float[] shares, int shifts, Func<int, int, bool> busy = null)
        {
            const double Shift = 480.0;
            int n = shares.Length, on = -1;
            var stood = new double[n];
            var off = Enumerable.Repeat(double.NaN, n).ToArray();
            double t = 0.0;
            var seq = new System.Text.StringBuilder();
            for (int k = 0; k < shifts; k++)
            {
                var idx = new List<int>();
                var hands = new List<Gunnery.WatchHand>();
                for (int i = 0; i < n; i++)
                {
                    if (i == on) { continue; }
                    idx.Add(i);
                    hands.Add(new Gunnery.WatchHand(shares[i], stood[i], double.IsNaN(off[i]) ? double.PositiveInfinity : t - off[i], i + 1f, busy != null && busy(k, i)));
                }
                int p = Gunnery.NextOnWatch(hands);
                if (p >= 0)
                {
                    if (on >= 0) { off[on] = t; }
                    on = idx[p];
                }
                if (on < 0) { break; }
                seq.Append(on);
                stood[on] += Shift;
                t += Shift;
            }
            return seq.ToString();
        }
    }
}
