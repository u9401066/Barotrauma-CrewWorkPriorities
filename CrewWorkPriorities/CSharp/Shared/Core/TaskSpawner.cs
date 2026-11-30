using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>Creates/maintains the autonomous objectives described by a bot's profile.</summary>
    internal static class TaskSpawner
    {
        private const double ScanInterval = 5.0;
        private const double RetryInterval = 30.0;
        private const double GearRetryInterval = 60.0;
        /// <summary>Between full scans, how often a bot checks whether water is coming in.</summary>
        private const double FloodCheckInterval = 1.0;
        private const double UpgradeScanInterval = 20.0;
        private const double UpgradeIgnoreTime = 300.0;
        /// <summary>During damage control, devices/leaks a bot gave up on are retried this often (vanilla never retries).</summary>
        private const double IgnoreRetryInterval = 15.0;
        /// <summary>A critical patient a bot gave up on is retried this often (vanilla never retries).</summary>
        private const double PatientRetryInterval = 10.0;

        private static readonly Identifier MedicalTag = "medical".ToIdentifier();

        /// <summary>Fallback work every bot pitches in on during damage control, even if someone else is assigned to it.</summary>
        private static readonly HashSet<Identifier> CrisisHelp = new[] { "operatereactor", "fixleaks", "pumpwater", "repairsystems" }
            .Select(s => s.ToIdentifier()).ToHashSet();
        private static readonly Identifier OperateReactor = "operatereactor".ToIdentifier();

        // Orders CreateObjective can build without a target item.
        private static readonly HashSet<Identifier> Untargeted = new[]
        {
            "fixleaks", "chargebatteries", "rescue", "repairsystems", "repairmechanical", "repairelectrical",
            "pumpwater", "extinguishfires", "fightintruders", "assaultenemy", "cleanupitems", "findthieves",
            "loaditems", "deconstructitems", "inspectnoises"
        }.Select(s => s.ToIdentifier()).ToHashSet();

        private sealed class GearState
        {
            public AIObjective Objective;
            public float MeasureAtStart;
            public double NextTry;
            /// <summary>Fruitless trips in a row; each one doubles the wait.</summary>
            public int Failures;
        }

        private sealed class UpgradeState
        {
            public AIObjective Objective;
            public Item Target;
            public Inventory Source;
            public double NextTry;
            /// <summary>Items the bot failed to get (unreachable or interrupted) -> time to try them again.</summary>
            public readonly Dictionary<Item, double> Ignored = new Dictionary<Item, double>();
        }

        private sealed class BotState
        {
            public int ConfigVersion;
            public double NextScan;
            public double NextFloodCheck;
            public double NextIgnoreRetry;
            public double NextPatientRetry;
            public readonly Dictionary<TaskEntry, double> NextRetry = new Dictionary<TaskEntry, double>();
            public readonly Dictionary<(GearEntry entry, bool fill), GearState> Gear = new Dictionary<(GearEntry entry, bool fill), GearState>();
            public readonly Dictionary<GearEntry, UpgradeState> Upgrades = new Dictionary<GearEntry, UpgradeState>();
            /// <summary>Wear entries whose item is carried but couldn't be put on -> time to try again.</summary>
            public readonly Dictionary<WearEntry, double> EquipRetry = new Dictionary<WearEntry, double>();
        }

        private static readonly Dictionary<Character, BotState> states = new Dictionary<Character, BotState>();
        private static readonly HashSet<string> shadowWarnings = new HashSet<string>();
        private static readonly Dictionary<(GearEntry entry, Identifier tool), Identifier[]> fillCache = new Dictionary<(GearEntry entry, Identifier tool), Identifier[]>();
        private static readonly Dictionary<GearEntry, bool> medicalCache = new Dictionary<GearEntry, bool>();
        private static readonly Dictionary<Type, FieldInfo> ignoreFields = new Dictionary<Type, FieldInfo>();
        private static readonly Dictionary<Character, double> helpNoted = new Dictionary<Character, double>();
        private const double HelpNoteInterval = 120.0;
        private static int cacheVersion = -1;

        public static void Reset()
        {
            states.Clear();
            shadowWarnings.Clear();
            fillCache.Clear();
            medicalCache.Clear();
            helpNoted.Clear();
            stocks.Clear();
            supplies.Clear();
            leakGiveUps.Clear();
        }

        /// <summary>Drops the job's delayed vanilla objectives so the profile fully defines the bot's work.</summary>
        public static void PurgeVanillaDelayed(AIObjectiveManager manager)
        {
            foreach (var pair in manager.DelayedObjectives.ToList())
            {
                if (!OrderPrefab.Prefabs.ContainsKey(pair.Key.Identifier)) { continue; }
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
            double now = Timing.TotalTime;
            if (!force && now < state.NextScan)
            {
                // Water coming in doesn't wait for the next scan: a bot without a suit heads for one right away.
                if (now < state.NextFloodCheck) { return; }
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
            ApplyIdle(manager, character, profile);
            bool retryIgnored = DamageControl.Active && now >= state.NextIgnoreRetry;
            if (retryIgnored) { state.NextIgnoreRetry = now + IgnoreRetryInterval; }
            bool retryPatients = now >= state.NextPatientRetry;
            if (retryPatients) { state.NextPatientRetry = now + PatientRetryInterval; }

            for (int rank = 0; rank < profile.Effective.Count; rank++)
            {
                var entry = profile.Effective[rank];
                var existing = FindExisting(manager, entry);
                if (existing != null)
                {
                    RevealTargets(existing, character, retryIgnored, retryPatients);
                    continue;
                }
                if (!IsActive(entry) && !FireFighting.Wants(character, entry)) { continue; }
                if (!force && state.NextRetry.TryGetValue(entry, out double next) && now < next) { continue; }
                state.NextRetry[entry] = now + RetryInterval;
                var created = TryCreate(manager, character, profile, entry, rank);
                if (created != null) { RevealTargets(created, character, retryIgnored: false, retryPatients: false); }
            }

            EnsureLoadout(manager, character, profile, state, now);
        }

        public static bool IsActive(TaskEntry entry) =>
            WorldState.Holds(entry.When) &&
            (!entry.IsFallback || !WorldState.IsCovered(entry) || (DamageControl.Active && CrisisHelp.Contains(entry.Order)) ||
             (entry.Order == OperateReactor && DamageControl.AnyReactorNeed));

        private static AIObjective FindExisting(AIObjectiveManager manager, TaskEntry entry)
        {
            var match = manager.Objectives.FirstOrDefault(entry.Matches);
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
                        DebugConsole.NewMessage($"[CWP] {profile.Id}：{entry} 與排序較前的 {profile.Effective[clashRank]} 是同一類工作，遊戲限制每個 bot 只能有一個，已略過", Color.Orange);
                    }
                    return null;
                }
                RemoveObjective(manager, clash);
            }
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

        private static readonly Identifier RepairMechanical = "repairmechanical".ToIdentifier();
        private static readonly Identifier RepairElectrical = "repairelectrical".ToIdentifier();
        private static readonly Identifier Mechanical = "mechanical".ToIdentifier();
        private static readonly Identifier Electrical = "electrical".ToIdentifier();

        /// <summary>
        /// Non-ordered loops only act on "reported" targets. Vanilla bots report a damaged device only when they
        /// see it below half the repair threshold (≈40%), so worn/smoking devices were never fixed. Every damaged
        /// device, breach, injured crewmate (or player) and intruder the bot knows about (<see cref="Awareness"/>: seen, heard,
        /// told over the radio, shown on a status monitor, alarm) is reported, whatever its condition.
        /// Targets a bot gave up on stay ignored forever in vanilla: critical patients are retried every
        /// <see cref="PatientRetryInterval"/> seconds, and during damage control critical devices and leaks every
        /// <see cref="IgnoreRetryInterval"/> seconds.
        /// </summary>
        private static void RevealTargets(AIObjective objective, Character character, bool retryIgnored, bool retryPatients)
        {
            if (objective.objectiveManager.IsOrder(objective)) { return; }
            if (objective is AIObjectiveRepairItems repair)
            {
                // A bot only keeps one repair task. With nobody left for the other specialty, or nothing of its own to
                // fix while the other kind waits, it repairs everything (the vanilla skill check still keeps it away
                // from devices it would likely botch).
                var own = repair.Identifier == RepairMechanical ? Mechanical : repair.Identifier == RepairElectrical ? Electrical : Identifier.Empty;
                if (!own.IsEmpty)
                {
                    var other = own == Mechanical ? Electrical : Mechanical;
                    bool otherCovered = WorldState.Covers(own == Mechanical ? RepairElectrical : RepairMechanical);
                    bool help = otherCovered && HelpOther(repair, character, own, other);
                    if (help && repair.RelevantSkill == own && (!helpNoted.TryGetValue(character, out double noted) || Timing.TotalTime >= noted))
                    {
                        helpNoted[character] = Timing.TotalTime + HelpNoteInterval;
                        DebugConsole.NewMessage($"[CWP] {character.Name}：沒有{SkillName(own)}裝置要修，先支援{SkillName(other)}維修", Color.LightBlue);
                        Speech.Say(character, Talk.Chatter, Topic.Work, $"沒有{SkillName(own)}裝置要修，我去幫忙修{SkillName(other)}的。", "cwphelprepair", 300f);
                    }
                    repair.RelevantSkill = otherCovered && !help ? own : Identifier.Empty;
                }
                foreach (var item in Item.RepairableItems)
                {
                    if (!item.Repairables.Any(r => r.IsBelowRepairThreshold) || !Awareness.Knows(character, Awareness.Kind.Device, item)) { continue; }
                    if (AIObjectiveRepairItems.IsValidTarget(item, character)) { repair.ReportedTargets.Add(item); }
                }
                if (retryIgnored) { IgnoreList(repair)?.RemoveWhere(DamageControl.IsCritical); }
            }
            else if (objective is AIObjectiveFixLeaks leaks)
            {
                foreach (var gap in Gap.GapList)
                {
                    if (AIObjectiveFixLeaks.IsValidTarget(gap, character) && Awareness.Knows(character, Awareness.Kind.Breach, gap)) { leaks.ReportedTargets.Add(gap); }
                }
                if (retryIgnored && IgnoreList(leaks) is HashSet<Gap> ignored) { RetryLeaks(character, ignored); }
            }
            else if (objective is AIObjectiveRescueAll rescue)
            {
                foreach (var c in Character.CharacterList)
                {
                    if (c == character || c.IsDead || c.TeamID != character.TeamID) { continue; }
                    if (!c.IsIncapacitated && AIObjectiveRescueAll.GetVitalityFactor(c) >= Patches.CareThreshold(objective.objectiveManager, character, c)) { continue; }
                    // Vanilla treats a patient out in the water only from out there too.
                    bool reachable = character.Submarine == null
                        ? c.Submarine == null && c.CurrentHull == null
                        : c.CurrentHull != null && character.Submarine.IsEntityFoundOnThisSub(c.CurrentHull, includingConnectedSubs: true, allowDifferentTeam: false, allowDifferentType: true);
                    if (!reachable) { continue; }
                    if (!Awareness.Knows(character, Awareness.Kind.Patient, c)) { continue; }
                    rescue.ReportedTargets.Add(c);
                }
                // A rescue given up on (medicine out of reach, patient moved, interrupted) is never retried in vanilla,
                // so a bleeding crewmate, or the bot itself, could be left to die with medicine in the next room.
                if (retryPatients)
                {
                    IgnoreList(rescue)?.RemoveWhere(c => !c.Removed && !c.IsDead && Patches.IsUrgentPatient(c));
                }
            }
            else if (objective is AIObjectiveLoadItems loadItems)
            {
                foreach (var item in Item.ItemList)
                {
                    if (item.Submarine == null || item.GetComponent<ItemContainer>() == null) { continue; }
                    if (character.Submarine != null && !character.Submarine.IsConnectedTo(item.Submarine)) { continue; }
                    loadItems.ReportedTargets.Add(item);
                }
            }
            else if (objective is AIObjectiveFightIntruders fight)
            {
                // Vanilla only goes for intruders the bot saw itself; a radio call or a shout counts too.
                foreach (var c in WorldState.Intruders)
                {
                    if (Awareness.Knows(character, Awareness.Kind.Intruder, c) && AIObjectiveFightIntruders.IsValidTarget(c, character, fight.TargetCharactersInOtherSubs))
                    {
                        fight.ReportedTargets.Add(c);
                    }
                }
            }
            else if (objective is AIObjectiveCleanupItems cleanup)
            {
                foreach (var item in Item.CleanableItems)
                {
                    if (AIObjectiveCleanupItems.IsItemInsideValidSubmarine(item, character)) { cleanup.ReportedTargets.Add(item); }
                }
            }
        }

        /// <summary>
        /// Nothing of the bot's own kind is waiting (all fixed, out of its skill, or someone else is on it) while devices
        /// of the other kind are: pitch in instead of idling. A device of the other kind already started gets finished.
        /// </summary>
        private static bool HelpOther(AIObjectiveRepairItems repair, Character character, Identifier own, Identifier other)
        {
            if (repair.SubObjectives.FirstOrDefault() is AIObjectiveRepairItem current && current.Item != null && !NeedsSkill(current.Item, own))
            {
                return true;
            }
            bool otherWaiting = false;
            foreach (var item in Item.RepairableItems)
            {
                if (!item.Repairables.Any(r => r.IsBelowRepairThreshold) || !Awareness.Knows(character, Awareness.Kind.Device, item)) { continue; }
                if (!AIObjectiveRepairItems.IsValidTarget(item, character) || DamageControl.WaitsForPumps(item)) { continue; }
                if (item.Repairables.Any(r => r.CurrentFixer != null && r.CurrentFixer != character)) { continue; }
                // Skill too low for it (vanilla gate): the bot would only stand there.
                if (AIObjectiveRepairItems.GetTargetPriority(item, character, AIObjectiveRepairItems.RequiredSuccessFactor) <= 0f) { continue; }
                if (NeedsSkill(item, own)) { return false; }
                if (NeedsSkill(item, other)) { otherWaiting = true; }
            }
            return otherWaiting;
        }

        private static bool NeedsSkill(Item item, Identifier skill) =>
            item.Repairables.Any(r => r.RequiredSkills.Any(s => s.Identifier == skill));

        private static string SkillName(Identifier skill) => skill == Mechanical ? "機械" : skill == Electrical ? "電子" : skill.Value;

        private const double LeakHold = 180.0;
        private static readonly Dictionary<(Character, Gap), (int Count, double Last)> leakGiveUps = new Dictionary<(Character, Gap), (int, double)>();

        /// <summary>
        /// Leaks a bot gave up on are retried during damage control — except one it gave up on twice (no path to it,
        /// stuck on the way): that one waits <see cref="LeakHold"/> seconds, instead of the bot standing at the same
        /// spot again and again while the crew needs it elsewhere.
        /// </summary>
        private static void RetryLeaks(Character character, HashSet<Gap> ignored)
        {
            double now = Timing.TotalTime;
            if (leakGiveUps.Count > 512) { leakGiveUps.Clear(); }
            foreach (var gap in ignored.ToList())
            {
                var key = (character, gap);
                leakGiveUps.TryGetValue(key, out var g);
                if (g.Count >= 2)
                {
                    if (now - g.Last < LeakHold) { continue; }
                    leakGiveUps.Remove(key);
                    ignored.Remove(gap);
                    continue;
                }
                g.Count = now - g.Last > LeakHold ? 1 : g.Count + 1;
                g.Last = now;
                leakGiveUps[key] = g;
                if (g.Count >= 2)
                {
                    string where = gap.FlowTargetHull?.DisplayName.Value ?? (gap.linkedTo.FirstOrDefault() as Hull)?.DisplayName.Value ?? "艙外";
                    DebugConsole.NewMessage($"[CWP] {character.Name}：{where} 的破洞兩次都到不了 → {LeakHold / 60:0} 分鐘內不再派他去，先做別的", Color.Orange);
                    Speech.Say(character, Talk.Help, Topic.Damage, $"{where}的破洞我過不去，先做別的，誰能過去補一下？", $"cwpleak{gap.ID}", (float)LeakHold, crew: true);
                    continue;
                }
                ignored.Remove(gap);
            }
        }

        /// <summary>A leak the bot gave up on twice is held back a while (vanilla clears its ignore list on every reselect).</summary>
        internal static bool LeakHeld(Character character, Gap gap) =>
            character != null && gap != null && leakGiveUps.TryGetValue((character, gap), out var g) && g.Count >= 2 && Timing.TotalTime - g.Last < LeakHold;

        /// <summary>Vanilla's leak check (also used when scanning and reporting): a held-back leak isn't a target for that bot.</summary>
        public static void FixLeaksValidPostfix(Gap gap, Character character, ref bool __result)
        {
            if (__result && Config.IsAuthority && LeakHeld(character, gap)) { __result = false; }
        }

        private static HashSet<T> IgnoreList<T>(AIObjectiveLoop<T> loop)
        {
            var type = loop.GetType();
            if (!ignoreFields.TryGetValue(type, out var field))
            {
                field = AccessTools.Field(type, "ignoreList");
                ignoreFields[type] = field;
            }
            return field?.GetValue(loop) as HashSet<T>;
        }

        private static readonly Identifier MedicJob = "medicaldoctor".ToIdentifier();

        /// <summary>The bot's carry list; standing in for the medic, it also stocks the medic's medicine.</summary>
        internal static IReadOnlyList<CarryEntry> CarryFor(Character character, Profile profile)
        {
            if (character != WorldState.ActingMedic || !Config.JobProfiles.TryGetValue(MedicJob, out var medic) || medic == profile)
            {
                return profile.Carry;
            }
            return profile.Carry.Concat(medic.Carry.Where(e => IsMedical(e) && !profile.Carry.Any(c => c.Key == e.Key))).ToList();
        }

        /// <summary>A carried item list made of medicine (bandages, morphine…).</summary>
        internal static bool IsMedical(GearEntry entry)
        {
            if (entry is not CarryEntry) { return false; }
            if (!medicalCache.TryGetValue(entry, out bool medical))
            {
                medical = entry.ByTreatment || entry.Items.Any(id => ItemPrefab.Prefabs.Any(p => (p.Identifier == id || p.Tags.Contains(id)) && p.Tags.Contains(MedicalTag)));
                medicalCache[entry] = medical;
            }
            return medical;
        }

        private const double StockInterval = 10.0;
        private const double ShortNoteInterval = 300.0;

        private sealed class Stock
        {
            public double Until;
            public int Free;
            public int Lacking;
            public bool Short;
            public double Noted = double.NegativeInfinity;
        }

        private static readonly Dictionary<CarryEntry, Stock> stocks = new Dictionary<CarryEntry, Stock>();

        /// <summary>
        /// Supplies running short: with no more of an item left aboard than crewmates who have none, a bot that already
        /// carries one doesn't take more (the medic's spare bandages wait), so the last ones go round one each.
        /// </summary>
        private static bool LeaveForOthers(CarryEntry entry, double now)
        {
            if (!stocks.TryGetValue(entry, out var stock))
            {
                stock = new Stock();
                stocks[entry] = stock;
            }
            if (now >= stock.Until) { CountStock(entry, stock, now); }
            return stock.Short;
        }

        private static void CountStock(CarryEntry entry, Stock stock, double now)
        {
            stock.Until = now + StockInterval;
            stock.Free = 0;
            foreach (var item in Item.ItemList)
            {
                if (!entry.Matches(item) || item.Illegitimate) { continue; }
                var root = item.GetRootInventoryOwner();
                if (root is Character || !WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { continue; }
                stock.Free++;
            }
            stock.Lacking = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || Config.GetProfile(c) is not Profile profile) { continue; }
                if (CarryFor(c, profile).Any(e => WorldState.Holds(e.When) && e.SameNeed(entry) && CountCarried(c, e) == 0))
                {
                    stock.Lacking++;
                }
            }
            bool wasShort = stock.Short;
            stock.Short = stock.Lacking > 0 && stock.Free <= stock.Lacking;
            if (!stock.Short || wasShort || now < stock.Noted + ShortNoteInterval) { return; }
            stock.Noted = now;
            string left = stock.Free == 0 ? "船上已經沒有了（請補貨）" : $"船上只剩 {stock.Free} 件";
            DebugConsole.NewMessage($"[CWP] 物資吃緊：{entry.Key} {left}，{stock.Lacking} 人還沒有 → 已有的人先不多拿", Color.Orange);
        }

        private static void ApplyIdle(AIObjectiveManager manager, Character character, Profile profile)
        {
            var idle = manager.GetObjective<AIObjectiveIdle>();
            if (idle == null) { return; }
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

        // ---------- Loadout ----------

        public static int CountCarried(Character character, GearEntry entry) =>
            character.Inventory?.FindAllItems(entry.Matches, recursive: true).Count ?? 0;

        public static Item WornItem(Character character, WearEntry entry) =>
            character.Inventory?.GetItemInLimbSlot(entry.Slot);

        /// <summary>已穿 worn / 缺 missing / 佔用 slot taken by something else / 潛水裝 left alone.</summary>
        public static string DescribeWear(Character character, WearEntry entry)
        {
            string slot = entry.Slot.ToString().ToLowerInvariant();
            var worn = WornItem(character, entry);
            if (worn != null && entry.Matches(worn)) { return $"{slot}已穿"; }
            if (!WorldState.Holds(entry.When)) { return $"{slot}(不適用)"; }
            if (worn == null) { return $"{slot}缺"; }
            return DivingGear.IsDivingGear(worn) ? $"{slot}(潛水裝)" : $"{slot}(佔用:{worn.Name})";
        }

        private static bool NeedsFill(GearEntry entry, Item tool, out ItemContainer container)
        {
            container = tool.GetComponent<ItemContainer>();
            if (container?.Inventory == null || CompatibleFills(entry, container).Length == 0) { return false; }
            return !container.Inventory.AllItems.Any(i => entry.IsFill(i) && i.ConditionPercentage > entry.FillMin);
        }

        /// <summary>The fill ids/tags this particular tool can actually hold (e.g. fuel for a welder, batteries for an electric one).</summary>
        private static Identifier[] CompatibleFills(GearEntry entry, ItemContainer container)
        {
            var key = (entry, container.Item.Prefab.Identifier);
            if (!fillCache.TryGetValue(key, out var fills))
            {
                fills = entry.Fill
                    .Where(id => ItemPrefab.Prefabs.Any(p => (p.Identifier == id || p.Tags.Contains(id)) && container.CanBeContained(p)))
                    .ToArray();
                fillCache[key] = fills;
            }
            return fills;
        }

        private static float Measure(Character character, GearEntry entry, bool fill)
        {
            if (fill)
            {
                return character.Inventory.FindAllItems(entry.Matches, recursive: true).Count(tool => !NeedsFill(entry, tool, out _));
            }
            if (entry is WearEntry wear)
            {
                var worn = WornItem(character, wear);
                return worn != null && wear.Matches(worn) ? 1f : 0f;
            }
            return CountCarried(character, entry);
        }

        /// <summary>
        /// Wear / carry / keep-loaded needs, one managed objective at a time (highest priority first).
        /// Entries that made no progress wait a minute before being tried again.
        /// </summary>
        private static void EnsureLoadout(AIObjectiveManager manager, Character character, Profile profile, BotState state, double now)
        {
            // A reloaded config has new entries: the per-entry caches would only grow.
            if (cacheVersion != Config.Version)
            {
                cacheVersion = Config.Version;
                supplies.Clear();
                stocks.Clear();
            }
            Managed.Prune(manager);
            if (character.Inventory == null) { return; }

            foreach (var pair in state.Gear)
            {
                var gs = pair.Value;
                if (gs.Objective == null) { continue; }
                if (manager.Objectives.Contains(gs.Objective))
                {
                    // Already covered some other way (handed an item, picked up an equivalent): stop the trip to the cabinet.
                    if (!pair.Key.fill && pair.Key.entry is CarryEntry carried && CountCarried(character, carried) >= carried.Count)
                    {
                        manager.Objectives.Remove(gs.Objective);
                        gs.Objective = null;
                    }
                    continue;
                }
                gs.Objective = null;
                if (Measure(character, pair.Key.entry, pair.Key.fill) <= gs.MeasureAtStart)
                {
                    // 1, 2, 4, then 8 minutes between fruitless trips.
                    gs.NextTry = now + GearRetryInterval * (1 << Math.Min(gs.Failures, 3));
                    gs.Failures++;
                }
                else
                {
                    gs.Failures = 0;
                }
            }
            foreach (var pair in state.Upgrades)
            {
                var us = pair.Value;
                if (us.Objective == null || manager.Objectives.Contains(us.Objective)) { continue; }
                if (us.Target.GetRootInventoryOwner() == character) { FinishUpgrade(character, pair.Key, us, now); }
                else { us.Ignored[us.Target] = now + UpgradeIgnoreTime; }
                us.Objective = null;
                us.Target = null;
                us.Source = null;
            }
            Outfit.Settle(manager, character, now);
            Tidy.Settle(manager, character, now);

            WearCarried(character, profile, state, now);

            // Only restock aboard our own sub so bots never loot outposts or wrecks.
            if (!OnOwnSub(character)) { return; }
            if (DivingGear.Ensure(manager, character, now)) { return; }
            if (DivingGear.TryStowSuit(manager, character, now)) { return; }
            var carryList = CarryFor(character, profile);
            var current = Managed.Active(manager, out var currentInfo);
            if (current != null)
            {
                // Damage control defers restocking to the lowest priority; that mustn't keep the bot from grabbing medicine.
                bool deferred = DamageControl.Active && !currentInfo.Medical && currentInfo.Kind is GearKind.Carry or GearKind.Wear or GearKind.Return or GearKind.Stow;
                bool medicineDue = carryList.Any(e => IsMedical(e) && WorldState.Holds(e.When) && CountCarried(character, e) < e.Count &&
                    !(state.Gear.TryGetValue((e, false), out var due) && (due.Objective != null || now < due.NextTry)) && Aboard(e, false, now));
                if (!deferred || !medicineDue) { return; }
                manager.Objectives.Remove(current);
                Forget(character, current);
            }

            GearEntry best = null;
            bool bestFill = false;
            float bestPriority = float.NegativeInfinity;
            Item fillTool = null;
            ItemContainer fillContainer = null;

            void Consider(GearEntry entry, bool fill, float priority, Item tool = null, ItemContainer container = null)
            {
                if (priority <= bestPriority) { return; }
                if (state.Gear.TryGetValue((entry, fill), out var gs) && (gs.Objective != null || now < gs.NextTry)) { return; }
                best = entry;
                bestFill = fill;
                bestPriority = priority;
                fillTool = tool;
                fillContainer = container;
            }

            foreach (var entry in profile.Wear)
            {
                if (!WorldState.Holds(entry.When)) { continue; }
                var worn = WornItem(character, entry);
                if (worn != null && entry.Matches(worn)) { continue; }
                if (worn != null)
                {
                    // Never strip diving gear; only swap other things when allowed and they fit in the backpack.
                    if (DivingGear.IsDivingGear(worn) || !(entry.Replace || Outfit.Swappable(worn, character))) { continue; }
                    if (!worn.AllowedSlots.Contains(InvSlotType.Any) || !character.Inventory.IsAnySlotAvailable(worn)) { continue; }
                }
                if (!Aboard(entry, false, now)) { continue; }
                Consider(entry, false, entry.Priority);
            }
            CarryEntry blocked = null;
            float blockedPriority = float.NegativeInfinity;
            foreach (var entry in carryList)
            {
                if (!WorldState.Holds(entry.When)) { continue; }
                int have = CountCarried(character, entry);
                if (have >= entry.Count || (have > 0 && LeaveForOthers(entry, now)) || Escort.LeftBehind(character, entry)) { continue; }
                if (!Aboard(entry, false, now))
                {
                    if (have == 0) { Lending.Restock(character, entry, now); }
                    continue;
                }
                float priority = Managed.CarryPriority(entry.Priority, IsMedical(entry));
                // No backpack slot for it: vanilla would juggle it through the hands and drop things.
                if (!Tidy.HasRoom(character, entry))
                {
                    bool waiting = state.Gear.TryGetValue((entry, false), out var gs) && (gs.Objective != null || now < gs.NextTry);
                    if (!waiting && priority > blockedPriority)
                    {
                        blocked = entry;
                        blockedPriority = priority;
                    }
                    continue;
                }
                Consider(entry, false, priority);
            }
            foreach (var entry in profile.Carry.Cast<GearEntry>().Concat(profile.Wear))
            {
                if (entry.Fill.Length == 0 || !WorldState.Holds(entry.When)) { continue; }
                foreach (var tool in character.Inventory.FindAllItems(entry.Matches, recursive: true))
                {
                    if (!NeedsFill(entry, tool, out var container)) { continue; }
                    if (Aboard(entry, true, now)) { Consider(entry, true, entry.Priority - 1f, tool, container); }
                    break;
                }
            }

            // Swapping for a better tool or wearable ranks just below restocking/refilling the same entry.
            GearEntry upgradeEntry = null;
            UpgradeState upgradeState = null;
            foreach (var entry in profile.Carry.Cast<GearEntry>().Concat(profile.Wear))
            {
                float priority = entry.Priority - 2f;
                if (!(entry.Upgrade || Toolkit.IsFor(entry)) || priority <= bestPriority || !WorldState.Holds(entry.When)) { continue; }
                if (!state.Upgrades.TryGetValue(entry, out var us))
                {
                    us = new UpgradeState();
                    state.Upgrades[entry] = us;
                }
                if (us.Objective != null || now < us.NextTry) { continue; }
                // Through every item aboard: repair tools (every bot that carries some) less often.
                us.NextTry = now + (entry.Upgrade ? UpgradeScanInterval : UpgradeScanInterval * 3.0);
                var candidate = FindUpgrade(character, entry, us.Ignored, now);
                if (candidate == null) { continue; }
                us.Target = candidate;
                upgradeEntry = entry;
                upgradeState = us;
                bestPriority = priority;
            }
            if (upgradeEntry != null)
            {
                var target = upgradeState.Target;
                upgradeState.Source = target.ParentInventory;
                upgradeState.Objective = new AIObjectiveGetItem(character, target, manager, equip: false)
                {
                    AllowStealing = false,
                    SpeakIfFails = false,
                    AllowToFindDivingGear = false
                };
                bool wearing = upgradeEntry is WearEntry;
                Managed.Add(manager, upgradeState.Objective, new ManagedInfo(wearing ? GearKind.Wear : GearKind.Carry, $"{(wearing ? "換穿" : "換用")}{target.Name}", bestPriority, upgradeEntry.When));
                return;
            }
            // A restock waiting for room: put a stray item away first (ranked like the restock, capped).
            if (blocked != null && blockedPriority > bestPriority)
            {
                float tidy = Math.Max(Tidy.Settings.Priority, Math.Min(blockedPriority, Tidy.Settings.FullPriority));
                if (Tidy.TryStart(manager, character, profile, carryList, tidy, float.NegativeInfinity, full: true, now, out bool nothing)) { return; }
                if (nothing) { Tidy.NoteFull(character, blocked, now); }
            }
            if (Outfit.TryStart(manager, character, profile, bestPriority, now)) { return; }
            if (Tidy.TryStart(manager, character, profile, carryList, Tidy.Settings.Priority, bestPriority, full: false, now, out _)) { return; }
            if (Sidearm.TryStart(manager, character, bestPriority, now)) { return; }
            if (Recharge.TryStart(manager, character, bestPriority, now)) { return; }
            if (FloorSweep.TryStart(manager, character, bestPriority, now)) { return; }
            if (Storage.TryReshelve(manager, character, bestPriority, now)) { return; }
            if (best == null) { return; }

            AIObjective objective;
            ManagedInfo info;
            if (bestFill)
            {
                var fillEntry = best;
                objective = new AIObjectiveContainItem(character, CompatibleFills(fillEntry, fillContainer).ToImmutableHashSet(), fillContainer, manager)
                {
                    ItemCount = 1,
                    ConditionLevel = Math.Max(fillEntry.FillMin + 1f, 50f),
                    RemoveExistingWhenNecessary = true,
                    RemoveExistingPredicate = i => fillEntry.IsFill(i) && i.ConditionPercentage <= fillEntry.FillMin,
                    AllowToFindDivingGear = false
                };
                info = new ManagedInfo(GearKind.Fill, $"{fillTool.Name}←{string.Join("/", fillEntry.Fill)}", bestPriority, fillEntry.When);
            }
            else if (best is WearEntry wear)
            {
                objective = new AIObjectiveGetItem(character, wear.Items, manager, equip: true, checkInventory: true)
                {
                    ItemCount = 1,
                    AllowStealing = false,
                    SpeakIfFails = false,
                    AllowToFindDivingGear = false,
                    Wear = true,
                    EquipSlotType = wear.Slot,
                    ItemFilter = item => wear.FitsSlot(item) && IsRestockSource(item, character),
                    GetItemPriority = item => ScoreItem(wear, item)
                };
                info = new ManagedInfo(GearKind.Wear, wear.Key, bestPriority, wear.When);
            }
            else
            {
                var carry = best;
                objective = new AIObjectiveGetItem(character, carry.SearchIds, manager, equip: false, checkInventory: false)
                {
                    ItemCount = 1,
                    AllowStealing = false,
                    SpeakIfFails = false,
                    // Normally an item in a flooded room just waits; medicine (and anything during a flood) is worth suiting up for.
                    AllowToFindDivingGear = DamageControl.Flooding || IsMedical(carry),
                    ItemFilter = item => IsRestockSource(item, character),
                    GetItemPriority = item => ScoreItem(carry, item, character)
                };
                info = new ManagedInfo(GearKind.Carry, carry.Key, carry.Priority, carry.When) { Medical = IsMedical(carry) };
            }

            if (!state.Gear.TryGetValue((best, bestFill), out var chosen))
            {
                chosen = new GearState();
                state.Gear[(best, bestFill)] = chosen;
            }
            chosen.Objective = objective;
            chosen.MeasureAtStart = Measure(character, best, bestFill);
            Managed.Add(manager, objective, info);
        }

        internal static bool OnOwnSub(Character character) =>
            character.Submarine is Submarine sub && sub.TeamID == character.TeamID && !sub.Info.IsOutpost;

        /// <summary>A managed objective removed on purpose: retry in a minute without counting a fruitless trip.</summary>
        internal static void Forget(Character character, AIObjective objective)
        {
            if (objective == null || !states.TryGetValue(character, out var state)) { return; }
            foreach (var gs in state.Gear.Values.Where(g => g.Objective == objective))
            {
                gs.Objective = null;
                gs.NextTry = Timing.TotalTime + GearRetryInterval;
            }
            // An upgrade already picked up is still finished (and the old one put back) on the next pass.
            foreach (var us in state.Upgrades.Values.Where(u => u.Objective == objective && u.Target?.GetRootInventoryOwner() != character))
            {
                us.Objective = null;
                us.Target = null;
                us.Source = null;
            }
        }

        /// <summary>Loose items or items in containers on our own non-outpost sub; never from someone else's hands.</summary>
        internal static bool IsRestockSource(Item item, Character character)
        {
            // Cargo-mission items and outpost goods: vanilla bots of the crew never take them (stealing; delivery fails).
            if (item.Illegitimate) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character holder && holder != character) { return false; }
            var sub = item.Submarine ?? root?.Submarine;
            return sub != null && sub.TeamID == character.TeamID && !sub.Info.IsOutpost;
        }

        /// <summary>
        /// A strictly better-scoring item aboard than the worst one the bot needs to keep, or than the one it wears
        /// (a missing or different wearable is the normal fetch's job).
        /// </summary>
        private static Item FindUpgrade(Character character, GearEntry entry, Dictionary<Item, double> ignored, double now)
        {
            var wear = entry as WearEntry;
            float baseline;
            if (wear != null)
            {
                var worn = WornItem(character, wear);
                if (worn == null || !wear.Matches(worn)) { return null; }
                // Never take off diving gear or a bag/toolbelt with things in it for a better one.
                if (DivingGear.IsDivingGear(worn) || worn.OwnInventory != null) { return null; }
                baseline = ScoreItem(entry, worn);
            }
            else
            {
                int count = ((CarryEntry)entry).Count;
                var carried = character.Inventory.FindAllItems(entry.Matches, recursive: true);
                if (carried.Count < count) { return null; }
                baseline = carried.Select(i => ScoreItem(entry, i, character)).OrderByDescending(s => s).ElementAt(count - 1);
            }
            return Item.ItemList
                .Where(i => entry.Matches(i) && i.Condition > 0 && (wear == null || wear.FitsSlot(i)) && !(ignored.TryGetValue(i, out double until) && now < until))
                // A precious tool only when listed by its identifier (a tag match would bypass Precious.CheckItem).
                .Where(i => !Precious.IsPrecious(i) || entry.Items.Contains(i.Prefab.Identifier))
                .Where(i => i.GetRootInventoryOwner() != character && IsRestockSource(i, character))
                .Select(i => (item: i, score: ScoreItem(entry, i, character)))
                .Where(p => p.score > baseline + 0.01f)
                .OrderByDescending(p => p.score)
                .ThenBy(p => Vector2.DistanceSquared(p.item.WorldPosition, character.WorldPosition))
                .Select(p => p.item)
                .FirstOrDefault();
        }

        /// <summary>Puts the replaced (worst) item back where the new one came from; keeps it if that fails.</summary>
        private static void FinishUpgrade(Character character, GearEntry entry, UpgradeState us, double now)
        {
            if (entry is WearEntry wear)
            {
                FinishWearUpgrade(character, wear, us, now);
                return;
            }
            int count = ((CarryEntry)entry).Count;
            string message = $"[CWP] {character.Name} 換用較好的 {us.Target.Name}";
            Speech.Say(character, Talk.Chatter, Topic.Outfit, $"換用比較好的{us.Target.Name}。", "cwpupgrade", 120f);
            var carried = character.Inventory.FindAllItems(entry.Matches, recursive: true);
            if (carried.Count > count)
            {
                var old = carried.Where(i => i != us.Target).OrderBy(i => ScoreItem(entry, i, character)).First();
                if (us.Source?.Owner != null && !us.Source.Owner.Removed && us.Source.TryPutItem(old, character))
                {
                    message += $"，{old.Name} 放回原處";
                }
            }
            DebugConsole.NewMessage(message, Color.LightGreen);
        }

        /// <summary>Puts the fetched wearable on and the old one back where the new one came from.</summary>
        private static void FinishWearUpgrade(Character character, WearEntry wear, UpgradeState us, double now)
        {
            var old = WornItem(character, wear);
            if (old == us.Target) { return; }
            // Put on diving gear or a bag meanwhile: keep it, the better one goes back.
            if (old != null && (DivingGear.IsDivingGear(old) || old.OwnInventory != null))
            {
                us.Ignored[us.Target] = now + UpgradeIgnoreTime;
                bool back = us.Source?.Owner != null && !us.Source.Owner.Removed && us.Source.TryPutItem(us.Target, character);
                DebugConsole.NewMessage($"[CWP] {character.Name} 沒換 {us.Target.Name}（身上穿著 {old.Name}）{(back ? "，放回原處" : "")}", Color.Orange);
                return;
            }
            if (character.AIController is not HumanAIController ai ||
                !ai.TakeItem(us.Target, character.Inventory, equip: true, wear: true, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: false) ||
                WornItem(character, wear) != us.Target)
            {
                // Don't keep fetching the same one; put it back if possible.
                us.Ignored[us.Target] = now + UpgradeIgnoreTime;
                bool returned = us.Source?.Owner != null && !us.Source.Owner.Removed && us.Source.TryPutItem(us.Target, character);
                DebugConsole.NewMessage($"[CWP] {character.Name} 換不上 {us.Target.Name}（{DescribeWear(character, wear)}）{(returned ? "，放回原處" : "")}", Color.Orange);
                return;
            }
            string message = $"[CWP] {character.Name} 換穿較好的 {us.Target.Name}";
            Speech.Say(character, Talk.Chatter, Topic.Outfit, $"換上比較好的{us.Target.Name}。", "cwpupgrade", 120f);
            if (old != null && old.GetRootInventoryOwner() == character && us.Source?.Owner != null && !us.Source.Owner.Removed && us.Source.TryPutItem(old, character))
            {
                message += $"，{old.Name} 放回原處";
            }
            DebugConsole.NewMessage(message, Color.LightGreen);
        }

        private const double SupplyInterval = 15.0;
        private const double AbsentNoteInterval = 600.0;

        private sealed class Supply
        {
            public double Until;
            public bool Any;
            public double Noted = double.NegativeInfinity;
        }

        private static readonly Dictionary<(GearEntry entry, bool fill), Supply> supplies = new Dictionary<(GearEntry entry, bool fill), Supply>();

        /// <summary>A "none aboard" answer older than this is stale: nobody went looking since (they got one another way).</summary>
        private const double MissingStaleAfter = 120.0;

        /// <summary>
        /// What a loadout asked for and is still nowhere aboard (for the readiness check): looked for within the last
        /// couple of minutes, still none spare right now, and some managed bot still lacks it. A bot that took its body
        /// armour off for a diving suit used to leave "no body armour aboard" on the list for the rest of the round.
        /// </summary>
        internal static List<string> MissingSupplies()
        {
            double now = Timing.TotalTime;
            var result = new List<string>();
            foreach (var pair in supplies)
            {
                var (entry, fill) = pair.Key;
                if (pair.Value.Any || pair.Value.Until <= 0 || now > pair.Value.Until + MissingStaleAfter) { continue; }
                if (Item.ItemList.Any(i => Spare(entry, fill, i)) || !StillWanted(entry, fill)) { continue; }
                result.Add(fill ? Speech.Names(entry.Fill) : entry.Label);
            }
            return result.Distinct().ToList();
        }

        /// <summary>Some managed bot aboard still lacks this loadout entry (worn, carried or loaded into its tool).</summary>
        private static bool StillWanted(GearEntry entry, bool fill)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || !Config.IsManagedBot(c) || !OnOwnSub(c) || c.Inventory == null) { continue; }
                var profile = Config.GetProfile(c);
                if (profile == null || !WorldState.Holds(entry.When)) { continue; }
                if (fill)
                {
                    if (!profile.Carry.Cast<GearEntry>().Concat(profile.Wear).Contains(entry)) { continue; }
                    if (c.Inventory.FindAllItems(entry.Matches, recursive: true).Any(tool => NeedsFill(entry, tool, out _))) { return true; }
                    continue;
                }
                if (entry is WearEntry wear)
                {
                    if (!profile.Wear.Contains(wear)) { continue; }
                    var worn = WornItem(c, wear);
                    if (worn == null || !wear.Matches(worn)) { return true; }
                    continue;
                }
                if (entry is CarryEntry carry && CarryFor(c, profile).Contains(carry) && CountCarried(c, carry) < carry.Count) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Something for the entry lies aboard outside anyone's hands (rechecked every 15 s). Otherwise bots don't search
        /// the sub for it, e.g. a gunner's helmet trip every minute on a sub that carries none.
        /// </summary>
        internal static bool Aboard(GearEntry entry, bool fill, double now)
        {
            var key = (entry, fill);
            if (!supplies.TryGetValue(key, out var supply))
            {
                supply = new Supply();
                supplies[key] = supply;
            }
            if (now >= supply.Until)
            {
                supply.Until = now + SupplyInterval;
                supply.Any = Item.ItemList.Any(i => Spare(entry, fill, i));
            }
            if (!supply.Any && now >= supply.Noted + AbsentNoteInterval)
            {
                supply.Noted = now;
                string what = fill ? string.Join("/", entry.Fill)
                    : entry is WearEntry w ? $"{w.Slot.ToString().ToLowerInvariant()}：{string.Join(",", entry.Items)}" : entry.Key;
                DebugConsole.NewMessage($"[CWP] 船上沒有可用的 {what}（沒人拿著的）→ 先不去找，船上有了會自動拿", Color.Orange);
                Speech.Say(Speech.Anyone(), Talk.Chatter, Topic.Work, $"船上找不到能用的{(fill ? Speech.Names(entry.Fill) : entry.Label)}，有機會的話補一些上船。",
                    $"cwpnosupply{entry.Key}{fill}", 1800f, crew: true);
            }
            return supply.Any;
        }

        private static bool Spare(GearEntry entry, bool fill, Item item)
        {
            // A refill has to be one the fill objective accepts (ConditionLevel).
            if (fill ? !entry.IsFill(item) || item.ConditionPercentage < Math.Max(entry.FillMin + 1f, 50f) : !entry.Matches(item) || item.Condition <= 0f) { return false; }
            if (!fill && entry is WearEntry wear && !wear.FitsSlot(item)) { return false; }
            // A precious tool counts only when listed by its identifier.
            if (!fill && Precious.IsPrecious(item) && !entry.Items.Contains(item.Prefab.Identifier)) { return false; }
            if (item.Illegitimate) { return false; }
            var root = item.GetRootInventoryOwner();
            return root is not Character && WorldState.IsCrewSub(item.Submarine ?? root?.Submarine);
        }

        /// <summary>Earlier entries in the list dominate; prefer="value" ranks by price and quality instead.</summary>
        internal static float ScoreItem(GearEntry entry, Item item, Character bot = null)
        {
            if (entry.PreferValue)
            {
                float price = item.Prefab.DefaultPrice?.Price ?? 0;
                return 1f + price / 50f + item.Quality;
            }
            int index = Array.FindIndex(entry.Items, id => item.Prefab.Identifier == id || item.HasTag(id));
            // Affliction only (treats="burn"): the better the treatment, the higher (addictive ones a bit lower).
            if (entry.ByTreatment) { return entry.Matches(item) ? 1f + entry.TreatmentRank(item) / 10f : 0f; }
            // Equivalent treatments (treats="...") rank after everything listed.
            if (index < 0) { return entry.Matches(item) ? 0.5f : 0f; }
            return MathF.Pow(4f, entry.Items.Length - 1 - index) + Toolkit.Extra(bot, item);
        }

        /// <summary>
        /// A wanted wearable already in the bot's own inventory goes straight on. Fetching only brings it along, and
        /// vanilla never puts it back on once e.g. a diving mask took the slot. One entry per slot (highest priority).
        /// </summary>
        private static void WearCarried(Character character, Profile profile, BotState state, double now)
        {
            if (profile.Wear.Count == 0 || character.LockHands || character.IsIncapacitated || character.AIController is not HumanAIController ai) { return; }
            var claimed = new HashSet<InvSlotType>();
            foreach (var entry in profile.Wear.Where(e => WorldState.Holds(e.When)).OrderByDescending(e => e.Priority))
            {
                if (!claimed.Add(entry.Slot)) { continue; }
                var worn = WornItem(character, entry);
                if (worn != null && (entry.Matches(worn) || DivingGear.IsDivingGear(worn) || !(entry.Replace || Outfit.Swappable(worn, character)))) { continue; }
                if (state.EquipRetry.TryGetValue(entry, out double next) && now < next) { continue; }
                var item = character.Inventory.FindAllItems(i => entry.Matches(i) && entry.FitsSlot(i) && i.Condition > 0, recursive: true)
                    .OrderByDescending(i => ScoreItem(entry, i))
                    .FirstOrDefault();
                if (item == null) { continue; }
                if (ai.TakeItem(item, character.Inventory, equip: true, wear: true, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: false) &&
                    WornItem(character, entry) == item)
                {
                    state.EquipRetry.Remove(entry);
                    DebugConsole.NewMessage($"[CWP] {character.Name} 戴上身上的 {item.Name}{(worn != null ? $"（{worn.Name} 收進背包）" : "")}", Color.LightGreen);
                }
                else
                {
                    state.EquipRetry[entry] = now + GearRetryInterval;
                    DebugConsole.NewMessage($"[CWP] {character.Name} 無法戴上 {item.Name}（{DescribeWear(character, entry)}），60 秒後重試", Color.Orange);
                }
            }
        }
    }
}
