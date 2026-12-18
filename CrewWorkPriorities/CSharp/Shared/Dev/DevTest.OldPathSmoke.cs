// 2.22.4 (K4, SPEC-2.22.4 §10.3). Called by LiveCheck's group "損管舊路徑" (DevTest.LiveCheck.cs, integrator). Smoke and edge
// checks on this round's real state, read-only, only failures print; no logic mirrored from the code under test.
using System;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "損管舊路徑" (2.22.4, K4).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// The group "損管舊路徑" (§10.3): with the damage board deciding, every live DamageDuty lease is one of its offers; the
        /// meter's round line and RESULT field read; &lt;Dispatch enabled&gt; retired and absent from the settings schema; no
        /// 2.17.1 Legacy rank left; while the post stakes decide (Combat), every live Gun and Helm offer published since they
        /// started states a Ship stake with a clock.
        /// </summary>
        private static void OldPathSmoke()
        {
            if (Dispatch.BoardDecides)
            {
                int own = 0, live = 0;
                foreach (var lease in Leases.Table)
                {
                    if (lease.Kind != WorkKind.DamageDuty || !lease.Live) { continue; }
                    live++;
                    if (!Dispatch.IsBoardOffer(lease.Key)) { own++; }
                }
                Check("損管舊路徑：工作板決定損管時，每張損管租約都是工作板發的", own == 0, $"{own}/{live} 張不是");
            }
            string line = OldPathMeter.RoundLine(), fields = OldPathMeter.ResultFields();
            Check("損管舊路徑：計數的回合行讀得到", !Config.IsAuthority || line.StartsWith("損管舊路徑：", StringComparison.Ordinal), line);
            Check("損管舊路徑：RESULT 欄位是 ASCII 的 oldpath=", fields.StartsWith(" oldpath=", StringComparison.Ordinal) && IsAscii(fields), fields);
            Check("損管舊路徑：<Dispatch enabled> 已退休、設定表裡沒有", SectionReader.IsRetired("Dispatch", "enabled") && Schema.Find("Dispatch", "enabled") == null);
            Check("損管舊路徑：2.17.1 的據點排序（Dispatch.Legacy）已刪除",
                typeof(Dispatch).GetMethod("Legacy", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static) == null);
            double since = Gunnery.PostStakesSince;
            if (!Gunnery.PostStakesOn || double.IsNaN(since)) { return; }
            foreach (var entry in WorkFeed.Live())
            {
                var o = entry.Offer;
                // Published before the stakes started (a Gun offer lives two updates): not judged.
                // 2.22.4 recheck (r2b-1): the second gunner (Gun sub 1) is a standby hand and stays Rest.
                if ((o.Key.Kind != WorkKind.Gun && o.Key.Kind != WorkKind.Helm) || (o.Key.Kind == WorkKind.Gun && o.Key.Sub != 0) || entry.LastHeard <= since) { continue; }
                Check($"戰鬥崗位份量：{o.Label} 在全船層、有時鐘", o.Stake.Explicit && o.Stake.Layer == Layer.Ship && o.HasClock,
                    $"{o.Stake.Layer}、{(o.HasClock ? $"{o.Clock:0} 秒" : "沒時鐘")}");
            }
        }

        /// <summary>Every character of <paramref name="text"/> is 7-bit ASCII.</summary>
        private static bool IsAscii(string text)
        {
            foreach (char ch in text)
            {
                if (ch > '\u007f') { return false; }
            }
            return true;
        }
    }
}
