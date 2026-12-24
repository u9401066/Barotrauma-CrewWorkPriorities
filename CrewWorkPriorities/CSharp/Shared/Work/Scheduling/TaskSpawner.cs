using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Creates/maintains the autonomous objectives described by a bot's profile.</summary>
    internal static partial class TaskSpawner
    {
        internal static Module Register()
        {
            // 2.21.1 (P2): the restock scans' longest calls in the round's closing report.
            Audit.Report(Audit.Mechanism.Loadout, Loadout.PerfReport);
            return new Module("工作排程與補貨")
            {
                Tick = (m, c) => EnsureTasks(m, c, force: false),
                // A leak a bot couldn't reach twice is left alone for a while (vanilla forgets its ignore list on every reselect).
                Patches = p => p.Patch(typeof(AIObjectiveFixLeaks), nameof(AIObjectiveFixLeaks.IsValidTarget), typeof(TaskSpawner),
                    postfix: nameof(FixLeaksValidPostfix), args: new[] { typeof(Gap), typeof(Character), typeof(bool) })
            };
        }

        private const double ScanInterval = 5.0;
        private const double RetryInterval = 30.0;
        internal const double GearRetryInterval = 60.0;
        /// <summary>Between full scans, how often a bot checks whether water is coming in.</summary>
        private const double FloodCheckInterval = 1.0;
        /// <summary>During damage control, devices/leaks a bot gave up on are retried this often (vanilla never retries).</summary>
        private const double IgnoreRetryInterval = 15.0;
        /// <summary>A critical patient a bot gave up on is retried this often (vanilla never retries).</summary>
        private const double PatientRetryInterval = 10.0;

        /// <summary>Fallback work every bot pitches in on during damage control, even if someone else is assigned to it.</summary>
        private static readonly HashSet<Identifier> CrisisHelp = new[] { "operatereactor", "fixleaks", "pumpwater", "repairsystems" }
            .Select(s => s.ToIdentifier()).ToHashSet();
        private static readonly Identifier OperateReactor = "operatereactor".ToIdentifier(), OperateWeapons = "operateweapons".ToIdentifier();

        // Orders CreateObjective can build without a target item.
        private static readonly HashSet<Identifier> Untargeted = new[]
        {
            "fixleaks", "chargebatteries", "rescue", "repairsystems", "repairmechanical", "repairelectrical",
            "pumpwater", "extinguishfires", "fightintruders", "assaultenemy", "cleanupitems", "findthieves",
            "loaditems", "deconstructitems", "inspectnoises"
        }.Select(s => s.ToIdentifier()).ToHashSet();

        internal sealed class BotState
        {
            public int ConfigVersion;
            public double NextScan;
            public double NextFloodCheck;
            public double NextIgnoreRetry;
            public double NextPatientRetry;
            public readonly Dictionary<TaskEntry, double> NextRetry = new Dictionary<TaskEntry, double>();
            public readonly Dictionary<(GearEntry entry, bool fill), Loadout.GearState> Gear = new Dictionary<(GearEntry entry, bool fill), Loadout.GearState>();
            public readonly Dictionary<GearEntry, Loadout.UpgradeState> Upgrades = new Dictionary<GearEntry, Loadout.UpgradeState>();
            /// <summary>Wear entries whose item is carried but couldn't be put on -> time to try again.</summary>
            public readonly Dictionary<WearEntry, double> EquipRetry = new Dictionary<WearEntry, double>();
            /// <summary>The idle as it was before a tether pinned it to the tethered room (null: not pinned), and that room.</summary>
            public (AIObjectiveIdle.BehaviorType Behavior, Hull Hull, Hull Pinned)? TetherIdle;
        }

        private static Dictionary<Character, BotState> states => Mine.states;
        private static HashSet<string> shadowWarnings => Mine.shadowWarnings;

        /// <summary>The settings were read again: every bot's work is planned from the start.</summary>
        public static void PlanAgain()
        {
            states.Clear();
            shadowWarnings.Clear();
            helpNoted.Clear();
            ForgetLeaks();
            Loadout.Forget();
        }

        /// <summary>Drops the job's delayed vanilla objectives so the profile fully defines the bot's work.</summary>
        public static void PurgeVanillaDelayed(AIObjectiveManager manager)
        {
            foreach (var pair in manager.DelayedObjectives.ToList())
            {
                // 2.22.2 (K4, SPEC §2.7): a CWP objective carrying a crew-list label is no job objective of vanilla's.
                if (Executor.CwpOwned(pair.Key) || !OrderPrefab.Prefabs.ContainsKey(pair.Key.Identifier)) { continue; }
                CoroutineManager.StopCoroutines(pair.Value);
                manager.DelayedObjectives.Remove(pair.Key);
            }
        }

        public static void EnsureTasks(AIObjectiveManager manager, Character character, bool force)
        {
            if (!Config.IsAuthority || !Config.IsManagedBot(character)) { return; }
            var profile = Config.GetProfile(character);
            if (profile == null) { return; }

            if (!states.TryGetValue(character, out var state))
            {
                if (states.Count > 256) { states.Clear(); }
                state = new BotState();
                states[character] = state;
            }
            double now = GameClock.Now;
            if (!force && now < state.NextScan)
            {
                // Water coming in doesn't wait for the next scan: a bot without a suit heads for one right away.
                if (now < state.NextFloodCheck) { return; } // R20 instance: one bot's next flood check
                state.NextFloodCheck = now + FloodCheckInterval;
                WorldState.Refresh();
                DivingGear.FloodCheck(manager, character, now);
                return;
            }
            state.NextScan = now + ScanInterval;
            if (state.ConfigVersion != Config.Version)
            {
                state.ConfigVersion = Config.Version;
                state.NextRetry.Clear();
                state.Gear.Clear();
                state.Upgrades.Clear();
                state.EquipRetry.Clear();
            }

            WorldState.Refresh();
            ApplyIdle(manager, character, profile, state);
            // Critical devices given up on are retried during damage control; leaks also after it while one into a dry room is still open.
            bool due = now >= state.NextIgnoreRetry;
            bool retryDevices = DamageControl.Active && due, retryLeaks = (DamageControl.Active || DamageControl.SealTail) && due;
            if (retryLeaks) { state.NextIgnoreRetry = now + IgnoreRetryInterval; }
            bool retryPatients = now >= state.NextPatientRetry;
            if (retryPatients) { state.NextPatientRetry = now + PatientRetryInterval; }

            long listStarted = Perf.Begin();
            for (int rank = 0; rank < profile.Effective.Count; rank++)
            {
                var entry = profile.Effective[rank];
                // The watch's turret task is the gunnery's alone: a second one, for another turret, called him away from his own.
                if (entry.Order == OperateWeapons && Gunnery.KeepsSeat(character)) { continue; }
                var existing = FindExisting(manager, entry);
                if (existing != null)
                {
                    RevealTargets(existing, character, retryDevices, retryLeaks, retryPatients);
                    continue;
                }
                if (!IsActive(entry) && !FireFighting.Wants(character, entry)) { continue; }
                if (!force && state.NextRetry.TryGetValue(entry, out double next) && now < next) { continue; }
                state.NextRetry[entry] = now + RetryInterval;
                var created = TryCreate(manager, character, profile, entry, rank);
                if (created != null) { RevealTargets(created, character, retryDevices: false, retryLeaks: false, retryPatients: false); }
            }

            Perf.End(PerfList, listStarted);
            long stockStarted = Perf.Begin();
            Loadout.Ensure(manager, character, profile, state, now);
            Perf.End(PerfStock, stockStarted);
        }

        private static readonly Perf.Slot PerfList = Perf.Part("排程：工作清單"), PerfStock = Perf.Part("排程：補貨、穿戴與收納");

        public static bool IsActive(TaskEntry entry) =>
            WorldState.Holds(entry.When) &&
            (!entry.IsFallback || !WorldState.IsCovered(entry) || (DamageControl.Active && CrisisHelp.Contains(entry.Order)) ||
             (entry.Order == OperateReactor && DamageControl.AnyReactorNeed));

        private static AIObjective FindExisting(AIObjectiveManager manager, TaskEntry entry)
        {
            // 2.22.2 (K4, SPEC §2.7): a CWP objective labelled with an order's identifier (an actuated pump: "pumpwater") isn't the profile's task.
            var match = manager.Objectives.FirstOrDefault(o => entry.Matches(o) && !Executor.CwpOwned(o));
            if (match != null) { return match; }
            match = manager.DelayedObjectives.Keys.FirstOrDefault(entry.Matches);
            if (match != null) { return match; }
            return manager.CurrentOrders.Select(o => o.Objective).FirstOrDefault(entry.Matches);
        }

        private static AIObjective TryCreate(AIObjectiveManager manager, Character character, Profile profile, TaskEntry entry, int rank)
        {
            if (!OrderPrefab.Prefabs.TryGet(entry.Order, out OrderPrefab prefab)) { return null; }
            Identifier option = entry.Option;
            if (option.IsEmpty && prefab.Options.Any()) { option = prefab.Options.First(); }

            Item targetItem = null;
            if (prefab.MustSetTarget || !Untargeted.Contains(entry.Order))
            {
                targetItem = PickTarget(prefab, character, entry);
                if (targetItem == null) { return null; }
            }

            var order = new Order(prefab, option, targetItem ?? character.CurrentHull as Entity, prefab.GetTargetItemComponent(targetItem), orderGiver: character);
            var objective = manager.CreateObjective(order, 1f);
            if (objective == null || !objective.CanBeCompleted) { return null; }

            // AddObjective silently replaces same-type objectives (e.g. only one autonomous RepairItems per bot).
            var clash = manager.Objectives.Concat(manager.DelayedObjectives.Keys)
                .FirstOrDefault(o => o != objective && o.GetType() == objective.GetType() && (!objective.AllowMultipleInstances || objective.IsDuplicate(o)));
            if (clash != null)
            {
                profile.Find(clash, out int clashRank);
                if (clashRank >= 0 && clashRank < rank)
                {
                    string key = $"{profile.Id}|{entry.Key}";
                    // Fallback entries are optional extras; clashing with the bot's own work is expected.
                    if (!entry.IsFallback && shadowWarnings.Add(key))
                    {
                        Log.Line($"[CWP] {profile.Id}：{entry} 與排序較前的 {profile.Effective[clashRank]} 是同一類工作，遊戲限制每個 bot 只能有一個，已略過", Color.Orange);
                    }
                    return null;
                }
                RemoveObjective(manager, clash);
            }
            // V1 order: the host's work profile (priorities.xml), which orders only vanilla's own autonomous objectives
            manager.AddObjective(objective);
            return objective;
        }

        private static void RemoveObjective(AIObjectiveManager manager, AIObjective objective)
        {
            if (manager.DelayedObjectives.TryGetValue(objective, out var handle))
            {
                CoroutineManager.StopCoroutines(handle);
                manager.DelayedObjectives.Remove(objective);
            }
            manager.Objectives.Remove(objective);
        }

        /// <summary>
        /// Prefers the closest matching item that no other crew bot is already operating. A reactor needs one hand
        /// but anyone may have to step in, so it's handed out even when claimed (who runs it is decided at run time).
        /// </summary>
        private static Item PickTarget(OrderPrefab prefab, Character character, TaskEntry entry)
        {
            if (character.Submarine == null) { return null; }
            var candidates = prefab.GetMatchingItems(character.Submarine, mustBelongToPlayerSubOrOutpost: false, requiredTeam: character.Info.TeamID, interactableFor: character);
            if (candidates == null) { return null; }

            var claimed = new HashSet<Item>();
            foreach (var other in Character.CharacterList)
            {
                if (other == character || other.TeamID != character.TeamID) { continue; }
                // The player's dormant AI and bots that can't act right now hold on to nothing.
                if (!other.IsBot || !WorldState.IsAvailable(other)) { continue; }
                if (other.AIController is not HumanAIController ai) { continue; }
                var objectives = ai.ObjectiveManager.Objectives.Concat(ai.ObjectiveManager.CurrentOrders.Select(o => o.Objective));
                foreach (var objective in objectives.OfType<AIObjectiveOperateItem>())
                {
                    if (objective.Component?.Item != null) { claimed.Add(objective.Component.Item); }
                }
            }

            var pool = candidates
                .Where(item => item != null && !item.Removed)
                .Where(item => entry.TargetTag.IsEmpty || item.HasTag(entry.TargetTag))
                .OrderBy(item => Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition))
                .ToList();
            return pool.FirstOrDefault(item => !claimed.Contains(item)) ?? pool.FirstOrDefault(item => item.GetComponent<Reactor>() != null);
        }

        /// <summary>
        /// The idle by the profile (idleroom, idle); 2.21.0: a tethered bot (the ship's watch) idles in the tethered room
        /// whatever the profile says, and once the tether is gone its idle is what it was before (vanilla keeps an idle's
        /// room across objective rebuilds, so a former watch would otherwise stand in the reactor room all round). 2.22.1
        /// (&lt;HomeFixes rest&gt;): resting at home (HomeLoop.RestHull) pins it the same way, and gives it back the same way.
        /// </summary>
        private static void ApplyIdle(AIObjectiveManager manager, Character character, Profile profile, BotState state)
        {
            var idle = manager.GetObjective<AIObjectiveIdle>();
            if (idle == null) { return; }
            if ((Roster.TetherHull(character) ?? StationDefence.PostOf(character) ?? HomeLoop.RestHull(character)) is Hull tethered)
            {
                if (state.TetherIdle == null) { state.TetherIdle = (idle.Behavior, idle.TargetHull, tethered); }
                else if (state.TetherIdle.Value.Pinned != tethered) { state.TetherIdle = (state.TetherIdle.Value.Behavior, state.TetherIdle.Value.Hull, tethered); }
                idle.Behavior = AIObjectiveIdle.BehaviorType.StayInHull;
                idle.TargetHull = tethered;
                return;
            }
            if (state.TetherIdle is { } saved)
            {
                state.TetherIdle = null;
                // Only what the tether set: a room the profile or a player chose since stays.
                if (idle.TargetHull == saved.Pinned)
                {
                    idle.Behavior = saved.Behavior;
                    idle.TargetHull = saved.Hull;
                }
            }
            if (!string.IsNullOrEmpty(profile.IdleRoom))
            {
                if (idle.TargetHull == null || !HullMatches(idle.TargetHull, profile.IdleRoom))
                {
                    var hull = Hull.HullList
                        .Where(h => h.Submarine != null && character.Submarine != null && (h.Submarine == character.Submarine || h.Submarine.IsConnectedTo(character.Submarine)))
                        .Where(h => HullMatches(h, profile.IdleRoom))
                        .OrderBy(h => Vector2.DistanceSquared(h.WorldPosition, character.WorldPosition))
                        .FirstOrDefault();
                    if (hull != null)
                    {
                        idle.Behavior = AIObjectiveIdle.BehaviorType.StayInHull;
                        idle.TargetHull = hull;
                        return;
                    }
                }
                else
                {
                    return;
                }
            }
            if (profile.Idle.HasValue && idle.Behavior != profile.Idle.Value) { idle.Behavior = profile.Idle.Value; }
        }

        private static bool HullMatches(Hull hull, string text) =>
            (hull.RoomName?.IndexOf(text, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
            (hull.DisplayName?.Value?.IndexOf(text, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;

        /// <summary>A managed objective removed on purpose: retry in a minute without counting a fruitless trip.</summary>
        internal static void Forget(Character character, AIObjective objective)
        {
            if (objective == null || !states.TryGetValue(character, out var state)) { return; }
            foreach (var gs in state.Gear.Values.Where(g => g.Objective == objective))
            {
                gs.Objective = null;
                gs.NextTry = GameClock.Now + GearRetryInterval;
            }
            // An upgrade already picked up is still finished (and the old one put back) on the next pass.
            foreach (var us in state.Upgrades.Values.Where(u => u.Objective == objective && u.Target?.GetRootInventoryOwner() != character))
            {
                us.Objective = null;
                us.Target = null;
                us.Source = null;
            }
        }
    }
}
