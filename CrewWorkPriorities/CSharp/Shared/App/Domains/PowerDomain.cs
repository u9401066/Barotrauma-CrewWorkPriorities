namespace CrewWorkPriorities
{
    /// <summary>
    /// 電力、反應爐、燃料 (2.22 design §2 row 3), a 2.22.0 adapter: it only reads. Detect copies the battery clock into the
    /// ledger (P2's writer); the other cells state what 2.21.3 has.
    /// </summary>
    internal sealed class PowerDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "電力";

        /// <summary>準備: spare rods only on the port checklist (Readiness); the departure check only says batteries below 40 % (Departure.LowBattery).</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("備用燃料棒只在整備清單報；離港只說電池低於 40%，沒有出航時的電量目標", 0);

        /// <summary>
        /// 察覺: the batteries and what power keeps going, into the ledger (P2's writer); partial (design §2 ◐†): only a dead
        /// junction box (Condition ≤ 0) counts, and a load switched on without power is one Incidents line (2.22.1 classifies it).
        /// </summary>
        public override Stage Detect(DetectContext c) =>
            Stage.Partial("電池時鐘進帳本；只算壞掉的電箱，「開著但沒電」只在事件印一行（2.22.1 分類原因）", DamageControl.LedgerPower(c));

        /// <summary>
        /// 應對: four hands on the reactor (vanilla's operate order, DamageControl.Reactor's take-over, ReactorFuel's warden,
        /// Meltdown's evacuation); a dead junction box on the way to a pump or oxygen generator goes first (DamageControl.Power);
        /// a load starved for another reason has nobody. Counts the warden's leases.
        /// </summary>
        public override Stage Respond(RespondContext c) =>
            Stage.Partial("反應爐有四個主人（原版、損管接手、管爐人、熔毀撤離）；壞電箱擋住泵浦和製氧機時先修，其他原因缺電沒人處理",
                DomainCount.Held(WorkKind.Fuel));

        /// <summary>善後: spent rods go to the empties (Empties); nobody checks that the batteries charge again after an outage.</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.Partial("用完的燃料棒由空罐回收處理；斷電之後沒人確認電池有沒有充回來", 0);

        /// <summary>回報: fuel is reported well (ReactorFuel, the checklist), a dead junction box cutting pumps off is said (DamageControl.Power); the battery clock and other starved loads are not.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("燃料和壞電箱斷電有報；電池時鐘、其他原因缺電的負載不報", 0);
    }
}
