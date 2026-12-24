using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-check in play (cwp_board check, and by itself at a round's end): every part's checks on this round, read-only,
    /// printing only the failures and one summary line. The test harness (scenarios, cwp:selftest, and the parts of these checks
    /// that change the round) isn't in the mod: tools/devtest, other parts of this class, copied in with -DevTest (2.27.0).
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>One line of a check, in the console and the log file.</summary>
        private static void Log(string text, Color? color = null) => CrewWorkPriorities.Log.Line($"[CWP 測試] {text}", color ?? Color.Cyan);

        /// <summary>The passes and failures counted so far (<see cref="LiveRun.Step"/> takes a live check's out).</summary>
        private static int pass, fail;

        /// <summary>One verdict: counted, and printed when it is a failure (the test harness prints the passes too).</summary>
        private static void Check(string name, bool ok, string detail = "")
        {
            // 2.22.6.1 (R1, selfcheck-7): the same failure (name and detail) twice in one live check counts and prints once
            // (a doubled hull id made one check fail twice and doubled lc_fail; the cause itself is 2.22.8's).
            if (!ok && live != null && !live.Seen.Add($"{name}|{detail}")) { return; }
            if (ok) { pass++; } else { fail++; }
            // 2.21.0: cwp_board check (DevTest.LiveCheck) prints only the failures.
            if (ok && liveRun) { return; }
            Log($"{(ok ? "通過" : "失敗")}：{name}{(detail.Length > 0 ? $"（{detail}）" : "")}", ok ? Color.LightGreen : Color.Red);
        }

        /// <summary>One verdict line per failing item or person (at most ten, then how many more), one passing line otherwise.</summary>
        private static void Sweep(string name, List<string> failures, int count, string unit)
        {
            if (failures.Count == 0)
            {
                Check($"{name}（{count} {unit}）", true);
                return;
            }
            foreach (var f in failures.Take(10)) { Check(name, false, f); }
            if (failures.Count > 10) { Check(name, false, $"還有 {failures.Count - 10} 個"); }
        }

        /// <summary>Failures named one by one per check, at most this many (then a count).</summary>
        private const int SmokeShow = 12;

        /// <summary>Reports up to <see cref="SmokeShow"/> named failures of one check, then a pass/fail line for it.</summary>
        private static void SmokeResult(string name, List<string> failures, int looked)
        {
            foreach (var f in failures.Take(SmokeShow)) { Check($"{name}：{f}", false); }
            if (failures.Count > SmokeShow) { Log($"…{name}：另有 {failures.Count - SmokeShow} 件同樣失敗", Color.Red); }
            if (failures.Count == 0) { Check($"{name}（看了 {looked} 件）", true); }
        }

        /// <summary>A thing and where it is, for a failure.</summary>
        private static string At(Item item) => item == null ? "（無）" : $"{item.Name}#{item.ID} @ {Storage.HullName(item.CurrentHull)}";

        /// <summary>An item prefab with its identifier and the mod it comes from, for a failure.</summary>
        private static string ItemLabel(ItemPrefab p) => $"{p.Name.Value}[{p.Identifier}]（{p.ContentPackage?.Name ?? "?"}）";

        /// <summary>The first few of a list for a check's detail, with how many in all.</summary>
        private static string Few(List<string> list) => list.Count == 0 ? "" : $"{list.Count} 個：{string.Join("；", list.Take(8))}{(list.Count > 8 ? "…" : "")}";

        /// <summary>The managed bots inside a hull.</summary>
        private static IEnumerable<Character> ManagedBots() => Character.CharacterList.Where(c => Config.IsManagedBot(c) && c.CurrentHull != null);
    }
}
