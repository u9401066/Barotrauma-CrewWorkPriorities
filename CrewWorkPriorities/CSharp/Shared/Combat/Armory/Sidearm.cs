using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 常備武器 (sidearm). Outpost guards walk their rounds armed; our crew only went for a weapon once boarders were
    /// inside, often too late (the armory is past the fight, the security cabinets need an ID). In peace every managed
    /// bot whose profile has an &lt;Arm&gt; (rank up to maxrank) keeps one weapon in a backpack slot: the best one aboard
    /// it may open, by the same ammo-aware value as the boarding armory (a gun it can feed beats a stronger one with a
    /// single magazine), loaded, with <c>ammo</c> spare stacks. When weapons are short the lower ranks (security) get
    /// theirs first. Tidying leaves it and its ammo alone; a weapon the armory issued in a boarding stays as the
    /// sidearm; an escort's better gun takes its place. 2.20.7: the one weapon arbiter, with hysteresis
    /// (Sidearm.Lock.cs): one weapon is locked as the sidearm and kept until it is lost, broken or has no usable ammo
    /// aboard, or another one it carries rates &lt;Sidearm margin&gt;% better twice in a row; everything else goes back.
    /// </summary>
    internal static partial class Sidearm
    {
        internal static Module Register() => new Module("常備武器")
        {
            Tick = (m, c) =>
            {
                Review(c);
                Update();
            },
            Reset = Reset,
            Sections = new[] { new SettingsSection("Sidearm", Settings.Load) }
        };

        /// <summary>&lt;Sidearm&gt;: every armed profile keeps one weapon on it in peace.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Priority = 24f;
            public static int Ammo = 1;
            /// <summary>Only profiles whose &lt;Arm rank&gt; is at most this (1 = security only, as in the default profiles).</summary>
            public static int MaxRank = 9;
            /// <summary>One locked sidearm with hysteresis (false: 2.20.6's best weapon of the moment).</summary>
            public static bool Lock = true;
            /// <summary>How much better (%) another weapon must rate, twice in a row, to take the locked one's place.</summary>
            public static float Margin = 25f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 24f);
                Ammo = r.Int("ammo", 1, 0, 5);
                MaxRank = r.Int("maxrank", 9, 0, 99);
                Lock = r.Bool("lock", true);
                Margin = r.Float("margin", 25f, 0f, 500f);
            }
        }

        private const float Useless = 0.5f;
        private const double RetryDelay = 300.0;
        private const double AmmoRetry = 120.0;
        private const double JobTimeout = 150.0;
        private const double ReportInterval = 600.0;

        private sealed class Job
        {
            public AIObjective Objective;
            /// <summary>The weapon fetched; null for an ammo trip.</summary>
            public Item Gun;
            public WeaponInfo Info;
            /// <summary>A crewmate with the key bringing it over (the weapon sits in a cabinet the bot can't open).</summary>
            public Character Keyholder;
            public float UnitsAtStart;
            public double Started;
            /// <summary>2.21: its Errand lease expired (whoever does it hasn't been at it for the class's limit): called off, nobody's fault.</summary>
            public bool Lapsed;
        }

        private static readonly Dictionary<Character, Job> jobs = new Dictionary<Character, Job>();
        private static readonly Dictionary<(Character, Item), double> failed = new Dictionary<(Character, Item), double>();
        private static readonly Dictionary<Character, double> ammoRetry = new Dictionary<Character, double>();
        private static readonly HashSet<Character> short_ = new HashSet<Character>();
        private static double nextReport;

        public static void Reset()
        {
            jobs.Clear();
            failed.Clear();
            ammoRetry.Clear();
            short_.Clear();
            nextReport = 0.0;
            ResetLocks();
        }

        /// <summary>The bot's &lt;Arm&gt; if it is to keep a sidearm.</summary>
        internal static ArmEntry ArmOf(Character bot)
        {
            if (!Settings.Enabled || !Config.Enabled || bot == null || !Config.IsManagedBot(bot)) { return null; }
            var arm = Config.GetProfile(bot)?.Arm;
            return arm != null && arm.Rank <= Settings.MaxRank ? arm : null;
        }

        /// <summary>The sidearm and its spare ammo (up to <c>ammo</c> stacks): what tidying leaves on the bot.</summary>
        internal static void AddKept(Character bot, IReadOnlyCollection<Item> all, Dictionary<Item, string> kept)
        {
            var arm = ArmOf(bot);
            if (arm == null) { return; }
            var weapon = Held(bot, arm);
            if (weapon == null) { return; }
            kept.TryAdd(weapon, "常備武器");
            var info = Weapons.Get(weapon);
            if (info == null || info.Ammo.Length == 0) { return; }
            float units = 0f;
            foreach (var ammo in all.Where(i => Weapons.IsUsableAmmoFor(i, info) && !Armory.InsideWeapon(i)).OrderByDescending(i => i.ConditionPercentage))
            {
                if (units >= Math.Max(1, Settings.Ammo)) { break; }
                kept.TryAdd(ammo, "常備武器的備彈");
                units += Weapons.AmmoUnits(ammo);
            }
        }

        /// <summary>After a boarding: the weapon the armory issued is the bot's sidearm now (not taken back to the cabinet).</summary>
        internal static bool Keeps(Character bot, Item weapon)
        {
            var arm = ArmOf(bot);
            return arm != null && weapon != null && Held(bot, arm) == weapon;
        }

        // ---------------------------------------------------------------- one trip

        /// <summary>From the bot's restock pass (peace, aboard): fetch a weapon it lacks, or ammo for the one it has.</summary>
        internal static bool TryStart(AIObjectiveManager manager, Character character, float above, double now)
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || Settings.Priority <= above) { return false; }
            Settle(manager, character, now);
            if (jobs.ContainsKey(character)) { return false; }
            var arm = ArmOf(character);
            if (arm == null) { return false; }
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded) { return false; }
            var current = manager.CurrentObjective;
            // 2.21: the common part through the roster.
            bool legacy = WorldState.IsAvailable(character) && !character.IsIncapacitated && !Escort.HasActiveOrders(manager) &&
                !(current != null && current is not AIObjectiveIdle && current.Priority >= Settings.Priority);
            if (!RosterSweep.Free(character, FreeNeed.Legacy(Settings.Priority, FreeClaims.None, FreeFlags.MainSub, null, WorkClass.Support), "Sidearm.TryStart", legacy)) { return false; }
            if (character.CurrentHull == null || !Loadout.OnOwnSub(character)) { return false; }
            if (character.LockHands || character.Inventory is not CharacterInventory inv) { return false; }
            var held = Held(character, arm);
            return held != null ? TopUp(manager, character, held, now) : Fetch(manager, character, arm, inv, now);
        }

        private static bool Fetch(AIObjectiveManager manager, Character bot, ArmEntry arm, CharacterInventory inv, double now)
        {
            var reserved = new HashSet<Item>(jobs.Values.Where(j => j.Gun != null).Select(j => j.Gun));
            Item best = null;
            float bestScore = Useless;
            int pool = 0, locked = 0;
            foreach (var item in Armory.LooseWeapons(now))
            {
                if (!Armory.IsLoose(item) || Armory.IsIssued(item) || reserved.Contains(item) || Precious.IsPrecious(item)) { continue; }
                // Carried in a backpack slot, hands free for work.
                if (!item.AllowedSlots.Contains(InvSlotType.Any)) { continue; }
                if (failed.TryGetValue((bot, item), out double until) && now < until) { continue; }
                if (Armory.Rated(arm, item, bot, Settings.Ammo, canFetch: true) is not float score || score <= 0f) { continue; }
                if (Armory.IsLocked(item, bot)) { locked++; continue; }
                pool++;
                if (score <= bestScore || !inv.IsAnySlotAvailable(item)) { continue; }
                best = item;
                bestScore = score;
            }
            // Every one of them behind a security lock: a crewmate who can open it brings one over, as in a boarding.
            if (best == null && pool == 0 && locked > 0 && Pockets.FreeAnySlots(inv) > 0 && Ahead(bot, arm) == 0 && Handover(bot, arm, now)) { return false; }
            if (best == null)
            {
                if (short_.Add(bot))
                {
                    string why = pool > 0 ? "背包沒有空位" : locked > 0 ? $"剩下的 {locked} 把都在打不開的櫃子裡（保安/艦長 ID）" : "船上沒有空著的武器";
                    DebugConsole.NewMessage($"[CWP 常備] {bot.Name} 沒有常備武器：{why}", Color.Orange);
                }
                return false;
            }
            // Weapons are short: those ahead (lower rank, then better with weapons) get theirs first.
            if (Ahead(bot, arm) >= pool) { return false; }
            short_.Remove(bot);
            var objective = new AIObjectiveGetItem(bot, best, manager, equip: false)
            {
                MustBeSpecificItem = true,
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = false
            };
            jobs[bot] = new Job { Objective = objective, Gun = best, Started = now };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Arm, $"常備武器{best.Name}", Settings.Priority, Cond.Peace));
            Claim(bot, bot, $"拿常備武器@{best.Name}");
            var root = best.RootContainer ?? best;
            string where = root != best ? $"{root.Name} @ {Storage.HullName(root.CurrentHull)}" : Storage.HullName(best.CurrentHull);
            DebugConsole.NewMessage($"[CWP 常備] {bot.Name} 身上沒有武器 → 去拿 {best.Name}（{where}，{AmmoText(best, bot)}）", Color.LightBlue);
            Speech.Say(bot, Talk.Chatter, Topic.Armory, $"我去拿把{best.Name}帶在身上，以防萬一。", "cwpsidearm", 300f);
            return true;
        }

        private static bool Handover(Character bot, ArmEntry arm, double now)
        {
            var reserved = new HashSet<Item>(jobs.Values.Where(j => j.Gun != null).Select(j => j.Gun));
            Item weapon = null;
            Character keyholder = null;
            float bestScore = Useless;
            foreach (var item in Armory.LooseWeapons(now))
            {
                if (!Armory.IsLoose(item) || Armory.IsIssued(item) || reserved.Contains(item) || Precious.IsPrecious(item)) { continue; }
                if (!item.AllowedSlots.Contains(InvSlotType.Any) || !Armory.IsLocked(item, bot)) { continue; }
                if (failed.TryGetValue((bot, item), out double until) && now < until) { continue; }
                if (Armory.Rated(arm, item, bot, Settings.Ammo, canFetch: true) is not float score || score <= bestScore) { continue; }
                var who = Keyholder(item, bot);
                if (who == null) { continue; }
                weapon = item;
                keyholder = who;
                bestScore = score;
            }
            if (weapon == null || keyholder.AIController is not HumanAIController ai) { return false; }
            var objective = new AIObjectiveHandOver(keyholder, ai.ObjectiveManager, weapon, bot, Settings.Priority);
            ai.ObjectiveManager.AddObjective(objective);
            jobs[bot] = new Job { Objective = objective, Gun = weapon, Keyholder = keyholder, Started = now };
            Claim(bot, keyholder, $"幫{bot.Name}拿武器@{weapon.Name}");
            var root = weapon.RootContainer ?? weapon;
            DebugConsole.NewMessage($"[CWP 常備] {bot.Name} 打不開放武器的櫃子 → {keyholder.Name} 有權限，從 {root.Name} @ {Storage.HullName(root.CurrentHull)} 拿 {weapon.Name} 給他（{AmmoText(weapon, bot)}）", Color.LightBlue);
            Speech.Say(keyholder, Talk.Chatter, Topic.Armory, $"{bot.Name}，你身上沒武器，我去{root.Name}拿把{weapon.Name}給你。", $"cwpsidearmgive{bot.ID}", 300f);
            return true;
        }

        /// <summary>The nearest free crewmate at home (our station joined to the sub included) who can open the cabinet (security, captain), not on an order or another errand.</summary>
        private static Character Keyholder(Item weapon, Character recipient)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            var need = FreeNeed.Legacy(Settings.Priority, FreeClaims.None, FreeFlags.MainSub, weapon.CurrentHull, WorkClass.Support);
            foreach (var c in Character.CharacterList)
            {
                if (c == recipient || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                // 2.21: the common part through the roster, the weapon's room as the site.
                bool legacy = WorldState.IsAvailable(c) && !Escort.HasActiveOrders(ai.ObjectiveManager) &&
                    !(current != null && current is not AIObjectiveIdle && current.Priority >= Settings.Priority);
                if (!RosterSweep.Free(c, need, "Sidearm.Keyholder", legacy) || c.CurrentHull == null || !Loadout.AtHome(c)) { continue; }
                if (jobs.ContainsKey(c) || jobs.Values.Any(j => j.Keyholder == c) || Armory.IsLocked(weapon, c)) { continue; }
                float d = Vector2.DistanceSquared(c.WorldPosition, weapon.WorldPosition);
                if (d < bestDistance)
                {
                    best = c;
                    bestDistance = d;
                }
            }
            return best;
        }

        /// <summary>Unarmed crewmates who come first for the weapons left: lower rank, or the same rank and better with weapons.</summary>
        private static int Ahead(Character bot, ArmEntry arm)
        {
            int ahead = 0;
            float skill = bot.GetSkillLevel("weapons".ToIdentifier());
            foreach (var c in Character.CharacterList)
            {
                if (c == bot || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || c.CurrentHull == null || !Loadout.AtHome(c) || jobs.ContainsKey(c)) { continue; }
                var other = ArmOf(c);
                if (other == null || Held(c, other) != null) { continue; }
                if (other.Rank < arm.Rank || (other.Rank == arm.Rank && c.GetSkillLevel("weapons".ToIdentifier()) > skill)) { ahead++; }
            }
            return ahead;
        }

        /// <summary>The sidearm loaded from the pockets, and a spare stack fetched if it has none.</summary>
        private static bool TopUp(AIObjectiveManager manager, Character bot, Item weapon, double now)
        {
            var info = Weapons.Get(weapon);
            if (info == null || !info.Ranged || info.Ammo.Length == 0 || bot.Inventory == null) { return false; }
            if (!Armory.IsLoaded(weapon, bot, info) && weapon.OwnInventory != null)
            {
                var ammo = bot.Inventory.FindItem(i => Weapons.IsUsableAmmoFor(i, info) && !Armory.InsideWeapon(i) && weapon.OwnInventory.CanBePut(i), recursive: true);
                if (ammo != null && weapon.OwnInventory.TryPutItem(ammo, bot)) { DebugConsole.NewMessage($"[CWP 常備] {bot.Name} 的 {weapon.Name} 裝上 {ammo.Name}", Color.LightGreen); }
            }
            if (Settings.Ammo <= 0) { return false; }
            float units = Armory.SpareAmmo(bot, info);
            if (units >= Settings.Ammo || (ammoRetry.TryGetValue(bot, out double until) && now < until)) { return false; }
            if (Armory.AmmoSupply(info, bot) <= 0f || !RoomForAmmo(bot, info)) { return false; }
            var objective = new AIObjectiveGetItem(bot, info.Ammo, manager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                TakeWholeStack = true,
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = false,
                // What it carries counts (vanilla counts through the filter: excluding it would pick up stack after stack).
                ItemFilter = i => Weapons.IsUsableAmmoFor(i, info) && !Armory.InsideWeapon(i) && Loadout.IsRestockSource(i, bot) && !Armory.IsLocked(i, bot)
            };
            jobs[bot] = new Job { Objective = objective, Info = info, UnitsAtStart = units, Started = now };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Ammo, $"常備彈藥{string.Join("/", info.Ammo)}", Settings.Priority, Cond.Peace));
            Claim(bot, bot, $"拿常備彈藥@{weapon.Name}");
            DebugConsole.NewMessage($"[CWP 常備] {bot.Name} 的 {weapon.Name} 備彈 {units:0.#}/{Settings.Ammo} 份 → 去拿彈藥", Color.LightBlue);
            return true;
        }

        /// <summary>A free backpack slot, or a carried stack of that ammo with room for more.</summary>
        private static bool RoomForAmmo(Character bot, WeaponInfo info)
        {
            var inv = bot.Inventory;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any) { continue; }
                var item = inv.GetItemAt(i);
                if (item == null) { return true; }
                if (Weapons.IsAmmoFor(item, info) && inv.HowManyCanBePut(item.Prefab, i, null) > 0) { return true; }
            }
            return Pockets.FreeBagSlots(bot) > 0;
        }

        private static void Settle(AIObjectiveManager manager, Character bot, double now)
        {
            if (!jobs.TryGetValue(bot, out var job)) { return; }
            // A hand-over runs in the keyholder's list.
            if (job.Keyholder != null) { manager = (job.Keyholder.AIController as HumanAIController)?.ObjectiveManager ?? manager; }
            bool running = manager.Objectives.Contains(job.Objective) && !job.Objective.Abandon && !(job.Objective is AIObjectiveHandOver { Done: true });
            if (running && now - job.Started < JobTimeout && !job.Lapsed) { return; }
            // 2.21: a lapsed lease (at something else all the while) calls it off like an interruption, not the weapon's fault.
            bool lapsed = running && job.Lapsed && now - job.Started < JobTimeout;
            bool timedOut = running && !lapsed;
            if (running) { Managed.Drop(manager, job.Objective, lapsed ? ManagedEnd.Preempted : ManagedEnd.TimedOut, lapsed ? "常備武器：一直在做別的，租約逾時" : $"常備武器 {JobTimeout:0} 秒還沒拿到"); }
            jobs.Remove(bot);
            if (job.Gun != null)
            {
                if (job.Gun.GetRootInventoryOwner() == bot)
                {
                    if (ArmOf(bot) is ArmEntry arm && LockOf(bot) != job.Gun && Usable(bot, arm, job.Gun) != null) { SetLock(bot, job.Gun, "剛去拿的"); }
                    DebugConsole.NewMessage($"[CWP 常備] {bot.Name} 帶上 {job.Gun.Name}{(job.Keyholder != null ? $"（{job.Keyholder.Name} 拿給他）" : "")}（{AmmoText(job.Gun, bot)}）", Color.LightGreen);
                    return;
                }
                // Interrupted by something more urgent (peace over, a crisis): not the weapon's fault.
                if (!job.Objective.Abandon && !timedOut) { return; }
                failed[(bot, job.Gun)] = now + RetryDelay;
                DebugConsole.NewMessage($"[CWP 常備] {bot.Name} 沒拿到 {job.Gun.Name}（路線不通或被拿走）→ 先找別把", Color.Orange);
                return;
            }
            float units = Armory.SpareAmmo(bot, job.Info);
            if (units <= job.UnitsAtStart) { ammoRetry[bot] = now + AmmoRetry; }
            else { DebugConsole.NewMessage($"[CWP 常備] {bot.Name} 備彈補到 {units:0.#} 份", Color.LightGreen); }
        }

        /// <summary>2.21: the job just set for <paramref name="bot"/> as an Errand lease of whoever does it (a hand-over: the keyholder).</summary>
        private static void Claim(Character bot, Character doer, string label)
        {
            var job = jobs[bot];
            RosterSweep.Claim(doer, ErrandSource.Sidearm, bot.ID, label, "Sidearm", WorkClass.Support, null, job.Objective,
                held: () => jobs.TryGetValue(bot, out var j) && j == job, lapse: () => job.Lapsed = true);
        }

        private static string AmmoText(Item weapon, Character bot)
        {
            var info = Weapons.Get(weapon);
            if (info == null || info.Ammo.Length == 0) { return "不用彈藥"; }
            float rounds = Armory.Rounds(weapon, bot, info, canFetch: true);
            return rounds <= 0f ? "沒有彈藥" : $"彈藥約 {rounds:0.#} 份";
        }

        /// <summary>For cwp_status: who carries what.</summary>
        public static string Summary()
        {
            if (!Settings.Enabled) { return "常備武器：關閉"; }
            int armed = 0, total = 0;
            var missing = new List<string>();
            foreach (var c in Character.CharacterList)
            {
                var arm = ArmOf(c);
                if (arm == null || c.IsDead || c.Removed || !HomeScope.IsHome(c.Submarine)) { continue; }
                total++;
                if (Held(c, arm) != null) { armed++; }
                else { missing.Add(c.Name); }
            }
            return $"常備武器：{armed}/{total} 人身上有武器" + (missing.Count > 0 ? $"（沒有：{string.Join("、", missing.Take(6))}）" : "") + LockSummary() +
                (jobs.Count > 0 ? $"｜去拿中：{string.Join("、", jobs.Select(j => $"{j.Key.Name}→{j.Value.Gun?.Name ?? "彈藥"}"))}" : "");
        }

        /// <summary>A line now and then while running (who still has nothing).</summary>
        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextReport) { return; }
            nextReport = now + ReportInterval;
            if (Character.CharacterList.Any(c => ArmOf(c) != null && HomeScope.IsHome(c.Submarine))) { DebugConsole.NewMessage($"[CWP 常備] {Summary()}", Color.LightBlue); }
        }
    }
}
