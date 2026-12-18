// 2.22.8 (K3, SPEC-2.22.8 §3.7, D-8.10): the reactor owner's operate objective for Cool, PowerUp and Auto. It is vanilla's
// AIObjectiveOperateItem (option "powerup", Override false so a player's manual settings stay: Ref R103, ReactorBase
// CrewAIOperate's `if (Override || !autoTemp)` Ref R102) with nothing changed but its type: a type of this assembly is CWP's own
// objective (Executor.CwpOwned), so PriorityRules' profile rules leave it alone and only the owner lease's band
// (ReactorFuel.OwnerBand through Executor.Adjust) and vanilla's own zeros (a player's last use, an unsafe room, another bot at
// the controls, a broken reactor) rank it. Its value is OverridePriority (the mode's band), which also skips vanilla's
// autonomous 0 for a running reactor (Ref R103).
using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): vanilla's reactor operate objective, run by the reactor's single owner.</summary>
    internal sealed class AIObjectiveReactorOwner : AIObjectiveOperateItem
    {
        /// <summary>Vanilla's "operate reactor" order option (power it up and keep it in range).</summary>
        internal static readonly Identifier PowerUp = "powerup".ToIdentifier();

        /// <summary>The objective on <paramref name="reactor"/> for <paramref name="bot"/>, priority <paramref name="band"/>, Override false.</summary>
        public AIObjectiveReactorOwner(Reactor reactor, Character bot, AIObjectiveManager manager, float band)
            : base(reactor, bot, manager, PowerUp, requireEquip: false)
        {
            Override = false;
            OverridePriority = band;
        }
    }
}
