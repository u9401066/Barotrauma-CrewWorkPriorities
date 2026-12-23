using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// Everything the commands work from: the source, the class of every static field (crews.txt), what the round's resets do to
    /// it (Rounds) and what was decided about the rest (rounds.txt).
    /// </summary>
    internal sealed class State
    {
        public readonly Facts Facts;
        public readonly Classifier Classifier;
        public readonly Decisions Decisions;
        /// <summary>Every field's verdict, by file and line.</summary>
        public readonly List<Verdict> All;
        /// <summary>The fields that are a crew's.</summary>
        public readonly List<Verdict> Crew;
        private readonly Dictionary<Field, Verdict> verdicts;
        private readonly Lazy<Rounds> rounds;

        /// <param name="rsp">The .rsp file build.ps1 writes.</param>
        /// <param name="folder">tools/crews: crews.txt and rounds.txt.</param>
        public State(string rsp, string folder)
        {
            Facts = new Facts(new Source(rsp));
            Classifier = new Classifier(Facts, Path.Combine(folder, "crews.txt"));
            Decisions = new Decisions(Path.Combine(folder, "rounds.txt"));
            All = Facts.Fields.Values.Select(Classifier.Of).OrderBy(v => v.Field.File, StringComparer.Ordinal).ThenBy(v => v.Field.Line).ThenBy(v => v.Field.Key, StringComparer.Ordinal).ToList();
            Crew = All.Where(v => v.Crews).ToList();
            verdicts = All.ToDictionary(v => v.Field);
            rounds = new Lazy<Rounds>(() => new Rounds(Facts));
        }

        public Source Source => Facts.Source;
        public Rounds Rounds => rounds.Value;
        public Verdict Of(Field field) => verdicts[field];

        /// <summary>A crew's state (or a guess that it is the world's) that is still a static field: what the ratchet counts.</summary>
        public IEnumerable<Verdict> Static => All.Where(v => v.Field.State.Length == 0 && (v.Crews || v.Class == Class.Shared && v.Sure == 1));

        /// <summary>"new" at every round start, or kept for the "session".</summary>
        public string Lives(Field field) => Decisions.Session(field) ? "session" : "round";
    }
}
