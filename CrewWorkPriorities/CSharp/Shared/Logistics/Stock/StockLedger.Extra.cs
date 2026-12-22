// 2.22.7 K1 (SPEC-2.22.7 §3.1 table rows Battery, Medicine, Blood, Storage, TurretAmmo): the rows that are not StockTargets'
// targets. Medicine and blood are report only (MedicalCrafting and the blood bank stay their owners and their targets,
// unchanged: the rows read MedicalKnowledge.Kit and BloodBank.Targets as they are); the battery only announces (2.22.8's power
// owner acts; A33 → A-7.9: 50 % of the charge); the storage zones are K2's Storage.RoomRows; the turrets K4's AmmoStock reports.
// 2.22.10.2 K5 (SPEC-2.22.10.2 §2 K5.1, <StockFixes surgical>): the surgical consumables only non-urgent operations use
// (SurgicalStock.Reports: implants) are report-only material rows here, counted as the medic counts (CountAboard), advised.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The ledger's rows that come from other owners' numbers.</summary>
    internal static partial class StockLedger
    {
        /// <summary>The battery's target share of its capacity (A33 → A-7.9: report only until 2.22.8).</summary>
        internal const float BatteryShare = 0.5f;
        /// <summary>The O- reserve row's variant (BloodTypes' type word).</summary>
        private const string ONegative = "o_negative";
        /// <summary>The blood bank's total row's variant.</summary>
        private const string BloodTotal = "total";
        /// <summary>Scratch: the storage zones' levels (Storage.RoomRows).</summary>
        private static readonly List<StockLevel> roomLevels = new List<StockLevel>();
        /// <summary>Scratch: the turrets no longer reported.</summary>
        private static readonly List<int> staleTurrets = new List<int>();

        /// <summary>The slow rows (every 30 s): the medic's kit, the blood bank, the storage zones (&lt;StockFixes storage&gt;).</summary>
        private static void CountSlow(bool port, float trip, double now)
        {
            CountMedicine(port, trip, now);
            CountBlood(now);
            if (Fixes.StockSurgical.On) { CountSurgical(now); }
            if (Fixes.StockStorage.On) { CountStorage(now); }
        }

        /// <summary>
        /// One report-only row per medical kit item (MedicalKnowledge.Kit: its need, counted as the medic counts, CountAboard);
        /// MedicalCrafting crafts toward it as in 2.22.6, the ledger only advises what nothing aboard makes.
        /// </summary>
        private static void CountMedicine(bool port, float trip, double now)
        {
            foreach (var k in MedicalKnowledge.Kit())
            {
                if (k.Need <= 0) { continue; }
                var row = RowFor(new StockId(StockKind.Medicine, 0, k.Item.Value));
                row.Side = HomeSide.Sub;
                row.Label = k.Name;
                row.Unit = "個";
                row.Life = false;
                row.ReportOnly = true;
                row.Persist = true;
                row.WriteStock = true;
                row.Remedies = StockRules.Remedies(StockKind.Medicine, HomeSide.Sub);
                row.Have = MedicalKnowledge.CountAboard(k.Item);
                row.Capacity = float.PositiveInfinity;
                row.Base = k.Need;
                row.Extra = 0f;
                Arithmetic(row, port, trip, true);
                row.LivesPerUnit = Weights.Default.ReserveLivesOther;
                row.Value = HomeValue.OfStock(HomeTask.Stock, StockKind.Medicine, (int)row.Have, row.Want);
                Finish(row, 1f, now);
            }
        }

        /// <summary>
        /// 2.22.10.2 K5: one report-only material row per surgical consumable only non-urgent operations use (SurgicalStock.Reports:
        /// the implants, 1 each), counted aboard as the medic counts (MedicalKnowledge.CountAboard); its only remedy is advice
        /// (Possible: no move or craft for a row without a target). A configured target of the item counts it instead.
        /// </summary>
        private static void CountSurgical(double now)
        {
            var list = SurgicalStock.Reports;
            for (int i = 0; i < list.Count; i++)
            {
                var (item, label, want) = list[i];
                var id = new StockId(StockKind.Material, 0, item);
                if (byId.TryGetValue(id, out var have) && have.Count != null) { continue; }
                var row = RowFor(id);
                row.Side = HomeSide.Sub;
                row.Label = label;
                row.Unit = "個";
                row.Life = false;
                row.ReportOnly = true;
                row.Persist = false;
                row.WriteStock = true;
                row.Remedies = StockRules.Remedies(StockKind.Material, HomeSide.Sub);
                row.Have = MedicalKnowledge.CountAboard(item.ToIdentifier());
                row.Capacity = float.PositiveInfinity;
                row.Base = want;
                row.Extra = 0f;
                Arithmetic(row, true, 0f, false);
                row.LivesPerUnit = Weights.Default.ReserveLivesOther;
                row.Value = HomeValue.OfStock(HomeTask.Stock, StockKind.Material, (int)row.Have, row.Want);
                Finish(row, 1f, now);
            }
        }

        /// <summary>A report-only surgical row (2.22.10.2 K5): a material row with no target behind it.</summary>
        internal static bool SurgicalReport(Row row) => row != null && row.Count == null && row.Id.Kind == StockKind.Material;

        /// <summary>
        /// The blood bank's two numbers as report-only rows (with blood types, Neurotrauma or the capability, and drawing on):
        /// the clean packs against its target T and the O- packs against its reserve R (BloodBank.Targets, unchanged).
        /// </summary>
        private static void CountBlood(double now)
        {
            if (!MedicalKnowledge.HasBloodTypes || !BloodBank.Draws) { return; }
            var plan = BloodBank.Targets();
            var stock = BloodBank.Count();
            BloodRow(BloodTotal, "血袋", stock.Total, plan.T, now);
            BloodRow(ONegative, "O- 血袋（保留）", stock.Of(ONegative), plan.R, now);
        }

        /// <summary>One blood row (Announce: the blood bank draws and its checklist line says what is short).</summary>
        private static void BloodRow(string variant, string label, int have, int want, double now)
        {
            if (want <= 0) { return; }
            var row = RowFor(new StockId(StockKind.Blood, 0, variant));
            row.Side = HomeSide.Sub;
            row.Label = label;
            row.Unit = "袋";
            row.ReportOnly = true;
            row.Persist = false;
            row.WriteStock = true;
            row.Remedies = StockRules.Remedies(StockKind.Blood, HomeSide.Sub);
            row.Have = have;
            row.Capacity = float.PositiveInfinity;
            row.Base = want;
            row.Extra = 0f;
            Arithmetic(row, true, 0f, false);
            row.LivesPerUnit = Weights.Default.ReserveLivesOther;
            row.Value = HomeValue.OfStock(HomeTask.Stock, StockKind.Blood, have, row.Want);
            Finish(row, 1f, now);
        }

        /// <summary>
        /// The storage zones (K2's Storage.RoomRows, A-7.10): free slots against Weights.StorageFreeShare of all of them; a zone
        /// under it is a gap whose remedies are the surplus to the station, the decon bin, the sale pile, advice.
        /// </summary>
        private static void CountStorage(double now)
        {
            roomLevels.Clear();
            Storage.RoomRows(roomLevels);
            foreach (var level in roomLevels)
            {
                if (float.IsInfinity(level.Capacity) || level.Capacity <= 0f) { continue; }
                var row = RowFor(level.Id);
                row.Side = HomeSide.Sub;
                row.Label = string.IsNullOrEmpty(level.Id.Variant) ? "收納空間" : $"收納空間（{level.Id.Variant}）";
                row.Unit = "格";
                row.ReportOnly = false;
                row.Persist = false;
                row.WriteStock = true;
                row.Remedies = StockRules.Remedies(StockKind.Storage, HomeSide.Sub);
                row.Have = level.Amount;
                row.Capacity = level.Capacity;
                row.Base = (float)Math.Ceiling(Weights.Default.StorageFreeShare * level.Capacity);
                row.Extra = 0f;
                Arithmetic(row, true, 0f, false);
                row.LivesPerUnit = 0f;
                row.Value = 0f;
                Finish(row, 1f, now);
            }
            roomLevels.Clear();
        }

        /// <summary>
        /// The batteries' row (A-7.9): the charge DamageControl wrote last second against half its capacity; Announce only (2.22.8
        /// acts). The level stays DamageControl's (one writer); the ledger writes the target.
        /// </summary>
        private static void CountBattery(double now)
        {
            var id = new StockId(StockKind.Battery);
            if (!ShipLedger.TryStock(id, out var level) || float.IsInfinity(level.Capacity) || level.Capacity <= 0f) { return; }
            var row = RowFor(id);
            row.Side = HomeSide.Sub;
            row.Label = "電池電量";
            row.Unit = "電";
            row.ReportOnly = false;
            row.Persist = false;
            row.WriteStock = false;
            row.Remedies = StockRules.Remedies(StockKind.Battery, HomeSide.Sub);
            row.Have = level.Amount;
            row.Capacity = level.Capacity;
            row.Base = BatteryShare * level.Capacity;
            row.Extra = 0f;
            Arithmetic(row, true, 0f, false);
            row.Missing = row.Have < row.Base ? 1 : 0;
            row.LivesPerUnit = 0f;
            row.Value = 0f;
            Finish(row, 1f, now);
        }

        /// <summary>
        /// The turret rows AmmoStock reported within 30 s (B13: loaded + the spare boxes against loaded + AmmoStock's spare); a
        /// turret gone or not reported is dropped.
        /// </summary>
        private static void CountTurrets(bool port, float trip, double now)
        {
            staleTurrets.Clear();
            foreach (var pair in turrets)
            {
                var (turret, have, want, at) = pair.Value;
                if (turret == null || turret.Removed || now - at > TurretKeep || want <= 0)
                {
                    staleTurrets.Add(pair.Key);
                    continue;
                }
                var row = RowFor(new StockId(StockKind.TurretAmmo, turret.ID));
                row.Side = HomeSide.Sub;
                row.Label = $"{turret.Name} 砲彈";
                row.Unit = "發";
                row.ReportOnly = false;
                row.Persist = false;
                row.WriteStock = true;
                row.Remedies = StockRules.Remedies(StockKind.TurretAmmo, HomeSide.Sub);
                row.Have = have;
                row.Capacity = float.PositiveInfinity;
                row.Base = want;
                row.Extra = 0f;
                Arithmetic(row, port, trip, false);
                row.LivesPerUnit = Weights.Default.ReserveLivesOther;
                row.Value = HomeValue.OfStock(HomeTask.Stock, StockKind.TurretAmmo, have, row.Want);
                Finish(row, 1f, now);
            }
            foreach (int id in staleTurrets) { turrets.Remove(id); }
            staleTurrets.Clear();
        }
    }
}
