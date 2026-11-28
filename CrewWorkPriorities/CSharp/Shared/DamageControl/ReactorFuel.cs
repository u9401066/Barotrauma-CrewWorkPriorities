using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 燃料預補 (refuel ahead). Vanilla only loads a fuel rod while a bot sits at the reactor, and then only when the rods
    /// are about to run dry; under automatic control nobody sits there, so the rod burns to zero, the sub goes dark
    /// (engines, pumps, steering) and drifts into the rocks. In one session that happened twice in eleven minutes: 4 and
    /// then 14 hull breaches. Here the fuel left in every fuelled reactor of our sub is watched with its burn rate; when
    /// it drops under <see cref="Settings.Low"/> % of a rod, or would run out within <see cref="Settings.Lead"/> seconds,
    /// one free bot (the reactor's designated hand first, then whoever has the skill and is close) brings a fresh rod
    /// from the cabinets and loads it (the spent one is taken out and stored). No spare rod aboard: the crew is told
    /// in time, while there are still minutes left.
    /// </summary>
    internal static class ReactorFuel
    {
        /// <summary>&lt;ReactorFuel&gt;: load a new fuel rod before the reactor runs dry.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Fuel left (percent of one rod, all rods together) at which a new rod is brought.</summary>
            public static float Low = 20f;
            /// <summary>Or when, at the current burn rate, the fuel would run out within this many seconds.</summary>
            public static float Lead = 150f;
            /// <summary>A rod with at least this much left counts as fresh (inside: no new one needed; aboard: one to bring).</summary>
            public static float Fresh = 50f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Low = r.Float("low", 20f, 1f, 90f);
                Lead = r.Float("lead", 150f, 0f, 1200f);
                Fresh = r.Float("fresh", 50f, 10f, 100f);
            }
        }

        private static readonly Identifier FuelTag = "reactorfuel".ToIdentifier();
        private static readonly Identifier MechanicalSkill = "mechanical".ToIdentifier();
        private const double UpdateInterval = 3.0;
        /// <summary>The burn rate is measured over at least this long.</summary>
        private const double SampleTime = 20.0;
        private const double JobTimeout = 150.0;
        private const double FailCooldown = 30.0;
        /// <summary>Percent of a rod per second no reactor burns (a full rod lasts ten minutes or more): a rod was taken out.</summary>
        private const float MaxRate = 1f;

        private sealed class Watch
        {
            public double SampleAt = double.NaN;
            public float SampleFuel;
            /// <summary>Percent of a rod per second (0 = not measured yet).</summary>
            public float Rate;
            public bool Warned;
            public double CooldownUntil;
        }

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveContainItem Objective;
            public double Started;
            public float FuelAtStart;
        }

        private static readonly Dictionary<Item, Watch> watches = new Dictionary<Item, Watch>();
        private static readonly Dictionary<Item, Job> jobs = new Dictionary<Item, Job>();
        private static double nextUpdate;

        /// <summary>Above the battle stations and the ammo runs (a blackout stops the turrets too), below suiting up in a flood.</summary>
        internal static float Priority => Math.Min(Config.TopPriority + 0.4f, AIObjectiveManager.LowestOrderPriority - 0.2f);

        public static void Reset()
        {
            watches.Clear();
            jobs.Clear();
            nextUpdate = 0;
        }

        /// <summary>The bot is on its way with a fuel rod.</summary>
        internal static bool IsRefueling(Character c) => c != null && jobs.Values.Any(j => j.Bot == c);

        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return; }
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || WorldState.IsDecor(item)) { continue; }
                if (item.GetComponent<Reactor>() is not Reactor reactor || item.GetComponent<ItemContainer>() is not ItemContainer container) { continue; }
                Check(mainSub, item, reactor, container, now);
            }
            foreach (var gone in watches.Keys.Where(i => i.Removed).ToList()) { watches.Remove(gone); }
        }

        private static float FuelIn(ItemContainer container) =>
            container.Inventory.AllItems.Where(i => i.HasTag(FuelTag)).Sum(i => i.ConditionPercentage);

        private static void Check(Submarine mainSub, Item item, Reactor reactor, ItemContainer container, double now)
        {
            float fuel = FuelIn(container);
            if (!watches.TryGetValue(item, out var watch)) { watches[item] = watch = new Watch(); }
            // A spare reactor nobody fuelled or switched on isn't ours to run.
            if (!reactor.PowerOn && fuel <= 0f) { return; }
            Measure(watch, fuel, now);
            if (jobs.TryGetValue(item, out var job))
            {
                Follow(item, job, container, now);
                return;
            }
            if (item.Condition <= 0f || now < watch.CooldownUntil) { return; }
            // A fresh rod already inside: nothing to do (the old one burns out next to it).
            if (container.Inventory.AllItems.Any(i => i.HasTag(FuelTag) && i.ConditionPercentage >= Settings.Fresh)) { return; }
            float eta = watch.Rate > 0f ? fuel / watch.Rate : float.PositiveInfinity;
            bool low = fuel <= Settings.Low || eta <= Settings.Lead;
            if (!low)
            {
                watch.Warned = false;
                return;
            }
            string left = $"燃料剩 {fuel:0}%" + (float.IsInfinity(eta) ? "" : $"（每分鐘 -{watch.Rate * 60f:0.#}%，約 {Math.Max(eta, 0f) / 60f:0.#} 分鐘用完）");
            int spare = Spare();
            if (spare == 0)
            {
                if (!watch.Warned)
                {
                    watch.Warned = true;
                    Log($"[CWP 燃料] {Label(item)} {left}，船上沒有備用的燃料棒（≥ {Settings.Fresh:0}%）→ 燒完就會停電，請補貨或改用電池", Color.Orange);
                    var speaker = Speech.Anyone(c => c.Info?.Job?.Prefab?.Identifier == "engineer");
                    if (speaker != null)
                    {
                        Speech.Say(speaker, Talk.Help, Topic.Damage, $"{item.Name}{left}，船上沒有備用燃料棒了！", $"cwpnofuel{item.ID}", 300f, crew: true);
                    }
                }
                return;
            }
            var bot = PickBot(mainSub, item, reactor);
            if (bot == null)
            {
                if (!watch.Warned)
                {
                    watch.Warned = true;
                    Log($"[CWP 燃料] {Label(item)} {left}，船上備用 {spare} 根，但沒人有空去裝（稍後再試）", Color.Orange);
                }
                watch.CooldownUntil = now + 10.0;
                return;
            }
            Start(item, container, bot, fuel, left, spare, now);
        }

        private static void Measure(Watch watch, float fuel, double now)
        {
            bool loaded = !double.IsNaN(watch.SampleAt) && fuel > watch.SampleFuel + 0.5f;
            if (double.IsNaN(watch.SampleAt) || loaded)
            {
                // First look, or a rod was loaded: start over (the burn rate itself carries on).
                watch.SampleAt = now;
                watch.SampleFuel = fuel;
                return;
            }
            double dt = now - watch.SampleAt;
            if (dt < SampleTime) { return; }
            float rate = (float)((watch.SampleFuel - fuel) / dt);
            // A rod taken out (or its fuel changed by hand) isn't burning: start over without counting it.
            if (rate >= 0f && rate <= MaxRate) { watch.Rate = watch.Rate <= 0f ? rate : 0.5f * watch.Rate + 0.5f * rate; }
            watch.SampleAt = now;
            watch.SampleFuel = fuel;
        }

        /// <summary>Fresh rods aboard outside the reactors that a bot could take.</summary>
        private static int Spare() =>
            Item.ItemList.Count(i => !i.Removed && !i.Illegitimate && i.HasTag(FuelTag) && i.ConditionPercentage >= Settings.Fresh &&
                WorldState.IsCrewSub(i.Submarine) && i.Container?.GetComponent<Reactor>() == null &&
                !(i.GetRootInventoryOwner() is Character holder && !holder.IsOnPlayerTeam));

        private static void Start(Item item, ItemContainer container, Character bot, float fuel, string left, int spare, double now)
        {
            var manager = ManagerOf(bot);
            // The game keeps one contain task per bot: a lower one (restocking) waits.
            var current = Managed.Active(manager, out _);
            if (current != null)
            {
                manager.Objectives.Remove(current);
                TaskSpawner.Forget(bot, current);
            }
            float fresh = Settings.Fresh;
            bool full = container.Inventory.AllItems.Count() >= container.Capacity;
            var objective = new AIObjectiveContainItem(bot, FuelTag, container, manager)
            {
                ItemCount = 1,
                ConditionLevel = fresh,
                Equip = true,
                RemoveEmpty = true,
                StoreRemovedItems = true,
                // All slots taken by worn rods: one of them makes room.
                RemoveExistingWhenNecessary = full,
                RemoveExistingPredicate = i => i.HasTag(FuelTag) && i.ConditionPercentage < fresh,
                RemoveMax = 1
            };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Fuel, $"燃料棒→{item.Name}", Priority, Cond.None));
            if (!manager.Objectives.Contains(objective)) { return; }
            jobs[item] = new Job { Bot = bot, Objective = objective, Started = now, FuelAtStart = fuel };
            Log($"[CWP 燃料] {Label(item)} {left} → {bot.Name} 去裝新的燃料棒（船上備用 {spare} 根）", Color.LightBlue);
            Speech.Say(bot, Talk.Report, Topic.Damage, $"{item.Name}燃料快沒了，我去裝新的燃料棒！", $"cwpfuel{item.ID}", 60f, fresh: true);
        }

        private static void Follow(Item item, Job job, ItemContainer container, double now)
        {
            var manager = ManagerOf(job.Bot);
            bool fresh = container.Inventory.AllItems.Any(i => i.HasTag(FuelTag) && i.ConditionPercentage >= Settings.Fresh);
            if (fresh || job.Objective.IsCompleted)
            {
                jobs.Remove(item);
                if (manager != null && manager.Objectives.Contains(job.Objective)) { manager.Objectives.Remove(job.Objective); }
                Log($"[CWP 燃料] {job.Bot.Name} 已把新的燃料棒裝進 {Label(item)}（燃料 {job.FuelAtStart:0}% → {FuelIn(container):0}%，花了 {now - job.Started:0} 秒）", Color.LightGreen);
                return;
            }
            string why = job.Bot.Removed || job.Bot.IsDead || !WorldState.IsAvailable(job.Bot) ? "無法行動"
                : manager == null || !manager.Objectives.Contains(job.Objective) ? "改做更急的事"
                : job.Objective.Abandon ? "找不到燃料棒或到不了反應爐"
                : now - job.Started > JobTimeout ? $"超過 {JobTimeout:0} 秒還沒裝好" : null;
            if (why == null) { return; }
            jobs.Remove(item);
            if (manager != null && manager.Objectives.Contains(job.Objective)) { manager.Objectives.Remove(job.Objective); }
            if (watches.TryGetValue(item, out var watch)) { watch.CooldownUntil = now + FailCooldown; }
            Log($"[CWP 燃料] {job.Bot.Name} 沒裝好燃料棒（{why}）→ {FailCooldown:0} 秒後換人再試", Color.Orange);
        }

        /// <summary>
        /// A free hand: the reactor's designated hand, else an engineer, else whoever is close and not busy with
        /// something ranked above the refuel (fire, the downed, suiting up), not at a battle station or the ammo run.
        /// </summary>
        private static Character PickBot(Submarine mainSub, Item item, Reactor reactor)
        {
            Character best = null;
            float bestScore = float.MinValue;
            var hand = DamageControl.ReactorHand(item);
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsInside(c, mainSub)) { continue; }
                if (c.AIController is not HumanAIController ai || c.LockHands) { continue; }
                var manager = ai.ObjectiveManager;
                if (Escort.HasActiveOrders(manager) || Casualty.IsWounded(c) || FireFighting.IsAssigned(c) || BuddyAid.IsHelping(c) ||
                    SelfRescue.IsBreaching(c) || OutsideRescue.IsRescuer(c)) { continue; }
                if (!item.IsInteractable(c)) { continue; }
                var current = manager.CurrentObjective;
                if (current != null && current.Priority >= Priority) { continue; }
                if (Managed.Active(manager, out var busy) != null && (busy.Kind == GearKind.Dive || Managed.PriorityFor(busy) >= Priority)) { continue; }
                float score = (c == hand ? 30f : 0f)
                    + (c.Info?.Job?.Prefab?.Identifier == "engineer" ? 10f : 0f)
                    + 10f * Math.Min(reactor.DegreeOfSuccess(c), 1f)
                    - Math.Min(Vector2.Distance(c.WorldPosition, item.WorldPosition) / 100f, 25f)
                    - (Gunnery.HoldsPost(c) || Gunnery.IsGunner(c) ? 25f : 0f)
                    - (WorldState.IsCaregiver(c) ? 15f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        private static string Label(Item item) => $"{item.Name}（{item.CurrentHull?.DisplayName.Value ?? "?"}）";

        private static void Log(string text, Color color) => DebugConsole.NewMessage(text, color);

        public static string Summary()
        {
            if (!Settings.Enabled) { return "燃料預補：關閉"; }
            var parts = new List<string>();
            foreach (var (item, watch) in watches)
            {
                if (item.Removed || item.GetComponent<ItemContainer>() is not ItemContainer container) { continue; }
                float fuel = FuelIn(container);
                string rate = watch.Rate > 0f ? $"，每分鐘 -{watch.Rate * 60f:0.#}%（約 {fuel / watch.Rate / 60f:0} 分鐘）" : "";
                string job = jobs.TryGetValue(item, out var j) ? $"，{j.Bot.Name} 正在送燃料棒" : "";
                parts.Add($"{item.Name} 燃料 {fuel:0}%{rate}{job}");
            }
            return parts.Count == 0 ? "燃料預補：沒有在用的反應爐" : $"燃料預補：{string.Join("；", parts)}｜備用燃料棒 {Spare()} 根";
        }
    }
}
