// contract 2.22.0 (base commit). Owner after fan-out: P3 compat. The API is frozen.
// TODO(P3): Patcher.Patch records every Harmony target (bound or missing), Compat every reflection lookup, NtContract its
// probe; the load-time line "[CWP 相容] 綁定 N/N" with one red line per failure (what failed, why, what is switched off),
// also in cwp_status and the round-start line.
using System.Collections.Generic;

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

        /// <summary>Builds a record.</summary>
        public Binding(string name, BindingKind kind, string owner, bool ok, string detail)
        {
            Name = name ?? "";
            Kind = kind;
            Owner = owner ?? "";
            Ok = ok;
            Detail = detail;
        }
    }

    /// <summary>
    /// 綁定報告 (2.22 design §3.5): every tie CWP has to code it doesn't compile against (patch targets, reflection, other
    /// mods' contracts) is recorded once at load, so a game update that breaks one shows as "one feature off, in red" in
    /// the console instead of a silent loss. Records only; it never decides what runs.
    /// </summary>
    internal static class Bindings
    {
        /// <summary>Every recorded binding, in the order recorded.</summary>
        private static readonly List<Binding> all = new List<Binding>();

        /// <summary>Every recorded binding.</summary>
        public static IReadOnlyList<Binding> All => all;

        /// <summary>Records one binding (at load; a reflection lookup when it first runs).</summary>
        public static void Record(string name, BindingKind kind, string owner, bool ok, string detail = null) =>
            all.Add(new Binding(name, kind, owner, ok, detail));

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

        /// <summary>"[CWP 相容] 綁定 N/N" (stub until P3: the count only, no colour, no failure lines).</summary>
        public static string Line() => $"[CWP 相容] 綁定 {Bound}/{all.Count}";
    }
}
