// 2.22.9 K3 (SPEC-2.22.9 §3.7, §9 helm.none, D1, R23). The helm's 2.20.7 fallback is gone: after 15 s on offer without a
// grant the board does not pick a helmsman by other means. It says so once per stretch on offer (a grant, a helmsman or
// the offer's end starts a new one): the journal line "駕駛：工作板 15 秒沒派到人（原因）→ 交給原版", the reason the board's
// dead letter's when there is one (a clock runs), else a tally of why each bot was ruled out; and, only while a life or ship
// clock runs, one bot aboard says helm.none on the radio (alert). Then vanilla acts: a steer order is always obeyed, and the
// captain's own job objective (Content/Jobs.xml :82 @ 1.15.40.0, steer on maintain position, made by AIObjectiveManager.
// CreateAutonomousObjectives :148-218 through CreateObjective's "steer" case :599-610 @ v1.15.40.0 0d8280eb13; idea only,
// REFERENCES R130, R131) steers if the captain's profile lets it; the autopilot's hold and the ascend stay. Runs once
// a second from Update, and the tally only once per stretch (a small reused dictionary, no per-tick allocation).
using Barotrauma;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The helm offered with no grant (2.22.9): said once per stretch, then vanilla acts.</summary>
    internal static partial class HelmWatch
    {
        /// <summary>Seconds on offer without a grant before it is said (the old fallback's 15 s; nothing is picked any more).</summary>
        private const double NoGrantAfter = 15.0;
        /// <summary>This stretch on offer was said (Publish, Unpublish and a grant clear it).</summary>
        private static ref bool noneSaid => ref Mine.noneSaid;
        /// <summary>The reasons' tally, reused (the no-grant line only).</summary>
        private static readonly Dictionary<string, int> noneWhy = new Dictionary<string, int>();
        /// <summary>2.22.10 (§3.7): the dead letter's typed reason behind the last <see cref="NoGrantReason"/> (None: a tally).</summary>
        private static ref WhyId noGrantWhy => ref Mine.noGrantWhy;
        /// <summary>Stretches said this round (the helm's part of 交給原版; read by the round line through <see cref="NoGrantSummary"/>).</summary>
        internal static int NoGrants { get => Mine.NoGrants; private set => Mine.NoGrants = value; }

        /// <summary>
        /// Once a second while the helm is on offer, the Helm kind on and nobody seated: past <see cref="NoGrantAfter"/> the
        /// stretch is said once (journal; helm.none on the radio while a life or ship clock runs).
        /// </summary>
        private static void NoGrant(double now)
        {
            if (noneSaid || !offered || double.IsNaN(offeredSince) || now - offeredSince < NoGrantAfter || helm?.Item == null) { return; }
            noneSaid = true;
            NoGrants++;
            string reason = NoGrantReason();
            Journal.Note(Journal.Board, $"駕駛：工作板 {NoGrantAfter:0} 秒沒派到人（{reason}）→ 交給原版｜{offerWhy}", always: true);
            if (!offer.HasClock) { return; }
            var speaker = NoGrantSpeaker();
            if (speaker == null) { return; }
            // The combat helm states a Ship stake; a player's air in the water is a life (the caps never drop a life's warning).
            var stake = offer.Stake.Explicit && offer.Stake.Layer == Layer.Ship ? offer.Stake : Speech.LifeWarning;
            // 2.22.10 (§3.7): the reason is said by its WhyId (the dead letter's, else the tally's first words through FreeWhy).
            Speech.Say(speaker, Talk.Alert, Topic.Helm, Lines.Get("helm.none", "駕駛台沒人能去：[reason]。需要的話請下令。", ("reason", FreeWhy.Words(noGrantWhy, reason, WhyId.Busy))),
                "cwphelmnone", $"helmnone:{helm.Item.ID}", stake, 60f);
        }

        /// <summary>
        /// Why nobody was granted: the board's dead letter's reason when it has one; else each managed bot's first refusal
        /// (the free test, then <see cref="CostWhy"/>, then the walk), most common first ("有指令 3 人、在砲位 1 人"); bots that
        /// could go were outbid by more important work ("能去的 n 人在做更要緊的事").
        /// </summary>
        private static string NoGrantReason()
        {
            noGrantWhy = WhyId.None;
            if (WorkBoard.DeadLetters.TryGetValue(offer.Key, out var letter) && !string.IsNullOrEmpty(letter.Reason))
            {
                noGrantWhy = letter.Why;
                return letter.Reason;
            }
            noneWhy.Clear();
            var need = NeedOf(offer);
            int able = 0;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsBot || !Config.IsManagedBot(c)) { continue; }
                string why = Roster.WhyNot(c, need) ?? CostWhy(c);
                if (why == null && float.IsInfinity(HullChart.Seconds(c, helm.Item.CurrentHull))) { why = "走不到"; }
                if (why == null)
                {
                    able++;
                    continue;
                }
                noneWhy[why] = noneWhy.TryGetValue(why, out int n) ? n + 1 : 1;
            }
            var sb = new StringBuilder();
            if (able > 0) { sb.Append($"能去的 {able} 人在做更要緊的事"); }
            for (int shown = 0; shown < 3 && noneWhy.Count > 0; shown++)
            {
                string top = null;
                int most = 0;
                foreach (var pair in noneWhy)
                {
                    if (pair.Value > most) { top = pair.Key; most = pair.Value; }
                }
                noneWhy.Remove(top);
                if (sb.Length > 0) { sb.Append('、'); }
                sb.Append($"{top} {most} 人");
            }
            noneWhy.Clear();
            return sb.Length > 0 ? sb.ToString() : "船上沒有 bot";
        }

        /// <summary>Who says helm.none: the captain aboard if able, else the first able managed bot aboard the main sub (null: none).</summary>
        private static Character NoGrantSpeaker()
        {
            var mainSub = Submarine.MainSub;
            Character first = null;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || !c.IsBot || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsAboard(c, mainSub)) { continue; }
                if (Speech.IsJob(c, "captain")) { return c; }
                first ??= c;
            }
            return first;
        }

        /// <summary>The round's words: "駕駛沒派到人 n 次（交給原版）" ("" with none).</summary>
        internal static string NoGrantSummary() => NoGrants == 0 ? "" : $"駕駛沒派到人 {NoGrants} 次（交給原版）";

        /// <summary>Round start: the count (the stretch flag is cleared by ResetBoard).</summary>
        private static void ResetNoGrant()
        {
            NoGrants = 0;
            noneWhy.Clear();
        }
    }
}
