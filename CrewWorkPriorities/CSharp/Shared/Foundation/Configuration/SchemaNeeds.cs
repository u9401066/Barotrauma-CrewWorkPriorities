// 2.27.0 (M20): some settings do nothing without a certain mod. What each needs is named by what the mod makes possible (a word of the
// table's gives="…", Integrations/*/integration.xml), never by the mod, so another mod that brings the same un-greys it.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What a setting needs from a mod to have any effect (the settings window greys it while nothing brings that).</summary>
    internal static class SchemaNeeds
    {
        /// <summary>By key ("carefixes.propofol") or whole element ("surgery.*").</summary>
        private static readonly Dictionary<string, Capability> needs = Table();

        /// <summary>The capability a setting needs; null: it works without any.</summary>
        internal static Capability? Of(string section, string key) =>
            needs.TryGetValue(key ?? "", out var one) || needs.TryGetValue((section ?? "").ToLowerInvariant() + ".*", out one) ? one : null;

        /// <summary>A whole element's need, declared by its feature (<see cref="SettingsSection.Needs"/>).</summary>
        internal static void Map(string section, Capability need) => needs[section.ToLowerInvariant() + ".*"] = need;

        private static Dictionary<string, Capability> Table()
        {
            var t = new Dictionary<string, Capability>(StringComparer.Ordinal);
            void Put(Capability need, params string[] keys)
            {
                foreach (string key in keys) { t[key] = need; }
            }
            Put(Capability.Surgery, "surgery.*", "consent.*", "carefixes.playergates", "carefixes.surgerycall", "carefixes.prepsafe", "carefixes.urgentonly",
                "carefixes.cutinarrest", "carefixes.makeroom", "carefixes.prepurgent", "carefixes.propofol", "carefixes.surgerycraft", "stockfixes.surgical");
            Put(Capability.BloodTypes, "bloodbank.*", "carefixes.bloodfit");
            Put(Capability.Fractures, "carefixes.castbandage");
            Put(Capability.Organs, "carefixes.needlerenew", "carefixes.opiateguard", "triage.vitals");
            // The station's: our own station, not a port's.
            Put(Capability.Station, "home.enabled", "home.stationhands", "home.linger", "home.reserveoxygen", "home.reservefuel",
                "homefixes.stationhands", "homefixes.stationscrap", "homefixes.stationgear", "homefixes.stationdefence", "homefixes.stationadvice",
                "homefixes.stationcap", "homefixes.stationspares", "homefixes.stationfuel", "homefixes.stationpatient", "homefixes.powersense",
                "homefixes.balance", "homefixes.cleaning", "homefixes.handover", "homefixes.endtags", "homefixes.playercare", "homefixes.wiring",
                "stockfixes.homelist", "boardfixes.dockscope", "homestock.stationkeep", "refuel.station", "refuel.airwarn", "upkeep.restock");
            return t;
        }
    }
}
