using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_storage: the zones, the main cabinet of each kind, how gathered the stock is, and the player's override.</summary>
    internal static partial class Storage
    {
        public static string Summary()
        {
            if (!Settings.Enabled) { return "分區收納：關閉"; }
            if (mapSub == null) { return "分區收納：還沒建立（回合中第一次收東西時建立）"; }
            string current = Running(null) == 0 ? "" : $"｜進行中：{string.Join("、", moves.Where(m => m.Bot != null).Select(m => $"{m.Bot.Name} 搬 {m.Item.Name} → {Name(m.To.Zone)}"))}";
            string homes = Settings.Homes ? $"｜{ScatterLine()}" : "（主櫃關閉：homes=false）";
            return $"分區收納：{ZoneCounts()}{homes}｜歸位 {moved} 次（其中送去充電/充氣 {refills}、集中 {gathered}）、沒完成 {failedMoves} 次{(Settings.Reshelve ? "" : "（歸位關閉）")}{current}";
        }

        /// <summary>
        /// The console command: no words, the report; "home" alone, the main cabinets; "home &lt;kind&gt; &lt;item id&gt;", the
        /// player sets one; "home &lt;kind&gt; auto", it is chosen again. (Hooked as cwp_storage with words: see the integration notes.)
        /// </summary>
        public static string Command(string args)
        {
            if (!Config.IsAuthority) { return "[CWP] 只有主機端能看分區（請在 server 主控台執行）"; }
            var parts = (args ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) { return Report(); }
            // 2.22.1 (P3): cwp_storage decon … designates the deconstruct bins (DeconBins.Command).
            if (parts[0].Equals("decon", StringComparison.OrdinalIgnoreCase)) { return DeconBins.Command(string.Join(" ", parts.Skip(1))); }
            // 2.22.7 (§3.6): cwp_storage sale … designates the sale pile (Storage.Room.cs).
            if (parts[0].Equals("sale", StringComparison.OrdinalIgnoreCase)) { return SaleCommand(string.Join(" ", parts.Skip(1))); }
            if (!parts[0].Equals("home", StringComparison.OrdinalIgnoreCase)) { return $"[CWP] 不認得 cwp_storage {args}（可用：cwp_storage、cwp_storage home、cwp_storage home <種類> <櫃子編號|auto>、cwp_storage decon、cwp_storage sale）"; }
            if (parts.Length < 3)
            {
                return HomesReport() + $"\n用法：cwp_storage home <種類> <櫃子編號>（指定主櫃）或 cwp_storage home <種類> auto（重新選）｜種類：{string.Join("、", KindIds.Select((id, i) => $"{id}={KindNames[i]}"))}";
            }
            if (!TryParseKind(parts[1], out var kind)) { return $"[CWP] 不認得種類 {parts[1]}｜種類：{string.Join("、", KindIds)}"; }
            return SetHome(kind, parts[2]);
        }

        /// <summary>cwp_storage: the main cabinets, then every storage container by zone (with its number for the override), why it's there and what's in it.</summary>
        public static string Report()
        {
            if (!Config.IsAuthority) { return "[CWP] 只有主機端能看分區（請在 server 主控台執行）"; }
            mapUntil = double.NegativeInfinity;
            EnsureMap(Timing.TotalTime);
            var sb = new StringBuilder();
            sb.AppendLine($"[CWP] 分區收納：{ZoneCounts()}（範圍 {Settings.Range / 100f:0} 公尺；歸位 {(Settings.Reshelve ? "開" : "關")}；主櫃 {(Settings.Homes ? "開" : "關")}；集中 {(Settings.Homes && Settings.Gather ? "開" : "關")}）");
            if (Settings.Homes) { sb.AppendLine(HomesReport()); }
            foreach (var group in boxes.Values.GroupBy(b => b.Zone).OrderBy(g => g.Key == Zone.None ? 99 : (int)g.Key))
            {
                sb.AppendLine($"== {Name(group.Key)}");
                foreach (var box in group.OrderBy(b => b.Place).ThenBy(b => HullName(b.Item.CurrentHull)))
                {
                    var contents = box.Container.Inventory.AllItems.GroupBy(i => i.Name).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key).Take(8).ToList();
                    var wrong = box.Zone == Zone.None ? 0 : box.Container.Inventory.AllItems.Count(i => HomeZone(i.Prefab) is Zone z && z != box.Zone && !Fallback(z, box.Zone));
                    var mains = Enum.GetValues(typeof(StoreKind)).Cast<StoreKind>().Where(k => box.Item.HasTag(HomeTag(k))).Select(KindName).ToList();
                    string works = IsRefillerKind(box.Item, false) || IsRefillerKind(box.Item, true) ? (RefillerWorks(box.Item) ? "｜會充" : "｜不會充（沒電或沒接氧氣）") : "";
                    sb.AppendLine($"  #{box.Item.ID} {box.Item.Name} @ {HullName(box.Item.CurrentHull)}{(box.Place == HomePlace.Station ? "（哨站）" : "")}{(box.Mobile ? "（貨箱）" : "")}" +
                        $"{(mains.Count > 0 ? $"｜主櫃：{string.Join("、", mains)}" : "")}{works}" +
                        $"{(box.Why != null ? $"｜{box.Why}" : "")}｜{(contents.Count == 0 ? "空" : string.Join("、", contents))}{(wrong > 0 ? $"｜放錯區 {wrong}" : "")}");
                }
            }
            return sb.ToString();
        }

        /// <summary>The share of each kind's stock that sits in its main cabinet, per place and kind (what gathering aims at).</summary>
        private static List<(HomePlace Place, StoreKind Kind, int InMain, int Total, Box Main)> Scatter()
        {
            var counts = new Dictionary<(HomePlace, StoreKind), (int InMain, int Total)>();
            foreach (var box in boxes.Values)
            {
                foreach (var item in box.Container.Inventory.AllItems)
                {
                    var key = (box.Place, KindOf(item.Prefab));
                    counts.TryGetValue(key, out var c);
                    bool inMain = box.Item.HasTag(HomeTag(key.Item2));
                    counts[key] = (c.InMain + (inMain ? 1 : 0), c.Total + 1);
                }
            }
            return counts.Select(p =>
            {
                plans.TryGetValue(p.Key, out var plan);
                var main = plan?.Main ?? boxes.Values.FirstOrDefault(b => b.Place == p.Key.Item1 && b.Item.HasTag(HomeTag(p.Key.Item2)));
                return (p.Key.Item1, p.Key.Item2, p.Value.InMain, p.Value.Total, main);
            }).OrderBy(r => r.Item1).ThenBy(r => r.Item2).ToList();
        }

        /// <summary>One line for cwp_status: the share of stored stock in its main cabinet.</summary>
        private static string ScatterLine()
        {
            var rows = Scatter();
            int total = rows.Sum(r => r.Total), inMain = rows.Sum(r => r.InMain);
            return total == 0 ? "主櫃：櫃子裡還沒有東西" : $"主櫃集中 {100 * inMain / total}%（{inMain}/{total} 件，{rows.Count(r => r.Main != null)}/{rows.Count} 種有主櫃）";
        }

        /// <summary>The main cabinet of each kind at each place and the share of that stock in it.</summary>
        private static string HomesReport()
        {
            EnsureMap(Timing.TotalTime);
            var sb = new StringBuilder();
            sb.Append($"[CWP] 主櫃（{ScatterLine()}）：");
            foreach (var row in Scatter())
            {
                string main = row.Main == null ? "還沒有主櫃（第一次有人收這類東西時選）" : $"#{row.Main.Item.ID} {Where(row.Main)}";
                sb.Append($"\n  {KindName(row.Kind)}（{HomeScope.PlaceName(row.Place)}）→ {main}｜在主櫃 {row.InMain}/{row.Total}（{(row.Total == 0 ? 0 : 100 * row.InMain / row.Total)}%）");
            }
            return sb.ToString();
        }
    }
}
