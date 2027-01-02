using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One water party shares a reinforcement limit. Explicit escort orders and enemy-vessel crews keep their own jobs.</summary>
    internal static partial class Escort
    {
        /// <summary>How many effective automatic hands are already on their way or present for this charge.</summary>
        internal static int ActiveReinforcements(Character charge)
        {
            if (Gone(charge)) { return 0; }
            int count = 0;
            foreach (var s in sorties.Values)
            {
                if (s.Charge == charge && WaterHand(s) && (!s.Surplus || CarryingPatient(s))) { count++; }
            }
            return count;
        }

        /// <summary>Keep real drags, then the threatened member's guards, then those already there. Break ties by bot ID.</summary>
        internal static int TrimReinforcements(Character preferred, List<Character> party, int hands)
        {
            if (Gone(preferred) || sorties.Count == 0) { return 0; }
            var group = Mine.waterHands;
            group.Clear();
            foreach (var s in sorties.Values)
            {
                if (s.Charge != preferred && (party == null || !party.Contains(s.Charge))) { continue; }
                s.Surplus = false;
                if (!WaterHand(s)) { continue; }
                s.Water = true;
                bool present = s.Objective.InField && IsAway(s.Bot);
                int rank = RetentionRank(CarryingPatient(s), s.Charge == preferred, present);
                group.Add((s, rank));
            }
            if (group.Count > hands)
            {
                group.Sort(static (a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : a.Hand.Bot.ID.CompareTo(b.Hand.Bot.ID));
            }
            int kept = 0;
            foreach (var entry in group)
            {
                if (kept < hands || CarryingPatient(entry.Hand)) { kept++; continue; }
                entry.Hand.Surplus = true;
                entry.Hand.WasDown = Players.Helpless(entry.Hand.Charge);
            }
            group.Clear();
            return kept;
        }

        /// <summary>Keep patients in hand before assigning the remaining seats to the player most at risk.</summary>
        internal static int RetentionRank(bool carrying, bool preferred, bool present) =>
            (carrying ? 4 : 0) + (preferred ? 2 : 0) + (present ? 1 : 0);

        /// <summary>Keep an actual rescue even if the escort is bringing a different teammate home.</summary>
        private static bool CarryingPatient(Sortie s) => s.Objective.FinishingRescue ||
            (s.Bot.SelectedCharacter is { Removed: false, IsDead: false } patient && Players.Helpless(patient));

        /// <summary>Use the bot's own lease index. An objective awaiting binding can already own its seat.</summary>
        private static BoardLease SortieLease(Sortie s)
        {
            var held = Mine.escortLeases;
            Leases.AllInto(s.Bot, held);
            BoardLease found = null;
            foreach (var lease in held)
            {
                if (lease == null || !lease.Live || lease.Kind is not (WorkKind.Boarding or WorkKind.Extract)) { continue; }
                if (lease.Objective == s.Objective) { found = lease; break; }
                if (lease.Objective == null && lease.Key.Target == s.Charge?.ID) { found = lease; }
            }
            held.Clear();
            return found;
        }

        /// <summary>A boarding lease can change at the current tick. Its live key takes precedence over its previous route.</summary>
        private static bool WaterHand(Sortie s)
        {
            if (!WorldState.IsAble(s.Bot) || !Config.IsManagedBot(s.Bot) || Gone(s.Charge) ||
                !IsAway(s.Charge) || Sides.PlaceOf(s.Charge) == Place.EnemyVessel ||
                s.Objective is not { Auto: true, Abandon: false } || s.Lapsed) { return false; }
            var manager = (s.Bot.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || Of(manager) != null || HasPlayerOrders(manager) || !manager.Objectives.Contains(s.Objective)) { return false; }
            if (!s.Board) { return s.Water; }
            var lease = SortieLease(s);
            if (lease != null) { return Boarding.Water.IsWater(lease.Key); }
            // An ended board lease can still be waiting for its callback. Only a guard already out will stay.
            return s.Water && IsAway(s.Bot);
        }

        /// <summary>Run in the escort update after player orders have been checked, never inside a board publisher.</summary>
        private static bool RecallSurplus(Sortie s)
        {
            if (!s.Surplus) { return false; }
            s.Surplus = false;
            if (!WaterHand(s) || CarryingPatient(s) || (!s.WasDown && Players.Helpless(s.Charge))) { return false; }
            const string reason = "船外小隊已有足夠增援";
            Journal.Note(Journal.Board, $"{s.Bot.Name} 結束支援 {s.Charge.Name}，{reason}");
            StopSortie(s, (s.Bot.AIController as HumanAIController)?.ObjectiveManager, reason, ordered: false, returnHome: true);
            return true;
        }
    }
}
