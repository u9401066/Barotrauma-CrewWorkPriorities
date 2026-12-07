using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Tending each machine once a second: is it due, how urgent, which bot, which spare, and following the swap.</summary>
    internal static partial class HomePort
    {
        /// <summary>A swap not done in this long (s) is given up and tried again.</summary>
        private const double JobTimeout = 150.0;
        private const double FailCooldown = 5.0;
        /// <summary>When people's air is at stake, tried again this soon.</summary>
        private const double CriticalCooldown = 2.0;
        private const string BrokenNote = "壞了";
        /// <summary>The "can't" note when no bot is free (the air's radio line says so instead of "供氧跟不上").</summary>
        private const string NoHandNote = "沒有人有空去換";
        /// <summary>The bot busy with something more urgent this long (s): someone else goes; sooner when people's air is at stake.</summary>
        private const double PreemptLimit = 30.0, CriticalPreempt = 10.0;
        /// <summary>The longest wait after failed swaps in a row.</summary>
        private const double MaxCooldown = 60.0;
        /// <summary>A spare a bot couldn't get hold of is passed over this long.</summary>
        private const double BadSpareTime = 30.0;

        /// <summary>A swap under way.</summary>
        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveRefuel Objective;
            public double Started;
            /// <summary>When the swap was last what the bot was actually doing.</summary>
            public double LastCurrent;
        }

        private static readonly Dictionary<Item, Job> jobs = new Dictionary<Item, Job>();
        private static readonly Dictionary<Item, double> badSpares = new Dictionary<Item, double>();

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        /// <summary>Once a second for each machine: measure the burn, follow its swap, or start one when it is due.</summary>
        private static void Tend(Machine machine, double now)
        {
            if (machine.Item.Removed || machine.Container.Inventory == null)
            {
                machines.Remove(machine);
                jobs.Remove(machine.Item);
                return;
            }
            float level = FuelLevel(machine, out var worst);
            Measure(machine, Burning(machine), now);
            float left = SecondsLeft(level, machine.Rate);
            float threshold = Threshold(machine);
            bool critical = Critical(machine.Oxygen, peopleInside, airFailing, level, threshold, left, Settings.Lead);
            if (jobs.TryGetValue(machine.Item, out var job))
            {
                job.Objective.Critical = critical;
                job.Objective.Urgency = critical ? CriticalPriority : Settings.Priority;
                if (!job.Objective.Swapped) { Managed.SetPriority(job.Objective, job.Objective.Urgency); }
                Follow(machine, job, now);
                return;
            }
            if (machine.Item.Condition <= 0f)
            {
                // Broken: a broken dispenser ruins the tank put into it; repairing comes first.
                if (machine.Note != BrokenNote)
                {
                    machine.Note = BrokenNote;
                    Log($"{Label(machine.Item)} 壞了，修好之前不換", Color.Orange);
                }
                return;
            }
            if (now < machine.CooldownUntil) { return; }
            if (!Due(level, threshold, machine.Oxygen, airFailing, left, Settings.Lead))
            {
                machine.Note = null;
                return;
            }
            float priority = critical ? CriticalPriority : Settings.Priority;
            string state = level <= 0f ? (worst != null ? $"裡面是 {worst.Name}，不該放這裡" : "空了") :
                $"剩 {level:0}%{(float.IsPositiveInfinity(left) ? "" : $"（約 {left:0} 秒）")}";
            var bot = PickBot(machine, priority, critical);
            var spare = bot == null ? null : PickSpare(machine, bot, level, now);
            if (bot == null || spare == null)
            {
                bool none = bot != null || !AnySpare(machine, level, now);
                string why = none ? $"{(Docked() ? "哨站和船上" : "哨站")}都沒有能換的（{Threshold(machine) + SpareMargin:0}% 以上）" : NoHandNote;
                if (machine.Note != why)
                {
                    machine.Note = why;
                    Log($"{Label(machine.Item)} {state}，{why}{(critical ? "（維生，稍後再試）" : "（稍後再試）")}", Color.Orange);
                    if (critical) { SayNoSwap(machine, state, none); }
                }
                machine.CooldownUntil = now + (critical ? CriticalCooldown : FailCooldown);
                return;
            }
            Start(machine, bot, spare, critical, now,
                $"{state} → {bot.Name} 去換上 {spare.Name}（{spare.ConditionPercentage:0}%，{(spare.Submarine == outpost ? "哨站的" : "船上的")}）{(critical ? "｜維生，優先" : "")}");
        }

        /// <summary>
        /// A free hand: a managed bot that can walk to the machine (<see cref="MayGo"/>: at the outpost, or aboard while
        /// docked), not under a player's order, not wounded, fighting a fire, helping someone breathe, cutting itself free,
        /// rescuing outside or refuelling something else (a life-critical swap may take it off a swap that isn't:
        /// <see cref="Preempts"/>), and not busy with something that ranks as high; the best <see cref="BotScore"/>.
        /// </summary>
        private static Character PickBot(Machine machine, float priority, bool critical)
        {
            Character best = null;
            float bestScore = float.MinValue;
            var item = machine.Item;
            bool docked = Docked();
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !WorldState.IsAble(c) || c.CurrentHull == null || c.LockHands) { continue; }
                if (!MayGo(c.Submarine == outpost, WorldState.IsCrewSub(c.Submarine), docked)) { continue; }
                if (c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                if (Escort.HasActiveOrders(manager) || Casualty.IsWounded(c) || FireFighting.IsAssigned(c) || BuddyAid.IsHelping(c) ||
                    SelfRescue.IsBreaching(c) || OutsideRescue.IsRescuer(c) || ReactorFuel.IsRefueling(c)) { continue; }
                if (JobOf(c) is Job held && !Preempts(critical, held.Objective.Critical)) { continue; }
                if (!item.IsInteractable(c) || !item.HasAccess(c)) { continue; }
                var current = manager.CurrentObjective;
                if (current != null && current.Priority >= priority) { continue; }
                if (Managed.Active(manager, out var busy) != null && (busy.Kind == GearKind.Dive || Managed.PriorityFor(busy) >= priority)) { continue; }
                float score = BotScore(Vector2.Distance(c.WorldPosition, item.WorldPosition), c.Submarine == outpost, WorldState.IsCaregiver(c));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>The best spare for this machine by <see cref="SpareScore"/> that the bot may take.</summary>
        private static Item PickSpare(Machine machine, Character bot, float level, double now)
        {
            RefreshSpares(now);
            Item best = null;
            float bestScore = float.MinValue;
            bool docked = Docked();
            foreach (var spare in spares)
            {
                var item = spare.Item;
                if (!SpareInReach(spare.AtOutpost, docked) || !Usable(machine, item, level, now)) { continue; }
                if (!item.IsInteractable(bot) || Armory.IsLocked(item, bot)) { continue; }
                if (item.Container != null && !item.Container.HasAccess(bot)) { continue; }
                float score = SpareScore(spare.AtOutpost, item.ConditionPercentage, Vector2.Distance(item.WorldPosition, machine.Item.WorldPosition));
                if (score <= bestScore) { continue; }
                bestScore = score;
                best = item;
            }
            return best;
        }

        /// <summary>Still where it was listed, fits, worth it, and nobody is on the way with it.</summary>
        private static bool Usable(Machine machine, Item item, float level, double now)
        {
            if (item.Removed || item.GetRootInventoryOwner() is Character || !Fits(machine, item.Prefab)) { return false; }
            if (badSpares.TryGetValue(item, out double until) && now < until) { return false; }
            if (jobs.Values.Any(j => j.Objective.Spare == item)) { return false; }
            return SpareWorth(item.ConditionPercentage, level, Threshold(machine));
        }

        private static bool AnySpare(Machine machine, float level, double now)
        {
            RefreshSpares(now);
            bool docked = Docked();
            return spares.Any(s => SpareInReach(s.AtOutpost, docked) && Usable(machine, s.Item, level, now));
        }

        private static string Label(Item item) => $"{item.Name}（{Storage.HullName(item.CurrentHull)}）";

        private static void Start(Machine machine, Character bot, Item spare, bool critical, double now, string text)
        {
            var manager = ManagerOf(bot);
            // Taken off a swap that isn't life-critical (Preempts): that one is called off, its machine tended again.
            foreach (var held in jobs.Where(j => j.Value.Bot == bot).ToList()) { Release(held.Key, held.Value, "讓給維生的換氧氣"); }
            // One errand at a time: a lower one (restocking, tidying) waits.
            var current = Managed.Active(manager, out _);
            if (current != null)
            {
                manager.Objectives.Remove(current);
                TaskSpawner.Forget(bot, current);
            }
            var objective = new AIObjectiveRefuel(bot, manager, machine.Item, machine.Container, spare, i => Fits(machine, i.Prefab),
                critical ? CriticalPriority : Settings.Priority, Settings.Priority) { Critical = critical };
            // Not "fuel": the sub's damage control defers reactor rods for everyone but its power hand, never someone's air.
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Fill, $"哨站補燃料→{machine.Item.Name}", objective.Urgency, Cond.None));
            if (!manager.Objectives.Contains(objective)) { return; }
            jobs[machine.Item] = new Job { Bot = bot, Objective = objective, Started = now, LastCurrent = now };
            machine.Note = null;
            Log($"{Label(machine.Item)} {text}", critical ? Color.Orange : Color.LightBlue);
            string what = machine.Oxygen ? "氧氣瓶" : spare.Name;
            Speech.Say(bot, critical ? Talk.Alert : Talk.Chatter, Topic.Damage, $"哨站的{machine.Item.Name}快沒了，我去換{what}。", $"cwphomefuel{machine.Item.ID}", 120f, crew: true);
        }

        /// <summary>Every swap under way is called off (the sub left): the bots drop it, what they fetched is put away.</summary>
        private static void CancelJobs(string why)
        {
            foreach (var pair in jobs.ToList()) { Release(pair.Key, pair.Value, why); }
        }

        /// <summary>One swap called off without counting as a failure: the bot drops it and puts away what it fetched.</summary>
        private static void Release(Item machineItem, Job job, string why)
        {
            jobs.Remove(machineItem);
            ManagerOf(job.Bot)?.Objectives.Remove(job.Objective);
            var spare = job.Objective.Spare;
            if (!job.Objective.Swapped && spare != null && !spare.Removed && spare.GetRootInventoryOwner() == job.Bot && job.Bot.AIController is HumanAIController ai) { ai.StoreItem(spare); }
            Log($"{Label(machineItem)}：{job.Bot.Name} 不換了（{why}）", Color.LightGray);
        }

        /// <summary>The swap this bot is on (null: none).</summary>
        private static Job JobOf(Character c) => c == null ? null : jobs.Values.FirstOrDefault(j => j.Bot == c);

        /// <summary>The sub is docked to the outpost (its bots and spares can get there).</summary>
        private static bool Docked() => AtHome && Submarine.MainSub is Submarine main && outpost.IsConnectedTo(main);

        /// <summary>
        /// A life-critical swap nobody can be sent for: said once on the radio (per outpost, at most every two minutes), with
        /// the real reason: no spare, or every bot under an order or busy (then a player has to go or lift an order).
        /// </summary>
        private static void SayNoSwap(Machine machine, string state, bool noSpare)
        {
            string text = noSpare
                ? $"哨站的{machine.Item.Name}{state}，{(Docked() ? "哨站和船上" : "哨站")}都沒有能換的氧氣瓶了，大家回船上或戴面罩！"
                : Docked()
                    ? $"哨站的{machine.Item.Name}{state}，大家都有命令在身或在忙，沒有人能去換氧氣瓶！請派人去換，或解除命令。"
                    : $"哨站的{machine.Item.Name}{state}，船沒有停靠，哨站裡沒有人能去換氧氣瓶！請自己換或戴面罩。";
            Speech.Say(Speech.Anyone(c => c.Submarine == outpost), Talk.Alert, Topic.Damage, text, $"cwphomenoswap{outpost.ID}", 120f, crew: true);
        }

        private static void Follow(Machine machine, Job job, double now)
        {
            var manager = ManagerOf(job.Bot);
            var objective = job.Objective;
            // Swapped: taking the old one away is the bot's own chore now, and the machine is free for the next job.
            if (objective.Done || objective.Swapped)
            {
                jobs.Remove(machine.Item);
                Managed.SetPriority(objective, Settings.Priority);
                if (objective.Done) { manager?.Objectives.Remove(objective); }
                swapped++;
                machine.Fails = 0;
                machine.Note = null;
                Log($"{Label(machine.Item)}：{job.Bot.Name} {objective.Result}（花了 {now - job.Started:0} 秒）", Color.LightGreen);
                return;
            }
            if (manager?.CurrentObjective == objective) { job.LastCurrent = now; }
            string why = job.Bot.Removed || job.Bot.IsDead || !WorldState.IsAble(job.Bot) ? "無法行動"
                : !MayGo(job.Bot.Submarine == outpost, WorldState.IsCrewSub(job.Bot.Submarine), Docked()) ? "船已經離開，過不去"
                : objective.Failure != null ? objective.Failure
                : manager == null || !manager.Objectives.Contains(objective) ? "改做更急的事"
                : objective.Abandon ? "做不到"
                : now - job.LastCurrent > (objective.Critical ? CriticalPreempt : PreemptLimit) ? "一直在做更急的事，換人"
                : now - job.Started > JobTimeout ? $"超過 {JobTimeout:0} 秒" : null;
            if (why == null) { return; }
            jobs.Remove(machine.Item);
            manager?.Objectives.Remove(objective);
            failedSwaps++;
            // Failing again and again (no mask for an airless room, no way there) waits longer each time, up to a minute.
            machine.Fails++;
            double wait = Math.Min((objective.Critical ? CriticalCooldown : FailCooldown) * Math.Pow(2, machine.Fails - 1), MaxCooldown);
            machine.CooldownUntil = now + wait;
            var spare = objective.Spare;
            if (spare != null && !spare.IsOwnedBy(job.Bot)) { badSpares[spare] = now + BadSpareTime; }
            // The spare it had already fetched goes back into a cabinet.
            if (spare != null && !spare.Removed && spare.GetRootInventoryOwner() == job.Bot && job.Bot.AIController is HumanAIController ai) { ai.StoreItem(spare); }
            Log($"{Label(machine.Item)}：{job.Bot.Name} 沒換成（{why}）→ {wait:0} 秒後再看", Color.Orange);
        }
    }
}
