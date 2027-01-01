using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One witnessed repair per crew. Consent never takes the tool or the repair away from a player.</summary>
    internal static partial class Teamwork
    {
        private sealed class RepairVisit
        {
            internal Character Player, Engineer;
            internal Item Device;
            internal Repairable Part;
            internal float Condition;
            internal double Since, Seen, Until;
            internal bool Asked, Accepted;
            internal Func<bool> SamePlayer;
            internal string Key;
        }

        internal static bool RepairSkill(float player, float engineer, float gap) =>
            player < GoodEnough && engineer >= Math.Max(GoodEnough, player + gap);

        // Two full intervals with no net improvement. A break in observation starts a new sample.
        internal static bool RepairStalled(float before, float current, double seconds) =>
            seconds >= 2 * UpdateInterval && current <= before;

        internal static bool RepairReleased(bool approved, bool selected, bool working, bool occupied) =>
            approved && !selected && !working && !occupied;

        private static bool QuietRepair(Item item) =>
            Config.Enabled && Settings.Enabled && Settings.TakeOver && HelpOnBoard && !Speech.Policy.InCrisis &&
            ShipMode.Gate(ShipGate.Calm) && item != null && !item.Removed && !item.OrderedToBeIgnored && item.CurrentHull != null &&
            HomeScope.IsHome(item.Submarine) && !DamageControl.IsReactor(item) && !Dispatch.HasDeviceJob(item);

        private static bool FreeEngineer(Character bot, Item item, BoardLease own = null)
        {
            if (HelperUnfit(bot) != null || Dispatch.HasDuty(bot) || bot.SelectedItem != null || bot.SelectedSecondaryItem != null ||
                bot.SelectedCharacter != null || bot.SelectedBy != null || !item.IsInteractable(bot) ||
                RepairRules.Denied(bot, item, quiet: true) != null || Actuator.Repairing(item, bot)) { return false; }
            var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
            if (manager.CurrentObjective is not (null or AIObjectiveIdle) || manager.Objectives.Any(o => o is AIObjectiveRepairItem)) { return false; }
            Leases.AllInto(bot, Mine.repairHolds);
            foreach (var held in Mine.repairHolds) { if (held != own) { return false; } }
            return true;
        }

        private static bool Witness(Character bot, Character player, Item item, Repairable part)
        {
            if (bot.CurrentHull != item.CurrentHull || player.CurrentHull != item.CurrentHull || !bot.IsBot ||
                !Speech.IsJob(bot, "engineer") || bot.IsClimbing || !Speech.CanSpeak(bot) ||
                Vector2.DistanceSquared(bot.WorldPosition, player.WorldPosition) > 150f * 150f ||
                Distance(bot.WorldPosition, item.WorldPosition) > Settings.Range || !FreeEngineer(bot, item)) { return false; }
            return RepairSkill(part.DegreeOfSuccess(player), part.DegreeOfSuccess(bot), Settings.SkillGap) &&
                bot.CanSeeTarget(player) && bot.CanSeeTarget(item) && Speech.Hears(bot, player);
        }

        private static void ObserveRepair(Character player, Item item, Repairable part, double now)
        {
            var visit = Mine.playerRepair;
            if (visit != null && (visit.Asked || visit.Player != player || visit.Part != part)) { return; }
            if (!Players.Able(player) || !part.IsBelowRepairThreshold || part.DegreeOfSuccess(player) >= GoodEnough ||
                CrewDecisions.Busy || !QuietRepair(item) || !CrewDecisions.CanShow(player)) { return; }
            if (visit == null)
            {
                string key = $"playerrepair:{item.ID}";
                if (Busy(key, now) || Busy($"takeover:{item.ID}", now)) { return; }
                var engineer = Character.CharacterList.FirstOrDefault(c => Witness(c, player, item, part));
                if (engineer == null) { return; }
                var client = Compat.ClientOf(player);
                Mine.playerRepair = new RepairVisit
                {
                    Player = player, Engineer = engineer, Device = item, Part = part, Key = key,
                    Since = now, Seen = now, Condition = item.Condition,
                    SamePlayer = () => Players.Able(player) && Sides.IsCrew(player) &&
                        (client == null ? GameMain.NetworkMember == null && player == Character.Controlled : Compat.ClientOf(player) == client)
                };
                return;
            }
            if (!visit.SamePlayer() || !Witness(visit.Engineer, player, item, part) || item.Condition > visit.Condition)
            {
                Mine.playerRepair = null;
                return;
            }
            visit.Seen = now;
            if (!RepairStalled(visit.Condition, item.Condition, now - visit.Since)) { return; }
            bool Current() => Mine.playerRepair == visit && visit.SamePlayer() && QuietRepair(item) &&
                part.CurrentFixer == player && part.CurrentFixerAction == Repairable.FixActions.Repair &&
                part.IsBelowRepairThreshold && item.Condition <= visit.Condition && Witness(visit.Engineer, player, item, part);
            void Answer(byte choice)
            {
                if (Mine.playerRepair != visit) { return; }
                if (choice != 1 || !Current()) { Mine.playerRepair = null; return; }
                visit.Accepted = true;
                visit.Until = GameClock.Now + 20;
            }
            string Ask(string lang) => Lines.GetIn(lang, "repair.help.ask", "[item]還沒修好，我比較熟。要我接手嗎？同意後請先放開設備。",
                ("item", item.Name));
            visit.Asked = CrewDecisions.Ask(visit.Key, visit.Engineer, Ask, Current, Answer, recipient: player,
                interrupted: () => Answer(3));
            if (visit.Asked) { cooldown[visit.Key] = now + TakeOverCooldown; }
        }

        private static void ReviewRepair(double now)
        {
            var v = Mine.playerRepair;
            if (v == null) { return; }
            if (!v.Asked)
            {
                if (now - v.Seen > UpdateInterval + 1) { Mine.playerRepair = null; }
                return;
            }
            if (!v.Accepted) { return; }
            var item = v.Device;
            if (now >= v.Until || !ReadyForRepair(v) || !FreeEngineer(v.Engineer, item) ||
                item.Repairables.Any(r => r.CurrentFixer != null && r.CurrentFixer != v.Player) ||
                (PlayerWatch.AtItemNow(item) is Character other && other != v.Player))
            {
                Mine.playerRepair = null;
                return;
            }
            // A held panel and a paused trigger both count, including PlayerWatch's grace.
            if (!Released(v)) { return; }
            Mine.playerRepair = null;
            if (!OfferHelp(Kind.TakeOver, v.Key, v.Player, item, TakeOverPriority, TakeOverCooldown, item.Name, "玩家請託",
                bot => bot == v.Engineer && FreeEngineer(bot, item) && ReadyForRepair(v) && Released(v), now)) { return; }
            var need = helpNeeds[v.Key];
            need.Engineer = v.Engineer;
            var wanted = need.Job.Wanted;
            // Once the player returns or an emergency wins, do not reclaim this order on a later offer.
            need.Job.Wanted = () => v.Accepted && (v.Accepted = wanted() && ReadyForRepair(v, need.Started) &&
                Released(v) && (need.Started || GameClock.Now < v.Until));
            need.Job.Act = lease => lease.Bot == v.Engineer && !need.Started ? PlayerRepairAct(v, need) : null;
        }

        private static bool ReadyForRepair(RepairVisit v, bool running = false) =>
            v.SamePlayer() && QuietRepair(v.Device) && Config.IsManagedBot(v.Engineer) && !v.Engineer.IsIncapacitated &&
            !Dispatch.HasDuty(v.Engineer) && RepairRules.Denied(v.Engineer, v.Device, quiet: true) == null &&
            !Actuator.Repairing(v.Device, v.Engineer) && !Escort.HasActiveOrders((v.Engineer.AIController as HumanAIController)?.ObjectiveManager) &&
            (running || v.Part.IsBelowRepairThreshold);

        private static bool Released(RepairVisit v) =>
            RepairReleased(v.Accepted, PlayerWatch.AtItem(v.Device) != null, PlayerWatch.Repairing(v.Device) != null,
                v.Device.Repairables.Any(r => r.CurrentFixer != null && r.CurrentFixer != v.Engineer));

        private static Actuation PlayerRepairAct(RepairVisit v, HelpNeed need)
        {
            var bot = v.Engineer;
            var item = v.Device;
            var act = TakeOverActuation(bot, item);
            var make = act.Make;
            act.Make = (lease, manager) =>
            {
                if (need.Started || !need.Job.Wanted() || !FreeEngineer(bot, item, lease) ||
                    !RepairSkill(v.Part.DegreeOfSuccess(v.Player), v.Part.DegreeOfSuccess(bot), Settings.SkillGap) ||
                    AIObjectiveRepairItems.IsItemRepairedByAnother(bot, item)) { return null; }
                var objective = make(lease, manager);
                Start(Kind.TakeOver, need.Key, bot, v.Player, item, objective, item.Name, need.Hold, GameClock.Now, board: true);
                if (!manager.Objectives.Contains(objective)) { return null; }
                need.Started = true;
                Journal.Note(Journal.Board, $"{bot.Name} 接手 {v.Player.Name} 放開的 {item.Name}");
                return objective;
            };
            act.Measure = _ => item.ConditionPercentage;
            act.Abort = _ => ReadyForRepair(v, running: true) && Released(v) ? null : "維修條件改變或玩家回來";
            act.OnStop = (_, objective) =>
            {
                Actuator.LetGo(bot, item);
                if (!need.Started || !ReadyForRepair(v, running: true) || !Released(v) || !Speech.Hears(bot, v.Player)) { return; }
                string line = objective != null && objective.IsCompleted && !objective.Abandon && !v.Part.IsBelowRepairThreshold
                    ? Lines.Get("repair.help.done", "[item]已恢復。", ("item", item.Name))
                    : objective?.Abandon == true && v.Part.IsBelowRepairThreshold && !v.Part.HasRequiredItems(bot, addMessage: false)
                        ? Lines.Get("repair.help.missing", "我手邊缺工具或材料，[item]還沒修好。", ("item", item.Name)) : null;
                if (line != null) { Speech.Tell(bot, v.Player, Word.Other, Topic.Teamwork, line, need.Key); }
            };
            return act;
        }
    }
}
