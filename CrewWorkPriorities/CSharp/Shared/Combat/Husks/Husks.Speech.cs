using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What is said about husks, and by whom.</summary>
    internal static partial class Husks
    {
        private static bool Speaks(Character c) =>
            c != null && !c.Removed && !c.IsDead && !c.IsIncapacitated && c.IsBot && c.IsOnPlayerTeam && c.CanSpeak;

        private static void Say(Character speaker, Talk kind, string text, string id, float cooldown, float delay = 0f)
        {
            if (!Speaks(speaker)) { return; }
            Speech.Say(speaker, kind, Topic.Husk, text, id, cooldown, delay);
        }

        /// <summary>The nearest crew bot that can see the husk.</summary>
        private static Character Witness(Character husk)
        {
            Character best = null;
            float bestDist = WitnessRange * WitnessRange;
            foreach (var c in Character.CharacterList)
            {
                if (!Speaks(c)) { continue; }
                float dist = Vector2.DistanceSquared(c.WorldPosition, husk.WorldPosition);
                if (dist >= bestDist || !Awareness.SeesThroughWindows(c, husk)) { continue; }
                best = c;
                bestDist = dist;
            }
            return best;
        }

        /// <summary>A medic bot, else the acting medic, else the patient itself (a bot), else any crew bot.</summary>
        private static Character Reporter(Character patient)
        {
            var medic = WorldState.AvailableMedics.FirstOrDefault(Speaks);
            if (medic != null) { return medic; }
            if (Speaks(WorldState.ActingMedic)) { return WorldState.ActingMedic; }
            if (Speaks(patient)) { return patient; }
            return Character.CharacterList.FirstOrDefault(Speaks);
        }

        private static string Room(Character c) => (c.CurrentHull ?? c.AnimController?.CurrentHull)?.DisplayName?.Value ?? "船上";

        private static string Duration(float seconds) =>
            seconds < 90f ? $"{seconds:0} 秒" : $"{seconds / 60f:0.#} 分鐘";
    }
}
