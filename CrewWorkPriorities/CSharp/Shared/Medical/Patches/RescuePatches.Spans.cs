// 2.22.6 K2 (SPEC-2.22.6 §3.9 rule 3, live check 醫藥 (c)): a merged patch sits at the highest priority of the patches it
// replaced, so a body that used to run at a lower priority now runs earlier. That is behaviour-equal only while no other
// owner's patch on the same method sits inside the span between the lowest old priority and the merged one. Harmony runs
// patches by priority, then by index (HarmonyX 2.16 PatchSorter; Ref R71): a foreign patch at the merged priority with a
// later index used to run before the lower bodies and now runs after them; one at the lowest old priority with an earlier
// index used to run before those bodies and now runs after them as well. Read from Harmony's table (live check only).
using Barotrauma;
using HarmonyLib;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The live check of the merged patches' priority spans (2.22.6, 醫藥 (c)).</summary>
    internal static partial class RescuePatches
    {
        /// <summary>
        /// The merged patch methods whose old bodies spanned priorities, with the lowest old priority (the merged one is read
        /// from Harmony). The others replaced patches that all sat at one priority, so nothing can come between them.
        /// </summary>
        private static readonly (string Method, int Lowest)[] Spans =
        {
            (nameof(ActPrefix), HarmonyLib.Priority.Low),               // RescueHeldPrefix High, Surgery Normal, BuddyAid Low
            (nameof(PriorityPostfix), HarmonyLib.Priority.Low),         // FirstAidRules Normal, Surgery Low
            (nameof(GivePostfix), HarmonyLib.Priority.Normal),          // Resuscitation High, Surgery Normal
            (nameof(TreatPatches.FirstPrefix), HarmonyLib.Priority.High),  // Efficacy VeryHigh, NeurotraumaCare and BloodBank High
            (nameof(TreatPatches.FirstPostfix), HarmonyLib.Priority.High), // BloodBank High
        };

        /// <summary>
        /// Live check 醫藥 (c): every foreign patch (not CWP's) that sits inside a merged patch's span, as "method: owner patch
        /// (priority)", and the owners this module could not find; null when there is none. Allocates (live check only).
        /// </summary>
        internal static string SpanProblems()
        {
            var problems = new List<string>();
            if (MissingOwners != null) { problems.Add($"找不到模組：{MissingOwners}"); }
            var seen = new HashSet<MethodBase>();
            foreach (var (method, _) in CompatReport.Targets)
            {
                if (method == null || !seen.Add(method)) { continue; }
                var info = Harmony.GetPatchInfo(method);
                if (info == null) { continue; }
                Inspect(method, info.Prefixes, problems);
                Inspect(method, info.Postfixes, problems);
            }
            if (problems.Count == 0) { return null; }
            var sb = new StringBuilder();
            for (int i = 0; i < problems.Count && i < 6; i++) { sb.Append(i == 0 ? "" : "；").Append(problems[i]); }
            return sb.ToString();
        }

        /// <summary>The foreign patches inside the span of each merged patch of <paramref name="patches"/> (one kind: prefixes or postfixes).</summary>
        private static void Inspect(MethodBase method, IReadOnlyCollection<HarmonyLib.Patch> patches, List<string> problems)
        {
            foreach (var merged in patches)
            {
                var host = merged.PatchMethod?.DeclaringType;
                if (merged.owner != Patcher.HarmonyId || (host != typeof(RescuePatches) && host != typeof(TreatPatches))) { continue; }
                int lowest = LowestOf(merged.PatchMethod.Name);
                int high = merged.priority;
                if (lowest >= high) { continue; }
                foreach (var other in patches)
                {
                    if (other.owner == Patcher.HarmonyId) { continue; }
                    int p = other.priority;
                    bool inside = (p > lowest && p < high)
                        || (p == high && other.index > merged.index)
                        || (p == lowest && other.index < merged.index);
                    if (inside)
                    {
                        problems.Add($"{method.DeclaringType?.Name}.{method.Name}：{other.owner} 的 {other.PatchMethod?.DeclaringType?.Name}.{other.PatchMethod?.Name}" +
                            $"（優先 {p}，在合併補丁 {merged.PatchMethod.Name} 的 {lowest}–{high} 之間）");
                    }
                }
            }
        }

        /// <summary>The lowest old priority of the merged patch method <paramref name="name"/>; int.MaxValue: it spans none.</summary>
        private static int LowestOf(string name)
        {
            for (int i = 0; i < Spans.Length; i++)
            {
                if (Spans[i].Method == name) { return Spans[i].Lowest; }
            }
            return int.MaxValue;
        }
    }
}
