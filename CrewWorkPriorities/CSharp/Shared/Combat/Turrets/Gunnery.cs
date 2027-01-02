using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Turret watch: whoever has the ship's watch (Duties/ShipWatch) and nothing to do sits at a turret; at sea at the one
    /// facing the hostiles the crew knows about (sonar, periscopes, crew outside, heard), in port at one near the reactor.
    /// Battle stations: in combat a share of the crew mans the threatened turrets ahead of repairs (skill only ranks
    /// who goes where), the rest stays on damage control and first aid. One planner decides who sits where
    /// (<see cref="PlanPosts"/>).
    /// </summary>
    internal static partial class Gunnery
    {
        internal static Module Register() => new Module("砲塔值班")
        {
            Tick = (m, c) => Update(),
            // 2.22.2 M2: far fire is deleted; an old <FarFire> element is read as retired (one "已移除" note, no unknown-element warning).
            Sections = new[] { new SettingsSection("Gunnery", Settings.Load), new SettingsSection("FarFire", r => r.Retire("enabled", "arrival", "drag", "railgun")) },
            // 2.22.2 M3: the one turret policy on Turret.CrewAIOperate (Gunnery.Sweep.cs): TurretAmmo's dry-gunner wait first,
            // then the lookout sweep (a bot at a periscope with nothing to aim at sweeps the turret back and forth).
            Patches = p => p.Patch(typeof(Turret), nameof(Turret.CrewAIOperate), typeof(Gunnery), prefix: nameof(TurretPolicyPrefix), postfix: nameof(SweepPostfix), priority: Patcher.First)
        };

        private const double UpdateInterval = 2.0;
        private const double ScanInterval = 10.0;
        /// <summary>The second gunner busy elsewhere this long comes off his turret.</summary>
        private const double HandoverDelay = 20.0;
        /// <summary>A turret whose watch falls through (unreachable, no controller) is skipped this long.</summary>
        private const double FailCooldown = 60.0;
        /// <summary>A turret facing this much threat is hot.</summary>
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
        /// <summary>A bot walks about this fast to a turret (px/s, 1.5 m/s); ladders already count double in <see cref="Distance"/>.</summary>
        private const float WalkSpeed = 150f;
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
            /// <summary>2.21.0: the post's lease on the work board (null: none, the Gun kind off), and since when it was seen ended without its OnEnd (NaN: not).</summary>
            public BoardLease Lease;
            public double LeaseLostAt = double.NaN;
        }

        private static Dictionary<Character, Post> posts => Mine.posts;
        private static HashSet<AIObjective> postObjectives => Mine.postObjectives;
        /// <summary>Managed crew left for damage control and first aid besides the gunners at their posts.</summary>
        public static int Reserve { get => Mine.Reserve; private set => Mine.Reserve = value; }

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
            /// <summary>A fresh boss contact inside this gun's arc, combat reach and the ship's boss watch range.</summary>
            public Character AmmoThreat;
            /// <summary>Managed bot whose current objective is this turret (not ordered).</summary>
            public Character Gunner;
            public AIObjectiveOperateItem Objective;
            /// <summary>A player at the periscope, or a bot ordered (or not managed) operating it.</summary>
            public bool Busy;
        }

        private sealed class Contact
        {
            public double Seen;
            /// <summary>Where it was when last seen (2.21.1, 6b: a contact older than ContactMemory is looked for there).</summary>
            public Vector2 Pos;
            /// <summary>When and how it was first spotted (for the fight's summary line).</summary>
            public double First;
            public string FirstHow;
            /// <summary>Who saw it last and how (sonar, periscope, outside, heard).</summary>
            public Character By;
            public string How;
            /// <summary>Sonar operator (or lookout) who has yet to call it out.</summary>
            public Character Caller;
            public string CallVia;
        }

        /// <summary>Hostiles outside the crew knows about (awareness on).</summary>
        private static Dictionary<Character, Contact> contacts => Mine.contacts;
        private static Dictionary<Character, double> callouts => Mine.callouts;
        private static List<Gun> guns => Mine.guns;
        private static Dictionary<Item, double> failed => Mine.failed;
        private static Dictionary<Character, double> lastMove => Mine.lastMove;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref double nextScan => ref Mine.nextScan;
        private static ref Character watcher => ref Mine.watcher;
        private static ref AIObjectiveOperateItem watch => ref Mine.watch;
        private static ref string lastNote => ref Mine.lastNote;
        /// <summary>Battle stations also before the first shot: a known hostile within a turret's range (held this long after).</summary>
        private const double AlertHold = 15.0;
        private static ref double alertUntil => ref Mine.alertUntil;
        private static ref bool alerted => ref Mine.alerted;
        /// <summary>Battle callouts: at most this often, the same side again only after BearingHold, at most MaxSides sides a line.</summary>
        private const double BattleCallGap = 6.0;
        private const double BearingHold = 25.0;
        private const int MaxSides = 3;
        /// <summary>No battle stations this long: the next fight starts with a new summary.</summary>
        private const double CalmReset = 20.0;
        /// <summary>Hostiles already called out (by the sonar or a battle callout), and when each side was last called out.</summary>
        private static HashSet<Character> reported => Mine.reported;
        private static double[] sideSaid => Mine.sideSaid;
        private static ref bool stationsCalled => ref Mine.stationsCalled;
        private static ref double nextBattleCall => ref Mine.nextBattleCall;
        private static ref double calmSince => ref Mine.calmSince;
        /// <summary>Boss fight: a known boss within BossRange (held this long after it was last there).</summary>
        private const double BossHold = 20.0;
        private static ref double bossUntil => ref Mine.bossUntil;
        private static ref Character boss => ref Mine.boss;
        private static HashSet<Character> bossesCalled => Mine.bossesCalled;
        /// <summary>More posts than needed since then: released only after <see cref="ReleaseDelay"/> (hostiles circle in and out of the arcs).</summary>
        private const double ReleaseDelay = 8.0;
        private static ref double excessSince => ref Mine.excessSince;

        /// <summary>The watch's turret task, the one's he is relieving, or the second gunner's (all at the watch's priority).</summary>
        public static bool IsWatch(AIObjective objective) => objective != null && (objective == watch || objective == relievedWatch || objective == mateWatch);
        /// <summary>The watcher's own turret task only, not the second gunner's (other work may take the watcher itself, never him).</summary>
        public static bool IsMainWatch(AIObjective objective) => objective != null && objective == watch;
        public static bool IsPost(AIObjective objective) => postObjectives.Count > 0 && objective != null && postObjectives.Contains(objective);
        /// <summary>
        /// Holds a battle post. 2.21.1 (7d, &lt;StationFixes gunpost&gt;): not while the post's lease is parked (its holder was
        /// called away by something more urgent), so the other features don't hold it at a seat it already left.
        /// </summary>
        public static bool HoldsPost(Character character) => character != null && posts.TryGetValue(character, out var post) && !SeatParked(post.Lease);
        /// <summary>
        /// Has a battle post, parked or not: for the cap that keeps a gunner's rescue below its post (PriorityRules), so a park
        /// can still resume (dropping the cap at the park let the rescue outrank the post and the park always expire). Picking
        /// a hand (the dispatch, the helpers) uses <see cref="HoldsPost"/>.
        /// </summary>
        public static bool HoldsPostAny(Character character) => character != null && posts.ContainsKey(character);
        /// <summary>On the watch at sea, at a battle station or seated at a turret by its profile (a parked seat lease isn't, as for <see cref="HoldsPost"/>).</summary>
        public static bool IsGunner(Character character) => character != null &&
            ((KeepsSeat(character) && !OnlyWaits(character)) || (character == mate && !SeatParked(mateLease)) ||
             HoldsPost(character) || guns.Any(g => g.Gunner == character));
        /// <summary>The seat's lease is parked (2.22.9: gunpost is retired, always on).</summary>
        private static bool SeatParked(BoardLease lease) => lease != null && Parked(lease);

        /// <summary>
        /// The watch's own priority; in combat whatever ranks higher, the watch or the profile's gunnery. At a dock, and while he has
        /// other work on the board, his seat is only where he waits: under every chore, over idling. A chore or a round he had begun waits
        /// once a hostile is known. In calm a leak is no offer of the board but on each bot's own list, where a turret (50) comes before
        /// the fourth task and those after it: whoever the seal guard counts on for a room goes there first (with a hostile known only
        /// when nobody else has the room), and the only bot there is does all his work before he sits.
        /// </summary>
        public static float Priority(Character character, AIObjective objective)
        {
            if (objective == watch && (WorldState.Docked || (Leases.Of(character) is BoardLease job && !(Alarm && job.Class > WorkClass.Support)))) { return WaitingRank; }
            if (!atStations && (SealGuard.CountsOn(character, alone: Alarm) || (!Alarm && ShipWatch.Fit < 2))) { return WaitingRank; }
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
            double now = GameClock.Now;
            TurretAmmo.PassOrders(now);
            DefendPosts(now);
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            if (!PostsOn) { Mine.musterUntil = double.NegativeInfinity; }
            if (Settings.Off)
            {
                Release("已關閉");
                ReleaseMate("已關閉");
                ReleasePosts(null);
                return;
            }
            var mainSub = Submarine.MainSub;
            if (mainSub == null || !OrderPrefab.Prefabs.TryGet(OperateWeapons, out OrderPrefab prefab)) { return; }

            WorldState.Refresh();
            Scan(mainSub, prefab, now);
            Survey(mainSub, now);
            FindLead(mainSub, now);
            // 2.25.2 (fightback): under fire or not, before the ammunition and the posts read it.
            WatchFire(mainSub, now);
            BossWatch(mainSub, now);
            bool alert = Stations(now);
            bool stations = NeedStations(alert, Mustering(now), DamageControl.Level);
            TurretAmmo.Update(mainSub, guns, now, PostsOn && stations);
            AmmoStock.Update(mainSub, guns, now);
            // 2.22.9 K3 (D1): the kind off (board mode off or shadow, or struck out) means vanilla: no post is kept, and the ones the
            // planner had are let go with the reason (PostsOn, PostsOffWhy).
            string postsOff = PostsOffWhy;
            // 2.20.7: one owner of who sits where. Battle stations take the watch (and its second gunner) over as
            // posts, so the watch's own moves never compete with the posts' planner.
            if (PostsOn && stations)
            {
                if (!atStations) { StandTo(); }
                LeaveSeat();
                UpdatePosts(mainSub, prefab, now);
                ReportFire(mainSub, now);
            }
            else
            {
                ReleasePosts(postsOff ?? (Mustering(now) ? "危急損管，暫緩整備" : alerted ? "敵人離開射程" : "戰鬥結束或不用再掩護"));
                UpdateSeat(mainSub, prefab, now);
            }
            if (!Settled) { lastAlarm = now; }
            // 2.21.0: the seats just decided hold their leases on the work board (the Gun kind on; nothing otherwise).
            SyncLeases(now);
            // In a drill a newly assigned gunner can start walking on this very tick. Send its ammunition alongside.
            TurretAmmo.PreparePosts(guns);
            atStations = stations;
            Callout(mainSub, stations, now);
            BattleCallouts(mainSub, stations, now);
            if (!WorldState.InCombat && now >= alertUntil) { alerted = false; }
            FightStats(mainSub, stations, now);
        }

        /// <summary>Battle stations are up: a fight, the alert (a known hostile in range), a boss, or someone outside asked for cover.</summary>
        private static bool Stations(double now) =>
            WorldState.InCombat || Balanced || ((Settings.CombatGunners > 0 || Settings.Callouts) && Alert(now)) || BossActive || FieldsOfFire.CoverAsked(now);

        private static Gun GunOf(AIObjectiveOperateItem objective) =>
            objective == null ? null : guns.FirstOrDefault(g => g.Turret == objective.Component);

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        private static float Distance(Character bot, Item target) =>
            Math.Abs(bot.WorldPosition.X - target.WorldPosition.X) + Math.Abs(bot.WorldPosition.Y - target.WorldPosition.Y) * 2f;

        /// <summary>An ordinary order of the turrets (who goes where, who comes off): detail. What the host should know goes to Log.Problem, Log.Key or Note.</summary>
        private static void Log(string message, Color color) => CrewWorkPriorities.Log.Detail(LogArea.Combat, message, color);

        /// <summary>Logs a recurring state once, until something changes.</summary>
        private static void Note(string message, Color color)
        {
            if (message == lastNote) { return; }
            lastNote = message;
            CrewWorkPriorities.Log.Line(message, color);
        }

        public static string Summary()
        {
            if (Settings.Off) { return "砲塔：值班與砲手調度已關閉"; }
            string duty = (watcher == null ? "無" : $"{watcher.Name} @ {GunOf(watch)?.Name ?? "?"}" +
                (relieved == null ? "" : $"（{relieved.Name} 等他坐好才下來）")) +
                (mate == null ? "" : $"＋第二砲手 {mate.Name} @ {GunOf(mateWatch)?.Name ?? "?"}") + ShipWatch.Turns();
            string list = guns.Count == 0 ? "（沒有砲塔）" : string.Join("、", guns.Select(g =>
                $"{g.Name} 威脅 {g.Threat:0.#} {(g.Gunner != null ? g.Gunner.Name : g.Busy ? "有人" : "無人")}"));
            string stations = posts.Count == 0 ? "" : $"｜戰鬥崗位 {string.Join("、", posts.Select(p => $"{p.Key.Name}@{p.Value.Gun.Name}"))}（留 {Reserve} 人損管/急救）";
            double now = GameClock.Now;
            var seen = contacts.Values.Where(c => now - c.Seen <= ContactMemory).ToList();
            string known = !Awareness.Enabled ? "" : seen.Count == 0 ? "｜已知敵蹤：無"
                : $"｜已知敵蹤：{string.Join("、", seen.GroupBy(c => c.How).Select(g => $"{g.Key} {g.Count()}"))}";
            string bossNote = Boss is Character b ? $"｜BOSS 戰：{b.DisplayName}" : "";
            // 2.22.8 K5 (8C-8, gunnergrace): the round's second-gunner picks and the picks the grace held back.
            string mates = Fixes.CombatGunnerGrace.On && MatePicks + MateHeld > 0 ? $"｜第二砲手本回合換上 {MatePicks} 次（緩衝擋下 {MateHeld} 次）" : "";
            return $"砲塔：值班 {duty}｜{list}{stations}{bossNote}{known}{mates}{TurretAmmo.Summary(guns)}";
        }
    }
}
