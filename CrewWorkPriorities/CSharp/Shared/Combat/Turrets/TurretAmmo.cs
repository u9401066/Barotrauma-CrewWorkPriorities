using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Turret ammo in combat. Vanilla gunners reload only once every loader is empty, one item per trip, and after one
    /// failed trip ignore the loader and give the turret up. Here a free crewmate brings ammo to a manned turret running
    /// low (an empty slot filled, a spent box swapped) while the gunner keeps shooting; a dry gunner waits a little for
    /// that runner, then reloads itself. A turret that is empty with no ammo left aboard gets nobody posted to it.
    /// </summary>
    internal static class TurretAmmo
    {
        internal static Module Register() => new Module("砲塔送彈")
        {
            // A dry gunner waits for the runner; a loader given up on is retried while ammo is aboard.
            Patches = p => p.Patch(typeof(Turret), nameof(Turret.CrewAIOperate), typeof(TurretAmmo), prefix: nameof(CrewAIOperatePrefix), priority: Patcher.First)
        };

        /// <summary>A manned turret below this share of a full load (or with a spent loader) gets a runner.</summary>
        private const float LowShare = 0.5f;
        /// <summary>A dry gunner waits this long for the runner before reloading itself.</summary>
        private const double RunnerWait = 25.0;
        /// <summary>After a failed run no new runner for that turret this long (the gunner reloads itself).</summary>
        private const double RunCooldown = 20.0;
        /// <summary>A loader the gunner gave up on is retried at most this often while ammo is aboard.</summary>
        private const double RetryInterval = 15.0;
        private static readonly Identifier LoadItems = "loaditems".ToIdentifier();
        private static readonly Identifier AmmoSource = "turretammosource".ToIdentifier();
        private static readonly Identifier DepthChargeSource = "depthchargeammosource".ToIdentifier();
        private static readonly Identifier MechanicalSkill = "mechanical".ToIdentifier();
        private static readonly Identifier ElectricalSkill = "electrical".ToIdentifier();

        private sealed class Run
        {
            public Character Bot;
            public AIObjectiveContainItem Objective;
            public string Gun;
        }

        private sealed class State
        {
            public string Name;
            /// <summary>Loaded ammo as a share of a full load.</summary>
            public float Share;
            /// <summary>Nothing left to shoot (vanilla: no contained item above 0 condition).</summary>
            public bool Empty;
            /// <summary>Fresh ammo aboard for this turret (-1: not counted).</summary>
            public int Spare = -1;
            /// <summary>Any ammo aboard with something left in it (-1: not counted).</summary>
            public int Leftover = -1;
            public double EmptySince = double.NaN;
            public double NoRunnerUntil;
            /// <summary>Topping up: runs continue until no slot is spent.</summary>
            public bool Refill;
            public ItemContainer Loader;
            public int Slot = -1;
        }

        private static readonly Dictionary<Item, Run> runs = new Dictionary<Item, Run>();
        private static readonly Dictionary<Item, State> states = new Dictionary<Item, State>();
        private static readonly Dictionary<Character, double> retries = new Dictionary<Character, double>();
        private static readonly Dictionary<Identifier, (int fresh, int any)> spareCache = new Dictionary<Identifier, (int fresh, int any)>();
        private static readonly HashSet<Item> loaders = new HashSet<Item>();
        private static readonly HashSet<string> notes = new HashSet<string>();

        public static void Reset()
        {
            runs.Clear();
            states.Clear();
            retries.Clear();
            spareCache.Clear();
            loaders.Clear();
            notes.Clear();
        }

        private static float RunPriority => Gunnery.Settings.CombatPriority - 0.1f;

        /// <summary>Empty with no ammo left aboard and nobody bringing any: no point manning it.</summary>
        public static bool IsDry(Item turret) =>
            states.TryGetValue(turret, out var s) && s.Empty && s.Leftover == 0 && !runs.ContainsKey(turret);

        public static bool IsEmpty(Item turret) => states.TryGetValue(turret, out var s) && s.Empty;

        /// <summary>Every 2 s from <see cref="Gunnery.Update"/>, after the turrets were surveyed.</summary>
        public static void Update(Submarine mainSub, List<Gunnery.Gun> guns, double now)
        {
            spareCache.Clear();
            loaders.Clear();
            foreach (var g in guns)
            {
                foreach (var loader in Loaders(g.Item)) { loaders.Add(loader.Item); }
            }
            foreach (var turret in states.Keys.Where(t => t.Removed || !guns.Any(g => g.Item == t)).ToList()) { states.Remove(turret); }
            CheckRuns(now);
            if (!WorldState.InCombat) { notes.RemoveWhere(k => !k.StartsWith("dry:")); }
            foreach (var g in guns)
            {
                if (!states.TryGetValue(g.Item, out var s)) { states[g.Item] = s = new State(); }
                s.Name = g.Name;
                Measure(g.Item, s, now);
                Notes(g, s);
            }
            if (!Gunnery.Settings.AmmoRunner || !WorldState.InCombat || runs.Count > 0) { return; }
            // Crisis: every hand to damage control, the gunners reload themselves.
            if (DamageControl.Level >= 2) { return; }
            // Manned, running low, fresh ammo aboard, and the gunner not already off reloading.
            var gun = guns.Where(g => (g.Gunner != null || g.Busy) && states[g.Item] is State s && s.Refill && s.Loader != null && s.Spare > 0 &&
                    now >= s.NoRunnerUntil && g.Objective?.SubObjectives.Any() != true)
                .OrderByDescending(g => states[g.Item].Empty).ThenByDescending(g => g.Threat).ThenBy(g => states[g.Item].Share).FirstOrDefault();
            if (gun != null) { Send(mainSub, gun, states[gun.Item]); }
        }

        /// <summary>Load share, empty, the slot most in need and the spare ammo aboard.</summary>
        private static void Measure(Item turret, State s, double now)
        {
            float load = 0f;
            int capacity = 0;
            bool empty = true, spentLoader = false, anySpent = false;
            float worst = float.MaxValue;
            s.Loader = null;
            s.Slot = -1;
            foreach (var loader in Loaders(turret))
            {
                bool allSpent = true;
                for (int i = 0; i < loader.Capacity; i++)
                {
                    capacity++;
                    var it = loader.Inventory.GetItemAt(i);
                    float condition = it?.ConditionPercentage ?? 0f;
                    if (it != null && it.Condition > 0f) { empty = false; }
                    load += Math.Min(condition, 100f) / 100f;
                    if (it != null && condition >= Gunnery.Settings.LowAmmo)
                    {
                        allSpent = false;
                        continue;
                    }
                    anySpent = true;
                    // An empty slot first, then the most spent box.
                    float need = it == null ? -1f : condition;
                    if (need < worst && loader.Item.Condition > 0f)
                    {
                        worst = need;
                        s.Loader = loader;
                        s.Slot = i;
                    }
                }
                if (allSpent) { spentLoader = true; }
            }
            s.Share = capacity == 0 ? 1f : load / capacity;
            s.Empty = capacity > 0 && empty;
            if (s.Empty) { if (double.IsNaN(s.EmptySince)) { s.EmptySince = now; } }
            else { s.EmptySince = double.NaN; }
            if (!anySpent) { s.Refill = false; }
            else if (s.Share < LowShare || spentLoader) { s.Refill = true; }
            (s.Spare, s.Leftover) = s.Loader != null && (s.Empty || s.Refill) ? Spare(s.Loader) : (-1, -1);
        }

        private static void Notes(Gunnery.Gun g, State s)
        {
            string dry = $"dry:{g.Item.ID}";
            if (IsDry(g.Item))
            {
                if (notes.Add(dry)) { Log($"[CWP] 彈藥：{g.Name} 沒彈藥了，船上也找不到備彈（暫不派人上這座砲塔）", Color.Orange); }
            }
            else { notes.Remove(dry); }
            string low = $"low:{g.Item.ID}";
            if (WorldState.InCombat && s.Refill && !s.Empty && s.Spare == 0 && (g.Gunner != null || g.Busy))
            {
                if (notes.Add(low)) { Log($"[CWP] 彈藥：{g.Name} 剩 {s.Share * 100f:0}%，船上找不到備彈", Color.Orange); }
            }
            else if (!s.Refill) { notes.Remove(low); }
        }

        /// <summary>Drops finished or failed runs; a failed one keeps that turret without a runner for a while.</summary>
        private static void CheckRuns(double now)
        {
            foreach (var (turret, run) in runs.ToList())
            {
                var manager = ManagerOf(run.Bot);
                bool active = manager != null && manager.Objectives.Contains(run.Objective) && !run.Objective.Abandon;
                bool able = WorldState.IsAvailable(run.Bot) && manager != null && !Escort.HasActiveOrders(manager);
                if (active && able) { continue; }
                runs.Remove(turret);
                if (run.Objective.IsCompleted)
                {
                    Log($"[CWP] 彈藥：{run.Bot.Name} 已把彈藥裝進 {run.Gun}", Color.LightGreen);
                    continue;
                }
                if (active) { manager.Objectives.Remove(run.Objective); }
                if (states.TryGetValue(turret, out var s)) { s.NoRunnerUntil = now + RunCooldown; }
                string why = !WorldState.IsAvailable(run.Bot) ? "無法行動"
                    : Escort.HasActiveOrders(manager) ? "收到玩家指令"
                    : !WorldState.InCombat ? "戰鬥結束"
                    : run.Objective.Abandon ? "找不到彈藥或到不了"
                    : "改做更急的事";
                Log($"[CWP] 彈藥：{run.Bot.Name} 沒送到 {run.Gun}（{why}）{(WorldState.InCombat ? "，砲手打完自己裝" : "")}", Color.Orange);
            }
        }

        private static void Send(Submarine mainSub, Gunnery.Gun gun, State s)
        {
            var loader = s.Loader;
            var bot = PickRunner(mainSub, loader);
            if (bot == null)
            {
                string key = $"none:{gun.Item.ID}";
                if (notes.Add(key)) { Log($"[CWP] 彈藥：{gun.Name} 剩 {s.Share * 100f:0}%，沒人有空送，砲手打完自己裝", Color.Orange); }
                return;
            }
            notes.Remove($"none:{gun.Item.ID}");
            var manager = ManagerOf(bot);
            // A lower-ranked fetch (restocking) waits; the game keeps one contain task per bot.
            var current = Managed.Active(manager, out _);
            if (current != null)
            {
                manager.Objectives.Remove(current);
                TaskSpawner.Forget(bot, current);
            }
            float low = Gunnery.Settings.LowAmmo;
            int slot = s.Slot;
            var objective = new AIObjectiveContainItem(bot, loader.ContainableItemIdentifiers, loader, manager)
            {
                ItemCount = 1,
                TargetSlot = slot,
                ConditionLevel = low,
                Equip = true,
                RemoveEmpty = true,
                // Only the spent box in the target slot makes room.
                RemoveExistingWhenNecessary = true,
                RemoveExistingPredicate = i => i.ConditionPercentage < low && loader.Inventory.GetItemAt(slot) == i,
                RemoveMax = 1,
                // Never robs another loader of the same kind.
                ignoredContainerIdentifiers = ImmutableHashSet.Create(loader.Item.Prefab.Identifier)
            };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Load, gun.Name, RunPriority, Cond.Combat));
            if (!manager.Objectives.Contains(objective)) { return; }
            runs[gun.Item] = new Run { Bot = bot, Objective = objective, Gun = gun.Name };
            string who = gun.Gunner?.Name ?? "砲手";
            Log($"[CWP] 彈藥：{bot.Name} 送彈藥到 {gun.Name}（剩 {s.Share * 100f:0}%，船上備彈 {s.Spare}，{who} 繼續射擊）", Color.LightBlue);
            Speech.Say(bot, Talk.Report, Topic.Ammo, $"我去幫{gun.Item.Name}補彈藥！", "cwpammo", 15f, fresh: true);
        }

        /// <summary>
        /// A free hand: not a gunner, no orders, not fighting fire, helping a crewmate, cutting itself free or on
        /// anything ranked above the run. Ranked by loading in its profile, distance, not the medic, not a repair specialist.
        /// </summary>
        private static Character PickRunner(Submarine mainSub, ItemContainer loader)
        {
            Character best = null;
            float bestScore = float.MinValue;
            float priority = RunPriority;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsAboard(c, mainSub)) { continue; }
                if (c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                if (Escort.HasActiveOrders(manager) || Gunnery.IsGunner(c) || FireFighting.IsAssigned(c) || BuddyAid.IsHelping(c) || SelfRescue.IsBreaching(c) || OutsideRescue.IsRescuer(c)) { continue; }
                if (!loader.Item.IsInteractable(c)) { continue; }
                var current = manager.CurrentObjective;
                if (current is AIObjectiveCombat || (current != null && current.Priority >= priority)) { continue; }
                // Survival gear, medicine and anything ranked above the run stay.
                if (Managed.Active(manager, out var busy) != null && (busy.Kind == GearKind.Dive || busy.Medical || Managed.PriorityFor(busy) >= priority)) { continue; }
                var profile = Config.GetProfile(c);
                float score = (profile != null && profile.Tasks.Any(t => t.Order == LoadItems) ? 15f : 0f)
                    - Math.Min(Distance(c, loader.Item) / 100f, 25f)
                    - (WorldState.IsCaregiver(c) ? 20f : 0f)
                    - 0.25f * Math.Max(c.GetSkillLevel(MechanicalSkill), c.GetSkillLevel(ElectricalSkill));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>
        /// Prefix of <see cref="Turret.CrewAIOperate"/>: a dry gunner stays at the periscope while the runner is on its
        /// way (up to <see cref="RunnerWait"/>); otherwise a loader it gave up on is retried while ammo is aboard.
        /// </summary>
        public static bool CrewAIOperatePrefix(Turret __instance, Character character, AIObjectiveOperateItem objective, ref bool __result)
        {
            try
            {
                if (states.Count == 0 || character == null || !Config.Enabled || !Config.IsAuthority) { return true; }
                var turret = __instance.Item;
                if (!states.TryGetValue(turret, out var s) || !LiveEmpty(turret)) { return true; }
                double now = Timing.TotalTime;
                if (double.IsNaN(s.EmptySince)) { s.EmptySince = now; }
                if (runs.TryGetValue(turret, out var run) && run.Bot != character && !objective.SubObjectives.Any() && now - s.EmptySince < RunnerWait)
                {
                    // Still the gunner (vanilla sets it first thing; skipped here): an automatic turret doesn't take over meanwhile.
                    __instance.User = character;
                    __result = false;
                    return false;
                }
                if (s.Leftover > 0 && Config.IsManagedBot(character)) { Retry(character, turret, now); }
            }
            catch (Exception e) { ModLog.Error("Turret.CrewAIOperate", e); }
            return true;
        }

        /// <summary>
        /// Vanilla ignores a loader for good after one failed reload, then reports it can't load the turret and gives it
        /// up. While ammo is aboard the gunner gets another try (at most every <see cref="RetryInterval"/> seconds).
        /// </summary>
        private static void Retry(Character character, Item turret, double now)
        {
            if (character.AIController is not HumanAIController ai || ai.IgnoredItems.Count == 0) { return; }
            if (retries.TryGetValue(character, out double last) && now - last < RetryInterval) { return; }
            int removed = 0;
            foreach (var loader in Loaders(turret)) { removed += ai.IgnoredItems.RemoveAll(i => i == loader.Item); }
            if (removed == 0) { return; }
            retries[character] = now;
            Log($"[CWP] 彈藥：{character.Name} 再試一次裝填 {states[turret].Name}（原版裝填失敗一次就放棄）", Color.LightBlue);
        }

        /// <summary>Lets a gunner that lost its post over ammo try the loaders again next time.</summary>
        public static void Forgive(Character character, Item turret)
        {
            if (character?.AIController is not HumanAIController ai || !states.TryGetValue(turret, out var s) || s.Leftover == 0) { return; }
            foreach (var loader in Loaders(turret)) { ai.IgnoredItems.RemoveAll(i => i == loader.Item); }
        }

        private static bool LiveEmpty(Item turret)
        {
            bool any = false;
            foreach (var loader in Loaders(turret))
            {
                any = true;
                foreach (var it in loader.Inventory.AllItems)
                {
                    if (it.Condition > 0f) { return false; }
                }
            }
            return any;
        }

        /// <summary>The ammo containers linked to the turret (as vanilla finds them).</summary>
        internal static IEnumerable<ItemContainer> Loaders(Item turret)
        {
            foreach (var e in turret.linkedTo)
            {
                if (e is not Item item || item.Removed || !turret.Prefab.IsLinkAllowed(item.Prefab)) { continue; }
                if (item.GetComponent<ItemContainer>() is ItemContainer c && c.Capacity > 0 && !c.ContainableItemIdentifiers.IsEmpty) { yield return c; }
            }
        }

        /// <summary>
        /// Ammo for this kind of loader aboard our subs, not already in a turret loader nor in a player's or a
        /// stranger's hands: fresh (at least lowammo %, what a runner takes) and any with something left.
        /// </summary>
        private static (int fresh, int any) Spare(ItemContainer loader)
        {
            var key = loader.Item.Prefab.Identifier;
            if (spareCache.TryGetValue(key, out var n)) { return n; }
            var ids = loader.ContainableItemIdentifiers;
            foreach (var it in Item.ItemList)
            {
                if (it.Removed || it.Condition <= 0f || it.Illegitimate || !it.HasIdentifierOrTags(ids)) { continue; }
                if (it.Container is Item parent && (loaders.Contains(parent) || parent.HasTag(AmmoSource) || parent.HasTag(DepthChargeSource))) { continue; }
                var root = it.GetRootInventoryOwner();
                if (root is Character holder && (!holder.IsBot || holder.IsDead || !holder.IsOnPlayerTeam)) { continue; }
                if (!WorldState.IsCrewSub(it.Submarine ?? root?.Submarine)) { continue; }
                n.any++;
                if (it.ConditionPercentage >= Gunnery.Settings.LowAmmo) { n.fresh++; }
            }
            spareCache[key] = n;
            return n;
        }

        public static string Summary(List<Gunnery.Gun> guns)
        {
            if (states.Count == 0) { return ""; }
            string list = string.Join("、", guns.Where(g => states.ContainsKey(g.Item)).Select(g =>
            {
                var s = states[g.Item];
                string spare = s.Spare < 0 ? "" : s.Spare == 0 ? " 沒備彈" : $" 備彈 {s.Spare}";
                return $"{g.Name} {s.Share * 100f:0}%{spare}";
            }));
            string running = runs.Count == 0 ? "" : $"｜送彈：{string.Join("、", runs.Values.Select(r => $"{r.Bot.Name}→{r.Gun}"))}";
            return $"｜彈藥 {list}{running}{(Gunnery.Settings.AmmoRunner ? "" : "（送彈已關閉）")}";
        }

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        private static float Distance(Character bot, Item target) =>
            Math.Abs(bot.WorldPosition.X - target.WorldPosition.X) + Math.Abs(bot.WorldPosition.Y - target.WorldPosition.Y) * 2f;

        private static void Log(string message, Color color) => DebugConsole.NewMessage(message, color);
    }
}
