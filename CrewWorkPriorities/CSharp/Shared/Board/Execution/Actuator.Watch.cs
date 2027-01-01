// 2.22.2 K4 (SPEC-2.22.2.md §2.7 "Watch", ADDENDUM §4.7 "Abort when risk rises"): the actuator's once-a-second watch, its
// counts and the round line. Read-only on the objectives; every end goes through the lease core (Leases.Release) so the
// kind's OnEnd stops the run at the safe point; a run with no lease left is stopped here, its objective abandoned now and
// taken out of the list at the bot's safe point (2.22.2 review: Actuator.Stop defers the removal).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;
using static CrewWorkPriorities.Risk;

namespace CrewWorkPriorities
{
    /// <summary>The actuator's watch (SPEC M5, ADDENDUM §4.7): each run's progress, end, risk abort and the round's counts.</summary>
    internal static partial class Actuator
    {
        /// <summary>The report's group of the damage-control duties.</summary>
        internal const string DamageGroup = "損管";
        /// <summary>§4.7: the risk must be above its cap by this factor before a run is aborted.</summary>
        public const float AbortMargin = 1.25f;
        /// <summary>§4.7: ... for this long (seconds).</summary>
        public const double AbortAfter = 2.0;
        /// <summary>The risk abort's reason starts with this (FailMemory gives it Cooldowns.TooDangerous).</summary>
        internal const string RiskWhy = "太危險：";
        /// <summary>
        /// The reason of a run whose objective is no longer in the bot's list (vanilla's CreateAutonomousObjectives clears it
        /// without OnAbandon; 2.22.6 recheck 5, r5b-1: a job's Ended may read it to tell this from its worker's failure).
        /// </summary>
        internal const string RemovedWhy = "目標被移除";
        /// <summary>A lease ended by someone else whose run wasn't stopped by its OnEnd (its spec changed meanwhile) is stopped after this long.</summary>
        private const double OrphanGrace = 3.0;

        /// <summary>Counter: started.</summary>
        private const int Started = 0;
        /// <summary>Counter: done.</summary>
        private const int DoneCount = 1;
        /// <summary>Counter: stalled.</summary>
        private const int StalledCount = 2;
        /// <summary>Counter: revoked (the owner's abort or the risk).</summary>
        private const int RevokedCount = 3;
        /// <summary>Counter: unreachable.</summary>
        private const int UnreachableCount = 4;
        /// <summary>Counter: handed to vanilla (the kind isolated after its Make failed three times in a row; 2.22.9).</summary>
        private const int FellBack = 5;
        /// <summary>Counter: any other end (failed, outranked, handed, unfit…).</summary>
        private const int OtherCount = 6;
        /// <summary>Counter: risk aborts (inside revoked).</summary>
        private const int RiskCount = 7;
        /// <summary>The counters per group.</summary>
        private static Dictionary<string, int[]> counts => Mine.counts;
        /// <summary>The runs looked at this second (reused).</summary>
        private static readonly List<ActRun> watching = new List<ActRun>();
        /// <summary>Non-actuated leases whose risk was noted once (§4.7: a Detail line only in 2.22.2).</summary>
        private static HashSet<int> riskNoted => Mine.riskNoted;
        /// <summary>The longest a granted run waited for its objective (smoke: within 2 s), and runs checked.</summary>
        internal static int Watched { get => Mine.Watched; private set => Mine.Watched = value; }

        /// <summary>
        /// Once a second (Wiring, after the board's tick): every run's state. Completed → Done; abandoned → Unreachable when the
        /// bot's path is unreachable, else Failed; gone from the list → Failed; Done(lease) → Done; Abort(lease) → Revoked; on site
        /// without Measure improving by MinStep for StallAfter → Stalled; the risk above its cap × <see cref="AbortMargin"/> for
        /// <see cref="AbortAfter"/> s → Revoked "太危險：…" (§4.7). Not on site in time is the lease watchdog's (NoShow).
        /// </summary>
        public static void Watch(double now)
        {
            Executor.Trips.SettlePlaces();
            BoardJobs.Tick(now);
            Monitors?.Invoke(now);
            if (runs.Count == 0) { NoteMedicalRisk(now); return; }
            watching.Clear();
            watching.AddRange(runs);
            foreach (var run in watching)
            {
                if (run.Stopped) { Forget(run); continue; }
                try { Step(run, now); }
                catch (Exception e)
                {
                    Log.Problem(LogArea.Board, $"[CWP 執行器] {run.Group}：{run.What} 的監看出錯（{e.Message}）");
                    if (run.Lease == null) { Stop(run, EndCause.Failed, e.Message); }
                    else { End(run, LeaseEnd.Expired, EndCause.Failed, e.Message); }
                }
            }
            watching.Clear();
            NoteMedicalRisk(now);
        }

