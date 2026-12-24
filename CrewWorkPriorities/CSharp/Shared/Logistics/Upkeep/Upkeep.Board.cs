// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, BoardJobs wave 2); body K2. App/BoardKinds.Logistics calls Publish once a second as a
// board-job source (its own try and perf slot). The home upkeep's three parts are board jobs of their own sources, all Rest
// at their old bands, class Upkeep (as 2.22.6's claims), 0 lives (A-7.5):
// - the overhaul (ErrandSource.Overhaul 15): each device the scan found (sub first, most worn first; the hands free plus two)
//   is a job; the appraisal is 2.22.6's per-bot rule (skill, a repair job for it, vanilla's viability, the station's gate)
//   with the walk and an approximated skill term (a less skilled hand costs up to SkillSeconds more: 2.22.6 picked the most
//   skilled first); the grant runs vanilla's single repair at <Upkeep overhaulpriority> (+2 while at it) through the Job
//   kind's band (BoardJob.Priority), given up by 2.22.6's rules (OverhaulAbort), at most <Upkeep overhaulhands> at a time;
// - the round (ErrandSource.UpkeepRound 14) and the restock (ErrandSource.Restock 13): Upkeep.RoundJobs.cs.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): the upkeep round, overhaul and restock as wave-2 board jobs.</summary>
    internal static partial class Upkeep
    {
        /// <summary>The report group of the three upkeep parts (the round line 雜務's 保養).</summary>
        private const string Group = "保養";
        /// <summary>The board's source number of the overhaul.</summary>
        private const int OverhaulSource = (int)ErrandSource.Overhaul;
        /// <summary>An approximation (labelled): the seconds a hand with no skill at all costs more than a perfect one (2.22.6: the most skilled first).</summary>
        private const float SkillSeconds = 30f;

        /// <summary>The overhaul jobs made so far by device id.</summary>
        private static BoardJobs.JobCache<Job> overhaulJobs => Mine.overhaulJobs;
        /// <summary>The devices the last scan offers to the board (reused).</summary>
        private static List<Job> overhaulDue => Mine.overhaulDue;

        /// <summary>
        /// Once a second (BoardJobs.Sources, &lt;BoardFixes jobswave2&gt; and &lt;Upkeep enabled&gt;): the overhaul's due devices, the
        /// round and the restock as board jobs. No allocation once a job exists.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!BoardJobs.Wave2 || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            overhaulJobs.Trim(now);
            PublishRound();
            PublishRestock(now);
            if (overhauls.Count >= Settings.OverhaulHands || overhaulPaused != null || Settings.Overhaul <= 0f) { return; }
            foreach (var job in overhaulDue)
            {
                if (job.Bot != null || job.Item.Removed) { continue; }
                job.Board.Offer = BoardJobs.ChoreOffer(job.Item.ID, OverhaulSource, job.Board.Offer.Label, "Upkeep", Settings.OverhaulPriority, WorkClass.Upkeep, job.Item.CurrentHull);
                BoardJobs.Publish(job.Board);
            }
        }

        /// <summary>The device's overhaul job and state (made once per device).</summary>
        private static Job OverhaulState(Item item)
        {
            if (overhaulJobs.TryGet(item.ID, out _, out var job)) { return job; }
            job = new Job { Item = item };
            var state = job;
            job.Abort = lease => OverhaulAbort(state);
            job.Done = lease => OverhaulDoneNow(state);
            job.Board = new BoardJob
            {
                Offer = BoardJobs.ChoreOffer(item.ID, OverhaulSource, $"整修：{item.Name}", "Upkeep", Settings.OverhaulPriority, WorkClass.Upkeep, item.CurrentHull),
                ClaimWhenLegacy = true,
                Appraise = (bot, offer) => OverhaulAppraise(bot, state),
                Can = bot => Capable(bot, state.Item),
                ActFor = bot => OverhaulActFor(bot, state),
                Wanted = () => state.Bot != null || (Settings.Enabled && Settings.Overhaul > 0f && overhaulPaused == null && (!BoardJobs.Wave2 || overhaulDue.Contains(state))),
                Closed = (bot, cause, why) => OverhaulClosed(state, bot, cause, why),
                Priority = () => Settings.OverhaulPriority + (state.Bot != null && AIObjectiveRepairItem.IsRepairing(state.Bot, state.Item) ? AtItBonus : 0f),
                Group = Group,
            };
            overhaulJobs.Add(item.ID, job.Board, job);
            return job;
        }

        /// <summary>One bot's cell: 2.22.6's per-bot rule (the board's variant), then the walk plus the skill term.</summary>
        private static Appraisal OverhaulAppraise(Character bot, Job job)
        {
            if (job.Bot != null && job.Bot != bot) { return Appraisal.Blocked("別人在修"); }
            if (OverhaulBotWhyNot(bot, job.Item, true, out float skill) is string why) { return Appraisal.Blocked(why); }
            float work = Weights.Default.DefaultWork + (1f - MathHelper.Clamp(skill, 0f, 1f)) * SkillSeconds;
            return BoardJobs.ChoreAppraisal(bot, job.Item.CurrentHull, work, WorkClass.Upkeep);
        }

        /// <summary>
        /// The grant (or the old pick): a hand free (at most &lt;Upkeep overhaulhands&gt;), the device still a target, the bot
        /// fit (the board's variant: the old pick already asked), then vanilla's single repair (OverhaulActuation). Null: not now.
        /// </summary>
        private static Actuation OverhaulActFor(Character bot, Job job)
        {
            double now = GameClock.Now;
            var item = job.Item;
            if (bot == null || job.Bot != null || overhauls.ContainsKey(bot) || overhauls.Count >= Settings.OverhaulHands) { return null; }
            if (Settings.Overhaul <= 0f || !DockedSafe || Busy() != null || !OverhaulKind(item) || OverhaulWhyNotFor(item, now) != null) { return null; }
            if (BoardJobs.Wave2 && OverhaulBotWhyNot(bot, item, true, out _) != null) { return null; }
            job.Bot = bot;
            job.Objective = null;
            job.From = job.Last = item.ConditionPercentage;
            job.Started = job.LastProgress = now;
            overhauls[bot] = job;
            Log($"{bot.Name} 去整修 {Label(item)} {item.ConditionPercentage:0}%（停靠中不會損耗，補到 100%）", Color.LightBlue);
            return OverhaulActuation(bot, item, job);
        }
    }
}
