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

        internal static bool IsHostile(Character c) =>
            c != null && !c.Removed && !c.IsDead && (!c.IsUnconscious || StaysHostile(c)) && !c.IsPet && !c.LockHands &&
            !c.IsOnPlayerTeam && c.TeamID != CharacterTeamType.FriendlyNPC;

        /// <summary>Hostile aboard or within <see cref="Config.CombatRange"/> of the main sub.</summary>
        private static bool IsThreat(Character c, Submarine mainSub)
        {
            if (!IsHostile(c)) { return false; }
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
                if (item.Removed || !IsCrewSub(item.Submarine) || item.GetComponent<Turret>() is not Turret turret) { continue; }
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

        /// <summary>A conscious crew member outside our subs who has a hostile in sight.</summary>
        private static Character OutsideSpotter(Submarine mainSub)
        {
            float range = OutsideSightRange * OutsideSightRange;
            foreach (var crew in Character.CharacterList)
            {
                if (crew.Removed || crew.IsDead || crew.IsUnconscious || !crew.IsOnPlayerTeam || IsInside(crew, mainSub)) { continue; }
                foreach (var enemy in Character.CharacterList)
                {
                    if (!IsHostile(enemy) || Vector2.DistanceSquared(enemy.WorldPosition, crew.WorldPosition) > range) { continue; }
                    if (Awareness.SeesThroughWindows(crew, enemy)) { return crew; }
                }
            }
            return null;
        }
    }
}
