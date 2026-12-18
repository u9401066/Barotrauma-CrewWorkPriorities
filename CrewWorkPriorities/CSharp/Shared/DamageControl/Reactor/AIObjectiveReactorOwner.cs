// 2.22.8 (K3, SPEC-2.22.8 §3.7, D-8.10): the reactor owner's operate objective for Cool, PowerUp and Auto. It is vanilla's
// AIObjectiveOperateItem (option "powerup", Override false so a player's manual settings stay: Ref R111, ReactorBase
// CrewAIOperate's `if (Override || !autoTemp)` Ref R110) with nothing changed but its type: a type of this assembly is CWP's own
// objective (Executor.CwpOwned), so PriorityRules' profile rules leave it alone and only the owner lease's band
// (ReactorFuel.OwnerBand through Executor.Adjust) and vanilla's own zeros (a player's last use, an unsafe room, another bot at
// the controls, a broken reactor) rank it; a room unsafe only for its fire is lifted as 2.22.7's hand rule did (review reactor-power-1). Its value is OverridePriority (the mode's band), which also skips vanilla's
// autonomous 0 for a running reactor (Ref R111).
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

        /// <summary>
        /// 2.22.8 review (reactor-power-1): vanilla's rules, except that a reactor room unsafe only for its fire does not zero
        /// the owner when FireSafety lets a hand run the controls there (<see cref="FireSafety.OwnerMayRunInFire"/>, 2.22.7's
        /// hand rule). The room is taken out of this bot's unsafe set for the one call and put back, so every other vanilla
        /// zero (a player's last use, another bot at the controls, a broken reactor) still applies. Vanilla's unsafe-hull 0:
        /// AIObjectiveOperateItem.cs GetPriority :113 @ v1.15.40.0 (Ref R127).
        /// </summary>
        public override float GetPriority()
        {
            var hull = Component?.Item?.CurrentHull;
            var unsafeHulls = HumanAIController?.UnsafeHulls;
            bool lifted = hull != null && unsafeHulls != null && unsafeHulls.Contains(hull) &&
                FireSafety.OwnerMayRunInFire(character, Component as Reactor) && unsafeHulls.Remove(hull);
            try { return base.GetPriority(); }
            finally
            {
                if (lifted) { unsafeHulls.Add(hull); }
            }
        }
    }
}
