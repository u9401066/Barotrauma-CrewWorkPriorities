using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The treatment beds' self-test, part 3 (after live run 133): keeping hold by vanilla's drag rules (a grip vanilla
    /// undid at once is a slip, not a drop; no grab with the patient hung in a hatch; waiting on a ladder for a patient who
    /// trails), the counters starting over for another carrier, vanilla's wall test in the sub's own coordinates, the
    /// circle through a ceiling not counting as being at the bed, and a drag to ventilation stopped only by a cardiac arrest.
    /// </summary>
    internal static partial class DevTest
    {
        private static void BedGripSelfTest(IReadOnlyList<Surgery.Station> stations)
        {
            Check("掉手的算法：抓住 0.02 秒就被原版放開是「滑掉」，抓了 2 秒才掉才算掉手（run 133 的「抓不住 5 次」是 5 個畫格）",
                !Surgery.RealDrop(0.02) && Surgery.RealDrop(2.0));
            Check($"卡在艙口：病人高 140 px、在別的房間、搬運的人不在梯子上 → 卡住；同一個房間、在梯子上、只高 30 px、在下面 80 px（躺在同一層的門另一邊）都不算（門檻 {Surgery.HangHeight:0} px）",
                Surgery.Hung(140f, false, false) && !Surgery.Hung(140f, true, false) && !Surgery.Hung(140f, false, true) && !Surgery.Hung(30f, false, false) && !Surgery.Hung(-80f, false, false));
            Check($"梯子上等病人：落後 120 px 就等、70 px 不用；已經在等時 70 px 繼續等、40 px 就走（{Surgery.LadderLag:0}／{Surgery.LadderCaughtUp:0} px，每次最多 {Surgery.LadderHoldMax:0} 秒）",
                Surgery.WaitOnLadder(120f, false) && !Surgery.WaitOnLadder(70f, false) && Surgery.WaitOnLadder(70f, true) && !Surgery.WaitOnLadder(40f, true));
            Check("在梯子上抓病人：差 70 px 才抓，差 140 px（還卡在上面的艙口）先爬上去（從梯子底下抓，往病床的路會馬上下梯子）",
                Surgery.GrabOnLadder(70f) && !Surgery.GrabOnLadder(140f));
            var bots = ManagedBots().Where(c => !c.IsDead).ToList();
            if (bots.Count >= 2)
            {
                var job = new Surgery.Job();
                Surgery.CountFor(job, bots[0]);
                (job.LostGrips, job.Slips, job.Hangs, job.GoToFailures) = (4, 3, 1, 2);
                Surgery.CountFor(job, bots[0]);
                bool kept = job.LostGrips == 4 && job.Slips == 3 && job.Hangs == 1 && job.GoToFailures == 2;
                Surgery.CountFor(job, bots[1]);
                bool fresh = job.LostGrips == 0 && job.Slips == 0 && job.Hangs == 0 && job.GoToFailures == 0;
                Check("換人拖：掉手、滑掉、卡艙口、走不到都從零算；同一個人的急救重新加回拖運：照舊累計（run 133：接手的醫官帶著幫手的 4 次掉手）", kept && fresh,
                    $"同一人 {(kept ? "保留" : "被清掉")}、換人 {(fresh ? "歸零" : "沒歸零")}");
            }
            else { Log("略過「換人拖計數歸零」：要兩個 bot", Color.Orange); }
            if (stations.Count == 0) { Log("略過病床的牆壁與範圍檢查：船上沒有病床", Color.Orange); return; }
            var s = stations[0];
            var at = s.Spot.SimPosition;
            var toCentre = s.Item.SimPosition - at;
            var side = at + (toCentre.LengthSquared() > 0.0001f ? Vector2.Normalize(toCentre) : Vector2.UnitX) * 0.3f;
            bool open = Surgery.Clear(at, side), floor = !Surgery.Clear(at, at - new Vector2(0f, 30f));
            Check("原版拖人的牆壁測試（Surgery.Clear，用船內座標）：病床停靠點往床 30 px 沒有擋，往下 30 公尺穿過船底有擋", open && floor,
                $"往床 {(open ? "沒擋" : "擋住")}、往下 {(floor ? "擋住" : "沒擋")}");
            var centre = Surgery.Centre(s);
            var other = Hull.HullList.Where(h => h.Submarine == s.Hull.Submarine && !Surgery.SameRoom(h, s))
                .Select(h => (h, at: Inside(h, centre))).Where(x => Vector2.Distance(x.at, centre) < s.Range * 0.95f)
                .OrderBy(x => Vector2.Distance(x.at, centre)).FirstOrDefault();
            if (other.h == null) { Log($"略過「隔著天花板不算在病床旁」：{s.Item.Name} 的範圍沒有伸進別的房間", Color.Orange); return; }
            Check($"隔著天花板或牆不算在病床旁：{Storage.HullName(other.h)} 離床 {Vector2.Distance(other.at, centre):0} px（範圍 {s.Range:0}）不算，床的房間裡的停靠點算" +
                "（run 133：樓上 196 px 的病人被當成「已在範圍內」，20 秒沒人送）",
                !Surgery.CoversAt(other.h, other.at) && Surgery.CoversAt(s.Hull, s.Spot.WorldPosition));
        }

        /// <summary>The point of a hull (5 px inside its walls) nearest to <paramref name="to"/>.</summary>
        private static Vector2 Inside(Hull h, Vector2 to)
        {
            var r = h.WorldRect;
            return new Vector2(MathHelper.Clamp(to.X, r.X + 5f, Math.Max(r.X + 5f, r.Right - 5f)), MathHelper.Clamp(to.Y, r.Y - r.Height + 5f, Math.Max(r.Y - r.Height + 5f, r.Y - 5f)));
        }

        /// <summary>
        /// On the downed self-test bot: a drag to the bed's ventilation goes on with hypoxemia 60 (run 133 stopped one at 38;
        /// the bed brings it down) and stops for a cardiac arrest (ventilation can't help then); with the oxygen still up it
        /// doesn't wait for a bag.
        /// </summary>
        private static void BedAirwayChecks(Character p, Dictionary<Affliction, float> t, IReadOnlyList<Surgery.Station> stations)
        {
            var s = stations.FirstOrDefault(x => x.Ventilates);
            if (s == null || Afflict(p, "respiratoryarrest", 100f, t) == null) { Log("略過通氣拖運的檢查：沒有會通氣的病床或沒有呼吸停止", Color.Orange); return; }
            try
            {
                Surgery.DecideNow();
                var need = Surgery.NeedOf(p, null, true, false);
                if (need?.Ventilation != true) { Log($"略過通氣拖運的檢查：{p.Name} 沒有通氣的需要（{need?.Why ?? "沒有"}）", Color.Orange); return; }
                var job = new Surgery.Job { Patient = p, Station = s, Need = need };
                Afflict(p, "hypoxemia", 60f, t);
                bool goesOn = !Surgery.Worsened(job, null, out string atHypoxemia);
                Afflict(p, "cardiacarrest", 50f, t);
                bool stops = Surgery.Worsened(job, null, out string atArrest);
                Check("拖去通氣的路上：hypoxemia 60 照樣拖（到床邊才會降），出現心跳停止才放下（通氣沒用了）", goesOn && stops,
                    $"hypoxemia 60：{atHypoxemia ?? "繼續"}；心跳停止：{atArrest ?? "繼續"}");
                Afflict(p, "cardiacarrest", 0f, t);
                Afflict(p, "hypoxemia", 0f, t);
                var medic = ManagedBots().FirstOrDefault(c => c != p && WorldState.IsCaregiver(c) && !c.IsIncapacitated && !c.IsDead);
                if (medic == null || p.Oxygen < Surgery.AirwayBelow) { Log($"略過「氧氣還夠就不先通氣」：{(medic == null ? "沒有醫官" : $"{p.Name} 的氧氣只有 {p.Oxygen:0}")}", Color.Orange); }
                else
                {
                    Check($"呼吸停止、氧氣還在 {Surgery.AirwayBelow:0} 以上：不先就地通氣，直接送", !Surgery.AirwayFirst(p, medic),
                        $"氧氣 {p.Oxygen:0}、{medic.Name} 身上有通氣器材：{Surgery.AirwayAtHand(p, medic)}");
                }
            }
            finally
            {
                Afflict(p, "respiratoryarrest", 0f, t);
                Surgery.DecideNow();
            }
        }
    }
}
