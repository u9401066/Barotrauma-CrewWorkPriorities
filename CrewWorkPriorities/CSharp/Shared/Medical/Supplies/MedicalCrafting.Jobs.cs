using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The one job for medicine under way, among the medic's other duties (review of 2.20.5). What a medic standing by
    /// or on its ward round takes on (<see cref="Takes"/>), that its round waits while it is on a job
    /// (<see cref="Holds"/>: the round, ranking above, walked it away from a running deconstructor, the job timed out as
    /// a failure and the patient's medicine came minutes later), and how a job ends: done, failed with its reason, or
    /// put down when there is trouble aboard. The jobs are marked as the medic's errand, not as medical restocking: a
    /// salvage run stands by a machine for a minute and more, and raised to 57 during damage control it outranked the
    /// medic's own leak and fire duties.
    /// </summary>
    internal static partial class MedicalCrafting
    {
        /// <summary>Taking medicine out of a machine is one walk.</summary>
        private const double CollectTimeout = 90.0;

        /// <summary>What the medic is doing when a job for medicine comes up.</summary>
        internal enum Duty { Free, Standby, Round }

        /// <summary>
        /// What a medic takes on (pure). Free: anything. Standing by a patient it can give nothing: what a patient needs
        /// now, or a single trip (a batch whose ingredients are all there, medicine taken out of a machine); a chain of
        /// salvaging and making kept it from the bedside for ten minutes for a medicine nobody waits for. On its ward
        /// round: only what a patient needs now. Checked by cwp:selftest.
        /// </summary>
        internal static bool Takes(Duty duty, bool patient, bool indirect) => duty switch
        {
            Duty.Free => true,
            Duty.Standby => patient || !indirect,
            _ => patient,
        };

        /// <summary>What this medic is doing now (null: something that comes before medicine).</summary>
        private static Duty? DutyOf(Character c)
        {
            if (c.AIController is not HumanAIController ai) { return null; }
            var current = ai.ObjectiveManager.CurrentObjective;
            // 2.21: free (the busy-by-rank idiom) through the roster; the callers asked the rest (an available medic at home).
            bool free = current == null || current is AIObjectiveIdle || current.Priority < Priority;
            if (RosterSweep.Free(c, FreeNeed.Legacy(Priority, FreeClaims.None, FreeFlags.MainSub | FreeFlags.AllowOrdered, null, WorkClass.Support), "MedicalCrafting.DutyOf", free))
            {
                return Duty.Free;
            }
            // Busy by rank, or (board on) refused by the roster while idle: then not free for medicine either.
            if (free) { return null; }
            return current is AIObjectiveStandBy ? Duty.Standby : current is AIObjectiveRounds ? Duty.Round : (Duty?)null;
        }

        /// <summary>This medic is on a job for medicine, or carries what it salvaged for one: its ward round waits.</summary>
        internal static bool Holds(Character medic) => medic != null && (job?.Bot == medic || (carrier == medic && Timing.TotalTime < carrierUntil));

        private static string Verb(JobKind kind) => kind switch { JobKind.Salvage => "拆", JobKind.Collect => "取出", _ => "做" };

        /// <summary>
        /// The job is made the medic's managed errand; false when vanilla didn't take the objective. 2.22.6 (§3.7): on the board
        /// (<see cref="OnBoard"/>) the grant is the lease, so no claim; a crisis craft (<paramref name="crisis"/>) is a Life
        /// step's: serious first aid's rank, held to no condition.
        /// </summary>
        private static bool Assign(AIObjectiveManager manager, AIObjective objective, string label, bool crisis = false)
        {
            // 2.22.2 review (spec-6): a job started after the battle (§21.6, the combat flag still up) isn't held to peace
            // (Cond.Peace gave it priority 0 until the flag dropped); Quiet() still ends it.
            var when = !crisis && WorldState.Holds(Cond.Peace) ? Cond.Peace : Cond.None;
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Craft, label, crisis ? CrisisPriority : Priority, when) { Errand = true });
            if (!manager.Objectives.Contains(objective)) { return false; }
            if (OnBoard) { return true; }
            // 2.21: an Errand lease (the caller sets the job right after); its expiry is the job's own timeout, now.
            // R23 legacy rescueboard
            RosterSweep.Claim(manager.character, ErrandSource.Crafting, manager.character.ID, $"醫療用品@{label}", "MedicalCrafting", WorkClass.Support, null, objective,
                held: () => job?.Objective == objective, lapse: () => { if (job?.Objective == objective) { job.Started = double.NegativeInfinity; } });
            return true;
        }

        /// <summary>
        /// Looks at the job every ten seconds: still going (nothing), done (what comes next), failed or timed out (the
        /// medicine waits, with the reason in the log), or trouble aboard (<paramref name="quiet"/> false): put down
        /// without counting as a failure. A machine already running finishes by itself, and what it leaves is used or
        /// taken out later.
        /// </summary>
        private static void Follow(double now, bool quiet)
        {
            if (job == null) { return; }
            var j = job;
            var manager = (j.Bot.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && !j.Objective.IsCompleted && !j.Objective.Abandon && manager.Objectives.Contains(j.Objective);
            double limit = j.Kind switch { JobKind.Salvage => SalvageTimeout, JobKind.Collect => CollectTimeout, _ => Timeout };
            if (running && quiet && now - j.Started < limit && !j.Bot.IsDead) { return; }
            // Not at it when the time ran out: first aid or an order took the medic, the job itself didn't fail.
            bool away = running && manager.CurrentObjective != j.Objective;
            if (running)
            {
                j.Objective.Abandon = true;
                manager.Objectives.Remove(j.Objective);
            }
            job = null;
            // 2.22.6: the board lease ends with the job (Released: the module's own wait decides when it is tried again).
            if (j.Lease?.Live == true) { Leases.Release(j.Lease, LeaseEnd.Released, j.Objective.IsCompleted ? "做完了" : "醫療用品工作結束"); }
            string what = $"{Verb(j.Kind)} {Name(j.Item)}";
            string purpose = j.Item == j.Target ? "" : $"（給 {Name(j.Target)} 用）";
            if (!j.Objective.IsCompleted)
            {
                // Still on it, or dropped with the rest of the peacetime chores when the fight began: not the job's failure.
                // R23 legacy rescueboard: the put-down for trouble aboard; on the board the job's Wanted withdraws it (quiet is passed true).
                if (!quiet && j.Failure == null && !j.Bot.IsDead)
                {
                    Wait(j, now + ShortRetry);
                    Log.Detail(LogArea.Medical, $"[CWP 醫療] {j.Bot.Name} 先放下「{what}」{purpose}：船上有狀況（戰鬥、損管、失火或登艦），平靜後 {ShortRetry:0} 秒再看", Color.LightBlue);
                    return;
                }
                failed++;
                string why = running ? (away ? $"被叫去做更急的事，過了 {limit:0} 秒" : $"超過 {limit:0} 秒") : j.Bot.IsDead || !WorldState.IsAvailable(j.Bot) ? "人倒下了" : j.Failure ?? "被叫去做更急的事";
                // Called away, timed out or a machine in use: tried again soon; a real failure (an ingredient gone, no power) waits.
                double wait = j.Failure == null || j.Busy ? ShortRetry : RetryAfter;
                Wait(j, now + wait);
                if (j.Salvage != null && j.Failure != null && !j.Busy) { GiveUpOn(j.Salvage, j.Bot); }
                Log.Problem(LogArea.Medical, $"[CWP 醫療] {j.Bot.Name} 沒{what}{purpose}（{why}，{wait:0} 秒後再試）", Color.Orange);
                return;
            }
            switch (j.Kind)
            {
                case JobKind.Batch:
                    made++;
                    // A device counts toward the round's limit once it turns up (SettleBatches), not if the fabricator cancels it.
                    if (MedicalKnowledge.IsReusable(j.Item)) { pending[j.Item] = new Batch { Fab = j.Batch.Fabricator, Recipe = j.Batch.Recipe, Before = j.Before }; }
                    // Started, not finished: the item turns up when the fabricator is done; don't start it again before.
                    skip[j.Target] = now + Settle;
                    float batch = j.Batch.Fabricator.GetRequiredTime(j.Batch.Recipe, j.Bot);
                    Expect(j.Batch.Fabricator.Item, j.Batch.Recipe.TargetItem, j.Patient, now + batch * 1.5 + Settle);
                    Log.Detail(LogArea.Medical, $"[CWP 醫療] {j.Bot.Name} 開始做 {Name(j.Item)}，約 {batch:0} 秒；做好後從製造機取出（留在裡面急救拿不到）", Color.LightGreen);
                    break;
                case JobKind.Ingredient:
                    float seconds = j.Batch.Fabricator.GetRequiredTime(j.Batch.Recipe, j.Bot);
                    ingredient = new Batch { Fab = j.Batch.Fabricator, Recipe = j.Batch.Recipe, Before = j.Before, Target = j.Target, Until = now + seconds * 1.5 + 60.0 };
                    Log.Detail(LogArea.Medical, $"[CWP 醫療] {j.Bot.Name} 開始做 {Name(j.Item)}{purpose}，約 {seconds:0} 秒", Color.LightGreen);
                    break;
                case JobKind.Collect:
                    Collected(j);
                    break;
                default:
                    Salvaged(j, now);
                    break;
            }
        }

        /// <summary>The job didn't get done: its medicine (taking out: that item) isn't tried again before <paramref name="until"/>.</summary>
        private static void Wait(Job j, double until)
        {
            if (j.Kind == JobKind.Collect) { leftAlone[j.Output] = until; }
            else { skip[j.Target] = until; }
        }
    }
}
