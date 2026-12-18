// contract 2.22.4 C0 (SPEC-2.22.4 §10.2, §11). Owner after fan-out: K2. Registered in Outcomes.Register and appended to the
// [CWP RESULT] line (C0, integrator). 2.22.4 K2: the round's 船況, 名冊 and 狀態機 lines and the RESULT fields l3_looser,
// mach_bad, mach_inv, lease_bad, ship_diff. Round end only (allocations are fine here).
using System.Collections.Generic;
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>The round report's ship mode, crew machine and machine-check lines, and their RESULT fields (2.22.4 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>The I2 monitor's grace past a timeout plus one tick: a run later than this that I2 didn't report is "逾時未報".</summary>
        private const double UnreportedAfter = 3.0;

        /// <summary>"船況：靠港 t0、航行 t1、警戒 t2、戰鬥 t3、進水 t4、棄船 t5 秒；與舊旗標不一致 n 次" ("": the mode never ticked this round).</summary>
        internal static string ShipModeReport()
        {
            if (double.IsNegativeInfinity(ShipMode.TickedAt)) { return ""; }
            return string.Format(CultureInfo.InvariantCulture,
                "船況：靠港 {0:0}、航行 {1:0}、警戒 {2:0}、戰鬥 {3:0}、進水 {4:0}、棄船 {5:0} 秒；轉換 {6} 次；與舊旗標不一致 {7} 次{8}",
                ShipMode.SecondsIn(ShipModeState.Docked), ShipMode.SecondsIn(ShipModeState.Cruising), ShipMode.SecondsIn(ShipModeState.Alert),
                ShipMode.SecondsIn(ShipModeState.Combat), ShipMode.SecondsIn(ShipModeState.Flooding), ShipMode.SecondsIn(ShipModeState.Abandon),
                ShipMode.Changes, ShipMode.Disagreements, Fixes.MachineShipMode.On ? "" : "（shipmode 關：讀者用舊旗標）");
        }

        /// <summary>"名冊：狀態機 N 人；等候(dwell) 擋下 b 次；與舊判斷不一致 d 次（比舊的鬆 l）" ("": the machine never ticked this round).</summary>
        internal static string BotStateReport()
        {
            if (BotStates.Ticks == 0) { return ""; }
            var m = BotStates.Machine;
            return $"名冊：狀態機 {m.Count} 人；等候(dwell) 擋下 {m.Blocked} 次；與舊判斷不一致 {BotStates.Disagreements} 次（比舊的鬆 {BotStates.Looser}）；" +
                $"超過觀察時限 {m.PastHorizon(Barotrauma.Timing.TotalTime)} 人；照命令時問玩家 {WorkBoard.OrderAsks} 次{(Fixes.MachineBot.On ? "" : "（botmachine 關：只比對）")}";
        }

        /// <summary>
        /// "狀態機：規格 N/N 通過；不變式違反 v；不合法租約轉移 i；逾時未報 u", and 2.22.5 review (wraps-2) with &lt;MachineFixes
        /// mirrors&gt; on: "；鏡像 不合法轉移 m、同時超過觀察時限最多 h".
        /// </summary>
        internal static string MachineReport()
        {
            SpecCounts(out int ok, out int all);
            string mirrors = Fixes.MachineMirrors.On ? $"；鏡像 不合法轉移 {Mirrors.Illegal}、同時超過觀察時限最多 {Mirrors.LateMost}" : "";
            return $"狀態機：規格 {ok}/{all} 通過；不變式違反 {Violations()}；不合法租約轉移 {Leases.IllegalWrites}；逾時未報 {Unreported()}{mirrors}";
        }

        /// <summary>
        /// The ASCII fields of the [CWP RESULT] line (" l3_looser=… mach_bad=… mach_inv=… lease_bad=… ship_diff=…", and since
        /// the 2.22.5 review " mirror_illegal=… mirror_late=…": the mirrors' illegal writes and the most runs past their horizon at once).
        /// </summary>
        internal static string MachineResultFields()
        {
            SpecCounts(out int ok, out int all);
            return string.Format(CultureInfo.InvariantCulture, " l3_looser={0} mach_bad={1} mach_inv={2} lease_bad={3} ship_diff={4} mirror_illegal={5} mirror_late={6}",
                BotStates.Looser, all - ok, Violations(), Leases.IllegalWrites, ShipMode.Disagreements, Mirrors.Illegal, Mirrors.LateMost);
        }

        /// <summary>How many of the catalog's specs validate, of how many.</summary>
        private static void SpecCounts(out int ok, out int all)
        {
            ok = all = 0;
            foreach (var spec in MachineCatalog.All())
            {
                all++;
                if (string.IsNullOrEmpty(spec.Validate())) { ok++; }
            }
        }

        /// <summary>Invariant violations this round, over every tracked machine.</summary>
        private static int Violations()
        {
            int n = 0;
            foreach (var m in MachineWatch.All) { n += m.Violations; }
            return n;
        }

        /// <summary>
        /// Runs now past their timeout by more than the I2 grace that the I2 monitor has not reported this round (machines
        /// whose horizons it reads; should be 0). 0 while the monitors haven't run this round. 2.22.4 review (machines-7): a run
        /// counts only if it was already past the grace when I2 last ran (the monitors run in turn, every 5 s, and a deferred
        /// phase 7 runs them less often), so a run that crossed its horizon since is I2's next look, not a miss.
        /// </summary>
        internal static int Unreported()
        {
            if (invariantTicks == 0) { return 0; }
            double now = Barotrauma.Timing.TotalTime;
            var late = new List<MachineLate>();
            MachineWatch.Overdue(now, late);
            violated.TryGetValue("I2", out var said);
            double sinceI2 = now - invariantsAt;
            int n = 0;
            foreach (var l in late)
            {
                if (l.For - sinceI2 - l.Timeout <= UnreportedAfter) { continue; }
                if (said == null || !said.Contains($"{l.Machine}:{l.Key}:{l.State}")) { n++; }
            }
            return n;
        }
    }
}
