using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 借用 (lending). Vanilla and CWP only fetch what lies in cabinets or on the floor: with the only cutter in a
    /// crewmate's bag there was "none aboard". Now a crewmate who isn't using it brings theirs over
    /// (<see cref="AIObjectiveHandOver"/>). For the everyday gear only what they have too many of changes hands. Nothing
    /// is ever taken from a player: they are asked on the radio, and the bot waits a little for them to hand it over,
    /// drop it or put it into a cabinet.
    /// </summary>
    internal static partial class Lending
    {
        internal static Module Register() => new Module("借用") { Tick = (m, c) => Update(), Reset = Reset, Sections = new[] { new SettingsSection("Lending", Settings.Load) } };

        /// <summary>&lt;Lending&gt;: crewmates lend each other what isn't in any cabinet.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Ask a player who has the only one.</summary>
            public static bool AskPlayers = true;
            /// <summary>Wait this long for them (seconds).</summary>
            public static float Wait = 45f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                AskPlayers = r.Bool("askplayers", true);
                Wait = r.Float("wait", 45f, 5f, 300f);
            }
        }

        internal enum Reply
        {
            /// <summary>Nobody has one to lend.</summary>
            None,
            /// <summary>Someone is bringing it, or it has just been handed over.</summary>
            Coming,
            /// <summary>A player has it and has been asked.</summary>
            Asked
        }

        private const double Timeout = 90.0;
        /// <summary>Doing something that ranks this high (repairs and up, not tidying): not disturbed.</summary>
        private const float Busy = 45f;
        private const double RefusedTime = 90.0;
        private const double AskAgain = 300.0;
        /// <summary>Everyday gear: looked for this often per bot and kind.</summary>
        private const double RestockInterval = 60.0;
        private static readonly Identifier MobileContainer = "mobilecontainer".ToIdentifier();

        private sealed class Loan
        {
            public Character Lender;
            public Item Item;
            public AIObjectiveHandOver Objective;
            public double Started;
            /// <summary>2.22.7: the board job whose run it is (null: a life-saver's direct hand-over, settled by <see cref="Update"/>).</summary>
            public BoardJob Job;
        }

        private static readonly Dictionary<(Character Bot, string Key), Loan> loans = new Dictionary<(Character, string), Loan>();
        private static readonly Dictionary<(Character Bot, string Key), double> refused = new Dictionary<(Character, string), double>();
        private static readonly Dictionary<(Character Bot, string Key), double> asked = new Dictionary<(Character, string), double>();
        private static readonly Dictionary<(Character Bot, string Key), double> nextRestock = new Dictionary<(Character, string), double>();
        private static int lent, failed;
        private static double nextUpdate;

        public static void Reset()
        {
            loans.Clear();
            refused.Clear();
            asked.Clear();
            nextRestock.Clear();
            ResetJobs();
            lent = failed = 0;
            nextUpdate = 0;
        }

        /// <summary>
        /// Asks for something <paramref name="match"/> fits (called again until it's there or nobody has one).
        /// <paramref name="surplus"/>: only what the lender has more of than it should carry. <paramref name="life"/> (2.21.0 g2,
        /// with &lt;Resuscitation runner&gt;): a life-saver for a rescuer at CPR, asked in a fight too and brought at the life-saver's
        /// priority by a crewmate doing anything below it.
        /// </summary>
        internal static Reply Request(Character borrower, string key, string label, Func<Item, bool> match, double now, bool players = true, bool surplus = false, bool life = false)
        {
            if (!Settings.Enabled || borrower?.Inventory == null) { return Reply.None; }
            var id = (borrower, key);
            // 2.22.7: a board job's loan ends through the job (Lending.Board.cs); a life-saver's is settled here as before.
            if (loans.TryGetValue(id, out var loan) && (loan.Job != null || !Over(loan, borrower, now) || Settle(id, loan, now))) { return Reply.Coming; }
            bool open = !(refused.TryGetValue(id, out double until) && now < until) && (life || (!WorldState.InCombat && !WorldState.Boarded));
            // 2.22.7 (<BoardFixes jobswave2>): an everyday loan is a board job (the board picks the lender); off, the old pick
            // starts the same job through BoardJobs.Legacy. The life-saver for CPR stays the direct hand-over (Life work, now).
            if (open && !life && BoardJobs.Wave2 && Want(borrower, key, label, match, surplus, now)) { return Reply.Coming; }
            if (open && (life || BoardJobs.OldPicks) &&
                FindLender(borrower, match, surplus, out var item, life ? Teamwork.LifeSaverPriority : Busy) is Character lender && lender.AIController is HumanAIController ai)
            {
                if (!life)
                {
                    if (Lend(borrower, key, label, match, surplus, lender, now)) { return Reply.Coming; }
                }
                else
                {
                    var objective = new AIObjectiveHandOver(lender, ai.ObjectiveManager, item, borrower, life ? Teamwork.LifeSaverPriority : Teamwork.SupplyPriority);
                    ai.ObjectiveManager.AddObjective(objective);
                    if (ai.ObjectiveManager.Objectives.Contains(objective))
                    {
                        loans[id] = new Loan { Lender = lender, Item = item, Objective = objective, Started = now };
                        Log.Line($"[CWP 借用] {borrower.Name} 缺{label}，櫃子裡沒有 → {lender.Name} 把身上的 {item.Name} 送過去", Color.LightBlue);
                        Speech.Say(borrower, Talk.Report, Topic.Teamwork, $"{lender.DisplayName}，船上沒有多的{label}，你的借我用一下。", $"cwpborrow{key}{borrower.ID}", 30f);
                        Speech.Say(lender, Talk.Report, Topic.Teamwork, $"好，{borrower.DisplayName}，我把{item.Name}拿過去給你。", $"cwplend{key}{lender.ID}", 30f, delay: 1.5f);
                        return Reply.Coming;
                    }
                }
            }
            if (!players || !Settings.AskPlayers) { return Reply.None; }
            var holder = PlayerWith(borrower, match, out var theirs);
            if (holder == null) { return Reply.None; }
            if (!asked.TryGetValue(id, out double at) || now - at > AskAgain)
            {
                asked[id] = at = now;
                Log.Line($"[CWP 借用] {borrower.Name} 缺{label}，只有 {holder.Name} 身上有（{theirs.Name}）→ 問一下，等 {Settings.Wait:0} 秒", Color.LightBlue);
                Speech.Say(borrower, Talk.Report, Topic.Teamwork, $"{holder.DisplayName}，船上只剩你身上有{theirs.Name}，可以借我嗎？給我、放地上或放進櫃子都可以。", $"cwpask{key}{borrower.ID}", 30f);
            }
            return now - at < Settings.Wait ? Reply.Asked : Reply.None;
        }

        /// <summary>Closes a loan that's over; true: the borrower has it.</summary>
        private static bool Settle((Character Bot, string Key) id, Loan loan, double now)
        {
            loans.Remove(id);
            if (!loan.Item.Removed && loan.Item.GetRootInventoryOwner() == id.Bot)
            {
                lent++;
                Log.Line($"[CWP 借用] {id.Bot.Name} 拿到 {loan.Lender.Name} 借的 {loan.Item.Name}", Color.LightGreen);
                return true;
            }
            failed++;
            refused[id] = now + RefusedTime;
            Log.Line($"[CWP 借用] {loan.Lender.Name} 沒送到 {loan.Item.Name} 給 {id.Bot.Name}", Color.Orange);
            return false;
        }

        /// <summary>Nobody asks again once it's there: an open loan would keep its lender from ever lending anything else.</summary>
        public static void Update()
        {
            double now = Timing.TotalTime;
            if (loans.Count == 0 || now < nextUpdate) { return; }
            nextUpdate = now + 1.0;
            foreach (var (id, loan) in loans.ToList())
            {
                if (loan.Job == null && Over(loan, id.Bot, now)) { Settle(id, loan, now); }
            }
        }

        /// <summary>Everyday gear missing aboard: a crewmate's surplus, if there is one.</summary>
        internal static void Restock(Character borrower, CarryEntry entry, double now)
        {
            if (!Settings.Enabled || !Tidy.HasRoom(borrower, entry)) { return; }
            var id = (borrower, entry.Key);
            if (!loans.ContainsKey(id) && nextRestock.TryGetValue(id, out double next) && now < next) { return; }
            nextRestock[id] = now + RestockInterval;
            Request(borrower, entry.Key, entry.Label, i => entry.Matches(i) && i.Condition > 0f, now, players: false, surplus: true);
        }

        /// <summary>Who has something like this on them (for the reason why there is none).</summary>
        internal static string Holders(Character bot, Func<Item, bool> match)
        {
            var names = Character.CharacterList.Where(c => c != bot && OnTeam(c) && c.Inventory?.FindItem(match, recursive: true) != null).Select(c => c.DisplayName).Take(3).ToList();
            return names.Count == 0 ? null : string.Join("、", names);
        }

        private static bool OnTeam(Character c) => c != null && !c.Removed && !c.IsDead && c.IsHuman && c.OnOurTeam() && c.Inventory != null;

        private static bool Over(Loan loan, Character borrower, double now)
        {
            if (loan.Item.Removed || loan.Item.GetRootInventoryOwner() == borrower) { return true; }
            bool running = !loan.Objective.Abandon && !loan.Objective.IsCompleted && !loan.Lender.Removed && WorldState.IsAvailable(loan.Lender) &&
                loan.Lender.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Contains(loan.Objective);
            if (running && now - loan.Started < Timeout) { return false; }
            loan.Objective.Abandon = true;
            return true;
        }

        /// <summary>
        /// 2.21.0 g2: the nearest crewmate carrying a life-saver it isn't using, doing nothing at <see cref="Teamwork.LifeSaverPriority"/>
        /// or above (the CPR runner who has one in its pocket: no walk to the cabinet).
        /// </summary>
        internal static Character LifeSaverLender(Character borrower, Func<Item, bool> match, out Item item)
        {
            item = null;
            return Settings.Enabled && borrower?.Inventory != null ? FindLender(borrower, match, false, out item, Teamwork.LifeSaverPriority) : null;
        }

        /// <summary>
        /// The nearest crewmate with one it isn't using, and nothing at <paramref name="busy"/> or above to do. 2.21.1 (7b,
        /// lendroster, retired into the base in 2.22.9): the free part through the roster ("Lending.FindLender": a warden idling at its reactor
        /// isn't free for a walk beyond its leash, nor a bot on a more important lease); a life-saver for CPR is Life work.
        /// </summary>
        private static Character FindLender(Character borrower, Func<Item, bool> match, bool surplus, out Item item, float busy = Busy)
        {
            item = null;
            Character best = null;
            float bestDistance = float.MaxValue;
            var need = new FreeNeed(WorkKind.Errand, busy == Teamwork.LifeSaverPriority ? WorkClass.Life : WorkClass.Support, busy, borrower.CurrentHull, FreeFlags.MainSub, FreeClaims.Leased);
            foreach (var c in Character.CharacterList)
            {
                if (c == borrower || !OnTeam(c) || !c.IsBot || !Config.IsManagedBot(c) || c.LockHands) { continue; }
                if (c.CurrentHull == null || borrower.CurrentHull == null || !HomeScope.IsHome(c.Submarine)) { continue; }
                if (c.AIController is not HumanAIController ai || Casualty.IsWounded(c)) { continue; }
                if (loans.Values.Any(l => l.Lender == c) || Haul.Of(c) != null || SiteWork.Of(c) != null) { continue; }
                // Busy with something that matters (it may well need the tool for it); available and without orders: the
                // roster's verdict (2.22.9 D1: the 2.20.7 expression decided only with the board off).
                if (!RosterSweep.Free(c, need, "Lending.FindLender")) { continue; }
                float d = Vector2.DistanceSquared(c.WorldPosition, borrower.WorldPosition);
                if (d >= bestDistance) { continue; }
                var theirs = c.Inventory.FindAllItems(i => match(i) && !i.Illegitimate && !InUse(c, i) && (!surplus || IsSurplus(c, i)), recursive: true).FirstOrDefault();
                if (theirs == null) { continue; }
                best = c;
                bestDistance = d;
                item = theirs;
            }
            return best;
        }

        /// <summary>In its hands, worn, or part of something (the tank in a suit, the magazine in a gun).</summary>
        private static bool InUse(Character c, Item item) =>
            c.HeldItems.Contains(item) || c.HasEquippedItem(item) || (item.Container != null && !item.Container.HasTag(MobileContainer) && item.Container.GetComponent<Wearable>() == null) ||
            DivingGear.IsDivingGear(item.Container) || Precious.IsPrecious(item);

        /// <summary>More of it than every list that asks for it wants.</summary>
        private static bool IsSurplus(Character c, Item item)
        {
            var profile = Config.GetProfile(c);
            if (profile == null) { return false; }
            return Loadout.CarryFor(c, profile).Where(e => e.Matches(item)).All(e => Loadout.CountCarried(c, e) > e.Count);
        }

        /// <summary>The nearest player who can be asked and has one (2.25.1; before, the first in the list), with the item.</summary>
        private static Character PlayerWith(Character borrower, Func<Item, bool> match, out Item item)
        {
            Item found = null;
            var holder = Players.NearestAble(borrower.WorldPosition, c =>
            {
                var theirs = OnTeam(c) ? c.Inventory.FindItem(i => match(i) && !DivingGear.IsDivingGear(i.Container), recursive: true) : null;
                return theirs != null;
            });
            if (holder != null) { found = holder.Inventory.FindItem(i => match(i) && !DivingGear.IsDivingGear(i.Container), recursive: true); }
            item = found;
            return holder;
        }

        public static string Summary() =>
            !Settings.Enabled ? "借用：關閉" : $"借用：借到 {lent} 次、沒借成 {failed} 次{(loans.Count == 0 ? "" : $"｜{string.Join("、", loans.Select(l => $"{l.Value.Lender.Name} → {l.Key.Bot.Name}：{l.Value.Item.Name}"))}")}";
    }
}
