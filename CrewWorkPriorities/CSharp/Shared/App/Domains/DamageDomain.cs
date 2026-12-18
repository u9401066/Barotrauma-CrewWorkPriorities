using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 損管 (breaches, flooding, fire, 2.22 design §2 row 2), a 2.22.0 adapter: it only reads. Detect copies the flood, buoyancy
    /// and crush clocks into the ledger (P2's writers); the other cells state what 2.21.3 has, except Respond, which names
    /// P4's ballast fix (A1) while &lt;ShipFixes ballastsinking&gt; is on.
    /// </summary>
    internal sealed class DamageDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "損管";

        /// <summary>2.22.8 (C0, SPEC-2.22.8 §3.10): doors and hatches (DoorGate; CWP120 checks the write points).</summary>
        public override ShipWrites Writes => ShipWrites.Doors;

        /// <summary>準備: battle doors shut only in a fight outside (BattleDoors); brackets refilled in peace (Extinguishers); welding fuel only listed (Readiness).</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("水密門只在和船外敵人打時關（戰備水密門）；滅火器平時補架，焊料缺了只在整備清單報", 0);

        /// <summary>
        /// 察覺: each pool's flood clock, the buoyancy and crush clocks into the ledger (P2's writers); partial (design §2 ◐†):
        /// the upkeep round doesn't walk again after a hit, and a clue nobody looked at for 120 s is dropped.
        /// 2.22.5 (K4, &lt;IncidentFixes survey&gt;): clues are board jobs kept for cluehorizon, and the recovery's survey asks the
        /// upkeep round to see the hit rooms first.
        /// </summary>
        public override Stage Detect(DetectContext c) =>
            Fixes.IncidentSurvey.On
                ? Stage.Partial("時鐘都進帳本；線索經工作板派人查看、保留到查看期限（cluehorizon）才過期；事故後收尾請保養巡檢先巡被打到的房間（2.22.5）",
                    DamageControl.LedgerFlood(c) + DamageControl.LedgerHull(c))
                : Stage.Partial("時鐘都進帳本；被撞之後保養巡檢不加巡，線索 120 秒沒人看就丟", DamageControl.LedgerFlood(c) + DamageControl.LedgerHull(c));

        /// <summary>
        /// 應對: the dispatch, the seal guard and the fire teams decide; the board only sees their offers (WorkOffer.Advisory).
        /// With &lt;ShipFixes ballastsinking&gt; (2.22.0 A1) a sinking, too-heavy sub no longer defers its ballast breaches
        /// (SealGuard.Sinking); with it off, the 2.21.3 note (buoyancy-only breaches wait, atRisk from HullClock). Counts the
        /// damage-control duties, fire teams and door jobs held.
        /// </summary>
        public override Stage Respond(RespondContext c)
        {
            int held = DomainCount.Held(WorkKind.DamageDuty, WorkKind.FireTeam, WorkKind.DoorJob);
            return Fixes.BallastSinking.On
                ? Stage.Partial("照時鐘派人封洞、抽水、供電、修裝置；已過重下沉時壓載艙破洞照補（2.22.0）；撤離和關門保乾區 2.22.1", held)
                : Stage.Partial("損管派工、補洞安全、消防自己決定，工作板只看不派；船已過重下沉時，只影響浮力的壓載艙破洞照樣延後", held);
        }

        /// <summary>
        /// 善後: 2.22.5 (K4, &lt;IncidentFixes recovery&gt;): a checklist per breach and fire (doors, survey, suits, extinguishers;
        /// welders, tanks and power reported), counted here as the lists still open; completed, overdue and the item most
        /// often stuck are in the 收尾 round line (a note is a literal, CWP200). 2.22.8: the power item acts through the
        /// reactor's owner and PowerFeed's charge jobs; with reactorowner and powerfeed both off it only reports. Off: 2.22.4's cell.
        /// </summary>
        public override Stage Recover(RecoverContext c) =>
            Fixes.IncidentRecovery.On
                ? (ReactorOwner.On || PowerFeed.On
                    ? Stage.Partial("破洞和火災各有收尾清單（門、巡查、潛水衣、滅火器；焊槍燃料、氧氣瓶只報；電力由反應爐主人和電池充電處理），這格算還開著的清單；完成、逾時和最常卡的在收尾回合行",
                        OpenLists(IncidentKind.Breach) + OpenLists(IncidentKind.Fire))
                    : Stage.Partial("破洞和火災各有收尾清單（門、巡查、潛水衣、滅火器；焊槍燃料、氧氣瓶、電力只報），這格算還開著的清單；完成、逾時和最常卡的在收尾回合行；電力只報不修（reactorowner、powerfeed 關閉）",
                        OpenLists(IncidentKind.Breach) + OpenLists(IncidentKind.Fire)))
                : Stage.Partial("淹水時關的門沒人重開（戰備門會重開）；危機之後沒人巡船殼、沒人確認焊料回到目標量（2.22.3）", 0);

        /// <summary>2.22.5 (K4): recovery's live checklists (reused by the domains' counts).</summary>
        private static readonly List<(IncidentKind Kind, int Key, RecoveryState State)> lists = new List<(IncidentKind, int, RecoveryState)>();
        /// <summary>2.22.5 (K4): one checklist's items (reused).</summary>
        private static readonly List<ChecklistItem> items = new List<ChecklistItem>();

        /// <summary>2.22.5 (K4): recovery's checklists of <paramref name="kind"/> still open (waiting, working or overdue).</summary>
        internal static int OpenLists(IncidentKind kind)
        {
            lists.Clear();
            RecoveryBook.Of(lists);
            int n = 0;
            foreach (var l in lists)
            {
                if (l.Kind == kind && (l.State == RecoveryState.Armed || l.State == RecoveryState.Running || l.State == RecoveryState.Overdue)) { n++; }
            }
            lists.Clear();
            return n;
        }

        /// <summary>2.22.5 (K4): items of <paramref name="kind"/> not yet done or waived in recovery's open checklists.</summary>
        internal static int PendingItems(RecoveryItemKind kind)
        {
            lists.Clear();
            RecoveryBook.Of(lists);
            int n = 0;
            foreach (var l in lists)
            {
                if (l.State != RecoveryState.Armed && l.State != RecoveryState.Running && l.State != RecoveryState.Overdue) { continue; }
                items.Clear();
                RecoveryBook.ItemsOf(l.Kind, l.Key, items);
                foreach (var item in items)
                {
                    if (item.Kind == kind && (item.Status == ItemStatus.Pending || item.Status == ItemStatus.Raised)) { n++; }
                }
            }
            items.Clear();
            lists.Clear();
            return n;
        }

        /// <summary>回報: the crew hears "進水" and "情況危急" (DamageControl, its crisis), a player away the sub alert; the clocks and jobs per room only in the console.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("船上的人聽到「進水」「情況危急」，船外的玩家有船況通報；每間的時鐘和派工只在主控台", 0);
    }
}
