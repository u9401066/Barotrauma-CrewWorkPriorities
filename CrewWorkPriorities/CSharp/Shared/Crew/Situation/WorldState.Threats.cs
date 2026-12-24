using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Who is hostile, and whether anyone is fighting them.</summary>
    internal static partial class WorldState
    {
        /// <summary>How far a crew member outside the sub notices hostiles (line of sight required).</summary>
        private const float OutsideSightRange = 1500f;

        /// <summary>Unconscious, but not harmless: it gets back up (husks). Set in App/Wiring.cs.</summary>
        internal static Func<Character, bool> StaysHostile = c => false;

        /// <summary>
        /// Vanilla's hostility: alive (or down but getting back up), not a pet, not cuffed, not the crew and not a friendly
        /// NPC. Only the home scope asks it directly (lint R8); everyone else asks <see cref="HomeScope.HostileHere(Character)"/>,
        /// which leaves out the creatures our own station keeps.
        /// </summary>
        internal static bool IsHostile(Character c) => Sides.HostileToCrew(c); // 2.22.2 M3: one friend-or-foe owner (Crew/Identity/Sides.cs).

        /// <summary>
        /// Hostile (<see cref="HomeScope.HostileHere(Character)"/>) aboard, or within <see cref="Config.CombatRange"/> of the
        /// main sub. In a room of our station it goes by the room's place, not by the distance: the crew's threat only while
        /// the station is home (<see cref="HomeScope.SetsBoarded"/>); undocked it is the station's own.
        /// </summary>
        private static bool IsThreat(Character c, Submarine mainSub)
        {
            if (!HomeScope.HostileHere(c)) { return false; }
            if (HomeScope.InStation(c)) { return HomeScope.SetsBoarded(HomePlace.Station, HomeScope.IsHome(HomeScope.Station)); }
            if (c.Submarine == mainSub) { return true; }
            return Config.CombatRange > 0 && Vector2.DistanceSquared(c.WorldPosition, mainSub.WorldPosition) < Config.CombatRange * Config.CombatRange;
        }

        /// <summary>
        /// A player at a turret's periscope (or aiming/firing it in the last second), or an automatic turret or bot
        /// gunner locked on a threat. A bot merely keeping watch only counts once its target is within firing range.
        /// </summary>
        private static bool TurretInUse(List<Character> threats)
        {
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !HomeScope.IsHome(item.Submarine) || item.GetComponent<Turret>() is not Turret turret) { continue; }
                var active = turret.IsBeingActivelyUsed ? turret.User : null;
                if (active != null && !active.IsBot) { return true; }
                if (turret.currentTarget is Character target && threats.Contains(target))
                {
                    if (turret.AutoOperate) { return true; }
                    float range = turret.AIRange * 1.1f;
                    if (active != null && Vector2.DistanceSquared(target.WorldPosition, item.WorldPosition) < range * range) { return true; }
                }
                var controller = item.FindController(null);
                if (controller?.User is Character user && !user.Removed && !user.IsBot && user.IsAnySelectedItem(controller.Item)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Known hostiles in our station while it counts for life support but isn't home (undocked with crew inside, or
        /// &lt;Home enabled="false"&gt;): the station's own trouble (<see cref="HomeScope.StationIntruders"/>), never the sub's.
        /// </summary>
        private static IEnumerable<Character> StationOwnIntruders()
        {
            var station = HomeScope.Station;
            if (station == null || !HomeScope.StationLife || HomeScope.SetsBoarded(HomePlace.Station, HomeScope.IsHome(station))) { yield break; }
            foreach (var c in Character.CharacterList)
            {
                if (HomeScope.InStation(c) && HomeScope.HostileHere(c) && Awareness.Known(Awareness.Kind.Intruder, c)) { yield return c; }
            }
        }

        /// <summary>A conscious crew member outside our subs (and outside our station's rooms) who has a hostile in sight.</summary>
        private static Character OutsideSpotter(Submarine mainSub)
        {
            float range = OutsideSightRange * OutsideSightRange;
            foreach (var crew in Character.CharacterList)
            {
                if (crew.Removed || crew.IsDead || crew.IsUnconscious || !Sides.IsCrew(crew) || IsAboard(crew, mainSub) || HomeScope.InStation(crew)) { continue; }
                foreach (var enemy in Character.CharacterList)
                {
                    // 2.26.2: at home someone met outside is helped by those near him; the station's work goes on.
                    if (!HomeScope.HostileHere(enemy) || HomeScope.IgnoredOutside(enemy) || Vector2.DistanceSquared(enemy.WorldPosition, crew.WorldPosition) > range) { continue; }
                    if (Awareness.SeesThroughWindows(crew, enemy)) { return crew; }
                }
            }
            return null;
        }
    }
}
