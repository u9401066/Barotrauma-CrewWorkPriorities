using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One patient batch, one decision. Ingredient permission never implies permission to deconstruct an item.</summary>
    internal static partial class MedicalCrafting
    {
        /// <summary>CareStakes.Craft already deducted treatment time. Leave time to unload the output.</summary>
        internal static bool TimeToMake(float trip, float clock) =>
            float.IsFinite(trip) && trip >= 0f && float.IsFinite(clock) && trip + 2f <= clock;

        /// <summary>Only a time-critical crew rescue can use ordinary stock without a decision. No UI is not an incapacitated crew.</summary>
        internal static bool AutoMedicine(bool crisis, PatientKind kind, bool scarce, bool ordinary, bool awake, bool declined) =>
            !declined && crisis && ordinary && (kind == PatientKind.Crew || kind == PatientKind.Player) && (!scarce || !awake);

        internal static double BatchRetry(byte answer, double now) => answer == 2 ? double.PositiveInfinity : now + 180.0;

        /// <summary>The general shortage report may not have named its patient yet. Becoming urgent must not erase a refusal.</summary>
        private static bool Refused((Character Patient, Identifier Target, Identifier Product) key)
        {
            var declined = Mine.declinedBatches;
            double now = GameClock.Now;
            if (declined.GetValueOrDefault(key) > now) { return true; }
            if (key.Patient != null) { return declined.GetValueOrDefault((null, key.Target, key.Product)) > now; }
            foreach (var ((_, target, product), until) in declined)
            {
                if (until > now && target == key.Target && product == key.Product) { return true; }
            }
            return false;
        }

        /// <summary>Stock in a cabinet or bag is loose. Stock loaded into a tool, weapon or suit belongs to its user.</summary>
        private static bool Loaded(Item item)
        {
            for (var parent = item.Container; parent != null; parent = parent.Container)
            {
                if (parent.GetComponent<RepairTool>() != null || parent.GetComponent<RangedWeapon>() != null ||
                    parent.GetComponent<MeleeWeapon>() != null || ItemCatalog.Of(parent)?.Diving == true) { return true; }
            }
            return false;
        }

        /// <summary>Only loose, public raw stock can stand in for a second automatic batch.</summary>
        private static bool PublicStock(Item item) =>
            item.GetRootInventoryOwner() is not Character && !Gear(item) && !Medicine(item.Prefab);

        /// <summary>Respect other patients' claims, commissioned work, mission materials, player holds and carried gear.</summary>
        private static bool FreeIngredient(Item item, Character bot, HashSet<Identifier> mission) =>
            item != null && !item.Removed && !item.IsSalvageMissionItem && !item.OrderedToBeIgnored && !item.Illegitimate &&
            (item.GetRootInventoryOwner() is not Character owner || owner == bot) && !Loaded(item) &&
            !Precious.IsPrecious(item) && !MedicalKnowledge.IsBloodPackItem(item.Prefab.Identifier) &&
            !mission.Contains(item.Prefab.Identifier) && !SupplySource.Claimed(item, out _) && !Outfit.IsReserved(item, null) &&
            !bot.HasEquippedItem(item) && !Armory.IsLocked(item, bot) && !Fabrication.PlayerMade(item) &&
            TakeGate.Judge(item) == PlayerFirstVerdict.Free;

        /// <summary>Recheck the actual pieces at the machine. The current objective owns its ingredients at that point.</summary>
        private static bool PartsStillFree(Character bot, List<Item> parts)
        {
            var mission = MissionGoods();
            var claims = new HashSet<Item>();
            StockTargets.AddOrderClaims(claims);
            return parts.All(i => !claims.Contains(i) && FreeIngredient(i, bot, mission) && Fabrication.Usable(i, bot));
        }

        /// <summary>Only the exact patient, product, recipe, machine and approved parts may proceed.</summary>
        private sealed class MedicineRequest
        {
            internal readonly Identifier Target, Product;
            internal readonly Character Patient, Medic;
            internal readonly bool Crisis, Scarce, Ordinary;
            internal readonly Fabricator Fab;
            internal readonly FabricationRecipe Recipe;
            internal readonly List<Item> Parts;
            private readonly List<Item> spare;
            private readonly int version = Config.Version;
            internal bool Approved;
            internal double Until;
            internal (Character, Identifier, Identifier) Key => (Patient, Target, Product);

            internal MedicineRequest(Identifier target, Identifier product, Character patient, Character medic, Fabricator fab,
                FabricationRecipe recipe, List<Item> parts, List<Item> pool, bool crisis)
            {
                Target = target;
                Product = product;
                Patient = patient;
                Medic = medic;
                Fab = fab;
                Recipe = recipe;
                Parts = parts;
                Crisis = crisis;
                Ordinary = parts.All(PublicStock);
                var extras = Ordinary ? pool.Where(PublicStock).ToList() : pool;
                Scarce = Fabrication.Gather(recipe, extras, new HashSet<Item>(parts), out spare).Count != 0;
            }

            internal bool Matches(MedicineRequest fresh) =>
                version == Config.Version && fresh.Crisis == Crisis && fresh.Fab == Fab && fresh.Recipe == Recipe &&
                (Scarce || !fresh.Scarce) && fresh.Parts.Count == Parts.Count && fresh.Parts.All(Parts.Contains);

            internal bool Valid()
            {
                if (version != Config.Version || !Config.IsAuthority || !Config.Enabled || !OnBoard || !MedicalKnowledge.Settings.Craft ||
                    !Config.IsManagedBot(Medic) || !WorldState.IsAvailable(Medic) || Fab.Item.Removed || Fab.fabricatedItem != null ||
                    Character.CharacterList.Any(c => c != Medic && c.SelectedItem == Fab.Item) ||
                    ItemBans.Banned(Recipe.TargetItem) || Parts.Any(i => i.Removed)) { return false; }
                if (Patient != null && (Patient.Removed || Patient.IsDead || Patients.KindOf(Patient) == PatientKind.None)) { return false; }
                if (!Crisis)
                {
                    if (!MayCraft()) { return false; }
                    if (Patient == null) { return MedBrief.MissingNow.Contains(Target); }
                    return Fixes.CareSurgeryCraft.On && surgeryWanted.TryGetValue(Target, out var waiting) && waiting.Patient == Patient &&
                        GameClock.Now - waiting.At < SurgeryWantFor && !Surgery.Supplied(Patient, waiting.At) && CarePlan.Of(Patient)?.Life != true;
                }
                if (!Fixes.CareCraftInCrisis.On || Patient == null || Patient.CurrentHull == null || Fab.Item.CurrentHull == null ||
                    !Actuate.May(Fab.Item, GameClock.Now) || !Worth(Patient, Target, out _, out float clock, out _) ||
                    CarePlan.Of(Patient) is not CarePlan.Plan plan || !plan.Life ||
                    (!(plan.Block == CareBlock.Missing && plan.Missing.Contains(Target)) &&
                      !(Fixes.CareSurgeryCraft.On && SurgeryMisses(Patient, Target)))) { return false; }
                var position = Medic.CurrentHull;
                if (position == null) { return false; }
                float seconds = Fab.GetRequiredTime(Recipe, Medic);
                foreach (var part in Parts)
                {
                    if (part.GetRootInventoryOwner() == Medic || part.ParentInventory == Fab.InputContainer.Inventory) { continue; }
                    Hull next = part.CurrentHull ?? part.RootContainer?.CurrentHull;
                    if (next == null) { return false; }
                    seconds += HullChart.Seconds(position, next) + 1f;
                    position = next;
                }
                seconds += HullChart.Seconds(position, Fab.Item.CurrentHull) + HullChart.Seconds(Fab.Item.CurrentHull, Patient.CurrentHull);
                return TimeToMake(seconds, clock);
            }

            internal bool Automatic(bool scarce) =>
                AutoMedicine(Crisis, Patients.KindOf(Patient), scarce, Ordinary, scarce && CargoSpace.Listener() != null, Refused(Key));

            /// <summary>Ask the original clinician, never an unqualified fabricator, whether the remedy still helps.</summary>
            internal bool Indicated()
            {
                if (!Crisis || (Fixes.CareSurgeryCraft.On && SurgeryMisses(Patient, Target))) { return true; }
                var clinician = Patients.TallyOf(Patient)?.GateBot;
                return clinician != null && !clinician.Removed && !clinician.IsDead &&
                    MedicalKnowledge.Assess(Patient, clinician).Any(f => !f.Watched && f.Missing.Contains(Target));
            }

            internal bool AtMachine()
            {
                if (!Valid() || !PartsStillFree(Medic, Parts) || Refused(Key) || !Indicated()) { return false; }
                bool nowScarce = Scarce || !PartsStillFree(Medic, spare) || (Ordinary && !spare.All(PublicStock)) ||
                    Fabrication.ClaimedItems().Overlaps(spare);
                if (Approved) { return (Scarce || !nowScarce) && GameClock.Now < Until; }
                return Automatic(nowScarce);
            }

            internal string Question(string lang)
            {
                string Local(string n) => GameNames.In(n, lang) ?? n;
                string parts = string.Join("、", Parts.GroupBy(i => i.Prefab).Select(g => $"{Local(g.Key.Name.Value)} ×{g.Count()}"));
                string who = Patient?.DisplayName ?? Lines.GetIn(lang, "care.craft.patient", "目前傷患");
                string line = Lines.GetIn(lang, "care.craft.ask", "[patient]需要[item]，製作一批會用掉[parts]。要製作嗎？",
                    ("patient", who), ("item", Local(Name(Product))), ("parts", parts));
                return Scarce ? line + " " + Lines.GetIn(lang, "care.craft.last", "會用掉最後一份材料。") : line;
            }

            internal void Answer(byte choice)
            {
                if (Mine.medicineRequests.GetValueOrDefault(Key) != this || Approved) { return; }
                if (choice != 1)
                {
                    Mine.declinedBatches[Key] = BatchRetry(choice, GameClock.Now);
                    Mine.medicineRequests.Remove(Key);
                    return;
                }
                if (!Valid() || !PartsStillFree(Medic, Parts) || !Indicated()) { Withdraw(); return; }
                Approved = true;
                Until = GameClock.Now + 90;
                skip.Remove(Target);
                idleUntil = 0;
                nextUpdate = 0;
            }

            internal void Withdraw()
            {
                if (Mine.medicineRequests.GetValueOrDefault(Key) == this) { Mine.medicineRequests.Remove(Key); }
            }
        }

        /// <summary>A question already on screen does not need a new runner every tick. A refusal stands for this batch.</summary>
        private static bool WaitingForMedicineAnswer(Character patient, Identifier remedy, double now)
        {
            var key = (patient, remedy, remedy);
            return Refused(key) ||
                (Mine.medicineRequests.TryGetValue(key, out var q) && !q.Approved && q.Until > now);
        }

        /// <summary>The answer releases a fresh board proposal, never an objective inside a network callback.</summary>
        private static bool AllowPatientBatch(MedicineRequest request, double now, out string reason)
        {
            reason = "製作條件已變更或來不及送達";
            if (!request.Valid() || !request.Indicated()) { return false; }
            var key = request.Key;
            reason = "本批製作未獲同意";
            if (Refused(key)) { return false; }
            reason = "等待製作決定";
            if (Mine.medicineRequests.TryGetValue(key, out var prior))
            {
                if (!prior.Approved && prior.Until > now) { return false; }
                prior.Withdraw();
                if (prior.Approved && now < prior.Until && prior.Matches(request))
                {
                    request.Approved = true;
                    request.Until = prior.Until;
                    return true;
                }
            }
            if (request.Automatic(request.Scarce)) { return true; }
            // A blocked question must not consume a fresh crisis grant on every pass.
            request.Until = now + 4;
            Mine.medicineRequests[key] = request;
            if (request.Crisis ? !CrewDecisions.CanAskUrgent : CrewDecisions.Busy) { return false; }
            var player = CargoSpace.PickPlayer(aboard: true, canAnswer: CrewDecisions.CanShow);
            if (player == null) { return false; }
            request.Until = now + 120;
            if (!CrewDecisions.Ask($"care.batch.{request.Patient?.ID}.{request.Target}.{request.Product}", request.Medic,
                request.Question, request.Valid, request.Answer, urgent: request.Crisis, recipient: player, interrupted: request.Withdraw))
            {
                request.Withdraw();
            }
            return false;
        }
    }
}
