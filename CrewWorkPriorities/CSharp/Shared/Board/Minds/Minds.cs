// target: CrewWorkPriorities/CSharp/Shared/Board/Minds/Minds.cs
// 2.21.0 minds (WP7, contract filled). The contract's members; the parts: Minds.Mind.cs (one mind per bot, the strength),
// Minds.Acts.cs (Consider and what it reads), Minds.Tick.cs (decay, appraisal), Minds.Voice.cs (lines, journal),
// Minds.Orders.cs (the order acknowledgement), Minds.Cover.cs (the Cover kind), Minds.Console.cs (cwp_board who/minds/trait).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The crew's minds (2.21.0, DESIGN P adapted by refresh-minds): one per managed bot, fed by the board's events,
    /// Awareness and the owners' hooks (InjuryLog, Kills, Managed's endings), reset every round, never saved. A mind
    /// bends its own bids and thresholds within bounds, declines with a stated reason only while someone else could do it
    /// and no clock runs, volunteers, asks for cover or help, proposes a relief, and voices its player-order
    /// acknowledgement; every deviation from the neutral choice is spoken or logged in the NPC's own voice.
    /// </summary>
    internal static partial class Minds
    {
        /// <summary>The module: its round reset, its &lt;Minds&gt; settings and the order-acknowledgement patch (WP7).</summary>
        internal static Module Register() => new Module("心智")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Minds", Settings.Load) },
            // A player's order is answered in character: vanilla's affirmative line is replaced only when ours can be said
            // now (never dropped). Last, after Escort's patches on the same method (its dismissal check stays first).
            Patches = p => p.Patch(typeof(AIObjectiveManager), nameof(AIObjectiveManager.SetOrder), typeof(Minds), prefix: nameof(SetOrderPrefix),
                postfix: nameof(SetOrderPostfix), args: new[] { typeof(Order), typeof(bool) }, priority: Patcher.Last)
        };

        /// <summary>The strength that acts now: &lt;Minds strength&gt; × Few(n) (0 when minds are off); cached once a second.</summary>
        public static float Strength
        {
            get
            {
                RefreshStrength(Timing.TotalTime, false);
                return strength;
            }
        }

        /// <summary>
        /// The bot's personal term for a task, in the unit of <paramref name="neutral"/> (seconds of cost for the gunnery
        /// planner, the helm, the warden; points for board bids); finite, 0 at strength 0 and on a running Life/Ship clock.
        /// For a kind the board solves the value is a bid (positive: keener), otherwise a cost (positive: less willing).
        /// </summary>
        public static float Term(Character bot, in WorkOffer offer, float neutral)
        {
            if (Bypass || bot == null || float.IsNaN(neutral) || float.IsInfinity(neutral)) { return 0f; }
            float s = Strength;
            if (s <= 0f) { return 0f; }
            try
            {
                var mind = Of(bot);
                if (mind == null) { return 0f; }
                bool points = Executor.Spec(offer.Key.Kind).Solver == KindSolver.Board;
                var ctx = ContextFor(mind, offer, points, Timing.TotalTime, false, out _);
                float term = MindRules.TermWith(offer.Key.Kind, offer.Class, offer.HasClock, mind.Vector, mind.State, s, neutral, ctx);
                return points ? -term : term;
            }
            catch (Exception e) { ModLog.Error("Minds.Term", e); return 0f; }
        }

        /// <summary>A threshold of the bot's own, shifted by its personality and state within the dial's bounds (<paramref name="neutral"/> at strength 0).</summary>
        public static float Shift(Character bot, MindDial dial, float neutral)
        {
            if (Bypass || bot == null) { return neutral; }
            float s = Strength;
            if (s <= 0f) { return neutral; }
            try
            {
                var mind = Of(bot);
                return mind == null ? neutral : MindRules.Shift(dial, mind.Vector, mind.State, s, neutral);
            }
            catch (Exception e) { ModLog.Error("Minds.Shift", e); return neutral; }
        }

        /// <summary>
        /// Whether the bot takes the task: Accept, Reluctant, Decline (closed reasons; only with <paramref name="alternatives"/>
        /// &gt; 0 counted without the bots that declined this key, never on <see cref="WorkOffer.NoDecline"/> work: a running
        /// Life/Ship clock or a player as the beneficiary; never a chore), Volunteer, AskCover. A new decline is remembered
        /// for 120 s, journalled and said; Reluctant, Volunteer and AskCover are said when the bot gets the task.
        /// </summary>
        public static MindVerdict Consider(Character bot, in WorkOffer offer, int alternatives)
        {
            if (Bypass || bot == null) { return MindVerdict.Neutral; }
            try { return ConsiderNow(bot, offer, alternatives, Timing.TotalTime); }
            catch (Exception e) { ModLog.Error("Minds.Consider", e); return MindVerdict.Neutral; }
        }

        /// <summary>
        /// The bot declined this task within the last 120 s (Roster.Alternatives leaves it out; the draft floor picks among
        /// such bots). Never while the minds are off (strength 0, cwp_board legacy): an earlier decline doesn't outlive them.
        /// </summary>
        public static bool Declined(Character bot, in WorkKey key) =>
            bot != null && !Bypass && SettingNow > 0f && minds.TryGetValue(bot, out var mind) && mind.State.HasDeclined(key, Timing.TotalTime);

        /// <summary>The 1 Hz step (WorkBoard.Compute step 5): decay, and the appraisal pulled from Awareness and the crew.</summary>
        public static void Tick(double now)
        {
            long started = Perf.Begin();
            try { TickNow(now); }
            catch (Exception e) { ModLog.Error("Minds.Tick", e); }
            Perf.End(PerfSlot, started);
        }

        /// <summary>
        /// An event the bot perceived (appraisal: stress, morale, trust, confidence). <paramref name="other"/>: the crewmate
        /// behind it (a shooter, a helper); trust is kept toward bots only, a player changes only the stress.
        /// </summary>
        public static void Feel(Character bot, MindEvent ev, Character other = null)
        {
            try { FeelNow(bot, ev, other); }
            catch (Exception e) { ModLog.Error("Minds.Feel", e); }
        }

        /// <summary>
        /// Says the verdict's line in the bot's voice (through Speech and Lines) and writes the journal line, labelled 規則
        /// (a draft, a lease's rule) or 性格; the same act on the same task is said once per hold (120 s for a decline).
        /// </summary>
        public static void Voice(Character bot, in MindVerdict verdict, in WorkOffer offer)
        {
            try { VoiceNow(bot, verdict, offer); }
            catch (Exception e) { ModLog.Error("Minds.Voice", e); }
        }

        /// <summary>The bot's state for cwp_board who ("膽小｜壓力 72 疲勞 35 士氣 55").</summary>
        public static string WhoLine(Character bot)
        {
            try { return WhoText(bot); }
            catch (Exception e) { ModLog.Error("Minds.WhoLine", e); return ""; }
        }

        /// <summary>The minds' part of cwp_board: "minds &lt;0..1|clear&gt;" (round-only strength), "trait &lt;name&gt; &lt;id|clear&gt;" (round-only trait).</summary>
        public static string Command(string args)
        {
            try { return CommandText(args); }
            catch (Exception e) { ModLog.Error("Minds.Command", e); return $"[CWP 心智] 指令失敗：{e.Message}"; }
        }

        /// <summary>The Cover kind's spec (a bot going along with a crewmate into a room with a known hostile).</summary>
        public static KindSpec CoverSpec() => BuildCoverSpec();

        /// <summary>Back to rest for everyone (round start): minds, covers, round-only overrides.</summary>
        public static void Reset()
        {
            minds.Clear();
            covers.Clear();
            pending.Clear();
            voiced.Clear();
            declineSaid.Clear();
            lastHit.Clear();
            declineLog.Clear();
            journalled.Clear();
            allDeclinedSince.Clear();
            ending.Clear();
            heldAt.Clear();
            unknownSaid.Clear();
            WorstAllDeclined = (null, 0.0);
            RoundStrength = float.NaN;
            LegacyRound = false;
            strength = 0f;
            strengthAt = double.NegativeInfinity;
            strengthLine = null;
            acks = 0;
            ResetCost();
            TraitSource.Reset();
            traitVersion++;
        }
    }
}
