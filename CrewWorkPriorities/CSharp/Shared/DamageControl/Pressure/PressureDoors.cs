// contract 2.22.3 C0 (SPEC-2.22.3 §3.9), frozen; owner after C0: K3 (stub here; PressureDoors.Compartments/Players/Jobs.cs
// are K3's new parts). Keeping dry rooms dry: a flooding compartment empty of unprotected people has its boundary doors to dry
// rooms closed by board jobs (Ship layer, WorkKey(Job, door item, ErrandSource.PressureDoor)); anyone on the way out holds a
// door open; a player there, at the door or just through it: never closed, a bot only shouts (D3). <ShipFixes pressuredoors>.
namespace CrewWorkPriorities
{
    /// <summary>
    /// 撤離關門 (2.22.3): the flooding compartments, their boundary doors to dry rooms, who holds a door open and the close jobs
    /// on the work board. Updated from DamageControl.Refresh; its jobs offered through BoardJobs' sources (App/BoardKinds.cs).
    /// </summary>
    internal static partial class PressureDoors
    {
        /// <summary>The module "撤離關門" (C0 stub: nothing registered yet; K3 adds its reset).</summary>
        internal static Module Register() => new Module("撤離關門");

        /// <summary>Once a second from DamageControl.Refresh, before DoorControl.Update: the compartments and doors (C0 stub).</summary>
        public static void Update()
        {
        }

        /// <summary>The close jobs, once a second (BoardJobs' sources; C0 stub: none).</summary>
        public static void Offer(double now)
        {
        }

        /// <summary>Someone's way out crosses this door: DoorControl's flood and fire rules leave it open (C0 stub: false).</summary>
        public static bool HoldsOpen(Barotrauma.Items.Components.Door door) => false;

        /// <summary>A close job on this door is still wanted (its objective's stillNeeded; C0 stub: false).</summary>
        public static bool StillClose(Barotrauma.Items.Components.Door door) => false;

        /// <summary>The round's line ("撤離…｜關門保乾…" part); null when nothing happened (C0 stub: null).</summary>
        public static string RoundLine() => null;
    }
}
