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
    /// The far-fire flag, every 2 s per turret: one hostile, the one vanilla's own search would pick at the round's reach,
    /// and only when every condition holds (the gunner, the hostile, the ammo, the railgun's shells, the crew outside).
    /// </summary>
    internal static partial class TurretReach
    {
        private const double StepInterval = 1.0;
        private const double FlagInterval = 2.0;
        /// <summary>Below this share of a full load the turret far-fires only with spare ammo aboard (as the ammo runner's bar).</summary>
        private const float LowShare = 0.5f;
        /// <summary>A hostile drifting away faster than this (px/s) is not closing, whatever its arrival says.</summary>
        private const float Receding = 25f;
        /// <summary>The narrowest target the trigger and the friendly cone count (px, 1.5 m).</summary>
        private const float MinWidth = 150f;

        private static double nextStep, nextFlag;
        /// <summary>Hostiles the crew knows about this step (each turret's lead and the lead threat, as the gunnery saw them; any other hostile the crew knows passes through Gunnery.Knows).</summary>
        private static readonly HashSet<Character> known = new HashSet<Character>();
        /// <summary>Spare ammo aboard per loader kind, this flag step.</summary>
        private static readonly Dictionary<ItemPrefab, bool> spares = new Dictionary<ItemPrefab, bool>();

        /// <summary>Once a second (any bot's hook): the restore invariant; every 2 s the flags; the fight's line when it is over.</summary>
        private static void Step()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextStep) { return; }
            nextStep = now + StepInterval;
            CheckRestored(now);
            if (now >= nextFlag)
            {
                nextFlag = now + FlagInterval;
                Flags(now);
            }
            FightLine(now);
        }

        /// <summary>Rebuilds every turret's flag from the gunnery's last survey (2 s).</summary>
        private static void Flags(double now)
        {
            flags.Clear();
            if (!Settings.Enabled) { return; }
            var mainSub = Submarine.MainSub;
            var guns = Gunnery.Guns;
            if (mainSub == null || guns.Count == 0) { return; }
            ReachLine(guns, now);
            known.Clear();
            foreach (var g in guns)
            {
                if (g?.Lead != null) { known.Add(g.Lead); }
            }
            if (Gunnery.Lead is Character lead) { known.Add(lead); }
            if (known.Count == 0) { return; }
            spares.Clear();
            foreach (var g in guns)
            {
                var f = FlagFor(g, mainSub);
                if (f != null) { flags[g.Item] = f; }
            }
        }

        /// <summary>The flag for one turret, or null when any condition fails.</summary>
        private static Flag FlagFor(Gunnery.Gun g, Submarine mainSub)
        {
            if (g?.Item == null || g.Item.Removed || g.Turret == null || g.Controller?.Item == null) { return null; }
            // A managed bot whose own work (not an order) is this turret, seated at its controls.
            var gunner = g.Gunner;
            if (gunner == null || !Config.IsManagedBot(gunner) || !WorldState.IsAvailable(gunner) || !gunner.IsAnySelectedItem(g.Controller.Item)) { return null; }
            var turret = g.Turret;
            var round = RoundOf(turret);
            if (round == null) { return null; }
            var rr = ReachOf(turret, round);
            float mult = Multiplier(g.Item);
            float baseRange = BaseOf(turret) * mult;
            if (rr.Reach <= baseRange) { return null; }
            // The hostile vanilla's own search picks with the raised range (so the raise doesn't make it chase another one).
            var hostile = VanillaPick(turret, gunner, rr.Reach);
            // 2.21.1 (6b): a lead may now be a contact only tracked by where it was last seen; firing still needs one the crew
            // saw within the contact memory (Gunnery.Knows, 15 s). With the track fix off every lead is such a contact anyway.
            bool sighted = Fixes.Track.On ? Gunnery.Knows(hostile) : known.Contains(hostile) || Gunnery.Knows(hostile);
            if (hostile == null || !sighted || hostile.CurrentHull != null) { return null; }
            float d = Vector2.Distance(g.Item.WorldPosition, hostile.WorldPosition);
            if (d <= baseRange || d > rr.Reach || !turret.IsWithinAimingRadius(hostile.WorldPosition)) { return null; }
            if (!Closing(hostile, mainSub)) { return null; }
            bool boss = Gunnery.IsBoss(hostile);
            if (boss && !Gunnery.BossActive) { return null; }
            if (!boss && FieldsOfFire.Classify(g.Item.Prefab, turret.RotationLimits) == GunKind.Railgun && Weight(hostile) < Settings.Railgun) { return null; }
            if (!AmmoOk(g.Item)) { return null; }
            Vector2 dir = Vector2.Normalize(hostile.WorldPosition - g.Item.WorldPosition);
            if (CrewInCone(gunner, g.Item.WorldPosition, dir, rr.Travel, Margin(hostile), rr.HalfAngle) != null) { return null; }
            return new Flag { Gun = g, Gunner = gunner, Hostile = hostile, Reach = rr.Reach, Round = rr };
        }

        /// <summary>AIRange outside a call: the captured base when we somehow left it raised.</summary>
        private static float BaseOf(Turret turret) =>
            touched.TryGetValue(turret.Item, out var t) && !t.InCall && turret.AIRange == t.RaisedTo ? t.Base : turret.AIRange;

        /// <summary>
        /// The character vanilla's target search in <see cref="Turret.CrewAIOperate"/> ends on with <paramref name="range"/>
        /// as its firing range (the same filters, order and score; Turret.cs l.1604-1659), or null. Null too when vanilla's
        /// item loop after it (l.1636-1659: a turret target item within the range) would take the turret instead.
        /// </summary>
        private static Character VanillaPick(Turret turret, Character gunner, float range)
        {
            var item = turret.Item;
            Character pick = null;
            // Vanilla sets currentTarget inside the loop, so the stickiness bonus only goes to the one it holds at that point.
            ISpatialEntity current = turret.currentTarget;
            float best = MaxReach * MaxReach, r2 = range * range;
            foreach (var c in Character.CharacterList)
            {
                if (c == gunner || !Turret.IsValidTarget(c)) { continue; }
                float priority = turret.isSlowTurret ? c.Params.AISlowTurretPriority : c.Params.AITurretPriority;
                if (priority <= 0f) { continue; }
                if (c.IsUnconscious) { priority *= 0.5f; }
                if (VanillaSkips(turret, gunner, c)) { continue; }
                float d2 = Vector2.DistanceSquared(c.WorldPosition, item.WorldPosition);
                if (d2 > best || (d2 < r2 && !turret.IsWithinAimingRadius(c.WorldPosition))) { continue; }
                if (current != null && c == current) { priority *= turret.GetTargetPriorityModifier(); }
                pick = c;
                best = d2 / priority;
                current = c;
            }
            foreach (var target in Item.TurretTargetItems)
            {
                if (!Turret.IsValidTarget(target)) { continue; }
                float priority = turret.isSlowTurret ? target.Prefab.AISlowTurretPriority : target.Prefab.AITurretPriority;
                if (priority <= 0f) { continue; }
                float d2 = Vector2.DistanceSquared(item.WorldPosition, target.WorldPosition);
                if (d2 > best || d2 > r2 || !turret.IsTargetItemCloseEnough(target, d2) || !turret.IsWithinAimingRadius(target.WorldPosition)) { continue; }
                if (current != null && target == current) { priority *= turret.GetTargetPriorityModifier(); }
                pick = null;
                best = d2 / priority;
                current = target;
            }
            return pick;
        }

        /// <summary>Who vanilla's turret search leaves out: aboard the gunner's sub, a friendly sub or outpost, a creature indoors, a friend, cuffed.</summary>
        private static bool VanillaSkips(Turret turret, Character gunner, Character c)
        {
            var sub = c.Submarine;
            if (gunner.Submarine != null && (sub == gunner.Submarine ||
                (sub != null && ((sub.Info.IsOutpost && !turret.ShouldAttackOutpost(sub)) || !turret.IsAllowedToShootAtSub(sub, c))))) { return true; }
            return (!c.IsHuman && c.CurrentHull != null) || HumanAIController.IsFriendly(gunner, c, onlySameTeam: false, ignoreHuskDisguising: true) || c.LockHands;
        }

        /// <summary>
        /// Coming at us: the gunnery's arrival (seconds to the hull, at least 1 m/s counted) within &lt;FarFire arrival&gt;,
        /// and not drifting away.
        /// </summary>
        private static bool Closing(Character hostile, Submarine mainSub)
        {
            Vector2 velocity = ConvertUnits.ToDisplayUnits(hostile.AnimController?.Collider?.LinearVelocity ?? Vector2.Zero) - ConvertUnits.ToDisplayUnits(mainSub.Velocity);
            if (!MathUtils.IsValid(velocity)) { velocity = Vector2.Zero; }
            Vector2 offset = hostile.WorldPosition - mainSub.WorldPosition;
            float dist = offset.Length();
            float closing = dist > 1f ? -Vector2.Dot(velocity, offset / dist) : 0f;
            if (closing < -Receding) { return false; }
            return Gunnery.Arrival(Gunnery.Gap(hostile.WorldPosition, mainSub), offset, velocity) <= Settings.Arrival;
        }

        /// <summary>The gunnery's threat weight of a hostile: combat strength / 100 (0.5..20) × its turret priority (at most 3).</summary>
        private static float Weight(Character enemy)
        {
            float strength = enemy.Params.AI?.CombatStrength ?? enemy.MaxVitality;
            return MathHelper.Clamp(strength / 100f, 0.5f, 20f) * Math.Min(enemy.AITurretPriority, 3f);
        }

        /// <summary>
        /// Not low on ammo: something loaded, and at least half a full load (as the ammo runner measures it) or fresh ammo
        /// for it aboard. A turret without linked loaders is left to vanilla.
        /// </summary>
        private static bool AmmoOk(Item turret)
        {
            if (TurretAmmo.IsEmpty(turret)) { return false; }
            float load = 0f;
            int capacity = 0;
            ItemContainer first = null;
            foreach (var loader in TurretAmmo.Loaders(turret))
            {
                first ??= loader;
                for (int i = 0; i < loader.Capacity; i++)
                {
                    capacity++;
                    var it = loader.Inventory.GetItemAt(i);
                    load += Math.Min(it?.ConditionPercentage ?? 0f, 100f) / 100f;
                }
            }
            if (capacity == 0 || load / capacity >= LowShare) { return true; }
            return first != null && SparesAboard(first);
        }

        /// <summary>Fresh ammo for this loader on our subs, not in a turret's loader (once per loader kind per flag step).</summary>
        private static bool SparesAboard(ItemContainer loader)
        {
            var key = loader.Item.Prefab;
            if (spares.TryGetValue(key, out bool any)) { return any; }
            var ids = loader.ContainableItemIdentifiers;
            any = false;
            foreach (var it in Item.ItemList)
            {
                if (it.Removed || it.ConditionPercentage < Gunnery.Settings.LowAmmo || !it.HasIdentifierOrTags(ids)) { continue; }
                // Already in some turret's loader (a loader is linked to its turret).
                if (it.Container is Item holder && holder.linkedTo.Any(e => e is Item linked && linked.GetComponent<Turret>() != null)) { continue; }
                if (!WorldState.IsCrewSub(it.Submarine ?? it.GetRootInventoryOwner()?.Submarine)) { continue; }
                any = true;
                break;
            }
            spares[key] = any;
            return any;
        }

        /// <summary>Half-width the friendly cone starts with at the muzzle: the hostile's body, at least 1.5 m and the close-combat turret margin.</summary>
        private static float Margin(Character hostile) => Math.Max(Math.Max(ColliderRadius(hostile), MinWidth), CloseCombat.Settings.TurretMargin);

        /// <summary>The hostile's main collider, as a radius (px).</summary>
        private static float ColliderRadius(Character c)
        {
            var body = c?.AnimController?.Collider;
            if (body == null) { return 0f; }
            return ConvertUnits.ToDisplayUnits(Math.Max(body.Radius, Math.Max(body.Width, body.Height) / 2f));
        }

        /// <summary>
        /// One of ours (not the gunner) inside the cone a round fired from <paramref name="from"/> along <paramref name="dir"/>
        /// can reach: its whole travel, <paramref name="margin"/> wide at the muzzle and widening by the spread
        /// (<paramref name="halfAngle"/>). Out in the water, or inside any other sub (a drone or shuttle out there, our
        /// station, a wreck or beacon being worked): a miss flies on into that hull, and the first-body test sees only the
        /// hostile in front of it. Only the gunner's own sub is behind the muzzle. Null when it is clear.
        /// </summary>
        internal static Character CrewInCone(Character gunner, Vector2 from, Vector2 dir, float travel, float margin, float halfAngle)
        {
            float widen = MathF.Tan(MathHelper.Clamp(halfAngle, 0f, 1.2f));
            var own = gunner.Submarine;
            foreach (var c in Character.CharacterList)
            {
                if (c == gunner || c.Removed || c.IsDead || !c.IsHuman || c.TeamID != gunner.TeamID) { continue; }
                // In the gunner's own sub: behind the muzzle.
                if (c.Submarine != null && c.Submarine == own) { continue; }
                Vector2 rel = c.WorldPosition - from;
                float along = Vector2.Dot(rel, dir);
                if (along < -margin || along > travel + margin) { continue; }
                float side = (rel - dir * along).Length();
                if (side < margin + Math.Max(along, 0f) * widen) { return c; }
            }
            return null;
        }
    }
}
