// 2.22.7 K1 (SPEC-2.22.7 §3.2): each gap's first remedy that is possible now, through its owner (never two owners: a remedy
// whose owner is switched off falls through to the next one, never a job of the ledger in the owner's place), and the need
// raised every second while the gap is open (Respond). Needs read by Empties (Refill, Recycle) through Needs().
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The ledger's remedy choice and its needs.</summary>
    internal static partial class StockLedger
    {
        /// <summary>
        /// From the ship picture (once a second): every open gap is a need with its remedies from the first possible one on (§3.2);
        /// the same key every second. Recorded in every mode; work comes of it only in a calm one.
        /// </summary>
        internal static void Respond(double now)
        {
            if (!On) { return; }
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i].Missing > 0) { ShipLedger.Need(order[i].Need); }
            }
        }

        /// <summary>A row's first possible remedy (in StockRules' order) and why, then its need.</summary>
        private static void Decide(Row row, double now)
        {
            if (row.Missing <= 0)
            {
                row.First = RemedyKind.None;
                row.Why = "";
                row.OpenSince = double.NaN;
                return;
            }
            if (double.IsNaN(row.OpenSince)) { row.OpenSince = now; }
            row.First = RemedyKind.None;
            row.Why = "列出的補救方式現在都做不到";
            for (int i = 0; i < row.Remedies.Count; i++)
            {
                string why = Possible(row, row.Remedies[i], now);
                if (why == null) { continue; }
                row.First = row.Remedies[i];
                row.Why = why;
                break;
            }
            if (row.First == RemedyKind.None && row.Id.Kind == StockKind.Medicine) { row.Why = "醫護做得出，照 2.22.6 自己做"; }
            BuildNeed(row);
        }

        /// <summary>
        /// Why <paramref name="kind"/> can close the row's gap now, through its owner (null: not now, or its owner is off):
        /// Move (docked at home StockTargets' moves and draws, else the ledger's own moves of loose units), Refill (Empties: an
        /// empty unit and a working refiller with room), Recycle (Empties through Fabrication: an empty tank, the recipe's other
        /// ingredients, an idle fabricator and someone who can run it), Craft (D5: StockTargets docked, the ledger's plan at sea,
        /// &lt;HomeFixes craft&gt;), Load (AmmoStock), DeconBin (the bin holds something), SalePile (a designated pile, in port),
        /// Charge (2.22.8 K3: PowerFeed published a battery charge job this second: &lt;ShipFixes powerfeed&gt; on, reactor headroom,
        /// no overload), Advise and Announce (always). Salvage is never chosen here: the salvage publisher prices its finds by GapLives (S4).
        /// </summary>
        private static string Possible(Row row, RemedyKind kind, double now)
        {
            var r = row.Count;
            switch (kind)
            {
                case RemedyKind.Move: return MoveWhy(row, now);
                case RemedyKind.Refill:
                    if (r == null || r.Empty <= 0 || !Empties.Settings.Enabled) { return null; }
                    var shelf = StockTargets.RefillerFor(r);
                    return shelf == null ? null : $"空的 {r.Empty} 個，{shelf.Name} 有位子";
                case RemedyKind.Recycle:
                    return r == null || r.Empty <= 0 || !Empties.Settings.Enabled ? null : StockTargets.RecyclePossible(r, now);
                case RemedyKind.Craft: return CraftWhy(row);
                case RemedyKind.Load: return row.Id.Kind == StockKind.TurretAmmo && AmmoStock.Settings.Enabled ? "砲彈庫存去裝" : null;
                case RemedyKind.Charge: return row.Id.Kind == StockKind.Battery && PowerFeed.On && PowerFeed.ChargeJobs > 0 ? $"充電工作 {PowerFeed.ChargeJobs} 個" : null;
                case RemedyKind.DeconBin: return DeconBins.Waiting > 0 ? $"拆解箱有 {DeconBins.Waiting} 件" : null;
                // 2.22.7 review (ledger-1): only with a surplus item the pile may take and the pile's moves running.
                case RemedyKind.SalePile:
                    return Storage.SalesRun && InPort && Storage.SalePile != null && Storage.SaleCandidate(row.Id, now) != null ? "多的放到待售櫃" : null;
                case RemedyKind.Advise:
                    // 2.22.7 review (ledger-9): a medicine the medic makes aboard is not advised (MedicalCrafting stays its owner).
                    if (row.Id.Kind == StockKind.Medicine) { return row.Id.Variant != null && MedicalCrafting.MakesAboard(row.Id.Variant.ToIdentifier()) ? null : "醫護做不出：建議購買"; }
                    // 2.22.7 review (ledger-2): free cabinet room is not bought (the storage line says what to do).
                    // 2.22.10.2 K5: a surgical report row (implants) is advice only, made or not.
                    return row.Id.Kind == StockKind.Storage ? null : SurgicalReport(row) ? "手術耗材（只報告）：建議購買" : "船上補不到也做不出：建議購買";
                case RemedyKind.Announce:
                    return row.Id.Kind == StockKind.Battery ? "充電工作做不了（反應爐沒有餘量、過載、玩家剛動過，或 powerfeed 關）"
                        : row.Id.Kind == StockKind.Blood ? "血庫自己抽血（整備清單會說缺多少）"
                        : row.Id.Kind == StockKind.Storage ? "收納滿了：賣掉或拆掉多的（見 [CWP 收納]）" : "沒有人能補";
                default: return null;
            }
        }

        /// <summary>
        /// A move closes the gap: a storage zone's surplus to the station (docked at home, &lt;HomeFixes surplus&gt;); the station's
        /// row from the sub's spares (StockTargets, docked at home); a sub row's loose units (the ledger's jobs, or StockTargets'
        /// docked at home) and, docked at home, the station's spares above its reserve.
        /// </summary>
        private static string MoveWhy(Row row, double now)
        {
            if (row.Id.Kind == StockKind.Storage) { return Covered ? "在家把多的搬去哨站" : null; }
            var r = row.Count;
            if (r == null) { return null; }
            if (row.Side == HomeSide.Station) { return Covered && r.Gap.Drawable > 0 ? $"船上多的 {r.Gap.Drawable} 個帶去哨站" : null; }
            int draw = Covered ? r.Gap.Drawable : 0;
            int kept = 0, full = 0;
            int loose = Covered ? r.Loose.Count : FreeLoose(row, now, out kept, out full);
            if (!Covered && BoardJobs.On && loose + draw <= 0 && kept > 0)
            {
                // 2.22.10.2 recheck 3 (r3a-1): the only loose units are kept (an operation, a hand-over): moved after it, not bought or made.
                return $"散落 {kept}（開刀或交接要用，之後再收）";
            }
            // 2.23.1: aboard, but no cabinet has room for them: said as that (more of them would find no place either).
            if (!Covered && BoardJobs.On && loose + draw <= 0 && full > 0) { return $"散落 {full}，{NoRoomWords}"; }
            if (loose + draw <= 0 || (!Covered && !BoardJobs.On)) { return null; }
            return draw > 0 ? $"散落 {loose}、哨站可拿 {draw}" : $"散落 {loose}";
        }

        /// <summary>
        /// The row's loose units the ledger may move now (<see cref="Free"/>); <paramref name="kept"/>: the others FloorSweep.Kept
        /// holds; <paramref name="full"/>: those no cabinet has room for (Storage.KnownNoPlace).
        /// </summary>
        private static int FreeLoose(Row row, double now, out int kept, out int full)
        {
            int n = 0;
            kept = full = 0;
            foreach (var item in row.Count.Loose)
            {
                if (Free(row, item, now)) { n++; }
                else if (FloorSweep.Kept(item)) { kept++; }
                else if (NoPlaceFor(item, now)) { full++; }
            }
            return n;
        }

        /// <summary>
        /// A craft closes the gap (D5, D-7.4: &lt;HomeFixes craft&gt;): docked at home StockTargets plans and publishes it (the target
        /// makes a usable unit); elsewhere the ledger's plan has a batch (materials aboard, the life reserve and the kit kept).
        /// </summary>
        private static string CraftWhy(Row row)
        {
            var r = row.Count;
            if (r == null || row.Side != HomeSide.Sub || !r.Target.Craft || !Fixes.HomeCraft.On) { return null; }
            // 2.22.7 review (ledger-10): docked at home only while the last plan found a batch (or none was made yet).
            if (Covered) { return StockTargets.MakesUsable(r.Target) && (!row.PlanKnown || row.PlanCraftable) ? "在家照計畫做" : null; }
            if (!PlansAtSea || !BoardJobs.On || r.Plan == null || !r.Plan.Ok || r.Gap.Craftable <= 0) { return null; }
            return $"材料夠做 {r.Gap.Craftable}";
        }

        /// <summary>
        /// The row's need: its key (the stock), the countdown (have at the use rate; +infinity while nothing is used), the remedies
        /// from the first possible one on (the array is rebuilt only when that changes) and the label.
        /// </summary>
        private static void BuildNeed(Row row)
        {
            // 2.22.7 K1 merge (NOTES-K2 §3): a Refill or Recycle remedy names one empty unit (EmptySample's entity id), so Empties
            // wants that item at once; none named: Empties only brings its routine's next round forward.
            int target = row.First is RemedyKind.Refill or RemedyKind.Recycle && row.Count?.EmptySample is Item sample && !sample.Removed ? sample.ID : 0;
            // 2.22.7 review (ledger-1): a sale-pile remedy names one surplus item of the full zone (Storage.FindSales moves it).
            if (row.First == RemedyKind.SalePile) { target = Storage.SaleCandidate(row.Id, GameClock.Now)?.ID ?? 0; }
            if (row.WaysFirst != row.First || row.Ways.Length == 0 || row.WaysTarget != target)
            {
                row.Ways = WaysFrom(row.Remedies, row.First, target);
                row.WaysFirst = row.First;
                row.WaysTarget = target;
            }
            float clock = StockMath.Clock(row.Have, -row.Rate / 3600f);
            // 2.22.7 merge (NOTES-K2 §3): a life-critical row's need is of class Life, so Empties offers its refill as ship work.
            var cls = row.Life ? WorkClass.Life : WorkClass.Upkeep;
            var driver = new Countdown(row.Id, clock, cls, row.Rate > 0f ? Basis.Estimated : Basis.Known, $"{row.Label} {row.Have:0}/{row.Want}");
            float fastest = row.Ways.Length > 0 ? row.Ways[0].Effort : 0f;
            row.Need = new Need(new NeedKey(row.Id), driver, row.Ways, StockMath.Deadline(clock, fastest), $"{row.Label} 缺 {row.Missing}{row.Unit}", source: "後勤");
        }

        /// <summary>
        /// The remedies from <paramref name="first"/> on (all of them when none is possible), each one unit and its time; the first
        /// one names <paramref name="target"/> (an entity id, 0: none).
        /// </summary>
        private static Remedy[] WaysFrom(IReadOnlyList<RemedyKind> remedies, RemedyKind first, int target)
        {
            int start = 0;
            for (int i = 0; i < remedies.Count; i++)
            {
                if (remedies[i] == first) { start = i; break; }
            }
            var ways = new Remedy[Math.Max(0, remedies.Count - start)];
            for (int i = start; i < remedies.Count; i++)
            {
                var kind = remedies[i];
                float seconds = kind switch
                {
                    RemedyKind.Refill => 100f,
                    RemedyKind.Recycle => 65f,
                    RemedyKind.Craft => 120f,
                    RemedyKind.Advise or RemedyKind.Announce or RemedyKind.Salvage => 0f,
                    _ => 60f,
                };
                ways[i - start] = new Remedy(kind, i == start ? target : 0, 1f, seconds);
            }
            return ways;
        }
    }
}
