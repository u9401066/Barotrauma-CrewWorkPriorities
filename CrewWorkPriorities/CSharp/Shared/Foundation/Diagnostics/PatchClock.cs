// 2.22.4 K1 (SPEC-2.22.4 §3.6 task 9, §11; switch <RuntimeFixes patchclock>, Ops, default off): a diagnostic round. The hot
// patches Perf samples one call in 16 (Perf.Sample.cs) are measured on every call, and every timed CWP call outside the frame
// mark's spans (the priority patch, the sampled patches) is added to the frame meter, so frame_max covers the patches too.
// Latched at round start: a settings change takes effect at the next round. APPROX A24: without it the sampled patches are
// left out of the frame meter (their per-call time is extrapolated, not measured). CWP patches with no Perf timing at all
// stay unmeasured either way (they are short guards; timing each of ~98 would cost more than it shows).
namespace CrewWorkPriorities
{
    /// <summary>The patch clock (2.22.4 §11): unsampled patch timing for the round, diagnostic only.</summary>
    internal static class PatchClock
    {
        /// <summary>On for this round (&lt;RuntimeFixes patchclock&gt; at the round's start).</summary>
        internal static bool On { get; private set; }

        /// <summary>This round's calls measured that sampling would have skipped.</summary>
        internal static long Extra { get; private set; }

        /// <summary>Round start (the frame driver's reset): the switch is read once for the round, the count from zero.</summary>
        internal static void Latch()
        {
            On = Fixes.RuntimePatchClock.On;
            Extra = 0;
        }

        /// <summary>A sampled slot's call is measured although sampling would skip it.</summary>
        internal static void CountExtra() => Extra++;

        /// <summary>The round line's words ("" when off): "補丁完整計時：本回合開（多量了 N 次呼叫；量完請關掉）".</summary>
        internal static string Words() => On ? $"補丁完整計時：本回合開（多量了 {Extra} 次呼叫；量完請關掉 patchclock）" : "";
    }
}
