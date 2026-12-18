// 2.22.4 K2 (SPEC-2.22.4 §3.1, S1): the machine checker's rules 1-8, asked by every Tracked at load, by cwp_board check's
// group 狀態機 and by the static checker (tools/replay machines over MachineCatalog.All, check-all's MACHINES line). Pure: BCL
// only. Idea only: D. Harel, "Statecharts" (1987), priority transitions as preemption (docs/REFERENCES.md R38).
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The checker's rules (2.22.4 §3.1) for one spec.</summary>
    internal sealed partial class MachineSpec<S, E>
    {
        /// <summary>At most this many problems are named in the line (the count says how many there are).</summary>
        private const int NamedProblems = 4;
        /// <summary>At most this many uncovered (state, event) pairs are named in rule 6's problem.</summary>
        private const int NamedPairs = 6;

        /// <summary>
        /// Checks the spec with every rule (<see cref="Validate(bool)"/> strict). Null when it holds, else one Traditional
        /// Chinese line naming the problems ("狀態機「船況」：規則6 …").
        /// </summary>
        public string Validate() => Validate(strict: true);

        /// <summary>
        /// Checks the spec against SPEC-2.22.4 §3.1: (1) every state has a row and the start has one; (2) every state is
        /// reachable from the start; (3) every non-terminal state reaches a Terminal or Ground state; (4) at most one Ground,
        /// Timed and Watched horizons finite and positive, a Timed target with a row, a Held state names its holder, a Terminal
        /// state has no transition out; (5) every Watched or Held state has a transition out (a Timed state leaves by its
        /// timeout); (6) every (state, event) pair of a non-terminal state is a transition or an explicit Ignore, and no pair is
        /// both; (7) a dwell is finite, not negative and shorter than the state's horizon, and every preempting event has a
        /// transition (or a pair Ignore) from every state with a dwell; (8) no (state, event) pair is given twice.
        /// <paramref name="strict"/> false skips the Ground count of rule 4 and rule 6 (a spec whose package has not yet written
        /// its ignore table: MachineCatalog.Problem decides). Null when it holds.
        /// </summary>
        public string Validate(bool strict)
        {
            var problems = new List<string>();
            Collect(strict, problems);
            if (problems.Count == 0) { return null; }
            string named = string.Join("；", problems.Take(NamedProblems));
            return $"狀態機「{Name}」：{named}{(problems.Count > NamedProblems ? $"（另有 {problems.Count - NamedProblems} 個）" : "")}";
        }

        /// <summary>Adds every broken rule to <paramref name="problems"/>, in rule order.</summary>
        private void Collect(bool strict, List<string> problems)
        {
            var all = States.ToList();
            // Rule 1: the rows.
            foreach (var s in all)
            {
                if (!rows.ContainsKey(s)) { problems.Add($"規則1：狀態 {s} 沒有列"); }
            }
            if (!rows.ContainsKey(Start)) { problems.Add($"規則1：起點 {Start} 沒有列"); }
            if (problems.Count > 0) { return; }
            // Rule 4: the kinds.
            var grounds = all.Where(s => rows[s].Kind == StateKind.Ground).ToList();
            if (strict && grounds.Count > 1) { problems.Add($"規則4：平時狀態有 {grounds.Count} 個（{string.Join("、", grounds.Select(Words))}），最多一個"); }
            foreach (var s in all)
            {
                var row = rows[s];
                switch (row.Kind)
                {
                    case StateKind.Timed:
                        if (!Finite(row.Timeout)) { problems.Add($"規則4：{Words(s)} 沒有有限的逾時"); }
                        else if (!rows.ContainsKey(row.OnTimeout)) { problems.Add($"規則4：{Words(s)} 逾時後去的 {row.OnTimeout} 沒有列"); }
                        break;
                    case StateKind.Watched:
                        if (!Finite(row.Timeout)) { problems.Add($"規則4：{Words(s)} 是看守狀態，卻沒有有限的時限"); }
                        break;
                    case StateKind.Held:
                        if (row.Holder.Length == 0) { problems.Add($"規則4：{Words(s)} 是等候狀態，卻沒寫誰撐著它"); }
                        break;
                }
            }
            foreach (var pair in on)
            {
                if (rows[pair.Key.Item1].Terminal) { problems.Add($"規則4：終止狀態 {Words(pair.Key.Item1)} 還有出去的轉移（{pair.Key.Item2}）"); }
            }
            // Rule 5: a way out of every Watched and Held state (a Timed state leaves by its timeout).
            foreach (var s in all)
            {
                var kind = rows[s].Kind;
                if ((kind == StateKind.Watched || kind == StateKind.Held) && !HasExit(s)) { problems.Add($"規則5：{Words(s)} 沒有出去的轉移"); }
            }
            // Rules 2 and 3: reachable from the start; every state reaches an end or the ground.
            var reached = Reach(new[] { Start }, forward: true);
            foreach (var s in all)
            {
                if (!reached.Contains(s)) { problems.Add($"規則2：從 {Words(Start)} 走不到 {Words(s)}"); }
            }
            var settled = Reach(all.Where(s => rows[s].Terminal || rows[s].Kind == StateKind.Ground), forward: false);
            foreach (var s in all)
            {
                if (!settled.Contains(s)) { problems.Add($"規則3：{Words(s)} 走不到任何終止或平時狀態"); }
            }
            if (strict) { Coverage(all, problems); }
            Dwells(all, problems);
            // Rule 8: no pair given twice.
            foreach (var (s, e) in doubled) { problems.Add($"規則8：{Words(s)}/{e} 寫了兩次轉移"); }
        }

        /// <summary>Rule 6: every pair of a non-terminal state handled or ignored on purpose, never both.</summary>
        private void Coverage(List<S> all, List<string> problems)
        {
            var events = ((E[])Enum.GetValues(typeof(E))).Distinct().ToList();
            var missing = new List<string>();
            foreach (var s in all)
            {
                if (rows[s].Terminal) { continue; }
                foreach (var e in events)
                {
                    bool handled = on.ContainsKey((s, e));
                    if (handled && ignorePairs.ContainsKey((s, e))) { problems.Add($"規則6：{Words(s)}/{e} 有轉移又寫了忽略"); }
                    if (!handled && !ignoreAll.ContainsKey(e) && !ignorePairs.ContainsKey((s, e))) { missing.Add($"{Words(s)}/{e}"); }
                }
            }
            if (missing.Count > 0)
            {
                problems.Add($"規則6：沒處理也沒說忽略的（狀態/事件）{missing.Count} 組：{string.Join("、", missing.Take(NamedPairs))}{(missing.Count > NamedPairs ? "…" : "")}");
            }
            foreach (var pair in ignorePairs)
            {
                if (pair.Value.Length == 0) { problems.Add($"規則6：{Words(pair.Key.Item1)}/{pair.Key.Item2} 的忽略沒寫原因"); }
            }
            foreach (var pair in ignoreAll)
            {
                if (pair.Value.Length == 0) { problems.Add($"規則6：事件 {pair.Key} 的忽略沒寫原因"); }
            }
        }

        /// <summary>Rule 7: dwells shorter than the horizon; every preempting event leaves every state that has a dwell.</summary>
        private void Dwells(List<S> all, List<string> problems)
        {
            foreach (var s in all)
            {
                var row = rows[s];
                if (row.Dwell == 0f) { continue; }
                if (float.IsNaN(row.Dwell) || float.IsInfinity(row.Dwell) || row.Dwell < 0f) { problems.Add($"規則7：{Words(s)} 的等候時間 {row.Dwell} 不合理"); continue; }
                if (row.HasHorizon && Finite(row.Timeout) && row.Dwell >= row.Timeout) { problems.Add($"規則7：{Words(s)} 的等候 {row.Dwell} 秒不短於時限 {row.Timeout} 秒"); }
                foreach (var e in preempts)
                {
                    if (!on.ContainsKey((s, e)) && !ignorePairs.ContainsKey((s, e))) { problems.Add($"規則7：搶先事件 {e} 在有等候的 {Words(s)} 沒有轉移"); }
                }
            }
        }

        /// <summary>The state has a transition to another state.</summary>
        private bool HasExit(S s)
        {
            foreach (var pair in on)
            {
                if (EqualityComparer<S>.Default.Equals(pair.Key.Item1, s) && !EqualityComparer<S>.Default.Equals(pair.Value, s)) { return true; }
            }
            return false;
        }

        /// <summary>A finite, positive number of seconds.</summary>
        private static bool Finite(float seconds) => !float.IsNaN(seconds) && !float.IsInfinity(seconds) && seconds > 0f;
    }
}
