// target: CrewWorkPriorities/CSharp/Shared/App/BoardKinds.cs
// contract 2.21.0 (base commit, revision 2). Owner: the integrator (WP0); no package edits it: each spec's body lives in
// its feature. 2.22.9 (D1): cwp_board legacy and its BoardKinds.Legacy.cs are retired (BoardConsole says so).
namespace CrewWorkPriorities
{
    /// <summary>
    /// Hands every kind's spec to the board's executor (App knows the features; the board doesn't): the medical kinds,
    /// the turret and helm kinds, the suits, the reactor warden and the minds' cover requests; and connects cwp_board's
    /// "check" (the live checks in Dev). Called once from Wiring.
    /// </summary>
    internal static partial class BoardKinds
    {
        /// <summary>Defines every 2.21.0 kind's spec and the console's delegates.</summary>
        public static void Connect()
        {
            Executor.Define(Patients.SelfCareSpec()); // V3 no-risk: pinned to the bot treating itself where it stands (no trip to cap).
            Executor.Define(Patients.HelpSpec());
            // 2.22.6 (C0, SPEC-2.22.6 §3.3; K1): Treat, Carry and SeekCare board-solved. 2.22.9 (K2 merge, NOTES-K2 §2): the
            // 2.21.0 owner specs are gone (rescueboard retired); these are the kinds' only specs.
            Executor.Define(Patients.TreatBoardSpec());
            Executor.Define(Patients.CarryBoardSpec());
            Executor.Define(Patients.SeekCareBoardSpec());
            Executor.Define(Gunnery.GunSpec()); // V3 no-risk: owner-solved: Gunnery seats the gunner by its own post test (board-2 Gun is K2's).
            Executor.Define(Gunnery.WatchSpec()); // V3 no-risk: owner-solved: Gunnery seats the watch by its own post test (board-2 Watch is K2's).
            Executor.Define(Gunnery.StandbySpec());
            Executor.Define(HelmWatch.HelmSpec());
            Executor.Define(DivingGear.SuitUpSpec()); // V3 no-risk: pinned to the bot putting on its own suit (it makes the bot safer).
            Executor.Define(DivingGear.StowSuitSpec()); // V3 no-risk: pinned to the bot taking off its own suit, only where the air is safe.
            // 2.22.8 (C0, SPEC-2.22.8 §3.7; K3): the reactor's single owner (C0: the 2.22.5 warden spec it wraps).
            Executor.Define(ReactorOwner.Spec());
            Executor.Define(Minds.CoverSpec());
            Executor.Define(ClaimSpec(WorkKind.FireTeam)); // V3 no-risk: a claim its owner registers after its own test (the board's FireTeam spec is board-solved).
            Executor.Define(ClaimSpec(WorkKind.DamageDuty)); // V3 no-risk: a claim its owner registers after its own test (the board's DamageDuty spec is board-solved).
            // 2.22.8 (C0, SPEC-2.22.8 §3.1, §3.2, §3.6; K1, K2): FireTeam and DoorJob board-solved, each defined after the claim spec
            // (or the default) so it is asked first and holds only while its BoardDecides does (fireboard, doorboard; C0: never).
            // Their When must not read Executor.Spec of their own kind.
            Executor.Define(FireFighting.BoardSpec());
            Executor.Define(DoorIntents.BoardSpec());
            // 2.22.2 (K4): the damage duties onto the board (ADDENDUM §3.3). 2.22.9 (K4, D-9.1): the actuated-claim spec (P2) is
            // deleted; the board's spec is the kind's only one, and with the kind off or isolated vanilla acts.
            Executor.Define(Dispatch.BoardSpec());
            // 2.22.2 (K4, ADDENDUM §3.4): the generic board job and its sources (the ammo pilot, the post-battle checklist, salvage).
            Executor.Define(BoardJobs.Spec());
            // 2.22.2 (K3, ADDENDUM §20.1/§20.2): boarding cover and extraction from an enemy vessel (Life layer, the escort objective).
            Executor.Define(Boarding.Spec());
            Executor.Define(Extract.Spec());
            BoardJobs.Sources = Jobs;
            // 2.22.3 (C0; K3): the pressure doors' close jobs (Ship layer, ErrandSource.PressureDoor).
            BoardJobs.Sources += PressureDoors.Offer;
            // 2.22.5 (C0, SPEC-2.22.5 §6): recovery's door-restore jobs (K2, ErrandSource.DoorRestore) and the clue surveys (K4,
            // ErrandSource.Investigation), after the pressure doors. Each checks its own switch (recoverydoors, survey).
            // 2.22.5 review (spec-5): both under one own perf slot, so §11's budget (≤ 0.2 ms a second) reads on the 效能 line.
            BoardJobs.Sources += RecoveryJobs;
            // 2.22.6 (C0, SPEC-2.22.6 §6, §11): the medical board jobs (K3: the outside rescue, buddy aid, the ward round,
            // Teamwork; K4: medical crafting, the blood bank, blood typing), after recovery's, timed together.
            BoardJobs.Sources += MedicalJobs;
            // 2.22.7 (C0, SPEC-2.22.7 §6): the logistics board jobs (wave 2 and the stock ledger's), after the medical ones, each
            // in its own try and perf slot (BoardKinds.Logistics.cs).
            BoardJobs.Sources += LogisticsJobs;
            // 2.22.8 (C0, SPEC-2.22.8 §6): Teamwork's help jobs (K4, helpboard) and the battery charge jobs (K3, powerfeed).
            BoardJobs.Sources += HelpAndPowerJobs;
            // 2.23.0 (K2): leaving a station the crew can't hold (nothing published otherwise).
            BoardJobs.Sources += StationDefence.Publish;
            Actuator.Monitors = Monitors;
            Actuator.RoundReset = RoundReset;
            // 2.22.2 (K4, SPEC §2.7): the order each CWP objective shows on the client's crew list. 2.22.7 C0: what CWP's own
            // objectives are is the Board's (Executor.Owned reads Executor.Trips itself).
            Labels.For = ObjectiveLabels.For;
            // 2.22.1 母港自主: the sub watch and the home jobs (Deliver: the players' requests; Restock: the stock targets and the station).
            Executor.Define(SubWatch.KeepSpec());
            // 2.22.10 (K1, SPEC-2.22.10 §3.2 V1, CWP121): the two kinds that had only the executor's made-up default spec get it
            // by name (the same new KindSpec(kind) the default makes: behaviour-equal), so every kind is registered here.
            Executor.Define(new KindSpec(WorkKind.Relief)); // V3 no-risk: a request a mind or a feature makes for its holder's task; the board grants nothing.
            Executor.Define(new KindSpec(WorkKind.Errand)); // V3 no-risk: a feature's one-bot claim registered after its own free test; the board grants nothing.
            Executor.Define(HomeJobs.Spec(WorkKind.Deliver));
            Executor.Define(HomeJobs.Spec(WorkKind.Restock));
            // The minds' appraisal of a boss fight (Board can't name Combat).
            Minds.Boss = () => Gunnery.Boss;
            BoardConsole.Check = DevTest.LiveCheck;
            BoardConsole.CheckSteps = DevTest.LiveSteps;
        }

