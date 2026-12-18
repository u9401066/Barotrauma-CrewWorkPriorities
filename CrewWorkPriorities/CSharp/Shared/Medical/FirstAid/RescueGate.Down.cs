using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1 醫療 hotfix: a patient down who needs no CPR, no air and no drag, only items, and the rescuer has none it
    /// can get. 12-09 20:49:59–20:50:45: seven bots went to a downed crewmate with nothing to give, gave up, and went
    /// again at once (down counted as "needs no item", so the pause after giving up never held). Now the pause holds for
    /// such a patient (<see cref="Settings.Wait"/>), with one line on why; CPR, air and a drag out of a hazard still go at once.
    /// </summary>
    internal static partial class RescueGate
    {
        /// <summary>
        /// 2.21.1: while set, <see cref="Allow"/> has no side effects either (no log line, no loan, nothing cached): the incident
        /// log asks vanilla's target check, which runs the gate, only to say why nobody goes.
        /// </summary>
        internal static bool Quiet;

        /// <summary>Down, but only items help: no CPR, breath left, no arrest, no room without air, not in a source's reach.</summary>
        private static bool DownNeedsItems(Character patient) =>
            patient.IsIncapacitated && !Resuscitation.NeedsCpr(patient) && patient.Oxygen >= 0f && !Triage.VitalsOf(patient).Arrest &&
            !BuddyAid.NeedsDragToAir(patient) && !BuddyAid.NeedsDragOut(patient);

        /// <summary>This rescuer gave up on that downed patient a moment ago, and only items would help.</summary>
        private static bool DownAndWaiting(Character rescuer, Character patient) =>
            (Fixes.CareRescueBoard.On
                ? PausedSince(rescuer, patient, Timing.TotalTime) != null
                : waitUntil.TryGetValue((rescuer, patient), out double until) && Timing.TotalTime < until) && DownNeedsItems(patient);

        /// <summary>The line said when giving up on a downed patient with nothing to give.</summary>
        private static string DownNote(Character rescuer, Character patient) =>
            $"倒地，沒有能用的東西：{MedicalKnowledge.Brief(patient, rescuer) ?? "?"}；藥到了或情況變了再去（{Settings.Wait:0} 秒）";
    }
}
