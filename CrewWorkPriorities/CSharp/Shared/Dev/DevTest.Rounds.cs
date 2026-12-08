using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// "rounds [noscanner] [time=秒]": the ward round (Rounds, 2.20.5). The interval counts as over and nobody as visited,
    /// so the caregiver starts a round as soon as it is free; the bot farthest from it gets liver damage 40 (Neurotrauma:
    /// hidden, shown by a scanner, below the serious strength, so nothing else would name it). Default: the medic is given
    /// a charged scanner when it has none; "noscanner": its scanners are taken away. To pass: a round starts and ends
    /// within the time, someone was seen, with a scanner the patient counts as examined and was diagnosed, and without one
    /// the closing line says it was only a look. The last line is "情境 rounds … 結果：…｜通過 N、失敗 M".
    /// </summary>
    internal static partial class DevTest
    {
        private static void RoundsScenario(string[] parts)
        {
            bool noScanner = parts.Contains("noscanner");
            string label = noScanner ? "rounds noscanner" : "rounds";
            int limit = parts.Select(p => p.StartsWith("time=") && int.TryParse(p.Substring(5), out int t) ? t : 0).FirstOrDefault(t => t > 0);
            if (limit <= 0) { limit = 180; }
            var medic = ManagedBots().Where(c => WorldState.IsCaregiver(c) && !c.IsIncapacitated).OrderByDescending(c => c.IsMedic).FirstOrDefault();
            if (medic?.Inventory == null) { Log($"情境 {label} 結果：略過（要一個醫官或代理醫官）｜通過 0、失敗 0", Color.Orange); return; }
            var crew = Character.CharacterList.Where(c => c != medic && c.IsHuman && !c.IsDead && c.IsOnPlayerTeam && WorldState.IsAboard(c, Submarine.MainSub)).ToList();
            var patient = crew.Where(c => c.IsBot).OrderByDescending(c => Vector2.DistanceSquared(c.WorldPosition, medic.WorldPosition)).FirstOrDefault();
            if (patient == null) { Log($"情境 {label} 結果：略過（船上要有另一個 bot）｜通過 0、失敗 0", Color.Orange); return; }
            if (noScanner)
            {
                foreach (var own in medic.Inventory.FindAllItems(HealthScanner.IsScanner, recursive: true)) { Entity.Spawner.AddItemToRemoveQueue(own); }
            }
            else if (!HealthScanner.Usable(medic) && ItemPrefab.Prefabs.FirstOrDefault(p => HealthScanner.IsScanner(p)) is ItemPrefab scannerPrefab)
            {
                var cell = ItemPrefab.Prefabs.FirstOrDefault(p => p.Identifier == "batterycell") ?? ItemPrefab.Prefabs.FirstOrDefault(p => p.Tags.Contains("mobilebattery".ToIdentifier()));
                Entity.Spawner.AddItemToSpawnQueue(scannerPrefab, medic.Inventory, onSpawned: s =>
                {
                    if (HealthScanner.NeedsBattery(s) && HealthScanner.Battery(s) == null && cell != null) { Entity.Spawner.AddItemToSpawnQueue(cell, s.OwnInventory); }
                });
            }
            var touched = new Dictionary<Affliction, float>();
            bool hidden = NtBridge.Present && Afflict(patient, "liverdamage", 40f, touched) != null;
            var before = Rounds.TestState;
            int diagnosesBefore = MedBrief.TestCounts.Diagnoses;
            Rounds.TestRestart();
            Log($"情境 {label}：醫官 {medic.Name}，船上要看 {crew.Count} 人，{patient.Name}{(hidden ? " 肝損傷 40（隱藏，掃描器才看得到）" : "（沒有 Neurotrauma：不加病症）")}，{limit} 秒內看結果");
            double endedAt = -1;
            for (int s = 5; s <= limit; s += 5)
            {
                int sec = s;
                After(s, label, () =>
                {
                    var state = Rounds.TestState;
                    if (endedAt < 0 && state.Rounds > before.Rounds && state.Medic == null) { endedAt = sec; }
                    if (sec % 10 == 0)
                    {
                        Log($"情境 {label} +{sec}s：{(state.Medic != null ? $"{state.Medic.Name} 巡房中 → {state.Target?.Name ?? "無"}，還有 {state.Left} 人" : state.Rounds > before.Rounds ? "巡完了" : "還沒開始")}" +
                            $"{(state.Busy != null ? $"（{state.Busy}）" : "")}｜看了 {state.Visits - before.Visits} 人次、有狀況 {state.Found - before.Found}｜醫官做 {Doing(medic)}｜掃描器 {(HealthScanner.Usable(medic) ? "能用" : "沒有")}");
                    }
                });
            }
            After(limit + 1, label, () =>
            {
                pass = fail = 0;
                var state = Rounds.TestState;
                Check($"{label}：{limit} 秒內開始了一輪巡房", state.Rounds > before.Rounds, state.Busy ?? "");
                Check($"{label}：這一輪巡完了（不會一直巡不完）", endedAt >= 0, endedAt >= 0 ? $"+{endedAt:0}s" : $"還有 {state.Left} 人");
                Check($"{label}：看到人了，而且一個人只看一次", state.Visits - before.Visits >= 1 && state.Visits - before.Visits <= crew.Count, $"看了 {state.Visits - before.Visits}／{crew.Count}｜{state.LastClosing}");
                if (hidden && !noScanner)
                {
                    Check($"{label}：有掃描器 → {patient.Name} 算檢查過（病床、開刀、回報看得到隱藏的傷）", Surgery.Examined(patient));
                    Check($"{label}：{patient.Name} 的肝損傷被說出來（確診）", MedBrief.TestDiagnosed(patient) && MedBrief.TestCounts.Diagnoses > diagnosesBefore && state.Found > before.Found,
                        MedicalKnowledge.Brief(patient, medic) ?? "沒有可說的");
                }
                if (noScanner)
                {
                    Check($"{label}：沒有掃描器 → 照樣巡，紀錄寫明只看外表", state.LastClosing?.Contains("沒有能用的健康掃描器") == true, state.LastClosing ?? "沒有紀錄");
                }
                Restore(touched, patient);
                Log($"情境 {label} 結果：{(endedAt < 0 ? "沒巡完" : $"+{endedAt:0}s 巡完")}｜{Rounds.Summary()}｜通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
            });
        }
    }
}
