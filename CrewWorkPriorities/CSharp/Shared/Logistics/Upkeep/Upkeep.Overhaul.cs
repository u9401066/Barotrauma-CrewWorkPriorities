using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 停靠整修 (the overhaul, 2.20.7). Vanilla repairs a device only below its repair threshold (80 % for most) and only
    /// once someone reported it; docked where nothing wears out that left junction boxes, pumps and the reactor at 80-88 %
    /// for two hours, and they came up as repairs within minutes of leaving. Docked and quiet (<see cref="DockedSafe"/>,
    /// <see cref="Busy"/>), a device of home below &lt;Upkeep overhaul&gt; in a room the crew has been in this stay is given
    /// to one idle skilled bot (the sub's first, the station's through its gate). 2.22.2 (K4, SPEC M5): through vanilla's own
    /// single repair, run by the actuator (<see cref="Actuator.Run"/>: <c>new AIObjectiveRepairItem(bot, item, mgr, 1,
    /// isPriority: true)</c>, ds 89132, which has no "nearly full" gate and repairs to full, 89246), labelled repairsystems,
    /// at &lt;Upkeep overhaulpriority&gt; (a little more while at it), the lowest band, so any real work comes first. The
    /// bot's repair loops are no longer told of the device (2.20.7's RepairRules.Overhaul and its patch are gone).
    /// </summary>
    internal static partial class Upkeep
    {
        /// <summary>No progress on it for this long (the walk there included, across the dock too): given up for now.</summary>
        private const double OverhaulStall = 75.0;
        /// <summary>One device takes at most this long.</summary>
        private const double OverhaulLimit = 240.0;
        /// <summary>A device given up on waits this long.</summary>
        private const double OverhaulSkip = 300.0;
        private const double OverhaulScan = 5.0;
        /// <summary>The repair counts as done here (vanilla stops at full condition).</summary>
        private const float OverhaulDone = 99.5f;

        private sealed class Job
        {
            public Item Item;
            public float From, Last;
            public double Started, LastProgress;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): put down like a stalled one.</summary>
            public bool Lapsed;
            /// <summary>2.22.2: the actuator's repair (vanilla's AIObjectiveRepairItem).</summary>
            public AIObjective Objective;
        }

        /// <summary>The overhaul's crew-list label (vanilla's repair order).</summary>
        private static readonly Identifier RepairLabel = "repairsystems".ToIdentifier();
        /// <summary>A little more while the bot is at it, so it doesn't drop the wrench for an equal chore (2.20.7's band).</summary>
        private const float AtItBonus = 2f;

        private static readonly Dictionary<Character, Job> overhauls = new Dictionary<Character, Job>();
        private static readonly Dictionary<Item, double> overhaulSkip = new Dictionary<Item, double>();
        private static double nextOverhaulScan;
        private static int overhauled, overhaulDropped;
        private static string lastOverhaul, overhaulPaused;

        private static void ResetOverhaul()
        {
            overhauls.Clear();
            overhaulSkip.Clear();
            seenRooms.Clear();
            wasDocked = false;
            nextOverhaulScan = 0;
            overhauled = overhaulDropped = 0;
            lastOverhaul = overhaulPaused = null;
        }

        /// <summary>This bot was given this device for an overhaul.</summary>
        internal static bool Overhauls(Character bot, Item item) => bot != null && item != null && overhauls.TryGetValue(bot, out var job) && job.Item == item;

        /// <summary>This bot is on an overhaul (the smoke check).</summary>
        internal static bool Overhauling(Character bot) => bot != null && overhauls.ContainsKey(bot);

        /// <summary>A device that is only an overhaul: no part of it below vanilla's repair threshold.</summary>
        internal static bool OnlyOverhaul(Item item) => item != null && !item.Repairables.Any(r => r.IsBelowRepairThreshold);

        /// <summary>The device may be overhauled at all: home's, a real device someone can repair, in a room.</summary>
        internal static bool OverhaulKind(Item item) =>
            item != null && !item.Removed && !WorldState.IsDecor(item) && item.Repairables.Any() && item.CurrentHull != null && HomeScope.IsHome(item.Submarine);

        /// <summary>Why this device isn't overhauled now (null: it is a target): <see cref="OverhaulWhyNot"/> on the device as it is.</summary>
        internal static string OverhaulWhyNotFor(Item item, double now)
        {
            bool skipped = overhaulSkip.TryGetValue(item, out double until) && now < until;
            // 2.22.1: a station dweller on its way to repair it (or at it) has it too (SPEC §8.2: their repairs are not contested).
            bool taken = overhauls.Values.Any(j => j.Item == item) || item.Repairables.Any(r => r.CurrentFixer != null) || HomeScope.ResidentRepairs(item);
            return OverhaulWhyNot(Settings.Enabled ? Settings.Overhaul : 0f, DockedSafe, Busy(), item.ConditionPercentage, item.Condition <= 0f,
                !OnlyOverhaul(item), Seen(item.CurrentHull), taken, skipped);
        }

        /// <summary>Why this bot doesn't take this overhaul (null: it may); <paramref name="skill"/>: vanilla's average success on it.</summary>
        internal static string OverhaulBotWhyNotFor(Character c, Item item, out float skill)
        {
            skill = 0f;
            if (c?.AIController is not HumanAIController ai) { return "不是 bot"; }
            var manager = ai.ObjectiveManager;
            skill = item.Repairables.Average(r => r.DegreeOfSuccess(c));
            // 2.21: the common part (managed, able, orders, fire team, helping, refuelling, busy above the overhaul) through the
            // roster; a device in our station is far work for a tethered bot. The rest of the old test below, unchanged.
            var o = manager.CurrentObjective;
            bool legacy = Config.IsManagedBot(c) && c.IsBot && WorldState.IsAble(c) && !Escort.HasActiveOrders(manager) && !FireFighting.IsAssigned(c) &&
                !BuddyAid.IsHelping(c) && !ReactorFuel.IsRefueling(c) && !(o != null && o is not AIObjectiveIdle && o.Priority >= Settings.OverhaulPriority);
            bool inStation = item.Submarine == HomeScope.Station;
            var need = FreeNeed.Legacy(Settings.OverhaulPriority, FreeClaims.FireTeam | FreeClaims.Buddy | FreeClaims.Refueling,
                inStation ? FreeFlags.Far : FreeFlags.None, inStation ? null : item.CurrentHull);
            if (!RosterSweep.Free(c, need, "Upkeep.PickOverhauler", legacy)) { return "有命令、在忙或走不開"; }
            bool ordered = manager.CurrentOrder != null || manager.ForcedOrder != null;
            float current = Casualty.IsWounded(c) || overhauls.ContainsKey(c) ? float.MaxValue : float.NegativeInfinity;
            if (Executor.Trips.Active(manager, out var info) != null) { current = System.Math.Max(current, Executor.Trips.PriorityFor(info)); }
            bool repairJob = RepairJobs(manager, item).Any();
            bool reachable = c.Submarine != null && item.Submarine != null && (c.Submarine == item.Submarine || c.Submarine.IsConnectedTo(item.Submarine));
            // Vanilla's own checks for this bot (it can interact with it, no fire or enemy in the room, allowed in that sub).
            string gate = !reachable ? "走不到那艘" : !Compat.ViableForRepair(item, c, ai, false, true) ? "原版不讓這個人修（不能操作、房間有火或敵人）"
                : item.Submarine == HomeScope.Station
                ? HomeScope.WhyNotAt(c, item.Submarine, HomeWork.Repair, false, quiet: true) is string why ? $"哨站：{why}" : null : null;
            return OverhaulBotWhyNot(true, HomeScope.Available(c), HomeScope.IsAtHome(c), ordered, current, Settings.OverhaulPriority, skill, repairJob, gate);
        }

        /// <summary>The bot's own (not ordered) repair jobs that take this device (vanilla's mechanical/electrical split).</summary>
        private static IEnumerable<AIObjectiveRepairItems> RepairJobs(AIObjectiveManager manager, Item item) =>
            manager.Objectives.OfType<AIObjectiveRepairItems>().Where(l => !manager.IsOrder(l) &&
                (l.RelevantSkill.IsEmpty || item.Repairables.Any(r => r.RequiredSkills.Any(s => s.Identifier == l.RelevantSkill))));

        /// <summary>Once a second: follow the overhauls under way, and give out new ones every few seconds.</summary>
        private static void StepOverhaul(double now)
        {
            string busy = Busy();
            if (Settings.Overhaul <= 0f || !DockedSafe || busy != null)
            {
                overhaulTargets = 0;
                StopOverhaul(Settings.Overhaul <= 0f ? "整修關閉" : !DockedSafe ? "沒有停靠" : busy);
                return;
            }
            overhaulPaused = null;
            foreach (var pair in overhauls.ToList()) { FollowOverhaul(pair.Key, pair.Value, now); }
            if (overhauls.Count >= Settings.OverhaulHands || now < nextOverhaulScan) { return; }
            nextOverhaulScan = now + OverhaulScan;
            var targets = Item.RepairableItems.Where(i => OverhaulKind(i) && OverhaulWhyNotFor(i, now) == null).ToList();
            // The backlog counts only what some bot of ours could ever take (skilled enough, a repair job for it, free to go
            // there): a device nobody qualifies for never keeps the crew from resting (2.22.1 review).
            overhaulTargets = targets.Count(AnyoneCapable);
            // The sub first (HomeScope's order), the most worn first; a station device only gets a bot none of the sub's could use
            // (a sub device nobody aboard can repair doesn't hold the station's for the whole stay).
            var pool = targets.OrderBy(i => HomeScope.Rank(false, HomeScope.PlaceOf(i.Submarine))).ThenBy(i => i.ConditionPercentage).ToList();
            foreach (var item in pool)
            {
                if (overhauls.Count >= Settings.OverhaulHands) { break; }
                var bot = PickOverhauler(item);
                if (bot != null) { Assign(bot, item, now); }
            }
            if (overhaulSkip.Count > 64) { foreach (var gone in overhaulSkip.Where(p => now >= p.Value || p.Key.Removed).Select(p => p.Key).ToList()) { overhaulSkip.Remove(gone); } }
        }

        /// <summary>
        /// Some managed bot could take this overhaul once free: a repair job in its profile that covers it, vanilla's success
        /// at <see cref="SkilledEnough"/> or better, and for a station device not tethered aboard (the sub watch, the warden).
        /// </summary>
        private static bool AnyoneCapable(Item item)
        {
            bool inStation = item.Submarine == HomeScope.Station;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || c.Removed || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                if (inStation && HomeScope.Tethered(c) != null) { continue; }
                if (!RepairJobs(ai.ObjectiveManager, item).Any()) { continue; }
                if (item.Repairables.Average(r => r.DegreeOfSuccess(c)) >= SkilledEnough) { return true; }
            }
            return false;
        }

        /// <summary>The best idle skilled bot for this device: the station gate passed, the most skilled and nearest, a caregiver last.</summary>
        private static Character PickOverhauler(Item item)
        {
            Character best = null;
            float bestScore = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || c.Removed || !Config.IsManagedBot(c)) { continue; }
                if (OverhaulBotWhyNotFor(c, item, out float skill) != null) { continue; }
                float score = HomeScope.BotScore(Vector2.Distance(c.WorldPosition, item.WorldPosition), HomeScope.PlaceOf(c.Submarine) == HomeScope.PlaceOf(item.Submarine),
                    carriesNeeded: false, canFetchOnSide: true, WorldState.IsCaregiver(c)) - skill * 2000f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>
        /// The device goes to the bot: vanilla's single repair of it, run by the actuator at the overhaul's band (an un-leased
        /// run, labelled repairsystems); the Errand lease of 2.21 stays (present while that repair is current).
        /// </summary>
        private static void Assign(Character bot, Item item, double now)
        {
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null) { return; }
            var job = new Job { Item = item, From = item.ConditionPercentage, Last = item.ConditionPercentage, Started = now, LastProgress = now };
            job.Objective = Actuator.Run(bot, OverhaulActuation(bot, item), () => Settings.OverhaulPriority + (AIObjectiveRepairItem.IsRepairing(bot, item) ? AtItBonus : 0f),
                "整修", $"整修 {item.Name}");
            if (job.Objective == null)
            {
                overhaulSkip[item] = now + OverhaulSkip;
                Log($"{bot.Name} 不能整修 {Label(item)}（原版的維修沒收下）→ {OverhaulSkip / 60:0} 分鐘後再看", Color.LightGray);
                return;
            }
            overhauls[bot] = job;
            Log($"{bot.Name} 去整修 {Label(item)} {item.ConditionPercentage:0}%（停靠中不會損耗，補到 100%）", Color.LightBlue);
            // 2.21: an Errand lease, present while the bot's repair of this device is current.
            RosterSweep.Claim(bot, ErrandSource.Overhaul, item.ID, $"整修@{item.Name}", "Upkeep", WorkClass.Upkeep, item.CurrentHull, null,
                held: () => overhauls.TryGetValue(bot, out var j) && j == job, lapse: () => job.Lapsed = true,
                working: () => manager.CurrentObjective == job.Objective);
        }

        /// <summary>
        /// The overhaul's actuation: vanilla's single repair (isPriority: no skill gate, to full), its cleanup the repair tool
        /// let go. No progress measure: the owner's own stall and time limits decide (<see cref="FollowOverhaul"/>).
        /// </summary>
        private static Actuation OverhaulActuation(Character bot, Item item) => new Actuation
        {
            Label = RepairLabel,
            Make = (_, manager) => new AIObjectiveRepairItem(bot, item, manager, 1f, isPriority: true),
            OnStop = (_, _) => Actuator.LetGo(bot, item),
        };

        /// <summary>An overhaul under way: done at full, or given up (the bot is gone, ordered, stalled, too long, the gate).</summary>
        private static void FollowOverhaul(Character bot, Job job, double now)
        {
            var item = job.Item;
            if (item.Removed)
            {
                overhauls.Remove(bot);
                return;
            }
            float cond = item.ConditionPercentage;
            if (item.IsFullCondition || cond >= OverhaulDone)
            {
                overhauls.Remove(bot);
                overhauled++;
                lastOverhaul = $"{item.Name}#{item.ID} {job.From:0}%→{cond:0}%";
                Log($"停靠整修 {item.Name}#{item.ID} {job.From:0}%→{cond:0}%（{bot.Name}，{now - job.Started:0} 秒，{Storage.HullName(item.CurrentHull)}）", Color.LightGreen);
                return;
            }
            if (cond > job.Last + 0.05f)
            {
                job.Last = cond;
                job.LastProgress = now;
            }
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            // Only the time limit lets a repair in hand finish (vanilla ranks one in hand at the top anyway).
            bool keepHands = false;
            string why;
            if (bot.Removed || bot.IsDead || !WorldState.IsAble(bot)) { why = "無法行動"; }
            else if (manager == null || manager.CurrentOrder != null || manager.ForcedOrder != null) { why = "接到命令"; }
            else if (!Actuator.Owns(job.Objective)) { why = "原版的維修結束了（放棄或被移除）"; }
            else if (now - job.LastProgress > OverhaulStall) { why = $"{OverhaulStall:0} 秒沒有進展（在做：{Executor.Trips.Describe(manager.CurrentObjective)}）"; }
            else if (job.Lapsed) { why = $"一直在做別的，租約逾時（在做：{Executor.Trips.Describe(manager.CurrentObjective)}）"; }
            else if (now - job.Started > OverhaulLimit)
            {
                why = $"超過 {OverhaulLimit:0} 秒";
                keepHands = true;
            }
            else if (!Dispatch.MayRepairAt(bot, item, quiet: true)) { why = "哨站的閘門不讓"; }
            else { return; }
            overhauls.Remove(bot);
            Release(job, stopHands: !keepHands, why);
            overhaulDropped++;
            overhaulSkip[item] = now + OverhaulSkip;
            Log($"{bot.Name} 整修 {Label(item)} 先放著（{why}，{job.From:0}%→{cond:0}%）→ {OverhaulSkip / 60:0} 分鐘後再看", Color.LightGray);
        }

        /// <summary>Every overhaul is called off (left port, a fight, damage control…): one line, then nothing until it may go on.</summary>
        private static void StopOverhaul(string why)
        {
            if (overhauls.Count > 0)
            {
                Log($"停靠整修暫停（{why}）：{string.Join("、", overhauls.Select(p => $"{p.Key.Name} → {Label(p.Value.Item)}"))}", Color.LightGray);
                var paused = overhauls.ToList();
                overhauls.Clear();
                foreach (var pair in paused) { Release(pair.Value, stopHands: true, why); }
            }
            overhaulPaused = why;
        }

        /// <summary>
        /// An overhaul given up or paused: its repair is stopped and taken out of the bot's list (Actuator.Cancel).
        /// <paramref name="stopHands"/> false leaves a repair in hand to finish (the actuator's watch ends it when it completes).
        /// </summary>
        private static void Release(Job job, bool stopHands, string why) => Actuator.Cancel(job.Objective, stopHands, why);

        /// <summary>
        /// The smoke check (2.22.2 meaning): an overhaul no longer goes through the bot's repair jobs, so a released one can't
        /// be left in them. Held: one of those jobs has the device now; Released: none keeps it while the bot isn't at it.
        /// </summary>
        internal static (bool Held, bool Released) ProbeRelease(Character bot, Item item)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || item == null) { return (false, true); }
            bool held = false;
            foreach (var loop in RepairJobs(manager, item))
            {
                if (loop.Objectives.ContainsKey(item) || loop.ReportedTargets.Contains(item)) { held = true; }
            }
            return (held, !held || !OnlyOverhaul(item) || bot.SelectedItem == item);
        }

        private static string Label(Item item) => $"{item.Name}#{item.ID}（{Storage.HullName(item.CurrentHull)}）";

        /// <summary>
        /// The smoke check: Given: vanilla's single repair would take the device from this bot (viable for it, nobody better
        /// at it, CWP's repair filter lets it); NotGiven: the bot's own repair jobs take the "nearly full" device without an
        /// overhaul (they must not); Jobs: how many repair jobs cover it.
        /// </summary>
        internal static (bool Given, bool NotGiven, int Jobs) ProbeOverhaul(Character bot, Item item)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || item == null) { return (false, false, 0); }
            var loops = RepairJobs(manager, item).ToList();
            bool notGiven = loops.Any(l => l.IsValidTarget(item));
            bool given = Compat.ViableForRepair(item, bot, (HumanAIController)bot.AIController, false, true) && !AIObjectiveRepairItems.IsItemRepairedByAnother(bot, item) &&
                RepairRules.Allowed(bot, item);
            return (given, notGiven, loops.Count);
        }

        /// <summary>cwp_status: the overhaul.</summary>
        private static string OverhaulSummary()
        {
            if (Settings.Overhaul <= 0f) { return "停靠整修：關閉"; }
            string state = overhaulPaused != null ? $"暫停（{overhaulPaused}）" : overhauls.Count == 0 ? "沒有在整修" :
                $"進行中：{string.Join("、", overhauls.Select(p => $"{p.Key.Name} → {p.Value.Item.Name} {p.Value.Item.ConditionPercentage:0}%"))}";
            return $"停靠整修（{Settings.Overhaul:0}% 以下補到 100%）：{state}｜完成 {overhauled} 件、放著 {overhaulDropped} 件{(lastOverhaul != null ? $"｜上一件 {lastOverhaul}" : "")}" +
                $"｜這次停靠看過 {seenRooms.Count} 間";
        }
    }
}
