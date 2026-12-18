// contract 2.22.8 C0 (SPEC-2.22.8 §3.7, §4.3, §6): the reactor operate quota moved out of Publish unchanged; body K3 (with
// <BoardFixes reactorowner> on the reactor's single owner holds it, so the dispatch publishes no reactor operate hands).
using System;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): the dispatch's reactor hands.</summary>
    internal static partial class Dispatch
    {
        /// <summary>
        /// How many hands the reactor job publishes (board mode): its hands within <see cref="Settings.ReactorHands"/>, less the
        /// people already on the reactor outside the dispatch. C0: the 2.22.7 quota, moved here unchanged.
        /// </summary>
        internal static int ReactorQuota(Job job) => Math.Min(job.Hands, Settings.ReactorHands - openOccupied);
    }
}
