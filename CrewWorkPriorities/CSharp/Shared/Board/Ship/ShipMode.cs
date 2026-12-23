// contract 2.22.4 C0 (SPEC-2.22.4 §3.3, §4.3). Owner after fan-out: K2. Board layer: names no feature (the signals come from
// App through Signals). 2.22.4 K2: one tracked run of ShipModeMachine stepped once a second (phase 4, after the incident
// book), the derived answers its readers use while <MachineFixes shipmode> is on (Live), the shadow comparison with the
// 2.22.3 answers ("[CWP 船況] 與舊旗標不一致", Detail, counted), the seconds per mode for the round line.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The whole ship's mode (L0, 2.22.4 §3.3): one tracked run of <see cref="ShipModeMachine"/>, stepped once a second from
    /// <see cref="Signals"/> (App/ShipSignalSource.cs), and the answers its readers use instead of the old flags:
    /// <see cref="Crisis"/> (the radio's D7 mode), <see cref="NeedsHands"/> (the station's hands), <see cref="Calm"/> and
    /// <see cref="Quiet"/> (the after-battle gates).
    /// </summary>
    internal static partial class ShipMode
    {
        /// <summary>The journal tag of its lines ("[CWP 船況]", Comms area with SubAlert's lines).</summary>
        private const string Tag = "船況";
        /// <summary>The run's key (there is one ship mode).</summary>
        private const int Key = 1;
        /// <summary>Who the run is about in the journal ("船況 全船：航行 → 戰鬥").</summary>
        private const string Who = "全船";
        /// <summary>The answers are trusted this long after the last tick; older, the readers fall back to the old flags.</summary>
        private const double StaleAfter = 3.0;
        /// <summary>A tick gap longer than this is not counted in the seconds per mode (a pause, a level change).</summary>
        private const double CountGap = 5.0;

        /// <summary>The signals of this second (App/Wiring.cs: ShipSignalSource.Read; null: no source, nothing moves).</summary>
        public static Func<ShipSignals> Signals;

        /// <summary>The tracked run (built on first use, so it registers with the I2 monitor once).</summary>
        private static ref Tracked<ShipModeState, ShipModeEvent> machine => ref Lasting.machine;
        /// <summary>The last signals read.</summary>
        private static ref ShipSignals last => ref Mine.last;
        /// <summary>Since when the signals have called for a lower mode (NaN: they don't).</summary>
        private static ref double quietSince => ref Mine.quietSince;
        /// <summary>Game seconds of the last tick (−∞: none this round).</summary>
        private static ref double tickedAt => ref Mine.tickedAt;
        /// <summary>Seconds spent in each mode this round (index: ShipModeState).</summary>
        private static double[] seconds => Mine.seconds;
        /// <summary>The shadow comparison's answers that disagreed at the last tick (bit 0 crisis, 1 hands, 2 quiet).</summary>
        private static ref int disagreeing => ref Mine.disagreeing;
        /// <summary>2.22.10 (C0, SPEC-2.22.10 §3.6): every ShipGate's answer at the last tick (index: ShipGate).</summary>
        private static bool[] gates => Mine.gates;
        /// <summary>The signals of a quiet ship (no flag, no incident), for the gates before the first tick.</summary>
        private static readonly ShipSignals quietShip = new ShipSignals(false, false, false, false, false, false, false, false, false, false);

        /// <summary>The ship's mode now (Cruising until the machine runs).</summary>
        public static ShipModeState Mode { get => Mine.Mode; private set => Mine.Mode = value; }

        /// <summary>
        /// The readers use the mode's answers: the mode ticked within the last 3 s (2.22.9: shipmode retired, always; a
        /// stopped tick falls back to the old flags). False: the old flags; the mode is still stepped, logged and compared.
        /// </summary>
        public static bool Live => GameClock.Now - tickedAt <= StaleAfter;

        /// <summary>Crisis for the radio (D7): Combat, Flooding or Abandon, an enemy vessel Detected..Recovered, or a dead letter.</summary>
        public static bool Crisis { get => Mine.Crisis; private set => Mine.Crisis = value; }

        /// <summary>The sub needs its hands (the station gate): a hard mode, Alert with a fire or breach open, or the recall.</summary>
        public static bool NeedsHands { get => Mine.NeedsHands; private set => Mine.NeedsHands = value; }

        /// <summary>Calm: docked or cruising with no incident open and no dead letter.</summary>
        public static bool Calm { get => Mine.Calm; private set => Mine.Calm = value; }

        /// <summary>C0 addition, the after-battle gate (ShipModeRules.Quiet: AmmoStock and MedicalCrafting).</summary>
        public static bool Quiet { get => Mine.Quiet; private set => Mine.Quiet = value; }

        /// <summary>
        /// 2.22.10 recheck 2 (r2b-1): a gate's answer from the 2.22.3 flags, for while the mode is not <see cref="Live"/> (App/Wiring:
        /// ShipSignalSource.FlagGate; null: the last tick's answer stands).
        /// </summary>
        public static Func<ShipGate, bool> FlagGate;

        /// <summary>
        /// 2.22.10 (C0, SPEC-2.22.10 §3.6, D-10.6): the ship-wide gate <paramref name="g"/> as computed at the last tick
        /// (ShipModeRules.Gate; up to 1 s old, APPROX A-10.2). Recheck 2 (r2b-1): while the mode is not live (before the first
        /// tick, or its tick faulted) the answer comes from the old flags (<see cref="FlagGate"/>), as every other reader of
        /// the mode falls back, so a fault never freezes a gate open through a boarding or shut for the round. O(1), no allocation.
        /// </summary>
        public static bool Gate(ShipGate g)
        {
            if ((uint)g >= (uint)gates.Length) { return false; }
            return !Live && FlagGate != null ? FlagGate(g) : gates[(int)g];
        }

        /// <summary>The shadow comparison's disagreements this round (each answer counted when it starts to differ).</summary>
        public static int Disagreements { get => Mine.Disagreements; private set => Mine.Disagreements = value; }

        /// <summary>Transitions this round.</summary>
        public static int Changes { get => Mine.Changes; private set => Mine.Changes = value; }

        /// <summary>Game seconds of the last tick (−∞: none this round), for the live check.</summary>
        internal static double TickedAt => tickedAt;

        /// <summary>The tracked machine (for the live check and the round line; built on first use).</summary>
        internal static Tracked<ShipModeState, ShipModeEvent> Machine => machine ??= new Tracked<ShipModeState, ShipModeEvent>(ShipModeMachine.Spec(), Tag)
        {
            KeyLines = true,
            Check = Invariant,
        };

        /// <summary>
        /// Once a second (the world chain's phase 4, after the incident book): reads the signals, steps the mode (a ceiling's
        /// timeout is derived again at once, so a stuck signal never drops the mode for a second), sets the answers and
        /// compares them with the 2.22.3 ones. No allocation unless the mode changes or an answer starts to disagree.
        /// </summary>
        public static void Tick()
        {
            if (Signals == null) { return; }
            double now = GameClock.Now;
            ShipSignals s;
            try { s = Signals(); }
            catch (Exception e)
            {
                ModLog.Error("全船狀態：讀訊號", e);
                return;
            }
            var m = Machine;
            if (!m.Has(Key)) { m.Begin(Key, Who, now); }
            if (now > tickedAt && now - tickedAt <= CountGap) { seconds[(int)Mode] += now - tickedAt; }
            last = s;
            for (int step = 0; step < 2; step++)
            {
                var ev = ShipModeRules.Next(s, Mode, ref quietSince, now);
                var (state, changed, timedOut) = m.Step(Key, ev, now, Cause(ev, s));
                if (!changed) { break; }
                Mode = state;
                Changes++;
                quietSince = double.NaN;
                if (!timedOut) { break; }
            }
            tickedAt = now;
            Crisis = ShipModeRules.Crisis(Mode, s);
            NeedsHands = ShipModeRules.NeedsHands(Mode, s);
            Calm = ShipModeRules.Calm(Mode, s);
            Quiet = ShipModeRules.Quiet(Mode, s);
            FillGates(Mode, s);
            Compare(s);
        }

        /// <summary>2.22.10 (C0, §3.6): every gate's answer for this mode and these signals (a loop over a fixed array, no allocation).</summary>
        private static void FillGates(ShipModeState mode, in ShipSignals s)
        {
            for (int i = 0; i < gates.Length; i++) { gates[i] = ShipModeRules.Gate((ShipGate)i, mode, s); }
        }

        /// <summary>The journal's reason of a change: the event and what holds it ("Engaged：敵船交戰中"); null without an event.</summary>
        private static string Cause(ShipModeEvent? ev, in ShipSignals s)
        {
            if (!ev.HasValue) { return null; }
            if (ev.Value == ShipModeEvent.Settled) { return "Settled：安靜下來"; }
            return string.IsNullOrEmpty(s.Why) ? ev.Value.ToString() : $"{ev.Value}：{s.Why}";
        }

        /// <summary>
        /// The shadow comparison (§3.3): each answer against its 2.22.3 expression; an answer that starts to differ is counted
        /// and said once (Detail), whatever &lt;MachineFixes shipmode&gt; says.
        /// </summary>
        private static void Compare(in ShipSignals s)
        {
            int now = (Crisis != s.OldCrisis ? 1 : 0) | (NeedsHands != s.OldNeedsHands ? 2 : 0) | (Quiet != s.OldQuiet ? 4 : 0);
            int started = now & ~disagreeing;
            disagreeing = now;
            if (started == 0) { return; }
            if ((started & 1) != 0) { Differs("危機", Crisis, s.OldCrisis); }
            if ((started & 2) != 0) { Differs("要人手", NeedsHands, s.OldNeedsHands); }
            if ((started & 4) != 0) { Differs("戰後安靜", Quiet, s.OldQuiet); }
        }

        /// <summary>One disagreement: counted and one Detail line ("與舊旗標不一致：危機 船況=是（戰鬥）、舊=否").</summary>
        private static void Differs(string answer, bool mode, bool old)
        {
            Disagreements++;
            Log.Detail(LogArea.Comms, $"[CWP {Tag}] 與舊旗標不一致：{answer} 船況={(mode ? "是" : "否")}（{Machine.Spec.Words(Mode)}）、舊={(old ? "是" : "否")}");
        }

        /// <summary>
        /// The invariant at a change (§3.8): Cruising is entered by an event only while no fire, breach or enemy vessel is open
        /// (a ceiling's timeout is derived again in the same tick, so it is not held to it).
        /// </summary>
        private static string Invariant(int key, ShipModeState from, ShipModeState to)
        {
            if (to != ShipModeState.Cruising || Machine.TimingOut || !(last.EnemyFighting || last.FireOpen || last.BreachOpen)) { return null; }
            return $"→ 航行，但還有事故開著（敵船交戰 {(last.EnemyFighting ? "有" : "無")}、火 {(last.FireOpen ? "有" : "無")}、破洞 {(last.BreachOpen ? "有" : "無")}）";
        }

        /// <summary>An enemy vessel incident is open in the last signals (2.22.6 review rescue-7: the blood bank's crisis rule reads it).</summary>
        public static bool EnemyOpen => last.EnemyOpen;

        /// <summary>The seconds spent in a mode this round.</summary>
        internal static double SecondsIn(ShipModeState m) => seconds[(int)m];

        /// <summary>The module: its round reset.</summary>
        internal static Module Register() => new Module("全船狀態")
        {
            Reset = Reset,
        };

        /// <summary>Round start: back to Cruising, the counts and the seconds start over (the run is begun at the first tick).</summary>
        private static void Reset()
        {
            Mode = ShipModeState.Cruising;
            Crisis = NeedsHands = false;
            Calm = Quiet = true;
            quietSince = double.NaN;
            tickedAt = double.NegativeInfinity;
            last = default;
            disagreeing = 0;
            Disagreements = Changes = 0;
            Array.Clear(seconds, 0, seconds.Length);
            FillGates(ShipModeState.Cruising, quietShip);
            machine?.End(Key);
        }
    }
}
