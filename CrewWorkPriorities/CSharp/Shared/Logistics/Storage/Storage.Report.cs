using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_storage.</summary>
    internal static partial class Storage
    {
        public static string Summary()
        {
            if (!Settings.Enabled) { return "分區收納：關閉"; }
            if (mapSub == null) { return "分區收納：還沒建立（回合中第一次收東西時建立）"; }
            string current = move == null ? "" : $"｜進行中：{move.Bot?.Name} 搬 {move.Item.Name} → {Name(move.To.Zone)}";
            return $"分區收納：{ZoneCounts()}｜歸位 {moved} 次（其中送去充電/充氣 {refills}）、沒完成 {failedMoves} 次{(Settings.Reshelve ? "" : "（歸位關閉）")}{current}";
        }

        /// <summary>cwp_storage: every storage container by zone, why it's there and what's in it.</summary>
        public static string Report()
        {
            if (!Config.IsAuthority) { return "[CWP] 只有主機端能看分區（請在 server 主控台執行）"; }
            mapUntil = double.NegativeInfinity;
            EnsureMap(Timing.TotalTime);
            var sb = new StringBuilder();
            sb.AppendLine($"[CWP] 分區收納：{ZoneCounts()}（範圍 {Settings.Range / 100f:0} 公尺；歸位 {(Settings.Reshelve ? "開" : "關")}）");
            foreach (var group in boxes.Values.GroupBy(b => b.Zone).OrderBy(g => g.Key == Zone.None ? 99 : (int)g.Key))
            {
                sb.AppendLine($"== {Name(group.Key)}");
                foreach (var box in group.OrderBy(b => HullName(b.Item.CurrentHull)))
                {
                    var contents = box.Container.Inventory.AllItems.GroupBy(i => i.Name).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key).Take(8).ToList();
                    var wrong = box.Zone == Zone.None ? 0 : box.Container.Inventory.AllItems.Count(i => ZoneOf(i.Prefab) is Zone z && z != Zone.None && z != box.Zone && !Fallback(z, box.Zone));
                    sb.AppendLine($"  {box.Item.Name} @ {HullName(box.Item.CurrentHull)}{(box.Mobile ? "（可移動）" : "")}" +
                        $"{(box.Why != null ? $"｜{box.Why}" : "")}｜{(contents.Count == 0 ? "空" : string.Join("、", contents))}{(wrong > 0 ? $"｜放錯 {wrong}" : "")}");
                }
            }
            return sb.ToString();
        }
    }
}
