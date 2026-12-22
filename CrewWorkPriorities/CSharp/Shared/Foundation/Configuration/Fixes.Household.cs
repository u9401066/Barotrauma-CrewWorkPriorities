// 2.23.0 K1 (SPEC-2.23.0 §1): the station's power advice and the household list, on <HomeFixes> in priorities.xml (each with its
// zh-TW note there). New behaviour, on by default; "false" is vanilla (none of it exists). Both apply at once.
namespace CrewWorkPriorities
{
    /// <summary>&lt;HomeFixes&gt; (2.23.0, K1): the station's power and the household list.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// powersense (2.23.0 K1; Feature; applies now): docked at home, every 5 s: what the station's sources can give, what its
        /// devices draw with the batteries' charging apart, how long the fuel lasts, and what would fix a shortage, read from
        /// the content's own catalog; said when it changes and to a player at a power device's panel. Never writes a device,
        /// buys or wires anything. Off: none of it (the starved diagnosis' lines as before).
        /// </summary>
        public static readonly Switch PowerSense = Add("HomeFixes", "powersense", true, "哨站用電夠不夠和怎麼補");
        /// <summary>
        /// household (2.23.0 K1; Feature; applies now): the household list on "!狀態" and cwp_home, its most important line on
        /// docking, and its "要你決定" rows in the docked summary. Off: none of it.
        /// </summary>
        public static readonly Switch HouseholdList = Add("HomeFixes", "household", true, "家務清單");
    }
}
