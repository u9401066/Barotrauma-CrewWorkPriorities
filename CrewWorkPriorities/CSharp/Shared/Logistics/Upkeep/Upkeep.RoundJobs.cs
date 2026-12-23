// 2.22.7 K2 (SPEC-2.22.7 §3.7, BoardJobs wave 2): the upkeep round and the station's restock as board jobs (Upkeep.Publish
// calls them once a second). Both Rest at their old bands, class Upkeep (2.22.6's claims), 0 lives (A-7.5).
// - The round (ErrandSource.UpkeepRound 14): one job while a round is due (open: the board picks the walker among the bots
//   that may walk one, the one whose last round is longest ago cheapest, an approximation of 2.22.6's turn: up to
//   TurnSeconds more for a recent walker) and, once it runs, pinned to its walker (interrupted for more important work, the
//   walker is granted it again; 2.22.6 re-added the objective itself). The round's own rules (stall, max, done) close it.
// - The restock (ErrandSource.Restock 13): the spare the restock step chose (every 10 s) is one job; the grant looks for the
//   station cabinet, carries it over at <Upkeep restockpriority> through the trip table (Cond.None as before), given up
//   after 180 s, a recall, the home getting busy; the end is 2.22.6's (RestockClosed).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): the upkeep round and the station's restock as wave-2 board jobs.</summary>
    internal static partial class Upkeep
    {
        /// <summary>The board's source number of the round.</summary>
        private const int RoundSource = (int)ErrandSource.UpkeepRound;
        /// <summary>The board's source number of the restock.</summary>
        private const int RestockSource = (int)ErrandSource.Restock;
        /// <summary>An approximation (labelled): the seconds a walker who just walked a round costs more (fading over three intervals).</summary>
        private const float TurnSeconds = 120f;

        /// <summary>The round's job (built once per round of the game).</summary>
        private static ref BoardJob roundJob => ref Mine.roundJob;
        /// <summary>A round is due and waits for the board's walker (jobswave2 on).</summary>
        private static ref bool roundDue => ref Mine.roundDue;

        /// <summary>One spare the restock wants carried over: its job (built once per spare).</summary>
        private sealed class RestockCarry
        {
            /// <summary>The spare.</summary>
            public Item Item;
            /// <summary>An oxygen spare (else fuel).</summary>
            public bool Oxygen;
            /// <summary>Its board job.</summary>
            public BoardJob Job;
            /// <summary>The run's abort rule (built once).</summary>
            public Func<BoardLease, string> Abort;
            /// <summary>The station's and the sub's counts when it was chosen, in words (the start line).</summary>
            public string Note;
            /// <summary>When the restock step chose it.</summary>
            public double WantAt;
        }

        /// <summary>The restock jobs made so far by spare id.</summary>
        private static BoardJobs.JobCache<RestockCarry> restockJobs => Mine.restockJobs;
        /// <summary>The spare the restock step chose last (null: none).</summary>
        private static ref RestockCarry restockWant => ref Mine.restockWant;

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

        /// <summary>The round's job on the board: pinned to the walker while a round runs, open while one is due.</summary>
        private static void PublishRound()
        {
            if (!Settings.Round || (walk == null && !roundDue)) { return; }
            var job = RoundJob();
            if (walk != null && walk.Walker == null) { return; }
            job.Offer = BoardJobs.ChoreOffer(1, RoundSource, "保養巡檢", "Upkeep", Settings.RoundPriority, WorkClass.Upkeep, walk?.Target,
                pinnedTo: walk?.Walker.ID ?? 0);
            BoardJobs.Publish(job);
        }

        /// <summary>A bot that may walk the round (the board's variant of MayWalk: the roster's free test is the board's).</summary>
        private static bool MayWalkBoard(Character c) =>
            c.IsBot && !c.IsDead && !c.Removed && Config.IsManagedBot(c) && c.AIController is HumanAIController && RoundJob(c.Info?.Job?.Prefab?.Identifier.Value) &&
            WorldState.IsAvailable(c) && !WorldState.IsCaregiver(c) && HomeScope.IsAtHome(c) && !overhauls.ContainsKey(c);

        /// <summary>One bot's cell: the walker only while a round runs; else a bot that may walk, a recent walker dearer.</summary>
        private static Appraisal RoundAppraise(Character bot)
        {
            if (walk != null) { return walk.Walker == bot ? new Appraisal(Weights.Default.DefaultWork, false, 0f, default, 0f, 0f) : Appraisal.Blocked("只給巡檢的人"); }
            if (!MayWalkBoard(bot)) { return Appraisal.Blocked("不是巡檢的人或走不開"); }
            float turn = 0f;
            if (lastWalked.TryGetValue(bot, out double at))
            {
                turn = TurnSeconds * (float)Math.Max(0.0, 1.0 - (GameClock.Now - at) / (3.0 * Math.Max(1.0, Settings.Interval)));
            }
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

        /// <summary>The spare's restock job and state (made once per spare).</summary>
        private static RestockCarry RestockState(Item item, bool oxygen)
        {
            if (restockJobs.TryGet(item.ID, out _, out var r))
            {
                r.Oxygen = oxygen;
                return r;
            }
            r = new RestockCarry { Item = item, Oxygen = oxygen };
            var state = r;
            r.Abort = lease => RestockAbort(state);
            r.Job = new BoardJob
            {
                Offer = BoardJobs.ChoreOffer(item.ID, RestockSource, $"補貨到哨站：{item.Name}", "Upkeep", Settings.RestockPriority, WorkClass.Upkeep, item.CurrentHull),
                ClaimWhenLegacy = true,
                Appraise = (bot, offer) => CarrierFits(bot, state.Item)
                    ? BoardJobs.ChoreAppraisal(bot, state.Item.CurrentHull ?? state.Item.Container?.CurrentHull, Weights.Default.DefaultWork, WorkClass.Upkeep, state.Item.ID)
                    : Appraisal.Blocked("走不開或拿不到"),
                ActFor = bot => RestockActFor(bot, state),
                Wanted = () => (trip != null && trip.Item == state.Item) || ((restockWant == state || !BoardJobs.Wave2) && RestockValid(state)),
                Closed = (bot, cause, why) => RestockClosed(bot, state.Item, why),
                Group = Group,
            };
            restockJobs.Add(item.ID, r.Job, r);
            return r;
        }

        /// <summary>The chosen spare on the board while no carry runs.</summary>
        private static void PublishRestock(double now)
        {
            restockJobs.Trim(now);
            var r = restockWant;
            if (r == null || trip != null || !RestockValid(r)) { return; }
            r.Job.Offer = BoardJobs.ChoreOffer(r.Item.ID, RestockSource, r.Job.Offer.Label, "Upkeep", Settings.RestockPriority, WorkClass.Upkeep,
                r.Item.CurrentHull ?? r.Item.Container?.CurrentHull);
            BoardJobs.Publish(r.Job);
        }

        /// <summary>
        /// The chosen spare still goes: fresh (two restock steps), the restock on and the station joined, no recall, home
        /// quiet, still the sub's and lying aboard, not waiting.
        /// </summary>
        private static bool RestockValid(RestockCarry r)
        {
            double now = GameClock.Now;
            var item = r.Item;
            if (now - r.WantAt > 2 * RestockEvery + 2.0 || !Settings.Enabled || !Settings.Restock || HomeScope.Station == null || !HomeScope.Joined || HomeScope.Recall) { return false; }
            if (item.Removed || (restockSkip.TryGetValue(item, out double until) && now < until) || RestockYields) { return false; }
            return HomeScope.PlaceOf(item.Submarine) == HomePlace.Sub && HomeScope.Origin(item, quiet: true) == HomePlace.Sub && item.GetRootInventoryOwner() is not Character &&
                !BulkHaul.Claims(item) && Busy() == null;
        }

        /// <summary>The bot may carry the spare over (PickCarrier's per-bot rule; the roster's free test is the board's).</summary>
        private static bool CarrierFits(Character c, Item item)
        {
            if (!c.IsBot || c.IsDead || c.Removed || !Config.IsManagedBot(c) || c.AIController is not HumanAIController) { return false; }
            if (!WorldState.IsAvailable(c) || WorldState.IsCaregiver(c) || !WorldState.IsAboard(c, Submarine.MainSub) || c.LockHands) { return false; }
            if (overhauls.ContainsKey(c) || RoundHolds(c)) { return false; }
            if (!item.IsInteractable(c) || Armory.IsLocked(item, c) || (item.Container != null && !item.Container.HasAccess(c))) { return false; }
            return HomeScope.WhyNotAt(c, HomeScope.Station, HomeWork.Upkeep, false, quiet: true) == null;
        }

        /// <summary>
        /// The grant (or the old pick): no carry under way, the spare still going, the bot fit, then the station's cabinet for it
        /// (looked for as if it were the station's already; none: that spare waits) and 2.22.6's move at the old priority.
        /// </summary>
        private static Actuation RestockActFor(Character bot, RestockCarry r)
        {
            double now = GameClock.Now;
            var item = r.Item;
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || trip != null || !RestockValid(r) || !CarrierFits(bot, item)) { return null; }
            // The station's cabinet for it, looked for as if it were the station's already (the ownership boundary would
            // refuse every station cabinet for a sub thing); it becomes the station's once the bot has it in hand.
            bool had = HomeScope.Recorded(item, out var before);
            HomeScope.Record(item, HomePlace.Station);
            var cabinet = StationCabinet(bot, item);
            Restore(item, had, before);
            if (cabinet?.GetComponent<ItemContainer>() is not ItemContainer container)
            {
                restockSkip[item] = now + RestockSkip;
                if (restockSaid.Add($"nocab{item.Prefab.Identifier}")) { Log($"哨站沒有櫃子放得下 {item.Name}，先不搬", Color.Orange); }
                return null;
            }
            var move = new AIObjectiveMoveItem(bot, item, manager, null, container) { DropIfFails = false, Equip = false };
            // 2.22.7 S7-11: shown as 母港搬運(…), not 整理彈藥(…); still Stock (damage control defers it).
            var act = BoardJobs.Carry(bot, move, new TripInfo(GearKind.Stock, $"補貨到哨站→{item.Name}", Settings.RestockPriority, Cond.None) { Word = TripInfo.HarborWord }, r.Abort);
            if (act == null) { return null; }
            trip = new Trip { Bot = bot, Item = item, Cabinet = cabinet, Objective = move, Oxygen = r.Oxygen, Started = now };
            // 2.22.7 recheck 4 (r4a-3): only its own time limit is a failure; its other stops are the bot called away.
            var mine = trip;
            act.AbortTimedOut = lease => mine.TimedOut;
            if (restockWant == r) { restockWant = null; }
            Log($"{bot.Name} 從船上搬 {item.Name}（{item.ConditionPercentage:0}%）到哨站的 {cabinet.Name}（{r.Note}）", Color.LightBlue);
            Speech.Say(bot, Talk.Chatter, Topic.Readiness, $"哨站的{item.Name}不夠了，我從船上搬過去。", "cwprestock", 300f, crew: true);
            return act;
        }

        /// <summary>The carry's own stop (2.22.6's FollowTrip): the restock off, the bot unable, a recall, home busy, or 180 s.</summary>
        private static string RestockAbort(RestockCarry r)
        {
            var t = trip;
            if (t == null || t.Item != r.Item || t.Bot == null) { return null; }
            if (!Settings.Enabled || !Settings.Restock) { return "補貨關閉"; }
            if (t.Bot.IsDead || !WorldState.IsAble(t.Bot)) { return "做不到"; }
            if (HomeScope.Recall) { return "要開船了"; }
            if (Busy() is string busy) { return busy; }
            if (GameClock.Now - t.Started >= TripLimit)
            {
                t.TimedOut = (t.Bot.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective == t.Objective;
                return $"超過 {TripLimit:0} 秒";
            }
            return null;
        }
    }
}
