// Derived from Barotrauma Barotrauma/BarotraumaShared/SharedSource/Characters/Animation/HumanoidAnimController.cs (v1.15.40.0, 0d8280eb13), modified for CWP. Barotrauma © FakeFish / Undertow Games, see EULA.txt (Ref R5).
// (CprChance transcribes DoCPR's revive-chance expression, Ref R122. Under the EULA's terms, outside the MIT grant of LICENSE.)
// 2.22.8 K6 (FIXPLAN-1218 §3.3 8M-13, <CareFixes arrestfirst>): the rule written down for the 12-18 open question. During a
// crew or player arrest in combat the best medic stayed on a chaingun and the CPR went to a bot of medical skill 0.7. The rule:
// an arrest of anyone (player or bot, every life equal) outranks the best medic's gun post. The board already ranks Life above
// Station work, so what decides is the Treat appraisal's cost: for a patient in arrest its success chance is the CPR revive
// chance at the bot's medical skill (vanilla HumanoidAnimController.DoCPR, official v1.15.40.0 source at 0d8280eb13
// Characters/Animation/HumanoidAnimController.cs:1348-1351, Ref R122, derived; the values from the game's CPRSettings), so a
// near bot that can hardly revive no longer outbids the medic; and no crafting that saves no life is handed out meanwhile
// (MedicalCrafting.Quiet). Check 8M-2 (8) (DoseLog.Watch.cs) says when the best medic still holds other work.
// APPROX: Neurotrauma revives a cardiac arrest by its own CPR code, which CWP can't read; vanilla's revive chance stands in for
// "how much the medic's skill helps" (A-8.K6a).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The arrest-first rule (8M-13): who resuscitates, and whether an arrest is on now.</summary>
    internal static partial class Resuscitation
    {
        private static ref double arrestSeenAt => ref Mine.arrestSeenAt;
        private static ref bool arrestSeen => ref Mine.arrestSeen;

        /// <summary>
        /// The CPR success chance at this bot's medical skill, as a share of the best possible (0..1): vanilla's revive chance per
        /// pump, clamp((skill × ReviveChancePerSkill)^ReviveChanceExponent, Min, Max) × (1 + CPRBoost), over ReviveChanceMax. With
        /// the game's values (0.007, 2, 0.05, 0.5) medical 100 gives 0.98, 70 gives 0.48, 30 or less 0.1. 1 when the game has no
        /// CPR settings.
        /// </summary>
        internal static float CprChance(Character bot)
        {
            var s = CPRSettings.Active;
            if (bot == null || s == null || s.ReviveChanceMax <= 0f) { return 1f; }
            float chance = (float)Math.Pow(bot.GetSkillLevel(Tags.MedicalSkill) * s.ReviveChancePerSkill, s.ReviveChanceExponent);
            chance = Math.Clamp(chance, s.ReviveChanceMin, s.ReviveChanceMax) * (1f + bot.GetStatValue(StatTypes.CPRBoost));
            return Math.Clamp(chance / s.ReviveChanceMax, 0f, 1f);
        }

        /// <summary>
        /// Someone of our crew (a player or a bot) aboard our sub or station needs CPR now (looked at once a second). Review
        /// medical-3: <see cref="NeedsCpr"/>, not any arrest: a respiratory arrest a ventilating bed keeps up, or one an AutoPulse
        /// handles, needs no CPR and must not stop the crafting (MedicalCrafting.Quiet) for minutes.
        /// </summary>
        internal static bool AnyCrewArrest()
        {
            double now = GameClock.Now;
            if (now - arrestSeenAt < 1.0 && now >= arrestSeenAt) { return arrestSeen; }
            arrestSeenAt = now;
            arrestSeen = CrewNeedingCpr() != null;
            return arrestSeen;
        }

        /// <summary>The first of our crew aboard our sub or station who needs CPR now (<see cref="NeedsCpr"/>), or null.</summary>
        internal static Character CrewNeedingCpr()
        {
            foreach (var c in Character.CharacterList)
            {
                if (!Patients.IsCrew(c) || !c.IsHuman || !NeedsCpr(c)) { continue; }
                var place = Sides.PlaceOf(c);
                if (place == CrewWorkPriorities.Place.Home || place == CrewWorkPriorities.Place.Station) { return c; }
            }
            return null;
        }

        /// <summary>
        /// The best medic for an arrest: of our managed bots that can work now (not this patient, not down) and are where the
        /// patient is (the same place: our sub or our station; review medical-4), the highest medical skill; null: none.
        /// </summary>
        internal static Character TopMedic(Character patient)
        {
            Character best = null;
            float top = float.NegativeInfinity;
            var place = patient == null ? CrewWorkPriorities.Place.Home : Sides.PlaceOf(patient);
            foreach (var c in Character.CharacterList)
            {
                if (c == patient || !Config.IsManagedBot(c) || c.IsIncapacitated || !WorldState.IsAvailable(c)) { continue; }
                if (patient != null && Sides.PlaceOf(c) != place) { continue; }
                float skill = c.GetSkillLevel(Tags.MedicalSkill);
                if (skill > top) { (best, top) = (c, skill); }
            }
            return best;
        }
    }
}
