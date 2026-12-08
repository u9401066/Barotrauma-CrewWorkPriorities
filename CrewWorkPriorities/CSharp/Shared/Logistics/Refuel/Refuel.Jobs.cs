using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Tending each machine once a second: is it due, how urgent, which bot, which spare, and following the swap.</summary>
    internal static partial class Refuel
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

        /// <summary>The bot is on a swap at a machine of our station (the station gate counts it as one of the station's hands).</summary>
        internal static bool OnStationJob(Character c) =>
            c != null && jobs.Any(j => j.Value.Bot == c && HomeScope.PlaceOf(j.Key.Submarine) == HomePlace.Station);

        /// <summary>Once a second for each machine: follow its swap, or start one when it is due and looked after.</summary>
        private static void Tend(Machine machine, State state, double now)
        {
            if (machine.Item.Removed || machine.Container.Inventory == null)
            {
                machines.Remove(machine);
                jobs.Remove(machine.Item);
                return;
            }
            bool critical = state.Critical;
            if (jobs.TryGetValue(machine.Item, out var job))
            {
                job.Objective.Critical = critical;
                job.Objective.Urgency = critical ? CriticalPriority : Settings.Priority;
                if (!job.Objective.Swapped) { Managed.SetPriority(job.Objective, job.Objective.Urgency); }
                // An ordinary station swap the gate no longer allows (the sub needs hands, a recall, the sub's own came up):
                // put down the way the station's other ordinary work is.
                if (!critical && !job.Objective.Swapped && HomeScope.WhyNotAt(job.Bot, machine.Sub, HomeWork.Refuel, false) is string stop)
                {
                    Release(machine.Item, job, stop);
                    machine.CooldownUntil = now + FailCooldown;
                    return;
                }
                Follow(machine, job, now);
                return;
            }
            if (machine.Item.Condition <= 0f)
            {
                // Broken: a broken dispenser ruins the tank put into it; repairing comes first.
                if (state.Wanted && machine.Note != BrokenNote)
                {
                    machine.Note = BrokenNote;
                    Log(machine.Place, $"{Label(machine.Item)} 壞了，修好之前不換", Color.Orange);
                }
                return;
            }
            if (now < machine.CooldownUntil) { return; }
            if (!state.Wanted || !state.Due)
            {
                machine.Note = null;
                return;
            }
            float priority = critical ? CriticalPriority : Settings.Priority;
            var need = NeedOf(critical);
            float level = state.Level;
            string what = level <= 0f ? (state.Worst != null ? $"裡面是 {state.Worst.Name}，不該放這裡" : "空了") :
                $"剩 {level:0}%{(float.IsPositiveInfinity(state.Left) ? "" : $"（約 {state.Left:0} 秒）")}";
            var bot = PickBot(machine, priority, critical, out string gate);
            var spare = bot == null ? null : PickSpare(machine, bot, level, need, now);
            if (bot == null || spare == null)
            {
                bool none = bot != null || !AnySpare(machine, level, need, now);
                string why = none ? $"{SpareWhere(machine, need)}都沒有能換的（{Threshold(machine) + SpareMargin:0}% 以上）" : gate ?? NoHandNote;
                if (machine.Note != why)
                {
                    machine.Note = why;
                    Log(machine.Place, $"{Label(machine.Item)} {what}，{why}{(critical ? "（維生，稍後再試）" : "（稍後再試）")}", Color.Orange);
                    if (critical) { SayNoSwap(machine, what, none); }
                }
                machine.CooldownUntil = now + (critical ? CriticalCooldown : FailCooldown);
                return;
            }
            string whose = HomeScope.PlaceOf(spare.Submarine) == machine.Place ? $"{PlaceWord(machine.Place)}的" : $"{PlaceWord(HomeScope.PlaceOf(spare.Submarine))}的，維生借用";
            Start(machine, bot, spare, critical, now,
                $"{what} → {bot.Name} 去換上 {spare.Name}（{spare.ConditionPercentage:0}%，{whose}）{(critical ? "｜維生，優先" : "")}");
        }

        /// <summary>Where a spare could have come from, for the "none" line: the machine's place, and the other one when a life-critical swap may draw from it.</summary>
        private static string SpareWhere(Machine machine, DrawNeed need) =>
            need != DrawNeed.Normal && HomeScope.Station != null && HomeScope.Joined ? "哨站和船上" : PlaceWord(machine.Place);

        /// <summary>
        /// A free hand: a managed bot that can walk to the machine (<see cref="MayGo"/>), not under a player's order, not
        /// wounded, fighting a fire, helping someone breathe, cutting itself free, rescuing outside or refuelling something
        /// else (a life-critical swap may take it off a swap that isn't: <see cref="Preempts"/>), not busy with something
        /// that ranks as high, and let through by the station gate (<see cref="HomeScope.WhyNotAt"/>: in the station while it
        /// is home, an ordinary swap waits behind the sub); the best <see cref="HomeScope.BotScore"/>. <paramref name="gate"/>:
        /// the gate's reason when it held someone back.
        /// </summary>
        private static Character PickBot(Machine machine, float priority, bool critical, out string gate)
        {
            gate = null;
            Character best = null;
            float bestScore = float.MaxValue;
            var item = machine.Item;
            var sub = machine.Sub;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !WorldState.IsAble(c) || c.CurrentHull == null || c.LockHands) { continue; }
                if (!MayGo(HomeScope.Available(c), c.Submarine == sub, c.Submarine != null && sub != null && c.Submarine.IsConnectedTo(sub))) { continue; }
                if (c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                if (Escort.HasActiveOrders(manager) || Casualty.IsWounded(c) || FireFighting.IsAssigned(c) || BuddyAid.IsHelping(c) ||
                    SelfRescue.IsBreaching(c) || OutsideRescue.IsRescuer(c) || ReactorFuel.IsRefueling(c)) { continue; }
                if (JobOf(c) is Job held && !Preempts(critical, held.Objective.Critical)) { continue; }
                if (!item.IsInteractable(c) || !item.HasAccess(c)) { continue; }
                var current = manager.CurrentObjective;
                if (current != null && current.Priority >= priority) { continue; }
                if (Managed.Active(manager, out var busy) != null && (busy.Kind == GearKind.Dive || Managed.PriorityFor(busy) >= priority)) { continue; }
                if (HomeScope.WhyNotAt(c, sub, HomeWork.Refuel, critical, quiet: true) is string why)
                {
                    gate ??= $"{PlaceWord(machine.Place)}一般的換燃料先等：{why}";
                    continue;
                }
                // The spare is a specific item, fetched from either joined place: no carrier/fetch tier, distance and place only.
                float score = HomeScope.BotScore(Vector2.Distance(c.WorldPosition, item.WorldPosition), HomeScope.PlaceOf(c.Submarine) == machine.Place,
                    carriesNeeded: false, canFetchOnSide: true, WorldState.IsCaregiver(c));
                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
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
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Fill, $"{PlaceWord(machine.Place)}補燃料→{machine.Item.Name}", objective.Urgency, Cond.None));
            if (!manager.Objectives.Contains(objective)) { return; }
            jobs[machine.Item] = new Job { Bot = bot, Objective = objective, Started = now, LastCurrent = now };
            machine.Note = null;
            Log(machine.Place, $"{Label(machine.Item)} {text}", critical ? Color.Orange : Color.LightBlue);
            string what = machine.Oxygen ? "氧氣瓶" : spare.Name;
            Speech.Say(bot, critical ? Talk.Alert : Talk.Chatter, Topic.Damage, $"{PlaceWord(machine.Place)}的{machine.Item.Name}快沒了，我去換{what}。", $"cwphomefuel{machine.Item.ID}", 120f, crew: true);
        }

        /// <summary>One swap called off without counting as a failure: the bot drops it and puts away what it fetched.</summary>
        private static void Release(Item machineItem, Job job, string why)
        {
            jobs.Remove(machineItem);
            ManagerOf(job.Bot)?.Objectives.Remove(job.Objective);
            var spare = job.Objective.Spare;
            if (!job.Objective.Swapped && spare != null && !spare.Removed && spare.GetRootInventoryOwner() == job.Bot && job.Bot.AIController is HumanAIController ai) { ai.StoreItem(spare); }
            Log(HomeScope.PlaceOf(machineItem.Submarine), $"{Label(machineItem)}：{job.Bot.Name} 不換了（{why}）", Color.LightGray);
        }

        /// <summary>The swap this bot is on (null: none).</summary>
        private static Job JobOf(Character c) => c == null ? null : jobs.Values.FirstOrDefault(j => j.Bot == c);

        /// <summary>
        /// A life-critical swap nobody can be sent for: said once on the radio (per machine's sub, at most every two
        /// minutes), with the real reason: no spare, every bot under an order or busy (then a player has to go or lift an
        /// order), or the station undocked with nobody left there who can. Said by a bot that can speak for that place.
        /// </summary>
        private static void SayNoSwap(Machine machine, string state, bool noSpare)
        {
            var sub = machine.Sub;
            bool station = machine.Place == HomePlace.Station;
            string place = PlaceWord(machine.Place);
            string text = noSpare
                ? $"{place}的{machine.Item.Name}{state}，{SpareWhere(machine, DrawNeed.Critical)}都沒有能換的氧氣瓶了，{(station ? "大家回船上或戴面罩！" : "大家戴面罩！")}"
                : !station || HomeScope.Joined
                    ? $"{place}的{machine.Item.Name}{state}，大家都有命令在身或在忙，沒有人能去換氧氣瓶！請派人去換，或解除命令。"
                    : $"{place}的{machine.Item.Name}{state}，船沒有停靠，哨站裡沒有人能去換氧氣瓶！請自己換或戴面罩。";
            Speech.Say(Speech.Anyone(c => HomeScope.SpeaksFor(c, sub), HomeScope.Available), Talk.Alert, Topic.Damage, text, $"cwphomenoswap{sub?.ID}", 120f, crew: true);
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
                Log(machine.Place, $"{Label(machine.Item)}：{job.Bot.Name} {objective.Result}（花了 {now - job.Started:0} 秒）", Color.LightGreen);
                return;
            }
            if (manager?.CurrentObjective == objective) { job.LastCurrent = now; }
            var botSub = job.Bot.Submarine;
            string why = job.Bot.Removed || job.Bot.IsDead || !WorldState.IsAble(job.Bot) ? "無法行動"
                : !MayGo(HomeScope.Available(job.Bot), botSub == machine.Sub, botSub != null && machine.Sub != null && botSub.IsConnectedTo(machine.Sub)) ? "船已經離開，過不去"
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
            // The spare it had already fetched goes back into a cabinet of its own place.
            if (spare != null && !spare.Removed && spare.GetRootInventoryOwner() == job.Bot && job.Bot.AIController is HumanAIController ai) { ai.StoreItem(spare); }
            Log(machine.Place, $"{Label(machine.Item)}：{job.Bot.Name} 沒換成（{why}）→ {wait:0} 秒後再看", Color.Orange);
        }
    }
}
