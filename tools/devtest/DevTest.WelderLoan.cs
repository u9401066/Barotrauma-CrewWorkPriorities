namespace CrewWorkPriorities
{
    internal static partial class DevTest
    {
        private static void WelderLoanChecks()
        {
            bool matches = true;
            for (int mask = 0; mask < 32; mask++)
            {
                matches &= Lending.DirectLoan((mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0,
                    (mask & 8) != 0, (mask & 16) != 0) == (mask == 31);
            }
            Check("借焊槍：尚未同意、錯人、錯船員、換物、間接放置均不成立", matches);
            Check("借焊槍：等待損控接單，工作中不抽走工具", !Lending.ReturnDue(true, false, false, false) &&
                !Lending.ReturnDue(true, true, true, true));
            Check("借焊槍：封好、任務撤回、未接單逾時都須歸還", Lending.ReturnDue(false, true, false, false) &&
                Lending.ReturnDue(true, false, true, false) && Lending.ReturnDue(true, false, false, true));
        }
    }
}
