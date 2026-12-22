using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A medic operates on a patient (<see cref="Surgery.Op"/>), or closes one left open (close-up). Before the first cut
    /// it gets everything the operation uses (never after it), then goes to the patient and stays there; four times a
    /// second <see cref="Surgery.Think"/> checks the last use and does the next step. The operation's memory is in the
    /// Op, not here: vanilla resets an objective whenever it is selected again. Before the first cut it ranks as the
    /// downed do (an urgent operation, such as a ruptured aorta, as the dying do); once a limb is open, just below vanilla's
    /// emergencies, so an order doesn't take the medic away: it aborts and closes first. Taken away anyway (fleeing a fire),
    /// it closes as soon as it is back, and if it stays away someone else is sent (Surgery.Operate.cs).
    /// Its fetches and its walk run alongside (concurrent): it ends them itself as soon as the item is carried or the
    /// patient is near, whatever vanilla's GetItem or GoTo think, and gives them a time limit (live run 132: three
    /// operations stood still for 150 s behind a sub-objective that never finished, without a word in the log).
    /// </summary>
    internal sealed class AIObjectiveOperate : AIObjective
    {
        private const int MaxGoToFailures = 3;
        /// <summary>A fetch that hasn't brought the item after this long is given up (s); the walk to the patient likewise.</summary>
        internal const double FetchLimit = 45.0, WalkLimit = 45.0;

        public override Identifier Identifier { get; set; } = "cwp operate".ToIdentifier();
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;

        public readonly Character Patient;
        internal readonly Surgery.Op Op;
        private AIObjectiveGoTo goTo;
        private AIObjectiveGetItem getItem;
        private double nextThink, nextFetch, walkingSince = double.NaN;
        /// <summary>2.22.10.2 review (supply-2): while a claimed copy is awaited, the next pick (once a second).</summary>
        private double nextPick;
        private (Identifier Id, bool More)? fetching;
        private int goToFailures;

        public AIObjectiveOperate(Character character, AIObjectiveManager objectiveManager, Surgery.Op op) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Op = op;
            Patient = op.Patient;
        }

        /// <summary>Still this operation's objective (a close-up replaces it).</summary>
        private bool Mine => Op.Objective == this && !Op.Finished;

        public override float GetPriority()
        {
            if (!Mine)
            {
                Priority = 0f;
                IsCompleted = true;
                return Priority;
            }
            Priority = Op.Open || Op.Progress.CloseOnly || Op.Progress.Aborting != null ? Surgery.OpenPriority
                : Op.Plan.Urgent ? Surgery.UrgentPriority : Surgery.PrepPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => !Mine;

        public override void Act(float deltaTime)
        {
            if (!Mine)
            {
                IsCompleted = true;
                return;
            }
            double now = Timing.TotalTime;
            Op.LastActed = now;
            if (Patient.Removed || Patient.IsDead)
            {
                Surgery.Finish(Op, Patient.IsDead ? "病人死亡" : "病人不見了");
                IsCompleted = true;
                return;
            }
            // What to fetch, looked at twice a second (inventory searches). Nothing more to fetch ends a fetch still running.
            if (now >= nextFetch)
            {
                nextFetch = now + 0.5;
                var want = Surgery.ToFetch(Op, character);
                Surgery.Fetching(Op, character, want?.Id, now);
                fetching = want;
                if (want == null) { RemoveSubObjective(ref getItem); }
            }
            // 2.23.1 (makeroom): no slot could be freed: to the patient first, the tools are laid there (below) and the fetch goes on.
            if (Op.LayNow) { RemoveSubObjective(ref getItem); }
            else if (fetching is { } fetch)
            {
                if (Surgery.FetchOverdue(Op, fetch.Id, now, FetchLimit))
                {
                    RemoveSubObjective(ref getItem);
                    // 2.22.10.2 review (medical-3): a failed arrest needle lets the operation go on, so look again at once.
                    (fetching, nextFetch) = (null, 0);
                    Surgery.FetchFailed(Op, fetch.Id, $"去拿 {Surgery.ItemName(fetch.Id)} 太久還沒拿到");
                    return;
                }
                // 2.21.1: two items wanted in turn reset each other's clock; the whole run has a limit too.
                if (Surgery.FetchStuck(Op, now, FetchLimit))
                {
                    RemoveSubObjective(ref getItem);
                    (fetching, nextFetch) = (null, 0);
                    Surgery.FetchFailed(Op, fetch.Id, $"器械拿不齊（{Surgery.FetchIds(Op)}）");
                    return;
                }
                RemoveSubObjective(ref goTo);
                walkingSince = double.NaN;
                // 2.22.10.2 K2 (SPEC K2.2): the judged item is the fetched item. The supply source picks one (either side of the
                // dock when a life is at stake) and that very item is fetched; the "same side by identifier to vanilla" branch is
                // gone (vanilla's own search picks its own copy). Picked only when a fetch starts, not on every frame of it.
                // As TryAddSubObjective does: one vanilla removed without a word is gone (a new pick then).
                if (getItem != null && !subObjectives.Contains(getItem)) { getItem = null; }
                if (getItem == null)
                {
                    if (now < nextPick) { return; } // R20 instance: this objective's own wait for a claimed copy
                    var item = Surgery.PickFor(Op, character, fetch.Id, out string why, out bool claimed);
                    var made = item == null ? null : SupplySource.Fetch(character, item, objectiveManager);
                    if (made == null)
                    {
                        // 2.22.10.2 review (supply-2): only another errand's claim refuses: wait for it (FetchOverdue bounds the wait).
                        if (item == null && claimed)
                        {
                            nextPick = now + 1.0;
                            Surgery.FetchWaits(Op, character, fetch.Id, FetchLimit);
                            return;
                        }
                        (fetching, nextFetch) = (null, 0);
                        Surgery.FetchFailed(Op, fetch.Id, why);
                        return;
                    }
                    // 2.23.1: the same item twice within 2 s waits; room is there or can be made, or the tools are laid by the patient.
                    if (!Surgery.MayFetch(Op, character, fetch.Id, now)) { nextPick = now + 0.25; return; }
                    if (!Surgery.RoomAhead(Op, character, item, out string room) && Surgery.LayOrStop(Op, character, fetch.Id)) { return; }
                    Surgery.FetchStart(Op, character, item, room);
                    TryAddSubObjective(ref getItem, () => made,
                        onCompleted: () =>
                        {
                            RemoveSubObjective(ref getItem);
                            Surgery.FetchDone(Op, character);
                            // Look again at once: a stale "fetch one more" mustn't start another trip.
                            fetching = null;
                            nextFetch = 0;
                        },
                        onAbandon: () =>
                        {
                            RemoveSubObjective(ref getItem);
                            fetching = null;
                            nextFetch = 0;
                            Surgery.FetchAbandoned(Op, fetch.Id);
                        });
                }
                return;
            }
            RemoveSubObjective(ref getItem);
            if (!Surgery.Near(character, Patient))
            {
                if (double.IsNaN(walkingSince))
                {
                    walkingSince = now;
                    Surgery.Walking(Op, character);
                }
                else if (now - walkingSince > WalkLimit)
                {
                    RemoveSubObjective(ref goTo);
                    Surgery.CantReach(Op, $"走了 {WalkLimit:0} 秒還沒到病人身邊");
                    return;
                }
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(Patient, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, minimumCloseEnoughDistance: 70f)
                    {
                        SpeakIfFails = false,
                        DebugLogWhenFails = false,
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref goTo);
                        if (++goToFailures >= MaxGoToFailures) { Surgery.CantReach(Op, null); }
                    });
                return;
            }
            // Near enough: the walk is over whether vanilla's GoTo finished or not.
            RemoveSubObjective(ref goTo);
            walkingSince = double.NaN;
            if (Op.LayNow)
            {
                Surgery.LayTools(Op, character);
                (fetching, nextFetch) = (null, 0);
                return;
            }
            // Stand by the patient while working (vanilla's idle steering would walk off).
            (character.AIController as HumanAIController)?.SteeringManager?.Reset();
            // 2.21.1 (C-09): pulling a patient who drifted out of the bed's range back to it (Surgery.BedRange.cs).
            if (Surgery.PullStep(Op, character, out var pull)) { SteeringManager.SteeringManual(deltaTime, pull); }
            // R20 instance: this operation's think step
            if (now < nextThink) { return; }
            nextThink = now + 0.25;
            if (Surgery.Think(Op, now)) { IsCompleted = true; }
        }

        /// <summary>Taken away with a limb open (only vanilla's emergencies outrank it then): it closes first when back.</summary>
        public override void OnDeselected()
        {
            base.OnDeselected();
            if (!Mine || !Op.Open || Op.Progress.Aborting != null || Op.Progress.CloseOnly) { return; }
            Op.Interrupted = true;
            var now = objectiveManager.CurrentObjective;
            Op.Interruption = $"被叫去{(now != null ? Executor.Trips.Describe(now) : "別的事")}";
            Log.Problem(LogArea.Medical, $"[CWP 手術] {character.Name} 替 {Patient.Name} 開刀時{Op.Interruption}，回來先縫合", Color.Orange);
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            getItem = null;
            fetching = null;
            nextThink = nextFetch = 0;
            walkingSince = double.NaN;
        }
    }
}
