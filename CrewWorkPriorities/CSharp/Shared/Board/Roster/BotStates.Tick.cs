// 2.22.4 K2 (SPEC-2.22.4 §3.2, §4.3, §9): the once-a-second step of the bots' runs and the shadow comparison with the old
// checks. Runs right after Roster.Refresh (phase 5, Wiring's roster phase) and only on a fresh roster, so its signals are the
// rows' own sources of the same second. No LINQ and no allocation on the steady path: a journal or a log line is built only
// on a change.
// 2.22.4 review (spec-15, a recorded deviation from SPEC §3.2 "signals from MemberRow"): MemberRow masked them (Fitness: Down
// hides Unfit; Avail: Ordered hides Reflex), while the machine ranks Reflex above an order (BotMachine.Target) and a dwelled
// state's Holds needs its own signal unmasked, so 2.22.4 asked the same delegates again. 2.22.5 (ROADMAP §3.9): the row keeps
// the four checks unmasked (MemberRow.Bits, Roster.BotRow) and Read takes them from it; the delegates are asked again only
// when the row isn't this frame's.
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
        private static HashSet<int> looserSaid => Mine.looserSaid;

        /// <summary>The round's disagreements between the machine and the old checks: the state blocks where the old checks didn't (its dwell; edge-counted).</summary>
        public static int Disagreements { get => Mine.Disagreements; private set => Mine.Disagreements = value; }

        /// <summary>The round's ticks where the state let a bot through that the old checks blocked, outside a dwell (should stay 0: the l3_looser field).</summary>
        public static int Looser { get => Mine.Looser; private set => Mine.Looser = value; }

        /// <summary>The round's ticks that stepped the runs.</summary>
        public static int Ticks { get => Mine.Ticks; private set => Mine.Ticks = value; }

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
                var signals = Read(bot, i, now);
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
        /// The bot's signals now. 2.22.5: the order, reflex, unfit and down checks from its roster row's unmasked bits
        /// (<see cref="MemberRow.Bits"/>, filled by Roster.BotRow from the same delegates and Character.IsIncapacitated/
        /// IsUnconscious, R34) when the row is this frame's (the roster refreshed in this call of the phase) and is the bot's;
        /// otherwise (a roster half that was rate-limited) the same sources asked again, as in 2.22.4. Outside as no hull, an
        /// outpost as SubmarineInfo.IsOutpost (Outpost or OutpostModule; official source v1.15.40.0 SubmarineInfo.cs :180, R43),
        /// a live unparked exclusive/reserve lease or a tether: always read now.
        /// </summary>
        private static BotSignals Read(Character bot, int index, double now)
        {
            bool ordered, reflex, unfit, down;
            if (Roster.BitsOf(index, bot.ID, now, out var bits))
            {
                ordered = (bits & MemberBits.Ordered) != 0;
                reflex = (bits & MemberBits.Reflex) != 0;
                unfit = (bits & MemberBits.Unfit) != 0;
                // The row's Down also counts the dead; dead bots are never read here (Tick skips them).
                down = (bits & MemberBits.Down) != 0 && !bot.IsDead;
            }
            else
            {
                var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
                ordered = manager != null && Roster.Ordered(manager);
                reflex = Roster.InReflex(bot);
                unfit = Roster.Unfit(bot);
                down = bot.IsIncapacitated || bot.IsUnconscious;
            }
            bool outside = (bot.CurrentHull ?? bot.AnimController?.CurrentHull) == null;
            bool atOutpost = bot.Submarine?.Info?.IsOutpost == true;
            bool leased = Leases.CurrentOf(bot) != null || Leases.TetherOf(bot) != null;
            return new BotSignals(leased, ordered, reflex, unfit, down, bot.IsDead, outside, atOutpost);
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
