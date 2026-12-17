namespace CrewWorkPriorities
{
    /// <summary>
    /// 損管 (breaches, flooding, fire, 2.22 design §2 row 2), a 2.22.0 adapter: it only reads. Detect copies the flood, buoyancy
    /// and crush clocks into the ledger (P2's writers); the other cells state what 2.21.3 has. The Respond note is P1's own:
    /// P4's ballast fix (A1) hands in its new wording, which the integrator puts here at merge.
    /// </summary>
    internal sealed class DamageDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "損管";

        /// <summary>準備: battle doors shut only in a fight outside (BattleDoors); brackets refilled in peace (Extinguishers); welding fuel only listed (Readiness).</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("水密門只在和船外敵人打時關（戰備水密門）；滅火器平時補架，焊料缺了只在整備清單報", 0);

        /// <summary>察覺: each pool's flood clock, the buoyancy and crush clocks into the ledger (P2's writers).</summary>
        public override Stage Detect(DetectContext c) => Stage.Ran(DamageControl.LedgerFlood(c) + DamageControl.LedgerHull(c));

        /// <summary>
        /// 應對: the dispatch, the seal guard and the fire teams decide; the board only sees their offers (WorkOffer.Advisory);
        /// buoyancy-only breaches wait while the sub is already too heavy (SealGuard: atRisk from HullClock). Counts the
        /// damage-control duties, fire teams and door jobs held.
        /// </summary>
        public override Stage Respond(RespondContext c) =>
            Stage.Partial("損管派工、補洞安全、消防自己決定，工作板只看不派；船已過重下沉時，只影響浮力的壓載艙破洞照樣延後",
                DomainCount.Held(WorkKind.DamageDuty, WorkKind.FireTeam, WorkKind.DoorJob));

        /// <summary>善後: doors shut for a flood are never opened again (DoorControl only closes; BattleDoors reopens its own); no hull walk or welding-fuel check after a crisis.</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.Partial("淹水時關的門沒人重開（戰備門會重開）；危機之後沒人巡船殼、沒人確認焊料回到目標量（2.22.3）", 0);

        /// <summary>回報: the crew hears "進水" and "情況危急" (DamageControl, its crisis), a player away the sub alert; the clocks and jobs per room only in the console.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("船上的人聽到「進水」「情況危急」，船外的玩家有船況通報；每間的時鐘和派工只在主控台", 0);
    }
}
