using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One outstanding welder request per crew. The player does the actual handoff.</summary>
    internal static partial class Lending
    {
        private static readonly Identifier WelderTag = "weldingequipment".ToIdentifier();

        private sealed class WelderLoan
        {
            internal Character Bot, Owner;
            internal Gap Gap;
            internal Item Seen, Tool;
            internal double Until;
            internal bool Ready, Assigned, Returning;
            internal BoardJob Return;
            internal AIObjectiveDeliver Walk;
        }

        private static bool LoanEnabled => Settings.Enabled && Settings.AskPlayers && BoardJobs.Wave2 &&
            Config.IsAuthority && Config.Enabled && SafeToLend;

        private static bool Welder(Item i) => i != null && !i.Removed && i.Condition > 0 && i.HasTag(WelderTag) &&
            !i.OrderedToBeIgnored && !i.IsSalvageMissionItem && !HomeScope.NotOurs(i) && !ItemBans.Banned(i.Prefab) &&
            !Precious.IsPrecious(i) && i.GetComponent<Barotrauma.Items.Components.RepairTool>()?.StructureFixAmount > 0;

        private static bool StillLeaks(Gap gap) => gap != null && !gap.Removed && gap.Open > 0f && !WeldReach.Holds(gap) &&
            WorldState.IsCrewSub(gap.Submarine) && DamageControl.KnownBreaches.Contains(gap);

        private static bool CanWeld(Character bot, Gap gap) => Config.IsManagedBot(bot) && WorldState.IsAvailable(bot) &&
            WorldState.IsCrewSub(bot.Submarine) && !HomeScope.IsDweller(bot) && Dispatch.SealsLeaks(bot, true, false) &&
            TaskSpawner.LeakDenied(bot, gap) == null;

        private static bool NeedsWelder(WelderLoan w) => Mine.welder == w && LoanEnabled && GameClock.Now < w.Until &&
            StillLeaks(w.Gap) && CanWeld(w.Bot, w.Gap) && WeldReach.LeakTool(w.Bot) == null;

        /// <summary>An approval authorises a wait, never a pickup. A public appeal accepts the first direct volunteer.</summary>
        internal static bool DirectLoan(bool ready, bool sameBot, bool allowedOwner, bool exactTool, bool direct) =>
            ready && sameBot && allowedOwner && exactTool && direct;

        private static void WelderGiven(Character player, Character bot, Item item)
        {
            var w = Mine.welder;
            if (w == null || w.Tool != null || !DirectLoan(w.Ready, w.Bot == bot, w.Owner == null || w.Owner == player,
                w.Seen == null || w.Seen == item, item.ParentInventory == bot.Inventory) || !Welder(item) ||
                !Players.Present(player) || player.TeamID != bot.TeamID || !Awareness.SeesGear(bot, player) ||
                Ownership.PlayerToucher(item) != player || !Tidy.IsGiven(item, bot) || GameClock.Now >= w.Until) { return; }
            w.Tool = item;
            w.Owner = player;
            w.Until = GameClock.Now + 20;
            w.Assigned = WorkingOnLeak(w);
            w.Returning = !LoanEnabled || !StillLeaks(w.Gap) || !Precious.HasFuel(item);
            Journal.Note(Group, $"{bot.Name} 收到 {player.Name} 親手交付的焊槍 #{item.ID}，破洞 G{w.Gap.ID}");
        }

        /// <summary>Use known, inside-reachable breaches only. Public stock wins; no nested player inventory is queried.</summary>
        private static void SeekWelder(double now)
        {
            if (!LoanEnabled || now < Mine.nextWelderAsk || !ItemScan.Snapshot || DamageControl.KnownBreaches.Count == 0) { return; }
            Mine.nextWelderAsk = now + 5;
            var gap = DamageControl.KnownBreaches.FirstOrDefault(StillLeaks);
            if (gap == null || !Character.CharacterList.Any(c => Players.Able(c) && Sides.IsCrew(c) && WorldState.IsCrewSub(c.Submarine))) { return; }
            var assigned = Leases.Holder(Dispatch.SealKey(gap))?.Bot;
            var bot = assigned ?? Character.CharacterList.FirstOrDefault(c => CanWeld(c, gap) && Leases.Of(c)?.Class is not (WorkClass.Life or WorkClass.Ship));
            if (!CanWeld(bot, gap) || WeldReach.LeakTool(bot) != null) { return; }
            foreach (var i in ItemScan.Tagged(WelderTag))
            {
                if (i.GetRootInventoryOwner() is Character other)
                {
                    if (Config.IsManagedBot(other) && Dispatch.IsWelder(other) && Awareness.SeesGear(bot, other) &&
                        other.HeldItems.Contains(i) && Dispatch.WorkingWelder(i)) { return; }
                    continue;
                }
                if (Dispatch.WorkingWelder(i) && Loadout.MayFetch(i, bot, exchange: false) && TakeGate.Judge(i) == PlayerFirstVerdict.Free) { return; }
            }
            var player = Players.NearestAble(bot.WorldPosition, c => c.TeamID == bot.TeamID && Awareness.SeesGear(bot, c) && c.HeldItems.Any(Welder));
            var room = Awareness.RoomName(gap.linkedTo.OfType<Hull>().FirstOrDefault());
            var w = new WelderLoan { Bot = bot, Owner = player, Gap = gap, Seen = player?.HeldItems.FirstOrDefault(Welder), Until = now + Settings.Wait };
            Mine.welder = w;
            if (player == null || !CrewDecisions.CanShow(player))
            {
                w.Owner = null;
                w.Seen = null;
                w.Ready = Speech.Say(bot, Talk.Report, Topic.Teamwork, Lines.Get("loan.wanted",
                    "[room] 需要補漏。有人能把焊槍親手交給 [bot] 嗎？用完會送還。", ("room", room), ("bot", bot.DisplayName.ToString())), "cwpwelderloan", 60f);
                if (!w.Ready) { Mine.welder = null; return; }
            }
            else
            {
                bool Valid() => NeedsWelder(w) && Players.Able(player) && player.TeamID == bot.TeamID &&
                    Awareness.SeesGear(bot, player) && player.HeldItems.Contains(w.Seen) && Welder(w.Seen);
                if (CrewDecisions.Busy || !CrewDecisions.Ask("welderloan", bot,
                    lang => Lines.GetIn(lang, "loan.welder", "我看到你拿著焊槍，能借我補 [room] 的破洞嗎？同意後請親手交給我，用完我會送還。", ("room", room)),
                    Valid, choice =>
                    {
                        if (Mine.welder != w) { return; }
                        if (choice != 1 || !Valid()) { Mine.welder = null; return; }
                        w.Ready = true;
                        w.Until = GameClock.Now + Settings.Wait;
                        Speech.Tell(bot, player, Word.Other, Topic.Teamwork, Lines.Get("loan.hand", "請把那把焊槍親手交給我。"), "cwpwelderhand", 5f);
                    }, urgent: true, recipient: player)) { Mine.welder = null; return; }
            }
            Mine.nextWelderAsk = now + AskAgain;
        }

        internal static bool ReturnDue(bool needed, bool working, bool previouslyAssigned, bool graceExpired) =>
            !needed || (!working && (previouslyAssigned || graceExpired));

        private static bool WorkingOnLeak(WelderLoan w) => Leases.Holder(Dispatch.SealKey(w.Gap))?.Bot == w.Bot ||
            WeldReach.Fix((w.Bot.AIController as HumanAIController)?.ObjectiveManager)?.Leak == w.Gap;

        private static bool CanReturn(WelderLoan w) => Mine.welder == w && w.Returning && Config.IsManagedBot(w.Bot) &&
            Players.Able(w.Owner) && w.Bot.TeamID == w.Owner.TeamID && w.Owner.Submarine == w.Bot.Submarine &&
            WorldState.IsCrewSub(w.Owner.Submarine) && w.Owner.CurrentHull != null && WorldState.IsAvailable(w.Bot) &&
            ShipMode.Gate(ShipGate.Chores) && !w.Tool.Removed && w.Tool.GetRootInventoryOwner() == w.Bot &&
            Tidy.IsGiven(w.Tool, w.Bot) && !Tidy.IsOrdered(w.Tool, w.Bot) && Ownership.PlayerToucher(w.Tool) == w.Owner;

        private static void PublishWelder(double now)
        {
            var w = Mine.welder;
            if (w == null) { SeekWelder(now); return; }
            if (w.Tool == null)
            {
                if (!NeedsWelder(w)) { Mine.welder = null; }
                return;
            }
            var holder = w.Tool.Removed ? null : w.Tool.GetRootInventoryOwner();
            if (holder != w.Bot || !Config.IsManagedBot(w.Bot) || !Tidy.IsGiven(w.Tool, w.Bot) || Tidy.IsOrdered(w.Tool, w.Bot) ||
                Ownership.PlayerToucher(w.Tool) != w.Owner || w.Owner.Removed || w.Owner.IsDead)
            {
                bool placed = w.Walk?.Given == 1 && w.Walk.Where == DeliverWhere.Feet;
                if (placed) { Speech.Tell(w.Bot, w.Owner, Word.Other, Topic.Teamwork, Lines.Get("loan.back", "焊槍送回來了，放在你腳邊。"), "cwpwelderback", 5f); }
                Journal.Note(Group, $"焊槍 #{w.Tool.ID}：" + (placed ? "已當面放下" : holder == w.Owner ? "原主親收" : "交接中止"));
                Mine.welder = null;
                return;
            }
            if (!w.Returning)
            {
                bool working = WorkingOnLeak(w);
                w.Returning = ReturnDue(LoanEnabled && StillLeaks(w.Gap) && Precious.HasFuel(w.Tool), working, w.Assigned, now >= w.Until);
                w.Assigned |= working;
            }
            if (!CanReturn(w)) { return; }
            w.Return ??= new BoardJob
            {
                Group = Group,
                Wanted = () => CanReturn(w),
                Appraise = (bot, _) => bot == w.Bot && CanReturn(w) ? BoardJobs.ChoreAppraisal(bot, w.Owner.CurrentHull, 2f, WorkClass.Support) : Appraisal.Blocked("等借用人歸還"),
                ActFor = bot => ReturnWelder(w, bot)
            };
            // Regular lending keys occupy the lower 24 bits (borrower ID and kind).
            w.Return.Offer = BoardJobs.ChoreOffer((1 << 24) | w.Tool.ID, Source, $"歸還 {w.Owner.Name} 的焊槍", "Lending",
                Teamwork.SupplyPriority, WorkClass.Support, w.Owner.CurrentHull, pinnedTo: w.Bot.ID);
            BoardJobs.Publish(w.Return);
        }

        private static Actuation ReturnWelder(WelderLoan w, Character bot)
        {
            if (bot != w.Bot || !CanReturn(w) || bot.AIController is not HumanAIController ai) { return null; }
            var run = new AIObjectiveDeliver(bot, ai.ObjectiveManager, new[] { w.Tool }, w.Owner, null,
                Teamwork.SupplyPriority, _ => false) { ReturnAtFeet = i => i == w.Tool && CanReturn(w) };
            var trip = new TripInfo(GearKind.Carry, "歸還焊槍", Teamwork.SupplyPriority, Cond.Peace);
            var act = BoardJobs.Carry(bot, run, trip, _ => !run.Finished && !CanReturn(w) ? "暫停歸還" : null, (_, _) => run.Stop("歸還中斷"));
            if (act != null) { w.Walk = run; }
            return act;
        }
    }
}
