using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// Everything the commands work from: the source, the class of every static field (crews.txt), which of a crew's outlive the
    /// round (rounds.txt) and what a round's start does (Rounds).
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
            Decisions = new Decisions(Path.Combine(folder, "rounds.txt"));
            Classifier = new Classifier(Facts, Path.Combine(folder, "crews.txt"), Decisions);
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

        /// <summary>The field outlives the round: it stands in a SessionState, or (not converted yet) rounds.txt says it will.</summary>
        public bool Lasts(Field field) => field.State.Length > 0 ? field.State == "SessionState" : Decisions.Session(field);

        /// <summary>Every statement of a round's start, with what is wrong with it.</summary>
        public List<Rounds.Statement> Statements => statements ??= Rounds.Statements(f => Of(f).Crews, f => Of(f).Crews && !Lasts(f));
        private List<Rounds.Statement> statements;
    }
}
