// 2.22.6.1 hotfix (package C): the power and canister fixes' switches, on <ShipFixes> in priorities.xml (each with its
// zh-TW note there). On by default; "false" is 2.22.6. cwp_board legacy turns every switch off for the round (Fixes.LegacyRound).
namespace CrewWorkPriorities
{
    /// <summary>&lt;ShipFixes&gt; (2.22.6.1): a relay a player's switch keeps open, fuel generators, single-use oxygen sources.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// switchrelay (2.22.6.1, power-4): a load starved behind a relay whose set_state or toggle input is wired straight to
        /// a switch, lever or button is "開關關著（設計）": said once in detail, not a blackout (no starved count, no Power item
        /// on the recovery checklists, not in the round's starved line). Off: 2.22.6 ("繼電器開著", counted).
        /// </summary>
        public static readonly Switch SwitchRelay = Add("ShipFixes", "switchrelay", true, "開關關著的繼電器不算缺電");
        /// <summary>
        /// fuelgens (2.22.6.1, power-6): vanilla's "charge batteries" leaves out fuel generators (a power container whose
        /// definition has no recharge, e.g. the ethanol generator), which it would "charge" forever. Off: 2.22.6.
        /// </summary>
        public static readonly Switch FuelGens = Add("ShipFixes", "fuelgens", true, "不給燃料發電機充電");
        /// <summary>
        /// refilltag (2.22.6.1, canisters-2): the safe-scrap content facts honour a refilling effect's own HasTag condition, so
        /// only what that tag names counts as refillable (a shelf refills refillableoxygensource, not every oxygensource: a
        /// single-use oxygen cell is spent, not "refillable"). Off: 2.22.6 (every item the Containable takes counts).
        /// </summary>
        public static readonly Switch RefillTag = Add("ShipFixes", "refilltag", true, "只有標成可充的才算可充");
    }
}
