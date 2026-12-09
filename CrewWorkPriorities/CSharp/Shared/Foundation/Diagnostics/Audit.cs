// contract 2.21.1 (base commit). Owner after fan-out: Q1 audit & observability. Every package calls this API; Q1 fills the
// bodies (the round report, the rate limits, <Audit lines>). Until then every call is a no-op, so the base changes nothing.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 稽核 (2.21.1, P1): read-only outcome and anomaly records of the round. Every package reports what it saw through
    /// here: an anomaly line ("[CWP 稽核]【失手】…（機制：損管派工）"), a counter, a sample of a measured ratio, a lost patient's
    /// evidence, or its own line in the round's closing report. Every record names the mechanism that acted, so a problem
    /// can be attributed. It never changes what a bot does; &lt;Audit enabled="false"&gt; silences it.
    /// </summary>
    internal static partial class Audit
    {
        /// <summary>Which kind of problem a line is about (the 【…】 at its start).</summary>
        internal static class Category
        {
            /// <summary>A loss (a death, the reactor burned out, a room more than half flooded) while someone was idle.</summary>
            public const string Lost = "失手";
            /// <summary>A crewmate died or was downed: the cause, the room, the suit, the goal, the lease and the order at the time.</summary>
            public const string Casualty = "傷亡";
            /// <summary>An order not followed 10 s after it was given.</summary>
            public const string Order = "命令";
            /// <summary>A bot and a player (or two bots) on the same breach or patient for more than 5 s.</summary>
            public const string Duplicate = "重複";
            /// <summary>An exception caught by CWP.</summary>
            public const string Exception = "例外";
            /// <summary>A clock nobody carries (1e): a running loss clock without a holder.</summary>
            public const string Clock = "時鐘沒人扛";
            /// <summary>A shadow measurement: what a 2.21.2 rule would have done (no behaviour change).</summary>
            public const string Shadow = "影子";
            /// <summary>Two parts of CWP disagree (the roster against the 2.20.7 test, a speaker against the schedule).</summary>
            public const string Mismatch = "不一致";
        }

        /// <summary>The mechanisms that act, named in every audit line ("機制：…"). A package may pass its own words instead.</summary>
        internal static class Mechanism
        {
            /// <summary>The board's clearing (bids and the Hungarian assignment).</summary>
            public const string Clearing = "工作板出價";
            /// <summary>An owner-solved kind's own solver asking for a lease.</summary>
            public const string Owner = "擁有者指派";
            /// <summary>The lease sweep (presence, park, expire).</summary>
            public const string Sweep = "租約掃描";
            /// <summary>The arrival watchdog (2.21.1 WP9/4f).</summary>
            public const string Watchdog = "到達看門狗";
            /// <summary>The absence budget (2.21.1 4d).</summary>
            public const string Budget = "缺席預算";
            /// <summary>The backlog report and its radio line.</summary>
            public const string Backlog = "人手不足回報";
            /// <summary>A 2.20.7 rule the board left in charge.</summary>
            public const string Legacy = "2.20.7 規則";
            /// <summary>Vanilla's own AI.</summary>
            public const string Vanilla = "原版";
            /// <summary>An NPC's mind (refusal, volunteer, draft, cover).</summary>
            public const string Mind = "心智";
            /// <summary>The damage-control dispatch.</summary>
            public const string Dispatch = "損管派工";
            /// <summary>The fire teams.</summary>
            public const string FireTeam = "滅火隊";
            /// <summary>The door jobs (flood and fire doors).</summary>
            public const string DoorJob = "關門";
            /// <summary>First aid (the Treat owner and the caregiver order).</summary>
            public const string Treat = "救治";
            /// <summary>Surgery at a treatment bed.</summary>
            public const string Surgery = "手術";
            /// <summary>The reactor warden.</summary>
            public const string Warden = "顧爐";
            /// <summary>The sub alert for players outside or at a station.</summary>
            public const string SubAlert = "船況通報";
            /// <summary>Radio sharing of what the crew knows.</summary>
            public const string Radio = "無線電";
            /// <summary>The roster's free test.</summary>
            public const string Roster = "名冊";
            /// <summary>The restock pass and the work scheduler (Loadout, TaskSpawner).</summary>
            public const string Loadout = "工作排程與補貨";
            /// <summary>A one-bot errand latch (RosterSweep.Claim).</summary>
            public const string Errand = "差事";
            /// <summary>A player seen at work (PlayerWatch).</summary>
            public const string Player = "玩家";
        }

        /// <summary>&lt;Audit&gt;: whether the audit runs and which lines it prints.</summary>
        internal static class Settings
        {
            /// <summary>The audit runs (enabled, default true; false: no record, no line, no round report).</summary>
            public static bool Enabled = true;
            /// <summary>Which lines are printed: "problems" (anomalies and the round report), "all" (also every count as it happens) or "off" (records only, for cwp_status).</summary>
            public static string Lines = "problems";

            /// <summary>Reads &lt;Audit enabled lines&gt; (missing: the defaults above).</summary>
            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Lines = r.Choice("lines", "problems", "problems", "all", "off");
            }
        }

        /// <summary>The module: its settings and its round reset (Q1 fills Reset).</summary>
        internal static Module Register() => new Module("稽核")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Audit", Settings.Load) },
        };

        /// <summary>The audit runs (&lt;Audit enabled&gt;).</summary>
        public static bool On => Settings.Enabled;

        /// <summary>
        /// An anomaly: one line "[CWP 稽核]【<paramref name="category"/>】<paramref name="text"/>（機制：<paramref name="mechanism"/>）",
        /// at most once per <paramref name="key"/> per round, counted for the round report. Cheap when the audit is off.
        /// </summary>
        public static void Note(string category, string mechanism, string key, string text) { }

        /// <summary>Adds <paramref name="n"/> to a round counter of a mechanism ("拒絕：危險", "讓路（影子）"); printed in the round report.</summary>
        public static void Count(string mechanism, string counter, int n = 1) { }

        /// <summary>One sample of a measured value (the arrival ratio, a delay in seconds); the round report prints its median and its maximum.</summary>
        public static void Sample(string mechanism, string series, double value) { }

        /// <summary>
        /// A monitor looked at <paramref name="n"/> cases this second ("看了幾件"): a monitor whose count stays 0 for a round is
        /// reading the wrong data, and the round report says so.
        /// </summary>
        public static void Watched(string mechanism, string monitor, int n = 1) { }

        /// <summary>
        /// A patient was lost (1g): the evidence (who was near, free, treating, the lease and the clock) is written before the
        /// owner forgets it, and the round's loss count goes up.
        /// </summary>
        public static void Lost(Character who, string mechanism, string evidence) { }

        /// <summary>
        /// Registers a line of the round's closing report (the personality cost, the arrival ratio, the slowest perf part),
        /// asked once at the round's end; null or empty: nothing to say. Call once, from a module's Register or static setup.
        /// </summary>
        public static void Report(string mechanism, Func<string> line) { }

        /// <summary>Round start: forgets the round's records (Q1).</summary>
        private static void Reset() { }
    }
}
