// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, BoardJobs wave 2); body K2. App/BoardKinds.Logistics calls Publish once a second as a
// board-job source (its own try and perf slot). Clearing a blocked output: a fabricator a job wanted, with finished things
// nobody took out for LeftFor (30 s; the station's crew batch 10 s), is one job (ErrandSource.Clearing 7, Target the
// fabricator, Rest at the old priority 30, class Upkeep as 2.22.6's claim, 0 lives: A-7.5). One clearing at a time as
// before. The appraisal is the bot's fit (a managed bot at home, allowed at that place for upkeep, room for the thing, the
// machine usable by it) and the walk; the grant asks the take gate (never a player's fresh output) and builds 2.22.6's
// AIObjectiveGetItem through the trip table at the old priority (Cond.Peace), timed out after 90 s. The ledger's crafts at
// sea (ErrandSource.StockCraft) are StockLedger.Publish's, not this source's.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): clearing a fabricator's blocked output as a wave-2 board job.</summary>
    internal static partial class Fabrication
    {
        /// <summary>The board's source number of the clearing (ErrandSource.Clearing).</summary>
        private const int Source = (int)ErrandSource.Clearing;
        /// <summary>The report group (the round line 雜務's 清製造機).</summary>
        private const string Group = "清製造機";

        /// <summary>One fabricator's clearing: its job and the run under way (Bot null: none).</summary>
        private sealed class Clearing
        {
            /// <summary>The fabricator.</summary>
            public Fabricator Fab;
            /// <summary>The finished thing to take out (the first in the output when last found).</summary>
            public Item Item;
            /// <summary>Its board job (built once).</summary>
            public BoardJob Job;
            /// <summary>The run's abort rule (built once).</summary>
            public System.Func<BoardLease, string> Abort;
            /// <summary>The bot on it now (null: none).</summary>
            public Character Bot;
            /// <summary>The run's objective.</summary>
            public AIObjectiveGetItem Objective;
            /// <summary>When the run started.</summary>
            public double Started;
            /// <summary>2.22.7 recheck 4 (r4a-3): the last abort was its own time limit run out while the bot worked at it.</summary>
            public bool TimedOut;
        }

        /// <summary>The jobs made so far by fabricator item id.</summary>
        private static readonly BoardJobs.JobCache<Clearing> clearings = new BoardJobs.JobCache<Clearing>();
        /// <summary>The clearings due at the last scan (reused).</summary>
        private static readonly List<Clearing> dueClears = new List<Clearing>();
        /// <summary>The clearing under way (one at a time; null: none).</summary>
        private static Clearing clearing;

        /// <summary>Round start: no clearing, no job.</summary>
        private static void ResetClears()
        {
            clearing = null;
            clearings.Clear();
            dueClears.Clear();
        }

        /// <summary>
        /// Once a second (BoardJobs.Sources, &lt;BoardFixes jobswave2&gt;): the due clearings (found every 5 s by
        /// <see cref="ScanClears"/>) as board jobs, none while one runs. No allocation once a fabricator's job exists.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!BoardJobs.Wave2 || !Config.Enabled || !Config.IsAuthority || dueClears.Count == 0) { return; }
            clearings.Trim(now);
            if (clearing != null || !Quiet()) { return; }
            foreach (var c in dueClears)
            {
                // 2.22.7 recheck 3 (r3b-2): one the take gate refuses (a player's fresh output at home) isn't offered: the
                // grant (ActFor's TakeGate.May) would let it go at once, every second.
                if (!Due(c) || TakeGate.Judge(c.Item) != PlayerFirstVerdict.Free) { continue; }
                c.Job.Offer = BoardJobs.ChoreOffer(c.Fab.Item.ID, Source, c.Job.Offer.Label, "Fabrication", ClearPriority, WorkClass.Upkeep, c.Fab.Item.CurrentHull);
                BoardJobs.Publish(c.Job);
            }
        }

        /// <summary>
        /// Every 5 s: the fabricators a job wanted whose output holds the crew's finished thing for <see cref="LeftFor"/>; with
        /// &lt;BoardFixes jobswave2&gt; on they become the due clearings, off the old pick sends the nearest free bot (2.22.6).
        /// </summary>
        private static void ScanClears(double now)
        {
            dueClears.Clear();
            if (clearing != null || !Quiet()) { return; }
            bool wave2 = BoardJobs.Wave2;
            foreach (var (fab, at) in wanted.ToList())
            {
                if (now - at > WantedFor || fab.Item.Removed) { wanted.Remove(fab); continue; }
                if (fab.fabricatedItem != null || Selected(fab)) { continue; }
                var item = fab.OutputContainer.Inventory.AllItems.FirstOrDefault();
                // Our station's own things in its fabricator stay where they are (the crew takes out only what it made there).
                if (item == null || !Ours(item)) { wanted.Remove(fab); continue; }
                if (!seenInOutput.TryGetValue(item, out double since)) { seenInOutput[item] = since = now; }
                if (now - since < LeftFor) { continue; }
                var c = StateOf(fab, item);
                if (wave2) { dueClears.Add(c); continue; }
                if (TryClear(c)) { return; }
            }
        }

        /// <summary>The old pick (&lt;BoardFixes jobswave2&gt; off): the nearest free managed bot at home, through BoardJobs.Legacy.</summary>
        private static bool TryClear(Clearing c)
        {
            var fab = c.Fab;
            // 2.21: the common part (available, busy at the clearing's rank or above) through the roster, the machine's room as the site.
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, ClearPriority, fab.Item.CurrentHull, FreeFlags.MainSub | FreeFlags.AllowOrdered, FreeClaims.None);
            var bot = Character.CharacterList
                .Where(b => b.AIController is HumanAIController ai && Fits(b, c) &&
                    RosterSweep.Free(b, need, "Fabrication.TryClear", WorldState.IsAvailable(b) &&
                        (ai.ObjectiveManager.CurrentObjective is not AIObjective o || o is AIObjectiveIdle || o.Priority < ClearPriority)))
                .OrderBy(b => Vector2.DistanceSquared(b.WorldPosition, fab.Item.WorldPosition)).FirstOrDefault();
            return bot != null && BoardJobs.Legacy(c.Job, () => bot); // R36 kept jobswave2 2.22.10
        }

        /// <summary>The fabricator's clearing job (made once; the thing to take out as last found while no run is under way).</summary>
        private static Clearing StateOf(Fabricator fab, Item item)
        {
            if (clearings.TryGet(fab.Item.ID, out _, out var c))
            {
                if (c.Bot == null) { c.Item = item; }
                return c;
            }
            c = new Clearing { Fab = fab, Item = item };
            var state = c;
            c.Abort = lease => AbortClear(state);
            c.Job = new BoardJob
            {
                Offer = BoardJobs.ChoreOffer(fab.Item.ID, Source, $"清製造機：{fab.Item.Name}", "Fabrication", ClearPriority, WorkClass.Upkeep, fab.Item.CurrentHull),
                ClaimWhenLegacy = true,
                Appraise = (bot, offer) => Fits(bot, state)
                    ? BoardJobs.ChoreAppraisal(bot, state.Fab.Item.CurrentHull, Weights.Default.DefaultWork, WorkClass.Upkeep, state.Item?.ID ?? 0)
                    : Appraisal.Blocked("不在這裡或拿不了"),
                ActFor = bot => ActFor(bot, state),
                Wanted = () => state.Bot != null || (Quiet() && Due(state)),
                Closed = (bot, cause, why) => Closed(state, bot, cause, why),
                Group = Group,
            };
            clearings.Add(fab.Item.ID, c.Job, c);
            return c;
        }

        /// <summary>The clearing is still due: the machine idle and unattended, the same finished thing still first in its output.</summary>
        private static bool Due(Clearing c)
        {
            var fab = c.Fab;
            if (fab.Item.Removed || fab.fabricatedItem != null || Selected(fab) || c.Item == null || c.Item.Removed) { return false; }
            return c.Item.ParentInventory == fab.OutputContainer.Inventory && Ours(c.Item) && wanted.ContainsKey(fab);
        }

        /// <summary>Someone has the fabricator open (a player at it: left alone). No allocation.</summary>
        private static bool Selected(Fabricator fab)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.SelectedItem == fab.Item) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The bot may clear this machine: a managed bot at home, in a room, allowed at that place for upkeep, room on it for the
        /// thing, the machine usable by it (2.22.6's pick rules).
        /// </summary>
        private static bool Fits(Character bot, Clearing c) =>
            bot.IsBot && Config.IsManagedBot(bot) && Loadout.AtHome(bot) && bot.CurrentHull != null && c.Item != null &&
            HomeScope.WhyNotAt(bot, c.Fab.Item.Submarine, HomeWork.Upkeep, false, quiet: true) == null &&
            bot.Inventory is CharacterInventory inv && inv.CanBePut(c.Item) && c.Fab.Item.IsInteractable(bot);

        /// <summary>
        /// The grant (or the old pick): no other clearing under way, still due, the bot fit, the take gate's yes (never a player's
        /// fresh output, 2.22.1), then 2.22.6's take-out at the old priority. Null: not now.
        /// </summary>
        private static Actuation ActFor(Character bot, Clearing c)
        {
            double now = Timing.TotalTime;
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || clearing != null || c.Bot != null || !Quiet() || !Due(c) || !Fits(bot, c)) { return null; }
            var item = c.Item;
            if (!TakeGate.May(item, bot, Audit.Mechanism.Stock)) { return null; }
            var objective = new AIObjectiveGetItem(bot, item, manager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false };
            var act = BoardJobs.Carry(bot, objective, new TripInfo(GearKind.Craft, $"取出{item.Name}", ClearPriority, Cond.Peace), c.Abort);
            if (act == null) { return null; }
            c.Bot = bot;
            c.Objective = objective;
            c.Started = now;
            c.TimedOut = false;
            // 2.22.7 recheck 4 (r4a-3): only its own time limit is a failure; its other stops are the bot called away.
            act.AbortTimedOut = lease => c.TimedOut;
            clearing = c;
            double sat = seenInOutput.TryGetValue(item, out double since) ? now - since : 0;
            Log.Key(LogArea.Logistics, $"[CWP 製造] {bot.Name}：{c.Fab.Item.Name} 的輸出格放著 {item.Name} {sat:0} 秒沒人拿，擋住要做的東西 → 取出來收好", Color.LightBlue);
            return act;
        }

        /// <summary>The run's own stop: the bot gone, or 90 s (2.22.6's timeout).</summary>
        private static string AbortClear(Clearing c)
        {
            if (c.Bot == null) { return null; }
            if (c.Bot.IsDead || c.Bot.Removed) { return "人不在了"; }
            if (Timing.TotalTime - c.Started >= ClearTimeout)
            {
                c.TimedOut = (c.Bot.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective == c.Objective;
                return $"超過 {ClearTimeout:0} 秒";
            }
            return null;
        }

        /// <summary>The run ended (leased or legacy): the thing on the bot (cleared; tidying puts it away) or not.</summary>
        private static void Closed(Clearing c, Character bot, EndCause cause, string why)
        {
            if (c.Bot == null || bot != c.Bot) { return; }
            c.Bot = null;
            c.Objective = null;
            if (clearing == c) { clearing = null; }
            var item = c.Item;
            bool got = item != null && !item.Removed && item.GetRootInventoryOwner() == bot;
            if (got) { cleared++; }
            if (item != null) { seenInOutput.Remove(item); }
            Log.Key(LogArea.Logistics, $"[CWP 製造] {bot.Name}：{(got ? $"取出 {item.Name}，等一下收進櫃子" : $"沒取出 {item?.Name}（{why}）")}", got ? Color.LightGreen : Color.Orange);
        }

        /// <summary>Clearing may go on: in peace, no damage control, not boarded (the scan, the board's grant and the old pick alike).</summary>
        private static bool Quiet() => WorldState.Holds(Cond.Peace) && !DamageControl.Active && !WorldState.Boarded;
    }
}
