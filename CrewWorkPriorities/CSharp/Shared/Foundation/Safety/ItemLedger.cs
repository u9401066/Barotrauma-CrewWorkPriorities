// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §11.3). Owner after fan-out: K1 (the record, cwp_items removed, the round line).
// Frozen: Deconstruct and Combine (K3 converts Empties.Safe/Trips and AIObjectiveSalvage, K4 AmmoStock.Jobs and
// AIObjectiveMergeAmmo). Lint R25: SetActive(true on a Deconstructor and .Combine( on items only here (a ratchet to 0).
using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The item-removal ledger (2.22.2 §11.3): every item CWP deconstructs or combines away goes through here, so it can be
    /// recorded (prefab, condition, room, who, why) before it is gone. C0: forwarding only (nothing recorded yet).
    /// </summary>
    internal static class ItemLedger
    {
        /// <summary>Starts <paramref name="machine"/> for <paramref name="by"/> (vanilla's SetActive(true, by, network event)), recording its inputs first (K1).</summary>
        public static void Deconstruct(Deconstructor machine, Character by, string why) =>
            machine?.SetActive(true, by, createNetworkEvent: true);

        /// <summary>Combines <paramref name="source"/> into <paramref name="target"/> (vanilla's Item.Combine), recording the source when it was removed or emptied (K1); vanilla's answer.</summary>
        public static bool Combine(Item target, Item source, Character by, string why) =>
            target != null && target.Combine(source, by);

        /// <summary>The console's cwp_items (removed, unknown). C0 stub: says it isn't there yet.</summary>
        internal static string Command(string arg) => "[CWP] cwp_items：這個版本還沒有內容（2.22.2 開發中）";
    }
}
