// contract 2.22.7 C0 (SPEC-2.22.7 §3.2 Storage row, §3.6, A-7.10, §4.3; the spec's "StorageRoom" is this Storage part by the
// Type.Part.cs rule); body K2. K1's ledger counts the Storage rows through RoomRows. Every 30 s (Cadence) the fixed cabinets
// of each zone at each home place (Storage.Map's boxes) are counted: empty slots against all slots (APPROX A-7.10: an empty
// slot is room for any of the zone's kinds; a part stack is not counted). A zone is full below Weights.StorageFreeShare
// (10 %). The sale pile is the container the players tag with cwp_storage sale <id> (cwpsale, saved with the container like
// cwpdecon; DeconBins.Command is the model); nothing else is ever put there and nothing is taken out of it. Console noise
// (B6): the [CWP 收納] lines print (Key) only when something changes (a zone fills or frees up, a new kind with no cabinet);
// the rest go to the journal (Detail) and are counted, with one digest line per 10 minutes. <StockFixes storage> off: no
// rows, no sale pile, 2.22.6's lines.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): free cabinet room per zone as ledger rows, the sale pile, and the quiet storage lines.</summary>
    internal static partial class Storage
    {
        /// <summary>The tag of the sale pile (saved with the container).</summary>
        internal static readonly Identifier SaleTag = "cwpsale".ToIdentifier();
        /// <summary>How often the zones' room is counted (game seconds).</summary>
        private const double RoomEvery = 30.0;
        /// <summary>How often the digest of the quiet lines prints (game seconds).</summary>
        private const double DigestEvery = 600.0;
        /// <summary>The ledger variant of each zone (no allocation per count).</summary>
        private static readonly string[] ZoneKeys = { "none", "medical", "workshop", "engineering", "bridge", "airlock", "armory", "cargo" };

        /// <summary>The last count's rows (place, zone).</summary>
        private static readonly List<StockLevel> roomRows = new List<StockLevel>();
        /// <summary>Free and total slots per (place, zone) of the count under way (reused).</summary>
        private static readonly Dictionary<(HomePlace, Zone), (int Free, int Total)> roomCount = new Dictionary<(HomePlace, Zone), (int, int)>();
        /// <summary>The zones full at the last count.</summary>
        private static readonly HashSet<(HomePlace, Zone)> fullZones = new HashSet<(HomePlace, Zone)>();
        /// <summary>The kinds already said to have no cabinet this round.</summary>
        private static readonly HashSet<ItemPrefab> homelessSaid = new HashSet<ItemPrefab>();
        /// <summary>When the room is counted next, and when the digest prints next.</summary>
        private static double roomNext, digestNext;
        /// <summary>The round's [CWP 收納] lines printed, held back (journal only), and held back since the last digest.</summary>
        private static int linesPrinted, linesQuiet, quietSinceDigest;
        /// <summary>The round's zones that filled up, and items moved to the sale pile.</summary>
        private static int zonesFilled, toSalePile;
        /// <summary>The perf slot of the room count (§11: ≤ 0.3 ms per 30 s).</summary>
        private static readonly Perf.Slot RoomPerf = Perf.Own("收納容量");

        /// <summary>The storage rows and the sale pile are on: &lt;StockFixes storage&gt; (off in a cwp_board legacy round).</summary>
        internal static bool RoomOn => Fixes.StockStorage.On;

        /// <summary>
        /// 收納容量 (&lt;StockFixes storage&gt;): one row per zone and home place, the free slots of its fixed cabinets against all of
        /// them (Basis.Known; the ledger's target is Weights.StorageFreeShare of them), into <paramref name="into"/> (cleared
        /// first); the count. The rows are the last 30 s count's (no counting here).
        /// </summary>
        internal static int RoomRows(List<StockLevel> into)
        {
            if (into == null) { return 0; }
            into.Clear();
            if (!RoomOn || !Config.IsAuthority) { return 0; }
            into.AddRange(roomRows);
            return into.Count;
        }

        /// <summary>The container item the crew piles things for sale into (RemedyKind.SalePile, D6); null: none at home, or off.</summary>
        internal static Item SalePile
        {
            get
            {
                if (!RoomOn || !Config.IsAuthority) { return null; }
                foreach (var box in boxes.Values)
                {
                    if (IsSalePile(box.Item) && HomeScope.IsHome(box.Item.Submarine)) { return box.Item; }
                }
                return null;
            }
        }

        /// <summary>The container is the designated sale pile (tag cwpsale).</summary>
        internal static bool IsSalePile(Item container) => container != null && !container.Removed && container.HasTag(SaleTag);

        /// <summary>The item lies in the sale pile (reshelving never takes it out; nothing is put there but the pile's own moves).</summary>
        internal static bool InSalePile(Item item) => RoomOn && item != null && (IsSalePile(item.Container) || (item.RootContainer is Item root && IsSalePile(root)));

        /// <summary>
        /// Every 30 s from the module's tick: the zones' room counted into rows, and a zone that filled up or freed up said once
        /// (Key). No LINQ; the dictionaries are reused.
        /// </summary>
        private static void StepRoom(double now)
        {
            if (!RoomOn || !Config.IsAuthority || !Cadence.Due(ref roomNext, now, RoomEvery)) { return; }
            long started = Perf.Begin();
            try
            {
                EnsureMap(now);
                roomCount.Clear();
                foreach (var box in boxes.Values)
                {
                    if (box.Mobile || box.Item.Removed || box.Container?.Inventory == null || IsSalePile(box.Item) || DeconBins.IsBin(box.Item)) { continue; }
                    var inv = box.Container.Inventory;
                    int free = 0;
                    for (int i = 0; i < inv.Capacity; i++)
                    {
                        if (inv.GetItemAt(i) == null) { free++; }
                    }
                    var key = (box.Place, box.Zone);
                    roomCount.TryGetValue(key, out var c);
                    roomCount[key] = (c.Free + free, c.Total + inv.Capacity);
                }
                roomRows.Clear();
                float share = Weights.Default.StorageFreeShare;
                foreach (var pair in roomCount)
                {
                    var (place, zone) = pair.Key;
                    var (free, total) = pair.Value;
                    if (total <= 0) { continue; }
                    int scope = place == HomePlace.Station && HomeScope.Station != null ? HomeScope.Station.ID : 0;
                    roomRows.Add(new StockLevel(new StockId(StockKind.Storage, scope, ZoneKeys[(int)zone]), free, total, 0f, Basis.Known, now));
                    bool full = free < share * total;
                    if (full == fullZones.Contains(pair.Key)) { continue; }
                    if (full)
                    {
                        fullZones.Add(pair.Key);
                        zonesFilled++;
                        Note($"[CWP 收納] {Name(zone)}（{HomeScope.PlaceName(place)}）滿了（剩 {100f * free / total:0}%）→ {FullRemedy()}", Color.Orange, change: true);
                    }
                    else
                    {
                        fullZones.Remove(pair.Key);
                        Note($"[CWP 收納] {Name(zone)}（{HomeScope.PlaceName(place)}）有空位了（剩 {100f * free / total:0}%）", Color.LightGreen, change: true);
                    }
                }
                if (Cadence.Due(ref digestNext, now, DigestEvery) && quietSinceDigest > 0)
                {
                    Log.Key(LogArea.Logistics, $"[CWP 收納] 近 10 分鐘 {quietSinceDigest} 行收納細節只記在日誌（cwp_log 打開物流看得到）", Color.LightGray);
                    linesPrinted++;
                    quietSinceDigest = 0;
                }
            }
            finally { Perf.End(RoomPerf, started); }
        }

        /// <summary>What a full zone's remedy is, in words: the sale pile, or the advice (§3.6 order; the station move is Harbor's).</summary>
        private static string FullRemedy()
        {
            var pile = SalePile;
            string decon = DeconBins.Bins.Count > 0 ? "、拆解箱可以放要拆的" : "";
            return pile != null
                ? $"能賣的多餘東西搬去待售櫃 #{pile.ID}（cwp_storage sale #{pile.ID}）{decon}"
                : $"建議賣掉或拆掉（cwp_storage sale <櫃子 ID> 指定待售櫃、cwp_storage decon <櫃子 ID> 指定拆解箱）";
        }

        /// <summary>
        /// A [CWP 收納] line (B6): printed when <paramref name="change"/> (something new), else the journal only and counted
        /// for the digest. &lt;StockFixes storage&gt; off: printed as in 2.22.6.
        /// </summary>
        internal static void Note(string text, Color color, bool change)
        {
            if (!RoomOn)
            {
                Log.Line(text, color);
                return;
            }
            if (change)
            {
                Log.Key(LogArea.Logistics, text, color);
                linesPrinted++;
                return;
            }
            Log.Detail(LogArea.Logistics, text, color);
            linesQuiet++;
            quietSinceDigest++;
        }

        /// <summary>A kind with no cabinet: said (printed) the first time this round, then quiet.</summary>
        private static bool NewHomeless(Item item) => homelessSaid.Count < 512 && homelessSaid.Add(item.Prefab);

        /// <summary>
        /// The round line 收納 (§10.2, the 2.22.x storage line extended): moves done and failed, full zones, sale-pile moves
        /// and the [CWP 收納] lines printed and held back. "" when nothing happened. (App prints it: integrator's line.)
        /// </summary>
        internal static string RoundLine()
        {
            if (moved == 0 && failedMoves == 0 && zonesFilled == 0 && linesPrinted == 0 && linesQuiet == 0) { return ""; }
            return $"收納：歸位 {moved}（充 {refills}、集中 {gathered}）、沒完成 {failedMoves}；滿了的區 {zonesFilled}（現在 {fullZones.Count}）、待售 {toSalePile}；" +
                $"[CWP 收納] 行數 {linesPrinted}（重複省略 {linesQuiet}）";
        }

        /// <summary>RESULT storage_full: zones full now.</summary>
        internal static int FullZones => fullZones.Count;

        /// <summary>RESULT storage_lines: [CWP 收納] lines printed this round.</summary>
        internal static int LinesPrinted => linesPrinted;

        /// <summary>Round start (Storage.Reset): the room's counts and lines start again.</summary>
        private static void ResetRoom()
        {
            roomRows.Clear();
            roomCount.Clear();
            fullZones.Clear();
            homelessSaid.Clear();
            roomNext = digestNext = 0.0;
            linesPrinted = linesQuiet = quietSinceDigest = 0;
            zonesFilled = toSalePile = 0;
        }

        /// <summary>The items in a container (the sale pile's line).</summary>
        private static int CountIn(Item container)
        {
            int n = 0;
            if (container?.OwnInventory == null) { return 0; }
            foreach (var _ in container.OwnInventory.AllItems) { n++; }
            return n;
        }

        /// <summary>
        /// cwp_storage sale [&lt;container id&gt; | off &lt;container id&gt;]: lists the sale pile, designates one, or clears one
        /// (Storage.Command hands the words after "sale" here; DeconBins.Command is the model). One pile per home place is enough.
        /// </summary>
        internal static string SaleCommand(string args)
        {
            if (!Config.IsAuthority) { return "[CWP] 只有主機端能指定待售櫃（請在 server 主控台執行）"; }
            if (!RoomOn) { return "[CWP] 待售櫃沒開（<StockFixes storage=\"false\">，或這局是 cwp_board legacy）"; }
            var parts = (args ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            EnsureMap(Timing.TotalTime);
            if (parts.Length == 0)
            {
                var pile = SalePile;
                return pile == null ? "[CWP] 還沒有待售櫃（cwp_storage sale <櫃子 ID> 指定；ID 是 cwp_storage 列出的 #數字）"
                    : $"[CWP] 待售櫃：#{pile.ID} {pile.Name} @ {HullName(pile.CurrentHull)}（{CountIn(pile)} 件）";
            }
            bool off = parts[0].Equals("off", StringComparison.OrdinalIgnoreCase);
            string idText = (off ? (parts.Length > 1 ? parts[1] : null) : parts[0])?.TrimStart('#');
            if (!int.TryParse(idText, out int id) || id <= 0 || id > ushort.MaxValue) { return "[CWP] 用法：cwp_storage sale（看）｜cwp_storage sale <櫃子 ID>｜cwp_storage sale off <櫃子 ID>（ID 是 cwp_storage 列出的 #數字）"; }
            var item = Entity.FindEntityByID((ushort)id) as Item;
            if (off)
            {
                if (item == null || !IsSalePile(item)) { return $"[CWP] #{id} 不是待售櫃"; }
                item.RemoveTag(SaleTag);
                return $"[CWP] {item.Name}（#{id}）不再是待售櫃";
            }
            if (DeconBins.WhyNotBin(item) is string why) { return $"[CWP] #{id} 不能當待售櫃：{why}"; }
            if (DeconBins.IsBin(item)) { return $"[CWP] #{id} 是拆解箱（先 cwp_storage decon off #{id}）"; }
            if (!item.HasTag(SaleTag)) { item.AddTag(SaleTag); }
            return $"[CWP] {item.Name}（#{id}）@ {HullName(item.CurrentHull)}（{HomeScope.PlaceName(HomeScope.PlaceOf(item.Submarine))}）是待售櫃了：" +
                "收納滿了的時候，帳上多出來、賣得掉的東西會搬來這裡（不會自動賣；bot 也不會從這裡拿東西）";
        }
    }
}
