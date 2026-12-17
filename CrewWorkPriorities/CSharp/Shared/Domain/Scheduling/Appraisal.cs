// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.6; placed in Domain, not Board/Execution/KindSpec.cs, so the pure replay runner
// can read it: KindSpec.Appraise returns it). Owner after fan-out: K2. K4 (Dispatch.Appraise, BoardJob.Appraise) and K3
// (Boarding/Extract) build it. Frozen after C0 (fields may be added at the end). Pure: BCL and Domain types only.
namespace CrewWorkPriorities
{
    /// <summary>
    /// One bot's appraisal of one offer (2.22.2 §4.6): when it would start the effect, how sure the time is, its own risk on
    /// the way and at the site, what its absence and the stock cost, the pickup a bundle chose for it, and a block. These are
    /// the primitives the cell (<see cref="Value.Cell"/>) and the recorder use.
    /// </summary>
    internal readonly struct Appraisal
    {
        /// <summary>τ: seconds until the bot starts the effect (walk, and a bundle's fetch).</summary>
        public readonly float Seconds;
        /// <summary>The time comes from vanilla's real path (false: the hull graph's model, APPROX A10).</summary>
        public readonly bool ExactPath;
        /// <summary>R: the combined risk (0..1).</summary>
        public readonly float Risk;
        /// <summary>R by term.</summary>
        public readonly RiskParts Parts;
        /// <summary>O: lives the bot's absence costs (capabilities that are not offers).</summary>
        public readonly float Opportunity;
        /// <summary>C: lives the stock it uses costs.</summary>
        public readonly float Resources;
        /// <summary>A bundle's pickup chosen for this bot (an item or container entity id; 0: none).</summary>
        public readonly int Pickup;
        /// <summary>Why this bot can't take it (null: feasible): a hard rule, a cap, no route.</summary>
        public readonly string Block;

        /// <summary>An appraisal.</summary>
        public Appraisal(float seconds, bool exactPath, float risk, RiskParts parts, float opportunity, float resources, int pickup = 0, string block = null)
        {
            Seconds = seconds;
            ExactPath = exactPath;
            Risk = risk;
            Parts = parts;
            Opportunity = opportunity;
            Resources = resources;
            Pickup = pickup;
            Block = block;
        }

        /// <summary>An infeasible appraisal with its reason.</summary>
        public static Appraisal Blocked(string why) => new Appraisal(float.PositiveInfinity, false, 0f, default, 0f, 0f, 0, why ?? "");

        /// <summary>The bot can take it.</summary>
        public bool Feasible => Block == null;
    }
}
