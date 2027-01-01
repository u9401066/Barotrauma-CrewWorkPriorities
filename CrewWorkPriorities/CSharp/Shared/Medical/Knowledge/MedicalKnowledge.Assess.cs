using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A medic looking a patient over before treating (a passenger): each problem worth naming, the item this medic
    /// would use on it, picked as vanilla's rescuer scores them (or the step before: the bandage, then the cast; the
    /// painkiller, then the wrench) and how many are aboard, or why nothing it can get helps (another step first and
    /// what makes it, a skill the medic lacks, a missing item or one it can't take, given already and working, not with
    /// something else there, surgery, no known treatment at all, or medical.xml's &lt;Chronic&gt; note such as "only the
    /// destination can cure it", also for what costs no vitality, a tainted gene). Asked like vanilla asks, with this
    /// medic's filters. What only a health scanner shows (Neurotrauma's organ damage) only with one on the medic; what
    /// medical.xml says to &lt;Ignore&gt;, or what needs nothing where it is (a dirty bandage without a wound), not at all.
    /// What is being watched (<see cref="Watch"/>) is named with its trend instead of a plan, and the last doses the crew
    /// keeps for whoever is in danger are named as such.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>Something a medic would ask for: tagged medical or chem (not a drink or food that happens to treat something).</summary>
        internal static bool IsMedicine(Identifier id) =>
            ItemPrefab.Prefabs.TryGet(id, out var prefab) && (prefab.Tags.Contains(MedicalTag) || prefab.Tags.Contains(ChemTag));

        private static readonly Identifier MedicalTag = "medical".ToIdentifier(), ChemTag = "chem".ToIdentifier();

        internal sealed class Finding
        {
            public Affliction Affliction;
            public string Name;
            /// <summary>What this medic would use now (default when nothing aboard helps).</summary>
            public Identifier Item;
            /// <summary>What <see cref="Item"/> is the step before (the cast after the bandage; default: it treats it).</summary>
            public Identifier Then;
            public int Aboard;
            /// <summary>Why nothing aboard helps (null: <see cref="Item"/> is the plan).</summary>
            public string Problem;
            /// <summary>What isn't aboard that would treat it (the best two; empty unless that is the problem).</summary>
            public List<Identifier> Missing = new List<Identifier>();
            /// <summary>Being watched (<see cref="Watch"/>): <see cref="Problem"/> says so, and nothing is missing for it.</summary>
            public bool Watched;
        }

        /// <param name="scanner">Whether the medic has a health scanner (null: look in its inventory; the test harness says).</param>
        internal static List<Finding> Assess(Character patient, Character medic, float minStrength = 5f, bool? scanner = null)
        {
            var list = new List<Finding>();
            var health = patient?.CharacterHealth;
            if (health == null || medic == null) { return list; }
            var usable = new Dictionary<Identifier, float>();
            // A scanner carried and charged (HealthScanner: an empty one shows nothing).
            bool scans = scanner ?? HealthScanner.Usable(medic);
            foreach (var a in AssessOrder(health, minStrength))
            {
                if (AssessOne(a, patient, medic, health, usable, scans) is Finding finding) { list.Add(finding); }
            }
            return list;
        }

        /// <summary>
        /// 2.22.6 K2 (SPEC-2.22.6 §3.12): the afflictions <see cref="Assess"/> looks at, strongest first (at least
        /// <paramref name="minStrength"/>, no buffs), as one list (the medical report's sub-steps take one per step).
        /// 2.22.8 lifefirst (FIXPLAN-1218 8M-4): what takes the life now first (Resuscitation.LifeAfflictions: hypoxemia, blood
        /// loss, a tamponade…), then Neurotrauma's other signs at their serious strength, then the rest; strongest first within
        /// each (a stable sort), so the report names the hypoxemia before the broken leg.
        /// </summary>
        internal static List<Affliction> AssessOrder(CharacterHealth health, float minStrength)
        {
            var list = health.GetAllAfflictions().Where(a => a.Strength >= minStrength && !a.Prefab.IsBuff).OrderByDescending(a => a.Strength).ToList();
            if (!Fixes.CareLifeFirst.On || list.Count < 2 || health.Character is not Character patient) { return list; }
            var life = Resuscitation.LifeAfflictions(patient);
            return list.OrderBy(a => life.Contains(a.Identifier) ? 0 : Triage.IsSign(a) ? 1 : 2).ToList();
        }

        /// <summary>
        /// 2.22.6 K2 (SPEC-2.22.6 §3.12): <see cref="Assess"/>'s look at one affliction: its finding, or null when it is not
        /// worth naming. Asks vanilla at most once (one complete <see cref="Lookup"/>: the medical report's sub-steps never
        /// yield inside one). <paramref name="usable"/> is scratch, reused between calls.
        /// </summary>
        internal static Finding AssessOne(Affliction a, Character patient, Character medic, CharacterHealth health, Dictionary<Identifier, float> usable, bool scans)
        {
            if (Of(a.Identifier) is not Condition c || Ignored(a.Identifier) || !c.Matters || !Shows(c, scans) || (c.Danger <= 0f && a.Strength < 20f)) { return null; }
            // Harmless and nothing treats it (a blood type, a mod's marker): not a problem, unless medical.xml says
            // what it is (<Chronic>: a tainted gene costs no vitality, but taking the gene out helps).
            if (c.Danger <= 0f && !c.Remedies.Any(r => r.Effect > 0f) && Chronic(a) == null) { return null; }
            // A donor's drawn blood and the faster heartbeat after it (the blood bank): they go away by themselves, nothing is given for them.
            if (BloodBank.ExemptFrom(patient, a)) { return null; }
            var finding = new Finding { Affliction = a, Name = a.Prefab.Name.Value };
            // Being watched (Watch): it heals by itself, nothing is given or missing ("觀察中，每分鐘 -2，約 9 分鐘後好").
            if (Watch.Note(patient, a, medic) is string watching)
            {
                (finding.Problem, finding.Watched) = (watching, true);
                return finding;
            }
            var limb = health.GetAfflictionLimb(a);
            Lookup(health, usable, medic, limb);
            // What vanilla's rescuer would use on it: the best of its value here times how well it counts against this
            // affliction, a step as what it opens (the painkiller before the wrench outscores the bandage that only holds
            // a dislocation), among what this medic can get.
            var item = Identifier.Empty;
            var then = Identifier.Empty;
            float best = 0f;
            foreach (var (id, value) in usable)
            {
                // Learnt this round not to help with it (Efficacy), though it may still be offered there for something else.
                if (value <= 0f || NoUse(id, a.Identifier, medic, patient)) { continue; }
                var (against, step) = Against(a, id, health, limb, medic);
                if (value * against <= best || !Stocked(id, medic, patient)) { continue; }
                (item, best) = (id, value * against);
                then = step?.Item ?? Identifier.Empty;
            }
            if (!item.IsEmpty)
            {
                finding.Item = item;
                finding.Then = then;
                finding.Aboard = CountAboard(item);
            }
            else
            {
                var helping = Helping(c);
                var o = Options(helping, health, a);
                // Too little of it to treat yet (blood loss below 30), or nothing to do about it there (a dirty bandage on
                // a limb without a wound): not a problem now.
                if ((o.Early || o.NotNeeded) && Chronic(a) == null) { return null; }
                var first = o.Steps.FirstOrDefault(r => !IsSurgical(r) && Stocked(r.Item, medic, patient));
                var unskilled = o.Open.FirstOrDefault(r => !IsSurgical(r) && Aboard(r.Item) && !Skilled(r, medic, health));
                // The best of what is missing first (2.20.1: the list order named a beer for a gunshot wound).
                // And only medicine (2.20.2: "船上沒有Beer" was still radioed for a player dying of gunshots: a mod's beer eases pain),
                // never one only derived from its effects (2.20.5: a guess is used when aboard, not asked for or made).
                // 2.21.1: not what isn't to be used (MedicalKnowledge.Obtain.cs), and the easiest to get first.
                // 2.22.10.1 (bringacross): for a life at stake, one whose every copy is out of reach in a way no errand solves
                // (locked, banned, across the dock with no runner) is missing too, so the crisis craft makes it. Review round 2
                // (correct-r2-4, medical-r2-4): a hold that wears off counts from the renewal threshold (Triage.WearingOff), not
                // only once the sign it held turned critical: the 40 s needle craft starts with ~200 s to spare, not ~60.
                bool lifeCase = Fixes.CareBringAcross.On && (FirstAidRules.LifeCritical(patient) || Triage.WearingOff(patient));
                var missingIds = MissingOrder(o.Open.Where(r => !IsSurgical(r) && r.Source != Source.Derived && IsMedicine(r.Item) &&
                    (!Aboard(r.Item) || (lifeCase && RescueGate.HardGatedOnly(r.Item, medic, patient)))), a, medic, patient).Select(r => r.Item).Distinct().Take(2).ToList();
                var missing = missingIds.Select(ShortName).ToList();
                var unreachable = o.Open.Where(r => !IsSurgical(r) && Aboard(r.Item) && !Stocked(r.Item, medic, patient)).Select(r => ShortName(r.Item)).Distinct().Take(2).ToList();
                // The crew's last ones, kept for whoever is in danger (Watch.Reserve.cs).
                var kept = o.Open.FirstOrDefault(r => !IsSurgical(r) && Stocked(r.Item, medic, patient) && Watch.Keeps(patient, medic, limb, r.Item));
                if (Chronic(a) == null && helping.Count > 0 && first == null && unskilled == null) { finding.Missing = missingIds; }
                finding.Problem = Chronic(a) is string note ? note
                    : helping.Count == 0 ? BannedNote(c) ?? UnknownNote(c)
                    : first != null ? (CouldUse(first, medic) ? FirstNeed(first, health, a, medic, brief: true) : SkillNeed(first, health, a, medic, brief: true))
                    : unskilled != null ? SkillNeed(unskilled, health, a, medic, brief: true)
                    : missing.Count > 0 ? $"缺{string.Join("、", missing)}"
                    : unreachable.Count > 0 ? $"{string.Join("、", unreachable)}拿不到"
                    : kept != null ? $"{ShortName(kept.Item)}只剩 {CountAboard(kept.Item)}，留給危急的人"
                    : o.Waiting != null ? (o.Waiting.Temporary && o.Waiting.Then.Length > 0 ? $"已暫時處置，之後要{o.Waiting.Then}" : "已處理，等藥效")
                    : o.Late != null ? $"超過 {o.Late.UpTo:0}，{ShortName(o.Late.Item)}沒用了{(helping.Any(IsSurgical) ? "，要開刀" : "")}"
                    : o.Forbidden != null ? $"有{ForbiddenNames(o.Forbidden, health)}，不能用{ShortName(o.Forbidden.Item)}"
                    : helping.Any(IsSurgical) ? "要開刀" : "現在用不上";
                AddLacking(finding, patient, medic, held: o.Waiting != null && OnlyHeld(o.Waiting));
            }
            return finding;
        }

        /// <summary>
        /// How vanilla's rescuer counts the item against this affliction there (AfflictionPrefab.GetTreatmentSuitability
        /// with CWP's postfix): its own declaration, else CWP's entry that holds there, or the step it is towards (with
        /// the treatment that step opens).
        /// </summary>
        private static (float Against, Remedy Step) Against(Affliction a, Identifier item, CharacterHealth health, Limb limb, Character medic)
        {
            if (!ItemPrefab.Prefabs.TryGet(item, out var prefab)) { return (0f, null); }
            float declared = Math.Max(prefab.GetTreatmentSuitability(a.Identifier), prefab.GetTreatmentSuitability(a.Prefab.AfflictionType));
            if (declared > 0f) { return (declared, null); }
            float own = OwnEffect(a.Prefab, item, health, limb);
            float step = StepEffect(a.Prefab, item, health, limb, medic);
            return step > own ? (step, StepThen(item, a, health, medic)) : (own, null);
        }

        /// <summary>The item's name alone (the reports to the crew).</summary>
        private static string ShortName(Identifier item) => ItemPrefab.Prefabs.TryGet(item, out var p) ? p.Name.Value : item.Value;

        /// <summary>
        /// How many usable ones are aboard our sub or on one of us (bags too, <see cref="Ours(Item)"/>): from 1%
        /// condition, a reusable device whatever its condition (<see cref="IsDevice"/>: an AutoPulse a patient wears is
        /// mostly at 0, an AED for 5 s after a shock). The medic's crafting and the port checklist both count by this. A
        /// banned item (<see cref="ItemBans"/>) is never counted: it isn't medicine the crew has.
        /// </summary>
        internal static int CountAboard(Identifier item)
        {
            if (ItemBans.Banned(item)) { return 0; }
            bool device = IsDevice(item);
            return MedStock.Of(item).Count(i => !i.Removed && i.Prefab.Identifier == item && Counts(i.ConditionPercentage, device) && Ours(i));
        }

        /// <summary>
        /// <see cref="CountAboard(Identifier)"/> by walking every item: the self-check (snapshot = direct count), and 2.22.4
        /// review: the medic's device batch before and after (a just-made device may not be in the snapshot yet).
        /// </summary>
        internal static int CountAboardDirect(Identifier item)
        {
            if (ItemBans.Banned(item)) { return 0; }
            bool device = IsDevice(item);
            return ItemScan.World.Count(i => !i.Removed && i.Prefab.Identifier == item && Counts(i.ConditionPercentage, device) && Ours(i));
        }

        /// <summary>
        /// <see cref="CountAboard(Identifier)"/> for several items in one look at the items aboard (the reserve of last
        /// doses asks about every candidate medicine each second: one pass, not one per medicine). Each asked item has a
        /// count, 0 when none is aboard.
        /// </summary>
        internal static Dictionary<Identifier, int> CountAboard(ICollection<Identifier> items)
        {
            var counts = new Dictionary<Identifier, int>();
            foreach (var id in items) { counts[id] = 0; }
            if (counts.Count == 0) { return counts; }
            foreach (var i in Each(counts.Keys.ToList()))
            {
                var id = i.Prefab.Identifier;
                if (!counts.ContainsKey(id) || i.Removed || ItemBans.Banned(id) || !Counts(i.ConditionPercentage, IsDevice(id)) || !Ours(i)) { continue; }
                counts[id]++;
            }
            return counts;
        }

        /// <summary>
        /// One of the medic's stock: counted as <see cref="CountAboard(Identifier)"/> counts, without what a player carries (2.20.5:
        /// the stock is what the bots can get at, and the captain's pockets aren't).
        /// </summary>
        internal static bool InStock(Item i) =>
            !i.Removed && !ItemBans.Banned(i.Prefab) && Counts(i.ConditionPercentage, IsDevice(i.Prefab.Identifier)) && Ours(i) && !(i.GetRootInventoryOwner() is Character holder && holder.IsPlayer);

        /// <summary>The medic's stock of each of these items, in one look at the items aboard (not one per medicine).</summary>
        internal static Dictionary<Identifier, int> StockOf(ICollection<Identifier> items, float minimum = 0f)
        {
            var stock = new Dictionary<Identifier, int>();
            foreach (var i in Each(items))
            {
                var id = i.Prefab.Identifier;
                if (items.Contains(id) && i.ConditionPercentage >= minimum && InStock(i)) { stock[id] = stock.GetValueOrDefault(id) + 1; }
            }
            return stock;
        }

        /// <summary>
        /// The items to look at for several prefabs: each one's from the snapshot (<see cref="MedStock.Of"/>), else the whole
        /// list once (the caller still tests the prefab).
        /// </summary>
        private static IEnumerable<Item> Each(IEnumerable<Identifier> ids)
        {
            if (!ItemScan.Snapshot)
            {
                foreach (var i in ItemScan.World) { yield return i; }
                yield break;
            }
            foreach (var id in ids.Distinct())
            {
                foreach (var i in ItemScan.ByPrefab(id)) { yield return i; }
            }
        }

        /// <summary>
        /// Ours aboard: on our subs (a body lying there too), or carried by one of us alive anywhere; not stolen goods, nothing in a
        /// cabinet the players keep (2.27.0: nobody may take it, so it is no stock and more is made or bought), nor what a crewman who died off the sub still carries (the port checklist never counted those either).
        /// </summary>
        internal static bool Ours(Item i) => i.GetRootInventoryOwner() is Character c
            ? Ours(HomeScope.NotOurs(i), WorldState.IsCrewSub(i.Submarine) || WorldState.IsCrewSub(c.Submarine), Patients.IsCrew(c) && !c.IsDead)
            : Ours(HomeScope.NotOurs(i), WorldState.IsCrewSub(i.Submarine), false);

        /// <summary>The rule of <see cref="Ours(Item)"/> (pure, self-tested).</summary>
        internal static bool Ours(bool illegitimate, bool onCrewSub, bool carriedByLivingCrew) => !illegitimate && (onCrewSub || carriedByLivingCrew);

        /// <summary>
        /// How many of <paramref name="id"/> our own station holds (2.20.6): its property lying or stored there, not stolen
        /// goods, not on anyone. Kept apart from <see cref="Ours(Item)"/> (what sails with the sub), so the station's cabinet
        /// never hides a shortage aboard; only "can it be had now, at home" asks it: the rescue gate's word on what lies across
        /// the dock, and the medical report's "站裡有".
        /// </summary>
        internal static int StationStock(Identifier id, SupplyAsk? treatment = null)
        {
            if (HomeScope.Station == null || ItemBans.Banned(id)) { return 0; }
            bool device = IsDevice(id);
            int n = 0;
            foreach (var i in MedStock.Of(id))
            {
                if (i.Prefab.Identifier != id || i.Removed || !Counts(i.ConditionPercentage, device) || HomeScope.NotOurs(i) || i.GetRootInventoryOwner() is Character) { continue; }
                if (HomeScope.PlaceOf(i.Submarine) != HomePlace.Station || HomeScope.Origin(i, quiet: true) != HomePlace.Station) { continue; }
                // Stock reports count the whole station. A reserve exemption needs a copy this medic can actually fetch.
                if (treatment is SupplyAsk ask && (ask.Taker == null || !i.HasAccess(ask.Taker) ||
                    SupplySource.Judge(i, ask) != SupplyMiss.None || i.CurrentHull == null ||
                    float.IsPositiveInfinity(HullChart.Seconds(ask.Taker, i.CurrentHull)))) { continue; }
                n++;
            }
            return n;
        }

        /// <summary>
        /// What aboard can pause a patient (medical.xml &lt;Hold item="…"&gt;, e.g. Neurotrauma's stasis bag), as a hint
        /// for the report; empty when there's none.
        /// </summary>
        internal static string HoldOption()
        {
            Build();
            foreach (var hold in holds)
            {
                foreach (var id in hold.Items)
                {
                    int n = CountAboard(id);
                    if (n > 0) { return $"船上有{(ItemPrefab.Prefabs.TryGet(id, out var p) ? p.Name.Value : id.Value)}×{n}，撐不住時可以讓病情暫停。"; }
                }
            }
            return "";
        }
    }
}
