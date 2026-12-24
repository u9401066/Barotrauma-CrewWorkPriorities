using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1 醫療 hotfix: a patient down who needs no CPR, no air and no drag, only items, and the rescuer has none it
    /// can get. 12-09 20:49:59–20:50:45: seven bots went to a downed crewmate with nothing to give, gave up, and went
    /// again at once (down counted as "needs no item", so the pause after giving up never held). 2.26.2 (play 12-24, 09:48:31: the
    /// medic knew that nothing helped, and within 44 s eight others went to see for themselves, five of them from a gun in a
    /// fight): such a patient is asked about like one who is awake, before anybody leaves for them: who has something for them or
    /// can take them to a bed goes. The answer turns with the stock and the patient; CPR, air and a drag out of a hazard go at once.
    /// </summary>
    internal static partial class RescueGate
    {
        /// <summary>
        /// 2.21.1: while set, <see cref="Allow"/> has no side effects either (no log line, no loan, nothing cached): the incident
        /// log asks vanilla's target check, which runs the gate, only to say why nobody goes.
        /// </summary>
        internal static ref bool Quiet => ref Mine.Quiet;

        /// <summary>Down, but only items help: no CPR, breath left, no arrest, no room without air, not in a source's reach.</summary>
        private static bool DownNeedsItems(Character patient) =>
            patient.IsIncapacitated && !Resuscitation.NeedsCpr(patient) && patient.Oxygen >= 0f && !Triage.VitalsOf(patient).Arrest &&
            !BuddyAid.NeedsDragToAir(patient) && !BuddyAid.NeedsDragOut(patient);

        /// <summary>
        /// Nothing to give, but down and better off in a bed (the medic's rescue takes them there), or already in this rescuer's
        /// hands: a drag to a bed or to air isn't let go of halfway because the answer turned (the head above the water while carried,
        /// the way to the bed looked at again). First aid that ends lets go by itself.
        /// </summary>
        private static bool ToBed(Character rescuer, Character patient) =>
            patient.IsIncapacitated && (rescuer.SelectedCharacter == patient || Surgery.WantsBed(patient, rescuer));

        /// <summary>The line said when giving up on a downed patient with nothing to give.</summary>
        private static string DownNote(Character rescuer, Character patient) =>
            $"倒地，沒有能用的東西：{MedicalKnowledge.Brief(patient, rescuer) ?? "?"}；藥到了或情況變了再去（{Settings.Wait:0} 秒）";
    }
}
