// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §4 acceptance): the cwp_board check group's entry point, registered in
// DevTest.LiveCheck.cs at C0. Owner after C0: K2, which fills it with checks that can fail (never a restatement of the code).
// 2.22.10.2 K2: read-only in a real round (only failures print): the kit the way Neurotrauma asks for one, urgentonly on the
// wants and the operations, the fetched item against the picked one, no eviction ping-pong, no cut left in an arrest nobody
// covers, and every stocked table slot naming a Medical prefab.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.10.2 K2: the 手術 group's supply checks.</summary>
    internal static partial class DevTest
    {
        /// <summary>The table slots read by the check (reused).</summary>
        private static readonly List<Identifier[]> checkSlots = new List<Identifier[]>();

        /// <summary>
        /// 手術 (SPEC K2, §4): NtBridge.KitCarried for every bot carrying medical.xml's kit (a mod kit that answers the same call
        /// only when loaded); urgentonly drops the non-urgent rows of a down patient's plan (the wants and the operations it cut);
        /// the fetched item is the picked one; makeroom stops a ping-pong (no operation of the round with two evictions, 2.23.1: also one over by now); a cut in an arrest is
        /// covered by CPR (cutinarrest); the operating tables' stocked slots name Medical prefabs (TablePrep.Stocked).
        /// </summary>
        private static void SurgerySupplySmoke()
        {
            VentilationDragCheck();
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null || !Capabilities.Has(Capability.Surgery)) { return; }
            double now = GameClock.Now;
            KitCheck(rules);
            UrgentCheck(now);
            string fetch = null, pong = null, arrest = null;
            foreach (var op in Surgery.OpList)
            {
                string who = $"{op.Hands?.Name ?? "?"} → {op.Patient.Name}";
                if (op.Mismatches > 0) { fetch ??= $"{who}：拿到的不是判斷的那一件 {op.Mismatches} 次"; }
                bool cutting = !op.Finished && op.Progress.Opened.Count > 0 && op.Progress.Aborting == null && !op.Progress.CloseOnly;
                if (cutting && Resuscitation.CardiacArrest(op.Patient) && Surgery.CprCover(op.Patient, op.Hands) == null &&
                    (double.IsNaN(op.CoverAt) || now - op.CoverAt > 5.0))
                {
                    arrest ??= $"{who}：心跳停止、沒有人做 CPR，還在開刀（最後有人做 CPR：{(double.IsNaN(op.CoverAt) ? "從來沒有" : $"{now - op.CoverAt:0} 秒前")}）";
                }
            }
            if (Fixes.CareMakeRoom.On && Surgery.WorstEvictions >= 2) { pong = $"這一局有一次手術，要用的器械被擠掉 {Surgery.WorstEvictions} 次"; }
            Check("手術 (h)：去拿的就是判斷的那一件（#編號一致）", fetch == null, fetch ?? "");
            Check("手術 (i)：makeroom 沒有來回擠掉要用的器械", pong == null, pong ?? "");
            Check("手術 (j)：心跳停止中開刀一定有人在做 CPR（cutinarrest）", arrest == null, arrest ?? "");
            TableSlotCheck();
        }

        /// <summary>
        /// The 12-31 rescue was still at the first waypoint after both 8 and 16 seconds (patient offset -0.8, -0.9 m).
        /// Replay that stationary grip aboard a moving boat. Compare a detour, a snagged patient and a new grip.
        /// </summary>
        private static void VentilationDragCheck()
        {
            var wedged = new Surgery.Job();
            var detour = new Surgery.Job();
            var snag = new Surgery.Job();
            var offset = new Vector2(-80f, -90f);
            var target = new Vector2(640f, 0f);
            bool stopped = false, interrupted = false, snagStopped = false, early = false;
            for (int second = 0; second <= 4; second++)
            {
                var ship = new Vector2(150f * second, 0f);
                var step = new Vector2(0f, 70f * second);
                stopped = wedged.DragStalled(second, ship + offset, ship, ship + target);
                interrupted |= detour.DragStalled(second, ship + offset + step, ship + step, ship + target);
                snagStopped = snag.DragStalled(second, ship + offset, ship + step, ship + target);
                if (second < 4 && (stopped || snagStopped)) { early = true; }
            }
            Check("通氣轉床：船在航行，病患仍卡著", !early && stopped && snagStopped && wedged.VentilationRetryAt == 12.0,
                "卡在第一個路點或只有救護者移動，應先留在現場處置八秒");
            wedged.ResetProgress();
            Check("通氣轉床：繞路與重新接手", !interrupted && !wedged.DragStalled(16.0, offset, Vector2.Zero, target),
                "繞路有進展，換人接手也不能沿用先前的停滯時間");
        }

        /// <summary>(f): a bot carrying medical.xml's kit is a kit carrier the way Neurotrauma asks (NtBridge.KitCarried).</summary>
        private static void KitCheck(MedicalKnowledge.SurgeryRulesRow rules)
        {
            if (rules.Kit.IsEmpty) { return; }
            string bad = null;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.Inventory == null) { continue; }
                bool carries = c.Inventory.FindItem(i => i.Prefab.Identifier == rules.Kit, recursive: true) != null;
                if (carries && !NtBridge.KitCarried(c)) { bad ??= $"{c.Name} 帶著 {rules.Kit}，NtBridge.KitCarried 卻說沒有（Neurotrauma 認不得這個手術包？）"; }
            }
            Check("手術 (f)：手術包照 Neurotrauma 的方式認得", bad == null, bad ?? "");
        }

        /// <summary>(g): with urgentonly on, a fresh want of a patient with a short life, and an operation it cut, have urgent rows only.</summary>
        private static void UrgentCheck(double now)
        {
            if (!Fixes.CareUrgentOnly.On) { return; }
            string bad = null;
            foreach (var w in Surgery.WantList)
            {
                if (now - w.At > Surgery.WantFresh || w.Plan == null || !w.Plan.Urgent || Surgery.ShortLife(w.Patient) == null) { continue; }
                if (Surgery.HasNonUrgent(w.Plan)) { bad ??= $"{w.Patient.Name}（{Surgery.ShortLife(w.Patient)}）的計畫還有不急的術式：{w.Plan.Names}"; }
            }
            foreach (var op in Surgery.OpList)
            {
                if (op.UrgentOnly && Surgery.HasNonUrgent(op.Plan)) { bad ??= $"{op.Patient.Name} 的手術拿掉了不急的術式，計畫裡卻還有：{op.Plan.Names}"; }
            }
            Check("手術 (g)：倒下或有期限時只做救命的術式（urgentonly）", bad == null, bad ?? "");
        }

        /// <summary>(k): every operating table's stocked slot names prefabs that exist and are Medical (never the welding fuel or the organ crate).</summary>
        private static void TableSlotCheck()
        {
            string bad = null;
            int tables = 0;
            foreach (var table in ItemScan.World)
            {
                if (table.Removed || table.GetComponent<ItemContainer>() == null || TablePrep.Stocked(table, checkSlots) == 0) { continue; }
                tables++;
                foreach (var ids in checkSlots)
                {
                    foreach (var id in ids)
                    {
                        if (!ItemPrefab.Prefabs.TryGet(id, out var prefab) || !prefab.Category.HasFlag(MapEntityCategory.Medical)) { bad ??= $"{table.Name} #{table.ID} 的格子放 {id}，不是醫療類的東西"; }
                    }
                }
            }
            if (tables > 0) { Check("手術 (k)：手術台只補醫療類的格子（照手術台自己的定義）", bad == null, bad ?? ""); }
        }
    }
}
