using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.5's 無效治療 (Efficacy): the margin, the verdict on one application in the cases the
    /// feature was built for (a bandage on bleeding 30, a painkiller that works through a state, an antibiotic that only
    /// slows an infection, another mod's item that Neurotrauma undoes within 2 s, what can't be judged), the settle time,
    /// the counting rule, the overlap that keeps two items from being judged, the rank of another mod's item and the kinds
    /// of origin; with Neurotrauma also that its own items are never foreign. All pure but the last.
    /// </summary>
    internal static partial class DevTest
    {
        private static void EfficacyChecks()
        {
            var worked = Efficacy.Outcome.Worked;
            var failed = Efficacy.Outcome.Failed;
            var unknown = Efficacy.Outcome.Unknown;
            Check("無效治療：要降多少（30 → 1.5、10 → 1、100 → 5）",
                Efficacy.Margin(30f) == 1.5f && Efficacy.Margin(10f) == 1f && Efficacy.Margin(100f) == 5f, $"{Efficacy.Margin(30f)}、{Efficacy.Margin(10f)}、{Efficacy.Margin(100f)}");

            // A bandage on bleeding 30 (Neurotrauma: -18 at once, then -0.5 a second while bandaged): 8 s later 8.
            Check("無效治療：出血 30 上繃帶，8 秒後 8（剛受傷、趨勢不知道）→ 有效",
                Efficacy.Worked(30f, 8f, float.NaN, 8.0, 1.5f, false) && Efficacy.Judge(30f, 8f, float.NaN, 8.0, 1.5f, false, true, true) == worked);
            Check("無效治療：技能不夠的繃帶（-12，8 秒後 14）也算有效；出現 bandaged 也算",
                Efficacy.Judge(30f, 14f, float.NaN, 8.0, 1.5f, false, true, true) == worked && Efficacy.Judge(30f, 30f, float.NaN, 8.0, 1.5f, true, true, true) == worked);

            // A painkiller (a temporary measure: only a state). Traumatic shock 35 falls 0.5 a second by itself.
            Check("無效治療：止痛藥（暫時處置）出現 analgesia → 有效，休克照自然速度退也一樣",
                Efficacy.Judge(35f, 31f, -0.5f, 8.0, 1.75f, true, false, true) == worked);
            Check("無效治療：止痛藥沒出現 analgesia、休克只照自然速度退 → 沒效；它的狀態沒得看 → 無法判斷",
                Efficacy.Judge(35f, 31f, -0.5f, 8.0, 1.75f, false, false, true) == failed && Efficacy.Judge(35f, 31f, -0.5f, 8.0, 1.75f, false, false, false) == unknown);
            Check("無效治療：暫時處置沒出現狀態，但降得比自然多（31 → 25）→ 有效", Efficacy.Judge(35f, 25f, -0.5f, 8.0, 1.75f, false, false, true) == worked);

            // An antibiotic on an abdominal infection 10 growing 0.1 a second: 8 s later it would be 10.8.
            Check("無效治療：腹腔感染每秒 +0.1，用了抗生素 8 秒後 10.4（長得慢了一半）→ 有效（要少長 0.32）",
                Efficacy.Worked(10f, 10.4f, 0.1f, 8.0, 1f, false) && Efficacy.Judge(10f, 10.4f, 0.1f, 8.0, 1f, false, true, true) == worked);
            Check("無效治療：照樣長到 10.8、也沒有 afantibiotics → 沒效；有 afantibiotics → 有效",
                Efficacy.Judge(10f, 10.8f, 0.1f, 8.0, 1f, false, true, true) == failed && Efficacy.Judge(10f, 10.8f, 0.1f, 8.0, 1f, true, true, true) == worked);
            Check("無效治療：長得快的（每秒 +0.4，自然會到 13.2）要少長 1：12 → 有效、12.5 → 沒效",
                Efficacy.Worked(10f, 12f, 0.4f, 8.0, 1f, false) && !Efficacy.Worked(10f, 12.5f, 0.4f, 8.0, 1f, false));

            // Another mod's item lowers 50 to 30; Neurotrauma works it out again from its own state within 2 s.
            Check("無效治療：別的模組的物品降了，Neurotrauma 2 秒內算回 50，8 秒後還是 50 → 沒效",
                Efficacy.Judge(50f, 50f, 0f, 8.0, 2.5f, false, true, false) == failed);
            Check("無效治療：降到 30 又被 Neurotrauma 算回 50 → 不算又受傷（沒超過給藥前的 50）；超過到 53 → 算又受傷",
                !Efficacy.NewHit(50f, 30f, 50f) && Efficacy.NewHit(50f, 30f, 53f) && Efficacy.NewHit(10f, 10f, 12f) && !Efficacy.NewHit(10f, 10f, 11f));
            Check("無效治療：每 2 秒重給一次，判斷時剛好降到 30、重給前是 50 → 以 50 判斷 → 沒效；沒有重給 → 照取樣",
                Efficacy.WithRepeats(30f, 50f) == 50f && Efficacy.Judge(50f, Efficacy.WithRepeats(30f, 50f), 0f, 8.0, 2.5f, false, true, false) == failed &&
                Efficacy.WithRepeats(30f, float.NaN) == 30f);
            Check("無效治療：真的有效的繃帶（出血 60 → 36 → 重給 → 12）→ 以 36 判斷還是有效",
                Efficacy.Judge(60f, Efficacy.WithRepeats(12f, 36f), -0.1f, 8.0, 3f, false, true, false) == worked);
            Check("無效治療：會自己退的（每秒 -0.25）只照自然退到 48 → 沒效（沒有比自然多降）",
                Efficacy.Judge(50f, 48f, -0.25f, 8.0, 2.5f, false, true, false) == failed);

            // What can't be judged.
            Check("無效治療：本來就會自己退光（3，每秒 -0.5）→ 無法判斷", Efficacy.Judge(3f, 0f, -0.5f, 8.0, 1f, false, true, false) == unknown);
            Check("無效治療：趨勢不知道又上升（10 → 14）→ 無法判斷；不知道但沒動（10 → 10.5）→ 沒效",
                Efficacy.Judge(10f, 14f, float.NaN, 8.0, 1f, false, true, false) == unknown && Efficacy.Judge(10f, 10.5f, float.NaN, 8.0, 1f, false, true, false) == failed);
            Check("無效治療：太少看不出降（0.8）→ 無法判斷", Efficacy.Judge(0.8f, 0.8f, 0f, 8.0, 1f, false, true, false) == unknown);

            // The settle time.
            Check("無效治療：等多久（設定 8：沒有持續效果 8、持續 10 秒 12、持續 60 秒最多 30；設定 20 → 20）",
                Efficacy.SettleFor(8f, 0f) == 8f && Efficacy.SettleFor(8f, 10f) == 12f && Efficacy.SettleFor(8f, 60f) == 30f && Efficacy.SettleFor(20f, 0f) == 20f,
                $"{Efficacy.SettleFor(8f, 0f)}、{Efficacy.SettleFor(8f, 10f)}、{Efficacy.SettleFor(8f, 60f)}、{Efficacy.SettleFor(20f, 0f)}");

            // Counting: two failures at two different times, never a success.
            int failures = 0;
            double last = double.NegativeInfinity;
            foreach (double at in new[] { 0.0, 1.0, 20.0 })
            {
                if (!Efficacy.CountsAsNew(last, at)) { continue; }
                failures++;
                last = at;
            }
            Check("無效治療：0 秒、1 秒（同一刻，兩個醫官）、20 秒沒降 → 算 2 次，停用；有效過一次就永遠不停用；1 次不停用",
                failures == 2 && Efficacy.Ineffective(failures, false) && !Efficacy.Ineffective(failures, true) && !Efficacy.Ineffective(1, false), $"算了 {failures} 次");
            Check("無效治療：8 秒的等待裡又給了別的物品 → 兩個都不判斷（0–8 秒：5 秒、8 秒算重疊，9 秒不算）",
                Efficacy.Overlaps(0.0, 8.0, 5.0) && Efficacy.Overlaps(0.0, 8.0, 8.0) && !Efficacy.Overlaps(0.0, 8.0, 9.0));

            // Another mod's item ranks below a proven one.
            float scale = Efficacy.ForeignScale(2f, 100f, 30f, 0.6f);
            Check("相容：其他模組的物品宣告 100、已知的物品得分 30 → 縮到 0.09（得分 18 = 30 × 0.6）",
                System.Math.Abs(scale - 0.09f) < 0.0001f && System.Math.Abs(2f * scale * 100f - 18f) < 0.001f, $"{scale:0.####}");
            Check("相容：本來就比已知的低（5 對 30）→ 只乘 0.6；旁邊沒有已知的 → 0.6（呼叫的地方這時不縮）",
                Efficacy.ForeignScale(0.5f, 10f, 30f, 0.6f) == 0.6f && Efficacy.ForeignScale(2f, 100f, 0f, 0.6f) == 0.6f);
            Check("相容：來源的判斷（medical.xml 優先、再來 Neurotrauma、再來其他模組宣告別人的病症、都不是 → 其他）",
                Efficacy.Classify(true, true, true) == Efficacy.Origin.Table && Efficacy.Classify(false, true, true) == Efficacy.Origin.Native &&
                Efficacy.Classify(false, false, true) == Efficacy.Origin.Foreign && Efficacy.Classify(false, false, false) == Efficacy.Origin.Other);

            if (!NtBridge.Present) { Log("略過 Neurotrauma 物品的來源（沒有 Neurotrauma）"); return; }
            var ntForeign = ItemPrefab.Prefabs.Where(p => NtBridge.ItemMod(p.Identifier.Value) != null && Efficacy.OriginOf(p.Identifier) == Efficacy.Origin.Foreign)
                .Select(p => p.Identifier.Value).ToList();
            Check("相容：Neurotrauma 有程式的物品都不算其他模組的", ntForeign.Count == 0, string.Join("、", ntForeign.Take(8)));
            Check("相容：Neurotrauma 的繃帶算 medical.xml（有 <Produce>）", Efficacy.OriginOf("antibleeding1".ToIdentifier()) == Efficacy.Origin.Table,
                $"{Efficacy.OriginOf("antibleeding1".ToIdentifier())}");
        }
    }
}
