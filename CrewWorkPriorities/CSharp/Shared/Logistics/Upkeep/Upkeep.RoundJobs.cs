// 2.22.7 K2 (SPEC-2.22.7 §3.7, BoardJobs wave 2): the upkeep round as a board job (Upkeep.Publish calls it once a second):
// Rest at its old band, class Upkeep (2.22.6's claim), 0 lives (A-7.5). ErrandSource.UpkeepRound 14: one job while a round is
// due (open: the board picks the walker among the bots that may walk one, the one whose last round is longest ago cheapest, an
// approximation of 2.22.6's turn: up to TurnSeconds more for a recent walker) and, once it runs, pinned to its walker
// (interrupted for more important work, the walker is granted it again; 2.22.6 re-added the objective itself). The round's own
// rules (stall, max, done) close it.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): the upkeep round as a wave-2 board job.</summary>
    internal static partial class Upkeep
    {
        /// <summary>The board's source number of the round.</summary>
        private const int RoundSource = (int)ErrandSource.UpkeepRound;
        /// <summary>An approximation (labelled): the seconds a walker who just walked a round costs more (fading over three intervals).</summary>
        private const float TurnSeconds = 120f;

        /// <summary>The round's job (built once per round of the game).</summary>
        private static ref BoardJob roundJob => ref Mine.roundJob;
        /// <summary>What a round of the boat costs anybody but the ship's watch, in seconds: it is his (2.27.0).</summary>
        private const float WatchFirst = 90f;
        /// <summary>A round is due and waits for the board's walker (jobswave2 on).</summary>
        private static ref bool roundDue => ref Mine.roundDue;

        /// <summary>The round's job (made once per round of the game).</summary>
        private static BoardJob RoundJob() => roundJob ??= new BoardJob
        {
            Offer = BoardJobs.ChoreOffer(1, RoundSource, "保養巡檢", "Upkeep", Settings.RoundPriority, WorkClass.Upkeep, null),
            ClaimWhenLegacy = true,
            // 2.22.7 recheck 2 (r2a-5): the 2.22.6 lapse (jobswave2 off): the round is closed by its own rules (StepRound).
            LegacyLapse = bot => { if (walk != null && walk.Walker == bot) { walk.Lapsed = true; } },
            Appraise = (bot, offer) => RoundAppraise(bot),
            ActFor = RoundActFor,
            // Off the board (jobswave2 off) the old pick asks only when a round is due (Upkeep.StepRound).
            Wanted = () => Settings.Enabled && Settings.Round && (walk != null || roundDue || !BoardJobs.Wave2),
            Closed = (bot, cause, why) => RoundClosed(bot, cause, why),
            Group = Group,
        };

        /// <summary>
        /// The ship's watch has a round of the boat ahead (ShipWatch: at sea a new one walks it before he sits): he is walking it now, or it is
        /// due and nobody has it yet, as long as <paramref name="fresh"/>.
        /// </summary>
        internal static bool RoundAhead(Character watch, bool fresh) => RoundTarget(watch) != null || (fresh && walk == null && roundDue && !roundAshore);

        /// <summary>The round's job on the board: pinned to the walker while a round runs, open while one is due.</summary>
        private static void PublishRound()
        {
            if (!Settings.Round || (walk == null && !roundDue)) { return; }
            var job = RoundJob();
            if (walk != null && walk.Walker == null) { return; }
            job.Offer = BoardJobs.ChoreOffer(1, RoundSource, roundAshore ? "保養巡檢（哨站）" : "保養巡檢（船上）", "Upkeep", Settings.RoundPriority, WorkClass.Upkeep, walk?.Target,
                pinnedTo: walk?.Walker.ID ?? 0);
            BoardJobs.Publish(job);
        }

        /// <summary>
        /// A bot that may walk the round (the board's variant of MayWalk: the roster's free test is the board's). The boat's: the watch
        /// too, whatever his job; the station's: whoever its gate lets in.
        /// </summary>
        private static bool MayWalkBoard(Character c)
        {
            if (!c.IsBot || c.IsDead || c.Removed || !Config.IsManagedBot(c) || c.AIController is not HumanAIController || !WorldState.IsAvailable(c) || !HomeScope.IsAtHome(c) || overhauls.ContainsKey(c)) { return false; }
            if (!roundAshore && ShipWatch.IsWatch(c)) { return true; }
            return RoundJob(c.Info?.Job?.Prefab?.Identifier.Value) && !WorldState.IsCaregiver(c) &&
                (!roundAshore || HomeScope.WhyNotAt(c, HomeScope.Station, HomeWork.Upkeep, false, quiet: true) == null);
        }

        /// <summary>One bot's cell: the walker only while a round runs; else a bot that may walk, a recent walker dearer; the boat's is the watch's first.</summary>
        private static Appraisal RoundAppraise(Character bot)
        {
            if (walk != null) { return walk.Walker == bot ? new Appraisal(Weights.Default.DefaultWork, false, 0f, default, 0f, 0f) : Appraisal.Blocked("只給巡檢的人"); }
            if (!MayWalkBoard(bot)) { return Appraisal.Blocked("不是巡檢的人或走不開"); }
            float turn = 0f;
            if (lastWalked.TryGetValue(bot, out double at))
            {
                turn = TurnSeconds * (float)Math.Max(0.0, 1.0 - (GameClock.Now - at) / (3.0 * Math.Max(1.0, Settings.Interval)));
            }
            if (!roundAshore && !ShipWatch.IsWatch(bot)) { turn += WatchFirst; }
            return new Appraisal(Weights.Default.DefaultWork + turn, false, 0f, default, 0f, 0f);
        }

        /// <summary>
        /// The grant (or the old pick): a new round for the bot (<see cref="StartRoundFor"/>) when none runs, or the walker back on
        /// its round; the objective is 2.22.6's AIObjectiveUpkeepRound (it ranks itself at &lt;Upkeep roundpriority&gt;). Null: not now.
        /// </summary>
        private static Actuation RoundActFor(Character bot)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || !Settings.Enabled || !Settings.Round) { return null; }
            if (walk == null)
            {
                if ((BoardJobs.Wave2 && (!roundDue || !MayWalkBoard(bot))) || Busy() != null) { return null; }
                roundDue = false;
                if (!StartRoundFor(bot, GameClock.Now)) { return null; }
            }
            else if (walk.Walker != bot) { return null; }
            var objective = new AIObjectiveUpkeepRound(bot, manager);
            return new Actuation { Make = (l, m) => objective };
        }

        /// <summary>The round's run ended: the round itself goes on until its own rules close it (only a line here).</summary>
        private static void RoundClosed(Character bot, EndCause cause, string why)
        {
            if (walk == null || walk.Walker != bot || cause == EndCause.Done) { return; }
            CrewWorkPriorities.Log.Detail(LogArea.Logistics, $"[CWP 保養] {bot.Name} 的巡檢被打斷（{why}）→ 有空再接著巡，還有 {walk.Due.Count} 間", Color.LightBlue);
        }
    }
}
