// 2.25.1 (several players): a player doing CPR counts. The medic beside him gives what it carries or goes for the life-saver at
// once (nobody's CPR stops for that walk), it doesn't push the player off the patient to do the same CPR, and the CPR he did is in
// the watch and the death report. Before, only a bot's CPR was known here.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>CPR by a player (2.25.1).</summary>
    internal static partial class Resuscitation
    {
        /// <summary>The player doing CPR on this patient now (null: none). No allocation.</summary>
        internal static Character PlayerCpr(Character patient)
        {
            if (patient == null) { return null; }
            foreach (var c in Character.CharacterList)
            {
                if (c.IsPlayer && c.SelectedCharacter == patient && c.AnimController?.Anim == AnimController.Animation.CPR && Players.Present(c)) { return c; }
            }
            return null;
        }

        /// <summary>Vanilla put the rescuer to CPR beside a player who is doing it: it lets go again (his hold comes back, FirstAidRules.Held).</summary>
        private static void LeaveCprTo(Character player, Character rescuer, Character patient)
        {
            if (player == null || rescuer.SelectedCharacter != patient || rescuer.AnimController == null || rescuer.AnimController.Anim != AnimController.Animation.CPR) { return; }
            rescuer.AnimController.Anim = AnimController.Animation.None;
            rescuer.DeselectCharacter();
        }

        /// <summary>The rescuer goes for the life-saver itself: said to the player who does CPR meanwhile, else that CPR stops.</summary>
        private static void SaySelfFetch(Fetch f, string item)
        {
            string line = PlayerCpr(f.Patient) is Character player
                ? Lines.Get("care.runner.covered", "[player]，你繼續 CPR，我去拿[item]！", ("player", player.DisplayName), ("item", item))
                : Lines.Get("care.runner.self", "沒人能幫忙拿[item]，我自己去，CPR 先停一下。", ("item", item));
            Speech.Say(f.Rescuer, Talk.Help, Topic.Medic, line, $"cwprunnerself{f.Patient.ID}", 60f);
        }
    }
}
