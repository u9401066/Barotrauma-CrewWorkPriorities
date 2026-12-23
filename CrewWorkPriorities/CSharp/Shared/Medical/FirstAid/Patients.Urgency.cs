using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 誰危急 (2.20.7): one urgency for every kind of patient. Until 2.20.6 there were four: the passengers' own (dying
    /// within the forecast or vitality below &lt;Passengers urgent&gt;), the first-aid retry's (vitality below 75 for a VIP),
    /// the triage's and the station gate's (<see cref="FirstAidRules.LifeCritical"/>). In play (12-08) a passenger lay
    /// down with hypoxemia at 100: the gate and the retry sent the medic, the passengers' rule said "not urgent" and kept
    /// the defibrillator, the oxygenite and the adrenaline for the crew; the medic took her on and gave up sixteen times in
    /// three minutes, and she died. Now everything asks <see cref="IsUrgent"/>: life-critical (down, out of breath,
    /// critical, dying or passing out within the forecast, Neurotrauma's acute signs), a husk infection that can be cured,
    /// or the vitality below the kind's own bar; never while paused in a stasis bag, and (2.26.0) not for that bar alone while
    /// every wound only heals by itself (<see cref="Watch.WatchOnly"/>). <see cref="UrgencyOf"/> says why, for the log
    /// ("倒地／缺氧血症 100").
    /// </summary>
    internal static partial class Patients
    {
        /// <summary>A dweller the crew only gets air to keeps the life-saving care this long after their life was last at stake (no flicker at a threshold).</summary>
        internal const double LifeHold = 30.0;

        private static Dictionary<Character, double> lifeUntil => Mine.lifeUntil;

        /// <summary>
        /// Below this vitality the patient is urgent: the player's 75 (vanilla's own line for real wounds), a passenger's or
        /// dweller's &lt;Passengers urgent&gt;, the crew's <see cref="CriticalVitality"/>. Never below the critical line:
        /// under 50 everyone is critical anyway.
        /// </summary>
        internal static float UrgentVitality(Character c) => Math.Max(CriticalVitality, KindOf(c) switch
        {
            PatientKind.Player => PlayerUrgentVitality,
            PatientKind.Passenger or PatientKind.Dweller => Passengers.Settings.UrgentBelow,
            _ => CriticalVitality
        });

        /// <summary>
        /// Urgent: not in a stasis bag, and life-critical (<see cref="FirstAidRules.LifeCritical"/>: down, out of breath,
        /// critical, dying or passing out within the forecast, an acute Neurotrauma sign), infected by a husk while the cure
        /// is at hand, or below <see cref="UrgentVitality"/>. The one answer the dispatch, the gate, the retry, the
        /// passengers' rationing and the reserve of last doses all use. 2.26.0: a player between the critical line and his own
        /// bar who only has wounds that heal alone (<see cref="HealsAlone"/>) isn't urgent (play 12-23: at 71 % the alarm called
        /// for a life in danger, while the watch gave him nothing, rightly: he was at 90 % after 46 seconds). Whoever bleeds hard
        /// or fades is life-critical, which is asked first; nothing the watch asks asks this.
        /// </summary>
        internal static bool IsUrgent(Character c)
        {
            if (c == null || c.Removed || c.IsDead || c.CharacterHealth == null || Triage.Held(c)) { return false; }
            if (FirstAidRules.LifeCritical(c) || Husks.NeedsCure(c)) { return true; }
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(c);
            return vitality < UrgentVitality(c) && !(vitality >= CriticalVitality && HealsAlone(c) && !MedicalKnowledge.NeedsCareNow(c));
        }

        /// <summary>
        /// 2.26.0: wounds that are being watched and heal by themselves (<see cref="Watch.WatchOnly"/>) are all there is. A serious
        /// sign beside them, or a hold that wears off, isn't always something to treat now, so the watch alone doesn't see it: a
        /// scratch never makes such a patient less urgent, and the needle he will need is still "none aboard", not "being watched".
        /// </summary>
        internal static bool HealsAlone(Character c) => Watch.WatchOnly(c) && !Triage.Serious(c) && !Triage.WearingOff(c);

        /// <summary>The wounds are left to heal: they heal alone and no life is at stake. What a refusal then says is "being watched".</summary>
        internal static bool LeftToHeal(Character c) => HealsAlone(c) && !LifeAtStake(c);

        /// <summary>Why <see cref="IsUrgent"/> says so ("倒地／缺氧血症 100／生命 38%"), or null when not urgent.</summary>
        internal static string UrgencyOf(Character c)
        {
            if (!IsUrgent(c)) { return null; }
            var why = new List<string>();
            var o = Triage.Of(c);
            var v = Triage.VitalsOf(c);
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(c);
            if (c.IsIncapacitated) { why.Add(Triage.Seizing(c) ? "癲癇昏迷" : "倒地"); }
            if (c.Oxygen < 0f) { why.Add("缺氧"); }
            if ((v.Acute || v.Critical) && v.Text.Length > 0) { why.Add(v.Text); }
            if (o.Death < Triage.Settings.Horizon) { why.Add($"約 {Math.Max(o.Death, 1):0} 秒內有生命危險"); }
            else if (o.Unconscious < Triage.Settings.Soon && !c.IsIncapacitated) { why.Add($"約 {Math.Max(o.Unconscious, 1):0} 秒後昏迷"); }
            if (c.Bleeding > Triage.HeavyBleeding) { why.Add("大量出血"); }
            if (Husks.NeedsCure(c)) { why.Add("殭屍感染"); }
            if (vitality < UrgentVitality(c)) { why.Add($"生命 {vitality:0}%"); }
            return why.Count == 0 ? "危急" : string.Join("／", why.Distinct());
        }

        /// <summary>
        /// Needs no item to be helped (CPR, ventilation, the drag): down (not just a seizure's ten seconds), out of breath,
        /// or in respiratory or cardiac arrest at any vitality; never in a stasis bag. Always urgent too, so no rationing
        /// and no reserve takes anything from such a patient: the gate lets the rescuer go and the list it finds isn't
        /// emptied behind its back.
        /// </summary>
        internal static bool NeedsNoItem(Character c) =>
            c != null && !c.Removed && !c.IsDead && !Triage.Held(c) &&
            ((c.IsIncapacitated && !Triage.Seizing(c)) || c.Oxygen < 0f || Triage.VitalsOf(c).Arrest);

        /// <summary>
        /// A dweller the crew only gets air to (dwellers="air") whose life is at stake: life-critical now, or was within
        /// <see cref="LifeHold"/> seconds. Then they are a first-aid patient and nothing life-saving is taken from the list;
        /// routine care is still withheld once it is over.
        /// </summary>
        internal static bool AirLife(Character c)
        {
            if (c == null || c.Removed || c.IsDead) { return false; }
            double now = GameClock.Now;
            if (!Triage.Held(c) && FirstAidRules.LifeCritical(c))
            {
                if (lifeUntil.Count > 64) { foreach (var gone in lifeUntil.Where(p => p.Key.Removed || p.Key.IsDead || now >= p.Value).Select(p => p.Key).ToList()) { lifeUntil.Remove(gone); } }
                lifeUntil[c] = now + LifeHold;
                return true;
            }
            return lifeUntil.TryGetValue(c, out double until) && now < until;
        }
    }
}
