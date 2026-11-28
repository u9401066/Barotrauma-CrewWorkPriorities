using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Boarding response: when hostiles get inside, hands the sub's spare weapons to bots with an
    /// &lt;Arm&gt; entry (lowest rank first, then highest weapons skill), tops up their ammo and,
    /// once it has been quiet for a while, puts issued weapons back where they were taken from.
    /// </summary>
    internal static class Armory
    {
        /// <summary>&lt;Armory&gt; (and the &lt;Weapon&gt; rules inside it or at the top level).</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Weapons below this combat value aren't handed out.</summary>
            public static float MinCombat = 30f;
            public static float ReturnAfter = 60f;
            public static float ReturnPriority = 20f;
            /// <summary>Manual mapping for weapons the automatic recognition gets wrong (mostly modded ones).</summary>
            public static List<WeaponRule> WeaponRules = new List<WeaponRule>();

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                MinCombat = Math.Max(0f, r.Float("mincombat", 30f));
                ReturnAfter = r.Float("returnafter", 60f);
                ReturnPriority = r.Priority("returnpriority", 20f);
                var rules = new List<WeaponRule>();
                foreach (var w in r.Children("weapon").Concat(Config.Children(r.Root, "weapon")))
                {
                    var rule = ParseRule(w, r.Warnings);
                    if (rule != null) { rules.Add(rule); }
                }
                WeaponRules = rules;
                Weapons.Reset();
            }

            private static WeaponRule ParseRule(XElement w, List<string> warnings)
            {
                var items = Config.SplitIds(w.Attribute("items")?.Value).ToArray();
                if (items.Length == 0)
                {
                    warnings.Add("<Weapon> 缺少 items");
                    return null;
                }
                Config.WarnUnknownItems(items, "Armory", "Weapon", warnings);
                var rule = new WeaponRule { Items = items };
                if (Config.GetNullableBool(w, "exclude") == true) { rule.Include = false; }
                else if (Config.GetNullableBool(w, "weapon") is bool include) { rule.Include = include; }
                float score = Config.GetFloat(w, "score", float.NaN);
                if (!float.IsNaN(score)) { rule.Score = Math.Max(0f, score); }
                var ammo = Config.SplitIds(w.Attribute("ammo")?.Value).ToArray();
                if (ammo.Length > 0)
                {
                    Config.WarnUnknownItems(ammo, "Armory", "Weapon ammo", warnings);
                    rule.Ammo = ammo;
                }
                return rule;
            }
        }

        private const double PlanInterval = 1.0;
        private const double FailCooldown = 60.0;
        private const double AmmoRetry = 30.0;
        private const double ReturnRetry = 30.0;
        private const int MaxReturnAttempts = 3;
        private const float LoadedBonus = 3f;
        /// <summary>Per carried stack of ammo the bot has or can get (up to 3).</summary>
        private const float AmmoSupplyBonus = 2f;
        /// <summary>A held gun that is empty with nothing to reload it: anything usable beats it.</summary>
        private const float UselessScore = 0.5f;
        private const float AmmoPriorityOffset = 0.25f;

        private static readonly Identifier WeaponsSkill = "weapons".ToIdentifier();
        private static readonly Identifier DontTakeItems = "donttakeitems".ToIdentifier();
        private static readonly InvSlotType[] LimbSlots =
        {
            InvSlotType.Bag, InvSlotType.Head, InvSlotType.InnerClothes, InvSlotType.OuterClothes, InvSlotType.Headset, InvSlotType.Card
        };

        private sealed class Pending
        {
            public AIObjective Objective;
            public Item Weapon;
            public ItemContainer Origin;
            public bool Keep;
        }

        private sealed class Issue
        {
            public Character Bot;
            public ItemContainer Origin;
            public AIObjective Objective;
            public int Attempts;
            public double NextTry;
        }

        private sealed class AmmoState
        {
            public AIObjective Objective;
            public float UnitsAtStart;
            public double NextTry;
        }

        private static double nextPlan;
        private static bool wasBoarded;
        private static readonly Dictionary<Character, Pending> pending = new Dictionary<Character, Pending>();
        private static readonly Dictionary<Item, Issue> issued = new Dictionary<Item, Issue>();

        internal static bool IsIssued(Item item) => issued.ContainsKey(item);
        private static readonly Dictionary<(Character, Item), double> failed = new Dictionary<(Character, Item), double>();
        private static readonly Dictionary<Character, AmmoState> ammo = new Dictionary<Character, AmmoState>();
        private static readonly Dictionary<Character, string> shortfalls = new Dictionary<Character, string>();
        private static readonly HashSet<Character> reported = new HashSet<Character>();

        public static int SpareWeapons { get; private set; }
        public static int LockedWeapons { get; private set; }

        public static void Reset()
        {
            nextPlan = 0;
            wasBoarded = false;
            pending.Clear();
            issued.Clear();
            failed.Clear();
            ammo.Clear();
            shortfalls.Clear();
            reported.Clear();
            SpareWeapons = 0;
            LockedWeapons = 0;
            handovers.Clear();
            lockedAnnounced = false;
            supplyCache.Clear();
        }

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        /// <summary>Husks aboard: melee means infection, so getting a gun beats the bot's other work (the medic's included).</summary>
        internal static bool HuskBoarding => WorldState.Intruders.Any(Husks.IsHusk);

        private static float ArmPriority(ArmEntry arm) => HuskBoarding ? Math.Max(arm.Priority, Config.DefaultArmPriority) : arm.Priority;

        public static void Update()
        {
            if (!Config.Enabled || !Settings.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextPlan) { return; }
            nextPlan = now + PlanInterval;

            WorldState.Refresh();
            Settle(now);
            bool boarded = WorldState.Boarded;
            if (boarded != wasBoarded)
            {
                wasBoarded = boarded;
                if (boarded)
                {
                    string who = string.Join(", ", WorldState.Intruders.Take(5).Select(c => c.DisplayName));
                    DebugConsole.NewMessage($"[CWP] 入侵警報：船內有 {WorldState.Intruders.Count} 個敵人（{who}），開始配發武器", Color.Orange);
                }
                else
                {
                    shortfalls.Clear();
                    reported.Clear();
                    lockedAnnounced = false;
                    DebugConsole.NewMessage(Settings.ReturnAfter >= 0
                        ? $"[CWP] 入侵解除，{Settings.ReturnAfter:0} 秒內沒有新敵人就歸還配發的武器（{issued.Count} 把）"
                        : "[CWP] 入侵解除", Color.LightGreen);
                }
            }

            if (boarded) { Distribute(now); }
            else if (Settings.ReturnAfter >= 0 && now - WorldState.LastBoardedTime >= Settings.ReturnAfter) { ReturnWeapons(now); }
        }

        // ---------- bookkeeping ----------

        private static void Settle(double now)
        {
            foreach (var pair in pending.ToList())
            {
                var bot = pair.Key;
                var p = pair.Value;
                var manager = ManagerOf(bot);
                if (manager != null && !bot.IsDead && manager.Objectives.Contains(p.Objective)) { continue; }
                pending.Remove(bot);
                if (bot.Removed || bot.IsDead || p.Weapon.Removed) { continue; }
                if (p.Weapon.GetRootInventoryOwner() == bot)
                {
                    if (!p.Keep && p.Origin?.Item != null && !issued.ContainsKey(p.Weapon))
                    {
                        issued[p.Weapon] = new Issue { Bot = bot, Origin = p.Origin };
                    }
                }
                else if (p.Objective.Abandon)
                {
                    failed[(bot, p.Weapon)] = now + FailCooldown;
                    DebugConsole.NewMessage($"[CWP] {bot.Name} 沒拿到 {p.Weapon.Name}（路線不通或被上鎖？），改找其他武器", Color.Orange);
                }
                else
                {
                    // Taken off the queue by something more urgent (suiting up for the flood): not the weapon's fault.
                    DebugConsole.NewMessage($"[CWP] {bot.Name} 領 {p.Weapon.Name} 被更急的事打斷 → 稍後重新配發", Color.LightBlue);
                }
            }
            foreach (var key in failed.Where(f => f.Value <= now).Select(f => f.Key).ToList()) { failed.Remove(key); }
            SettleHandovers(now);
            foreach (var bot in ammo.Keys.Where(c => c.Removed || c.IsDead).ToList()) { ammo.Remove(bot); }
        }

        // ---------- arming ----------

        private static void Distribute(double now)
        {
            var bots = new List<(Character bot, ArmEntry arm, AIObjectiveManager manager)>();
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.Inventory == null || !WorldState.IsAvailable(c) || !WorldState.IsCrewSub(c.Submarine)) { continue; }
                var arm = Config.GetProfile(c)?.Arm;
                var manager = ManagerOf(c);
                if (arm == null || manager == null) { continue; }
                if (Escort.HasActiveOrders(manager))
                {
                    shortfalls[c] = "執行玩家指令中，不自動配發";
                    continue;
                }
                bots.Add((c, arm, manager));
            }
            bots.Sort((a, b) => a.arm.Rank != b.arm.Rank
                ? a.arm.Rank.CompareTo(b.arm.Rank)
                : b.bot.GetSkillLevel(WeaponsSkill).CompareTo(a.bot.GetSkillLevel(WeaponsSkill)));

            var reserved = new HashSet<Item>(pending.Values.Select(p => p.Weapon).Concat(handovers.Values.Select(h => h.Weapon)));
            var pool = Item.ItemList.Where(i => !reserved.Contains(i) && IsLoose(i)).ToList();
            var locked = new HashSet<Item>();

            // Pass 0 arms everyone who has nothing; pass 1 hands out upgrades with what is left.
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var (bot, arm, manager) in bots)
                {
                    if (pending.ContainsKey(bot)) { continue; }
                    var held = BestHeld(bot, arm, out float heldScore);
                    if ((pass == 0) != (held == null)) { continue; }
                    // A more urgent CWP errand (e.g. a medic restocking) finishes first; retried next plan.
                    if (Managed.Active(manager, out var busy) != null && busy.Kind != GearKind.Ammo && busy.Kind != GearKind.Arm && Managed.PriorityFor(busy) >= ArmPriority(arm)) { continue; }
                    if (handovers.ContainsKey(bot) || handovers.Values.Any(h => h.Keyholder == bot)) { continue; }
                    var pick = Pick(bot, arm, pool, heldScore, locked, out bool sawLocked, out bool sawFailed, out string skipped);
                    if (pick != null)
                    {
                        Give(bot, arm, manager, pick);
                        pool.Remove(pick);
                        shortfalls.Remove(bot);
                    }
                    else if (held == null)
                    {
                        // Only locked ones left: a crewmate who can open the cabinet brings one over.
                        if (sawLocked && Quartermaster(bot, arm, locked, pool, now)) { shortfalls.Remove(bot); continue; }
                        shortfalls[bot] = sawLocked ? "武器不足（剩下的都上鎖/無權限）"
                            : sawFailed ? "武器不足（剩下的拿不到，可能門禁或路線不通）"
                            : $"武器不足（船上沒有可用的武器{skipped}）";
                    }
                    else
                    {
                        shortfalls.Remove(bot);
                    }
                }
            }

            foreach (var (bot, arm, manager) in bots)
            {
                if (pending.ContainsKey(bot)) { continue; }
                var held = BestHeld(bot, arm, out _);
                if (held != null) { EnsureAmmo(bot, arm, manager, held, now); }
            }

            SpareWeapons = pool.Count(i => !locked.Contains(i));
            LockedWeapons = locked.Count(pool.Contains);
            foreach (var pair in shortfalls)
            {
                if (reported.Add(pair.Key)) { DebugConsole.NewMessage($"[CWP] {pair.Key.Name}：{pair.Value}", Color.Orange); }
            }
            AnnounceLocked(locked.Where(pool.Contains).ToList());
        }

        private static bool lockedAnnounced;

        /// <summary>
        /// Crew left unarmed while weapons sit in cabinets nobody aboard can open: say so over the radio (once per
        /// boarding), so a player (the captain's ID opens them) can hand them out.
        /// </summary>
        private static void AnnounceLocked(List<Item> lockedWeapons)
        {
            if (lockedAnnounced || lockedWeapons.Count == 0) { return; }
            var unarmed = shortfalls.Where(p => p.Value.Contains("上鎖")).Select(p => p.Key).Where(c => !c.Removed && !c.IsDead).ToList();
            if (unarmed.Count == 0) { return; }
            lockedAnnounced = true;
            var places = lockedWeapons.Select(i => i.Container?.Name ?? i.CurrentHull?.DisplayName?.Value ?? "?").Distinct().Take(3);
            string text = $"{string.Join("、", unarmed.Select(c => c.Name))} 沒有槍！{string.Join("、", places)} 裡還有 {lockedWeapons.Count} 把" +
                $"（{string.Join("、", lockedWeapons.Select(i => i.Name).Distinct().Take(4))}），但我們沒有權限打開，有權限的人（艦長、保安）請拿出來發！";
            var speaker = unarmed.FirstOrDefault(c => c.IsBot && !c.IsIncapacitated);
            if (speaker != null) { Speech.Say(speaker, Talk.Help, Topic.Armory, text, "cwplockedweapons", 120f); }
            DebugConsole.NewMessage($"[CWP] 配槍：{text}", Color.Orange);
        }

        private static float BaseScore(ArmEntry arm, Item item)
        {
            var info = Weapons.Get(item);
            if (info == null || !info.IsWeapon) { return 0f; }
            if (arm.Items.Length > 0)
            {
                int index = arm.IndexOf(item);
                if (index < 0) { return 0f; }
                if (arm.PreferList) { return (arm.Items.Length - index) * 1000f + info.Score; }
            }
            return Math.Max(1f, info.Score);
        }

        /// <summary>
        /// The profile's ranking of a weapon (its list position, if any, plus the combat value) with the combat value
        /// scaled by how well it is supplied (<see cref="WeaponValue"/>); null = an empty gun with nothing to reload it.
        /// </summary>
        internal static float? Rated(ArmEntry arm, Item item, Character bot, float want, bool canFetch)
        {
            float score = BaseScore(arm, item);
            if (score <= 0f) { return 0f; }
            var info = Weapons.Get(item);
            float rank = Math.Max(1f, info.Score);
            return WeaponValue(item, bot, info, rank, want, canFetch) is float value ? score - rank + value : null;
        }

        private static bool CanFetch(Character bot) => bot.CurrentHull != null && WorldState.IsCrewSub(bot.Submarine);

        /// <summary>
        /// The bot's best weapon by this profile's ranking and its ammo (in the gun, in its pockets, within reach
        /// aboard). An empty gun with nothing to reload it scores next to nothing, so a usable weapon replaces it.
        /// </summary>
        public static Item BestHeld(Character bot, ArmEntry arm, out float score)
        {
            Item best = null;
            score = 0f;
            if (bot.Inventory == null) { return null; }
            bool fetch = CanFetch(bot);
            foreach (var item in bot.Inventory.FindAllItems(Weapons.IsWeapon, recursive: true))
            {
                if (Rated(arm, item, bot, arm.Ammo, fetch) is not float rated) { rated = UselessScore; }
                else if (rated <= 0f) { continue; }
                if (rated > score)
                {
                    score = rated;
                    best = item;
                }
            }
            return best;
        }

        private static Item Pick(Character bot, ArmEntry arm, List<Item> pool, float heldScore, HashSet<Item> locked,
            out bool sawLocked, out bool sawFailed, out string skipped)
        {
            sawLocked = false;
            sawFailed = false;
            int noAmmo = 0, noRoom = 0;
            Item best = null;
            float bestScore = heldScore;
            foreach (var item in pool)
            {
                if (BaseScore(arm, item) <= 0f) { continue; }
                // Empty with nothing that fits within reach (spent magazines don't count): not worth fetching.
                if (Rated(arm, item, bot, arm.Ammo, canFetch: true) is not float score) { noAmmo++; continue; }
                if (score <= bestScore) { continue; }
                if (failed.ContainsKey((bot, item))) { sawFailed = true; continue; }
                if (!CanStow(bot, item)) { noRoom++; continue; }
                if (IsLocked(item, bot))
                {
                    sawLocked = true;
                    locked.Add(item);
                    continue;
                }
                best = item;
                bestScore = score;
            }
            skipped = (noAmmo > 0 ? $"；{noAmmo} 把沒彈藥" : "") + (noRoom > 0 ? $"；{noRoom} 把身上放不下（手上/背包滿）" : "");
            return best;
        }

        private static void Give(Character bot, ArmEntry arm, AIObjectiveManager manager, Item weapon)
        {
            float priority = ArmPriority(arm);
            Managed.Prune(manager, below: priority);
            var objective = new AIObjectiveGetItem(bot, weapon, manager, equip: false)
            {
                MustBeSpecificItem = true,
                AllowStealing = false,
                SpeakIfFails = false
            };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Arm, weapon.Name, priority, Cond.Boarded));
            pending[bot] = new Pending
            {
                Objective = objective,
                Weapon = weapon,
                Origin = (weapon.ParentInventory as ItemInventory)?.Container,
                Keep = arm.Keep
            };
            string where = weapon.Container != null ? weapon.Container.Name : weapon.CurrentHull?.DisplayName?.Value ?? "地上";
            DebugConsole.NewMessage($"[CWP] 配槍：{bot.Name}（順位{arm.Rank}）→ {weapon.Name} [{weapon.Prefab.Identifier}]，位於 {where}", Color.LightGreen);
            Speech.Say(bot, Talk.Report, Topic.Armory, $"我去{where}拿{weapon.Name}！", "cwparm", 60f, fresh: true);
        }

        // ---------- quartermaster ----------

        private const double HandoverLimit = 90.0;

        private sealed class Handover
        {
            public Character Keyholder;
            public Item Weapon;
            public ItemContainer Origin;
            public AIObjectiveHandOver Objective;
            public double Started;
        }

        /// <summary>Unarmed bot -> the crewmate bringing it a weapon out of a cabinet only the latter can open.</summary>
        private static readonly Dictionary<Character, Handover> handovers = new Dictionary<Character, Handover>();

        /// <summary>
        /// The only weapons left are in cabinets the bot can't open (security lockers need a security or captain ID):
        /// the nearest crewmate aboard who can open one, not tied up by an order or a fight, fetches the best of them and
        /// hands it over.
        /// </summary>
        private static bool Quartermaster(Character bot, ArmEntry arm, HashSet<Item> locked, List<Item> pool, double now)
        {
            foreach (var weapon in locked.Where(pool.Contains).OrderByDescending(i => BaseScore(arm, i)))
            {
                if (handovers.Values.Any(h => h.Weapon == weapon) || failed.ContainsKey((bot, weapon))) { continue; }
                Character keyholder = null;
                float best = float.MaxValue;
                foreach (var c in Character.CharacterList)
                {
                    if (c == bot || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || c.CurrentHull == null || !WorldState.IsCrewSub(c.Submarine)) { continue; }
                    if (IsLocked(weapon, c) || handovers.Values.Any(h => h.Keyholder == c) || pending.ContainsKey(c)) { continue; }
                    var m = ManagerOf(c);
                    if (m == null || Escort.HasActiveOrders(m) || m.CurrentObjective is AIObjectiveCombat) { continue; }
                    float d = Vector2.DistanceSquared(c.WorldPosition, weapon.WorldPosition);
                    if (d < best)
                    {
                        best = d;
                        keyholder = c;
                    }
                }
                if (keyholder == null) { return false; }
                var manager = ManagerOf(keyholder);
                var objective = new AIObjectiveHandOver(keyholder, manager, weapon, bot, ArmPriority(arm));
                manager.AddObjective(objective);
                handovers[bot] = new Handover
                {
                    Keyholder = keyholder,
                    Weapon = weapon,
                    Origin = (weapon.ParentInventory as ItemInventory)?.Container,
                    Objective = objective,
                    Started = now
                };
                pool.Remove(weapon);
                string where = weapon.Container?.Name ?? weapon.CurrentHull?.DisplayName?.Value ?? "?";
                DebugConsole.NewMessage($"[CWP] 代領：{keyholder.Name} 有權限，從 {where} 拿 {weapon.Name} 給 {bot.Name}", Color.LightGreen);
                Speech.Say(keyholder, Talk.Report, Topic.Armory, $"{bot.Name}，你沒槍，我去 {where} 拿 {weapon.Name} 給你！", $"cwphandover{bot.ID}", 30f);
                return true;
            }
            return false;
        }

        private static void SettleHandovers(double now)
        {
            foreach (var pair in handovers.ToList())
            {
                var h = pair.Value;
                var manager = ManagerOf(h.Keyholder);
                bool running = manager != null && manager.Objectives.Contains(h.Objective) && !h.Objective.Abandon && !h.Objective.Done &&
                    now - h.Started < HandoverLimit && !h.Keyholder.IsDead && !pair.Key.IsDead && !pair.Key.Removed;
                if (running) { continue; }
                handovers.Remove(pair.Key);
                if (manager != null && manager.Objectives.Contains(h.Objective)) { manager.Objectives.Remove(h.Objective); }
                if (!h.Weapon.Removed && h.Weapon.GetRootInventoryOwner() == pair.Key)
                {
                    // Not returned by the recipient: it can't open the cabinet it came from.
                    DebugConsole.NewMessage($"[CWP] 代領：{pair.Key.Name} 拿到 {h.Weapon.Name}（{h.Keyholder.Name} 交給他）", Color.LightGreen);
                }
                else
                {
                    failed[(pair.Key, h.Weapon)] = now + FailCooldown;
                    DebugConsole.NewMessage($"[CWP] 代領：{h.Keyholder.Name} 沒能把 {h.Weapon.Name} 交給 {pair.Key.Name}", Color.Orange);
                }
            }
        }

        // ---------- ammo ----------

        private static void EnsureAmmo(Character bot, ArmEntry arm, AIObjectiveManager manager, Item weapon, double now)
        {
            var info = Weapons.Get(weapon);
            if (info == null || info.Ammo.Length == 0) { return; }
            float units = SpareAmmo(bot, info);
            if (ammo.TryGetValue(bot, out var state) && state.Objective != null)
            {
                if (manager.Objectives.Contains(state.Objective)) { return; }
                state.Objective = null;
                if (units <= state.UnitsAtStart) { state.NextTry = now + AmmoRetry; }
            }
            int want = Math.Max(arm.Ammo, IsLoaded(weapon, bot, info) ? 0 : 1);
            if (units >= want) { return; }
            if (state != null && now < state.NextTry) { return; }
            // Nothing that fits and still shoots within reach: no point searching the cabinets mid-fight.
            if (AmmoSupply(info, bot) <= 0f) { return; }

            float priority = ArmPriority(arm) - AmmoPriorityOffset;
            var active = Managed.Active(manager, out var activeInfo);
            if (active != null && activeInfo.Priority >= priority) { return; }
            Managed.Prune(manager, below: priority);

            var objective = new AIObjectiveGetItem(bot, info.Ammo, manager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                TakeWholeStack = true,
                AllowStealing = false,
                SpeakIfFails = false,
                // A spent magazine keeps the ammo tag: only ones that still shoot.
                ItemFilter = i => Weapons.IsUsableAmmoFor(i, info) && TaskSpawner.IsRestockSource(i, bot) && !InsideWeapon(i) && !IsLocked(i, bot)
            };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Ammo, string.Join("/", info.Ammo), priority, Cond.Boarded));
            if (state == null)
            {
                state = new AmmoState();
                ammo[bot] = state;
            }
            state.Objective = objective;
            state.UnitsAtStart = units;
        }

        /// <summary>
        /// Spare ammo that still shoots, in carried-stack units (a pocket stack of shells, two full magazines = 1),
        /// excluding what is loaded; a half-empty magazine counts half, a spent one not at all.
        /// </summary>
        public static float SpareAmmo(Character bot, WeaponInfo info)
        {
            float units = 0f;
            if (bot?.Inventory == null || info == null || info.Ammo.Length == 0) { return units; }
            foreach (var item in bot.Inventory.FindAllItems(i => Weapons.IsUsableAmmoFor(i, info), recursive: true))
            {
                if (InsideWeapon(item)) { continue; }
                units += Weapons.AmmoUnits(item);
            }
            return (float)Math.Round(units, 3);
        }

        private const double SupplyCacheTime = 2.0;
        private static readonly Dictionary<(ItemPrefab, Character), (double Time, float Units)> supplyCache = new Dictionary<(ItemPrefab, Character), (double, float)>();

        /// <summary>
        /// Ammo for this kind of weapon the bot could go and get: still shoots, on our sub, not in someone's hands or
        /// another gun, not locked away from this bot (security cabinets need the right ID). In carried-stack units.
        /// </summary>
        public static float AmmoSupply(WeaponInfo info, Character bot)
        {
            if (info == null || info.Ammo.Length == 0) { return float.MaxValue; }
            double now = Timing.TotalTime;
            if (supplyCache.TryGetValue((info.Prefab, bot), out var hit) && now - hit.Time < SupplyCacheTime) { return hit.Units; }
            float units = 0f;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !Weapons.IsUsableAmmoFor(item, info) || InsideWeapon(item)) { continue; }
                if (item.GetRootInventoryOwner() is Character || !TaskSpawner.IsRestockSource(item, bot) || IsLocked(item, bot)) { continue; }
                if (item.Container?.HasTag(DontTakeItems) == true) { continue; }
                units += Weapons.AmmoUnits(item);
            }
            units = (float)Math.Round(units, 3);
            supplyCache[(info.Prefab, bot)] = (now, units);
            return units;
        }

        /// <summary>
        /// What a weapon is worth to the bot given its ammo: loaded, or with ammo in its pockets or within reach aboard,
        /// a bonus growing with the supply (a gun with three magazines to go beats one with a single magazine);
        /// a gun that is empty with nothing it could reload with is useless (null). Melee and ammo-less weapons: 0.
        /// </summary>
        public static float? AmmoValue(Item weapon, Character bot, WeaponInfo info)
        {
            if (info == null || info.Ammo.Length == 0) { return 0f; }
            bool loaded = IsLoaded(weapon, bot, info);
            float supply = SpareAmmo(bot, info) + AmmoSupply(info, bot);
            if (!loaded && supply <= 0f) { return null; }
            return (loaded ? LoadedBonus : 0f) + AmmoSupplyBonus * Math.Min(supply, 3f);
        }

        /// <summary>What a load in the gun counts as when its rounds can't be measured (a charge, an internal magazine).</summary>
        private const float LoadGuess = 0.5f;
        /// <summary>A gun with a single load and nothing to follow keeps this share of its rank.</summary>
        private const float DryShare = 0.3f;

        /// <summary>The rounds in the gun now, in carried-stack units (a half-empty magazine counts half).</summary>
        public static float LoadedAmmo(Item weapon, WeaponInfo info)
        {
            if (info == null || info.Ammo.Length == 0 || weapon?.OwnInventory == null) { return 0f; }
            float units = 0f;
            foreach (var item in weapon.OwnInventory.AllItems)
            {
                if (Weapons.IsUsableAmmoFor(item, info)) { units += Weapons.AmmoUnits(item); }
            }
            return units;
        }

        /// <summary>
        /// The rounds the bot has for the gun: loaded, in its pockets and (<paramref name="canFetch"/>: aboard, before a
        /// fight or a trip) what it can still get from the cabinets. Carried-stack units.
        /// </summary>
        public static float Rounds(Item weapon, Character bot, WeaponInfo info, bool canFetch)
        {
            if (info == null || info.Ammo.Length == 0) { return float.MaxValue; }
            float loaded = LoadedAmmo(weapon, info);
            if (loaded <= 0f && IsLoaded(weapon, bot, info)) { loaded = LoadGuess; }
            return loaded + SpareAmmo(bot, info) + (canFetch ? AmmoSupply(info, bot) : 0f);
        }

        /// <summary>
        /// A weapon's worth for a fight that may last (boarding, an escort trip, the sidearm): its rank scaled by how well
        /// it is supplied: one load in it and <paramref name="want"/> spare stacks = full rank; a single magazine with
        /// nothing to follow = 30-40% of it. So a strong gun with no spare ammo loses to a weaker one with plenty (it used
        /// to be "rank + a few points for ammo", and the strongest gun always won). Null: empty, nothing to reload it.
        /// Melee and ammo-less weapons: their rank.
        /// </summary>
        public static float? WeaponValue(Item weapon, Character bot, WeaponInfo info, float rank, float want, bool canFetch)
        {
            if (info == null || !info.IsWeapon) { return null; }
            if (info.Ammo.Length == 0) { return rank; }
            bool loaded = IsLoaded(weapon, bot, info);
            float inGun = LoadedAmmo(weapon, info);
            if (loaded && inGun <= 0f) { inGun = LoadGuess; }
            float spare = SpareAmmo(bot, info) + (canFetch ? AmmoSupply(info, bot) : 0f);
            if (!loaded && spare <= 0f) { return null; }
            float need = Math.Max(1f, want);
            float readiness = MathHelper.Clamp((inGun + Math.Min(spare, need)) / (need + LoadGuess), 0f, 1f);
            return rank * (DryShare + (1f - DryShare) * readiness);
        }

        internal static bool InsideWeapon(Item item)
        {
            for (var parent = item.Container; parent != null; parent = parent.Container)
            {
                if (Weapons.IsWeapon(parent)) { return true; }
            }
            return false;
        }

        public static bool IsLoaded(Item weapon, Character user, WeaponInfo info)
        {
            foreach (var component in weapon.Components)
            {
                if ((component is RangedWeapon || component is MeleeWeapon) && !component.HasRequiredContainedItems(user, addMessage: false)) { return false; }
            }
            if (info == null || info.Ammo.Length == 0) { return true; }
            var inventory = weapon.OwnInventory;
            if (inventory == null) { return true; }
            return inventory.AllItems.Any(i => Weapons.IsAmmoFor(i, info) && i.Condition > 0f && (i.OwnInventory == null || i.OwnInventory.AllItems.Any()));
        }

        /// <summary>
        /// Postfix of vanilla combat's weapon ranking: vanilla only halves an empty gun's priority, so a bot with no
        /// rounds left keeps pulling the trigger on it (or wanders off mid-fight looking for ammo that isn't there).
        /// An empty gun the bot can't reload from its pockets is worth nothing when no ammo is within reach (out in
        /// the water nothing is): it fights with the next best weapon instead.
        /// </summary>
        public static void WeaponAmmoPostfix(AIObjectiveCombat __instance, ItemComponent weapon, ref float __result)
        {
            try
            {
                if (__result <= 0f || weapon is not RangedWeapon || !Config.Enabled || !Config.IsAuthority) { return; }
                var bot = __instance.character;
                if (bot == null || !Config.IsManagedBot(bot) || !weapon.IsEmpty(bot)) { return; }
                var info = Weapons.Get(weapon.Item);
                if (info == null || info.Ammo.Length == 0 || SpareAmmo(bot, info) > 0f) { return; }
                bool aboard = bot.CurrentHull != null && WorldState.IsCrewSub(bot.Submarine);
                if (aboard && AmmoSupply(info, bot) > 0f) { return; }
                __result = 0f;
            }
            catch (Exception e) { Patches.Log("Armory.WeaponAmmo", e); }
        }

        // ---------- availability ----------

        internal static bool IsLoose(Item item)
        {
            if (item.Removed || item.Condition <= 0f || item.Illegitimate || !Weapons.IsWeapon(item)) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character) { return false; }
            if (!WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { return false; }
            for (var parent = item.Container; parent != null; parent = parent.Container)
            {
                if (parent.HasTag(DontTakeItems)) { return false; }
            }
            var holdable = item.GetComponent<Holdable>();
            return holdable == null || !holdable.Attached;
        }

        private static bool CanStow(Character bot, Item item)
        {
            var inventory = bot.Inventory;
            if (item.AllowedSlots.Contains(InvSlotType.Any) && inventory.IsAnySlotAvailable(item)) { return true; }
            foreach (var slots in item.AllowedSlots)
            {
                if (slots == InvSlotType.Any || slots.HasFlag(InvSlotType.RightHand) || slots.HasFlag(InvSlotType.LeftHand)) { continue; }
                if (LimbSlots.Where(s => slots.HasFlag(s)).All(s => inventory.GetItemInLimbSlot(s) == null)) { return true; }
            }
            return false;
        }

        /// <summary>Locked cabinets, ID-card restricted containers, non-interactable items.</summary>
        public static bool IsLocked(Item item, Character bot)
        {
            if (!item.IsInteractable(bot)) { return true; }
            for (var parent = item.Container; parent != null; parent = parent.Container)
            {
                if (parent.OwnInventory?.Locked == true || !parent.IsInteractable(bot)) { return true; }
                foreach (var container in parent.GetComponents<ItemContainer>())
                {
                    if (!container.HasRequiredItems(bot, addMessage: false)) { return true; }
                }
            }
            return false;
        }

        // ---------- returning ----------

        private static void ReturnWeapons(double now)
        {
            foreach (var pair in issued.ToList())
            {
                var weapon = pair.Key;
                var record = pair.Value;
                var bot = record.Bot;
                var origin = record.Origin;
                if (!weapon.Removed && origin?.Item != null && weapon.Container == origin.Item)
                {
                    issued.Remove(weapon);
                    DebugConsole.NewMessage($"[CWP] {bot.Name} 已歸還 {weapon.Name} 到 {origin.Item.Name}", Color.LightGreen);
                    Speech.Say(bot, Talk.Chatter, Topic.Armory, $"{weapon.Name}放回{origin.Item.Name}了。", "cwparmreturn", 120f);
                    continue;
                }
                if (weapon.Removed || bot.Removed || bot.IsDead || origin?.Item == null || origin.Item.Removed || weapon.GetRootInventoryOwner() != bot)
                {
                    issued.Remove(weapon);
                    continue;
                }
                var manager = ManagerOf(bot);
                if (manager == null) { continue; }
                if (record.Objective != null)
                {
                    if (manager.Objectives.Contains(record.Objective)) { continue; }
                    record.Objective = null;
                    if (++record.Attempts >= MaxReturnAttempts)
                    {
                        issued.Remove(weapon);
                        DebugConsole.NewMessage($"[CWP] {bot.Name} 無法把 {weapon.Name} 放回 {origin.Item.Name}，留在身上", Color.Orange);
                        continue;
                    }
                    record.NextTry = now + ReturnRetry;
                }
                if (now < record.NextTry || !WorldState.IsAvailable(bot) || Escort.HasActiveOrders(manager)) { continue; }
                // Its only (or best) weapon: kept as the sidearm instead of going back to the cabinet.
                if (Sidearm.Keeps(bot, weapon))
                {
                    issued.Remove(weapon);
                    DebugConsole.NewMessage($"[CWP] {bot.Name} 把配發的 {weapon.Name} 留著當常備武器（不放回 {origin.Item.Name}）", Color.LightGreen);
                    continue;
                }
                if (Managed.Active(manager, out _) != null) { continue; }
                if (!origin.Inventory.CanBePut(weapon))
                {
                    issued.Remove(weapon);
                    DebugConsole.NewMessage($"[CWP] {origin.Item.Name} 已滿，{bot.Name} 保留 {weapon.Name}", Color.Orange);
                    continue;
                }
                var objective = new AIObjectiveContainItem(bot, weapon, origin, manager)
                {
                    RemoveEmpty = false,
                    AllowToFindDivingGear = false
                };
                Managed.Add(manager, objective, new ManagedInfo(GearKind.Return, $"{weapon.Name}→{origin.Item.Name}", Settings.ReturnPriority, Cond.NotBoarded));
                record.Objective = objective;
            }
        }

        // ---------- reporting ----------

        public static string Summary()
        {
            if (!Settings.Enabled) { return "防衛：已停用（<Armory enabled=\"false\">）"; }
            string state = WorldState.Boarded ? $"登艦中（入侵者 {WorldState.Intruders.Count}）" : "平時";
            // Outside boardings Distribute doesn't run, so count the loose weapons on demand.
            string spare = WorldState.Boarded
                ? $"{SpareWeapons}（上鎖 {LockedWeapons}）"
                : Item.ItemList.Count(IsLoose).ToString();
            return $"防衛：{state}｜可用備用武器 {spare}｜配發中 {pending.Count}｜待歸還 {issued.Count}";
        }

        public static string DescribeBot(Character bot, ArmEntry arm)
        {
            var held = BestHeld(bot, arm, out _);
            string text = held == null ? "無" : held.Name;
            if (held != null)
            {
                var info = Weapons.Get(held);
                if (info.Ammo.Length > 0) { text += $"（{(IsLoaded(held, bot, info) ? "已裝填" : "未裝填")}，備彈 {SpareAmmo(bot, info):0.#}/{arm.Ammo}）"; }
            }
            if (pending.TryGetValue(bot, out var p)) { text += $"｜正在領取 {p.Weapon.Name}"; }
            if (shortfalls.TryGetValue(bot, out var reason)) { text += $"｜{reason}"; }
            return $"武器（順位{arm.Rank}）：{text}";
        }
    }
}
