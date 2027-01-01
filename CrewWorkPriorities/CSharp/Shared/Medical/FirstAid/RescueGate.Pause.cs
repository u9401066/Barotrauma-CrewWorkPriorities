// 2.22.6 K2 (SPEC-2.22.6 §3.11 P4): the pause after giving up, in the failure memory: a FailMemory entry (EndCause.RescuePause)
// with the same length as before (<RescueGate wait>, passed as FailMemory.Note's seconds); 2.22.9 (D1, rescueboard retired):
// the old waitUntil table is deleted. The entry has its own sub-key of the patient's Treat key
// (PauseSub): the pause only ever held the rescue gate's verdict (CPR, air and a drag still go at once), so it must not hold
// the Treat lease itself, and the board's own back-off on the Treat key (TreatBackOff, K1) does not overwrite it. When the
// pause began is kept here (pauseSince) for the one exception it always had: a watch that turned to "treat" since then
// (Watch.EndedAfter) ends it at once.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The pause after giving up, in the failure memory with rescueboard on (2.22.6, SPEC-2.22.6 §3.11).</summary>
    internal static partial class RescueGate
    {
        /// <summary>The sub-key of a patient's Treat key that holds the pause after giving up (never offered or leased).</summary>
        internal const int PauseSub = 1;
        /// <summary>When each pause in the failure memory began (rescuer, patient): the watch's exception reads it.</summary>
        private static Dictionary<(Character, Character), double> pauseSince => Mine.pauseSince;

        /// <summary>The pause's length now (&lt;RescueGate wait&gt;), for the live check 醫藥 (h): no RescuePause hold is longer.</summary>
        internal static float PauseSeconds => Settings.Wait;

        /// <summary>The failure memory's key of a pause on <paramref name="patient"/>.</summary>
        internal static WorkKey PauseKey(Character patient) => new WorkKey(WorkKind.Treat, patient?.ID ?? 0, PauseSub);

        /// <summary>A managed bot gave up on a patient (nothing to give, couldn't get there…): leave them a while.</summary>
        public static void AbandonPostfix(AIObjectiveRescue __instance)
        {
            try
            {
                if (!Settings.Enabled || !Config.IsAuthority || Settings.Wait <= 0f) { return; }
                var rescuer = __instance.character;
                var patient = __instance.Target;
                if (rescuer == null || patient == null || patient.IsDead || !Config.IsManagedBot(rescuer) || (patient.IsIncapacitated && (!DownNeedsItems(patient) || Usable(rescuer, patient)))) { return; }
                // ActTreat's own abandonment callback already backs off this pair. Do not block a regular rescue after a handoff.
                if (__instance.SourceObjective is AIObjectiveEscort escort && escort.character == rescuer) { return; }
                // 2.25.1: vanilla leaves an awake patient a player holds or has the health window of open. That says nothing about the
                // rescue, so no pause: the player has the task while he gives something (Patients.PlayerHolds), then the medic comes back.
                if (PlayerWatch.HandsOn(patient) != null) { return; }
                // Left because the patient is in the flames (FireSafety): back as soon as the fire around them is out.
                if (FireSafety.On && FireSafety.Exposed(patient)) { return; }
                // 2.22.10.1 review round 2 (medical-r2-2): vanilla gave up on the remedy it can't find on this side while an
                // errand brings it over the dock to this rescuer: no pause, so its gate keeps asking for (and keeps up) that errand.
                if (Resuscitation.AcrossErrand(rescuer, patient)) { return; }
                double now = GameClock.Now;
                NotePause(rescuer, patient, now);
                waits++;
                Note(rescuer, patient, now, patient.IsIncapacitated ? DownNote(rescuer, patient) : $"放棄了，{Settings.Wait:0} 秒內不再去");
            }
            catch (Exception e) { ModLog.Error("RescueGate.Abandon", e); }
        }

        /// <summary>The pause begins: <see cref="Settings.Wait"/> seconds in the failure memory, its start kept here.</summary>
        private static void NotePause(Character rescuer, Character patient, double now)
        {
            FailMemory.Note(rescuer, PauseKey(patient), EndCause.RescuePause, now, seconds: Settings.Wait);
            if (pauseSince.Count > 256) { DropEndedPauses(now); }
            pauseSince[(rescuer, patient)] = now;
            Forget(rescuer, patient);
        }

        /// <summary>When this rescuer's pause on this patient began, while the failure memory holds it; null: no pause. No allocation.</summary>
        private static double? PausedSince(Character rescuer, Character patient, double now)
        {
            if (rescuer == null || patient == null || !FailMemory.IsHeld(rescuer, PauseKey(patient), now)) { return null; }
            // An entry without its start (noted before a reload of this table): as if it began a whole pause ago.
            return pauseSince.TryGetValue((rescuer, patient), out double since) ? since : now - Settings.Wait;
        }

        /// <summary>The pause ends now (a watch turned to "treat", or a Treat lease was granted): forgotten in both places.</summary>
        private static void ForgetPause(Character rescuer, Character patient)
        {
            if (rescuer == null || patient == null) { return; }
            if (pauseSince.Remove((rescuer, patient)) || FailMemory.IsHeld(rescuer, PauseKey(patient), GameClock.Now))
            {
                FailMemory.Note(rescuer, PauseKey(patient), EndCause.RescuePause, GameClock.Now, seconds: 0f);
            }
            Forget(rescuer, patient);
        }

        /// <summary>Forgets the starts of pauses the failure memory no longer holds (the table stays small).</summary>
        private static void DropEndedPauses(double now)
        {
            var ended = new List<(Character, Character)>();
            foreach (var pair in pauseSince)
            {
                if (!FailMemory.IsHeld(pair.Key.Item1, PauseKey(pair.Key.Item2), now)) { ended.Add(pair.Key); }
            }
            foreach (var key in ended) { pauseSince.Remove(key); }
        }
    }
}
