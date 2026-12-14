using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the surgeon goes to get before (or while) operating (moved out of Surgery.Operating.cs in 2.21.1). 2.21.1
    /// (audit 12-09 20:01–20:04, about 480 lines): with two items wanted in turn the fetch's start was set again at each
    /// change and its time limit never came; now the first fetch of a run is kept (<see cref="Op.FetchStarted"/>) and a run
    /// that goes on for twice the limit gives up, and each item's "去拿" line is said once per operation.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>Per operation: the items whose fetch was said already.</summary>
        private static readonly Dictionary<Op, HashSet<Identifier>> fetchSaid = new Dictionary<Op, HashSet<Identifier>>();

        /// <summary>
        /// What the surgeon goes to get changed (null: nothing): logged with what it carries (once per item and operation),
        /// and the fetch's time limit counts from here (kept in the Op: vanilla resets the objective).
        /// </summary>
        internal static void Fetching(Op op, Character m, Identifier? id, double now)
        {
            int have = id is Identifier carried ? Carried(m, carried) : 0;
            if (id == op.FetchId)
            {
                // One more of the same (a second suture) is a new fetch: its time counts from the last one brought.
                if (have > op.FetchHave) { (op.FetchHave, op.FetchSince, op.FetchStarted) = (have, now, now); }
                return;
            }
            (op.FetchId, op.FetchSince, op.FetchHave) = (id, now, have);
            if (id is not Identifier item)
            {
                op.FetchStarted = double.NaN;
                return;
            }
            if (double.IsNaN(op.FetchStarted)) { op.FetchStarted = now; }
            if (fetchSaid.Count > 64) { fetchSaid.Clear(); }
            if (!fetchSaid.TryGetValue(op, out var said)) { fetchSaid[op] = said = new HashSet<Identifier>(); }
            if (!said.Add(item)) { return; }
            DebugConsole.NewMessage($"[CWP 手術] {m.Name} {(op.Progress.Opened.Count > 0 ? "縫合前" : "開刀前")}去拿 {ItemName(item)}（身上 {Carried(m, item)} 個" +
                $"{(Settings.Kit && MedicalKnowledge.SurgeryRules?.KitTools.Contains(item) == true ? $"，手術包 {Carried(m, MedicalKnowledge.SurgeryRules.Kit)} 個" : "")}）", Color.LightBlue);
        }

        /// <summary>The fetch of this item has run longer than <paramref name="limit"/> seconds.</summary>
        internal static bool FetchOverdue(Op op, Identifier id, double now, double limit) => op.FetchId == id && now - op.FetchSince > limit;

        /// <summary>The run of fetches (whatever items, in turn) has gone on for twice <paramref name="limit"/> seconds.</summary>
        internal static bool FetchStuck(Op op, double now, double limit) => !double.IsNaN(op.FetchStarted) && now - op.FetchStarted > limit * 2.0;

        /// <summary>The items asked for in this run ("縫線、手術包").</summary>
        internal static string FetchIds(Op op) =>
            fetchSaid.TryGetValue(op, out var said) && said.Count > 0 ? string.Join("、", said.Select(ItemName)) : op.FetchId is Identifier id ? ItemName(id) : "?";
    }
}
