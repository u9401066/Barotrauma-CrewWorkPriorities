// 2.27.0 (R8): the ship's 14 domains of 2.22.0 (App/Domains, their five stages and cwp_matrix) as the one list they came to: of
// their 70 cells 61 only said a sentence. Called by Wiring, once a second.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 全船帳本這一秒的一輪: the players' touches, then the features' clocks and stocks into the ship's ledger, sealed; the answers
    /// to them (needs, or "nobody can"), published; the report last. The order matters: an answer reads this second's countdowns,
    /// and the air need starts damage control in the same second. Each call runs in its own try, and three errors in a row take
    /// that one call out for the round (one red line): a report that fails never stops a need.
    /// </summary>
    internal static partial class ShipPicture
    {
        /// <summary>What starts over with a round: the shared walks of the items, the players' touches, the machines' runs.</summary>
        internal static Module Register() => new Module("全船領域")
        {
            Reset = () => { ItemScan.Reset(); PlayerTouch.Reset(); },
            Begin = MachineWatch.ForgetRuns,
        };

        /// <summary>Errors in a row that take a call out for the round.</summary>
        private const int StrikeLimit = 3;
        /// <summary>The calls run at most this often (seconds; a forced WorldState refresh doesn't run them twice).</summary>
        private const double TickGap = 0.9;

        /// <summary>The calls in their order: what writes the ledger, then what answers it, then what is said about it.</summary>
        private static readonly (string Name, Action<double> Run)[] calls =
        {
            ("空氣", DamageControl.LedgerAir),
            ("致命水壓", SuitRun.LedgerPressure),
            ("淹水", DamageControl.LedgerFlood),
            ("浮力和深度", DamageControl.LedgerHull),
            ("電池", DamageControl.LedgerPower),
            ("庫存", StockLedger.Count),
            ("空氣需求", Dispatch.AirRespond),
            ("上浮", HelmWatch.AscendStage),
            ("庫存需求", StockLedger.Respond),
            ("傷兵", Casualty.RecoverStage),
            ("空氣通報", SubAlert.AirReport),
        };
        /// <summary>The first call that answers (the stocks and countdowns are sealed before it), and the first that reports (the needs are published before it).</summary>
        private const int Answers = 6, Reports = 10;

        /// <summary>Each call's errors in a row.</summary>
        private static int[] strikes => Mine.strikes;
        /// <summary>Game seconds of the last tick.</summary>
        private static ref double lastTick => ref Mine.lastTick;
        /// <summary>What a tick costs.</summary>
        private static Perf.Slot perf;

        /// <summary>The calls that are out for the round, by name (the self check).</summary>
        internal static IEnumerable<string> Out => calls.Where((c, i) => strikes[i] >= StrikeLimit).Select(c => c.Name);

        /// <summary>
        /// Once a second, from WorldState.Refreshed after the dispatch and before the board's tick. Only the server (or single
        /// player) in a round.
        /// </summary>
        public static void Tick()
        {
            if (!Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = GameClock.Now;
            if (now - lastTick < TickGap && now >= lastTick) { return; }
            lastTick = now;
            long started = Perf.Begin();
            try
            {
                PlayerTouch.Refresh(now);
                ShipLedger.Begin(now);
                for (int i = 0; i < calls.Length; i++)
                {
                    if (i == Answers) { ShipLedger.Seal(); }
                    if (i == Reports) { ShipLedger.Publish(); }
                    Run(i, now);
                }
            }
            catch (Exception e) { ModLog.Error("全船領域", e); }
            finally { Perf.End(perf ??= Perf.Part("全船領域"), started); }
        }

        /// <summary>One call in its own try: an error is a strike, at the limit it is out for the round.</summary>
        private static void Run(int i, double now)
        {
            if (strikes[i] >= StrikeLimit) { return; }
            var (name, run) = calls[i];
            try
            {
                run(now);
                strikes[i] = 0;
            }
            catch (Exception e)
            {
                ModLog.Error($"全船領域「{name}」", e);
                if (++strikes[i] < StrikeLimit) { return; }
                Journal.Problem($"全船領域「{name}」連續 {StrikeLimit} 次出錯（{e.GetType().Name}：{e.Message}），本回合停用");
            }
        }
    }
}
