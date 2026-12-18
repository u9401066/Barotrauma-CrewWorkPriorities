// contract 2.21.0 (base commit, revision 2), filled by WP2 core-runtime: the objective → leases binding, the adjustment of
// the 2.20.7 rules' value after PriorityRules.Rank (fail-open: an exception returns false and is a strike for the kind),
// and the tether's cap on vanilla's own work beyond the leash (Executor.Tether.cs).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Turns leases into vanilla priorities (DESIGN I), as an adjustment of the value the 2.20.7 rules already gave:
    /// PriorityRules.CalculatePriorityPostfix calls <see cref="Adjust"/> after PriorityRules.Rank, so every 2.20.7 guard
    /// (the suit run's 96, the medic kept from the guns, a turret vanilla can't use, damage control deferring a stow trip,
    /// the first-aid caps) has already spoken. The executor never touches a value of 60 or more (orders, reflexes), never
    /// revives a value the rules set to 0 or below, caps a parked lease's objective at <see cref="ParkedCap"/> only for kinds
    /// whose spec says so, and otherwise asks the kind's band with the ruled value as input (2.21.0's station and medical
    /// kinds return it unchanged; only the new objectives, Fuel, Cover and the CPR runner, get a number of their own).
    /// </summary>
    internal static partial class Executor
    {
        /// <summary>The highest priority the executor writes (below vanilla's lowest order priority, 60).</summary>
        public const float Ceiling = Bands.Ceiling;
        /// <summary>A parked lease's objective waits at most here (kinds with <see cref="KindSpec.ParkCap"/>).</summary>
        public const float ParkedCap = 20f;
        /// <summary>At or above this the ruled value is left alone (vanilla's lowest order priority).</summary>
        public const float Untouchable = 60f;

        /// <summary>The kinds' specs, the last defined first (2.22.2: a kind may have several, each with its own When).</summary>
        private static readonly Dictionary<WorkKind, List<KindSpec>> specs = new Dictionary<WorkKind, List<KindSpec>>();
        /// <summary>Default specs of kinds nobody defined (made once, so <see cref="Spec"/> never allocates on the hot path).</summary>
        private static readonly Dictionary<WorkKind, KindSpec> defaults = new Dictionary<WorkKind, KindSpec>();
        /// <summary>Each bound objective's leases (one objective may carry several).</summary>
        private static readonly Dictionary<AIObjective, List<BoardLease>> bound = new Dictionary<AIObjective, List<BoardLease>>();
        /// <summary>What Adjust last saw and gave for each bound objective (the smoke check compares it with the objective's priority).</summary>
        private static readonly Dictionary<AIObjective, (float Ruled, float Result, bool Changed, double At)> last = new Dictionary<AIObjective, (float, float, bool, double)>();
        /// <summary>Objectives a lease was ever bound to this round, with the last lease (the orphan check).</summary>
        private static readonly Dictionary<AIObjective, BoardLease> history = new Dictionary<AIObjective, BoardLease>();
        /// <summary>Dead objectives to forget (reused).</summary>
        private static readonly List<AIObjective> dead = new List<AIObjective>();
        /// <summary>The executor's time (inside the priorities slot).</summary>
        private static Perf.Slot perf;

        /// <summary>
        /// Registers a kind's spec (App/BoardKinds.cs, once at start-up). A spec without When replaces the kind's other specs
        /// without When; one with When is asked before the earlier ones (2.22.2: the damage board's and M5's DamageDuty specs
        /// beside 2.21.1's claim spec). A spec with an Act runs its grant through the actuator first (SPEC-2.22.2 §2.7): its own
        /// OnGrant runs only when the actuator doesn't start it (no Act now, or the kind fell back to the old path).
        /// </summary>
        public static void Define(KindSpec spec)
        {
            if (spec == null) { return; }
            if (spec.Act != null)
            {
                var own = spec.OnGrant;
                spec.OnGrant = lease =>
                {
                    if (!Actuator.Start(lease, (lease?.Bot?.AIController as HumanAIController)?.ObjectiveManager)) { own?.Invoke(lease); }
                };
                var ownEnd = spec.OnEnd;
                spec.OnEnd = (lease, end, why) =>
                {
                    Actuator.Ended(lease, end, why);
                    ownEnd?.Invoke(lease, end, why);
                };
            }
            if (!specs.TryGetValue(spec.Kind, out var list)) { specs[spec.Kind] = list = new List<KindSpec>(1); }
            if (spec.When == null) { list.RemoveAll(s => s.When == null); }
            list.Insert(0, spec);
        }

        /// <summary>The kind's spec: the first defined one whose When holds (a default one when none does).</summary>
        public static KindSpec Spec(WorkKind kind)
        {
            // A spec with its own switch (2.21.1 4a: the claims') holds only while the switch is on; off: the next, else the default spec.
            if (specs.TryGetValue(kind, out var list))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    if (s.When == null || s.When()) { return s; }
                }
            }
            if (!defaults.TryGetValue(kind, out var d)) { defaults[kind] = d = new KindSpec(kind); }
            return d;
        }

        /// <summary>
        /// 2.22.2 (SPEC §2.7): the objective is CWP's own: the actuator runs it, a CWP trip registers it (<see cref="Owned"/>,
        /// the trip table, Executor.Trips), or its type is in this mod. PriorityRules.Rank and TaskSpawner skip it before they look for a
        /// profile task by its identifier (a labelled CWP objective is never ranked or counted as one).
        /// </summary>
        public static bool CwpOwned(AIObjective objective) =>
            objective != null && (Actuator.Owns(objective) || (Owned != null && Owned(objective)) || objective.GetType().Assembly == OwnAssembly);

        /// <summary>A CWP trip's objective (2.22.7 C0: the trip table is the Board's own, Executor.Trips, so no App line sets it).</summary>
        internal static Func<AIObjective, bool> Owned = o => Trips.TryGet(o, out _);

        /// <summary>This mod's assembly (CwpOwned's type test).</summary>
        private static readonly System.Reflection.Assembly OwnAssembly = typeof(Executor).Assembly;

        /// <summary>
        /// The board's adjustment of a managed bot's objective after the 2.20.7 rules: <paramref name="vanilla"/> is vanilla's
        /// value, <paramref name="ruled"/> what PriorityRules.Rank made of it. True with <paramref name="priority"/> when a live
        /// lease of a kind that is on is bound to the objective and the value changes; false: leave <paramref name="ruled"/>.
        /// Rules (WP2): not a managed bot, an order, <paramref name="vanilla"/> ≥ vanilla's emergency priority or
        /// <paramref name="ruled"/> ≥ <see cref="Untouchable"/> → false; a tethered bot's objective no lease holds whose
        /// target room is beyond the leash (Roster.TetherBlocks; a life excepted) → min(ruled, 14); no lease bound → false;
        /// parked and <see cref="KindSpec.ParkCap"/> (a pinned lease only when its owner parked it) →
        /// min(ruled, <see cref="ParkedCap"/>); <paramref name="ruled"/> ≤ 0 → false; else spec.Band(lease, objective, ruled)
        /// clamped to [0, <see cref="Ceiling"/>] (null Band → false). The whole call is inside a try/catch that returns false
        /// and counts a strike for the kind (WorkBoard.Strike). O(1), no allocation.
        /// </summary>
        public static bool Adjust(AIObjective objective, Character bot, AIObjectiveManager manager, float vanilla, float ruled, out float priority)
        {
            priority = ruled;
            if (objective == null) { return false; }
            List<BoardLease> leases = null;
            bool isBound = bound.Count > 0 && bound.TryGetValue(objective, out leases);
            if (!isBound && Leases.TetherCount == 0) { return false; }
            if (!WorkBoard.Active) { return false; }
            long started = Perf.Begin();
            var kind = WorkKind.None;
            bool changed = false;
            try
            {
                changed = isBound ? Leased(objective, bot, manager, vanilla, ruled, leases, ref kind, out priority)
                    : CapBeyondLeash(objective, bot, manager, vanilla, ruled, ref kind, out priority);
            }
            catch (Exception e)
            {
                WorkBoard.Strike(kind, e);
                priority = ruled;
                changed = false;
            }
            finally
            {
                // Every call on a bound objective is recorded (also the untouched ones): the smoke check compares the result with
                // the objective's priority after the whole CalculatePriority (a later postfix overwriting the band shows there).
                // (Still bound: a strike inside may have ended its leases, and an unbound objective must leave no record behind.)
                if (isBound && bound.ContainsKey(objective)) { last[objective] = (ruled, changed ? priority : ruled, changed, Timing.TotalTime); }
                Perf.End(perf ??= Perf.Part(WorkBoard.PerfApply), started);
            }
            return changed;
        }

        /// <summary>
        /// A parked lease whose objective waits at <see cref="ParkedCap"/>: its kind caps (<see cref="KindSpec.ParkCap"/>), and
        /// a pinned lease (the bot's own need: a suit trip, a 2.20 latch) only when its owner parked it. Parked by the sweep
        /// (an order, a reflex, absence) a pinned one keeps the ruled value: the order or reflex already outranks it, and an
        /// idle standing order (vanilla 0) or a sortie the roster counts as an order must not push it below ordinary work.
        /// The board smoke check asks the same.
        /// </summary>
        internal static bool Capped(BoardLease lease) =>
            lease != null && lease.State == LeaseState.Parked && Spec(lease.Kind).ParkCap && !(lease.Hold == LeaseHold.Pinned && lease.Cause != Leases.ParkCause.Owner);

        /// <summary>Rules 1, 3, 4 and 5 for an objective a lease is bound to.</summary>
        private static bool Leased(AIObjective objective, Character bot, AIObjectiveManager manager, float vanilla, float ruled, List<BoardLease> leases,
            ref WorkKind kind, out float priority)
        {
            priority = ruled;
            if (Untouched(objective, bot, manager, vanilla, ruled)) { return false; }
            var lease = Decider(leases);
            if (lease == null) { return false; }
            kind = lease.Kind;
            if (!WorkBoard.IsOn(kind)) { return false; }
            var spec = Spec(kind);
            if (lease.State == LeaseState.Parked)
            {
                // 2.21.1 (4d, B5): the rules' value is still recorded while parked (only recorded), so resuming compares with the latest.
                if (Fixes.Budget.On) { lease.LastRuled = ruled; lease.LastVanilla = vanilla; }
                if (!Capped(lease) || ruled <= ParkedCap) { return false; }
                priority = ParkedCap;
                return true;
            }
            lease.LastRuled = ruled;
            lease.LastVanilla = vanilla;
            if (ruled <= 0f || spec.Band == null) { return false; }
            float band = spec.Band(lease, objective, ruled);
            if (float.IsNaN(band)) { return false; }
            band = MathHelper.Clamp(band, 0f, Ceiling);
            if (band == ruled) { return false; }
            priority = band;
            return true;
        }

        /// <summary>Rule 1: not a managed bot, an order, vanilla's emergency or a ruled value of 60 or more → left alone.</summary>
        private static bool Untouched(AIObjective objective, Character bot, AIObjectiveManager manager, float vanilla, float ruled) =>
            ruled >= Untouchable || vanilla >= AIObjectiveManager.EmergencyObjectivePriority || bot == null || manager == null ||
            !Config.IsManagedBot(bot) || manager.IsOrder(objective);

        /// <summary>A live lease of a kind that is on holds this objective (smoke checks; no other postfix asks it).</summary>
        public static bool Holds(AIObjective objective)
        {
            if (objective == null || bound.Count == 0 || !bound.TryGetValue(objective, out var leases)) { return false; }
            var lease = Decider(leases);
            return lease != null && WorkBoard.IsOn(lease.Kind);
        }

        /// <summary>
        /// Binds the objective that does a lease's work (the owner calls it after creating or retargeting it). One objective
        /// may carry several leases (a bot's RescueAll for its Treat leases; a seat whose Watch lease becomes a Gun lease):
        /// the table maps an objective to its leases and the most important live one decides; ending a lease removes only
        /// that lease's binding.
        /// </summary>
        public static void Bind(BoardLease lease, AIObjective objective)
        {
            if (lease == null) { return; }
            if (lease.Objective == objective && objective != null && bound.TryGetValue(objective, out var same) && same.Contains(lease)) { return; }
            Unbind(lease);
            lease.Objective = objective;
            if (objective == null || !lease.Live) { return; }
            if (!bound.TryGetValue(objective, out var leases)) { bound[objective] = leases = new List<BoardLease>(1); }
            leases.Add(lease);
            history[objective] = lease;
            Listen(lease);
        }

        /// <summary>
        /// 2.21.1 (WP9): the lease listens to its objective's vanilla events (&lt;HandoverFixes selected&gt;; off: nothing, the
        /// 2.21.0 polling), and an objective already current counts as selected now.
        /// </summary>
        private static void Listen(BoardLease lease)
        {
            var objective = lease.Objective;
            if (InCurrent(lease.Bot, objective)) { lease.SelectedAt = Timing.TotalTime; }
            if (!Fixes.Selected.On) { return; }
            lease.Watch = new ObjectiveWatch(lease, objective);
            lease.Watch.Rearm();
        }

        /// <summary>The sweep's second for the vanilla events: arms what vanilla dropped after raising it, or detaches when the switch went off.</summary>
        internal static void Rearm(BoardLease lease)
        {
            var watch = lease?.Watch;
            if (watch == null)
            {
                if (lease != null && lease.Live && lease.Objective != null && Fixes.Selected.On && bound.ContainsKey(lease.Objective)) { Listen(lease); }
                return;
            }
            if (!Fixes.Selected.On || watch.Objective != lease.Objective) { watch.Disarm(); lease.Watch = null; return; }
            watch.Rearm();
        }

        /// <summary>The objective is the holder's current objective or below it (selected now; a read of vanilla's state).</summary>
        internal static bool InCurrent(Character bot, AIObjective objective)
        {
            var current = (bot?.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
            return objective != null && current != null && (current == objective || Contains(current, objective));
        }

        /// <summary>
        /// What an objective's work aims at now, down its current sub-objectives: a repair's item, a leak, a fire's room, an
        /// operated item, a patient; null: nothing known (idle, or a step that names no target). The arrival watchdog asks it
        /// of a shared loop (on this lease's target or another?) and the outcome monitors of each bot's current objective.
        /// </summary>
        internal static Entity AimOf(AIObjective objective)
        {
            for (int depth = 0; objective != null && depth < 8; depth++)
            {
                switch (objective)
                {
                    case AIObjectiveIdle: return null;
                    case AIObjectiveRepairItem repair: return repair.Item;
                    case AIObjectiveFixLeak fix: return fix.Leak;
                    case AIObjectiveExtinguishFire fire: return fire.targetHull;
                    case AIObjectiveOperateItem operate when operate.Component?.Item is Item item: return item;
                    case AIObjectiveRescue rescue when rescue.Target != null && rescue.Target != rescue.character: return rescue.Target;
                }
                objective = objective.CurrentSubObjective;
            }
            return null;
        }

        /// <summary>Drops one lease's binding (its end, or the owner retargeting it).</summary>
        public static void Unbind(BoardLease lease)
        {
            if (lease?.Watch != null)
            {
                lease.Watch.Disarm();
                lease.Watch = null;
            }
            var objective = lease?.Objective;
            if (objective == null) { return; }
            if (bound.TryGetValue(objective, out var leases))
            {
                leases.Remove(lease);
                if (leases.Count == 0)
                {
                    bound.Remove(objective);
                    last.Remove(objective);
                }
            }
            lease.Objective = null;
        }

        /// <summary>
        /// Drops an ended lease's binding but leaves <see cref="BoardLease.Objective"/> naming the objective, so the end callbacks
        /// queued after it (spec.OnEnd, the owner's Ended) still see what the lease was running and can stop it.
        /// </summary>
        internal static void Detach(BoardLease lease)
        {
            var objective = lease?.Objective;
            Unbind(lease);
            if (lease != null) { lease.Objective = objective; }
        }

        /// <summary>The objective is under way somewhere in the bot's list or orders (not done, not given up): the default presence.</summary>
        public static bool Alive(AIObjectiveManager manager, AIObjective objective)
        {
            if (manager == null || objective == null || objective.IsCompleted || objective.Abandon) { return false; }
            foreach (var o in manager.Objectives)
            {
                if (o == objective || Contains(o, objective)) { return true; }
            }
            foreach (var order in manager.CurrentOrders)
            {
                if (order?.Objective is AIObjective o && (o == objective || Contains(o, objective))) { return true; }
            }
            return false;
        }

        /// <summary>The objective is somewhere below <paramref name="root"/>.</summary>
        private static bool Contains(AIObjective root, AIObjective objective)
        {
            foreach (var sub in root.SubObjectives)
            {
                if (sub == objective || Contains(sub, objective)) { return true; }
            }
            return false;
        }

        /// <summary>Of the leases on one objective, the one that decides: unparked first, then the more important class, then the worth.</summary>
        private static BoardLease Decider(List<BoardLease> leases)
        {
            BoardLease best = null;
            for (int i = 0; i < leases.Count; i++)
            {
                var l = leases[i];
                if (!l.Live) { continue; }
                if (best == null) { best = l; continue; }
                bool parked = l.State == LeaseState.Parked, bestParked = best.State == LeaseState.Parked;
                if (parked != bestParked) { if (!parked) { best = l; } continue; }
                if (l.Class < best.Class || (l.Class == best.Class && l.Worth > best.Worth)) { best = l; }
            }
            return best;
        }

        /// <summary>The leases bound to an objective (empty: none).</summary>
        internal static IReadOnlyList<BoardLease> LeasesOf(AIObjective objective) =>
            objective != null && bound.TryGetValue(objective, out var leases) ? leases : (IReadOnlyList<BoardLease>)Array.Empty<BoardLease>();

        /// <summary>The objective that decides among a bound objective's leases (null: unbound).</summary>
        internal static BoardLease DeciderOf(AIObjective objective) =>
            objective != null && bound.TryGetValue(objective, out var leases) ? Decider(leases) : null;

        /// <summary>What Adjust last saw and gave for a bound objective (false: never adjusted).</summary>
        internal static bool Last(AIObjective objective, out float ruled, out float result, out bool changed, out double at)
        {
            if (objective != null && last.TryGetValue(objective, out var l))
            {
                (ruled, result, changed, at) = l;
                return true;
            }
            ruled = result = float.NaN;
            changed = false;
            at = double.NaN;
            return false;
        }

        /// <summary>Every objective a lease was bound to this round, with its last lease (the orphan check).</summary>
        internal static IReadOnlyDictionary<AIObjective, BoardLease> History => history;

        /// <summary>Forgets finished objectives (the board's tick): history entries whose objective is done or abandoned.</summary>
        internal static void Prune()
        {
            if (history.Count < 64) { return; }
            dead.Clear();
            foreach (var pair in history)
            {
                var l = pair.Value;
                bool gone = l == null || (!l.Live && (Timing.TotalTime - l.EndedAt > 600.0 || l.Bot == null || l.Bot.Removed || l.Bot.IsDead));
                if (pair.Key.IsCompleted || pair.Key.Abandon || gone) { dead.Add(pair.Key); }
            }
            foreach (var o in dead) { history.Remove(o); }
            dead.Clear();
        }

        /// <summary>Forgets every binding (round start).</summary>
        internal static void Reset()
        {
            bound.Clear();
            last.Clear();
            history.Clear();
        }
    }
}
