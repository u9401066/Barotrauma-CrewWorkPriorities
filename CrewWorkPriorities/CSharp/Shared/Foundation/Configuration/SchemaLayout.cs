// contract 2.22.3 C0 (SPEC-2.22.3 §3.3, §4.2): the frozen layout table. Owner after C0: K2 (it may move a section after
// reading its class summary and records the move in the 2.22.3 NOTES-K2, removed at its settle; the self-check fails only on unmapped sections).
// 2.22.3 K2: the table read against every registered SettingsSection and its class summary (Refuel, Tidy added; Carry, Readiness,
// Lights to Logistics; Bans, Rounds, Watch, Passengers, Scanner to Medical); the Integrations switches are features (their tab
// is Compat, not Advanced); Applies checked by grep (the 2.22.3 NOTES-K2, removed): the Integrations switches and logfile apply at once (Wiring.cs
// Config.Loaded → Integrations.Redeclare; LogFile.Wanted reads Fixes.LogFile.On at every write), and of ContentFixes only the
// repairs already made in memory wait for a restart (the extinguisher's is checked at every spray).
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
            // 2.25.0 S1: the settings window in the game's Settings menu, as settingsmenu.
            "runtimefixes.modsettings",
            // 2.22.4 (SPEC-2.22.4 §8): the unsampled patch timing is a diagnostic.
            "runtimefixes.patchclock",
            // 2.26.0 (H3): when CWP's code is compiled; what the crew does is the same.
            "runtimefixes.warmup",
            // 2.27.0 (Q): what this computer's F3 shows.
            "runtimefixes.quietf3",
            // 2.22.7 (C0, SPEC-2.22.7 §4.4, §8): the host-side consumption file is upkeep of the host's disk, not an older path.
            "stockfixes.persist",
        };

        /// <summary>
        /// Fixes switches whose kind is Feature, not Restore (§3.3): "section.attr" in lower case, or "section.*". K2: every
        /// &lt;Integrations&gt; adapter switch (its false turns an adapter off, not back to an older CWP path; §4.2 puts it in Compat).
        /// </summary>
        private static readonly HashSet<string> features = new HashSet<string>(StringComparer.Ordinal)
        {
            "incidentfixes.salvage", "gearfixes.alarm", "combatfixes.standasideall", "combatfixes.laneplayers", "shipfixes.pressuredoors", "integrations.*",
            // 2.22.4 (SPEC-2.22.4 §8): the order ask is a new line, not an older path.
            "machinefixes.orderask",
            // 2.22.5 (C0, SPEC-2.22.5 §4.4, §8): recovery, the door restore and the departure devices are new behaviour (vanilla
            // has none of them); waterparty, survey and suitdeadline stay Restore (their false is the 2.22.4 path).
            "incidentfixes.recovery", "incidentfixes.recoverydoors", "shipfixes.readydevices",
            // 2.22.6 (C0, SPEC-2.22.6 §4.4, §8): crafting the missing remedy in a crisis is new behaviour (Medical tab, CareFixes'
            // section); careplan, explicitstakes, rescueboard, outsideretry and evaccarry stay Restore (Advanced). Every 2.22.6
            // key applies at once (each is read at use time, once a second); coverwait is a number on CareFixes' Medical tab, as
            // 2.22.5's waterrange stays on its section's tab beside a Restore switch (the layout has no "applies with" link).
            "carefixes.craftincrisis",
            // 2.22.7 (C0, SPEC-2.22.7 §4.4, §8): the stock ledger, the purchase list, the storage rows and wreck salvage are new
            // behaviour; salvagewrecks sits beside salvage (IncidentFixes' Combat tab). jobswave2 stays Restore (Advanced).
            // triphours goes with ledger and keeptrips with persist (no "applies with" link in the layout: each is read at use).
            "stockfixes.ledger", "stockfixes.advisebuy", "stockfixes.storage", "incidentfixes.salvagewrecks",
            // 2.22.7 (FIXPLAN-1218, 12-18 rounds, F3): homefixes.widthfold and homefixes.endtags stayed Restore (2.22.10: Features,
            // below) and apply at once (widthfold is read per chat line, endtags at the round's end).
            // 2.22.8 (C0, SPEC-2.22.8 §4.4, §8): PowerFeed is new work (its false is the 2.22.3 diagnosis only, not an older path);
            // it needs shipfixes.starvedwhy (no diagnosis, no response) — written here, the layout has no "applies with" link.
            // The five board switches (fireboard, doorboard, reactorowner, weldboard, helpboard) and boardfixes.dockhulls stay
            // Restore (Advanced); doorboard also reaches incidentfixes.recoverydoors and shipfixes.pressuredoors (their
            // publishers state intents when it is on; their labels are unchanged). The K5 and K6 switches of FIXPLAN-1218
            // §3.1-§3.3 (combatfixes armedwindow escortgap escortammo gunnergrace stableline armoryammo, incidentfixes
            // covertenure, homefixes keepwatch stationpatient, carefixes opiateguard lifefirst needlerenew deusizine castbandage
            // bloodfit missingnow memokey arrestfirst) are Restore too (false is the 2.22.7 path) and apply at once.
            "shipfixes.powerfeed",
            // 2.22.9 (C0, SPEC-2.22.9 §3.4, decisionLog G20): the reclassification review. Each of these runs no CWP code for its
            // behaviour when false (vanilla decides, or the behaviour does not exist), so it keeps its key as a Feature on its
            // section's tab; homefixes.watch, homefixes.loop and gearfixes.combatgear failed the rule (false ran an older CWP
            // path) and are retired. The kept Restore switches (Fixes.KeptRestore, Tier B) stay on Advanced until 2.23 (2.22.10).
            "actuatorfixes.labels", "incidentfixes.checklist", "incidentfixes.enemyvessel", "homefixes.requests", "homefixes.fabhelp",
            "homefixes.craft", "homefixes.deconbin", "homefixes.stock", "homefixes.summary", "homefixes.rest", "shipfixes.ascend",
            "shipfixes.airalert", "gearfixes.approach",
            // 2.22.10 (C0, SPEC-2.22.10 §3.1, D-10.2, decisionLog "2.22.10 reclassification"): five batch-B keys whose false runs
            // no CWP code for their behaviour (no advice sentence, no round-end tags, no width folding, no station-patient clock
            // or yield, no sortie ammo top-up). keepwatch, stableline, surgerycall and cleanupcrates failed (false runs the older
            // rule) and stay Restore until 2.23 with the other kept keys (Fixes.KeptRows).
            "homefixes.stationadvice", "homefixes.endtags", "homefixes.widthfold", "homefixes.stationpatient", "combatfixes.armoryammo",
            // 2.25.2 (package F): the split between the guns and the leaks under fire by a forecast (false = the fixed shares).
            "combatfixes.fightback",
            // 2.22.10 (C0, §3.3, §8.1): the departure recall on the board (false = vanilla: no recall, no missing line). Departure's
            // tab; applies at once (read when the helm dwell starts a departure).
            "departure.recall",
            // 2.22.10 review (invariants-3, experience-9): the docked roster scope (selfcheck-10) is new behaviour; false runs no
            // scope (every bot that passes the free test bids). Board tab (BoardFixes' section); applies at once (read per bid).
            "boardfixes.dockscope",
            // 2.22.10.1 (hotfix, play 12-21): bringing a life-saver over the dock is new behaviour (false: none brought, vanilla's
            // search stays on its side); so is the lapse clock of a wearing-off hold (false: no clock, the 2.22.10 call). CareFixes'
            // Medical tab; both apply at once (read per rescue look, per offer, per call). The round clock's pricing and its hold
            // are new too (false: the death forecast only; vanilla ends the round); holdround needs roundclock (no "applies with" link).
            "carefixes.bringacross", "carefixes.wearoff", "carefixes.roundclock", "carefixes.holdround",
            // 2.22.10.2 (C0, SPEC-2.22.10.2 §2, decisionLog G44): the life-critical operation (urgentonly, cutinarrest, makeroom,
            // prepurgent), propofol, the surgical crafting and the outpost clinic's advice are new behaviour on CareFixes' Medical
            // tab; the surgical stock rows and (2.22.10.2 review, correctness-7) the home stay's shopping list on StockFixes'
            // Logistics tab. The planned pressure key was not built (decisionLog G46). Each runs no CWP code
            // for its behaviour when false (2.22.10.1) and applies at once (read per plan, per fetch, per row, per docking).
            // <HomeStock append> is an observed module switch (a Feature on HomeStock's Logistics tab, default false).
            "carefixes.urgentonly", "carefixes.cutinarrest", "carefixes.makeroom", "carefixes.prepurgent",
            "carefixes.propofol", "carefixes.surgerycraft", "carefixes.clinic", "stockfixes.surgical", "stockfixes.homelist",
            // 2.23.0 K1 (SPEC-2.23.0 §1): the station's power advice and the household list are new behaviour (false: neither
            // exists); HomeFixes' Logistics tab, both at once (read every 5 s and per question).
            "homefixes.powersense", "homefixes.household",
            // 2.23.0 (K3, SPEC-2.23.0 §3): cleaning dirty rooms at home and burning out vent nests are new behaviour (false: no CWP
            // code for it runs). HomeFixes' Logistics tab; both apply at once (read every step).
            "homefixes.cleaning", "homefixes.nests",
            // 2.23.0 K5 (SPEC-2.23.0 §5): the wiring help (default false: nothing is wired; tab Choices, applies at once).
            "homefixes.wiring",
            // 2.23.0 (K4, SPEC-2.23.0 §4): hauls by crate and the residents' help are new behaviour; false runs no CWP code for them
            // (one piece per trip; residents as their own mod has them). bulkmin goes with bulkhaul. Both apply at once.
            "stockfixes.bulkhaul", "homefixes.stationhands",
            // 2.26.2: the station's used-up things to the deconstructor (false: they are left alone, as before); HomeFixes' tab, read at each look.
            "homefixes.stationscrap",
            // 2.23.0 (K2): the station's defence and the check of the order of answers are new behaviour (false: vanilla's fights, no
            // check). HomeFixes' Logistics tab; both apply at once (read each second).
            "homefixes.stationdefence", "homefixes.responseorder",
            // 2.25.0 (W2, W3): the cabinets players set, the armory's key holders first, an idle bot's longer walk and the hands sent back
            // aboard from an outpost are new behaviour (false: none of their code runs). Their sections' tabs; read at use time.
            "stockfixes.assign", "stockfixes.armorykey", "boardfixes.idlewalk", "homefixes.outposthands",
            // 2.26.0 (F2): no half recipe at the fabricator (false: what there is is brought); HomeFixes' tab, read at each look.
            "homefixes.fabwhole",
            // 2.26.2: a small craft keeps its own set (false: 2.26.1, a sled takes only what it holds); StockFixes' tab, read as the map is made.
            "stockfixes.craftset",
            // 2.26.2: the crew's gear out of our own station (false: the station's things stay there); read each second.
            "homefixes.stationgear",
            // 2.26.2: the stocks of the sub and our station in balance (false: no stock crosses the dock by itself); read at each look.
            "homefixes.balance",
        };

        /// <summary>
        /// K2: settings that wait for a restart (§3.3; grep evidence in the 2.22.3 NOTES-K2, removed): the content repairs made in memory at load
        /// (ContentFixes wearables and skill aliases stay repaired until the game restarts) and the pause menu's button.
        /// </summary>
        private static readonly HashSet<string> nextLaunch = new HashSet<string>(StringComparer.Ordinal)
        {
            "contentfixes.wearables", "contentfixes.skillaliases", "runtimefixes.settingsmenu", "runtimefixes.modsettings",
            // 2.26.0 (H3): read once, when CWP is loaded.
            "runtimefixes.warmup",
            // 2.27.0 (Q): the same.
            "runtimefixes.quietf3",
        };

        /// <summary>
        /// Settings read once at the round start besides root enabled (2.22.4 review paths-3: PatchClock.Latch runs from
        /// FrameDriver.Reset, so the patch clock waits for the next round).
        /// </summary>
        private static readonly HashSet<string> nextRound = new HashSet<string>(StringComparer.Ordinal)
        {
            "runtimefixes.patchclock",
            // 2.22.5 (integrator, the 2.22.5 NOTES-K2 §2, removed): the recovery machine is built with its deadline (RecoveryBook.BuildMachine) and
            // rebuilt only when no checklist is live or at the round start, so a new deadline waits for that.
            "incidentfixes.recoverydeadline",
            // 2.22.7 (C0, SPEC-2.22.7 §4.4): the consumption file is read at the round start (ConsumptionFile.Load), and the
            // executor is never switched in the middle of live trips (D-7.13).
            "stockfixes.persist", "boardfixes.jobswave2",
            // 2.22.8 (C0, SPEC-2.22.8 §8, D-8.22): no lease owner is swapped in the middle of a round.
            "boardfixes.fireboard", "boardfixes.doorboard", "boardfixes.reactorowner", "boardfixes.weldboard", "boardfixes.helpboard",
        };

        /// <summary>Entries whose tab is not their section's (§6: starvedwhy is in Comms).</summary>
        private static readonly Dictionary<string, SettingTab> tabOverrides = new Dictionary<string, SettingTab>(StringComparer.Ordinal)
        {
            ["shipfixes.starvedwhy"] = SettingTab.Comms,
            // 2.22.5 (C0, SPEC-2.22.5 §4.4; zh-TW summary: 收尾、重開門、出港列裝置放在「損管」分頁): recovery is damage control's
            // work, so its switches and its deadline sit on the Damage tab, not IncidentFixes' Combat; readydevices is already
            // there (ShipFixes). waterrange and cluehorizon stay on Combat and suitminutes on Damage (their sections' tabs);
            // waterparty, survey and suitdeadline are Restore (Advanced). Every 2.22.5 key but recoverydeadline applies at
            // once (Config.Load reads it again and each is read at use time); recoverydeadline is in nextRound (the 2.22.5 NOTES-K2 §2, removed).
            ["incidentfixes.recovery"] = SettingTab.Damage,
            ["incidentfixes.recoverydoors"] = SettingTab.Damage,
            ["incidentfixes.recoverydeadline"] = SettingTab.Damage,
            // 2.22.7 (C0, SPEC-2.22.7 §8; zh-TW summary: 記錄檔案在「進階／維運」): the consumption file and its size are the
            // host's upkeep, on Advanced; the ledger, the purchase list and the storage rows stay on StockFixes' Logistics tab.
            ["stockfixes.persist"] = SettingTab.Advanced,
            ["stockfixes.keeptrips"] = SettingTab.Advanced,
            // 2.22.8 (C0, SPEC-2.22.8 §4.4): PowerFeed is damage control's work, not a report (starvedwhy's Comms override stays).
            ["shipfixes.powerfeed"] = SettingTab.Damage,
            // 2.22.9 (C0, SPEC-2.22.9 §3.4): the crew list icons are the board's (what each bot does), the post-battle list is
            // damage control's (as recovery's switches above).
            ["actuatorfixes.labels"] = SettingTab.Board,
            ["incidentfixes.checklist"] = SettingTab.Damage,
            // 2.23.0 K5: beside <Purchase> and <Consent>.
            ["homefixes.wiring"] = SettingTab.Choices,
            // 2.25.1: the owner's decision of 2026-12-23 is a choice, not a detail of the medbay.
            ["surgery.carryplayers"] = SettingTab.Choices,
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
            return features.Contains(s.Key) || features.Contains(section + ".*") ? SettingKind.Feature : SettingKind.Restore;
        }

        /// <summary>
        /// When a change applies (§3.3, checked by grep in K2): next round for root enabled (the master gate at the round start)
        /// and RuntimeFixes.patchclock (latched at the round start);
        /// after a restart for the content repairs made at load and RuntimeFixes.settingsmenu (§6: read per machine at launch);
        /// at once for the rest (Config.Load reads them again; the Integrations switches are declared again on Config.Loaded and
        /// the log file asks its switch at every line).
        /// </summary>
        private static SettingApplies AppliesOf(SettingInfo s, bool root)
        {
            if ((root && s.Key == "enabled") || nextRound.Contains(s.Key)) { return SettingApplies.NextRound; }
            return nextLaunch.Contains(s.Key) ? SettingApplies.NextLaunch : SettingApplies.Now;
        }

        /// <summary>The table of §4.2 (Overview holds only root enabled; Advanced the Restore switches and unmapped sections).</summary>
        private static Dictionary<string, SettingTab> Table()
        {
            var t = new Dictionary<string, SettingTab>(StringComparer.OrdinalIgnoreCase);
            void Put(SettingTab tab, params string[] sections)
            {
                foreach (var s in sections) { t[s] = tab; }
            }
            // K2 moves (the 2.22.3 NOTES-K2, removed): Watch, Rounds, Bans (Medical/*: watchful waiting, ward rounds, medical.xml bans), Passengers
            // (Medical/FirstAid: passenger care) and Scanner (Medical/Supplies: the health scanner) to Medical; Carry (the carry
            // ledger, Logistics/Storage/Tidy), Readiness (Logistics/Departure: the port checklist) and Lights (Escort/Equipment:
            // the escorts' flashlights) to Logistics; Refuel and Tidy (Logistics, missing from the table) added.
            // 2.22.4: MachineFixes (the ship mode, the crew member's machine, the lease mirror) with the board.
            Put(SettingTab.Board, "Board", "BoardFixes", "Dispatch", "Teamwork", "Partners", "Minds", "MindFixes", "Awareness", "Senses", "KnowingFixes",
                "HandoverFixes", "Investigate", "MachineFixes");
            Put(SettingTab.Damage, "DamageFixes", "ShipFixes", "ActuatorFixes", "Hazards", "Dangers", "Crisis", "FireSafety", "FireTeam", "FarFire",
                "Extinguishers", "FoamGrenade", "Doorways", "SealGuard", "SuitRun", "SuitChoice", "Swimming", "SelfRescue", "OutsideRescue",
                "Meltdown", "ReactorFuel", "Recharge", "WeldReach", "Toolkit", "Upkeep");
            Put(SettingTab.Medical, "Medical", "CareFixes", "Injuries", "Triage", "Surgery", "Resuscitation", "BloodBank", "BuddyAid",
                "MedReport", "RescueGate", "Husks", "Watch", "Rounds", "Bans", "Passengers", "Scanner");
            Put(SettingTab.Combat, "CombatFixes", "CloseCombat", "Armory", "AmmoStock", "FieldsOfFire", "Sidearm", "Kills", "BattleDoors",
                "Gunnery", "IncidentFixes");
            Put(SettingTab.Logistics, "Supplies", "Storage", "Pockets", "Precious", "Empties", "FloorSweep", "Lending", "Outfit", "GearFixes",
                "Home", "HomeFixes", "HomePort", "HomeRequests", "HomeStock", "StationFixes", "Departure", "Escort", "Sites",
                "SiteWork", "Mining", "Trail", "Helm", "Carry", "Readiness", "Lights", "Refuel", "Tidy", "StockFixes");
            // 2.23.0 K5: what the player decides.
            Put(SettingTab.Choices, "Purchase", "Consent");
            Put(SettingTab.Comms, "Speech", "Logging", "Audit", "RuntimeFixes");
            // Neurotrauma's section names its own tab (SettingsSection.Tab, Integrations/Neurotrauma; a mod's name stays out of here, R26).
            Put(SettingTab.Compat, "Integrations", "ContentFixes", "SafetyFixes");
            return t;
        }
    }
}
