// 2.22.6 K3 (SPEC-2.22.6 §3.5). With <CareFixes rescueboard> on, a bot radioing that a door won't open is a Support 40 BoardJob
// (Sub = ErrandSource.BuddyAid 25, Target = the door's item: an entity id, so it never meets an air job's key) published
// while the request lives (RequestLife 120 s) and the 2.22.5 checks hold (home side, the water rule SelfRescue.SafeToOpen).
// The appraisal is PickHelper's rules and the walk to the far side; the act is AIObjectiveDoor's stuck mode. A press that
// did nothing turns the same job into a cut (AIObjectiveBreach, SelfRescue's cutting rules and a cutter to hand or fetch),
// as 2.22.5's StartCut; pulled away: the board grants it again; failed: the 30 s pause (2.22.5's doorCooldown).
// 2.22.8 K2 (SPEC-2.22.8 §3.2): with <BoardFixes doorboard> the opening (not the cut) is a Life door intent with this plan to the
// DoorJob arbiter (one key per door: a flood close of the same door can't run beside it); the request lives while that lease does.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Buddy aid on the board (2.22.6 §3.5): the door requests.</summary>
    internal static partial class BuddyAid
    {
        /// <summary>One stuck crewmate's door job (built once; the offer refreshed each second).</summary>
        private sealed class DoorJob
        {
            /// <summary>The one stuck.</summary>
            public Character Stuck;
            /// <summary>The door.</summary>
            public Door Door;
            /// <summary>The room on the other side.</summary>
            public Hull Side;
            /// <summary>The job's key (the door's item).</summary>
            public WorkKey Key;
            /// <summary>The job published each second.</summary>
            public BoardJob Job;
            /// <summary>A press did nothing: the job is a cut now.</summary>
            public bool Cut;
            /// <summary>When it was last published.</summary>
            public double Seen;
        }

        /// <summary>The door jobs by the one stuck.</summary>
        private static readonly Dictionary<Character, DoorJob> doorBoard = new Dictionary<Character, DoorJob>();
        /// <summary>Door jobs to forget this second (reused).</summary>
        private static readonly List<Character> doorGone = new List<Character>();
        /// <summary>Per bot: whether it has a cutter to hand or to fetch, read at most once a second.</summary>
        private static readonly Dictionary<Character, (double At, bool Has)> cutters = new Dictionary<Character, (double, bool)>();

        /// <summary>The door requests' jobs this second (the 2.22.5 request checks; the request stays until the door is open).</summary>
        private static void PublishDoors(double now)
        {
            if (!Settings.Doors) { return; }
            doorGone.Clear();
            foreach (var pair in requests)
            {
                var stuck = pair.Key;
                var door = pair.Value.Door;
                if ((doorJobs.TryGetValue(stuck, out var held) && !held.Board) || (doorCooldown.TryGetValue(stuck, out double until) && now < until)) { continue; }
                bool live = doorBoard.TryGetValue(stuck, out var job) && (Leases.Holder(job.Key) != null || DoorIntents.Leased(job.Door));
                if (!live && (now - pair.Value.Time > RequestLife || stuck.Removed || stuck.IsDead || door.Item.Removed || door.CanBeTraversed))
                {
                    doorGone.Add(stuck);
                    continue;
                }
                var side = FarSide(door, stuck);
                if (side == null || !HomeScope.IsHome(side.Submarine))
                {
                    doorGone.Add(stuck);
                    continue;
                }
                if (!SelfRescue.SafeToOpen(door, SelfRescue.OutOfAir(stuck)))
                {
                    doorGone.Add(stuck);
                    Log.Problem(LogArea.Medical, $"[CWP 互助] {stuck.Name} 卡在 {SelfRescue.Name(door)}，但打開會讓水灌進較乾的艙房 → 不幫開", Color.Orange);
                    continue;
                }
                if (job == null || job.Door != door)
                {
                    job = NewDoorJob(stuck, door);
                    doorBoard[stuck] = job;
                }
                job.Side = side;
                job.Seen = now;
                job.Job.Offer = new WorkOffer(job.Key, $"{(job.Cut ? "切門" : "幫開門")}@{stuck.Name}", "BuddyAid", LeaseRules.ClassValue(WorkClass.Support),
                    siteHull: side.ID, cls: WorkClass.Support, needs: job.Cut ? WorkNeeds.BothHands : WorkNeeds.None, ttl: 3f);
                if (!job.Cut && DoorIntents.BoardDecides)
                {
                    bool urgent = SelfRescue.OutOfAir(stuck) || stuck.CurrentHull == null;
                    DoorIntents.Want(door, new DoorIntent(DoorWant.Open, Layer.Life, urgent ? 1f : 0.5f, DoorWhy.Rescue, stuck.ID, now), job.Job);
                }
                else { BoardJobs.Publish(job.Job); }
            }
            foreach (var stuck in doorGone) { requests.Remove(stuck); }
            doorGone.Clear();
            foreach (var pair in doorBoard)
            {
                if (pair.Value.Seen < now && Leases.Holder(pair.Value.Key) == null && !DoorIntents.Leased(pair.Value.Door)) { doorGone.Add(pair.Key); }
            }
            foreach (var stuck in doorGone) { doorBoard.Remove(stuck); }
            doorGone.Clear();
        }

        /// <summary>A door job and its callbacks, built once per (stuck, door).</summary>
        private static DoorJob NewDoorJob(Character stuck, Door door)
        {
            var job = new DoorJob { Stuck = stuck, Door = door, Key = new WorkKey(WorkKind.Job, door.Item.ID, (int)ErrandSource.BuddyAid) };
            job.Job = new BoardJob
            {
                Appraise = (bot, offer) => AppraiseDoor(job, bot),
                Act = lease => ActDoor(job, lease),
                Wanted = () => OnBoard && Settings.Enabled && Settings.Doors && !job.Door.Item.Removed && !job.Door.CanBeTraversed && !job.Stuck.Removed && !job.Stuck.IsDead,
                Ended = (lease, end, why) => EndedDoor(job, lease),
                Group = BuddyGroup,
            };
            return job;
        }

        /// <summary>PickHelper's rules and the walk to the far side; a cut also needs SelfRescue's cutting rules and a cutter.</summary>
        private static Appraisal AppraiseDoor(DoorJob job, Character bot)
        {
            var door = job.Door;
            string why = HelperUnfit(bot, job.Stuck, door.Item.WorldPosition);
            if (why == null && job.Cut)
            {
                if (!SelfRescue.Settings.CutDoors) { why = "不切門"; }
                else if (!SelfRescue.CanCut(door, bot, SelfRescue.OutOfAir(job.Stuck))) { why = "不能切這扇門"; }
                else if (!HasCutter(bot)) { why = "沒有切割工具"; }
            }
            if (why == null)
            {
                float seconds = HullChart.Seconds(bot, job.Side, running: false, out bool exact);
                if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { why = "走不到另一側"; }
                else if (Risky(bot, job.Side, false, job.Job.Offer, out var parts, out float risk) is string block) { why = block; }
                else { return new Appraisal(seconds, exact, risk, parts, 0f, 0f); }
            }
            return Appraisal.Blocked(why);
        }

        /// <summary>A cutter in hand or to fetch (SelfRescue.FindCutter), read at most once a second per bot.</summary>
        private static bool HasCutter(Character bot)
        {
            double now = Timing.TotalTime;
            if (cutters.TryGetValue(bot, out var c) && now - c.At < 1.0) { return c.Has; }
            if (cutters.Count > 64) { cutters.Clear(); }
            bool has = SelfRescue.FindCutter(bot, fetch: true) != null;
            cutters[bot] = (now, has);
            return has;
        }

        /// <summary>The grant: AIObjectiveDoor.ForStuck (or the cut, AIObjectiveBreach), the 2.22.5 lines; registered as the helper's job.</summary>
        private static Actuation ActDoor(DoorJob job, BoardLease lease)
        {
            var bot = lease?.Bot;
            var stuck = job.Stuck;
            var door = job.Door;
            if (bot?.AIController is not HumanAIController || door.CanBeTraversed || !OnBoard) { return null; }
            float priority = DoorPriority(stuck);
            RepairTool cutter = null;
            bool urgent = SelfRescue.OutOfAir(stuck);
            if (job.Cut)
            {
                cutter = SelfRescue.FindCutter(bot, fetch: true);
                if (cutter == null || !SelfRescue.CanCut(door, bot, urgent)) { return null; }
                Speech.Say(bot, Talk.Report, Topic.Buddy, $"{door.Item.Name}按了沒反應，我用{cutter.Item.Name}切開它，之後要修！", "cwpbuddycut", 60f);
                Log.Detail(LogArea.Medical, $"[CWP 互助] {SelfRescue.Name(door)} 按開關沒反應 → {bot.Name} 用 {cutter.Item.Name} 幫 {stuck.Name} 切開（工作板）", Color.LightBlue);
            }
            else
            {
                Speech.Say(bot, Talk.Report, Topic.Buddy, $"{stuck.Name}，等一下，我去另一邊幫你開{door.Item.Name}！", "cwpbuddydoor", 60f);
                Log.Detail(LogArea.Medical, $"[CWP 互助] {stuck.Name} 卡在 {SelfRescue.Name(door)} → {bot.Name} 去另一側（{job.Side.DisplayName.Value}）按開關（工作板）", Color.LightBlue);
            }
            return new Actuation
            {
                Make = (l, manager) =>
                {
                    AIObjective objective = job.Cut
                        ? new AIObjectiveBreach(l.Bot, manager, cutter, door) { Helping = stuck, HelpPriority = priority, Urgent = urgent }
                        : AIObjectiveDoor.ForStuck(l.Bot, manager, door, stuck, job.Side, priority);
                    doorJobs[stuck] = new Job { Helper = l.Bot, Objective = objective, LastCurrent = Timing.TotalTime, Board = true };
                    buddyGrants[l] = (stuck, objective);
                    return objective;
                },
                Done = l => door.CanBeTraversed,
            };
        }

        /// <summary>
        /// A door grant ended (2.22.5's PruneDoors on the board): open: the stuck one is told; pulled away: the request stays
        /// for the next grant; a press that did nothing: the job becomes a cut; any other failure: the 30 s pause. Pulled away is
        /// read from the lease's end cause (2.22.6 review rescue-3: the actuator abandons every unfinished objective before this
        /// runs, so the objective can't tell a revoke from a failure): a relief, more urgent work, a revoke, an order, a reflex,
        /// a hand-over or unfitness is not the helper's failure.
        /// </summary>
        private static void EndedDoor(DoorJob job, BoardLease lease)
        {
            if (lease == null || !buddyGrants.TryGetValue(lease, out var grant)) { return; }
            buddyGrants.Remove(lease);
            var stuck = job.Stuck;
            var objective = grant.Objective;
            if (doorJobs.TryGetValue(stuck, out var held) && held.Objective == objective) { doorJobs.Remove(stuck); }
            var door = job.Door;
            if (stuck.Removed || stuck.IsDead || door.Item.Removed) { return; }
            double now = Timing.TotalTime;
            var open = objective as AIObjectiveDoor;
            if (door.CanBeTraversed)
            {
                SelfRescue.Unblock(stuck);
                requests.Remove(stuck);
                if (open != null) { Log.Detail(LogArea.Medical, $"[CWP 互助] {lease.Bot?.Name} 幫 {stuck.Name} 打開了 {SelfRescue.Name(door)}", Color.LightGreen); }
                return;
            }
            if (!EndCauses.Penalised(lease.EndCause) && lease.EndCause != EndCause.Done && !(open != null && (open.Moot || open.PressFailed)))
            {
                Log.Detail(LogArea.Medical, $"[CWP 互助] {lease.Bot?.Name} 被叫去別的工作（{EndCauses.Words(lease.EndCause)}），{stuck.Name} 的門再找人", Color.Gray);
                if (requests.ContainsKey(stuck)) { requests[stuck] = (door, now); }
                return;
            }
            if (!objective.Abandon && !objective.IsCompleted)
            {
                if (requests.ContainsKey(stuck)) { requests[stuck] = (door, now); }
                return;
            }
            if (open != null && open.Moot) { requests.Remove(stuck); return; }
            if (open != null && open.PressFailed && SelfRescue.Settings.CutDoors && !job.Cut)
            {
                job.Cut = true;
                requests[stuck] = (door, now);
                return;
            }
            doorCooldown[stuck] = now + FailCooldown;
            if (open != null) { Log.Key(LogArea.Medical, $"[CWP 互助] {lease.Bot?.Name} 沒能幫 {stuck.Name} 打開 {SelfRescue.Name(door)}{(open.PressFailed ? "（按開關沒反應，也沒辦法切開）" : "")}", Color.Orange); }
        }
    }
}
