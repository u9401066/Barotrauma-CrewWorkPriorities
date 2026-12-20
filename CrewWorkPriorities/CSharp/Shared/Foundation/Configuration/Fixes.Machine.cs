// contract 2.22.4 C0 (SPEC-2.22.4 §4.4, §8). Frozen after C0 (integrator); K2 reads every switch. <MachineFixes> in
// priorities.xml (written by C0 with its note). (cwp_board legacy retired in 2.22.9.)
namespace CrewWorkPriorities
{
    /// <summary>&lt;MachineFixes&gt; (2.22.4): the ship mode (L0), the crew member's state machine (L3), the lease mirror (L2), the escort/warden mirrors, the order ask.</summary>
    internal static partial class Fixes
    {
        /// <summary>orderask (K2, §9): a bot held by a player's order asks him when it is the only one free for a Life/Ship job (never changes the order).</summary>
        public static readonly Switch MachineOrderAsk = Add("MachineFixes", "orderask", true, "照命令時問玩家");
    }
}
