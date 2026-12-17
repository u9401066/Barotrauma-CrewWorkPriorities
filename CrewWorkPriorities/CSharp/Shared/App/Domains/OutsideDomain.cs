namespace CrewWorkPriorities
{
    /// <summary>船外 (dives, wrecks, ruins, 2.22 design §2 row 11), a 2.22.0 adapter: it only reads and states what 2.21.3 has.</summary>
    internal sealed class OutsideDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "船外";

        /// <summary>準備: an escort is equipped by its role (Escort, OutsideLoad: guard, medic, helper), not by where it goes or the mission.</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("陪同出艙依角色備裝（護衛、醫官、幫手），不依目的地或任務", 0);

        /// <summary>察覺: hazards, the level's dangers, and when the air left says to turn back (Hazards, LevelDangers, Supplies).</summary>
        public override Stage Detect(DetectContext c) => Stage.Ran(0);

        /// <summary>應對: a door that won't open is worked 12 s then left 30 s (Travel.Doors); an outside rescue stops and waits while a hostile is near, and nobody covers it (OutsideRescue).</summary>
        public override Stage Respond(RespondContext c) =>
            Stage.Partial("打不開的門試 12 秒、歇 30 秒再試；船外救援遇到敵人靠近就中止、等牠走，沒人去掩護", 0);

        /// <summary>善後: loot is carried home (Haul) into storage that doesn't know its room; the team's supplies aren't brought back to what they left with.</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.Partial("戰利品搬回船上，但收納不知道還有多少空間；隊伍的補給不會補回出發時的量", 0);

        /// <summary>回報: the leader is told when the air left only gets them back (Supplies); no summary of a dive.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("空氣只夠回程時告訴帶隊的人；沒有出艙摘要", 0);
    }
}
