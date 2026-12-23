// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.LiveCheck.cs
// contract 2.21.0 (base commit, revision 2). Owner: the integrator (WP0); 2.21.1 (Q1, 1a): one try per group, a group
// with neither a pass nor a fail counts as "沒對象", an exception or a board strike in a group is one failure naming it,
// its own perf slot, and the counts kept for the round report's [CWP RESULT].
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections;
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
        /// <summary>The live check whose step is running now (null: none; between two steps the features run, not the check).</summary>
        private static LiveRun live;

        /// <summary>A live check is running (no devtest.flag needed): only failures are printed.</summary>
        private static bool liveRun => live != null;

        /// <summary>The live check's own perf slot (a diagnostic one: kept out of the features' longest call, so it is never perf_max).</summary>
        private static Perf.Slot livePerf;

        /// <summary>A smoke check may change the round (orders, modes, temporary leases): only under the dev harness's selftest.</summary>
        internal static bool Invasive => Config.Testing && !liveRun;

        /// <summary>A list a check prints for reading (the safe scrap list): in the selftest and a typed cwp_board check, not in the automatic one.</summary>
        private static bool Listing => !liveRun || !BoardConsole.Automatic;

        /// <summary>The last live check's counts: passes, groups without anything to check, failures; Ran false: it didn't run (no round, not the server).</summary>
        internal static (bool Ran, int Pass, int None, int Fail) LastLive { get; private set; }

        /// <summary>Round start (Outcomes' reset): the last round's counts are not this round's.</summary>
        internal static void ForgetLive() => LastLive = (false, 0, 0, 0);

        /// <summary>
        /// One live check, in one go or (2.26.0, &lt;Board livecheck="spread"&gt;) a group at a step. Between two steps the features run,
        /// and what they do must never count as the check's: its counts are its own, and <see cref="live"/> is set inside a step only.
        /// </summary>
        private sealed class LiveRun
        {
            /// <summary>The passes and failures so far.</summary>
            private int passed, failures;
            /// <summary>The groups without anything to check, and those with a failure.</summary>
            public readonly List<string> None = new List<string>(), Failed = new List<string>();
            /// <summary>2.22.6.1 (R1, selfcheck-7): the failures already counted (name and detail).</summary>
            public readonly HashSet<string> Seen = new HashSet<string>();

            /// <summary>Runs one or all groups: their passes and failures are taken out of the harness's counters into this check's.</summary>
            public void Step(Action groups)
            {
                int savedPass = pass, savedFail = fail;
                long started = Perf.Begin();
                live = this;
                try { groups(); }
                finally
                {
                    live = null;
                    passed += pass - savedPass;
                    failures += fail - savedFail;
                    pass = savedPass;
                    fail = savedFail;
                    Perf.End(livePerf ??= Perf.Diagnostic("自檢"), started);
                }
            }

            /// <summary>The check is over: its counts for the round's report (<see cref="LastLive"/>), and the summary line.</summary>
            public string Finish()
            {
                LastLive = (true, passed, None.Count, failures);
                return $"[CWP 自檢] 2.21 檢查：通過 {passed}、沒對象 {None.Count}{(None.Count > 0 ? $"（{string.Join("、", None)}）" : "")}、" +
                    $"失敗 {failures}{(Failed.Count > 0 ? $"（{string.Join("、", Failed)}；失敗的項目見上面的紅字）" : "")}";
            }
        }

        /// <summary>cwp_board check: every 2.21 package's smoke check on this round, read-only; returns the summary line.</summary>
        internal static string LiveCheck()
        {
            // Not run (not the server, no round): the last run's counts stay (the round report's [CWP RESULT] uses them).
            if (!Config.IsAuthority) { return "[CWP 自檢] 只在伺服器（或單人遊戲）上跑"; }
            var sub = Submarine.MainSub;
            if (sub == null) { return "[CWP 自檢] 沒有進行中的回合"; }
            var run = new LiveRun();
            run.Step(() =>
            {
                foreach (var (name, group) in Groups(sub)) { Group(run, name, group); }
            });
            return run.Finish();
        }

        /// <summary>
        /// 2.26.0: the same check a group at a step (a <see cref="Spread"/> job); the last step hands its summary line to
        /// <paramref name="done"/>. A round that ends before gives none: the round's end runs the whole check.
        /// </summary>
        internal static IEnumerator LiveSteps(Action<string> done)
        {
            var sub = Submarine.MainSub;
            if (!Config.IsAuthority || sub == null) { yield break; }
            var run = new LiveRun();
            foreach (var (name, group) in Groups(sub))
            {
                if (Submarine.MainSub != sub) { yield break; }
                BoardConsole.RunAutomatically(() => run.Step(() => Group(run, name, group)));
                yield return null;
            }
            done?.Invoke(run.Finish());
        }

        /// <summary>Every package's group, in order.</summary>
        private static IEnumerable<(string Name, Action Run)> Groups(Submarine sub)
        {
            // 2.22.3 C0 (§3.7): with CWP's patches off for the round (enabled="false") nothing else ran: only the settings
            // menu's group (its master-gate check) is meaningful.
            if (Modules.Gated)
            {
                yield return ("設定選單", SettingsSmoke);
                yield break;
            }
            // 2.22.3 review (pressure-11): the pure domain rules on the live snapshot, first as before C0 moved the groups here.
            yield return ("領域規則", DomainSmoke);
            yield return ("工作板", BoardSmoke);
            yield return ("名冊", RosterSmoke);
            yield return ("空閒判斷", SweepSmoke);
            yield return ("救治", CareSmoke);
            yield return ("崗位", () => StationsSmoke(sub));
            yield return ("心智", MindsSmoke);
            yield return ("顧爐", FuelWardenSmoke);
            yield return ("安全拆解", EmptiesLiveSmoke);
            yield return ("2.21.3 修正", FixesSmoke);
            yield return ("醫藥", () => { MedicineSmoke(); CareBoardSmoke(); DoseSmoke(); }); // 2.21.1 醫療 hotfix: every harmful affliction's treatments, on this round's content (DevTest.MedicineSmoke); 2.22.6: care on the board (DevTest.CareBoardSmoke); 2.22.8 K6: the dose checks (DevTest.DamageWorkSmoke)
            yield return ("近身協同", CloseCombatSmoke); // 2.21.3 A: fire coordination in a tangle (DevTest.CloseCombatSmoke)
            yield return ("戰備換裝", GearSmoke); // 2.21.3 B: the combat loadout's bands, routes, homes and records (DevTest.GearSmoke)
            yield return ("裝備評分", WearRatingSmoke); // 2.21.3 C: armour ratings on this round's content (DevTest.WearRatingSmoke)
            yield return ("全船矩陣", MatrixSmoke); // 2.22.0 P1: 14 domains × 5 stages all declared (DevTest.MatrixSmoke)
            yield return ("帳本", LedgerSmoke); // 2.22.0 P2: the ledger = the old clocks, the item scan (DevTest.LedgerSmoke)
            yield return ("相容與不變式", InvariantSmoke); // 2.22.0 P3: bindings, the Lua sentinel's hook, the monitors (DevTest.InvariantSmoke)
            yield return ("船況修正", ShipSmoke); // 2.22.0 P4: ballast, ascend, air, the casualty machine (DevTest.ShipSmoke)
            yield return ("母港", HomePortSmoke); // 2.22.1 P1: the home loop, the watch, the backlog, the rest (DevTest.HomePortSmoke)
            yield return ("玩家要求", RequestSmoke); // 2.22.1 P2: chat, item match, take gate, fabricator help (DevTest.RequestSmoke)
            yield return ("庫存目標", StockSmoke); // 2.22.1 P3: targets, crafting, the decon bin (DevTest.StockSmoke)
            yield return ("哨站", HarborSmoke); // 2.22.1 P4: spares, surplus, tidy, summary, the home domain (DevTest.HarborSmoke)
            yield return ("紀錄、設定與相容", OpsSmoke); // 2.22.2 K1: logging, settings, mod safety, integrations (DevTest.OpsSmoke)
            yield return ("工作板經濟", EconomySmoke); // 2.22.2 K2: layers, risk caps, paths, dead letters, the helm (DevTest.EconomySmoke)
            yield return ("敵我、補丁與敵船", PatchSmoke); // 2.22.2 K3: patch diet, Sides, the enemy vessel (DevTest.PatchSmoke)
            yield return ("執行器與戰後", ActuatorSmoke); // 2.22.2 K4: actuator, labels, jobs, checklist, salvage (DevTest.ActuatorSmoke)
            yield return ("設定選單", SettingsSmoke); // 2.22.3 K2: labels, tabs, presets, round trip, access, master gate, wire (DevTest.SettingsSmoke)
            yield return ("撤離", () => { EvacSmoke(); EvacCarrySmoke(); }); // 2.22.3 K3: evacuation plans and routes, pressure door jobs, held-open doors (DevTest.EvacSmoke); 2.22.6: the kept carry (DevTest.CareBoardSmoke)
            yield return ("電力", () => { PowerSmoke(); PowerFeedSmoke(); }); // 2.22.3 K4: one cause per starved important load, consistent with the grid (DevTest.PowerSmoke); 2.22.8 K3: PowerFeed (DevTest.DamageWorkSmoke)
            yield return ("效能", PerfSmoke); // 2.22.4 K1: phases, no lazy run, the sliced scan, the frame mark (DevTest.PerfSmoke)
            yield return ("狀態機", StateMachineSmoke); // 2.22.4 K2: specs, crew machines, lease mirrors, the monotone rule (DevTest.StateMachineSmoke)
            yield return ("事故", IncidentSmoke); // 2.22.4 K3: breach and fire incidents against the hulls (DevTest.IncidentSmoke)
            yield return ("開放水域", WaterSmoke); // 2.22.5 K1: open-water calls through the board, shadow diff, danger (DevTest.WaterSmoke)
            yield return ("收尾", RecoverySmoke); // 2.22.5 K2: recovery machines, checklists, door restore (DevTest.RecoverySmoke)
            yield return ("查看", ClueSmoke); // 2.22.5 K4: clue machine, survey jobs, readiness reports (DevTest.ClueSmoke)
            yield return ("出艙救援", OutsideRescueSmoke); // 2.22.6: rescue runs end with a line and a reason (DevTest.CareBoardSmoke)
            yield return ("物流", LogisticsSmoke); // 2.22.7 K1: I6 rows, gaps to work or advice, one writer, one target source; K4: home facts (DevTest.LogisticsSmoke)
            yield return ("執行器", ExecutorSmoke); // 2.22.7 K2: one trip table, no silent replacement, placing failures (DevTest.Wave2Smoke)
            yield return ("雜務", ChoresSmoke); // 2.22.7 K2: no feature picks its own bot, pinned jobs (DevTest.Wave2Smoke)
            yield return ("拾回", () => SalvageSites.SelfCheck(Check)); // 2.22.7 K3: ownership, hostiles, live wreck AI, heavy suits (SalvageSites.SelfCheck)
            yield return ("火場", FireTeamSmoke); // 2.22.8 K1: leases granted by the board, unstaffed has a reason, vanilla loop at 0 (DevTest.DamageWorkSmoke)
            yield return ("門", DoorJobSmoke); // 2.22.8 K2: one writer per door, player touch, lease = winner, every change explained (DevTest.DamageWorkSmoke)
            yield return ("反應爐", ReactorOwnerSmoke); // 2.22.8 K3: one owner per reactor, Override false, no spent rod left (DevTest.DamageWorkSmoke)
            yield return ("焊補", SealSmoke); // 2.22.8 K4: a Seal offer per breach, no errand 11/17, stalls replaced (DevTest.DamageWorkSmoke)
            yield return ("認領", ClaimSmoke); // 2.22.8 K4: no ClaimBook hold or RosterSweep claim where the board decides (DevTest.DamageWorkSmoke)
            yield return ("戰鬥協助", CombatAssistSmoke); // 2.22.8 K5: the second gunner's grace (DevTest.DamageWorkSmoke)
            yield return ("好彈", PreciousSmoke); // 2.26.0: no precious round shot at small fry by a bot (DevTest.PreciousRounds)
            // 2.22.9 (integrator, §10.3): off means vanilla (DevTest.OffVanillaSmoke).
            yield return ("舊路徑", OldPathSmoke);
            yield return ("派工", OriginSmoke);
            yield return ("手術", () => { SurgeryBoardSmoke(); SurgerySupplySmoke(); }); // 2.22.10.2 C0: K2 fills SurgerySupplySmoke (DevTest.SurgerySupply.cs)
            yield return ("留船", KeepAboardSmoke);
            yield return ("潛水裝", SuitHoldSmoke);
            yield return ("設定", RetiredSettingsSmoke);
            // 2.22.10 (integrator, §10.3; NOTES-K1 §1.1, NOTES-K3 §5): the board's invariants V1-V4, the timers, the reason ids and
            // line tables, the departure recall.
            yield return ("不變式", () => WorkBoard.InvariantCheck(Check));
            yield return ("計時器", () => Cadence.SelfCheck(Check));
            yield return ("文字", () => WorkBoard.TextCheck(Check));
            yield return ("守站", StationDefenceSmoke); // 2.23.0 K2: the alarm and the chores it stops (DevTest.StationDefenceSmoke)
            yield return ("出港", DepartureSmoke);
            // 2.22.10.2 (C0, SPEC-2.22.10.2 §4): the one supply rule (K1, DevTest.SupplyChecks.cs) and Neurotrauma's data as the
            // source (K4, DevTest.NtDataChecks.cs). Each package fills its group; a group nobody fills is removed at the settle.
            yield return ("物資", SupplySmoke);
            yield return ("NT 契約", NtDataSmoke);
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
        private static void Group(LiveRun check, string name, Action run)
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
            if (fail > f0) { check.Failed.Add(name); }
            else if (pass == p0) { check.None.Add(name); }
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
