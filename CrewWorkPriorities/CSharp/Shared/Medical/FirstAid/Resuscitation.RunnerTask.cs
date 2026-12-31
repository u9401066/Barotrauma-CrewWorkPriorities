using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The CPR runner's Help task (2.21.0 g2): published for the board, kept up once a second (<see cref="RunnerTick"/>) and ended
    /// with the patient's record; and the runner's log line and radio lines. What to fetch and who goes: Resuscitation.Runner.cs.
    /// </summary>
    internal static partial class Resuscitation
    {
        /// <summary>Publishes (or keeps up) the patient's Help task for the board.</summary>
        private static void PublishHelp(Fetch f, double now)
        {
            if (double.IsNaN(f.Published)) { f.Published = now; }
            try { WorkFeed.Publish(HelpOffer(f)); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Help, e); }
        }

        /// <summary>The Help task: Life, the patient's clock, where the life-saver lies, for anyone but the rescuer.</summary>
        private static WorkOffer HelpOffer(Fetch f)
        {
            double deadline = Triage.Deadline(f.Patient);
            float clock = double.IsInfinity(deadline) ? float.PositiveInfinity : (float)deadline;
            var site = f.Item?.CurrentHull ?? f.Rescuer.CurrentHull;
            var needs = Patients.KindOf(f.Patient) == PatientKind.Player ? WorkNeeds.ForPlayer : WorkNeeds.None;
            string name = f.Item?.Name ?? (f.Ids.Length > 0 ? ItemName(f.Ids[0]) : "救命品");
            string why = f.Airway ? $"{f.Patient.Name} 需要通氣" : f.Across ? $"{f.Patient.Name} 要的在碼頭另一側" : $"{f.Patient.Name} CPR 中";
            return new WorkOffer(HelpKey(f.Patient), $"幫忙拿 {name} 給 {f.Rescuer.Name}（{why}）", "急救規則", 400f, clock,
                site?.ID ?? 0, WorkClass.Life, needs, Continuity.Discrete, ttl: 3f);
        }

        /// <summary>The Help task is over (resolved on the board; a run still going is left to finish only when it was asked for directly).</summary>
        private static void ResolveHelp(Fetch f, string why)
        {
            if (double.IsNaN(f.Published)) { return; }
            f.Published = double.NaN;
            try { WorkFeed.Resolve(HelpKey(f.Patient), WorkOutcome.Gone, why); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Help, e); }
        }

        /// <summary>Forgets a patient's record: the Help task resolved, a board run stopped.</summary>
        private static void EndFetch(Fetch f, string why)
        {
            fetches.Remove(f.Patient);
            ResolveHelp(f, why);
            if (why != "拿到了")
            {
                Teamwork.CancelLifeSaver(f.Patient, why);
                if (OwnFetching(f)) { f.OwnRun.Abandon = true; }
            }
        }

        /// <summary>
        /// Once a second (Resuscitation.Update): drops the records of patients no longer in need or left by their rescuer,
        /// keeps the Help tasks up, calls when the board is off or didn't take it in time (2.22.9 review, spec-14: no direct
        /// pick), and stops a board run whose Help lease is gone (a run never outlives its lease).
        /// </summary>
        private static void RunnerTick(double now)
        {
            if (EarlyAirwayEnabled())
            {
                PrepareAirway(now);
            }
            if (fetches.Count == 0) { return; }
            foreach (var f in fetches.Values.ToList())
            {
                if (f.Airway)
                {
                    bool received = !f.Rescuer.Removed && !f.Patient.Removed && f.Ids.Any(id => AtHand(id, f.Rescuer, f.Patient));
                    var holder = Leases.Holder(Patients.TreatKey(f.Patient));
                    if (received || !EarlyAirwayEnabled() || f.Plan != CprFetch.Runner || !f.Patient.IsIncapacitated ||
                        (f.Runner != null && !ActiveDelivery(f, f.Rescuer, now, out _)) ||
                        (f.Runner == null && now - f.Published >= BoardGrace) || holder?.Bot != f.Rescuer || holder.State == LeaseState.Parked ||
                        !RespiratoryArrest(f.Patient) || Ventilated(f.Patient) || CardiacArrest(f.Patient) ||
                        f.Rescuer.IsDead || f.Rescuer.Removed || f.Rescuer.IsIncapacitated ||
                        now - f.Since > Settings.CallWait + 2.0 * f.RunnerTrip)
                    {
                        EndFetch(f, received ? "拿到了" : "通氣支援重新評估");
                        continue;
                    }
                    f.Decided = now;
                }
                else if (f.Across)
                {
                    // Brought over the dock: done once the rescuer holds one; gone when the gate stopped asking (healed, taken on by CPR).
                    bool held = f.Rescuer.Inventory?.FindItem(SupplySource.AnyOf(f.Ids), recursive: true) != null;
                    if (held || f.Patient.Removed || f.Patient.IsDead || f.Rescuer.Removed || f.Rescuer.IsDead)
                    {
                        EndFetch(f, held ? "拿到了" : f.Patient.IsDead ? "過世了" : "不用再送了");
                        continue;
                    }
                    // Review round 2 (correct-r2-5): Help switched off: no new runner, but a run already carrying it (or the
                    // rescuer's own fetch) is left to finish, as HelpEnded does; the record goes without stopping it.
                    // Review round 3 (correct-r3-3): the same when <CareFixes bringacross> is switched off: no Help task, no own
                    // fetch over the dock from then on (2.22.10); a run under way finishes.
                    if (!WorkBoard.IsOn(WorkKind.Help) || !Fixes.CareBringAcross.On)
                    {
                        fetches.Remove(f.Patient);
                        ResolveHelp(f, Fixes.CareBringAcross.On ? "工作板的幫忙交給原版" : "bringacross 關了");
                        continue;
                    }
                    // Review round 4 (correct-r4-2): the dock is gone (the station undocked or not joined) or <Resuscitation runner>
                    // is off: AskAcross would ask no more, so nothing goes over; the rescuer's own fetch toward it stops too.
                    if (HomeScope.Station == null || !HomeScope.Joined || !Settings.Runner)
                    {
                        fetches.Remove(f.Patient);
                        ResolveHelp(f, !Settings.Runner ? "CPR 跑腿關了" : "碼頭分開了");
                        if (OwnFetching(f)) { f.OwnRun.Abandon = true; }
                        continue;
                    }
                    SettleOwn(f, now);
                    // Review round 2 (medical-r2-2): the gate may stop asking for a while (a pause, a rescue under way); a run
                    // under way for a hold that wears off or a life at stake is kept until it arrives. Review round 3
                    // (correct-r3-2): not while another bot holds the patient's Treat lease: the item would reach hands that
                    // may not treat; the record then ends when it goes stale, and the holder asks for its own.
                    bool going = Teamwork.LifeSaverComing(f.Patient) || OwnFetching(f);
                    var treats = Leases.Holder(Patients.TreatKey(f.Patient))?.Bot;
                    bool otherTreats = treats != null && treats != f.Rescuer && !treats.Removed && !treats.IsDead;
                    if (now - f.Decided > AcrossStale && (otherTreats || !(going && (Triage.WearingOff(f.Patient) || FirstAidRules.LifeCritical(f.Patient)))))
                    {
                        EndFetch(f, "不用再送了");
                        continue;
                    }
                }
                else
                {
                    // Review round 4 (correct-r4-1): the rescuer's own fetch over the dock runs as its rescue's get-item, and the
                    // rescue decides nothing meanwhile: the record waits for it (twice its trip and the retry time at most), and
                    // after a failed one for the walk back (the retry time: its failure counts for the crisis craft meanwhile).
                    if (f.Far) { SettleOwn(f, now); }
                    double since = now - f.Decided, stale = DecideStale;
                    if (f.OwnRescue != null && OwnFetching(f)) { stale = Math.Max(DecideStale, 2.0 * (float.IsInfinity(f.OwnTrip) ? 60f : f.OwnTrip) + OwnRetry); }
                    else if (f.Far && !double.IsNaN(f.OwnFailed) && now - f.OwnFailed < OwnRetry) { since = now - Math.Max(f.Decided, f.OwnFailed); stale = OwnRetry; }
                    if (f.Patient.Removed || f.Patient.IsDead || f.Rescuer.Removed || f.Rescuer.IsDead ||
                        ((!NeedsCpr(f.Patient) || since > stale) && !BagComing(f, now)))
                    {
                        EndFetch(f, f.Patient.IsDead ? "過世了" : !NeedsCpr(f.Patient) ? "不用 CPR 了" : "救的人離開了");
                        continue;
                    }
                }
                if (f.Plan != CprFetch.Runner) { continue; }
                bool coming = Teamwork.LifeSaverComing(f.Patient);
                if (!f.Direct && !double.IsNaN(f.Published))
                {
                    if (!WorkBoard.IsOn(WorkKind.Help))
                    {
                        f.Direct = true;
                        ResolveHelp(f, "工作板的幫忙交給原版");
                        Call(f);
                    }
                    else
                    {
                        PublishHelp(f, now);
                        var lease = Leases.Holder(HelpKey(f.Patient));
                        if (coming && (lease == null || lease.Bot != RunnerOf(f.Patient))) { Teamwork.CancelLifeSaver(f.Patient, "幫忙拿的租約沒了"); coming = false; }
                        if (lease == null && !coming && now - f.Published >= BoardGrace && !f.Called && !f.Across)
                        {
                            // 2.22.9 review (spec-14): a dead letter, not a direct pick: the task stays up, the rescuer calls.
                            Journal.Note(Journal.Handover, $"幫忙拿救命品（{f.Patient.Name}）：工作板 {BoardGrace:0} 秒內沒派人 → 先呼叫隊友（工作板繼續找；CWP 不另外挑人）");
                            Call(f);
                        }
                        // Review round 2 (medical-r2-1): over the dock nobody else gets it there: the rescuer goes for that item itself.
                        else if (f.Across && lease == null && !coming && now - f.Published >= BoardGrace) { OwnFetch(f, now); }
                    }
                }
            }
        }

        private static bool EarlyAirwayEnabled() =>
            Settings.Cpr && Settings.Runner && Teamwork.Settings.Enabled && WorkBoard.IsOn(WorkKind.Help) &&
            WorkBoard.IsOn(WorkKind.Treat) && NeurotraumaCare.Present && NeurotraumaCare.Settings.Bots;

        /// <summary>Start a parallel supply job when a responder is assigned. CPR still requires bedside contact.
        /// A short rise in oxygen from a dose is different from sustained ventilation.</summary>
        private static void PrepareAirway(double now)
        {
            foreach (var lease in Leases.Table)
            {
                if (lease.Kind != WorkKind.Treat || lease.State == LeaseState.Parked || lease.Bot == null) { continue; }
                var p = Patients.PatientOf(lease);
                var medic = lease.Bot;
                if (p == null || fetches.ContainsKey(p) || !p.IsIncapacitated || !Patients.LeasedTo(medic, p) ||
                    !RespiratoryArrest(p) || Ventilated(p) || CardiacArrest(p) || !HomeScope.IsAtHome(p) || !HomeScope.IsAtHome(medic)) { continue; }
                var ids = SaversFor(RespiratoryArrestId).Where(id => NeurotraumaCare.IsBreathingBag(id) && !ItemBans.Banned(id)).ToArray();
                if (ids.Length == 0 || ids.Any(id => AtHand(id, medic, p))) { continue; }
                var ask = RescueGate.GateAsk(medic, p);
                var item = SupplySource.PickOnSide(ids, ask, out _, NeurotraumaCare.BagReady);
                if (Teamwork.RunnerFor(medic, p, ids, item, out float trip) == null || !float.IsFinite(trip)) { continue; }
                var f = new Fetch { Patient = p, Rescuer = medic, Ids = ids, Item = item, Airway = true, Decided = now };
                fetches[p] = f;
                Act(f, CprFetch.Runner, trip, now);
            }
        }

        /// <summary>Who is running the patient's life-saver now (null: nobody).</summary>
        private static Character RunnerOf(Character patient) => Teamwork.LifeSaverRuns().FirstOrDefault(r => r.Patient == patient).Runner;

        /// <summary>A runner was sent: the log line and the two radio lines.</summary>
        private static void SentRunner(Fetch f, Character runner)
        {
            f.Runner = runner;
            runnersSent++;
            string name = Teamwork.LifeSaverRuns().FirstOrDefault(r => r.Patient == f.Patient).Item?.Name ?? f.Item?.Name ?? "救命品";
            float trip = Teamwork.RunSeconds(runner, f.Item, f.Rescuer);
            if (f.Airway)
            {
                Speech.Say(runner, Talk.Report, Topic.Medic, Lines.Get("care.runner.ok", "好，我去拿[item]。", ("item", name)), $"cwprunnerok{runner.ID}", 30f, fresh: true);
                return;
            }
            if (f.Across)
            {
                CrewWorkPriorities.Log.Key(LogArea.Medical, $"[CWP 急救] {runner.Name} 從碼頭另一側拿 {name} 給 {f.Rescuer.Name}（{f.Patient.Name} 要用，約 {(float.IsInfinity(trip) ? f.RunnerTrip : trip):0} 秒）", Color.LightGreen);
                Speech.Say(f.Rescuer, Talk.Help, Topic.Medic, Lines.Get("care.runner.across", "[runner]，[p]要的[item]在碼頭另一側，幫我拿過來！",
                    ("p", f.Patient.DisplayName), ("runner", runner.DisplayName), ("item", name)), $"cwprunner{f.Patient.ID}", 30f, fresh: true);
                Speech.Say(runner, Talk.Report, Topic.Medic, Lines.Get("care.runner.ok", "好，我去拿[item]。", ("item", name)), $"cwprunnerok{runner.ID}", 30f, delay: 1.5f, fresh: true);
                return;
            }
            CrewWorkPriorities.Log.Detail(LogArea.Medical, $"[CWP 急救] {f.Rescuer.Name} 留在 {f.Patient.Name} 旁邊 CPR，{runner.Name} 去拿 {name}（約 {(float.IsInfinity(trip) ? f.RunnerTrip : trip):0} 秒，自己去要 {f.OwnTrip:0} 秒）", Color.LightGreen);
            Speech.Say(f.Rescuer, Talk.Help, Topic.Medic, Lines.Get("care.runner.ask", "[p][state]，我在 CPR 走不開，[runner]幫我拿[item]過來！",
                ("p", f.Patient.DisplayName), ("state", ArrestOf(f.Patient) ?? "倒地"), ("runner", runner.DisplayName), ("item", name)), $"cwprunner{f.Patient.ID}", 30f, fresh: true);
            Speech.Say(runner, Talk.Report, Topic.Medic, Lines.Get("care.runner.ok", "好，我去拿[item]。", ("item", name)), $"cwprunnerok{runner.ID}", 30f, delay: 1.5f, fresh: true);
        }
    }
}
