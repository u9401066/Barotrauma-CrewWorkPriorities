using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A mining order with nothing to mine around it. Vanilla gives a bot its orders again at every round start, so a mining
    /// order still standing when the last round ended comes back at a port or at the start of a level; 2.23.0 said "沒有看到礦"
    /// and a second later "礦採完了，採下 0 個". Now it says one line and rests: priority 0, the bot free for other work
    /// (Escort.HasActiveOrders), until minerals come near while the sub lies still.
    /// </summary>
    internal sealed partial class AIObjectiveHaul
    {
        private bool resting;
        /// <summary>Nothing to mine yet: the order stands, the bot does its usual work.</summary>
        internal bool Resting => resting && !finished;

        /// <summary>The order found nothing and has nothing under way: said once, then it rests.</summary>
        private bool RestIfNothing()
        {
            if (queue.Count > 0 || carried.Count > 0 || cutLoose.Count > 0) { return false; }
            resting = true;
            Haul.Log(character, $"採礦：{siteLabel}沒有看到礦 → 先做別的事，附近有礦（船也停著）再去採");
            Speech.Say(character, Talk.Report, Topic.Escort, Lines.Get("mine.none", "附近沒有看到礦，有的話我再去採。"), $"cwpmine{character.ID}", 10f);
            return true;
        }

        /// <summary>Asked with its priority (about once a second): still nothing to mine, or the sub is under way (HelmWatch's "still moving").</summary>
        private bool StillResting()
        {
            if (!resting) { return false; }
            if (!Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null || Submarine.MainSub.Velocity.Length() > HelmWatch.Settings.Speed) { return true; }
            Refill(Timing.TotalTime);
            if (queue.Count == 0) { return true; }
            resting = false;
            TellFound();
            return false;
        }
    }
}
