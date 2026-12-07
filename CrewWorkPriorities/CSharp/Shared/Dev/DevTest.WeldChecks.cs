using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.1's weld reach, all on made-up numbers (the session it comes from: three holes in a
    /// ceiling 222 px from the aim point, vanilla's reach 186, stood under 34 times): the beam's real reach, the wall's
    /// depth, the gap from below, the water a swimmer needs and how long it takes, the way chosen, the way round the hull
    /// outside, and where a foam grenade is dropped for a breach high up.
    /// </summary>
    internal static partial class DevTest
    {
        private static void WeldChecks()
        {
            const WeldReach.Method Beam = WeldReach.Method.Beam, Swim = WeldReach.Method.Swim, Wait = WeldReach.Method.WaitWater,
                Foam = WeldReach.Method.Foam, Outside = WeldReach.Method.Outside, None = WeldReach.Method.None;
            float inf = float.PositiveInfinity;
            // The reach.
            float vanilla = WeldReach.Vanilla(150f, 35f, 0.5f), beam = WeldReach.BeamReach(150f, 35f, 60f, vanilla);
            Check("焊補可及：原版算法（射程 150 + 槍口 35 + 手臂 0.5 公尺 ×2）= 186px；光束實際到 150 + 35 + 握持 60 的八成 = 233px", Near(vanilla, 186f, 0.01f) && Near(beam, 233f, 0.01f), $"{vanilla:0}／{beam:0}");
            Check("焊補可及：光束不會比原版短（沒有握持位置的工具照原版）；金屬泡沫槍（250、45、握持 50）→ 335px",
                Near(WeldReach.BeamReach(150f, 35f, 0f, 186f), 186f, 0.01f) && Near(WeldReach.BeamReach(250f, 45f, 50f, 296f), 335f, 0.01f));
            Check("牆厚：破洞框 116×68（牆厚 48 + 兩邊各 10）→ 牆面在破洞中心前 24px；薄的 116×40 → 10px；最多算 40、不會是負的",
                Near(WeldReach.Depth(116f, 68f), 24f, 0.01f) && Near(WeldReach.Depth(116f, 40f), 10f, 0.01f) && WeldReach.Depth(300f, 200f) == 40f && WeldReach.Depth(10f, 10f) == 0f);
            float limit = WeldReach.Limit(beam, 14f);
            Check("那一場（距離 222、原版 186、光束 233 + 牆厚 14 = 247）→ 照光束距離焊；150 是原版自己的事；250 搆不到；差 1px 不算",
                WeldReach.Extends(222f, vanilla, limit) && !WeldReach.Extends(150f, vanilla, limit) && !WeldReach.Extends(250f, vanilla, limit) && !WeldReach.Extends(246f, vanilla, limit), $"上限 {limit:0}");
            Check("焊補進度：距離到光束上限（250／247）又沒在焊 → 搆不到；222 → 不算；正在焊 → 是被擋住不是搆不到",
                WeldWatch.OutOfReach(250f, limit, false) && !WeldWatch.OutOfReach(222f, limit, false) && !WeldWatch.OutOfReach(250f, limit, true));
            // From below, and with water.
            Check("從正下方：破洞離地 360、瞄準高度 140 → 220px；站偏 100px → 242px；比瞄準點低 → 0",
                Near(WeldReach.FromBelow(360f, 140f), 220f, 0.01f) && Near(WeldReach.FromBelow(360f, 140f, 100f), 241.7f, 0.1f) && WeldReach.FromBelow(100f, 140f) == 0f);
            Check("站在地板最高搆到 140 + 247 = 387px：離地 360 不用水；離地 500 要水深 228px（500 − 247 − 浮出 30 + 5）；離地 390 要夠游泳的 135px",
                Near(WeldReach.Top(140f, limit), 387f, 0.01f) && WeldReach.WaterNeeded(360f, limit, 140f) == 0f && Near(WeldReach.WaterNeeded(500f, limit, 140f), 228f, 0.01f) &&
                Near(WeldReach.WaterNeeded(390f, limit, 140f), WeldReach.SwimDepth, 0.01f));
            Check("水深 100 還在走路（瞄準 140）；228 → 游泳瞄準 258，離地 500 的洞剩 242px（搆得到）",
                WeldReach.AimHeight(140f, 100f) == 140f && Near(WeldReach.AimHeight(140f, 228f), 258f, 0.01f) && WeldReach.FromBelow(500f, WeldReach.AimHeight(140f, 228f)) < limit);
            Check("等水位：房高 500、水深 60、220 秒淹滿 → 到 228px 約 84 秒；已經夠深 → 0；沒在進水 → ∞",
                Near(WeldReach.WaitSeconds(228f, 60f, 500f, 220f), 84f, 0.01f) && WeldReach.WaitSeconds(228f, 230f, 500f, 220f) == 0f && float.IsInfinity(WeldReach.WaitSeconds(228f, 60f, 500f, inf)));
            // The way chosen.
            WeldReach.Method C(bool inBeam, float need, float water, float wait, bool foam, bool outside, float maxWait = 90f) => WeldReach.Choose(inBeam, need, water, wait, maxWait, foam, outside);
            Check("方法：光束搆得到 → 從地板焊（有泡沫、能出艙也一樣）", C(true, 0f, 0f, inf, true, true) == Beam);
            Check("方法：水夠深 → 游上去；84 秒後夠深 → 等水位（不浪費泡沫、不出艙）", C(false, 228f, 240f, 0f, true, true) == Swim && C(false, 228f, 60f, 84f, true, true) == Wait);
            Check("方法：水 200 秒才夠（或抽得掉）→ 危急有泡沫就丟；沒泡沫 → 從船外；都不行 → 補不了", C(false, 228f, 60f, 200f, true, true) == Foam && C(false, 228f, 60f, inf, false, true) == Outside && C(false, 228f, 60f, inf, false, false) == None);
            Check("方法：不是高度的問題（水也幫不上）→ 不等水；maxwait 0 → 從不等水", C(false, 0f, 300f, inf, false, true) == Outside && C(false, 228f, 60f, 84f, false, false, 0f) == None);
            Check("試焊：光束照著 8 秒都沒變小 → 判定算錯了（5 秒不算）", WeldReach.TrialOver(8.0) && !WeldReach.TrialOver(5.0));
            Check("危害：只會受傷的危害，房間 60 秒內會失去（force 90）→ 照補；300 秒 → 等危害過了；force 0 → 一律等",
                WeldReach.HazardYields(60f, 90f) && !WeldReach.HazardYields(300f, 90f) && !WeldReach.HazardYields(60f, 0f) && !WeldReach.HazardYields(inf, 90f));
            // Outside: which way is out, and round the hull.
            Vector2 min = Vector2.Zero, max = new Vector2(1000f, 400f);
            Check("船外：天花板的洞往上、地板的往下、右牆往右、左牆往左",
                WeldReach.Outward(new Vector2(500f, 410f), min, max, false) == new Vector2(0f, 1f) && WeldReach.Outward(new Vector2(500f, -10f), min, max, false) == new Vector2(0f, -1f) &&
                WeldReach.Outward(new Vector2(1010f, 200f), min, max, true) == new Vector2(1f, 0f) && WeldReach.Outward(new Vector2(-10f, 200f), min, max, true) == new Vector2(-1f, 0f));
            Check("船外：線段穿過船身才算擋住（貼著邊、在外面平行都不算）",
                WeldReach.Crosses(min, new Vector2(10f, 10f), new Vector2(-5f, 5f), new Vector2(15f, 5f)) && !WeldReach.Crosses(min, new Vector2(10f, 10f), new Vector2(-5f, -5f), new Vector2(15f, -5f)) &&
                WeldReach.Crosses(min, new Vector2(10f, 10f), new Vector2(5f, -5f), new Vector2(5f, 15f)) && !WeldReach.Crosses(min, new Vector2(10f, 10f), new Vector2(20f, -5f), new Vector2(20f, 15f)));
            // A hull with a tower: the spot is beside the tower, inside the hull's bounding box.
            Vector2 towerMin = new Vector2(400f, 400f), towerMax = new Vector2(600f, 900f), spot = new Vector2(250f, 520f), keel = new Vector2(500f, -200f);
            bool Sea(Vector2 a, Vector2 b, bool thin) => !WeldReach.Crosses(min, max, a, b) && !WeldReach.Crosses(towerMin, towerMax, a, b);
            var way = WeldReach.Route(keel, spot, new Vector2(-600f, -600f), new Vector2(1600f, 1500f), Sea);
            bool sound = way != null && way.Count >= 2 && way[way.Count - 1] == spot;
            for (int i = 0; sound && i < way.Count; i++) { sound = Sea(i == 0 ? keel : way[i - 1], way[i], false); }
            var direct = WeldReach.Route(new Vector2(100f, 700f), spot, new Vector2(-600f, -600f), new Vector2(1600f, 1500f), Sea);
            Check("船外找路：從船底繞到塔旁邊（在船的外框裡）每一段都不穿過船身；看得到就直接去；被圍住 → 沒有路",
                sound && direct != null && direct.Count == 1 && direct[0] == spot &&
                WeldReach.Route(keel, new Vector2(500f, 200f), new Vector2(-600f, -600f), new Vector2(1600f, 1500f), Sea) == null,
                way == null ? "沒有路" : string.Join("→", way));
            // Foam for a breach high up.
            Check("泡沫手榴彈：2 公尺內就丟；高處的洞在同一間、正下方（偏 50px、距離 304）也丟；不同房間、偏 200px、或超過泡沫一半射程（600px）都不丟",
                FoamGrenades.InDropRange(Vector2.Zero, new Vector2(0f, 150f), false) && FoamGrenades.InDropRange(Vector2.Zero, new Vector2(50f, 300f), true) &&
                !FoamGrenades.InDropRange(Vector2.Zero, new Vector2(50f, 300f), false) && !FoamGrenades.InDropRange(Vector2.Zero, new Vector2(200f, 300f), true) &&
                !FoamGrenades.InDropRange(Vector2.Zero, new Vector2(0f, 600f), true));
        }
    }
}
