// contract 2.22.5 C0 (ROADMAP §3.9 and §4.2 "Mirrors": the 2.22.4 cut item 1 carried in; SPEC-2.22.5 §7.3). 2.22.5 K3: the
// bodies. One Tracked run per bot for its escort objective and one for its reactor warden, built from EscortMirror.Spec /
// WardenMirror.Spec as MachineCatalog lists them (CWP103); the hooks are AIObjectiveEscort.Evaluate's SetPhase and
// AIObjectiveFuelWatch's State setter. Board layer: the features call in with the Domain steps and the vanilla objective
// (Board names no feature). Read-only by design (as the lease mirror, 2.22.4 §3.5): every write is the objective's own and is
// never changed here; a write the table does not allow is a problem line once per (machine, from, to) per round and a count,
// and is forced into the run (stability over purity). The runs are silent (the escort and the reactor fuel journal their own
// changes) and raise no I2 alarm (Alarms false: the escort's phases are Held by the order, and a stuck warden is the reactor
// fuel's own watch, ReactorFuel.WardenStuck); the sweep keeps LateMost (2.22.5 review wraps-2), which the 狀態機 round line
// and the RESULT field mirror_late report with Illegal (mirror_illegal). Only while <MachineFixes mirrors>
// is on: off, every run ends and nothing is tracked.
// C0 contract kept: Escort/Warden(botId, who, to, now) and EndEscort/EndWarden(botId, now). K3 adds one optional trailing
// parameter, the writing objective, so that a run follows one objective (a new objective on the same bot starts a new run)
// and the sweep can end the run once vanilla dropped the objective (Ref R34: AIObjectiveManager.Objectives :60,
// CurrentOrders :79 with Order.Objective :295, ForcedOrder :95; Ref R62: AIObjective.character :154, objectiveManager :155).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 狀態鏡像 (2.22.5): the escort objective's phases and the reactor warden's states as validated, read-only machines, so
    /// the machine checker, the I2 monitor and cwp_board check see them like every other machine.
    /// </summary>
    internal static class Mirrors
    {
        /// <summary>How often the sweep looks for runs whose objective vanilla dropped (seconds).</summary>
        private const double SweepEvery = 1.0;
        /// <summary>The escort machine's number in the "said" set.</summary>
        private const int EscortMachine = 0;
        /// <summary>The warden machine's number in the "said" set.</summary>
        private const int WardenMachine = 1;

        /// <summary>The escort runs, by bot id (built on first use).</summary>
        private static Tracked<EscortStep, EscortStepEvent> escort;
        /// <summary>The warden runs, by bot id (built on first use).</summary>
        private static Tracked<WardenStep, WardenStepEvent> warden;
        /// <summary>The objective each escort run follows, by bot id.</summary>
        private static readonly Dictionary<int, AIObjective> escortOf = new Dictionary<int, AIObjective>();
        /// <summary>The objective each warden run follows, by bot id.</summary>
        private static readonly Dictionary<int, AIObjective> wardenOf = new Dictionary<int, AIObjective>();
        /// <summary>The (machine, from, to) moves already reported illegal this round (machine × 64 + from × 8 + to).</summary>
        private static readonly HashSet<int> illegalSaid = new HashSet<int>();
        /// <summary>The sweep's scratch list of runs to end (reused).</summary>
        private static readonly List<int> gone = new List<int>();
        /// <summary>The sweep's next time (Cadence).</summary>
        private static double nextSweep;

        /// <summary>Writes this round the table did not allow (both mirrors).</summary>
        public static int Illegal { get; private set; }

        /// <summary>2.22.5 review (wraps-2): the most runs past their state's horizon at one sweep this round (both mirrors).</summary>
        public static int LateMost { get; private set; }

        /// <summary>The escort mirror (null until the first escort write with the switch on).</summary>
        internal static Tracked<EscortStep, EscortStepEvent> EscortRuns => escort;

        /// <summary>The warden mirror (null until the first warden write with the switch on).</summary>
        internal static Tracked<WardenStep, WardenStepEvent> WardenRuns => warden;

        /// <summary>The module: its round reset and the sweep that ends the runs of dropped objectives.</summary>
        internal static Module Register() => new Module("狀態鏡像")
        {
            Reset = Reset,
            Tick = (manager, character) => Sweep(Timing.TotalTime),
        };

        /// <summary>Runs past their state's horizon now, both mirrors (the round line; no alarm).</summary>
        public static int PastHorizon(double now) => (escort?.PastHorizon(now) ?? 0) + (warden?.PastHorizon(now) ?? 0);

        /// <summary>
        /// An escort's phase write (AIObjectiveEscort.SetPhase, after the write): its run begins at the first write (or when
        /// <paramref name="source"/> is a new objective for the bot) and steps by the table.
        /// </summary>
        public static void Escort(int botId, string who, EscortStep to, double now, AIObjective source = null)
        {
            if (!Fixes.MachineMirrors.On) { EndAll(); return; }
            escort ??= new Tracked<EscortStep, EscortStepEvent>(EscortMirror.Spec(), "陪同")
            {
                Silent = true,
                Alarms = false,
            };
            Write(escort, escortOf, EscortMachine, botId, who, to, (EscortStepEvent)(byte)to, source, now);
        }

        /// <summary>The escort objective of <paramref name="botId"/> is gone: its run ends.</summary>
        public static void EndEscort(int botId, double now)
        {
            escortOf.Remove(botId);
            escort?.End(botId);
        }

        /// <summary>
        /// A warden's state write (AIObjectiveFuelWatch.State, a change only): its run begins at the first write (or when
        /// <paramref name="source"/> is a new objective for the bot) and steps by the table.
        /// </summary>
        public static void Warden(int botId, string who, WardenStep to, double now, AIObjective source = null)
        {
            if (!Fixes.MachineMirrors.On) { EndAll(); return; }
            warden ??= new Tracked<WardenStep, WardenStepEvent>(WardenMirror.Spec(), "顧爐")
            {
                Silent = true,
                Alarms = false,
            };
            Write(warden, wardenOf, WardenMachine, botId, who, to, (WardenStepEvent)(byte)to, source, now);
        }

        /// <summary>The warden objective of <paramref name="botId"/> is gone (its lease ended): its run ends.</summary>
        public static void EndWarden(int botId, double now)
        {
            wardenOf.Remove(botId);
            warden?.End(botId);
        }

        /// <summary>
        /// One write into a mirror: a fresh run (none for the bot, or another objective wrote last) begins in the spec's start;
        /// a move the table allows steps it; any other is forced in, and counted and reported unless the run is fresh (a run
        /// joined mid-way, the switch turned on during the objective, doesn't know the state it came from).
        /// </summary>
        private static void Write<S, E>(Tracked<S, E> t, Dictionary<int, AIObjective> of, int machine, int key, string who, S to, E ev,
            AIObjective source, double now) where S : struct, Enum where E : struct, Enum
        {
            bool fresh = !t.Has(key) || (source != null && (!of.TryGetValue(key, out var had) || had != source));
            if (fresh)
            {
                t.Begin(key, who, now);
                of[key] = source;
            }
            t.TryGet(key, out var run);
            var from = run.State;
            if (EqualityComparer<S>.Default.Equals(from, to)) { return; }
            if (t.Spec.TryNext(from, ev, out _))
            {
                t.Step(key, ev, now);
                return;
            }
            if (!fresh)
            {
                Illegal++;
                if (illegalSaid.Add(machine * 64 + Convert.ToInt32(from) * 8 + Convert.ToInt32(to)))
                {
                    Log.Problem(LogArea.Board, $"[CWP 狀態] 鏡像不合法的轉移：{t.Name} {t.Spec.Words(from)} → {t.Spec.Words(to)}（{who}）");
                }
            }
            t.Set(key, to, now, who, fresh ? "中途加入" : "不合法的轉移");
        }

        /// <summary>
        /// Every <see cref="SweepEvery"/> seconds while a run is live: the runs whose bot is gone or dead, or whose objective
        /// vanilla no longer holds (not in its list, not an order's, not forced), end; with the switch off every run ends.
        /// </summary>
        private static void Sweep(double now)
        {
            if (escortOf.Count == 0 && wardenOf.Count == 0) { return; }
            if (!Cadence.Due(ref nextSweep, now, SweepEvery)) { return; }
            if (!Fixes.MachineMirrors.On) { EndAll(); return; }
            Drop(escortOf, escort);
            Drop(wardenOf, warden);
            LateMost = Math.Max(LateMost, PastHorizon(now));
        }

        /// <summary>Ends the runs of one mirror whose objective is no longer held (the sweep's half for one mirror).</summary>
        private static void Drop<S, E>(Dictionary<int, AIObjective> of, Tracked<S, E> t) where S : struct, Enum where E : struct, Enum
        {
            gone.Clear();
            foreach (var pair in of)
            {
                if (!Held(pair.Value)) { gone.Add(pair.Key); }
            }
            for (int i = 0; i < gone.Count; i++)
            {
                of.Remove(gone[i]);
                t?.End(gone[i]);
            }
        }

        /// <summary>The objective's bot is alive and its manager still holds it (in its list, as an order's, or forced).</summary>
        private static bool Held(AIObjective objective)
        {
            var bot = objective?.character;
            var manager = objective?.objectiveManager;
            if (bot == null || bot.Removed || bot.IsDead || manager == null) { return false; }
            if (manager.ForcedOrder == objective || manager.Objectives.Contains(objective)) { return true; }
            var orders = manager.CurrentOrders;
            for (int i = 0; i < orders.Count; i++)
            {
                if (orders[i].Objective == objective) { return true; }
            }
            return false;
        }

        /// <summary>The switch is off: every run of both mirrors ends.</summary>
        private static void EndAll()
        {
            if (escortOf.Count == 0 && wardenOf.Count == 0) { return; }
            foreach (var key in escortOf.Keys) { escort?.End(key); }
            foreach (var key in wardenOf.Keys) { warden?.End(key); }
            escortOf.Clear();
            wardenOf.Clear();
        }

        /// <summary>Round start: forgets every run and the count (MachineWatch resets the trackers themselves as well).</summary>
        public static void Reset()
        {
            Illegal = 0;
            LateMost = 0;
            illegalSaid.Clear();
            escortOf.Clear();
            wardenOf.Clear();
            escort?.Reset();
            warden?.Reset();
            nextSweep = 0;
        }
    }
}
