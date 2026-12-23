// 2.26.0 (package E, X1): a temporary hold is no cure. Play 12-21 to 12-23: a crew member walked about with broken ribs for three evenings
// and said so himself, while every ward round with a working scanner reported "nobody has anything": he wore a bandage, medical.xml's
// temporary treatment for them, and NeedsCare (who does a rescuer go to?) also decided what the diagnosis names. A hold with a "then" is an
// open case now: named with what comes next, and when that is an operation, what the operation still lacks is missing like any medicine:
// made, bought or found through the medic's list (MedBrief.MissingNow, MedBrief.SayMissing). Who treats whom is as before.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Open cases: what is only held for now, and the operations that can wait until the boat is in port (2.26.0, X1).</summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>
        /// Held for now by a temporary remedy that names what comes after it (medical.xml temporary="true" then="…": the bandage on broken
        /// ribs, a tourniquet, saline): nobody has to go there now, but it isn't treated.
        /// </summary>
        internal static bool OpenCase(Affliction a, CharacterHealth health)
        {
            if (a.Prefab.IsBuff || Ignored(a.Identifier) || Of(a.Identifier) is not Condition c || BloodBank.ExemptFrom(health.Character, a)) { return false; }
            foreach (var r in c.Remedies)
            {
                if (OnlyHeld(r) && Enough(r, health) && StandingFor(r, health, a) == Fit.Given) { return true; }
            }
            return false;
        }

        private static bool OnlyHeld(Remedy r) => r.Temporary && r.Then.Length > 0 && r.Effect > 0f && r.Source != Source.Declared;

        /// <summary>
        /// The affliction is one an operation cures that can wait (&lt;Operation elective="true"&gt;, from its strength on): an awake bot is
        /// called to the table for it when the boat is docked and calm (Surgery.Elective.cs).
        /// </summary>
        internal static bool ElectiveOperation(Affliction a) => a != null && Operations.Any(o => o.Elective && a.Strength >= o.From && o.Afflictions.Contains(a.Identifier));

        /// <summary>
        /// Into the finding: what the operation it waits for still lacks, for something only held for now, or for one that can wait. The
        /// others (a stopped heart, a full chest) are the crisis craft's (MedicalCrafting.SurgeryBlocks).
        /// </summary>
        private static void AddLacking(Finding finding, Character patient, Character medic, bool held)
        {
            var a = finding.Affliction;
            var lacks = new List<Identifier>();
            if (!(held ? Operated(a) : ElectiveOperation(a)) || Surgery.Lacks(patient, medic, a, lacks) == 0) { return; }
            finding.Missing = finding.Missing.Concat(lacks).Distinct().ToList();
            finding.Problem += $"，還缺{string.Join("、", lacks.Take(3).Select(ShortName))}";
        }
    }
}
