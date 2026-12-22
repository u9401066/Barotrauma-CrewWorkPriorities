using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who is better off next to a bed, and whether this carrier takes this downed patient there now
    /// (<see cref="Decide"/>, one answer for the rescuer's drag, keeping its rescue alive, its priority and the
    /// stretcher; every "no" comes with its reason for the log). Only what the crew can know counts (a health scanner for
    /// what only it shows), awake players and anyone in stasis are never moved (a downed player with &lt;Surgery carryplayers&gt;:
    /// Surgery.CarryPlayers.cs), and the trip has to be short and safe: what
    /// has to be done in place comes first, and treating in place before the drag is limited (Surgery.InPlace.cs).
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>Why someone should be by a bed.</summary>
        internal sealed class Need
        {
            /// <summary>The medical.xml row (null: surgery).</summary>
            public MedicalKnowledge.BedRow Row;
            public Affliction Cause;
            public bool Surgical;
            public string Why = "";
            /// <summary>
            /// 2.22.9 (experience-2): the need's affliction, game-localized, for the line ids care.need.surgery and (2.22.10, a
            /// medical.xml &lt;Bed&gt; row's) care.need.bed (null: none known).
            /// </summary>
            public string WhyWhat;
            public float MaxEta = float.PositiveInfinity;
            public bool Ventilation => Row?.Kind == "ventilate";
        }

        internal enum Decision { None, InPlace, Go }

        /// <summary>Go: where and why. InPlace: what comes first. None: why not (null: nothing worth logging).</summary>
        internal sealed class Plan
        {
            public Station Station;
            public Need Need;
            public float Eta;
            public string Why;
        }

        /// <summary>Drag speed for the time estimate (px/s, climbing counted double by the distance).</summary>
        private const float DragSpeed = 90f;
        /// <summary>A caregiver with a health scanner this close who could see them has examined them (for this long).</summary>
        private const float ExamineRange = 300f;
        private const double ExaminedFor = 600.0;

        private static readonly Dictionary<Character, double> examined = new Dictionary<Character, double>();
        private static readonly Dictionary<(Character, Character), (double At, Decision D, Plan P)> decisions = new Dictionary<(Character, Character), (double, Decision, Plan)>();
        private static readonly Dictionary<(Character, bool, bool), (double At, Need N)> needs = new Dictionary<(Character, bool, bool), (double, Need)>();
        /// <summary>The drag route checked per patient and destination (a path search is costly: kept 2 s).</summary>
        private static readonly Dictionary<(Character, ISpatialEntity), (double At, bool Safe, string Why)> routes = new Dictionary<(Character, ISpatialEntity), (double, bool, string)>();

        /// <summary>Seconds to drag the patient to the bed (vanilla's rescue distance at <see cref="DragSpeed"/>, plus 5).</summary>
        internal static float Eta(Character patient, Station s) => Distance(patient.WorldPosition, Centre(s)) / DragSpeed + 5f;

        /// <summary>A caregiver with a health scanner was near them in the last 10 minutes and could see them.</summary>
        internal static bool Examined(Character p) => p != null && examined.TryGetValue(p, out double at) && Timing.TotalTime - at < ExaminedFor;

        /// <summary>The test harness: count them as examined now.</summary>
        internal static void SetExamined(Character p) { if (p != null) { examined[p] = Timing.TotalTime; } }

        /// <summary>Close enough to this caregiver and in its sight: what a scanner on it would be shown of them.</summary>
        private static bool InExamReach(Character medic, Character p) =>
            p != medic && !p.IsDead && p.IsHuman && Vector2.Distance(p.WorldPosition, medic.WorldPosition) <= ExamineRange && medic.CanSeeTarget(p);

        /// <summary>
        /// This caregiver looks at this patient now (the ward round standing by them): an exam like the one made in passing
        /// (<see cref="Examine"/>) when it carries a charged scanner and has them close and in sight. False: no scanner,
        /// or not in reach; then it was a look at what shows without one, and nothing is recorded here.
        /// </summary>
        internal static bool ExamineBy(Character medic, Character patient)
        {
            if (medic == null || patient == null || !MedicalKnowledge.HasScanner(medic) || !InExamReach(medic, patient)) { return false; }
            examined[patient] = Timing.TotalTime;
            return true;
        }

        private static void Examine(double now)
        {
            foreach (var m in Character.CharacterList)
            {
                if (!Config.IsManagedBot(m) || !WorldState.IsCaregiver(m) || !MedicalKnowledge.HasScanner(m) || !ExamFree(m)) { continue; }
                foreach (var p in Character.CharacterList)
                {
                    if (InExamReach(m, p)) { examined[p] = now; }
                }
            }
            if (examined.Count > 128) { foreach (var k in examined.Where(p => now - p.Value > ExaminedFor).Select(p => p.Key).ToList()) { examined.Remove(k); } }
            PruneInPlace(now);
        }

        /// <summary>
        /// Why this one is never moved (null: may be): a player who is awake (or down, with carryplayers off), anyone not human or dead, in stasis, a husk, not of the crew
        /// (unless a passenger or a dweller the crew treats who is down: 2.20.7, dwellers too; only within the station,
        /// <see cref="Patients.StaysInPlace"/>), away from home (the crew sub, our station while it is home).
        /// </summary>
        internal static string Unmovable(Character p, bool byPlayer = false)
        {
            if (p == null || p.Removed || p.IsDead || !p.IsHuman) { return "不是活著的人"; }
            if (Patients.IsPlayerPatient(p) && PlayerStays(p, byPlayer) is string stays) { return stays; }
            if (Triage.Held(p)) { return "在停滯袋裡"; }
            if (p.SpeciesName.Value.Contains("husk", StringComparison.OrdinalIgnoreCase)) { return "是殭屍"; }
            if (!Patients.IsCrew(p) && !(p.IsIncapacitated && Passengers.TreatedNow(p))) { return Patients.Outsider(p) ? $"{Patients.KindName(Patients.KindOf(p))}沒倒下，或不在治療範圍" : "不是船員"; }
            return HomeScope.IsAtHome(p) ? null : "不在船上";
        }

        /// <summary>
        /// 2.21.2 (&lt;Surgery players&gt;): a player of the crew at home who lies on or stands by a bed or operating table,
        /// or is down: operated on where they are. 12-10: the captain's abdominal infection reached 100 and
        /// sepsis 98 by the medbay's table, and the rule "players: only a radio hint" kept every surgeon away.
        /// </summary>
        internal static bool OperablePlayer(Character p) =>
            Settings.Players && Patients.IsPlayerPatient(p) && Patients.IsCrew(p) && HomeScope.IsAtHome(p) && !Triage.Held(p) && (InZone(p) || p.IsIncapacitated);

        /// <summary>Never moved: see <see cref="Unmovable"/>.</summary>
        internal static bool MayMove(Character p) => Unmovable(p) == null;

        /// <summary>
        /// Why they should be by a bed, first a ventilation row, then shock, then surgery: the rows for their state (down or
        /// awake), with what the crew can see (<paramref name="scans"/>). <paramref name="surgery"/>: surgical needs count
        /// (without it, for someone conscious, only those of an operation marked awake). Kept a second.
        /// </summary>
        internal static Need NeedOf(Character patient, Character viewer, bool scans, bool surgery)
        {
            if (patient?.CharacterHealth == null) { return null; }
            double now = Timing.TotalTime;
            var key = (patient, scans, surgery);
            if (needs.TryGetValue(key, out var known) && now - known.At < 1.0) { return known.N; }
            if (needs.Count > 256) { needs.Clear(); }
            Need need = null;
            bool down = patient.IsIncapacitated;
            foreach (var kind in new[] { "ventilate", "shock" })
            {
                if (kind == "ventilate" ? !Settings.Ventilate : !Settings.Shock) { continue; }
                foreach (var row in MedicalKnowledge.BedRows.Where(r => r.Kind == kind))
                {
                    if (row.Who == "down" ? !down : row.Who == "awake" && down) { continue; }
                    if (!RowHolds(row, patient, scans, out var cause)) { continue; }
                    need = new Need { Row = row, Cause = cause, Why = row.Reason, MaxEta = row.MaxEta, WhyWhat = cause?.Prefab?.Name.Value };
                    break;
                }
                if (need != null) { break; }
            }
            // Surgery: what only it cures; for the conscious with surgery="downed" still what an operation says not to wait
            // with (<Operation awake="true">: the abdominal infection), while bots operate.
            bool awakeOnly = !surgery && !down && Settings.SurgeryMode != "off" && Settings.Operate;
            if (need == null && (surgery || awakeOnly) &&
                MedicalKnowledge.SurgicalNeeds(patient, viewer, scans).FirstOrDefault(x => surgery || MedicalKnowledge.AwakeOperation(x)) is Affliction a)
            {
                var limb = patient.CharacterHealth.GetAfflictionLimb(a);
                need = new Need { Cause = a, Surgical = true, MaxEta = Settings.SurgeryEta, WhyWhat = a.Prefab.Name.Value, Why = $"要開刀：{a.Prefab.Name.Value}{(limb != null && a.Prefab.LimbSpecific ? $"（{MedicalKnowledge.MainLimb(limb.type)}）" : "")}" };
            }
            needs[key] = (now, need);
            return need;
        }

        /// <summary>The row holds: its affliction from its strength on and visible, one of "with" (if any), none of "forbids".</summary>
        internal static bool RowHolds(MedicalKnowledge.BedRow row, Character patient, bool scans, out Affliction cause)
        {
            cause = patient.CharacterHealth.GetAllAfflictions().Where(x => x.Identifier == row.Affliction).OrderByDescending(x => x.Strength).FirstOrDefault();
            if (cause == null || cause.Strength < row.From || !MedicalKnowledge.Visible(cause, scans)) { return false; }
            if (row.With.Length > 0 && !row.With.Any(w => MedicalKnowledge.Holds(w, patient))) { return false; }
            return !row.Forbids.Any(f => MedicalKnowledge.Holds(f, patient));
        }

        /// <summary>What now rules the row out (a forbids entry that holds), or null.</summary>
        internal static string Forbidden(MedicalKnowledge.BedRow row, Character patient)
        {
            if (row == null) { return null; }
            foreach (var f in row.Forbids)
            {
                if (MedicalKnowledge.Holds(f, patient)) { return $"{(AfflictionPrefab.Prefabs.TryGet(f.Id, out var p) ? p.Name.Value : f.Id.Value)} {MedicalKnowledge.Strongest(patient, f.Id):0}"; }
            }
            return null;
        }

        /// <summary>For the log: why someone down has no bed need (a row that would apply but is ruled out, or nothing at all).</summary>
        internal static string NoNeed(Character patient, bool scans)
        {
            foreach (var row in MedicalKnowledge.BedRows.Where(r => r.Who != "awake"))
            {
                var cause = patient.CharacterHealth.GetAllAfflictions().Where(x => x.Identifier == row.Affliction).OrderByDescending(x => x.Strength).FirstOrDefault();
                if (cause == null || cause.Strength < row.From) { continue; }
                if (row.Kind == "ventilate" ? !Settings.Ventilate : !Settings.Shock) { return $"{row.Reason}，但 <Surgery {row.Kind}> 關閉"; }
                if (!MedicalKnowledge.Visible(cause, scans)) { return $"{row.Reason}（沒有健康掃描器看不出來）"; }
                if (Forbidden(row, patient) is string forbidden) { return $"{row.Reason}，但有 {forbidden}：床幫不上，就地處理"; }
                if (row.With.Length > 0 && !row.With.Any(w => MedicalKnowledge.Holds(w, patient))) { return $"{row.Reason}，但沒有 {string.Join("／", row.With.Select(w => w.Id.Value))}：床幫不上"; }
            }
            return Settings.SurgeryMode == "off" ? "沒有要用病床的傷（<Surgery surgery> 關閉）" : "沒有要用病床的傷";
        }

        private static bool SurgeryFor(bool downed) => Settings.SurgeryMode == "all" || (downed && Settings.SurgeryMode == "downed");

        /// <summary>The rescuer (or anyone looking with a scanner) can tell what only a scanner shows.</summary>
        internal static bool Scans(Character viewer) => MedicalKnowledge.HasScanner(viewer);

        /// <summary>
        /// The crew knows what only a scanner shows on this patient: a caregiver with a scanner examined them (10 minutes),
        /// or this rescuer has one, is close and sees them now. Not a scanner carried far away.
        /// </summary>
        internal static bool Sees(Character patient, Character rescuer) =>
            Examined(patient) || (rescuer != null && Scans(rescuer) && Vector2.Distance(patient.WorldPosition, rescuer.WorldPosition) < ExamineRange && rescuer.CanSeeTarget(patient));

        /// <summary>
        /// Should <paramref name="carrier"/> (null: whoever, for the stretcher) take this downed patient to a bed now? Go
        /// (with the plan), InPlace (a need, but something comes first: <see cref="Plan.Why"/>), or None (with why in
        /// <see cref="Plan.Why"/> when there is something to say). Kept a second.
        /// </summary>
        internal static Decision Decide(Character patient, Character carrier, bool scans, out Plan plan)
        {
            plan = null;
            if (!Active || patient == null) { return Decision.None; }
            double now = Timing.TotalTime;
            var key = (patient, carrier);
            if (decisions.TryGetValue(key, out var known) && now - known.At < 1.0)
            {
                plan = known.P;
                return known.D;
            }
            if (decisions.Count > 256) { decisions.Clear(); }
            var d = Evaluate(patient, carrier, scans, out plan);
            decisions[key] = (now, d, plan);
            return d;
        }

        private static Decision Evaluate(Character patient, Character carrier, bool scans, out Plan plan, bool byPlayer = false)
        {
            plan = null;
            if (carrier != null && (!Config.IsManagedBot(carrier) || carrier == patient || carrier.IsIncapacitated)) { return Decision.None; }
            if (!patient.IsIncapacitated || patient.CurrentHull == null) { return Decision.None; }
            if (Blocked(patient, carrier, byPlayer) is string blocked)
            {
                plan = new Plan { Why = blocked };
                return Decision.None;
            }
            var need = NeedOf(patient, carrier, scans, SurgeryFor(downed: true));
            if (need == null)
            {
                plan = new Plan { Why = NoNeed(patient, scans) };
                return Decision.None;
            }
            plan = new Plan { Need = need };
            if (cooldowns.TryGetValue(patient, out double until) && Timing.TotalTime < until)
            {
                plan.Why = $"{need.Why}，上次沒送成（{LastFailure(patient) ?? "?"}），{until - Timing.TotalTime:0} 秒後再試";
                return Decision.None;
            }
            // 2.20.7: no drag for surgery (or shock) while the heart or the breathing is stopped (the bed does nothing for an arrest and
            // nobody operates then), nor for someone no bot will operate on (play 12-08: a survivor in arrest was dragged to
            // a bed for an operation the operating pass never made, and nobody did CPR there).
            if (!need.Ventilation && ArrestBlocks(patient) is string arrest)
            {
                plan.Why = arrest;
                return Decision.InPlace;
            }
            if (need.Surgical && Settings.ArrestFirst && Settings.Operate && NotOperable(patient) is string notOperable)
            {
                plan.Why = $"{need.Why}，但{notOperable}，就地處理";
                return Decision.None;
            }
            var bed = BedFor(patient, carrier, out string why, need);
            if (bed == null)
            {
                plan.Why = why;
                return Decision.InPlace;
            }
            plan.Station = bed;
            plan.Eta = Eta(patient, bed);
            double death = Triage.Of(patient).Death;
            // What rules the trip out comes first (so the log says why there is no transfer), then what is done in place first.
            if (plan.Eta > need.MaxEta) { plan.Why = $"{need.Why}，太遠（約 {plan.Eta:0} 秒，上限 {need.MaxEta:0} 秒），就地處理"; }
            else if (death < plan.Eta + Settings.Margin) { plan.Why = $"撐不到（約 {death:0} 秒），先就地處理"; }
            else if (!RouteFine(patient, carrier, bed, out string route)) { plan.Why = route; }
            else if (patient.Oxygen < 0f && !(need.Ventilation && bed.Ventilates)) { plan.Why = "缺氧，先就地 CPR"; }
            else if (patient.Bleeding > Triage.HeavyBleeding && carrier != null && MedicalKnowledge.CanTreat(patient, carrier)) { plan.Why = "先止血"; }
            // Nobody operates yet: the bed does nothing for a wound now, so what the medic has at hand is given first, for
            // a while; the rescue then stays alive (RescueDonePrefix) and the drag starts after it.
            else if (need.Surgical && carrier != null && TreatsFirst(patient, carrier)) { plan.Why = TreatFirstNote; }
            // Out of breath with a bag at hand: the oxygen back up first, then the drag (Surgery.InPlace.cs).
            else if (need.Ventilation && carrier != null && AirwayFirst(patient, carrier)) { plan.Why = AirwayFirstNote; }
            else { plan.Why = BeforeCarrying(patient, carrier, plan); }
            if (plan.Why != null) { return Decision.InPlace; }
            plan.Why = need.Why;
            return Decision.Go;
        }

        /// <summary>Why nobody (or not this carrier) takes this downed patient anywhere now: held, carried, never moved, open, vanilla's own drag, there already (null: free).</summary>
        private static string Blocked(Character patient, Character carrier, bool byPlayer)
        {
            if ((PlayerWatch.HandsOn(patient) ?? PlayerWatch.Treating(patient)) is Character hands) { return $"{hands.Name} 正在處理"; }
            if (patient.SelectedBy != null && patient.SelectedBy != carrier) { return $"{patient.SelectedBy.Name} 抓著"; }
            if (JobOf(patient) is Job job && job.Carrier != null && job.Carrier != carrier && job.Stage == Stage.Moving) { return $"{job.Carrier.Name} 正在拖"; }
            if (Unmovable(patient, byPlayer) is string never) { return never; }
            // Being operated on, or open (whoever opened them): nobody drags them anywhere.
            if (Operating(patient) || SurgeryStatesOn(patient)) { return "正在開刀（身上有開著的部位）"; }
            // Vanilla first: its own drag out of a room that is killing them, its oxygen tank swap.
            var ai = carrier?.AIController as HumanAIController;
            if (ai != null ? ai.GetHullSafety(patient.CurrentHull, patient) < 40f : !Teamwork.Safe(patient.CurrentHull)) { return $"{Room(patient.CurrentHull)} 不安全，先拖到安全的房間（原版）"; }
            if (patient.OxygenAvailable < 30f && HumanAIController.HasDivingGear(patient, 0f, requireOxygenTank: false)) { return "潛水裝快沒氧氣，先換氧氣瓶（原版）"; }
            if (NearestStation(patient) is Station here && Arrived(patient, here)) { return "已在病床旁"; }
            return Covered(patient) ? "已在病床的範圍內（有 safesurgery）" : null;
        }

        /// <summary>The drag route from the patient to the bed's spot is safe (searched with <see cref="DragFinder"/>; kept 2 s).</summary>
        private static bool RouteFine(Character patient, Character carrier, Station bed, out string why) => DragRouteSafe(patient, carrier, bed.Spot, bed.Hull, out why);

        /// <summary>
        /// The way a downed patient would be dragged to <paramref name="target"/> (in <paramref name="hull"/>) is safe for
        /// them (<see cref="RouteSafe"/>; the bed, the stretcher's other destinations). Kept 2 s per patient and target.
        /// </summary>
        internal static bool DragRouteSafe(Character patient, Character carrier, ISpatialEntity target, Hull hull, out string why)
        {
            double now = Timing.TotalTime;
            if (routes.TryGetValue((patient, target), out var known) && now - known.At < 2.0)
            {
                why = known.Why;
                return known.Safe;
            }
            if (routes.Count > 128) { routes.Clear(); }
            why = null;
            var finder = DragFinder(patient, carrier);
            bool safe = true;
            if (patient.CurrentHull != hull && finder != null)
            {
                var path = Compat.FindPath(finder, patient.SimPosition, Submarine.GetRelativeSimPosition(patient, target), patient.Submarine, "CWP bed",
                    node => node.Waypoint.CurrentHull != null, patient.CurrentHull);
                if (path == null || path.Unreachable) { (safe, why) = (false, "走不到那裡（找不到路）"); }
                else { safe = RouteSafe(patient, path.Nodes, out why); }
            }
            routes[(patient, target)] = (now, safe, why);
            return safe;
        }

        /// <summary>The live path a carrier is dragging along is still safe.</summary>
        internal static bool LiveRouteSafe(Character carrier, Character patient, out string why)
        {
            why = null;
            var path = (carrier.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            if (path == null || path.Nodes == null || path.Finished) { return true; }
            return RouteSafe(patient, path.Nodes.Skip(Math.Max(0, path.CurrentIndex)), out why);
        }

        /// <summary>
        /// A rescue from first aid, not an escort's own. Vanilla's RescueAll (a loop) adds its rescues straight to its list,
        /// so their SourceObjective stays null (VANILLA-NOTES); only a rescue another objective added has one.
        /// </summary>
        internal static bool FirstAidRescue(AIObjectiveRescue rescue) => rescue != null && (rescue.SourceObjective == null || rescue.SourceObjective is AIObjectiveRescueAll);

        /// <summary>The rescue is ours to steer: from first aid, by a managed bot, for someone else.</summary>
        private static bool Ours(AIObjectiveRescue rescue) =>
            FirstAidRescue(rescue) && rescue.Target != null && rescue.Target != rescue.character && Config.IsManagedBot(rescue.character);

        /// <summary>A downed patient this rescuer should take to a bed is a rescue target even when vanilla calls the wounds minor.</summary>
        internal static bool WantsBed(Character target, Character rescuer)
        {
            try { return Active && target != rescuer && Decide(target, rescuer, Sees(target, rescuer), out _) == Decision.Go; }
            catch (Exception e) { ModLog.Error("Surgery.WantsBed", e); return false; }
        }

        /// <summary>
        /// The rescue isn't done while its patient is still to be taken to a bed (vanilla calls it done above 75 % vitality,
        /// and many Neurotrauma conditions cost none): it lives until its Act adds the drag. Never forever: the decision
        /// turns None on arrival, on a cooldown, when the bed can't be used or someone else carries.
        /// </summary>
        internal static bool HoldsRescue(AIObjectiveRescue rescue)
        {
            try
            {
                if (!Active || !Ours(rescue)) { return false; }
                var patient = rescue.Target;
                var rescuer = rescue.character;
                bool carrying = JobOf(patient) is Job job && job.Stage == Stage.Moving && job.Carrier == rescuer;
                if (!carrying && Decide(patient, rescuer, Sees(patient, rescuer), out _) != Decision.Go) { return false; }
                if (heldSaid.Add(patient)) { Log.Detail(LogArea.Medical, $"[CWP 病床] {patient.Name} 等 {rescuer.Name} 來拖去病床（救治先不算完成）", Color.LightBlue); }
                return true;
            }
            catch (Exception e)
            {
                ModLog.Error("Surgery.HoldsRescue", e);
                return false;
            }
        }

        /// <summary>The test harness: whether this rescue counts as first aid's (the hooks that steer it apply).</summary>
        internal static bool Steers(AIObjectiveRescue rescue) => Ours(rescue);

        /// <summary>Patients whose rescue was kept alive once already (said once until their job ends).</summary>
        private static readonly HashSet<Character> heldSaid = new HashSet<Character>();
    }
}
