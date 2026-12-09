// target: CrewWorkPriorities/CSharp/Shared/App/BoardKinds.cs
// contract 2.21.0 (base commit, revision 2). Owner: the integrator (WP0); no package edits it: each spec's body lives in
// its feature. cwp_board legacy (each package's round-only switch, IMPL 3.9) is in BoardKinds.Legacy.cs.
namespace CrewWorkPriorities
{
    /// <summary>
    /// Hands every kind's spec to the board's executor (App knows the features; the board doesn't): the medical kinds,
    /// the turret and helm kinds, the suits, the reactor warden and the minds' cover requests; and connects cwp_board's
    /// "check" (the live checks in Dev) and "legacy" (every 2.21.0 switch back to 2.20.7 for the round). Called once from Wiring.
    /// </summary>
    internal static partial class BoardKinds
    {
        /// <summary>Defines every 2.21.0 kind's spec and the console's delegates.</summary>
        public static void Connect()
        {
            Executor.Define(Patients.TreatSpec());
            Executor.Define(Patients.CarrySpec());
            Executor.Define(Patients.SeekCareSpec());
            Executor.Define(Patients.SelfCareSpec());
            Executor.Define(Patients.HelpSpec());
            Executor.Define(Gunnery.GunSpec());
            Executor.Define(Gunnery.WatchSpec());
            Executor.Define(Gunnery.StandbySpec());
            Executor.Define(HelmWatch.HelmSpec());
            Executor.Define(DivingGear.SuitUpSpec());
            Executor.Define(DivingGear.StowSuitSpec());
            Executor.Define(ReactorFuel.WardenSpec());
            Executor.Define(Minds.CoverSpec());
            // The minds' appraisal of a boss fight (Board can't name Combat).
            Minds.Boss = () => Gunnery.Boss;
            BoardConsole.Check = DevTest.LiveCheck;
            BoardConsole.Legacy = Legacy;
        }
    }
}
