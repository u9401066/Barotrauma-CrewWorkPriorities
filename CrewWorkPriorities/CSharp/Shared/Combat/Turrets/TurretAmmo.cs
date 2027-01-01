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
    internal static partial class TurretAmmo
    {
        // A dry gunner waits for the runner; a loader given up on is retried while ammo is aboard. 2.22.2 M3: that runs
        // first inside Gunnery.TurretPolicyPrefix (one prefix on Turret.CrewAIOperate), no patch and no module of its own.

        /// <summary>A manned turret below this share of a full load (or with a spent loader) gets a runner.</summary>
        internal const float LowShare = 0.5f;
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
            public ItemContainer Loader;
            public bool Delivered;
            public bool PickedUp;
            public SupplyOrder Relay;
            public string Gun;
            /// <summary>2.21: its Errand lease expired (the runner hasn't been at it for the class's limit): dropped like a failed run.</summary>
            public bool Lapsed;
            /// <summary>This run can work without combat only while a board order still needs the post.</summary>
            public bool Preparation;
            /// <summary>2.22.7 (K4, jobswave2): the board lease it carries out (null: the old pick and its errand claim).</summary>
            public BoardLease Lease;
        }

        private sealed class State
        {
            public string Name;
            /// <summary>Loaded ammo as a share of a full load.</summary>
            public float Share;
            /// <summary>Nothing left to shoot (vanilla: no contained item above 0 condition).</summary>
            public bool Empty, HasLoader, Loaded;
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

        private static Dictionary<Item, State> states => Mine.states;
        private static Dictionary<Character, double> retries => Mine.retries;
        private static Dictionary<Identifier, (int fresh, int any)> spareCache => Mine.spareCache;
        private static HashSet<Item> loaders => Mine.loaders;
        private static HashSet<string> notes => Mine.notes;

        private static float RunPriority => Gunnery.Settings.CombatPriority - 0.1f;

        /// <summary>Empty with no ammo left aboard and nobody bringing any: no point manning it.</summary>
        public static bool IsDry(Item turret) =>
            states.TryGetValue(turret, out var s) && s.Empty && s.Leftover == 0 && RunOf(turret) == null;

        public static bool IsEmpty(Item turret) => states.TryGetValue(turret, out var s) && s.Empty;

        /// <summary>Every 2 s from <see cref="Gunnery.Update"/>, after the turrets were surveyed.</summary>
        public static void Update(Submarine mainSub, List<Gunnery.Gun> guns, double now, bool stations)
        {
            combat = WorldState.InCombat;
            Mine.preparing = stations && !combat;
            spareCache.Clear();
            loaders.Clear();
            foreach (var g in guns)
            {
                foreach (var loader in Loaders(g.Item)) { loaders.Add(loader.Item); }
            }
            foreach (var turret in states.Keys.Where(t => t.Removed || !guns.Any(g => g.Item == t)).ToList()) { states.Remove(turret); }
            PreciousRounds.Survey(guns);
            CheckRuns(now);
            if (!combat) { notes.RemoveWhere(k => !k.StartsWith("dry:")); }
            foreach (var g in guns)
            {
                if (!states.TryGetValue(g.Item, out var s)) { states[g.Item] = s = new State(); }
                s.Name = g.Name;
                Measure(g.Item, s, now);
                Notes(g, s);
            }
            PreciousRounds.Watch(guns, now);
            pending = null;
            // Combat reads the existing gunners before balancing. Preparation waits for this tick's confirmed posts.
            if (!combat) { return; }
            var gun = NextRun(guns);
            // 2.22.7 (K4, jobswave2): on the board the run is offered (TurretAmmo.Board.cs); off it the old pick sends someone.
            if (gun != null && ChoreBoard.On) { pending = gun; }
            // 2.22.9 recheck 2 (r2a-2): the old pick only with jobswave2 itself off (board off or isolated: vanilla).
            else if (gun != null && ChoreBoard.OldPick) { Send(mainSub, gun, states[gun.Item]); }
        }

        /// <summary>Only an active board may send a runner ahead of the first shot.</summary>
        internal static void PreparePosts(List<Gunnery.Gun> guns)
        {
            if (Mine.preparing && ChoreBoard.On) { pending = NextRun(guns); }
        }

        private static Gunnery.Gun NextRun(List<Gunnery.Gun> guns)
        {
            // 2.25.2: a player's gun that is empty gets a runner of its own beside the one under way.
            if (!Dispatching || Runs() >= 2) { return null; }
            bool second = AnyRun();
            // Crisis: every hand to damage control, the gunners reload themselves. 2.25.2 (fightback): not under fire, a gun
            // without ammunition ends nothing; the runner is one of the hands the balance counts.
            if (DamageControl.Level >= 2 && !Gunnery.Balanced) { return null; }
            // Manned, running low, fresh ammo aboard, and the gunner not already off reloading.
            return guns.Where(g => Needs(g) && g.Objective?.SubObjectives.Any() != true && RunOf(g.Item) == null && (!second || EmptyForPlayer(g.Item)))
                .OrderByDescending(g => states[g.Item].Empty).ThenByDescending(g => EmptyForPlayer(g.Item)).ThenByDescending(g => g.Threat).ThenBy(g => states[g.Item].Share).FirstOrDefault();
        }

        /// <summary>A run is under way or one of these guns needs one now (the balance under fire counts its hand).</summary>
        internal static bool WantsRunner(List<Gunnery.Gun> guns) => AnyRun() || (Dispatching && guns.Any(Needs));

        /// <summary>Read just this turret's linked loaders. An inspection must not dispatch, scan stores or change the runner's timer.</summary>
        private static (bool AnySpent, bool SpentLoader) ReadLoaders(Item turret, State s)
        {
            float load = 0f;
            int capacity = 0;
            bool empty = true, spentLoader = false, anySpent = false;
            float worst = float.MaxValue;
            s.Loader = null;
            s.Loaded = false;
            s.Slot = -1;
            foreach (var loader in Loaders(turret))
            {
                bool allSpent = true;
                for (int i = 0; i < loader.Capacity; i++)
                {
                    capacity++;
                    var it = loader.Inventory.GetItemAt(i);
                    float condition = it?.ConditionPercentage ?? 0f;
                    if (it != null && it.Condition > 0f)
                    {
                        empty = false;
                        if (loader.Item.Condition > 0f && it.HasIdentifierOrTags(loader.ContainableItemIdentifiers)) { s.Loaded = true; }
                    }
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
            s.HasLoader = capacity > 0;
            s.Empty = s.HasLoader && empty;
            return (anySpent, spentLoader);
        }

        /// <summary>Refresh the runner's state and stock only on the usual survey tick.</summary>
        private static void Measure(Item turret, State s, double now)
        {
            var (anySpent, spentLoader) = ReadLoaders(turret, s);
            if (s.Empty) { if (double.IsNaN(s.EmptySince)) { s.EmptySince = now; } }
            else { s.EmptySince = double.NaN; }
            if (!anySpent) { s.Refill = false; }
            else if (s.Share < LowShare || spentLoader || PreciousRounds.Calls(s.Loader) != null) { s.Refill = true; }
            if (s.Refill && !s.Empty && PreciousRounds.Waits(s.Loader)) { s.Refill = false; } // 2.26.0: only good rounds left to bring
            (s.Spare, s.Leftover) = s.Loader != null && (s.Empty || s.Refill) ? Spare(s.Loader) : (-1, -1);
        }

        private static void Notes(Gunnery.Gun g, State s)
        {
            string dry = $"dry:{g.Item.ID}";
            if (IsDry(g.Item))
            {
                if (combat) { TellNoAmmo(g, dry); }
                if (notes.Add(dry)) { Log($"[CWP] 彈藥：{g.Name} 沒彈藥了，船上也找不到備彈（暫不派人上這座砲塔）", Color.Orange); }
            }
            else { notes.Remove(dry); toldEmpty.Remove(dry); }
            string low = $"low:{g.Item.ID}";
            if (combat && s.Refill && !s.Empty && s.Spare == 0 && (g.Gunner != null || g.Busy))
            {
                TellNoAmmo(g, low);
                if (notes.Add(low)) { Log($"[CWP] 彈藥：{g.Name} 剩 {s.Share * 100f:0}%，船上找不到備彈", Color.Orange); }
            }
            else if (!s.Refill) { notes.Remove(low); toldEmpty.Remove(low); }
        }

        /// <summary>Drops finished or failed runs; a failed one keeps that turret without a runner for a while.</summary>
        private static void CheckRuns(double now)
        {
            foreach (var (turret, entry) in turretJobs)
            {
                if (entry.Job.State is not Run run) { continue; }
                var manager = ManagerOf(run.Bot);
                bool active = manager != null && manager.Objectives.Contains(run.Objective) && !run.Objective.Abandon;
                bool able = WorldState.IsAvailable(run.Bot) && manager != null;
                bool reassigned = able && (!Config.IsManagedBot(run.Bot) || Escort.HasActiveOrders(manager) || Facts.Reserved(run.Bot) || Gunnery.IsGunner(run.Bot) ||
                    (WorldState.IsCaregiver(run.Bot) && Gunnery.SeriousPatient()));
                bool recalled = run.Preparation && (!Dispatching || !ChoreBoard.On || turret.Removed ||
                    (!combat && !Gunnery.Guns.Any(g => g.Item == turret && Gunnery.SupplyPost(g))));
                if (active && able && !reassigned && !recalled && !run.Lapsed)
                {
                    ConsiderOrder(turret, run, underway: true);
                    continue;
                }
                entry.Job.State = null;
                string recall = recalled ? "整備解除或砲位撤回" : reassigned ? "另有任務" : null;
                LetGo(run, recall ?? "送彈結束");
                if (run.Objective.IsCompleted)
                {
                    if (run.Delivered) { Log($"[CWP] 彈藥：{run.Bot.Name} 已把彈藥裝進 {run.Gun}", Color.LightGreen); }
                    else { Journal.Note("戰備", $"{run.Gun} 已有彈藥，{run.Bot.Name} 結束送彈"); }
                    continue;
                }
                if (recall != null)
                {
                    if (active) { Executor.Trips.Drop(manager, run.Objective, TripEnd.Preempted, recall); }
                    Log($"[CWP] 彈藥：{run.Bot.Name} 停止送往 {run.Gun}（{recall}）", Color.LightBlue);
                    continue;
                }
                if (active) { manager.Objectives.Remove(run.Objective); }
                // 2.22.8 K5 (ROADMAP W5, <BoardFixes jobswave2>): on the board the failed runner is kept off this turret's run
                // by the failure memory (TurretRun, the same 20 s; Ref: Cooldowns.TurretRun) and another hand may go; off it
                // the turret has no runner for a while, as before.
                if (ChoreBoard.On) { FailMemory.Note(run.Bot, new WorkKey(WorkKind.Job, turret.ID, (int)ErrandSource.TurretAmmo), EndCause.TurretRun, now); }
                else if (states.TryGetValue(turret, out var s)) { s.NoRunnerUntil = now + RunCooldown; }
                string why = !WorldState.IsAvailable(run.Bot) ? "無法行動"
                    : !combat && !Mine.preparing ? "戰鬥結束"
                    : run.Objective.Abandon ? "找不到彈藥或到不了"
                    : run.Lapsed ? "一直在做別的，租約逾時"
                    : "改做更急的事";
                Log($"[CWP] 彈藥：{run.Bot.Name} 沒送到 {run.Gun}（{why}）{(combat ? "，砲手打完自己裝" : "")}", Color.Orange);
            }
        }

        /// <summary>
        /// Prefix of <see cref="Turret.CrewAIOperate"/>: a dry gunner stays at the periscope while the runner is on its
        /// way (up to <see cref="RunnerWait"/>); otherwise a loader it gave up on is retried while ammo is aboard.
        /// 2.22.2 M3: called first by <see cref="Gunnery.TurretPolicyPrefix"/> (its Harmony order was First).
        /// </summary>
        internal static bool CrewAIOperatePrefix(Turret __instance, Character character, AIObjectiveOperateItem objective, ref bool __result)
        {
            try
            {
                if (states.Count == 0 || character == null || !Config.Enabled || !Config.IsAuthority) { return true; }
                var turret = __instance.Item;
                if (!states.TryGetValue(turret, out var s) || !LiveEmpty(turret)) { return true; }
                double now = GameClock.Now;
                if (double.IsNaN(s.EmptySince)) { s.EmptySince = now; }
                if (RunOf(turret) is Run run && run.Bot != character && objective.CurrentSubObjective == null && now - s.EmptySince < RunnerWait)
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
                if (!IsSpare(it, ids)) { continue; }
                n.any++;
                if (it.ConditionPercentage >= Gunnery.Settings.LowAmmo) { n.fresh++; }
            }
            spareCache[key] = n;
            return n;
        }

        /// <summary>Recheck the actual slot even between survey ticks. Spare counts belong to the last survey of this loader.</summary>
        internal static (bool Loaded, string Detail) SupplyAt(Item turret)
        {
            var s = new State();
            ReadLoaders(turret, s);
            if (!s.HasLoader) { return (false, "裝填狀態未知"); }
            if (s.Loader != null && states.TryGetValue(turret, out var last) && last.Loader == s.Loader)
            {
                s.Leftover = last.Leftover;
                s.Spare = last.Spare;
            }
            string text = s.Loaded ? $"有彈 {s.Share * 100f:0}%" : s.Empty ? "空彈" : "無可用彈藥，檢查裝填口";
            if (RunOf(turret) is Run run && !run.Lapsed) { text += $"，{run.Bot.Name} 送彈中"; }
            else if (pending?.Item == turret) { text += "，送彈待派"; }
            else if (s.Leftover == 0) { text += "，無相容備彈"; }
            else if (s.Spare == 0) { text += "，備彈未達補給門檻"; }
            else if (!s.Loaded && !Gunnery.Settings.AmmoRunner) { text += "，送彈已關閉"; }
            return (s.Loaded, text);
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
            string running = !AnyRun() ? "" : $"｜送彈：{string.Join("、", turretJobs.Values.Where(e => e.Job.State is Run).Select(e => (Run)e.Job.State).Select(r => $"{r.Bot.Name}→{r.Gun}"))}";
            return $"｜彈藥 {list}{running}{(Gunnery.Settings.AmmoRunner ? "" : "（送彈已關閉）")}";
        }

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        private static float Distance(Character bot, Item target) =>
            Math.Abs(bot.WorldPosition.X - target.WorldPosition.X) + Math.Abs(bot.WorldPosition.Y - target.WorldPosition.Y) * 2f;

        private static void Log(string message, Color color) => CrewWorkPriorities.Log.Line(message, color);
    }
}
