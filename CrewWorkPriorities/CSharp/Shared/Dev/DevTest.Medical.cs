using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Triage: how close the forecast comes to what really happens, and whom a medic treats first.</summary>
    internal static partial class DevTest
    {
        private static bool Medical(string name, string[] parts)
        {
            switch (name)
            {
                case "forecast": ForecastTest(parts); return true;
                case "triage": TriageTest(parts.Contains("off"), parts.Contains("swap")); return true;
                default: return false;
            }
        }

        private static void Hurt(Character c, string affliction, float strength, LimbType limb = LimbType.Torso)
        {
            var prefab = AfflictionPrefab.Prefabs[affliction.ToIdentifier()];
            c.CharacterHealth.ApplyAffliction(prefab.LimbSpecific ? c.AnimController.GetLimb(limb) : null, prefab.Instantiate(strength));
        }

        /// <summary>
        /// Its AI off, but still alive to the game: vanilla only counts a character as a bot while its AI is on, and
        /// switches anyone else off that is far from every player (no wounds get worse, nobody drowns).
        /// </summary>
        private static void Freeze(Character c)
        {
            c.AIController.Enabled = false;
            c.Params.DisableDistance = float.MaxValue;
            c.Enabled = true;
        }

        /// <summary>
        /// forecast: bots in a dry room of our sub, their AI off and nobody treating them, each hurt in another way. The
        /// forecast of the first seconds against when they really pass out and die ("again": it's asked every 10 s, too).
        /// </summary>
        private static void ForecastTest(string[] parts)
        {
            // Everyone, wherever they are: one left out came and treated them.
            foreach (var away in Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsDead)) { away.CharacterHealth.RemoveAllAfflictions(); }
            var bots = Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsDead).ToList();
            var room = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && h.WaterPercentage < 5f && h.OxygenPercentage > 80f && h.FireSources.Count == 0 && !h.IsWetRoom)
                .OrderByDescending(h => h.Rect.Width).FirstOrDefault();
            if (bots.Count < 5 || room == null) { Log($"要五個 bot 和一間乾的房間（{bots.Count}）", Color.Orange); return; }
            var cases = new (string Name, Action<Character> Wound)[]
            {
                ("出血 60", c => Hurt(c, "bleeding", 60f)),
                ("出血 25＋撕裂傷 50", c => { Hurt(c, "bleeding", 25f); Hurt(c, "lacerations", 50f); }),
                ("外傷到昏迷", c => { Hurt(c, "lacerations", 70f); Hurt(c, "gunshotwound", 60f, LimbType.Head); }),
                ("嗎啡中毒 60", c => Hurt(c, AfflictionPrefab.Prefabs.ContainsKey("morbusinepoisoning".ToIdentifier()) ? "morbusinepoisoning" : "opiateoverdose", 60f)),
                ("輕傷（撕裂傷 20）", c => Hurt(c, "lacerations", 20f)),
            };
            var patients = bots.Take(cases.Length).ToList();
            var enabled = new Dictionary<Character, bool>();
            foreach (var other in bots.Skip(cases.Length).Concat(patients))
            {
                // Everyone: nobody treats anyone.
                enabled[other] = other.AIController.Enabled;
                Freeze(other);
            }
            float floor = room.WorldRect.Y - room.WorldRect.Height + 100f;
            for (int i = 0; i < patients.Count; i++)
            {
                patients[i].CharacterHealth.RemoveAllAfflictions();
                patients[i].TeleportTo(new Vector2(room.WorldPosition.X + (i - 2) * 80f, floor));
            }
            After(6, "forecast start", () =>
            {
                // Landing can hurt: that's over now.
                foreach (var c in patients) { c.CharacterHealth.RemoveAllAfflictions(); }
                double start = Timing.TotalTime;
                var first = new Dictionary<Character, (double Faint, double Death, string Text)>();
                var faint = new Dictionary<Character, double>();
                var death = new Dictionary<Character, double>();
                for (int i = 0; i < patients.Count; i++) { cases[i].Wound(patients[i]); }
                Log($"情境 forecast：{room.DisplayName?.Value}，{string.Join("｜", patients.Select((c, i) => $"{c.Name} {cases[i].Name}"))}");
                After(3, "forecast first", () =>
                {
                    double t = Timing.TotalTime - start;
                    foreach (var c in patients)
                    {
                        var o = Triage.Of(c);
                        first[c] = (o.Unconscious + t, o.Death + t, Triage.Describe(c) ?? "穩定");
                    }
                    Log($"　　第 {t:0} 秒預測：" + string.Join("｜", patients.Select(c => $"{c.Name} 生命 {c.HealthPercentage:0}% {first[c].Text}")));
                });
                int seconds = 300;
                for (int s = 1; s <= seconds * 2; s++)
                {
                    int tick = s;
                    After(2 + s * 0.5, "forecast watch", () =>
                    {
                        double t = Timing.TotalTime - start;
                        // Normally from the bots' own ticks, and theirs are off.
                        Triage.Update();
                        // Bots that came in meanwhile (a server replaces the dead) don't treat anyone either.
                        foreach (var c in Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsDead && !enabled.ContainsKey(c)).ToList())
                        {
                            enabled[c] = true;
                            Freeze(c);
                            Log($"　　+{t:0} 秒：新來的 {c.Name} 也停用");
                        }
                        foreach (var c in patients)
                        {
                            if (!c.IsDead) { c.Enabled = true; }
                            if (!faint.ContainsKey(c) && (c.IsUnconscious || c.IsDead)) { faint[c] = t; }
                            if (!death.ContainsKey(c) && c.IsDead) { death[c] = t; }
                        }
                        if (tick % 40 == 0 && tick < seconds * 2)
                        {
                            Log($"　　+{t:0} 秒：" + string.Join("｜", patients.Where(c => !c.IsDead).Select(c =>
                                $"{c.Name} {c.Vitality:0}（{(Triage.Of(c).Unconscious is double u && !double.IsInfinity(u) && !c.IsUnconscious ? $"昏迷 {t + u:0}" : "")} {(double.IsInfinity(Triage.Of(c).Death) ? "" : $"死亡 {t + Triage.Of(c).Death:0}")}）")));
                        }
                        if (tick % 40 == 0 && tick <= 280)
                        {
                            Log($"　　　傷勢：" + string.Join("｜", patients.Where(c => !c.IsDead).Select(c => $"{c.Name} " +
                                string.Join("、", c.CharacterHealth.GetAllAfflictions().Where(a => a.Strength > 0.5f).Select(a => $"{a.Identifier} {a.Strength:0.0}（-{c.CharacterHealth.GetVitalityDecreaseWithVitalityMultipliers(a, a.Strength):0.0}）")))));
                        }
                        if (tick != seconds * 2) { return; }
                        string At(double v) => double.IsInfinity(v) ? "不會" : $"{v:0}";
                        for (int i = 0; i < patients.Count; i++)
                        {
                            var c = patients[i];
                            bool fainted = faint.TryGetValue(c, out double f), died = death.TryGetValue(c, out double d);
                            // Beyond the horizon "won't" is the right answer for anything later than it.
                            double horizon = Triage.Settings.Horizon + 3.0;
                            bool ok(double said, bool happened, double real) => double.IsInfinity(said) ? !happened || real > horizon - 5.0 : happened && Math.Abs(said - real) <= Math.Max(8.0, real * 0.15);
                            bool good = ok(first[c].Faint, fainted, f) && ok(first[c].Death, died, d);
                            Log($"情境 forecast 結果：{cases[i].Name}：昏迷 預測 {At(first[c].Faint)}、實際 {(fainted ? $"{f:0}" : "沒有")}；死亡 預測 {At(first[c].Death)}、實際 {(died ? $"{d:0}" : "沒有")} 秒 → {(good ? "準" : "不準")}", good ? Color.LightGreen : Color.Orange);
                        }
                        foreach (var pair in enabled.Where(p => !p.Key.Removed && !p.Key.IsDead))
                        {
                            pair.Key.CharacterHealth.RemoveAllAfflictions();
                            pair.Key.AIController.Enabled = pair.Value;
                        }
                        Log("情境 forecast 完成");
                    });
                }
            });
        }

        private static IEnumerable<AIObjectiveRescue> Rescues(Character medic)
        {
            var m = ((HumanAIController)medic.AIController).ObjectiveManager;
            return m.Objectives.Concat(m.CurrentOrders.Select(o => o.Objective)).Where(o => o != null)
                .SelectMany(o => o.GetSubObjectivesRecursive(includingSelf: true)).OfType<AIObjectiveRescue>().Distinct();
        }

        /// <summary>
        /// triage [off]: a medic with bandages and painkillers, two crewmates down. Vanilla scores both 0, the one next
        /// to it has much more time left than the other at the far end of the room: who is treated first, who lives?
        /// "off": the forecast off.
        /// </summary>
        private static void TriageTest(bool off, bool swap)
        {
            var bots = ManagedBots().Where(b => !b.IsIncapacitated && WorldState.IsCrewSub(b.Submarine)).OrderByDescending(b => b.IsMedic).ToList();
            var room = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && h.WaterPercentage < 5f && h.OxygenPercentage > 80f && h.FireSources.Count == 0 && !h.IsWetRoom)
                .OrderByDescending(h => h.Rect.Width).FirstOrDefault();
            if (bots.Count < 3 || room == null) { Log("要三個 bot 和一間乾的房間", Color.Orange); return; }
            var medic = bots[0];
            // In one room vanilla's tie goes by its list, not the distance: both ways round.
            var deep = bots[swap ? 2 : 1];
            var bleeding = bots[swap ? 1 : 2];
            Triage.Settings.Enabled = !off;
            var enabled = bots.ToDictionary(b => b, b => b.AIController.Enabled);
            foreach (var b in bots.Where(b => b != medic)) { Freeze(b); }
            float floor = room.WorldRect.Y - room.WorldRect.Height + 100f;
            foreach (var b in bots) { b.CharacterHealth.RemoveAllAfflictions(); }
            float wide = Math.Min(room.Rect.Width / 2f - 100f, 800f);
            medic.TeleportTo(new Vector2(room.WorldPosition.X - wide + 150f, floor));
            deep.TeleportTo(new Vector2(room.WorldPosition.X - wide, floor));
            bleeding.TeleportTo(new Vector2(room.WorldPosition.X + wide, floor));
            foreach (var other in bots.Skip(3)) { other.TeleportTo(room.WorldPosition + new Vector2(0f, 0f)); }
            foreach (var id in new[] { "antibleeding1", "antidama1" })
            {
                if (!Prefab(id, out var p)) { return; }
                for (int i = medic.Inventory.FindAllItems(x => x.Prefab == p, recursive: true).Count(); i < 4; i++) { Entity.Spawner.AddItemToSpawnQueue(p, medic.Inventory); }
            }
            After(2, "triage wounds", () =>
            {
                Hurt(deep, "lacerations", 70f);
                Hurt(deep, "gunshotwound", 45f);
                Hurt(bleeding, "lacerations", 70f);
                Hurt(bleeding, "gunshotwound", 55f, LimbType.Head);
                if (OrderPrefab.Prefabs.TryGet("rescue".ToIdentifier(), out OrderPrefab rescue))
                {
                    medic.SetOrder(new Order(rescue, null, null, null).WithOrderGiver(deep).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
                }
                Log($"情境 triage{(swap ? " swap" : "")}{(off ? "（對照：預測關閉）" : "")}：{medic.Name}{(medic.IsMedic ? "（醫師）" : "")}；旁邊 {deep.Name} 生命 {deep.Vitality:0}（原版分數 {AIObjectiveRescueAll.GetVitalityFactor(deep):0}，{Triage.Describe(deep) ?? "穩定"}），" +
                    $"{Vector2.Distance(medic.WorldPosition, bleeding.WorldPosition) / 100f:0} 公尺外 {bleeding.Name} 生命 {bleeding.Vitality:0}（原版分數 {AIObjectiveRescueAll.GetVitalityFactor(bleeding):0}，{Triage.Describe(bleeding) ?? "穩定"}）");
            });
            Character first = null;
            for (int s = 1; s <= 160; s++)
            {
                int tick = s;
                After(3 + s * 0.5, "triage watch", () =>
                {
                    foreach (var b in bots.Where(b => b != medic && !b.IsDead)) { b.Enabled = true; }
                    // Whoever it really gets to (the first pick is often changed on the way).
                    var target = medic.SelectedCharacter;
                    if (first == null && target != null && target != medic)
                    {
                        first = target;
                        Log($"情境 triage{(off ? "（對照）" : "")} +{tick * 0.5:0.#} 秒：先處理 {target.Name}（{(target == bleeding ? "時間較少的" : "比較近的")}）｜{deep.Name} {Triage.Describe(deep) ?? "穩定"}、{bleeding.Name} {Triage.Describe(bleeding) ?? "穩定"}",
                            target == bleeding ? Color.LightGreen : Color.Orange);
                    }
                    if (tick == 10) { Log($"　　優先度：" + string.Join("、", Rescues(medic).Select(r => $"{r.Target?.Name} {r.Priority:0.0}"))); }
                    if (tick != 160) { return; }
                    Log($"情境 triage 結果{(off ? "（對照）" : "")}{(swap ? "（swap）" : "")}：先處理 {(first == null ? "沒有人" : first == bleeding ? "時間較少的" : "比較近的")}｜時間較少的 {bleeding.Name}：{(bleeding.IsDead ? "死亡" : $"生命 {bleeding.Vitality:0}")}；比較近的 {deep.Name}：{(deep.IsDead ? "死亡" : $"生命 {deep.Vitality:0}")}", first == bleeding ? Color.LightGreen : Color.Orange);
                    Triage.Settings.Enabled = true;
                    medic.SetOrder(new Order(OrderPrefab.Dismissal, null), isNewOrder: true, speak: false);
                    foreach (var pair in enabled.Where(p => !p.Key.Removed && !p.Key.IsDead))
                    {
                        pair.Key.CharacterHealth.RemoveAllAfflictions();
                        pair.Key.AIController.Enabled = pair.Value;
                    }
                });
            }
        }
    }
}
