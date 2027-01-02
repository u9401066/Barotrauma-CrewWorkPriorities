using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// "operate" (Neurotrauma, phase 2): a crewmate down by the bed with one condition only surgery cures (ribs: broken
    /// ribs; artery: an arterial cut on the left leg; pneumothorax; foreignbody: in the right arm; cavity: an abdominal
    /// infection of 40, washed out with the sprayer and saline), the medic beside them
    /// at medical 60 with the tools, two sutures, the implant or drain and painkillers. Logged every second: the surgical
    /// states, the condition, shock, safe surgery, analgesia, unconsciousness, overdose, what the medic does. Variants:
    /// nobed (far from the bed, not unconscious: must not cut), nopain (no analgesia at first: a painkiller before the
    /// cut), lowskill (medical 20: refuses), interrupt (an order once retracted: closes first), kit (the surgical kit
    /// instead of the tools), off (operate off: the control). The result line counts the checks.
    /// </summary>
    internal static partial class DevTest
    {
        private sealed class OpRun
        {
            public string Case, Variant;
            public Character Patient, Medic;
            public Surgery.Station Bed;
            public Identifier Target;
            public LimbType Limb;
            public float Done;
            public int FirstCut = -1, FirstNumb = -1, OrderAt = -1, ClosedAfterOrder = -1, Violations, OpenAtEnd;
            /// <summary>cavity: the medic's saline once the items are there (-1: not counted yet), and the wash's highest strength.</summary>
            public int Saline = -1;
            public float PeakWash;
            public float PeakShock, PeakOverdose, LastAnalgesia, LastUncon, LastSafe;
            public double Start;
            public bool EverOpened, Died;
            public int MovingAtBed, LongestMovingAtBed;
            public int StandbyAt = -1, GrantedAt = -1;
            public readonly HashSet<string> Notes = new HashSet<string>();
            public readonly Dictionary<(Identifier, LimbType), float> Last = new Dictionary<(Identifier, LimbType), float>();
            public Order Order;
        }

        private static readonly string[] OpStates = { "surgeryincision", "clampedbleeding", "retractedskin", "drilledbones" };

        private static void OperateScenario(string[] parts)
        {
            if (!NtBridge.Present || MedicalKnowledge.SurgeryRules == null) { Log("情境 operate：要有 Neurotrauma（medical.xml 的 <SurgeryRules>）", Color.Orange); return; }
            var cases = new Dictionary<string, (string Id, LimbType Limb, float Strength, float Done, string[] Items)>
            {
                ["ribs"] = ("fracturedribs", LimbType.Torso, 60f, 1f, new[] { "surgicaldrill", "osteosynthesisimplants" }),
                ["artery"] = ("arterialcut", LimbType.LeftLeg, 50f, 1f, new string[0]),
                ["pneumothorax"] = ("pneumothorax", LimbType.Torso, 40f, 1f, new[] { "drainage" }),
                ["foreignbody"] = ("foreignbody", LimbType.RightArm, 40f, 15f, new[] { "tweezers" }),
                // 2.20.0: the abdominal wash (the sprayer and a bag of saline to put in it; antibiotics do nothing above 20).
                ["cavity"] = ("infectedcavity", LimbType.Torso, 40f, 1f, new[] { "antisepticspray", "antibloodloss1" }),
            };
            string name = cases.Keys.FirstOrDefault(parts.Contains) ?? "ribs";
            var c = cases[name];
            var run = new OpRun
            {
                Case = name,
                Variant = new[] { "nobed", "nopain", "lowskill", "interrupt", "kit", "off", "awake", "standby" }.FirstOrDefault(parts.Contains) ?? "",
                Target = c.Id.ToIdentifier(),
                Limb = c.Limb,
                Done = c.Done,
            };
            bool standby = run.Variant == "standby";
            if (standby && name != "cavity") { Log("情境 operate standby：只適用 cavity", Color.Orange); return; }
            if (standby) { c.Strength = 56f; }
            bool refuses = run.Variant is "nobed" or "lowskill" or "off";
            int seconds = parts.Select(s => s.StartsWith("time=") && int.TryParse(s.Substring(5), out int t) ? t : 0).FirstOrDefault(t => t > 0);
            if (seconds <= 0) { seconds = refuses ? 45 : run.Variant is "awake" or "standby" ? 240 : 150; }
            run.Bed = Surgery.RefreshNow().FirstOrDefault();
            if (run.Bed == null) { Log("情境 operate：船上沒有病床", Color.Orange); return; }
            var bots = ManagedBots().Where(x => !x.IsDead && !x.IsIncapacitated && x.CharacterHealth != null && !x.GodMode).ToList();
            run.Medic = bots.FirstOrDefault(x => x.IsMedic);
            run.Patient = bots.FirstOrDefault(x => x != run.Medic && !x.IsMedic);
            if (run.Medic?.Info?.Job == null || run.Patient == null) { Log("情境 operate：要一位醫師 bot 和一個不是醫師的 bot", Color.Orange); return; }
            var start = run.Bed.Spot.WorldPosition;
            // awake (2.20.3): the patient is up and somewhere else; it has to walk to the bed by itself and be operated there.
            bool awake = run.Variant == "awake" || standby;
            if (run.Variant == "nobed" || awake)
            {
                var far = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && h != run.Bed.Hull && !Surgery.SameRoom(h, run.Bed) && !h.IsWetRoom && h.WaterPercentage < 5f && Teamwork.Safe(h) &&
                        Vector2.Distance(h.WorldPosition, Surgery.Centre(run.Bed)) > 800f)
                    .Select(h => WayPoint.WayPointList.FirstOrDefault(w => w.CurrentHull == h && w.SpawnType == SpawnType.Path && w.Ladders == null)).FirstOrDefault(w => w != null);
                if (far == null) { Log("情境 operate nobed：找不到離病床 8 公尺以上的乾房間", Color.Orange); return; }
                start = far.WorldPosition;
            }
            run.Patient.TeleportTo(start);
            run.Medic.TeleportTo(awake ? run.Bed.Spot.WorldPosition : start + new Vector2(60f, 0f));
            var saved = (Surgery.Settings.Enabled, Surgery.Settings.Operate, Surgery.Settings.SurgeryMode, Surgery.Settings.Kit);
            Surgery.Settings.Enabled = true;
            // Enable operating only after a real care standby is observed. No lease is injected.
            Surgery.Settings.Operate = run.Variant != "off" && !standby;
            Surgery.Settings.Kit = true;
            // Nobody drags the nobed patient to the bed meanwhile.
            Surgery.Settings.SurgeryMode = run.Variant == "nobed" ? "off" : "downed";
            // lowskill: every caregiver at 20, or another medic would operate instead.
            var skilled = ManagedBots().Where(x => x.Info?.Job != null && (x == run.Medic || (run.Variant == "lowskill" && WorldState.IsCaregiver(x))))
                .ToDictionary(x => x, x => x.Info.Job.GetSkillLevel(MedicalSkillId));
            foreach (var x in skilled.Keys) { x.Info.SetSkillLevel(MedicalSkillId, run.Variant == "lowskill" ? 20f : 60f); }
            var tools = run.Variant == "kit" ? new[] { "surgerykit" } : new[] { "advscalpel", "advhemostat", "advretractors" }.Concat(c.Items.Where(i => i is "surgicaldrill" or "tweezers"));
            var items = tools.Concat(c.Items.Where(i => i is not ("surgicaldrill" or "tweezers"))).Concat(new[] { "suture", "suture", "antidama1", "opium", "healthscanner" });
            foreach (var id in items) { if (Prefab(id, out var prefab)) { Entity.Spawner.AddItemToSpawnQueue(prefab, run.Medic.Inventory); } }
            var scratch = new Dictionary<Affliction, float>();
            var paralysis = AfflictionPrefab.Prefabs.Where(x => x.AfflictionType == AfflictionPrefab.ParalysisType && !x.LimbSpecific).OrderBy(x => x.TreatmentSuitabilities.Count).FirstOrDefault();
            if (awake) { paralysis = null; }
            if (paralysis != null) { Afflict(run.Patient, paralysis.Identifier.Value, paralysis.MaxStrength, scratch); }
            Afflict(run.Patient, c.Id, awake && !standby ? Math.Min(c.Strength, 20f) : c.Strength, scratch, c.Limb);
            if (run.Variant != "nopain" && !awake) { Afflict(run.Patient, "analgesia", 40f, scratch); }
            run.Patient.CharacterHealth.CalculateVitality();
            Surgery.SetExamined(run.Patient);
            Surgery.DecideNow();
            Surgery.OperateNow();
            Log($"情境 operate {name}{(run.Variant.Length > 0 ? " " + run.Variant : "")}：病人 {run.Patient.Name}（{c.Id} {c.Strength:0}{(c.Limb != LimbType.Torso ? "@" + c.Limb : "")}）在 {Storage.HullName(run.Patient.CurrentHull)}" +
                $"（距床 {Vector2.Distance(run.Patient.WorldPosition, Surgery.Centre(run.Bed)):0} px），醫官 {run.Medic.Name} 醫療 {run.Medic.GetSkillLevel(MedicalSkillId):0}，{(run.Variant == "kit" ? "手術包" : "實體器械")}，看 {seconds} 秒｜{PhysicsReport()}");
            bool finished = false;
            run.Start = GameClock.Now;
            if (run.Variant == "interrupt") { After(0.05, "operate interrupt", () => InterruptWatch(run, () => finished)); }
            for (int s = 1; s <= seconds; s++)
            {
                int sec = s;
                After(sec, "operate watch", () =>
                {
                    if (finished) { return; }
                    if (paralysis != null && !run.Patient.Removed && !run.Patient.IsDead) { Afflict(run.Patient, paralysis.Identifier.Value, paralysis.MaxStrength, scratch); }
                    // The items spawn a frame later: the first refusals ("缺") are forgotten once they are there.
                    if (sec == 2) { SupplySource.Forget(); Surgery.OperateNow(); }
                    if (standby && run.GrantedAt < 0) { ObserveSurgeryStandby(run, sec); }
                    OperateSecond(run, sec);
                    if (sec < seconds) { return; }
                    finished = true;
                    try { OperateVerdict(run); }
                    finally
                    {
                        // Never leave the test patient open (a failure is already counted).
                        foreach (var a in run.Patient.CharacterHealth?.GetAllAfflictions().Where(a => OpStates.Contains(a.Identifier.Value) || a.Identifier == "caviclean").ToList() ?? new List<Affliction>()) { a.Strength = 0f; }
                        Restore(scratch, run.Patient);
                        (Surgery.Settings.Enabled, Surgery.Settings.Operate, Surgery.Settings.SurgeryMode, Surgery.Settings.Kit) = saved;
                        foreach (var (x, level) in skilled) { if (!x.Removed) { x.Info.SetSkillLevel(MedicalSkillId, level); } }
                        if (run.Order != null && !run.Medic.Removed) { run.Medic.SetOrder(run.Order.GetDismissal(), isNewOrder: true, speak: false); }
                        Surgery.DecideNow();
                        Surgery.OperateNow();
                    }
                });
            }
        }

        /// <summary>
        /// interrupt: twenty times a second, the order as soon as the limb is retracted to the rules' ready value. The step
        /// after it (the suture, for an artery) follows within a quarter of a second, so a look once a second missed it in
        /// run 132 and the operation was over before any order came.
        /// </summary>
        private static void InterruptWatch(OpRun run, Func<bool> over)
        {
            if (over() || run.OrderAt >= 0 || run.Patient.Removed || run.Patient.IsDead || run.Medic.Removed) { return; }
            var h = run.Patient.CharacterHealth;
            float ready = MedicalKnowledge.SurgeryRules?.Ready ?? 99f;
            float retracted = h.GetAllAfflictions().Where(a => a.Identifier == "retractedskin" &&
                (!a.Prefab.LimbSpecific || Surgery.Normalise(h.GetAfflictionLimb(a)?.type ?? LimbType.None) == Surgery.Normalise(run.Limb))).Select(a => a.Strength).DefaultIfEmpty(0f).Max();
            if (retracted < ready)
            {
                After(0.05, "operate interrupt", () => InterruptWatch(run, over));
                return;
            }
            double at = GameClock.Now - run.Start;
            run.OrderAt = Math.Max(1, (int)Math.Ceiling(at));
            run.Order = new Order(OrderPrefab.Prefabs["repairsystems".ToIdentifier()], null, null, null).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
            run.Medic.SetOrder(run.Order, isNewOrder: true, speak: false);
            Log($"情境 operate interrupt：第 {at:0.0} 秒撐開到 {retracted:0}，命令 {run.Medic.Name} 去修理系統");
        }

        /// <summary>One second: the checks that need every second (a cut without a painkiller, retracting unprotected) and the log line.</summary>
        private static void OperateSecond(OpRun run, int sec)
        {
            var p = run.Patient;
            if (p.Removed || p.IsDead)
            {
                run.Died = true;
                return;
            }
            var h = p.CharacterHealth;
            var bedJob = Surgery.JobOf(p);
            var held = p.SelectedBy;
            bool near = Surgery.Kept(p, bedJob?.Station ?? run.Bed);
            bool stillWalking = near && !p.IsIncapacitated && held?.IsPlayer != true &&
                bedJob is { How: Surgery.How.Walk, Stage: Surgery.Stage.Moving };
            run.MovingAtBed = stillWalking ? run.MovingAtBed + 1 : 0;
            run.LongestMovingAtBed = Math.Max(run.LongestMovingAtBed, run.MovingAtBed);
            if (stillWalking || held != null || sec % 10 == 0)
            {
                Log($"operate bed t={sec}s down={p.IsIncapacitated} near={near} job={bedJob?.Stage} patient={Doing(p)} holder={held?.Name} doing={(held == null ? "" : Doing(held))} related={held != null && Surgery.AboutPatient(held, p)}");
            }
            var now = new Dictionary<(Identifier, LimbType), float>();
            foreach (var a in h.GetAllAfflictions().Where(a => a.Strength > 0f))
            {
                var key = (a.Identifier, a.Prefab.LimbSpecific ? Surgery.Normalise(h.GetAfflictionLimb(a)?.type ?? LimbType.None) : LimbType.None);
                now[key] = Math.Max(a.Strength, now.TryGetValue(key, out float had) ? had : 0f);
            }
            float L(string id, LimbType limb = LimbType.None) => now.TryGetValue((id.ToIdentifier(), limb), out float v) ? v : 0f;
            float analgesia = L("analgesia"), uncon = L("unconsciousness"), safe = L("safesurgery"), overdose = L("opiateoverdose"), shock = L("traumaticshock");
            bool numb = analgesia >= 1f || uncon >= 0.1f || run.LastAnalgesia >= 1f || run.LastUncon >= 0.1f;
            bool covered = safe > 0f || uncon >= 0.1f || run.LastSafe > 0f || run.LastUncon >= 0.1f;
            if (run.FirstNumb < 0 && analgesia >= 1f) { run.FirstNumb = sec; }
            var limbs = new[] { LimbType.Head, LimbType.Torso, LimbType.LeftArm, LimbType.RightArm, LimbType.LeftLeg, LimbType.RightLeg };
            int open = 0;
            foreach (var limb in limbs)
            {
                foreach (var state in OpStates)
                {
                    float was = run.Last.TryGetValue((state.ToIdentifier(), limb), out float w) ? w : 0f, is_ = L(state, limb);
                    if (is_ > 0.1f) { open++; }
                    if (was > 0.1f || is_ <= 0.1f) { continue; }
                    // A state that just appeared: a cut only when numb, retracting or drilling only when protected.
                    if (state == "surgeryincision")
                    {
                        run.EverOpened = true;
                        if (run.FirstCut < 0) { run.FirstCut = sec; }
                        if (!numb) { run.Violations++; Log($"operate 違規：{limb} 下刀時沒有止痛、也沒有昏迷", Color.Red); }
                    }
                    if ((state == "retractedskin" || state == "drilledbones") && !covered) { run.Violations++; Log($"operate 違規：{limb} {state} 時沒有 safesurgery、也沒有昏迷", Color.Red); }
                }
                foreach (var state in OpStates) { run.Last[(state.ToIdentifier(), limb)] = L(state, limb); }
            }
            run.OpenAtEnd = open;
            (run.LastAnalgesia, run.LastUncon, run.LastSafe) = (analgesia, uncon, safe);
            run.PeakShock = Math.Max(run.PeakShock, shock);
            run.PeakOverdose = Math.Max(run.PeakOverdose, overdose);
            run.PeakWash = Math.Max(run.PeakWash, L("caviclean", LimbType.Torso));
            if (run.Case == "cavity" && run.Saline < 0 && sec >= 3) { run.Saline = OpCount(run.Medic, "antibloodloss1"); }
            if (Surgery.LastOpNote(p) is string note) { run.Notes.Add(note); }
            var target = run.Limb == LimbType.Torso && !(AfflictionPrefab.Prefabs.TryGet(run.Target, out var tp) && tp.LimbSpecific) ? LimbType.None : run.Limb;
            if (run.OrderAt >= 0 && run.ClosedAfterOrder < 0 && open == 0) { run.ClosedAfterOrder = sec; }
            string states = string.Join(" ", limbs.Where(l => OpStates.Any(s => L(s, l) > 0.1f)).Select(l => $"{Surgery.LimbName(l)}[{string.Join("/", OpStates.Select(s => $"{L(s, l):0}"))}]"));
            var op = Surgery.OpOf(p);
            Log($"operate t={sec}s 切口/止血/撐開/鑽骨 {(states.Length > 0 ? states : "沒有")} {run.Target} {L(run.Target.Value, target):0} 休克 {shock:0} safesurgery {safe:0} 止痛 {analgesia:0} 昏迷 {uncon:0.0} 中毒 {overdose:0} " +
                $"失血 {L("bloodloss"):0} 內傷 {L("internaldamage", run.Limb):0}{(run.Case == "cavity" ? $" 清洗 {L("caviclean", LimbType.Torso):0} 食鹽水 {OpCount(run.Medic, "antibloodloss1")}" : "")}｜醫官 {Doing(run.Medic)}｜{(op == null ? "沒有手術" : $"手術：{op.Result ?? (op.Progress.Aborting != null ? "中止中：" + op.Progress.Aborting : "進行中")}")}");
        }

        /// <summary>How many of an item the medic carries (bags and what is inside other items too).</summary>
        private static int OpCount(Character m, string id) => m?.Inventory?.FindAllItems(i => i.Prefab.Identifier == id, recursive: true).Count ?? 0;

        private static void OperateVerdict(OpRun run)
        {
            pass = fail = 0;
            var p = run.Patient;
            string name = $"operate {run.Case}{(run.Variant.Length > 0 ? " " + run.Variant : "")}";
            var target = AfflictionPrefab.Prefabs.TryGet(run.Target, out var tp) && tp.LimbSpecific ? run.Limb : LimbType.None;
            float left = p.Removed ? 0f : p.CharacterHealth.GetAllAfflictions().Where(a => a.Identifier == run.Target &&
                (target == LimbType.None || Surgery.Normalise(p.CharacterHealth.GetAfflictionLimb(a)?.type ?? LimbType.None) == target)).Select(a => a.Strength).DefaultIfEmpty(0f).Max();
            Check($"{name}：病人活著", !run.Died && !p.IsDead);
            Check($"{name}：結束時沒有打開的部位（切口、止血鉗、撐開、鑽骨都沒了）", run.OpenAtEnd == 0, $"{run.OpenAtEnd} 個");
            Check($"{name}：沒有在沒止痛、沒昏迷時下刀，沒有在沒 safesurgery、沒昏迷時撐開或鑽骨", run.Violations == 0, $"{run.Violations} 次");
            if (run.Variant == "standby")
            {
                Check($"{name}：醫官先取得醫療待命", run.StandbyAt >= 0, $"待命 {run.StandbyAt}s");
                Check($"{name}：同一醫官從醫療待命接手一般手術，病人到床、下刀前已接單",
                    run.StandbyAt >= 0 && run.GrantedAt > run.StandbyAt && run.FirstCut >= run.GrantedAt,
                    $"待命 {run.StandbyAt}s、接手 {run.GrantedAt}s、下刀 {run.FirstCut}s");
            }
            switch (run.Variant)
            {
                case "nobed":
                case "lowskill":
                case "off":
                    Check($"{name}：沒有下刀", !run.EverOpened, run.FirstCut < 0 ? "沒有" : $"{run.FirstCut}s");
                    string expect = run.Variant == "nobed" ? "病床" : run.Variant == "lowskill" ? "醫療" : null;
                    if (expect != null) { Check($"{name}：寫出不開刀的原因（含「{expect}」）", run.Notes.Any(n => n.Contains(expect)), string.Join("／", run.Notes)); }
                    break;
                case "interrupt":
                    Check($"{name}：撐開後下了命令", run.OrderAt >= 0, run.OrderAt < 0 ? "沒撐開到 99" : $"{run.OrderAt}s");
                    Check($"{name}：命令後 20 秒內縫好才離開", run.ClosedAfterOrder >= 0 && run.ClosedAfterOrder - run.OrderAt <= 20, run.ClosedAfterOrder < 0 ? "沒有縫好" : $"{run.ClosedAfterOrder - run.OrderAt} 秒");
                    break;
                default:
                    Check($"{name}：已在床邊的清醒病人不會一直等著走到病床", run.LongestMovingAtBed < 3, $"{run.LongestMovingAtBed} 秒");
                    Check($"{name}：有下刀", run.EverOpened, run.FirstCut < 0 ? "沒有" : $"{run.FirstCut}s");
                    Check($"{name}：{run.Target} 好了（< {run.Done:0}）", left < run.Done, $"還有 {left:0}");
                    if (run.Case == "cavity")
                    {
                        int saline = OpCount(run.Medic, "antibloodloss1");
                        Check($"{name}：清洗做出來了（caviclean 出現過）、食鹽水用掉至少一袋", run.PeakWash >= 1f && run.Saline >= 0 && saline < run.Saline, $"caviclean 最高 {run.PeakWash:0}、食鹽水 {run.Saline} → {saline}");
                    }
                    if (run.Variant is "nopain" or "awake" or "standby")
                    {
                        Check($"{name}：先打止痛藥、止痛起來才下刀", run.FirstNumb >= 0 && run.FirstCut >= 0 && run.FirstNumb <= run.FirstCut, $"止痛 {run.FirstNumb}s、下刀 {run.FirstCut}s");
                        Check($"{name}：鴉片類中毒最高 ≤ 30", run.PeakOverdose <= 30f, $"{run.PeakOverdose:0}");
                    }
                    break;
            }
            string summary = $"下刀 {(run.FirstCut < 0 ? "沒有" : $"{run.FirstCut}s")}、{run.Target} 剩 {left:0}、休克最高 {run.PeakShock:0}、中毒最高 {run.PeakOverdose:0}、不開刀的原因：{(run.Notes.Count == 0 ? "沒有" : string.Join("／", run.Notes))}";
            Log($"情境 {name} 結果：{summary}｜{Surgery.Summary()}｜通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
        }
    }
}
