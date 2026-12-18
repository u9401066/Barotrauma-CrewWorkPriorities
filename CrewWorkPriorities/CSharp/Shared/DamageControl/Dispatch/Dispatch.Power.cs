// contract 2.22.8 C0 (SPEC-2.22.8 §3.7, §4.3, §6): the reactor operate quota moved out of Publish unchanged; body K3: with
// <BoardFixes reactorowner> on the reactor's single owner holds it, so the dispatch publishes no reactor operate hands for a
// working reactor (a broken one is a repair: its hands stay). Off: the 2.22.7 quota.
using System;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): the dispatch's reactor hands.</summary>
    internal static partial class Dispatch
    {
        /// <summary>
        /// How many hands the reactor job publishes (board mode): none while the reactor's single owner runs it and the reactor
        /// works (the owner's own lease holds the controls; a broken reactor keeps its repair hands); otherwise (and with
        /// &lt;BoardFixes reactorowner="false"&gt;) its hands within <see cref="Settings.ReactorHands"/>, less the people already
        /// on the reactor outside the dispatch, as 2.22.7.
        /// </summary>
        internal static int ReactorQuota(Job job) =>
            ReactorOwner.On && job.Item != null && job.Item.Condition > 0f ? 0 : Math.Min(job.Hands, Settings.ReactorHands - openOccupied);
    }
}
