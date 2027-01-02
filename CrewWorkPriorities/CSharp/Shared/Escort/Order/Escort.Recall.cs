using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>One departure at a time. A finished automatic sortie must never become a standing escort order.</summary>
    internal static partial class Escort
    {
        /// <summary>Shared gate for every automatic departure into the water, including calls already on the board.</summary>
        internal static bool Reinforcing => Settings.Enabled && Settings.Reinforce && Settings.Reinforcements > 0;

        /// <summary>Only a confirmed dismissal of this follower on this trip. A casualty still gets a rescue.</summary>
        internal static bool Declined(Character bot, Character charge) =>
            bot != null && charge != null && Mine.declined.Contains((bot, charge)) && !Players.Helpless(charge);

        private static void ClearDismissals()
        {
            if (Mine.declined.Count == 0) { return; }
            Mine.declined.RemoveWhere(pair => !Config.IsManagedBot(pair.Bot) || pair.Charge.Removed ||
                pair.Charge.IsDead || AboardNow(pair.Charge));
        }

        /// <summary>A disconnected crew member is still a rescue target. A removed or dead body cannot lead another trip.</summary>
        private static bool Gone(Character charge) => charge == null || charge.Removed || charge.IsDead;

        /// <summary>Check both at the grant and when the actuator actually starts, after any queued player commands.</summary>
        private static bool MayStart(Character bot, AIObjectiveManager manager, Character charge, bool water) =>
            Config.Enabled && Config.IsAuthority && Settings.Enabled && (!water || Reinforcing) &&
            Config.IsManagedBot(bot) && manager != null && bot != charge && !bot.IsIncapacitated && !Gone(charge) &&
            !HasPlayerOrders(manager) && Of(manager) == null && !Declined(bot, charge) &&
            (!water || (IsAway(charge) && (!HomeScope.IsAtHome(bot) || StayInside.Holds == null || Boarding.Water.StayWaived(charge))));

        /// <summary>Water cover obeys the reinforcement switch. Boarding and extraction have their own switches.
        /// Finish a live drag before acting on a recall. Explicit orders win immediately.</summary>
        internal static bool RecallDue(bool ordered, bool dragging, bool enabled, bool water, bool reinforce, bool lost, bool home) =>
            ordered || (!dragging && (!enabled || lost || (water && (!reinforce || home))));

        /// <summary>Check the owner before a lease could be kept as an independent reinforcement.</summary>
        private static bool Recall(Sortie s, bool ordered = false)
        {
            var bot = s.Bot;
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            bool retired = !Config.IsManagedBot(bot) || manager == null;
            ordered |= !retired && (HasPlayerOrders(manager) || Of(manager) != null);
            bool gone = Gone(s.Charge);
            bool water = !s.Board || s.Vessel == 0;
            bool home = !gone && water && !IsAway(s.Charge);
            bool dragging = !retired && !s.Objective.Abandon && s.Objective.FinishingRescue;
            if (!retired && !RecallDue(ordered, dragging, Settings.Enabled, water, Reinforcing, gone, home)) { return false; }
            string why = retired ? "增援的人不在了" : ordered ? "有別的指令" : gone ? "陪同對象已經不在了"
                : home ? $"{s.Charge.Name} 回到船上了" : "船外增援關閉";
            StopSortie(s, manager, why, ordered, returnHome: !retired && !ordered);
            return true;
        }

        /// <summary>Drop only the exact automatic objective. An old lease's deferred end cannot affect a replacement.</summary>
        private static void StopSortie(Sortie s, AIObjectiveManager manager, string why, bool ordered, bool returnHome)
        {
            var bot = s.Bot;
            if (!sorties.TryGetValue(bot, out var current) || current != s) { return; }
            sorties.Remove(bot);
            s.Objective.Abandon = true;
            manager?.Objectives.Remove(s.Objective);
            foreach (var lease in Leases.All(bot))
            {
                if (lease.Live && lease.Objective == s.Objective && EscortKey(lease.Key))
                {
                    Leases.Release(lease, ordered ? LeaseEnd.Ordered : LeaseEnd.Released, why);
                }
            }
            CrewWorkPriorities.Log.Line($"[CWP 增援] {bot.Name} 結束增援：{why}", Microsoft.Xna.Framework.Color.LightGreen);
            if (returnHome) { ReturnIfFree(bot, manager, why); }
        }

        /// <summary>Do not make a passenger jump out of their own moving shuttle. A disabled or orphaned manual
        /// escort may go home without removing its order, which can follow a respawn later.</summary>
        private static void ReturnIfFree(Character bot, AIObjectiveManager manager, string why, AIObjectiveEscort idle = null)
        {
            if (manager == null || !Config.IsManagedBot(bot) || bot.IsIncapacitated || manager.ForcedOrder != null ||
                !IsAway(bot) || IsOwnVessel(RoomSub(bot) ?? bot.Submarine) || OutsideRescue.IsRescuer(bot) ||
                bot.SelectedCharacter is { IsDead: false, IsIncapacitated: true }) { return; }
            foreach (var order in manager.CurrentOrders)
            {
                if (order != null && order.Identifier != DismissOrder && (idle == null || order.Objective != idle)) { return; }
            }
            Stranded.SendHome(manager, bot, why, "收到，我先回船上。");
        }
    }
}
