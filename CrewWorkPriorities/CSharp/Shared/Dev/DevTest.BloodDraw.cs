using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// "bloodbank": the medic really draws blood (Neurotrauma). Plain: the bank tops up its stock from the crew; every
    /// donor watched for fibrillation, the heart rate and anything given back. "emergency": a crewmate needs blood now
    /// (blood loss 65, not bleeding) and nothing aboard fits: a compatible crewmate gives and the patient gets it.
    /// "down": the same with the patient down the whole time (paralysed, as good as unconscious: the medic's first aid
    /// for them is then at 59.75, above the draw, unless it waits for the blood), checked like "emergency".
    /// "passenger": the same with every crewmate counted as having just given, and a healthy O- escort passenger nobody
    /// has tested: tested, announced ("緊急徵用"), drawn. "off": drawing switched off, the control (nothing drawn).
    /// </summary>
    internal static partial class DevTest
    {
        private static readonly string[] WatchedBlood = { "bloodloss", "bloodpressure", "increasedheartrate", "fibrillation", "afsaline", "afringerssolution" };

        private sealed class DonorWatch
        {
            public float Peak, LastLoss = -1f;
            public bool Fibrillated, GivenBack;
        }

        private static void BloodBankScenario(string[] parts)
        {
            if (!NtBridge.Present) { Log("情境 bloodbank：要有 Neurotrauma", Color.Orange); return; }
            bool down = parts.Contains("down"), emergency = down || parts.Contains("emergency"), viaPassenger = parts.Contains("passenger"), off = parts.Contains("off");
            int seconds = parts.Select(s => s.StartsWith("time=") && int.TryParse(s.Substring(5), out int v) ? v : 0).FirstOrDefault(v => v > 0);
            if (seconds <= 0) { seconds = emergency || viaPassenger ? 240 : 300; }
            var bots = ManagedBots().Where(c => !c.IsDead && c.CharacterHealth != null && !c.GodMode).ToList();
            var medic = bots.FirstOrDefault(c => c.IsMedic);
            if (medic?.Info?.Job == null || bots.Count < 3) { Log("情境 bloodbank：要一位醫師 bot 和至少兩個別的 bot", Color.Orange); return; }
            float hadSkill = medic.Info.Job.GetSkillLevel(MedicalSkillId);
            bool wasEnabled = BloodBank.Settings.Enabled;
            if (medic.GetSkillLevel(MedicalSkillId) < 40f) { medic.Info.SetSkillLevel(MedicalSkillId, 40f); }
            // What the crew knows only for this round; put back at the end.
            var rounds = bots.ToDictionary(c => c, BloodTypes.ForgetRound);
            foreach (var c in bots) { if (BloodTypes.ActualType(c) is string type) { BloodTypes.RestoreRound(c, (type, false)); } }
            if (Prefab("emptybloodpack", out var empty)) { for (int i = 0; i < 6; i++) { Entity.Spawner.AddItemToSpawnQueue(empty, medic.WorldPosition + new Vector2(-40f, 0f)); } }
            var scratch = new Dictionary<Affliction, float>();
            Character patient = null, passenger = null;
            var marked = new List<Character>();
            if (emergency || viaPassenger)
            {
                patient = bots.FirstOrDefault(c => c != medic && BloodTypes.Known(c) != null && !c.IsIncapacitated);
                if (patient == null) { Log("情境 bloodbank：沒有血型已知的病人人選", Color.Orange); return; }
                // Nothing aboard that fits them (this is a test sub: removed for good).
                string ptype = BloodTypes.Known(patient);
                var fitting = Item.ItemList.Where(i => !i.Removed && MedicalKnowledge.IsBloodPackItem(i.Prefab.Identifier) && BloodTypes.FitFor(i.Prefab.Identifier, ptype) > 0f).ToList();
                foreach (var i in fitting) { Entity.Spawner.AddEntityToRemoveQueue(i); }
                Afflict(patient, "bloodloss", 65f, scratch);
                Log($"情境 bloodbank：病人 {patient.Name}（{BloodTypes.Display(ptype)}）失血 65，移除船上能給他的血袋 {fitting.Count} 袋");
            }
            // Down the whole time: a paralysis on no limb at its maximum counts as down at once (the one with the fewest treatments).
            var paralysis = down ? AfflictionPrefab.Prefabs.Where(x => x.AfflictionType == AfflictionPrefab.ParalysisType && !x.LimbSpecific)
                .OrderBy(x => x.TreatmentSuitabilities.Count).FirstOrDefault() : null;
            if (down && paralysis == null) { Log("情境 bloodbank down：沒有全身性的麻痺病症，病人沒倒下", Color.Orange); }
            bool wasDown = false, finished = false;
            void KeepDown(bool on)
            {
                if (paralysis == null || patient == null || patient.Removed || patient.IsDead || (on && finished)) { return; }
                Afflict(patient, paralysis.Identifier.Value, on ? paralysis.MaxStrength : 0f, scratch);
                patient.CharacterHealth.CalculateVitality();
                wasDown |= on && patient.IsIncapacitated;
            }
            KeepDown(true);
            // While the medic gets blood for the patient, neither damage control nor the fire team takes it away (2.18.0 review).
            bool fetchSeen = false;
            string taken = null;
            for (int s = 1; s < seconds; s++)
            {
                After(s, "bloodbank fetch", () =>
                {
                    if (finished || medic.Removed || !BloodBank.FetchingFor(medic)) { return; }
                    fetchSeen = true;
                    if (taken == null && (Dispatch.CanTake(medic) || FireFighting.IsAssigned(medic))) { taken = Dispatch.CanTake(medic) ? "損管能派他工作" : "被派進滅火班"; }
                });
            }
            if (paralysis != null)
            {
                for (int s = 1; s < seconds; s++) { After(s, "bloodbank down", () => KeepDown(true)); }
                Log($"情境 bloodbank down：病人 {patient.Name} 一直倒著（{paralysis.Identifier}，倒下={patient.IsIncapacitated}）");
            }
            if (viaPassenger)
            {
                // Every crewmate counts as having just given: only the passenger is left.
                foreach (var c in bots.Where(c => c != patient && BloodBank.SinceDrawn(c) == null)) { BloodBank.SetDrawn(c, true); marked.Add(c); }
                var info = new CharacterInfo(CharacterPrefab.HumanSpeciesName, name: "測試乘客");
                passenger = Character.Create(info, medic.WorldPosition + new Vector2(80f, 0f), ToolBox.RandomSeed(8), hasAi: true);
                passenger.TeamID = CharacterTeamType.FriendlyNPC;
                passenger.IsEscorted = true;
                // O- (so it fits whoever the patient is), and no other type left from a roll at spawn.
                foreach (var a in passenger.CharacterHealth.GetAllAfflictions().Where(a => BloodTypes.IsBloodType(a.Identifier.Value)).ToList()) { a.Strength = 0f; }
                if (AfflictionPrefab.Prefabs.TryGet("o_negative".ToIdentifier(), out var oneg)) { Hurt(passenger, oneg.Identifier.Value, oneg.MaxStrength); }
                if (!Item.ItemList.Any(i => !i.Removed && i.Prefab.Identifier == BloodTypes.Analyser) && Prefab("bloodanalyzer", out var analyser))
                {
                    Entity.Spawner.AddItemToSpawnQueue(analyser, medic.WorldPosition + new Vector2(40f, 0f));
                }
                Log($"情境 bloodbank：乘客 {passenger.Name}（O-，沒人驗過）在醫師旁邊；其他船員都當成剛捐過血（{marked.Count} 人）");
            }
            BloodBank.Settings.Enabled = !off;
            BloodBank.DecideNow();
            if (Timing.TotalTime - WorldState.RoundStart < 60.0) { Log("注意：回合開始還不到 60 秒，血庫要等到 60 秒後才抽", Color.Orange); }
            Log($"情境 bloodbank{(down ? " down" : emergency ? " emergency" : viaPassenger ? " passenger" : "")}{(off ? " off（對照：不抽血）" : "")}：醫師 {medic.Name}（醫療 {medic.GetSkillLevel(MedicalSkillId):0}），" +
                $"看 {seconds} 秒｜{BloodBank.Summary()}");
            var watch = new Dictionary<Character, DonorWatch>();
            float patientLow = patient != null ? AfflictionLevel(patient, "bloodloss") : 0f;
            bool transfused = false;
            for (int s = 10; s <= seconds; s += 10)
            {
                int sec = s;
                After(sec, "bloodbank watch", () =>
                {
                    foreach (var c in Character.CharacterList.Where(c => BloodBank.SinceDrawn(c) is double ago && ago < sec + 5 && !marked.Contains(c)))
                    {
                        if (!watch.TryGetValue(c, out var w)) { watch[c] = w = new DonorWatch(); }
                        float loss = AfflictionLevel(c, "bloodloss");
                        w.Peak = Math.Max(w.Peak, AfflictionLevel(c, "increasedheartrate"));
                        w.Fibrillated |= AfflictionLevel(c, "fibrillation") > 0f;
                        // Blood loss comes back about 1 every 10 s: much faster, or a fluid's marker, is something given back.
                        w.GivenBack |= (w.LastLoss >= 0f && w.LastLoss - loss > 8f) || AfflictionLevel(c, "afsaline") > 0f || AfflictionLevel(c, "afringerssolution") > 0f;
                        w.LastLoss = loss;
                    }
                    if (patient != null && !patient.Removed)
                    {
                        float loss = AfflictionLevel(patient, "bloodloss");
                        transfused |= patientLow - loss > 15f;
                        patientLow = Math.Min(patientLow, loss);
                    }
                    Log($"情境 bloodbank +{sec}s：{BloodBank.Doing}｜{medic.Name} 做 {Doing(medic)}｜捐血者：" +
                        $"{(watch.Count == 0 ? "還沒有" : string.Join("、", watch.Keys.Select(c => $"{c.Name} {string.Join(" ", WatchedBlood.Select(id => $"{id} {AfflictionLevel(c, id):0}"))}")))}" +
                        $"{(patient != null ? $"｜病人 {patient.Name} 失血 {AfflictionLevel(patient, "bloodloss"):0}{(transfused ? "（輸過血）" : "")}" : "")}");
                    if (sec + 10 <= seconds) { return; }
                    finished = true;
                    KeepDown(false);
                    Log($"情境 bloodbank 結束：{BloodBank.Summary()}");
                    pass = fail = 0;
                    if (paralysis != null) { Check($"病人 {patient.Name} 測試時一直倒著（測的是倒下的情況：醫官的急救要等血）", wasDown); }
                    if (off) { Check("off：沒有抽任何人", watch.Count == 0, string.Join("、", watch.Keys.Select(c => c.Name))); }
                    else { Check("有人捐了血", watch.Count > 0); }
                    foreach (var (c, w) in watch)
                    {
                        Check($"{c.Name}：沒有心室顫動、心搏過速最高 {w.Peak:0}（要 < 30）", !w.Fibrillated && w.Peak < 30f);
                        Check($"{c.Name}：沒有被輸回去或補液", !w.GivenBack);
                    }
                    if (patient != null && !off) { Check($"病人 {patient.Name} 輸到了血（失血降了 15 以上）", transfused); }
                    if (fetchSeen) { Check($"{medic.Name} 替病人取血時，損管和滅火班都不派他", taken == null, taken ?? ""); }
                    else if (patient != null && !off) { Log("略過「取血時不被派工」：沒看到醫官在替病人取血", Color.Orange); }
                    if (passenger != null && !off) { Check($"乘客 {passenger.Name}：驗了血型、捐了血", BloodTypes.Known(passenger) != null && BloodBank.SinceDrawn(passenger) != null); }
                    BloodBank.Settings.Enabled = wasEnabled;
                    if (!medic.Removed) { medic.Info.SetSkillLevel(MedicalSkillId, hadSkill); }
                    foreach (var c in marked) { BloodBank.SetDrawn(c, false); }
                    foreach (var (c, was) in rounds) { if (!c.Removed) { BloodTypes.RestoreRound(c, was); } }
                    if (passenger != null && !passenger.Removed)
                    {
                        BloodTypes.ForgetRound(passenger);
                        Entity.Spawner.AddEntityToRemoveQueue(passenger);
                    }
                    Log($"bloodbank：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
                });
            }
        }

        private static float AfflictionLevel(Character c, string id) =>
            c?.CharacterHealth?.GetAllAfflictions().Where(a => a.Identifier == id).Select(a => a.Strength).DefaultIfEmpty(0f).Max() ?? 0f;
    }
}
