// 2.22.10 (K1, SPEC-2.22.10 §3.13, D-10.18): a spec as a document. tools/replay "machines --diagrams <out.json>" writes one
// MachineDoc per MachineCatalog spec (with its Mermaid stateDiagram-v2); tools/docgen.py (K4) turns them into
// docs/generated/MACHINES.md. Pure: BCL only, no game type, no static state.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>One state of a <see cref="MachineDoc"/>: its id (the enum name), zh-TW name, kind, timeout, dwell and holder.</summary>
    internal sealed class MachineDocState
    {
        /// <summary>The enum name (the diagram's node id).</summary>
        public string Id { get; set; } = "";
        /// <summary>Its Traditional Chinese name (the id when it has none).</summary>
        public string Zh { get; set; } = "";
        /// <summary>Its kind: Ground, Held, Timed, Watched or Terminal.</summary>
        public string Kind { get; set; } = "";
        /// <summary>Seconds: a Timed state's timeout, a Watched state's horizon; null for the other kinds.</summary>
        public float? Seconds { get; set; }
        /// <summary>Where a Timed state's timeout goes (null for the other kinds).</summary>
        public string OnTimeout { get; set; }
        /// <summary>Seconds a run stays at least before a non-preempting event moves it (0: none).</summary>
        public float Dwell { get; set; }
        /// <summary>Who holds a Held state ("玩家命令"); empty otherwise.</summary>
        public string Holder { get; set; } = "";
    }

    /// <summary>One transition of a <see cref="MachineDoc"/>.</summary>
    internal sealed class MachineDocEdge
    {
        /// <summary>The state it leaves.</summary>
        public string From { get; set; } = "";
        /// <summary>The event (its enum name).</summary>
        public string Event { get; set; } = "";
        /// <summary>The state it enters.</summary>
        public string To { get; set; } = "";
        /// <summary>The event bypasses every dwell.</summary>
        public bool Preempts { get; set; }
    }

    /// <summary>A machine spec as data for the generated docs: its states, transitions, ignore count and Mermaid diagram.</summary>
    internal sealed class MachineDoc
    {
        /// <summary>The spec's name ("出港").</summary>
        public string Name { get; set; } = "";
        /// <summary>The start state's id.</summary>
        public string Start { get; set; } = "";
        /// <summary>The states in enum order.</summary>
        public List<MachineDocState> States { get; set; } = new List<MachineDocState>();
        /// <summary>The transitions in table order.</summary>
        public List<MachineDocEdge> Edges { get; set; } = new List<MachineDocEdge>();
        /// <summary>Explicit ignore entries (per event and per pair).</summary>
        public int Ignored { get; set; }
        /// <summary>The spec's problem (empty: it holds every rule).</summary>
        public string Problem { get; set; } = "";
        /// <summary>The Mermaid stateDiagram-v2 text (no fence).</summary>
        public string Mermaid { get; set; } = "";
    }

    /// <summary>2.22.10: a spec as a document for the generated diagrams (docs/generated/MACHINES.md).</summary>
    internal sealed partial class MachineSpec<S, E>
    {
        /// <summary>
        /// 2.22.10: the spec as a <see cref="MachineDoc"/>: every state with its zh-TW name, kind, horizon and dwell, every
        /// transition with its event, and the Mermaid stateDiagram-v2 the generated docs show (timeouts drawn as edges labelled
        /// "⏱ N s", preempting events marked "!", Terminal states ending at [*]).
        /// </summary>
        public MachineDoc Doc()
        {
            var doc = new MachineDoc { Name = Name, Start = Start.ToString(), Ignored = IgnoreCount };
            foreach (var state in States)
            {
                bool has = rows.TryGetValue(state, out var row);
                var s = new MachineDocState { Id = state.ToString(), Zh = Words(state) };
                if (has)
                {
                    s.Kind = row.Kind.ToString();
                    s.Seconds = row.HasHorizon && !float.IsInfinity(row.Timeout) ? row.Timeout : (float?)null;
                    s.OnTimeout = row.Timed ? row.OnTimeout.ToString() : null;
                    s.Dwell = row.Dwell;
                    s.Holder = row.Holder;
                }
                doc.States.Add(s);
            }
            foreach (var (from, ev, to) in Edges)
            {
                doc.Edges.Add(new MachineDocEdge { From = from.ToString(), Event = ev.ToString(), To = to.ToString(), Preempts = preempts.Contains(ev) });
            }
            string problem = Validate();
            doc.Problem = problem ?? "";
            doc.Mermaid = Mermaid(doc);
            return doc;
        }

        /// <summary>The Mermaid stateDiagram-v2 of a doc (no fence; one line per state description and per edge).</summary>
        private static string Mermaid(MachineDoc doc)
        {
            var sb = new StringBuilder();
            sb.Append("stateDiagram-v2\n");
            sb.Append("    [*] --> ").Append(doc.Start).Append('\n');
            foreach (var s in doc.States)
            {
                sb.Append("    ").Append(s.Id).Append(" : ").Append(Clean(s.Zh)).Append(" · ").Append(s.Kind.Length > 0 ? s.Kind : "no row");
                if (s.Seconds is float seconds) { sb.Append(' ').Append(Number(seconds)).Append(" s"); }
                if (s.Dwell > 0f) { sb.Append(" · dwell ").Append(Number(s.Dwell)).Append(" s"); }
                if (s.Holder.Length > 0) { sb.Append(" · ").Append(Clean(s.Holder)); }
                sb.Append('\n');
            }
            foreach (var e in doc.Edges)
            {
                sb.Append("    ").Append(e.From).Append(" --> ").Append(e.To).Append(" : ").Append(e.Event).Append(e.Preempts ? " !" : "").Append('\n');
            }
            foreach (var s in doc.States)
            {
                if (s.OnTimeout != null && s.Seconds is float seconds) { sb.Append("    ").Append(s.Id).Append(" --> ").Append(s.OnTimeout).Append(" : ⏱ ").Append(Number(seconds)).Append(" s\n"); }
                if (s.Kind == nameof(StateKind.Terminal)) { sb.Append("    ").Append(s.Id).Append(" --> [*]\n"); }
            }
            return sb.ToString();
        }

        /// <summary>A number as the diagram shows it (invariant culture, no trailing zeros).</summary>
        private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>Text safe in a Mermaid state description (no colon, semicolon or line break, which end it).</summary>
        private static string Clean(string text) =>
            (text ?? "").Replace(':', '：').Replace(';', '；').Replace('\n', ' ').Replace('\r', ' ');
    }
}
