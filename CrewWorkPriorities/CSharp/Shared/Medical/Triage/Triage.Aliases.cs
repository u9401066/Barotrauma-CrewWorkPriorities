// 2.22.7 (K3, carried over from 2.22.6: ROADMAP 2.22.7 "From 2.22.6"): the vital signs read the adapters' affliction aliases
// (MedicalKnowledge.ConceptSet, Foundation/Compatibility/Facts/AfflictionAliases). An affliction another body mod declares as
// "bleeding" or "organ" becomes a sign with the thresholds of its concept's first literal row (bleeding: internalbleeding;
// organ: pneumothorax), without what holds that row (a needle, a tourniquet: the alias's own holder is not known). Neurotrauma
// declares only identifiers that are rows already, so with it the rows are exactly Signs (behaviour-equal). The table has no
// fracture row, so the fracture concept adds none (a fracture is not a vital sign here; surgery reads its rows from medical.xml).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7: the signs with the adapters' aliases (Signs plus one row per aliased affliction).</summary>
    internal static partial class Triage
    {
        private static readonly Identifier[] BleedingLiteral =
        {
            "internalbleeding".ToIdentifier(), "aorticrupture".ToIdentifier(), "carotidarterialcut".ToIdentifier(), "arterialcut".ToIdentifier(),
        };
        private static readonly Identifier[] OrganLiteral = { "pneumothorax".ToIdentifier(), "tamponade".ToIdentifier(), "stroke".ToIdentifier() };
        /// <summary>Every row's identifier (an alias that is already a row is not added again).</summary>
        private static Identifier[] rowIds;
        /// <summary>The concept sets the rows were built from (a new round's sets are new arrays: the rows are built again).</summary>
        private static ref Identifier[] bleedingSeen => ref Mine.bleedingSeen;
        private static ref Identifier[] organSeen => ref Mine.organSeen;
        /// <summary>The rows in use (Signs while no adapter adds an alias).</summary>
        private static ref Sign[] rows => ref Mine.rows;

        /// <summary>
        /// The signs in use: <see cref="Signs"/> plus a row per affliction an adapter declared as bleeding or organ that is not a
        /// row yet (2.22.7). Built when the round's concept sets change; no allocation otherwise.
        /// </summary>
        internal static Sign[] Rows
        {
            get
            {
                rowIds ??= Ids(Signs);
                var bleeding = MedicalKnowledge.ConceptSet("triage.signs.bleeding", "bleeding", BleedingLiteral, rowIds);
                var organ = MedicalKnowledge.ConceptSet("triage.signs.organ", "organ", OrganLiteral, rowIds);
                if (rows != null && ReferenceEquals(bleeding, bleedingSeen) && ReferenceEquals(organ, organSeen)) { return rows; }
                bleedingSeen = bleeding;
                organSeen = organ;
                var built = new List<Sign>(Signs);
                AddAliases(built, bleeding, BleedingLiteral);
                AddAliases(built, organ, OrganLiteral);
                var next = built.Count == Signs.Length ? Signs : built.ToArray();
                if (rows != null && !ReferenceEquals(next, rows))
                {
                    // The sampled ids and their history follow the rows (the arrays are indexed by them).
                    sampled = null;
                    signHistory.Clear();
                    vitals.Clear();
                }
                rows = next;
                return rows;
            }
        }

        /// <summary>The rows' identifiers.</summary>
        private static Identifier[] Ids(Sign[] signs)
        {
            var ids = new Identifier[signs.Length];
            for (int i = 0; i < signs.Length; i++) { ids[i] = signs[i].Id.ToIdentifier(); }
            return ids;
        }

        /// <summary>One row per aliased affliction of <paramref name="set"/> beyond the literals: the first literal's thresholds, its own name.</summary>
        private static void AddAliases(List<Sign> into, Identifier[] set, Identifier[] literals)
        {
            if (set.Length == literals.Length) { return; }
            Sign template = null;
            foreach (var s in Signs)
            {
                if (s.Id == literals[0].Value) { template = s; break; }
            }
            if (template == null) { return; }
            for (int i = 0; i < set.Length; i++)
            {
                var id = set[i];
                if (System.Array.IndexOf(literals, id) >= 0) { continue; }
                string name = AfflictionPrefab.Prefabs.TryGet(id, out var prefab) && prefab.Name?.Value is string n && n.Length > 0 ? n : id.Value;
                into.Add(new Sign
                {
                    Id = id.Value, Name = name, Serious = template.Serious, Critical = template.Critical, Acute = template.Acute,
                    Irreversible = template.Irreversible, Operate = template.Operate, RisingAcute = template.RisingAcute, Grows = template.Grows,
                    Breath = template.Breath, Arrest = template.Arrest, AirDriven = template.AirDriven,
                });
            }
        }
    }
}
