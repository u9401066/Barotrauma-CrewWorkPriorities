using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Crisis only: a cluster of breaches gets a foam grenade instead of a welder for each. The board's Seal offer chooses it per
    /// bot (<see cref="WeldReach.BoardMethod"/> asks <see cref="Method"/>): it fetches one, walks to the breach, arms it and
    /// drops it at its feet (the foam reseals every wall within range, strongest at the centre, and hurts nobody). One grenade
    /// at a time, never twice on the same spot within the cooldown. Vanilla bots never use them. 2.20.1: also for a single
    /// breach no welder reaches (the foam reaches 10 m through anything, so it is dropped on the floor under the breach).
    /// </summary>
    internal static partial class FoamGrenades
    {
        internal static Module Register() => new Module("泡沫手榴彈") { Sections = new[] { new SettingsSection("FoamGrenade", Settings.Load) } };

        /// <summary>&lt;FoamGrenade&gt;: foam grenades at a cluster of breaches (off unless the element is there).</summary>
        internal static class Settings
        {
            public static bool Enabled;
            public static Identifier[] Items = Array.Empty<Identifier>();
            public static int MinBreaches = 3;
            public static float Radius = 600f;
            public static float Cooldown = 20f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Present && r.Bool("enabled", true);
                Items = r.Ids("items", "fixfoamgrenade");
                if (Enabled) { r.WarnUnknownItems(Items, "FoamGrenade"); }
                MinBreaches = Math.Max(2, (int)r.Float("minbreaches", 3f));
                Radius = r.Float("radius", 600f, 100f, 2000f);
                Cooldown = Math.Max(5f, r.Float("cooldown", 20f));
            }
        }

        /// <summary>Arm and drop within this distance of the target breach.</summary>
        public const float DropRange = 200f;
        private const float MaxDistance = 4000f;

        /// <summary>
        /// Close enough to arm and drop: within <see cref="DropRange"/> of the breach, or under (or over) it in its own
        /// room, no more than three quarters of that to the side and half the foam's reach away (a breach in a high
        /// ceiling: the bot never gets within 2 m of it, and the foam goes 10 m). Checked by cwp:selftest.
        /// </summary>
        internal static bool InDropRange(Vector2 bot, Vector2 breach, bool sameRoom, float reach = 1000f)
        {
            float distance = Vector2.Distance(bot, breach);
            return distance < DropRange || (sameRoom && Math.Abs(bot.X - breach.X) < DropRange * 0.75f && distance < reach * 0.5f);
        }
        private const double FailCooldown = 15.0;

        /// <summary>The breaches the crew knows of, as of the last second.</summary>
        private static ref List<Gap> latest => ref Mine.latest;
        private static List<(Vector2 Position, double Time)> recent => Mine.recent;
        private static readonly Dictionary<ItemPrefab, bool> prefabs = new Dictionary<ItemPrefab, bool>();
        private static int cacheVersion = -1;
        private static ref double nextTry => ref Mine.nextTry;
        private static ref int failures => ref Mine.failures;
        public static readonly Func<Item, bool> FreshGrenade = item => IsGrenade(item) && IsFresh(item) && !HomeScope.NotOurs(item);

        /// <summary>Just above closing doors and the bot's first task, below rescuing the downed, suiting up and orders.</summary>
        public static float Priority => Math.Min(Config.TopPriority + 0.3f, AIObjectiveManager.LowestOrderPriority - 0.2f);

        public static bool IsGrenade(Item item)
        {
            if (item?.Prefab == null || Settings.Items.Length == 0) { return false; }
            if (cacheVersion != Config.Version)
            {
                prefabs.Clear();
                cacheVersion = Config.Version;
            }
            if (!prefabs.TryGetValue(item.Prefab, out bool grenade))
            {
                grenade = Settings.Items.Any(id => item.Prefab.Identifier == id || item.Prefab.Tags.Contains(id));
                prefabs[item.Prefab] = grenade;
            }
            return grenade;
        }

        /// <summary>Not armed yet (arming takes condition off right away).</summary>
        private static bool IsFresh(Item item) => !item.Removed && item.Condition > 0f && item.Condition >= item.MaxCondition - 0.5f;

        /// <summary>Called once per second from <see cref="DamageControl.Refresh"/>.</summary>
        public static void Update(List<Gap> breaches)
        {
            if (!Config.IsAuthority) { return; }
            latest = breaches;
            double now = GameClock.Now;
            recent.RemoveAll(r => now - r.Time >= Settings.Cooldown);
            if (DamageControl.Level < 2) { failures = 0; }
        }

        /// <summary>
        /// A foam grenade could be used on this breach now: the feature is on, it is a crisis (the precious rule), no grenade
        /// went off within range of it lately, and one is carried or stored aboard.
        /// </summary>
        internal static bool CanFoam(Gap gap)
        {
            if (gap == null || !Config.Enabled || !Settings.Enabled || !Precious.Allowed || FoamedNear(gap.WorldPosition)) { return false; }
            if (Character.CharacterList.Any(c => c.IsBot && Config.IsManagedBot(c) && WorldState.IsAvailable(c) && c.Inventory?.FindItem(FreshGrenade, true) != null)) { return true; }
            ListStored();
            return stored.Count > 0;
        }

        /// <summary>A grenade went off within range of this place in the last <see cref="Settings.Cooldown"/> seconds.</summary>
        internal static bool FoamedNear(Vector2 world) => recent.Any(r => GameClock.Now - r.Time < Settings.Cooldown && Vector2.DistanceSquared(r.Position, world) < Settings.Radius * Settings.Radius);

        /// <summary>The known breaches within range of a place (a grenade there seals them all).</summary>
        internal static int Count(Vector2 center)
        {
            float range = Settings.Radius * Settings.Radius;
            return latest.Count(g => Vector2.DistanceSquared(g.WorldPosition, center) <= range);
        }

        /// <summary>Welders sealed most of the cluster while the grenade was on its way: no longer worth one.</summary>
        internal static bool Thinned(AIObjectiveFoamGrenade run) => run != null && !run.Single && Count(run.Center) < Math.Max(2, Settings.MinBreaches - 1);

        /// <summary>The open breach closest to the cluster centre (the first one got sealed meanwhile).</summary>
        public static Gap NearestBreach(Vector2 center)
        {
            Gap best = null;
            float bestDistance = Settings.Radius * Settings.Radius;
            foreach (var gap in latest)
            {
                if (gap.Removed || !ShipFacts.IsBreach(gap)) { continue; }
                float distance = Vector2.DistanceSquared(gap.WorldPosition, center);
                if (distance <= bestDistance)
                {
                    best = gap;
                    bestDistance = distance;
                }
            }
            return best;
        }

        /// <summary>The fresh grenades aboard that aren't on someone, into <see cref="stored"/>, listed at most once a second.</summary>
        private static void ListStored()
        {
            if (!Cadence.Due(ref storedNext, GameClock.Now, StoredRefresh)) { return; }
            stored.Clear();
            foreach (var item in Item.ItemList)
            {
                if (!FreshGrenade(item) || !WorldState.IsCrewSub(item.Submarine) || item.GetRootInventoryOwner() is Character) { continue; }
                stored.Add(item);
            }
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "泡沫手榴彈：停用"; }
            var run = boardRuns.FirstOrDefault(p => OnItsWay(p.Value));
            string state = run.Key != null ? $"{run.Key.Name} 前往 {Name(run.Value.Target)}" : DamageControl.Level >= 2 ? "待命" : "非危急不使用";
            return $"泡沫手榴彈：{state}｜冷卻中區域 {recent.Count}";
        }

        internal static string Name(Gap gap)
        {
            var hull = gap?.linkedTo.OfType<Hull>().FirstOrDefault(h => !h.IsWetRoom);
            return hull?.DisplayName?.Value ?? gap?.ToString() ?? "?";
        }
    }
}
