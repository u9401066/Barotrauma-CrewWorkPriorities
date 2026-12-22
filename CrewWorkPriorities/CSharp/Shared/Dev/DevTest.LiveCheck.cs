// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.LiveCheck.cs
// contract 2.21.0 (base commit, revision 2). Owner: the integrator (WP0); 2.21.1 (Q1, 1a): one try per group, a group
// with neither a pass nor a fail counts as "沒對象", an exception or a board strike in a group is one failure naming it,
// its own perf slot, and the counts kept for the round report's [CWP RESULT].
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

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

        /// <summary>The live check's own perf slot (a diagnostic one: kept out of the features' longest call, so it is never perf_max).</summary>
        private static Perf.Slot livePerf;

        /// <summary>A smoke check may change the round (orders, modes, temporary leases): only under the dev harness's selftest.</summary>
        internal static bool Invasive => Config.Testing && !liveRun;

        /// <summary>A list a check prints for reading (the safe scrap list): in the selftest and a typed cwp_board check, not in the automatic one.</summary>
        private static bool Listing => !liveRun || !BoardConsole.Automatic;

        /// <summary>The last live check's counts: passes, groups without anything to check, failures; Ran false: it didn't run (no round, not the server).</summary>
        internal static (bool Ran, int Pass, int None, int Fail) LastLive { get; private set; }

        /// <summary>2.22.6.1 (R1, selfcheck-7): the failures this live check already counted (name and detail).</summary>
        private static readonly HashSet<string> liveFailures = new HashSet<string>();

        /// <summary>Round start (Outcomes' reset): the last round's counts are not this round's.</summary>
        internal static void ForgetLive() => LastLive = (false, 0, 0, 0);

        /// <summary>cwp_board check: every 2.21 package's smoke check on this round, read-only; returns the summary line.</summary>
        internal static string LiveCheck()
        {
            // Not run (not the server, no round): the last run's counts stay (the round report's [CWP RESULT] uses them).
            if (!Config.IsAuthority) { return "[CWP 自檢] 只在伺服器（或單人遊戲）上跑"; }
            var sub = Submarine.MainSub;
            if (sub == null) { return "[CWP 自檢] 沒有進行中的回合"; }
            int savedPass = pass, savedFail = fail;
            pass = fail = 0;
            liveFailures.Clear();
            liveRun = true;
            long started = Perf.Begin();
            var none = new List<string>();
            var failed = new List<string>();
            try
            {
                // 2.22.3 C0 (§3.7): with CWP's patches off for the round (enabled="false") nothing else ran: only the settings
                // menu's group (its master-gate check) is meaningful.
                if (Modules.Gated) { Group("設定選單", SettingsSmoke, none, failed); }
                else { RunGroups(sub, none, failed); }
            }
            finally
            {
                liveRun = false;
                Perf.End(livePerf ??= Perf.Diagnostic("自檢"), started);
            }
            LastLive = (true, pass, none.Count, fail);
            string line = $"[CWP 自檢] 2.21 檢查：通過 {pass}、沒對象 {none.Count}{(none.Count > 0 ? $"（{string.Join("、", none)}）" : "")}、" +
                $"失敗 {fail}{(failed.Count > 0 ? $"（{string.Join("、", failed)}；失敗的項目見上面的紅字）" : "")}";
            pass = savedPass;
            fail = savedFail;
            return line;
        }

        /// <summary>Every package's group, in order (2.22.3 C0: moved out of <see cref="LiveCheck"/> for the master gate's branch).</summary>
        private static void RunGroups(Submarine sub, List<string> none, List<string> failed)
        {
            // 2.22.3 review (pressure-11): the pure domain rules on the live snapshot, first as before C0 moved the groups here.
            Group("領域規則", DomainSmoke, none, failed);
            Group("工作板", BoardSmoke, none, failed);
            Group("名冊", RosterSmoke, none, failed);
            Group("空閒判斷", SweepSmoke, none, failed);
            Group("救治", CareSmoke, none, failed);
            Group("崗位", () => StationsSmoke(sub), none, failed);
            Group("心智", MindsSmoke, none, failed);
            Group("顧爐", FuelWardenSmoke, none, failed);
            Group("安全拆解", EmptiesLiveSmoke, none, failed);
            Group("2.21.3 修正", FixesSmoke, none, failed);
            Group("醫藥", () => { MedicineSmoke(); CareBoardSmoke(); DoseSmoke(); }, none, failed); // 2.21.1 醫療 hotfix: every harmful affliction's treatments, on this round's content (DevTest.MedicineSmoke); 2.22.6: care on the board (DevTest.CareBoardSmoke); 2.22.8 K6: the dose checks (DevTest.DamageWorkSmoke)
            Group("近身協同", CloseCombatSmoke, none, failed); // 2.21.3 A: fire coordination in a tangle (DevTest.CloseCombatSmoke)
            Group("戰備換裝", GearSmoke, none, failed); // 2.21.3 B: the combat loadout's bands, routes, homes and records (DevTest.GearSmoke)
            Group("裝備評分", WearRatingSmoke, none, failed); // 2.21.3 C: armour ratings on this round's content (DevTest.WearRatingSmoke)
            Group("全船矩陣", MatrixSmoke, none, failed); // 2.22.0 P1: 14 domains × 5 stages all declared (DevTest.MatrixSmoke)
            Group("帳本", LedgerSmoke, none, failed); // 2.22.0 P2: the ledger = the old clocks, the item scan (DevTest.LedgerSmoke)
            Group("相容與不變式", InvariantSmoke, none, failed); // 2.22.0 P3: bindings, the Lua sentinel's hook, the monitors (DevTest.InvariantSmoke)
            Group("船況修正", ShipSmoke, none, failed); // 2.22.0 P4: ballast, ascend, air, the casualty machine (DevTest.ShipSmoke)
            Group("母港", HomePortSmoke, none, failed); // 2.22.1 P1: the home loop, the watch, the backlog, the rest (DevTest.HomePortSmoke)
            Group("玩家要求", RequestSmoke, none, failed); // 2.22.1 P2: chat, item match, take gate, fabricator help (DevTest.RequestSmoke)
            Group("庫存目標", StockSmoke, none, failed); // 2.22.1 P3: targets, crafting, the decon bin (DevTest.StockSmoke)
            Group("哨站", HarborSmoke, none, failed); // 2.22.1 P4: spares, surplus, tidy, summary, the home domain (DevTest.HarborSmoke)
            Group("紀錄、設定與相容", OpsSmoke, none, failed); // 2.22.2 K1: logging, settings, mod safety, integrations (DevTest.OpsSmoke)
            Group("工作板經濟", EconomySmoke, none, failed); // 2.22.2 K2: layers, risk caps, paths, dead letters, the helm (DevTest.EconomySmoke)
            Group("敵我、補丁與敵船", PatchSmoke, none, failed); // 2.22.2 K3: patch diet, Sides, the enemy vessel (DevTest.PatchSmoke)
            Group("執行器與戰後", ActuatorSmoke, none, failed); // 2.22.2 K4: actuator, labels, jobs, checklist, salvage (DevTest.ActuatorSmoke)
            Group("設定選單", SettingsSmoke, none, failed); // 2.22.3 K2: labels, tabs, presets, round trip, access, master gate, wire (DevTest.SettingsSmoke)
            Group("撤離", () => { EvacSmoke(); EvacCarrySmoke(); }, none, failed); // 2.22.3 K3: evacuation plans and routes, pressure door jobs, held-open doors (DevTest.EvacSmoke); 2.22.6: the kept carry (DevTest.CareBoardSmoke)
            Group("電力", () => { PowerSmoke(); PowerFeedSmoke(); }, none, failed); // 2.22.3 K4: one cause per starved important load, consistent with the grid (DevTest.PowerSmoke); 2.22.8 K3: PowerFeed (DevTest.DamageWorkSmoke)
            Group("效能", PerfSmoke, none, failed); // 2.22.4 K1: phases, no lazy run, the sliced scan, the frame mark (DevTest.PerfSmoke)
            Group("狀態機", StateMachineSmoke, none, failed); // 2.22.4 K2: specs, crew machines, lease mirrors, the monotone rule (DevTest.StateMachineSmoke)
            Group("事故", IncidentSmoke, none, failed); // 2.22.4 K3: breach and fire incidents against the hulls (DevTest.IncidentSmoke)
            Group("開放水域", WaterSmoke, none, failed); // 2.22.5 K1: open-water calls through the board, shadow diff, danger (DevTest.WaterSmoke)
            Group("收尾", RecoverySmoke, none, failed); // 2.22.5 K2: recovery machines, checklists, door restore (DevTest.RecoverySmoke)
            Group("查看", ClueSmoke, none, failed); // 2.22.5 K4: clue machine, survey jobs, readiness reports (DevTest.ClueSmoke)
            Group("出艙救援", OutsideRescueSmoke, none, failed); // 2.22.6: rescue runs end with a line and a reason (DevTest.CareBoardSmoke)
            Group("物流", LogisticsSmoke, none, failed); // 2.22.7 K1: I6 rows, gaps to work or advice, one writer, one target source; K4: home facts (DevTest.LogisticsSmoke)
            Group("執行器", ExecutorSmoke, none, failed); // 2.22.7 K2: one trip table, no silent replacement, placing failures (DevTest.Wave2Smoke)
            Group("雜務", ChoresSmoke, none, failed); // 2.22.7 K2: no feature picks its own bot, pinned jobs (DevTest.Wave2Smoke)
            Group("拾回", () => SalvageSites.SelfCheck(Check), none, failed); // 2.22.7 K3: ownership, hostiles, live wreck AI, heavy suits (SalvageSites.SelfCheck)
            Group("火場", FireTeamSmoke, none, failed); // 2.22.8 K1: leases granted by the board, unstaffed has a reason, vanilla loop at 0 (DevTest.DamageWorkSmoke)
            Group("門", DoorJobSmoke, none, failed); // 2.22.8 K2: one writer per door, player touch, lease = winner, every change explained (DevTest.DamageWorkSmoke)
            Group("反應爐", ReactorOwnerSmoke, none, failed); // 2.22.8 K3: one owner per reactor, Override false, no spent rod left (DevTest.DamageWorkSmoke)
            Group("焊補", SealSmoke, none, failed); // 2.22.8 K4: a Seal offer per breach, no errand 11/17, stalls replaced (DevTest.DamageWorkSmoke)
            Group("認領", ClaimSmoke, none, failed); // 2.22.8 K4: no ClaimBook hold or RosterSweep claim where the board decides (DevTest.DamageWorkSmoke)
            Group("戰鬥協助", CombatAssistSmoke, none, failed); // 2.22.8 K5: the second gunner's grace (DevTest.DamageWorkSmoke)
            // 2.22.9 (integrator, §10.3): off means vanilla (DevTest.OffVanillaSmoke).
            Group("舊路徑", OldPathSmoke, none, failed);
            Group("派工", OriginSmoke, none, failed);
            Group("手術", () => { SurgeryBoardSmoke(); SurgerySupplySmoke(); }, none, failed); // 2.22.10.2 C0: K2 fills SurgerySupplySmoke (DevTest.SurgerySupply.cs)
            Group("留船", KeepAboardSmoke, none, failed);
            Group("潛水裝", SuitHoldSmoke, none, failed);
            Group("設定", RetiredSettingsSmoke, none, failed);
            // 2.22.10 (integrator, §10.3; NOTES-K1 §1.1, NOTES-K3 §5): the board's invariants V1-V4, the timers, the reason ids and
            // line tables, the departure recall.
            Group("不變式", () => WorkBoard.InvariantCheck(Check), none, failed);
            Group("計時器", () => Cadence.SelfCheck(Check), none, failed);
            Group("文字", () => WorkBoard.TextCheck(Check), none, failed);
            Group("守站", StationDefenceSmoke, none, failed); // 2.23.0 K2: the alarm and the chores it stops (DevTest.StationDefenceSmoke)
            Group("出港", DepartureSmoke, none, failed);
            // 2.22.10.2 (C0, SPEC-2.22.10.2 §4): the one supply rule (K1, DevTest.SupplyChecks.cs) and Neurotrauma's data as the
            // source (K4, DevTest.NtDataChecks.cs). Each package fills its group; a group nobody fills is removed at the settle.
            Group("物資", SupplySmoke, none, failed);
            Group("NT 契約", NtDataSmoke, none, failed);
        }

        /// <summary>
        /// 2.22.10 (§10.3, NOTES-K3 §5): the 出港 group, (a)-(c) from Departure's own counters (each failure also printed a
        /// [CWP 自檢] line when it happened); (d) is the Tracked timeout watch of group 狀態機. Nothing to check without a recall.
        /// </summary>
        private static void DepartureSmoke()
        {
            string problem = Departure.SelfCheckProblem();
            if (Departure.Recalls == 0 && problem == null) { return; }
            Check("出港 (a)-(c)：原因都明白、沒叫玩家或照命令的人、待命時有人在駕駛台", problem == null, problem ?? $"召回 {Departure.Recalls} 次");
        }

        /// <summary>
        /// One group of the live check in its own try: its passes and failures are measured around it; neither is "沒對象";
        /// an exception, a board strike or an error caught anywhere (ModLog) during it is one more failure naming the group.
        /// </summary>
        private static void Group(string name, Action run, List<string> none, List<string> failed)
        {
            int p0 = pass, f0 = fail, s0 = Strikes();
            long e0 = ModLog.Ever;
            string broke = null;
            try { run(); }
            catch (Exception e) { broke = $"{e.GetType().Name}：{e.Message}"; }
            if (broke == null && Strikes() > s0) { broke = "工作板記了一次出錯（strike）"; }
            if (broke == null && ModLog.Ever > e0) { broke = $"執行中有 {ModLog.Ever - e0} 個錯誤被接住（見上面的 [CWP 例外]）"; }
            if (broke != null)
            {
                fail++;
                Log($"失敗：自檢群組「{name}」中斷（{broke}）", Color.Red);
            }
            if (fail > f0) { failed.Add(name); }
            else if (pass == p0) { none.Add(name); }
        }

        /// <summary>The board's strikes now, summed over every kind (a group that raises it broke something).</summary>
        private static int Strikes()
        {
            int n = 0;
            foreach (var kind in WorkBoard.AllKinds) { n += WorkBoard.StrikesOf(kind); }
            return n;
        }
    }
}