        /// <summary>Per-second hooks of the outcome monitors (App connects the executor's round line watch).</summary>
        internal static Action<double> Monitors;

        /// <summary>One run's second.</summary>
        private static void Step(ActRun run, double now)
        {
            Watched++;
            var lease = run.Lease;
            var o = run.Objective;
            if (lease != null && !lease.Live)
            {
                // Its lease ended elsewhere: its OnEnd stops it; a spec changed meanwhile leaves it to this.
                if (!double.IsNaN(lease.EndedAt) && now - lease.EndedAt > OrphanGrace) { Stop(run, lease.EndCause, "租約已結束"); }
                return;
            }
            var bot = run.Bot;
            if (bot == null || bot.Removed || bot.IsDead)
            {
                if (lease == null) { Stop(run, EndCause.Unfit, "人不在了"); }
                return;
            }
            if (o.IsCompleted)
            {
                // 2.22.2 review fix: vanilla completes a repair that someone else is doing (a player at it, a better hand's loop:
                // AIObjectiveRepairItems.IsItemRepairedByAnother, ds 89206): handed over, not done (the round line counted it).
                if (o is AIObjectiveRepairItem repair && repair.Item != null && !repair.Item.Removed && !repair.Item.IsFullCondition)
                {
                    Finish(run, LeaseEnd.Released, EndCause.Handed, "別人在修");
                    return;
                }
                Finish(run, LeaseEnd.Done, EndCause.Done, "完成");
                return;
            }
            if (o.Abandon)
            {
                // 2.26.0 (play 12-23): somebody else has the thing: he was quicker, the holder failed at nothing (as with a repair above).
                var (carried, destination) = Executor.CarryOf(o);
                if (carried is Item thing && !thing.Removed && thing.GetRootInventoryOwner() is Character other && other != bot && !other.IsDead)
                {
                    Finish(run, LeaseEnd.Released, EndCause.Taken, $"被 {other.Name} 拿走了");
                    return;
                }
                if (Executor.Delivered(carried, destination)) { Finish(run, LeaseEnd.Done, EndCause.Done, "完成"); return; }
                bool unreachable = (bot.AIController as HumanAIController)?.PathSteering?.CurrentPath?.Unreachable == true;
                Finish(run, LeaseEnd.Expired, unreachable ? EndCause.Unreachable : EndCause.Failed, unreachable ? "原版走不到" : "原版放棄了" + CarryStep(o, bot));
                return;
            }
            if (run.Manager == null || !run.Manager.Objectives.Contains(o)) { Finish(run, LeaseEnd.Expired, EndCause.Failed, RemovedWhy); return; }
            if (run.Finishing && !Executor.InCurrent(bot, o)) { Stop(run, EndCause.Handed, "放手了"); return; }
            var act = run.Act;
            if (act.Done != null && act.Done(lease)) { Finish(run, LeaseEnd.Done, EndCause.Done, "完成"); return; }
            if (act.Abort?.Invoke(lease) is string abort)
            {
                run.AbortTimedOut = act.AbortTimedOut?.Invoke(lease) == true;
                Finish(run, LeaseEnd.Expired, EndCause.Revoked, abort);
                return;
            }
            if (lease != null && TooDangerous(run, now, out string term))
            {
                Count(run.Group, RiskCount);
                SayRetreat(run, term);
                Finish(run, LeaseEnd.Expired, EndCause.Revoked, RiskWhy + term);
                return;
            }
            if (Stalled(run, now)) { Finish(run, LeaseEnd.Expired, EndCause.Stalled, StallWords(run)); }
        }

