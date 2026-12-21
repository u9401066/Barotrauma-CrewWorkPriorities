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
    ///   &lt;Avoid&gt; (never a tourniquet on the head), blood packs other than O- (nobody has checked the blood type), and
    ///   blood or fluids for a donor just drawn for the blood bank (<see cref="BloodBank.Exempt"/>);
    ///   the rules themselves are in MedicalKnowledge.Rules.cs; for another team's bot only the conditions and &lt;Avoid&gt;
    ///   (the entries are on everyone's list);
    /// - an affliction Neurotrauma keeps away from vanilla bots (treatment threshold above its maximum, such as an arterial
    ///   cut) is treated when a known remedy's conditions hold;
    /// - when a managed rescuer is done, what is left that it can't handle is said once: surgery, nothing known, or the
    ///   note medical.xml gives (&lt;Chronic&gt;: only a hospital helps); what medical.xml says to &lt;Ignore&gt; isn't said.
    /// The items' own lists are left as they are (cwp_medical tells declared from added).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>&lt;Medical&gt;: how bots use the medical knowledge.</summary>
        internal static partial class Settings
        {
            /// <summary>Bots use medical.xml and Neurotrauma's own tables, not only the items' declared treatments.</summary>
            public static bool Use = true;
            /// <summary>Only O- blood until a medic has checked the blood type.</summary>
            public static bool SafeBlood = true;
            /// <summary>Say what is left that the rescuer can't treat.</summary>
            public static bool Leftovers = true;
            /// <summary>A free medic makes kit items the fabricator can make from what is aboard.</summary>
            public static bool Craft = true;
            /// <summary>What a treatment needs first is done first (a bandage before the cast, a painkiller before the wrench).</summary>
            public static bool Steps = true;
            /// <summary>A missing ingredient that a fabricator makes from what is aboard is made first.</summary>
            public static bool Chains = true;
            /// <summary>A missing ingredient is had by deconstructing something medical.xml lists as expendable.</summary>
            public static bool Salvage = true;
            /// <summary>Nothing worth more than this (its base price) is deconstructed, listed or not.</summary>
            public static float SalvageMax = 300f;
            /// <summary>What a player carried is left alone this many seconds after it left their hands.</summary>
            public static float SalvageWait = 300f;
            public static void Load(SectionReader r)
            {
                Use = r.Bool("enabled", true);
                SafeBlood = r.Bool("safeblood", true);
                Leftovers = r.Bool("leftovers", true);
                KitCount = (int)r.Float("kit", 2f, 0f, 20f);
                Craft = r.Bool("craft", true);
                Steps = r.Bool("steps", true);
                Chains = r.Bool("chains", true);
                Salvage = r.Bool("salvage", true);
                SalvageMax = r.Float("salvagemax", 300f, 0f, 100000f);
                SalvageWait = r.Float("salvagewait", 300f, 0f, 3600f);
                LoadLearning(r);
                LoadDerivation(r);
                Verify = r.Bool("verify", true); // 2.21.1 醫療 hotfix
                Patients.CaregiversBySkill = r.Choice("caregivers", "profile", "profile", "skill") == "skill"; // 2.21.0: who treats whom on the work board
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
                    // A derived item's harm goes on the list too (as vanilla's morphine for an overdose), so a patient
                    // who already has it scores it lower (MedicalKnowledge.Derived.cs).
                    if (r.Source == Source.Derived && r.Effect != 0f) { list = list.SetItem(WroteDerived(r.Item), r.Effect); continue; }
                    if (r.Source == Source.Declared || r.Effect <= 0f) { continue; }
                    if (!list.TryGetValue(r.Item, out float had) || had < r.Effect) { list = list.SetItem(r.Item, r.Effect); }
                }
                if (list != __instance.TreatmentSuitabilities)
                {
                    __instance.TreatmentSuitabilities = list;
                    __instance.HasTreatments = list.Values.Any(v => v > 0f);
                }
            }
            catch (Exception e) { ModLog.Error("MedicalKnowledge.Refresh", e); }
        }

        /// <summary>
        /// How well the item treats this affliction: its declaration, else what CWP knows. Vanilla's rescuer picks an item
        /// for one affliction by this alone: for the patient it just asked about, only an entry whose conditions hold
        /// there counts (suture "for a stroke" while the cut is on the arm went to the torso, again and again), and a step
        /// towards treating it there counts as much as what it opens (the bandage on the broken leg, for the cast).
        /// </summary>
        public static void SuitabilityPostfix(AfflictionPrefab __instance, Item item, ref float __result)
        {
            if (item == null || !Active) { return; }
            try
            {
                // Learnt this round not to help with it (Efficacy): it counts for nothing against it for a managed rescuer.
                if (__result > 0f)
                {
                    // 2.22.2 §21.4: nor a declaration whose effects don't lower it here (effectcheck), nor what an adapter's fact rules out.
                    if (AskedAbout(item) is CharacterHealth patient && (NoUse(item.Prefab.Identifier, __instance.Identifier, asked.User, patient.Character) ||
                        EffectScan.Refuses(item.Prefab.Identifier, __instance, asked.User, patient.Character))) { __result = 0f; }
                    return;
                }
                var health = AskedAbout(item);
                var id = item.Prefab.Identifier;
                float own = OwnEffect(__instance, id, health, health != null ? asked.Limb : null);
                // Only an item that makes a state can be a step (asked for every affliction and item: no lookup otherwise).
                if (health != null && makerItems.Contains(id)) { own = Math.Max(own, StepEffect(__instance, id, health, asked.Limb, asked.User)); }
                // Only an entry that counts here changes it: vanilla's own "makes it worse" (antibiotics while they work) stays.
                if (own > 0f && own > __result && !(health != null && EffectScan.Declines(id, __instance.Identifier, asked.User, health.Character))) { __result = own; }
            }
            catch (Exception e) { ModLog.Error("MedicalKnowledge.Suitability", e); }
        }

        /// <summary>
        /// For a managed rescuer, from <see cref="FirstAidRules.CriticalTreatmentPostfix"/>: adds what Neurotrauma keeps
        /// from vanilla bots, then drops whatever mustn't be used on this patient and limb, or by this user (a cast
        /// without the skill: it is used up whether it works or not; one that would only treat what is being watched,
        /// <see cref="Watch"/>, or what it was learnt not to help with, <see cref="Efficacy"/>), then adds what has to come
        /// first (MedicalKnowledge.Steps.cs: the bandage under the cast, the painkiller before the wrench), and ranks
        /// another mod's item below the proven ones.
        /// </summary>
        public static void Adjust(CharacterHealth health, Dictionary<Identifier, float> suitability, Limb limb, Character user)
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
            // Being watched (Watch: small wounds that heal by themselves): nothing added, and nothing offered only for them.
            var watched = WatchedOn(patient, on, user);
            // No limb: the whole patient (what to fetch), and each entry is checked where it would go (a tourniquet is
            // never for the torso, but it is for this patient's leg: without this it was never fetched).
            LimbType? where = limb?.type;
            HashSet<Identifier> early = null;
            // Kept from vanilla bots by a treatment threshold above the maximum, or below vanilla's threshold where an entry's from
            // starts lower (an abdominal infection at 5: vanilla waits for 10): treated when a known remedy allows it.
            foreach (var a in on)
            {
                if (a.Prefab.IsBuff || Of(a.Identifier) is not Condition c || watched?.Contains(a) == true) { continue; }
                bool suppressed = a.Prefab.TreatmentThreshold > a.Prefab.MaxStrength;
                if (!suppressed && !Early(c, a, health)) { continue; }
                foreach (var r in c.Remedies)
                {
                    if (r.Source == Source.Declared || r.Effect <= 0f || (!suppressed && r.From <= 0f) || Efficacy.Useless(r.Item, a.Identifier) ||
                        !Holds(r, health, on, limb) || !Skilled(r, user, health)) { continue; }
                    suitability[r.Item] = suitability.GetValueOrDefault(r.Item) + r.Effect * a.Strength / 100f;
                    added.Add((patient, r.Item));
                    (early ??= new HashSet<Identifier>()).Add(r.Item);
                }
            }
            // A renewal while the hold is in: its marker's own penalty off (review round 8, medical-r8-1; MedicalKnowledge.Limits.cs).
            LiftRenewals(health, suitability, on, limb, user, watched, early);
            // The blood type is looked up once: with blood loss every blood pack is asked about for every limb.
            string type = null;
            bool typed = false;
            // Drawn for the blood bank a while ago (BloodBank): the drawn blood isn't given back, nor saline for it.
            bool donor = BloodBank.Exempt(patient);
            foreach (var item in suitability.Keys.ToList())
            {
                if (suitability[item] <= 0f) { continue; }
                // Blood: compatible with a type somebody checked, the same type first; O- only while nobody knows it.
                float fit = 1f;
                if (Settings.SafeBlood && IsBloodPack(item))
                {
                    if (!typed) { (type, typed) = (BloodTypes.Known(patient), true); }
                    fit = BloodTypes.FitFor(item, type);
                }
                if (fit > 0f && fit < 1f) { suitability[item] *= fit; }
                string why = Avoided(item, where) is string avoid ? avoid
                    : EffectScan.Declines(item, Identifier.Empty, user, patient) ? "整合事實：只對自己用或不用"
                    : fit <= 0f ? "血型不合或還沒驗"
                    : donor && ForDrawnBlood(item, health) ? "剛捐過血"
                    : DoseRunning(item, health) ? "上一劑還在作用"
                    : Worn(item, user, patient) ? "物品耐久不夠，沒有作用"
                    : OnlyForWatched(item, on, watched) ? "先觀察"
                    : OnlyForUseless(item, on, user, patient) is string useless ? useless
                    : OnlyForIgnored(item, on) ? "不需要治療"
                    : Blocked(item, health, on, limb, user);
                if (why == null) { continue; }
                suitability.Remove(item);
                dropped.Add((patient, item));
            }
            // After the rules: a step is never dropped for what it doesn't treat yet (the bandage, for the cast).
            AddSteps(health, suitability, limb, user);
            // Last: on an opened patient (surgery) nobody's first aid closes or works on the opened limbs.
            LockOpened(health, suitability);
            // Another mod's item below the proven ones for the same affliction (Efficacy.Origin.cs).
            RankForeign(health, on, limb, user, suitability);
        }

        /// <summary>
        /// For a bot CWP doesn't manage (another team's), from <see cref="FirstAidRules.CriticalTreatmentPostfix"/>: CWP's
        /// entries are on every affliction's list (<see cref="RefreshPostfix"/>), so their conditions hold for it too. An
        /// item whose entries all fail here, declaring nothing of its own for what is there (another bandage on a bandaged
        /// dislocation every 2 s, a cast without one), or one &lt;Avoid&gt;ed there, is dropped. Nothing is added.
        /// </summary>
        internal static void Screen(CharacterHealth health, Dictionary<Identifier, float> suitability, Limb limb, Character user)
        {
            if (!Active || suitability.Count == 0) { return; }
            List<Affliction> on = null;
            foreach (var item in suitability.Keys.ToList())
            {
                if (suitability[item] <= 0f) { continue; }
                if (Avoided(item, limb?.type) == null && Blocked(item, health, on ??= Present(health, limb).ToList(), limb, user) == null) { continue; }
                suitability.Remove(item);
            }
        }

        private static bool IsBloodPack(Identifier item)
        {
            Build();
            return bloodPacks.Contains(item);
        }

        /// <summary>Needs an opened patient: surgery comes first.</summary>
        internal static bool IsSurgical(Remedy r) =>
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
                // In a stasis bag (<Hold>) the rescue is only over because nothing can be done meanwhile.
                if (OnHold(patient) != null) { return; }
                double now = Timing.TotalTime;
                if (leftoverSaid.TryGetValue(patient, out double last) && now - last < 180.0) { return; }
                var left = Leftovers(patient, medic);
                if (left == null) { return; }
                leftoverSaid[patient] = now;
                string who = patient == medic ? "我" : patient.DisplayName;
                Log.Problem(LogArea.Medical, $"[CWP 醫療] {medic.Name} 處理完 {patient.Name}，還剩：{left}", Color.Orange);
                Speech.Say(medic, Talk.Report, Topic.Medic, $"{who}身上我能處理的都處理了，還有{left}。", $"cwpleftover{patient.ID}", 180f);
            }
            catch (Exception e) { ModLog.Error("MedicalKnowledge.Leftovers", e); }
        }

        /// <summary>
        /// What a medic can see is still wrong and why it stays (null: nothing worth saying): nothing it could use on
        /// it now that it can get (asked like vanilla asks, with this medic's filters; got as the step engine gets it), and
        /// why: surgery, nothing known, another step first (a bandage under a cast; not with an opiate overdose), a skill it
        /// lacks (a cast), none it can take, given already and working (the same drug, a cast on that limb), not with
        /// something else there (streptokinase and a stroke), or medical.xml's note (&lt;Chronic&gt;). What medical.xml says
        /// to &lt;Ignore&gt; (a trial drug's state, a gene) isn't a problem, and neither is too little of something to treat
        /// yet (blood loss below 30) or what needs nothing where it is (a dirty bandage without a wound).
        /// </summary>
        internal static string Leftovers(Character patient, Character medic)
        {
            var parts = new List<string>();
            var health = patient.CharacterHealth;
            var usable = new Dictionary<Identifier, float>();
            foreach (var a in health.GetAllAfflictions().Where(a => a.Strength >= 5f).OrderByDescending(a => a.Strength))
            {
                if (Of(a.Identifier) is not Condition c || Ignored(a.Identifier) || !c.Matters || (c.Danger <= 0f && a.Strength < 20f)) { continue; }
                // Being watched (Watch): not left over, it heals by itself (the watch said so when it began).
                if (Watch.Watched(patient, a, medic)) { continue; }
                // Hidden ones only when they are Neurotrauma's vital signs (Triage): the medic was at the patient (2.20.0: the
                // report left out the failing organs and the infection that killed him).
                if (c.Hidden && !Triage.IsSign(a)) { continue; }
                Lookup(health, usable, medic, health.GetAfflictionLimb(a));
                // Something to give for it that this medic can get, or a step towards that (the bandage for the cast): not
                // left over.
                if (usable.Any(p => p.Value > 0f && !NoUse(p.Key, a.Identifier, medic, patient) && (Treats(p.Key, a) || IsStep(p.Key, a, health, medic)) && Stocked(p.Key, medic, patient))) { continue; }
                var helping = Helping(c);
                var o = Options(helping, health, a);
                // Too little of it yet (blood loss below 30), or nothing to do about it there (a dirty bandage on a limb without a wound).
                if ((o.Early || o.NotNeeded) && Chronic(a) == null) { continue; }
                // As the step engine sees it: the treatment after the step has to be one this medic can get.
                var first = o.Steps.FirstOrDefault(r => !IsSurgical(r) && Stocked(r.Item, medic, patient));
                var unskilled = o.Open.FirstOrDefault(r => !IsSurgical(r) && Aboard(r.Item) && !Skilled(r, medic, health));
                var missing = MissingOrder(o.Open.Where(r => !IsSurgical(r) && r.Source != Source.Derived && !Aboard(r.Item)), a, medic, patient).Select(r => StationStock(r.Item) is int n && n > 0 ? $"{ItemName(r.Item)}（站裡有 {n}）" : ItemName(r.Item)).Distinct().Take(2).ToList();
                var unreachable = o.Open.Where(r => !IsSurgical(r) && Aboard(r.Item) && !Stocked(r.Item, medic, patient)).Select(r => ItemName(r.Item)).Distinct().Take(2).ToList();
                string need = Chronic(a) is string note ? note
                    : helping.Count == 0 ? BannedNote(c) ?? "不知道怎麼治"
                    : first != null ? (CouldUse(first, medic) ? FirstNeed(first, health, a, medic, brief: false) : SkillNeed(first, health, a, medic, brief: false))
                    : unskilled != null ? SkillNeed(unskilled, health, a, medic, brief: false)
                    : missing.Count > 0 ? $"船上沒有 {string.Join("、", missing)}{(helping.Any(IsSurgical) ? "，不然要開刀" : "")}"
                    : unreachable.Count > 0 ? $"{string.Join("、", unreachable)} 在別人身上、鎖著或還在機器裡，拿不到"
                    : o.Waiting != null ? (o.Waiting.Temporary && o.Waiting.Then.Length > 0 ? $"已先用 {ItemName(o.Waiting.Item)} 暫時處置，之後要{o.Waiting.Then}" : $"已用過 {ItemName(o.Waiting.Item)}，等它見效")
                    : o.Late != null ? $"超過 {o.Late.UpTo:0}，{ItemName(o.Late.Item)} 沒用了{(helping.Any(IsSurgical) ? "，要開刀" : "")}"
                    : o.Forbidden != null ? $"有 {ForbiddenNames(o.Forbidden, health)}，不能用 {ItemName(o.Forbidden.Item)}"
                    : helping.Any(IsSurgical) ? "要開刀" : "要先做別的處置";
                parts.Add($"{a.Prefab.Name.Value} {a.Strength:0}（{need}）");
                if (parts.Count >= 3) { break; }
            }
            return parts.Count > 0 ? string.Join("、", parts) : null;
        }

        private static string Name(Identifier affliction) => AfflictionPrefab.Prefabs.TryGet(affliction, out var p) ? p.Name.Value : affliction.Value;

        /// <summary>How long an answer of <see cref="NeedsCare(Character)"/> is kept (vanilla's rescuer asks every frame).</summary>
        private const double CareCacheTime = 0.5;
        private static readonly Dictionary<Character, (double At, bool Value)> cared = new Dictionary<Character, (double, bool)>();

        /// <summary>
        /// Something on them a medic would treat: at least 10 strong, not a symptom, and something is known to treat it
        /// (with Neurotrauma, wounds such as an arterial cut take no vitality, so vitality alone misses them). At most
        /// half a second old.
        /// </summary>
        public static bool NeedsCare(Character c)
        {
            if (!Active || c?.CharacterHealth == null || c.IsDead) { return false; }
            double now = Timing.TotalTime;
            if (cared.TryGetValue(c, out var known) && now >= known.At && now - known.At < CareCacheTime) { return known.Value; }
            if (cared.Count > 256) { cared.Clear(); }
            bool value = OnHold(c) == null && c.CharacterHealth.GetAllAfflictions().Any(a => NeedsCare(a, c.CharacterHealth));
            cared[c] = (now, value);
            return value;
        }

        /// <summary>Ask again next time (the test harness changes afflictions, skills and items within the second).</summary>
        internal static void Forget(Character c)
        {
            if (c == null) { return; }
            cared.Remove(c);
            ForgetSteps(c);
        }

        /// <summary>
        /// Worth treating: 10 or more (and at least its treatment threshold), not a symptom, and something known treats it.
        /// One kept from vanilla bots (threshold above its maximum: a bandage, a tourniquet or a cast that is on) only counts
        /// when CWP knows a treatment of its own for it (the arterial cut), so nobody cuts a bandage off. CWP's entries
        /// only count from their strength on (blood from 40 blood loss) and while nothing there rules them out where the
        /// affliction is (a cast already on that limb, the same drug still working, streptokinase with a stroke: else the
        /// medic stood by the patient with nothing to give). Surgery alone counts (so the medic comes and says so), unless
        /// something given already is working on it (a cast). The blood loss of a donor just drawn for the blood bank, and
        /// the faster heartbeat that follows it, don't count (<see cref="BloodBank.ExemptFrom"/>): they go away by
        /// themselves, and giving the blood back made the draw useless (an AED for the heartbeat stunned the donor).
        /// </summary>
        private static bool NeedsCare(Affliction a, CharacterHealth health, Character rescuer = null)
        {
            if (a.Prefab.IsBuff || Ignored(a.Identifier) || Of(a.Identifier) is not Condition k || k.Symptom || a.Strength < Math.Min(10f, EarliestFrom(k, health))) { return false; }
            if (BloodBank.ExemptFrom(health.Character, a)) { return false; }
            // Being watched (Watch): it heals by itself, so it is no reason to go (unless the rescuer was ordered to).
            if (Watch.Watched(health.Character, a, rescuer)) { return false; }
            bool suppressed = a.Prefab.TreatmentThreshold > a.Prefab.MaxStrength;
            // Below vanilla's threshold only for an entry whose from says so (an abdominal infection from 1).
            if (!suppressed && a.Strength < a.Prefab.TreatmentThreshold && !Early(k, a, health)) { return false; }
            bool surgery = false, done = false, needless = NeedlessHere(k.Remedies, health, a);
            foreach (var r in k.Remedies)
            {
                // Learnt this round not to help with it (Efficacy): no reason to go.
                if (r.Effect <= 0f || NoUse(r.Item, a.Identifier, rescuer, health.Character)) { continue; }
                if (r.Source == Source.Declared)
                {
                    // A declaration is replaced by CWP's own entry for the same item, and counts for nothing where CWP's
                    // entries say the affliction needs nothing (a dirty bandage without a wound).
                    if (!suppressed && !needless && !k.Remedies.Any(o => o.Source != Source.Declared && o.Item == r.Item)) { return true; }
                    continue;
                }
                if (!Enough(r, health)) { continue; }
                // What it still requires doesn't rule it out: that is a step to do (or to report, such as surgery).
                var fit = StandingFor(r, health, a);
                if (fit > Fit.Step)
                {
                    done |= fit == Fit.Given && !IsSurgical(r);
                    continue;
                }
                if (!IsSurgical(r)) { return true; }
                surgery = true;
            }
            return surgery && !done;
        }

        /// <summary>
        /// The rescuer has something it could still give (asked like vanilla asks, with its filters), a step that has to
        /// come first included: not done while the bandage for the cast can still be put on.
        /// </summary>
        public static bool CanTreat(Character patient, Character medic)
        {
            var usable = new Dictionary<Identifier, float>();
            Lookup(patient.CharacterHealth, usable, medic, null);
            return usable.Any(p => p.Value > 0f && Aboard(p.Key));
        }
    }
}
