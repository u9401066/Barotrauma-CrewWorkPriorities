namespace CrewWorkPriorities
{
    /// <summary>
    /// What the lower layers need from the ones above them, without knowing them: connected here, once, before anything
    /// else runs. Everything else calls downwards (tools/structure.txt has the layers, check-all.ps1 checks them).
    /// </summary>
    internal static class Wiring
    {
        public static void Connect()
        {
            Modules.Use(ModuleList.Create());
            // 2.22.9 C0 (SPEC-2.22.9 §3.2, §9): the retired-settings note in the speech language (Foundation cannot see Crew).
            SectionReader.Say = Lines.Get;
            SectionReader.Language = () => Lines.Language;
            // 2.24.0 (L1): who reads which language (Foundation cannot see Crew).
            Languages.OtherReaders = PlayerLanguages.Others;
            Languages.OfClient = PlayerLanguages.Of;
#if SERVER
            Compat.LanguageTold = PlayerLanguages.FromClient;
            Compat.CargoReply = CrewDecisions.Reply;
#elif CLIENT
            CrewDecisions.Show = CargoPrompt.Show;
#endif

            // New settings: the bots' work is planned again from the start, and the medical knowledge is built again on
            // its next use (derive="false" or a medical.xml change applies now, not a round later).
            Config.Loaded = () =>
            {
                TaskSpawner.PlanAgain();
                MedicalKnowledge.BuildAgain();
                // The sources aboard are read again by the reloaded <Hazards emitters> (2.21.3 review fix 2).
                Hazards.SourcesChanged();
                // 2.22.2 review (consistency-4): an <Integrations> switch applies now, not at the next round start.
                if (Barotrauma.GameMain.GameSession?.IsRunning == true) { Integrations.Redeclare(); }
            };

            // Once a second, from the new situation; the seal guard goes by damage control's clocks (who may seal which
            // room), the fire teams by what damage control just worked out, and the damage-control jobs by all three (the
            // fire teams read last second's jobs).
            WorldState.Refreshed = () =>
            {
                DamageControl.Refresh();
                SealGuard.Refresh();
                FireFighting.Refresh();
                Dispatch.Refresh();
                BoardPublishers();
                // 2.22.0: the ship picture: the ledger from this second's clocks, then the needs and the reports; before the
                // board's tick, which may read them. Only decisions and records, like the rest of Refresh.
                ShipPicture.Tick();
                // 2.22.2: the incident book (L1) from its sources' signals, after the ledger and before the board reads it.
                // 2.22.4: the ship mode (L0) from this second's signals and incidents (it ticks in both slicer modes).
                IncidentsAndShipMode();
                // 2.21.0: the work board's decisions last, so they read this second's damage-control jobs, fire teams and seal
                // guard. Only decisions: Refresh can run inside vanilla's target loops; the board applies them in Heartbeat.
                // 2.22.4: the roster half, then the solve half (phases 5 and 6).
                WorkBoard.ComputeRoster();
                WorkBoard.ComputeSolve();
                // 2.22.2: the actuator watches the leases it runs (done, unreachable, stalled, revoked, too dangerous).
                Actuator.Watch(GameClock.Now);
                // 2.21.1: the outcome monitors (read-only), after every decision of this second.
                Outcomes.Tick();
                TraceIncidents();
            };
            // 2.22.4 (§3.6): the same chain as eight phases at k/8 s, one per frame, run by the frame driver (the think hook)
            // while <RuntimeFixes slicer> is on; the lazy chain above stays for slicer=false and when no frame came for 2 s.
            // Budgets in ms at phasebudget 2 (the driver scales them); only the outcome monitors may be deferred.
            Phases.Set(Phase.Items, () => { ItemScan.Swap(); }, 1.5f, false);
            Phases.Set(Phase.World, WorldState.Situation, 2f, false);
            Phases.Set(Phase.Damage, () => { DamageControl.Refresh(); SealGuard.Refresh(); }, 2f, false);
            Phases.Set(Phase.FireDispatch, () => { FireFighting.Refresh(); Dispatch.Refresh(); BoardPublishers(); }, 2f, false);
            Phases.Set(Phase.Domains, () => { ShipPicture.Tick(); IncidentsAndShipMode(); }, 2f, false);
            Phases.Set(Phase.Roster, WorkBoard.ComputeRoster, 1.5f, false);
            Phases.Set(Phase.Solve, () => { WorkBoard.ComputeSolve(); Actuator.Watch(GameClock.Now); }, 2f, false);
            Phases.Set(Phase.Outcomes, Outcomes.Slice, 1f, true);
            // 2.22.4 review (runtime-3): deferred, phase 7 still looks at the crew, the clocks and the losses every second.
            Phases.SetLight(Phase.Outcomes, Outcomes.Core);
            // 2.22.10 audit (perf-1): the trace's incident log runs after phase 7, outside its budget and phase_max.
            Phases.SetAfter(Phase.Outcomes, TraceIncidents);
            // 2.22.4: the ship mode's signals (App reads every layer; K2 fills the reads).
            ShipMode.Signals = ShipSignalSource.Read;

            WorldState.StaysHostile = Husks.StaysHostile;
            // The sub can't spare hands for the station's ordinary work: damage control's crisis, intruders aboard, a fire
            // aboard (the sub-only flags), or the departure recall.
            // 2.22.4 (§3.1): the ship mode's answer once it is live (<MachineFixes shipmode>), else the 2.22.3 flags.
            HomeScope.SubNeedsHands = () => ShipMode.Live ? ShipMode.NeedsHands
                : HomeScope.NeedsHands(DamageControl.Level, WorldState.Boarded, WorldState.Intruders.Count, FireFighting.Active, HomeScope.Recall);
            // CWP's own jobs that count among the station's workers (the cap): the carry-back trip, a swap at a station machine.
            // 2.22.1: and a home job on the station's side (HomeJobs).
            HomeScope.CwpStationJob = c => (Ownership.OnTrip(c) && HomeScope.InStation(c)) || Refuel.OnStationJob(c) || Upkeep.OnStationJob(c) || Empties.OnStationJob(c) || HomeJobs.OnStationJob(c) || Nests.OnStationJob(c) ||
                (Executor.Trips.FromStation(c) && !HomeScope.InStation(c)); // 2.26.2: on its way there for its gear
            // 2.22.1 母港自主: the ship's watch held aboard (the station gate), and what the take gate needs from the features:
            // a player's recent move (Ownership), a player's own craft (Fabrication, P3 sets it), the decon bin (P3).
            HomeScope.WatchHeld = () => ShipWatch.Watcher != null;
            TakeGate.PlayerMovedWithin = Ownership.PlayerTouchedWithin;
            TakeGate.MovedBy = Ownership.PlayerToucher;
            TakeGate.StaySince = () => Harbor.StaySince;
            // 2.27.0: what the dock's gate asks: how many a side keeps, what never crosses, what crossed this stay.
            DockGate.FloorOf = Harbor.FloorOf;
            DockGate.StaysPut = Harbor.StaysPut;
            DockGate.Crossed = Harbor.Crossed;
            TakeGate.InDeconBin = DeconBins.Holds;
            TakeGate.Hauled = item => BulkHaul.Claims(item) || Harbor.Carries(item); // 2.23.0; 2.26.2: what somebody carries over the dock too
            // A known sub repair that can't be worked on now (waiting for the pumps, shut in for a fire) doesn't hold the station's.
            HomeScope.RepairWorkable = i => !DamageControl.WaitsForPumps(i) && !FireSafety.ShutIn(i.CurrentHull);
            // 2.22.2: the failure memory keeps a bot off a task it just failed (K4); the enemy vessel's signals (K3).
            Leases.Blocked = FailMemory.Blocked;
            IncidentBook.Sources = EnemyVessel.Feed;
            // 2.22.4 (§3.4): the breach and fire incidents' sources (K3), after the enemy vessel's.
            IncidentBook.Sources += Breach.Feed;
            IncidentBook.Sources += Fire.Feed;
            // 2.22.6 (C0, SPEC-2.22.6 §3.4): the casualty incident's source (K1), after the hazards'; it checks <CareFixes careplan>.
            IncidentBook.Sources += Casualty.Feed;
            OpenWork.Bedside = Casualty.Bedside;
            OpenWork.EscortRescuer = MedicDuty.EscortHand;
            InjuryLog.TreatmentEffect = NeurotraumaCare.IncisionPulse;
            // 2.22.5 (C0, SPEC-2.22.5 §3.2, §6): recovery's checklists (K2): an item builder per incident kind, the probe, the
            // quiet gate (ShipMode-based, §3.2; the old flags with shipmode off) and the merged completion line.
            RecoveryBook.Builders[IncidentKind.EnemyVessel] = (key, since, into) => Recovery.Build(IncidentKind.EnemyVessel, key, since, into);
            RecoveryBook.Builders[IncidentKind.Breach] = (key, since, into) => Recovery.Build(IncidentKind.Breach, key, since, into);
            RecoveryBook.Builders[IncidentKind.Fire] = (key, since, into) => Recovery.Build(IncidentKind.Fire, key, since, into);
            // 2.22.6 (C0, SPEC-2.22.6 §3.4, D-6.7): a casualty adds no recovery items (its follow-up is the plan's Deferred step);
            // RecoveryBook observes only the enemy vessel, breaches and fires, so it never opens an empty casualty checklist.
            RecoveryBook.Builders[IncidentKind.Casualty] = (key, since, into) => { };
            RecoveryBook.Probe = Recovery.Probe;
            RecoveryBook.Quiet = ShipSignalSource.RecoveryQuiet;
            // 2.22.6 (K3 merge, NOTES-K3 §2.1): the ward round's ship test (ShipMode.Calm; the old flags with shipmode off).
            Rounds.Unrest = ShipSignalSource.RoundsUnrest;
            RecoveryBook.SayDone = Recovery.SayDone;
            // 2.22.5 recheck 5 (r5b-1): a survey nobody can take is a quiet dead letter (no D7 crisis, no Recovered hold); 2.27.0: and
            // a breach nobody can go out for while damage control isn't running.
            WorkBoard.QuietLetter = key => Investigation.QuietLetter(key) ?? Dispatch.QuietLetter(key);
            // 2.22.8 (integrator, ROADMAP §2.22.8 review, ARCHITECTURE 2.22.8 stock ledger): the stock ledger's Announce rows as quiet dead letters.
            WorkBoard.QuietPosts = BoardKinds.StockQuietPosts;
            Awareness.CareThreshold = c => Patients.CareThreshold(null, null, c);
            // Neurotrauma's serious signs too: an organ failing at full vitality is a patient the crew should know about.
            Awareness.NeedsCare = c => MedicalKnowledge.NeedsCare(c) || Triage.Serious(c);
            // The passengers and our station's dwellers (<Passengers dwellers>) as patients the crew knows about (a dweller
            // unless "none"); with <Passengers dispatch="false"> the passengers as before 2.20.7 (only who sees them), and
            // people for the air unless "none".
            Awareness.CaredPatient = c => Patients.KindOf(c) == PatientKind.Dweller ? Passengers.Reported(c) : Passengers.Settings.Dispatch && Patients.KnownOutsider(c);
            Awareness.CountDwellers = () => Passengers.Settings.Dwellers != DwellerCare.None;
            HomeScope.CargoAllows = Storage.MayStoreOnCargo;
            Speech.Approach = Conversation.Approach;
            Speech.FollowTalk = Conversation.Update;
            Speech.Listener = CargoSpace.Listener;
            Speech.HandoffCrew = () => Roster.Bots;
            Speech.Replaced = Kills.Replaces;
            // 2.22.2 review (spec-16): an enemy sub contained or recovered still has able hostiles aboard or near (the boarding
            // fight), so it stays a crisis for speech; only Closed is calm. (spec-18): a Ship stake skips the caps only when sinking.
            Speech.Unsettled = () => SealGuard.SinkingNow || IncidentBook.Open(IncidentKind.EnemyVessel) || WorkBoard.DeadLetterOpen()
                || IncidentBook.Any(IncidentKind.EnemyVessel, IncidentState.Contained, IncidentState.Recovered);
            Speech.Sinking = () => SealGuard.SinkingNow;
            // 2.22.4 (§3.1): the radio's crisis from the ship mode once it is live. 2.22.10 review (cleanup-3): while it is not
            // (its tick faulted), the 2.22.3 flags, so a fault never reads as calm.
            Speech.ShipCrisis = () => ShipMode.Live ? ShipMode.Crisis : ShipSignalSource.FlagCrisis() || (Speech.Unsettled?.Invoke() ?? false);
            // 2.22.10 recheck 2 (r2b-1): the ship gates fall back to the same flags while the mode is not live.
            ShipMode.FlagGate = ShipSignalSource.FlagGate;
            // 2.22.2 review (spec-9, §20.3): one out-of-place rule for every instruction to a player.
            Speech.OutOfPlace = (p, now, away) => away ? Surgery.UnderFire(p, now) : Surgery.Untimely(p, now);
            // 2.21.0: what the roster needs from the features (orders, fitness, reflexes, the 2.20 claims), every kind's
            // executor spec, and the tether (the ship's watch takes no ordinary station work).
            RosterClaims.Connect();
            BoardKinds.Connect();
            // 2.22.7 C0 (SPEC-2.22.7 §3.8, W2): the trip table moved into Board (Executor.Trips); its two feature calls.
            Executor.Trips.Forget = TaskSpawner.Forget;
            Executor.Trips.DamageActive = () => DamageControl.Active;
            // 2.22.8 C0 (SPEC-2.22.8 §3.5, §6): the chart's door sides from the doorways (K2; true until then and with doorboard off).
            HullChart.DoorSide = Doorways.OpenableFrom;
            // 2.22.9 (K3 merge, NOTES-K3 §1, §3.10): the crew sortie's open hands count against the WaterFromAboard budget with
            // the water places (the clearing's budget post-pass reads the Job kind's spec).
            BoardJobs.JobBudget = Escort.SortieBudget;
            // 2.22.9 recheck 5 (r5a-1): only a grantee still aboard counts against that budget.
            WorkBoard.AtHome = HomeScope.IsAtHome;
            // 2.25.2: work nobody can take is asked of a free player by name.
            WorkBoard.PlayerFor = Partners.AskedByBoard;
            WorkBoard.PlayerAsked = Partners.NoteAskedByBoard;
            // 2.23.0 (K2): the chores stop while our station is under attack or being cleared.
            BoardJobs.Suspended = StationDefence.Suspends;
            // 2.26.2: a station job goes to a resident before the crew.
            BoardJobs.HandTakes = StationHands.Takes;
            // 2.22.7 review (jobs-3): a legacy run (jobswave2 off) of an owner whose 2.22.6 pick claimed an errand is held the
            // same way (a pinned Errand lease, the roster sees the bot busy; the lapse stops the run).
            // R36 kept jobswave2 2.22.10
            BoardJobs.LegacyClaim = (bot, job, objective, lapse) =>
            {
                var key = job.Offer.Key;
                // R36 kept jobswave2 2.22.10
                RosterSweep.Claim(bot, (ErrandSource)key.Sub, key.Target, job.Offer.Label, job.Offer.Source, job.Offer.Class,
                    Barotrauma.Entity.FindEntityByID((ushort)job.Offer.SiteHull) as Barotrauma.Hull, objective, held: () => BoardJobs.Holder(key) == bot, lapse: lapse);
            };
            // 2.22.2: the board's risk terms read the firing lanes, the stay-inside window and the hazards (K2).
            RiskSources.Connect();
            HomeScope.Tethered = Roster.TetherReason;
            // The journal names CWP's own trips by what they are ("拿 繃帶 給 Carlton"), vanilla's objectives as before.
            var vanillaWords = Journal.Describe;
            Journal.Describe = o => o != null && Executor.Trips.TryGet(o, out var trip) ? trip.Describe() : vanillaWords(o);
        }

        /// <summary>2.22.8 (C0, SPEC-2.22.8 §11): the FireTeam publisher's perf slot.</summary>
        private static readonly Perf.Slot firePerf = Perf.Own("滅火隊");
        /// <summary>2.22.8 (C0, §11): the door arbiter's perf slot.</summary>
        private static readonly Perf.Slot doorPerf = Perf.Own("門的決定");
        /// <summary>2.22.8 (C0, §11): the reactor owner's perf slot.</summary>
        private static readonly Perf.Slot ownerPerf = Perf.Own("反應爐主人");
        /// <summary>2.22.8 (C0, §11): PowerFeed's perf slot.</summary>
        private static readonly Perf.Slot feedPerf = Perf.Own("缺電處理");
        /// <summary>2.26.0: the parts of the fourth phase that had no name (it was the slowest one in four of five rounds of 12-22).</summary>
        private static readonly Perf.Slot bookPart = Perf.Part("事故簿"), modePart = Perf.Part("船的模式"), recoveryPart = Perf.Part("收尾：每秒");

        /// <summary>
        /// 2.22.8 (C0, SPEC-2.22.8 §6): the FireTeam offers (K1), the door decisions (K2), the reactor's owner (K3) and PowerFeed
        /// (K3), once a second after the dispatch (both slicer modes: Phase.FireDispatch and the lazy chain), each in its own
        /// try and perf slot. Each checks its own switch.
        /// </summary>
        private static void BoardPublishers()
        {
            double now = GameClock.Now;
            long started = Perf.Begin();
            try { FireFighting.Publish(now); }
            catch (System.Exception e) { ModLog.Error("滅火隊工作", e); }
            finally { Perf.End(firePerf, started); }
            started = Perf.Begin();
            try { DoorIntents.Publish(now); }
            catch (System.Exception e) { ModLog.Error("門的決定", e); }
            finally { Perf.End(doorPerf, started); }
            started = Perf.Begin();
            try { ReactorOwner.Publish(now); }
            catch (System.Exception e) { ModLog.Error("反應爐主人", e); }
            finally { Perf.End(ownerPerf, started); }
            started = Perf.Begin();
            try { Dispatch.PublishPowerFeed(now); }
            catch (System.Exception e) { ModLog.Error("缺電處理", e); }
            finally { Perf.End(feedPerf, started); }
        }

        /// <summary>
        /// 2.22.10 (NOTES-K1 §1.3, SPEC-2.22.10 §3.8, lint R18): the trace incident log, out of the SortObjectives postfix, in the
        /// Outcomes phase (run and light) and the lazy chain. Incidents.Update keeps its own clock and returns at once with trace
        /// off; authority only, its own perf slot and try.
        /// </summary>
        private static void TraceIncidents()
        {
            if (!Config.Trace || !Config.IsAuthority) { return; }
            long started = Perf.Begin();
            try { Incidents.Update(); }
            catch (System.Exception e) { ModLog.Error("Incidents", e); }
            finally { Perf.End(Perf.IncidentLog, started); }
        }

        /// <summary>
        /// 2.22.5 (C0): then the open-water publisher and recovery's checklists, each in its own try too.
        /// 2.22.4 recheck (r3b-1): the incident book and the ship mode, each in its own try, so a fault in one (a feed on a
        /// half-removed hull) neither stops the ship mode (which would go stale and fall back) nor, in the lazy chain, the
        /// board's roster, solve, actuator and outcome monitors after it. Each fault is named ("[CWP 例外] 事故簿", "船的模式").
        /// </summary>
        private static void IncidentsAndShipMode()
        {
            long started = Perf.Begin();
            try { IncidentBook.Tick(); }
            catch (System.Exception e) { ModLog.Error("事故簿", e); }
            finally { Perf.End(bookPart, started); }
            started = Perf.Begin();
            try { ShipMode.Tick(); }
            catch (System.Exception e) { ModLog.Error("船的模式", e); }
            finally { Perf.End(modePart, started); }
            // 2.22.5 (C0, SPEC-2.22.5 §3.1 "Publisher placement", §6): the open-water threat cache and offers (K1; solved in phase
            // 6 of the same second), then recovery's checklists (K2), each in its own try like the two above. Both slicer modes
            // run this method (Phase.Domains and the lazy chain), so slicer=false calls them at the same point.
            double now = GameClock.Now;
            try { Boarding.Water.Tick(now); }
            catch (System.Exception e) { ModLog.Error("開放水域", e); }
            try { RecoveryBook.Tick(now); }
            catch (System.Exception e) { ModLog.Error("收尾", e); }
            // 2.22.10 (K3, §3.11, D-10.15, APPROX A-10.5; NOTES-K3 §1): recovery's own second (the blackout memory, the Reload
            // waive's watch, the merged done line, the survey asks), moved out of DoorControl.Update (phase 2) to here, after the
            // checklists; authority only.
            if (Config.IsAuthority)
            {
                started = Perf.Begin();
                try { Recovery.Tick(now); }
                catch (System.Exception e) { ModLog.Error("收尾", e); }
                finally { Perf.End(recoveryPart, started); }
            }
        }
    }
}
