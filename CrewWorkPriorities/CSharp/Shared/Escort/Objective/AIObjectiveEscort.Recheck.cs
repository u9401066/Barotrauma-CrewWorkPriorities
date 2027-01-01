using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Vanilla can close a rescue while the last dressing is still stopping blood loss.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        private Character observing;
        private double startedCare, checkUntil, improvedAt;
        private float lastBlood, lastVitality;

        private void BeginCare(Character p)
        {
            observing = null;
            startedCare = GameClock.Now;
            lastBlood = p.Bleeding;
            lastVitality = p.Vitality;
        }

        internal static bool DressingHelped(bool applied, float bloodBefore, float blood, float vitalityBefore, float vitality) =>
            applied && blood > 0f && bloodBefore - blood >= 1f && vitality > vitalityBefore;

        internal static bool StillImproving(double left, double sinceProgress, float bloodChange, float vitalityChange) =>
            left > 0 && sinceProgress <= 1.5 && bloodChange <= 0f && vitalityChange >= 0f;

        // Only this medic and leader. Another injury, a handoff, leaving the room or losing contact ends the watch.
        private bool AtLeader(Character p) =>
            p != null && p == Charge && !p.Removed && !p.IsDead && !p.IsIncapacitated && !character.IsIncapacitated &&
            p.CurrentHull != null && p.CurrentHull == character.CurrentHull && p.SelectedBy == null && character.SelectedCharacter == null &&
            Vector2.DistanceSquared(p.WorldPosition, character.WorldPosition) <= Patients.HandoffRange * Patients.HandoffRange &&
            !Resuscitation.NeedsCpr(p) && Resuscitation.UncoveredArrest(p) == null &&
            !BuddyAid.NeedsDragToAir(p) && !Surgery.HandsOn(p) && character.CanSeeTarget(p);

        private bool WatchDressing(Character p)
        {
            if (Role != EscortRole.Medic || !InField || !AtLeader(p) ||
                !DressingHelped(Resuscitation.GivenBy(p, character, startedCare), lastBlood, p.Bleeding, lastVitality, p.Vitality)) { return false; }
            observing = p;
            improvedAt = GameClock.Now;
            checkUntil = improvedAt + 7.0;
            lastBlood = p.Bleeding;
            lastVitality = p.Vitality;
            Escort.Log(character, $"{p.Name} 的出血正在減少，留在身邊複查");
            return true;
        }

        internal bool Watching(Character p) =>
            observing != null && observing == p && InField && job is Job.None or Job.Follow &&
            objectiveManager.CurrentObjective == this && AtLeader(p) &&
            StillImproving(checkUntil - GameClock.Now, GameClock.Now - improvedAt, p.Bleeding - lastBlood, p.Vitality - lastVitality);

        private void Recheck(double now)
        {
            if (observing == null) { return; }
            if (!Watching(observing)) { observing = null; return; }
            if (lastBlood - observing.Bleeding >= 0.5f)
            {
                lastBlood = observing.Bleeding;
                improvedAt = now;
            }
            lastVitality = observing.Vitality;
        }
    }
}
