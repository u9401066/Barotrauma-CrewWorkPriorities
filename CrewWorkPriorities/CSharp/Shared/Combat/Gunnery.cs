using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Turret watch: while the sub is under way one bot always sits at a turret and hands over when it's called away;
    /// it moves to the turret facing the hostiles the crew knows about (sonar, periscopes, crew outside, heard).
    /// Battle stations: in combat a share of the crew mans the threatened turrets ahead of repairs (skill only ranks
    /// who goes where), the rest stays on damage control and first aid.
    /// In combat the best gunners move to the most threatened turrets, only between turrets close to each other.
    /// </summary>
    internal static class Gunnery
    {
        /// <summary>&lt;Gunnery&gt;: the watch, battle stations, gunner swaps, the ammo runner, sweeping and holding fire.</summary>
        internal static class Settings
        {
            /// <summary>Keep one bot at a turret while under way (not docked, not at an outpost).</summary>
            public static bool Watch = true;
            public static float WatchPriority = 50f;
            /// <summary>In combat, move better gunners to more threatened turrets close by.</summary>
            public static bool Swap = true;
            public static float SwapRange = 800f;
            public static float SwapSkill = 10f;
            public static float SwapHold = 15f;
            /// <summary>Battle stations: up to this many bots are kept at turrets facing hostiles in combat (0 = off).</summary>
            public static int CombatGunners = 6;
            public static float CombatPriority = 59.2f;
            /// <summary>Share of the crew kept back for damage control and first aid (in a crisis: CrisisShare).</summary>
            public static float RepairShare = 0.4f;
            public static float CrisisShare = 0.6f;
            /// <summary>In combat a free crewmate brings ammo to a manned turret running low.</summary>
            public static bool AmmoRunner = true;
            /// <summary>An ammo box (or shell) below this condition % counts as spent and is swapped in combat.</summary>
            public static float LowAmmo = 25f;
            /// <summary>Bot gunners fire at a destructible rock in the way (vanilla); off: they hold fire and save the ammo.</summary>
            public static bool ShootRocks;
            /// <summary>A bot at a periscope with nothing to aim at sweeps the turret across its arc and sees far along the barrel.</summary>
            public static bool Sweep = true;
            /// <summary>Peace, nothing known out there, underway: the watch takes a turret that can aim ahead.</summary>
            public static bool WatchAhead = true;
            /// <summary>At battle stations a bot radios where the hostiles are, and again when more come from another side.</summary>
            public static bool Callouts = true;
            /// <summary>A hostile this strong (combat strength; vitality when it has none) is a boss (0 = off).</summary>
            public static float BossStrength = 800f;
            /// <summary>Battle stations and diving suits once a known boss is this close (pixels; set in metres).</summary>
            public static float BossRange = 9000f;

            public static void Load(SectionReader r)
            {
                Watch = r.Bool("watch", true);
                WatchPriority = r.Priority("watchpriority", 50f);
                Swap = r.Bool("swap", true);
                SwapRange = r.Float("swaprange", 800f, 0f, 5000f);
                SwapSkill = r.Float("swapskill", 10f, 0f, 100f);
                SwapHold = r.Float("hold", 15f, 3f, 120f);
                CombatGunners = r.Int("combatgunners", 6, 0, 20);
                float combatDefault = Math.Min(Config.TopPriority + 0.2f, AIObjectiveManager.LowestOrderPriority - 0.1f);
                CombatPriority = r.Float("combatpriority", combatDefault, 1f, AIObjectiveManager.LowestOrderPriority - 0.1f);
                RepairShare = r.Float("repairshare", 0.4f, 0f, 0.9f);
                CrisisShare = r.Float("crisisshare", 0.6f, 0f, 0.9f);
                AmmoRunner = r.Bool("ammorunner", true);
                LowAmmo = r.Float("lowammo", 25f, 1f, 90f);
                ShootRocks = r.Bool("shootrocks", false);
                Sweep = r.Bool("sweep", true);
                WatchAhead = r.Bool("ahead", true);
                Callouts = r.Bool("callouts", true);
                BossStrength = r.Float("bossstrength", 800f, 0f, 100000f);
                BossRange = r.Float("bossrange", 90f, 20f, 300f) * 100f;
            }
        }

        private const double UpdateInterval = 2.0;
        private const double ScanInterval = 10.0;
        /// <summary>The watch starts this long after leaving the dock (bots finish stowing gear first).</summary>
        private const double UndockDelay = 20.0;
        /// <summary>Watcher busy elsewhere this long (in peace) -> a free crewmate takes over the watch.</summary>
        private const double HandoverDelay = 20.0;
        /// <summary>A turret whose watch falls through (unreachable, no controller) is skipped this long.</summary>
        private const double FailCooldown = 60.0;
        /// <summary>A gunner moves only if the other turret faces this much more threat (ratio and minimum).</summary>
        private const float ThreatRatio = 1.5f;
        private const float MinThreat = 1f;
        /// <summary>Hostiles count for a turret within its AI firing range times this.</summary>
        private const float ThreatReach = 1.2f;
        /// <summary>A post vanilla rates 0 this long (no power, no ammo) is given up.</summary>
        private const double BlockedTime = 10.0;
        /// <summary>A post out of every hostile's arc this long moves to an unmanned threatened turret.</summary>
        private const double ColdTime = 10.0;
        /// <summary>A hostile stays known this long after the crew last saw or heard it.</summary>
        private const double ContactMemory = 15.0;
        /// <summary>Out of sight this long: forgotten (the sonar calls it out again when it shows up).</summary>
        private const double ContactForget = 60.0;
        /// <summary>A sonar operator calls out new contacts at most this often.</summary>
        private const double CalloutInterval = 10.0;
        /// <summary>Crew outside see hostiles this close (as for combat detection).</summary>
        private const float OutsideSight = 1500f;
        /// <summary>The watch turns to known hostiles worth at least this (a lone crawler at about twice the range).</summary>
        private const float MinFacing = 0.25f;
        /// <summary>Along the barrel a lookout at the periscope sees this many times the turret's reach.</summary>
        private const float FarScope = 2f;
        /// <summary>Half-width of that view (about 15°).</summary>
        private const float BeamHalf = 0.26f;
        private const string FarScopeHow = "潛望鏡遠望";
        /// <summary>Idle sweep speed (rad/s, about 20°/s) and how far from the arc's ends it turns back.</summary>
        private const float SweepSpeed = 0.35f;
        private const float SweepMargin = 0.1f;
        private static readonly Vector2 SweepMark = new Vector2(0.137f, 0f);
        /// <summary>The watch keeps an "ahead" turret at least this long; under this speed (m/s) there is no ahead.</summary>
        private const double HeadingHold = 60.0;
        private const float HeadingSpeed = 1f;
        private static readonly string[] Bearings = { "右", "右上", "上", "左上", "左", "左下", "下", "右下" };
        private static readonly Identifier OperateWeapons = "operateweapons".ToIdentifier();
        private static readonly Identifier WeaponsSkill = "weapons".ToIdentifier();
        private static readonly Identifier MechanicalSkill = "mechanical".ToIdentifier();
        private static readonly Identifier ElectricalSkill = "electrical".ToIdentifier();

        private sealed class Post
        {
            public Gun Gun;
            public AIObjectiveOperateItem Objective;
            public double ZeroSince = double.NaN;
            public double ColdSince = double.NaN;
        }

        private static readonly Dictionary<Character, Post> posts = new Dictionary<Character, Post>();
        private static readonly HashSet<AIObjective> postObjectives = new HashSet<AIObjective>();
        /// <summary>Managed crew left for damage control and first aid besides the gunners at their posts.</summary>
        public static int Reserve { get; private set; }

        internal sealed class Gun
        {
            public Item Item;
            public Turret Turret;
            public Controller Controller;
            public string Name;
            public float Threat;
            /// <summary>Known hostiles in its arc at any distance: where the watch should look.</summary>
            public float Facing;
            /// <summary>The known hostile that counts most for <see cref="Facing"/>.</summary>
            public Character Lead;
            public float LeadScore;
            /// <summary>Managed bot whose current objective is this turret (not ordered).</summary>
            public Character Gunner;
            public AIObjectiveOperateItem Objective;
            /// <summary>A player at the periscope, or a bot ordered (or not managed) operating it.</summary>
            public bool Busy;
        }

        private sealed class Contact
        {
            public double Seen;
            /// <summary>Who saw it last and how (sonar, periscope, outside, heard).</summary>
            public Character By;
            public string How;
            /// <summary>Sonar operator (or lookout) who has yet to call it out.</summary>
            public Character Caller;
            public string CallVia;
        }

        /// <summary>Hostiles outside the crew knows about (awareness on).</summary>
        private static readonly Dictionary<Character, Contact> contacts = new Dictionary<Character, Contact>();
        private static readonly Dictionary<Character, double> callouts = new Dictionary<Character, double>();
        private static readonly List<Gun> guns = new List<Gun>();
        private static readonly Dictionary<Item, double> failed = new Dictionary<Item, double>();
        private static readonly Dictionary<Character, double> lastMove = new Dictionary<Character, double>();
        private static double nextUpdate, nextScan;
        private static Character watcher;
        private static AIObjectiveOperateItem watch;
        private static double awaySince = double.NaN;
        private static string pending;
        private static string lastNote;
        /// <summary>Battle stations also before the first shot: a known hostile within a turret's range (held this long after).</summary>
        private const double AlertHold = 15.0;
        private static double alertUntil = double.NegativeInfinity;
        private static bool alerted;
        /// <summary>Battle callouts: at most this often, the same side again only after BearingHold, at most MaxSides sides a line.</summary>
        private const double BattleCallGap = 6.0;
        private const double BearingHold = 25.0;
        private const int MaxSides = 3;
        /// <summary>No battle stations this long: the next fight starts with a new summary.</summary>
        private const double CalmReset = 20.0;
        /// <summary>Hostiles already called out (by the sonar or a battle callout), and when each side was last called out.</summary>
        private static readonly HashSet<Character> reported = new HashSet<Character>();
        private static readonly double[] sideSaid = new double[8];
        private static bool stationsCalled;
        private static double nextBattleCall;
        private static double calmSince = double.NaN;
        /// <summary>Boss fight: a known boss within BossRange (held this long after it was last there).</summary>
        private const double BossHold = 20.0;
        private static double bossUntil = double.NegativeInfinity;
        private static Character boss;
        private static readonly HashSet<Character> bossesCalled = new HashSet<Character>();
        /// <summary>More posts than needed since then: released only after <see cref="ReleaseDelay"/> (hostiles circle in and out of the arcs).</summary>
        private const double ReleaseDelay = 8.0;
        private static double excessSince = double.NaN;

        /// <summary>A boss is close: every turret that can bear is manned, posts stay, everyone suits up.</summary>
        public static bool BossActive => Settings.BossStrength > 0f && Timing.TotalTime < bossUntil;
        public static Character Boss => BossActive ? boss : null;

        internal static bool IsBoss(Character enemy)
        {
            if (Settings.BossStrength <= 0f || enemy == null) { return false; }
            float strength = enemy.Params.AI?.CombatStrength ?? 0f;
            return (strength > 0f ? strength : enemy.MaxVitality) >= Settings.BossStrength;
        }

        public static void Reset()
        {
            guns.Clear();
            failed.Clear();
            lastMove.Clear();
            contacts.Clear();
            callouts.Clear();
            nextUpdate = nextScan = 0;
            watcher = null;
            watch = null;
            awaySince = double.NaN;
            pending = null;
            lastNote = null;
            alertUntil = double.NegativeInfinity;
            alerted = false;
            reported.Clear();
            Array.Fill(sideSaid, double.NegativeInfinity);
            stationsCalled = false;
            nextBattleCall = 0;
            calmSince = double.NaN;
            bossUntil = double.NegativeInfinity;
            boss = null;
            bossesCalled.Clear();
            excessSince = double.NaN;
            posts.Clear();
            postObjectives.Clear();
            Reserve = 0;
            TurretAmmo.Reset();
            AmmoStock.Reset();
        }

        public static bool IsWatch(AIObjective objective) => objective != null && objective == watch;
        public static bool IsPost(AIObjective objective) => postObjectives.Count > 0 && objective != null && postObjectives.Contains(objective);
        public static bool HoldsPost(Character character) => posts.ContainsKey(character);
        /// <summary>On the watch, at a battle station or seated at a turret by its profile.</summary>
        public static bool IsGunner(Character character) => character == watcher || posts.ContainsKey(character) || guns.Any(g => g.Gunner == character);

        /// <summary>The watch's own priority; in combat whatever ranks higher, the watch or the profile's gunnery.</summary>
        public static float Priority(Character character, AIObjective objective)
        {
            // Crisis in peace time: every hand to damage control, the watch waits.
            float priority = DamageControl.Level >= 2 && !WorldState.InCombat ? Config.MinPriority : Settings.WatchPriority;
            var profile = Config.GetProfile(character);
            var entry = profile?.Find(objective, out _);
            if (entry != null && TaskSpawner.IsActive(entry)) { priority = Math.Max(priority, Config.PriorityFor(profile, entry)); }
            return priority;
        }

        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            if (!Settings.Watch && !Settings.Swap && Settings.CombatGunners <= 0)
            {
                Release("已關閉");
                ReleasePosts(null);
                return;
            }
            var mainSub = Submarine.MainSub;
            if (mainSub == null || !OrderPrefab.Prefabs.TryGet(OperateWeapons, out OrderPrefab prefab)) { return; }

            WorldState.Refresh();
            Scan(mainSub, prefab, now);
            Survey(mainSub, now);
            TurretAmmo.Update(mainSub, guns, now);
            AmmoStock.Update(mainSub, guns, now);
            if (Settings.Watch) { UpdateWatch(mainSub, prefab, now); }
            else { Release("已關閉"); }
            BossWatch(mainSub, now);
            bool stations = WorldState.InCombat || ((Settings.CombatGunners > 0 || Settings.Callouts) && Alert(now)) || BossActive;
            if (Settings.CombatGunners > 0 && stations) { UpdatePosts(mainSub, prefab, now); }
            else { ReleasePosts(Settings.CombatGunners <= 0 ? "已關閉" : alerted ? "敵人離開射程" : "戰鬥結束"); }
            BattleCallouts(mainSub, stations, now);
            if (!WorldState.InCombat && now >= alertUntil) { alerted = false; }
            if (Settings.Swap && WorldState.InCombat) { Place(prefab, now); }
            else { pending = null; }
        }

        /// <summary>
        /// Keeps K bots at the most threatened free turrets: K = threatened turrets, at most CombatGunners and at most
        /// the crew minus the share kept for damage control (at least one gunner). Posts are sticky; the seated gunner
        /// of a turret keeps it, others are picked by weapons skill, gunnery in the profile, distance, and not being
        /// the medic or a repair specialist. The post outranks repairs; fire, the downed and diving gear still go first.
        /// </summary>
        private static void UpdatePosts(Submarine mainSub, OrderPrefab prefab, double now)
        {
            foreach (var (bot, post) in posts.ToList())
            {
                var manager = ManagerOf(bot);
                bool lost = post.Objective.Abandon || manager == null || !manager.Objectives.Contains(post.Objective);
                if (post.Objective.Priority > 0f) { post.ZeroSince = double.NaN; }
                else if (double.IsNaN(post.ZeroSince)) { post.ZeroSince = now; }
                bool blocked = now - post.ZeroSince >= BlockedTime;
                bool dry = TurretAmmo.IsDry(post.Gun.Item);
                string reason = !WorldState.IsAvailable(bot) || !Config.IsManagedBot(bot) ? "無法行動"
                    : manager != null && Escort.HasActiveOrders(manager) ? "收到玩家指令"
                    : dry ? "砲塔沒彈藥了，船上也找不到備彈"
                    : lost ? LostReason(post.Gun, bot)
                    : post.Gun.Item.Removed || Taken(post.Gun, bot) ? "砲塔有人用了"
                    : blocked ? "砲塔暫時不能用（沒電、壞了或起火）" : null;
                if (reason == null) { continue; }
                if (lost || blocked || dry) { failed[post.Gun.Item] = now + FailCooldown; }
                ReleasePost(bot, reason);
            }
            var crew = Character.CharacterList.Where(c => Config.IsManagedBot(c) && WorldState.IsAvailable(c) && WorldState.IsInside(c, mainSub) &&
                ManagerOf(c) is AIObjectiveManager m && !Escort.HasActiveOrders(m)).ToList();
            int reserve = ReserveFor(crew.Count);
            bool Manable(Gun g) => !g.Item.Removed && g.Item.Condition > 0f && !Taken(g, null) && !TurretAmmo.IsDry(g.Item) &&
                !(failed.TryGetValue(g.Item, out double until) && now < until);
            // Battle stations: the turrets with a hostile in range first, then every other one that faces a known
            // hostile (out of range yet, circling): manned before they come in, not after.
            var hot = guns.Where(g => g.Threat >= MinThreat && Manable(g)).OrderByDescending(g => g.Threat).ToList();
            var wanted = hot.Concat(guns.Where(g => g.Threat < MinThreat && g.Facing >= MinFacing && Manable(g)).OrderByDescending(g => g.Facing)).ToList();
            // A boss fight: every turret gets a gunner (the boss circles the sub, and every periscope manned sees what else comes).
            if (BossActive) { wanted.AddRange(guns.Where(g => Manable(g) && !wanted.Contains(g))); }
            // A gunner at a turret with nothing in its arc moves to a threatened one nobody mans.
            bool unmannedHot = hot.Any(g => !posts.Values.Any(p => p.Gun.Item == g.Item));
            bool unmanned = wanted.Any(g => !posts.Values.Any(p => p.Gun.Item == g.Item));
            foreach (var (bot, post) in posts.ToList())
            {
                bool isHot = hot.Any(g => g.Item == post.Gun.Item);
                bool isWanted = isHot || wanted.Any(g => g.Item == post.Gun.Item);
                if (isHot || (isWanted && !unmannedHot))
                {
                    post.ColdSince = double.NaN;
                    continue;
                }
                if (double.IsNaN(post.ColdSince)) { post.ColdSince = now; }
                if ((isWanted ? unmannedHot : unmanned) && now - post.ColdSince >= ColdTime) { ReleasePost(bot, "砲塔沒有目標，換去有威脅的砲塔"); }
            }
            // Hostiles out of every turret's arc for a moment: keep the posts as they are.
            int target = wanted.Count == 0 ? posts.Count : Math.Min(Math.Min(wanted.Count, Math.Max(1, crew.Count - reserve)), Settings.CombatGunners);
            // A boss circles in and out of the arcs: the posts stay (a crisis still takes hands for the repairs).
            if (BossActive && DamageControl.Level < 2) { target = Math.Max(target, Math.Min(posts.Count, Math.Max(1, crew.Count - reserve))); }
            // Fewer posts needed: only once that has lasted a few seconds (or the repairs are critical), no ping-pong.
            if (posts.Count <= target) { excessSince = double.NaN; }
            else if (double.IsNaN(excessSince)) { excessSince = now; }
            bool release = DamageControl.Level >= 2 || (!double.IsNaN(excessSince) && now - excessSince >= ReleaseDelay);
            while (release && posts.Count > target)
            {
                var weakest = posts.OrderBy(p => p.Value.Gun.Threat).ThenBy(p => p.Value.Gun.Facing).First().Key;
                ReleasePost(weakest, DamageControl.Level >= 2 ? "危急損管，人手轉去搶修" : DamageControl.Active ? "要損管，人手轉去修" : "砲塔威脅降低");
            }
            foreach (var gun in wanted)
            {
                if (posts.Count >= target) { break; }
                if (posts.Values.Any(p => p.Gun.Item == gun.Item)) { continue; }
                var bot = PickGunner(crew, gun, now);
                if (bot == null) { continue; }
                var manager = ManagerOf(bot);
                var created = Create(bot, manager, gun, prefab);
                if (created == null)
                {
                    failed[gun.Item] = now + FailCooldown;
                    continue;
                }
                // Another turret task would compete with the post.
                manager.Objectives.RemoveAll(o => o != created && o != watch && o is AIObjectiveOperateItem op && op.Component is Turret);
                posts[bot] = new Post { Gun = gun, Objective = created };
                postObjectives.Add(created);
                Log($"[CWP] 戰鬥崗位：{bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}）→ {gun.Name}（{(gun.Threat >= MinThreat ? $"威脅 {gun.Threat:0.#}" : $"射界有敵蹤 {gun.Facing:0.#}，還沒進射程")}）" +
                    $"｜可用 {crew.Count} 人，要上砲 {target} 座（有敵蹤的砲塔 {wanted.Count}），留 {Math.Max(0, crew.Count - target)} 人{ReserveWhy()}", Color.Orange);
                string lead = gun.Lead != null ? $"，{Bearing(gun.Lead.WorldPosition - mainSub.WorldPosition)}方有{gun.Lead.DisplayName}" : "";
                Speech.Say(bot, Talk.Report, Topic.Gunnery, $"我去{gun.Name}{lead}！", "cwppost", 30f, fresh: true);
            }
            Reserve = Math.Max(0, crew.Count - posts.Count);
        }

        /// <summary>
        /// Stand to before the first shot: combat only starts once a turret fires (or someone outside sees a hostile), so
        /// monsters circling within range left a single watch gunner at the turrets and everyone else at their chores.
        /// A hostile the crew knows about inside any turret's range now mans the posts as well.
        /// </summary>
        private static bool Alert(double now)
        {
            var hot = guns.FirstOrDefault(g => g.Threat >= MinThreat);
            if (hot != null)
            {
                alertUntil = now + AlertHold;
                if (!alerted && !WorldState.InCombat)
                {
                    Log($"[CWP] 戒備：{hot.Name} 射程內有 {hot.Lead?.DisplayName ?? "敵人"}（還沒開火）→ 戰鬥崗位上砲", Color.Orange);
                }
                alerted = true;
            }
            return now < alertUntil;
        }

        /// <summary>
        /// Hands kept off the turrets: with nothing broken, one (whatever comes up next: a leak, a casualty); while damage
        /// control runs, repairshare of the crew; in a crisis crisisshare. Fixed shares kept most of the crew idle while
        /// monsters circled an undamaged sub.
        /// </summary>
        private static int ReserveFor(int crew)
        {
            // A boss: killing it is the damage control. One hand for leaks; in a crisis the repair share, not the crisis share.
            if (BossActive) { return DamageControl.Level >= 2 ? (int)Math.Round(crew * Settings.RepairShare) : crew >= 3 ? 1 : 0; }
            if (DamageControl.Level >= 2) { return (int)Math.Round(crew * Settings.CrisisShare); }
            if (DamageControl.Active) { return (int)Math.Round(crew * Settings.RepairShare); }
            return crew >= 3 ? 1 : 0;
        }

        private static string ReserveWhy() =>
            BossActive ? (DamageControl.Level >= 2 ? "BOSS 戰＋危急損管" : "BOSS 戰，只留一人補洞") :
            DamageControl.Level >= 2 ? "危急損管" : DamageControl.Active ? "損管/急救" : "待命（船沒受損，至少留一人應變）";

        private static Character PickGunner(List<Character> crew, Gun gun, double now)
        {
            Character best = null;
            float bestScore = float.MinValue;
            foreach (var c in crew)
            {
                if (posts.ContainsKey(c) || FireFighting.IsAssigned(c) || !Usable(gun, c, now)) { continue; }
                // Bringing a crewmate air, opening a door for one, cutting itself free.
                if (BuddyAid.IsHelping(c) || SelfRescue.IsBreaching(c) || OutsideRescue.IsRescuer(c)) { continue; }
                var manager = ManagerOf(c);
                var current = manager.CurrentObjective;
                // Something more urgent than the post (fire, the downed, diving gear, fleeing, boarders).
                if (current is AIObjectiveCombat || (current != null && current.Priority > Settings.CombatPriority && !(current is AIObjectiveOperateItem op && op.Component is Turret))) { continue; }
                var profile = Config.GetProfile(c);
                bool seated = gun.Gunner == c || c.IsAnySelectedItem(gun.Controller.Item);
                float score = c.GetSkillLevel(WeaponsSkill)
                    + (profile != null && profile.Tasks.Any(t => t.Order == OperateWeapons) ? 15f : 0f)
                    + (seated ? 40f : 0f)
                    - Math.Min(Distance(c, gun.Controller.Item) / 100f, 25f)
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

        /// <summary>A player, or a bot that is ordered or not managed, at the turret's controls.</summary>
        private static bool Taken(Gun gun, Character except) => Character.CharacterList.Any(c =>
            c != except && !c.IsDead && c.IsAnySelectedItem(gun.Controller.Item) &&
            (!c.IsBot || !Config.IsManagedBot(c) || (ManagerOf(c) is AIObjectiveManager m && m.IsOrder(m.CurrentObjective))));

        /// <summary>
        /// The turret task fell through. Out of ammo it was vanilla giving up after a failed reload (not the way there);
        /// the gunner may try the loaders again next time.
        /// </summary>
        private static string LostReason(Gun gun, Character bot)
        {
            if (!TurretAmmo.IsEmpty(gun.Item)) { return "到不了砲塔"; }
            TurretAmmo.Forgive(bot, gun.Item);
            return "砲塔沒彈藥，裝填失敗";
        }

        private static void ReleasePost(Character bot, string reason)
        {
            if (!posts.TryGetValue(bot, out var post)) { return; }
            posts.Remove(bot);
            postObjectives.Remove(post.Objective);
            // In combat the turret task stays only at the profile's own gunnery priority; otherwise it goes.
            var entry = Config.GetProfile(bot)?.Find(post.Objective, out _);
            bool keep = WorldState.InCombat && entry != null && TaskSpawner.IsActive(entry);
            if (!keep && post.Objective != watch) { ManagerOf(bot)?.Objectives.Remove(post.Objective); }
            if (reason != null) { Log($"[CWP] 戰鬥崗位解除：{bot.Name} @ {post.Gun.Name}（{reason}）", Color.LightGreen); }
        }

        private static void ReleasePosts(string reason)
        {
            if (posts.Count == 0) { return; }
            foreach (var bot in posts.Keys.ToList()) { ReleasePost(bot, null); }
            Reserve = 0;
            if (reason != null) { Log($"[CWP] 戰鬥崗位解除：{reason}", Color.LightGreen); }
        }

        private static void Scan(Submarine mainSub, OrderPrefab prefab, double now)
        {
            if (now < nextScan && guns.All(g => !g.Item.Removed)) { return; }
            nextScan = now + ScanInterval;
            // Keep the same Gun objects: posts and the watch hold on to them.
            var known = new Dictionary<Item, Gun>();
            foreach (var g in guns) { known[g.Item] = g; }
            guns.Clear();
            foreach (var item in prefab.GetMatchingItems(mainSub, mustBelongToPlayerSubOrOutpost: false, requiredTeam: mainSub.TeamID))
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || item.GetComponent<Turret>() is not Turret turret) { continue; }
                var controller = item.FindController(prefab.ControllerTags);
                if (controller == null) { continue; }
                if (!known.TryGetValue(item, out var gun)) { gun = new Gun { Item = item }; }
                gun.Turret = turret;
                gun.Controller = controller;
                guns.Add(gun);
            }
            foreach (var g in guns)
            {
                Vector2 d = g.Item.WorldPosition - mainSub.WorldPosition;
                string side = (d.Y > 100f ? "上" : d.Y < -100f ? "下" : "") + (d.X < -100f ? "左" : d.X > 100f ? "右" : "");
                g.Name = $"{g.Item.Name}（{(side.Length > 0 ? side : "中")}）";
            }
            // Same model on the same side: number them.
            foreach (var group in guns.GroupBy(g => g.Name).Where(x => x.Count() > 1))
            {
                int i = 1;
                foreach (var g in group) { g.Name += $"#{i++}"; }
            }
        }

        /// <summary>
        /// Per turret: threat (known hostiles in range it can aim at, weighted by strength and distance), facing
        /// (known hostiles in its arc at any distance) and who is on it.
        /// </summary>
        private static void Survey(Submarine mainSub, double now)
        {
            foreach (var g in guns)
            {
                g.Threat = 0f;
                g.Facing = 0f;
                g.Lead = null;
                g.LeadScore = 0f;
                g.Gunner = null;
                g.Objective = null;
                g.Busy = false;
            }
            if (guns.Count == 0) { return; }
            bool aware = Awareness.Enabled;
            if (aware) { Spot(mainSub, now); }
            foreach (var enemy in Character.CharacterList)
            {
                if (!Outside(enemy) || (aware && !Known(enemy, now))) { continue; }
                // Awareness off: the watch still only turns to hostiles within sonar range.
                bool far = !aware && Vector2.Distance(enemy.WorldPosition, mainSub.WorldPosition) > Sonar.DefaultSonarRange;
                float strength = enemy.Params.AI?.CombatStrength ?? enemy.MaxVitality;
                float weight = MathHelper.Clamp(strength / 100f, 0.5f, 20f) * Math.Min(enemy.AITurretPriority, 3f);
                bool big = IsBoss(enemy);
                foreach (var g in guns)
                {
                    // A boss is as long as the sub: its nearest part the turret can aim at counts, not its centre.
                    if (!AimPoint(g, enemy, big, out Vector2 aim)) { continue; }
                    float reach = Math.Max(g.Turret.AIRange, 1000f) * ThreatReach;
                    float dist = Vector2.Distance(aim, g.Item.WorldPosition);
                    // Closer counts more: x1.5 point blank, x0.5 at the edge of the range, fading beyond it.
                    float score = weight * (dist <= reach ? 1.5f - dist / reach : 0.5f * reach / dist);
                    if (dist <= reach) { g.Threat += score; }
                    if (far) { continue; }
                    g.Facing += score;
                    if (score > g.LeadScore)
                    {
                        g.LeadScore = score;
                        g.Lead = enemy;
                    }
                }
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsOnPlayerTeam) { continue; }
                if (!c.IsBot)
                {
                    foreach (var g in guns.Where(g => c.IsAnySelectedItem(g.Controller.Item))) { g.Busy = true; }
                    continue;
                }
                if (c.AIController is not HumanAIController ai || !WorldState.IsAvailable(c)) { continue; }
                if (ai.ObjectiveManager.CurrentObjective is not AIObjectiveOperateItem op || op.Component is not Turret turret) { continue; }
                var gun = guns.FirstOrDefault(g => g.Turret == turret);
                if (gun == null) { continue; }
                if (gun.Gunner == null && Config.IsManagedBot(c) && !ai.ObjectiveManager.IsOrder(op))
                {
                    gun.Gunner = c;
                    gun.Objective = op;
                }
                else { gun.Busy = true; }
            }
        }

        /// <summary>A hostile the turrets could fight: not aboard us, not a monster inside a wreck or another sub.</summary>
        private static bool Outside(Character enemy) =>
            WorldState.IsHostile(enemy) && enemy.AITurretPriority > 0f && !WorldState.IsCrewSub(enemy.Submarine) &&
            (enemy.IsHuman || enemy.CurrentHull == null);

        /// <summary>Where the turret would aim at <paramref name="enemy"/>: its centre, or for a boss its nearest limb in the arc.</summary>
        private static bool AimPoint(Gun g, Character enemy, bool big, out Vector2 aim)
        {
            aim = enemy.WorldPosition;
            if (!big || enemy.AnimController?.Limbs == null)
            {
                return g.Turret.IsWithinAimingRadius(aim);
            }
            float best = float.MaxValue;
            bool found = false;
            foreach (var limb in enemy.AnimController.Limbs)
            {
                if (limb == null || limb.IsSevered || limb.Removed) { continue; }
                var p = limb.WorldPosition;
                if (!g.Turret.IsWithinAimingRadius(p)) { continue; }
                float d = Vector2.DistanceSquared(p, g.Item.WorldPosition);
                if (d < best)
                {
                    best = d;
                    aim = p;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>
        /// A known boss (see <see cref="IsBoss"/>) within <see cref="Settings.BossRange"/> starts the boss fight: battle
        /// stations before it is in range, every turret that can bear on any part of it manned, the posts kept while it
        /// circles, one hand left for the leaks (DamageControl took the gunners away four times in a minute and a half
        /// while a Praywhale rammed the hull), and everyone into a diving suit before it hits. Radioed once per boss.
        /// </summary>
        private static void BossWatch(Submarine mainSub, double now)
        {
            if (Settings.BossStrength <= 0f) { return; }
            bool aware = Awareness.Enabled;
            Character nearest = null;
            float best = Settings.BossRange;
            foreach (var enemy in Character.CharacterList)
            {
                if (!Outside(enemy) || !IsBoss(enemy) || (aware && !Known(enemy, now))) { continue; }
                float d = Vector2.Distance(enemy.WorldPosition, mainSub.WorldPosition);
                if (d > best) { continue; }
                best = d;
                nearest = enemy;
            }
            bossesCalled.RemoveWhere(e => e.Removed || e.IsDead);
            if (nearest == null)
            {
                if (boss != null && now >= bossUntil)
                {
                    Log($"[CWP] BOSS 戰結束：{(boss.IsDead ? $"{boss.DisplayName} 被擊殺" : $"{boss.DisplayName} 離開了")}", Color.LightGreen);
                    boss = null;
                }
                return;
            }
            bossUntil = now + BossHold;
            boss = nearest;
            if (!bossesCalled.Add(nearest)) { return; }
            float strength = nearest.Params.AI?.CombatStrength ?? 0f;
            string where = Where(nearest, mainSub);
            string text = $"大型怪物！{where}有 {nearest.DisplayName}，全員就戰鬥崗位，先穿好潛水衣！";
            Log($"[CWP] BOSS 戰：{nearest.DisplayName}（戰力 {strength:0}、生命 {nearest.MaxVitality:0}）在{where} → 能瞄準它的砲塔全部上人、崗位不撤、只留一人補洞、全員先穿潛水衣", Color.Orange);
            reported.Add(nearest);
            sideSaid[Side(nearest, mainSub)] = now;
            // This was the battle stations call: the summary would only repeat it; hostiles called out from now on are new ones.
            stationsCalled = true;
            nextBattleCall = now + BattleCallGap;
            var speaker = contacts.TryGetValue(nearest, out var seen) && Speech.CanSpeak(seen.By) && WorldState.IsAvailable(seen.By) ? seen.By
                : Speech.Anyone(c => posts.ContainsKey(c) || c == watcher);
            if (speaker != null) { Speech.Say(speaker, Talk.Alert, Topic.Contact, text, $"cwpboss{nearest.ID}", 0f, crew: true); }
        }

        private static bool Known(Character enemy, double now) =>
            contacts.TryGetValue(enemy, out var contact) && now - contact.Seen <= ContactMemory;

        /// <summary>
        /// What the crew sees outside: at a powered sonar or nav terminal everything in its range (passive mode: what
        /// is loud enough to show), at a turret's periscope the turret's reach, outside what is in sight, inside what is
        /// loud and close. New sonar contacts are called out.
        /// </summary>
        private static void Spot(Submarine mainSub, double now)
        {
            var sonars = new List<(Character who, Sonar sonar)>();
            var scopes = new List<(Character who, Gun gun)>();
            var inside = new List<Character>();
            var outside = new List<Character>();
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsHuman || !WorldState.IsAvailable(c)) { continue; }
                var selected = c.SelectedItem;
                if (selected?.GetComponent<Sonar>() is Sonar sonar && sonar.HasPower && selected.Condition > 0f) { sonars.Add((c, sonar)); }
                foreach (var g in guns)
                {
                    if (c.IsAnySelectedItem(g.Controller.Item)) { scopes.Add((c, g)); }
                }
                if (WorldState.IsInside(c, mainSub)) { inside.Add(c); }
                else { outside.Add(c); }
            }
            foreach (var enemy in Character.CharacterList)
            {
                if (!Outside(enemy)) { continue; }
                var (by, how) = Spotter(enemy, sonars, scopes, inside, outside);
                if (by == null) { continue; }
                bool fresh = !contacts.TryGetValue(enemy, out var contact);
                if (fresh) { contacts[enemy] = contact = new Contact(); }
                contact.Seen = now;
                contact.By = by;
                contact.How = how;
                if (fresh && (how == "聲納" || how == FarScopeHow))
                {
                    contact.Caller = by;
                    contact.CallVia = how;
                }
            }
            foreach (var gone in contacts.Where(kv => kv.Key.Removed || kv.Key.IsDead || now - kv.Value.Seen > ContactForget).Select(kv => kv.Key).ToList())
            {
                contacts.Remove(gone);
                reported.Remove(gone);
            }
            Callout(mainSub, now);
        }

        private static (Character by, string how) Spotter(Character enemy, List<(Character who, Sonar sonar)> sonars,
            List<(Character who, Gun gun)> scopes, List<Character> inside, List<Character> outside)
        {
            Vector2 pos = enemy.WorldPosition;
            float sound = enemy.AiTarget?.SoundRange ?? 0f;
            foreach (var (who, sonar) in sonars)
            {
                float d = Vector2.Distance(pos, sonar.Item.WorldPosition);
                if (d <= sonar.Range && (sonar.CurrentMode != Sonar.Mode.Passive || d <= sound)) { return (who, "聲納"); }
            }
            foreach (var (who, g) in scopes)
            {
                float d = Vector2.Distance(pos, g.Item.WorldPosition);
                float reach = Math.Max(g.Turret.AIRange, 1000f) * ThreatReach;
                if (d <= reach) { return (who, "潛望鏡"); }
                // Along the barrel the lookout sees much farther; sweeping the turret covers its whole arc.
                if (Settings.Sweep && d <= reach * FarScope && InBeam(g, pos) &&
                    Submarine.CheckVisibility(ConvertUnits.ToSimUnits(g.Item.WorldPosition), ConvertUnits.ToSimUnits(pos), ignoreLevel: false, ignoreSubs: true, ignoreSensors: true) == null)
                {
                    return (who, FarScopeHow);
                }
            }
            foreach (var who in outside)
            {
                if (Vector2.Distance(pos, who.WorldPosition) <= OutsideSight && Awareness.SeesThroughWindows(who, enemy)) { return (who, "目視"); }
            }
            // Loud and close: thumping on the hull, a roar nearby (as intruder noise).
            float noise = Math.Min(sound, Awareness.Settings.HearRange * 3f);
            foreach (var who in inside)
            {
                if (Vector2.Distance(pos, who.WorldPosition) <= noise) { return (who, "聽到"); }
            }
            return (null, null);
        }

        /// <summary>The sonar operator calls out new contacts: a bot on the radio, a player's only in the log.</summary>
        private static void Callout(Submarine mainSub, double now)
        {
            foreach (var group in contacts.Where(kv => kv.Value.Caller != null).GroupBy(kv => kv.Value.Caller).ToList())
            {
                var caller = group.Key;
                if (callouts.TryGetValue(caller, out double next) && now < next) { continue; }
                callouts[caller] = now + CalloutInterval;
                string via = group.Any(kv => kv.Value.CallVia == "聲納") ? "聲納" : "潛望鏡";
                foreach (var kv in group) { kv.Value.Caller = null; }
                var list = group.Select(kv => kv.Key).OrderBy(e => Vector2.DistanceSquared(e.WorldPosition, mainSub.WorldPosition)).ToList();
                string what = list.Count == 1 ? list[0].DisplayName : $"{list.Count} 個目標，最近的是 {list[0].DisplayName}";
                string where = Where(list[0], mainSub);
                Log($"[CWP] {via}：{caller.Name} 發現 {what}（{where}）", Color.LightBlue);
                if (caller.IsBot && WorldState.IsAvailable(caller) &&
                    Speech.Say(caller, Talk.Alert, Topic.Contact, $"{via}發現{what}，在{where}！", "cwpsonar", 0f))
                {
                    foreach (var e in list) { reported.Add(e); }
                    sideSaid[Side(list[0], mainSub)] = now;
                }
            }
        }

        /// <summary>Direction and distance from the sub, e.g. "左下方 45 公尺".</summary>
        private static string Where(Character enemy, Submarine mainSub) =>
            $"{Bearings[Side(enemy, mainSub)]}方 {Meters(enemy, mainSub):0} 公尺";

        private static int Side(Character enemy, Submarine mainSub) => BearingIndex(enemy.WorldPosition - mainSub.WorldPosition);

        private static float Meters(Character enemy, Submarine mainSub) =>
            Vector2.Distance(enemy.WorldPosition, mainSub.WorldPosition) * Physics.DisplayToRealWorldRatio;

        /// <summary>
        /// Battle stations on the radio: when they start, where the known hostiles are, side by side ("戰鬥崗位！左下方
        /// Crawler ×2（40 公尺）、上方 Hammerhead（90 公尺）"); during the fight, hostiles nobody called out yet coming
        /// from a side not called out for a while. Before, only a bot at the sonar called out new contacts, so with the
        /// player at the sonar or the periscopes (the usual case) the fight started without a word about where.
        /// The speaker: the bot that saw them, else a gunner at a post or the watch, else any bot that can talk.
        /// </summary>
        private static void BattleCallouts(Submarine mainSub, bool stations, double now)
        {
            if (!stations)
            {
                if (double.IsNaN(calmSince)) { calmSince = now; }
                else if (stationsCalled && now - calmSince >= CalmReset)
                {
                    stationsCalled = false;
                    reported.Clear();
                }
                return;
            }
            calmSince = double.NaN;
            if (!Settings.Callouts || now < nextBattleCall) { return; }
            reported.RemoveWhere(e => e.Removed || e.IsDead);
            bool aware = Awareness.Enabled;
            var known = Character.CharacterList.Where(e => Outside(e) &&
                (aware ? Known(e, now) : Vector2.Distance(e.WorldPosition, mainSub.WorldPosition) <= Sonar.DefaultSonarRange)).ToList();
            if (known.Count == 0) { return; }
            string head;
            List<IGrouping<int, Character>> sides;
            if (!stationsCalled)
            {
                head = WorldState.InCombat ? "戰鬥崗位！" : "戒備！";
                sides = known.GroupBy(e => Side(e, mainSub)).ToList();
            }
            else
            {
                var fresh = known.Where(e => !reported.Contains(e)).ToList();
                if (fresh.Count == 0) { return; }
                // More from a side just called out: nothing new to say.
                foreach (var e in fresh) { reported.Add(e); }
                sides = fresh.GroupBy(e => Side(e, mainSub)).Where(g => now - sideSaid[g.Key] >= BearingHold).ToList();
                if (sides.Count == 0) { return; }
                head = "又有敵人：";
            }
            sides = sides.OrderBy(g => g.Min(e => Meters(e, mainSub))).ToList();
            string text = head + string.Join("、", sides.Take(MaxSides).Select(g => Describe(g, mainSub))) +
                (sides.Count > MaxSides ? $"，另外還有 {sides.Count - MaxSides} 個方向" : "") + "！";
            stationsCalled = true;
            foreach (var e in known) { reported.Add(e); }
            foreach (var g in sides) { sideSaid[g.Key] = now; }
            nextBattleCall = now + BattleCallGap;
            var nearest = sides[0].OrderBy(e => Meters(e, mainSub)).First();
            var speaker = contacts.TryGetValue(nearest, out var seen) && Speech.CanSpeak(seen.By) && WorldState.IsAvailable(seen.By) ? seen.By
                : Speech.Anyone(c => posts.ContainsKey(c) || c == watcher);
            Log($"[CWP] 敵蹤通報{(speaker == null ? "（沒有能說話的 bot，只記在主控台）" : $"（{speaker.Name}）")}：{text}", Color.LightBlue);
            if (speaker != null) { Speech.Say(speaker, Talk.Alert, Topic.Contact, text, "cwpbattle", 0f); }
        }

        /// <summary>One side for the radio: "左下方 Crawler ×2（40 公尺）", "上方 Mudraptor 等 3 個（55 公尺）".</summary>
        private static string Describe(IGrouping<int, Character> side, Submarine mainSub)
        {
            var list = side.OrderBy(e => Meters(e, mainSub)).ToList();
            var names = list.Select(e => e.DisplayName).Distinct().ToList();
            string what = names.Count > 1 ? $"{names[0]} 等 {list.Count} 個" : list.Count > 1 ? $"{names[0]} ×{list.Count}" : names[0];
            return $"{Bearings[side.Key]}方 {what}（{Meters(list[0], mainSub):0} 公尺）";
        }

        /// <summary>What the turret faces, e.g. "聲納（Eric）發現 Moloch（左下方 45 公尺）".</summary>
        private static string Toward(Gun g, Submarine mainSub)
        {
            if (g.Lead == null) { return ""; }
            string source = contacts.TryGetValue(g.Lead, out var c) ? $"{c.How}（{c.By.Name}）" : "";
            return $"{source}發現 {g.Lead.DisplayName}（{Where(g.Lead, mainSub)}）";
        }

        private static void UpdateWatch(Submarine mainSub, OrderPrefab prefab, double now)
        {
            string off = WorldState.Docked ? "停靠中" : WorldState.AtOutpost ? "在前哨站" : guns.Count == 0 ? "船上沒有可操作的砲塔" : null;
            if (off != null || WorldState.UndockedFor < UndockDelay)
            {
                Release(off ?? "剛離港");
                return;
            }
            // A bot the player ordered to a turret already keeps watch.
            var ordered = OrderedGunner();
            if (ordered != null)
            {
                Release($"{ordered.Name} 奉命操砲");
                return;
            }
            if (watcher != null && !WorldState.IsAvailable(watcher)) { Release($"{watcher.Name} 無法行動"); }
            if (watcher != null && !Config.IsManagedBot(watcher)) { Release($"{watcher.Name} 不再由本模組管理"); }
            if (watcher != null)
            {
                Maintain(mainSub, prefab, now);
                return;
            }
            // In combat the profiles man the turrets; the watch only fills in when nobody does.
            if (WorldState.InCombat && guns.Any(g => g.Gunner != null)) { return; }
            var (bot, gun) = PickWatcher(mainSub, now, exclude: null, freeOnly: false);
            if (bot == null)
            {
                Note("[CWP] 砲塔值班：目前沒有可以站崗的 bot（都有玩家指令、無法行動或沒有可用砲塔）", Color.Orange);
                return;
            }
            if (Assign(bot, gun, prefab, now))
            {
                string toward = gun.Facing >= MinFacing ? $"（{Toward(gun, mainSub)}）" : "";
                Log($"[CWP] 砲塔值班：{bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}）→ {gun.Name}{toward}", Color.LightBlue);
                Speech.Say(bot, Talk.Chatter, Topic.Gunnery, $"我去{gun.Name}值班{toward}。", "cwpwatch", 300f);
            }
        }

        private static void Maintain(Submarine mainSub, OrderPrefab prefab, double now)
        {
            var manager = ManagerOf(watcher);
            var gun = GunOf(watch);
            if (manager == null) { return; }
            // The watch fell through (unreachable, abandoned): skip that turret for a while and set it up again.
            if (watch == null || watch.Abandon || !manager.Objectives.Contains(watch))
            {
                if (gun != null) { failed[gun.Item] = now + FailCooldown; }
                string why = gun == null ? "到不了砲塔" : LostReason(gun, watcher);
                Log($"[CWP] 砲塔值班：{watcher.Name} @ {gun?.Name ?? "砲塔"} 值不了班（{why}），重新安排", Color.Orange);
                watcher = null;
                watch = null;
                awaySince = double.NaN;
                return;
            }
            // Someone else took the turret (a player at the periscope, a better gunner), or it ran dry: watch from a free one nearby.
            bool dry = gun != null && TurretAmmo.IsDry(gun.Item);
            if (gun != null && (dry || gun.Busy || (gun.Gunner != null && gun.Gunner != watcher)))
            {
                var other = PickGun(watcher, now, exclude: gun);
                if (other != null && Retarget(watcher, watch, other, prefab))
                {
                    Log($"[CWP] 砲塔值班：{gun.Name} {(dry ? "沒彈藥了" : "有人使用")}，{watcher.Name} 改到 {other.Name}", Color.LightBlue);
                }
                return;
            }
            // Peace: the crew knows where hostiles are -> the watch moves to the turret facing them.
            if (!WorldState.InCombat && gun != null && Facing(watcher, gun, now) is Gun better)
            {
                lastMove[watcher] = now;
                if (Retarget(watcher, watch, better, prefab))
                {
                    Log($"[CWP] 砲塔值班：{Toward(better, mainSub)} → {watcher.Name} 從 {gun.Name} 改到 {better.Name}", Color.LightBlue);
                    return;
                }
            }
            // Peace, nothing known out there, underway: watch the way ahead (that's where new trouble comes from).
            if (!WorldState.InCombat && gun != null && Ahead(watcher, gun, mainSub, now) is Gun ahead)
            {
                lastMove[watcher] = now;
                if (Retarget(watcher, watch, ahead, prefab))
                {
                    Log($"[CWP] 砲塔值班：船往{Bearing(mainSub.Velocity)}開、沒有敵蹤 → {watcher.Name} 從 {gun.Name} 改到 {ahead.Name}（看前方）", Color.LightBlue);
                    return;
                }
            }

            var current = manager.CurrentObjective;
            if (current == watch)
            {
                awaySince = double.NaN;
                return;
            }
            // In combat the profiles and the gunner placement decide; a crisis needs every hand.
            if (WorldState.InCombat || DamageControl.Level >= 2) { return; }
            if (double.IsNaN(awaySince))
            {
                awaySince = now;
                return;
            }
            if (now - awaySince < HandoverDelay) { return; }
            var (bot, next) = PickWatcher(mainSub, now, exclude: watcher, freeOnly: true);
            string what = Reports.Describe(current);
            if (bot == null)
            {
                Note($"[CWP] 砲塔值班暫停：{watcher.Name} 在處理 {what}，沒有空閒的人接手", Color.Orange);
                return;
            }
            var old = watcher;
            Release(null);
            if (Assign(bot, next, prefab, now))
            {
                Log($"[CWP] 值班交接：{old.Name} 去處理 {what} → {bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}）接手 {next.Name}", Color.LightBlue);
                Speech.Say(bot, Talk.Chatter, Topic.Gunnery, $"{old.DisplayName}去忙了，{next.Name}我來顧。", "cwpwatchswap", 120f);
            }
        }

        /// <summary>Best bot for the watch: weapons skill, gunnery in its profile, close to a free turret, not busy.</summary>
        private static (Character bot, Gun gun) PickWatcher(Submarine mainSub, double now, Character exclude, bool freeOnly)
        {
            Character best = null;
            Gun bestGun = null;
            float bestScore = float.MinValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == exclude || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsInside(c, mainSub)) { continue; }
                if (c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                var profile = Config.GetProfile(c);
                if (profile == null || Escort.HasActiveOrders(manager)) { continue; }
                var current = manager.CurrentObjective;
                bool busy = current != null && current.Priority >= Settings.WatchPriority;
                if (busy && freeOnly) { continue; }
                var gun = PickGun(c, now, exclude: null);
                if (gun == null) { continue; }
                float score = c.GetSkillLevel(WeaponsSkill)
                    + (profile.Tasks.Any(t => t.Order == OperateWeapons) ? 15f : 0f)
                    - Math.Min(Distance(c, gun.Controller.Item) / 100f, 25f)
                    - (busy ? 30f : 0f)
                    - (WorldState.IsCaregiver(c) ? 20f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                    bestGun = gun;
                }
            }
            return (best, bestGun);
        }

        /// <summary>The usable turret nobody else is on facing known hostiles the most, else covering the way ahead, else the closest.</summary>
        private static Gun PickGun(Character bot, double now, Gun exclude) =>
            guns.Where(g => g != exclude && !g.Busy && (g.Gunner == null || g.Gunner == bot) && Usable(g, bot, now))
                .OrderByDescending(g => g.Facing >= MinFacing ? g.Facing : 0f)
                .ThenByDescending(g => Settings.WatchAhead && Submarine.MainSub is Submarine sub && Moving(sub) && CoversHeading(g, sub.Velocity))
                .ThenBy(g => Distance(bot, g.Controller.Item))
                .FirstOrDefault();

        private static bool Moving(Submarine sub) => sub.Velocity.LengthSquared() >= HeadingSpeed * HeadingSpeed;

        /// <summary>The turret can aim along the sub's heading.</summary>
        private static bool CoversHeading(Gun g, Vector2 velocity) =>
            velocity.LengthSquared() > 0.0001f && g.Turret.IsWithinAimingRadius(g.Item.WorldPosition + Vector2.Normalize(velocity) * 2000f);

        /// <summary>Nothing known out there and the watch's turret can't aim ahead: a free one that can (null = stay).</summary>
        private static Gun Ahead(Character bot, Gun gun, Submarine mainSub, double now)
        {
            if (!Settings.WatchAhead || !Moving(mainSub) || guns.Any(g => g.Facing >= MinFacing)) { return null; }
            if (lastMove.TryGetValue(bot, out double t) && now - t < HeadingHold) { return null; }
            var v = mainSub.Velocity;
            if (CoversHeading(gun, v)) { return null; }
            return guns.Where(g => g != gun && !g.Busy && (g.Gunner == null || g.Gunner == bot) && Usable(g, bot, now) && CoversHeading(g, v))
                .OrderBy(g => Distance(bot, g.Controller.Item))
                .FirstOrDefault();
        }

        internal static string Bearing(Vector2 v) => Bearings[BearingIndex(v)];

        /// <summary>One of the 8 <see cref="Bearings"/> (0 = right, counter-clockwise).</summary>
        private static int BearingIndex(Vector2 v)
        {
            int i = (int)Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4));
            return (i + 8) % 8;
        }

        /// <summary>The barrel points at <paramref name="pos"/> within <see cref="BeamHalf"/>.</summary>
        private static bool InBeam(Gun g, Vector2 pos)
        {
            Vector2 to = pos - g.Item.WorldPosition;
            float angle = (float)Math.Atan2(to.Y, to.X);
            return Math.Abs(MathUtils.GetShortestAngle(angle, -g.Turret.BarrelRotation)) <= BeamHalf;
        }

        /// <summary>Prefix of <see cref="Turret.CrewAIOperate"/>: nudges the cursor so the postfix can tell whether vanilla aimed at anything.</summary>
        public static void SweepPrefix(Character character, out Vector2 __state)
        {
            __state = Vector2.Zero;
            if (!Settings.Sweep || !Config.Enabled || !Config.IsAuthority || character == null || !Config.IsManagedBot(character)) { return; }
            __state = character.CursorPosition + SweepMark;
            character.CursorPosition = __state;
        }

        /// <summary>
        /// Postfix of <see cref="Turret.CrewAIOperate"/>: with nothing to aim at (no target, no ice spire in the way), the
        /// bot sweeps the turret slowly back and forth across its arc like a lookout, instead of staring one way.
        /// </summary>
        public static void SweepPostfix(Turret __instance, Character character, Vector2 __state)
        {
            try
            {
                if (character == null || __state == Vector2.Zero || character.CursorPosition != __state) { return; }
                // Only a bot actually at the periscope turns the turret.
                if (__instance.currentTarget == null && character.SelectedItem?.GetComponent<Controller>() != null && Sweep(__instance, character)) { return; }
                character.CursorPosition = __state - SweepMark;
            }
            catch (Exception e) { Patches.Log("Gunnery.Sweep", e); }
        }

        private static bool Sweep(Turret turret, Character character)
        {
            float min = turret.minRotation, max = turret.maxRotation;
            float arc = max - min;
            if (arc < 0.2f) { return false; }
            // Turrets don't all sweep in step.
            double t = Timing.TotalTime + turret.Item.ID % 97;
            float angle;
            if (arc >= MathHelper.TwoPi - 0.05f)
            {
                angle = min + (float)(t * SweepSpeed % MathHelper.TwoPi);
            }
            else
            {
                float span = Math.Max(arc - 2f * SweepMargin, 0.01f);
                float phase = (float)(t * SweepSpeed % (2f * span));
                angle = min + SweepMargin + (phase < span ? phase : 2f * span - phase);
            }
            // Turret rotation r points along (cos r, -sin r) in world space (vanilla: rotation = -angle of the aim vector).
            Vector2 point = turret.Item.WorldPosition + new Vector2((float)Math.Cos(angle), -(float)Math.Sin(angle)) * 1500f;
            character.CursorPosition = character.Submarine != null ? point - character.Submarine.Position : point;
            return true;
        }

        /// <summary>A free turret facing the known hostiles clearly more than the watch's own (null = stay put).</summary>
        private static Gun Facing(Character bot, Gun gun, double now)
        {
            if (lastMove.TryGetValue(bot, out double t) && now - t < Settings.SwapHold) { return null; }
            var best = guns.Where(g => g != gun && !g.Busy && (g.Gunner == null || g.Gunner == bot) && Usable(g, bot, now))
                .OrderByDescending(g => g.Facing)
                .FirstOrDefault();
            return best != null && best.Facing >= MinFacing && best.Facing > gun.Facing && best.Facing >= gun.Facing * ThreatRatio ? best : null;
        }

        private static bool Usable(Gun g, Character bot, double now) =>
            !g.Item.Removed && g.Item.Condition > 0f && g.Controller.Item.IsInteractable(bot) && !TurretAmmo.IsDry(g.Item) &&
            !(failed.TryGetValue(g.Item, out double until) && now < until);

        private static bool Assign(Character bot, Gun gun, OrderPrefab prefab, double now)
        {
            var manager = ManagerOf(bot);
            if (manager == null) { return false; }
            var created = Create(bot, manager, gun, prefab);
            if (created == null)
            {
                failed[gun.Item] = now + FailCooldown;
                return false;
            }
            // Leftover turret tasks (from the last fight) would compete with the watch.
            manager.Objectives.RemoveAll(o => o != created && o is AIObjectiveOperateItem op && op.Component is Turret);
            watcher = bot;
            watch = created;
            awaySince = double.NaN;
            lastNote = null;
            return true;
        }

        /// <summary>Ends the watch. In combat the turret task stays (the profile's gunnery takes it over).</summary>
        private static void Release(string reason)
        {
            if (watcher == null)
            {
                watch = null;
                return;
            }
            var manager = ManagerOf(watcher);
            if (manager != null && watch != null && !WorldState.InCombat) { manager.Objectives.Remove(watch); }
            if (reason != null) { Log($"[CWP] 砲塔值班解除：{reason}", Color.LightGreen); }
            watcher = null;
            watch = null;
            awaySince = double.NaN;
            lastNote = null;
        }

        private static Character OrderedGunner() => Character.CharacterList.FirstOrDefault(c =>
            c.IsBot && WorldState.IsAvailable(c) && c.AIController is HumanAIController ai &&
            ai.ObjectiveManager.CurrentOrders.Any(o => o?.Objective is AIObjectiveOperateItem op && op.Component is Turret));

        /// <summary>
        /// Moves the better gunner to the hotter turret: a swap when both are seated at turrets close to each other,
        /// or a move to an unmanned hot turret nearby. One change per round, confirmed on two checks in a row.
        /// </summary>
        private static void Place(OrderPrefab prefab, double now)
        {
            Gun bestFrom = null, bestTo = null;
            float bestGain = 0f;
            foreach (var from in guns)
            {
                var a = from.Gunner;
                if (a == null || !Movable(a, from, now)) { continue; }
                float skillA = a.GetSkillLevel(WeaponsSkill);
                foreach (var to in guns)
                {
                    if (to == from || to.Busy || to.Threat < MinThreat || to.Threat < from.Threat * ThreatRatio) { continue; }
                    if (!Usable(to, a, now) || !Near(a, to.Controller.Item)) { continue; }
                    float gain;
                    var b = to.Gunner;
                    if (b == null) { gain = (to.Threat - from.Threat) * Math.Max(skillA, 1f); }
                    else
                    {
                        if (!Movable(b, to, now) || !Near(b, from.Controller.Item)) { continue; }
                        float diff = skillA - b.GetSkillLevel(WeaponsSkill);
                        if (diff < Settings.SwapSkill || diff <= 0f) { continue; }
                        gain = (to.Threat - from.Threat) * diff;
                    }
                    if (gain > bestGain)
                    {
                        bestGain = gain;
                        bestFrom = from;
                        bestTo = to;
                    }
                }
            }
            if (bestFrom == null)
            {
                pending = null;
                return;
            }
            var gunner = bestFrom.Gunner;
            var other = bestTo.Gunner;
            string key = $"{gunner.ID}>{bestTo.Item.ID}";
            if (pending != key)
            {
                pending = key;
                return;
            }
            pending = null;
            float threatFrom = bestFrom.Threat, threatTo = bestTo.Threat;
            if (!Retarget(gunner, bestFrom.Objective, bestTo, prefab)) { return; }
            lastMove[gunner] = now;
            if (other == null)
            {
                Log($"[CWP] 砲手調度：{gunner.Name}（武器 {gunner.GetSkillLevel(WeaponsSkill):0}）{bestFrom.Name} → {bestTo.Name}（威脅 {threatFrom:0.#} → {threatTo:0.#}）", Color.Orange);
                return;
            }
            Retarget(other, bestTo.Objective, bestFrom, prefab);
            lastMove[other] = now;
            Log($"[CWP] 砲手調度：{gunner.Name}（武器 {gunner.GetSkillLevel(WeaponsSkill):0}）↔ {other.Name}（武器 {other.GetSkillLevel(WeaponsSkill):0}）：" +
                $"{gunner.Name} 去 {bestTo.Name}（威脅 {threatTo:0.#}），{other.Name} 去 {bestFrom.Name}（威脅 {threatFrom:0.#}）", Color.Orange);
        }

        /// <summary>Seated at the turret, not moved recently, and not pinned to tagged turrets by its profile.</summary>
        private static bool Movable(Character bot, Gun gun, double now)
        {
            if (lastMove.TryGetValue(bot, out double t) && now - t < Settings.SwapHold) { return false; }
            if (!bot.IsAnySelectedItem(gun.Controller.Item) || gun.Objective == null) { return false; }
            var entry = Config.GetProfile(bot)?.Find(gun.Objective, out _);
            return entry == null || entry.TargetTag.IsEmpty;
        }

        /// <summary>Points the bot's turret task at another turret (a new task, the old one removed).</summary>
        private static bool Retarget(Character bot, AIObjectiveOperateItem old, Gun gun, OrderPrefab prefab)
        {
            var manager = ManagerOf(bot);
            if (manager == null) { return false; }
            var created = Create(bot, manager, gun, prefab);
            if (created == null) { return false; }
            if (old != null && old != created) { manager.Objectives.Remove(old); }
            if (old != null && old == watch) { watch = created; }
            if (old != null && posts.TryGetValue(bot, out var post) && post.Objective == old)
            {
                postObjectives.Remove(old);
                post.Objective = created;
                post.Gun = gun;
                postObjectives.Add(created);
            }
            return true;
        }

        private static AIObjectiveOperateItem Create(Character bot, AIObjectiveManager manager, Gun gun, OrderPrefab prefab)
        {
            var own = manager.Objectives.OfType<AIObjectiveOperateItem>().FirstOrDefault(o => o.Component == gun.Turret);
            if (own != null) { return own; }
            var option = prefab.Options.Any() ? prefab.Options.First() : Identifier.Empty;
            var order = new Order(prefab, option, gun.Item, prefab.GetTargetItemComponent(gun.Item), orderGiver: bot);
            if (manager.CreateObjective(order, 1f) is not AIObjectiveOperateItem created || created.Abandon || !created.CanBeCompleted) { return null; }
            manager.AddObjective(created);
            return manager.Objectives.Contains(created) ? created : null;
        }

        private static Gun GunOf(AIObjectiveOperateItem objective) =>
            objective == null ? null : guns.FirstOrDefault(g => g.Turret == objective.Component);

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        /// <summary>Close enough to switch turrets: climbing counts double.</summary>
        private static bool Near(Character bot, Item target) =>
            bot.Submarine == target.Submarine && Distance(bot, target) <= Settings.SwapRange;

        private static float Distance(Character bot, Item target) =>
            Math.Abs(bot.WorldPosition.X - target.WorldPosition.X) + Math.Abs(bot.WorldPosition.Y - target.WorldPosition.Y) * 2f;

        private static void Log(string message, Color color) => DebugConsole.NewMessage(message, color);

        /// <summary>Logs a recurring state once, until something changes.</summary>
        private static void Note(string message, Color color)
        {
            if (message == lastNote) { return; }
            lastNote = message;
            DebugConsole.NewMessage(message, color);
        }

        public static string Summary()
        {
            if (!Settings.Watch && !Settings.Swap) { return "砲塔：值班與砲手調度已關閉"; }
            string duty = watcher == null ? "無" : $"{watcher.Name} @ {GunOf(watch)?.Name ?? "?"}" +
                (double.IsNaN(awaySince) ? "" : $"（暫離 {Timing.TotalTime - awaySince:0} 秒）");
            string list = guns.Count == 0 ? "（沒有砲塔）" : string.Join("、", guns.Select(g =>
                $"{g.Name} 威脅 {g.Threat:0.#} {(g.Gunner != null ? g.Gunner.Name : g.Busy ? "有人" : "無人")}"));
            string stations = posts.Count == 0 ? "" : $"｜戰鬥崗位 {string.Join("、", posts.Select(p => $"{p.Key.Name}@{p.Value.Gun.Name}"))}（留 {Reserve} 人損管/急救）";
            double now = Timing.TotalTime;
            var seen = contacts.Values.Where(c => now - c.Seen <= ContactMemory).ToList();
            string known = !Awareness.Enabled ? "" : seen.Count == 0 ? "｜已知敵蹤：無"
                : $"｜已知敵蹤：{string.Join("、", seen.GroupBy(c => c.How).Select(g => $"{g.Key} {g.Count()}"))}";
            string bossNote = Boss is Character b ? $"｜BOSS 戰：{b.DisplayName}" : "";
            return $"砲塔：值班 {duty}｜{list}{stations}{bossNote}{known}{TurretAmmo.Summary(guns)}";
        }
    }
}
