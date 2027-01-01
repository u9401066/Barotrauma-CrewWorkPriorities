namespace CrewWorkPriorities
{
    internal static partial class DevTest
    {
        internal static void PlayerRepairChecks()
        {
            Check("玩家維修：持續受阻才開口，短暫停頓或有進展都不打擾",
                Teamwork.RepairStalled(12f, 12f, 4.1) && Teamwork.RepairStalled(12f, 9f, 4.1) &&
                !Teamwork.RepairStalled(12f, 12f, 2.0) && !Teamwork.RepairStalled(12f, 13f, 5.0));
            Check("玩家維修：工程師要有足夠技差，玩家已能做好就不請示",
                Teamwork.RepairSkill(0.4f, 0.8f, 0.25f) && !Teamwork.RepairSkill(0.5f, 0.65f, 0.25f) &&
                !Teamwork.RepairSkill(0.05f, 0.5f, 0.25f) && !Teamwork.RepairSkill(0.6f, 1f, 0.25f));
            Check("玩家維修：同意且放手才接單，重新選取、修理寬限或他人接手都讓位",
                Teamwork.RepairReleased(true, false, false, false) && !Teamwork.RepairReleased(false, false, false, false) &&
                !Teamwork.RepairReleased(true, true, false, false) && !Teamwork.RepairReleased(true, false, true, false) &&
                !Teamwork.RepairReleased(true, false, false, true));
        }
    }
}
