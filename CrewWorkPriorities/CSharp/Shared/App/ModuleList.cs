using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Every feature, in the order their per-bot hooks run (<see cref="Module.Tick"/>: what comes first gets the bot
    /// first), they are reset, read their settings and install their patches. What a feature registers is in its own
    /// class, in Register(). A new feature: write its Register(), then add it here.
    /// </summary>
    internal static class ModuleList
    {
        public static IReadOnlyList<Module> Create() => new List<Module>
        {
            // 2.21.1: the behaviour fixes' switches (<HandoverFixes> … <StationFixes>; cwp_board legacy turns them off for the
            // round), and the read-only audit (<Audit>) with the round's outcome monitors and report.
            Fixes.Register(),
            Audit.Register(),
            Outcomes.Register(),
            // 2.25.1: whether CWP is on for the round (settings, mode), and the round's end, once.
            RoundGate.Register(),
            RoundClose.Register(),
            CampaignSave.Register(),
            // 2.20.6: where home is (the sub, and our own station while joined), before every feature that asks it.
            HomeScope.Register(),
            // 2.22.2: the other mods' adapters (detected and their facts declared at the round start, one load line each).
            Integrations.Register(),
#if CLIENT
            // 2.22.3: the pause menu's "CWP 設定" button and window (client only; its patch stays when CWP is disabled).
            SettingsMenu.Register(),
            // 2.25.0: the same window as a page of the game's own Settings menu, tab Mod Settings.
            ModSettingsTab.Register(),
#endif
            // 2.24.0: every player is sent the crew's lines in his own language (the chat's per-receiver hook).
            SpokenLines.Register(),
            // 2.21.0: the crew work board (feed, roster, leases, chart, journal; its tick runs last in WorldState.Refreshed)
            // and the NPCs' minds. No per-bot hook: listed here for their round reset, their settings and the minds' patch.
            WorkBoard.Register(),
            // 2.22.2: the board's path cache (vanilla's own PathFinder, a few searches per frame within 1 ms).
            PathCache.Register(),
            Minds.Register(),
            // 2.22.0: the ship's domains' host (the ledger, the item scan, the tracked machines): its round reset only.
            DomainHost.Register(),
            // 2.22.2: the ship's event bus and dirty versions, the incident book (L1), the actuator and the failure memory:
            // their round resets only (the book and the actuator tick in WorldState.Refreshed, App/Wiring.cs).
            ShipEvents.Register(),
            IncidentBook.Register(),
            Actuator.Register(),
            // 2.22.4: the ship mode (L0) and the crew members' machines (L3): their round resets only (the mode and the machines
            // tick in WorldState.Refreshed or the frame driver's phases, App/Wiring.cs). 2.22.9 (K4): OldPathMeter is deleted.
            ShipMode.Register(),
            BotStates.Register(),
            // 2.22.5 (C0): recovery's checklists and the escort/warden mirrors: their round resets only (the checklists tick in
            // the phase-4 chain, App/Wiring.cs; the mirrors are stepped by their features' writes).
            RecoveryBook.Register(),
            Mirrors.Register(),
            // 2.25.0 (W3): how much of the crew's time is idle, and why (read only).
            IdleWatch.Register(),

            // The work: what a bot should be doing, its own wounds, how important each job is.
            TaskSpawner.Register(),
            Fabrication.Register(),
            SelfAid.Register(),
            SelfCare.Register(),
            // Before the priority rules: how long each bot has been in the flames, and taking it out, the same re-rank;
            // then who still goes to a reactor about to melt down, and taking the others out of its blast.
            FireSafety.Register(),
            Meltdown.Register(),
            PriorityRules.Register(),
            Heartbeat.Register(),
            RepairRules.Register(),
            // Before the progress watch: the reach a bot is told for the gap it stands under, and gaps judged out of reach.
            WeldReach.Register(),
            WeldWatch.Register(),
            // 2.22.6 K2 (SPEC-2.22.6 §3.9): the merged first-aid patches, before the features whose bodies they call.
            RescuePatches.Register(),
            FirstAidRules.Register(),
            RescueGate.Register(),
            NeurotraumaCare.Register(),
            MedicalKnowledge.Register(),
            // Items banned in medical.xml: the stores, the round start's containers, the round's line (the bots ask ItemBans themselves).
            Bans.Register(),
            MedicalCrafting.Register(),
            BloodTypes.Register(),
            BloodBank.Register(),
            // Which scanner a caregiver keeps (from Loadout's restock pass, below the blood work).
            HealthScanner.Register(),
            // Treatment beds: before Teamwork's stretcher and Casualty below, which look at its jobs.
            Surgery.Register(),
            // 2.21.2: the operating tables made ready in peace (gas, filter, a kit in the room).
            TablePrep.Register(),

            // Weapons, turrets and husks.
            Armory.Register(),
            Gunnery.Register(),
            // What the turrets cover outside (asked before a hostile out there keeps someone aboard).
            FieldsOfFire.Register(),
            TurretAmmo.Register(),
            AmmoStock.Register(),
            Husks.Register(),
            // 2.23.0 (K2): our station under attack (sets StationAlarm, which the home chores ask).
            StationDefence.Register(),

            // Outside: the escort order and what hangs on it, and who has to get home.
            Escort.Register(),
            Haul.Register(),
            Mining.Register(),
            AIObjectiveLeaveSub.Register(),
            SubAlert.Register(),
            Stranded.Register(),
            StayInside.Register(),
            // 2.22.0.2: our turrets' firing lanes (the shot guard, the crew in a lane, rescues into one); uses Stranded.
            FiringLanes.Register(),
            Trail.Register(),

            // Exploring. Travel before Scooters below: both hook AIObjectiveGoTo.Act, in this order.
            Travel.Register(),
            // 2.23.1: a site's waypoints joined up (for the round only), and off the groups that can't be.
            RouteMend.Register(),
            Hazards.Register(),
            LevelDangers.Register(),
            Supplies.Register(),
            SiteWork.Register(),

            // Getting through, and putting things where they belong.
            Unstuck.Register(),
            // 2.22.0.2: an outside edge Unstuck gave up on is avoided by everyone's paths for a while.
            OutsideEdges.Register(),
            // 2.23.1: our own sub's stretches that keep catching bots, over rounds, and the player's changes (cwp_route).
            RouteBook.Register(),
            Doorways.Register(),
            // 2.23.1: where idle bots stand.
            IdleRooms.Register(),
            // 2.20.6: nothing stored across the sub and our station (its guard runs ahead of storage's by patch priority).
            Ownership.Register(),
            Storage.Register(),
            Sidearm.Register(),
            FloorSweep.Register(),
            Pockets.Register(),
            Recharge.Register(),
            ReactorFuel.Register(),
            // Home's oxygen and fuel machines (our own station's, the sub's when its air is at stake), after the reactor:
            // its hand is never taken. Reads 2.20.5's <HomePort> too, after <Home> (registered first).
            Refuel.Register(),
            // 2.20.7: home kept as a routine (the overhaul while docked, the upkeep round, the station's restock), after the
            // machines: a bot one of them just took isn't idle any more.
            Upkeep.Register(),
            // 2.20.7: spent tanks, cells, rods and fuel tanks refilled, recycled or binned (the swaps above hand theirs over), a
            // crew-wide routine on its own timer with one trip at a time.
            Empties.Register(),
            // 2.23.0 (K4): large piles of them by crate, after the routine whose survey names them; the residents who lend a hand.
            BulkHaul.Register(),
            StationHands.Register(),
            // 2.22.1 母港自主: the home loop (mode, backlog, the sub watch, the rest), after every 2.20.7 home routine above (they
            // pick their bots first and count as its backlog); then what publishes home jobs: the players' requests, the stock
            // targets with their crafting and the decon bin, and the station's spares, surplus, tidying and docked summary.
            HomeLoop.Register(),
            PlayerRequests.Register(),
            StockTargets.Register(),
            Harbor.Register(),
            // 2.23.0 K1: the household list and the station's power (reads the features above, says one line per docking).
            Household.Register(),
            // 2.23.0 (K3): dirty rooms cleaned at home, vent nests burned out.
            Cleaning.Register(),
            Nests.Register(),
            // 2.23.0 K5: what the player decides: buying the list, wiring new devices (the surgery consent is Surgery's).
            Purchase.Register(),
            PowerWiring.Register(),

            // The crew among themselves, and their gear.
            Teamwork.Register(),
            // 2.25.2: a player's second at a patient, his spotter at a gun, what the crew asks of him.
            Partners.Register(),
            Lending.Register(),
            Kills.Register(),
            InjuryLog.Register(),
            Toolkit.Register(),
            Gathering.Register(),
            Lights.Register(),
            AIObjectiveEscort.Register(),
            Scooters.Register(),
            // The suit run first: SuitChoice's log leaves out the suit it has given the bot.
            SuitRun.Register(),
            SuitChoice.Register(),

            // Passengers, setting out, and the helm.
            Passengers.Register(),
            Readiness.Register(),
            Departure.Register(),
            OutpostHands.Register(),
            HelmWatch.Register(),
            BattleDoors.Register(),

            // After everything above: the lines that queued up go out when their turn comes.
            Speech.Register(),

            // Mostly driven by their own patches and by the situation's refresh.
            DivingGear.Register(),
            FireFighting.Register(),
            Extinguishers.Register(),
            Precious.Register(),
            Senses.Register(),
            Awareness.Register(),
            Investigation.Register(),
            Swimming.Register(),
            SelfRescue.Register(),
            Tidy.Register(),
            CloseCombat.Register(),
            RearAid.Register(),
            WorldState.Register(),
            Perf.Register(),
            Reports.Register(),
            Incidents.Register(),
            BuddyAid.Register(),
            OutsideRescue.Register(),
            Outfit.Register(),
            // 2.21.3 (P0 #19): the combat loadout, after Outfit and the armory (its trips and the everyday swaps share one clothes trip).
            CombatGear.Register(),
            DamageControl.Register(),
            // 2.22.3: keeping dry rooms dry (the flooding compartments' boundary doors; updated from DamageControl.Refresh).
            PressureDoors.Register(),
            SealGuard.Register(),
            Dispatch.Register(),
            FoamGrenades.Register(),
            RescueFight.Register(),
            Casualty.Register(),
            Triage.Register(),
            // Small wounds that heal by themselves: their trends and verdicts (after the forecast, before the report reads them).
            Watch.Register(),
            // Whether each treatment helped, judged against the trends Watch just sampled; other mods' medical items.
            Efficacy.Register(),
            // Other mods' medical items that declare nothing, used by their own effects: the round's console line.
            Derivation.Register(),
            // What the medic tells the crew (after the signs were sampled this second).
            MedBrief.Register(),
            // The caregiver's rounds in quiet times (after the report: it asks whether the medic is standing by).
            Rounds.Register(),
            // Other mods' broken definitions repaired in memory (patches on constructors and the settings' sweep; no hook).
            ContentFixes.Register(),
        };
    }
}
