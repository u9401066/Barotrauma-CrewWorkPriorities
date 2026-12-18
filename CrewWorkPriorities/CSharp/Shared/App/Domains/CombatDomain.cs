namespace CrewWorkPriorities
{
    /// <summary>戰鬥 (2.22 design §2 row 5), a 2.22.0 adapter: it only reads and states what 2.21.3 has.</summary>
    internal sealed class CombatDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "戰鬥";

        /// <summary>準備: the combat loadout waits for boarders, a closing craft or the monster alarm (CombatGear.Plan); ammo that can't be made is only said at an outpost (AmmoStock).</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("戰備換裝要等登艦、敵艦接近或怪物警報；做不出來的砲彈只在停靠前哨站時報", 0);

        /// <summary>
        /// 察覺: a closing craft counts only with a hostile aboard it the crew knows of (Gunnery.Craft); a noise nobody looked at is forgotten after 120 s (Awareness.Clues).
        /// 2.22.5 (K4, &lt;IncidentFixes survey&gt;): a noise is a board job, kept for cluehorizon.
        /// </summary>
        public override Stage Detect(DetectContext c) =>
            Fixes.IncidentSurvey.On
                ? Stage.Partial("敵艦要船員知道上面有敵人才算接近；撞擊聲和爆炸聲的線索經工作板派人查看，保留到查看期限（cluehorizon）才過期（2.22.5）", 0)
                : Stage.Partial("敵艦要船員知道上面有敵人才算接近；撞擊聲的線索 120 秒沒人去看就忘了", 0);

        /// <summary>應對: gunners, the watch and ammo runners go by the board's order; 2.21.3's close-combat coordination hasn't been played yet. Counts the gun and watch leases.</summary>
        public override Stage Respond(RespondContext c) =>
            Stage.Partial("砲手、值更和送彈照工作板排，可能輸給其他工作；2.21.3 的近戰協同還沒實戰過",
                DomainCount.Held(WorkKind.Gun, WorkKind.Watch));

        /// <summary>
        /// 善後: the change back is a state machine (CombatGear.Restore, 2.21.3); peace tops the ammo up to its reserve (AmmoStock), ammo short of material is only reported.
        /// 2.22.5 (K4, &lt;IncidentFixes recovery&gt;): the enemy vessel's checklist (reload, armour, salvage, battle doors…), counted
        /// as the lists still open; the rest in the 收尾 round line.
        /// </summary>
        public override Stage Recover(RecoverContext c) =>
            Fixes.IncidentRecovery.On
                ? Stage.Partial("敵船事故有收尾清單（補彈、換回裝備、打撈、戰備門…），這格算還開著的清單；完成、逾時和最常卡的在收尾回合行；缺材料的砲彈只報不補",
                    DamageDomain.OpenLists(IncidentKind.EnemyVessel))
                : Stage.Partial("換回平常裝備有狀態機（2.21.3）；平時補彈只補到備量，缺材料的砲彈只報不補", 0);

        /// <summary>回報: kills, friendly hits and the fields of fire are reported (Kills, InjuryLog, FieldsOfFire).</summary>
        public override Stage Report(ReportContext c) => Stage.Ran(0);
    }
}
