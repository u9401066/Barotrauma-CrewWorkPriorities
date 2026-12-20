// 2.22.9 K1 (SPEC-2.22.9 §3.1, §10.2, §10.3 舊路徑 (a), D1, D-9.7). What the round handed to vanilla: each isolated kind with
// its reason (a guarded fault's strikes or the actuator's misses), the round line "交給原版：<kind> n 次（原因）" (only when
// something was isolated), the RESULT count and the self-check that every isolation was said and no isolated kind still
// reads on. Board layer: names no feature. Allocates only when a kind is isolated or a check fails.
using Barotrauma;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The round's isolations (2.22.9 K1): the record, the round line and the self-check.</summary>
    internal static partial class WorkBoard
    {
        /// <summary>Each kind isolated this round, with why (the first reason) and the game time, in the order it happened.</summary>
        private static readonly List<(WorkKind Kind, string Why, double At)> isolations = new List<(WorkKind, string, double)>();
        /// <summary>Leases that ended <see cref="EndCause.Isolated"/> while their kind still read on (self-check 舊路徑 (a)).</summary>
        private static int isolatedWhileOn;

        /// <summary>Kinds handed to vanilla this round (RESULT board_vanilla).</summary>
        internal static int IsolatedCount => isolations.Count;

        /// <summary>Isolate's record (before its line and its lease ends); <see cref="WorkKind.None"/>: the whole board (Compute's strikes).</summary>
        private static void NoteIsolated(WorkKind kind, string why) => isolations.Add((kind, why ?? "", Timing.TotalTime));

        /// <summary>A lease ended Isolated (Leases.End): its kind must not read on any more.</summary>
        internal static void NoteIsolatedEnd(WorkKind kind)
        {
            if (IsOn(kind)) { isolatedWhileOn++; }
        }

        /// <summary>
        /// The round line's part (§10.2): "交給原版：救治 1 次（3 次，NullReferenceException …）、…"; "" when nothing was
        /// isolated (a normal round prints nothing).
        /// </summary>
        internal static string IsolatedSummary()
        {
            if (isolations.Count == 0) { return ""; }
            var sb = new StringBuilder("交給原版：");
            for (int i = 0; i < isolations.Count; i++)
            {
                var (kind, why, _) = isolations[i];
                if (i > 0) { sb.Append('、'); }
                sb.Append(kind == WorkKind.None ? "整個工作板" : WorkKinds.Label(kind)).Append(" 1 次（").Append(why).Append('）');
            }
            return sb.ToString();
        }

        /// <summary>
        /// Self-check 舊路徑 (a) (§10.3; the integrator's live check group prints it only when wrong): null when every isolated
        /// kind still reads off (not on, not in shadow) and no lease ended Isolated while its kind read on; else the failures in
        /// one zh-TW line. The isolation's own red line is written by <see cref="Isolate"/> before anything else, so "isolated
        /// without its line" can only be a kind struck out by another path, which this check names.
        /// </summary>
        internal static string IsolationCheck()
        {
            List<string> bad = null;
            foreach (var (kind, _, _) in isolations)
            {
                // cwp_board on <kind> gave it back to the board by hand for the rest of the round: not a failure.
                if (!struck.Contains(kind)) { continue; }
                if (IsOn(kind) || IsShadow(kind)) { (bad ??= new List<string>()).Add($"{WorkKinds.Label(kind)} 交給原版後仍在{(IsOn(kind) ? "工作板上決定" : "影子模式計算")}"); }
            }
            foreach (var kind in struck)
            {
                if (!isolations.Exists(x => x.Kind == kind)) { (bad ??= new List<string>()).Add($"{WorkKinds.Label(kind)} 交給原版卻沒有記錄（沒說原因）"); }
            }
            if (isolatedWhileOn > 0) { (bad ??= new List<string>()).Add($"{isolatedWhileOn} 個租約以「交給原版」結束時種類仍開著"); }
            return bad == null ? null : "[CWP 工作板] 舊路徑：" + string.Join("；", bad);
        }

        /// <summary>Round start: no kind is isolated.</summary>
        private static void ResetIsolated()
        {
            isolations.Clear();
            isolatedWhileOn = 0;
        }
    }
}
