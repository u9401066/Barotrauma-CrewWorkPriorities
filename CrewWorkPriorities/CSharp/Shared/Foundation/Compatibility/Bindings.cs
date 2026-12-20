// contract 2.22.0 (base commit), filled by P3 compat: Patcher.Patch records every Harmony target (bound or missing), Compat
// its reflection lookup at load, NtContract its probe once a round. The load-time line "[CWP 相容] 綁定 N/N" and one red line
// per failure (what failed, why, what is switched off); the count also in cwp_status and the round-start line. The API of the
// base commit is kept; Forget, MarkSaid, SayFailures, Failed, Unsaid, Short and Summary are additive.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What kind of tie to vanilla or another mod a binding is.</summary>
    internal enum BindingKind
    {
        /// <summary>A Harmony patch target (Patcher.Patch).</summary>
        Patch = 0,
        /// <summary>A member found by reflection (Compat).</summary>
        Reflection = 1,
        /// <summary>What CWP expects of another mod (Neurotrauma's contract).</summary>
        Contract = 2,
    }

    /// <summary>One binding: what it ties to, what kind, which feature needs it, whether it held and why not.</summary>
    internal readonly struct Binding
    {
        /// <summary>What it ties to ("AIObjectiveFixLeaks.IsValidTarget").</summary>
        public readonly string Name;
        /// <summary>The kind of tie.</summary>
        public readonly BindingKind Kind;
        /// <summary>The feature that needs it (a module's name).</summary>
        public readonly string Owner;
        /// <summary>It held.</summary>
        public readonly bool Ok;
        /// <summary>Why not, and what is switched off, in Traditional Chinese (null when it held).</summary>
        public readonly string Detail;
        /// <summary>
        /// 2.22.10 recheck 3 (r3b-2): the module whose patch call made this record when that is not <see cref="Owner"/> (a
        /// merged patch's record per old body: the merged module); null otherwise.
        /// </summary>
        public readonly string Via;
        /// <summary>
        /// 2.22.10 recheck 4 (r4a-1): the patch call that made a merged patch's record (its key without "|body"; null
        /// otherwise), so two calls on one target (ApplyTreatment's two merged patches) count as two missing patches.
        /// </summary>
        public readonly string Call;

        /// <summary>Builds a record.</summary>
        public Binding(string name, BindingKind kind, string owner, bool ok, string detail, string via = null, string call = null)
        {
            Name = name ?? "";
            Kind = kind;
            Owner = owner ?? "";
            Ok = ok;
            Detail = detail;
            Via = via;
            Call = call;
        }
    }

    /// <summary>
    /// 綁定報告 (2.22 design §3.5): every tie CWP has to code it doesn't compile against (patch targets, reflection, other
    /// mods' contracts) is recorded once at load, so a game update that breaks one shows as "one feature off, in red" in
    /// the console instead of a silent loss. Records only; it never decides what runs.
    /// </summary>
    internal static class Bindings
    {
        /// <summary>The start of a patch's Detail when its target method doesn't exist (the self check counts these against Module.Failed).</summary>
        internal const string MissingWords = "（找不到";

        /// <summary>Every recorded binding, in the order recorded.</summary>
        private static readonly List<Binding> all = new List<Binding>();
        /// <summary>Per binding (same index): its failure line was printed (by <see cref="SayFailures"/> or by its owner, <see cref="MarkSaid"/>).</summary>
        private static readonly List<bool> said = new List<bool>();

        /// <summary>Every recorded binding.</summary>
        public static IReadOnlyList<Binding> All => all;

        /// <summary>Per binding (same index): its identity when the recorder gave one (2.22.3), else null.</summary>
        private static readonly List<string> keys = new List<string>();

        /// <summary>
        /// Records one binding (at load; a reflection lookup when it first runs). 2.22.3 C0 (§3.7): with a
        /// <paramref name="key"/> a record of the same key is replaced in place (the master gate's re-patch), not added again;
        /// its red line counts as printed only if it was printed and still failed. <paramref name="via"/> (2.22.10 recheck 3):
        /// <see cref="Binding.Via"/>; <paramref name="call"/> (recheck 4): <see cref="Binding.Call"/>.
        /// </summary>
        public static void Record(string name, BindingKind kind, string owner, bool ok, string detail = null, string key = null, string via = null,
            string call = null)
        {
            int at = key == null ? -1 : keys.IndexOf(key);
            if (at >= 0)
            {
                bool wasSaid = said[at] && !all[at].Ok && !ok;
                all[at] = new Binding(name, kind, owner, ok, detail, via, call);
                said[at] = wasSaid;
                return;
            }
            all.Add(new Binding(name, kind, owner, ok, detail, via, call));
            said.Add(false);
            keys.Add(key);
        }

        /// <summary>How many held.</summary>
        public static int Bound
        {
            get
            {
                int n = 0;
                foreach (var b in all)
                {
                    if (b.Ok) { n++; }
                }
                return n;
            }
        }

        /// <summary>How many didn't hold.</summary>
        public static int Failed => all.Count - Bound;

        /// <summary>Failed bindings whose red line hasn't been printed (0 after the load line; the self check's first line).</summary>
        public static int Unsaid
        {
            get
            {
                int n = 0;
                for (int i = 0; i < all.Count; i++)
                {
                    if (!all[i].Ok && !said[i]) { n++; }
                }
                return n;
            }
        }

        /// <summary>Forgets every binding of one kind (Neurotrauma's contract is probed again every round).</summary>
        public static void Forget(BindingKind kind)
        {
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (all[i].Kind != kind) { continue; }
                all.RemoveAt(i);
                said.RemoveAt(i);
                keys.RemoveAt(i);
            }
        }

        /// <summary>The failures of one kind were printed by their owner in its own words (NtContract's lines): not printed again.</summary>
        public static void MarkSaid(BindingKind kind)
        {
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Kind == kind && !all[i].Ok) { said[i] = true; }
            }
        }

        /// <summary>
        /// Prints one red line per failure not printed yet ("[CWP 相容] 紅：PathFinder.FindPath（找不到）→ 停用：…"); returns how
        /// many it printed. Called once at load, after the count line.
        /// </summary>
        public static int SayFailures()
        {
            int n = 0;
            for (int i = 0; i < all.Count; i++)
            {
                var b = all[i];
                if (b.Ok || said[i]) { continue; }
                said[i] = true;
                n++;
                try { Log.Line($"[CWP 相容] 紅：{b.Name}{b.Detail ?? "（原因不明）"}", Color.Red); }
                catch (Exception e) { ModLog.Error("Bindings.SayFailures", e); }
            }
            return n;
        }

        /// <summary>
        /// "[CWP 相容] 綁定 117/117（補丁 116/116、反射 1/1）": all of them and per kind; with failures "，紅 2". Also the answer of
        /// the hook cwp.alive the Lua sentinel asks at round start.
        /// </summary>
        public static string Line() => $"[CWP 相容] 綁定 {Bound}/{all.Count}（{Kinds()}）{(Failed > 0 ? $"，紅 {Failed}" : "")}{GateNote()}";

        /// <summary>The round-start line's part ("相容 綁定 117/117"; with failures "（紅 2）").</summary>
        public static string Short() => $"相容 綁定 {Bound}/{all.Count}{(Failed > 0 ? $"（紅 {Failed}）" : "")}{GateNote()}";

        /// <summary>
        /// "（本回合停用：修補已拿掉）" while the master gate holds the patches off (2.22.3 review, settings-7): the records still
        /// say what bound at load, not what is patched now.
        /// </summary>
        private static string GateNote() => Modules.Gated ? "（本回合停用：修補已拿掉）" : "";

        /// <summary>cwp_status: the count per kind and the first failures by name.</summary>
        public static string Summary()
        {
            string line = $"相容：綁定 {Bound}/{all.Count}（{Kinds()}）";
            var bad = all.Where(b => !b.Ok).ToList();
            if (bad.Count == 0) { return line; }
            return $"{line}｜紅 {bad.Count}：{string.Join("、", bad.Take(4).Select(b => $"{b.Name}（{b.Owner}）"))}{(bad.Count > 4 ? $" 等 {bad.Count} 個" : "")}";
        }

        /// <summary>The count per kind that has any ("補丁 116/116、反射 1/1、Neurotrauma 合約 18/18"; "沒有").</summary>
        private static string Kinds()
        {
            var parts = new List<string>();
            foreach (BindingKind kind in Enum.GetValues(typeof(BindingKind)))
            {
                int n = 0, ok = 0;
                foreach (var b in all)
                {
                    if (b.Kind != kind) { continue; }
                    n++;
                    if (b.Ok) { ok++; }
                }
                if (n > 0) { parts.Add($"{KindWords(kind)} {ok}/{n}"); }
            }
            return parts.Count == 0 ? "沒有" : string.Join("、", parts);
        }

        /// <summary>A kind in words.</summary>
        private static string KindWords(BindingKind kind) => kind switch
        {
            BindingKind.Patch => "補丁",
            BindingKind.Reflection => "反射",
            _ => "Neurotrauma 合約",
        };
    }
}
