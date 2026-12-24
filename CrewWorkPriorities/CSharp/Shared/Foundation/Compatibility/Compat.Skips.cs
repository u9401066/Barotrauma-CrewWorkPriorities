// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §11.4; Ref R6: HarmonyX 2.16 injects __runOriginal into postfixes, verified by C0's
// check-all HARMONY line). The shared postfixes pass `bool __runOriginal` to Seen: a skipped original is counted per method
// and the method's policy says what the postfix does (Expected and Observe: as on the base; Guard: only narrow, never record
// what didn't happen). Switch <SafetyFixes skippedoriginal> (false: the postfixes ignore the flag, as on the base).
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a CWP postfix does when another mod's prefix skipped the original (2.22.2 §11.4).</summary>
    internal enum SkipPolicy
    {
        /// <summary>Count and report, never change behaviour (the default of a method not in the table).</summary>
        Observe = 0,
        /// <summary>Expected (another mod replaces vanilla's treatment): run as usual, count, no warning.</summary>
        Expected,
        /// <summary>The postfix may only narrow the result or must not record (a put that didn't happen).</summary>
        Guard,
    }

    /// <summary>The skipped-original detection (2.22.2 §11.4): one policy per shared method, the counts, the report.</summary>
    internal static partial class Compat
    {
        /// <summary>The policy table (§11.4): the shared methods the 12-09 cwp_compat listed. Any other method: Observe.</summary>
        private static readonly Dictionary<string, (SkipPolicy Policy, string Words)> policies = new Dictionary<string, (SkipPolicy, string)>(StringComparer.Ordinal)
        {
            ["Item.ApplyTreatment"] = (SkipPolicy.Expected, "預期：另一個模組換掉了原版的治療，CWP 的補償照算"),
            ["AIObjectiveRescueAll.IsValidTarget"] = (SkipPolicy.Guard, "只會縮小結果，不會把別的模組排除的人加回來"),
            ["Inventory.PutItem"] = (SkipPolicy.Guard, "只記真的放進去的"),
            ["Character.DamageLimb"] = (SkipPolicy.Observe, "照舊用結果，只計數"),
        };

        /// <summary>Calls and skipped originals per method this round.</summary>
        private static readonly Dictionary<string, (long Calls, long Skipped)> seen = new Dictionary<string, (long, long)>(StringComparer.Ordinal);

        /// <summary>Guard methods whose first skip this round was said (a Key line once per round).</summary>
        private static readonly HashSet<string> guardSaid = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// A shared postfix saw its original run (<paramref name="ran"/>) or skipped. Returns whether the postfix acts as on the
        /// base: false only for a Guard method whose original was skipped (the postfix then only narrows, or records nothing).
        /// With the switch off: true, nothing counted.
        /// </summary>
        internal static bool Seen(string method, bool ran)
        {
            if (!Fixes.SafetySkippedOriginal.On) { return true; }
            seen.TryGetValue(method, out var n);
            n.Calls++;
            if (!ran) { n.Skipped++; }
            seen[method] = n;
            if (ran) { return true; }
            var policy = PolicyOf(method);
            if (policy != SkipPolicy.Guard) { return true; }
            if (guardSaid.Add(method))
            {
                Log.Key(LogArea.Safety, $"[CWP 相容] 原版被跳過：{method}（{Owners(method)}）；CWP 這一回合{policies[method].Words}");
            }
            return false;
        }

        /// <summary>The policy of a shared method ("Item.ApplyTreatment"); Observe for a method not in the table.</summary>
        internal static SkipPolicy PolicyOf(string method) => policies.TryGetValue(method ?? "", out var p) ? p.Policy : SkipPolicy.Observe;

        /// <summary>
        /// "[CWP 相容] 原版被跳過：Item.ApplyTreatment N 次（…，預期）｜Inventory.PutItem M 次（只記真的放進去的）", the methods with
        /// a skip this round; the methods seen without one are summed; null with nothing seen (or the switch off). CWP's own
        /// skipping prefixes are listed as "CWP 自己跳過" (they never reach these postfixes as another mod's skip).
        /// </summary>
        internal static string SkipLine()
        {
            if (!Fixes.SafetySkippedOriginal.On || seen.Count == 0) { return null; }
            var skipped = seen.Where(p => p.Value.Skipped > 0).OrderByDescending(p => p.Value.Skipped).ToList();
            string clean = string.Join("、", seen.Where(p => p.Value.Skipped == 0).Select(p => p.Key));
            string own = "CWP 自己跳過：FiringLanes 開火前、PickPrefix 拿取、PutPrefix 放入（不算其他模組）";
            if (skipped.Count == 0) { return $"[CWP 相容] 原版被跳過：沒有（看了 {clean}）｜{own}"; }
            var parts = skipped.Select(p => $"{p.Key} {p.Value.Skipped}/{p.Value.Calls} 次（{Owners(p.Key)}，{PolicyWord(PolicyOf(p.Key))}）");
            return $"[CWP 相容] 原版被跳過：{string.Join("｜", parts)}{(clean.Length > 0 ? $"｜沒被跳過：{clean}" : "")}｜{own}";
        }

        /// <summary>The methods another mod skipped this round, without the counts ("": none; <see cref="Log.News"/> compares it).</summary>
        internal static string Skipped => string.Join("、", seen.Where(p => p.Value.Skipped > 0).Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal));

        /// <summary>The policy in words for the line.</summary>
        private static string PolicyWord(SkipPolicy p) => p switch
        {
            SkipPolicy.Expected => "預期",
            SkipPolicy.Guard => "只縮小或不記",
            _ => "只計數",
        };

        /// <summary>The other mods with a prefix on the method (their assemblies, from Harmony's table), or "不明".</summary>
        private static string Owners(string method)
        {
            try
            {
                var target = CompatReport.Targets.FirstOrDefault(t => $"{t.Method.DeclaringType?.Name}.{t.Method.Name}" == method).Method;
                var info = target == null ? null : Harmony.GetPatchInfo(target);
                var names = info?.Prefixes.Where(p => p.owner != Patcher.HarmonyId)
                    .Select(p => p.PatchMethod?.DeclaringType?.Assembly?.GetName()?.Name ?? p.owner).Distinct().ToList();
                return names == null || names.Count == 0 ? "不明" : string.Join("、", names);
            }
            catch (Exception) { return "不明"; }
        }

        /// <summary>For the live check: the round's calls and skips of a method (0, 0: never seen).</summary>
        internal static (long Calls, long Skipped) SeenOf(string method) => seen.TryGetValue(method, out var n) ? n : default;

        /// <summary>Round start: the counts start over.</summary>
        internal static void ResetSkips()
        {
            seen.Clear();
            guardSaid.Clear();
        }
    }
}
