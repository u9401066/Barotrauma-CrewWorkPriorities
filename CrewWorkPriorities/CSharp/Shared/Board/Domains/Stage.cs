// contract 2.22.0 (base commit). Owner after fan-out: P1 matrix. The factories and states are frozen (P2's CWP200 rule reads
// the factory names; P4's stage hooks return them).
using System;

namespace CrewWorkPriorities
{
    /// <summary>The five stages every ship domain answers (2.22 design §2), in the order the matrix prints them.</summary>
    internal enum ShipStage
    {
        /// <summary>準備: targets and reorder points; work that is still in time (before departure, in quiet times).</summary>
        Prepare = 0,
        /// <summary>察覺: stocks and countdowns into the ledger, with their basis; writes only, gives no work.</summary>
        Detect = 1,
        /// <summary>應對: needs from what the crew knows, for the board or the owner that takes them.</summary>
        Respond = 2,
        /// <summary>善後: back to readiness after an event, until it is confirmed.</summary>
        Recover = 3,
        /// <summary>回報: what a player hears (radio, the sub alert) and what the console prints.</summary>
        Report = 4,
    }

    /// <summary>What a stage did this second; there is no "not written": a cell that does nothing says so.</summary>
    internal enum StageState
    {
        /// <summary>Not answered (default(Stage)): the host counts it as a fault.</summary>
        Unset = 0,
        /// <summary>Covered by CWP (●).</summary>
        Ran,
        /// <summary>Partly covered; the note names the gap (◐).</summary>
        Partial,
        /// <summary>Not covered; the note says why (✕).</summary>
        NotCovered,
        /// <summary>Only vanilla does it; the note says what (○).</summary>
        Vanilla,
        /// <summary>Switched off in priorities.xml (2.22.9 D1: off is vanilla); the note names the switch.</summary>
        Off,
        /// <summary>Isolated by the host after repeated exceptions this round.</summary>
        Faulted,
    }

    /// <summary>
    /// One stage's answer this second (2.22 design §3.2): its state, a note (required for every state but
    /// <see cref="StageState.Ran"/>: the gap, the reason, what vanilla does, the switch) and how many countdowns, needs,
    /// offers or lines it produced. A note must be a string literal (P2's CWP200), so cwp_matrix prints what the code says.
    /// </summary>
    internal readonly struct Stage
    {
        /// <summary>What the stage did.</summary>
        public readonly StageState State;
        /// <summary>The gap, reason or switch, in Traditional Chinese (null only for Ran).</summary>
        public readonly string Note;
        /// <summary>How many countdowns, needs, offers or lines it produced this second.</summary>
        public readonly int Produced;

        /// <summary>Builds an answer (the factories below check the note).</summary>
        private Stage(StageState state, string note, int produced)
        {
            State = state;
            Note = note;
            Produced = Math.Max(0, produced);
        }

        /// <summary>Covered, with what it produced.</summary>
        public static Stage Ran(int produced) => new Stage(StageState.Ran, null, produced);

        /// <summary>Partly covered: <paramref name="gap"/> names what is missing.</summary>
        public static Stage Partial(string gap, int produced) => new Stage(StageState.Partial, Require(gap), produced);

        /// <summary>Not covered: <paramref name="reason"/> says why (a decision, or the version that will cover it).</summary>
        public static Stage NotCovered(string reason) => new Stage(StageState.NotCovered, Require(reason), 0);

        /// <summary>Only vanilla does it: <paramref name="what"/> says what vanilla does.</summary>
        public static Stage Vanilla(string what) => new Stage(StageState.Vanilla, Require(what), 0);

        /// <summary>Switched off: <paramref name="why"/> names the switch ("&lt;ShipFixes ascend&gt; 關").</summary>
        public static Stage Off(string why) => new Stage(StageState.Off, Require(why), 0);

        /// <summary>Isolated by the host (its own use only).</summary>
        internal static Stage Faulted(string why) => new Stage(StageState.Faulted, Require(why), 0);

        /// <summary>A real answer: not default(Stage), and a note where one is required.</summary>
        public bool Answered => State == StageState.Ran || (State != StageState.Unset && !string.IsNullOrWhiteSpace(Note));

        /// <summary>The matrix's mark of a state (● ◐ ✕ ○ 關 故障 ？).</summary>
        public static string Mark(StageState state) => state switch
        {
            StageState.Ran => "●",
            StageState.Partial => "◐",
            StageState.NotCovered => "✕",
            StageState.Vanilla => "○",
            StageState.Off => "關",
            StageState.Faulted => "故障",
            _ => "？",
        };

        /// <summary>A stage's name in Traditional Chinese (準備、察覺、應對、善後、回報).</summary>
        public static string Words(ShipStage stage) => stage switch
        {
            ShipStage.Prepare => "準備",
            ShipStage.Detect => "察覺",
            ShipStage.Respond => "應對",
            ShipStage.Recover => "善後",
            _ => "回報",
        };

        /// <summary>The note itself; an empty one throws (a cell that does nothing must say why: the host counts the throw as a fault).</summary>
        private static string Require(string note)
        {
            if (string.IsNullOrWhiteSpace(note)) { throw new ArgumentException("a stage that isn't Ran needs a note (the gap, the reason, the switch)"); }
            return note;
        }
    }
}
