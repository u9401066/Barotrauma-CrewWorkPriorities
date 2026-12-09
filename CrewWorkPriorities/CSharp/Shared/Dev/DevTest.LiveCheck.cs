// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.LiveCheck.cs
// contract 2.21.0 (base commit, revision 2). Owner: the integrator (WP0). Real: runs the 2.21 smoke checks of every package
// in the user's own round (cwp_board check, and once about 60 s into each round), without devtest.flag.
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The 2.21 live checks: the same smoke checks cwp:selftest runs with the dev harness, but read-only, in a normal round,
    /// printing only failures and one summary line. Invasive parts of a smoke check (a real SetOrder, a mode round-trip,
    /// fault injection, a temporary lease) run only when <see cref="Invasive"/> is true, i.e. under the dev harness.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>A live check is running (no devtest.flag needed): only failures are printed.</summary>
        private static bool liveRun;

        /// <summary>A smoke check may change the round (orders, modes, temporary leases): only under the dev harness's selftest.</summary>
        internal static bool Invasive => Config.Testing && !liveRun;

        /// <summary>A list a check prints for reading (the safe scrap list): in the selftest and a typed cwp_board check, not in the automatic one.</summary>
        private static bool Listing => !liveRun || !BoardConsole.Automatic;

        /// <summary>cwp_board check: every 2.21 package's smoke check on this round, read-only; returns the summary line.</summary>
        internal static string LiveCheck()
        {
            if (!Config.IsAuthority) { return "[CWP 自檢] 只在伺服器（或單人遊戲）上跑"; }
            var sub = Submarine.MainSub;
            if (sub == null) { return "[CWP 自檢] 沒有進行中的回合"; }
            int savedPass = pass, savedFail = fail;
            pass = fail = 0;
            liveRun = true;
            try
            {
                DomainSmoke();
                BoardSmoke();
                RosterSmoke();
                SweepSmoke();
                CareSmoke();
                StationsSmoke(sub);
                MindsSmoke();
                FuelWardenSmoke();
                ReachSmoke(sub);
                EmptiesLiveSmoke();
                MedicineSmoke(); // 2.21.1 醫療 hotfix: every harmful affliction's treatments, on this round's content (DevTest.MedicineSmoke)
            }
            catch (System.Exception e) { fail++; Log($"失敗：自檢中斷（{e.GetType().Name}：{e.Message}）", Color.Red); }
            finally { liveRun = false; }
            string line = $"[CWP 自檢] 2.21 檢查：通過 {pass}、失敗 {fail}{(fail > 0 ? "（失敗的項目見上面的紅字）" : "")}";
            pass = savedPass;
            fail = savedFail;
            return line;
        }
    }
}
