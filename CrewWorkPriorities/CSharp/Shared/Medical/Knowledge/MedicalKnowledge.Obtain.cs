using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a medic says is missing (2.21.1 醫療 hotfix). 12-09: "缺 UNSC Hemostatic Foam" about fifty times, an item that
    /// only treats whoever uses it, while ointment, which works and which the medic could have made, was never named. Now
    /// the missing list leaves out what isn't to be used (<see cref="NoUse"/>, &lt;Avoid&gt;, &lt;Ban&gt;) and names first
    /// what is easiest to get (<see cref="ObtainRank"/>), so the medic's crafting makes that. An affliction nothing is
    /// known to treat is said as such, with a console line on how to teach CWP (<see cref="UnknownNote"/>); one fed by a
    /// known source aboard says so (<see cref="Hazards.FeedingSource"/>).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        private static Dictionary<Identifier, int> obtainRanks => Mine.obtainRanks;
        private static ref double obtainAt => ref Mine.obtainAt;
        /// <summary>Afflictions whose "nothing known" console line was said (once a round: cleared with the build).</summary>
        private static readonly HashSet<Identifier> unknownSaid = new HashSet<Identifier>();

        /// <summary>
        /// How easily the item is had, best first: 0 the medic can make it from what is aboard, 1 it has a recipe but
        /// something is missing, 2 a store sells it, 3 none of those. Kept a second.
        /// </summary>
        internal static int ObtainRank(Identifier item)
        {
            double now = GameClock.Now;
            if (now < obtainAt || now - obtainAt >= 1.0)
            {
                obtainRanks.Clear();
                obtainAt = now;
            }
            if (obtainRanks.TryGetValue(item, out int known)) { return known; }
            int rank = !ItemPrefab.Prefabs.TryGet(item, out var prefab) ? 3
                : MedicalCrafting.PlanText(item) is string plan && plan != MedicalCrafting.PlanPending ? 0
                : prefab.FabricationRecipes.Count > 0 ? 1
                : prefab.CanBeBought ? 2 : 3;
            return obtainRanks[item] = rank;
        }

        /// <summary>
        /// Worth naming as missing for this patient: not ruled out (<see cref="NoUse"/>), not &lt;Avoid&gt;ed anywhere, not
        /// banned, and (2.22.8 opiateguard, FIXPLAN-1218 8M-3) not an opiate the patient may not have now (FirstAidRules.OpiateBar).
        /// </summary>
        private static bool Askable(Identifier item, Identifier affliction, Character medic, Character patient) =>
            !NoUse(item, affliction, medic, patient) && Avoided(item, null) == null && !ItemBans.Banned(item) &&
            !(Fixes.CareOpiateGuard.On && FirstAidRules.OpiateBlocked(patient?.CharacterHealth, item));

        internal static bool DeferClaim(bool declared, bool external, bool urgent, bool allEarly) =>
            declared && external && !urgent && allEarly;

        /// <summary>A missing add-on's declaration alone cannot override all verified thresholds for the same finding.</summary>
        internal static bool OptionalClaim(Remedy r, Affliction a, Character patient)
        {
            if (r.Source != Source.Declared || patient?.CharacterHealth == null || Efficacy.OriginOf(r.Item) != Efficacy.Origin.Foreign) { return false; }
            bool early = false;
            foreach (var row in RemediesFor(a.Identifier))
            {
                if (row.Source != Source.Table || IsSurgical(row) || row.From >= 999f) { continue; }
                if (row.Item == r.Item || TooLate(row, patient.CharacterHealth) || Enough(row, patient.CharacterHealth)) { return false; }
                early = true;
            }
            return DeferClaim(r.Source == Source.Declared, true, FirstAidRules.LifeCritical(patient) || Triage.WearingOff(patient), early);
        }

        /// <summary>The missing ones in the order to name them: easiest to get first, then the best.</summary>
        private static IEnumerable<Remedy> MissingOrder(IEnumerable<Remedy> missing, Affliction a, Character medic, Character patient) =>
            // Only the best few by effect are ranked by how to get them: a plan per item rebuilds the fabrication pass (review 12-09).
            missing.Where(r => Askable(r.Item, a.Identifier, medic, patient) && !OptionalClaim(r, a, patient)).OrderByDescending(r => r.Effect).Take(4)
                .OrderBy(r => ObtainRank(r.Item)).ThenByDescending(r => r.Effect);

        /// <summary>
        /// Nothing known treats it (and medical.xml has no &lt;Chronic&gt; for it): what the medic says, and once a round a
        /// console line on how to teach CWP.
        /// </summary>
        private static string UnknownNote(Condition c)
        {
            if (unknownSaid.Add(c.Prefab.Identifier))
            {
                Log.Problem(LogArea.Medical, $"[CWP 醫療] 沒有已知治法：{c.Prefab.Identifier}（{c.Mod}）— 可以在 medical.xml 寫 <Treat> 或 <Chronic>", Color.Orange);
            }
            return "CWP 不知道船上有什麼能治，我先處理別的；請告訴我們要用什麼";
        }
    }
}
