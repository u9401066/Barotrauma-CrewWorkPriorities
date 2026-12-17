// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §15.1 item 9). Owner after fan-out: K4. Called by LiveCheck's group "執行器與戰後"
// (DevTest.LiveCheck.cs, integrator). Smoke and edge checks on this round's real state, read-only, only failures print; no
// logic mirrored from the code under test. Other smoke files of K4 are called from here (DevTest.JobsSmoke).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "執行器與戰後" (2.22.2, K4).</summary>
    internal static partial class DevTest
    {
        /// <summary>Seconds a granted run has to show its labelled objective (ADDENDUM §15.5: within 2 s).</summary>
        private const double LabelWithin = 2.0;

        /// <summary>
        /// The group "執行器與戰後": every actuated lease older than 2 s has its objective in the holder's list, labelled; with the
        /// damage board deciding every live DamageDuty lease is one of the board's offers and the dispatch holds no claim; the
        /// failure memory's entries all carry a cause; a labelled objective is always CWP's own. Then the jobs (JobsSmoke).
        /// </summary>
        private static void ActuatorSmoke()
        {
            double now = Timing.TotalTime;
            foreach (var run in Actuator.Runs)
            {
                if (run.Stopped || run.Lease == null || !run.Lease.Live || now - run.StartedAt < LabelWithin) { continue; }
                bool listed = run.Manager != null && run.Manager.Objectives.Contains(run.Objective);
                Check($"執行器：{run.Bot?.Name} 的 {run.What} 有原版目標在清單裡", listed || run.Objective.IsCompleted, run.Objective.GetType().Name);
                if (Fixes.ActuatorLabels.On && !run.Act.Label.IsEmpty)
                {
                    Check($"執行器：{run.Bot?.Name} 的 {run.What} 標成 {run.Act.Label}", run.Objective.Identifier == run.Act.Label, run.Objective.Identifier.Value);
                }
            }
            if (Dispatch.BoardDecides)
            {
                foreach (var lease in Leases.Table)
                {
                    if (lease.Kind != WorkKind.DamageDuty || !lease.Live) { continue; }
                    Check($"損管上板：{lease.Bot?.Name} 的 {lease.Label} 是工作板發的", Dispatch.IsBoardOffer(lease.Key), lease.Key.ToString());
                }
                Check("損管上板：調度自己沒有租約", Dispatch.DutyClaims.Count == 0, $"{Dispatch.DutyClaims.Count} 張");
            }
            if (FailMemory.Count > 0) { Check("失敗記憶：每筆都有原因", FailMemory.AllCaused()); }
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                foreach (var o in ai.ObjectiveManager.Objectives)
                {
                    if (Labels.IsStamped(o)) { Check($"標籤：{c.Name} 的 {o.Identifier} 是 CWP 自己的目標", Executor.CwpOwned(o), o.GetType().Name); }
                }
            }
            JobsSmoke();
        }
    }
}