        /// <summary>The board jobs' sources, once a second (BoardJobs.Tick): the ammo pilot, the post-battle checklist, wreck salvage.</summary>
        private static void Jobs(double now)
        {
            AmmoStock.PublishJobs(now);
            WreckSalvage.Publish(now);
        }

        /// <summary>2.22.5 (SPEC-2.22.5 §11): the perf slot of recovery's door jobs and the clue surveys (phase 6).</summary>
        private static readonly Perf.Slot recoveryJobsPerf = Perf.Own("收尾工作");

        /// <summary>Recovery's door-restore jobs and the clue surveys, once a second, timed together.</summary>
        private static void RecoveryJobs(double now)
        {
            long started = Perf.Begin();
            try
            {
                Recovery.PublishJobs(now);
                Investigation.Publish(now);
            }
            finally { Perf.End(recoveryJobsPerf, started); }
        }

        /// <summary>2.22.6 (SPEC-2.22.6 §11: the medical publishers ≤ 0.3 ms a second together): their perf slot (phase 6).</summary>
        private static readonly Perf.Slot medicalJobsPerf = Perf.Own("醫療工作");

        /// <summary>
        /// 2.22.6 (C0): the medical board jobs, once a second, each in its own try (one failing costs only its own jobs this
        /// second) and timed together. Each publisher checks its own switch (outsideretry, craftincrisis; 2.22.9: rescueboard
        /// and careplan are retired, always on) and the surgery jobs follow &lt;Surgery operate&gt; and the board's jobs.
        /// </summary>
        private static void MedicalJobs(double now)
        {
            long started = Perf.Begin();
            try
            {
                try { OutsideRescue.Publish(now); } catch (System.Exception e) { ModLog.Error("出艙救援工作", e); }
                try { BuddyAid.Publish(now); } catch (System.Exception e) { ModLog.Error("同伴互助工作", e); }
                try { Rounds.Publish(now); } catch (System.Exception e) { ModLog.Error("巡房工作", e); }
                try { Teamwork.Publish(now); } catch (System.Exception e) { ModLog.Error("協同醫療工作", e); }
                try { MedicalCrafting.Publish(now); } catch (System.Exception e) { ModLog.Error("醫療用品工作", e); }
                try { BloodBank.Publish(now); } catch (System.Exception e) { ModLog.Error("血庫工作", e); }
                try { BloodTypes.Publish(now); } catch (System.Exception e) { ModLog.Error("驗血型工作", e); }
                // 2.22.9 (K2 merge, NOTES-K2 §1, D-6.16): the surgeon and the closer on the board (Medical/Surgery/SurgeryJobs.cs,
                // its own perf slot 手術). Without it no operation starts (Surgery.Operations only records wants).
                try { SurgeryJobs.Offer(); } catch (System.Exception e) { ModLog.Error("手術工作", e); }
                // 2.22.6 (K1 merge, NOTES-K1 §1): the deferred definitive treatment (CareFollowUp, Rest layer; careplan and calm only).
                try { CarePlan.PublishFollowUps(now); } catch (System.Exception e) { ModLog.Error("延後治療工作", e); }
            }
            finally { Perf.End(medicalJobsPerf, started); }
        }

