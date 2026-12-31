using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Getting a downed patient to the bed: the rescuer's own drag (a sub-objective added from the rescue's Act, as
    /// vanilla adds its drag out of an unsafe room), a rescue kept above other work while it drags, never letting a
    /// patient by the bed be dragged off to a cabinet, and the job's start and end.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>A drag to a bed: as high as CWP ranks the downed (below orders).</summary>
        internal static float TransferPriority => OutsideRescue.Priority;
        /// <summary>The patient being dragged stays first against a nearer one (FirstAid's distance term is at most 1).</summary>
        private const float Stickiness = 1.5f;
        private const double FetchNoteEvery = 30.0;
        /// <summary>Walking over to the patient before the first grip: this slow (px/s, by <see cref="Distance"/>), plus 30 s.</summary>
        private const float ApproachSpeed = 60f;
        private static System.Collections.Generic.Dictionary<Character, double> fetchNoted => Mine.fetchNoted;
        /// <summary>The last failed transfer per patient. A stalled trip to ventilation pauses only that kind of trip.</summary>
        private static System.Collections.Generic.Dictionary<Character, (string Why, double VentilationRetryAt)> failures => Mine.failures;

        /// <summary>The test harness: why this patient's last transfer failed (null: none this round).</summary>
        internal static string LastFailure(Character p) => p != null && failures.TryGetValue(p, out var last) ? last.Why : null;

        /// <summary>
        /// Prefix of AIObjectiveRescue.Act: with nothing else running under the rescue and <see cref="Decide"/> saying Go,
        /// the drag to the bed goes first and vanilla's Act waits (it runs again once the drag is over: then the patient
        /// is treated by the bed, or in place after a failure). Otherwise why not is logged (when it changes): this runs
        /// whenever the rescuer is with the patient, so every downed patient a medic treats has their reason in the log.
        /// </summary>
        public static bool RescueActPrefix(AIObjectiveRescue __instance, float deltaTime)
        {
            try
            {
                if (!Active || !Ours(__instance) || __instance.SubObjectives.Any()) { return true; }
                var rescuer = __instance.character;
                var patient = __instance.Target;
                var d = Decide(patient, rescuer, Sees(patient, rescuer), out var plan);
                if (d != Decision.Go)
                {
                    if (plan?.Why != null && patient.IsIncapacitated) { Note(patient, plan.Why); }
                    return true;
                }
                StartJob(patient, plan, rescuer, How.Medic);
                __instance.AddSubObjective(new AIObjectiveToBed(rescuer, __instance.objectiveManager, patient, plan.Station, 0f, keepHold: true), addFirst: true);
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("Surgery.RescueAct", e);
                return true;
            }
        }

        /// <summary>
        /// Postfix of AIObjectiveRescue.GiveTreatment: vanilla holds a downed patient for CPR while its item search walks
        /// off, dragging them along to the cabinet, by any way, flooded rooms included (live run 132: the wetroute patient).
        /// Let go before fetching (not on a ladder): by the bed it works by range, elsewhere the patient waits where they
        /// lie and the medic comes back.
        /// </summary>
        public static void GiveTreatmentPostfix(AIObjectiveRescue __instance)
        {
            try
            {
                if (!Active || !Ours(__instance) || __instance.getItemObjective == null) { return; }
                var medic = __instance.character;
                var patient = __instance.Target;
                // Aboard only: outside, a body let go of sinks.
                if (medic.SelectedCharacter != patient || !patient.IsIncapacitated || medic.IsClimbing || patient.CurrentHull == null) { return; }
                medic.DeselectCharacter();
                double now = GameClock.Now;
                if (fetchNoted.TryGetValue(patient, out double last) && now - last < FetchNoteEvery) { return; }
                fetchNoted[patient] = now;
                string what = string.Join("、", __instance.getItemObjective.IdentifiersOrTags?.Take(2).Select(i => i.Value) ?? Enumerable.Empty<string>());
                Log.Line($"[CWP 病床] {medic.Name} 放下 {patient.Name} 去拿 {(what.Length > 0 ? what : "東西")}（{(InZone(patient) ? "病人留在病床旁" : "不把病人拖去拿東西")}）", Color.LightBlue);
            }
            catch (Exception e) { ModLog.Error("Surgery.GiveTreatment", e); }
        }

        /// <summary>
        /// Postfix of AIObjectiveRescue.GetPriority (after FirstAid's): a rescue whose patient goes to a bed ranks at least
        /// as CWP ranks the downed, and the one being dragged a little more than it would (a patient only a little more
        /// urgent doesn't swap with it halfway; someone clearly dying sooner still does). On a ladder it outranks every
        /// other rescue for up to 5 s: when RescueAll swaps rescues, vanilla's OnDeselected lets go of the patient at once,
        /// and in the hatch they'd fall (a top-level switch tells only RescueAll: the guard waits for the ladder then).
        /// </summary>
        public static void RescuePriorityPostfix(AIObjectiveRescue __instance, ref float __result)
        {
            try
            {
                if (!Active || __instance.Abandon || !Ours(__instance)) { return; }
                var rescuer = __instance.character;
                var patient = __instance.Target;
                var job = JobOf(patient);
                bool carrying = job != null && job.Stage == Stage.Moving && job.Carrier == rescuer;
                if (!carrying && Decide(patient, rescuer, Sees(patient, rescuer), out _) != Decision.Go) { return; }
                float ranked = Math.Max(__result, TransferPriority);
                if (carrying)
                {
                    ranked += Stickiness;
                    double now = GameClock.Now;
                    if (rescuer.IsClimbing && rescuer.SelectedCharacter == patient)
                    {
                        if (double.IsNaN(job.ClimbSince)) { job.ClimbSince = now; }
                        if (now - job.ClimbSince < LadderWait) { ranked = Math.Max(ranked, LadderPriority); }
                    }
                    else { job.ClimbSince = double.NaN; }
                }
                // Never pushed up into vanilla's emergencies (fleeing a fire, its own drowning) by this.
                ranked = Math.Max(__result, Math.Min(ranked, LadderPriority));
                if (ranked == __result) { return; }
                __result = ranked;
                __instance.Priority = ranked;
            }
            catch (Exception e) { ModLog.Error("Surgery.RescuePriority", e); }
        }

        /// <summary>A rescue on a ladder with its patient: above FirstAid's dying (at most 89), below vanilla's emergencies (90).</summary>
        private const float LadderPriority = AIObjectiveManager.EmergencyObjectivePriority - 0.5f;

        /// <summary>A transfer starts (or a job that lost its carrier gets a new one): logged and said once per job.</summary>
        internal static Job StartJob(Character patient, Plan plan, Character carrier, How how)
        {
            double now = GameClock.Now;
            bool fresh = !jobs.TryGetValue(patient, out var job);
            if (fresh)
            {
                job = new Job { Patient = patient, Started = now, StartDistance = Vector2.Distance(patient.WorldPosition, Centre(plan.Station)) };
                jobs[patient] = job;
            }
            bool newCarrier = job.Carrier != carrier || job.Stage != Stage.Moving;
            job.Station = plan.Station;
            job.Need = plan.Need;
            job.Carrier = carrier;
            job.How = how;
            job.Stage = Stage.Moving;
            job.Eta = plan.Eta;
            job.Failure = null;
            job.Unclaimed = double.NaN;
            job.Arrived = double.NaN;
            CountFor(job, carrier);
            ForgetInPlace(patient);
            Note(patient, null);
            if (!newCarrier) { return job; }
            if (!fresh) { job.Started = now; }
            // The timeout of the drag itself counts from the first grip; walking over to the patient has its own limit.
            job.DragStarted = double.NaN;
            job.ResetProgress();
            job.ClimbSince = double.NaN;
            job.ApproachLimit = carrier == null || carrier == patient ? float.PositiveInfinity : Distance(carrier.WorldPosition, patient.WorldPosition) / ApproachSpeed + 30f;
            float meters = Vector2.Distance(patient.WorldPosition, Centre(plan.Station)) / 100f;
            string room = Room(plan.Station.Hull);
            string cap = float.IsInfinity(plan.Need.MaxEta) ? "" : $"／上限 {plan.Need.MaxEta:0} 秒";
            string forecast = Triage.Describe(patient) is string f ? $"；傷勢預測 {f}" : "";
            switch (how)
            {
                case How.Medic:
                    dragged++;
                    Log.Detail(LogArea.Medical, $"[CWP 病床] {carrier.Name} 把 {patient.Name} 拖到 {room} 的病床旁（{plan.Need.Why}；{meters:0.0} 公尺，預計 {plan.Eta:0} 秒{cap}{forecast}）", Color.LightBlue);
                    string line = plan.Need.Ventilation ? $"{patient.DisplayName}呼吸停了，病床很近，我先把人拖過去接人工通氣。"
                        : plan.Need.Surgical ? $"{patient.DisplayName}要開刀，我先把人拖到病床旁邊。" : $"{patient.DisplayName}休克了，我先把人拖到病床旁邊。";
                    Speech.Say(carrier, Talk.Report, Topic.Medic, line, $"cwpbeddrag{patient.ID}", 60f, fresh: true);
                    break;
                case How.Stretcher:
                    stretchered++;
                    Speech.Say(carrier, Talk.Report, Topic.Medic, $"{patient.DisplayName}倒下了，我把人拖到{room}的病床旁邊。", $"cwpbedstretcher{patient.ID}", 60f, fresh: true);
                    break;
                case How.Walk:
                    walked++;
                    Log.Detail(LogArea.Medical, $"[CWP 病床] {patient.Name} 自己走到 {room} 的病床（{plan.Need.Why}，{meters:0} 公尺）", Color.LightBlue);
                    Speech.Say(patient, Talk.Report, Topic.Medic, $"我去{room}病床那邊。", $"cwpbedwalk{patient.ID}", 60f);
                    break;
            }
            return job;
        }

        /// <summary>
        /// The drag's counters are the carrier's: another carrier starts from nothing (in run 133 the medic who took over
        /// started with the helper's 4 drops, one short of failing). The same carrier again (its rescue re-added the drag) keeps them.
        /// </summary>
        internal static void CountFor(Job job, Character carrier)
        {
            if (job == null || carrier == job.CountedFor) { return; }
            (job.LostGrips, job.GoToFailures, job.Slips, job.Hangs, job.CountedFor) = (0, 0, 0, 0, carrier);
        }

        /// <summary>The patient is by the bed: parked (downed) or waiting (awake); confirmed 2.5 s later.</summary>
        internal static void Arrive(Job job, string how)
        {
            double now = GameClock.Now;
            job.Arrived = now;
            job.ConfirmAt = now + 2.5;
            job.Confirmed = false;
            job.Carrier = null;
            job.DropPendingSince = double.NaN;
            job.Stage = job.How == How.Walk ? Stage.Waiting : Stage.Parked;
            // 2.25.1: the operating pass refused them while they were on the way: it looks again now.
            opCooldowns.Remove(job.Patient);
            nextOperate = 0;
            if (job.How == How.Walk && job.Need?.Surgical == true) { job.WaitUntil = now + Settings.Wait; }
            float px = Vector2.Distance(job.Patient.WorldPosition, Centre(job.Station));
            string took = double.IsNaN(job.DragStarted) ? $"花了 {now - job.Started:0} 秒" : $"拖了 {now - job.DragStarted:0} 秒（從開始 {now - job.Started:0} 秒）";
            Log.Detail(LogArea.Medical, $"[CWP 病床] {job.Patient.Name} 到了病床旁（距床 {px:0} px，{took}／預計 {job.Eta:0} 秒，掉手 {job.LostGrips} 次{how}）", Color.LightGreen);
            if (job.Need?.Surgical == true && job.Patient.IsIncapacitated && ReadySpeaker(job.Patient) is Character medic)
            {
                // 2.20.7: "ready for surgery" only when someone of ours will operate; otherwise why not (play 12-08: said, then nothing).
                string cause = job.Need.Cause?.Prefab.Name.Value ?? "傷";
                string noSurgeon = Settings.ArrestFirst ? NoSurgeon(job.Patient) : null;
                if (noSurgeon != null) { Log.Problem(LogArea.Medical, $"[CWP 病床] {job.Patient.Name} 在病床旁，但沒人會開刀：{noSurgeon}", Color.Orange); }
                Speech.Say(medic, Talk.Report, Topic.Medic, noSurgeon == null ? $"{job.Patient.DisplayName}的{cause}要開刀，人已經在{Room(job.Station.Hull)}病床旁邊了。"
                    : $"{job.Patient.DisplayName}的{cause}要開刀，人在病床旁邊了，但現在沒人能開：{noSurgeon}。", $"cwpbedready{job.Patient.ID}", 300f);
            }
        }

        /// <summary>
        /// A transfer ended without arriving: the reason logged, a cooldown for the patient (a short one when the patient
        /// got worse or the way became unsafe: then it is treated in place first).
        /// </summary>
        internal static void TransferFailed(Job job, Character carrier, string why, bool shortCooldown)
        {
            double now = GameClock.Now;
            // Leave surgery and other needs eligible while the medic gets a chance to ventilate in place.
            double cd = job.VentilationRetryAt - now;
            if (cd <= 0.0)
            {
                cd = shortCooldown ? Math.Max(10f, Settings.Cooldown / 4f) : Settings.Cooldown;
                cooldowns[job.Patient] = now + cd;
            }
            decisions.Clear();
            if (shortCooldown) { stopped++; } else { failed++; }
            if (failures.Count > 128) { failures.Clear(); }
            failures[job.Patient] = (why, job.VentilationRetryAt);
            string what = job.How == How.Walk ? $"{job.Patient.Name} 沒走到病床" : $"{carrier?.Name ?? "?"} {(shortCooldown ? $"停下，不拖 {job.Patient.Name} 了" : $"沒把 {job.Patient.Name} 拖到病床")}";
            Log.Problem(LogArea.Medical, $"[CWP 病床] {what}：{why}（{now - job.Started:0} 秒）→ {cd:0} 秒內不再試", Color.Orange);
            if (shortCooldown && why.StartsWith("途中惡化") && carrier != null)
            {
                Speech.Say(carrier, Talk.Report, Topic.Medic, $"{job.Patient.DisplayName}情況變差，我先就地處理。", $"cwpbedworse{job.Patient.ID}", 60f, fresh: true);
            }
            job.Failure = why;
            EndJob(job, null);
        }

        /// <summary>
        /// On the way the patient got worse, so the rescue should treat in place now: dying before the bed (with the
        /// margin), bleeding hard with something to give for it, out of breath without ventilation helping, or what the
        /// row forbids (a new cardiac arrest, hypoxemia).
        /// </summary>
        internal static bool Worsened(Job job, Character carrier, out string why)
        {
            var p = job.Patient;
            // 2.25.2: whose blood or breath runs out before he is there: where he lies.
            why = NoTimeForBed(p, carrier, Eta(p, job.Station), job.Need, onTheWay: true);
            if (why != null) { return true; }
            // To ventilation only what makes the bed useless stops the drag (a cardiac arrest now: the row's forbids). The
            // falling oxygen, the rising hypoxemia and the forecast they make are what the bed's ventilation reverses, and in
            // place nothing does it better (run 133: a drag stopped at hypoxemia 38, the medic then went to fetch a bag).
            if (job.Need?.Ventilation == true && job.Station.Ventilates)
            {
                why = Forbidden(job.Need.Row, p);
                return why != null;
            }
            float eta = Eta(p, job.Station);
            double death = Triage.Of(p).Death;
            if (death < eta + Settings.Margin) { why = $"撐不到（約 {death:0} 秒）"; }
            else if (p.Bleeding > Triage.HeavyBleeding && carrier != null && MedicalKnowledge.CanTreat(p, carrier)) { why = $"大出血 {p.Bleeding:0}"; }
            else if (p.Oxygen < 0f && !(job.Need?.Ventilation == true && job.Station.Ventilates)) { why = $"缺氧 {p.Oxygen:0}"; }
            // 2.20.7: an arrest on the way stops a surgical (or shock) drag too, not only a ventilation row's (its forbids).
            else if (Settings.ArrestFirst && Resuscitation.ArrestOf(p) is string arrest) { why = arrest; }
            else if (Forbidden(job.Need?.Row, p) is string forbidden) { why = forbidden; }
            return why != null;
        }

        /// <summary>
        /// This bot is dragging this patient to a bed right now (holding them, its transfer under way). First aid's hand-over
        /// to an arriving medic waits for the bed then: in run 133 a helper let go halfway and the patient lay in the hatch.
        /// </summary>
        internal static bool Dragging(Character carrier, Character patient) =>
            Active && carrier != null && carrier.SelectedCharacter == patient && JobOf(patient) is Job j && j.Stage == Stage.Moving && j.Carrier == carrier;

        /// <summary>The carrier stopped without a reason to report (handed over to a medic, deselected): the job waits for a new one.</summary>
        internal static void Released(Job job, Character carrier)
        {
            if (job.Carrier == carrier) { Unclaim(job, GameClock.Now); }
        }

        /// <summary>The job is over (why: logged when given). A conscious bot gets off the bed.</summary>
        internal static void EndJob(Job job, string why)
        {
            if (job == null || !jobs.Remove(job.Patient)) { return; }
            heldSaid.Remove(job.Patient);
            decisions.Clear();
            ReleaseAll(job);
            if (why != null) { Log.Detail(LogArea.Medical, $"[CWP 病床] {job.Patient.Name} 離開病床：{why}", Color.LightBlue); }
        }

        /// <summary>Lets go of everything the job holds: a carrier's grip (not on a ladder: the guard does it later), the walker, the bed.</summary>
        private static void ReleaseAll(Job job)
        {
            if (job.Carrier != null && job.Carrier.SelectedCharacter == job.Patient && !job.Carrier.IsClimbing && !Patients.IsPlayerPatient(job.Carrier)) { job.Carrier.DeselectCharacter(); }
            if (job.Walker != null)
            {
                job.Walker.Stop();
                job.Walker = null;
            }
            if (job.Station?.Item != null && job.Patient.SelectedSecondaryItem == job.Station.Item && job.Patient.IsBot) { job.Patient.ReleaseSecondaryItem(); }
        }
    }
}
