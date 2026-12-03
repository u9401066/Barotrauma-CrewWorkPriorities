using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test of the fields of fire and the miner's wait (2.18.2): angles and arcs as vanilla measures them, flipped
    /// turrets, depth charges only downwards, reach and minimum range, what suits what, recognising the vanilla turrets,
    /// the weak rule, and the wait with "insist". With a round, every turret's arc against vanilla's own test.
    /// </summary>
    internal static partial class DevTest
    {
        private static float Deg(float d) => MathHelper.ToRadians(d);

        /// <summary>A point at <paramref name="meters"/> in the direction of vanilla's turret angle (degrees; 90 = down).</summary>
        private static Vector2 Toward(float degrees, float meters) => new Vector2(MathF.Cos(Deg(degrees)), -MathF.Sin(Deg(degrees))) * meters * 100f;

        private static void CoverChecks()
        {
            var kinds = FieldsOfFire.DefaultKinds();
            float top = Deg(180f), topEnd = Deg(360f);
            Check("射界角度：正下方 90°、正上方 -90°、右方 0°（原版砲塔的量法）",
                Near(FieldsOfFire.AngleTo(Vector2.Zero, new Vector2(0f, -100f)), Deg(90f), 0.001f) &&
                Near(FieldsOfFire.AngleTo(Vector2.Zero, new Vector2(0f, 100f)), Deg(-90f), 0.001f) && Near(FieldsOfFire.AngleTo(Vector2.Zero, new Vector2(100f, 0f)), 0f, 0.001f));
            bool Aims(float min, float max, float degrees) => FieldsOfFire.InArc(FieldsOfFire.AngleTo(Vector2.Zero, Toward(degrees, 10f)), min, max);
            Check("射界 180–360（船頂砲塔）：上、左、右上 → 打得到；下、左下 → 打不到",
                Aims(top, topEnd, 270f) && Aims(top, topEnd, 190f) && Aims(top, topEnd, 315f) && !Aims(top, topEnd, 90f) && !Aims(top, topEnd, 135f));
            var (bMin, bMax) = FieldsOfFire.FlipY(top, topEnd);
            Check("上下翻轉的砲塔（船底）：180–360 變成 0–180，下 → 打得到、上 → 打不到",
                Near(bMin, 0f, 0.001f) && Near(bMax, Deg(180f), 0.001f) && Aims(bMin, bMax, 90f) && !Aims(bMin, bMax, 270f), $"{MathHelper.ToDegrees(bMin):0}–{MathHelper.ToDegrees(bMax):0}");
            var (xMin, xMax) = FieldsOfFire.FlipX(top, topEnd);
            Check("左右翻轉：180–360 不變", Near(xMin, top, 0.001f) && Near(xMax, topEnd, 0.001f), $"{MathHelper.ToDegrees(xMin):0}–{MathHelper.ToDegrees(xMax):0}");
            var (nMin, nMax) = FieldsOfFire.FlipX(Deg(200f), Deg(250f));
            Check("窄射界 200–250（左上）左右翻轉 → 290–340（右上）：左上打得到的變成打不到，右上反過來",
                Aims(Deg(200f), Deg(250f), 225f) && !Aims(Deg(200f), Deg(250f), 315f) && Aims(nMin, nMax, 315f) && !Aims(nMin, nMax, 225f),
                $"{MathHelper.ToDegrees(nMin):0}–{MathHelper.ToDegrees(nMax):0}");
            var (fMin, fMax) = FieldsOfFire.FlipY(0f, Deg(360f));
            Check("全周 0–360 翻轉後不變、四面都打得到", Near(fMin, 0f, 0.001f) && Near(fMax, Deg(360f), 0.001f) && Aims(0f, Deg(360f), 45f) && Aims(0f, Deg(360f), 260f));

            // Reach and minimum range (vanilla AI range 3500 px = 35 m for every vanilla turret but the depth charge tube's 2000).
            var coil = kinds[GunKind.Coilgun];
            bool Can(GunProfile p, float min, float max, float range, float degrees, float meters, float factor = 1f) =>
                FieldsOfFire.CanAim(p, Vector2.Zero, min, max, range, Toward(degrees, meters), factor, out _);
            Check("線圈砲射程：34 公尺 → 到、36 公尺 → 不到；射程倍率 2 → 60 公尺到",
                Can(coil, top, topEnd, 3500f, 270f, 34f) && !Can(coil, top, topEnd, 3500f, 270f, 36f) && Can(coil, top, topEnd, 3500f, 270f, 60f, 2f));
            var rail = kinds[GunKind.Railgun];
            FieldsOfFire.CanAim(rail, Vector2.Zero, top, topEnd, 3500f, Toward(270f, 3f), 1f, out string close);
            Check("軌道砲：3 公尺太近（最少 5 公尺）、10 公尺可以", !Can(rail, top, topEnd, 3500f, 270f, 3f) && Can(rail, top, topEnd, 3500f, 270f, 10f), close ?? "");

            // Depth charges sink: only below, whichever way the tube points; within its 20 m.
            var depth = kinds[GunKind.DepthCharge];
            float down = Deg(90f);
            Check("深水炸彈只往下：正下方、偏 20° → 可以；偏 45°、側面、上方 → 不行；25 公尺（射程 20）→ 不行",
                Can(depth, down, down, 2000f, 90f, 15f) && Can(depth, down, down, 2000f, 110f, 15f) && !Can(depth, down, down, 2000f, 135f, 15f) &&
                !Can(depth, down, down, 2000f, 0f, 15f) && !Can(depth, down, down, 2000f, 270f, 15f) && !Can(depth, down, down, 2000f, 90f, 25f));
            Check("深水炸彈管放成朝上也只打下方（沉下去的）", Can(depth, Deg(270f), Deg(270f), 2000f, 90f, 10f) && !Can(depth, Deg(270f), Deg(270f), 2000f, 270f, 10f));
            var fixedGun = kinds[GunKind.Fixed];
            Check("固定砲（模組，0–0 朝右）：只打砲口方向 ±10°", Can(fixedGun, 0f, 0f, 3500f, 5f, 10f) && !Can(fixedGun, 0f, 0f, 3500f, 25f, 10f));
            Check("打什麼：軌道砲、深水炸彈不算掩護小又快的（爬行者 100），算大型的（錘頭鯊 400）；線圈砲兩種都算",
                !FieldsOfFire.Suits(rail, 100f, 300f) && FieldsOfFire.Suits(rail, 400f, 300f) && !FieldsOfFire.Suits(depth, 100f, 300f) &&
                FieldsOfFire.Suits(coil, 100f, 300f) && FieldsOfFire.Suits(coil, 400f, 300f));

            // Recognising the kinds: vanilla prefabs by identifier, modded ones by their data.
            foreach (var (id, kind) in new[] { ("coilgun", GunKind.Coilgun), ("doublecoilgun", GunKind.DoubleCoilgun), ("chaingun", GunKind.Chaingun),
                ("pulselaser", GunKind.PulseLaser), ("flakcannon", GunKind.Flak), ("railgun", GunKind.Railgun), ("depthchargetube", GunKind.DepthCharge) })
            {
                if (!ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab prefab)) { Log($"略過 {id}（沒有這個物品）", Color.Orange); continue; }
                var got = FieldsOfFire.Classify(prefab, new Vector2(180f, 360f));
                Check($"砲塔種類 {prefab.Name.Value}[{id}] → {kinds[kind].Name}", got == kind, got.ToString());
            }
            Check("模組砲塔：固定朝下 → 深水炸彈、固定朝右 → 固定砲、會轉的 → 其他砲塔",
                FieldsOfFire.Classify(null, new Vector2(90f, 90f)) == GunKind.DepthCharge && FieldsOfFire.Classify(null, Vector2.Zero) == GunKind.Fixed &&
                FieldsOfFire.Classify(null, new Vector2(180f, 360f)) == GunKind.Other);
            var tuned = coil.Copy();
            new FieldsOfFire.GunRule { Reach = 1.5f, Against = "large" }.Apply(tuned);
            Check("<Gun> 覆寫：reach=1.5 against=large 改到複本、預設不變；kind 名稱 flakcannon → 防空砲、亂寫的不認",
                tuned.Reach == 1.5f && !tuned.Small && tuned.Large && coil.Reach == 1f && coil.Small &&
                FieldsOfFire.TryKind("flakcannon", out var flak) && flak == GunKind.Flak && !FieldsOfFire.TryKind("laserbeam", out _) && !FieldsOfFire.TryKind("3", out _));

            // The miner: weak hostiles, the distance to its way out there.
            Check("太弱不用等：生命 80 ≤ 100 且身上有武器 → 是；沒武器、生命 150、weak=0 → 不是",
                Mining.IsWeak(80f, 100f, true) && !Mining.IsWeak(80f, 100f, false) && !Mining.IsWeak(150f, 100f, true) && !Mining.IsWeak(80f, 0f, true));
            Check("到路線的距離：中點上方 5 公尺 → 5、超過終點 3 公尺 → 3、起點終點同一點 → 直線距離",
                Near(Mining.SegmentDistance(new Vector2(500f, 500f), Vector2.Zero, new Vector2(1000f, 0f)), 500f, 0.01f) &&
                Near(Mining.SegmentDistance(new Vector2(1300f, 0f), Vector2.Zero, new Vector2(1000f, 0f)), 300f, 0.01f) &&
                Near(Mining.SegmentDistance(new Vector2(300f, 400f), Vector2.Zero, Vector2.Zero), 500f, 0.01f));
            MineWaitChecks();
        }

        private static void MineWaitChecks()
        {
            var w = new MineWait();
            var s0 = w.Check(null, 0.0, 30.0, 2);
            var s1 = w.Check("藻鬃爬行者", 0.0, 30.0, 2);
            bool waiting = w.Waiting(10.0);
            var s2 = w.Check("藻鬃爬行者", 10.0, 30.0, 2);
            var s3 = w.Check("藻鬃爬行者", 31.0, 30.0, 2);
            var s4 = w.Check("藻鬃爬行者", 62.0, 30.0, 2);
            Check("等待：沒事 → 出發；第一次 → 等並說明；等的時候 → 繼續等；第二次 → 等（不再說）；超過 2 次 → 放棄",
                s0 == MineWait.Step.Go && s1 == MineWait.Step.FirstWait && waiting && s2 == MineWait.Step.Wait && s3 == MineWait.Step.Wait && s4 == MineWait.Step.GiveUp,
                $"{s0},{s1},{s2},{s3},{s4}");
            var old = new MineWait();
            old.Check("藻鬃爬行者", 0.0, 30.0, 8);
            Check("同樣的指令又下一次：還在等 → 堅持；別的採礦範圍、等完了 → 不算",
                MineWait.Insists(old, true, 5.0) && !MineWait.Insists(old, false, 5.0) && !MineWait.Insists(old, true, 40.0) && !MineWait.Insists(null, true, 5.0));
            var insisted = new MineWait { Insist = true };
            bool told = insisted.HeadHome("藻鬃爬行者", 0.0, 30.0);
            Check("堅持之後：不再等、不因敵人回船；再下一次也還是堅持",
                insisted.Check("藻鬃爬行者", 0.0, 30.0, 8) == MineWait.Step.Go && !insisted.Waiting(1.0) && !told && double.IsNegativeInfinity(insisted.Until) &&
                MineWait.Insists(insisted, true, 100.0));
            var home = new MineWait();
            bool first = home.HeadHome("藻鬃爬行者", 0.0, 30.0);
            bool second = home.HeadHome("藻鬃爬行者", 40.0, 30.0);
            int counted = home.Count;
            home.Progress();
            Check("在外面被敵人趕回船：算一次等待、第一次才說明；採到東西 → 次數重算",
                first && !second && counted == 2 && home.Count == 0 && home.Waiting(50.0));
        }

        /// <summary>With a round: each turret's arc as used here against vanilla's own test, all around at 10 m.</summary>
        private static void CoverRoundChecks()
        {
            int guns = 0, wrong = 0;
            string first = "";
            foreach (var g in Gunnery.Guns.Where(g => g?.Item != null && !g.Item.Removed && g.Turret != null))
            {
                var limits = g.Turret.RotationLimits;
                float min = Deg(limits.X), max = Deg(limits.Y);
                if (FieldsOfFire.IsFixed(min, max)) { continue; }
                guns++;
                for (int a = 0; a < 360; a += 15)
                {
                    var target = g.Item.WorldPosition + Toward(a + 7f, 10f);
                    bool ours = FieldsOfFire.InArc(FieldsOfFire.AngleTo(g.Item.WorldPosition, target), min, max);
                    if (ours == g.Turret.IsWithinAimingRadius(target)) { continue; }
                    wrong++;
                    if (first.Length == 0) { first = $"{g.Name} {a + 7}°"; }
                }
            }
            if (guns == 0) { Log("射界：還沒有掃描到砲塔（砲塔值班要先跑過一次），略過和原版的比較", Color.Orange); return; }
            Check($"射界和原版的 IsWithinAimingRadius 一樣（{guns} 座會轉的砲塔、每 15°）", wrong == 0, wrong == 0 ? "" : $"{wrong} 個不一樣，第一個 {first}");
            Log(FieldsOfFire.Summary());
        }
    }
}
