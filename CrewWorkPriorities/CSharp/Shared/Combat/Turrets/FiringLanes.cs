using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.0.2: the firing lanes of our turrets in use. On 12-17 (K-01 against Dugong_NPC) the bot gunner and then the
    /// captain fired the lower-left pulse laser while Liza Donovan floated in front of its muzzle; she was hit 35 times in a
    /// minute, and so was the crewmate who came to drag her in. A turret someone of ours operates and that is firing,
    /// charging or (a bot's) aiming at a target has a lane: from the turret along its barrel, as far as its round flies,
    /// <see cref="Fixes.LaneWidth"/> plus the round's own collider and its blast (<see cref="RoundExtra"/>) wide at the
    /// muzzle, widening by the round's spread and the barrel's aim tolerance. Crew are tested by their limbs' physics
    /// capsules (<see cref="CloseCombat.LimbsInCone"/>, the real radii): vanilla decides hits on the limb fixtures, not the
    /// sprite. Crew inside an intact room of ours are behind its wall (<see cref="Exposed"/>); crew aboard the enemy vessel are
    /// always counted, crew in a wreck, ruin or outpost room open to the sea too (<see cref="InReach"/>).
    /// The lanes are worked out at most every <see cref="Refresh"/> seconds and only for turrets in use. Parts: the shot
    /// guard at the launch (<c>.Guard.cs</c>), the crew in a lane and the rescues (<c>.Crew.cs</c>), where the round leaves
    /// and the bot gunner's gate (<c>.Muzzle.cs</c>; 2.22.6.1 H5: with muzzlefrom the lane starts there, nothing behind the pivot).
    /// </summary>
    internal static partial class FiringLanes
    {
        internal static Module Register() => new Module("砲口射線")
        {
            Tick = Tick,
            Reset = Reset,
            Patches = p =>
            {
                // The one place every turret shot goes through on the server, a player's through the periscope's trigger
                // signal and a bot's through its held Shoot key (Turret.ReceiveSignal "trigger_in" → TryLaunch).
                p.Patch(typeof(Turret), "TryLaunch", typeof(FiringLanes), prefix: nameof(TryLaunchPrefix), postfix: nameof(TryLaunchPostfix));
                // 2.22.2 M4: the lane cost runs second inside SuitRun.PathCostPostfix (one GetNodePenalty postfix).
            }
        };

        /// <summary>The area tag of this module's journal lines.</summary>
        private const string Tag = "砲口";
        /// <summary>The mechanism named in the audit counts.</summary>
        internal const string Mechanism = "砲口射線";
        /// <summary>Seconds a lane list is reused.</summary>
        private const double Refresh = 0.25;
        /// <summary>Seconds between two looks for the turrets of our subs.</summary>
        private const double TurretScan = 10.0;
        /// <summary>A turret that fired within this many seconds is still in use (a player's lane: firing, not just seated).</summary>
        private const double FireMemory = 3.0;
        /// <summary>The widest a lane opens (radians) whatever the spread.</summary>
        private const float MaxHalfAngle = 0.6f;
        /// <summary>Px per metre.</summary>
        private const float PxPerMetre = 100f;

        /// <summary>One turret's lane.</summary>
        internal sealed class Lane
        {
            /// <summary>The turret's item.</summary>
            public Item Item;
            /// <summary>The turret.</summary>
            public Turret Gun;
            /// <summary>Who operates it (a player or a bot of ours).</summary>
            public Character User;
            /// <summary>A human player operates it.</summary>
            public bool Player;
            /// <summary>The turret's centre (the pivot). 2.22.6 and muzzlefrom off: the lane starts here.</summary>
            public Vector2 From;
            /// <summary>2.22.6.1 H5 (muzzlefrom): where the round leaves (<see cref="SpawnPoint"/>); the lane starts here.</summary>
            public Vector2 Muzzle;
            /// <summary>2.22.6.1 H5: the round's damaging blast (px; unknown round: <see cref="UnknownExtra"/>), the only reach behind the muzzle.</summary>
            public float Blast;
            /// <summary>2.22.6.1 H5: built with muzzlefrom on (from <see cref="Muzzle"/>; else from <see cref="From"/> as 2.22.6).</summary>
            public bool FromMuzzle;
            /// <summary>The barrel's direction (world, unit).</summary>
            public Vector2 Dir;
            /// <summary>How far the lane reaches (px).</summary>
            public float Length;
            /// <summary>Half-width at the turret (px): the lane width, the round's collider and its blast radius.</summary>
            public float Margin;
            /// <summary>Half-width gained per px along it (tan of the half angle).</summary>
            public float Widen;

            /// <summary>The turret's name for lines and the journal.</summary>
            public string Name => Item?.Name ?? "砲塔";

            /// <summary>
            /// Whether a point (a path node, where a bot's centre will be) lies in the lane, with a body's half-size added.
            /// 2.22.6.1 H5: from the muzzle, behind it only within the blast and never behind the pivot.
            /// </summary>
            public bool Contains(Vector2 point) => FromMuzzle
                ? InCone(point, Muzzle, Dir, Length, Margin + BodyAllowance, Widen, out _, Math.Min(Blast, Lead))
                : InCone(point, From, Dir, Length, Margin + BodyAllowance, Widen, out _);

            /// <summary>
            /// Whether any limb of <paramref name="c"/>, by its physics capsule, reaches into the lane; <paramref name="along"/>:
            /// how far along (2.22.6.1 H5: from the muzzle, negative behind it).
            /// </summary>
            public bool Holds(Character c, out float along) => FromMuzzle
                ? CloseCombat.LimbsInLane(c, From, Muzzle, Dir, Length, Margin, Blast, Widen, out along)
                : CloseCombat.LimbsInCone(c, From, Dir, Length, Margin, Widen, out along);

            /// <summary>2.22.6.1 H5: one capsule (a limb) against the muzzle lane (the live self-check's shapes).</summary>
            public bool HoldsCapsule(Vector2 a, Vector2 b, float radius) => CloseCombat.CapsuleInLane(a, b, radius, From, Muzzle, Dir, Length, Margin, Blast, Widen);

            /// <summary>How far the muzzle is ahead of the pivot along the lane (px, at least 0).</summary>
            public float Lead => Math.Max(Vector2.Dot(Muzzle - From, Dir), 0f);

            /// <summary>2.22.6.1 H5 (lanewall): the point of the lane's axis nearest <paramref name="point"/> (a wall between them shields).</summary>
            public Vector2 Nearest(Vector2 point)
            {
                var start = FromMuzzle ? Muzzle : From;
                return start + Dir * MathHelper.Clamp(Vector2.Dot(point - start, Dir), 0f, Length);
            }

            /// <summary>
            /// The lane's shots are held when one of ours is in the way: a player's, or a managed bot's (2.22.9: playerguard
            /// and turretlane are retired, always on). Otherwise (a vanilla bot's or another mod's gun) a rescue into it waits.
            /// </summary>
            public bool Guarded => Player || Config.IsManagedBot(User);
        }

        private static readonly List<Lane> lanes = new List<Lane>();
        private static readonly List<Turret> turrets = new List<Turret>();
        private static double lanesAt = double.NegativeInfinity;
        /// <summary>2.22.2: which turrets had a lane at the last rebuild (a sum of their ids and the count), for LanesChanged.</summary>
        private static long laneSet;
        private static double turretsAt = double.NegativeInfinity;

        /// <summary>A new round: no lanes, the turrets looked up again.</summary>
        public static void Reset()
        {
            lanes.Clear();
            turrets.Clear();
            lanesAt = turretsAt = double.NegativeInfinity;
            laneSet = 0;
            ResetCrew();
            ResetGuard();
            // 2.22.2 M2: the rounds' reach (TurretRounds.cs, moved out of the deleted far fire, which reset it before).
            TurretRounds.Reset();
        }

        /// <summary>
        /// Whether <paramref name="point"/> is within <paramref name="margin"/> + along × <paramref name="widen"/> of the ray
        /// from <paramref name="from"/> along <paramref name="dir"/> (unit), from <paramref name="margin"/> (2.22.6.1 H5:
        /// <paramref name="behind"/> when given) behind the start to <paramref name="length"/>; <paramref name="along"/>: how
        /// far along the ray it is.
        /// </summary>
        internal static bool InCone(Vector2 point, Vector2 from, Vector2 dir, float length, float margin, float widen, out float along, float behind = float.NaN)
        {
            Vector2 rel = point - from;
            along = Vector2.Dot(rel, dir);
            if (along < -(float.IsNaN(behind) ? margin : behind) || along > length) { return false; }
            float side = (rel - dir * along).Length();
            return side < margin + Math.Max(along, 0f) * widen;
        }

        /// <summary>
        /// Out in the water as far as a round is concerned: no room, or not really inside the room it is counted in. Vanilla
        /// keeps a character's hull and sub while it is within 1.5 m of a gap (Ragdoll.FindHull returns early), so one who
        /// swam out through a breach still counts as aboard, while the turret's own-sub ray still hits it. Inside an intact
        /// room the wall protects: a round that reaches a sub's outer collider goes on to the wall section at that point and
        /// passes only where there is none (Projectile.ShouldIgnoreSubmarineCollision), and a section's body is gone only
        /// when it is broken through (Structure.SectionBodyDisabled: damage ≥ MaxHealth; decompiled DedicatedServer 1.15.40).
        /// Kept simple: a crewmate inside a room behind a broken section is not counted.
        /// </summary>
        internal static bool Exposed(Character c) => Exposed(c, null);

        /// <summary>
        /// <see cref="Exposed(Character)"/> as seen from a lane: 2.22.6.1 H5 (lanewall), a crewmate out of its room's
        /// rectangle with an intact wall of its sub between it and <paramref name="toward"/> (the lane's nearest point) is
        /// behind that wall (<see cref="WallBetween"/>; a broken-through section lets the round pass).
        /// </summary>
        internal static bool Exposed(Character c, Vector2? toward)
        {
            var hull = c.CurrentHull;
            if (hull == null) { return true; }
            var rect = hull.WorldRect;
            var p = c.WorldPosition;
            if (!(p.X < rect.X || p.X > rect.X + rect.Width || p.Y > rect.Y || p.Y < rect.Y - rect.Height)) { return false; }
            return !(toward is Vector2 to && Fixes.LaneWall.On && WallBetween(hull.Submarine, p, to));
        }

        /// <summary>
        /// Someone of ours a round can hit: alive (down or not), human, not the gunner, out in the water or aboard the enemy
        /// vessel (<see cref="InReach"/>).
        /// </summary>
        internal static bool AtRisk(Character c, Character gunner, Vector2? toward = null) =>
            c != null && c != gunner && !c.Removed && !c.IsDead && c.IsHuman && Sides.IsCrew(c) && InReach(c, gunner, toward);

        /// <summary>
        /// 2.22.2 review (combat-1): where our own rounds can reach a crewmate: out in the water (<see cref="Exposed"/>), or
        /// aboard the enemy vessel (a boarding party, a player in the enemy sub). Vanilla's Turret.CrewAIOperate aims at the
        /// rooms of hostile humans on other subs and TurretFirst at the enemy's turret mounts; a wall stops a round only while
        /// its section stands, and sustained fire breaks it, so a crewmate on the enemy's side of the line is counted whatever
        /// room it is in. 2.22.2 deep review 2: only the enemy vessel (Sides.IsEnemyVessel); a diver inside a wreck, ruin,
        /// beacon or outpost behind the target stays behind intact walls (the old rule, <see cref="Exposed"/>), so the turrets
        /// still fire at a monster in front of it. 2.22.2 deep review 3: unless that room is open to the sea
        /// (<see cref="OpenToSea"/>: vanilla wrecks are built holed), where a round passes the missing section.
        /// </summary>
        internal static bool InReach(Character c, Character gunner, Vector2? toward = null)
        {
            if (Exposed(c, toward)) { return true; }
            var sub = c.Submarine;
            if (sub == null || sub == gunner?.Submarine) { return false; }
            return Sides.IsEnemyVessel(sub) || (!WorldState.IsCrewSub(sub) && !HomeScope.IsHome(sub) && OpenToSea(c.CurrentHull));
        }

        /// <summary>
        /// 2.22.2 deep review 3: a room with an open gap to the outside (Gap.IsRoomToRoom false, Open &gt; 0): a breach, a
        /// broken wall section (vanilla opens a section's gap as it is damaged) or an open outer door.
        /// </summary>
        private static bool OpenToSea(Hull hull)
        {
            if (hull == null) { return false; }
            foreach (var gap in hull.ConnectedGaps)
            {
                if (gap != null && !gap.Removed && !gap.IsRoomToRoom && gap.Open > 0f) { return true; }
            }
            return false;
        }

        /// <summary>The lanes now (worked out again after <see cref="Refresh"/> s); empty when the fix is off.</summary>
        internal static List<Lane> Active()
        {
            double now = Timing.TotalTime;
            // R20 hold: the cached lanes' age (rebuilt on demand)
            if (now - lanesAt < Refresh) { return lanes; }
            lanesAt = now;
            lanes.Clear();
            if (!Config.Enabled || !Config.IsAuthority) { return lanes; }
            if (now - turretsAt > TurretScan) { ScanTurrets(now); }
            foreach (var gun in turrets)
            {
                if (gun?.Item == null || gun.Item.Removed || !InUse(gun)) { continue; }
                lanes.Add(Build(gun, gun.User, Math.Min(TravelOf(gun, out float half), Fixes.LaneRange.Value * PxPerMetre),
                    half + MathHelper.ToRadians(Math.Max(gun.MaxAngleOffset, 0f))));
            }
            // 2.22.2 (ADDENDUM §6, C8): a turret gained or lost its lane: the path cache drops its outside entries.
            long set = lanes.Count;
            for (int i = 0; i < lanes.Count; i++) { set += (long)lanes[i].Item.ID << 8; }
            if (set != laneSet)
            {
                laneSet = set;
                ShipEvents.Publish(ShipEventKind.LanesChanged, 0, 0, lanes.Count);
            }
            return lanes;
        }

        /// <summary>The first lane that contains <paramref name="point"/> (not one <paramref name="user"/> operates); null if none.</summary>
        internal static Lane LaneAt(Vector2 point, Character user = null)
        {
            var list = Active();
            for (int i = 0; i < list.Count; i++)
            {
                var lane = list[i];
                if (lane.User != user && lane.Contains(point)) { return lane; }
            }
            return null;
        }

        /// <summary>The first lane any limb of <paramref name="c"/> reaches into (not its own turret's; only unguarded ones if asked); null if none.</summary>
        internal static Lane LaneHolding(Character c, bool unguardedOnly = false)
        {
            var list = Active();
            for (int i = 0; i < list.Count; i++)
            {
                var lane = list[i];
                if (lane.User == c || (unguardedOnly && lane.Guarded)) { continue; }
                if (lane.Holds(c, out _)) { return lane; }
            }
            return null;
        }

        /// <summary>A human's half-size around its centre (px), for a point that stands for a body (a path node).</summary>
        private const float BodyAllowance = 60f;

        /// <summary>
        /// In use: operated by a player or a bot of ours that is still at it, and fired within <see cref="FireMemory"/> s,
        /// charging now, or (a bot) aiming at a target. A player only seated at the periscope has no lane.
        /// </summary>
        private static bool InUse(Turret gun)
        {
            var user = gun.User;
            if (user == null || user.Removed || user.IsDead || !gun.IsBeingActivelyUsed || !Sides.IsCrew(user)) { return false; }
            double since = Timing.TotalTimeUnpaused - gun.LastFiredTime;
            if (since >= 0.0 && since < FireMemory) { return true; }
            if (gun.currentChargeTime > 0f) { return true; }
            // 2.22.6.1 H5 (laneshoo): a shot held lately keeps the lane (the crew check sees who holds it).
            if (HeldLately(gun)) { return true; }
            return !user.IsPlayer && gun.currentTarget != null;
        }

        /// <summary>A lane from the turret's centre (2.22.6.1 H5, muzzlefrom: from where the round leaves) along its firing direction.</summary>
        private static Lane Build(Turret gun, Character user, float length, float halfAngle)
        {
            bool fromMuzzle = Fixes.MuzzleFrom.On;
            var pivot = gun.Item.WorldPosition;
            return new Lane
            {
                Item = gun.Item,
                Gun = gun,
                User = user,
                Player = user != null && user.IsPlayer,
                From = pivot,
                FromMuzzle = fromMuzzle,
                Muzzle = fromMuzzle ? SpawnPoint(gun, pivot) : pivot,
                Blast = fromMuzzle ? BlastOf(gun) : 0f,
                Dir = SafeDir(gun.GetFiringDirection()),
                Length = Math.Max(length, 0f),
                Margin = Fixes.LaneWidth.Value * PxPerMetre + RoundExtra(gun),
                Widen = MathF.Tan(MathHelper.Clamp(halfAngle, 0f, MaxHalfAngle))
            };
        }

        private static Vector2 SafeDir(Vector2 d) => d.LengthSquared() < 1e-6f ? Vector2.UnitX : Vector2.Normalize(d);

        /// <summary>
        /// How far the loaded round flies (px; a hitscan's range, a shell's speed × life, <see cref="TurretRounds.ReachOf"/>)
        /// and the half angle of its spread (radians); unknown: vanilla's hitscan maximum.
        /// </summary>
        internal static float TravelOf(Turret gun, out float halfAngle)
        {
            halfAngle = MathHelper.ToRadians(Math.Abs(gun.Spread) / 2f);
            var round = TurretRounds.RoundOf(gun);
            if (round == null) { return UnknownTravel; }
            var reach = TurretRounds.ReachOf(gun, round);
            halfAngle = Math.Max(halfAngle, reach.HalfAngle);
            return reach.Travel > 0f ? reach.Travel : UnknownTravel;
        }

        private static readonly Dictionary<ItemPrefab, float> extraCache = new Dictionary<ItemPrefab, float>();

        /// <summary>
        /// What the loaded round adds to the lane's half-width (px): its own collider across its flight (a hitscan beam is a
        /// ray: 0, Projectile.DoHitscan → DoRayCast) and its damaging blast (<see cref="CloseCombat.BlastRadiusOf"/>: the
        /// largest Explosion with an affliction; the pulse laser's bolt bursts 1.5 m with burns 100, Content/Items/Weapons/
        /// pulselaser.xml). A near miss still burns or blasts, so the splash counts more than the outline. The round is the
        /// one actually loaded (<see cref="TurretRounds.RoundOf"/>); unknown (nothing loaded or recognised): 1.5 m, as much
        /// as the pulse laser's blast, a conservative default for a turret that may still fire.
        /// </summary>
        internal static float RoundExtra(Turret gun)
        {
            var round = TurretRounds.RoundOf(gun);
            if (round == null) { return UnknownExtra; }
            if (extraCache.TryGetValue(round, out float extra)) { return extra; }
            extra = ColliderHalfWidth(round) + CloseCombat.BlastRadiusOf(round);
            if (extraCache.Count > 64) { extraCache.Clear(); }
            extraCache[round] = extra;
            return extra;
        }

        /// <summary>The extra half-width assumed for a round nothing is known of (px).</summary>
        private const float UnknownExtra = 150f;

        /// <summary>The travel assumed for a round whose reach is unknown (vanilla's hitscan maximum).</summary>
        private const float UnknownTravel = 50000f;

        /// <summary>Every turret on a sub of ours (our crew's subs, home), looked up every <see cref="TurretScan"/> s.</summary>
        private static void ScanTurrets(double now)
        {
            turretsAt = now;
            turrets.Clear();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Submarine == null || !(WorldState.IsCrewSub(item.Submarine) || HomeScope.IsHome(item.Submarine))) { continue; }
                if (item.GetComponent<Turret>() is Turret gun) { turrets.Add(gun); }
            }
        }

        /// <summary>
        /// IndoorsSteeringManager.GetNodePenalty: a managed bot's path avoids outside nodes in a lane (as dear as vanilla's
        /// lethal pressure, so any other way round is taken; with none, it still goes). 2.22.2 M4: called by SuitRun.PathCostPostfix.
        /// </summary>
        internal static void NodePenaltyPostfix(IndoorsSteeringManager __instance, PathNode nextNode, ref float? __result)
        {
            if (!__result.HasValue || lanes.Count == 0) { return; }
            try
            {
                var waypoint = nextNode?.Waypoint;
                if (waypoint == null || waypoint.CurrentHull != null) { return; }
                var c = __instance.character;
                if (c == null || !Config.IsManagedBot(c)) { return; }
                if (LaneAt(waypoint.WorldPosition, c) != null) { __result += LanePenalty; }
            }
            catch (Exception e) { ModLog.Error("FiringLanes.NodePenalty", e); }
        }

        /// <summary>A node in a lane costs this much more (vanilla adds 1000 for lethal pressure).</summary>
        private const float LanePenalty = 1000f;

        /// <summary>Metres, for lines.</summary>
        private static string Metres(float px) => (px / PxPerMetre).ToString("0.#");

        /// <summary>A lane in words for the journal ("脈衝鐳射（下左）（<玩家> 玩家在開砲）").</summary>
        private static string Describe(Lane lane) => $"{lane.Name}（{lane.User?.Name ?? "?"} {(lane.Player ? "玩家" : "bot")}在開砲）";
    }
}
