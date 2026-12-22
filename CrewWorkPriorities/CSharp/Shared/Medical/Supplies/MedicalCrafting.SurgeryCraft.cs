// 2.22.10.2 K5 (SPEC-2.22.10.2 §2 K5.3, <CareFixes surgerycraft>, needs craftincrisis): the crisis craft also makes what an
// operation misses. A Life patient (CarePlan Life) whose operation stopped at its last gate for an item too few usable copies of
// are aboard (Surgery.MissingFor: 2.22.10.2 review supply-4, locked, banned or pocketed ones and a suture count short included;
// "on the other side" is never listed, bringacross fetches that) gets
// that item as one more Life block when the item has a fabricator recipe; the crisis craft then plans exactly one batch of it
// as it does for a Miss.NoneAboard remedy (one job per patient, one crew-wide, the same blocks and self-check). Off: 2.22.10.1
// (the gate only says what is missing).
// Ref R170: Neurotrauma SurgicalEquipment.xml (the surgical items' fabricator recipes; facts only).
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The crisis craft's surgery blocks (2.22.10.2 K5, surgerycraft).</summary>
    internal static partial class MedicalCrafting
    {
        /// <summary>Scratch: the live care plans (CarePlan.Of).</summary>
        private static readonly List<CarePlan.Plan> surgeryPlans = new List<CarePlan.Plan>();
        /// <summary>Scratch: one patient's items missing at the operation's last gate (Surgery.MissingFor).</summary>
        private static readonly List<Identifier> surgeryMissing = new List<Identifier>();
        /// <summary>The (patient, item) pairs already said as handed to the crisis craft this round (the Detail line once each).</summary>
        private static readonly HashSet<(Character, Identifier)> surgeryFed = new HashSet<(Character, Identifier)>();

        /// <summary>
        /// Adds to <paramref name="into"/> every (patient, item) where a Life patient's operation misses an item with a recipe at
        /// its last gate (Surgery.MissingFor), once per pair; each new pair is said once ("[CWP 醫藥] 手術缺 …，交給危機做藥").
        /// </summary>
        private static void SurgeryBlocks(List<(Character Patient, Identifier Remedy)> into)
        {
            surgeryPlans.Clear();
            CarePlan.Of(surgeryPlans);
            foreach (var plan in surgeryPlans)
            {
                var p = plan.Patient;
                if (!plan.Life || p == null || p.Removed || p.IsDead || Surgery.MissingFor(p, surgeryMissing) == 0) { continue; }
                foreach (var id in surgeryMissing)
                {
                    if (id.IsEmpty || !HasRecipe(id) || into.Contains((p, id))) { continue; }
                    into.Add((p, id));
                    if (surgeryFed.Count > 256) { surgeryFed.Clear(); }
                    if (surgeryFed.Add((p, id)))
                    {
                        Log.Detail(LogArea.Medical, $"[CWP 醫藥] 手術缺 {Name(id)}（{p.Name}；船上兩側能用的不夠），交給危機做藥", Color.LightBlue);
                    }
                }
            }
            surgeryPlans.Clear();
            surgeryMissing.Clear();
        }

        /// <summary>The item has a fabricator recipe that costs no money and isn't a traitor's (whether one batch can start now is LookAt's).</summary>
        private static bool HasRecipe(Identifier id)
        {
            if (!ItemPrefab.Prefabs.TryGet(id, out var prefab)) { return false; }
            foreach (var recipe in prefab.FabricationRecipes.Values)
            {
                if (recipe.RequiredMoney <= 0 && !recipe.HideForNonTraitors) { return true; }
            }
            return false;
        }

        /// <summary>The grant's re-read (self-check 醫藥 (d)): the patient's operation misses <paramref name="remedy"/> at its last gate now.</summary>
        private static bool SurgeryMisses(Character p, Identifier remedy)
        {
            bool misses = p != null && Surgery.MissingFor(p, surgeryMissing) > 0 && surgeryMissing.Contains(remedy);
            surgeryMissing.Clear();
            return misses;
        }

        /// <summary>Round start: no pair said yet.</summary>
        private static void ResetSurgeryCraft()
        {
            surgeryPlans.Clear();
            surgeryMissing.Clear();
            surgeryFed.Clear();
        }
    }
}
