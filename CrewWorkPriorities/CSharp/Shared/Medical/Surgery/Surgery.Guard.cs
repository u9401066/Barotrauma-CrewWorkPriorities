using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Keeping patients where they should be. Vanilla tells only the top-level objective it was deselected, so a medic
    /// sent to a fire mid-drag kept dragging the patient along; the guard lets go as soon as nothing in the holder's chain
    /// is about this patient (never on a ladder: down the hatch they'd fall), and stops a bot dragging a patient parked by
    /// the bed away (to a cabinet), unless out of danger. Every second the jobs are looked at: the bed's effect confirmed
    /// after arriving, a patient pushed out brought back (not one a player moved), a walk that can't go on ended, the job
    /// ended when it isn't needed any more or the bed can't be used.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>A pending drop on a ladder waits at most this long.</summary>
        private const double LadderWait = 5.0;
        /// <summary>A need gone this long ends the job (hysteresis).</summary>
        private const double NeedGoneFor = 5.0;
        /// <summary>A transfer nobody carries ends after this long (a new one starts when it applies again).</summary>
        private const double UnclaimedFor = 120.0;

        /// <summary>The holder's objective chain right now (top-level and each current sub).</summary>
        private static IEnumerable<AIObjective> Chain(Character h)
        {
            var o = (h.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
            for (int depth = 0; o != null && depth < 12; depth++)
            {
                yield return o;
                o = o.CurrentSubObjective;
            }
        }

        /// <summary>Something in the holder's current chain is about this patient (the drag to the bed or its rescue).</summary>
        internal static bool AboutPatient(Character h, Character patient) => Chain(h).Any(o => About(o, patient));

        /// <summary>
        /// This objective has to do with this patient: its rescue (first aid's or an escort's), a drag (to a bed, the
        /// stretcher, from outside), the operation, an escort dragging or treating them.
        /// </summary>
        internal static bool About(AIObjective o, Character patient) => o switch
        {
            AIObjectiveToBed tb => tb.Patient == patient,
            AIObjectiveRescue r => r.Target == patient,
            AIObjectiveOutsideRescue outside => outside.Patient == patient,
            AIObjectiveOperate op => op.Patient == patient,
            AIObjectiveEscort e => e.Dragging == patient || e.Treating == patient,
            _ => false,
        };

        /// <summary>The holder's current top-level objective, anywhere in it, has to do with this patient.</summary>
        private static bool HoldsFor(Character h, Character patient)
        {
            var top = (h.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
            return top != null && top.GetSubObjectivesRecursive(includingSelf: true).Any(o => About(o, patient));
        }

        /// <summary>Someone is dragging them out of a room that is killing them (vanilla, the stretcher): not ours to stop.</summary>
        internal static bool VanillaDrag(Character h, Character patient, Station bed)
        {
            if (h.AIController is not HumanAIController ai) { return false; }
            if (patient.CurrentHull != null && !Teamwork.Safe(patient.CurrentHull)) { return true; }
            if (patient.CurrentHull != null && ai.GetHullSafety(patient.CurrentHull, patient) < 40f) { return true; }
            if (bed?.Hull != null && ai.GetHullSafety(bed.Hull, patient) < 40f) { return true; }
            return Chain(h).OfType<AIObjectiveRescue>().Any(r => r.Target == patient && r.safeHull != null);
        }

        private static void Guard(double now)
        {
            foreach (var h in Character.CharacterList)
            {
                if (h.SelectedCharacter is not Character patient || !Config.IsManagedBot(h) || !patient.IsHuman) { continue; }
                // A bot who wakes up in a rescuer's hands may already have its own bed order. Let the
                // unrelated-work guard below release that stale grip before the rescuer walks away.
                if (!patient.IsIncapacitated && (!Walking(patient) || !Config.IsManagedBot(patient) || Operating(patient)))
                {
                    LetGoOfTheAwake(h, patient);
                    continue;
                }
                var job = JobOf(patient);
                bool carrier = job != null && job.Stage == Stage.Moving && job.Carrier == h;
                bool stray = false;
                string why = null;
                if (carrier && !AboutPatient(h, patient))
                {
                    var top = Chain(h).FirstOrDefault();
                    why = $"被叫去{(top != null ? Executor.Trips.Describe(top) : "別的事")}，先放下 {patient.Name}";
                }
                else if (!carrier && (Operating(patient) || (job != null && job.Stage == Stage.Parked && Kept(patient, job.Station))) && !Chain(h).Any(o => o is AIObjectiveToBed { Mode: AIObjectiveToBed.Modes.Bed } tb && tb.Patient == patient))
                {
                    // Only a patient we parked there: anyone else crossing the medbay (the stretcher to a busy medic) is no business of ours.
                    var active = (h.AIController as HumanAIController)?.ObjectiveManager?.GetActiveObjective();
                    if (active is AIObjectiveGetItem || active is AIObjectiveGoTo) { why = Operating(patient) ? $"放下 {patient.Name}：開刀中的病人不能拖走" : $"放下 {patient.Name}：別把病人從病床旁拖走"; }
                }
                else if (!carrier && !patient.IsDead && !h.IsClimbing && patient.CurrentHull != null && HomeScope.IsAtHome(patient) && !HoldsFor(h, patient))
                {
                    // A rescuer switched to other work keeps holding (vanilla deselects only the top-level objective, and first
                    // aid's loop doesn't pass it on): the patient was dragged along while it changed clothes (live run 132).
                    // At home only (aboard, our station while it is home): outside, a body let go of sinks.
                    var top = Chain(h).FirstOrDefault();
                    why = $"在做{(top != null ? Executor.Trips.Describe(top) : "別的事")}（和 {patient.Name} 無關），放開 {patient.Name}";
                    stray = true;
                }
                if (why == null || VanillaDrag(h, patient, job?.Station))
                {
                    if (job != null && job.Carrier == h) { job.DropPendingSince = double.NaN; }
                    continue;
                }
                if (stray)
                {
                    h.DeselectCharacter();
                    released++;
                    Log.Problem(LogArea.Medical, $"[CWP 病床] {h.Name} {why}", Color.Orange);
                    continue;
                }
                if (h.IsClimbing && job != null)
                {
                    if (double.IsNaN(job.DropPendingSince))
                    {
                        job.DropPendingSince = now;
                        Log.Problem(LogArea.Medical, $"[CWP 病床] {h.Name} {why}（等爬完梯子）", Color.Orange);
                    }
                    if (now - job.DropPendingSince < LadderWait) { continue; }
                }
                h.DeselectCharacter();
                dropped++;
                // An operated patient may have no job (operated where they lay).
                if (job == null || double.IsNaN(job.DropPendingSince)) { Log.Problem(LogArea.Medical, $"[CWP 病床] {h.Name} {why}", Color.Orange); }
                if (job != null) { job.DropPendingSince = double.NaN; }
                if (carrier) { Unclaim(job, now); }
            }
        }

        /// <summary>The carrier is gone: the transfer waits for whoever claims it first (the rescue's target rule or the stretcher).</summary>
        private static void Unclaim(Job job, double now)
        {
            job.Carrier = null;
            job.Unclaimed = now;
            decisions.Clear();
        }

        private static void Jobs(double now)
        {
            foreach (var job in jobs.Values.ToList())
            {
                var p = job.Patient;
                if (p.Removed || p.IsDead) { EndJob(job, null); continue; }
                if (p.IsIncapacitated && PlayerWatch.HandsOn(p) is Character mover)
                {
                    // 2.25.1: he only has the health window open or treats them there: the transfer waits.
                    if (!MovedByPlayer(job, mover))
                    {
                        if (job.Stage == Stage.Moving) { Unclaim(job, now); }
                        continue;
                    }
                    // A player drags them: their call. Not brought back, and not taken to a bed again for a while.
                    cooldowns[p] = now + Settings.Recall;
                    EndJob(job, $"{mover.Name} 把人搬走了，{Settings.Recall / 60f:0} 分鐘內不再送病床");
                    continue;
                }
                job.HeldBy = null;
                string unusable = "病床不見了";
                var own = job.How == How.Walk ? p.AIController as HumanAIController : null;
                if (!stations.Contains(job.Station) || !StationUsable(job.Station, p, own, out unusable, capacity: false))
                {
                    EndJob(job, $"床那裡不能用（{unusable}）");
                    continue;
                }
                if (job.How == How.Walk && p.IsIncapacitated)
                {
                    // Fell by the bed (still in range): parked like anyone downed; elsewhere the rescue takes over.
                    job.Walker?.Stop();
                    job.Walker = null;
                    if (!Kept(p, job.Station)) { EndJob(job, null); continue; }
                    (job.How, job.Stage, job.WaitUntil) = (How.Medic, Stage.Parked, double.NaN);
                }
                else if (job.How == How.Walk && (job.Walker == null || (p.AIController as HumanAIController)?.ObjectiveManager.Objectives.Contains(job.Walker) != true))
                {
                    EndJob(job, null);
                    continue;
                }
                if (job.Stage == Stage.Moving && job.How == How.Walk)
                {
                    WalkGoesOn(job, now);
                    continue;
                }
                if (job.Stage == Stage.Moving)
                {
                    // Dragged (a walk was handled above). The carrier stopped carrying without a word (its rescue was reset, it was knocked down).
                    if (job.Carrier != null && (job.Carrier.IsIncapacitated || job.Carrier.Removed || (job.Carrier.SelectedCharacter != p && !AboutPatient(job.Carrier, p))))
                    {
                        Unclaim(job, now);
                    }
                    if (job.Carrier == null && !double.IsNaN(job.Unclaimed) && now - job.Unclaimed > UnclaimedFor) { EndJob(job, null); continue; }
                    if (!p.IsIncapacitated) { EndJob(job, null); continue; }
                    // Back in range on their own (floated, pushed): parked again.
                    if (job.Carrier == null && Arrived(p, job.Station)) { Arrive(job, "，自己回到範圍內"); }
                    continue;
                }
                Confirm(job, now);
                if (now < job.NextCheck) { continue; }
                job.NextCheck = now + 2.0;
                Keep(job, now);
            }
        }

        /// <summary>
        /// A conscious bot on its way to the bed: ended when something else needs it now (an order, a fight: it walks again
        /// once that's over), when the need is gone (5 s), or when the walk takes far too long.
        /// </summary>
        private static void WalkGoesOn(Job job, double now)
        {
            var p = job.Patient;
            if (Busy(p, out string busy)) { EndJob(job, $"先不去病床（{busy}）"); return; }
            if (AwakeNeed(p) == null)
            {
                if (double.IsNaN(job.NeedGoneSince)) { job.NeedGoneSince = now; }
                if (now - job.NeedGoneSince >= NeedGoneFor) { EndJob(job, "不再需要"); }
                return;
            }
            job.NeedGoneSince = double.NaN;
            if (now - job.Started > 2 * job.Eta + 30f) { TransferFailed(job, p, $"走了 {now - job.Started:0} 秒還沒到（預計 {job.Eta:0} 秒）", false); }
        }

        /// <summary>2.5 s after arriving: the bed's state has to be on the patient, else the bed is suspect for 10 minutes.</summary>
        private static void Confirm(Job job, double now)
        {
            if (job.Confirmed || double.IsNaN(job.ConfirmAt) || now < job.ConfirmAt) { return; }
            job.Confirmed = true;
            var row = MedicalKnowledge.Station;
            var p = job.Patient;
            if (row == null) { return; }
            float state = MedicalKnowledge.Strongest(p, row.State);
            if (state > 0f || !Kept(p, job.Station))
            {
                Log.Detail(LogArea.Medical, $"[CWP 病床] {p.Name}：{row.State} {state:0}、人工通氣 {(row.Ventilation.IsEmpty ? 0f : MedicalKnowledge.Strongest(p, row.Ventilation)):0}、氧氣 {p.Oxygen:0}", Color.LightGreen);
                return;
            }
            job.Station.SuspectUntil = now + 600.0;
            if (suspectSaid.Add(job.Station.Item))
            {
                Log.Problem(LogArea.Medical, $"[CWP 病床] {job.Station.Item.Name}（{Room(job.Station.Hull)}）沒有給 {row.State}（設定、電源或模組不同？）→ 10 分鐘內不用", Color.Orange);
            }
            EndJob(job, "病床沒有作用");
        }

        /// <summary>Every 2 s while parked or waiting: still needed? pushed out? up again?</summary>
        private static void Keep(Job job, double now)
        {
            var p = job.Patient;
            bool down = p.IsIncapacitated;
            if (job.How != How.Walk && !down)
            {
                // Up again: a need for the conscious goes on as a walk (the walk's tick picks it up), otherwise done.
                EndJob(job, null);
                return;
            }
            bool scans = Examined(p) || job.How == How.Medic;
            var need = NeedOf(p, null, scans, SurgeryFor(down));
            bool surgeryOn = SurgeryStatesOn(p);
            if (need == null && !surgeryOn)
            {
                if (double.IsNaN(job.NeedGoneSince)) { job.NeedGoneSince = now; }
                if (now - job.NeedGoneSince >= NeedGoneFor) { EndJob(job, "不再需要"); return; }
            }
            else { job.NeedGoneSince = double.NaN; }
            if (job.Stage == Stage.Waiting && !double.IsNaN(job.WaitUntil))
            {
                // Someone is operating (or about to): wait until they are closed again.
                if (surgeryOn || Operating(p)) { job.WaitUntil = Math.Max(job.WaitUntil, now + NeedGoneFor); }
                else if (now >= job.WaitUntil)
                {
                    if (job.Need?.Cause != null) { recalls[(p, job.Need.Cause.Identifier)] = now + Settings.Recall; }
                    int minutes = (int)Math.Round((now - job.Arrived) / 60.0);
                    Speech.Say(p, Talk.Report, Topic.Medic, $"等了 {minutes} 分鐘沒人來開刀，我先回去工作。", $"cwpbedwait{p.ID}", 60f);
                    EndJob(job, $"等了 {minutes} 分鐘沒人開刀");
                    return;
                }
            }
            if (down && !Kept(p, job.Station))
            {
                // Pushed, floated or dragged off: back to the bed with whoever claims it.
                float px = Vector2.Distance(p.WorldPosition, Centre(job.Station));
                Log.Problem(LogArea.Medical, $"[CWP 病床] {p.Name} 離開了病床範圍（{px:0} px），再拖回去", Color.Orange);
                job.Stage = Stage.Moving;
                job.Started = now;
                job.Eta = Eta(p, job.Station);
                Unclaim(job, now);
            }
        }

        /// <summary>Someone is being operated on: an incision, a clamp, retracted skin or drilled bones on them.</summary>
        internal static bool SurgeryStatesOn(Character p) =>
            p?.CharacterHealth != null && p.CharacterHealth.GetAllAfflictions().Any(a => a.Strength > 0.1f && MedicalKnowledge.SurgeryStates.Contains(a.Identifier.Value));
    }
}
