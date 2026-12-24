using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Which rod, which bot, and the swap itself.</summary>
    internal static partial class ReactorFuel
    {
        /// <summary>
        /// A free hand: the reactor's designated hand, else an engineer, else whoever is close and not busy with
        /// something ranked above the refuel (fire, the downed, suiting up), not at a battle station or the ammo run. A bot
        /// that already carries a rod this reactor takes comes first among equals (no trip to the cabinet).
        /// </summary>
        private static Character PickBot(Submarine mainSub, Watch watch, Item rod, float priority = float.NaN)
        {
            // A chore (2.20.7's burn-up) asks for a bot idler than the refuel does.
            if (float.IsNaN(priority)) { priority = Priority; }
            var item = watch.Item;
            Character best = null;
            float bestScore = float.MinValue;
            var hand = DamageControl.ReactorHand(item);
            foreach (var c in Character.CharacterList)
            {
                if (!MayHelp(mainSub, watch, c, priority)) { continue; }
                bool carries = Settings.Leftovers && c.Inventory?.FindItem(i => Loadable(i, c) && watch.Container.CanBeContained(i), recursive: true) != null;
                float score = (c == hand ? 30f : 0f)
                    + (Speech.IsJob(c, "engineer") ? 10f : 0f)
                    + (carries ? 12f : 0f)
                    + 10f * Math.Min(watch.Reactor.DegreeOfSuccess(c), 1f)
                    - Math.Min(Vector2.Distance(c.WorldPosition, item.WorldPosition) / 100f, 25f)
                    - (Gunnery.HoldsPost(c) || Gunnery.IsGunner(c) ? 25f : 0f)
                    - (WorldState.IsCaregiver(c) ? 15f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>This bot may take a reactor job of <paramref name="priority"/> now: ours, free, aboard, hands free, nothing as important under way.</summary>
        private static bool MayHelp(Submarine mainSub, Watch watch, Character c, float priority)
        {
            if (c == null || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsAboard(c, mainSub)) { return false; }
            if (c.AIController is not HumanAIController ai || c.LockHands) { return false; }
            var manager = ai.ObjectiveManager;
            if (Escort.HasActiveOrders(manager) || Casualty.IsWounded(c) || FireFighting.IsAssigned(c) || BuddyAid.IsHelping(c) ||
                SelfRescue.IsBreaching(c) || OutsideRescue.IsRescuer(c)) { return false; }
            var item = watch.Item;
            if (!item.IsInteractable(c) || !watch.Container.HasRequiredItems(c, addMessage: false)) { return false; }
            if (item.CurrentHull != null && ai.UnsafeHulls.Contains(item.CurrentHull)) { return false; }
            var current = manager.CurrentObjective;
            if (current != null && current.Priority >= priority) { return false; }
            return Executor.Trips.Active(manager, out var busy) == null || (busy.Kind != GearKind.Dive && Executor.Trips.PriorityFor(busy) < priority);
        }

        // ---------------------------------------------------------------- the job

        /// <summary>Sends <paramref name="bot"/> on a rod job at this reactor and logs <paramref name="text"/>.</summary>
        private static void Start(Watch watch, Character bot, RodJob kind, Item spare, Item worn, Item beside, double now, string text)
        {
            var manager = ManagerOf(bot);
            // One errand at a time: a lower one (restocking) waits.
            var current = Executor.Trips.Active(manager, out _);
            if (current != null)
            {
                Executor.Trips.Drop(manager, current, TripEnd.Preempted, "反應爐的燃料棒優先");
                TaskSpawner.Forget(bot, current);
            }
            var objective = new AIObjectiveSwapRod(bot, manager, watch.Item, watch.Reactor, watch.Container, kind, spare, worn, beside, () => HoldReason(watch, worn));
            bool chore = kind == RodJob.BurnUp || kind == RodJob.Clear;
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Fuel, $"{objective.What}{watch.Item.Name}", chore ? BurnUpPriority : Priority, chore ? Cond.Peace : Cond.None));
            if (!manager.Objectives.Contains(objective)) { return; }
            var job = new Job { Bot = bot, Objective = objective, Started = now };
            jobs[watch.Item] = job;
            watch.Note = null;
            if (kind == RodJob.Swap || kind == RodJob.Beside)
            {
                // 2.22.8 (K3): the owner's Swap mode runs the job on the owner lease (errand 28's rules, no claim of its own).
                if (OwnerOn && OwnerLease(watch.Item) is BoardLease owned && owned.Bot == bot)
                {
                    job.Owned = true;
                    Executor.Bind(owned, objective);
                }
                else { RegisterErrand(watch, job); }
            }
            Log($"[CWP 燃料] {Label(watch.Item)} {text}", Color.LightBlue);
        }

        private static void Follow(Watch watch, Job job, double now)
        {
            var manager = ManagerOf(job.Bot);
            var objective = job.Objective;
            if (objective.Done)
            {
                jobs.Remove(watch.Item);
                EndErrand(job, "燃料棒換好了");
                Executor.Trips.Drop(manager, objective, TripEnd.Completed, "燃料棒換好了");
                watch.HotSince = double.NaN;
                switch (objective.Job)
                {
                    case RodJob.BurnUp: burnedUp++; break;
                    case RodJob.Beside: besides++; break;
                    case RodJob.Relieve: relieved++; break;
                    case RodJob.Clear: cleared++; break;
                    default: swapped++; break;
                }
                if (job.Owned)
                {
                    // Nothing is left of it: the owner goes at the next step instead of standing out the mode's dwell.
                    watch.Seat.Since = watch.Seat.SwapAsk = double.NegativeInfinity;
                    if (objective.Job == RodJob.Swap) { watch.Seat.SwapDoneAt = now; }
                }
                Log($"[CWP 燃料] {Label(watch.Item)}：{job.Bot.Name} {objective.Result}（花了 {now - job.Started:0} 秒，溫度 {watch.Reactor.Temperature:0}）", Color.LightGreen);
                if (Settings.PutAway) { QueueStow(job.Bot, objective.TakenOut, now); }
                return;
            }
            // 2.21.0: the Errand lease's heartbeat (asking again for the key it holds), while it hasn't expired.
            if (!job.Owned && job.LeaseWhy == null && (objective.Job == RodJob.Swap || objective.Job == RodJob.Beside)) { RegisterErrand(watch, job); }
            // Waiting at the reactor for the rod's last seconds: said once per swap.
            if (objective.Holding != null && !job.HoldSaid)
            {
                job.HoldSaid = true;
                Log($"[CWP 燃料] {Label(watch.Item)}：{job.Bot.Name} {objective.Holding}", Color.LightBlue);
            }
            // The wait at the reactor takes at most the lead on top of the usual time.
            double limit = JobTimeout + (Settings.Wait ? Settings.Lead : 0f);
            bool gone = manager == null || !manager.Objectives.Contains(objective);
            bool late = now - job.Started > limit;
            string why = job.Bot.Removed || job.Bot.IsDead || !WorldState.IsAvailable(job.Bot) ? "無法行動"
                : objective.Failure != null ? objective.Failure
                : gone ? "改做更急的事"
                : objective.Abandon ? "做不到"
                : PlayerHere(watch.Item) ? "玩家在操作反應爐"
                : job.LeaseWhy != null ? $"租約逾時（{job.LeaseWhy}）"
                : late ? $"超過 {limit:0} 秒" : null;
            if (why == null) { return; }
            jobs.Remove(watch.Item);
            EndErrand(job, why);
            // Already off the list (something more urgent): its ending was recorded there, not guessed here.
            if (!gone) { Executor.Trips.Drop(manager, objective, late ? TripEnd.TimedOut : TripEnd.Removed, $"燃料棒沒換成：{why}"); }
            failedSwaps++;
            // Somebody hurt or gone on the way: the next one goes at once; any other failure is looked at again in a moment.
            bool able = WorldState.IsAvailable(job.Bot);
            if (able) { watch.CooldownUntil = now + FailCooldown; }
            var spare = objective.Spare;
            if (spare != null && !spare.IsOwnedBy(job.Bot)) { badSpares[spare] = now + BadSpareTime; }
            PutBack(job, leaveSpare: !able, now);
            Log($"[CWP 燃料] {Label(watch.Item)}：{job.Bot.Name} 沒換成（{why}）→ {(able ? $"{FailCooldown:0} 秒後再看" : "換別人去")}", Color.Orange);
        }

        /// <summary>
        /// What a rod job that ended has in hand: what it took out goes home (2.20.7), and so does the next rod, unless somebody else
        /// is to finish the swap (<paramref name="leaveSpare"/>): then it lies where the bot stands, aboard, for him to take.
        /// </summary>
        private static void PutBack(Job job, bool leaveSpare, double now)
        {
            var held = job.Objective.TakenOut.ToList();
            var spare = job.Objective.Spare;
            if (spare != null && !spare.Removed && spare.GetRootInventoryOwner() == job.Bot)
            {
                if (leaveSpare && WorldState.IsAboard(job.Bot, Submarine.MainSub)) { spare.Drop(job.Bot); }
                else { held.Add(spare); }
            }
            if (Settings.PutAway) { QueueStow(job.Bot, held, now); }
            else if (job.Bot.AIController is HumanAIController ai) { foreach (var rod in held.Where(r => !r.Removed)) { ai.StoreItem(rod); } }
        }

        /// <summary>
        /// Reactor.Update prefix (every frame, so cheap first): the fuel isn't what it was a frame ago, i.e. a rod went in,
        /// came out or burned out. On automatic control the fission rate and its target follow in this frame, so the
        /// heat stays what it was: no overheating when a rod is added, no brownout when one burns out next to another.
        /// Not while something already controls it by signals, and never more heat for a reactor that's too hot.
        /// </summary>
        public static void BalancePrefix(Reactor __instance)
        {
            float before = __instance.prevAvailableFuel;
            float after = __instance.AvailableFuel;
            if (before <= 0f || after <= 0f || Math.Abs(after - before) < RodStep) { return; }
            try
            {
                if (!Settings.Enabled || !Settings.Balance || !Config.Enabled || !Config.IsAuthority) { return; }
                if (!__instance.PowerOn || !__instance.AutoTemp || __instance.CurrentlyControlledBySignals || !WorldState.IsCrewSub(__instance.Item.Submarine)) { return; }
                if (after < before && __instance.Temperature > CoolAbove) { return; }
                float factor = before / after;
                float old = __instance.FissionRate;
                __instance.FissionRate = MathHelper.Clamp(old * factor, 0f, Math.Min(after, 100f));
                __instance.TargetFissionRate = MathHelper.Clamp(__instance.TargetFissionRate * factor, 0f, 100f);
                __instance.unsentChanges = true;
                balanced++;
                if (!Cadence.Due(ref balanceNote, GameClock.Now, 1.0)) { return; }
                Log($"[CWP 燃料] {Label(__instance.Item)} 燃料量 {before:0} → {after:0}：自動控制把分裂率 {old:0} 調成 {__instance.FissionRate:0}（發熱不變，溫度 {__instance.Temperature:0}）", Color.LightBlue);
            }
            catch (Exception e) { ModLog.Error("ReactorFuel.Balance", e); }
        }
    }
}
