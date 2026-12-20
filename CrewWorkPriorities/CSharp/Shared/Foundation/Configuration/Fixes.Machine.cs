// contract 2.22.4 C0 (SPEC-2.22.4 §4.4, §8). Frozen after C0 (integrator); K2 reads every switch. <MachineFixes> in
// priorities.xml (written by C0 with its note). Off in a cwp_board legacy round.
namespace CrewWorkPriorities
{
    /// <summary>&lt;MachineFixes&gt; (2.22.4): the ship mode (L0), the crew member's state machine (L3), the lease mirror (L2), the escort/warden mirrors, the order ask.</summary>
    internal static partial class Fixes
    {
        /// <summary>shipmode (K2, §3.1): radio crisis, calm gates and the sub's need for hands read the ship mode; off: the old flags (the mode is still logged).</summary>
        public static readonly Switch MachineShipMode = Retire("MachineFixes", "shipmode");
        /// <summary>botmachine (K2, §3.2): the roster's down/ordered/unfit/reflex checks come from the crew member's machine (stricter only); off: the old checks, the machine as shadow.</summary>
        public static readonly Switch MachineBot = Retire("MachineFixes", "botmachine");
        /// <summary>leasemachine (K2, §3.3): every lease state change is checked against the lease mirror; off: written directly.</summary>
        public static readonly Switch MachineLease = Retire("MachineFixes", "leasemachine");
        /// <summary>mirrors (2.22.4 §3.5; built in 2.22.5 K3): escort phases and reactor-warden states run read-only state mirrors (Board/Machines/Mirrors.cs); a move the table doesn't allow is one problem line and a count; off: no runs.</summary>
        public static readonly Switch MachineMirrors = Retire("MachineFixes", "mirrors");
        /// <summary>orderask (K2, §9): a bot held by a player's order asks him when it is the only one free for a Life/Ship job (never changes the order).</summary>
        public static readonly Switch MachineOrderAsk = Add("MachineFixes", "orderask", true, "照命令時問玩家");
    }
}
