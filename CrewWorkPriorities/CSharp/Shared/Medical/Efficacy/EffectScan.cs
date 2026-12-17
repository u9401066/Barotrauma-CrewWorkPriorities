using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.2 (§21.4): one reading of what an item's loaded effects really lower, used both when a managed rescuer chooses
    /// (<see cref="Refuses"/>, switch &lt;CareFixes effectcheck&gt;) and by the medicine self-check (DevTest S1–S4), so
    /// nothing is mirrored. Read from the game's own StatusEffect objects (an instance's, else the prefab's definition loaded
    /// by vanilla's loader), never from CWP's XML reading. A <c>duration</c> effect counts like any other: vanilla keeps it
    /// in StatusEffect.DurationList and applies its ReduceAffliction each frame for the duration
    /// (Barotrauma/BarotraumaShared/SharedSource/StatusEffects/StatusEffect.cs:19 DurationListElement, :3270 UpdateAll @
    /// v1.15.40.0, Ref R13). Where an effect lands: ItemComponent.ApplyStatusEffects turns a target-Character effect without
    /// UseTarget onto the user when there is one (ItemComponent.cs:1061 @ v1.15.40.0, Ref R13), so such an effect helps a
    /// patient only when the patient uses it on himself.
    /// </summary>
    internal static class EffectScan
    {
        /// <summary>The game's own effects per item prefab, for the round.</summary>
        private static readonly Dictionary<Identifier, List<StatusEffect>> effects = new Dictionary<Identifier, List<StatusEffect>>();
        /// <summary>(item, affliction) → (lowers it on the patient, lowers it only on the user), for the round.</summary>
        private static readonly Dictionary<(Identifier, Identifier), (bool Patient, bool User)> known = new Dictionary<(Identifier, Identifier), (bool, bool)>();
        /// <summary>(item, affliction) pairs refused this round because the effects don't lower the affliction (the summary).</summary>
        private static readonly HashSet<(Identifier, Identifier)> refused = new HashSet<(Identifier, Identifier)>();
        /// <summary>(item, affliction) pairs refused this round by an adapter's treatment fact (only on oneself, not for it, not at all).</summary>
        private static readonly HashSet<(Identifier, Identifier)> declined = new HashSet<(Identifier, Identifier)>();

        /// <summary>Forgets the effects read (a new round loads the items again) and the counts.</summary>
        internal static void Reset()
        {
            effects.Clear();
            known.Clear();
            checks.Clear();
            refused.Clear();
            declined.Clear();
        }

        /// <summary>The counts for the medical summary ("效果不對而不選 N、整合事實不選 M"; "" when none).</summary>
        internal static string Summary() =>
            refused.Count + declined.Count == 0 ? "" : $"選藥時效果不對而不選 {refused.Count} 組、整合事實不選 {declined.Count} 組（物品×病症）";

        /// <summary>
        /// Whether the item lowers the affliction (its id or type, or a marker it adds whose effects lower it or give
        /// resistance to it) on the patient, and whether only on its user. Cached for the round.
        /// </summary>
        internal static (bool Patient, bool User) Lowers(ItemPrefab prefab, AfflictionPrefab p)
        {
            if (prefab == null || p == null) { return (false, false); }
            var key = (prefab.Identifier, p.Identifier);
            if (known.TryGetValue(key, out var hit)) { return hit; }
            bool onPatient = false, onUser = false;
            foreach (var se in EffectsOf(prefab))
            {
                if (se.Type is not (ActionType.OnUse or ActionType.OnSuccess or ActionType.OnFailure or ActionType.OnTreatment)) { continue; }
                bool patient = se.HasTargetType(StatusEffect.TargetType.UseTarget) || se.HasTargetType(StatusEffect.TargetType.Limb) ||
                    se.HasTargetType(StatusEffect.TargetType.AllLimbs) || se.HasTargetType(StatusEffect.TargetType.NearbyCharacters);
                bool user = !patient && se.HasTargetType(StatusEffect.TargetType.Character);
                if (!patient && !user) { continue; }
                if (!Hits(se, p) && !(patient && ByMarker(se, p))) { continue; }
                if (patient) { onPatient = true; } else { onUser = true; }
            }
            if (known.Count > 4096) { known.Clear(); }
            return known[key] = (onPatient, onUser);
        }

        /// <summary>The effect lowers the affliction: ReduceAffliction by its id or type, or the affliction itself below 0.</summary>
        internal static bool Hits(StatusEffect se, AfflictionPrefab p) =>
            se.ReduceAffliction.Any(r => r.AfflictionIdentifier == p.Identifier || r.AfflictionIdentifier == p.AfflictionType) ||
            se.Afflictions.Any(a => a != null && a.Strength < 0f && a.Prefab == p);

        /// <summary>
        /// The effect adds a marker (another affliction) whose own or periodic effects lower it, or that gives resistance to it
        /// (vanilla's antiparalysis: paralysisresistance turns the rise into a fall).
        /// </summary>
        private static bool ByMarker(StatusEffect se, AfflictionPrefab p) =>
            se.Afflictions.Any(a => a?.Prefab != null && a.Strength > 0f && a.Prefab != p &&
                (a.Prefab.Effects.SelectMany(e => e.StatusEffects).Concat(a.Prefab.PeriodicEffects.SelectMany(e => e.StatusEffects)).Any(x => Hits(x, p)) ||
                 MedicalKnowledge.Resists(a.Prefab, p)));

        /// <summary>The item's status effects as the game loaded them: an instance's, else the prefab's definition through vanilla's loader.</summary>
        internal static List<StatusEffect> EffectsOf(ItemPrefab prefab)
        {
            if (effects.TryGetValue(prefab.Identifier, out var list)) { return list; }
            list = new List<StatusEffect>();
            if (Item.ItemList.FirstOrDefault(i => !i.Removed && i.Prefab == prefab) is Item item)
            {
                foreach (var c in item.Components.Where(c => c.statusEffectLists != null)) { list.AddRange(c.statusEffectLists.Values.SelectMany(v => v)); }
            }
            else if (prefab.ConfigElement != null)
            {
                foreach (var se in prefab.ConfigElement.Elements().SelectMany(c => c.Elements()).Where(e => e.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase)))
                {
                    try { list.Add(StatusEffect.Load(se, $"CWP medcheck {prefab.Identifier}")); }
                    catch (Exception) { /* a definition vanilla can't load does nothing in play either */ }
                }
            }
            return effects[prefab.Identifier] = list;
        }

        /// <summary>
        /// The effect check passes for this use: the effects lower it on the patient, or on the user when the user is the
        /// patient (self-use of a target-Character remedy: the 12-17 foam). The S4 rule and the choice filter both ask this.
        /// </summary>
        internal static bool LowersHere(ItemPrefab prefab, AfflictionPrefab p, Character user, Character patient)
        {
            var (onPatient, onUser) = Lowers(prefab, p);
            return onPatient || (onUser && user != null && user == patient);
        }

        /// <summary>
        /// For a managed rescuer's choice: the item is not to be used for the affliction on this patient. An adapter's fact
        /// (<see cref="TreatmentFacts"/>: avoided, never for it, only on oneself and this is someone else), or (effectcheck) a
        /// declaration only (another mod's SuitableTreatment, or a medical.xml row expanded by type) whose loaded effects
        /// don't lower it here (<see cref="LowersHere"/>). An item CWP knows otherwise (a medical.xml row by id, Neurotrauma,
        /// learnt, derived from its effects), one Neurotrauma runs code for, and a step's maker are left alone.
        /// </summary>
        internal static bool Refuses(Identifier item, AfflictionPrefab p, Character user, Character patient)
        {
            if (Declines(item, p.Identifier, user, patient))
            {
                if (declined.Count < 4096) { declined.Add((item, p.Identifier)); }
                return true;
            }
            if (!Unproven(item, p, user, patient)) { return false; }
            if (refused.Count < 4096) { refused.Add((item, p.Identifier)); }
            return true;
        }

        /// <summary>
        /// (effectcheck) A declaration only, whose loaded effects don't lower the affliction here (<see cref="Refuses"/>
        /// without counting; the missing-medicine reasons ask it too).
        /// </summary>
        internal static bool Unproven(Identifier item, AfflictionPrefab p, Character user, Character patient)
        {
            if (!Fixes.EffectCheck.On || p == null) { return false; }
            var key = (item, p.Identifier);
            if (!checks.TryGetValue(key, out var v))
            {
                v = Verdict(item, p);
                if (checks.Count > 4096) { checks.Clear(); }
                checks[key] = v;
            }
            return v.Checked && !v.Patient && !(v.User && user != null && user == patient);
        }

        /// <summary>(item, affliction) → whether the check applies, and where the effects lower it; for the round (the choice asks it for every item).</summary>
        private static readonly Dictionary<(Identifier, Identifier), (bool Checked, bool Patient, bool User)> checks = new Dictionary<(Identifier, Identifier), (bool, bool, bool)>();

        /// <summary>
        /// The check applies to a declaration only (not an item CWP knows otherwise for it, Neurotrauma's coded ones, nor a
        /// step's maker); with it, where the loaded effects lower the affliction.
        /// </summary>
        private static (bool Checked, bool Patient, bool User) Verdict(Identifier item, AfflictionPrefab p)
        {
            if (!ItemPrefab.Prefabs.TryGet(item, out var prefab) || Derivation.Coded(item) || MedicalKnowledge.IsMaker(item)) { return (false, true, true); }
            if (MedicalKnowledge.Of(p.Identifier) is MedicalKnowledge.Condition c)
            {
                foreach (var r in c.Remedies)
                {
                    if (r.Item == item && r.Effect > 0f && r.Source != MedicalKnowledge.Source.Declared && r.ByType.IsEmpty) { return (false, true, true); }
                }
            }
            var (onPatient, onUser) = Lowers(prefab, p);
            return (true, onPatient, onUser);
        }

        /// <summary>An adapter's treatment fact keeps bots from this use (avoided, never for it, only on oneself and this is someone else).</summary>
        internal static bool Declines(Identifier item, Identifier affliction, Character user, Character patient) =>
            TreatmentFacts.Count > 0 &&
            (TreatmentFacts.Avoid(item) || TreatmentFacts.NotFor(item, affliction) || (TreatmentFacts.SelfOnly(item) && (user == null || user != patient)));
    }
}
