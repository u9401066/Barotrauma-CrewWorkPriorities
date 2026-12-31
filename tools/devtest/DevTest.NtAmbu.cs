using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Observe the patient's oxygen, NT update marker and attempts to ventilate during ntcare arrestsuit.</summary>
    internal static partial class DevTest
    {
        /// <summary>ntcare arrestsuit bagtest. Test the real item component with disposable supplies in one frame.</summary>
        private static void NtBagTest(Character medic, Character patient)
        {
            var spawner = Entity.Spawner;
            if (spawner == null || !Prefab("bvm", out var bag) || !Prefab("oxygentank", out var tank) ||
                !Prefab("oxygenitetank", out var rich))
            {
                Log("NT-BAG DONE pass=0 fail=1，需要 NT 甦醒球、氧氣瓶與氧化石瓶");
                return;
            }
            var items = new Dictionary<ItemPrefab, Item>();
            bool closed = false;
            foreach (var prefab in new[] { bag, tank, rich })
            {
                spawner.AddItemToSpawnQueue(prefab, medic.Position, medic.Submarine, onSpawned: item =>
                {
                    if (closed) { spawner.AddEntityToRemoveQueue(item); }
                    else { items[prefab] = item; }
                });
            }
            After(1.0, "NT-BAG", () =>
            {
                closed = true;
                int passed = pass, failed = fail;
                try
                {
                    if (items.Count != 3 || patient.Removed || patient.IsDead || medic.Removed || medic.IsDead)
                    {
                        Check("測試物資及醫病雙方都在", false, $"物資 {items.Count}/3");
                        return;
                    }
                    TestBagInserts(medic, patient, items[bag], items[tank], items[rich]);
                }
                catch (Exception e) { Check("NT 甦醒球例外", false, e.ToString()); }
                finally
                {
                    foreach (var item in items.Values) { if (!item.Removed) { spawner.AddEntityToRemoveQueue(item); } }
                    Log($"NT-BAG DONE pass={pass - passed} fail={fail - failed}");
                }
            });
        }

        /// <summary>Observe immediate effects only. Natural recovery and AI selection are tested by the timed scenario.</summary>
        private static void TestBagInserts(Character medic, Character p, Item bag, Item standard, Item rich)
        {
            var touched = new Dictionary<Affliction, float>();
            var pump = bag.GetComponent<MeleeWeapon>();
            var torso = p.AnimController.GetLimb(LimbType.Torso);
            float original = p.Oxygen;
            try
            {
                var arrest = Afflict(p, "respiratoryarrest", 100f, touched);
                if (arrest == null || pump == null || bag.OwnInventory?.GetItemAt(0) != null)
                {
                    Check("病人呼吸停止、甦醒球尚未裝瓶", false);
                    return;
                }
                p.Oxygen = 40f;
                var deliverable = Resuscitation.DeliveryMatch(new[] { bag.Prefab.Identifier });
                Check("不派人送空的甦醒球", !deliverable(bag));
                int reports = Speech.MedicReports();
                bool needsTank = !pump.HasRequiredContainedItems(medic, false, null);
                bag.ApplyTreatment(medic, p, torso);
                Check("空袋不得喊已供氧", Speech.MedicReports() == reports);
                Check("空袋缺少氣瓶，不能供氧或解除呼吸停止", needsTank && p.Oxygen == 40f && arrest.Strength > 0f,
                    $"氧氣 {p.Oxygen:0.0}、呼吸停止 {arrest.Strength:0.0}");

                bag.Condition = 100f;
                p.Oxygen = 40f;
                if (!bag.OwnInventory.TryPutItem(standard, medic)) { Check("裝入普通氧氣瓶", false); return; }
                Check("可以送普通氧氣瓶的甦醒球", deliverable(bag));
                var pressure = standard.Condition;
                standard.Condition = 0f;
                Check("不派人送氣瓶耗盡的甦醒球", !deliverable(bag));
                standard.Condition = pressure;
                bag.ApplyTreatment(medic, p, torso);
                Check("供氧後由這位醫護回報一次", Speech.MedicReports() == reports + 1 && Speech.AirReport(medic, p));
                Check("普通氧氣瓶能供氧，呼吸停止仍在", p.Oxygen > 40f && arrest.Strength > 0f,
                    $"氧氣 {p.Oxygen:0.0}、呼吸停止 {arrest.Strength:0.0}");

                standard.Drop(medic);
                bag.Condition = 100f;
                p.Oxygen = 40f;
                if (!bag.OwnInventory.TryPutItem(rich, medic)) { Check("裝入氧化石瓶", false); return; }
                Check("可以送氧化石瓶的甦醒球", deliverable(bag));
                bag.ApplyTreatment(medic, p, torso);
                Check("同一人立即連續供氧不洗頻", Speech.MedicReports() == reports + 1);
                Check("氧化石瓶能供氧並解除呼吸停止", p.Oxygen > 40f && arrest.Strength <= 0.5f,
                    $"氧氣 {p.Oxygen:0.0}、呼吸停止 {arrest.Strength:0.0}");
            }
            finally
            {
                p.Oxygen = original;
                Restore(touched, p);
            }
        }

        /// <summary>Read the gas in the rescuer's bag on the next sample. Never infer success from the prefix alone.</summary>
        private sealed class NtAirway
        {
            private float minOxygen = float.PositiveInfinity, oxygen, hypoxemia, marker;
            private bool refreshed, changed, cleared;
            private float initialHypoxemia = float.NaN;
            private readonly HashSet<DoseLog.Entry> seen = new HashSet<DoseLog.Entry>();
            private int attempts, empty, standard, oxygenite, other, unknown;

            internal string Status => $"｜氧氣 {oxygen:0.0}、缺氧血症 {hypoxemia:0.0}、luabotomy {marker:0.0}｜{Bags()}";

            internal void Sample(Character patient, double start)
            {
                oxygen = patient.Oxygen;
                minOxygen = Math.Min(minOxygen, oxygen);
                hypoxemia = MedicalKnowledge.Strongest(patient, "hypoxemia".ToIdentifier());
                // NT's high-priority update sets luabotomy back to 0.1. Its XML alone only raises it, up to 15.
                float previous = marker;
                marker = MedicalKnowledge.Strongest(patient, "luabotomy".ToIdentifier());
                refreshed |= marker > 0f && marker < previous;
                if (float.IsNaN(initialHypoxemia)) { initialHypoxemia = hypoxemia; }
                changed |= Math.Abs(hypoxemia - initialHypoxemia) > 0.1f;
                cleared |= MedicalKnowledge.Strongest(patient, "respiratoryarrest".ToIdentifier()) <= 0.5f;
                foreach (var entry in DoseLog.Attempts(patient, start, "bvm"))
                {
                    if (!seen.Add(entry)) { continue; }
                    attempts++;
                    var bags = entry.Bot?.Inventory?.FindAllItems(i => i.Prefab.Identifier == entry.Item, recursive: true);
                    if (bags == null || bags.Count != 1) { unknown++; continue; }
                    var tank = bags[0].OwnInventory?.GetItemAt(0);
                    if (tank == null) { empty++; }
                    else if (tank.Condition <= 0f) { other++; }
                    else if (tank.Prefab.Identifier == "oxygentank") { standard++; }
                    else if (tank.Prefab.Identifier == "oxygenitetank") { oxygenite++; }
                    else { other++; }
                }
            }

            private string Bags() =>
                $"甦醒球嘗試 {attempts} 次（取樣時空袋 {empty}、普通氧氣 {standard}、氧化石 {oxygenite}、其他或耗盡 {other}、無法確認 {unknown}）";

            internal string Report(string label)
            {
                Check($"{label}：觀察到 NT 重設 luabotomy，病況更新有執行", refreshed, $"末值 {marker:0.0}");
                return $"{Bags()}、最低氧氣 {minOxygen:0.0}、末次氧氣 {oxygen:0.0}、缺氧血症有變化 {changed}、呼吸停止曾解除 {cleared}";
            }
        }
    }

    /// <summary>Count what speech actually delivered or queued during the same game frame, before any other speaker runs.</summary>
    internal static partial class Speech
    {
        internal static double DiagnosisStamp(Character bot, Character patient) =>
            botUntil.TryGetValue((bot, $"cwpdiag{patient.ID}".ToIdentifier()), out double at) ? at : double.NegativeInfinity;

        internal static int MedicReports() => topicSaid[(int)Topic.Medic] + queue.FindAll(l => l.Topic == Topic.Medic).Count;
        internal static bool AirReport(Character bot, Character patient) =>
            botUntil.ContainsKey((bot, $"cwpcare{bot.ID}:{patient.ID}:air".ToIdentifier()));
    }

    /// <summary>A doctor's actual exam of this exact patient, recorded during the scenario.</summary>
    internal static partial class MedBrief
    {
        internal static bool ExaminedSince(Character patient, double start) =>
            diagnosed.TryGetValue(patient, out var exam) && exam.At >= start;
    }

    /// <summary>The dev harness alone reads the dose ring for one patient and item since the start of the scenario.</summary>
    internal static partial class DoseLog
    {
        internal static IEnumerable<Entry> Attempts(Character patient, double start, string item)
        {
            for (int i = count; i > 0; i--)
            {
                var e = ring[(next - i + Kept) % Kept];
                if (e?.Patient == patient && e.At >= start && e.Item == item) { yield return e; }
            }
        }
    }
}
