// contract 2.22.0 (base commit), filled by P3 compat and invariants. Called by LiveCheck's group "相容與不變式". Smoke and edge
// checks on this round's real state, each comparing two records of the same thing, never the rules restated.
using Barotrauma;
using HarmonyLib;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The live check's group "相容與不變式" (2.22.0): the binding report against the modules' own failure counts and Harmony's
    /// patch table, the Lua sentinel's hook through LuaCs, the invariant monitors against what their sources had this round,
    /// the touch table refreshed with the domains, and every tracked machine's spec.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The group "相容與不變式" (read-only; only failures print).</summary>
        private static void InvariantSmoke()
        {
            BindingsChecks();
            SentinelCheck();
            MonitorChecks();
            TouchCheck();
            SpecCheck();
        }

        /// <summary>
        /// The binding report (Bindings) against two other records of the same load: each module's count of patches whose
        /// target is missing (Module.Failed, counted where the patch is skipped), and Harmony's own patch table for every
        /// method CWP patched (CompatReport's list; also catches a mod that unpatched CWP after load). And every failure
        /// was printed in red. 2.22.10 recheck 3 (r3b-2): a merged patch's records per old body count once, under the module
        /// that made the patch call (<see cref="Binding.Via"/>). Recheck 4 (r4a-1): counted per patch call
        /// (<see cref="Binding.Call"/>), not per target: ApplyTreatment carries two merged patches, each failing once.
        /// </summary>
        private static void BindingsChecks()
        {
            var all = Bindings.All;
            var bad = all.Where(b => !b.Ok).ToList();
            Check("相容：綁定全部綁上，或每個失敗都印了紅字", all.Count > 0 && Bindings.Unsaid == 0,
                all.Count == 0 ? "一筆綁定都沒記（Patcher 沒在記？）"
                : $"{Bindings.Line()}{(bad.Count > 0 ? $"；失敗：{string.Join("、", bad.Take(4).Select(b => b.Name))}" : "")}{(Bindings.Unsaid > 0 ? $"；沒印紅字的 {Bindings.Unsaid} 個" : "")}");
            var differ = new List<string>();
            var missed = all.Where(b => b.Kind == BindingKind.Patch && !b.Ok && (b.Detail ?? "").StartsWith(Bindings.MissingWords)).ToList();
            foreach (var m in Modules.All)
            {
                int missing = missed.Count(b => b.Via == null && b.Owner == m.Name) + missed.Where(b => b.Via == m.Name).Select(b => b.Call ?? b.Name).Distinct().Count();
                if (missing != m.Failed) { differ.Add($"{m.Name}：綁定 {missing}、模組 {m.Failed}"); }
            }
            Check("相容：每個功能找不到的補丁數，綁定紀錄和模組的計數一樣", differ.Count == 0,
                differ.Count == 0 ? $"找不到的補丁 {Modules.All.Sum(m => m.Failed)} 個" : string.Join("、", differ.Take(6)));
            var targets = CompatReport.Targets;
            if (targets.Count == 0) { return; }
            var gone = targets.Where(t => Harmony.GetPatchInfo(t.Method)?.Owners.Contains(Patcher.HarmonyId) != true).ToList();
            Check($"相容：CWP 改的 {targets.Count} 個原版方法，Harmony 的補丁表裡都還有 CWP 的補丁", gone.Count == 0,
                gone.Count == 0 ? "" : $"不見了：{string.Join("、", gone.Take(6).Select(t => $"{t.Method.DeclaringType?.Name}.{t.Method.Name}（{t.Module}）"))}");
        }

        /// <summary>
        /// The Lua sentinel's question answered the way Lua asks it: the hook cwp.alive through LuaCs's event service returns
        /// the binding line (nil there would make the sentinel say "C# 沒有載入" every round although it is loaded).
        /// </summary>
        private static void SentinelCheck()
        {
            object answer;
            string why = null;
            try { answer = LuaCsSetup.Instance?.Hook?.Call("cwp.alive"); }
            catch (System.Exception e) { answer = null; why = $"{e.GetType().Name}：{e.Message}"; }
            string expected = Bindings.Line();
            Check("Lua 哨兵：cwp.alive 經過 LuaCs 有回答（不會誤報 C# 沒有載入）", answer is string text && text == expected,
                why ?? (answer == null ? "回答是 nil" : $"回答「{answer}」，應該是「{expected}」"));
        }

        /// <summary>
        /// The invariant monitors this round: all three registered and running once a second (the audit on), and each one that
        /// had input looked at some of it (Audit.Watched's inputs; a monitor reading the wrong data looks at none).
        /// </summary>
        private static void MonitorChecks()
        {
            if (!Audit.On) { return; }
            var totals = Outcomes.InvariantTotals(out int ticks);
            var ids = totals.Select(t => t.Id).ToList();
            bool all = ids.Contains("I1") && ids.Contains("I2") && ids.Contains("I5");
            Check("不變式：I1、I2、I5 都登記了，本回合有在跑", all && ticks > 0,
                $"監視器 {(ids.Count == 0 ? "沒有" : string.Join("、", ids))}；跑了 {ticks} 次");
            foreach (var t in totals)
            {
                if (t.Inputs <= 0) { continue; }
                Check($"不變式監視器有在看：{t.Id} {t.Words}", t.Looked > 0, $"看了 {t.Looked} 件、輸入 {t.Inputs} 件");
            }
        }

        /// <summary>
        /// The touch table (PlayerTouch) is refreshed in the same tick as the domains: DomainHost's last tick and the touches'
        /// last refresh are the same second (a host that stopped refreshing it would leave I5 and the ascend blind to players).
        /// </summary>
        private static void TouchCheck()
        {
            double tick = DomainHost.LastTick;
            if (double.IsInfinity(tick) || double.IsNaN(tick)) { return; }
            Check("玩家碰過：和全船領域同一秒更新", PlayerTouch.Refreshed == tick,
                $"全船領域 {tick:0.0}、玩家碰過 {PlayerTouch.Refreshed:0.0}");
        }

        /// <summary>Every tracked state machine's spec validates (MachineSpec.Validate, found when its tracker was built); nothing to check without one.</summary>
        private static void SpecCheck()
        {
            var machines = MachineWatch.All;
            if (machines.Count == 0) { return; }
            var problems = MachineWatch.Problems();
            Check($"狀態機：{machines.Count} 台的規格都合法（{string.Join("、", machines.Select(m => m.Name))}）", problems.Count == 0, string.Join("；", problems));
        }
    }
}
