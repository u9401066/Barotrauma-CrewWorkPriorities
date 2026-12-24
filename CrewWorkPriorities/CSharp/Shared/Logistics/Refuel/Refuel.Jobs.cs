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

        /// <summary>A swap under way (2.22.9, D-7.2: the record is its machine's BoardJob.State, <see cref="TripOf"/>).</summary>
        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveRefuel Objective;
            public double Started;
            /// <summary>When the swap was last what the bot was actually doing.</summary>
            public double LastCurrent;
            /// <summary>2.23.0 (K1): seconds the swap was what the bot was doing (the time limit counts these only), and when that was last looked at.</summary>
            public double Worked, LookedAt;
            /// <summary>2.22.7 (K4, jobswave2): the board lease it carries out (null: the 2.22.6 pick and its errand claim).</summary>
            public BoardLease Lease;
            /// <summary>2.26.2: a resident of the station does it (no lease; StationHands has the job).</summary>
            public bool Hand;
        }

        private static Dictionary<Item, double> badSpares => Mine.badSpares;

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        /// <summary>The bot is on a swap at a machine of our station (the station gate counts it as one of the station's hands).</summary>
        internal static bool OnStationJob(Character c)
        {
            if (c == null) { return false; }
            foreach (var machine in machines)
            {
                if (TripOf(machine)?.Bot == c && HomeScope.PlaceOf(machine.Item.Submarine) == HomePlace.Station) { return true; }
            }
            return false;
        }

        /// <summary>Once a second for each machine: follow its swap, or start one when it is due and looked after.</summary>
        private static void Tend(Machine machine, State state, double now)
        {
            machine.Offering = false;
            if (machine.Item.Removed || machine.Container.Inventory == null)
            {
                machines.Remove(machine);
                ClearTrip(machine);
                return;
            }
            bool critical = state.Critical;
            if (TripOf(machine) is Job job)
            {
                var o = job.Objective;
                o.Critical = critical;
                // A top-up that became due meanwhile is an ordinary swap now (2.20.7).
                if (state.Due) { o.Leaving = false; }
                o.Urgency = critical ? CriticalPriority : o.Leaving ? TopUpPriority : OrdinaryPriority(machine, now);
                if (!o.Swapped) { Executor.Trips.SetPriority(o, o.Urgency); }
                // A top-up no longer wanted (the recall's grace is over, a fight, the station left): put down.
                if (o.Leaving && !o.Swapped && !state.TopUp && !state.Due && o.Unneeded == null)
                {
                    Release(machine, job, HomeScope.Recall ? "要開船了，來不及補滿" : "現在不是補滿的時候");
                    machine.CooldownUntil = now + FailCooldown;
                    return;
                }
                // An ordinary station swap the gate no longer allows (the sub needs hands, a recall, the sub's own came up):
                // put down the way the station's other ordinary work is. A top-up on the recall is life-critical for the gate.
                if (!critical && !o.Swapped && o.Unneeded == null &&
                    HomeScope.WhyNotAt(job.Bot, machine.Sub, HomeWork.Refuel, (o.Leaving && HomeScope.Recall) || PowerDrawDue(machine, o.Leaving, now)) is string stop)
                {
                    Release(machine, job, stop);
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
            if (now < machine.CooldownUntil) { return; } // R20 instance: one machine's cooldown after a swap
            bool topUp = !state.Due && state.TopUp;
            if (!state.Wanted || (!state.Due && !topUp))
            {
                machine.Note = null;
                return;
            }
            float priority = critical ? CriticalPriority : topUp ? TopUpPriority : OrdinaryPriority(machine, now);
            var need = NeedOf(critical);
            float level = state.Level;
            string what = WhatsIn(machine, state);
            // 2.22.7 (K4, jobswave2): the board picks who goes; this only says the machine is due (Refuel.Board.cs).
            if (BoardOn)
            {
                Offer(machine, state, priority, topUp, what, now);
                return;
            }
            // 2.22.9 recheck 2 (r2a-2): the old pick only with jobswave2 itself off (board off or isolated: vanilla).
            if (!ChoreBoard.OldPick) { return; }
            var bot = PickBot(machine, priority, critical, topUp && HomeScope.Recall, out string gate);
            var spare = bot == null ? null : PickSpare(machine, bot, level, need, now, topUp);
            if (bot == null || spare == null)
            {
                bool none = bot != null || !AnySpare(machine, level, need, now, topUp);
                string why = none ? $"{SpareWhere(machine, need)}都沒有能換的（{WorthText(machine, level, topUp)}）" : gate ?? NoHandNote;
                if (machine.Note != why)
                {
                    machine.Note = why;
                    Log(machine.Place, $"{Label(machine.Item)} {what}{(topUp ? $"，離家前想補到 {Leave(machine):0}% 以上" : "")}，{why}{(critical ? "（維生，稍後再試）" : "（稍後再試）")}",
                        topUp ? Color.LightGray : Color.Orange);
                    if (critical) { SayNoSwap(machine, what, none); }
                }
                machine.CooldownUntil = now + (critical ? CriticalCooldown : FailCooldown);
                return;
            }
            string whose = HomeScope.PlaceOf(spare.Submarine) == machine.Place ? $"{PlaceWord(machine.Place)}的" : $"{PlaceWord(HomeScope.PlaceOf(spare.Submarine))}的，維生借用";
            Start(machine, bot, spare, critical, topUp, now,
                $"{what} → {bot.Name} 去換上 {spare.Name}（{spare.ConditionPercentage:0}%，{whose}）{(critical ? "｜維生，優先" : topUp ? $"｜離家前補滿（低於 {Leave(machine):0}%）" : "")}");
        }

        /// <summary>
        /// What is in the machine, in words: empty; the same kind used up (2.20.7: a 0 % tank of the right kind was called
        /// "不該放這裡"); something that doesn't belong; or how much is left and for how long.
        /// </summary>
        private static string WhatsIn(Machine machine, State state)
        {
            if (state.Level > 0f) { return $"剩 {state.Level:0}%{(float.IsPositiveInfinity(state.Left) ? "" : $"（約 {state.Left:0} 秒）")}"; }
            if (state.Worst == null) { return "空了"; }
            return Fits(machine, state.Worst.Prefab) ? $"裡面的 {state.Worst.Name} 用完了（0%）" : $"裡面是 {state.Worst.Name}，不該放這裡";
        }

        /// <summary>What a spare needs to be worth it here, for the "none" line.</summary>
        private static string WorthText(Machine machine, float level, bool topUp)
        {
            float atLeast = machine.Oxygen || Settings.FuelLead <= 0f
                ? Math.Max((topUp ? Leave(machine) : Threshold(machine)) + SpareMargin, level + SpareGain)
                : Math.Max(topUp ? Leave(machine) : FuelDueLevel(Settings.Fuel, machine.Rate, Settings.FuelLead), level) + SpareMargin;
            return $"{atLeast:0}% 以上";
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
        /// the gate's reason when it held someone back. <paramref name="lifeGate"/>: the gate treats it as life-critical (a
        /// top-up on the departure recall: only the bots still in the station).
        /// </summary>
        private static Character PickBot(Machine machine, float priority, bool critical, bool lifeGate, out string gate)
        {
            gate = null;
            Character best = null;
            float bestScore = float.MaxValue;
            var item = machine.Item;
            var sub = machine.Sub;
            bool far = machine.Place == HomePlace.Station;
            var need = new FreeNeed(WorkKind.Errand, critical ? WorkClass.Ship : WorkClass.Upkeep, priority, far ? null : item.CurrentHull, far ? FreeFlags.Far : FreeFlags.None, FreeClaims.FireTeam | FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Rescuer | FreeClaims.Refueling);
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                var current = manager.CurrentObjective;
                // 2.21: the common part through the roster (a machine of our station: far work for a tethered bot).
                if (!RosterSweep.Free(c, need, "Refuel.PickBot")) { continue; }
                if (c.CurrentHull == null || c.LockHands || Casualty.IsWounded(c)) { continue; }
                if (!MayGo(HomeScope.Available(c), c.Submarine == sub, c.Submarine != null && sub != null && c.Submarine.IsConnectedTo(sub))) { continue; }
                if (JobOf(c) is Job held && !Preempts(critical, held.Objective.Critical)) { continue; }
                if (!item.IsInteractable(c) || !item.HasAccess(c)) { continue; }
                if (Executor.Trips.Active(manager, out var busy) != null && (busy.Kind == GearKind.Dive || Executor.Trips.PriorityFor(busy) >= priority)) { continue; }
                if (HomeScope.WhyNotAt(c, sub, HomeWork.Refuel, critical || lifeGate || PowerDrawDue(machine, false, GameClock.Now), quiet: true) is string why)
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

        /// <summary>
        /// Starts the swap with <paramref name="bot"/> and <paramref name="spare"/>. <paramref name="lease"/>: the board's grant
        /// (2.22.7, jobswave2; the lease is the claim); null: the 2.22.6 pick, claimed as an errand.
        /// </summary>
        private static void Start(Machine machine, Character bot, Item spare, bool critical, bool topUp, double now, string text, BoardLease lease = null)
        {
            var manager = ManagerOf(bot);
            // Taken off a swap that isn't life-critical (Preempts): that one is called off, its machine tended again.
            foreach (var other in machines)
            {
                if (TripOf(other) is Job held && held.Bot == bot) { Release(other, held, "讓給維生的換氧氣"); }
            }
            // One errand at a time: a lower one (restocking, tidying) waits.
            var current = Executor.Trips.Active(manager, out _);
            if (current != null)
            {
                manager.Objectives.Remove(current);
                TaskSpawner.Forget(bot, current);
            }
            // Right before the swap the machine is asked again (2.20.7): a tank a player put in meanwhile isn't swapped out.
            var objective = new AIObjectiveRefuel(bot, manager, machine.Item, machine.Container, spare, i => Fits(machine, i.Prefab),
                critical ? CriticalPriority : topUp ? TopUpPriority : OrdinaryPriority(machine, now), Settings.Priority, s => NotNeeded(machine, s, topUp))
            { Critical = critical, Leaving = topUp, Reown = FuelDrawn(machine, spare) ? machine.Place : null };
            // Not "fuel": the sub's damage control defers reactor rods for everyone but its power hand, never someone's air.
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Fill, $"{PlaceWord(machine.Place)}{(topUp ? "補滿" : "補燃料")}→{machine.Item.Name}", objective.Urgency, Cond.None));
            if (!manager.Objectives.Contains(objective)) { return; }
            var job = new Job { Bot = bot, Objective = objective, Started = now, LastCurrent = now, LookedAt = now, Lease = lease };
            SetTrip(machine, job);
            // 2.21: an Errand lease, present by the swap's own test (at it, or pulled away less than its preempt limit).
            // 2.22.7: only off the board (jobswave2=false); a board grant is its own lease.
            if (lease == null)
            {
                // R36 kept jobswave2 2.22.10
                RosterSweep.Claim(bot, ErrandSource.Refuel, machine.Item.ID, $"{(topUp ? "補滿" : "補燃料")}@{machine.Item.Name}", "Refuel", critical ? WorkClass.Ship : WorkClass.Upkeep,
                machine.Item.CurrentHull, objective, held: () => TripOf(machine) == job, lapse: () => job.LastCurrent = double.NegativeInfinity,
                working: () => Executor.Alive(ManagerOf(bot), objective) && (ManagerOf(bot)?.CurrentObjective == objective ||
                    GameClock.Now - job.LastCurrent <= (objective.Critical ? CriticalPreempt : PreemptLimit)));
            }
            machine.Note = null;
            Log(machine.Place, $"{Label(machine.Item)} {text}", critical ? Color.Orange : Color.LightBlue);
            string what = machine.Oxygen ? "氧氣瓶" : spare.Name;
            Speech.Say(bot, critical ? Talk.Alert : Talk.Chatter, Topic.Damage,
                topUp ? $"{PlaceWord(machine.Place)}的{machine.Item.Name}我先換滿，離開後才撐得到下次回來。" : $"{PlaceWord(machine.Place)}的{machine.Item.Name}快沒了，我去換{what}。",
                $"cwphomefuel{machine.Item.ID}", 120f, crew: true);
        }

        /// <summary>One swap called off without counting as a failure: the bot drops it and puts away what it fetched.</summary>
        private static void Release(Machine machine, Job job, string why)
        {
            var machineItem = machine.Item;
            ClearTrip(machine);
            // 2.22.7: a board grant is let go too (Released: the holder's no fault); out of the job's state first, so its Ended finds nothing.
            if (job.Lease != null && job.Lease.Live) { Leases.Release(job.Lease, LeaseEnd.Released, why); }
            ManagerOf(job.Bot)?.Objectives.Remove(job.Objective);
            var spare = job.Objective.Spare;
            if (!job.Objective.Swapped && spare != null && !spare.Removed && spare.GetRootInventoryOwner() == job.Bot && job.Bot.AIController is HumanAIController ai) { ai.StoreItem(spare); }
            Log(HomeScope.PlaceOf(machineItem.Submarine), $"{Label(machineItem)}：{job.Bot.Name} 不換了（{why}）", Color.LightGray);
        }

        /// <summary>The swap this bot is on (null: none).</summary>
        private static Job JobOf(Character c)
        {
            if (c == null) { return null; }
            foreach (var machine in machines)
            {
                if (TripOf(machine) is Job job && job.Bot == c) { return job; }
            }
            return null;
        }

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
            Speech.Say(station ? Speech.ForStation(c => HomeScope.SpeaksFor(c, sub), HomeScope.Available) : Speech.Anyone(c => HomeScope.SpeaksFor(c, sub), HomeScope.Available), Talk.Alert, Topic.Damage, text, $"cwphomenoswap{sub?.ID}", 120f, crew: true);
        }

        private static void Follow(Machine machine, Job job, double now)
        {
            var manager = ManagerOf(job.Bot);
            var objective = job.Objective;
            // At the machine it no longer wanted the spare (a player put a full one in): no swap, no failure.
            if (objective.Unneeded != null)
            {
                Release(machine, job, objective.Unneeded);
                machine.Fails = 0;
                machine.CooldownUntil = now + FailCooldown;
                return;
            }
            // Swapped: taking the old one away is the bot's own chore now, and the machine is free for the next job.
            if (objective.Done || objective.Swapped)
            {
                ClearTrip(machine);
                SwappedOnBoard(machine, job);
                Executor.Trips.SetPriority(objective, Settings.Priority);
                if (objective.Done) { manager?.Objectives.Remove(objective); }
                swapped++;
                if (objective.Leaving) { toppedUp++; }
                // 2.22.1 (stationstock): a station machine's swap is this stay's measured use of its spares.
                if (machine.Place == HomePlace.Station) { CountStationSwap(machine.Oxygen); }
                machine.Fails = 0;
                machine.Note = null;
                Log(machine.Place, $"{Label(machine.Item)}：{job.Bot.Name} {objective.Result}（花了 {now - job.Started:0} 秒）", Color.LightGreen);
                return;
            }
            // 2.23.0 (K1, play 12-21): a parked lease keeps its own clock (the board resumes or ends it); otherwise only the
            // seconds the bot really worked at the swap count against the time limit.
            if (job.Lease != null && job.Lease.State == LeaseState.Parked) { job.LastCurrent = now; }
            else if (manager?.CurrentObjective == objective)
            {
                job.Worked += Math.Min(now - job.LookedAt, 2.0 * UpdateInterval);
                job.LastCurrent = now;
            }
            job.LookedAt = now;
            // 2.26.2: a resident takes it up within a second or two; whether he can go on is StationHands' question.
            if (job.Hand && now - job.Started < HandStarts && !manager.Objectives.Contains(objective)) { return; }
            var botSub = job.Bot.Submarine;
            string why = job.Bot.Removed || job.Bot.IsDead || (job.Hand ? !StationHands.Has(job.Bot) : !WorldState.IsAble(job.Bot)) ? "無法行動"
                : !job.Hand && !MayGo(HomeScope.Available(job.Bot), botSub == machine.Sub, botSub != null && machine.Sub != null && botSub.IsConnectedTo(machine.Sub)) ? "船已經離開，過不去"
                : objective.Failure != null ? objective.Failure
                : manager == null || !manager.Objectives.Contains(objective) ? "改做更急的事"
                : objective.Abandon ? "做不到"
                : job.Lease == null && now - job.LastCurrent > (objective.Critical ? CriticalPreempt : PreemptLimit) ? "一直在做更急的事，換人"
                : job.Worked > JobTimeout ? $"做了 {JobTimeout:0} 秒還沒換好" : null;
            if (why == null)
            {
                if (now - job.LastCurrent > (objective.Critical ? CriticalPreempt : PreemptLimit)) { HandOn(machine, job, now); }
                return;
            }
            // A top-up is an idle bot's chore: taken off it by real work is no failure, it is offered again later.
            if (objective.Leaving && objective.Failure == null && !objective.Abandon && why != "無法行動")
            {
                Release(machine, job, why);
                machine.CooldownUntil = now + PreemptLimit;
                return;
            }
            Failed(machine, job, why, now);
        }

        /// <summary>
        /// A swap that failed (its own failure, no way there, too long; 2.22.7: or its board lease ended by the holder's fault):
        /// counted, the machine waits longer each time (up to a minute), a spare it couldn't get is passed over, and the
        /// spare it already fetched goes back into a cabinet of its own place.
        /// </summary>
        private static void Failed(Machine machine, Job job, string why, double now)
        {
            var manager = ManagerOf(job.Bot);
            var objective = job.Objective;
            ClearTrip(machine);
            // 2.22.7: a board grant is let go (out of the job's state first, so its Ended finds nothing); the machine's wait below is the back-off.
            if (job.Lease != null && job.Lease.Live) { Leases.Release(job.Lease, LeaseEnd.Released, why); }
            manager?.Objectives.Remove(objective);
            failedSwaps++;
            // Failing again and again (no mask for an airless room, no way there) waits longer each time, up to a minute.
            machine.Fails++;
            double wait = Math.Min((objective.Critical ? CriticalCooldown : FailCooldown) * Math.Pow(2, machine.Fails - 1), MaxCooldown);
            machine.CooldownUntil = now + wait;
            var spare = objective.Spare;
            if (spare != null && !spare.IsOwnedBy(job.Bot))
            {
                // 2.22.8 (K3, W5): with the wave-2 jobs the failure memory keeps this bot off the spare (the same 30 s).
                if (BoardOn) { FailMemory.Note(job.Bot, SpareKey(spare), EndCause.BadSpare, now, $"拿不到 {spare.Name}", (float)BadSpareTime); }
                else { badSpares[spare] = now + BadSpareTime; }
            }
            // The spare it had already fetched goes back into a cabinet of its own place.
            if (spare != null && !spare.Removed && spare.GetRootInventoryOwner() == job.Bot && job.Bot.AIController is HumanAIController ai) { ai.StoreItem(spare); }
            Log(machine.Place, $"{Label(machine.Item)}：{job.Bot.Name} 沒換成（{why}）→ {wait:0} 秒後再看", Color.Orange);
        }
    }
}
