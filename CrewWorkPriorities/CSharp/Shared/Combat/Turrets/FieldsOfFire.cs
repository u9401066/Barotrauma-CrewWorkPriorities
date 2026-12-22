using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 射界: what our sub's turrets can cover outside. Per turret (from the gunnery's survey): its arc (vanilla's rotation
    /// limits, a flipped turret's already turned), its reach (vanilla's AI range times its kind's and the settings' factor,
    /// a minimum range for the explosive ones), whether it can fire (condition, ammo, power) and who mans it. Each weapon
    /// kind has a profile (<see cref="GunProfile"/>). A hostile is covered when a usable turret that suits it can aim at it
    /// and someone is at it (or, asked with includeMannable, the battle stations would send someone now); features that
    /// keep a bot aboard because of a hostile outside ask here first, and <see cref="RequestCover"/> makes the gunners
    /// stand to. The sonar shows contacts far beyond what any turret hits, so being on the sonar isn't cover; it's enough to
    /// ask for it.
    /// </summary>
    internal static partial class FieldsOfFire
    {
        internal static Module Register() => new Module("射界") { Reset = Reset, Sections = new[] { new SettingsSection("FieldsOfFire", Settings.Load) } };

        /// <summary>How good the cover is: nobody can, the battle stations would send someone (or are on the way), someone is at it.</summary>
        internal enum Cover { None, Mannable, Manned }

        /// <summary>One turret as of the last refresh.</summary>
        private sealed class Field
        {
            public Gunnery.Gun Gun;
            public GunProfile Profile;
            public float Min, Max;
            /// <summary>Why it can't fire now (null: it can).</summary>
            public string Unusable;
            public Character Seated;
            public bool Coming, CanMan;
        }

        /// <summary>A hostile someone asked cover for: when first, when last, by whom.</summary>
        private sealed class Request
        {
            public double First, Last;
            public Character By;
        }

        private const double RefreshInterval = 1.0;
        /// <summary>A request is remembered this long after the last one: asked again within it, the grace still counts from the first.</summary>
        private const double Forget = 120.0;
        /// <summary>Without power this long before a turret counts as unusable (capacitors refill between shots).</summary>
        private const double PowerHold = 5.0;
        private static readonly List<Field> fields = new List<Field>();
        private static readonly Dictionary<Item, double> noPowerSince = new Dictionary<Item, double>();
        private static readonly Dictionary<Character, Request> requests = new Dictionary<Character, Request>();
        private static double nextRefresh;
        /// <summary>Test harness: every turret counts as unusable.</summary>
        internal static bool TestNoGuns;

        public static void Reset()
        {
            fields.Clear();
            noPowerSince.Clear();
            requests.Clear();
            profiles.Clear();
            nextRefresh = 0;
        }

        private static void Refresh(double now)
        {
            if (!Cadence.Due(ref nextRefresh, now, RefreshInterval)) { return; }
            fields.Clear();
            foreach (var g in Gunnery.Guns)
            {
                if (g?.Item == null || g.Item.Removed || g.Turret == null) { continue; }
                var limits = g.Turret.RotationLimits;
                var f = new Field { Gun = g, Profile = ProfileOf(g.Item, g.Turret), Min = MathHelper.ToRadians(limits.X), Max = MathHelper.ToRadians(limits.Y) };
                f.Unusable = TestNoGuns ? "測試：當作不能用" : g.Item.Condition <= 0f ? "壞了" : TurretAmmo.IsDry(g.Item) ? "沒彈藥" : NoPower(g, now) ? "沒電" : null;
                f.Seated = Gunnery.Seated(g);
                f.Coming = f.Seated == null && Gunnery.Coming(g);
                f.CanMan = f.Unusable == null && f.Seated == null && !f.Coming && Gunnery.CanMan(g, now);
                fields.Add(f);
            }
            noPowerSince.Keys.Where(i => i.Removed).ToList().ForEach(i => noPowerSince.Remove(i));
        }

        private static bool NoPower(Gunnery.Gun g, double now)
        {
            bool powered;
            try { powered = g.Turret.HasPowerToShoot(); }
            catch (Exception) { powered = true; }
            if (powered)
            {
                noPowerSince.Remove(g.Item);
                return false;
            }
            if (!noPowerSince.TryGetValue(g.Item, out double since)) { noPowerSince[g.Item] = since = now; }
            return now - since >= PowerHold;
        }

        private static float Strength(Character c) => c.Params?.AI?.CombatStrength is float s && s > 0f ? s : c.MaxVitality;

        /// <summary>
        /// One turret hits a point if someone fires it: it can fire now, suits a hostile of this strength (null: any), the point
        /// is within its reach and arc, and (<paramref name="sight"/>) no rock is between them. <paramref name="why"/>: why not.
        /// </summary>
        private static bool Hits(Field f, Vector2 point, float? strength, bool sight, out string why)
        {
            why = f.Unusable;
            if (why != null) { return false; }
            if (strength is float s && !Suits(f.Profile, s, Settings.Large))
            {
                why = s >= Settings.Large ? "打不了大型的" : "打不了小又快的";
                return false;
            }
            if (!CanAim(f.Profile, f.Gun.Item.WorldPosition, f.Min, f.Max, f.Gun.Turret.AIRange, point, Settings.Reach, out why)) { return false; }
            if (sight && Submarine.CheckVisibility(ConvertUnits.ToSimUnits(f.Gun.Item.WorldPosition), ConvertUnits.ToSimUnits(point), ignoreLevel: false, ignoreSubs: true, ignoreSensors: true) != null)
            {
                why = "中間有岩壁";
                return false;
            }
            return true;
        }

        /// <summary>How well one turret covers a point, for a hostile of this strength (null strength: any).</summary>
        private static Cover CoverOf(Field f, Vector2 point, float? strength, out string why)
        {
            if (!Hits(f, point, strength, Settings.Sight, out why)) { return Cover.None; }
            if (f.Seated != null)
            {
                why = $"{f.Seated.Name} 在操作";
                return Cover.Manned;
            }
            if (f.Coming || f.CanMan)
            {
                why = f.Coming ? "有人正要過去" : "可以派人";
                return Cover.Mannable;
            }
            why = "沒人操作，也沒人能派";
            return Cover.None;
        }

        /// <summary>The best cover any turret gives; <paramref name="note"/>: by which gun, or why none does (each gun's reason).</summary>
        private static Cover Best(Vector2 point, float? strength, out Field by, out string note)
        {
            by = null;
            note = null;
            var best = Cover.None;
            var reasons = new List<string>();
            foreach (var f in fields)
            {
                if (f.Gun.Item.Removed) { continue; }
                var c = CoverOf(f, point, strength, out string why);
                if (c > best)
                {
                    best = c;
                    by = f;
                    note = $"{f.Gun.Name}（{f.Profile.Name}，{why}）";
                }
                else if (c == Cover.None) { reasons.Add($"{f.Gun.Name}：{why}"); }
            }
            if (best == Cover.None) { note = fields.Count == 0 ? "船上沒有砲塔（或砲塔值班關著）" : string.Join("；", reasons); }
            return best;
        }

        /// <summary>
        /// A usable turret that suits <paramref name="enemy"/> can aim at it within reach and someone is at it; with
        /// <paramref name="includeMannable"/> also one the battle stations would man now, for <see cref="Settings.Grace"/>
        /// seconds after cover was first asked for it. <paramref name="byGun"/>: which gun, or why none.
        /// </summary>
        internal static bool Covers(Character enemy, out string byGun, bool includeMannable)
        {
            byGun = null;
            if (!Settings.Enabled || enemy == null || enemy.Removed) { return false; }
            double now = Timing.TotalTime;
            Refresh(now);
            var cover = Best(enemy.WorldPosition, Strength(enemy), out _, out byGun);
            if (cover == Cover.Manned) { return true; }
            if (cover == Cover.Mannable && includeMannable)
            {
                if (!requests.TryGetValue(enemy, out var r) || now - r.First < Settings.Grace) { return true; }
                byGun = $"{byGun}，但叫了 {now - r.First:0} 秒還沒人到";
            }
            return false;
        }

        /// <summary>A work spot within a manned (or with <paramref name="includeMannable"/> a mannable) turret's field of fire, whatever comes.</summary>
        internal static bool CoversPoint(Vector2 point, out string byGun, bool includeMannable = false)
        {
            byGun = null;
            if (!Settings.Enabled) { return false; }
            Refresh(Timing.TotalTime);
            var cover = Best(point, null, out _, out byGun);
            return cover == Cover.Manned || (includeMannable && cover == Cover.Mannable);
        }

        /// <summary>A usable turret that could aim at the point, manned or not (the test harness picks a spot with it).</summary>
        internal static Gunnery.Gun AimableAt(Vector2 point, float strength)
        {
            Refresh(Timing.TotalTime);
            return fields.FirstOrDefault(f => !f.Gun.Item.Removed && f.Unusable == null && Suits(f.Profile, strength, Settings.Large) &&
                CanAim(f.Profile, f.Gun.Item.WorldPosition, f.Min, f.Max, f.Gun.Turret.AIRange, point, Settings.Reach, out _))?.Gun;
        }

        /// <summary>
        /// Someone is about to work out there near <paramref name="enemy"/>: the gunners stand to (battle stations for
        /// <see cref="Settings.Hold"/> seconds after the last request) and the turrets that can reach it get a gunner.
        /// </summary>
        internal static void RequestCover(Character enemy, Character by, string reason)
        {
            if (!Settings.Enabled || enemy == null || enemy.Removed) { return; }
            double now = Timing.TotalTime;
            // Pruned with the gunnery's update; this keeps it small should the gunnery be switched off.
            if (requests.Count > 16) { CoverAsked(now); }
            bool known = requests.TryGetValue(enemy, out var r);
            if (!known || now - r.Last > Forget) { requests[enemy] = r = new Request { First = now }; }
            if (!known || now - r.Last > Settings.Hold)
            {
                Refresh(now);
                Best(enemy.WorldPosition, Strength(enemy), out _, out string note);
                Log.Line($"[CWP 射界] {by?.Name ?? "?"}{reason}：請砲手掩護 {enemy.DisplayName}｜{note}", Color.LightBlue);
            }
            r.Last = now;
            r.By = by;
        }

        /// <summary>Cover is wanted for some hostile still out there (asked within <see cref="Settings.Hold"/> seconds).</summary>
        internal static bool CoverAsked(double now)
        {
            if (requests.Count == 0) { return false; }
            foreach (var gone in requests.Where(kv => kv.Key.Removed || !HomeScope.HostileHere(kv.Key) || now - kv.Value.Last > Forget).Select(kv => kv.Key).ToList())
            {
                requests.Remove(gone);
            }
            return requests.Values.Any(r => now - r.Last <= Settings.Hold);
        }

        /// <summary>This turret can reach a hostile someone asked cover for: the battle stations man it.</summary>
        internal static bool Asked(Gunnery.Gun gun)
        {
            if (requests.Count == 0 || gun?.Item == null || gun.Item.Removed || gun.Turret == null) { return false; }
            var limits = gun.Turret.RotationLimits;
            var profile = ProfileOf(gun.Item, gun.Turret);
            float min = MathHelper.ToRadians(limits.X), max = MathHelper.ToRadians(limits.Y);
            double now = Timing.TotalTime;
            return requests.Any(kv => !kv.Key.Removed && now - kv.Value.Last <= Settings.Hold && Suits(profile, Strength(kv.Key), Settings.Large) &&
                CanAim(profile, gun.Item.WorldPosition, min, max, gun.Turret.AIRange, kv.Key.WorldPosition, Settings.Reach, out _));
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "射界：已關閉"; }
            double now = Timing.TotalTime;
            Refresh(now);
            string list = fields.Count == 0 ? "沒有砲塔" : string.Join("、", fields.Select(f =>
                $"{f.Gun.Name}[{f.Profile.Name} {Reach(f.Profile, f.Gun.Turret.AIRange, Settings.Reach) / 100f:0} 公尺" +
                $"{(f.Unusable != null ? $"，{f.Unusable}" : f.Seated != null ? $"，{f.Seated.Name}" : f.Coming ? "，有人要去" : f.CanMan ? "，可派人" : "，沒人")}]"));
            string asked = requests.Count == 0 ? "" : $"｜要求掩護：{string.Join("、", requests.Where(kv => now - kv.Value.Last <= Settings.Hold).Select(kv => $"{kv.Key.DisplayName}（{kv.Value.By?.Name ?? "?"}，{now - kv.Value.First:0} 秒前）"))}";
            return $"射界：{list}{asked}";
        }
    }
}
