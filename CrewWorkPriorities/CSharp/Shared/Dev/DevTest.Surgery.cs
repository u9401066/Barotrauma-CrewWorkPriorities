using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// "bed" (Neurotrauma): a crewmate down (paralysis and Neurotrauma's unconsciousness, put back every second: a
    /// paralysis cure alone woke one in run 132) or awake and hurt, a short way from the bed, the medic in a room at least
    /// 8 m away. Logged every second: distance to the bed, same room, the room and its water, down or not, safe surgery,
    /// ventilation, oxygen, who holds the patient (and what that one does), what the medic and the carrier do, ladder,
    /// simple physics; then a verdict per variant (DESIGN 2.11) ending in 「情境 bed … 結果：…｜通過 N、失敗 M」.
    /// Variants: down (paralysed), ntdown (Neurotrauma's own unconsciousness, high vitality: the rescue must be kept
    /// alive), breath (respiratory arrest), shock (with a painkiller), awake (broken ribs, walks there), cardiac and
    /// dying (no transfer), ladder (at the ladder foot inside the medbay), wetroute (only the room on the way flooded:
    /// DevTest.BedFlood.cs); far,
    /// farmedic (the medic in the farthest room), busy (the medic treating someone else: a stretcher helper),
    /// fire|order|firecall (halfway), parkedfire (the bed's room on fire 5 s after arriving), off (the control).
    /// </summary>
    internal static partial class DevTest
    {
        private sealed class BedRun
        {
            public string Variant;
            public bool Off, Far, Busy, FarMedic;
            public string Event;
            public Character Patient, Medic, Other, Carrier;
            public Surgery.Station Bed;
            public double Start, ArrivedAt = -1;
            public int TransferAt = -1, RescueAt = -1, EventAt = -1, LetGoAt = -1, ResumedAt = -1, LeftAt = -1;
            /// <summary>First grip (the drag proper), the last second "treat in place first" was the reason, out of the fire.</summary>
            public int DragAt = -1, TreatFirstSec = -1, OutOfFireAt = -1, DropsAtEvent = -1, DropsAfterEvent;
            public string Failure;
            public float StartDistance, MaxAfterLetGo, ShockAtArrival = float.NaN, ShockLater = float.NaN;
            public int BadDrags, OutAfterArrival, CprAfterArrival, NegOxygenAfterStop, WetEntered, WetStart, BurningEntered;
            /// <summary>Seconds the medic was with the patient treating them (its rescue on them, within 150 px); seconds the patient was up before any transfer.</summary>
            public int TreatedSeen, UpSeen;
            public Hull StartHull;
            public bool Covered30, Invalid, HeldSeen, StretcherCarried, Returned, Lay;
            public Vector2 LastPos;
            public Vector2? MedicFar, LastLetGo;
            public int ArrivedSec = -1, MedicReachedSec = -1, MaxLostGrips, CprSeen, EndedAfterEventSec = -1, DismissedSec = -1;
            public float MinSameDistance = float.MaxValue;
            public bool OxygenOkAfterArrival, ReleasedByHelper;
            public Hull Flooded;
            public float FloodWas;
            /// <summary>wetroute: rooms kept dry (with their water at the start) and doors shut so that only the route is wet.</summary>
            public readonly List<(Hull Hull, float Volume)> Dry = new List<(Hull, float)>();
            public readonly List<Door> Shut = new List<Door>();
            public Order Order;
            public readonly List<FireSource> Fires = new List<FireSource>();
            public readonly HashSet<string> Notes = new HashSet<string>();
        }

        private static void BedScenario(string[] parts)
        {
            if (!NtBridge.Present || MedicalKnowledge.Station == null) { Log("情境 bed：要有 Neurotrauma（medical.xml 的 <Station>）", Color.Orange); return; }
            string[] variants = { "down", "ntdown", "breath", "shock", "awake", "cardiac", "dying", "ladder", "wetroute" };
            var run = new BedRun
            {
                Variant = variants.FirstOrDefault(parts.Contains) ?? "down",
                Off = parts.Contains("off"), Far = parts.Contains("far"), Busy = parts.Contains("busy"), FarMedic = parts.Contains("farmedic"),
                Event = new[] { "fire", "order", "firecall", "parkedfire" }.FirstOrDefault(parts.Contains),
            };
            int seconds = parts.Select(s => s.StartsWith("time=") && int.TryParse(s.Substring(5), out int v) ? v : 0).FirstOrDefault(v => v > 0);
            if (seconds <= 0) { seconds = run.Event == "parkedfire" || run.FarMedic ? 180 : run.Variant == "awake" ? 150 : run.Far ? 150 : 120; }
            var stations = Surgery.RefreshNow();
            run.Bed = stations.FirstOrDefault();
            if (run.Bed == null) { Log("情境 bed：船上沒有病床（會給 safesurgery 的設備）", Color.Orange); return; }
            var bots = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated && c.CharacterHealth != null && !c.GodMode).ToList();
            run.Medic = bots.FirstOrDefault(c => c.IsMedic);
            run.Patient = bots.FirstOrDefault(c => c != run.Medic && !c.IsMedic);
            if (run.Medic == null || run.Patient == null) { Log("情境 bed：要一位醫師 bot 和一個不是醫師的 bot", Color.Orange); return; }
            if (!PlaceBedRun(run)) { return; }
            var saved = (Surgery.Settings.Enabled, Surgery.Settings.SurgeryMode, Surgery.Settings.Wait, Surgery.Settings.Operate);
            Surgery.Settings.Enabled = !run.Off;
            // The transfer alone, as in the runs before operating was on by default (operate has its own scenarios).
            Surgery.Settings.Operate = false;
            if (run.Variant == "awake") { (Surgery.Settings.SurgeryMode, Surgery.Settings.Wait) = ("all", 30f); }
            else { Surgery.Settings.SurgeryMode = "downed"; }
            Surgery.DecideNow();
            var scratch = new Dictionary<Affliction, float>();
            var paralysis = AfflictionPrefab.Prefabs.Where(x => x.AfflictionType == AfflictionPrefab.ParalysisType && !x.LimbSpecific).OrderBy(x => x.TreatmentSuitabilities.Count).FirstOrDefault();
            bool keepDown = run.Variant is not ("ntdown" or "awake");
            bool finished = false;
            void Wound(bool first)
            {
                var p = run.Patient;
                if (finished || p.Removed || p.IsDead) { return; }
                if (keepDown && paralysis != null) { Afflict(p, paralysis.Identifier.Value, paralysis.MaxStrength, scratch); }
                // Paralysis alone didn't keep them down: in run 132 a first-aider's paralysis cure woke the shock patient,
                // who then walked off. Neurotrauma's unconsciousness isn't cured by it.
                if (keepDown) { Afflict(p, "unconsciousness", 100f, scratch); }
                bool beforeArrival = run.ArrivedAt < 0 || Timing.TotalTime - run.ArrivedAt < 15.0;
                switch (run.Variant)
                {
                    case "ntdown":
                        if (first) { Afflict(p, "spinalcordinjury", 30f, scratch); }
                        if (run.ArrivedAt < 0) { Afflict(p, "unconsciousness", 100f, scratch); }
                        break;
                    case "breath":
                        if (beforeArrival) { Afflict(p, "respiratoryarrest", 100f, scratch); }
                        break;
                    case "shock":
                        // Until arrival the shock and the painkiller stay: in run 132 the shock fell below the row's 20
                        // within 10 s, before any drag could have started.
                        if (first || run.ArrivedAt < 0) { Afflict(p, "traumaticshock", 25f, scratch); Afflict(p, "analgesia", 20f, scratch); }
                        break;
                    case "awake":
                        if (first) { Afflict(p, "fracturedribs", 40f, scratch); }
                        break;
                    case "cardiac":
                        Afflict(p, "cardiacarrest", 50f, scratch);
                        Afflict(p, "respiratoryarrest", 100f, scratch);
                        break;
                    case "dying":
                        if (first) { Afflict(p, "spinalcordinjury", 30f, scratch); }
                        Afflict(p, "bloodloss", 85f, scratch);
                        break;
                    default:
                        if (first) { Afflict(p, "spinalcordinjury", 30f, scratch); }
                        break;
                }
                p.CharacterHealth.CalculateVitality();
            }
            Wound(true);
            if (run.Variant == "ntdown" && AIObjectiveRescueAll.GetVitalityFactor(run.Patient) < 75f)
            {
                run.Invalid = true;
                Log($"情境 bed ntdown：無效：vitality 太低（{AIObjectiveRescueAll.GetVitalityFactor(run.Patient):0}），測不到「救治先不算完成」", Color.Orange);
            }
            if (run.Busy && run.Other != null && paralysis != null)
            {
                Afflict(run.Other, paralysis.Identifier.Value, paralysis.MaxStrength, scratch);
                Afflict(run.Other, "bleeding", 20f, scratch, LimbType.LeftArm);
            }
            if (run.Variant == "awake")
            {
                if (Prefab("healthscanner", out var scanner) && run.Medic.Inventory != null) { Entity.Spawner.AddItemToSpawnQueue(scanner, run.Medic.Inventory); }
                Surgery.SetExamined(run.Patient);
            }
            run.Start = Timing.TotalTime;
            run.StartDistance = Vector2.Distance(run.Patient.WorldPosition, Surgery.Centre(run.Bed));
            run.LastPos = run.Patient.WorldPosition;
            Log($"情境 bed {run.Variant}{(run.Far ? " far" : "")}{(run.FarMedic ? " farmedic" : "")}{(run.Busy ? " busy" : "")}{(run.Event != null ? " " + run.Event : "")}{(run.Off ? " off（對照：不送病床）" : "")}：" +
                $"病人 {run.Patient.Name} 在 {Storage.HullName(run.Patient.CurrentHull)}（距床 {run.StartDistance:0} px，預計 {Surgery.Eta(run.Patient, run.Bed):0} 秒），" +
                $"醫官 {run.Medic.Name} 在 {Storage.HullName(run.Medic.CurrentHull)}，病床 {run.Bed.Item.Name} 在 {Storage.HullName(run.Bed.Hull)}，看 {seconds} 秒｜{PhysicsReport()}");
            for (int s = 1; s <= seconds; s++)
            {
                int sec = s;
                After(sec, "bed watch", () =>
                {
                    if (finished) { return; }
                    // Up before anything moved them, looked at before the scenario puts them down again (precondition).
                    if (run.Variant != "awake" && !run.Off && run.TransferAt < 0 && !run.Patient.Removed && !run.Patient.IsIncapacitated) { run.UpSeen++; }
                    Wound(false);
                    if (run.Variant == "awake" && sec == 3 && run.MedicFar is Vector2 away) { run.Medic.TeleportTo(away); }
                    KeepFlood(run);
                    BedSecond(run, sec);
                    if (sec < seconds) { return; }
                    finished = true;
                    try { BedVerdict(run, seconds); }
                    finally
                    {
                        Restore(scratch, run.Patient);
                        if (run.Other != null && !run.Other.Removed) { run.Other.CharacterHealth.CalculateVitality(); }
                        (Surgery.Settings.Enabled, Surgery.Settings.SurgeryMode, Surgery.Settings.Wait, Surgery.Settings.Operate) = saved;
                        foreach (var f in run.Fires.Where(f => !f.Removed)) { f.Remove(); }
                        EndFlood(run);
                        if (run.Order != null && !run.Medic.Removed) { run.Medic.SetOrder(run.Order.GetDismissal(), isNewOrder: true, speak: false); }
                        Surgery.DecideNow();
                    }
                });
            }
            if (run.Variant == "wetroute") { After(0.2, "bed flood", () => FloodRoute(run)); }
        }

        /// <summary>Where everyone starts: the patient a short drag from the bed (far: the farthest room), the medic 8 m or more away.</summary>
        private static bool PlaceBedRun(BedRun run)
        {
            var bed = run.Bed;
            var centre = Surgery.Centre(bed);
            WayPoint Floor(Hull h) => WayPoint.WayPointList.Where(w => w.CurrentHull == h && w.SpawnType == SpawnType.Path && w.Ladders == null)
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, h.WorldPosition)).FirstOrDefault();
            var rooms = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && h != bed.Hull && !Surgery.SameRoom(h, bed) && !h.IsWetRoom && h.WaterPercentage < 5f &&
                Teamwork.Safe(h) && Floor(h) != null).Select(h => (h, at: Floor(h).WorldPosition, wp: Floor(h))).ToList();
            Vector2 start;
            if (run.Variant == "ladder")
            {
                var foot = WayPoint.WayPointList.Where(w => w.CurrentHull == bed.Hull && w.Ladders != null).OrderBy(w => w.WorldPosition.Y).FirstOrDefault()
                    ?? WayPoint.WayPointList.Where(w => w.CurrentHull == bed.Hull && w.SpawnType == SpawnType.Path).OrderByDescending(w => Vector2.Distance(w.WorldPosition, centre)).FirstOrDefault();
                if (foot == null) { Log("情境 bed ladder：病床的房間沒有梯子的路點", Color.Orange); return false; }
                start = foot.WorldPosition;
            }
            else
            {
                var ok = rooms.Where(r => run.Far || Surgery.Distance(r.at, centre) / 90f + 5f <= 20f).OrderBy(r => Surgery.Distance(r.at, centre)).ToList();
                // wetroute: a start whose way to the bed crosses another room (one to flood).
                if (run.Variant == "wetroute") { ok = ok.Where(r => RouteRoom(run, r.wp) != null).ToList(); }
                if (ok.Count == 0) { Log($"情境 bed：找不到病人的起點（乾、安全、預計 20 秒內{(run.Variant == "wetroute" ? "、路上要經過別的房間" : "")}）", Color.Orange); return false; }
                start = run.Far ? ok.Last().at : ok.First().at;
            }
            run.Patient.TeleportTo(start);
            run.StartHull = Hull.FindHull(start);
            var far = rooms.Where(r => Vector2.Distance(r.at, start) >= 800f && Vector2.Distance(r.at, centre) >= 800f);
            var medicRoom = run.FarMedic ? far.OrderByDescending(r => Surgery.Distance(r.at, start)).FirstOrDefault() : far.OrderBy(r => Vector2.Distance(r.at, start)).FirstOrDefault();
            if (medicRoom.h == null) { Log("情境 bed：找不到離病人 8 公尺以上的房間給醫官", Color.Orange); return false; }
            if (run.Variant == "awake")
            {
                run.Medic.TeleportTo(start + new Vector2(50f, 0f));
                run.MedicFar = medicRoom.at;
            }
            else { run.Medic.TeleportTo(medicRoom.at); }
            if (run.Busy)
            {
                run.Other = ManagedBots().FirstOrDefault(c => c != run.Medic && c != run.Patient && !c.IsMedic && !c.IsIncapacitated && !c.IsDead);
                if (run.Other == null) { Log("情境 bed busy：沒有第二個病人人選", Color.Orange); return false; }
                run.Other.TeleportTo(medicRoom.at + new Vector2(40f, 0f));
            }
            return true;
        }

        /// <summary>One second of the run: what is measured for the verdict, the event halfway, and the log line.</summary>
        private static void BedSecond(BedRun run, int sec)
        {
            var p = run.Patient;
            var bed = run.Bed;
            double now = Timing.TotalTime;
            if (p.Removed) { return; }
            float d = Vector2.Distance(p.WorldPosition, Surgery.Centre(bed));
            bool same = Surgery.SameRoom(p.CurrentHull, bed);
            var row = MedicalKnowledge.Station;
            float Level(string id) => MedicalKnowledge.Strongest(p, id.ToIdentifier());
            float ss = Level(row.State.Value), vent = row.Ventilation.IsEmpty ? 0f : Level(row.Ventilation.Value);
            var job = Surgery.JobOf(p);
            var holder = p.SelectedBy;
            if (job != null)
            {
                run.MaxLostGrips = Math.Max(run.MaxLostGrips, job.LostGrips);
                if (job.How == Surgery.How.Stretcher) { run.StretcherCarried = true; }
                if (job.Carrier != null) { run.Carrier = job.Carrier; }
            }
            if (run.TransferAt < 0 && job != null && (job.Carrier != null || job.How == Surgery.How.Walk)) { run.TransferAt = sec; }
            if (run.DragAt < 0 && job != null && !double.IsNaN(job.DragStarted)) { run.DragAt = sec; }
            if (Surgery.LastNote(p)?.StartsWith("先就地處置") == true) { run.TreatFirstSec = sec; }
            run.Failure = Surgery.LastFailure(p) ?? run.Failure;
            if (run.RescueAt < 0 && Rescues(run.Medic).Any(r => r.Target == p)) { run.RescueAt = sec; }
            if (run.MedicReachedSec < 0 && Vector2.Distance(run.Medic.WorldPosition, p.WorldPosition) < 150f) { run.MedicReachedSec = sec; }
            run.HeldSeen |= Surgery.WasHeld(p);
            if (Surgery.LastNote(p) is string note) { run.Notes.Add(note); }
            if (same) { run.MinSameDistance = Math.Min(run.MinSameDistance, d); }
            if (run.ArrivedSec < 0 && same && d <= bed.Range * Surgery.Settings.Reach)
            {
                run.ArrivedSec = sec;
                run.ArrivedAt = now;
                run.ShockAtArrival = Level("traumaticshock");
            }
            int since = run.ArrivedSec < 0 ? -1 : sec - run.ArrivedSec;
            bool cpr = run.Medic.AnimController?.Anim == AnimController.Animation.CPR;
            if (cpr) { run.CprSeen++; }
            if (since >= 0)
            {
                if (since <= 3 && ss >= 30f && (!bed.Ventilates || vent > 0f)) { run.Covered30 = true; }
                if (since <= 5 && p.Oxygen >= 0f) { run.OxygenOkAfterArrival = true; }
                if (since <= 60 && (d > bed.Range * Surgery.Settings.Keep || !same)) { run.OutAfterArrival++; }
                // 2.20.7: CPR for a patient who needs it (a cardiac arrest, a respiratory one the bed doesn't ventilate) is right.
                if (cpr && !Resuscitation.NeedsCpr(p)) { run.CprAfterArrival++; }
                if (since >= 15 && since <= 35 && p.Oxygen < 0f) { run.NegOxygenAfterStop++; }
                if (since == 10) { run.ShockLater = Level("traumaticshock"); }
                if (since == 2) { run.ReleasedByHelper = holder == null || holder == run.Medic; }
                run.Lay |= Level("laytable") > 0f;
            }
            if (run.ArrivedSec >= 0 && run.LeftAt < 0 && job == null && p.IsBot && !p.IsIncapacitated) { run.LeftAt = sec; }
            if (run.LeftAt >= 0 && job != null) { run.Returned = true; }
            // A bad drag: held by a managed bot, moved, with nothing in the holder's chain about this patient.
            if (holder != null && Config.IsManagedBot(holder) && Vector2.Distance(p.WorldPosition, run.LastPos) > 30f &&
                !Surgery.AboutPatient(holder, p) && !Surgery.VanillaDrag(holder, p, bed)) { run.BadDrags++; }
            // Wet: moved into a wet room (the failure) versus lying in the start room the flood ran into (logged only).
            if ((p.CurrentHull?.WaterPercentage ?? 0f) >= 10f)
            {
                if (p.CurrentHull == run.StartHull || Joined(p.CurrentHull, run.StartHull)) { run.WetStart++; }
                else { run.WetEntered++; }
            }
            if ((p.CurrentHull?.FireSources.Count ?? 0) > 0) { run.BurningEntered++; }
            if (run.Medic != null && Vector2.Distance(run.Medic.WorldPosition, p.WorldPosition) < 150f && Rescues(run.Medic).Any(r => r.Target == p)) { run.TreatedSeen++; }
            BedEvent(run, sec, d, holder, job);
            string Doing2(Character c) => c == null ? "—" : Doing(c);
            Log($"bed t={sec}s 距床 {d:0}px（≤{bed.Range * Surgery.Settings.Reach:0}）同房 {same} @{Storage.HullName(p.CurrentHull)} 水 {p.CurrentHull?.WaterPercentage ?? 0f:0}% 倒下 {p.IsIncapacitated} safesurgery {ss:0} 通氣 {vent:0} 氧 {p.Oxygen:0} 缺氧 {Level("hypoxemia"):0} " +
                $"休克 {Level("traumaticshock"):0} vitality {AIObjectiveRescueAll.GetVitalityFactor(p):0} 抓著 {holder?.Name ?? "-"}{(holder != null && holder != run.Medic ? $"（{Doing(holder)}）" : "")} 床上 {bed.Controller?.User?.Name ?? "-"} laytable {Level("laytable"):0}" +
                $"｜醫官 {Doing2(run.Medic)}｜搬運 {Doing2(job?.Carrier)}｜爬梯 {job?.Carrier?.IsClimbing ?? false}｜簡化物理 {job?.Carrier?.AnimController?.SimplePhysicsEnabled ?? false}" +
                $"｜掉手 {job?.LostGrips ?? 0}｜job {(job == null ? "-" : $"{job.Stage}/{job.Carrier?.Name ?? "-"}")}");
            run.LastPos = p.WorldPosition;
        }

        /// <summary>fire | order | firecall once the patient is halfway, parkedfire 5 s after arriving; letting go and resuming are timed.</summary>
        private static void BedEvent(BedRun run, int sec, float d, Character holder, Surgery.Job job)
        {
            var p = run.Patient;
            if (run.Event == null) { return; }
            if (run.EventAt < 0)
            {
                if (run.Event == "parkedfire" ? job?.Stage != Surgery.Stage.Parked || run.ArrivedSec < 0 || sec - run.ArrivedSec < 5
                    : !Surgery.Carried(p) || holder == null || d > run.StartDistance * 0.5f) { return; }
                run.EventAt = sec;
                run.DropsAtEvent = Surgery.DropCount;
                switch (run.Event)
                {
                    case "fire":
                    case "parkedfire":
                        var h = run.Bed.Hull;
                        run.Fires.Add(new FireSource(new Vector2(Surgery.Centre(run.Bed).X, h.WorldRect.Y - h.WorldRect.Height + 20f), h));
                        Log($"情境 bed fire：病床的房間 {Storage.HullName(h)} 起火");
                        break;
                    case "firecall":
                        var far = Hull.HullList.Where(x => x.Submarine == Submarine.MainSub && x != run.Bed.Hull && x != p.CurrentHull && !x.IsWetRoom && x.WaterPercentage < 5f &&
                            Vector2.Distance(x.WorldPosition, p.WorldPosition) > 1000f && Vector2.Distance(x.WorldPosition, Surgery.Centre(run.Bed)) > 1000f).OrderBy(x => x.Volume).FirstOrDefault();
                        if (far != null)
                        {
                            run.Fires.Add(new FireSource(new Vector2(far.WorldPosition.X, far.WorldRect.Y - far.WorldRect.Height + 20f), far));
                            Log($"情境 bed firecall：遠處 {Storage.HullName(far)} 起火");
                        }
                        break;
                    case "order":
                        var carrier = job?.Carrier ?? run.Medic;
                        run.Order = new Order(OrderPrefab.Prefabs["repairsystems".ToIdentifier()], null, null, null).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
                        carrier.SetOrder(run.Order, isNewOrder: true, speak: false);
                        run.Medic = carrier;
                        Log($"情境 bed order：命令 {carrier.Name} 去修理系統");
                        break;
                }
                return;
            }
            if (run.EndedAfterEventSec < 0 && (run.Event == "parkedfire" ? job == null : !Surgery.Carried(p))) { run.EndedAfterEventSec = sec; }
            if (run.OutOfFireAt < 0 && (p.CurrentHull?.FireSources.Count ?? 0) == 0) { run.OutOfFireAt = sec; }
            run.DropsAfterEvent = Surgery.DropCount - run.DropsAtEvent;
            if (run.LetGoAt < 0 && holder == null)
            {
                run.LetGoAt = sec;
                run.LastLetGo = p.WorldPosition;
            }
            if (run.LetGoAt >= 0 && run.DismissedSec < 0 && run.LastLetGo is Vector2 at) { run.MaxAfterLetGo = Math.Max(run.MaxAfterLetGo, Vector2.Distance(p.WorldPosition, at)); }
            if (run.Event == "order" && run.DismissedSec < 0 && sec - run.EventAt >= 20 && run.Order != null)
            {
                run.Medic.SetOrder(run.Order.GetDismissal(), isNewOrder: true, speak: false);
                run.Order = null;
                run.DismissedSec = sec;
                Log($"情境 bed order：取消 {run.Medic.Name} 的命令");
            }
            if (run.DismissedSec >= 0 && run.ResumedAt < 0 && (Surgery.Carried(p) || (job != null && job.Stage != Surgery.Stage.Moving))) { run.ResumedAt = sec; }
        }
    }
}
