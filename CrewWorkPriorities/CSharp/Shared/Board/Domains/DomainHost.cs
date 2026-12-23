// contract 2.22.0 (base commit). Owner after fan-out: P1 matrix. Connected by the base: Wiring hands it App/Domains/
// DomainList.Create() and calls Tick after Dispatch.Refresh, before WorkBoard.Compute; ModuleList lists its Register.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 全船領域的執行器 (2.22 design §3.2, §3.10): runs every <see cref="ShipDomain"/> once a second without knowing any of
    /// them (the board never names a feature): the Detect stages write this second's ledger, which is then sealed; Prepare,
    /// Respond and Recover raise needs, which are then published; Report speaks last. Each stage of each domain runs in its
    /// own try: an exception or an unanswered stage is one strike, three in a row take that one cell out for the round
    /// (<see cref="StageState.Faulted"/>, one red line); a Report failing never stops a Respond. Every answer is kept for
    /// cwp_matrix and the self check.
    /// </summary>
    internal static partial class DomainHost
    {
        /// <summary>The host's own module: the round reset (no hook, no patch, no settings).</summary>
        internal static Module Register() => new Module("全船領域")
        {
            Reset = Reset,
        };

        /// <summary>Consecutive strikes that take a cell out for the round.</summary>
        internal const int StrikeLimit = 3;
        /// <summary>The stages run at most this often (seconds; a forced WorldState refresh doesn't run them twice).</summary>
        private const double TickGap = 0.9;
        /// <summary>The stages in the order of one tick.</summary>
        private static readonly ShipStage[] Middle = { ShipStage.Prepare, ShipStage.Respond, ShipStage.Recover };
        /// <summary>The number of stages.</summary>
        internal const int Stages = 5;

        /// <summary>The domains, in the order they run (App/Domains/DomainList).</summary>
        private static IReadOnlyList<ShipDomain> domains = Array.Empty<ShipDomain>();
        /// <summary>Each cell's last answer, [domain, stage].</summary>
        private static ref Stage[,] last => ref Mine.last;
        /// <summary>Each cell's consecutive strikes, [domain, stage].</summary>
        private static ref int[,] strikes => ref Mine.strikes;
        /// <summary>Game seconds of the last tick.</summary>
        private static ref double lastTick => ref Mine.lastTick;
        /// <summary>The host's perf part.</summary>
        private static Perf.Slot perf;

        /// <summary>The domains, in the order they run.</summary>
        public static IReadOnlyList<ShipDomain> All => domains;

        /// <summary>Game seconds of the last tick (−infinity: none this round).</summary>
        public static double LastTick => lastTick;

        /// <summary>Once, at start-up (Wiring): the domains to run. The crew's first state may be made already, for no domain; a round's is made for these.</summary>
        public static void Use(IReadOnlyList<ShipDomain> list)
        {
            domains = list ?? Array.Empty<ShipDomain>();
            last = new Stage[domains.Count, Stages];
            strikes = new int[domains.Count, Stages];
        }

        /// <summary>A cell's last answer (default: not run yet this round).</summary>
        public static Stage Last(int domain, ShipStage stage) =>
            domain >= 0 && domain < domains.Count ? last[domain, (int)stage] : default;

        /// <summary>
        /// Once a second, from WorldState.Refreshed after the dispatch and before the board's tick: the touches, the Detect
        /// stages, seal, the middle stages, publish, the Report stages. Only the server (or single player) in a round.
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
                for (int i = 0; i < domains.Count; i++) { Run(i, ShipStage.Detect, now); }
                ShipLedger.Seal();
                foreach (var stage in Middle)
                {
                    for (int i = 0; i < domains.Count; i++) { Run(i, stage, now); }
                }
                ShipLedger.Publish();
                for (int i = 0; i < domains.Count; i++) { Run(i, ShipStage.Report, now); }
            }
            catch (Exception e) { ModLog.Error("全船領域", e); }
            finally { Perf.End(perf ??= Perf.Part("全船領域"), started); }
        }

        /// <summary>One cell in its own try: its answer is kept; an exception or no answer is a strike; at the limit it is out for the round.</summary>
        private static void Run(int i, ShipStage stage, double now)
        {
            var domain = domains[i];
            int s = (int)stage;
            if (strikes[i, s] >= StrikeLimit) { return; }
            string why = null;
            try
            {
                var answer = Call(domain, stage, now);
                if (answer.Answered)
                {
                    last[i, s] = answer;
                    strikes[i, s] = 0;
                    return;
                }
                why = "沒有回答";
            }
            catch (Exception e)
            {
                ModLog.Error($"全船領域「{domain.Name}」{Stage.Words(stage)}", e);
                why = $"{e.GetType().Name}：{e.Message}";
            }
            if (++strikes[i, s] < StrikeLimit) { return; }
            last[i, s] = Stage.Faulted($"連續 {StrikeLimit} 次出錯，本回合停用（{why}）");
            Journal.Problem($"全船領域「{domain.Name}」的{Stage.Words(stage)}連續 {StrikeLimit} 次出錯（{why}），本回合停用這一格");
        }

        /// <summary>Calls one stage with its own context (contexts are ref structs: built here, never kept).</summary>
        private static Stage Call(ShipDomain d, ShipStage stage, double now) => stage switch
        {
            ShipStage.Prepare => d.Prepare(new PrepareContext(now, d.Name)),
            ShipStage.Detect => d.Detect(new DetectContext(now, d.Name)),
            ShipStage.Respond => d.Respond(new RespondContext(now, d.Name)),
            ShipStage.Recover => d.Recover(new RecoverContext(now, d.Name)),
            _ => d.Report(new ReportContext(now, d.Name)),
        };

        /// <summary>Round start: every cell answers afresh, no strike carries over; the ledger, the scan, the touches, the writes and every tracked machine's runs are forgotten.</summary>
        private static void Reset()
        {
            last = new Stage[domains.Count, Stages];
            strikes = new int[domains.Count, Stages];
            lastTick = double.NegativeInfinity;
            ShipLedger.Reset();
            ItemScan.Reset();
            PlayerTouch.Reset();
            Actuate.Reset();
            MachineWatch.ResetAll();
        }
    }
}
