using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Blood typing and the blood bank use the same checks for the copy in hand and the one they fetch.</summary>
    internal static partial class BloodTypes
    {
        /// <summary>
        /// NT CS 2.1.2 (NTItemsData, bloodanalyzer) uses raw condition and consumes a donor card in slot zero as if
        /// it were a blank cartridge. Leave that card in place. A cartridge already loaded belongs to its analyser.
        /// </summary>
        internal static bool Ready(Item item, Identifier id)
        {
            if (item == null || item.Removed || item.Prefab.Identifier != id || item.Condition <= 0f) { return false; }
            if (id == AIObjectiveBloodTest.Cartridge && item.Container?.Prefab.Identifier == Analyser) { return false; }
            if (id != Analyser) { return true; }
            return item.Condition >= AnalyserCharge && item.OwnInventory?.GetItemAt(0)?.HasTag(DonorCard) != true;
        }

        private static SupplyAsk AskFor(Character medic, Identifier id) =>
            new SupplyAsk(medic, medic, null, null, id == BloodBank.EmptyPack ? DrawNeed.Rescue : DrawNeed.Normal, life: false);

        /// <summary>Checked again on arrival, including a card put in while the medic walked.</summary>
        internal static Item InHand(Character medic, Identifier id)
        {
            var ask = AskFor(medic, id);
            return medic.Inventory?.FindItem(i => Ready(i, id) && SupplySource.Judge(i, ask) == SupplyMiss.None, recursive: true);
        }

        /// <summary>Vanilla must be able to open it and the medic must have a route to its room.</summary>
        private static bool CanFetch(Item item, Character medic) =>
            item.GetRootInventoryOwner() is not Character && item.CurrentHull != null && item.HasAccess(medic) &&
            !(medic.AIController is HumanAIController ai && ai.UnsafeHulls.Contains(item.CurrentHull)) &&
            float.IsFinite(HullChart.Seconds(medic, item.CurrentHull));

        /// <summary>Appraisal reads only this prefab's stock. A copy reserved by another errand is unavailable.</summary>
        internal static bool CanGet(Character medic, Identifier id)
        {
            if (InHand(medic, id) != null) { return true; }
            var ask = AskFor(medic, id);
            foreach (var item in MedStock.Of(id))
            {
                if (Ready(item, id) && SupplySource.Judge(item, ask) == SupplyMiss.None && CanFetch(item, medic)) { return true; }
            }
            return false;
        }

        /// <summary>Pick only at the start of the fetch. Both the trip and its parent can be interrupted.</summary>
        internal static AIObjectiveGetItem FetchFor(AIObjective parent, Character medic, AIObjectiveManager manager, Identifier id, WorkKey key)
        {
            var ask = AskFor(medic, id).WithKey(key);
            var item = SupplySource.Pick(i => Ready(i, id) && CanFetch(i, medic), ask, out _);
            if (item == null) { return null; }
            var get = SupplySource.Fetch(medic, item, manager, equip: id == Analyser);
            if (get == null || !SupplySource.Claim(item, key)) { return null; }
            void Release()
            {
                SupplySource.Unclaim(item, key);
                parent.Completed -= Release;
                parent.Abandoned -= Release;
                get.Completed -= Release;
                get.Abandoned -= Release;
            }
            parent.Completed += Release;
            parent.Abandoned += Release;
            get.Completed += Release;
            get.Abandoned += Release;
            return get;
        }
    }
}
