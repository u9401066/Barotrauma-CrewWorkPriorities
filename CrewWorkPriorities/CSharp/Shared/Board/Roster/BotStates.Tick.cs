// 2.22.4 K2 (SPEC-2.22.4 §3.2, §4.3, §9): the once-a-second step of the bots' runs and the shadow comparison with the old
// checks. Runs right after Roster.Refresh (phase 5, Wiring's roster phase) and only on a fresh roster, so its signals are the
// rows' own sources of the same second. No LINQ and no allocation on the steady path: a journal or a log line is built only
// on a change.
// 2.22.4 review (spec-15, a recorded deviation from SPEC §3.2 "signals from MemberRow"): the row cannot give them. MemberRow
// masks (Fitness: Down hides Unfit; Avail: Ordered hides Reflex), while the machine ranks Reflex above an order (BotMachine.
// Target) and a dwelled state's Holds needs its own signal unmasked. So the same delegates are asked again, once per bot per
// second in phase 5 (工作板：名冊); the phase's time is on the 效能 line (相位「工作板：名冊」), and a later version may store the unmasked
// bits in the row (ROADMAP 2.22.5).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The bots' state machine: its once-a-second step and the shadow comparison with the old checks (2.22.4 K2).</summary>
    internal static partial class BotStates
    {
        /// <summary>At most this many steps per bot per tick (a timeout's change is derived again at once; no loop can run away).</summary>
        private const int StepsPerTick = 2;

        /// <summary>The ids seen by this tick (reused).</summary>
        private static readonly HashSet<int> present = new HashSet<int>();
        /// <summary>The ids whose runs end this tick (reused).</summary>
        private static readonly List<int> gone = new List<int>();
        /// <summary>The bots already reported looser this round (one problem line each).</summary>
        private static readonly HashSet<int> looserSaid = new HashSet<int>();

        /// <summary>The round's disagreements between the machine and the old checks: the state blocks where the old checks didn't (its dwell; edge-counted).</summary>
        public static int Disagreements { get; private set; }

        /// <summary>The round's ticks where the state let a bot through that the old checks blocked, outside a dwell (should stay 0: the l3_looser field).</summary>
        public static int Looser { get; private set; }

        /// <summary>The round's ticks that stepped the runs.</summary>
        public static int Ticks { get; private set; }

        /// <summary>
        /// Once a second after Roster.Refresh: begins a run for each managed bot the roster sees (in Free), steps it with the
        /// event BotMachine.Next derives from its signals (twice at most, so a timeout's Free is derived again), ends the runs
        /// of bots that died or left, and compares the state with the old checks. Nothing while the roster isn't fresh (the
        /// board isn't ticking: Of says Free then).
        /// </summary>
        public static void Tick(double now)
        {
            if (!Roster.Fresh) { return; }
            var m = Machine;
            Ticks++;
            present.Clear();
            var bots = Roster.Bots;
            for (int i = 0; i < bots.Count; i++)
            {
                var bot = bots[i];
                if (bot == null || bot.Removed || bot.IsDead) { continue; }
                int id = bot.ID;
                present.Add(id);
                var signals = Read(bot);
                if (!m.Has(id)) { m.Begin(id, bot.Name, now, "名冊看到"); }
                for (int step = 0; step < StepsPerTick; step++)
                {
                    if (!m.TryGet(id, out var run)) { break; }
                    var ev = BotMachine.Next(signals, run.State);
                    if (!m.Step(id, ev, now).Changed) { break; }
                }
                Compare(bot, id, signals, now);
            }
            gone.Clear();
            foreach (var key in seen.Keys)
            {
                if (!present.Contains(key)) { gone.Add(key); }
            }
            for (int i = 0; i < gone.Count; i++)
            {
                m.End(gone[i]);
                seen.Remove(gone[i]);
            }
        }

        /// <summary>
        /// The bot's signals now, from the sources of its roster row (BotRow): the order and reflex delegates, the unfit one,
        /// down as the row's MemberFitness.Down (Character.IsIncapacitated/IsUnconscious, R34), outside as no hull, an outpost
        /// as SubmarineInfo.IsOutpost (Outpost or OutpostModule; official source v1.15.40.0 SubmarineInfo.cs :180, R43), a live
        /// unparked exclusive/reserve lease or a tether.
        /// </summary>
        private static BotSignals Read(Character bot)
        {
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            bool ordered = manager != null && Roster.Ordered(manager);
            bool down = bot.IsIncapacitated || bot.IsUnconscious;
            bool outside = (bot.CurrentHull ?? bot.AnimController?.CurrentHull) == null;
            bool atOutpost = bot.Submarine?.Info?.IsOutpost == true;
            bool leased = Leases.CurrentOf(bot) != null || Leases.TetherOf(bot) != null;
            return new BotSignals(leased, ordered, Roster.InReflex(bot), Roster.Unfit(bot), down, bot.IsDead, outside, atOutpost);
        }

        /// <summary>
        /// The shadow comparison for the plain board need (Unfit and Escape claims, no ordered bots): the old checks (down,
        /// a player's order, unfit, a reflex) against the state alone. Stricter (the state blocks, the old checks don't: a dwell
        /// or the tick's second) is a disagreement, counted and said once when it starts ("[CWP 名冊] 狀態機與舊判斷不一致");
        /// looser (the old checks block, the state doesn't, and no dwell holds it) is a bug, counted every tick and said once
        /// per bot per round as a problem line. Either way Roster.WhyNot asks the signals first, so the answer is never looser.
        /// </summary>
        private static void Compare(Character bot, int id, in BotSignals s, double now)
        {
            if (!machine.TryGet(id, out var run)) { return; }
            bool old = s.Down || s.Ordered || s.Unfit || s.Reflex;
            bool state = StateBlocks(run.State, allowOrdered: false, unfitClaim: true, escapeClaim: true, out _);
            bool stricter = state && !old;
            seen.TryGetValue(id, out var last);
            if (stricter && !last.Disagreeing)
            {
                Disagreements++;
                Log.Detail(LogArea.Board, $"[CWP 名冊] 狀態機與舊判斷不一致：{bot.Name} 狀態機={machine.Spec.Words(run.State)}（擋下）、舊=有空");
            }
            if (old && !state && !global::CrewWorkPriorities.Machine.Dwelling(machine.Spec, run, now))
            {
                Looser++;
                if (looserSaid.Add(id))
                {
                    Log.Problem(LogArea.Board, $"[CWP 名冊] 狀態機比舊判斷鬆：{bot.Name} 狀態機={machine.Spec.Words(run.State)}、舊=擋下（{OldWords(s)}）");
                }
            }
            seen[id] = new Seen { Signals = s, At = now, Disagreeing = stricter };
        }

        /// <summary>The first old check that blocks, in words.</summary>
        private static string OldWords(in BotSignals s) => s.Down ? "倒地" : s.Ordered ? OrderedNow : s.Unfit ? UnfitNow : ReflexNow;

        /// <summary>Forgets the round's counts.</summary>
        private static void ResetCounts()
        {
            Disagreements = 0;
            Looser = 0;
            Ticks = 0;
            present.Clear();
            gone.Clear();
            looserSaid.Clear();
        }
    }
}
