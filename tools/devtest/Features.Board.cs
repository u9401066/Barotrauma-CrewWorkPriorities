// What the test harness reads and sets in Board's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class Leases
    {
        /// <summary>
        /// Dev harness only (cwp_devtest's invasive board smoke; 2.22.9 review removal-9: the probe's request lives in Board/,
        /// so no owner outside the board requests a lease, R23): a temporary Errand lease pinned to <paramref name="bot"/>
        /// whose presence test throws, so a sweep must park it and count one strike instead of crashing.
        /// </summary>
        internal static AdmitVerdict FaultingProbe(Character bot, out BoardLease lease, out string why)
        {
            var offer = new WorkOffer(new WorkKey(WorkKind.Errand, bot.ID, 9901), "測試：會出錯的租約", "DevTest", 10f, cls: WorkClass.Upkeep, pinnedTo: bot.ID);
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, float.NaN, null, FreeFlags.None, FreeClaims.None);
            return Request(bot, offer, need, "測試", null, () => throw new System.InvalidOperationException("測試用的出錯"), out lease, out why);
        }
    }

    internal static partial class WorkBoard
    {
        /// <summary>Forgets a kind's strikes (after the smoke check's own fault injection, so the test leaves nothing behind).</summary>
        internal static void Forgive(WorkKind kind)
        {
            strikes.Remove(kind);
            struck.Remove(kind);
            struckThisTick.Remove(kind);
            isolations.RemoveAll(x => x.Kind == kind);
        }
    }
}
