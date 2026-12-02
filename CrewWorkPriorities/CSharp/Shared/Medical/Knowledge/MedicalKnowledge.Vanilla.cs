using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The knowledge put to use by vanilla's first aid (which fetches, walks, does CPR and applies items well enough):
    /// - every affliction's treatment list (rebuilt by vanilla each round from the items' own SuitableTreatment) also
    ///   gets what medical.xml and Neurotrauma add, so a rescuer looks for a cast, a tourniquet or an AED too;
    /// - per patient, a treatment whose conditions don't hold is dropped: the wrong limb, something missing that has to
    ///   be there first (a bandage under the cast, an opened chest for drainage), something there that mustn't be, an
    ///   &lt;Avoid&gt; (never a tourniquet on the head), and blood packs other than O- (nobody has checked the blood type);
    /// - an affliction Neurotrauma keeps away from vanilla bots (treatment threshold above its maximum, such as an arterial
    ///   cut) is treated when a known remedy's conditions hold;
    /// - when a managed rescuer is done, what is left that it can't handle is said once: surgery, or nothing known.
    /// The items' own lists are left as they are (cwp_medical tells declared from added).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>&lt;Medical&gt;: how bots use the medical knowledge.</summary>
        internal static class Settings
        {
            /// <summary>Bots use medical.xml and Neurotrauma's own tables, not only the items' declared treatments.</summary>
            public static bool Use = true;
            /// <summary>Only O- blood until a medic has checked the blood type.</summary>
            public static bool SafeBlood = true;
            /// <summary>Say what is left that the rescuer can't treat.</summary>
            public static bool Leftovers = true;
            /// <summary>A free medic makes kit items the fabricator can make from what is aboard.</summary>
            public static bool Craft = true;

            public static void Load(SectionReader r)
            {
                Use = r.Bool("enabled", true);
                SafeBlood = r.Bool("safeblood", true);
                Leftovers = r.Bool("leftovers", true);
                KitCount = (int)r.Float("kit", 2f, 0f, 20f);
                Craft = r.Bool("craft", true);
            }
        }

        private static readonly string[] SurgicalStates = { "retractedskin", "drilledbones", "surgeryincision", "clampedbleeding" };
        private static readonly Dictionary<Character, double> leftoverSaid = new Dictionary<Character, double>();
        /// <summary>Patient and item pairs this round: treatments added for what Neurotrauma keeps from bots, and dropped.</summary>
        private static readonly HashSet<(Character, Identifier)> added = new HashSet<(Character, Identifier)>(), dropped = new HashSet<(Character, Identifier)>();

        private static bool Active => Settings.Use && Config.Enabled && Config.IsAuthority;

        /// <summary>Vanilla's own list for this affliction, plus what CWP knows besides the items' declarations.</summary>
        public static void RefreshPostfix(AfflictionPrefab __instance)
        {
            try
            {
                if (!Active || Of(__instance.Identifier) is not Condition c) { return; }
                var list = __instance.TreatmentSuitabilities;
                foreach (var r in c.Remedies)
                {
                    if (r.Source == Source.Declared || r.Effect <= 0f) { continue; }
                    if (!list.TryGetValue(r.Item, out float had) || had < r.Effect) { list = list.SetItem(r.Item, r.Effect); }
                }
                if (list != __instance.TreatmentSuitabilities)
                {
                    __instance.TreatmentSuitabilities = list;
                    __instance.HasTreatments = true;
                }
            }
            catch (Exception e) { ModLog.Error("MedicalKnowledge.Refresh", e); }
        }

        /// <summary>How well the item treats this affliction: its declaration, else what CWP knows.</summary>
        public static void SuitabilityPostfix(AfflictionPrefab __instance, Item item, ref float __result)
        {
            if (__result > 0f || item == null || !Active) { return; }
            try
            {
                if (Of(__instance.Identifier) is not Condition c) { return; }
                foreach (var r in c.Remedies)
                {
                    if (r.Source != Source.Declared && r.Item == item.Prefab.Identifier && r.Effect > __result) { __result = r.Effect; }
                }
            }
            catch (Exception e) { ModLog.Error("MedicalKnowledge.Suitability", e); }
        }

        /// <summary>
        /// For a managed rescuer, from <see cref="FirstAidRules.CriticalTreatmentPostfix"/>: adds what Neurotrauma keeps
        /// from vanilla bots, then drops whatever mustn't be used on this patient and limb.
        /// </summary>
        public static void Adjust(CharacterHealth health, Dictionary<Identifier, float> suitability, Limb limb)
        {
            if (!Active) { return; }
            var patient = health.Character;
            // In a stasis bag (medical.xml <Hold>): nothing works on a paused patient, so nothing is used.
            if (OnHold(patient) != null)
            {
                suitability.Clear();
                return;
            }
            var on = Present(health, limb).ToList();
            // No limb: the whole patient (what to fetch). Limb rules only apply when a limb is given (a tourniquet is
            // never for the torso, but it is for this patient's leg: without this it was never fetched).
            LimbType? where = limb?.type;
            // Kept from vanilla bots by a treatment threshold above the maximum: treated when a known remedy allows it.
            foreach (var a in on)
            {
                if (a.Prefab.IsBuff || a.Prefab.TreatmentThreshold <= a.Prefab.MaxStrength || Of(a.Identifier) is not Condition c) { continue; }
                foreach (var r in c.Remedies)
                {
                    if (r.Source == Source.Declared || r.Effect <= 0f || !Holds(r, health, on, where)) { continue; }
                    suitability[r.Item] = suitability.GetValueOrDefault(r.Item) + r.Effect * a.Strength / 100f;
                    added.Add((patient, r.Item));
                }
            }
            foreach (var item in suitability.Keys.ToList())
            {
                if (suitability[item] <= 0f) { continue; }
                // Blood: compatible with a type somebody checked, the same type first; O- only while nobody knows it.
                float fit = Settings.SafeBlood && IsBloodPack(item) ? BloodTypes.Fit(item, patient) : 1f;
                if (fit > 0f && fit < 1f) { suitability[item] *= fit; }
                string why = Avoided(item, where) is string avoid ? avoid
                    : fit <= 0f ? "血型不合或還沒驗"
                    : Blocked(item, health, on, where);
                if (why == null) { continue; }
                suitability.Remove(item);
                dropped.Add((patient, item));
            }
        }

        /// <summary>
        /// The afflictions on this limb (all of them when no limb is given), buffs included: what a treatment needs first
        /// or mustn't meet is often one (Neurotrauma's "bandaged" under a cast), so without them a cast never went on.
        /// </summary>
        private static IEnumerable<Affliction> Present(CharacterHealth health, Limb limb) =>
            health.GetAllAfflictions().Where(a => a.Strength > 0f &&
                (limb == null || !a.Prefab.LimbSpecific || health.GetAfflictionLimb(a) == limb));

        /// <summary>Why not (null: fine): the item's known remedies for what is there all fail their conditions.</summary>
        private static string Blocked(Identifier item, CharacterHealth health, List<Affliction> on, LimbType? where)
        {
            bool any = false;
            foreach (var a in on)
            {
                if (Of(a.Identifier) is not Condition c) { continue; }
                foreach (var r in c.Remedies)
                {
                    if (r.Item != item || r.Source == Source.Declared || r.Effect <= 0f) { continue; }
                    if (Holds(r, health, on, where)) { return null; }
                    any = true;
                }
            }
            return any ? "條件不符" : null;
        }

        private static bool Holds(Remedy r, CharacterHealth health, List<Affliction> on, LimbType? where)
        {
            if (r.Limb.Length > 0 && where.HasValue && !LimbMatches(r.Limb, where.Value)) { return false; }
            foreach (var id in Split(r.Requires)) { if (!on.Any(a => a.Identifier == id)) { return false; } }
            foreach (var id in Split(r.Forbids)) { if (on.Any(a => a.Identifier == id)) { return false; } }
            // Not for a little of it (a whole blood pack for 10 blood loss), unless something urgent is there.
            if (r.From > 0f && health.GetAllAfflictions().Where(a => a.Identifier == r.For).Select(a => a.Strength).DefaultIfEmpty(0f).Max() < r.From &&
                !Split(r.OrWith).Any(id => health.GetAllAfflictions().Any(a => a.Identifier == id && a.Strength > 0f))) { return false; }
            return true;
        }

        private static IEnumerable<Identifier> Split(string ids) =>
            ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.ToIdentifier());

        private static bool IsBloodPack(Identifier item) => NtBridge.Present && NtBridge.BloodPacks().Any(p => p == item.Value);

        /// <summary>Needs an opened patient: surgery comes first.</summary>
        private static bool IsSurgical(Remedy r) =>
            Split(r.Requires).Any(id => SurgicalStates.Contains(id.Value)) || r.Skill.StartsWith("surgery", StringComparison.OrdinalIgnoreCase);

        /// <summary>When a managed rescuer is done: what is left that it can't treat, said once in a while per patient.</summary>
        public static void RescueDonePostfix(AIObjectiveRescue __instance, bool __result)
        {
            try
            {
                if (!__result || !Active || !Settings.Leftovers) { return; }
                var patient = __instance.Target;
                var medic = __instance.character;
                if (patient == null || patient.IsDead || patient.Removed || !Config.IsManagedBot(medic)) { return; }
                double now = Timing.TotalTime;
                if (leftoverSaid.TryGetValue(patient, out double last) && now - last < 180.0) { return; }
                var left = Leftovers(patient, medic);
                if (left == null) { return; }
                leftoverSaid[patient] = now;
                string who = patient == medic ? "我" : patient.DisplayName;
                DebugConsole.NewMessage($"[CWP 醫療] {medic.Name} 處理完 {patient.Name}，還剩：{left}", Color.Orange);
                Speech.Say(medic, Talk.Report, Topic.Medic, $"{who}身上我能處理的都處理了，還有{left}。", $"cwpleftover{patient.ID}", 180f);
            }
            catch (Exception e) { ModLog.Error("MedicalKnowledge.Leftovers", e); }
        }

        /// <summary>
        /// What a medic can see is still wrong and why it stays (null: nothing worth saying): nothing it could use on
        /// it now (asked like vanilla asks, with this medic's filters), and why: surgery, nothing known, or another step
        /// first (a bandage under a cast).
        /// </summary>
        internal static string Leftovers(Character patient, Character medic)
        {
            var parts = new List<string>();
            var health = patient.CharacterHealth;
            var usable = new Dictionary<Identifier, float>();
            foreach (var a in health.GetAllAfflictions().Where(a => a.Strength >= 5f).OrderByDescending(a => a.Strength))
            {
                if (Of(a.Identifier) is not Condition c || !c.Matters || c.Hidden || (c.Danger <= 0f && a.Strength < 20f)) { continue; }
                health.GetSuitableTreatments(usable, medic, health.GetAfflictionLimb(a), ignoreHiddenAfflictions: false, checkTreatmentThreshold: true, checkTreatmentSuggestionThreshold: false);
                if (usable.Any(p => p.Value > 0f && Treats(p.Key, a) && Aboard(p.Key))) { continue; }
                var helping = c.Remedies.Where(r => r.Effect > 0f).ToList();
                var present = health.GetAllAfflictions().Where(x => x.Strength > 0f).Select(x => x.Identifier).ToHashSet();
                var first = helping.FirstOrDefault(r => !IsSurgical(r) && Aboard(r.Item) && Split(r.Requires).Any(id => !present.Contains(id)));
                var missing = helping.Where(r => !IsSurgical(r) && !Aboard(r.Item)).Select(r => ItemName(r.Item)).Distinct().Take(2).ToList();
                string need = helping.Count == 0 ? "不知道怎麼治"
                    : first != null ? $"要先有 {string.Join("、", Split(first.Requires).Where(id => !present.Contains(id)).Select(Name))} 才能用 {ItemName(first.Item)}"
                    : missing.Count > 0 ? $"船上沒有 {string.Join("、", missing)}{(helping.Any(IsSurgical) ? "，不然要開刀" : "")}"
                    : helping.Any(IsSurgical) ? "要開刀" : "要先做別的處置";
                parts.Add($"{a.Prefab.Name.Value} {a.Strength:0}（{need}）");
                if (parts.Count >= 3) { break; }
            }
            return parts.Count > 0 ? string.Join("、", parts) : null;
        }

        /// <summary>One is aboard our sub or on one of us (bags too).</summary>
        private static bool Aboard(Identifier item) =>
            Item.ItemList.Any(i => !i.Removed && i.Prefab.Identifier == item &&
                (WorldState.IsCrewSub(i.Submarine) || (i.GetRootInventoryOwner() is Character owner && owner.IsOnPlayerTeam)));

        private static string Name(Identifier affliction) => AfflictionPrefab.Prefabs.TryGet(affliction, out var p) ? p.Name.Value : affliction.Value;

        /// <summary>The item works on this affliction: declared, or known to CWP.</summary>
        private static bool Treats(Identifier item, Affliction a) =>
            (ItemPrefab.Prefabs.TryGet(item, out var prefab) && Math.Max(prefab.GetTreatmentSuitability(a.Identifier), prefab.GetTreatmentSuitability(a.Prefab.AfflictionType)) > 0f) ||
            (Of(a.Identifier)?.Remedies.Any(r => r.Item == item && r.Effect > 0f) ?? false);

        /// <summary>
        /// Something on them a medic would treat: at least 10 strong, not a symptom, and something is known to treat it
        /// (with Neurotrauma, wounds such as an arterial cut take no vitality, so vitality alone misses them).
        /// </summary>
        public static bool NeedsCare(Character c) =>
            Active && c?.CharacterHealth != null && !c.IsDead && OnHold(c) == null && c.CharacterHealth.GetAllAfflictions().Any(a => NeedsCare(a, c.CharacterHealth));

        /// <summary>
        /// Worth treating: 10 or more (and at least its treatment threshold), not a symptom, and something known treats it.
        /// One kept from vanilla bots (threshold above its maximum: a bandage, a tourniquet or a cast that is on) only counts
        /// when CWP knows a treatment of its own for it (the arterial cut), so nobody cuts a bandage off.
        /// </summary>
        private static bool NeedsCare(Affliction a, CharacterHealth health)
        {
            if (a.Prefab.IsBuff || a.Strength < 10f || Of(a.Identifier) is not Condition k || k.Symptom) { return false; }
            bool suppressed = a.Prefab.TreatmentThreshold > a.Prefab.MaxStrength;
            if (!suppressed && a.Strength < a.Prefab.TreatmentThreshold) { return false; }
            // A declaration is replaced by CWP's own entry for the same item (which may only start at some strength).
            return k.Remedies.Any(r => r.Effect > 0f && (!suppressed || r.Source != Source.Declared) &&
                !(r.Source == Source.Declared && k.Remedies.Any(o => o.Source != Source.Declared && o.Item == r.Item)) &&
                (r.From <= 0f || a.Strength >= r.From || Split(r.OrWith).Any(id => health.GetAllAfflictions().Any(x => x.Identifier == id && x.Strength > 0f))));
        }

        /// <summary>The rescuer has something it could still give (asked like vanilla asks, with its filters).</summary>
        public static bool CanTreat(Character patient, Character medic)
        {
            var usable = new Dictionary<Identifier, float>();
            patient.CharacterHealth.GetSuitableTreatments(usable, medic, null, ignoreHiddenAfflictions: false, checkTreatmentThreshold: true, checkTreatmentSuggestionThreshold: false);
            return usable.Any(p => p.Value > 0f && Aboard(p.Key));
        }

        public static string UseSummary() =>
            !Settings.Use ? "醫療知識：bot 只用物品自己宣告的治療" : $"醫療知識：bot 也用 medical.xml 與 Neurotrauma 的資料｜本回合補上 {added.Count} 次、擋掉 {dropped.Count} 次（傷患×物品）｜{(Settings.SafeBlood ? "輸血照驗過的血型，沒驗過只用 O-" : "血袋不限血型")}";
    }
}
