// contract 2.22.1 (base commit). Owner after fan-out: P3 stock targets (fills the bin designation through cwp_storage decon,
// the Decon jobs and the wiring of TakeGate.InDeconBin; the public members are frozen).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 指定拆解箱 (2.22.1, SPEC §7.3, design D6): a container the players designate (cwp_storage decon &lt;id&gt;, a tag on the
    /// container like cwphome) whose contents a bot takes to the deconstructor. Nothing else is ever deconstructed at
    /// home except by the existing empties rules (Empties scrap); never a player's or a resident's thing.
    /// </summary>
    internal static class DeconBins
    {
        /// <summary>The container is a designated deconstruct bin. Contract stub: false.</summary>
        public static bool IsBin(Item container) => false;

        /// <summary>The item lies in a designated bin (wired to TakeGate.InDeconBin). Contract stub: false.</summary>
        public static bool Holds(Item item) => false;

        /// <summary>Items waiting in the bins (for the backlog and the docked summary). Contract stub: 0.</summary>
        public static int Waiting => 0;

        /// <summary>
        /// cwp_storage decon [&lt;container id&gt; | off &lt;container id&gt;]: lists the bins, designates one, or clears one
        /// (Storage.Command hands the words after "decon" here). Contract stub.
        /// </summary>
        public static string Command(string args) => "[CWP] cwp_storage decon：2.22.1 母港自主還在建置中（拆解箱還不能指定）";
    }
}
