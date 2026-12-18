// contract 2.22.5 C0 (SPEC-2.22.5 §10.3); K2 checks. Called by LiveCheck's group "收尾" (DevTest.LiveCheck.cs, integrator).
// Smoke and edge checks on this round's real state, read-only, only failures print:
//   (a) every incident at Contained or later for over 2 s has had a checklist this round;
//   (b) every item of a live checklist has a status, and every Waived one a reason;
//   (c) no restored door was touched by a player within PlayerTouch.Window (10 s) before it was found open;
//   (d) every IncidentKind has a builder; the spec holds (rules 1-8);
//   (e) no checklist stayed Running while the ship was not quiet for over 5 s (Hold works);
//   and the recovery lines in every language shipped.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "收尾" (2.22.5, K2): recovery after every incident (§3).</summary>
    internal static partial class DevTest
    {
        /// <summary>An incident in its state for less than this is the next second's business (s).</summary>
        private const double RecoverySettle = 2.0;
        /// <summary>(e): the longest a checklist may stay Running while the ship is not quiet (s).</summary>
        private const double RecoveryUnquietMax = 5.0;
        /// <summary>The recovery lines' ids (§9; recovery.what.* by K2, written by the integrator).</summary>
        private static readonly string[] RecoveryLineIds =
        {
            "recovery.done", "recovery.door", "recovery.door.fire", "recovery.what.breach", "recovery.what.fire", "recovery.what.vessel", "recovery.what.join",
        };

        /// <summary>The group "收尾" (§10.3): the lines, the builders and the spec; with recovery on, (a), (b), (c) and (e).</summary>
        private static void RecoverySmoke()
        {
            RecoveryLines();
            var missing = new List<string>();
            foreach (IncidentKind kind in Enum.GetValues(typeof(IncidentKind)))
            {
                if (!RecoveryBook.Builders.TryGetValue(kind, out var b) || b == null) { missing.Add(kind.ToString()); }
            }
            Check("收尾 (d)：每種事故都有清單的建法", missing.Count == 0, string.Join("、", missing));
            string problem = MachineCatalog.Problem(RecoveryMachine.Spec(Fixes.RecoveryDeadline.Value));
            Check("收尾：狀態機規格成立", problem == null, problem ?? "");
            if (!Fixes.IncidentRecovery.On)
            {
                Check("收尾關閉：沒有清單", RecoveryBook.Live == 0, $"{RecoveryBook.Live} 張");
                return;
            }
            if (!Config.IsAuthority || Submarine.MainSub == null) { return; }
            RecoveryCovered(Timing.TotalTime);
            RecoveryItemsSane();
            var touched = new List<string>();
            foreach (var r in Recovery.Restores)
            {
                if (r.PlayerSince < PlayerTouch.Window) { touched.Add($"門#{r.Door}（玩家 {r.PlayerSince:0} 秒前碰過）"); }
            }
            Sweep("收尾 (c)：重開的門重開前 10 秒內沒有玩家碰過", touched, Recovery.Restores.Count, "扇");
            Check("收尾 (e)：船不安靜時收尾中不超過 5 秒", RecoveryBook.MaxUnquiet <= RecoveryUnquietMax, $"最長 {RecoveryBook.MaxUnquiet:0} 秒");
        }

        /// <summary>§9: the recovery lines exist in every language shipped, filled without a bracket left.</summary>
        private static void RecoveryLines()
        {
            var missing = new List<string>();
            foreach (string language in Lines.Shipped)
            {
                foreach (string id in RecoveryLineIds)
                {
                    string text = Lines.GetIn(language, id, "", ("what", "x"), ("room", "x"), ("door", "x"), ("sub", "x"));
                    if (!Lines.HasIn(id, language) || text.Contains('[')) { missing.Add($"{language}：{id}"); }
                }
            }
            Check("收尾台詞：完成、重開門和事故名稱在三種語言都有", missing.Count == 0, string.Join("、", missing));
        }

        /// <summary>(a): every incident at Contained, Recovered or Closed for over 2 s had a checklist this round.</summary>
        private static void RecoveryCovered(double now)
        {
            var wrong = new List<string>();
            var live = new List<(int Key, IncidentState State)>();
            int count = 0;
            foreach (IncidentKind kind in Enum.GetValues(typeof(IncidentKind)))
            {
                // 2.22.6 C0: a casualty is never a recovery incident (RecoveryBook.Lists.Kinds has no Casualty; its builder is empty).
                if (kind == IncidentKind.Casualty || !IncidentBook.Enabled(kind)) { continue; }
                live.Clear();
                IncidentBook.Of(kind, live);
                foreach (var (key, state) in live)
                {
                    if (state != IncidentState.Contained && state != IncidentState.Recovered && state != IncidentState.Closed) { continue; }
                    double entered = IncidentBook.Entered(kind, key);
                    if (double.IsNaN(entered) || now - entered < RecoverySettle) { continue; }
                    count++;
                    if (!RecoveryBook.Covers(kind, key)) { wrong.Add($"{kind} {key}（{state}）"); }
                }
            }
            Sweep("收尾 (a)：控制住的事故都有收尾清單", wrong, count, "件");
        }

        /// <summary>(b): every item of a live checklist has a known status, and a Waived one says why.</summary>
        private static void RecoveryItemsSane()
        {
            var wrong = new List<string>();
            var lists = new List<(IncidentKind Kind, int Key, RecoveryState State)>();
            var items = new List<ChecklistItem>();
            RecoveryBook.Of(lists);
            int count = 0;
            foreach (var (kind, key, _) in lists)
            {
                items.Clear();
                RecoveryBook.ItemsOf(kind, key, items);
                foreach (var it in items)
                {
                    count++;
                    if (!Enum.IsDefined(typeof(ItemStatus), it.Status)) { wrong.Add($"{kind} {key} {RecoveryItems.Words(it.Kind)}：狀態 {(int)it.Status}"); }
                    else if (it.Status == ItemStatus.Waived && string.IsNullOrEmpty(it.Why)) { wrong.Add($"{kind} {key} {RecoveryItems.Words(it.Kind)}#{it.Subject}：略過沒說原因"); }
                }
            }
            Sweep("收尾 (b)：清單項目都有狀態，略過的都有原因", wrong, count, "項");
        }
    }
}
