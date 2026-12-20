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
    /// Vanilla bots never use them. 2.20.1: also for a single breach no welder reaches (<see cref="WeldReach"/> asks for
    /// it; the foam reaches 10 m through anything, so it is dropped on the floor under the breach).
    /// </summary>
    internal static partial class FoamGrenades
    {
        internal static Module Register() => new Module("泡沫手榴彈") { Reset = Reset, Sections = new[] { new SettingsSection("FoamGrenade", Settings.Load) } };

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

        /// <summary>
        /// Close enough to arm and drop: within <see cref="DropRange"/> of the breach, or under (or over) it in its own
        /// room, no more than three quarters of that to the side and half the foam's reach away (a breach in a high
        /// ceiling: the bot never gets within 2 m of it, and the foam goes 10 m). Checked by cwp:selftest.
        /// </summary>
        internal static bool InDropRange(Vector2 bot, Vector2 breach, bool sameRoom, float reach = 1000f)
        {
            float distance = Vector2.Distance(bot, breach);
            return distance < DropRange || (sameRoom && Math.Abs(bot.X - breach.X) < DropRange * 0.75f && distance < reach * 0.5f);
        }
        private const double FailCooldown = 15.0;
        private const double NoGrenadeCooldown = 10.0;

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveFoamGrenade Objective;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): given up like a failed one.</summary>
            public bool Lapsed;
        }

        private static Job job;
        /// <summary>A breach out of the welders' reach that is to get a grenade of its own (<see cref="Request"/>).</summary>
        private static Gap requested;
        private static int requestTries;
        private const int MaxRequestTries = 3;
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
            requested = null;
            requestTries = 0;
            latest = new List<Gap>();
            recent.Clear();
            nextTry = 0.0;
            failures = 0;
            ResetMethod();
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
                    if (objective.Single) { requested = null; }
                    job = null;
                    failures = 0;
                }
                else
                {
                    // IsBot: the player may take control of the bot (its AI stops, the job would block every grenade).
                    bool alive = !objective.Abandon && job.Bot.IsBot && WorldState.IsAvailable(job.Bot) &&
                        job.Bot.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Contains(objective);
                    if (alive && !job.Lapsed)
                    {
                        objective.Worthwhile = objective.Single ? requested == objective.Target && ShipFacts.IsLeak(objective.Target) : Count(objective.Center, breaches) >= Math.Max(2, Settings.MinBreaches - 1);
                        return;
                    }
                    objective.Abandon = true;
                    if (objective.Single && ++requestTries >= MaxRequestTries) { requested = null; }
                    job = null;
                    // A grenade out of reach (locked cabinet, no path) fails every time: wait longer after each try.
                    nextTry = now + FailCooldown * Math.Min(++failures, 4);
                }
            }
            if (DamageControl.Level < 2) { failures = 0; }
            if (requested != null && (requested.Removed || !ShipFacts.IsLeak(requested) || !Config.Enabled || !Settings.Enabled || !Precious.Allowed)) { requested = null; }
            if (!Config.Enabled || !Settings.Enabled || DamageControl.Level < 2 || now < nextTry) { return; }
            // 2.22.8 (K1, weldboard): the Seal duty on the board picks the foam method per bot (Method; WeldReach.MakeFoam runs it); the errand only without it.
            if (!ErrandPicks) { return; }

            Gap target = null;
            int bestCount = 0;
            float bestScore = 0f;
            foreach (var gap in breaches.Count < Settings.MinBreaches ? new List<Gap>() : breaches)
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
            // No cluster: the breach nobody reaches gets one of its own (unless a grenade just went off within its range).
            bool single = target == null && requested != null && !FoamedNear(requested.WorldPosition);
            if (single) { target = requested; }
            if (target == null) { return; }

            var bot = PickBot(target, out bool carrying);
            if (bot == null)
            {
                nextTry = now + NoGrenadeCooldown;
                if (single && ++requestTries >= MaxRequestTries) { requested = null; }
                return;
            }
            var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
            var job2 = new AIObjectiveFoamGrenade(bot, target, manager) { Single = single };
            manager.AddObjective(job2);
            var started = new Job { Bot = bot, Objective = job2 };
            job = started;
            if (WeldBoardRound) { ErrandsWhileWeldBoard++; }
            // R35 legacy weldboard // R36 kept weldboard 2.22.10
            RosterSweep.Claim(bot, ErrandSource.Foam, bot.ID, $"泡沫手榴彈@{Name(target)}", "FoamGrenades", WorkClass.Ship, target.linkedTo.OfType<Hull>().FirstOrDefault(), job2,
                held: () => job == started, lapse: () => started.Lapsed = true);
            if (single)
            {
                Log.Line($"[CWP] 泡沫手榴彈：{bot.Name}{(carrying ? "" : "（先去拿）")} → {Name(target)} 搆不到的破洞（焊槍和水位都到不了）", Color.Orange);
                Speech.Say(bot, Talk.Report, Topic.Foam, $"{Name(target)}的破洞太高焊不到，我去底下丟泡沫手榴彈！", "cwpfoam",
                    WeldReach.BreachSpeechKey(target), default, 30f, fresh: true); // 2.22.9 (K4, D-8.37): one event with the breach incident
                return;
            }
            Log.Line($"[CWP] 泡沫手榴彈：{bot.Name}{(carrying ? "" : "（先去拿）")} → {Name(target)} 附近破洞 {bestCount} 個", Color.Orange);
            Speech.Say(bot, Talk.Report, Topic.Foam, $"{Name(target)}附近有 {bestCount} 個破洞，我去丟泡沫手榴彈！", "cwpfoam",
                WeldReach.BreachSpeechKey(target), default, 30f, fresh: true); // 2.22.9 (K4, D-8.37): one event with the breach incident
        }

        /// <summary>
        /// A foam grenade could be used on this breach now: the feature is on, it is a crisis (the precious rule), no grenade
        /// went off within range of it lately, and one is carried or stored aboard.
        /// </summary>
        internal static bool CanFoam(Gap gap)
        {
            if (gap == null || !Config.Enabled || !Settings.Enabled || !Precious.Allowed || FoamedNear(gap.WorldPosition)) { return false; }
            if (requested == gap || (job != null && job.Objective.Target == gap)) { return true; }
            return Character.CharacterList.Any(c => c.IsBot && Config.IsManagedBot(c) && WorldState.IsAvailable(c) && c.Inventory?.FindItem(FreshGrenade, true) != null) || GrenadeStored();
        }

        /// <summary>A grenade for this one breach, when no cluster asks for it first (false: one is already asked for elsewhere).</summary>
        internal static bool Request(Gap gap)
        {
            if (gap == null || (requested != null && requested != gap && !requested.Removed)) { return false; }
            if (requested != gap) { requestTries = 0; }
            requested = gap;
            return true;
        }

        /// <summary>The breach isn't to get a grenade of its own any more (its job, if on its way, ends).</summary>
        internal static void Cancel(Gap gap)
        {
            if (requested == gap) { requested = null; }
        }

        /// <summary>The grenade for this breach is asked for or on its way (2.22.8: a Seal lease's foam run too).</summary>
        internal static bool Busy(Gap gap) => gap != null && (requested == gap || (job != null && !job.Objective.Armed && job.Objective.Target == gap) || BoardBusy(gap));

        /// <summary>A grenade went off within range of this place in the last <see cref="Settings.Cooldown"/> seconds.</summary>
        internal static bool FoamedNear(Vector2 world) => recent.Any(r => Timing.TotalTime - r.Time < Settings.Cooldown && Vector2.DistanceSquared(r.Position, world) < Settings.Radius * Settings.Radius);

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
                if (gap.Removed || !ShipFacts.IsBreach(gap)) { continue; }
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
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Ship, priority, target.linkedTo.OfType<Hull>().FirstOrDefault(), FreeFlags.MainSub | FreeFlags.AllowOrdered, FreeClaims.None);
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.AIController is not HumanAIController ai || !Config.IsManagedBot(c)) { continue; }
                var manager = ai.ObjectiveManager;
                var current = manager.CurrentObjective;
                // 2.21: the common part through the roster, the breach's room as the site.
                if (!RosterSweep.Free(c, need, "FoamGrenades.PickBot", WorldState.IsAvailable(c) && !(current != null && current.Priority >= priority))) { continue; }
                if (Config.GetProfile(c) == null) { continue; }
                // At home (2.20.6): a bot in our joined station may come over for the sub's breach.
                if (c.CurrentHull == null || !HomeScope.IsAtHome(c)) { continue; }
                if (current is AIObjectiveDoor) { continue; }
                float distance = Vector2.Distance(c.WorldPosition, target.WorldPosition);
                if (distance > MaxDistance) { continue; }
                bool has = c.Inventory?.FindItem(FreshGrenade, true) != null;
                if (!has)
                {
                    // The sub's stored grenades are for a bot aboard: from our station vanilla would look in the station (2.20.6).
                    if (HomeScope.InStation(c)) { continue; }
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

        /// <summary>A fresh grenade aboard that isn't on someone; 2.22.8: every one of them into <paramref name="into"/> when given (the foam method's fetch).</summary>
        private static bool GrenadeStored(List<Item> into = null)
        {
            bool any = false;
            foreach (var item in Item.ItemList)
            {
                if (!FreshGrenade(item) || item.Illegitimate || !WorldState.IsCrewSub(item.Submarine)) { continue; }
                if (item.GetRootInventoryOwner() is Character) { continue; }
                if (into == null) { return true; }
                into.Add(item);
                any = true;
            }
            return any;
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
}