        /// <summary>
        /// Where vanilla gave a carry up: at which step, how far from what ("" for anything else). 2.26.0: vanilla never says why, and two
        /// of the round of 12-23 stayed open for it.
        /// </summary>
        private static string CarryStep(AIObjective o, Character bot)
        {
            var (thing, to) = Executor.CarryOf(o);
            if (thing == null) { return ""; }
            bool placing = to != null && ((o as AIObjectiveMoveItem)?.ContainObjective != null || thing.GetRootInventoryOwner() == bot);
            var goal = placing ? to.Item : thing;
            float metres = Microsoft.Xna.Framework.Vector2.Distance(bot.WorldPosition, goal.WorldPosition) / 100f;
            return $"（{(placing ? "放的時候" : "拿的時候")}，離 {goal.Name} {metres:0} 公尺）";
        }

        /// <summary>The welding tag vanilla's leak fixing looks for (AIObjectiveFixLeak :97).</summary>
        private static readonly Identifier WeldingTag = "weldingequipment".ToIdentifier();

        /// <summary>
        /// A stalled run's reason. 2.22.8 (K4, SPEC-2.22.8 §3.9 W2, &lt;BoardFixes weldboard&gt;): a weld (vanilla's
        /// AIObjectiveFixLeak) says "焊不動" with the tool and fuel check (Ref R102: AIObjectiveFixLeak.cs :97 the tool by its
        /// tag, :131 no welding fuel above condition 0), so the journal tells an empty tank from a beam that doesn't reach;
        /// anything else, or the switch off: "N 秒沒有進展" as before.
        /// </summary>
        private static string StallWords(ActRun run)
        {
            var act = run.Act;
            if (run.Objective is not AIObjectiveFixLeak || !Fixes.WeldBoard.On) { return $"{act.StallAfter:0} 秒沒有進展"; }
            var tool = run.Bot?.Inventory?.FindItemByTag(WeldingTag, true);
            if (tool == null) { return "焊不動（沒有焊槍）"; }
            if (tool.OwnInventory != null)
            {
                bool fuel = false;
                foreach (var item in tool.OwnInventory.AllItems)
                {
                    if (item.HasTag(Tags.WeldingFuel) && item.Condition > 0f) { fuel = true; break; }
                }
                if (!fuel) { return "焊不動（焊料用完）"; }
            }
            return $"焊不動（{act.StallAfter:0} 秒沒有進展）";
        }

        /// <summary>
        /// 2.22.8 (K4, 焊補 self-check c): how long the lease's run had been working on site without its measure improving when
        /// it was last watched (0: never on site, or no run), and the cause the watch ended it with (Unknown: the watch didn't).
        /// Read from the lease's end (the run is forgotten at the next watch).
        /// </summary>
        internal static double StillFor(BoardLease lease, double now, out EndCause meant)
        {
            meant = EndCause.Unknown;
            if (lease == null || !byLease.TryGetValue(lease, out var run)) { return 0.0; }
            meant = run.Meant;
            return run.Act?.Measure == null || double.IsNaN(run.OnSiteAt) ? 0.0 : now - Math.Max(run.BestAt, run.OnSiteAt);
        }

        /// <summary>
        /// Working on site (APPROX: its objective is the bot's current one, isn't walking there and isn't fetching its gear)
        /// without Measure improving by MinStep for StallAfter seconds.
        /// </summary>
        private static bool Stalled(ActRun run, double now)
        {
            var act = run.Act;
            if (act.Measure == null) { return false; }
            float m = act.Measure(run.Lease);
            if (float.IsNaN(m)) { return false; }
            if (float.IsNaN(run.Best) || m >= run.Best + act.MinStep)
            {
                run.Best = m;
                run.BestAt = now;
            }
            bool onSite = Executor.InCurrent(run.Bot, run.Objective) && run.Objective.CurrentSubObjective is not AIObjectiveGoTo && !FetchingGear(run.Objective);
            if (!onSite)
            {
                run.OnSiteAt = double.NaN;
                return false;
            }
            if (double.IsNaN(run.OnSiteAt)) { run.OnSiteAt = now; }
            return now - Math.Max(run.BestAt, run.OnSiteAt) >= act.StallAfter;
        }