        /// <summary>2.22.8 (SPEC-2.22.8 §11): the perf slot of the help and battery jobs (phase 6).</summary>
        private static readonly Perf.Slot helpPowerJobsPerf = Perf.Own("協作與電池工作");

        /// <summary>2.22.8 (C0): Teamwork's help jobs and the battery charge jobs, once a second, each in its own try, timed together.</summary>
        private static void HelpAndPowerJobs(double now)
        {
            long started = Perf.Begin();
            try
            {
                try { Teamwork.HelpJobs(now); } catch (System.Exception e) { ModLog.Error("協作雜務工作", e); }
                try { PowerFeed.Batteries(now); } catch (System.Exception e) { ModLog.Error("電池充電工作", e); }
            }
            finally { Perf.End(helpPowerJobsPerf, started); }
        }

        /// <summary>The actuator's once-a-second monitors (App: they read the features): the post-battle checklist, the salvage sites and the misses.</summary>
        private static void Monitors(double now)
        {
            PostBattle.Tick(now);
            // 2.22.7 (C0, SPEC-2.22.7 §3.9): who stands in which wreck or ruin, hostile sightings, our sub's motion (K3).
            SalvageSites.Tick(now);
            Outcomes.WatchMisses(now);
        }

        /// <summary>The round resets that ride on the actuator's module.</summary>
        private static void RoundReset()
        {
            PostBattle.Reset();
            WreckSalvage.Reset();
            // 2.22.6 (C0): the care plans start again each round.
            CarePlan.Reset();
            // 2.22.7 (C0): the salvage sites and the stock ledger start again each round.
            SalvageSites.Reset();
            StockLedger.Reset();
            Outcomes.ResetMisses();
        }

        /// <summary>
        /// 2.21.1 (4a): a 2.20 claim (the fire teams, the damage-control duties) is specified like Treat: its vanilla loop
        /// (extinguish fires, fix leaks) also does other work, so a parked claim caps nothing and comes back only by its owner's
        /// presence test. 2.22.9 (D1): always (claimspecs retired), the kind's default spec; a feature's spec with its own When
        /// (the fire and damage boards') is still asked first. DoorJob keeps the plain default.
        /// </summary>
        private static KindSpec ClaimSpec(WorkKind kind) => new KindSpec(kind)
        {
            SharedObjective = true,
            ParkCap = false,
        };
    }
}
