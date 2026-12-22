// 2.22.2 K3 (SPEC-2.22.2-ADDENDUM §19.3): the enemy vessel's signals, read from the game once a second for EnemyVessel.Feed.
// No new Harmony patch: a turret's launch time is vanilla's own Turret.LastFiredTime (set at the actual launch, ds_all.cs
// 253586 @ v1.15.40.0), which FiringLanes' TryLaunch guard never changes.
// Ref R17: Turret.cs LastFiredTime, HasPowerToShoot, User; Controller.cs (API use).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The signals of one enemy vessel (§19.3): its turrets, its able hostiles, the fight, who is assigned, who is down on it.</summary>
    internal static partial class EnemyVessel
    {
        /// <summary>Px per metre.</summary>
        private const float PxPerMetre = 100f;
        /// <summary>Seconds between two looks for a vessel's turret items.</summary>
        private const double TurretScan = 10.0;
        /// <summary>A launch this recent (s) makes the turret a "firing turret" for the gunners (§20.4).</summary>
        internal const float FreshLaunch = 10f;

        /// <summary>One enemy vessel as seen this second, and what the round report and the reasons need of it.</summary>
        internal sealed class Vessel
        {
            /// <summary>The sub.</summary>
            public Submarine Sub;
            /// <summary>Its entity id (the incident key).</summary>
            public int Key;
            /// <summary>Its name for the journal ("Dugong_NPC").</summary>
            public string Name = "";
            /// <summary>Docked or latched to us.</summary>
            public bool Docked;
            /// <summary>Within &lt;IncidentFixes range&gt; of our hull, or docked.</summary>
            public bool InRange;
            /// <summary>Its turret items (looked up every <see cref="TurretScan"/> s).</summary>
            public readonly List<Item> Turrets = new List<Item>();
            /// <summary>When its turrets were looked up.</summary>
            public double TurretsAt = double.NegativeInfinity;
            /// <summary>Turrets able to fire (APPROX A11).</summary>
            public int TurretsAble;
            /// <summary>The turrets counted able (the live check reads them against vanilla's own state).</summary>
            public readonly List<Item> Able = new List<Item>();
            /// <summary>When each turret last had the power to shoot (2.25.2).</summary>
            public readonly Dictionary<Item, double> PoweredAt = new Dictionary<Item, double>();
            /// <summary>Turrets not broken (for the reason line).</summary>
            public int TurretsWhole;
            /// <summary>A turret on it launched within &lt;IncidentFixes silentafter&gt;.</summary>
            public bool Launched;
            /// <summary>Its turrets with a launch in the last <see cref="FreshLaunch"/> s (the gunners' first targets).</summary>
            public readonly List<TurretFirst.Firing> Fresh = new List<TurretFirst.Firing>();
            /// <summary>Able hostiles aboard or within range (APPROX A12).</summary>
            public readonly List<Character> Hostiles = new List<Character>();
            /// <summary>An able hostile aboard is a contact the crew knows of.</summary>
            public bool Known;
            /// <summary>The fight is on, and why ("砲塔開火", "我方砲塔在打它", "船上交火").</summary>
            public string Fight;
            /// <summary>A Gun lease aims at it, or a Boarding or Extract lease is for it.</summary>
            public bool Assigned;
            /// <summary>Ours down on it with no Extract lease holding them.</summary>
            public bool CrewDown;
            /// <summary>The incident's state after this second's observation (null: no run).</summary>
            public IncidentState? State;
            /// <summary>When its run began (NaN: none this round).</summary>
            public double BeganAt = double.NaN;
            /// <summary>When it was first contained (NaN: not yet).</summary>
            public double ContainedAt = double.NaN;
            /// <summary>When it was first cleared (NaN: not yet).</summary>
            public double ClearedAt = double.NaN;
            /// <summary>The tick it was last seen loaded.</summary>
            public long SeenTick;
        }

        /// <summary>The live check: the vessel's signals read again now (nothing is reported to the book), so they can be compared in the same frame.</summary>
        internal static void ReadAgain(Vessel v)
        {
            if (v?.Sub != null && !v.Sub.Removed && Submarine.MainSub is Submarine main) { Read(v, main, Timing.TotalTime); }
        }

        /// <summary>Reads one vessel's signals this second (the game side of §19.3; server truth for who is alive, APPROX A12).</summary>
        private static void Read(Vessel v, Submarine main, double now)
        {
            v.Docked = v.Sub.IsConnectedTo(main);
            v.InRange = v.Docked || Gunnery.CraftGap(v.Sub, main) <= Fixes.IncidentRange.Value * PxPerMetre;
            if (now - v.TurretsAt > TurretScan)
            {
                v.TurretsAt = now;
                v.Turrets.Clear();
                foreach (var item in v.Sub.GetItems(alsoFromConnectedSubs: false))
                {
                    if (!item.Removed && item.GetComponent<Turret>() != null) { v.Turrets.Add(item); }
                }
            }
            ReadHostiles(v, main, now);
            ReadTurrets(v);
            v.Fight = FightOn(v, now);
            v.Assigned = AssignedTo(v);
            v.CrewDown = DownOn(v.Sub, needsExtract: true) != null;
        }

        /// <summary>
        /// The able hostiles of the vessel (§19.3: human, alive, not incapacitated, not crew by Sides.IsCrew, not a friendly
        /// NPC, hands free): aboard it, or in the water within <see cref="NearHull"/> of its hull. Known: one aboard is a
        /// contact the crew tracks (Gunnery.KnownHostilesAboard).
        /// </summary>
        private static void ReadHostiles(Vessel v, Submarine main, double now)
        {
            v.Hostiles.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (!Sides.AbleHostile(c)) { continue; }
                if (c.Submarine == v.Sub || (c.Submarine == null && c.CurrentHull == null && Sides.HullDistance(v.Sub, c.WorldPosition) <= Sides.NearHull)) { v.Hostiles.Add(c); }
            }
            v.Known = false;
            foreach (var _ in Gunnery.KnownHostilesAboard(v.Sub, main, now))
            {
                v.Known = true;
                break;
            }
        }

        /// <summary>
        /// The turrets able to fire (APPROX A11): not broken (condition &gt; 0), with power by vanilla's own test
        /// (Turret.HasPowerToShoot, ds_all.cs 253502 @ v1.15.40.0), and either an able hostile at its controls or a launch
        /// within silentafter. A launch makes the vessel "launched"; one within <see cref="FreshLaunch"/> s is a firing turret.
        /// </summary>
        private static void ReadTurrets(Vessel v)
        {
            v.TurretsAble = 0;
            v.Able.Clear();
            v.TurretsWhole = 0;
            v.Launched = false;
            v.Fresh.Clear();
            float silent = Fixes.SilentAfter.Value;
            float clock = (float)Timing.TotalTimeUnpaused;
            foreach (var item in v.Turrets)
            {
                if (item.Removed || item.Condition <= 0f || item.GetComponent<Turret>() is not Turret turret) { continue; }
                v.TurretsWhole++;
                // LastFiredTime is Timing.TotalTimeUnpaused at the launch (0 before the first one).
                float since = turret.LastFiredTime > 0f ? clock - turret.LastFiredTime : float.PositiveInfinity;
                var op = Operator(turret);
                bool recent = since >= 0f && since <= silent;
                if (recent) { v.Launched = true; }
                if (since >= 0f && since <= FreshLaunch) { v.Fresh.Add(new TurretFirst.Firing(item, op, since)); }
                bool powered = Powered(v, item, turret);
                if (powered && (op != null || recent))
                {
                    v.TurretsAble++;
                    v.Able.Add(item);
                }
            }
        }

        /// <summary>A turret without power for less than this (s) still counts as powered: a salvo empties its capacitor, and that is not our guns' doing (2.25.2; as FieldsOfFire's own).</summary>
        private const double PowerHold = 5.0;

        /// <summary>Vanilla's own power test, held <see cref="PowerHold"/> s.</summary>
        private static bool Powered(Vessel v, Item item, Turret turret)
        {
            double now = Timing.TotalTime;
            bool powered;
            try { powered = turret.HasPowerToShoot(); }
            catch (Exception) { powered = false; }
            if (powered) { v.PoweredAt[item] = now; }
            return powered || (v.PoweredAt.TryGetValue(item, out double at) && now - at < PowerHold);
        }

        /// <summary>
        /// The able hostile operating the turret: its user (vanilla sets Turret.User first thing in CrewAIOperate, ds_all.cs
        /// 254021 @ v1.15.40.0) still has a controller linked to it selected. Null: nobody.
        /// </summary>
        internal static Character Operator(Turret turret)
        {
            var user = turret?.User;
            if (!Sides.AbleHostile(user)) { return null; }
            var selected = user.SelectedItem;
            if (selected == null || selected.GetComponent<Controller>() == null) { return null; }
            return selected == turret.Item || selected.linkedTo.Contains(turret.Item) ? user : null;
        }

        /// <summary>
        /// Why the fight is on (null: it isn't): a launch from it within silentafter, one of our turrets firing at a target on
        /// it within that time, or a hit between ours and its people (either way) within that time. 2.22.2 review (combat-4):
        /// a hit where both are aboard it is the boarding party's own fight and does not count: it relapsed Contained to
        /// Working, and ReleaseWhileFiring then pulled the boarders home the moment they engaged.
        /// </summary>
        private static string FightOn(Vessel v, double now)
        {
            float silent = Fixes.SilentAfter.Value;
            if (v.Launched) { return "敵船砲塔開火"; }
            float clock = (float)Timing.TotalTimeUnpaused;
            foreach (var g in Gunnery.Guns)
            {
                var t = g?.Turret;
                if (t == null || t.currentTarget?.Submarine != v.Sub || t.LastFiredTime <= 0f || clock - t.LastFiredTime > silent) { continue; }
                return $"我方{g.Name}在打它";
            }
            foreach (var (by, victim, _, _) in InjuryLog.CrewHitsSince(now - silent))
            {
                bool victimAboard = victim?.Submarine == v.Sub, byAboard = by?.Submarine == v.Sub;
                if (victimAboard && byAboard) { continue; }
                if (victimAboard || byAboard) { return $"{by?.Name ?? "?"} 在敵船交火"; }
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead || !c.IsHuman || !Sides.IsCrew(c)) { continue; }
                if (c.Submarine == v.Sub) { continue; }
                if (InjuryLog.LastHostileHitBy(c, out var attacker, out double at) && now - at <= silent && attacker?.Submarine == v.Sub)
                {
                    return $"{attacker.Name} 從敵船打中 {c.Name}";
                }
            }
            return null;
        }

        /// <summary>
        /// Someone of ours is assigned to it (§19.3 Assigned): a Gun lease whose turret aims at a target on it, or a Boarding or
        /// Extract lease for someone on it.
        /// </summary>
        private static bool AssignedTo(Vessel v)
        {
            foreach (var lease in Leases.Table)
            {
                if (lease == null || !lease.Live) { continue; }
                if (lease.Kind == WorkKind.Gun)
                {
                    var target = (Entity.FindEntityByID((ushort)lease.Key.Target) as Item)?.GetComponent<Turret>()?.currentTarget;
                    if (target?.Submarine == v.Sub) { return true; }
                }
                else if ((lease.Kind == WorkKind.Boarding || lease.Kind == WorkKind.Extract) && VesselOfTarget(lease.Key.Target) == v.Key)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The vessel (key) the character a Boarding or Extract key names is on or next to (0: none).</summary>
        internal static int VesselOfTarget(int characterId)
        {
            if (characterId <= 0 || characterId > ushort.MaxValue || Entity.FindEntityByID((ushort)characterId) is not Character c) { return 0; }
            return Sides.VesselOf(c)?.ID ?? 0;
        }

        /// <summary>
        /// One of ours (crew by Sides.IsCrew, human, alive) down on the sub; with <paramref name="needsExtract"/> only one no
        /// Extract lease holds. Null: nobody.
        /// </summary>
        internal static Character DownOn(Submarine sub, bool needsExtract)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || !c.IsIncapacitated || !Sides.IsCrew(c)) { continue; }
                if ((c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine != sub) { continue; }
                if (needsExtract && Leases.Holder(new WorkKey(WorkKind.Extract, c.ID)) != null) { continue; }
                return c;
            }
            return null;
        }
    }
}
