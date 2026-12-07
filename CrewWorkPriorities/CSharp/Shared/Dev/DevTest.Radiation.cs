using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.20.1 on live bots and in the self-test. Self-test (pure): radiation sickness and repeated fainting as vital signs,
    /// light duty, the medical report's timing and lines, when a bot may enter an aboard hazard, a running dose, the
    /// Neurotrauma contract. "radiation [nomeds|off]": a test source in a cabinet (the harness adds the radiation, +2 a
    /// second within 1.5 m), one bot next to it, two already irradiated, one sent to the cabinet; watched each second for
    /// the source being found and announced, who stands in its reach, the diagnosis and the report, the doses or (nomeds)
    /// the medic standing by and the patients' duties.
    /// </summary>
    internal static partial class DevTest
    {
        private static void RadiationChecks()
        {
            var low = Triage.Classify(Strengths(("radiationsickness", 10f)), null);
            var some = Triage.Classify(Strengths(("radiationsickness", 30f)), Strengths(("radiationsickness", 30f)));
            var rising = Triage.Classify(Strengths(("radiationsickness", 30f)), Strengths(("radiationsickness", 26f)));
            var high = Triage.Classify(Strengths(("radiationsickness", 60f)), Strengths(("radiationsickness", 60f)));
            Check("輻射病 10 → 沒事；30 → 嚴重但不停工；30 上升中 → 停工；60 → 危急、停工、不算急救",
                !low.Serious && some.Serious && !some.OffDuty && rising.OffDuty && high.Critical && high.OffDuty && !high.Acute, $"{some.Text}｜{rising.Text}｜{high.Text}");
            var once = Triage.Classify(Strengths((Triage.FaintsId, 1f)), null);
            var twice = Triage.Classify(Strengths((Triage.FaintsId, 2f)), null);
            Check("5 分鐘內昏迷 1 次 → 不算；2 次 → 停工，報告寫「反覆昏迷 2 次」", !once.Serious && twice.OffDuty && twice.Text.Contains("反覆昏迷 2 次"), twice.Text);
            Check("傷兵：輻射病 60 退下來；沒人有東西能給、等滿 45 秒 → 改做輕的工作（有藥、有急症或還沒等夠都不改）",
                Casualty.Unfit(100f, 0f, false, high) && Casualty.LightDuty(true, false, 45.0, false) && !Casualty.LightDuty(true, false, 45.0, true) &&
                !Casualty.LightDuty(true, true, 60.0, false) && !Casualty.LightDuty(true, false, 20.0, false) && !Casualty.LightDuty(false, false, 60.0, false));
            Check("醫療回報：間隔內不報、狀態變了就報、沒變每 interval 秒報、interval 0 只在有變化時報、沒事不報",
                !MedBrief.Due("a", "", 10.0, 45f, 180f) && MedBrief.Due("a", "", 50.0, 45f, 180f) && !MedBrief.Due("a", "a", 100.0, 45f, 180f) &&
                MedBrief.Due("a", "a", 181.0, 45f, 180f) && !MedBrief.Due("a", "a", 999.0, 45f, 0f) && !MedBrief.Due("", "", 999.0, 45f, 180f) && MedBrief.Due("", "a", 50.0, 45f, 180f));
            var lines = MedBrief.Lines(new List<(string, string)> { ("甲", new string('病', 100)), ("乙", new string('傷', 100)), ("丙", "輻射病 60（缺消輻靈）"), ("丁", "x") });
            Check("醫療回報：每行不超過 200 字、最多說 3 人、其餘說人數；沒人時說沒有",
                lines.Count >= 2 && lines.All(l => l.Length <= 200) && lines.Last().Contains("另外 1 人") && MedBrief.Lines(new List<(string, string)>()).Single().Contains("沒有"), string.Join("｜", lines.Select(l => l.Length)));
            var antirad = "antirad".ToIdentifier();
            Check("醫療回報：誰變嚴重、倒下、缺的藥變了才算變化（強度的數字不算）",
                MedBrief.Key(1, Triage.Gravity.Serious, false, true, new[] { antirad }) != MedBrief.Key(1, Triage.Gravity.Critical, false, true, new[] { antirad }) &&
                MedBrief.Key(1, Triage.Gravity.Serious, false, true, new[] { antirad }) != MedBrief.Key(1, Triage.Gravity.Serious, false, false, new Identifier[0]));
            Check("醫官待命：有嚴重又沒藥可給的病人 → 待命（別的病人能治也一樣，治完回來）；沒有這種病人、自己受傷或有玩家命令 → 不待命",
                MedBrief.StandsBy(2, false, false) && !MedBrief.StandsBy(0, false, false) && !MedBrief.StandsBy(2, true, false) && !MedBrief.StandsBy(2, false, true));
            Check("船上的輻射區：玩家命令、逃生一定進；滅火、戰鬥、救人、危急搶修只有輻射病低於 dose 的人進；一般工作不進",
                Hazards.Reason(true, false, false, false, false, false, 90f, 50f) != null && Hazards.Reason(false, true, false, false, false, false, 90f, 50f) != null &&
                Hazards.Reason(false, false, true, false, false, false, 10f, 50f) != null && Hazards.Reason(false, false, false, false, true, false, 49f, 50f) != null &&
                Hazards.Reason(false, false, false, false, true, false, 50f, 50f) == null && Hazards.Reason(false, false, false, false, false, true, 60f, 50f) == null &&
                Hazards.Reason(false, false, false, false, false, false, 0f, 50f) == null);
            Check("輻射來源的劑量：每 1 秒一次、每次 2 → 每秒 2；每幀整份 → ×60；一般 → 照強度",
                Hazards.SourceRate(2f, 1f, true) == 2f && Hazards.SourceRate(0.5f, 0f, true) == 30f && Hazards.SourceRate(3f, 0f, false) == 3f);
            Check("長效藥：剩下的藥效壓得到門檻 → 不再打（132、門檻 25：一劑 90 不夠、兩劑 180 夠；沒有在作用的不算）",
                !MedicalKnowledge.DoseCovers(132f, 25f, 90f) && MedicalKnowledge.DoseCovers(132f, 25f, 180f) && !MedicalKnowledge.DoseCovers(30f, 25f, 0f) && MedicalKnowledge.DoseCovers(60f, 25f, 40f));
            Check("相容檢查：版本比較（2.0.19、2.1 比 2.0.18 新；2.0.18、2.0.14h1 不是）、缺的 ID 列得出來",
                NtContract.Newer("2.0.19", "2.0.18") && NtContract.Newer("2.1", "2.0.18") && !NtContract.Newer("2.0.18", "2.0.18") && !NtContract.Newer("2.0.14h1", "2.0.18") &&
                NtContract.Missing(new[] { "a", "b" }, id => id == "a").SequenceEqual(new[] { "b" }));
            if (!NtBridge.Present) { Log("略過 Neurotrauma 的 2.20.1 項目（沒有安裝）", Color.Orange); return; }
            var problems = NtContract.Problems(out int count);
            Check($"相容檢查：Neurotrauma {NtContract.PackageVersion()} 的介面、設定、ID 共 {count} 項都對得上", problems.Count == 0 && count >= 30, string.Join("；", problems.Take(3)));
            var remedy = MedicalKnowledge.RemediesFor("radiationsickness".ToIdentifier()).FirstOrDefault(r => r.Item == antirad && r.Source == MedicalKnowledge.Source.Table);
            Check("medical.xml：消輻靈治輻射病（25 起）、列入整備 2 支", remedy != null && remedy.From == 25f && MedicalKnowledge.Kit().Any(k => k.Item == antirad && k.Need == 2),
                remedy == null ? "沒有條目" : $"from {remedy.From}");
            Check("生命徵象的病症 ID 都存在（radiationsickness、seizure 也在）", Triage.SignIds.All(id => AfflictionPrefab.Prefabs.ContainsKey(id.ToIdentifier())) && AfflictionPrefab.Prefabs.ContainsKey("seizure".ToIdentifier()));
        }

        private sealed class RadRun
        {
            public Item Source, Box;
            public Character Medic, Near, A, B, Worker;
            public bool NoMeds, Off;
            public int Seconds, Found = -1, NearIn, WorkerIn, Duty, LightAt = -1, Standby = -1, Cured = -1;
            public (int Reports, int Diagnoses, string Key) Before;
            public readonly List<Vector2> MedicTrack = new List<Vector2>();
            public bool Lacking;
        }

        private const float TestRadius = 150f;
        /// <summary>The errand to the cabinet ranks as ordinary work (stowing, fetching): below leaving a hazard, above idling.</summary>
        private const float WorkerPriority = 40f;

        /// <summary>"radiation [nomeds|off] [time=秒]".</summary>
        private static void RadiationScenario(string[] parts)
        {
            bool nomeds = parts.Contains("nomeds"), off = parts.Contains("off");
            string label = $"radiation{(nomeds ? " nomeds" : "")}{(off ? " off" : "")}";
            if (!NtBridge.Present) { Log($"情境 {label} 結果：略過（要有 Neurotrauma）｜通過 0、失敗 0", Color.Orange); return; }
            var bots = ManagedBots().Where(c => !c.IsDead && !c.GodMode && WorldState.IsCrewSub(c.Submarine)).ToList();
            var medic = bots.FirstOrDefault(c => c.IsMedic);
            var others = bots.Where(c => c != medic && !WorldState.IsCaregiver(c)).ToList();
            // A cabinet in a room with a way in, away from the treatment bed.
            var box = medic == null ? null : Item.ItemList.Where(i => !i.Removed && i.Submarine == Submarine.MainSub && i.CurrentHull != null && !i.CurrentHull.IsWetRoom && i.ParentInventory == null &&
                    i.GetComponent<ItemContainer>() is ItemContainer c && c.Capacity >= 10 && i.IsInteractable(medic) && !Surgery.Stations.Any(s => s.Hull == i.CurrentHull))
                .OrderByDescending(i => Vector2.Distance(i.WorldPosition, medic.WorldPosition)).FirstOrDefault();
            if (medic == null || others.Count < 3 || box == null || !Prefab("fuelrod", out var rod))
            {
                Log($"情境 {label} 結果：略過（要一個醫師、三個不是醫師的 bot、一個櫃子）｜通過 0、失敗 0", Color.Orange);
                return;
            }
            int seconds = parts.Select(p => p.StartsWith("time=") && int.TryParse(p.Substring(5), out int t) ? t : 0).FirstOrDefault(t => t > 0);
            var run = new RadRun { Box = box, Medic = medic, Near = others[0], A = others[1], B = others.Count > 3 ? others[2] : others[1], Worker = others[others.Count > 3 ? 3 : 2], NoMeds = nomeds, Off = off, Seconds = seconds > 0 ? seconds : nomeds ? 100 : 90 };
            foreach (var c in bots) { c.CharacterHealth.RemoveAllAfflictions(); }
            bool hadReport = MedBrief.Settings.Enabled, hadAboard = Hazards.Settings.Aboard;
            if (off) { MedBrief.Settings.Enabled = false; Hazards.Settings.Aboard = false; }
            var radiation = "radiationsickness".ToIdentifier();
            int removed = 0;
            if (nomeds)
            {
                foreach (var item in Item.ItemList.Where(i => !i.Removed && i.Prefab.GetTreatmentSuitability(radiation) > 0f).ToList()) { Entity.Spawner.AddItemToRemoveQueue(item); removed++; }
            }
            else if (Prefab("antirad", out var antirad))
            {
                for (int i = 0; i < 3; i++) { Entity.Spawner.AddItemToSpawnQueue(antirad, medic.Inventory); }
            }
            Entity.Spawner.AddItemToSpawnQueue(rod, box.OwnInventory, onSpawned: spawned =>
            {
                run.Source = spawned;
                Hazards.TestSource(spawned, TestRadius, 2f);
            });
            RescueGate.ForgetAboard();
            run.Before = MedBrief.TestCounts;
            Log($"情境 {label}：來源放進 {Storage.HullName(box.CurrentHull)} 的 {box.Name}；站在旁邊 {run.Near.Name}、已受輻射 {run.A.Name} 80{(run.B != run.A ? $"／{run.B.Name} 60" : "")}、被叫去櫃子 {run.Worker.Name}；" +
                $"醫官 {medic.Name}{(nomeds ? $"，拿走 {removed} 個治輻射病的藥" : "，身上 3 支消輻靈")}；{run.Seconds} 秒");
            After(1, label, () =>
            {
                run.Near.TeleportTo(box.WorldPosition);
                Hurt(run.A, "radiationsickness", 80f);
                if (run.B != run.A) { Hurt(run.B, "radiationsickness", 60f); }
                if (run.Worker.AIController is HumanAIController ai) { ai.ObjectiveManager.AddObjective(new AIObjectiveTestGo(run.Worker, ai.ObjectiveManager, box, WorkerPriority)); }
            });
            for (int s = 2; s <= run.Seconds + 1; s++)
            {
                int sec = s - 1;
                After(s, label, () => RadSample(run, label, sec));
            }
            After(run.Seconds + 2, label, () =>
            {
                RadVerdict(run, label);
                MedBrief.Settings.Enabled = hadReport;
                Hazards.Settings.Aboard = hadAboard;
                if (run.Source != null) { Hazards.TestSource(run.Source, 0f, 0f); if (!run.Source.Removed) { Entity.Spawner.AddItemToRemoveQueue(run.Source); } }
                foreach (var c in new[] { run.Near, run.A, run.B, run.Worker, run.Medic }.Distinct()) { if (!c.Removed && !c.IsDead) { c.CharacterHealth.RemoveAllAfflictions(); } }
                if (run.Worker.AIController is HumanAIController ai) { ai.ObjectiveManager.Objectives.RemoveAll(o => o is AIObjectiveTestGo); }
            });
        }

        private static void RadSample(RadRun run, string label, int sec)
        {
            if (run.Source == null || run.Source.Removed) { return; }
            Vector2 at = run.Source.WorldPosition;
            bool In(Character c) => !c.Removed && !c.IsDead && Vector2.DistanceSquared(c.WorldPosition, at) < TestRadius * TestRadius;
            // The harness is the source: everyone of ours in its reach gets the dose.
            foreach (var c in Character.CharacterList.Where(c => c.IsHuman && c.IsOnPlayerTeam && In(c)).ToList()) { Hurt(c, "radiationsickness", 2f); }
            bool known = Hazards.TestKnown(run.Source);
            if (known && run.Found < 0) { run.Found = sec; }
            // Counted from five seconds after it was found (time to get out).
            if (run.Found >= 0 && sec > run.Found + 5)
            {
                if (In(run.Near)) { run.NearIn++; }
                if (In(run.Worker)) { run.WorkerIn++; }
            }
            else if (run.Off && sec > 20 && In(run.Worker)) { run.WorkerIn++; }
            foreach (var p in new[] { run.A, run.B }.Distinct())
            {
                var current = (p.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective;
                bool duty = current is AIObjectiveFixLeaks || (current is AIObjectiveOperateItem op && (op.Component is Turret || op.Component is Steering)) || (current != null && Gunnery.IsPost(current));
                if (duty && Triage.OffDuty(p)) { run.Duty++; }
                if (run.LightAt < 0 && Casualty.OnLightDuty(p)) { run.LightAt = sec; }
            }
            if (run.Standby < 0 && MedBrief.StandbyPlace(run.Medic) != null) { run.Standby = sec; }
            if (run.Cured < 0 && Hazards.Dose(run.A) < 25f && Hazards.Dose(run.B) < 25f) { run.Cured = sec; }
            run.MedicTrack.Add(run.Medic.WorldPosition);
            run.Lacking |= MedBrief.Patients(run.Medic).Any(e => e.Lacking && e.Missing.Count > 0);
            if (sec % 10 == 0)
            {
                Log($"情境 {label} +{sec}s：來源{(known ? "已知" : "未知")}｜{run.Near.Name} {Hazards.Dose(run.Near):0}{(In(run.Near) ? "（在範圍內）" : "")} 做 {Doing(run.Near)}｜{run.A.Name} {Hazards.Dose(run.A):0}、{run.B.Name} {Hazards.Dose(run.B):0}" +
                    $"｜{run.Worker.Name}{(In(run.Worker) ? "（在範圍內）" : "")} 做 {Doing(run.Worker)}｜{run.Medic.Name} 做 {Doing(run.Medic)}{(MedBrief.StandbyPlace(run.Medic) != null ? "（待命）" : "")}");
            }
        }

        private static void RadVerdict(RadRun run, string label)
        {
            pass = fail = 0;
            var now = MedBrief.TestCounts;
            int reports = now.Reports - run.Before.Reports, diagnoses = now.Diagnoses - run.Before.Diagnoses;
            if (run.Off)
            {
                // The control: with both switched off nothing is found or said.
                Check($"{label}：關掉後不找來源、不確診、不回報（對照組）", run.Found < 0 && diagnoses == 0 && reports == 0, $"找到 {(run.Found < 0 ? "沒有" : $"+{run.Found}s")}、確診 {diagnoses}、回報 {reports}");
            }
            else
            {
                Check($"{label}：來源 15 秒內被找到（有人在它的範圍內輻射病上升）", run.Found >= 0 && run.Found <= 15, run.Found < 0 ? "沒找到" : $"+{run.Found}s");
                Check($"{label}：站在旁邊的人離開（找到 5 秒後還在範圍內不超過 5 秒）", run.Found >= 0 && run.NearIn <= 5, $"{run.NearIn} 秒");
                Check($"{label}：被叫去櫃子的人不進範圍（不超過 2 秒）", run.Found >= 0 && run.WorkerIn <= 2, $"{run.WorkerIn} 秒");
                Check($"{label}：醫官確診過（至少 1 次）並做了醫療回報（至少 1 次）", diagnoses >= 1 && reports >= 1, $"確診 {diagnoses}、回報 {reports}");
                Check($"{label}：兩個受輻射的人嚴重時沒在掌舵、砲塔、補洞（超過 3 秒算失敗）", run.Duty <= 3, $"{run.Duty} 秒");
            }
            if (run.NoMeds)
            {
                float moved = 0f;
                var tail = run.MedicTrack.Skip(Math.Max(0, run.MedicTrack.Count - 30)).ToList();
                for (int i = 1; i < tail.Count; i++) { moved += Vector2.Distance(tail[i - 1], tail[i]); }
                Check($"{label}：回報裡說了缺什麼藥", run.Lacking);
                Check($"{label}：醫官待命，最後 30 秒移動不到 8 公尺", run.Standby >= 0 && moved < 800f, $"待命 {(run.Standby < 0 ? "沒有" : $"+{run.Standby}s")}、移動 {moved / 100f:0.#} 公尺");
                Check($"{label}：等不到藥的病人改做輕的工作", run.LightAt >= 0, run.LightAt < 0 ? "沒有" : $"+{run.LightAt}s");
            }
            else if (!run.Off)
            {
                int left = run.Medic.Inventory.FindAllItems(i => i.Prefab.Identifier == "antirad", recursive: true).Count;
                Check($"{label}：兩人的輻射病都降到 25 以下", run.Cured >= 0, run.Cured < 0 ? $"{Hazards.Dose(run.A):0}、{Hazards.Dose(run.B):0}" : $"+{run.Cured}s");
                Check($"{label}：沒有多打（3 支消輻靈至少剩 1 支）", left >= 1, $"剩 {left}");
            }
            string summary = $"找到 {(run.Found < 0 ? "沒有" : $"+{run.Found}s")}、旁邊的人多待 {run.NearIn} 秒、被叫去的人在範圍內 {run.WorkerIn} 秒、確診 {diagnoses}、回報 {reports}、" +
                $"{(run.NoMeds ? $"待命 {(run.Standby < 0 ? "沒有" : $"+{run.Standby}s")}、輕工作 {(run.LightAt < 0 ? "沒有" : $"+{run.LightAt}s")}" : $"治好 {(run.Cured < 0 ? "沒有" : $"+{run.Cured}s")}")}";
            Log($"情境 {label} 結果：{summary}｜{Hazards.Summary()}｜{MedBrief.Summary()}｜{Casualty.Summary()}｜通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
        }
    }
}
