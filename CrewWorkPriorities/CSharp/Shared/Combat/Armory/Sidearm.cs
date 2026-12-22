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
    /// 2.25.0: in peace a pistol, the heavy weapons stay in the armory (Sidearm.Tier.cs).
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
            /// <summary>2.25.0: "sidearm": a pistol in peace, heavy weapons in the armory; "best": the best weapon, as 2.23.0.</summary>
            public static string Peace = "sidearm";
            /// <summary>What heavy weapons are drawn for (<see cref="HeavyFor"/>): boarding, station, escort, enemy.</summary>
            public static Identifier[] Heavy = Array.Empty<Identifier>();
            /// <summary>Security keeps its heavy weapon in peace too.</summary>
            public static bool Guards;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 24f);
                Ammo = r.Int("ammo", 1, 0, 5);
                MaxRank = r.Int("maxrank", 9, 0, 99);
                Lock = r.Bool("lock", true);
                Margin = r.Float("margin", 25f, 0f, 500f);
                Peace = r.Choice("peace", "sidearm", "sidearm", "best");
                Heavy = r.Ids("heavyfor", "boarding,station,escort,enemy");
                foreach (var word in Heavy.Where(h => !DrawWords.Contains(h.Value))) { r.Warn($"<Sidearm heavyfor>：看不懂 {word}（可用 {string.Join(", ", DrawWords)}）"); }
                Guards = r.Bool("guards", false);
            }
        }

        private const float Useless = 0.5f;
        private const double RetryDelay = 300.0;
        private const double AmmoRetry = 120.0;
        private const double JobTimeout = 150.0;
        private const double ReportInterval = 600.0;

        /// <summary>A trip under way (2.22.9, D-7.2: the record is its want's BoardJob.State, Sidearm.Trips.cs).</summary>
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
            /// <summary>2.22.7 (K4, jobswave2): the board lease it carries out (null: the old pick and its errand claim).</summary>
            public BoardLease Lease;
        }

        private static readonly Dictionary<(Character, Item), double> failed = new Dictionary<(Character, Item), double>();
        private static readonly Dictionary<Character, double> ammoRetry = new Dictionary<Character, double>();
        private static readonly HashSet<Character> short_ = new HashSet<Character>();
        private static double nextReport;

        /// <summary>
        /// 2.22.8 K5 (ROADMAP W5, &lt;BoardFixes jobswave2&gt;): the weapon this bot failed to fetch is passed over for a while.
        /// On the board it is the failure memory's (Refused, the same 300 s; key: the job kind, the weapon, the sidearm
        /// source), off it the old mark.
        /// </summary>
        private static bool Failed(Character bot, Item gun, double now) =>
            ChoreBoard.On ? FailMemory.IsHeld(bot, GunKey(gun), now) : failed.TryGetValue((bot, gun), out double until) && now < until;

        /// <summary>W5: remembers a failed fetch of <paramref name="gun"/> by <paramref name="bot"/> (see <see cref="Failed"/>).</summary>
        private static void MarkFailed(Character bot, Item gun, double now)
        {
            if (ChoreBoard.On) { FailMemory.Note(bot, GunKey(gun), EndCause.Refused, now, "沒拿到常備武器"); }
            else { failed[(bot, gun)] = now + RetryDelay; }
        }

        /// <summary>W5: an ammo trip that brought nothing waits (RetryAmmo, the same 120 s; key: the bot's own trip).</summary>
        private static bool AmmoResting(Character bot, double now) =>
            ChoreBoard.On ? FailMemory.IsHeld(bot, OwnKey(bot), now) : ammoRetry.TryGetValue(bot, out double until) && now < until;

        /// <summary>W5: remembers an ammo trip that brought nothing (see <see cref="AmmoResting"/>).</summary>
        private static void MarkAmmoRetry(Character bot, double now)
        {
            if (ChoreBoard.On) { FailMemory.Note(bot, OwnKey(bot), EndCause.RetryAmmo, now, "常備武器沒補到彈藥"); }
            else { ammoRetry[bot] = now + AmmoRetry; }
        }

        /// <summary>W5: the failure memory's key for a weapon (the hand-over job's key).</summary>
        private static WorkKey GunKey(Item gun) => new WorkKey(WorkKind.Job, gun?.ID ?? 0, (int)ErrandSource.Sidearm);

        /// <summary>W5: the failure memory's key for the bot's own trip (the own trip job's key).</summary>
        private static WorkKey OwnKey(Character bot) => new WorkKey(WorkKind.Job, bot?.ID ?? 0, (int)ErrandSource.Sidearm);

        public static void Reset()
        {
            failed.Clear();
            ammoRetry.Clear();
            short_.Clear();
            noPistol.Clear();
            nextReport = 0.0;
            ResetLocks();
            ResetBoard();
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
            Armory.KeepIssuedAmmo(bot, arm, all, kept);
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

        /// <summary>
        /// After a boarding: the weapon the armory issued is the bot's sidearm now (not taken back to the cabinet). 2.25.0: a
        /// heavy weapon only when there is no pistol to have.
        /// </summary>
        internal static bool Keeps(Character bot, Item weapon)
        {
            var arm = ArmOf(bot);
            return arm != null && weapon != null && Held(bot, arm) == weapon && (Wears(bot, arm, weapon) || !PistolToHave(bot, arm));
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
                TierSummary() + TripsText();
        }

        /// <summary>A line now and then while running (who still has nothing).</summary>
        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (!Cadence.Due(ref nextReport, now, ReportInterval)) { return; }
            if (Character.CharacterList.Any(c => ArmOf(c) != null && HomeScope.IsHome(c.Submarine))) { Log.Line($"[CWP 常備] {Summary()}", Color.LightBlue); }
        }
    }
}
