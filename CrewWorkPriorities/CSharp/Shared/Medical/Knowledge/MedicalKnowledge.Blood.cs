using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Blood, as the blood bank (<see cref="BloodBank"/>) needs it: Neurotrauma's blood packs, whether someone needs one
    /// now (by the blood loss rules of medical.xml and Neurotrauma's packs: from 40, or with fibrillation or cardiac
    /// arrest once there is enough blood loss for anything to be given for it at all, 30), and what a donor just drawn
    /// isn't given back for the drawn blood (a blood pack, saline, Ringer's: what treats nothing else on them).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        private static readonly Identifier BloodLoss = "bloodloss".ToIdentifier();

        /// <summary>Neurotrauma's blood packs (empty without it).</summary>
        internal static IReadOnlyCollection<Identifier> BloodPacks
        {
            get
            {
                Build();
                return bloodPacks;
            }
        }

        /// <summary>
        /// Blood types are in play (2.22.6 §3.13): Neurotrauma's code is there, or an adapter declared the BloodTypes capability.
        /// NtBridge.Present stays in the test so that a cwp_board legacy round or &lt;Integrations neurotrauma="false"&gt;
        /// (which clear the adapter's facts) keeps the transfusion logic (2.22.6 review).
        /// </summary>
        internal static bool HasBloodTypes => NtBridge.Present || Capabilities.Has(Capability.BloodTypes);

        /// <summary>One of Neurotrauma's blood packs.</summary>
        internal static bool IsBloodPackItem(Identifier item) => IsBloodPack(item);

        /// <summary>
        /// Needs a blood pack now: an entry for one of the blood packs holds (enough blood loss, or what makes it urgent:
        /// fibrillation, cardiac arrest), and there is at least as much blood loss as anything is given for (saline from
        /// 30): fibrillation with a little blood loss is something else's doing. Without Neurotrauma: never.
        /// </summary>
        internal static bool NeedsBlood(Character c)
        {
            var health = c?.CharacterHealth;
            // 2.22.6 K2 (SPEC-2.22.6 §3.13): blood packs are the BloodTypes capability's (HasBloodTypes).
            if (health == null || c.IsDead || !HasBloodTypes || Of(BloodLoss) is not Condition k) { return false; }
            float loss = Strength(health, BloodLoss);
            float least = k.Remedies.Where(r => r.Effect > 0f && r.From > 0f).Select(r => r.From).DefaultIfEmpty(0f).Min();
            if (loss <= 0f || loss < least) { return false; }
            return k.Remedies.Any(r => r.Effect > 0f && r.Source != Source.Declared && IsBloodPack(r.Item) && Enough(r, health));
        }

        /// <summary>The items given only for blood loss: blood packs and the fluids (what the reports list for it).</summary>
        internal static IEnumerable<Identifier> BloodLossItems() =>
            (Of(BloodLoss)?.Remedies.Where(r => r.Effect > 0f).Select(r => r.Item) ?? Enumerable.Empty<Identifier>()).Distinct();

        /// <summary>
        /// For a donor just drawn (<see cref="BloodBank.Exempt"/>): the item is there for the blood loss only (a blood
        /// pack, saline, Ringer's), it treats nothing else on them. Saline would also make the donor acidotic, and the
        /// next pack drawn from them tainted.
        /// </summary>
        private static bool ForDrawnBlood(Identifier item, CharacterHealth health)
        {
            if (IsBloodPack(item)) { return true; }
            if (Of(BloodLoss) is not Condition k || !k.Remedies.Any(r => r.Item == item && r.Effect > 0f)) { return false; }
            return !health.GetAllAfflictions().Any(a => a.Strength > 0f && !a.Prefab.IsBuff && a.Identifier != BloodLoss && Treats(item, a));
        }
    }
}
