// 2.22.0 P2: the executor's band (59, 60) by name. The table comes from the compiled IL ("tools\inspect.ps1 bands <dll>": the
// priority constants by value and where they are used, the run-time sums on the toppriority setting); the values are named here, and the
// literal sites use these constants, so the IL is unchanged (inspect compare: same). CWP100 (inspect structure) fails on
// a float literal in (59, 60) anywhere else. P4 may add constants only in its marked section at the end.
namespace CrewWorkPriorities
{
    /// <summary>
    /// 優先度表 (2.22 design §3.7): every value CWP gives vanilla's objective priorities between the fight loop (59) and
    /// the player orders (60), by name, lowest first: the order is what pre-empts what. 2.22.0 only names them (the values
    /// stay 2.21.3's). Two kinds: literals the code used to write (now Bands.X), and values the code works out at
    /// run time, named here at their default for reading only: sums on the toppriority setting (Config.TopPriority + x,
    /// 59 by default; they move with it, so the code keeps the sum) and caps below the orders
    /// (AIObjectiveManager.LowestOrderPriority − x, vanilla's 60 folded by the compiler). There is no 59.1 in 2.21.3.
    /// Automatic work stays below 60 (player orders), and vanilla's emergencies at 90 and up are never touched.
    /// </summary>
    internal static class Bands
    {
        /// <summary>59.05: self-care deferred below a damage-control duty (SelfCare: Dispatch.DutyPriority − 0.1 at the default toppriority).</summary>
        public const float DeferredSelfCare = 59.05f;
        /// <summary>59.15: a damage-control job from the dispatch (Dispatch.DutyPriority = TopPriority + 0.15; below the battle stations).</summary>
        public const float DamageDuty = 59.15f;
        /// <summary>59.2: the battle stations' default combat priority (Gunnery.Settings.CombatPriority; its settings default is TopPriority + 0.2).</summary>
        public const float Guns = 59.2f;
        /// <summary>59.25: shutting doors in a fire or flood (DoorControl.Priority = TopPriority + 0.25).</summary>
        public const float Doors = 59.25f;
        /// <summary>59.3: the cover band, going with a crewmate into a room with a hostile (Minds.Cover.CoverBand).</summary>
        public const float Cover = 59.3f;
        /// <summary>59.3: throwing foam grenades (FoamGrenades.Priority = TopPriority + 0.3); the same value as <see cref="Cover"/>.</summary>
        public const float Foam = 59.3f;
        /// <summary>59.35: serious first aid, welding from outside, leaving a contained compartment (TopPriority + 0.35; DoorControl.Priority + 0.1).</summary>
        public const float SeriousCare = 59.35f;
        /// <summary>59.4: the fire team, the reactor's fuel, a casualty seeking care, the stretcher (TopPriority + 0.4).</summary>
        public const float FireTeam = 59.4f;
        /// <summary>59.45: leaving a hazard (AIObjectiveLeaveHazard.LeavePriority = TopPriority + 0.45).</summary>
        public const float LeaveHazard = 59.45f;
        /// <summary>59.5: the combat loadout trip (Fixes.GearPriority's default); also Config.DefaultArmPriority (LowestOrderPriority − 0.5).</summary>
        public const float GearTrip = 59.5f;
        /// <summary>59.6: the diving-suit trip and a serious husk treatment (Executor.Trips.DivePriority, HuskMeds: TopPriority + 0.6).</summary>
        public const float SuitTrip = 59.6f;
        /// <summary>59.7: the reactor warden called back (AIObjectiveFuelWatch.RecallPriority); also the cap LowestOrderPriority − 0.3.</summary>
        public const float FuelRecall = 59.7f;
        /// <summary>59.75: the life-saver run during CPR (Teamwork.LifeSaverPriority); also an outside rescue (TopPriority + 0.75) and the cap LowestOrderPriority − 0.25.</summary>
        public const float LifeSaver = 59.75f;
        /// <summary>59.8: buddy aid (BuddyAid.Priority = TopPriority + 0.8); also the cap LowestOrderPriority − 0.2 of the damage-control bands.</summary>
        public const float BuddyAid = 59.8f;
        /// <summary>59.85: preparing a surgery (Surgery.PrepPriority = TopPriority + 0.85); also the cap LowestOrderPriority − 0.15.</summary>
        public const float SurgeryPrep = 59.85f;
        /// <summary>59.9: the executor's ceiling for any leased objective (Executor.Ceiling); also the cap LowestOrderPriority − 0.1.</summary>
        public const float Ceiling = 59.9f;
        /// <summary>59.95: the escort's reinforcement and the surgery prep's cap (LowestOrderPriority − 0.05), just below a player's order.</summary>
        public const float OrderEdge = 59.95f;

        // ---- 2.22.0 P4 (behaviour): constants the ascend or the casualty machine need, appended here only.

        // ---- 2.22.8 (C0, SPEC-2.22.8 §3.7, §4.4; K3): the reactor owner's bands by mode, today's values named (FireTeam above
        // is the board-granted fire team's band, K1). Ward, Swap and Leave keep their objectives' own bands (FuelWatch, FuelRecall,
        // LeaveBlast); Auto is the Cool band's operate objective.
        /// <summary>59.5: the owner's Cool mode, today's overheat hand (PriorityRules: TopPriority + 0.5, capped at LowestOrderPriority − 0.1).</summary>
        public const float ReactorCool = 59.5f;
        /// <summary>59.15: the owner's PowerUp mode, today's no-power hand on the power duty (Dispatch.DutyPriority, the same value as <see cref="DamageDuty"/>).</summary>
        public const float ReactorPowerUp = 59.15f;
    }
}
