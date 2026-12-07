using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test of getting out of a blast with fire in the way and of the reactor's hand fresh from the flames
    /// (live run 128, meltdown hot smallfire pin near): the rooms trapped behind the fire, the way out, the hand's verdict.
    /// </summary>
    internal static partial class DevTest
    {
        private static void BlastChecks()
        {
            // K-01: engine room 0, bilge 1, reactor room parts 2 (381), 7 (379), 8 (378), upper aft 3, lower docking port 4,
            // oxygen room 5, storage 6, engine bay 9; 4, 5, 6 and 9 are out of the blast. No edge through the 43 px duct (0-7).
            var edges = new List<(int, int)> { (0, 1), (0, 2), (2, 3), (3, 4), (4, 5), (5, 6), (2, 7), (7, 8), (8, 9) };
            var safe = new HashSet<int> { 4, 5, 6, 9 };
            List<int> Trapped(HashSet<int> burning)
            {
                var clear = Meltdown.Cut(10, edges, i => burning.Contains(i), safe.Contains);
                var anyway = Meltdown.Cut(10, edges, i => false, safe.Contains);
                return Enumerable.Range(0, 10).Where(i => !clear[i] && anyway[i] && !burning.Contains(i)).ToList();
            }
            var pocket = Trapped(new HashSet<int> { 2, 3, 7 });
            Check("被火困住（live 128 K-01）：反應堆機房兩段和上層艉著火 → 工程艙、艙底", pocket.SequenceEqual(new[] { 0, 1 }), string.Join(",", pocket));
            Check("被火困住：沒有火 → 沒有；只有最遠那段反應堆機房著火 → 沒有", Trapped(new HashSet<int>()).Count == 0 && Trapped(new HashSet<int> { 8 }).Count == 0);
            // Live run 135: the engine bay (9) is partly out of the blast but leads on only through the reactor room (wholly
            // inside it, like 0-3, 7 and 8); the lower docking port (4) leads on to the oxygen room (5, beyond the blast).
            var within = new HashSet<int> { 0, 1, 2, 3, 7, 8 };
            var behind = Meltdown.Pocketed(10, edges, within.Contains, i => i is 5 or 6);
            Check("爆炸範圍後面的死路（live 135 K-01）：引擎艙只通到反應堆機房 → 是；下層對接艙口通到制氧艙 → 不是",
                Enumerable.Range(0, 10).Where(i => behind[i]).SequenceEqual(new[] { 9 }), string.Join(",", Enumerable.Range(0, 10).Where(i => behind[i])));
            Check("爆炸範圍後面的死路：沒有任何房間在範圍外 → 不算（沒得比）", !Meltdown.Pocketed(10, edges, within.Contains, i => false).Any(p => p));
            // Live run 135 (burn link): the oxygen room (5) burns; its floor hatch is pressed from the lower docking port (4).
            var around = Meltdown.Cut(10, edges, i => i == 5, i => i == 4);
            Check("關門隔火（live 135 link）：制氧艙著火，儲物艙的人只能穿過它才到得了艙口下面 → 不派；上層艉、反應堆機房的人到得了", !around[6] && around[3] && around[2]);

            // The way out: fire-free first, then out of reach, then through the flames only with the escape margin (the
            // default 5, not the configured one: the check mustn't depend on priorities.xml) and a second more to spare.
            float margin = 5f + Meltdown.CrossSlack;
            var cross = new List<(float, float, float, bool, bool)> { (700f, 1.3f, 8f, true, true) };
            Check("撤離路線：只有穿過火 1.3 秒、撐 8 秒（餘裕 5 + 1 秒）→ 穿過去；撐 4 秒 → 留下等；撐 6 秒（剛好 5 秒，沒有多 1 秒）→ 留下等",
                Meltdown.Choose(cross, margin) == 0 && Meltdown.Choose(new List<(float, float, float, bool, bool)> { (700f, 1.3f, 4f, true, true) }, margin) == -1 &&
                Meltdown.Choose(new List<(float, float, float, bool, bool)> { (700f, 1f, 6f, true, true) }, margin) == -1);
            Check("撤離路線：另有不經過火、爆炸範圍外的地方（1400px）→ 去那裡",
                Meltdown.Choose(new List<(float, float, float, bool, bool)> { (700f, 1.3f, 8f, true, true), (1400f, 0f, float.PositiveInfinity, false, false) }, margin) == 1);
            Check("撤離路線：不經過火、來得及的房間（300px）勝過爆炸範圍外的地方（150px）；來不及時 → 範圍外的地方",
                Meltdown.Choose(new List<(float, float, float, bool, bool)> { (300f, 0f, float.PositiveInfinity, true, true), (150f, 0f, float.PositiveInfinity, false, false) }, margin) == 0 &&
                Meltdown.Choose(new List<(float, float, float, bool, bool)> { (300f, 0f, float.PositiveInfinity, true, false), (150f, 0f, float.PositiveInfinity, false, false) }, margin) == 1);
            Check("撤離路線：兩條都要穿過火 → 火裡時間短的；被帶回來過（10 秒內不穿過火）→ 撐 20 秒、穿 1 秒的也不穿",
                Meltdown.Choose(new List<(float, float, float, bool, bool)> { (500f, 2f, 10f, true, true), (300f, 1f, 10f, true, true) }, margin) == 1 &&
                Meltdown.Choose(new List<(float, float, float, bool, bool)> { (500f, 1.3f, 7.5f, true, true) }, margin) == 0 &&
                Meltdown.Choose(new List<(float, float, float, bool, bool)> { (500f, 1f, 20f, true, true) }, float.PositiveInfinity) == -1);
            var late = new List<(float, float, float, bool, bool)> { (300f, 0f, float.PositiveInfinity, true, false), (150f, 0f, float.PositiveInfinity, false, false) };
            var twins = new List<(float, float, float, bool, bool)> { (300f, 0f, float.PositiveInfinity, true, true), (200f, 0f, float.PositiveInfinity, true, true) };
            Check("撤離路線：原本去的房間來不及了 → 改去範圍外的地方（以前同樣不經過火就保留）；同一級的 → 保留原本的",
                Meltdown.Choose(late, margin, keep: 0) == 1 && Meltdown.Choose(twins, margin, keep: 0) == 0 && Meltdown.Choose(twins, margin) == 1);
            Check("撤離路線等級：來得及的範圍外房間 1、部分在範圍外 2、來不及 3、穿過火撐得住 4、撐不住 0",
                Meltdown.Tier((1f, 0f, 0f, true, true), margin) == 1 && Meltdown.Tier((1f, 0f, 0f, false, true), margin) == 2 && Meltdown.Tier((1f, 0f, 0f, true, false), margin) == 3 &&
                Meltdown.Tier((1f, 1f, 9f, true, true), margin) == 4 && Meltdown.Tier((1f, 1f, 5f, true, true), margin) == 0);
            Check("困在火後先走：沒人救 3 秒以上才走（2 秒 → 不走）；接手人和滅火的人要 8 秒；有人在救 → 不走",
                !Meltdown.TrappedStart(true, 2.0, false) && Meltdown.TrappedStart(true, 3.5, false) && !Meltdown.TrappedStart(true, 5.0, true) &&
                Meltdown.TrappedStart(true, 8.5, true) && !Meltdown.TrappedStart(false, 10.0, false));

            // The reactor's hand (live run 128: picked again fresh from the flames, a plan naming a hand that wouldn't go).
            const FireSafety.TouchVerdict Wait = FireSafety.TouchVerdict.Wait, Touch = FireSafety.TouchVerdict.Touch, Stay = FireSafety.TouchVerdict.Stay;
            var s0 = FireSafety.Settle(Wait, Wait, 0.0, Wait, 0.0, 1.5);
            var s1 = FireSafety.Settle(s0.Held, s0.Pending, s0.Since, Touch, 0.5, 1.5);
            var s2 = FireSafety.Settle(s1.Held, s1.Pending, s1.Since, Touch, 1.5, 1.5);
            var s3 = FireSafety.Settle(s2.Held, s2.Pending, s2.Since, Touch, 2.1, 1.5);
            var s4 = FireSafety.Settle(s3.Held, s3.Pending, s3.Since, Wait, 2.2, 1.5);
            Check("接手判斷：去碰要連續 1.5 秒（0.5、1.5 秒時還是等，2.1 秒才去）；變成等 → 馬上",
                s1.Held == Wait && s2.Held == Wait && s3.Held == Touch && s4.Held == Wait, $"{s1.Held},{s2.Held},{s3.Held},{s4.Held}");
            Check("剛退出火場：1 秒前、火從 185 長到 288 → 是；12 秒前、火 300 → 是（火沒變小）；12 秒前、火 100 → 不是；35 秒前 → 不是",
                FireSafety.FreshFromFire(1.0, 185f, 288f) && FireSafety.FreshFromFire(12.0, 185f, 300f) && !FireSafety.FreshFromFire(12.0, 185f, 100f) && !FireSafety.FreshFromFire(35.0, 185f, 300f));
            Check("真的會去救：留下 → 會；碰一下（已經碰過／剛退出火場）→ 不會；碰一下、沒碰過 → 會；等 → 不會",
                FireSafety.Goes(Stay, true, true) && !FireSafety.Goes(Touch, true, false) && !FireSafety.Goes(Touch, false, true) && FireSafety.Goes(Touch, false, false) && !FireSafety.Goes(Wait, false, false));
            var (l, r) = FireSafety.Grown(500f, 199f, 0f, 1000f, 1f, 6f);
            float grown = FireSafety.FlameBurn(r - l);
            Check("到達時的火（live 128 Lanny）：199px 走 6 秒到 → 約 319px、燒傷 √319 ≈ 17.9（現在 14.1）", Near(r - l, 319f, 0.5f) && Near(grown, 17.86f, 0.05f), $"{r - l:0}px、{grown:0.0}");
        }
    }
}
