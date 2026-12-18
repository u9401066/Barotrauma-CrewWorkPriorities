// 2.22.6.1 hotfix (package C, power-6, <ShipFixes fuelgens>): vanilla's "charge batteries" (an engineer's autonomous
// objective) takes every power container of the sub as a battery. A fuel generator (vanilla's ethanol generator) has no
// recharge in its definition; vanilla clamps MaxRechargeSpeed to 1, rounds the 50 % charge rate to a whole kW and its
// RechargeRatio may never reach 0.5, so a bot "charges" it again and again while the station is dark. It is left out.
// Ref R28: AIObjectiveChargeBatteries.cs (IsValidTarget, IsReady), PowerContainer.cs (MaxRechargeSpeed, RechargeSpeed) @ v1.15.40.0.
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>The fuel generators kept out of vanilla's "charge batteries" (2.22.6.1).</summary>
    internal static partial class RepairRules
    {
        /// <summary>Postfix of AIObjectiveChargeBatteries.IsValidTarget: a fuel generator is no battery to charge.</summary>
        public static void ChargeTargetPostfix(PowerContainer battery, ref bool __result)
        {
            try
            {
                if (!__result || battery?.Item == null || !Config.Enabled || !Config.IsAuthority || !Fixes.FuelGens.On) { return; }
                if (DamageControl.IsFuelGenerator(battery.Item)) { __result = false; }
            }
            catch (System.Exception e) { ModLog.Error("RepairRules.ChargeTargetPostfix", e); }
        }
    }
}
