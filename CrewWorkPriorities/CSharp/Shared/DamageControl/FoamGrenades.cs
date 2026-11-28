using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Crisis only: a cluster of breaches gets a foam grenade instead of a welder for each. A managed bot fetches one,
    /// walks to the middle of the cluster, arms it and drops it at its feet (the foam reseals every wall within range,
    /// strongest at the centre, and hurts nobody). One grenade at a time, never twice on the same spot within the cooldown.
    /// Vanilla bots never use them.
    /// </summary>
    internal static class FoamGrenades
    {
        /// <summary>&lt;FoamGrenade&gt;: foam grenades at a cluster of breaches (off unless the element is there).</summary>
        internal static class Settings
        {
            public static bool Enabled;
            public static Identifier[] Items = Array.Empty<Identifier>();
            public static int MinBreaches = 3;
            public static float Radius = 600f;
            public static float Cooldown = 20f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Present && r.Bool("enabled", true);
                Items = r.Ids("items", "fixfoamgrenade");
                if (Enabled) { r.WarnUnknownItems(Items, "FoamGrenade"); }
                MinBreaches = Math.Max(2, (int)r.Float("minbreaches", 3f));
                Radius = r.Float("radius", 600f, 100f, 2000f);
                Cooldown = Math.Max(5f, r.Float("cooldown", 20f));
            }
        }

        /// <summary>Arm and drop within this distance of the target breach.</summary>
        public const float DropRange = 200f;
        private const float MaxDistance = 4000f;
        private const double FailCooldown = 15.0;
        private const double NoGrenadeCooldown = 10.0;

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveFoamGrenade Objective;
        }

        private static Job job;
        private static List<Gap> latest = new List<Gap>();
        private static readonly List<(Vector2 Position, double Time)> recent = new List<(Vector2, double)>();
        private static readonly Dictionary<ItemPrefab, bool> prefabs = new Dictionary<ItemPrefab, bool>();
        private static int cacheVersion = -1;
        private static double nextTry;
        private static int failures;
        public static readonly Func<Item, bool> FreshGrenade = item => IsGrenade(item) && IsFresh(item);

        /// <summary>Just above closing doors and the bot's first task, below rescuing the downed, suiting up and orders.</summary>
        public static float Priority => Math.Min(Config.TopPriority + 0.3f, AIObjectiveManager.LowestOrderPriority - 0.2f);

        public static void Reset()
        {
            job = null;
            latest = new List<Gap>();
            recent.Clear();
            nextTry = 0.0;
            failures = 0;
        }

        public static bool IsGrenade(Item item)
        {
            if (item?.Prefab == null || Settings.Items.Length == 0) { return false; }
            if (cacheVersion != Config.Version)
            {
                prefabs.Clear();
                cacheVersion = Config.Version;
            }
            if (!prefabs.TryGetValue(item.Prefab, out bool grenade))
            {
                grenade = Settings.Items.Any(id => item.Prefab.Identifier == id || item.Prefab.Tags.Contains(id));
                prefabs[item.Prefab] = grenade;
            }
            return grenade;
        }

        /// <summary>Not armed yet (arming takes condition off right away).</summary>
        private static bool IsFresh(Item item) => !item.Removed && item.Condition > 0f && item.Condition >= item.MaxCondition - 0.5f;

        /// <summary>Called once per second from <see cref="DamageControl.Refresh"/>.</summary>
        public static void Update(List<Gap> breaches)
        {
            if (!Config.IsAuthority) { return; }
            latest = breaches;
            double now = Timing.TotalTime;
            recent.RemoveAll(r => now - r.Time >= Settings.Cooldown);
            if (job != null)
            {
                var objective = job.Objective;
                if (objective.Armed)
                {
                    recent.Add((objective.DropPosition, now));
                    job = null;
                    failures = 0;
                }
                else
                {
                    // IsBot: the player may take control of the bot (its AI stops, the job would block every grenade).
                    bool alive = !objective.Abandon && job.Bot.IsBot && WorldState.IsAvailable(job.Bot) &&
                        job.Bot.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Contains(objective);
                    if (alive)
                    {
                        objective.Worthwhile = Count(objective.Center, breaches) >= Math.Max(2, Settings.MinBreaches - 1);
                        return;
                    }
                    objective.Abandon = true;
                    job = null;
                    // A grenade out of reach (locked cabinet, no path) fails every time: wait longer after each try.
                    nextTry = now + FailCooldown * Math.Min(++failures, 4);
                }
            }
            if (DamageControl.Level < 2) { failures = 0; }
            if (!Config.Enabled || !Settings.Enabled || DamageControl.Level < 2 || now < nextTry) { return; }
            if (breaches.Count < Settings.MinBreaches) { return; }

            Gap target = null;
            int bestCount = 0;
            float bestScore = 0f;
            foreach (var gap in breaches)
            {
                if (!gap.linkedTo.Any(e => e is Hull h && !h.IsWetRoom)) { continue; }
                if (recent.Any(r => Vector2.DistanceSquared(r.Position, gap.WorldPosition) < Settings.Radius * Settings.Radius)) { continue; }
                int count = 0;
                float score = 0f;
                foreach (var other in breaches)
                {
                    float distance = Vector2.Distance(gap.WorldPosition, other.WorldPosition);
                    if (distance > Settings.Radius) { continue; }
                    count++;
                    score += 1f - distance / (Settings.Radius * 2f);
                }
                if (count < Settings.MinBreaches) { continue; }
                if (count > bestCount || (count == bestCount && score > bestScore))
                {
                    target = gap;
                    bestCount = count;
                    bestScore = score;
                }
            }
            if (target == null) { return; }

            var bot = PickBot(target, out bool carrying);
            if (bot == null)
            {
                nextTry = now + NoGrenadeCooldown;
                return;
            }
            var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
            var job2 = new AIObjectiveFoamGrenade(bot, target, manager);
            manager.AddObjective(job2);
            job = new Job { Bot = bot, Objective = job2 };
            DebugConsole.NewMessage($"[CWP] 泡沫手榴彈：{bot.Name}{(carrying ? "" : "（先去拿）")} → {Name(target)} 附近破洞 {bestCount} 個", Color.Orange);
            Speech.Say(bot, Talk.Report, Topic.Foam, $"{Name(target)}附近有 {bestCount} 個破洞，我去丟泡沫手榴彈！", "cwpfoam", 30f, fresh: true);
        }

        /// <summary>Breaches within range of the cluster centre.</summary>
        private static int Count(Vector2 center, List<Gap> breaches)
        {
            float range = Settings.Radius * Settings.Radius;
            return breaches.Count(g => Vector2.DistanceSquared(g.WorldPosition, center) <= range);
        }

        /// <summary>The open breach closest to the cluster centre (the first one got sealed meanwhile).</summary>
        public static Gap NearestBreach(Vector2 center)
        {
            Gap best = null;
            float bestDistance = Settings.Radius * Settings.Radius;
            foreach (var gap in latest)
            {
                if (gap.Removed || !DamageControl.IsBreach(gap)) { continue; }
                float distance = Vector2.DistanceSquared(gap.WorldPosition, center);
                if (distance <= bestDistance)
                {
                    best = gap;
                    bestDistance = distance;
                }
            }
            return best;
        }

        /// <summary>
        /// A managed bot that isn't busy with something more urgent: one already carrying a grenade first, then the
        /// leak sealers, then the closest. Without a grenade on anyone, only if one is stored aboard.
        /// </summary>
        private static Character PickBot(Gap target, out bool carrying)
        {
            carrying = false;
            Character best = null;
            float bestScore = float.MaxValue;
            bool? stored = null;
            float priority = Priority;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                if (!Config.IsManagedBot(c) || Config.GetProfile(c) == null) { continue; }
                if (c.CurrentHull == null || !WorldState.IsCrewSub(c.Submarine)) { continue; }
                var manager = ai.ObjectiveManager;
                var current = manager.CurrentObjective;
                if (current != null && (current.Priority >= priority || current is AIObjectiveCloseDoor)) { continue; }
                float distance = Vector2.Distance(c.WorldPosition, target.WorldPosition);
                if (distance > MaxDistance) { continue; }
                bool has = c.Inventory?.FindItem(FreshGrenade, true) != null;
                if (!has)
                {
                    stored ??= GrenadeStored();
                    if (stored == false) { continue; }
                }
                float score = distance + (has ? 0f : 5000f) + (manager.GetObjective<AIObjectiveFixLeaks>() != null ? 0f : 1500f);
                if (score < bestScore)
                {
                    best = c;
                    bestScore = score;
                    carrying = has;
                }
            }
            return best;
        }

        /// <summary>A fresh grenade aboard that isn't on someone.</summary>
        private static bool GrenadeStored()
        {
            foreach (var item in Item.ItemList)
            {
                if (!FreshGrenade(item) || item.Illegitimate || !WorldState.IsCrewSub(item.Submarine)) { continue; }
                if (item.GetRootInventoryOwner() is Character) { continue; }
                return true;
            }
            return false;
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "泡沫手榴彈：停用"; }
            string state = job != null ? $"{job.Bot.Name} 前往 {Name(job.Objective.Target)}" : DamageControl.Level >= 2 ? "待命" : "非危急不使用";
            return $"泡沫手榴彈：{state}｜冷卻中區域 {recent.Count}";
        }

        internal static string Name(Gap gap)
        {
            var hull = gap?.linkedTo.OfType<Hull>().FirstOrDefault(h => !h.IsWetRoom);
            return hull?.DisplayName?.Value ?? gap?.ToString() ?? "?";
        }
    }

    /// <summary>Fetches a foam grenade if needed, walks to the breach, arms the grenade and drops it.</summary>
    internal sealed class AIObjectiveFoamGrenade : AIObjective
    {
        private const int MaxApproaches = 5;

        public override Identifier Identifier { get; set; } = "cwp foam grenade".ToIdentifier();
        public override bool ForceRun => true;
        // Act every frame while walking: drop the grenade as soon as the bot is close enough.
        public override bool ConcurrentObjectives => true;

        public Gap Target { get; private set; }
        /// <summary>Where the cluster is; the target moves to another breach there if it gets sealed first.</summary>
        public readonly Vector2 Center;
        public bool Armed { get; private set; }
        public Vector2 DropPosition { get; private set; }
        /// <summary>Kept up to date by <see cref="FoamGrenades.Update"/>: enough breaches left around the target.</summary>
        public bool Worthwhile = true;
        private AIObjectiveGetItem getGrenade;
        private AIObjectiveGoTo goTo;
        private int approaches;

        public AIObjectiveFoamGrenade(Character character, Gap target, AIObjectiveManager objectiveManager)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Target = target;
            Center = target.WorldPosition;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Armed)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || !FoamGrenades.Settings.Enabled || DamageControl.Level < 2 || !Worthwhile)
            {
                Priority = 0f;
                Abandon = true;
            }
            else
            {
                Priority = FoamGrenades.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Armed;

        public override void Act(float deltaTime)
        {
            if (character.Inventory == null)
            {
                Abandon = true;
                return;
            }
            if (Target.Removed || !DamageControl.IsBreach(Target))
            {
                var next = FoamGrenades.NearestBreach(Center);
                if (next == null)
                {
                    Abandon = true;
                    return;
                }
                Target = next;
                RemoveSubObjective(ref goTo);
            }
            var grenade = character.Inventory.FindItem(FoamGrenades.FreshGrenade, true);
            if (grenade == null)
            {
                RemoveSubObjective(ref goTo);
                TryAddSubObjective(ref getGrenade,
                    () => new AIObjectiveGetItem(character, FoamGrenades.Settings.Items, objectiveManager, equip: true, checkInventory: true)
                    {
                        ItemFilter = FoamGrenades.FreshGrenade,
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref getGrenade),
                    onAbandon: () => Abandon = true);
                return;
            }
            RemoveSubObjective(ref getGrenade);
            if (character.CurrentHull != null &&
                Vector2.DistanceSquared(character.WorldPosition, Target.WorldPosition) < FoamGrenades.DropRange * FoamGrenades.DropRange)
            {
                RemoveSubObjective(ref goTo);
                // The grenade's own fuse (OnUse arms it, ~3 s): no aiming or throwing needed.
                grenade.Use(deltaTime, character);
                if (grenade.Condition >= grenade.MaxCondition - 0.5f)
                {
                    // Didn't arm (a modded grenade that only goes off when thrown): leave it be.
                    Abandon = true;
                    return;
                }
                grenade.Drop(character, true, true);
                DropPosition = grenade.WorldPosition;
                Armed = true;
                DebugConsole.NewMessage($"[CWP] {character.Name} 在 {FoamGrenades.Name(Target)} 丟下泡沫手榴彈", Color.LightGreen);
                return;
            }
            TryAddSubObjective(ref goTo,
                () =>
                {
                    approaches++;
                    return new AIObjectiveGoTo(Target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f,
                        minimumCloseEnoughDistance: FoamGrenades.DropRange * 0.6f)
                    {
                        SpeakIfFails = false
                    };
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => Abandon = true);
            if (approaches > MaxApproaches) { Abandon = true; }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            getGrenade = null;
        }
    }
}
