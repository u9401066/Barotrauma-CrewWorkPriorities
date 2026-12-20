// contract 2.21.0 (base commit, revision 2), filled by WP2 core-runtime: modes and switches (round-only overrides of
// <Board>), per-kind strikes, Guard, the snapshot and the round reset. Compute: WorkBoard.Compute.cs; the clearing:
// WorkBoard.Clearing.cs; the backlog: WorkBoard.Backlog.cs; Apply and the queue: WorkBoard.Apply.cs.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The board's mode, for all of it or one kind (&lt;Board mode&gt;, cwp_board on|off|shadow [kind]).</summary>
    internal enum BoardMode
    {
        /// <summary>Not even computed: vanilla decides every kind (2.22.9 D1; before, each kind's 2.20.7 code).</summary>
        Off,
        /// <summary>Computed and logged (what it would grant), nothing applied: vanilla decides (2.22.9 D-9.6).</summary>
        Shadow,
        /// <summary>The board decides for the kinds that are on.</summary>
        On,
    }

    /// <summary>
    /// The crew work board's runtime (2.21.0, DESIGN D.4 adapted). Two halves, because WorldState.Refresh (and so
    /// Refreshed) also runs inside vanilla's target loops (a RescueAll IsValidTargetForAI postfix, another bot's update):
    /// <see cref="Compute"/>, once a second at the end of WorldState.Refreshed, only reads and decides (roster, chart, feed
    /// and lease sweeps, minds, clearing, sequencer, backlog, invariants) into a queue of actions; <see cref="Apply"/>, from
    /// each bot's SortObjectives prefix before the modules run, carries out that bot's queued actions (the kinds' OnGrant,
    /// OnPark, OnResume, OnEnd: creating, binding and removing objectives) and the board-wide ones. Game thread only,
    /// authority only; exceptions count strikes per kind (three in a row → that kind in shadow for the round, red line;
    /// three ticks of Compute in a row → the whole board), and every owner's board code runs through <see cref="Guard"/>
    /// so a failure falls back to its 2.20.7 path in the same tick. 2.22.9 (C0, SPEC-2.22.9 §3.1, §4.2): the words say 交給原版;
    /// the two-argument Guard and <see cref="Isolate"/> are the contract K1 makes the only path (R36 counts the three-argument one).
    /// </summary>
    internal static partial class WorkBoard
    {
        /// <summary>The module: what it forgets between rounds and its &lt;Board&gt; settings (its 1 Hz decisions run from WorldState.Refreshed, see <see cref="Compute"/>; its actions from Heartbeat, see <see cref="Apply"/>).</summary>
        internal static Module Register() => new Module("工作板")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Board", Settings.Load) }
        };

        /// <summary>The round-only override of &lt;Board mode&gt; (cwp_board on|off|shadow, cwp_board legacy); null: the setting.</summary>
        private static BoardMode? modeOverride;
        /// <summary>Round-only overrides per kind (cwp_board on|off|shadow &lt;kind&gt;).</summary>
        private static readonly Dictionary<WorkKind, BoardMode> kindOverride = new Dictionary<WorkKind, BoardMode>();
        /// <summary>Exceptions in a row per kind (reset by a clean tick).</summary>
        private static readonly Dictionary<WorkKind, int> strikes = new Dictionary<WorkKind, int>();
        /// <summary>Kinds struck out for the round (shadow).</summary>
        private static readonly HashSet<WorkKind> struck = new HashSet<WorkKind>();
        /// <summary>Kinds that had an exception since the last tick.</summary>
        private static readonly HashSet<WorkKind> struckThisTick = new HashSet<WorkKind>();
        /// <summary>Compute failed this many ticks in a row.</summary>
        private static int computeFailures;
        /// <summary>The whole board struck out for the round.</summary>
        private static bool boardStruck;

        /// <summary>The mode in effect (the round-only override, else the setting).</summary>
        internal static BoardMode Mode => modeOverride ?? Settings.Mode;

        /// <summary>The board computes anything at all (authority, CWP on, mode not off, no three strikes of the whole board).</summary>
        public static bool Active => Config.IsAuthority && Config.Enabled && Mode != BoardMode.Off && !boardStruck;

        /// <summary>The board decides this kind (mode on, the kind listed and not in shadow, not struck out).</summary>
        public static bool IsOn(WorkKind kind) => Active && Mode == BoardMode.On && Listed(kind) && !Shadowed(kind);

        /// <summary>The board only computes and logs this kind (shadow: the mode, the kind's shadow switch, or three strikes).</summary>
        public static bool IsShadow(WorkKind kind) =>
            Active && kind != WorkKind.None && !(kindOverride.TryGetValue(kind, out var m) && m == BoardMode.Off) &&
            ((Mode == BoardMode.Shadow && Listed(kind)) || Shadowed(kind));

        /// <summary>
        /// The kind is on the board in some mode (listed in kinds or switched on; the request kinds and claims follow their
        /// parents, unless switched off themselves: cwp_board off help).
        /// </summary>
        private static bool Listed(WorkKind kind)
        {
            switch (kind)
            {
                case WorkKind.None: return false;
                case WorkKind.Help: return !SwitchedOff(kind) && Listed(WorkKind.Treat);
                case WorkKind.Relief: return !SwitchedOff(kind) && (Listed(WorkKind.Watch) || Listed(WorkKind.Fuel));
                case WorkKind.Cover: return Minds.Settings.Refuse && (!kindOverride.TryGetValue(kind, out var c) || c != BoardMode.Off);
                case WorkKind.FireTeam:
                case WorkKind.DamageDuty:
                case WorkKind.DoorJob:
                case WorkKind.Errand:
                    return Settings.Claims && (!kindOverride.TryGetValue(kind, out var m) || m != BoardMode.Off);
            }
            if (kindOverride.TryGetValue(kind, out var mode)) { return mode != BoardMode.Off; }
            return Settings.Kinds.Contains(kind);
        }

        /// <summary>The kind itself was switched off for the round (cwp_board off &lt;kind&gt;).</summary>
        private static bool SwitchedOff(WorkKind kind) => kindOverride.TryGetValue(kind, out var m) && m == BoardMode.Off;

        /// <summary>The kind (or its parent) is in shadow by a switch or struck out.</summary>
        private static bool Shadowed(WorkKind kind)
        {
            if (struck.Contains(kind)) { return true; }
            switch (kind)
            {
                case WorkKind.Help: if (Shadowed(WorkKind.Treat)) { return true; } break;
                case WorkKind.Relief: if (Shadowed(WorkKind.Watch) && Shadowed(WorkKind.Fuel)) { return true; } break;
            }
            if (kindOverride.TryGetValue(kind, out var mode)) { return mode == BoardMode.Shadow; }
            return Settings.Shadow.Contains(kind);
        }

        /// <summary>Switches the board or one kind at run time (cwp_board, cwp_board legacy); round-only (the file isn't written); returns the line to print.</summary>
        public static string SetMode(BoardMode mode, WorkKind kind = WorkKind.None)
        {
            if (kind == WorkKind.None)
            {
                modeOverride = mode;
                if (mode != BoardMode.On) { Leases.ReleaseWhere(null, LeaseEnd.Reset, mode == BoardMode.Off ? "工作板關閉" : "工作板改為影子模式"); }
                if (mode == BoardMode.Off) { WorkFeed.Reset(); }
                if (mode == BoardMode.On && boardStruck) { boardStruck = false; computeFailures = 0; }
                string line = $"[CWP 工作板] 本回合：{ModeLine()}（重開回合後照 priorities.xml）";
                Journal.Note(Journal.Board, line.Substring("[CWP 工作板] ".Length), always: true);
                return line;
            }
            kindOverride[kind] = mode;
            if (mode == BoardMode.On) { struck.Remove(kind); strikes.Remove(kind); }
            else { Leases.ReleaseWhere(l => l.Kind == kind || Parent(l.Kind) == kind, LeaseEnd.Reset, $"{WorkKinds.Label(kind)}改為{ModeWords(mode)}"); }
            string text = $"本回合：{WorkKinds.Label(kind)} {ModeWords(mode)}｜{ModeLine()}";
            Journal.Note(Journal.Board, text, always: true);
            return "[CWP 工作板] " + text;
        }

        /// <summary>"開（救治、抬人…）" or "影子" or "關", for the console and the round-start line.</summary>
        internal static string ModeLine()
        {
            if (!Config.Enabled) { return "關（CWP 停用）"; }
            if (boardStruck) { return "影子（連續出錯，交給原版）"; }
            var on = new List<string>();
            var shadow = new List<string>();
            foreach (var k in WorkKinds.Granted)
            {
                // The two suit kinds read as one word when they go together.
                if (k == WorkKind.StowSuit && IsOn(WorkKind.SuitUp) == IsOn(k) && IsShadow(WorkKind.SuitUp) == IsShadow(k)) { continue; }
                string label = k == WorkKind.SuitUp && IsOn(WorkKind.StowSuit) == IsOn(k) && IsShadow(WorkKind.StowSuit) == IsShadow(k) ? "穿／收潛水衣" : WorkKinds.Label(k);
                if (IsOn(k)) { on.Add(label); }
                else if (IsShadow(k)) { shadow.Add(label); }
            }
            string words = Mode switch { BoardMode.Off => "關（全部交給原版）", BoardMode.Shadow => "影子（只算不做）", _ => "開" };
            if (Mode == BoardMode.Off) { return words; }
            string claims = Listed(WorkKind.FireTeam) ? "｜2.20 的滅火隊、損管、關門、差事登記成租約" : "";
            return $"{words}（{(on.Count > 0 ? string.Join("、", on) : "沒有種類")}）{(shadow.Count > 0 ? $"｜影子：{string.Join("、", shadow)}" : "")}{claims}";
        }

        /// <summary>The kinds the console lists: what 2.21.0 grants, then the requests and claims.</summary>
        internal static readonly WorkKind[] AllKinds = WorkKinds.Granted.Concat(new[] { WorkKind.Help, WorkKind.Cover, WorkKind.FireTeam, WorkKind.DamageDuty, WorkKind.DoorJob, WorkKind.Errand }).ToArray();

        /// <summary>A mode in words.</summary>
        private static string ModeWords(BoardMode mode) => mode switch { BoardMode.Off => "關", BoardMode.Shadow => "影子", _ => "開" };

        /// <summary>The kind a request kind follows (None: itself).</summary>
        private static WorkKind Parent(WorkKind kind) => kind == WorkKind.Help ? WorkKind.Treat : WorkKind.None;

        /// <summary>
        /// Runs an owner's board code for <paramref name="kind"/>; on an exception runs <paramref name="legacy"/> (its 2.20.7
        /// path) in the same tick and counts a strike for the kind. Off or shadow: only <paramref name="legacy"/>.
        /// </summary>
        public static void Guard(WorkKind kind, Action board, Action legacy)
        {
            if (board == null || !IsOn(kind))
            {
                legacy?.Invoke();
                return;
            }
            try { board(); }
            catch (Exception e)
            {
                Strike(kind, e);
                legacy?.Invoke();
            }
        }

        /// <summary>
        /// 2.22.9 (C0, SPEC-2.22.9 §3.1, §4.2): runs an owner's board code for <paramref name="kind"/> when the kind is on; an
        /// exception counts a strike. No legacy delegate: off, shadow or struck out, the owner's own
        /// <c>if (!WorkBoard.IsOn(kind)) { return; }</c> leaves vanilla's objectives in charge.
        /// </summary>
        public static void Guard(WorkKind kind, Action board)
        {
            if (board == null || !IsOn(kind)) { return; }
            try { board(); }
            catch (Exception e) { Strike(kind, e); }
        }

        /// <summary>
        /// 2.22.9 (C0, SPEC-2.22.9 §3.1, §4.2): the shared isolation for a strike-out and Actuator.Miss: the kind is struck out
        /// for the round (IsOn false), its leases end <see cref="EndCause.Isolated"/>, one journal line "&lt;kind&gt; 本回合交給原版：why".
        /// C0 declares it with nothing calling it; K1 routes Strike and Actuator.Miss here and stops solving an isolated kind.
        /// </summary>
        public static void Isolate(WorkKind kind, string why)
        {
            if (kind == WorkKind.None || !struck.Add(kind)) { return; }
            Journal.Problem($"{WorkKinds.Label(kind)} 本回合交給原版：{why}");
            Leases.ReleaseWhere(l => l.Kind == kind || Parent(l.Kind) == kind, LeaseEnd.Reset, "交給原版", EndCause.Isolated);
        }

        /// <summary>Counts an exception against a kind (the executor's and the probes' catches call it).</summary>
        public static void Strike(WorkKind kind, Exception e)
        {
            if (e != null) { ModLog.Error($"工作板（{WorkKinds.Label(kind)}）", e); }
            if (kind == WorkKind.None || struck.Contains(kind)) { return; }
            struckThisTick.Add(kind);
            strikes.TryGetValue(kind, out int n);
            strikes[kind] = ++n;
            if (n < Settings.Strikes) { return; }
            struck.Add(kind);
            Journal.Problem($"{WorkKinds.Label(kind)} 連續 {n} 次出錯，本回合交給原版{(e != null ? $"：{e.GetType().Name} {e.Message}" : "")}");
            Leases.ReleaseWhere(l => l.Kind == kind || Parent(l.Kind) == kind, LeaseEnd.Reset, "連續出錯，交給原版");
        }

        /// <summary>Exceptions in a row counted against a kind now (the smoke check's fault injection reads it).</summary>
        internal static int StrikesOf(WorkKind kind) => strikes.TryGetValue(kind, out int n) ? n : 0;

        /// <summary>The kind is struck out for the round.</summary>
        internal static bool StruckOut(WorkKind kind) => struck.Contains(kind);

        /// <summary>Forgets a kind's strikes (after the smoke check's own fault injection, so the test leaves nothing behind).</summary>
        internal static void Forgive(WorkKind kind)
        {
            strikes.Remove(kind);
            struck.Remove(kind);
            struckThisTick.Remove(kind);
        }

        /// <summary>The kinds without an exception since the last tick start a new count (a clean tick).</summary>
        private static void CleanTick()
        {
            if (strikes.Count == 0) { struckThisTick.Clear(); return; }
            foreach (var k in strikes.Keys.ToList())
            {
                if (!struckThisTick.Contains(k) && !struck.Contains(k)) { strikes.Remove(k); }
            }
            struckThisTick.Clear();
        }

        /// <summary>The board's state now on plain values (smoke checks, dumps, the self-check).</summary>
        public static BoardSnapshot Snapshot()
        {
            var s = new BoardSnapshot { Now = Timing.TotalTime, Strength = Minds.Strength };
            foreach (var e in WorkFeed.Live()) { s.Offers.Add(e.Offer); }
            s.Members.AddRange(Roster.Rows);
            foreach (var l in Leases.Table) { s.Leases.Add(l.ToRow()); }
            s.Bids.AddRange(lastBids);
            return s;
        }

        /// <summary>Forgets everything (round start): feed, leases, roster, chart, journal, strikes, the round's switches.</summary>
        public static void Reset()
        {
            Leases.Reset();
            ClearQueue();
            WorkFeed.Reset();
            Executor.Reset();
            HullChart.Reset();
            Journal.Reset();
            Roster.Reset();
            PlayerWatch.Reset();
            modeOverride = null;
            kindOverride.Clear();
            strikes.Clear();
            struck.Clear();
            struckThisTick.Clear();
            computeFailures = 0;
            boardStruck = false;
            ResetTick();
        }
    }
}
