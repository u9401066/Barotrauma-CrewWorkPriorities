// contract 2.22.3 C0 (SPEC-2.22.3 §3.3, §4.2): the frozen layout table. Owner after C0: K2 (it may move a section after
// reading its class summary and records the move in NOTES-K2; the self-check fails only on unmapped sections).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Where each setting goes in the settings window (2.22.3 §3.3, §4.2): its kind, tab, order and when it applies, its key
    /// and its label tag, set once when the schema creates the entry (declared or observed).
    /// </summary>
    internal static class SchemaLayout
    {
        /// <summary>The next order number (declaration order, then read order).</summary>
        private static int next;

        /// <summary>Sections seen with no tab in the table (the self-check names them).</summary>
        private static readonly SortedSet<string> unmapped = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The tab of every module section and Fixes element (§4.2), case ignored.</summary>
        private static readonly Dictionary<string, SettingTab> tabs = Table();

        /// <summary>Fixes switches whose kind is Ops, not Restore (§3.3): "section.attr" in lower case, or "section.*".</summary>
        private static readonly HashSet<string> ops = new HashSet<string>(StringComparer.Ordinal)
        {
            "safetyfixes.*", "runtimefixes.logtiers", "runtimefixes.logfile", "runtimefixes.speechcaps", "runtimefixes.usersettings",
            "runtimefixes.snapshot", "runtimefixes.settingsmenu", "boardfixes.record", "shipfixes.starvedwhy",
        };

        /// <summary>Fixes switches whose kind is Feature, not Restore (§3.3).</summary>
        private static readonly HashSet<string> features = new HashSet<string>(StringComparer.Ordinal)
        {
            "incidentfixes.salvage", "gearfixes.alarm", "combatfixes.standasideall", "shipfixes.pressuredoors",
        };

        /// <summary>Entries whose tab is not their section's (§6: starvedwhy is in Comms).</summary>
        private static readonly Dictionary<string, SettingTab> tabOverrides = new Dictionary<string, SettingTab>(StringComparer.Ordinal)
        {
            ["shipfixes.starvedwhy"] = SettingTab.Comms,
        };

        /// <summary>Sections seen with no table entry (the self-check's list; empty when every section has a tab).</summary>
        public static IReadOnlyCollection<string> Unmapped => unmapped;

        /// <summary>Sets the entry's Key, LabelKey, Kind, Tab, Order (the next number) and Applies.</summary>
        public static void Classify(SettingInfo s)
        {
            if (s == null) { return; }
            string section = s.Section ?? "";
            string attr = (s.Attr ?? "").ToLowerInvariant();
            bool root = section.Length == 0;
            s.Key = root ? attr : section.ToLowerInvariant() + "." + attr;
            s.LabelKey = root ? "cwp.setting.root." + attr : "cwp.setting." + s.Key;
            s.Order = next++;
            s.Kind = KindOf(s, root);
            s.Tab = s.Kind == SettingKind.Restore ? SettingTab.Advanced
                : root ? (attr == "enabled" ? SettingTab.Overview : attr == "trace" ? SettingTab.Comms : SettingTab.Board)
                : tabOverrides.TryGetValue(s.Key, out var moved) ? moved : TabOf(section);
            s.Applies = AppliesOf(s, root);
        }

        /// <summary>A section's tab declared by its feature (<see cref="SettingsSection.Tab"/>; Config.Load, before the section is read).</summary>
        public static void Map(string section, SettingTab tab)
        {
            if (string.IsNullOrEmpty(section)) { return; }
            tabs[section] = tab;
            unmapped.Remove(section);
        }

        /// <summary>The tab of a section (the table of §4.2); unknown: Advanced, and the section is remembered as unmapped.</summary>
        public static SettingTab TabOf(string section)
        {
            if (string.IsNullOrEmpty(section)) { return SettingTab.Board; }
            if (tabs.TryGetValue(section, out var tab)) { return tab; }
            unmapped.Add(section);
            return SettingTab.Advanced;
        }

        /// <summary>
        /// The kind (§3.3): a Fixes switch is Restore unless it is an Ops or Feature exception; root trace is Ops, the other
        /// root switches Value (§6: enabled); an observed switch is a Feature; every number, word, list and text is a Value.
        /// </summary>
        private static SettingKind KindOf(SettingInfo s, bool root)
        {
            if (s.Type != SettingType.Bool) { return SettingKind.Value; }
            if (root) { return s.Key == "trace" ? SettingKind.Ops : SettingKind.Value; }
            if (s.Source == SettingSource.Observed) { return SettingKind.Feature; }
            string section = s.Section.ToLowerInvariant();
            if (ops.Contains(s.Key) || ops.Contains(section + ".*")) { return SettingKind.Ops; }
            return features.Contains(s.Key) ? SettingKind.Feature : SettingKind.Restore;
        }

        /// <summary>
        /// When a change applies (§3.3): next round for root enabled, every Integrations switch and RuntimeFixes.logfile; after a
        /// restart for ContentFixes (content patched at load) and RuntimeFixes.settingsmenu (§6: read per machine at launch);
        /// at once for the rest.
        /// </summary>
        private static SettingApplies AppliesOf(SettingInfo s, bool root)
        {
            string section = (s.Section ?? "").ToLowerInvariant();
            if ((root && s.Key == "enabled") || section == "integrations" || s.Key == "runtimefixes.logfile") { return SettingApplies.NextRound; }
            if (section == "contentfixes" || s.Key == "runtimefixes.settingsmenu") { return SettingApplies.NextLaunch; }
            return SettingApplies.Now;
        }

        /// <summary>The table of §4.2 (Overview holds only root enabled; Advanced the Restore switches and unmapped sections).</summary>
        private static Dictionary<string, SettingTab> Table()
        {
            var t = new Dictionary<string, SettingTab>(StringComparer.OrdinalIgnoreCase);
            void Put(SettingTab tab, params string[] sections)
            {
                foreach (var s in sections) { t[s] = tab; }
            }
            Put(SettingTab.Board, "Board", "BoardFixes", "Dispatch", "Teamwork", "Minds", "MindFixes", "Awareness", "Senses", "KnowingFixes",
                "HandoverFixes", "Investigate", "Watch", "Rounds", "Bans");
            Put(SettingTab.Damage, "DamageFixes", "ShipFixes", "ActuatorFixes", "Hazards", "Dangers", "Crisis", "FireSafety", "FireTeam", "FarFire",
                "Extinguishers", "FoamGrenade", "Doorways", "SealGuard", "SuitRun", "SuitChoice", "Swimming", "SelfRescue", "OutsideRescue",
                "Meltdown", "ReactorFuel", "Recharge", "Lights", "WeldReach", "Toolkit", "Upkeep");
            Put(SettingTab.Medical, "Medical", "CareFixes", "Injuries", "Triage", "Surgery", "Resuscitation", "BloodBank", "BuddyAid", "Carry",
                "MedReport", "RescueGate", "Husks");
            Put(SettingTab.Combat, "CombatFixes", "CloseCombat", "Armory", "AmmoStock", "FieldsOfFire", "Sidearm", "Kills", "BattleDoors",
                "Readiness", "Gunnery", "IncidentFixes");
            Put(SettingTab.Logistics, "Supplies", "Storage", "Pockets", "Precious", "Empties", "FloorSweep", "Lending", "Outfit", "GearFixes",
                "Home", "HomeFixes", "HomePort", "HomeRequests", "HomeStock", "StationFixes", "Departure", "Passengers", "Escort", "Sites",
                "SiteWork", "Mining", "Scanner", "Trail", "Helm");
            Put(SettingTab.Comms, "Speech", "Logging", "Audit", "RuntimeFixes");
            // Neurotrauma's section names its own tab (SettingsSection.Tab, Integrations/Neurotrauma; a mod's name stays out of here, R26).
            Put(SettingTab.Compat, "Integrations", "ContentFixes", "SafetyFixes");
            return t;
        }
    }
}
