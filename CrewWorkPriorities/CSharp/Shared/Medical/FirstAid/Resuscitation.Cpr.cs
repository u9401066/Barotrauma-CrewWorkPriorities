using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// CPR whatever vanilla's oxygen says, and what each patient was given. Vanilla's rescuer does CPR only while the
    /// patient's oxygen is below zero (AIObjectiveRescue.GiveTreatment: the CPR score is −oxygen × 100); Neurotrauma's
    /// cardiac arrest leaves no available oxygen whatever the lungs hold, and a ventilating bed keeps vanilla's oxygen at
    /// 100, so a patient in arrest by the bed got no CPR at all. After vanilla decides, or during a dose interval if
    /// arrest just began, a managed rescuer at a patient who needs CPR (<see cref="Resuscitation.NeedsCpr"/>) and isn't off
    /// to fetch something does it the vanilla way: holds them and switches to the CPR animation (vanilla's UpdateCPR then
    /// pumps, and Neurotrauma's CPR hook works on the heart). Also on a decision that gave a carried item: vanilla's give
    /// returns before its CPR, so a medic with bandages in its pocket bandaged for half a minute while the heart was
    /// stopped; the items are given during the CPR animation, as vanilla does when its own CPR came first. Nothing it may
    /// take (<see cref="Gives"/>), or its fetch for this patient just failed (<see cref="RescueAbandonPostfix"/>): CPR
    /// instead of vanilla's walk, give up and come back again.
    /// </summary>
    internal static partial class Resuscitation
    {
        /// <summary>One thing done for a patient (for the watch and the death report).</summary>
        private sealed class Care
        {
            public double At;
            public string What;
            public Character By;
            public bool Life;
        }

        private static Dictionary<Character, List<Care>> careLog => Mine.careLog;
        /// <summary>CPR seconds per patient and rescuer in the last minutes (sampled once a second).</summary>
        private static Dictionary<Character, List<(double At, Character By)>> cprSeen => Mine.cprSeen;
        private static Dictionary<Character, double> cprNoted => Mine.cprNoted;
        private const double CareSpan = 120.0, CprNoteEvery = 60.0, FetchFailedFor = 60.0;

        /// <summary>
        /// Prefix of AIObjectiveRescue.GiveTreatment: vanilla's timer before it runs (above 0: it only counts down this time).
        /// When it decides and has nothing to give or that it may fetch (<see cref="Gives"/>) for a patient who needs CPR while
        /// its own oxygen is fine, vanilla would fetch in vain or give up on them ("can't treat") and leave: CPR instead, and
        /// vanilla waits for the next half second. 2.21.0 g2 first: a rescuer with nothing at hand that beats CPR doesn't
        /// leave for a life-saver while a runner can bring it (Resuscitation.Runner.cs), whatever vanilla's oxygen says.
        /// </summary>
        public static bool GiveTreatmentPrefix(AIObjectiveRescue __instance, out float __state)
        {
            __state = __instance?.treatmentTimer ?? 1f;
            try
            {
                if (!Settings.Cpr || __state > 0f || !Config.Enabled || !Config.IsAuthority || !Ours(__instance, out var rescuer, out var patient)) { return true; }
                // 2.21.0 g2 (<Resuscitation runner>, Resuscitation.Runner.cs): the one at the patient stays at CPR while a
                // crewmate brings the life-saver, or calls for it; it goes itself only when that is quick or nobody comes.
                switch (DecideFetch(__instance, rescuer, patient, GameClock.Now))
                {
                    case CprFetch.AtHand:
                    case CprFetch.SelfFetch:
                        return true;
                    // 2.22.10.1 review round 4: its own get-item over the dock is the rescue's now (vanilla's would replace it).
                    case CprFetch.OwnAcross:
                        return false;
                    case CprFetch.Runner:
                    case CprFetch.CallAndCpr:
                    case CprFetch.CprOnly:
                        __instance.SteeringManager?.Reset();
                        __instance.treatmentTimer = 0.5f;
                        StartCpr(__instance, rescuer, patient, "等人送救命品來");
                        return false;
                }
                // 2.25.1: a player does the CPR: with nothing to give, vanilla would only take the patient off him for the same CPR.
                bool byPlayer = PlayerCpr(patient) != null;
                if ((patient.Oxygen < 0f && !byPlayer) || !CprHere(rescuer, patient) || Gives(rescuer, patient)) { return true; }
                __instance.SteeringManager?.Reset();
                __instance.treatmentTimer = 0.5f;
                StartCpr(__instance, rescuer, patient, FetchFailed(rescuer, patient) ? "剛才去拿東西沒拿到" : "沒有拿得到的東西，原版會放棄");
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("Resuscitation.CprFirst", e);
                return true;
            }
        }

        /// <summary>Additional arrest checks per second while vanilla counts down after giving a dose.</summary>
        private const int CprChecksPerSecond = 4;

        /// <summary>
        /// Postfix of AIObjectiveRescue.GiveTreatment: CPR for a patient who needs it, when vanilla didn't do it, also when
        /// it gave an item this time (vanilla already holds the patient then; the next item is given during the CPR).
        /// </summary>
        public static void GiveTreatmentPostfix(AIObjectiveRescue __instance, float __state)
        {
            try
            {
                // 2.21.0 g2: a fetch it just started, noted for the smoke check (DevTest.CareSmoke).
                if (Settings.Runner && __state <= 0f && Config.IsAuthority && __instance?.getItemObjective != null) { NoteFetch(__instance); }
                if (!Settings.Cpr || __instance == null) { return; }
                // A long dose interval can straddle a new arrest. Use the existing timer for cadence, never shorten
                // it: this is CPR only. On all other countdown frames return before any patient or crew lookup.
                if (__state > 0f && (int)(__state * CprChecksPerSecond) == (int)(__instance.treatmentTimer * CprChecksPerSecond)) { return; }
                if (!Config.Enabled || !Config.IsAuthority || __instance.Abandon || !Ours(__instance, out var rescuer, out var patient)) { return; }
                // Vanilla can keep pumping throughout the bag's cooldown. In NT, every failed compression
                // can add torso damage. Stop only this bot's compressions once oxygen is covered.
                if (rescuer.SelectedCharacter == patient && rescuer.AnimController?.Anim == AnimController.Animation.CPR &&
                    NeurotraumaCare.Present && patient.Oxygen >= Surgery.AirwayBelow && RespiratoryArrest(patient) && !CardiacArrest(patient))
                {
                    rescuer.AnimController.Anim = AnimController.Animation.None;
                    rescuer.DeselectCharacter();
                    return;
                }
                if (__state > 0f && (!patient.IsIncapacitated || (rescuer.SelectedCharacter == patient && rescuer.AnimController?.Anim == AnimController.Animation.CPR) ||
                    !Triage.VitalsOf(patient).Arrest)) { return; }
                // Off to fetch something (Surgery.Transfer lets go first then): no CPR from where it walks.
                if (__instance.getItemObjective != null || !CprHere(rescuer, patient)) { return; }
                if (PlayerCpr(patient) is Character player) { LeaveCprTo(player, rescuer, patient); return; }
                if (rescuer.SelectedCharacter == patient && rescuer.AnimController?.Anim == AnimController.Animation.CPR) { return; }
                StartCpr(__instance, rescuer, patient, __instance.treatmentTimer > 1f ? "給藥之間" : patient.Oxygen >= 0f ? "原版不會做" : null);
            }
            catch (Exception e) { ModLog.Error("Resuscitation.Cpr", e); }
        }

        /// <summary>A managed rescuer's rescue of someone else.</summary>
        private static bool Ours(AIObjectiveRescue rescue, out Character rescuer, out Character patient)
        {
            rescuer = rescue?.character;
            patient = rescue?.Target;
            return rescuer != null && patient != null && patient != rescuer && Config.IsManagedBot(rescuer);
        }

        /// <summary>The patient needs CPR and this rescuer can do it here: within reach, nobody else holding them (a player carrying them, a helper dragging them to a bed).</summary>
        private static bool CprHere(Character rescuer, Character patient) =>
            NeedsCpr(patient) && rescuer.CanInteractWith(patient) && (patient.SelectedBy == null || patient.SelectedBy == rescuer);

        /// <summary>
        /// Something vanilla considers can really be had: carried, on the downed patient, or aboard where this rescuer may
        /// take it (<see cref="Obtainable"/>; vanilla's own test, one anywhere in the world, counted a dose in the outpost's
        /// shop or a locked cabinet, and its fetch then failed and gave up on the patient in arrest, again and again). Right
        /// after such a fetch failed for this patient (<see cref="FetchFailed"/>) only what is at hand counts.
        /// </summary>
        private static bool Gives(Character rescuer, Character patient)
        {
            var list = new Dictionary<Identifier, float>();
            MedicalKnowledge.Lookup(patient.CharacterHealth, list, rescuer, null, 10f);
            bool atHandOnly = FetchFailed(rescuer, patient);
            return list.Any(p => p.Value > 0f && (atHandOnly ? AtHand(p.Key, rescuer, patient) : Obtainable(p.Key, rescuer, patient)));
        }

        /// <summary>Carried by the rescuer, or by the downed patient (where vanilla's give looks, without a walk).</summary>
        private static bool AtHand(Identifier id, Character rescuer, Character patient) =>
            NeurotraumaCare.BagReady(AIObjectiveRescue.FindMedicalItem(rescuer.Inventory, id)) ||
            (patient.IsIncapacitated && NeurotraumaCare.BagReady(AIObjectiveRescue.FindMedicalItem(patient.Inventory, id)));

        /// <summary>
        /// This rescuer's fetch for this patient failed within <see cref="FetchFailedFor"/> seconds. 2.22.6 (rescueboard,
        /// SPEC-2.22.6 §3.11): the failure memory holds it (EndCause.FetchFailed, Cooldowns.FetchFailed = the same 60 s) under
        /// its own sub-key of the patient's Treat key (<see cref="FetchKey"/>: it switches the fetch to CPR, it never holds the
        /// Treat lease); 2.22.9 (D1): the old table is deleted with the switch.
        /// </summary>
        private static bool FetchFailed(Character rescuer, Character patient) => FailMemory.IsHeld(rescuer, FetchKey(patient), GameClock.Now);

        /// <summary>The sub-key of a patient's Treat key that holds a failed fetch (never offered or leased; RescueGate.PauseSub is 1).</summary>
        internal const int FetchSub = 2;

        /// <summary>The failure memory's key of a failed fetch for <paramref name="patient"/>.</summary>
        internal static WorkKey FetchKey(Character patient) => new WorkKey(WorkKind.Treat, patient?.ID ?? 0, FetchSub);

        /// <summary>
        /// Postfix of AIObjectiveRescue.OnAbandon: a managed rescuer gave up on a patient who needs CPR while it was off to
        /// fetch something (vanilla's fetch found nothing it could take, or no way there): for <see cref="FetchFailedFor"/>
        /// seconds that rescuer does CPR there instead of the same fetch (the first-aid retry brings it straight back).
        /// </summary>
        public static void RescueAbandonPostfix(AIObjectiveRescue __instance)
        {
            try
            {
                if (!Settings.Cpr || !Config.Enabled || !Config.IsAuthority || __instance?.getItemObjective == null || !Ours(__instance, out var rescuer, out var patient) || !NeedsCpr(patient)) { return; }
                FailMemory.Note(rescuer, FetchKey(patient), EndCause.FetchFailed, GameClock.Now);
                CrewWorkPriorities.Log.Line($"[CWP 急救] {rescuer.Name} 替 {patient.Name} 拿東西沒拿到（{ArrestOf(patient) ?? "倒地"}）：{FetchFailedFor:0} 秒內只用身上的，其餘時間 CPR", Color.Orange);
            }
            catch (Exception e) { ModLog.Error("Resuscitation.RescueAbandon", e); }
        }

        private static void StartCpr(AIObjectiveRescue rescue, Character rescuer, Character patient, string note)
        {
            if (PlayerCpr(patient) != null) { return; }
            rescuer.SelectCharacter(patient);
            rescuer.AnimController.Anim = AnimController.Animation.CPR;
            rescue.performedCpr = true;
            double now = GameClock.Now;
            if (cprNoted.TryGetValue(patient, out double last) && now - last < CprNoteEvery) { return; }
            if (cprNoted.Count > 64) { cprNoted.Clear(); }
            cprNoted[patient] = now;
            cprStarted++;
            CrewWorkPriorities.Log.Line($"[CWP 急救] {rescuer.Name} 替 {patient.Name} 做 CPR（{ArrestOf(patient) ?? "倒地"}；原版氧氣 {patient.Oxygen:0}{(note != null ? $"，{note}" : "")}）", Color.LightGreen);
        }

        /// <summary>Postfix of AIObjectiveRescue.ApplyTreatment: what a managed rescuer gave whom (for the watch and the death report).</summary>
        public static void ApplyTreatmentPostfix(AIObjectiveRescue __instance, Item item)
        {
            try
            {
                if (!Config.IsAuthority || __instance?.Target is not Character patient || item?.Prefab == null || !Config.IsManagedBot(__instance.character)) { return; }
                if (patient == __instance.character) { return; }
                Log(patient, new Care { At = GameClock.Now, What = item.Prefab.Name.Value, By = __instance.character, Life = IsLifeSaver(item.Prefab.Identifier, patient) });
            }
            catch (Exception e) { ModLog.Error("Resuscitation.ApplyTreatment", e); }
        }

        private static void Log(Character patient, Care care)
        {
            if (!careLog.TryGetValue(patient, out var list)) { careLog[patient] = list = new List<Care>(); }
            list.Add(care);
            list.RemoveAll(c => care.At - c.At > CareSpan);
            if (careLog.Count > 64) { foreach (var gone in careLog.Keys.Where(c => c.Removed).ToList()) { careLog.Remove(gone); } }
        }

        /// <summary>Once a second: who is doing CPR on whom (vanilla's or ours, 2.25.1 a player's too: the animation with the patient held).</summary>
        private static void SampleCare(double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (Config.IsManagedBot(c) && Settings.HoldGuns) { MedicDuty.NoteSaving(c); }
                if (!(Config.IsManagedBot(c) || Players.Present(c)) || c.SelectedCharacter is not Character p || c.AnimController?.Anim != AnimController.Animation.CPR) { continue; }
                if (!cprSeen.TryGetValue(p, out var list)) { cprSeen[p] = list = new List<(double, Character)>(); }
                if (list.Count == 0 || list[list.Count - 1].By != c || now - list[list.Count - 1].At > 3.0)
                {
                    MedBrief.Compressing(c, p);
                }
                list.Add((now, c));
                list.RemoveAll(x => now - x.At > CareSpan);
            }
            if (cprSeen.Count > 64) { foreach (var gone in cprSeen.Keys.Where(c => c.Removed).ToList()) { cprSeen.Remove(gone); } }
        }

        /// <summary>Someone did CPR on them within the last <paramref name="seconds"/>.</summary>
        internal static bool CprWithin(Character p, double seconds) =>
            p != null && cprSeen.TryGetValue(p, out var list) && list.Any(x => GameClock.Now - x.At <= seconds);

        /// <summary>Something was given within the last <paramref name="seconds"/> (only a life-saver: <paramref name="life"/>).</summary>
        private static bool GivenWithin(Character p, double seconds, bool life) =>
            p != null && careLog.TryGetValue(p, out var list) && list.Any(c => GameClock.Now - c.At <= seconds && (!life || c.Life));

        /// <summary>The current rescuer gave this patient an item during this attempt. Check improvement separately.</summary>
        internal static bool GivenBy(Character patient, Character rescuer, double since)
        {
            if (!careLog.TryGetValue(patient, out var list) || list.Count == 0) { return false; }
            var last = list[list.Count - 1];
            return last.By == rescuer && last.At >= since && GameClock.Now - last.At <= 3.0;
        }

        /// <summary>The last item given to them (null: none in the log).</summary>
        private static string LastGiven(Character p, bool life) =>
            p != null && careLog.TryGetValue(p, out var list) ? list.LastOrDefault(c => c.Life == life)?.What : null;

        /// <summary>
        /// What the crew did for this patient in the last <paramref name="seconds"/> ("CPR 25 秒（Lindy）、腎上腺素、血袋×2"),
        /// or "沒有人處理" (the death report of a passenger or dweller).
        /// </summary>
        internal static string CareText(Character p, double seconds)
        {
            double now = GameClock.Now;
            var parts = new List<string>();
            if (cprSeen.TryGetValue(p, out var cpr))
            {
                var recent = cpr.Where(x => now - x.At <= seconds).ToList();
                if (recent.Count > 0) { parts.Add($"CPR {recent.Count} 秒（{string.Join("、", recent.Select(x => x.By.Name).Distinct().Take(2))}）"); }
            }
            if (careLog.TryGetValue(p, out var given))
            {
                foreach (var g in given.Where(c => now - c.At <= seconds).GroupBy(c => c.What))
                {
                    parts.Add(g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key);
                }
            }
            return parts.Count == 0 ? "沒有人處理" : string.Join("、", parts.Take(8));
        }
    }
}
