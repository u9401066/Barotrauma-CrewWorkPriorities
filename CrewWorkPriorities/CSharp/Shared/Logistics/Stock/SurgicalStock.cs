// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §2 K5.1, K5.3): the surgical consumables' rows in the stock ledger. Signature frozen at
// C0; owner after C0: K5, which builds the rows under <StockFixes surgical> (sutures, the tables' gas and filter through
// TablePrep.Stocked, drainage, needles, implants) and feeds the crisis crafting under <CareFixes surgerycraft>. K2's table prep
// asks Covers before it says "nothing aboard" for a slot (K5's row then names the remedy).
// 2.22.10.2 K5 (supply audit 2026-12-22: surgical consumables were tracked nowhere): the rows come from the data, never from
// item names in code. The closing item is medical.xml's <SurgeryRules close> (Neurotrauma: suture), one fabricator batch of it
// (its own recipe's amount: 16; 16 when it has no recipe); per stocked slot of the operating tables on our subs one unit per
// table (TablePrep.Stocked, K2's slot reader: the analgesic tank, the dialyzer or tox filter); every used-up item an
// <Operation>'s <Do> step uses that <SurgeryRules lock> keeps for operations and isn't a kit tool or the closing item: 2 of
// it when an urgent operation uses it (drainage), else 1 as a report-only row (osteosynthesis implants, the spinal implant).
// The needle is a <Treat> remedy without surgery, so it is in the medical kit (MedicalKnowledge.Kit) and the kit's row and
// MedicalCrafting keep it ("needles per the medical kit"); no second row. Appended to the targets (StockTargets.Settings.
// WithExtra), never replacing one; a configured target with the same key wins. Remedies are the material kind's: move (and,
// docked at home, draw), craft, advise; the report-only rows only advise (StockLedger.CountSurgical).
// Ref R170: Neurotrauma (Workshop 3744761298) SurgicalEquipment.xml / OtherEquipment.xml (suture recipe amount, the table's consumables; facts only).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The surgical stock rows (2.22.10.2 C0 contract, K5 fills).</summary>
    internal static class SurgicalStock
    {
        /// <summary>The closing item's target when it has no fabricator recipe (SPEC K5.1: one batch, 16).</summary>
        private const int CloseFallback = 16;
        /// <summary>Units kept of a consumable an urgent operation uses (SPEC K5.1: drainage 2).</summary>
        private const int UrgentKeep = 2;
        /// <summary>Units reported for a consumable only non-urgent operations use (SPEC K5.1: implants 1, report only).</summary>
        private const int ReportKeep = 1;
        /// <summary>The rows are looked at again at most this often (s): tables and medical.xml change rarely.</summary>
        private const double RefreshEvery = 30.0;

        /// <summary>The rows appended to the targets now (empty: off, no surgery rules, or none).</summary>
        private static readonly List<StockTarget> rows = new List<StockTarget>();
        /// <summary>The report-only rows now: the item, its label, how many are wanted.</summary>
        private static readonly List<(string Item, string Label, int Want)> reports = new List<(string, string, int)>();
        /// <summary>Scratch: the rows of this look (compared with <see cref="rows"/>; copied in when they differ).</summary>
        private static readonly List<StockTarget> fresh = new List<StockTarget>();
        /// <summary>Scratch: the report rows of this look.</summary>
        private static readonly List<(string Item, string Label, int Want)> freshReports = new List<(string, string, int)>();
        /// <summary>Scratch: one table's stocked slots (TablePrep.Stocked).</summary>
        private static readonly List<Identifier[]> slots = new List<Identifier[]>();
        /// <summary>Scratch: per slot (its first fit) the fits and the tables that have it, in the order first seen.</summary>
        private static readonly List<(Identifier[] Fits, int Tables)> slotRows = new List<(Identifier[], int)>();
        /// <summary>Scratch: per used-up operation item, whether an urgent operation uses it, in medical.xml's order.</summary>
        private static readonly List<(Identifier Item, bool Urgent)> opItems = new List<(Identifier, bool)>();
        /// <summary>The configured target list the rows were last applied to, and the list in force that made.</summary>
        private static List<StockTarget> appliedTo, applied;
        /// <summary>Game seconds of the next look (Cadence).</summary>
        private static double next;

        /// <summary>The rows appended to the targets now (the self-check).</summary>
        internal static IReadOnlyList<StockTarget> Rows => rows;

        /// <summary>The report-only rows now (StockLedger.CountSurgical).</summary>
        internal static IReadOnlyList<(string Item, string Label, int Want)> Reports => reports;

        /// <summary>
        /// A surgical stock row covers this table slot or item (any of <paramref name="fits"/>): its shortage is the ledger's
        /// (moved, drawn, crafted or advised there), so the table prep only notes it. Only with &lt;CareFixes surgerycraft&gt; and
        /// &lt;StockFixes surgical&gt; on (off: the table prep says "nothing aboard" as in 2.22.10.1).
        /// </summary>
        internal static bool Covers(IReadOnlyList<Identifier> fits)
        {
            if (fits == null || !Fixes.CareSurgeryCraft.On || !Fixes.StockSurgical.On) { return false; }
            for (int i = 0; i < fits.Count; i++)
            {
                if (Holds(fits[i])) { return true; }
            }
            return false;
        }

        /// <summary>A row (stock or report) counts <paramref name="id"/>: its variant or one of its other names.</summary>
        private static bool Holds(Identifier id)
        {
            if (id.IsEmpty) { return false; }
            foreach (var t in rows)
            {
                if (id == t.Variant) { return true; }
                foreach (string also in t.Also) { if (id == also) { return true; } }
            }
            foreach (var r in reports) { if (id == r.Item) { return true; } }
            return false;
        }

        /// <summary>
        /// At the start of every stock count (StockTargets.CountRows): with the switch off the rows go at once; otherwise at most
        /// every 30 s (and at once after a settings load) the rows are looked for again, and the targets in force change only
        /// when they differ. One "[CWP 庫存]" line says the new rows.
        /// </summary>
        internal static void Refresh(double now)
        {
            countedOn = Fixes.StockSurgical.On;
            if (!Fixes.StockSurgical.On || MedicalKnowledge.SurgeryRules == null)
            {
                if (rows.Count > 0 || reports.Count > 0)
                {
                    rows.Clear();
                    reports.Clear();
                    Apply();
                    Journal.Note("庫存", "手術耗材列拿掉了（<StockFixes surgical> 關，或沒有手術規則）");
                }
                return;
            }
            bool reloaded = !ReferenceEquals(appliedTo, StockTargets.Settings.Configured) || !ReferenceEquals(applied, StockTargets.Settings.Targets);
            if (!Cadence.Due(ref next, now, RefreshEvery) && !reloaded) { return; }
            Look(MedicalKnowledge.SurgeryRules);
            if (!reloaded && Same()) { return; }
            bool changed = !Same();
            rows.Clear();
            rows.AddRange(fresh);
            reports.Clear();
            reports.AddRange(freshReports);
            Apply();
            if (changed) { Journal.Note("庫存", Words()); }
        }

        /// <summary>
        /// 2.22.10.2 review (correctness-8): the switch as the last stock count saw it; a switch turned off since (a settings reload)
        /// leaves its rows until the next count, so the self-check waits for that count before calling them wrong.
        /// </summary>
        private static bool countedOn = true;

        /// <summary>The targets in force become the configured ones plus <see cref="rows"/> (StockTargets.Settings.WithExtra).</summary>
        private static void Apply()
        {
            StockTargets.Settings.WithExtra(rows);
            appliedTo = StockTargets.Settings.Configured;
            applied = StockTargets.Settings.Targets;
        }

        /// <summary>This look's rows into <see cref="fresh"/> and <see cref="freshReports"/>: the closing item, the table slots, the operations' consumables.</summary>
        private static void Look(MedicalKnowledge.SurgeryRulesRow rules)
        {
            fresh.Clear();
            freshReports.Clear();
            if (ItemPrefab.Prefabs.TryGet(rules.Close, out var close) && !ItemBans.Banned(close))
            {
                fresh.Add(new StockTarget(StockKind.Material, rules.Close.Value, HomeSide.Sub, TargetScale.Fixed, 0f, BatchOf(close), true, true, close.Name.Value));
            }
            TableSlots();
            foreach (var (fits, tables) in slotRows)
            {
                string make = "";
                foreach (var fit in fits) { if (make.Length == 0 && ItemPrefab.Prefabs.ContainsKey(fit)) { make = fit.Value; } }
                var also = new string[fits.Length - 1];
                for (int i = 1; i < fits.Length; i++) { also[i - 1] = fits[i].Value; }
                fresh.Add(new StockTarget(StockKind.Material, fits[0].Value, HomeSide.Sub, TargetScale.Fixed, 0f, tables, make.Length > 0, false,
                    $"{NameOf(fits[0])}（手術台）", make, also));
            }
            OperationItems(rules);
            foreach (var (item, urgent) in opItems)
            {
                if (urgent) { fresh.Add(new StockTarget(StockKind.Material, item.Value, HomeSide.Sub, TargetScale.Fixed, 0f, UrgentKeep, true, true, NameOf(item))); }
                else { freshReports.Add((item.Value, NameOf(item), ReportKeep)); }
            }
        }

        /// <summary>One fabricator batch of the item (its first plain recipe's amount), else <see cref="CloseFallback"/>.</summary>
        private static int BatchOf(ItemPrefab prefab)
        {
            foreach (var recipe in prefab.FabricationRecipes.Values)
            {
                if (recipe.RequiredMoney <= 0 && !recipe.HideForNonTraitors) { return Math.Max(1, recipe.Amount); }
            }
            return CloseFallback;
        }

        /// <summary>
        /// The operating tables' stocked slots on our subs (TablePrep.Stocked over the fixed containers; a table is one), each
        /// slot by its first fit with how many tables have it, into <see cref="slotRows"/>.
        /// </summary>
        private static void TableSlots()
        {
            slotRows.Clear();
            var list = ItemScan.Of(ScanBucket.FixedContainer);
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || TablePrep.Stocked(item, slots) == 0) { continue; }
                foreach (var fits in slots)
                {
                    if (fits == null || fits.Length == 0) { continue; }
                    int at = -1;
                    for (int k = 0; k < slotRows.Count; k++) { if (slotRows[k].Fits[0] == fits[0]) { at = k; break; } }
                    if (at < 0) { slotRows.Add((fits, 1)); } else { slotRows[at] = (slotRows[at].Fits, slotRows[at].Tables + 1); }
                }
            }
            slots.Clear();
        }

        /// <summary>
        /// The used-up items the operations' &lt;Do&gt; steps use that &lt;SurgeryRules lock&gt; keeps for operations (not the kit, a kit
        /// tool or the closing item, nothing a bot never operates with, nothing reusable, nothing banned), into
        /// <see cref="opItems"/> with whether an urgent operation uses it.
        /// </summary>
        private static void OperationItems(MedicalKnowledge.SurgeryRulesRow rules)
        {
            opItems.Clear();
            foreach (var op in MedicalKnowledge.Operations)
            {
                foreach (var step in op.Steps)
                {
                    var id = step.Item;
                    if (id.IsEmpty || id == rules.Kit || id == rules.Close || rules.KitTools.Contains(id) || !rules.Lock.Contains(id)) { continue; }
                    if (MedicalKnowledge.NeverOperate(id) || !ItemPrefab.Prefabs.ContainsKey(id) || ItemBans.Banned(id) || MedicalKnowledge.IsReusable(id)) { continue; }
                    int at = -1;
                    for (int k = 0; k < opItems.Count; k++) { if (opItems[k].Item == id) { at = k; break; } }
                    if (at < 0) { opItems.Add((id, op.Urgent)); } else if (op.Urgent) { opItems[at] = (id, true); }
                }
            }
        }

        /// <summary>This look found the rows in force (same keys, counts and craft flags, same report rows).</summary>
        private static bool Same()
        {
            if (fresh.Count != rows.Count || freshReports.Count != reports.Count) { return false; }
            for (int i = 0; i < fresh.Count; i++)
            {
                var a = fresh[i];
                var b = rows[i];
                if (a.Key != b.Key || a.Extra != b.Extra || a.Craft != b.Craft || a.Also.Length != b.Also.Length) { return false; }
            }
            for (int i = 0; i < freshReports.Count; i++)
            {
                if (freshReports[i] != reports[i]) { return false; }
            }
            return true;
        }

        /// <summary>An item's or tag's name for the lines (the first prefab with the tag; else the word itself).</summary>
        private static string NameOf(Identifier id)
        {
            if (ItemPrefab.Prefabs.TryGet(id, out var prefab)) { return prefab.Name.Value; }
            foreach (var p in ItemPrefab.Prefabs) { if (p.Tags.Contains(id)) { return p.Name.Value; } }
            return id.Value;
        }

        /// <summary>
        /// The rows in words: 「手術耗材列：縫線 16、麻醉氣瓶（手術台）1、…；只報告：骨內固定 1；照醫療包：針 2」 (the kit's own count
        /// of each &lt;SurgeryRules lock&gt; item that is in the medical kit).
        /// </summary>
        private static string Words()
        {
            var sb = new StringBuilder("手術耗材列：");
            for (int i = 0; i < rows.Count; i++) { sb.Append(i == 0 ? "" : "、").Append(rows[i].Label).Append(' ').Append(rows[i].Extra); }
            if (rows.Count == 0) { sb.Append("沒有"); }
            for (int i = 0; i < reports.Count; i++) { sb.Append(i == 0 ? "；只報告：" : "、").Append(reports[i].Label).Append(' ').Append(reports[i].Want); }
            var rules = MedicalKnowledge.SurgeryRules;
            bool first = true;
            foreach (var k in MedicalKnowledge.Kit())
            {
                if (rules == null || !rules.Lock.Contains(k.Item)) { continue; }
                sb.Append(first ? "；照醫療包：" : "、").Append(k.Name).Append(' ').Append(k.Need);
                first = false;
            }
            return sb.ToString();
        }

        /// <summary>
        /// The self-check 物流's surgical part (only what is wrong, into <paramref name="problems"/>): off means 2.22.10.1 (no
        /// ledger row counts a material target the settings don't list), and on with surgery rules the ledger counts the
        /// closing item (read back through the ledger's own row, not this module's list).
        /// </summary>
        internal static void SelfCheck(List<string> problems)
        {
            if (problems == null || !StockLedger.On || double.IsNaN(StockLedger.CountedAt)) { return; }
            var configured = StockTargets.Settings.Configured;
            foreach (var row in StockLedger.All)
            {
                if (row.Count == null || row.Count.Target.Kind != StockKind.Material || Fixes.StockSurgical.On || countedOn) { continue; }
                string key = row.Count.Target.Key;
                // 2.23.0 K3: the household's own rows (the cleaning's sprayer) aren't surgical.
                if (StockTargets.Settings.House.FindIndex(c => c.Key == key) >= 0) { continue; }
                if (configured.FindIndex(c => c.Key == key) < 0) { problems.Add($"手術耗材列關著，庫存帳還在數 {row.Label}（關掉要等於 2.22.10.1）"); }
            }
            var rules = MedicalKnowledge.SurgeryRules;
            if (!Fixes.StockSurgical.On || !countedOn || rules == null || !ItemPrefab.Prefabs.ContainsKey(rules.Close) || ItemBans.Banned(rules.Close)) { return; }
            if (StockLedger.Of(new StockId(StockKind.Material, 0, rules.Close.Value)) == null)
            {
                problems.Add($"手術耗材列開著，庫存帳沒有 {NameOf(rules.Close)} 的列");
            }
        }

        /// <summary>Round start: the rows are looked for again at the first count (the targets in force stay until then).</summary>
        internal static void Reset()
        {
            next = 0;
            countedOn = true;
        }
    }
}
