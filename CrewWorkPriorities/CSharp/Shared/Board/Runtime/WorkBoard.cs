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
        /// <summary>Not even computed: vanilla decides every kind (2.22.9 D1).</summary>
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
    /// authority only; exceptions count strikes per kind, and every owner's board code runs through <see cref="Guard"/>.
    /// 2.22.9 (K1, SPEC-2.22.9 §3.1, D1, D-9.7): three strikes in a row isolate that kind for the round (<see cref="Isolate"/>:
    /// not decided, not computed, its leases ended <see cref="EndCause.Isolated"/>, one red line), so vanilla's own objectives
    /// do that work; three ticks of Compute in a row hand the whole board to vanilla. There is no 2.20.7 path left to fall
    /// back to (Official v1.15.40.0 AIObjectiveManager.cs:108-131, R-9.1: the bot's own loop objectives are what remains).
    /// </summary>
    internal static partial class WorkBoard
    {
        /// <summary>The module: what it forgets between rounds and its &lt;Board&gt; settings (its 1 Hz decisions run from WorldState.Refreshed, see <see cref="Compute"/>; its actions from Heartbeat, see <see cref="Apply"/>).</summary>
        internal static Module Register() => new Module("工作板")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Board", Settings.Load) }
        };

        /// <summary>The round-only override of &lt;Board mode&gt; (cwp_board on|off|shadow); null: the setting.</summary>
        private static BoardMode? modeOverride;
        /// <summary>Round-only overrides per kind (cwp_board on|off|shadow &lt;kind&gt;).</summary>
        private static readonly Dictionary<WorkKind, BoardMode> kindOverride = new Dictionary<WorkKind, BoardMode>();
        /// <summary>Exceptions in a row per kind (reset by a clean tick).</summary>
        private static readonly Dictionary<WorkKind, int> strikes = new Dictionary<WorkKind, int>();
        /// <summary>Kinds isolated for the round (handed to vanilla: <see cref="Isolate"/>).</summary>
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

        /// <summary>The board decides this kind (mode on, the kind listed, not in shadow, not isolated).</summary>
        public static bool IsOn(WorkKind kind) => Active && Mode == BoardMode.On && Listed(kind) && !Isolated(kind) && !Shadowed(kind);

        /// <summary>
        /// The board only computes and logs this kind (the mode or the kind's shadow switch); vanilla acts. An isolated kind is
        /// neither on nor in shadow: it is not computed at all (2.22.9 K1, §3.1).
        /// </summary>
        public static bool IsShadow(WorkKind kind) =>
            Active && kind != WorkKind.None && !Isolated(kind) && !(kindOverride.TryGetValue(kind, out var m) && m == BoardMode.Off) &&
            ((Mode == BoardMode.Shadow && Listed(kind)) || Shadowed(kind));

        /// <summary>
        /// The kind is on the board in some mode (listed in kinds or switched on; the request kinds follow their parents, unless
        /// switched off themselves: cwp_board off help). 2.22.9 (K1, D-9.8): the four 2.20 claim kinds are always listed
        /// (&lt;Board claims&gt; is retired), unless switched off for the round.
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
                    return !kindOverride.TryGetValue(kind, out var m) || m != BoardMode.Off;
            }
            if (kindOverride.TryGetValue(kind, out var mode)) { return mode != BoardMode.Off; }
            return Settings.Kinds.Contains(kind);
        }

        /// <summary>The kind itself was switched off for the round (cwp_board off &lt;kind&gt;).</summary>
        private static bool SwitchedOff(WorkKind kind) => kindOverride.TryGetValue(kind, out var m) && m == BoardMode.Off;

        /// <summary>
        /// 2.22.9 (K1, §3.1): the kind (or the parent it follows) is isolated for the round: a help request goes with its
        /// treatment, a relief with both kinds it relieves.
        /// </summary>
        private static bool Isolated(WorkKind kind)
        {
            if (struck.Count == 0) { return false; }
            if (struck.Contains(kind)) { return true; }
            return kind switch
            {
                WorkKind.Help => struck.Contains(WorkKind.Treat),
                WorkKind.Relief => struck.Contains(WorkKind.Watch) && struck.Contains(WorkKind.Fuel),
                _ => false,
            };
        }

        /// <summary>The kind (or its parent) is in shadow by the round's switch or &lt;Board shadow&gt;.</summary>
        private static bool Shadowed(WorkKind kind)
        {
            switch (kind)
            {
                case WorkKind.Help: if (Shadowed(WorkKind.Treat)) { return true; } break;
                case WorkKind.Relief: if (Shadowed(WorkKind.Watch) && Shadowed(WorkKind.Fuel)) { return true; } break;
            }
            if (kindOverride.TryGetValue(kind, out var mode)) { return mode == BoardMode.Shadow; }
            return Settings.Shadow.Contains(kind);
        }

        /// <summary>Switches the board or one kind at run time (cwp_board on|off|shadow [kind]); round-only (the file isn't written); returns the line to print.</summary>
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
            if (boardStruck) { return "關（連續出錯，本回合交給原版）"; }
            var on = new List<string>();
            var shadow = new List<string>();
            var isolated = new List<string>();
            foreach (var k in WorkKinds.Granted)
            {
                // The two suit kinds read as one word when they go together.
                if (k == WorkKind.StowSuit && IsOn(WorkKind.SuitUp) == IsOn(k) && IsShadow(WorkKind.SuitUp) == IsShadow(k)) { continue; }
                string label = k == WorkKind.SuitUp && IsOn(WorkKind.StowSuit) == IsOn(k) && IsShadow(WorkKind.StowSuit) == IsShadow(k) ? "穿／收潛水衣" : WorkKinds.Label(k);
                if (IsOn(k)) { on.Add(label); }
                else if (IsShadow(k)) { shadow.Add(label); }
                else if (Isolated(k)) { isolated.Add(label); }
            }
            string words = Mode switch { BoardMode.Off => "關（全部交給原版）", BoardMode.Shadow => "影子（只算不做）", _ => "開" };
            if (Mode == BoardMode.Off) { return words; }
            return $"{words}（{(on.Count > 0 ? string.Join("、", on) : "沒有種類")}）{(shadow.Count > 0 ? $"｜影子：{string.Join("、", shadow)}" : "")}" +
                $"{(isolated.Count > 0 ? $"｜本回合交給原版：{string.Join("、", isolated)}" : "")}";
        }

        /// <summary>The kinds the console lists: what 2.21.0 grants, then the requests and claims.</summary>
        internal static readonly WorkKind[] AllKinds = WorkKinds.Granted.Concat(new[] { WorkKind.Help, WorkKind.Cover, WorkKind.FireTeam, WorkKind.DamageDuty, WorkKind.DoorJob, WorkKind.Errand }).ToArray();

        /// <summary>A mode in words.</summary>
        private static string ModeWords(BoardMode mode) => mode switch { BoardMode.Off => "關", BoardMode.Shadow => "影子", _ => "開" };

        /// <summary>The kind a request kind follows (None: itself).</summary>
        private static WorkKind Parent(WorkKind kind) => kind == WorkKind.Help ? WorkKind.Treat : WorkKind.None;

        /// <summary>
        /// Transitional (2.22.9 K1): the three-argument form the K2-K4 owners still call until their merges drop the argument;
        /// <paramref name="legacy"/> never runs (D1: no 2.20.7 delegate is left; off, shadow, a fault or an isolated kind
        /// leaves vanilla's objectives in charge). Deleted at the K1 merge once LINT R36 shows no caller (NOTES-K1).
        /// </summary>
        public static void Guard(WorkKind kind, Action board, Action legacy) => Guard(kind, board);

        /// <summary>
        /// 2.22.9 (SPEC-2.22.9 §3.1): runs an owner's board code for <paramref name="kind"/> when the kind is on; an exception
        /// counts a strike (the third in a row isolates the kind: <see cref="Isolate"/>). No legacy delegate: off, shadow or
        /// isolated, the owner's own <c>if (!WorkBoard.IsOn(kind)) { return; }</c> leaves vanilla's objectives in charge.
        /// </summary>
        public static void Guard(WorkKind kind, Action board)
        {
            if (board == null || !IsOn(kind)) { return; }
            try { board(); }
            catch (Exception e) { Strike(kind, e); }
        }

        /// <summary>
        /// 2.22.9 (K1, SPEC-2.22.9 §3.1, D-9.7): the shared isolation of a strike-out and Actuator.Miss. The kind is isolated for
        /// the round (IsOn and IsShadow false: not decided, not computed), its leases (and its request kinds') end
        /// <see cref="EndCause.Isolated"/>, one red line (board.isolated) names the kind and why, and the round line counts it.
        /// Vanilla's own objectives do the work from here (R-9.1).
        /// </summary>
        public static void Isolate(WorkKind kind, string why)
        {
            if (kind == WorkKind.None || !struck.Add(kind)) { return; }
            NoteIsolated(kind, why);
            Journal.Problem(Lines.Get("board.isolated", $"{WorkKinds.Label(kind)}連續出錯，本回合交給原版：{why}。", ("kind", WorkKinds.Label(kind)), ("why", why ?? "")));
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
            Isolate(kind, e != null ? $"{n} 次，{e.GetType().Name} {e.Message}" : $"{n} 次");
        }

        /// <summary>Exceptions in a row counted against a kind now (the smoke check's fault injection reads it).</summary>
        internal static int StrikesOf(WorkKind kind) => strikes.TryGetValue(kind, out int n) ? n : 0;

        /// <summary>The kind is isolated for the round (handed to vanilla after strikes or actuator misses).</summary>
        internal static bool StruckOut(WorkKind kind) => Isolated(kind);

        /// <summary>Forgets a kind's strikes (after the smoke check's own fault injection, so the test leaves nothing behind).</summary>
        internal static void Forgive(WorkKind kind)
        {
            strikes.Remove(kind);
            struck.Remove(kind);
            struckThisTick.Remove(kind);
            isolations.RemoveAll(x => x.Kind == kind);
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
            ResetIsolated();
        }
    }
}
