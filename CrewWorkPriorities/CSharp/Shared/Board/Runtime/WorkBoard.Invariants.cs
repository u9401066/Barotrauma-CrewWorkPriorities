// 2.22.10 K1 (SPEC-2.22.10 §3.2, §10.3): the board's runtime invariants, read-only, for the live check's groups 不變式 and 文字
// (registered by the integrator in Dev, NOTES-K1). Each part checks only when it has something to look at (no lease, no solve:
// nothing to say), and prints through the caller's check (only failures are printed by the live check).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The cross-version invariants V1-V4 as runtime checks (2.22.10 §10.3 不變式) and the 文字 group.</summary>
    internal static partial class WorkBoard
    {
        /// <summary>At most this many cases named in one check's detail.</summary>
        private const int NamedCases = 4;

        /// <summary>The last 不變式 run's failed parts (the RESULT's invariant_fail; 0 before any run).</summary>
        internal static int InvariantFailures { get => Mine.InvariantFailures; private set => Mine.InvariantFailures = value; }

        /// <summary>
        /// 不變式 (2.22.10 §10.3): (a) V1, every live lease's kind has a defined KindSpec and every board-started objective is
        /// bound to a live lease; (b) V2, no bot holds an exclusive Rest lease while a Life offer it could take (a feasible cell
        /// worth more than the floor) stood unfilled in the last solve; (c) V3, no grant of the last solve above its class's risk
        /// cap (Risk.Cap); (d) V4, no lease on a player, and no device write (the helm's, Actuate) while a player used it or
        /// within PlayerTouch.Window seconds of a touch without a line said first (the doors' own check is the 門 group's).
        /// </summary>
        internal static void InvariantCheck(Action<string, bool, string> check)
        {
            if (check == null) { return; }
            int failed = 0;
            void Part(string name, bool ok, List<string> cases)
            {
                if (!ok) { failed++; }
                check(name, ok, string.Join("；", cases));
            }
            var cases = new List<string>();
            // (a) V1.
            int leases = 0;
            foreach (var lease in Leases.Table)
            {
                if (lease == null || !lease.Live) { continue; }
                leases++;
                if (!Executor.Defined(lease.Key.Kind) && cases.Count < NamedCases) { cases.Add($"{lease.Bot?.Name ?? "?"} 的 {WorkKinds.Label(lease.Key.Kind)}：這種工作沒有規格"); }
            }
            int bound = Executor.BindingProblems(cases, NamedCases);
            if (leases > 0 || bound > 0) { Part("不變式 (a)：每個租約都有規格、工作板開的目標都綁著活的租約", cases.Count == 0, cases); }
            // (b) V2.
            cases = new List<string>();
            int lifeSeen = LifeOverRest(cases);
            if (lifeSeen > 0) { Part("不變式 (b)：有人命的工作沒人做時，能做的人不會在做雜事", cases.Count == 0, cases); }
            // (c) V3.
            cases = new List<string>();
            int granted = RiskCapProblems(cases);
            if (granted > 0) { Part("不變式 (c)：派出去的工作都在風險上限內", cases.Count == 0, cases); }
            // (d) V4.
            cases = new List<string>();
            int looked = PlayerFirstProblems(cases);
            if (looked > 0) { Part("不變式 (d)：玩家不拿租約、玩家剛動過的裝置不改", cases.Count == 0, cases); }
            InvariantFailures = failed;
        }

        /// <summary>
        /// V2: each unfilled Life offer of the last solve (no grant, no holder, not dropped by a budget) against the bots with a
        /// feasible cell for it worth more than the floor that hold an exclusive lease of the Rest layer. Returns the unfilled
        /// Life offers looked at.
        /// </summary>
        private static int LifeOverRest(List<string> into)
        {
            int seen = 0;
            float floor = Weights.Default.FloorLives;
            foreach (var pair in layers)
            {
                if (pair.Value != Layer.Life) { continue; }
                var key = pair.Key;
                if (LastGrants.ContainsKey(key) || Leases.Holder(key)?.Bot != null || droppedKeys.ContainsKey(key) || TeamHeld(key)) { continue; }
                if (!WorkFeed.TryGet(key, out var entry) || entry.State != FeedState.Open || entry.Offer.Advisory) { continue; }
                seen++;
                foreach (var lease in Leases.Table)
                {
                    if (lease == null || !lease.Live || lease.Bot == null || lease.Hold != LeaseHold.Exclusive) { continue; }
                    if (!RestLayer(lease)) { continue; }
                    if (!cells.TryGetValue((lease.Bot.ID, key), out var cell) || cell.Block != null || !(cell.Total > floor)) { continue; }
                    if (into.Count < NamedCases) { into.Add($"{lease.Bot.Name} 在做 {WorkKinds.Label(lease.Key.Kind)}，卻沒去 {entry.Offer.Label}"); }
                }
            }
            return seen;
        }

        /// <summary>The lease's layer in the last solve is Rest (a key the solve did not see, an owner's lease: its class below Ship).</summary>
        private static bool RestLayer(BoardLease lease)
        {
            if (grantLayers.TryGetValue(lease.Key, out var granted)) { return granted == Layer.Rest; }
            if (layers.TryGetValue(lease.Key, out var layer)) { return layer == Layer.Rest; }
            return lease.Class > WorkClass.Ship;
        }

        /// <summary>V3: every grant of the last solve with a feasible cell within its class's cap (the clearing's own rule, Risk.Cap). Returns the grants looked at.</summary>
        private static int RiskCapProblems(List<string> into)
        {
            int seen = 0;
            foreach (var g in LastGrants.Values)
            {
                if (!cells.TryGetValue((g.MemberId, g.Key), out var cell) || !WorkFeed.TryGet(g.Key, out var entry)) { continue; }
                seen++;
                stakes.TryGetValue(g.Key, out var stake);
                float cap = Risk.Cap(entry.Offer.Class, stake.Lives * stake.Q * cell.PNow, Weights.Default);
                if (cell.Block != null) { if (into.Count < NamedCases) { into.Add($"{Journal.NameOf(g.MemberId)} {entry.Offer.Label}：格子不可行（{cell.Block}）卻派了"); } }
                else if (cell.Risk > cap + RiskSlack && into.Count < NamedCases) { into.Add($"{Journal.NameOf(g.MemberId)} 的 {WorkKinds.Label(g.Key.Kind)} 租約風險 {cell.Risk:0.00} > 上限 {cap:0.00}"); }
            }
            return seen;
        }

        /// <summary>The rounding allowance of the cap comparison (the clearing compares the same floats).</summary>
        private const float RiskSlack = 1e-4f;

        /// <summary>V4: no live lease on a player; no kept device write while a player used it, or within the touch window unsaid. Returns what it looked at.</summary>
        private static int PlayerFirstProblems(List<string> into)
        {
            int looked = 0;
            foreach (var lease in Leases.Table)
            {
                if (lease == null || !lease.Live || lease.Bot == null) { continue; }
                looked++;
                if (!lease.Bot.IsPlayer && lease.Bot.IsBot) { continue; }
                if (into.Count < NamedCases) { into.Add($"玩家 {lease.Bot.Name} 拿著 {WorkKinds.Label(lease.Key.Kind)} 租約"); }
            }
            var writes = new List<ActuateWrite>();
            Actuate.Read(0, writes);
            foreach (var w in writes)
            {
                if (w.Item == null) { continue; }
                looked++;
                bool clash = w.PlayerAt || (w.PlayerSince <= PlayerTouch.Window && !w.Said);
                if (clash && into.Count < NamedCases) { into.Add($"{w.Mechanism} 寫入 {w.Item.Name}：{w.Player?.Name ?? "玩家"} {(w.PlayerAt ? "正在用" : $"{w.PlayerSince:0} 秒前動過")}"); }
            }
            return looked;
        }

        /// <summary>
        /// 文字 (2.22.10 §10.3): (a) no dead letter's reason was asked for a spoken line without an id (WhyWords.NoneSpoken);
        /// (b) every line said this round was in the speech language's texts (Lines.Missing: the zh-TW fallback was said).
        /// </summary>
        internal static void TextCheck(Action<string, bool, string> check)
        {
            if (check == null) { return; }
            if (DeadCount > 0 || WhyWords.NoneSpoken > 0) { check("文字 (a)：說出口的原因都有文字 id", WhyWords.NoneSpoken == 0, $"沒有 id 的原因 {WhyWords.NoneSpoken} 次"); }
            check("文字 (b)：說出口的台詞都有這個語言的文字", Lines.MissingSaid == 0, $"{Lines.Language} 缺 {string.Join("、", Lines.Missing)}（說了 {Lines.MissingSaid} 次中文）");
        }
    }
}