        /// <summary>
        /// 2.22.2 review fix: vanilla fetching what the work needs inside the run's own objective ("先拿裝備", as Leases.Detour):
        /// a tool or the welder (GetItem), a suit (FindDivingGear), the welder's fuel (FixLeak's ContainItem). Not a stall on
        /// site. A carrying run (MoveItem: StockMove) is its own item's fetch and keeps its measure.
        /// </summary>
        private static bool FetchingGear(AIObjective o)
        {
            if (o is AIObjectiveMoveItem) { return false; }
            foreach (var sub in o.GetSubObjectivesRecursive(false))
            {
                if (sub is AIObjectiveGetItem || sub is AIObjectiveFindDivingGear || (o is AIObjectiveFixLeak && sub is AIObjectiveContainItem)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// §4.7: the risk of the remaining route plus the site (HazardMap.RiskOf) above the cap of the lease's class by
        /// <see cref="AbortMargin"/> for <see cref="AbortAfter"/> s; <paramref name="term"/>: the worst term.
        /// </summary>
        private static bool TooDangerous(ActRun run, double now, out string term)
        {
            term = null;
            var lease = run.Lease;
            var parts = HazardMap.RiskOf(run.Bot, lease);
            // 2.22.2 review (spec-1): the grant's R, the sole-skill surcharge included, so the abort matches the grant.
            float risk = Total(parts, HazardMap.CapabilityLives(run.Bot));
            // APPROX (A2): un-migrated kinds' stakes come from Stakes.Default with the grant's nAboard (HazardMap.Aboard, players
            // counted; 2.22.2 review fix: the roster's bots alone gave a smaller cap than the grant's). The savable lives are
            // S·q, as the grant's cap (WorkBoard.Cells), so the abort is the grant's cap × AbortMargin.
            var stake = Stakes.Resolve(lease.Offer, HazardMap.Aboard());
            float savable = stake.Lives * stake.Q;
            if (risk <= 0f || Risk.WithinCap(lease.Class, risk / AbortMargin, savable, Weights.Default, out _))
            {
                run.RiskSince = double.NaN;
                return false;
            }
            if (double.IsNaN(run.RiskSince)) { run.RiskSince = now; }
            bool held = now - run.RiskSince >= AbortAfter;
            if (held) { term = TermWords(parts); }
            return held;
        }

        /// <summary>
        /// 2.22.2 review (consistency-3): the worst risk term in the speech language (Texts/Lines/Actuator.*.xml,
        /// cwpline.risk.term.*), for radio lines; the journal keeps <see cref="RiskParts.Worst"/>.
        /// </summary>
        internal static string TermWords(in RiskParts parts)
        {
            switch (parts.WorstKey())
            {
                case "pressure": return Lines.Get("risk.term.pressure", "水壓");
                case "drowning": return Lines.Get("risk.term.drowning", "溺水");
                case "lowair": return Lines.Get("risk.term.lowair", "缺氧");
                case "fire": return Lines.Get("risk.term.fire", "火");
                case "radiation": return Lines.Get("risk.term.radiation", "輻射");
                case "hostile": return Lines.Get("risk.term.hostile", "敵人");
                case "lane": return Lines.Get("risk.term.lane", "砲火射界");
                default: return Lines.Get("risk.term.high", "風險太高");
            }
        }

        /// <summary>2.22.2 review (consistency-3): a room's name for a radio line; outside the hulls, "outside" in the speech language.</summary>
        internal static string RoomWords(Hull hull) => hull == null ? Lines.Get("room.outside", "船外") : HullChart.RoomName(hull);

        /// <summary>The holder says it once (one speaker per event, ADDENDUM §9.2): 「&lt;room&gt; 太危險了（&lt;term&gt;），我先退出來！」</summary>
        private static void SayRetreat(ActRun run, string term)
        {
            var lease = run.Lease;
            string room = RoomWords(Leases.HullOf(lease.Offer.SiteHull) ?? run.Bot.CurrentHull);
            string text = Lines.Get("actuator.risk.retreat", "[room]太危險了（[term]），我先退出來！", ("room", room), ("term", term));
            Speech.Say(run.Bot, Talk.Alert, Topic.Board, text, $"cwprisk{lease.Key.Target}", $"risk:{lease.Key}", lease.Offer.Stake, 60f);
        }

        /// <summary>
        /// §4.7 for kinds the actuator doesn't run in 2.22.2 (medical and the rest): the same risk test, a Detail journal line
        /// once per lease, nothing ended.
        /// </summary>
        private static void NoteMedicalRisk(double now)
        {
            foreach (var lease in Leases.Table)
            {
                if (!lease.Live || lease.Class != WorkClass.Life || Of(lease) != null || riskNoted.Contains(lease.Id)) { continue; }
                // Boarding and Extract holders have their own abort (Combat/Boarding: Boarding.Watch), which does pull them back.
                if (lease.Kind == WorkKind.Boarding || lease.Kind == WorkKind.Extract) { continue; }
                var parts = HazardMap.RiskOf(lease.Bot, lease);
                float risk = Combine(parts);
                var stake = Stakes.Resolve(lease.Offer, HazardMap.Aboard());
                if (risk <= 0f || Risk.WithinCap(lease.Class, risk / AbortMargin, stake.Lives * stake.Q, Weights.Default, out _)) { continue; }
                riskNoted.Add(lease.Id);
                Journal.Verbose(Journal.Board, $"風險：{lease.Bot?.Name} 的 {lease.Label} 風險 {risk:0.00}（{parts.Worst()}）超過上限（2.22.2 只記錄，不撤回）");
            }
        }

        /// <summary>Ends a run: a leased one through the lease core (its OnEnd stops it), an un-leased one here.</summary>
        private static void Finish(ActRun run, LeaseEnd end, EndCause cause, string why)
        {
            if (run.Lease == null) { Stop(run, cause, why); }
            else { End(run, end, cause, why); }
        }

        /// <summary>
        /// Ends the run's lease with a cause. The lease core's public end (Leases.Release) takes no cause (contract gap, reported):
        /// the cause is written on the lease right after, before its queued OnEnd runs, as the core's own SetCause would, and
        /// counted under the executor's mechanism.
        /// </summary>
        private static void End(ActRun run, LeaseEnd end, EndCause cause, string why)
        {
            var lease = run.Lease;
            run.Meant = cause;
            Leases.Release(lease, end, why);
            lease.EndCause = cause;
            if (end != LeaseEnd.Done) { Audit.Count("執行器", "結束原因：" + EndCauses.Words(cause)); }
        }

        /// <summary>Forgets a stopped run.</summary>
        private static void Forget(ActRun run)
        {
            runs.Remove(run);
            if (run.Objective != null && byObjective.TryGetValue(run.Objective, out var r) && r == run) { byObjective.Remove(run.Objective); }
            if (run.Lease != null && byLease.TryGetValue(run.Lease, out var l) && l == run) { byLease.Remove(run.Lease); }
        }

        /// <summary>Counts one event of a group.</summary>
        private static void Count(string group, int counter)
        {
            if (!counts.TryGetValue(group ?? "", out var c)) { counts[group ?? ""] = c = new int[RiskCount + 1]; }
            c[counter]++;
        }

        /// <summary>The counter of an end's cause.</summary>
        private static int Outcome(EndCause cause) => cause switch
        {
            EndCause.Done => DoneCount,
            EndCause.Stalled => StalledCount,
            EndCause.Revoked => RevokedCount,
            EndCause.Unreachable => UnreachableCount,
            _ => OtherCount,
        };

        /// <summary>
        /// The round line: "執行器：損管 N（完成 M、卡住 K、撤回 R、到不了 U、交給原版 F）｜工作 …" ("": nothing ran).
        /// </summary>
        internal static string Report()
        {
            if (counts.Count == 0) { return ""; }
            var sb = new StringBuilder("執行器：");
            bool first = true;
            if (counts.TryGetValue(DamageGroup, out var damage)) { Append(sb, DamageGroup, damage); first = false; }
            foreach (var pair in counts)
            {
                if (pair.Key == DamageGroup) { continue; }
                if (!first) { sb.Append('｜'); }
                Append(sb, pair.Key, pair.Value);
                first = false;
            }
            return sb.ToString();
        }

        /// <summary>One group's part of the round line.</summary>
        private static void Append(StringBuilder sb, string group, int[] c) =>
            sb.Append($"{group} {c[Started]}（完成 {c[DoneCount]}、卡住 {c[StalledCount]}、撤回 {c[RevokedCount]}" +
                $"{(c[RiskCount] > 0 ? $"（太危險 {c[RiskCount]}）" : "")}、到不了 {c[UnreachableCount]}、交給原版 {c[FellBack]}" +
                $"{(c[OtherCount] > 0 ? $"、其他 {c[OtherCount]}" : "")}）");

        /// <summary>The live runs (smoke checks; read-only).</summary>
        internal static IReadOnlyList<ActRun> Runs => runs;
    }
}
