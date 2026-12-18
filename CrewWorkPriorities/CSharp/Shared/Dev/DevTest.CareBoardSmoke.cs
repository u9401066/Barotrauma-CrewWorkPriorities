// contract 2.22.6 C0 (SPEC-2.22.6 §10.3). Owner: the integrator (Dev); the checks are filled at the merges from the packages'
// accessors and NOTES-K#.md: 醫藥 (a)(b)(e) from K1, (c)(f)(g)(h)(i) from K2, (d) from K4; 出艙救援 from K3; 撤離 (a) from
// K4. Read-only, only failures print. At C0 each group checks only the counters the stubs already expose (all 0), so with
// its switch on it passes and with it off it has nothing to check (沒對象).
namespace CrewWorkPriorities
{
    /// <summary>The 2.22.6 additions to the live check: 醫藥 (care on the board), 出艙救援 and 撤離 (the kept carry).</summary>
    internal static partial class DevTest
    {
        /// <summary>The 2.22.6 part of the group "醫藥" (§10.3): (d) crisis crafting made only what blocked a Life step.</summary>
        private static void CareBoardSmoke()
        {
            if (Fixes.CareCraftInCrisis.On && Fixes.CareRescueBoard.On)
            {
                Check("醫藥 (d)：急救中做藥：只做擋住救命治療的那一樣", MedicalCrafting.CrisisWrong == 0,
                    $"做了 {MedicalCrafting.CrisisCrafts} 次，其中不該做 {MedicalCrafting.CrisisWrong} 次");
            }
        }

        /// <summary>The group "出艙救援" (§10.3): (a) every run that ended said so with a line and a reason.</summary>
        private static void OutsideRescueSmoke()
        {
            if (!Fixes.CareRescueBoard.On) { return; }
            Check("出艙救援 (a)：每次結束都有一句話和原因", OutsideRescue.Silent == 0,
                $"換路 {OutsideRescue.Retries}、放棄 {OutsideRescue.GaveUp}、沉默放棄 {OutsideRescue.Silent}");
        }

        /// <summary>The 2.22.6 part of the group "撤離" (§10.3): (a) no carry dropped while the way out was in time at dragging speed.</summary>
        private static void EvacCarrySmoke()
        {
            if (!Fixes.CareEvacCarry.On) { return; }
            Check("撤離 (a)：來得及拖出去的傷患沒有被放下", SuitRun.DroppedInTime == 0,
                $"帶著 {SuitRun.CarriesKept}、放下 {SuitRun.CarriesDropped}、來得及卻放下 {SuitRun.DroppedInTime}");
        }
    }
}
