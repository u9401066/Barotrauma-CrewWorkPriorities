// 2.25.2 (a player's second, Teamwork/Partners): what a player at a patient lacks is one help job on the board like every other
// (Teamwork.Help.cs): the board picks who goes, the grant runs the existing hand-over. For a life it is Life work with the
// patient's stake; without a clock, so an unanswered one is no dead letter (the player is with the patient).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The help job for a player at a patient (2.25.2).</summary>
    internal static partial class Teamwork
    {
        /// <summary>The next item for the same player and patient is asked for this long (s) after the last trip began.</summary>
        private const double PlayerCareCooldown = 12.0;

        private static string PlayerCareKey(Character player, Character patient) => $"playercare:{player.ID}:{patient.ID}";

        /// <summary>
        /// Someone is wanted to bring <paramref name="item"/> to the player for his patient (asked every second while it is true).
        /// False: no board for it, or one was just brought. A trip under way or wanted: true.
        /// </summary>
        internal static bool BringToPlayer(Character player, Character patient, Item item, bool life, double now)
        {
            if (!Settings.Enabled || !HelpOnBoard || item == null) { return false; }
            string key = PlayerCareKey(player, patient);
            if (Running(key)) { return true; }
            if (Busy(key, now)) { return false; }
            if (!OfferHelp(Kind.PlayerCare, key, player, item, life ? LifeSaverPriority : SupplyPriority, PlayerCareCooldown, $"{item.Name}（{patient.Name}）",
                $"在處理 {patient.Name}，還缺 {item.Name}", c => !Carries(c, i => i == item) && item.IsInteractable(c), now)) { return false; }
            if (helpNeeds.TryGetValue(key, out var need)) { (need.Patient, need.Life) = (patient, life); }
            return true;
        }

        /// <summary>The offer of a help need: Support, or for a life at a player's hands Life with the patient's stake.</summary>
        private static WorkOffer HelpOffer(HelpNeed need, int site)
        {
            var cls = need.Life ? WorkClass.Life : WorkClass.Support;
            return new WorkOffer(new WorkKey(WorkKind.Job, need.Target.ID, (int)ErrandSource.Teamwork), $"{KindNames[(int)need.Kind]} → {need.Client.Name}", "Teamwork",
                LeaseRules.ClassValue(cls), siteHull: site, cls: cls, ttl: 3f, stake: need.Life ? CarePlan.LifeOf(need.Patient) : (Stake?)null);
        }

        /// <summary>The helper says to the player what it brings him, so he goes on with his hands on the patient.</summary>
        private static void SayBrings(HelpNeed need, Character helper) =>
            Speech.Tell(helper, need.Client, need.Life ? Word.Life : Word.Other, Topic.Medic, Lines.Get("partner.care.bring", "[player]，[patient]還缺[item]，我去拿，你繼續！",
                ("player", need.Client.DisplayName), ("patient", need.Patient.DisplayName), ("item", need.Target.Name)), $"cwpcarebring{need.Patient.ID}", 10f);
    }
}
